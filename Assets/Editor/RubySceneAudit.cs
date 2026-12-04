using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;
using UnityEngine.UI;

// Read-only scene inspection. Not a substitute for Unity Play Mode tests.
public static class RubySceneAudit
{
    private static int warnings;
    [MenuItem("Ruby HW03/Check Scene Setup")]
    public static void CheckScene()
    {
        warnings = 0;
        var players = Object.FindObjectsOfType<RubyController>();
        var enemies = Object.FindObjectsOfType<EnemyController>();
        var sessions = Object.FindObjectsOfType<GameSession>();
        Check(players.Length == 1, "Expected exactly one active RubyController.");
        foreach (var p in players)
        {
            var rb = p.GetComponent<Rigidbody2D>();
            Check(rb != null && rb.bodyType == RigidbodyType2D.Dynamic && rb.gravityScale == 0 && rb.freezeRotation && rb.sleepMode == RigidbodySleepMode2D.NeverSleep,
                "Ruby Rigidbody2D: Dynamic, gravity 0, freeze Z, Never Sleep.", p);
            var col = p.GetComponent<BoxCollider2D>();
            Check(col != null && !col.isTrigger, "Ruby requires a solid BoxCollider2D.", p);
        }
        var maps = Object.FindObjectsOfType<Tilemap>();
        Check(maps.Any(t => t.name == "Ground" && HasTiles(t) && t.GetComponent<TilemapCollider2D>() == null), "Ground Tilemap must contain tiles and have no TilemapCollider2D.");
        Check(maps.Any(t => t.name == "Water" && HasTiles(t) && t.GetComponent<TilemapCollider2D>() != null), "Water Tilemap must contain tiles and have a TilemapCollider2D.");
        var health = Object.FindObjectsOfType<HealthCollectible>();
        var hazards = Object.FindObjectsOfType<DamageZone>();
        Check(health.Length > 0, "No HealthCollectible found.");
        Check(hazards.Length > 0, "No DamageZone found.");
        foreach (var h in health) CheckTrigger(h, true);
        foreach (var h in hazards) CheckTrigger(h, true);
        Check(enemies.Length >= 2, "Plan recommends two robots.");
        Check(enemies.Any(e => e.vertical) && enemies.Any(e => !e.vertical), "Plan recommends one horizontal and one vertical robot.");
        foreach (var e in enemies)
        {
            CheckTrigger(e, false);
            var rb = e.GetComponent<Rigidbody2D>();
            Check(rb != null && rb.bodyType == RigidbodyType2D.Dynamic && rb.gravityScale == 0 && rb.freezeRotation,
                "Robot Rigidbody2D: Dynamic, gravity 0, freeze Z.", e);
        }
        var camera = Camera.main;
        Check(camera != null && camera.orthographic, "Main Camera must be tagged MainCamera and Orthographic.");
        if (camera != null)
        {
            var follow = camera.GetComponent<CameraFollow>();
            Check(follow != null, "CameraFollow recommended before full-map test.", camera);
            if (follow != null) Reference(follow, "target");
        }
        foreach (var hud in Object.FindObjectsOfType<HealthHUD>())
        {
            Reference(hud, "ruby"); Reference(hud, "fill");
            var fill = new SerializedObject(hud).FindProperty("fill").objectReferenceValue as Image;
            if (fill != null) Check(fill.type == Image.Type.Filled, "Health HUD fill Image Type must be Filled.", hud);
        }
        var gears = Object.FindObjectsOfType<GearCollectible>();
        var gates = Object.FindObjectsOfType<ExitGate>();
        if (sessions.Length > 0 || gears.Length > 0 || gates.Length > 0)
        {
            Check(sessions.Length == 1, "Mission requires one GameSession.");
            foreach (var s in sessions)
            {
                Reference(s, "ruby"); Reference(s, "gearText"); Reference(s, "resultPanel"); Reference(s, "resultText");
                int required = new SerializedObject(s).FindProperty("requiredGears").intValue;
                Check(gears.Length == required, "Number of active gears must equal requiredGears.", s);
            }
            Check(gates.Length == 1, "Mission plan requires one ExitGate.");
            foreach (var g in gears) { CheckTrigger(g, true); Reference(g, "session"); }
            foreach (var g in gates) { CheckTrigger(g, true); Reference(g, "session"); }
            string scenePath = SceneManager.GetActiveScene().path;
            Check(EditorBuildSettings.scenes.Any(s => s.enabled && s.path == scenePath), "Add active scene to Build Settings before testing R.");
        }
        foreach (var npc in Object.FindObjectsOfType<NPCDialogue>())
        {
            Reference(npc, "panel");
            var c = npc.GetComponent<CircleCollider2D>();
            Check(c != null && c.isTrigger, "Dialogue requires CircleCollider2D Is Trigger.", npc);
            if (sessions.Length == 1) Reference(npc, "session");
        }
        Debug.Log($"Ruby HW03 scene audit: {warnings} warning(s). Read-only checks; runtime tests still required.");
    }
    private static bool HasTiles(Tilemap map)
    {
        foreach (var pos in map.cellBounds.allPositionsWithin)
            if (map.HasTile(pos)) return true;
        return false;
    }
    private static void Reference(Component target, string field)
    {
        var property = new SerializedObject(target).FindProperty(field);
        Check(property != null && property.objectReferenceValue != null, $"Assign {target.GetType().Name}.{field} in Inspector.", target);
    }
    private static void CheckTrigger(Component target, bool expected)
    {
        var c = target.GetComponent<BoxCollider2D>();
        Check(c != null && c.isTrigger == expected, $"{target.name}: BoxCollider2D Is Trigger must be {expected}.", target);
    }
    private static void Check(bool condition, string message, Object context = null)
    {
        if (condition) return;
        warnings++;
        Debug.LogWarning(message, context);
    }
}
