using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// One-shot (re-runnable) integration of the TeamDemo "Canyon" art pack into the Tower scene.
/// Run in batch mode:
///   Unity.exe -batchmode -projectPath ...\Projects\Tower6 -executeMethod CanyonIntegration.Apply -quit
/// The caller is expected to restore Assets/Scenes/SampleScene.unity from the pre-integration
/// snapshot before running this, so the transform is deterministic.
/// </summary>
public static class CanyonIntegration
{
    public const string ScenePath = "Assets/Scenes/SampleScene.unity";
    public const string PrefabPath = "Assets/Canyon/Generated/Canyon.prefab";
    public const string MapCubePrefabPath = "Assets/Prefab/MapCube.prefab";
    private const string LogPath = @"E:\untiy\_work\canyon_integration.log";

    // TeamDemo canyon review camera (from Assets/Canyon/Editor/Scene.json):
    // camera = (0,45.886116,-65.532166), forward = (0,-0.573576,0.819152), placed forward*48
    public static readonly Vector3 CamPos = new Vector3(0f, 18.3545f, -26.213f);
    public static readonly Vector3 CamForward = new Vector3(0f, -0.573576f, 0.819152f);
    public const float CamFov = 60f;
    public static readonly Vector3 SunDir = new Vector3(0.586504f, -0.626299f, -0.513578f);

    [MenuItem("Tools/Canyon/Apply Integration")]
    public static void Apply()
    {
        StringBuilder log = new StringBuilder();
        try
        {
            ApplyInternal(log);
            log.AppendLine("RESULT OK");
        }
        catch (Exception e)
        {
            log.AppendLine("RESULT FAILED " + e);
            Debug.LogError("[CanyonIntegration] FAILED " + e);
        }
        System.IO.File.WriteAllText(LogPath, log.ToString(), new UTF8Encoding(false));
        Debug.Log("[CanyonIntegration]\n" + log);
        EditorApplication.Exit(log.ToString().Contains("RESULT OK") ? 0 : 1);
    }

