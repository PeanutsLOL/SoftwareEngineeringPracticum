using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Edit-mode geometry check for the enemy grounding fix. It instantiates every enemy
/// definition, applies its real Configure() path, and verifies that the visible mesh
/// touches the waypoint ground while the collider, aim point and health-bar anchor all
/// follow the corrected body height. No play-mode scene is required.
/// </summary>
public static class HeroGroundingVerify
{
    public static string Dir
    {
        get { return Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "..", "_work", "hero_grounding")); }
    }

    public static string StatusPath { get { return Path.Combine(Dir, "status.txt"); } }

    [MenuItem("Tools/Hero Defense/Verify Enemy Grounding")]
    public static void Run()
    {
        Directory.CreateDirectory(Dir);
        var report = new StringBuilder();
        int passes = 0;
        int failures = 0;

        Action<bool, string> check = (condition, description) =>
        {
            if (condition) passes++;
            else failures++;
            report.AppendLine((condition ? "PASS | " : "FAIL | ") + description);
        };

        DefenseContent content = Resources.Load<DefenseContent>("HeroDefenseContent");
        check(content != null, "HeroDefenseContent asset is available");
        if (content != null)
        {
            DifficultyDefinition easy = content.GetDifficulty(DifficultyTier.Easy);
            foreach (EnemyKind kind in Enum.GetValues(typeof(EnemyKind)))
            {
                EnemyDefinition def = content.GetEnemy(kind);
                string label = kind.ToString();
                check(def != null && def.prefab != null, label + ": definition and prefab exist");
                if (def == null || def.prefab == null) continue;

                GameObject go = UnityEngine.Object.Instantiate(def.prefab, Vector3.zero, Quaternion.identity);
                Enemy enemy = go.GetComponent<Enemy>();
                if (enemy == null) enemy = go.AddComponent<Enemy>();

                // Record the authored scale before Configure; after Configure the root
                // must carry exactly the definition's visualScale.
                float authoredScaleY = go.transform.localScale.y;
                enemy.Configure(def, easy);
                Physics.SyncTransforms();

                Bounds bounds;
                bool hasBounds = TryGetVisualBounds(go, out bounds);
                float ground = go.transform.position.y;
                check(hasBounds, label + ": has visible mesh bounds");
                if (hasBounds)
                {
                    float footError = bounds.min.y - ground;
                    check(footError >= -0.025f && footError <= 0.08f,
                        label + ": model foot sits on the waypoint ground (minY=" + bounds.min.y.ToString("F3") + ")");
                    check(bounds.size.y > 0.5f, label + ": scaled visual has a plausible height (" + bounds.size.y.ToString("F2") + ")");
                }

                float expectedScale = authoredScaleY * Mathf.Max(0.01f, def.visualScale);
                check(Mathf.Abs(go.transform.localScale.y - expectedScale) < 0.002f,
                    label + ": configured root scale matches visualScale (" + go.transform.localScale.y.ToString("F3") + ")");

                CapsuleCollider capsule = go.GetComponent<CapsuleCollider>();
                check(capsule != null, label + ": has a capsule collider for aiming and selection");
                if (capsule != null && hasBounds)
                {
                    Bounds cb = capsule.bounds;
                    check(cb.min.y <= bounds.min.y + 0.15f && cb.max.y >= bounds.max.y - 0.15f,
                        label + ": hit collider follows the grounded visual body");
                }

                Vector3 aim = enemy.AimPoint;
                if (hasBounds)
                    check(aim.y >= bounds.min.y && aim.y <= bounds.max.y + 0.05f,
                        label + ": aim point lies inside the visible body");

                Vector3 anchor = enemy.HealthBarAnchor;
                if (hasBounds)
                {
                    check(anchor.y >= bounds.max.y + 0.15f && anchor.y <= bounds.max.y + 1.2f,
                        label + ": health bar anchor follows the head top (" + anchor.y.ToString("F2") + " vs " + bounds.max.y.ToString("F2") + ")");
                    check(anchor.y - ground <= bounds.size.y + 1.8f,
                        label + ": health bar is not floating far above the enemy");
                }

                // Configure may be called again by normal wave setup; it must be idempotent.
                float firstMin = hasBounds ? bounds.min.y : 0f;
                float firstMax = hasBounds ? bounds.max.y : 0f;
                float firstScale = go.transform.localScale.y;
                enemy.Configure(def, easy);
                Physics.SyncTransforms();
                Bounds again;
                bool hasAgain = TryGetVisualBounds(go, out again);
                check(hasAgain && Mathf.Abs((again.min.y - ground) - (firstMin - ground)) < 0.02f
                    && Mathf.Abs(again.max.y - firstMax) < 0.02f
                    && Mathf.Abs(go.transform.localScale.y - firstScale) < 0.002f,
                    label + ": reconfigure does not sink, drift or double-scale the model");

                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        report.AppendLine("PASS_COUNT=" + passes);
        report.AppendLine("FAIL_COUNT=" + failures);
        report.AppendLine("DONE");
        try
        {
            File.WriteAllText(StatusPath, report.ToString(), Encoding.UTF8);
            Debug.Log("[HeroGroundingVerify] DONE pass=" + passes + " fail=" + failures);
        }
        catch (Exception e)
        {
            Debug.LogError("[HeroGroundingVerify] Could not write status: " + e);
            failures++;
        }

        if (Application.isBatchMode) EditorApplication.Exit(failures == 0 ? 0 : 1);
    }

    private static bool TryGetVisualBounds(GameObject root, out Bounds bounds)
    {
        bounds = new Bounds(root.transform.position, Vector3.zero);
        bool any = false;
        Renderer[] rs = root.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < rs.Length; i++)
        {
            Renderer r = rs[i];
            if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
            if (!(r is MeshRenderer) && !(r is SkinnedMeshRenderer)) continue;
            if (!any)
            {
                bounds = r.bounds;
                any = true;
            }
            else
            {
                bounds.Encapsulate(r.bounds);
            }
        }
        return any;
    }
}
