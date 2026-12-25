using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Read-only analysis: dumps the CanyonMap hierarchy (light), the collision boxes, and a
/// top-down surface scan against temporary MeshColliders so we can place build pads by
/// real surface type (grass / pavers / stone architecture).
/// Nothing is saved back to the scene.
/// </summary>
public static class CanyonGeometryProbe
{
    private const string OutDir = @"E:\untiy\_work\canyon_geo";
    private const float Step = 0.25f;
    private const float XMin = -22f, XMax = 27f, ZMin = -29f, ZMax = 25f;

    public static void Run()
    {
        Directory.CreateDirectory(OutDir);
        var log = new StringBuilder();
        try
        {
            Scene scene = EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity", OpenSceneMode.Single);
            Transform root = null;
            foreach (var go in scene.GetRootGameObjects()) if (go.name == "CanyonMap") root = go.transform;
            if (root == null) throw new Exception("CanyonMap root not found");
            log.AppendLine("CanyonMap worldPos=" + root.position + " rot=" + root.eulerAngles + " lossyScale=" + root.lossyScale);

            // light hierarchy dump (names at depth <= 4, plus descendants count)
            var hb = new StringBuilder();
            DumpDepth(root, 0, 4, hb);
            File.WriteAllText(Path.Combine(OutDir, "hierarchy.txt"), hb.ToString(), new UTF8Encoding(false));

            Transform env = FindDeep(root, "Environment");
            if (env == null) throw new Exception("Environment not found");
            log.AppendLine("Environment direct children=" + env.childCount);

            // collision boxes
            Transform col = FindDeep(root, "Collision");
            var bb = new StringBuilder();
            if (col != null)
            {
                foreach (Transform c in col)
                {
                    var bc = c.GetComponent<BoxCollider>();
                    if (bc != null) bb.AppendLine(c.name + "\t" + c.position.x.ToString("F2") + "\t" + c.position.y.ToString("F2") + "\t" + c.position.z.ToString("F2") + "\t" + bc.size.x.ToString("F2") + "\t" + bc.size.y.ToString("F2") + "\t" + bc.size.z.ToString("F2") + "\t" + c.eulerAngles.y.ToString("F1") + "\ttop=" + (c.position.y + bc.size.y * Mathf.Abs(c.lossyScale.y) * 0.5f).ToString("F2"));
                }
            }
            File.WriteAllText(Path.Combine(OutDir, "boxes.txt"), bb.ToString(), new UTF8Encoding(false));

            // build temporary mesh colliders for Environment direct children (one mesh = LOD0/first)
            var scanRoot = new GameObject("__SCAN__");
            scanRoot.hideFlags = HideFlags.HideAndDontSave;
            var owners = new List<string>();
            int n = 0;
            foreach (Transform node in env)
            {
                MeshFilter mf = node.GetComponentInChildren<MeshFilter>(true);
                if (mf == null || mf.sharedMesh == null) { log.AppendLine("WARN no mesh filter under " + node.name); continue; }
                var go = new GameObject("S_" + node.name);
                go.hideFlags = HideFlags.HideAndDontSave;
                go.transform.SetParent(scanRoot.transform, false);
                go.transform.position = mf.transform.position;
                go.transform.rotation = mf.transform.rotation;
                go.transform.localScale = mf.transform.lossyScale;
                var mc = go.AddComponent<MeshCollider>();
                mc.sharedMesh = mf.sharedMesh;
                owners.Add(node.name);
                n++;
            }
            Physics.SyncTransforms();
            log.AppendLine("scan colliders=" + n);

            // grid scan
            var sb = new StringBuilder();
            sb.AppendLine("x\tz\ty\tnormalY\towner");
            var hits = new RaycastHit[64];
            int cols = 0, rows = 0;
            for (float x = XMin; x <= XMax + 0.001f; x += Step)
            {
                cols++;
                for (float z = ZMin; z <= ZMax + 0.001f; z += Step)
                {
                    rows++;
                    int count = Physics.RaycastNonAlloc(new Vector3(x, 60f, z), Vector3.down, hits, 200f, ~0, QueryTriggerInteraction.Ignore);
                    if (count <= 0) continue;
                    float best = float.NegativeInfinity; RaycastHit h = default;
                    for (int i = 0; i < count; i++)
                    {
                        // only our temporary environment-mesh colliders (skip the game's coarse
                        // COL_Ground mesh / box colliders, which sit above the real surface).
                        if (!hits[i].collider.name.StartsWith("S_")) continue;
                        if (hits[i].point.y > best) { best = hits[i].point.y; h = hits[i]; }
                    }
                    if (float.IsNegativeInfinity(best)) continue;
                    string owner = h.collider.name.StartsWith("S_") ? h.collider.name.Substring(2) : h.collider.name;
                    sb.AppendLine(x.ToString("F2") + "\t" + z.ToString("F2") + "\t" + h.point.y.ToString("F3") + "\t" + h.normal.y.ToString("F3") + "\t" + owner);
                }
            }
            File.WriteAllText(Path.Combine(OutDir, "scan.tsv"), sb.ToString(), new UTF8Encoding(false));
            log.AppendLine("scan cols=" + cols + " rows=" + rows);

            UnityEngine.Object.DestroyImmediate(scanRoot);
            log.AppendLine("RESULT OK");
        }
        catch (Exception e) { log.AppendLine("RESULT FAILED " + e); }
        System.IO.File.WriteAllText(Path.Combine(OutDir, "probe.log"), log.ToString(), new UTF8Encoding(false));
        Debug.Log("[CanyonGeometryProbe]\n" + log);
        EditorApplication.Exit(log.ToString().Contains("RESULT OK") ? 0 : 1);
    }

    private static void DumpDepth(Transform t, int depth, int maxDepth, StringBuilder sb)
    {
        if (depth > maxDepth) return;
        sb.AppendLine(new string(' ', depth * 2) + t.name + (t.gameObject.activeSelf ? "" : " [inactive]") + " children=" + t.childCount);
        if (depth == maxDepth) return;
        foreach (Transform c in t) DumpDepth(c, depth + 1, maxDepth, sb);
    }

    private static Transform FindDeep(Transform root, string name)
    {
        if (root.name == name) return root;
        foreach (Transform c in root) { var r = FindDeep(c, name); if (r != null) return r; }
        return null;
    }
}
