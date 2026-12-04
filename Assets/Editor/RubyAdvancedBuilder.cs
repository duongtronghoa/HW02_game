// Ruby HW03 V2 | One Editor-only tool for A-G. Unity 6 (Built-in, legacy UGUI).
// Place in Assets/Editor, do not attach to a GameObject. Runtime scripts remain unchanged.
// Existing prefab assets are intentionally NOT applied/overwritten: scene overrides persist on reload.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;
using UnityEngine.UI;
using Object = UnityEngine.Object;

public sealed class RubyAdvancedBuilder : EditorWindow
{
    const string OutputBase = "Assets/Art/HW03_AutoAdvanced";
    const string CanvasName = "HW03_AdvancedCanvas";
    const float PatrolPadding = .04f;
    [SerializeField] bool rubyAnimation = true, robotAnimation = true, cameraSetup = true;
    [SerializeField] bool hud = true, audio = true, mission = true, npc = true;
    [SerializeField] Vector2 gearA = new Vector2(-7,-2), gearB = new Vector2(0,4), gearC = new Vector2(9,-6);
    [SerializeField] Vector2 exitPosition = new Vector2(12,7), npcPosition = new Vector2(-8,2);
    Vector2 scroll; string status = ""; MessageType statusType = MessageType.Info;
    static readonly Color Ink = new Color(.10f,.15f,.17f,.96f);
    static readonly Color Cream = new Color(.98f,.94f,.82f,1);
    static readonly Color Gold = new Color(.95f,.74f,.34f,1);
    static readonly BindingFlags Fields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    sealed class Plan
    {
        public Scene Scene; public GameObject Ruby; public Component RubyCode, CameraCode;
        public Component[] Robots, Health, Hazards; public Camera Camera; public Tilemap Ground, Water;
        public Type HUDType, SessionType, GearType, ExitType, NPCType;
        public AnimatorController RubyController; public Sprite[][] RobotFrames;
        public Sprite Frame, Fill, Portrait, Gear, Jambi, Dialogue, NPCPortrait;
        public AudioClip Music, Hit, Collect, Quest; public Font Font;
        public Canvas Canvas; public Component ExistingSession;
        public readonly List<string> Warnings = new List<string>();
    }

