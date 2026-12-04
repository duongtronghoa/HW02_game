// Ruby HW03 V2 | Editor-only generator for the three basic gameplay prefabs.
// Put this file in Assets/Editor/. Do not attach it to a GameObject.
// Unity 6. Uses the existing V2 runtime scripts, never edits them or original sprites.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;
using Object = UnityEngine.Object;

public sealed class RubyGameplayBuilder : EditorWindow
{
    private const string BaseFolder = "Assets/Prefabs/HW03_AutoGameplay";
    private const float RobotSpeed = 1.5f, ChangeTime = 3f;
    private static readonly string[] GroupNames = { "Collectibles", "Hazards", "Enemies" };
    private Sprite healthSprite, damageSprite, robotSprite;
    private Vector2 healthA = new Vector2(3, -4), healthB = new Vector2(8, -4), healthC = new Vector2(-3, 2);
    private Vector2 hazardPosition = new Vector2(5, -5), horizontalPosition = new Vector2(-6, 2), verticalPosition = new Vector2(11, -5);
    private Vector2 healthMaxSize = new Vector2(.7f, .7f), hazardMaxSize = new Vector2(2f, 1.5f), robotMaxSize = new Vector2(1.35f, 1.65f);
    private Vector2 robotFootFraction = new Vector2(.42f, .23f), robotFootAdjust = Vector2.zero;
    private Vector2 hazardFraction = new Vector2(.9f, .85f), hazardAdjust = Vector2.zero;
    private string status = "";
    private Vector2 scroll;
    private MessageType statusType = MessageType.Info;

    private sealed class Shape
    {
        public Sprite Sprite;
        public float Scale;
        public Vector2 Size, Offset;
        public Rect At(Vector2 p)
        {
            Vector2 center = p + Offset * Scale, size = Size * Scale;
            return new Rect(center - size * .5f, size);
        }
    }
    private sealed class Plan
    {
        public Scene Scene;
        public Tilemap Ground, Water;
        public Type HealthType, HazardType, EnemyType;
        public Shape Health, Hazard, Robot;
        public Collider2D[] Existing;
    }

    [MenuItem("Ruby HW03/Build Gameplay V2")]
    private static void Open()
    {
        var w = GetWindow<RubyGameplayBuilder>("HW03 Gameplay V2");
        w.minSize = new Vector2(430, 560);
        w.AutoFind();
    }

