// Ruby HW03 V2 - Unity 6 Editor-only tool. Put in Assets/Editor/.
// Reuses imported sprites, never reslices or modifies original textures/palette.
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;

public sealed class RubyMapBuilder : EditorWindow
{
    private const string Output = "Assets/Art/Tiles/HW03_AutoMap";
    private const int MinX = -14, MaxX = 13, MinY = -9, MaxY = 8;
    private const int PondX0 = 4, PondX1 = 10, PondY0 = 2, PondY1 = 6;
    private Tilemap ground, water;
    private Texture2D soilSheet, roadTexture, waterSheet;
    private Transform ruby;
    private Camera mainCamera;
    private bool syncCamera = true, resetRuby = false;
    private string scanMessage = "";
    private Vector2 scroll;

    [MenuItem("Ruby HW03/Build Map V2")]
    private static void OpenWindow()
    {
        var window = GetWindow<RubyMapBuilder>("HW03 Map V2");
        window.minSize = new Vector2(390, 450);
        window.AutoFind();
    }

    private void OnGUI()
    {
        scroll = EditorGUILayout.BeginScrollView(scroll);
        EditorGUILayout.LabelField("Ruby Adventure - Map V2", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox("Edit Mode only. Replaces ALL tiles on the selected Ground and Water. Other objects and the original palette are not changed. Save/back up your scene first.", MessageType.Warning);
        if (GUILayout.Button("Auto Find / Refresh")) AutoFind();
        if (!string.IsNullOrEmpty(scanMessage)) EditorGUILayout.HelpBox(scanMessage, MessageType.Info);
        ground = (Tilemap)EditorGUILayout.ObjectField("Ground", ground, typeof(Tilemap), true);
        water = (Tilemap)EditorGUILayout.ObjectField("Water", water, typeof(Tilemap), true);
        EditorGUILayout.Space();
        soilSheet = (Texture2D)EditorGUILayout.ObjectField("Soil sheet", soilSheet, typeof(Texture2D), false);
        roadTexture = (Texture2D)EditorGUILayout.ObjectField("Road texture", roadTexture, typeof(Texture2D), false);
        waterSheet = (Texture2D)EditorGUILayout.ObjectField("Water sheet", waterSheet, typeof(Texture2D), false);
        EditorGUILayout.LabelField("Soil: FloorBricksToGrassSquare (center)", EditorStyles.wordWrappedMiniLabel);
        EditorGUILayout.LabelField("Road: FirstTile | Water: FloorWaterSquareCorners", EditorStyles.wordWrappedMiniLabel);
        EditorGUILayout.Space();
        ruby = (Transform)EditorGUILayout.ObjectField("Ruby (scene object)", ruby, typeof(Transform), true);
        mainCamera = (Camera)EditorGUILayout.ObjectField("Main Camera", mainCamera, typeof(Camera), true);
        resetRuby = EditorGUILayout.ToggleLeft("Reset Ruby position to (-10, -4, 0)", resetRuby);
        syncCamera = EditorGUILayout.ToggleLeft("Sync CameraFollow bounds and Camera Size 5", syncCamera);
        EditorGUILayout.HelpBox("Ground: 28 x 18 = 504 cells (50 road cells). Water: 7 x 5 = 35 cells. Water will block the full cell. Map boundaries/decorations are not generated.", MessageType.Info);
        using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
            if (GUILayout.Button("GENERATE MAP V2", GUILayout.Height(36))) Generate();
        EditorGUILayout.EndScrollView();
    }

    private static string Normalize(string value)
    {
        return new string(value.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
    }

    private static Texture2D FindTexture(string fileName)
    {
        var matches = AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets" })
            .Select(AssetDatabase.GUIDToAssetPath)
            .Where(path => Normalize(Path.GetFileNameWithoutExtension(path)) == Normalize(fileName))
            .Distinct().ToArray();
        // Never guess when duplicate names exist. User can drag the right source.
        return matches.Length == 1 ? AssetDatabase.LoadAssetAtPath<Texture2D>(matches[0]) : null;
    }

    private static T[] SceneComponents<T>() where T : Component
    {
        return SceneManager.GetActiveScene().GetRootGameObjects()
            .SelectMany(root => root.GetComponentsInChildren<T>(true)).ToArray();
    }

    private static T Only<T>(T[] matches) where T : UnityEngine.Object
    {
        return matches.Length == 1 ? matches[0] : null;
    }

    private void AutoFind()
    {
        ground = Only(SceneComponents<Tilemap>().Where(t => t.name == "Ground").ToArray());
        water = Only(SceneComponents<Tilemap>().Where(t => t.name == "Water").ToArray());
        ruby = Only(SceneComponents<Transform>().Where(t => t.name == "Ruby").ToArray());
        mainCamera = Only(SceneComponents<Camera>().Where(c => c.name == "Main Camera").ToArray());
        soilSheet = FindTexture("FloorBricksToGrassSquare");
        roadTexture = FindTexture("FirstTile");
        waterSheet = FindTexture("FloorWaterSquareCorners");
        scanMessage = "Auto Find complete. If a field is None, drag the correct scene object or PNG into it.";
        Repaint();
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static bool Near(float a, float b) { return Mathf.Abs(a - b) < 0.01f; }
    private static bool IdentityLocal(Transform t)
    {
        return t.localPosition.sqrMagnitude < 0.000001f &&
               Quaternion.Angle(t.localRotation, Quaternion.identity) < 0.01f &&
               (t.localScale - Vector3.one).sqrMagnitude < 0.000001f;
    }

    private static Sprite[,] ReadSprites(Texture2D tex, int count)
    {
        Require(tex != null, "Assign all three source textures first.");
        string path = AssetDatabase.GetAssetPath(tex);
        Require(!string.IsNullOrEmpty(path), "Source texture must be an asset in Project.");
        var importer = AssetImporter.GetAtPath(path) as TextureImporter;
        Require(importer != null && importer.textureType == TextureImporterType.Sprite &&
                Near(importer.spritePixelsPerUnit, 64), tex.name + ": set Sprite, PPU 64, then Apply.");
        Require(importer.spriteImportMode == (count == 1 ? SpriteImportMode.Single : SpriteImportMode.Multiple),
            tex.name + ": check Sprite Mode and Apply.");
        Require(tex.width == 64 * count && tex.height == 64 * count,
            tex.name + ": expected " + (64 * count) + " x " + (64 * count) + " pixels.");
        var sprites = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Sprite>().ToArray();
        Require(sprites.Length == count * count, tex.name + ": expected " + (count * count) + " sprites. Slice 64 x 64 and Apply.");
        var result = new Sprite[count, count];
        foreach (Sprite s in sprites)
        {
            Rect r = s.rect;
            int x = Mathf.RoundToInt(r.x / 64f), y = Mathf.RoundToInt(r.y / 64f);
            Require(x >= 0 && y >= 0 && x < count && y < count && Near(r.x, x * 64) && Near(r.y, y * 64) &&
                    Near(r.width, 64) && Near(r.height, 64) && Near(s.pixelsPerUnit, 64) &&
                    Near(s.pivot.x, 32) && Near(s.pivot.y, 32), tex.name + ": expected 64x64 cells, no offset/padding, Center pivot.");
            Require(result[x, y] == null, tex.name + ": duplicate sprite cell.");
            result[x, y] = s;
        }
        return result;
    }

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = path.Substring(0, path.LastIndexOf('/'));
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, path.Substring(path.LastIndexOf('/') + 1));
    }

    private static Tile GetOrCreateTile(string name, Sprite sprite, Tile.ColliderType collider)
    {
        string path = Output + "/" + name + ".asset";
        var existing = AssetDatabase.LoadAssetAtPath<Tile>(path);
        // Reuse identical generated assets, but do not overwrite user modifications.
        if (existing != null && existing.sprite == sprite && existing.colliderType == collider &&
            existing.color == Color.white && existing.transform == Matrix4x4.identity &&
            existing.gameObject == null) return existing;
        if (AssetDatabase.LoadMainAssetAtPath(path) != null || File.Exists(path))
            path = AssetDatabase.GenerateUniqueAssetPath(path);
        var tile = CreateInstance<Tile>();
        tile.name = Path.GetFileNameWithoutExtension(path);
        tile.sprite = sprite;
        tile.color = Color.white;
        tile.transform = Matrix4x4.identity;
        tile.colliderType = collider;
        AssetDatabase.CreateAsset(tile, path);
        return tile;
    }

    private static T GetOrAdd<T>(GameObject obj) where T : Component
    {
        var component = obj.GetComponent<T>();
        return component != null ? component : Undo.AddComponent<T>(obj);
    }

    private static void SetupRenderer(Tilemap map, int order)
    {
        TilemapRenderer renderer = map.GetComponent<TilemapRenderer>();
        Undo.RecordObject(renderer, "Map sorting");
        renderer.sortingLayerName = "Default";
        renderer.sortingOrder = order;
        renderer.enabled = true;
        map.tileAnchor = new Vector3(0.5f, 0.5f, 0f);
        map.color = Color.white;
        EditorUtility.SetDirty(renderer);
    }

    private static void SetupWaterPhysics(Tilemap map)
    {
        var body = GetOrAdd<Rigidbody2D>(map.gameObject);
        Undo.RecordObject(body, "Water physics");
        body.bodyType = RigidbodyType2D.Static;
        body.simulated = true;
        var tileCollider = GetOrAdd<TilemapCollider2D>(map.gameObject);
        var composite = GetOrAdd<CompositeCollider2D>(map.gameObject);
        Undo.RecordObject(tileCollider, "Water collider");
        Undo.RecordObject(composite, "Water composite");
        tileCollider.enabled = true;
        composite.enabled = true;
        composite.isTrigger = false;
        composite.geometryType = CompositeCollider2D.GeometryType.Polygons;
        composite.generationType = CompositeCollider2D.GenerationType.Synchronous;
        tileCollider.offset = Vector2.zero;
        composite.offset = Vector2.zero;
        tileCollider.isTrigger = false;
#if UNITY_6000_0_OR_NEWER
        tileCollider.compositeOperation = Collider2D.CompositeOperation.Merge;
#else
        tileCollider.usedByComposite = true;
#endif
        tileCollider.ProcessTilemapChanges();
        EditorUtility.SetDirty(body);
        EditorUtility.SetDirty(tileCollider);
        EditorUtility.SetDirty(composite);
    }

    private SerializedObject GetCameraFollow()
    {
        Require(mainCamera != null && ruby != null, "Camera sync requires Main Camera and Ruby scene objects (or untick Sync CameraFollow).");
        var follow = mainCamera.GetComponents<MonoBehaviour>()
            .FirstOrDefault(b => b != null && b.GetType().Name == "CameraFollow");
        Require(follow != null, "Attach CameraFollow to Main Camera first (or untick Sync CameraFollow).");
        var so = new SerializedObject(follow);
        foreach (var field in new[] { "target", "clampToMap", "mapMin", "mapMax" })
            Require(so.FindProperty(field) != null, "CameraFollow field missing: " + field + ". Use V2 or untick camera sync.");
        return so;
    }

    private void Generate()
    {
        int group = -1;
        try
        {
            Require(!EditorApplication.isPlayingOrWillChangePlaymode, "Stop Play Mode first.");
            var scene = SceneManager.GetActiveScene();
            Require(scene.IsValid() && scene.isLoaded && scene.name == "MainScene", "Open MainScene before generating.");
            Require(PrefabStageUtility.GetCurrentPrefabStage() == null, "Exit Prefab Mode first.");
            Require(ground != null && water != null && ground != water, "Assign two different Tilemaps: Ground and Water.");
            Require(ground.name == "Ground" && water.name == "Water", "Tilemaps must be named Ground and Water.");
            Require(ground.gameObject.scene == scene && water.gameObject.scene == scene && ground.gameObject.activeInHierarchy && water.gameObject.activeInHierarchy,
                "Ground and Water must be active objects in MainScene.");
            var parent = ground.transform.parent;
            Require(parent != null && water.transform.parent == parent, "Ground and Water must share the same Grid parent.");
            var grid = parent.GetComponent<Grid>();
            Require(grid != null && parent.parent == null && IdentityLocal(parent) && IdentityLocal(ground.transform) && IdentityLocal(water.transform),
                "Grid, Ground and Water must have position/rotation 0 and scale 1, with Grid at scene root.");
            Require(grid.cellLayout == GridLayout.CellLayout.Rectangle && grid.cellSwizzle == GridLayout.CellSwizzle.XYZ &&
                Near(grid.cellSize.x, 1) && Near(grid.cellSize.y, 1) && grid.cellGap.sqrMagnitude < 0.000001f,
                "Grid must be Rectangle, XYZ, Cell Size X/Y=1, Cell Gap 0.");
            Require(ground.orientation == Tilemap.Orientation.XY && water.orientation == Tilemap.Orientation.XY,
                "Tilemap Orientation must be XY.");
            Require(ground.GetComponent<TilemapRenderer>() != null && water.GetComponent<TilemapRenderer>() != null,
                "Both maps require Tilemap Renderer.");
            Require(ground.GetComponents<Collider2D>().Length == 0 && ground.GetComponent<Rigidbody2D>() == null,
                "Ground must have no Collider2D or Rigidbody2D. Remove those from Ground manually if added by mistake.");
            Require(water.GetComponents<Collider2D>().All(c => c is TilemapCollider2D || c is CompositeCollider2D),
                "Water has an unexpected Collider2D. Inspect it before building.");
            Require(water.GetComponents<TilemapCollider2D>().Length <= 1 && water.GetComponents<CompositeCollider2D>().Length <= 1,
                "Water must not have duplicate collider components.");
            var soil = ReadSprites(soilSheet, 3)[1, 1];
            var road = ReadSprites(roadTexture, 1)[0, 0];
            var pond = ReadSprites(waterSheet, 3);
            if (resetRuby || syncCamera)
                Require(ruby != null && ruby.name == "Ruby" && ruby.gameObject.scene == scene, "Assign Ruby from MainScene.");
            if (syncCamera) Require(mainCamera != null && mainCamera.gameObject.scene == scene, "Assign Main Camera from MainScene.");
            SerializedObject follow = syncCamera ? GetCameraFollow() : null;
            if (!EditorUtility.DisplayDialog("Replace Ground and Water?",
                "This replaces every existing tile on both maps (including test tiles). Original PNGs, existing palette tiles, other scene objects and scripts are kept. New Tile assets are saved under " + Output + ". Continue?", "Generate", "Cancel")) return;
            EnsureFolder(Output);
            Tile soilTile = GetOrCreateTile("HW03_Soil", soil, Tile.ColliderType.None);
            Tile roadTile = GetOrCreateTile("HW03_Road", road, Tile.ColliderType.None);
            var waterTiles = new Tile[3, 3];
            for (int y = 0; y < 3; y++)
                for (int x = 0; x < 3; x++)
                    waterTiles[x, y] = GetOrCreateTile("HW03_Water_" + x + "_" + y, pond[x, y], Tile.ColliderType.Grid);
            AssetDatabase.SaveAssets();
            Undo.IncrementCurrentGroup();
            group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Ruby HW03 Generate Map V2");
            Undo.RegisterCompleteObjectUndo(new UnityEngine.Object[] { ground, water }, "Replace tiles");
            ground.ClearAllTiles();
            water.ClearAllTiles();
            SetupRenderer(ground, -10);
            SetupRenderer(water, -9);
            int groundCount = 0, roadCount = 0, pondCount = 0;
            for (int y = MinY; y <= MaxY; y++)
                for (int x = MinX; x <= MaxX; x++)
                {
                    bool isRoad = x >= -12 && x <= 12 && y >= -1 && y <= 0;
                    ground.SetTile(new Vector3Int(x, y, 0), isRoad ? roadTile : soilTile);
                    groundCount++;
                    if (isRoad) roadCount++;
                }
            // Sprite rect coordinates start at the bottom-left; use matching edge/corner tiles.
            for (int y = PondY0; y <= PondY1; y++)
                for (int x = PondX0; x <= PondX1; x++)
                {
                    int sx = x == PondX0 ? 0 : x == PondX1 ? 2 : 1;
                    int sy = y == PondY0 ? 0 : y == PondY1 ? 2 : 1;
                    water.SetTile(new Vector3Int(x, y, 0), waterTiles[sx, sy]);
                    pondCount++;
                }
            ground.CompressBounds();
            water.CompressBounds();
            ground.RefreshAllTiles();
            water.RefreshAllTiles();
            SetupWaterPhysics(water);
            if (resetRuby)
            {
                Undo.RecordObject(ruby, "Reset Ruby spawn");
                ruby.position = new Vector3(-10, -4, 0);
                PrefabUtility.RecordPrefabInstancePropertyModifications(ruby);
            }
            if (syncCamera)
            {
                Undo.RecordObjects(new UnityEngine.Object[] { mainCamera, mainCamera.transform, follow.targetObject }, "Sync camera");
                mainCamera.orthographic = true;
                mainCamera.orthographicSize = 5;
                mainCamera.transform.rotation = Quaternion.identity;
                float halfWidth = 5f * Mathf.Max(0.01f, mainCamera.aspect);
                float cx = halfWidth >= 14 ? 0 : Mathf.Clamp(ruby.position.x, -14 + halfWidth, 14 - halfWidth);
                mainCamera.transform.position = new Vector3(cx, Mathf.Clamp(ruby.position.y, -4, 4), -10);
                follow.Update();
                follow.FindProperty("target").objectReferenceValue = ruby;
                follow.FindProperty("clampToMap").boolValue = true;
                follow.FindProperty("mapMin").vector2Value = new Vector2(-14, -9);
                follow.FindProperty("mapMax").vector2Value = new Vector2(14, 9);
                follow.ApplyModifiedProperties();
                PrefabUtility.RecordPrefabInstancePropertyModifications(mainCamera);
                PrefabUtility.RecordPrefabInstancePropertyModifications(mainCamera.transform);
            }
            Require(groundCount == 504 && roadCount == 50 && pondCount == 35, "Unexpected map cell count.");
            EditorUtility.SetDirty(ground);
            EditorUtility.SetDirty(water);
            EditorSceneManager.MarkSceneDirty(scene);
            Undo.CollapseUndoOperations(group);
            Selection.activeGameObject = ground.gameObject;
            SceneView.RepaintAll();
            Debug.Log("[Ruby HW03] Map generated: Ground 504 (soil 454 + road 50), Water 35. Save scene (Ctrl+S) and test movement/collision.");
            EditorUtility.DisplayDialog("Map V2 generated", "Ground: 504 (454 soil + 50 road)\nWater: 35\nWater collider: Static + Composite\n\nClose window, select Ground and press F in Scene view. Ctrl+S, then Play and test. Add boundaries/decorations later.", "OK");
        }
        catch (Exception e)
        {
            if (group >= 0) Undo.RevertAllDownToGroup(group);
            Debug.LogError("[Ruby HW03] " + e.Message);
            EditorUtility.DisplayDialog("Cannot generate map", e.Message + "\n\nCheck the settings and try again. Newly created tile assets, if any, may remain in HW03_AutoMap.", "OK");
        }
    }
}