    [MenuItem("Ruby HW03/Build Advanced V2")]
    static void Open()
    {
        var w = GetWindow<RubyAdvancedBuilder>("HW03 Advanced V2");
        w.minSize = new Vector2(460, 510);
    }
    void OnGUI()
    {
        scroll = EditorGUILayout.BeginScrollView(scroll);
        EditorGUILayout.LabelField("Ruby Adventure | Advanced V2", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox("After basic gameplay passes. Select modules, CHECK, then GENERATE. Existing map and runtime code are preserved. Run only missing modules on later passes. Existing nonempty custom modules are not overwritten.", MessageType.Info);
        rubyAnimation = EditorGUILayout.ToggleLeft("A. Ruby animation (original controller)", rubyAnimation);
        robotAnimation = EditorGUILayout.ToggleLeft("B. Robot animation (4 clips + Blend Tree)", robotAnimation);
        cameraSetup = EditorGUILayout.ToggleLeft("C. Sync CameraFollow", cameraSetup);
        hud = EditorGUILayout.ToggleLeft("D. Health HUD (legacy UGUI)", hud);
        audio = EditorGUILayout.ToggleLeft("E. Music + Ruby SFX", audio);
        mission = EditorGUILayout.ToggleLeft("F. Gear mission / GameSession / result / R", mission);
        npc = EditorGUILayout.ToggleLeft("G. Jambi dialogue / E", npc);
        if (GUILayout.Button("Select all A-G")) rubyAnimation = robotAnimation = cameraSetup = hud = audio = mission = npc = true;
        if (mission)
        {
            EditorGUILayout.LabelField("Mission world positions", EditorStyles.boldLabel);
            gearA = EditorGUILayout.Vector2Field("Gear A", gearA);
            gearB = EditorGUILayout.Vector2Field("Gear B", gearB);
            gearC = EditorGUILayout.Vector2Field("Gear C", gearC);
            exitPosition = EditorGUILayout.Vector2Field("Exit", exitPosition);
        }
        if (npc) npcPosition = EditorGUILayout.Vector2Field("Jambi", npcPosition);
        EditorGUILayout.HelpBox("F enables game over at HP 0. No mouse button needed; R restarts, E talks. G uses mission text only when a GameSession exists. New assets go in a fresh HW03_AutoAdvanced folder. Back up/save MainScene first.", MessageType.Warning);
        if (!string.IsNullOrEmpty(status)) EditorGUILayout.HelpBox(status, statusType);
        using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling))
        {
            if (GUILayout.Button("CHECK SETUP (no scene edits)", GUILayout.Height(32))) Check();
            if (GUILayout.Button("GENERATE SELECTED A-G", GUILayout.Height(42))) Generate();
        }
        EditorGUILayout.EndScrollView();
    }

    static void Need(bool ok, string error) { if (!ok) throw new InvalidOperationException(error); }
    static string Norm(string text) { return new string(text.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant(); }
    static T[] InScene<T>(Scene scene) where T : Component { return scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<T>(true)).ToArray(); }
    static Component[] Scripts(Scene scene, string typeName) { return InScene<MonoBehaviour>(scene).Where(c => c != null && c.GetType().Name == typeName).Cast<Component>().ToArray(); }
    static bool IsActive(Component c) { return c != null && c.gameObject.activeInHierarchy && (!(c is Behaviour) || ((Behaviour)c).enabled); }
    static T One<T>(IEnumerable<T> values, string what) where T : Object
    {
        var array = values.Where(o => o != null).ToArray(); Need(array.Length == 1, "Expected exactly one " + what + "; found " + array.Length + "."); return array[0];
    }
    static Type RuntimeType(string name)
    {
        var classes = AssetDatabase.FindAssets("t:MonoScript", new[] { "Assets" }).Select(AssetDatabase.GUIDToAssetPath)
            .Where(p => Path.GetFileNameWithoutExtension(p) == name).Select(p => AssetDatabase.LoadAssetAtPath<MonoScript>(p))
            .Where(s => s != null).Select(s => s.GetClass()).Where(t => t != null && t.Name == name && typeof(MonoBehaviour).IsAssignableFrom(t) && !t.IsAbstract).Distinct().ToArray();
        Need(classes.Length == 1, "Missing/duplicate compiled runtime class " + name + ". Check Assets/Scripts and Console."); return classes[0];
    }
    static void Contract(Type owner, string name, Type type)
    {
        FieldInfo f = owner.GetField(name, Fields);
        Need(f != null && !f.IsStatic && !f.IsInitOnly && type.IsAssignableFrom(f.FieldType) && (f.IsPublic || Attribute.IsDefined(f, typeof(SerializeField))) && !Attribute.IsDefined(f, typeof(NonSerializedAttribute)), owner.Name + " lacks serialized V2 field " + name + " (" + type.Name + ").");
    }
    static SerializedProperty Prop(Component component, string field, SerializedPropertyType kind)
    {
        var so = new SerializedObject(component); var p = so.FindProperty(field);
        Need(p != null && p.propertyType == kind, component.GetType().Name + " missing serialized field " + field + " (" + kind + ")."); return p;
    }
    static Object Ref(Component c, string field) { return Prop(c,field,SerializedPropertyType.ObjectReference).objectReferenceValue; }
    static void Modify(Component c, Action<SerializedObject> change)
    {
        Undo.RecordObject(c, "Wire HW03 advanced"); var so = new SerializedObject(c); so.Update(); change(so);
        so.ApplyModifiedProperties(); Mark(c);
    }
    static SerializedProperty Field(SerializedObject so, string field, SerializedPropertyType kind)
    {
        var p = so.FindProperty(field); Need(p != null && p.propertyType == kind, so.targetObject.GetType().Name + " missing " + field); return p;
    }
    static void Put(SerializedObject so, string field, Object value)
    {
        var p = Field(so,field,SerializedPropertyType.ObjectReference); p.objectReferenceValue = value;
        Need(p.objectReferenceValue == value, "Wrong reference type for " + field + ".");
    }
    static void Bind(Component c, string field, Object obj) { Modify(c, so => Put(so,field,obj)); Need(Ref(c,field)==obj,"Reference verification failed: "+field); }
    static void Int(SerializedObject so,string f,int v) { Field(so,f,SerializedPropertyType.Integer).intValue=v; }
    static string FindPath(string name, string filter, string segment, bool optional=false)
    {
        var matches = AssetDatabase.FindAssets(filter,new[]{"Assets"}).Select(AssetDatabase.GUIDToAssetPath).Distinct()
            .Where(p=>Norm(Path.GetFileNameWithoutExtension(p))==Norm(name) && (segment==null || p.Split('/').Any(s=>Norm(s)==Norm(segment))))
            .Where(p=>!p.Split('/').Any(s=>s.StartsWith("HW03_Auto",StringComparison.OrdinalIgnoreCase))).ToArray();
        Need(matches.Length<=1,"Ambiguous original asset: "+name+" ("+string.Join(", ",matches)+")");
        if(matches.Length==0){ Need(optional,"Missing original asset: "+name+" in "+segment); return null; } return matches[0];
    }
    static Sprite SingleSprite(string name,string segment,bool optional=false)
    {
        string path=FindPath(name,"t:Texture2D",segment,optional); if(path==null)return null;
        var sprites=AssetDatabase.LoadAllAssetsAtPath(path).OfType<Sprite>().ToArray();
        if(sprites.Length!=1){ if(optional)return null; throw new InvalidOperationException(name+": expected one imported sprite (do not re-slice character sheets)."); }
        return sprites[0];
    }
    static Sprite NamedSprite(Sprite[] sprites,string name)
    { return One(sprites.Where(s=>Norm(s.name)==Norm(name)),"sprite "+name); }
    static Sprite[] Sheet(string name) { return AssetDatabase.LoadAllAssetsAtPath(FindPath(name,"t:Texture2D","Characters")).OfType<Sprite>().ToArray(); }
    static AudioClip Sound(string name,bool optional=false)
    { var path=FindPath(name,"t:AudioClip","Audio",optional); if(path==null)return null; var clip=AssetDatabase.LoadAssetAtPath<AudioClip>(path); Need(clip!=null,"Cannot load audio "+name); return clip; }
    static void HasParameters(AnimatorController ctrl, params (string name, AnimatorControllerParameterType type)[] expected)
    { foreach(var p in expected) Need(ctrl.parameters.Any(q=>q.name==p.name && q.type==p.type),ctrl.name+" missing parameter "+p.name); }
    static void NoScripts(Scene scene,params string[] names)
    { foreach(string n in names) Need(Scripts(scene,n).Length==0,n+" already exists. Untick its module rather than generating duplicates."); }
    static void NoObject(Scene scene,string name)
    { Need(!InScene<Transform>(scene).Any(t=>t.name==name),name+" already exists. Untick that module or keep your existing setup."); }
    static bool Identity(Transform t) { return t.localPosition.sqrMagnitude<.000001f && Quaternion.Angle(t.localRotation,Quaternion.identity)<.01f && (t.localScale-Vector3.one).sqrMagnitude<.000001f; }
    static Rect BoundsRect(Bounds b) { return Rect.MinMaxRect(b.min.x,b.min.y,b.max.x,b.max.y); }
    static Rect Area(Vector2 p,Vector2 size) { return new Rect(p-size*.5f,size); }
    static Rect Expand(Rect a,float v) { return Rect.MinMaxRect(a.xMin-v,a.yMin-v,a.xMax+v,a.yMax+v); }
    static Rect Union(Rect a,Rect b) { return Rect.MinMaxRect(Mathf.Min(a.xMin,b.xMin),Mathf.Min(a.yMin,b.yMin),Mathf.Max(a.xMax,b.xMax),Mathf.Max(a.yMax,b.yMax)); }
    static Vector2 SizeFor(Sprite sprite,float maxW,float maxH)
    { var b=sprite.bounds.size; Need(b.x>0 && b.y>0,"Invalid sprite bounds: "+sprite.name); float s=Mathf.Min(maxW/b.x,maxH/b.y); return new Vector2(b.x*s,b.y*s); }
    static Rect SpriteArea(Sprite s,Vector2 pos,float w,float h)
    { var size=SizeFor(s,w,h); float scale=size.x/s.bounds.size.x; return Area(pos+(Vector2)s.bounds.center*scale,size); }
    static Rect Patrol(Component robot)
    {
        var col=robot.GetComponent<BoxCollider2D>(); Need(col!=null,"Robot missing BoxCollider2D."); var box=BoundsRect(col.bounds);
        var so=new SerializedObject(robot); float speed=Field(so,"speed",SerializedPropertyType.Float).floatValue, t=Field(so,"changeTime",SerializedPropertyType.Float).floatValue;
        bool v=Field(so,"vertical",SerializedPropertyType.Boolean).boolValue; Need(speed>0 && t>0 && !float.IsInfinity(speed*t) && speed*t<=56,"Invalid robot patrol settings (distance must be finite and <=56 units).");
        var end=box; end.position+= (v?Vector2.up:Vector2.right)*speed*t; return Expand(Union(box,end),PatrolPadding);
    }
    static void SafeArea(Plan p,string label,Rect a,bool avoidPatrol=true)
    {
        Need(!float.IsNaN(a.xMin)&&!float.IsNaN(a.yMin)&&a.xMin>=-14&&a.xMax<=14&&a.yMin>=-9&&a.yMax<=9,label+" outside map bounds.");
        for(int y=Mathf.FloorToInt(a.yMin);y<=Mathf.CeilToInt(a.yMax)-1;y++) for(int x=Mathf.FloorToInt(a.xMin);x<=Mathf.CeilToInt(a.xMax)-1;x++)
        { var cell=new Vector3Int(x,y,0); Need(p.Ground.HasTile(cell),label+" outside Ground."); Need(!p.Water.HasTile(cell),label+" overlaps Water cell "+cell); }
        foreach(var c in InScene<Collider2D>(p.Scene).Where(c=>c.enabled&&c.gameObject.activeInHierarchy))
        {
            // Tilemaps checked by cells, not the potentially oversized composite AABB.
            if(c.gameObject==p.Water.gameObject||c.gameObject==p.Ground.gameObject)continue;
            if(a.Overlaps(BoundsRect(c.bounds))) throw new InvalidOperationException(label+" overlaps collider: "+c.name+". Move its position in the window or inspect the existing collider.");
        }
        if(avoidPatrol) foreach(var r in p.Robots) Need(!a.Overlaps(Patrol(r)),label+" overlaps patrol of "+r.name+". Choose another position.");
    }
    static void CheckAnimator(Component script,AnimatorController expected,bool newRobot)
    {
        var all=script.GetComponents<Animator>(); Need(all.Length<=1,script.name+" has duplicate Animators.");
        var existing=all.FirstOrDefault();
        if(existing!=null && existing.runtimeAnimatorController!=null)
            Need(!newRobot && existing.runtimeAnimatorController==expected,script.name+" already has a controller. Untick its animation module to preserve it.");
        var wired=Ref(script,"animator"); Need(wired==null||wired==existing,script.name+" animator references a different object. Fix it manually first.");
        Need(script.GetComponent<SpriteRenderer>()!=null,script.name+" needs SpriteRenderer on the same root.");
    }
    Plan Validate()
    {
        Need(!EditorApplication.isPlayingOrWillChangePlaymode&&!EditorApplication.isCompiling,"Stop Play Mode and wait for compilation.");
        Need(PrefabStageUtility.GetCurrentPrefabStage()==null,"Exit Prefab Mode first.");
        Need(rubyAnimation||robotAnimation||cameraSetup||hud||audio||mission||npc,"Select at least one module.");
        Need(GraphicsSettings.currentRenderPipeline==null,"Expected Built-in Render Pipeline. Do not switch pipelines automatically.");
        var scene=SceneManager.GetActiveScene(); Need(scene.IsValid()&&scene.isLoaded&&scene.name=="MainScene"&&!string.IsNullOrEmpty(scene.path),"Open and save MainScene first.");
        var p=new Plan{Scene=scene};
        p.RubyCode=One(Scripts(scene,"RubyController"),"RubyController"); p.Ruby=p.RubyCode.gameObject;
        Need(p.Ruby.name=="Ruby"&&IsActive(p.RubyCode),"Expected active Ruby with RubyController.");
        var rb=p.Ruby.GetComponent<Rigidbody2D>(); var rbox=p.Ruby.GetComponent<BoxCollider2D>();
        Need(rb!=null&&rb.bodyType==RigidbodyType2D.Dynamic&&rb.simulated&&rb.gravityScale==0&&rb.freezeRotation&&rb.sleepMode==RigidbodySleepMode2D.NeverSleep&&rbox!=null&&rbox.enabled&&!rbox.isTrigger,"Ruby physics not ready: Dynamic, gravity 0, freeze Z, Never Sleep, solid BoxCollider2D.");
        p.Robots=Scripts(scene,"EnemyController"); p.Health=Scripts(scene,"HealthCollectible"); p.Hazards=Scripts(scene,"DamageZone");
        Need(p.Robots.Length==2&&p.Robots.All(IsActive)&&p.Health.Length==3&&p.Health.All(IsActive)&&p.Hazards.Length==1&&p.Hazards.All(IsActive),"Finish core first: expected 2 active robots, 3 health items, 1 damage zone.");
        foreach(var c in p.Health.Concat(p.Hazards)) { var b=c.GetComponent<BoxCollider2D>(); Need(b!=null&&b.enabled&&b.isTrigger,c.name+" needs enabled trigger BoxCollider2D."); }
        foreach(var r in p.Robots) { var b=r.GetComponent<BoxCollider2D>(); var body=r.GetComponent<Rigidbody2D>(); Need(b!=null&&b.enabled&&!b.isTrigger&&body!=null&&body.simulated&&body.bodyType==RigidbodyType2D.Dynamic&&body.gravityScale==0&&body.freezeRotation,r.name+" physics not ready."); }
        Need(p.Robots.Count(r=>Prop(r,"vertical",SerializedPropertyType.Boolean).boolValue)==1,"Expected one horizontal and one vertical robot.");
        p.Camera=One(InScene<Camera>(scene).Where(c=>c.name=="Main Camera"),"Main Camera"); Need(IsActive(p.Camera)&&p.Camera.CompareTag("MainCamera"),"Main Camera must be active and tagged MainCamera.");
        p.Ground=One(InScene<Tilemap>(scene).Where(t=>t.name=="Ground"),"Ground Tilemap"); p.Water=One(InScene<Tilemap>(scene).Where(t=>t.name=="Water"),"Water Tilemap");
        var parent=p.Ground.transform.parent; var grid=parent==null?null:parent.GetComponent<Grid>();
        Need(grid!=null&&parent==p.Water.transform.parent&&parent.parent==null&&Identity(parent)&&Identity(p.Ground.transform)&&Identity(p.Water.transform)&&grid.cellLayout==GridLayout.CellLayout.Rectangle&&grid.cellSwizzle==GridLayout.CellSwizzle.XYZ&&Mathf.Abs(grid.cellSize.x-1)<.001f&&Mathf.Abs(grid.cellSize.y-1)<.001f&&grid.cellGap.sqrMagnitude<.000001f,"Expected V2 Grid at origin, cell 1x1, Ground/Water identity transforms.");
        Need(p.Ground.gameObject.activeInHierarchy&&p.Water.gameObject.activeInHierarchy&&p.Ground.GetComponent<Collider2D>()==null,"Ground/Water must be active, Ground must have no collider.");
        for(int y=-9;y<=8;y++)for(int x=-14;x<=13;x++)Need(p.Ground.HasTile(new Vector3Int(x,y,0)),"Ground incomplete at "+x+","+y);
        var wc=p.Water.GetComponent<CompositeCollider2D>(); var wb=p.Water.GetComponent<Rigidbody2D>(); var wt=p.Water.GetComponent<TilemapCollider2D>();
        Need(wc!=null&&wc.enabled&&!wc.isTrigger&&wb!=null&&wb.simulated&&wb.bodyType==RigidbodyType2D.Static&&wt!=null&&wt.enabled,"Water physics not ready. Run map setup and test first.");
        for(int y=2;y<=6;y++)for(int x=4;x<=10;x++)Need(p.Water.HasTile(new Vector3Int(x,y,0)),"V2 pond incomplete.");
        if(rubyAnimation)
        {
            p.RubyController=AssetDatabase.LoadAssetAtPath<AnimatorController>("Assets/Art/Animations/Ruby.controller");
            Need(p.RubyController!=null,"Missing original Assets/Art/Animations/Ruby.controller.");
            HasParameters(p.RubyController,("Look X",AnimatorControllerParameterType.Float),("Look Y",AnimatorControllerParameterType.Float),("Speed",AnimatorControllerParameterType.Float),("Hit",AnimatorControllerParameterType.Trigger));
            CheckAnimator(p.RubyCode,p.RubyController,false);
        }
        if(robotAnimation)
        {
            var sprites=Sheet("MrClockworkSheet"); var idle=NamedSprite(sprites,"MrClockworkIdleDown");
            p.RobotFrames=new[]{"Sides","Up","Down"}.Select(d=>Enumerable.Range(1,4).Select(i=>NamedSprite(sprites,"MrClockworkWalk"+d+i)).ToArray()).ToArray();
            foreach(var r in p.Robots)
            {
                CheckAnimator(r,null,true); var sr=r.GetComponent<SpriteRenderer>();
                Need(sr.sprite!=null&&AssetDatabase.GetAssetPath(sr.sprite)==AssetDatabase.GetAssetPath(idle),r.name+" is not using the original MrClockworkSheet. Do not re-slice.");
                if(Mathf.Abs(sr.sprite.pixelsPerUnit-150)>.01f)p.Warnings.Add(r.name+" PPU differs from 150; keep current PPU/scale and test animation/collider.");
            }
            Need(p.RobotFrames.SelectMany(a=>a).All(s=>Mathf.Abs(s.pixelsPerUnit-idle.pixelsPerUnit)<.01f),"Robot animation frames have inconsistent PPU.");
        }
        if(cameraSetup)
        {
            p.CameraCode=One(Scripts(scene,"CameraFollow"),"CameraFollow"); Need(p.CameraCode.gameObject==p.Camera.gameObject&&IsActive(p.CameraCode),"CameraFollow must be enabled on Main Camera.");
            Prop(p.CameraCode,"target",SerializedPropertyType.ObjectReference); Prop(p.CameraCode,"clampToMap",SerializedPropertyType.Boolean); Prop(p.CameraCode,"mapMin",SerializedPropertyType.Vector2); Prop(p.CameraCode,"mapMax",SerializedPropertyType.Vector2);
        }
        if(hud||mission||npc)
        {
            p.Font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); Need(p.Font!=null,"Built-in LegacyRuntime.ttf unavailable. Check Unity UGUI package.");
            var own=InScene<Canvas>(scene).Where(c=>c.name==CanvasName).ToArray(); Need(own.Length<=1,"Duplicate "+CanvasName);
            if(own.Length==1){p.Canvas=own[0];Need(IsActive(p.Canvas)&&p.Canvas.transform.parent==null&&p.Canvas.renderMode==RenderMode.ScreenSpaceOverlay&&p.Canvas.GetComponent<CanvasScaler>()!=null,"Existing advanced Canvas is not a valid active root overlay.");}
            else NoObject(scene,CanvasName);
            if(InScene<Canvas>(scene).Any(c=>c!=p.Canvas&&c.gameObject.activeInHierarchy))p.Warnings.Add("Other Canvas exists; inspect overlapping HUDs. Existing Canvas is not modified.");
        }
        if(hud)
        {
            NoScripts(scene,"HealthHUD"); NoObject(scene,"HealthHUD"); p.HUDType=RuntimeType("HealthHUD");
            Contract(p.HUDType,"ruby",p.RubyCode.GetType()); Contract(p.HUDType,"fill",typeof(Image)); Contract(p.HUDType,"valueText",typeof(Text));
            p.Frame=SingleSprite("UIHealthFrame","UI"); p.Fill=SingleSprite("UIHealthBar","UI"); p.Portrait=SingleSprite("CharacterPortrait","UI",true);
            if(p.Portrait==null)p.Warnings.Add("CharacterPortrait missing; HUD will have no portrait.");
        }
        if(audio)
        {
            NoObject(scene,"Music");
            p.Music=Sound("2D MUSIC LOOP"); p.Hit=Sound("Player Hit"); p.Collect=Sound("Collectable");
            Prop(p.RubyCode,"sfx",SerializedPropertyType.ObjectReference); Prop(p.RubyCode,"playerHit",SerializedPropertyType.ObjectReference); Prop(p.RubyCode,"collectSound",SerializedPropertyType.ObjectReference);
            Need(Ref(p.RubyCode,"sfx")==null&&Ref(p.RubyCode,"playerHit")==null&&Ref(p.RubyCode,"collectSound")==null,"Ruby SFX already wired. Untick E to keep existing audio.");
            var listeners=InScene<AudioListener>(scene).Where(IsActive).ToArray(); Need(listeners.Length<=1&&(listeners.Length==0||listeners[0].gameObject==p.Camera.gameObject),"Resolve duplicate AudioListeners first; listener belongs on Main Camera.");
            Need(p.Camera.GetComponents<AudioListener>().Length<=1,"Duplicate AudioListener on Main Camera.");
        }
        var existing=Scripts(scene,"GameSession"); Need(existing.Length<=1,"Duplicate GameSession."); p.ExistingSession=existing.FirstOrDefault();
        if(p.ExistingSession!=null)Need(IsActive(p.ExistingSession)&&Ref(p.ExistingSession,"ruby")==p.RubyCode,"Existing GameSession is disabled or references another Ruby.");
        if(npc && p.ExistingSession!=null)Need(Prop(p.ExistingSession,"requiredGears",SerializedPropertyType.Integer).intValue==3,"Existing GameSession does not use the three-gear mission; adapt dialogue manually.");
        // Only internal physics state is synchronized here; no scene/asset writes during CHECK.
        Physics2D.SyncTransforms();
        foreach(var r in p.Robots)
        {
            var path=Patrol(r);
            Need(path.width>0&&path.height>0,"Invalid patrol bounds: "+r.name);
            if(path.xMin<-14||path.xMax>14||path.yMin<-9||path.yMax>9)p.Warnings.Add(r.name+" patrol extends beyond map bounds. Fix core patrol before Play.");
            var blocks=InScene<Collider2D>(scene).Where(c=>c.enabled&&c.gameObject.activeInHierarchy&&!c.isTrigger&&c.gameObject!=r.gameObject&&c.gameObject!=p.Ruby&&c.gameObject!=p.Water.gameObject&&c.gameObject!=p.Ground.gameObject&&path.Overlaps(BoundsRect(c.bounds))).Select(c=>c.name).Distinct().ToArray();
            if(blocks.Length>0)p.Warnings.Add(r.name+" patrol may overlap solid collider(s): "+string.Join(", ",blocks)+". Verify or adjust core patrol.");
            for(int y=Mathf.FloorToInt(path.yMin);y<Mathf.CeilToInt(path.yMax);y++)for(int x=Mathf.FloorToInt(path.xMin);x<Mathf.CeilToInt(path.xMax);x++)
                if(p.Water.HasTile(new Vector3Int(x,y,0))) { if(!p.Warnings.Contains(r.name+" patrol crosses Water."))p.Warnings.Add(r.name+" patrol crosses Water."); }
        }
        var reserved=new List<Rect>();
        if(mission)
        {
            NoScripts(scene,"GameSession","GearCollectible","ExitGate","NPCDialogue");
            foreach(var n in new[]{"GameSession","MissionGears","ExitGate","ResultPanel","GearText","StatusText"})NoObject(scene,n);
            p.SessionType=RuntimeType("GameSession");p.GearType=RuntimeType("GearCollectible");p.ExitType=RuntimeType("ExitGate");
            Contract(p.SessionType,"ruby",p.RubyCode.GetType()); Contract(p.SessionType,"requiredGears",typeof(int)); Contract(p.SessionType,"gearText",typeof(Text)); Contract(p.SessionType,"resultPanel",typeof(GameObject)); Contract(p.SessionType,"resultText",typeof(Text)); Contract(p.SessionType,"statusText",typeof(Text)); Contract(p.SessionType,"sfx",typeof(AudioSource)); Contract(p.SessionType,"questComplete",typeof(AudioClip));
            Contract(p.GearType,"session",p.SessionType); Contract(p.ExitType,"session",p.SessionType);
            p.Gear=SingleSprite("CogBullet","VFX",true)??SingleSprite("CollectibleAmmo","VFX");
            p.Quest=Sound("Quest Complete",true); if(p.Quest==null)p.Warnings.Add("Quest Complete audio missing; win screen still works.");
            foreach(var point in new[]{gearA,gearB,gearC}){var a=Expand(SpriteArea(p.Gear,point,.65f,.65f),.08f);SafeArea(p,"Gear at "+point,a);reserved.Add(a);}
            var gate=Area(exitPosition,new Vector2(1.15f,1.15f)); SafeArea(p,"Exit",gate);reserved.Add(gate);
            for(int i=0;i<reserved.Count;i++)for(int j=i+1;j<reserved.Count;j++)Need(!reserved[i].Overlaps(reserved[j]),"Mission objects overlap. Adjust positions.");
            p.Warnings.Add("F enables Game Over and puts MainScene first in the ACTIVE Build Profile scene list; other scenes are retained. R reloads it.");
            if(!audio && p.Quest!=null && !InScene<AudioListener>(scene).Any(IsActive))p.Warnings.Add("Quest sound exists, but there is no active AudioListener. Select E or enable the Main Camera listener.");
        }
        if(npc)
        {
            NoScripts(scene,"NPCDialogue"); NoObject(scene,"Jambi"); NoObject(scene,"DialoguePanel");
            p.NPCType=RuntimeType("NPCDialogue");Contract(p.NPCType,"panel",typeof(GameObject));Contract(p.NPCType,"session",(mission?p.SessionType:p.ExistingSession!=null?p.ExistingSession.GetType():RuntimeType("GameSession")));
            p.Jambi=NamedSprite(Sheet("JambiSheet"),"JambiIdle1"); p.Dialogue=SingleSprite("UIDialogueBox","UI",true);p.NPCPortrait=SingleSprite("NPCPortrait","UI",true);
            if(p.Dialogue==null||p.NPCPortrait==null)p.Warnings.Add("Dialogue background/portrait missing; using readable solid panel or omitting portrait.");
            // NPC has no solid collider; only its visible body and trigger center must be accessible.
            var a=Expand(SpriteArea(p.Jambi,npcPosition,1.2f,1.5f),.03f);SafeArea(p,"Jambi",a); foreach(var r in reserved)Need(!a.Overlaps(r),"Jambi overlaps a mission object.");
        }
        return p;
    }
    void Check()
    {
        try {var p=Validate();status="Preflight PASSED. No scene edits.\n"+string.Join("\n",p.Warnings);statusType=p.Warnings.Count>0?MessageType.Warning:MessageType.Info;Debug.Log("[Ruby HW03] "+status);}
        catch(Exception e){status=e.Message;statusType=MessageType.Error;Debug.LogWarning("[Ruby HW03] "+status);}
    }
    static void EnsureFolder(string path)
    {
        if(AssetDatabase.IsValidFolder(path))return;int i=path.LastIndexOf('/');Need(i>0,"Invalid folder "+path);EnsureFolder(path.Substring(0,i));
        Need(!string.IsNullOrEmpty(AssetDatabase.CreateFolder(path.Substring(0,i),path.Substring(i+1))),"Cannot create "+path);
    }
    static string FreshFolder()
    {
        string p=OutputBase;int n=2;while(AssetDatabase.IsValidFolder(p)||AssetDatabase.LoadMainAssetAtPath(p)!=null||Directory.Exists(p)||File.Exists(p))p=OutputBase+"_"+n++;EnsureFolder(p);return p;
    }
    static T Add<T>(GameObject go) where T:Component {return Undo.AddComponent<T>(go);}
    static Component Add(GameObject go,Type t) {var c=Undo.AddComponent(go,t);Need(c!=null,"Cannot add "+t.Name);return c;}
    static GameObject Root(Scene scene,string name)
    {var go=new GameObject(name);SceneManager.MoveGameObjectToScene(go,scene);Undo.RegisterCreatedObjectUndo(go,"Create "+name);return go;}
    static GameObject Child(Transform parent,string name)
    {var go=new GameObject(name);go.transform.SetParent(parent,false);Undo.RegisterCreatedObjectUndo(go,"Create "+name);return go;}
    static void Mark(Object obj)
    {if(PrefabUtility.IsPartOfPrefabInstance(obj))PrefabUtility.RecordPrefabInstancePropertyModifications(obj);EditorUtility.SetDirty(obj);}
    static void SetupAnimator(Component code,RuntimeAnimatorController ctrl)
    {
        var a=code.GetComponent<Animator>();if(a==null)a=Add<Animator>(code.gameObject);
        Undo.RecordObject(a,"Configure animator");a.runtimeAnimatorController=ctrl;a.applyRootMotion=false;a.updateMode=AnimatorUpdateMode.Normal;a.cullingMode=AnimatorCullingMode.AlwaysAnimate;a.enabled=true;Mark(a);
        Bind(code,"animator",a);Need(a.runtimeAnimatorController==ctrl&&!a.applyRootMotion,"Animator setup verification failed.");
    }
    static AnimationClip MakeClip(string folder,string name,Sprite[] frames,bool flip)
    {
        var clip=new AnimationClip{name=name,frameRate=4};
        // At 4 samples/s, four frames occupy one second. Add closing first frame at t=1.
        var keys=new ObjectReferenceKeyframe[5];for(int i=0;i<5;i++)keys[i]=new ObjectReferenceKeyframe{time=i/4f,value=frames[i%4]};
        var binding=EditorCurveBinding.PPtrCurve("",typeof(SpriteRenderer),"m_Sprite");AnimationUtility.SetObjectReferenceCurve(clip,binding,keys);
        var flipCurve=AnimationCurve.Constant(0,1,flip?1:0);AnimationUtility.SetEditorCurve(clip,EditorCurveBinding.FloatCurve("",typeof(SpriteRenderer),"m_FlipX"),flipCurve);
        var settings=AnimationUtility.GetAnimationClipSettings(clip);settings.loopTime=true;AnimationUtility.SetAnimationClipSettings(clip,settings);
        AssetDatabase.CreateAsset(clip,folder+"/"+name+".anim");
        Need(Mathf.Abs(clip.frameRate-4)<.001f&&AnimationUtility.GetAnimationClipSettings(clip).loopTime&&Mathf.Abs(clip.length-1)<.02f,"Invalid clip settings for "+name);
        Need(AnimationUtility.GetObjectReferenceCurve(clip,binding).Length==5,"Sprite curve verification failed for "+name);
        var flipBinding=AnimationUtility.GetCurveBindings(clip).FirstOrDefault(b=>b.path==""&&b.type==typeof(SpriteRenderer)&&b.propertyName=="m_FlipX");Need(flipBinding.propertyName=="m_FlipX","Flip binding missing for "+name);
        var curve=AnimationUtility.GetEditorCurve(clip,flipBinding);Need(curve!=null&&Mathf.Abs(curve.Evaluate(.5f)-(flip?1:0))<.001f,"Flip curve verification failed for "+name);
        return clip;
    }
    static AnimatorController MakeRobotController(Plan p,string folder)
    {
        string path=folder+"/RobotAnimation";EnsureFolder(path);
        var left=MakeClip(path,"RobotLeft",p.RobotFrames[0],false);var right=MakeClip(path,"RobotRight",p.RobotFrames[0],true);
        var up=MakeClip(path,"RobotUp",p.RobotFrames[1],false);var down=MakeClip(path,"RobotDown",p.RobotFrames[2],false);
        var ctrl=AnimatorController.CreateAnimatorControllerAtPath(path+"/Robot.controller");Need(ctrl!=null,"Could not create Robot.controller");
        ctrl.AddParameter("Move X",AnimatorControllerParameterType.Float);ctrl.AddParameter("Move Y",AnimatorControllerParameterType.Float);
        var parameters=ctrl.parameters;foreach(var param in parameters)if(param.name=="Move Y")param.defaultFloat=-1f;ctrl.parameters=parameters;
        BlendTree tree;var state=ctrl.CreateBlendTreeInController("Walk",out tree);Need(state!=null&&tree!=null,"Could not create Robot Blend Tree");
        tree.name="Directional walk";tree.blendType=BlendTreeType.SimpleDirectional2D;tree.blendParameter="Move X";tree.blendParameterY="Move Y";tree.useAutomaticThresholds=false;
        tree.AddChild(left,new Vector2(-.5f,0));tree.AddChild(right,new Vector2(.5f,0));tree.AddChild(up,new Vector2(0,.5f));tree.AddChild(down,new Vector2(0,-.5f));
        ctrl.layers[0].stateMachine.defaultState=state;state.writeDefaultValues=true;EditorUtility.SetDirty(tree);EditorUtility.SetDirty(state);EditorUtility.SetDirty(ctrl.layers[0].stateMachine);EditorUtility.SetDirty(ctrl);
        HasParameters(ctrl,("Move X",AnimatorControllerParameterType.Float),("Move Y",AnimatorControllerParameterType.Float));
        var children=tree.children;Need(children.Length==4&&children.Select(c=>c.motion).Distinct().Count()==4&&tree.blendType==BlendTreeType.SimpleDirectional2D&&tree.blendParameter=="Move X"&&tree.blendParameterY=="Move Y"&&children.Any(c=>c.motion==left&&c.position==new Vector2(-.5f,0))&&children.Any(c=>c.motion==right&&c.position==new Vector2(.5f,0))&&children.Any(c=>c.motion==up&&c.position==new Vector2(0,.5f))&&children.Any(c=>c.motion==down&&c.position==new Vector2(0,-.5f)),"Robot Blend Tree verification failed.");
        return ctrl;
    }
    static void SyncCamera(Plan p)
    {
        var cam=p.Camera;Undo.RecordObjects(new Object[]{cam,cam.transform},"Sync CameraFollow");cam.orthographic=true;cam.orthographicSize=5;cam.transform.rotation=Quaternion.identity;
        float half=5*Mathf.Max(.01f,cam.aspect);var pos=p.Ruby.transform.position;cam.transform.position=new Vector3(half>=14?0:Mathf.Clamp(pos.x,-14+half,14-half),Mathf.Clamp(pos.y,-4,4),-10);
        Mark(cam);Mark(cam.transform);Modify(p.CameraCode,so=>{Put(so,"target",p.Ruby.transform);Field(so,"clampToMap",SerializedPropertyType.Boolean).boolValue=true;Field(so,"mapMin",SerializedPropertyType.Vector2).vector2Value=new Vector2(-14,-9);Field(so,"mapMax",SerializedPropertyType.Vector2).vector2Value=new Vector2(14,9);});
        var rb=p.Ruby.GetComponent<Rigidbody2D>();Undo.RecordObject(rb,"Interpolate Ruby");rb.interpolation=RigidbodyInterpolation2D.Interpolate;Mark(rb);
        Need(Ref(p.CameraCode,"target")==p.Ruby.transform&&Prop(p.CameraCode,"clampToMap",SerializedPropertyType.Boolean).boolValue,"Camera wiring failed.");
    }
    static AudioSource Source(GameObject go,AudioClip clip,bool music,float volume)
    {
        // Dedicated source; don't reuse/overwrite an unrelated existing AudioSource.
        var src=Add<AudioSource>(go);Undo.RecordObject(src,"Configure audio source");src.clip=clip;src.loop=music;src.playOnAwake=music;src.spatialBlend=0;src.volume=volume;src.enabled=true;Mark(src);return src;
    }
    static void SetupAudio(Plan p)
    {
        var listener=p.Camera.GetComponent<AudioListener>();if(listener==null)listener=Add<AudioListener>(p.Camera.gameObject);Undo.RecordObject(listener,"Enable listener");listener.enabled=true;Mark(listener);
        var music=Root(p.Scene,"Music");Source(music,p.Music,true,.28f);var sfx=Source(p.Ruby,null,false,.6f);
        Modify(p.RubyCode,so=>{Put(so,"sfx",sfx);Put(so,"playerHit",p.Hit);Put(so,"collectSound",p.Collect);});
        Need(Ref(p.RubyCode,"sfx")==sfx&&Ref(p.RubyCode,"playerHit")==p.Hit&&Ref(p.RubyCode,"collectSound")==p.Collect,"Ruby audio wiring failed.");
    }
    static Canvas MakeCanvas(Plan p)
    {
        if(p.Canvas!=null)return p.Canvas;
        var go=new GameObject(CanvasName,typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler));SceneManager.MoveGameObjectToScene(go,p.Scene);Undo.RegisterCreatedObjectUndo(go,"Create advanced canvas");
        var c=go.GetComponent<Canvas>();Undo.RecordObject(c,"Configure Canvas");c.renderMode=RenderMode.ScreenSpaceOverlay;c.sortingOrder=100;
        var s=go.GetComponent<CanvasScaler>();Undo.RecordObject(s,"Configure CanvasScaler");s.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;s.referenceResolution=new Vector2(1280,720);s.screenMatchMode=CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;s.matchWidthOrHeight=.5f;
        // No raycast input: keyboard controls only, no EventSystem required.
        return c;
    }
    static RectTransform UI(Transform parent,string name,Vector2 anchor,Vector2 pivot,Vector2 pos,Vector2 size)
    {
        var go=new GameObject(name,typeof(RectTransform));var rt=(RectTransform)go.transform;rt.SetParent(parent,false);rt.anchorMin=rt.anchorMax=anchor;rt.pivot=pivot;rt.anchoredPosition=pos;rt.sizeDelta=size;rt.localScale=Vector3.one;Undo.RegisterCreatedObjectUndo(go,"Create "+name);return rt;
    }
    static void Stretch(RectTransform rt,Vector2 min,Vector2 max,Vector2 offMin,Vector2 offMax)
    {Undo.RecordObject(rt,"Layout "+rt.name);rt.anchorMin=min;rt.anchorMax=max;rt.offsetMin=offMin;rt.offsetMax=offMax;}
    static Image ImageAt(RectTransform r,Sprite sprite,Color color,bool preserve=false)
    {var img=Add<Image>(r.gameObject);Undo.RecordObject(img,"Configure UI Image");img.sprite=sprite;img.color=color;img.type=Image.Type.Simple;img.preserveAspect=preserve;img.raycastTarget=false;return img;}
    static Text Label(Transform parent,string name,Font font,string message,int size,Color color,TextAnchor align,Vector2 anchor,Vector2 pivot,Vector2 pos,Vector2 dimensions,bool bold=false)
    {
        var rt=UI(parent,name,anchor,pivot,pos,dimensions);var text=Add<Text>(rt.gameObject);Undo.RecordObject(text,"Configure UI Text");text.font=font;text.fontSize=size;text.fontStyle=bold?FontStyle.Bold:FontStyle.Normal;text.text=message;text.color=color;text.alignment=align;text.raycastTarget=false;text.horizontalOverflow=HorizontalWrapMode.Wrap;text.verticalOverflow=VerticalWrapMode.Truncate;
        return text;
    }
    static void SetupHUD(Plan p,Canvas canvas)
    {
        var rt=UI(canvas.transform,"HealthHUD",new Vector2(0,1),new Vector2(0,1),new Vector2(24,-24),new Vector2(340,86));ImageAt(rt,null,Ink);
        float x=p.Portrait!=null?82:14;
        if(p.Portrait!=null)ImageAt(UI(rt,"RubyPortrait",new Vector2(0,.5f),new Vector2(0,.5f),new Vector2(8,0),new Vector2(66,66)),p.Portrait,Color.white,true);
        Label(rt,"HealthLabel",p.Font,"RUBY  /  HEALTH",16,Gold,TextAnchor.MiddleLeft,new Vector2(0,1),new Vector2(0,1),new Vector2(x,-5),new Vector2(220,24),true);
        var frame=UI(rt,"Frame",new Vector2(0,.5f),new Vector2(0,.5f),new Vector2(x,-7),new Vector2(340-x-14,32));ImageAt(frame,p.Frame,Color.white);
        var fillRT=UI(frame,"Fill",new Vector2(.5f,.5f),new Vector2(.5f,.5f),Vector2.zero,Vector2.zero);Stretch(fillRT,new Vector2(.08f,.20f),new Vector2(.92f,.80f),Vector2.zero,Vector2.zero);
        var fill=ImageAt(fillRT,p.Fill,Color.white);fill.type=Image.Type.Filled;fill.fillMethod=Image.FillMethod.Horizontal;fill.fillOrigin=(int)Image.OriginHorizontal.Left;fill.fillAmount=1;
        var max=Prop(p.RubyCode,"maxHealth",SerializedPropertyType.Integer).intValue;
        var hp=Label(rt,"HealthValue",p.Font,max+"/"+max,17,Cream,TextAnchor.MiddleRight,new Vector2(1,0),new Vector2(1,0),new Vector2(-14,3),new Vector2(90,20),true);
        var script=Add(rt.gameObject,p.HUDType);Modify(script,so=>{Put(so,"ruby",p.RubyCode);Put(so,"fill",fill);Put(so,"valueText",hp);});
        Label(canvas.transform,"HW03_MoveHint",p.Font,"WASD / Arrows: Move",18,Cream,TextAnchor.MiddleLeft,Vector2.zero,Vector2.zero,new Vector2(24,12),new Vector2(300,32));
        Need(Ref(script,"ruby")==p.RubyCode&&Ref(script,"fill")==fill&&fill.type==Image.Type.Filled&&Ref(script,"valueText")==hp,"HUD wiring failed.");
    }
    static void WorldSprite(GameObject go,Sprite sprite,float w,float h,int order)
    {
        var sr=Add<SpriteRenderer>(go);Undo.RecordObject(sr,"Configure world sprite");sr.sprite=sprite;sr.sortingLayerName="Default";sr.sortingOrder=order;sr.spriteSortPoint=SpriteSortPoint.Pivot;
        var size=SizeFor(sprite,w,h);float scale=size.x/sprite.bounds.size.x;Undo.RecordObject(go.transform,"Scale sprite");go.transform.localScale=new Vector3(scale,scale,1);
    }
    static void Position(GameObject go,Vector2 p){Undo.RecordObject(go.transform,"Set position");go.transform.position=new Vector3(p.x,p.y,0);Mark(go.transform);}
    static Sprite ExitSprite(string folder)
    {
        // Original procedural marker, not a borrowed external graphic. Gold ring + arrow on teal.
        var tex=new Texture2D(64,64,TextureFormat.RGBA32,false);try
        {
            var pixels=new Color32[64*64];for(int y=0;y<64;y++)for(int x=0;x<64;x++)
            {
                float dx=x-31.5f,dy=y-31.5f,d=Mathf.Sqrt(dx*dx+dy*dy);Color c=Color.clear;
                if(d<29)c=new Color(.07f,.24f,.23f,.92f);if(d>=24&&d<=29)c=Gold;
                if((Mathf.Abs(dx)<4&&dy>-15&&dy<5)||(dy>=2&&dy<17&&Mathf.Abs(dx)<(17-dy)))c=Cream;
                pixels[y*64+x]=c;
            }
            tex.SetPixels32(pixels);tex.Apply();string path=folder+"/ExitMarker.png";File.WriteAllBytes(path,tex.EncodeToPNG());AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);
            var importer=AssetImporter.GetAtPath(path) as TextureImporter;Need(importer!=null,"Exit texture import failed.");importer.textureType=TextureImporterType.Sprite;importer.spriteImportMode=SpriteImportMode.Single;importer.spritePixelsPerUnit=64;importer.alphaIsTransparency=true;importer.mipmapEnabled=false;importer.textureCompression=TextureImporterCompression.Uncompressed;importer.SaveAndReimport();
            var sprite=AssetDatabase.LoadAllAssetsAtPath(path).OfType<Sprite>().SingleOrDefault();Need(sprite!=null,"Exit marker sprite missing.");return sprite;
        }
        finally{Object.DestroyImmediate(tex);}
    }
    static GameObject MakeWorldPrefab(Plan p,string folder,string name,Sprite sprite,Type code,float w,float h,int order,bool gate)
    {
        // Temporary object. No scene reference in prefab asset. Destroy immediately after save.
        var go=new GameObject(name);try
        {
            var sr=go.AddComponent<SpriteRenderer>();sr.sprite=sprite;sr.sortingLayerName="Default";sr.sortingOrder=order;sr.spriteSortPoint=SpriteSortPoint.Pivot;
            float scale=SizeFor(sprite,w,h).x/sprite.bounds.size.x;go.transform.localScale=new Vector3(scale,scale,1);
            var box=go.AddComponent<BoxCollider2D>();box.isTrigger=true;box.offset=sprite.bounds.center;box.size=gate?(Vector2)sprite.bounds.size:(Vector2)sprite.bounds.size*.95f;
            var script=go.AddComponent(code);Need(script!=null,"Cannot add "+code.Name);
            Need(Ref(script,"session")==null,"Prefab must not have scene session reference.");
            bool success;var prefab=PrefabUtility.SaveAsPrefabAsset(go,folder+"/"+name+".prefab",out success);Need(success&&prefab!=null,"Cannot save "+name+" prefab.");return prefab;
        }finally{Object.DestroyImmediate(go);}
    }
    static Component PlaceMission(GameObject prefab,Transform parent,string name,Vector2 pos,Type type,Component session)
    {
        var go=(GameObject)PrefabUtility.InstantiatePrefab(prefab,parent);Need(go!=null,"Cannot place "+name);Undo.RegisterCreatedObjectUndo(go,"Place "+name);Undo.RecordObject(go,"Name mission instance");go.name=name;Position(go,pos);Mark(go);
        var c=go.GetComponent(type);Need(c!=null,"Missing mission component on "+name);Bind(c,"session",session);return c;
    }
    Component SetupMission(Plan p,Canvas canvas,string folder)
    {
        var missionPanel=UI(canvas.transform,"MissionHUD",Vector2.one,Vector2.one,new Vector2(-24,-24),new Vector2(260,70));ImageAt(missionPanel,null,Ink);
        Label(missionPanel,"MissionTitle",p.Font,"GEAR HUNT",16,Gold,TextAnchor.MiddleCenter,new Vector2(.5f,1),new Vector2(.5f,1),new Vector2(0,-4),new Vector2(240,24),true);
        var gearText=Label(missionPanel,"GearText",p.Font,"Gears: 0/3",25,Cream,TextAnchor.MiddleCenter,new Vector2(.5f,0),new Vector2(.5f,0),new Vector2(0,4),new Vector2(240,38),true);
        var statusPanel=UI(canvas.transform,"MissionStatus",new Vector2(.5f,0),new Vector2(.5f,0),new Vector2(0,52),new Vector2(560,45));ImageAt(statusPanel,null,Ink);
        var statusText=Label(statusPanel,"StatusText",p.Font,"Collect all gears, then reach the exit.",18,Cream,TextAnchor.MiddleCenter,new Vector2(.5f,.5f),new Vector2(.5f,.5f),Vector2.zero,new Vector2(540,40));
        Label(canvas.transform,"HW03_RestartHint",p.Font,"R: Restart",18,Cream,TextAnchor.MiddleRight,new Vector2(1,0),new Vector2(1,0),new Vector2(-24,12),new Vector2(200,32));
        var result=UI(canvas.transform,"ResultPanel",new Vector2(.5f,.5f),new Vector2(.5f,.5f),Vector2.zero,Vector2.zero);Stretch(result,Vector2.zero,Vector2.one,Vector2.zero,Vector2.zero);ImageAt(result,null,new Color(.025f,.045f,.05f,.80f));
        var card=UI(result,"ResultCard",new Vector2(.5f,.5f),new Vector2(.5f,.5f),Vector2.zero,new Vector2(540,230));ImageAt(card,null,Ink);
        Label(card,"ResultTitle",p.Font,"RUBY'S ADVENTURE",20,Gold,TextAnchor.MiddleCenter,new Vector2(.5f,1),new Vector2(.5f,1),new Vector2(0,-12),new Vector2(500,38),true);
        var resultText=Label(card,"ResultText",p.Font,"MISSION COMPLETE!\nPress R to restart",32,Cream,TextAnchor.MiddleCenter,new Vector2(.5f,.5f),new Vector2(.5f,.5f),new Vector2(0,-10),new Vector2(500,142),true);
        Undo.RecordObject(result.gameObject,"Hide result at start");result.gameObject.SetActive(false);
        var go=Root(p.Scene,"GameSession");var session=Add(go,p.SessionType);AudioSource victory=p.Quest!=null?Source(go,null,false,.65f):null;
        Modify(session,so=>{Put(so,"ruby",p.RubyCode);Int(so,"requiredGears",3);Put(so,"gearText",gearText);Put(so,"statusText",statusText);Put(so,"resultPanel",result.gameObject);Put(so,"resultText",resultText);Put(so,"sfx",victory);Put(so,"questComplete",p.Quest);});
        string pf=folder+"/Prefabs";EnsureFolder(pf);var gearPrefab=MakeWorldPrefab(p,pf,"GearCollectible",p.Gear,p.GearType,.65f,.65f,0,false);
        var gearRoot=Root(p.Scene,"MissionGears");var coords=new[]{gearA,gearB,gearC};for(int i=0;i<3;i++)PlaceMission(gearPrefab,gearRoot.transform,"Gear_"+(char)('A'+i),coords[i],p.GearType,session);
        var gatePrefab=MakeWorldPrefab(p,pf,"ExitGate",ExitSprite(folder),p.ExitType,1.05f,1.05f,-8,true);
        // Instantiate at scene root; keep name distinct and avoid any solid obstacle.
        var gate=(GameObject)PrefabUtility.InstantiatePrefab(gatePrefab,p.Scene);Need(gate!=null,"Cannot place ExitGate");Undo.RegisterCreatedObjectUndo(gate,"Create ExitGate");gate.name="ExitGate";Position(gate,exitPosition);Bind(gate.GetComponent(p.ExitType),"session",session);
        Need(Ref(session,"ruby")==p.RubyCode&&Prop(session,"requiredGears",SerializedPropertyType.Integer).intValue==3&&Ref(session,"gearText")==gearText&&Ref(session,"statusText")==statusText&&Ref(session,"resultPanel")==result.gameObject&&Ref(session,"resultText")==resultText&&Ref(session,"sfx")==victory&&Ref(session,"questComplete")==p.Quest&&!result.gameObject.activeSelf,"GameSession wiring failed.");
        Need(Scripts(p.Scene,"GearCollectible").Length==3&&Scripts(p.Scene,"ExitGate").Length==1&&Scripts(p.Scene,"GameSession").Length==1,"Unexpected mission counts.");
        foreach(var c in Scripts(p.Scene,"GearCollectible").Concat(Scripts(p.Scene,"ExitGate")))Need(Ref(c,"session")==session&&c.GetComponent<BoxCollider2D>()!=null&&c.GetComponent<BoxCollider2D>().isTrigger,"Mission trigger wiring failed: "+c.name);
        return session;
    }
    void SetupNPC(Plan p,Canvas canvas,Component session)
    {
        var go=Root(p.Scene,"Jambi");Position(go,npcPosition);WorldSprite(go,p.Jambi,1.2f,1.5f,0);
        var trigger=Child(go.transform,"DialogueTrigger"); // Undo non-unit parent scale so radius 1.5 stays in world units.
        var s=go.transform.localScale;Undo.RecordObject(trigger.transform,"Keep dialogue trigger world radius");trigger.transform.localScale=new Vector3(1/s.x,1/s.y,1);var col=Add<CircleCollider2D>(trigger);Undo.RecordObject(col,"Configure dialogue trigger");col.isTrigger=true;col.radius=1.5f;
        var panel=UI(canvas.transform,"DialoguePanel",new Vector2(.5f,0),new Vector2(.5f,0),new Vector2(0,110),new Vector2(790,150));ImageAt(panel,null,Ink);
        if(p.Dialogue!=null){var art=UI(panel,"DialogueArt",new Vector2(.5f,.5f),new Vector2(.5f,.5f),Vector2.zero,Vector2.zero);Stretch(art,Vector2.zero,Vector2.one,Vector2.zero,Vector2.zero);ImageAt(art,p.Dialogue,new Color(1,1,1,.28f));}
        float left=p.NPCPortrait!=null?132:22;
        if(p.NPCPortrait!=null)ImageAt(UI(panel,"NPCPortrait",new Vector2(0,.5f),new Vector2(0,.5f),new Vector2(14,0),new Vector2(104,112)),p.NPCPortrait,Color.white,true);
        Label(panel,"Speaker",p.Font,"JAMBI",22,Gold,TextAnchor.MiddleLeft,new Vector2(0,1),new Vector2(0,1),new Vector2(left,-10),new Vector2(600,30),true);
        string msg=session!=null?"Find three gears and reach the exit. Avoid spikes and robots!":"Avoid spikes and robots. Collect health items when you are injured.";
        Label(panel,"DialogueText",p.Font,msg,21,Cream,TextAnchor.UpperLeft,new Vector2(0,1),new Vector2(0,1),new Vector2(left,-45),new Vector2(790-left-20,76));
        Label(panel,"CloseHint",p.Font,"E: Close / walk away",15,Gold,TextAnchor.MiddleRight,new Vector2(1,0),new Vector2(1,0),new Vector2(-16,6),new Vector2(300,24));
        Undo.RecordObject(panel.gameObject,"Hide dialogue at start");panel.gameObject.SetActive(false);var script=Add(trigger,p.NPCType);Modify(script,so=>{Put(so,"panel",panel.gameObject);Put(so,"session",session);});
        Label(canvas.transform,"HW03_TalkHint",p.Font,"Near Jambi: E to talk",17,Cream,TextAnchor.MiddleLeft,Vector2.zero,Vector2.zero,new Vector2(24,43),new Vector2(280,30));
        // Result overlay must stay above dialogue; NPCDialogue also closes it at game end.
        if(session!=null){var result=Ref(session,"resultPanel") as GameObject;if(result!=null&&result.transform.parent==canvas.transform){Undo.RecordObject(result.transform,"Result overlay on top");result.transform.SetAsLastSibling();}}
        Need(Ref(script,"panel")==panel.gameObject&&Ref(script,"session")==session&&!panel.gameObject.activeSelf&&col.isTrigger&&Mathf.Abs(col.radius*trigger.transform.lossyScale.x-1.5f)<.01f,"NPC wiring failed.");
    }
    static void RegisterScene(Scene scene)
    {
        var current=EditorBuildSettings.scenes;var updated=new List<EditorBuildSettingsScene>{new EditorBuildSettingsScene(scene.path,true)};
        updated.AddRange(current.Where(s=>s.path!=scene.path));EditorBuildSettings.scenes=updated.ToArray();
        var actual=EditorBuildSettings.scenes;Need(actual.Length>0&&actual[0].path==scene.path&&actual[0].enabled,"Could not register MainScene in active Build Profile. Check File > Build Profiles.");
    }
    [MenuItem("Ruby HW03/Audit Advanced V2")]
    static void AuditAdvanced()
    {
        if(EditorApplication.isPlayingOrWillChangePlaymode){Debug.LogWarning("[Ruby HW03] Stop Play Mode before advanced audit.");return;}
        var scene=SceneManager.GetActiveScene();if(scene.name!="MainScene"){Debug.LogWarning("[Ruby HW03] Open MainScene before advanced audit.");return;}
        int passed=0;var report=new List<string>();
        Action<string,Action> test=(name,body)=>{try{body();passed++;report.Add("PASS (editor): "+name);}catch(Exception e){report.Add("CHECK: "+name+" - "+e.Message);}};
        Func<Component> player=()=>One(Scripts(scene,"RubyController"),"RubyController");
        Func<Component> session=()=>One(Scripts(scene,"GameSession"),"GameSession");
        test("A Ruby animation",()=>{var r=player();var a=r.GetComponent<Animator>();var c=a==null?null:a.runtimeAnimatorController as AnimatorController;Need(a!=null&&a.enabled&&!a.applyRootMotion&&c!=null&&Ref(r,"animator")==a,"Animator/controller/reference missing.");Need(AssetDatabase.GetAssetPath(c)=="Assets/Art/Animations/Ruby.controller","Not the original Ruby controller.");HasParameters(c,("Look X",AnimatorControllerParameterType.Float),("Look Y",AnimatorControllerParameterType.Float),("Speed",AnimatorControllerParameterType.Float),("Hit",AnimatorControllerParameterType.Trigger));});
        test("B Robot animation",()=>{var robots=Scripts(scene,"EnemyController");Need(robots.Length==2,"Expected two robots.");AnimatorController shared=null;foreach(var r in robots){var a=r.GetComponent<Animator>();var c=a==null?null:a.runtimeAnimatorController as AnimatorController;Need(a!=null&&a.enabled&&!a.applyRootMotion&&c!=null&&Ref(r,"animator")==a,"Animator/controller/reference missing on "+r.name);if(shared==null)shared=c;Need(shared==c,"Robot controllers are not shared.");HasParameters(c,("Move X",AnimatorControllerParameterType.Float),("Move Y",AnimatorControllerParameterType.Float));var tree=c.layers[0].stateMachine.defaultState.motion as BlendTree;Need(tree!=null&&tree.blendType==BlendTreeType.SimpleDirectional2D&&tree.blendParameter=="Move X"&&tree.blendParameterY=="Move Y"&&tree.children.Length==4,"Invalid directional Blend Tree.");foreach(var child in tree.children){var clip=child.motion as AnimationClip;Need(clip!=null&&Mathf.Abs(clip.frameRate-4)<.001f&&AnimationUtility.GetAnimationClipSettings(clip).loopTime,"Invalid robot animation clip.");}}});
        test("C Camera",()=>{var r=player();var c=One(Scripts(scene,"CameraFollow"),"CameraFollow");var cam=c.GetComponent<Camera>();Need(cam!=null&&cam.orthographic&&Mathf.Abs(cam.orthographicSize-5)<.001f&&Mathf.Abs(cam.transform.position.z+10)<.001f&&Ref(c,"target")==r.transform&&Prop(c,"clampToMap",SerializedPropertyType.Boolean).boolValue&&Prop(c,"mapMin",SerializedPropertyType.Vector2).vector2Value==new Vector2(-14,-9)&&Prop(c,"mapMax",SerializedPropertyType.Vector2).vector2Value==new Vector2(14,9),"Camera size/target/clamp not V2.");});
        test("D Health HUD",()=>{var h=One(Scripts(scene,"HealthHUD"),"HealthHUD");var f=Ref(h,"fill") as Image;Need(Ref(h,"ruby")==player()&&f!=null&&f.type==Image.Type.Filled&&f.fillMethod==Image.FillMethod.Horizontal&&f.fillOrigin==(int)Image.OriginHorizontal.Left&&Ref(h,"valueText") is Text,"HUD link or fill mode missing.");var c=h.GetComponentInParent<Canvas>();Need(c!=null&&c.renderMode==RenderMode.ScreenSpaceOverlay,"HUD needs overlay Canvas.");});
        test("E Audio",()=>{var r=player();var music=One(InScene<AudioSource>(scene).Where(a=>a.name=="Music"),"Music AudioSource");var fx=Ref(r,"sfx") as AudioSource;Need(music.clip!=null&&music.playOnAwake&&music.loop&&Mathf.Abs(music.spatialBlend)<.001f&&fx!=null&&!fx.playOnAwake&&!fx.loop&&Ref(r,"playerHit") is AudioClip&&Ref(r,"collectSound") is AudioClip,"Audio config/reference missing.");Need(InScene<AudioListener>(scene).Count(IsActive)==1,"Expected exactly one active AudioListener.");});
        test("F Mission and restart",()=>{var s=session();var gear=Scripts(scene,"GearCollectible");var gate=Scripts(scene,"ExitGate");var panel=Ref(s,"resultPanel") as GameObject;Need(IsActive(s)&&Ref(s,"ruby")==player()&&Prop(s,"requiredGears",SerializedPropertyType.Integer).intValue==3&&gear.Length==3&&gate.Length==1&&panel!=null&&!panel.activeSelf&&Ref(s,"gearText") is Text&&Ref(s,"resultText") is Text,"Mission counts/UI/player link incorrect.");foreach(var c in gear.Concat(gate)){var b=c.GetComponent<BoxCollider2D>();Need(IsActive(c)&&Ref(c,"session")==s&&b!=null&&b.enabled&&b.isTrigger,"Trigger/session missing on "+c.name);}var list=EditorBuildSettings.scenes;Need(list.Length>0&&list[0].path==scene.path&&list[0].enabled,"MainScene not first/enabled in active Build Profile.");});
        test("G NPC dialogue",()=>{var n=One(Scripts(scene,"NPCDialogue"),"NPCDialogue");var panel=Ref(n,"panel") as GameObject;var col=n.GetComponent<CircleCollider2D>();var ss=Scripts(scene,"GameSession");Need(IsActive(n)&&panel!=null&&!panel.activeSelf&&col!=null&&col.enabled&&col.isTrigger&&Mathf.Abs(col.radius*n.transform.lossyScale.x-1.5f)<.01f,"NPC panel or trigger missing.");Need(ss.Length==0?Ref(n,"session")==null:ss.Length==1&&Ref(n,"session")==ss[0],"NPC session link mismatch.");});
        string message="Advanced audit "+passed+"/7 editor groups. Unselected modules may be CHECK. Not a Play Mode result.\n"+string.Join("\n",report);
        if(passed==7)Debug.Log("[Ruby HW03] "+message);else Debug.LogWarning("[Ruby HW03] "+message);
        EditorUtility.DisplayDialog("Advanced V2 audit",message,"OK");
    }
    void Generate()
    {
        int group=-1;string folder=null;EditorBuildSettingsScene[] oldScenes=null;bool changedScenes=false;var completed=new List<string>();
        try
        {
            var p=Validate();string selected=string.Join(", ",new[]{rubyAnimation?"A":null,robotAnimation?"B":null,cameraSetup?"C":null,hud?"D":null,audio?"E":null,mission?"F":null,npc?"G":null}.Where(x=>x!=null));
            if(!EditorUtility.DisplayDialog("Generate Advanced V2?","Selected: "+selected+"\n\nNew assets in a fresh folder; original PNGs, map, runtime scripts and existing prefab assets are preserved. Scene instances receive overrides. Save/backup first.\n\n"+string.Join("\n",p.Warnings),"Generate","Cancel"))return;
            if(robotAnimation||mission)folder=FreshFolder();
            Undo.IncrementCurrentGroup();group=Undo.GetCurrentGroup();Undo.SetCurrentGroupName("Ruby HW03 Advanced A-G");
            if(rubyAnimation){SetupAnimator(p.RubyCode,p.RubyController);completed.Add("A Ruby animation");}
            if(robotAnimation){var ctrl=MakeRobotController(p,folder);foreach(var r in p.Robots)SetupAnimator(r,ctrl);completed.Add("B Robot clips + controller + 2 links");}
            if(cameraSetup){SyncCamera(p);completed.Add("C CameraFollow");}
            Canvas canvas=(hud||mission||npc)?MakeCanvas(p):null;
            if(hud){SetupHUD(p,canvas);completed.Add("D Health HUD");}
            if(audio){SetupAudio(p);completed.Add("E Music + Ruby SFX");}
            Component session=p.ExistingSession;
            if(mission){session=SetupMission(p,canvas,folder);completed.Add("F Gear mission + GameSession");}
            if(npc){SetupNPC(p,canvas,session);completed.Add("G NPC dialogue");}
            if(mission){oldScenes=EditorBuildSettings.scenes;changedScenes=true;RegisterScene(p.Scene);completed.Add("F MainScene enabled at build index 0");}
            AssetDatabase.SaveAssets();EditorSceneManager.MarkSceneDirty(p.Scene);Undo.CollapseUndoOperations(group);SceneView.RepaintAll();
            status="Generated (editor checks passed):\n"+string.Join("\n",completed)+(folder!=null?"\nNew assets: "+folder:"")+"\nSave MainScene (Ctrl+S), then run checklist in Play Mode. This is not runtime PASS.";statusType=MessageType.Info;
            Debug.Log("[Ruby HW03] "+status);EditorUtility.DisplayDialog("Advanced V2 created",status,"OK");
        }
        catch(Exception e)
        {
            if(changedScenes&&oldScenes!=null)try{EditorBuildSettings.scenes=oldScenes;}catch(Exception restore){Debug.LogError("[Ruby HW03] Build list restore failed: "+restore.Message);}
            if(group>=0)try{Undo.RevertAllDownToGroup(group);}catch(Exception restore){Debug.LogError("[Ruby HW03] Undo rollback failed: "+restore.Message);}
            status=e.Message+"\nScene rollback attempted. Check scene/Console before retrying."+(folder!=null?"\nNew assets may remain in "+folder+"; no original assets were overwritten.":"");statusType=MessageType.Error;
            Debug.LogError("[Ruby HW03] "+e);EditorUtility.DisplayDialog("Advanced generation stopped",status,"OK");
        }
    }
}
