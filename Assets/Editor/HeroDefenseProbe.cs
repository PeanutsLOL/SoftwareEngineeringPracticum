using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>One-off scene geometry probe used to fit the new hero gameplay on the canyon map.</summary>
public static class HeroDefenseProbe
{
    public static void Dump()
    {
        Scene scene = EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity", OpenSceneMode.Single);
        StringBuilder sb = new StringBuilder();
        Waypoints wp = UnityEngine.Object.FindFirstObjectByType<Waypoints>(FindObjectsInactive.Include);
        List<Vector3> path = new List<Vector3>();
        if (wp != null)
        {
            Transform route = wp.transform;
            for (int i = 0; i < route.childCount; i++)
                path.Add(route.GetChild(i).position);
        }
        sb.AppendLine("== ROOTS ==");
        foreach (GameObject go in scene.GetRootGameObjects())
            sb.AppendLine(go.name + " @ " + go.transform.position + " children=" + go.transform.childCount);
        sb.AppendLine("== WAYPOINTS ==");
        Waypoints legacy = UnityEngine.Object.FindFirstObjectByType<Waypoints>(FindObjectsInactive.Include);
        foreach (Transform t in scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Transform>(true)).Where(t => t.name.StartsWith("WP_")).OrderBy(t => t.GetSiblingIndex()))
            sb.AppendLine(t.name + " " + t.position.ToString("F2") + " parent=" + t.parent.name);
        if (legacy != null)
        {
            sb.AppendLine("Waypoints comp on " + legacy.name + " rt=" + legacy.transform.position);
            foreach (Transform t in legacy.GetComponentsInChildren<Transform>(true))
                sb.AppendLine("  W " + t.name + " " + t.position.ToString("F2"));
        }
        sb.AppendLine("== START/END ==");
        GameObject st = GameObject.Find("Start"), en = GameObject.Find("End");
        if (st != null) sb.AppendLine("Start " + st.transform.position);
        if (en != null) sb.AppendLine("End " + en.transform.position);
        sb.AppendLine("== TILES ==");
        foreach (MapCube cube in UnityEngine.Object.FindObjectsByType<MapCube>(FindObjectsInactive.Include, FindObjectsSortMode.None).OrderBy(c => c.name))
        {
            Renderer r = cube.GetComponentInChildren<Renderer>();
            Bounds b = r != null ? r.bounds : new Bounds(cube.transform.position, Vector3.zero);
            sb.AppendLine(cube.name + " slot=" + cube.slot + " pos=" + cube.transform.position.ToString("F2") + " scale=" + cube.transform.lossyScale.ToString("F2") + " bounds=" + b.center.ToString("F2") + "/" + b.size.ToString("F2"));
        }
        sb.AppendLine("== PREFABS ==");
        foreach (string filter in new[] { "KayKit_", "Enemy" })
        {
            foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Art/Characters", "Assets/Prefab" }))
            {
                string p = AssetDatabase.GUIDToAssetPath(guid);
                if (!Path.GetFileName(p).StartsWith(filter)) continue;
                GameObject go = AssetDatabase.LoadAssetAtPath<GameObject>(p);
                if (go == null) continue;
                Renderer[] rs = go.GetComponentsInChildren<Renderer>(true);
                if (rs.Length == 0) continue;
                Bounds b = rs[0].bounds;
                foreach (Renderer rr in rs) b.Encapsulate(rr.bounds);
                sb.AppendLine(p + " bounds=" + b.center.ToString("F2") + "/" + b.size.ToString("F2") + " renderers=" + rs.Length + " rootScale=" + go.transform.localScale.ToString("F2"));
                foreach (Collider c in go.GetComponentsInChildren<Collider>(true))
                    sb.AppendLine("   collider " + c.GetType().Name + " " + c.bounds.center.ToString("F2") + "/" + c.bounds.size.ToString("F2"));
            }
        }
        sb.AppendLine("== COMPONENTS ON GAMEMANAGER ==");
        GameObject gm = GameObject.Find("GameManager");
        if (gm != null) foreach (Component c in gm.GetComponents<Component>()) sb.AppendLine(c.GetType().Name + " enabled=" + (c is Behaviour bb ? bb.enabled.ToString() : "-"));
        sb.AppendLine("== BUILD SITES / OTHER VISUALS ==");
        Transform bs = GameObject.Find("BuildSites")?.transform;
        if (bs != null)
            foreach (Transform child in bs)
            {
                MeshRenderer mr = child.GetComponentInChildren<MeshRenderer>();
                if (mr != null) sb.AppendLine(child.name + " mat=" + string.Join(",", mr.sharedMaterials.Select(m => m != null ? m.name : "null")) + " color=" + (mr.sharedMaterial != null ? mr.sharedMaterial.color.ToString() : "-"));
            }
        File.WriteAllText("E:/untiy/_work/hero_probe.txt", sb.ToString());
        Debug.Log("[HeroDefenseProbe] wrote hero_probe.txt " + sb.Length);
    }
}
