// Ruby HW03 V3 - Unity 6 Editor tool. Tree collider correction for V2-generated scenes. Place ONLY in Assets/Editor/.
// Build after RubyMapBuilder, or use Fix Tree Colliders V3 on an existing Decorations group.
// Only the explicit repair command edits generated tree colliders. Source textures are not modified.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;
using Object = UnityEngine.Object;

public static class RubyDecorationBuilder
{
    private const string BaseFolder = "Assets/Prefabs/HW03_AutoDecor";
    private static readonly Vector3 SortAxis = new Vector3(0, 1, 0);
    private sealed class Spec
    {
        public readonly string Source, Name;
        public readonly float MaxW, MaxH, FootW, FootH;
        public readonly int Order;
        public bool Solid { get { return FootW > 0 && FootH > 0; } }
        public Spec(string source, string name, float w, float h, float fw, float fh, int order = 0)
        { Source = source; Name = name; MaxW = w; MaxH = h; FootW = fw; FootH = fh; Order = order; }
    }
    // Dimensions are maximum world units; keep texture aspect. Collider fractions are starting points.
    private static readonly Spec[] Specs = {
        new Spec("TreeBig1", "TreeBig1", 2.6f, 3.0f, .30f, .16f),
        new Spec("TreeBig2", "TreeBig2", 2.6f, 3.0f, .30f, .16f),
        new Spec("TreeBig3", "TreeBig3", 2.6f, 3.0f, .30f, .16f),
        new Spec("TreeLittle", "TreeLittle", 1.6f, 2.0f, .35f, .20f),
        new Spec("House", "House", 3.8f, 3.4f, .76f, .25f),
        new Spec("MetalCube", "MetalBox", 1.05f, 1.05f, .80f, .34f),
        new Spec("DrainCover", "DrainCover", .85f, .85f, 0, 0, -8),
        new Spec("GrassSmall", "GrassSmall", .85f, .7f, 0, 0, -8),
        new Spec("LotusFlower", "LotusFlower", .9f, .9f, 0, 0, -8)
    };
    // Measured from the four original PNG files in 2DRubyAdventure-initial.zip.
    // Coordinates are in source pixels, X from the left, Y from the bottom (Unity convention).
    // The opaque trunk/root is the obstacle, not the transparent shadow or crown.
    private sealed class TreeFootprint
    {
        public readonly string Name;
        public readonly float ImageW, ImageH, X, Y, Width, Height;
        public TreeFootprint(string name, float iw, float ih, float x, float y, float width, float height)
        { Name = name; ImageW = iw; ImageH = ih; X = x; Y = y; Width = width; Height = height; }
    }
    private static readonly TreeFootprint[] TreeFeet = {
        new TreeFootprint("TreeBig1", 281, 276, 80, 8, 24, 16),
        new TreeFootprint("TreeBig2", 281, 276, 80, 8, 24, 16),
        new TreeFootprint("TreeBig3", 256, 256, 117, 14, 84, 28),
        new TreeFootprint("TreeLittle", 170, 162, 27, 8, 20, 16)
    };
    private static TreeFootprint TreeFoot(string name)
    {
        return TreeFeet.FirstOrDefault(t => t.Name == name);
    }
    private static void TreeGeometry(SpriteRenderer renderer, TreeFootprint foot, out Vector2 size, out Vector2 offset)
    {
        Require(renderer != null && renderer.sprite != null, "Missing tree sprite: " + foot.Name);
        var sprite = renderer.sprite;
        Require(Normalize(sprite.name) == Normalize(foot.Name), "Unexpected sprite for " + foot.Name + ": " + sprite.name);
        Require(renderer.drawMode == SpriteDrawMode.Simple, "Tree must use Simple sprite draw mode: " + renderer.name);
        Rect rect = sprite.rect;
        float ppu = sprite.pixelsPerUnit;
        Require(rect.width > 0 && rect.height > 0 && ppu > 0, "Invalid sprite dimensions: " + foot.Name);
        float expectedAspect = foot.ImageW / foot.ImageH;
        Require(Mathf.Abs(rect.width / rect.height / expectedAspect - 1f) < .08f,
            "Tree sprite aspect ratio does not match the original texture: " + foot.Name + ". Inspect manually.");
        // Use the current imported rect/pivot/PPU so the same pixel measurements work after scaling/import.
        size = new Vector2(rect.width * foot.Width / foot.ImageW / ppu,
                           rect.height * foot.Height / foot.ImageH / ppu);
        offset = new Vector2((rect.width * foot.X / foot.ImageW - sprite.pivot.x) / ppu,
                             (rect.height * foot.Y / foot.ImageH - sprite.pivot.y) / ppu);
        if (renderer.flipX) offset.x = -offset.x;
        if (renderer.flipY) offset.y = -offset.y;
    }
    private static void SetTreeCollider(SpriteRenderer renderer, BoxCollider2D box, TreeFootprint foot)
    {
        Vector2 size, offset;
        TreeGeometry(renderer, foot, out size, out offset);
        box.size = size;
        box.offset = offset;
        box.edgeRadius = 0;
        box.isTrigger = false;
        box.enabled = true;
    }
    private sealed class Placement
    {
        public readonly string Type;
        public readonly Vector2 Position;
        public Placement(string type, float x, float y) { Type = type; Position = new Vector2(x, y); }
    }
    // Feet positions. Leave Ruby (-10,-4), health pickups, future gear/exit, spikes,
    // road y=-1..0 and robot patrols (-6,2)->(-1.5,2), (11,-5)->(11,-0.5) clear.
    private static readonly Placement[] Layout = {
        new Placement("House", -9, 5),
        new Placement("TreeBig1", -12, 5.5f), new Placement("TreeBig2", -4.5f, 5.5f),
        new Placement("TreeBig3", 1.8f, 5.4f), new Placement("TreeBig1", -12, -6.8f),
        new Placement("TreeBig2", -4.5f, -7.1f), new Placement("TreeBig3", 12.3f, 3.5f),
        new Placement("TreeLittle", -12, 1.8f), new Placement("TreeLittle", 2, -7.0f),
        new Placement("TreeLittle", 12, -7.1f),
        new Placement("MetalCube", -3.7f, 4.2f), new Placement("MetalCube", 2.1f, -5.9f),
        new Placement("DrainCover", -4.5f, -.6f), new Placement("DrainCover", 7.5f, -.6f),
        new Placement("GrassSmall", -11.8f, -3), new Placement("GrassSmall", -7, 6.2f),
        new Placement("GrassSmall", -2.5f, 6.1f), new Placement("GrassSmall", .5f, -5.8f),
        new Placement("GrassSmall", 7.5f, -7.4f), new Placement("GrassSmall", 12.4f, 1.8f),
        new Placement("LotusFlower", 5.5f, 3.4f), new Placement("LotusFlower", 8.6f, 5.0f)
    };
    private static string Normalize(string s) { return new string(s.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant(); }
    private static void Require(bool ok, string error) { if (!ok) throw new InvalidOperationException(error); }
    private static bool Identity(Transform t)
    {
        return t.localPosition.sqrMagnitude < .000001f && Quaternion.Angle(t.localRotation, Quaternion.identity) < .01f &&
            (t.localScale - Vector3.one).sqrMagnitude < .000001f;
    }
    private static T Unique<T>(Scene scene, string name) where T : Component
    {
        var found = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<T>(true)).Where(t => t.name == name).ToArray();
        Require(found.Length == 1, "Expected exactly one " + name + " with " + typeof(T).Name + ".");
        return found[0];
    }
    private static string FindSource(string name)
    {
        string expected = Normalize(name);
        var matches = AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets" })
            .Select(AssetDatabase.GUIDToAssetPath).Distinct()
            .Where(p => Normalize(Path.GetFileNameWithoutExtension(p)) == expected &&
                p.Split('/').Any(s => Normalize(s) == "environment" || Normalize(s) == "environmnent"))
            .ToArray();
        Require(matches.Length <= 1, "Ambiguous environment texture " + name + ". Keep one original source or rename the duplicate.");
        return matches.Length == 1 ? matches[0] : null;
    }
    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        int slash = path.LastIndexOf('/');
        Require(slash > 0, "Invalid output folder: " + path);
        string parent = path.Substring(0, slash);
        EnsureFolder(parent);
        Require(!string.IsNullOrEmpty(AssetDatabase.CreateFolder(parent, path.Substring(slash + 1))), "Could not create folder " + path);
    }
    private static string NewOutputFolder()
    {
        string path = BaseFolder;
        int n = 2;
        while (AssetDatabase.IsValidFolder(path) || AssetDatabase.LoadMainAssetAtPath(path) != null || Directory.Exists(path) || File.Exists(path))
            path = BaseFolder + "_" + n++;
        return path;
    }
    private static Sprite CopySprite(Spec spec, string source, string folder)
    {
        string destination = folder + "/" + spec.Name + Path.GetExtension(source);
        Require(AssetDatabase.CopyAsset(source, destination), "Could not copy " + source);
        var importer = AssetImporter.GetAtPath(destination) as TextureImporter;
        Require(importer != null, "TextureImporter not found for " + destination);
        int w, h;
        importer.GetSourceTextureWidthAndHeight(out w, out h);
        Require(w > 0 && h > 0, "Invalid texture dimensions: " + source);
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        var settings = new TextureImporterSettings();
        importer.ReadTextureSettings(settings);
        settings.spriteAlignment = (int)SpriteAlignment.BottomCenter;
        settings.spritePivot = new Vector2(.5f, 0);
        settings.spriteMeshType = SpriteMeshType.FullRect;
        settings.spritePixelsPerUnit = Mathf.Max(1f, Mathf.Max(w / spec.MaxW, h / spec.MaxH));
        importer.SetTextureSettings(settings);
        importer.SaveAndReimport();
        var sprites = AssetDatabase.LoadAllAssetsAtPath(destination).OfType<Sprite>().ToArray();
        Require(sprites.Length == 1, "Expected a single sprite in " + destination);
        var sprite = sprites[0];
        Require(Mathf.Abs(sprite.pivot.x - sprite.rect.width * .5f) < 1f && Mathf.Abs(sprite.pivot.y) < 1f,
            "Bottom Center pivot was not applied to " + destination);
        Require(sprite.bounds.size.x > 0 && sprite.bounds.size.y > 0, "Invalid sprite bounds " + destination);
        return sprite;
    }
    private static GameObject MakePrefab(Spec spec, Sprite sprite, string folder)
    {
        var obj = new GameObject(spec.Name);
        try
        {
            var renderer = obj.AddComponent<SpriteRenderer>();
            renderer.sprite = sprite;
            renderer.spriteSortPoint = SpriteSortPoint.Pivot;
            renderer.sortingLayerName = "Default";
            renderer.sortingOrder = spec.Order;
            // If the source import resized the texture, keep world size within the chosen limits.
            float w = sprite.bounds.size.x, h = sprite.bounds.size.y;
            float scale = Mathf.Min(1f, Mathf.Min(spec.MaxW / w, spec.MaxH / h));
            obj.transform.localScale = new Vector3(scale, scale, 1);
            if (spec.Solid)
            {
                var box = obj.AddComponent<BoxCollider2D>();
                box.isTrigger = false;
                var foot = TreeFoot(spec.Source);
                if (foot != null) SetTreeCollider(renderer, box, foot);
                else
                {
                    box.size = new Vector2(w * spec.FootW, h * spec.FootH);
                    box.offset = new Vector2(sprite.bounds.center.x, sprite.bounds.min.y + box.size.y * .5f);
                }
            }
            bool success;
            var prefab = PrefabUtility.SaveAsPrefabAsset(obj, folder + "/" + spec.Name + ".prefab", out success);
            Require(success && prefab != null, "Could not save prefab " + spec.Name);
            return prefab;
        }
        finally { Object.DestroyImmediate(obj); }
    }
    private static GameObject NewRoot(string name, Scene scene)
    {
        var obj = new GameObject(name);
        SceneManager.MoveGameObjectToScene(obj, scene);
        Undo.RegisterCreatedObjectUndo(obj, "Create " + name);
        return obj;
    }
    private static void Boundary(Transform parent, string name, Vector2 center, Vector2 size)
    {
        var obj = new GameObject(name);
        obj.transform.SetParent(parent, false);
        obj.transform.localPosition = new Vector3(center.x, center.y, 0);
        var col = obj.AddComponent<BoxCollider2D>();
        col.size = size;
        col.isTrigger = false;
        Undo.RegisterCreatedObjectUndo(obj, "Create boundary " + name);
    }
    private static void CheckMap(Tilemap ground, Tilemap water)
    {
        Require(ground.transform.parent != null && ground.transform.parent == water.transform.parent && Identity(ground.transform) && Identity(water.transform), "Ground/Water must share one Grid and have identity local transforms.");
        var grid = ground.transform.parent.GetComponent<Grid>();
        Require(grid != null && grid.transform.parent == null && Identity(grid.transform) && grid.cellLayout == GridLayout.CellLayout.Rectangle && grid.cellSwizzle == GridLayout.CellSwizzle.XYZ &&
            Mathf.Abs(grid.cellSize.x - 1) < .001f && Mathf.Abs(grid.cellSize.y - 1) < .001f && grid.cellGap.sqrMagnitude < .000001f, "Expected the V2 Grid at origin, Rectangle, XYZ, cell size 1, gap 0.");
        for (int y = -9; y <= 8; y++) for (int x = -14; x <= 13; x++)
            Require(ground.HasTile(new Vector3Int(x,y,0)), "Ground incomplete at " + x + "," + y + ". Run Build Map V2 first.");
        for (int y = 2; y <= 6; y++) for (int x = 4; x <= 10; x++)
            Require(water.HasTile(new Vector3Int(x,y,0)), "Water incomplete at " + x + "," + y + ". Run Build Map V2 first.");
        Require(ground.GetComponent<Collider2D>() == null, "Ground must have no Collider2D.");
        // Keep the generated layout inside the exact V2 map; don't guess custom bounds.
        foreach (var pos in ground.cellBounds.allPositionsWithin)
            if (ground.HasTile(pos)) Require(pos.z == 0 && pos.x >= -14 && pos.x <= 13 && pos.y >= -9 && pos.y <= 8, "Ground has tiles outside V2 bounds. Use manual layout for a custom map.");
        foreach (var pos in water.cellBounds.allPositionsWithin)
            if (water.HasTile(pos)) Require(pos.z == 0 && pos.x >= 4 && pos.x <= 10 && pos.y >= 2 && pos.y <= 6, "Water has tiles outside the V2 pond. Use manual layout for a custom map.");
    }
    private static void SetSorting(Camera camera, SpriteRenderer ruby)
    {
        // Persist Graphics Settings through the serialized project asset when accessible.
        var settings = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/GraphicsSettings.asset").FirstOrDefault(o => o != null);
        bool savedViaAsset = false;
        if (settings != null)
        {
            var so = new SerializedObject(settings);
            var mode = so.FindProperty("m_TransparencySortMode");
            var axis = so.FindProperty("m_TransparencySortAxis");
            if (mode != null && axis != null)
            {
                Undo.RecordObject(settings, "HW03 transparency sort");
                mode.intValue = (int)TransparencySortMode.CustomAxis;
                axis.vector3Value = SortAxis;
                so.ApplyModifiedProperties();
                EditorUtility.SetDirty(settings);
                savedViaAsset = true;
            }
        }
        // Public API as fallback. Camera explicitly uses the same sort axis.
        GraphicsSettings.transparencySortMode = TransparencySortMode.CustomAxis;
        GraphicsSettings.transparencySortAxis = SortAxis;
        if (!savedViaAsset) Debug.LogWarning("[Ruby HW03] GraphicsSettings set via public API. Verify Project Settings > Graphics after saving/reopening; Main Camera also has a local override.");
        Undo.RecordObject(camera, "HW03 camera sort");
        camera.transparencySortMode = TransparencySortMode.CustomAxis;
        camera.transparencySortAxis = SortAxis;
        Undo.RecordObject(ruby, "HW03 Ruby sort");
        ruby.spriteSortPoint = SpriteSortPoint.Pivot;
        ruby.sortingLayerName = "Default";
        ruby.sortingOrder = 0;
        PrefabUtility.RecordPrefabInstancePropertyModifications(camera);
        PrefabUtility.RecordPrefabInstancePropertyModifications(ruby);
        EditorUtility.SetDirty(camera);
        EditorUtility.SetDirty(ruby);
    }
    private static bool IsGeneratedTreePath(string path)
    {
        if (string.IsNullOrEmpty(path) || !path.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase)) return false;
        string folder = Path.GetDirectoryName(path).Replace('\\', '/');
        return folder == BaseFolder ||
            (folder.StartsWith(BaseFolder + "_", StringComparison.Ordinal) &&
             folder.Substring(BaseFolder.Length + 1).All(char.IsDigit));
    }
    private static TreeFootprint IdentifyTree(SpriteRenderer renderer)
    {
        if (renderer == null || renderer.sprite == null) return null;
        return TreeFeet.FirstOrDefault(t => Normalize(renderer.sprite.name) == Normalize(t.Name));
    }
    private static BoxCollider2D CheckTree(SpriteRenderer renderer, TreeFootprint foot)
    {
        Vector2 size, offset;
        TreeGeometry(renderer, foot, out size, out offset);
        var colliders = renderer.GetComponents<BoxCollider2D>();
        Require(colliders.Length == 1, "Expected exactly one BoxCollider2D on " + renderer.name + ". Inspect manually.");
        Require(renderer.GetComponents<Collider2D>().Length == 1 && renderer.GetComponent<Rigidbody2D>() == null,
            "Unexpected extra physics components on " + renderer.name + ". Inspect manually.");
        return colliders[0];
    }
    private static bool SameTreeGeometry(SpriteRenderer renderer, BoxCollider2D box, TreeFootprint foot)
    {
        Vector2 size, offset;
        TreeGeometry(renderer, foot, out size, out offset);
        return (box.size - size).sqrMagnitude < 1e-10f && (box.offset - offset).sqrMagnitude < 1e-10f &&
            !box.isTrigger && box.enabled && Mathf.Abs(box.edgeRadius) < 1e-5f;
    }
    private static string BackupFile(string projectRoot, string backupRoot, string assetPath)
    {
        string original = Path.Combine(projectRoot, assetPath);
        string backup = Path.Combine(backupRoot, assetPath);
        Directory.CreateDirectory(Path.GetDirectoryName(backup));
        File.Copy(original, backup, false);
        if (File.Exists(original + ".meta")) File.Copy(original + ".meta", backup + ".meta", false);
        return backup;
    }
    [MenuItem("Ruby HW03/Fix Tree Colliders V3")]
    public static void FixTreeColliders()
    {
        string backupRoot = null;
        int undoGroup = -1;
        int prefabsUpdated = 0, instancesUpdated = 0;
        try
        {
            Require(!EditorApplication.isPlayingOrWillChangePlaymode, "Stop Play Mode first.");
            Require(PrefabStageUtility.GetCurrentPrefabStage() == null, "Exit Prefab Mode first.");
            var scene = SceneManager.GetActiveScene();
            Require(scene.IsValid() && scene.isLoaded && scene.name == "MainScene", "Open MainScene first.");
            Require(!scene.isDirty && !string.IsNullOrEmpty(scene.path), "Save MainScene (Ctrl+S) before fixing colliders.");
            var roots = scene.GetRootGameObjects().Where(r => r.name == "Decorations").ToArray();
            Require(roots.Length == 1, "Expected one root Decorations group. Run Build Decorations V2 if it does not exist.");
            var root = roots[0];
            var treeRenderers = root.GetComponentsInChildren<SpriteRenderer>(true).Where(r => IdentifyTree(r) != null).ToArray();
            Require(treeRenderers.Length > 0, "No supported tree sprites found under Decorations.");
            // Repair only matching trees in Decorations and their generated prefab assets.
            // No other groups, scene transforms, textures, sorting or gameplay scripts are touched.
            var paths = new HashSet<string>();
            foreach (var renderer in treeRenderers)
            {
                var foot = IdentifyTree(renderer);
                CheckTree(renderer, foot);
                string path = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(renderer.gameObject);
                if (string.IsNullOrEmpty(path)) continue; // unpacked tree: scene-only repair
                Require(IsGeneratedTreePath(path) && Path.GetFileNameWithoutExtension(path) == foot.Name,
                    "Unexpected tree prefab path: " + path + ". Use manual adjustment instead.");
                paths.Add(path);
            }
            // Include the other generated tree prefabs in the same folders so later instances are correct.
            foreach (string folder in paths.Select(p => Path.GetDirectoryName(p).Replace('\\', '/')).Distinct().ToArray())
                foreach (var foot in TreeFeet)
                {
                    string candidate = folder + "/" + foot.Name + ".prefab";
                    if (AssetDatabase.LoadAssetAtPath<GameObject>(candidate) != null) paths.Add(candidate);
                }
            var changedPaths = new List<string>();
            foreach (string path in paths.OrderBy(p => p))
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                Require(prefab != null, "Missing tree prefab: " + path);
                var renderer = prefab.GetComponent<SpriteRenderer>();
                var foot = TreeFoot(Path.GetFileNameWithoutExtension(path));
                Require(foot != null, "Unknown tree prefab: " + path);
                var box = CheckTree(renderer, foot);
                if (!SameTreeGeometry(renderer, box, foot)) changedPaths.Add(path);
            }
            int changedInstances = treeRenderers.Count(r => !SameTreeGeometry(r, CheckTree(r, IdentifyTree(r)), IdentifyTree(r)));
            if (changedPaths.Count == 0 && changedInstances == 0)
            {
                EditorUtility.DisplayDialog("Tree colliders already fixed", "All matching tree colliders already match the V3 measurements. No files or scene objects changed.", "OK");
                return;
            }
            if (!EditorUtility.DisplayDialog("Fix tree colliders in place?",
                "Checks " + treeRenderers.Length + " tree instances and " + paths.Count + " tree prefabs. " +
                "Updates only BoxCollider2D size, offset, edge radius, enabled and Is Trigger. Manual overrides on these fields may be replaced. " +
                "Positions, sprite assets, GamePalette, Ground, Water and all other objects remain unchanged. " +
                "The saved MainScene and affected prefab files will be backed up outside Assets. Prefab asset edits are not guaranteed to support Undo. Continue?", "Fix colliders", "Cancel")) return;
            string projectRoot = Directory.GetParent(Application.dataPath).FullName;
            backupRoot = Path.Combine(projectRoot, "HW03_Backups", "TreeColliders_" + DateTime.Now.ToString("yyyyMMdd_HHmmss_fff"));
            BackupFile(projectRoot, backupRoot, scene.path);
            foreach (string path in changedPaths) BackupFile(projectRoot, backupRoot, path);
            // Edit prefab assets through an isolated prefab contents scene, not by rebuilding the objects.
            foreach (string path in changedPaths)
            {
                GameObject contents = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    var renderer = contents.GetComponent<SpriteRenderer>();
                    var foot = TreeFoot(Path.GetFileNameWithoutExtension(path));
                    SetTreeCollider(renderer, CheckTree(renderer, foot), foot);
                    bool success;
                    var saved = PrefabUtility.SaveAsPrefabAsset(contents, path, out success);
                    Require(success && saved != null, "Could not save tree prefab " + path);
                    prefabsUpdated++;
                }
                finally { PrefabUtility.UnloadPrefabContents(contents); }
            }
            // Prefab saves may refresh scene instances. Reacquire them and fix any stale overrides.
            Undo.IncrementCurrentGroup();
            undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Ruby HW03 Fix Tree Colliders V3");
            foreach (var renderer in root.GetComponentsInChildren<SpriteRenderer>(true).Where(r => IdentifyTree(r) != null))
            {
                var foot = IdentifyTree(renderer);
                var box = CheckTree(renderer, foot);
                if (SameTreeGeometry(renderer, box, foot)) continue;
                Undo.RecordObject(box, "Fix " + renderer.name + " collider");
                SetTreeCollider(renderer, box, foot);
                if (PrefabUtility.IsPartOfPrefabInstance(box)) PrefabUtility.RecordPrefabInstancePropertyModifications(box);
                EditorUtility.SetDirty(box);
                instancesUpdated++;
            }
            // Verify final scene collider geometry after asset propagation and override repair.
            var verified = root.GetComponentsInChildren<SpriteRenderer>(true).Where(r => IdentifyTree(r) != null).ToArray();
            Require(verified.Length == treeRenderers.Length, "Tree instance count changed unexpectedly.");
            foreach (var renderer in verified)
            {
                var foot = IdentifyTree(renderer);
                Require(SameTreeGeometry(renderer, CheckTree(renderer, foot), foot), "Collider verification failed: " + renderer.name);
            }
            Undo.CollapseUndoOperations(undoGroup);
            EditorSceneManager.MarkSceneDirty(scene);
            AssetDatabase.SaveAssets();
            SceneView.RepaintAll();
            Debug.Log("[Ruby HW03] V3 fixed " + prefabsUpdated + " prefab assets, " + instancesUpdated + " direct instance overrides; verified " + verified.Length + " tree instances. Backup: " + backupRoot);
            EditorUtility.DisplayDialog("Tree colliders fixed V3", "Verified " + verified.Length + " tree instances. Updated " + prefabsUpdated + " prefab assets and " + instancesUpdated + " remaining instance overrides.\n\nCtrl+S and test trunk vs. shadow in Play Mode.\nBackup: " + backupRoot, "OK");
        }
        catch (Exception e)
        {
            Debug.LogError("[Ruby HW03] Tree collider repair: " + e);
            EditorUtility.DisplayDialog("Tree collider repair stopped", e.Message + (backupRoot == null ? "\nNo backup or repair was started." :
                "\nChanges may be partial. Backups: " + backupRoot + "\nDo not delete them. Updated prefab assets: " + prefabsUpdated + "; instance overrides: " + instancesUpdated + "."), "OK");
        }
    }
    [MenuItem("Ruby HW03/Build Decorations V2")]
    public static void Build()
    {
        int undoGroup = -1;
        string output = null;
        bool createdOutput = false;
        var oldMode = GraphicsSettings.transparencySortMode;
        var oldAxis = GraphicsSettings.transparencySortAxis;
        bool sortingStarted = false;
        try
        {
            Require(!EditorApplication.isPlayingOrWillChangePlaymode, "Stop Play Mode first.");
            Require(PrefabStageUtility.GetCurrentPrefabStage() == null, "Exit Prefab Mode first.");
            var scene = SceneManager.GetActiveScene();
            Require(scene.IsValid() && scene.isLoaded && scene.name == "MainScene", "Open MainScene first.");
            Require(GraphicsSettings.currentRenderPipeline == null, "This tool is for the V2 Built-in Render Pipeline. Do not switch your pipeline automatically.");
            Require(!scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Transform>(true)).Any(t => t.name == "Decorations" || t.name == "Boundaries"),
                "Decorations or Boundaries already exists. No objects were changed. Keep your existing work, or back up and remove those groups yourself before regenerating.");
            var ground = Unique<Tilemap>(scene, "Ground");
            var water = Unique<Tilemap>(scene, "Water");
            var ruby = Unique<SpriteRenderer>(scene, "Ruby");
            var camera = Unique<Camera>(scene, "Main Camera");
            Require(camera.orthographic, "Main Camera must be Orthographic.");
            Require(ground.gameObject.activeInHierarchy && water.gameObject.activeInHierarchy && ruby.gameObject.activeInHierarchy && camera.gameObject.activeInHierarchy, "Ground, Water, Ruby and Main Camera must be active.");
            CheckMap(ground, water);
            var sources = new Dictionary<string,string>();
            foreach (var spec in Specs)
            {
                string path = FindSource(spec.Source);
                if (path != null) sources.Add(spec.Source, path);
            }
            Require(sources.ContainsKey("House") && sources.ContainsKey("MetalCube") && Specs.Any(s => s.Source.StartsWith("Tree") && sources.ContainsKey(s.Source)),
                "House, MetalCube and at least one Tree texture must exist under Art/Sprites/Environment (or Environmnent).");
            var missing = Specs.Where(s => !sources.ContainsKey(s.Source)).Select(s => s.Source).ToArray();
            int instanceCount = Layout.Count(p => sources.ContainsKey(p.Type));
            // Never place a new solid prop over the current player spawn. Use conservative max dimensions.
            var player = (Vector2)ruby.transform.position;
            Require(player.x > -14 && player.x < 14 && player.y > -9 && player.y < 9, "Ruby spawn is outside the V2 map. Set it to (-10,-4,0) before building.");
            Require(!water.HasTile(water.WorldToCell(ruby.transform.position)), "Ruby spawn is in the pond. Move Ruby to (-10,-4,0).");
            foreach (var placement in Layout.Where(p => sources.ContainsKey(p.Type)))
            {
                var spec = Specs.First(s => s.Source == placement.Type);
                if (!spec.Solid) continue;
                var foot = TreeFoot(spec.Source);
                // Conservative horizontal bound includes the shifted trunk; never underestimates a tree footprint.
                float halfW = foot == null ? spec.MaxW * spec.FootW * .5f + .4f :
                    spec.MaxW * (Mathf.Abs(foot.X / foot.ImageW - .5f) + foot.Width / foot.ImageW * .5f) + .4f;
                float top = placement.Position.y + (foot == null ? spec.MaxH * spec.FootH :
                    spec.MaxH * (foot.Y + foot.Height * .5f) / foot.ImageH) + .4f;
                Require(Mathf.Abs(player.x - placement.Position.x) > halfW || player.y < placement.Position.y - .4f || player.y > top,
                    "Ruby overlaps a planned solid decoration. Move Ruby to (-10,-4,0) before building.");
            }
            output = NewOutputFolder();
            if (!EditorUtility.DisplayDialog("Build decorations and boundaries?",
                "Creates " + instanceCount + " decoration instances, " + sources.Count + " prefabs, 4 boundary colliders, corrected V3 tree footprints and sets Y-axis sorting. Source textures, Tilemaps, existing prefabs and gameplay scripts are not changed. Ruby sprite renderer sorting and Main Camera sorting are updated.\n\nNew assets: " + output +
                (missing.Length > 0 ? "\nSkipped missing optional textures: " + string.Join(", ", missing) : "") + "\n\nSave a backup before generating. Continue?", "Generate", "Cancel")) return;
            EnsureFolder(output);
            createdOutput = true;
            string spriteFolder = output + "/Sprites";
            EnsureFolder(spriteFolder);
            var prefabs = new Dictionary<string,GameObject>();
            foreach (var spec in Specs)
            {
                if (!sources.ContainsKey(spec.Source)) continue;
                var sprite = CopySprite(spec, sources[spec.Source], spriteFolder);
                prefabs.Add(spec.Source, MakePrefab(spec, sprite, output));
            }
            Undo.IncrementCurrentGroup();
            undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Ruby HW03 Build Decorations V2");
            var decorations = NewRoot("Decorations", scene);
            var boundaries = NewRoot("Boundaries", scene);
            int placed = 0;
            foreach (var placement in Layout)
            {
                GameObject prefab;
                if (!prefabs.TryGetValue(placement.Type, out prefab)) continue;
                var obj = (GameObject)PrefabUtility.InstantiatePrefab(prefab, decorations.transform);
                Require(obj != null, "Could not instantiate " + placement.Type);
                obj.name = prefab.name + "_" + (++placed).ToString("00");
                obj.transform.localPosition = new Vector3(placement.Position.x, placement.Position.y, 0);
                PrefabUtility.RecordPrefabInstancePropertyModifications(obj.transform);
                Undo.RegisterCreatedObjectUndo(obj, "Place " + obj.name);
            }
            Boundary(boundaries.transform, "Left", new Vector2(-14.5f,0), new Vector2(1,20));
            Boundary(boundaries.transform, "Right", new Vector2(14.5f,0), new Vector2(1,20));
            Boundary(boundaries.transform, "Top", new Vector2(0,9.5f), new Vector2(30,1));
            Boundary(boundaries.transform, "Bottom", new Vector2(0,-9.5f), new Vector2(30,1));
            Require(placed == instanceCount && boundaries.transform.childCount == 4, "Unexpected number of generated objects.");
            sortingStarted = true;
            SetSorting(camera, ruby);
            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(scene);
            Undo.CollapseUndoOperations(undoGroup);
            Selection.activeGameObject = decorations;
            SceneView.RepaintAll();
            Debug.Log("[Ruby HW03] Created " + placed + " decorations, " + prefabs.Count + " prefabs, 4 boundaries. Save MainScene, test collision and sorting. Assets: " + output + (missing.Length > 0 ? ". Missing optional textures: " + string.Join(", ", missing) : ""));
            EditorUtility.DisplayDialog("Decorations V2 generated", "Placed " + placed + " decorations, " + prefabs.Count + " prefabs and 4 boundaries.\n\nCtrl+S, test Ruby in Play Mode. Inspect each solid collider and test front/back sorting.\n\nAssets: " + output, "OK");
        }
        catch (Exception e)
        {
            if (undoGroup >= 0) Undo.RevertAllDownToGroup(undoGroup);
            if (sortingStarted)
            {
                GraphicsSettings.transparencySortMode = oldMode;
                GraphicsSettings.transparencySortAxis = oldAxis;
            }
            // Keep generated assets on failure for inspection; never delete user assets automatically.
            Debug.LogError("[Ruby HW03] " + e);
            EditorUtility.DisplayDialog("Cannot build decorations", e.Message + (createdOutput ? "\n\nNew assets may remain in " + output + ". Scene changes are rolled back where supported. Verify before retrying." : "\n\nNo new decoration assets were created."), "OK");
        }
    }
}