    private static void ApplyInternal(StringBuilder log)
    {
        Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        GameObject canyonPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        if (canyonPrefab == null) throw new Exception("Canyon prefab not found at " + PrefabPath);
        GameObject cubePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(MapCubePrefabPath);
        if (cubePrefab == null) throw new Exception("MapCube prefab not found at " + MapCubePrefabPath);

        // ---- 1. placeholder roots to drop ----
        foreach (string name in new[] { "MapCube", "RoadCube", "Plane" })
        {
            GameObject old = GameObject.Find(name);
            if (old == null) { log.AppendLine("placeholder missing: " + name); continue; }
            log.AppendLine("removing placeholder root: " + old.name + " layer=" + old.layer);
            UnityEngine.Object.DestroyImmediate(old);
        }
        GameObject oldWaypoints = GameObject.Find("Waypoints");
        if (oldWaypoints != null) { log.AppendLine("removing old Waypoints"); UnityEngine.Object.DestroyImmediate(oldWaypoints); }

        // ---- 2. instantiate canyon ----
        GameObject canyon = (GameObject)PrefabUtility.InstantiatePrefab(canyonPrefab);
        canyon.name = "CanyonMap";
        canyon.transform.position = Vector3.zero;
        canyon.transform.rotation = Quaternion.identity;
        canyon.transform.localScale = Vector3.one;
        log.AppendLine("canyon instantiated: " + canyon.name + " children=" + canyon.transform.childCount);

        Transform route = canyon.transform.Find("Route");
        Transform sites = canyon.transform.Find("Sites");
        if (route == null) throw new Exception("Route not found under CanyonMap");
        if (sites == null) throw new Exception("Sites not found under CanyonMap");
        log.AppendLine("Route children=" + route.childCount + " Sites children=" + sites.childCount);

        // ---- 3. waypoints: one child per canyon route point, ordered ----
        GameObject wpRoot = new GameObject("Waypoints");
        wpRoot.transform.position = Vector3.zero;
        wpRoot.AddComponent<Waypoints>();
        List<Transform> routeKids = new List<Transform>();
        foreach (Transform t in route) routeKids.Add(t);
        routeKids.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
        var wpSb = new StringBuilder();
        for (int i = 0; i < routeKids.Count; i++)
        {
            GameObject wp = new GameObject("WP_" + i.ToString("00"));
            wp.transform.SetParent(wpRoot.transform, false);
            wp.transform.position = routeKids[i].position;
            if (i < 3 || i >= routeKids.Count - 2)
                wpSb.Append("[" + i + "] " + wp.transform.position.ToString("0.00") + " ");
        }
        log.AppendLine("Waypoints=" + routeKids.Count + " " + wpSb);

        // ---- 4. start / end markers ----
        GameObject start = GameObject.Find("Start");
        if (start != null) start.transform.position = routeKids[0].position;
        GameObject end = GameObject.Find("End");
        if (end != null) end.transform.position = routeKids[routeKids.Count - 1].position;
        log.AppendLine("Start=" + (start != null ? start.transform.position.ToString("0.00") : "null") +
                       " End=" + (end != null ? end.transform.position.ToString("0.00") : "null"));

        // ---- 5. build sites: MapCube pads on the 6 canyon Site positions ----
        GameObject sitesRoot = new GameObject("BuildSites");
        sitesRoot.transform.position = Vector3.zero;
        int siteLayer = LayerMask.NameToLayer("MapCube");
        if (siteLayer < 0) throw new Exception("Layer MapCube not defined");
        int n = 0;
        foreach (Transform siteNode in sites)
        {
            if (!siteNode.name.StartsWith("Site")) continue;
            GameObject pad = (GameObject)PrefabUtility.InstantiatePrefab(cubePrefab);
            pad.name = "Tile_Build_" + n.ToString("00");
            pad.transform.SetParent(sitesRoot.transform, false);
            pad.transform.position = siteNode.position;
            pad.transform.rotation = Quaternion.identity;
            // MapCube prefab is 4x1x4 units at scale (4,1,4); canyon site box is 1.86 x 0.1 x 1.86.
            pad.transform.localScale = new Vector3(1.86f, 0.12f, 1.86f);
            pad.layer = siteLayer;
            foreach (Transform ch in pad.transform) SetLayerRecursive(ch, siteLayer);
            log.AppendLine("  site " + n + " <- " + siteNode.name + " pos=" + pad.transform.position.ToString("0.00"));
            n++;
        }
        log.AppendLine("BuildSites=" + n);

        // ---- 6. camera ----
        Camera cam = Camera.main;
        if (cam == null) throw new Exception("Main Camera not found");
        cam.transform.position = CamPos;
        cam.transform.rotation = Quaternion.LookRotation(CamForward.normalized, Vector3.up);
        cam.fieldOfView = CamFov;
        log.AppendLine("camera pos=" + cam.transform.position.ToString("0.00") + " euler=" + cam.transform.eulerAngles.ToString("0.00") + " fov=" + cam.fieldOfView);

        // ---- 7. sun ----
        Light sun = null;
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            var l = root.GetComponentInChildren<Light>(true);
            if (l != null && l.type == LightType.Directional) { sun = l; break; }
        }
        if (sun != null)
        {
            sun.transform.rotation = Quaternion.LookRotation(SunDir.normalized, Vector3.up);
            sun.color = new Color(1f, 0.96f, 0.88f);
            sun.intensity = 1.35f;
            sun.shadows = LightShadows.Soft;
            log.AppendLine("sun " + sun.name + " euler=" + sun.transform.eulerAngles.ToString("0.00"));
        }

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        log.AppendLine("scene saved");
    }

    private static void SetLayerRecursive(Transform t, int layer)
    {
        t.gameObject.layer = layer;
        foreach (Transform c in t) SetLayerRecursive(c, layer);
    }
}