    private void OnGUI()
    {
        scroll = EditorGUILayout.BeginScrollView(scroll);
        EditorGUILayout.LabelField("Ruby HW03 - Basic gameplay", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox("Edit Mode only. Creates 3 health items, 1 spike zone and 2 patrol robots. No existing scene objects, source PNGs or runtime scripts are replaced. Existing groups or gameplay components will stop generation.", MessageType.Info);
        if (GUILayout.Button("Auto Find Sprites")) AutoFind();
        healthSprite = (Sprite)EditorGUILayout.ObjectField("Health sprite", healthSprite, typeof(Sprite), false);
        damageSprite = (Sprite)EditorGUILayout.ObjectField("Damage sprite", damageSprite, typeof(Sprite), false);
        robotSprite = (Sprite)EditorGUILayout.ObjectField("Robot idle sprite", robotSprite, typeof(Sprite), false);
        if (robotSprite != null)
        {
            string robotPath = AssetDatabase.GetAssetPath(robotSprite);
            EditorGUILayout.HelpBox("Selected: " + robotSprite.name + " | PPU: " + robotSprite.pixelsPerUnit.ToString("0.##") + "\n" + robotPath, MessageType.Info);
            if (Mathf.Abs(robotSprite.pixelsPerUnit - 150f) >= .01f)
                EditorGUILayout.HelpBox("Original V2 expects PPU 150. A different PPU is allowed for this existing idle sprite; the builder compensates its world scale. For matching animation scale, keep all frames in the original sheet and check them in Play Mode. Do not re-slice.", MessageType.Warning);
        }
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Root positions (world XY, Z = 0)", EditorStyles.boldLabel);
        healthA = EditorGUILayout.Vector2Field("Health A", healthA);
        healthB = EditorGUILayout.Vector2Field("Health B", healthB);
        healthC = EditorGUILayout.Vector2Field("Health C", healthC);
        hazardPosition = EditorGUILayout.Vector2Field("Damage zone", hazardPosition);
        horizontalPosition = EditorGUILayout.Vector2Field("Robot horizontal", horizontalPosition);
        verticalPosition = EditorGUILayout.Vector2Field("Robot vertical", verticalPosition);
        EditorGUILayout.HelpBox("Robots travel 4.5 units toward +X / +Y, then reverse every 3 seconds. Keep their paths clear. Health C is near the horizontal patrol by design.", MessageType.None);
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Sprite sizing and collider tuning", EditorStyles.boldLabel);
        healthMaxSize = EditorGUILayout.Vector2Field("Health max world size", healthMaxSize);
        hazardMaxSize = EditorGUILayout.Vector2Field("Hazard max world size", hazardMaxSize);
        robotMaxSize = EditorGUILayout.Vector2Field("Robot max world size", robotMaxSize);
        robotFootFraction = EditorGUILayout.Vector2Field("Robot foot fraction", robotFootFraction);
        robotFootAdjust = EditorGUILayout.Vector2Field("Robot foot adjustment", robotFootAdjust);
        hazardFraction = EditorGUILayout.Vector2Field("Hazard box fraction", hazardFraction);
        hazardAdjust = EditorGUILayout.Vector2Field("Hazard box adjustment", hazardAdjust);
        EditorGUILayout.HelpBox("Fractions are relative to sprite bounds. Adjustments are local sprite units before object scale. The generator keeps the source pivots and aspect ratio. Inspect foot and spike colliders after generation; a picture with a shadow may need correction.", MessageType.None);
        if (!string.IsNullOrEmpty(status)) EditorGUILayout.HelpBox(status, statusType);
        using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
        {
            if (GUILayout.Button("CHECK SETUP (no scene edits)", GUILayout.Height(30))) CheckOnly();
            if (GUILayout.Button("GENERATE GAMEPLAY V2", GUILayout.Height(38))) Generate();
        }
        EditorGUILayout.EndScrollView();
    }

    private static string Norm(string text) { return new string(text.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant(); }
    private static Sprite FindSprite(string textureName, string spriteName, string folder)
    {
        var paths = AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets" })
            .Select(AssetDatabase.GUIDToAssetPath).Distinct()
            .Where(p => Norm(Path.GetFileNameWithoutExtension(p)) == Norm(textureName) &&
                p.Split('/').Any(segment => Norm(segment) == Norm(folder) ||
                    (Norm(folder) == "environment" && Norm(segment) == "environmnent"))).ToArray();
        if (paths.Length != 1) return null;
        var sprites = AssetDatabase.LoadAllAssetsAtPath(paths[0]).OfType<Sprite>().ToArray();
        if (string.IsNullOrEmpty(spriteName)) return sprites.Length == 1 ? sprites[0] : null;
        var matches = sprites.Where(s => Norm(s.name) == Norm(spriteName)).ToArray();
        return matches.Length == 1 ? matches[0] : null;
    }
    private void AutoFind()
    {
        healthSprite = FindSprite("CollectibleHealth", null, "VFX");
        damageSprite = FindSprite("Damageable", null, "Environment");
        robotSprite = FindSprite("MrClockworkSheet", "MrClockworkIdleDown", "Characters");
        status = "Auto Find complete. If any sprite is None, expand its PNG in Project and drag the correct Sprite subasset here. Do not re-slice the robot sheet.";
        statusType = MessageType.Info;
    }
    private static void Require(bool ok, string message) { if (!ok) throw new InvalidOperationException(message); }
    private static bool Finite(float x) { return !float.IsNaN(x) && !float.IsInfinity(x); }
    private static bool Finite(Vector2 v) { return Finite(v.x) && Finite(v.y); }
    private static T[] Components<T>(Scene scene) where T : Component
    {
        return scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<T>(true)).ToArray();
    }
    private static T Unique<T>(Scene scene, string name) where T : Component
    {
        var matches = Components<T>(scene).Where(t => t.name == name).ToArray();
        Require(matches.Length == 1 && matches[0].gameObject.activeInHierarchy, "Expected one active " + name + " (" + typeof(T).Name + ").");
        return matches[0];
    }
    private static Type FindRuntimeType(string name)
    {
        var types = AssetDatabase.FindAssets("t:MonoScript", new[] { "Assets" })
            .Select(AssetDatabase.GUIDToAssetPath)
            .Where(p => Path.GetFileNameWithoutExtension(p) == name)
            .Select(p => AssetDatabase.LoadAssetAtPath<MonoScript>(p))
            .Where(m => m != null).Select(m => m.GetClass())
            .Where(t => t != null && t.Name == name && typeof(MonoBehaviour).IsAssignableFrom(t) && !t.IsAbstract)
            .Distinct().ToArray();
        Require(types.Length == 1, "Cannot find exactly one compiled runtime class " + name + ". Check Assets/Scripts and Console.");
        return types[0];
    }
    private static bool Identity(Transform t)
    {
        return t.localPosition.sqrMagnitude < .000001f && Quaternion.Angle(t.localRotation, Quaternion.identity) < .01f &&
            (t.localScale - Vector3.one).sqrMagnitude < .000001f;
    }
    private static Shape MakeShape(Sprite sprite, Vector2 max, Vector2 fraction, Vector2 adjustment, bool foot, bool allowEnlarge, float scaleCap = 1f)
    {
        Require(sprite != null && EditorUtility.IsPersistent(sprite), "Assign all three sprite assets (not scene objects).");
        Require(Finite(max) && max.x > 0 && max.y > 0 && max.x <= 5 && max.y <= 5, "Max size must be positive and at most 5 units per axis.");
        Require(Finite(fraction) && fraction.x > 0 && fraction.x <= 1 && fraction.y > 0 && fraction.y <= 1, "Collider fractions must be >0 and <=1.");
        Require(Finite(adjustment), "Invalid collider adjustment.");
        Bounds b = sprite.bounds;
        Require(b.size.x > .0001f && b.size.y > .0001f, "Invalid sprite bounds: " + sprite.name);
        var scale = Mathf.Min(max.x / b.size.x, max.y / b.size.y);
        if (!allowEnlarge) scale = Mathf.Min(scaleCap, scale);
        var size = new Vector2(b.size.x * fraction.x, b.size.y * fraction.y);
        var center = new Vector2(b.center.x, foot ? b.min.y + size.y * .5f : b.center.y) + adjustment;
        return new Shape { Sprite = sprite, Scale = scale, Size = size, Offset = center };
    }
    private static Rect Union(Rect a, Rect b)
    {
        return Rect.MinMaxRect(Mathf.Min(a.xMin,b.xMin), Mathf.Min(a.yMin,b.yMin), Mathf.Max(a.xMax,b.xMax), Mathf.Max(a.yMax,b.yMax));
    }
    private static Rect Expand(Rect a, float d) { return Rect.MinMaxRect(a.xMin-d,a.yMin-d,a.xMax+d,a.yMax+d); }
    private static Rect BoundsRect(Bounds b) { return Rect.MinMaxRect(b.min.x,b.min.y,b.max.x,b.max.y); }
    private static void CheckArea(Plan p, string label, Rect rect)
    {
        Require(Finite(rect.min) && Finite(rect.max) && rect.width > 0 && rect.height > 0, label + ": invalid position or size.");
        Require(rect.xMin >= -14 && rect.xMax <= 14 && rect.yMin >= -9 && rect.yMax <= 9, label + ": extends outside the V2 map.");
        // The V2 grid is validated at world origin with unit cells. Check every touched cell.
        const float epsilon = .0001f;
        for (int y = Mathf.FloorToInt(rect.yMin); y <= Mathf.FloorToInt(rect.yMax-epsilon); y++)
            for (int x = Mathf.FloorToInt(rect.xMin); x <= Mathf.FloorToInt(rect.xMax-epsilon); x++)
            {
                var cell = new Vector3Int(x,y,0);
                Require(p.Ground.HasTile(cell), label + ": ground missing at " + cell + ".");
                Require(!p.Water.HasTile(cell), label + ": overlaps the pond at " + cell + ". Change its position.");
            }
        foreach (var c in p.Existing)
        {
            if (c == null || !c.enabled || c.isTrigger || !c.gameObject.activeInHierarchy) continue;
            if (c.gameObject == p.Water.gameObject) continue; // exact water cells checked above
            var b = c.bounds;
            if (b.size.x <= 0 || b.size.y <= 0) continue;
            Require(!rect.Overlaps(BoundsRect(b)), label + ": overlaps existing collider on '" + c.name + "'. Move the planned object or correct that collider; no automatic deletion.");
        }
    }
    private Plan Validate()
    {
        Require(!EditorApplication.isPlayingOrWillChangePlaymode, "Stop Play Mode first.");
        Require(PrefabStageUtility.GetCurrentPrefabStage() == null, "Exit Prefab Mode first.");
        var scene = SceneManager.GetActiveScene();
        Require(scene.IsValid() && scene.isLoaded && scene.name == "MainScene", "Open MainScene first.");
        Require(!Components<Transform>(scene).Any(t => GroupNames.Contains(t.name)), "Collectibles, Hazards or Enemies already exists. Keep your current work; the generator will not overwrite or duplicate it.");
        var healthType = FindRuntimeType("HealthCollectible");
        var hazardType = FindRuntimeType("DamageZone");
        var enemyType = FindRuntimeType("EnemyController");
        var rubyType = FindRuntimeType("RubyController");
        var behaviours = Components<MonoBehaviour>(scene).Where(b => b != null).ToArray();
        Require(!behaviours.Any(b => healthType.IsInstanceOfType(b) || hazardType.IsInstanceOfType(b) || enemyType.IsInstanceOfType(b)), "Existing gameplay components found. No duplicate gameplay will be generated.");
        var ruby = behaviours.Where(b => rubyType.IsInstanceOfType(b)).ToArray();
        Require(ruby.Length == 1 && ruby[0].gameObject.activeInHierarchy && ruby[0].enabled, "Expected one active RubyController.");
        var rb = ruby[0].GetComponent<Rigidbody2D>();
        Require(rb != null && rb.bodyType == RigidbodyType2D.Dynamic && rb.simulated && ruby[0].GetComponents<Collider2D>().Any(c => c.enabled && !c.isTrigger), "Ruby needs a simulated Dynamic Rigidbody2D and an enabled solid Collider2D.");
        var ground = Unique<Tilemap>(scene,"Ground"); var water = Unique<Tilemap>(scene,"Water");
        Require(ground.transform.parent != null && ground.transform.parent == water.transform.parent && Identity(ground.transform) && Identity(water.transform), "Ground and Water must share one Grid; both local transforms must be identity.");
        var grid = ground.transform.parent.GetComponent<Grid>();
        Require(grid != null && grid.transform.parent == null && Identity(grid.transform) && grid.cellLayout == GridLayout.CellLayout.Rectangle && grid.cellSwizzle == GridLayout.CellSwizzle.XYZ && Mathf.Abs(grid.cellSize.x-1)<.001f && Mathf.Abs(grid.cellSize.y-1)<.001f && grid.cellGap.sqrMagnitude<.000001f, "Expected the V2 Grid: origin, Rectangle, XYZ, unit cells and zero gap.");
        Require(ground.GetComponent<Collider2D>() == null && ground.GetComponent<Rigidbody2D>() == null, "Ground must not have any physics component.");
        var wc = water.GetComponent<TilemapCollider2D>(); var comp = water.GetComponent<CompositeCollider2D>(); var wb = water.GetComponent<Rigidbody2D>();
        Require(wc != null && wc.enabled && comp != null && comp.enabled && !comp.isTrigger && wb != null && wb.simulated && wb.bodyType == RigidbodyType2D.Static, "Water needs enabled Tilemap/Composite colliders, solid Composite and Static Rigidbody2D.");
#if UNITY_6000_0_OR_NEWER
        Require(wc.compositeOperation == Collider2D.CompositeOperation.Merge, "Water TilemapCollider2D Composite Operation must be Merge.");
#else
        Require(wc.usedByComposite, "Water TilemapCollider2D must be Used By Composite.");
#endif
        Require(!Physics2D.GetIgnoreLayerCollision(ruby[0].gameObject.layer,0), "Ruby's layer does not collide with Default. Check Physics 2D Layer Collision Matrix.");
        Require(healthSprite != null && damageSprite != null && robotSprite != null, "Assign all three sprite fields first.");
        string robotPath = AssetDatabase.GetAssetPath(robotSprite);
        Require(Norm(robotSprite.name) == "mrclockworkidledown" && Norm(Path.GetFileNameWithoutExtension(robotPath)) == "mrclockworksheet",
            "Select the existing MrClockworkIdleDown sub-sprite from MrClockworkSheet. Selected: " + robotSprite.name + " | " + robotPath + ". Click Auto Find Sprites. Do not re-slice.");
        Require(Finite(robotSprite.pixelsPerUnit) && robotSprite.pixelsPerUnit > 0f, "Invalid Robot PPU: " + robotSprite.pixelsPerUnit);
        Require(healthSprite != damageSprite && healthSprite != robotSprite && damageSprite != robotSprite, "Use three different source sprites.");
        Physics2D.SyncTransforms();
        var p = new Plan { Scene = scene, Ground = ground, Water = water, HealthType = healthType, HazardType = hazardType, EnemyType = enemyType,
            Health = MakeShape(healthSprite,healthMaxSize,new Vector2(.95f,.95f),Vector2.zero,false,true),
            Hazard = MakeShape(damageSprite,hazardMaxSize,hazardFraction,hazardAdjust,false,true),
            Robot = MakeShape(robotSprite,robotMaxSize,robotFootFraction,robotFootAdjust,true,false,robotSprite.pixelsPerUnit / 150f), Existing = Components<Collider2D>(scene) };
        var hs = new[] { healthA, healthB, healthC }.Select(v => p.Health.At(v)).ToArray();
        var hz = p.Hazard.At(hazardPosition);
        var hPath = Union(p.Robot.At(horizontalPosition),p.Robot.At(horizontalPosition+Vector2.right*(RobotSpeed*ChangeTime)));
        var vPath = Union(p.Robot.At(verticalPosition),p.Robot.At(verticalPosition+Vector2.up*(RobotSpeed*ChangeTime)));
        for (int i=0;i<hs.Length;i++) CheckArea(p,"Health " + (i+1),Expand(hs[i],.02f));
        CheckArea(p,"DamageZone",Expand(hz,.02f));
        CheckArea(p,"Horizontal patrol",Expand(hPath,.04f));
        CheckArea(p,"Vertical patrol",Expand(vPath,.04f));
        for (int i=0;i<hs.Length;i++)
        {
            Require(!hs[i].Overlaps(hz), "Health item overlaps spikes. Change its position.");
            for (int j=i+1;j<hs.Length;j++) Require(!hs[i].Overlaps(hs[j]), "Two health items overlap.");
        }
        Require(!hPath.Overlaps(vPath) && !hPath.Overlaps(hz) && !vPath.Overlaps(hz), "Robot patrols overlap one another or the spike zone.");
        return p;
    }
    private static SerializedProperty Field(SerializedObject so, string name, SerializedPropertyType type)
    {
        var prop = so.FindProperty(name);
        Require(prop != null && prop.propertyType == type, so.targetObject.GetType().Name + " missing V2 field '"+name+"' ("+type+"). Check original runtime scripts.");
        return prop;
    }
    private static void Configure(Component script, int kind)
    {
        var so = new SerializedObject(script);
        if (kind == 0) Field(so,"healAmount",SerializedPropertyType.Integer).intValue = 1;
        else if (kind == 1) Field(so,"damage",SerializedPropertyType.Integer).intValue = 1;
        else
        {
            Field(so,"speed",SerializedPropertyType.Float).floatValue = RobotSpeed;
            Field(so,"changeTime",SerializedPropertyType.Float).floatValue = ChangeTime;
            Field(so,"damage",SerializedPropertyType.Integer).intValue = 1;
            Field(so,"vertical",SerializedPropertyType.Boolean).boolValue = false;
        }
        so.ApplyModifiedPropertiesWithoutUndo();
    }
    private static GameObject CreateTemplate(string name, Shape shape, Type type, int kind)
    {
        var obj = new GameObject(name);
        try
        {
            obj.layer = 0;
            obj.transform.localScale = new Vector3(shape.Scale,shape.Scale,1);
            var sr = obj.AddComponent<SpriteRenderer>();
            sr.sprite = shape.Sprite; sr.sortingLayerName = "Default";
            sr.sortingOrder = kind == 1 ? -8 : 0; // hazards above map, below Ruby
            sr.spriteSortPoint = SpriteSortPoint.Pivot;
            if (kind == 2)
            {
                var rb = obj.AddComponent<Rigidbody2D>();
                rb.bodyType = RigidbodyType2D.Dynamic; rb.gravityScale = 0; rb.freezeRotation = true;
                rb.sleepMode = RigidbodySleepMode2D.NeverSleep; rb.interpolation = RigidbodyInterpolation2D.Interpolate;
            }
            var col = obj.AddComponent<BoxCollider2D>();
            col.isTrigger = kind != 2; col.offset = shape.Offset; col.size = shape.Size;
            var script = obj.AddComponent(type);
            Configure(script,kind);
            Require(obj.GetComponents<BoxCollider2D>().Length == 1, name + ": duplicate BoxCollider2D.");
            Require(kind == 2 || obj.GetComponent<Rigidbody2D>() == null, name + ": unexpected Rigidbody2D (V2 trigger needs only Ruby's body).");
            return obj;
        }
        catch { Object.DestroyImmediate(obj); throw; }
    }
    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        int i = path.LastIndexOf('/'); Require(i>0,"Invalid output folder: "+path);
        EnsureFolder(path.Substring(0,i));
        Require(!string.IsNullOrEmpty(AssetDatabase.CreateFolder(path.Substring(0,i),path.Substring(i+1))),"Cannot create "+path);
    }
    private static string FreshFolder()
    {
        string path=BaseFolder; int n=2;
        while (AssetDatabase.IsValidFolder(path) || AssetDatabase.LoadMainAssetAtPath(path)!=null || Directory.Exists(path) || File.Exists(path)) path=BaseFolder+"_"+n++;
        return path;
    }
    private static GameObject SavePrefab(GameObject template,string folder)
    {
        bool success;
        var prefab=PrefabUtility.SaveAsPrefabAsset(template,folder+"/"+template.name+".prefab",out success);
        Require(success && prefab!=null,"Could not save prefab "+template.name);
        return prefab;
    }
    private static GameObject Root(Scene scene,string name,List<GameObject> roots)
    {
        var root=new GameObject(name); roots.Add(root); SceneManager.MoveGameObjectToScene(root,scene); return root;
    }
    private static GameObject Place(GameObject prefab,Transform parent,string name,Vector2 p)
    {
        var obj=(GameObject)PrefabUtility.InstantiatePrefab(prefab,parent);
        Require(obj!=null,"Cannot instantiate "+name);
        obj.name=name; obj.transform.localPosition=new Vector3(p.x,p.y,0);
        obj.transform.localRotation=Quaternion.identity;
        PrefabUtility.RecordPrefabInstancePropertyModifications(obj.transform);
        PrefabUtility.RecordPrefabInstancePropertyModifications(obj);
        return obj;
    }
    private void CheckOnly()
    {
        try
        {
            Validate();
            status="Setup checks passed. No prefab or scene objects created. Runtime serialized fields will be checked on Generate. Play Mode tests still required.";
            statusType=MessageType.Info;
        }
        catch(Exception e) { status=e.Message; statusType=MessageType.Error; Debug.LogWarning("[Ruby HW03] "+e.Message); }
    }
    private void Generate()
    {
        var templates=new List<GameObject>(); var roots=new List<GameObject>();
        string folder=null; int undoGroup=-1; bool completed=false;
        try
        {
            var p=Validate();
            if (!EditorUtility.DisplayDialog("Generate basic gameplay?","Creates 3 new prefabs, 3 health items, 1 damage zone and 2 robots. Existing map, Ruby, decorations, runtime scripts and original sprites are kept. Save a backup first.","Generate","Cancel")) return;
            templates.Add(CreateTemplate("HealthCollectible",p.Health,p.HealthType,0));
            templates.Add(CreateTemplate("DamageZone",p.Hazard,p.HazardType,1));
            templates.Add(CreateTemplate("Robot",p.Robot,p.EnemyType,2));
            folder=FreshFolder(); EnsureFolder(folder);
            var healthPrefab=SavePrefab(templates[0],folder); var hazardPrefab=SavePrefab(templates[1],folder); var robotPrefab=SavePrefab(templates[2],folder);
            foreach(var obj in templates) Object.DestroyImmediate(obj); templates.Clear();
            Undo.IncrementCurrentGroup(); undoGroup=Undo.GetCurrentGroup(); Undo.SetCurrentGroupName("Ruby HW03 Generate Gameplay V2");
            var collectibles=Root(p.Scene,"Collectibles",roots); var hazards=Root(p.Scene,"Hazards",roots); var enemies=Root(p.Scene,"Enemies",roots);
            Place(healthPrefab,collectibles.transform,"HealthCollectible_A",healthA);
            Place(healthPrefab,collectibles.transform,"HealthCollectible_B",healthB);
            Place(healthPrefab,collectibles.transform,"HealthCollectible_C",healthC);
            Place(hazardPrefab,hazards.transform,"DamageZone",hazardPosition);
            var h=Place(robotPrefab,enemies.transform,"Robot_Horizontal",horizontalPosition);
            var v=Place(robotPrefab,enemies.transform,"Robot_Vertical",verticalPosition);
            var vScript=v.GetComponent(p.EnemyType); var so=new SerializedObject(vScript);
            Field(so,"vertical",SerializedPropertyType.Boolean).boolValue=true;
            so.ApplyModifiedPropertiesWithoutUndo(); PrefabUtility.RecordPrefabInstancePropertyModifications(vScript);
            Require(!Field(new SerializedObject(h.GetComponent(p.EnemyType)),"vertical",SerializedPropertyType.Boolean).boolValue &&
                Field(new SerializedObject(vScript),"vertical",SerializedPropertyType.Boolean).boolValue &&
                !Field(new SerializedObject(robotPrefab.GetComponent(p.EnemyType)),"vertical",SerializedPropertyType.Boolean).boolValue,
                "Robot vertical override verification failed.");
            Require(collectibles.transform.childCount==3 && hazards.transform.childCount==1 && enemies.transform.childCount==2,"Unexpected instance count.");
            foreach (var root in roots) Undo.RegisterCreatedObjectUndo(root,"Create "+root.name);
            Undo.CollapseUndoOperations(undoGroup);
            AssetDatabase.SaveAssets(); EditorSceneManager.MarkSceneDirty(p.Scene);
            Selection.activeGameObject=enemies; SceneView.RepaintAll();
            completed=true;
            status="Generated: 3 prefabs, 3 health items, 1 damage zone, 2 robots. Assets: "+folder+". Save MainScene and test in Play Mode.";
            statusType=MessageType.Info; Debug.Log("[Ruby HW03] "+status);
            EditorUtility.DisplayDialog("Gameplay V2 generated",status,"OK");
        }
        catch(Exception e)
        {
            if (undoGroup>=0) Undo.RevertAllDownToGroup(undoGroup);
            status=e.Message+(folder!=null?"\nNew prefab assets may remain in "+folder+"; existing assets were not overwritten.":"");
            statusType=MessageType.Error; Debug.LogError("[Ruby HW03] "+e);
            EditorUtility.DisplayDialog("Cannot generate gameplay",status,"OK");
        }
        finally
        {
            foreach(var obj in templates) if(obj!=null) Object.DestroyImmediate(obj);
            if(!completed) foreach(var root in roots) if(root!=null) Object.DestroyImmediate(root);
        }
    }
}
