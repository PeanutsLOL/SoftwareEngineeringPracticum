using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// 把 BuildSites 下的地块按类型重命名（Tile_Grass_xx / Tile_StoneRoad_xx / Tile_TowerWall_xx），
/// 并把当前场景里的地块布局同步回 pad 计划 JSON，保证以后重跑 CanyonPadBuilder 不会回到旧布局。
/// 菜单：Tools/Tower6/Canyon/Rename Pads By Slot
public static class CanyonPadRename
{
    private const string ScenePath = "Assets/Scenes/SampleScene.unity";
    private const string WorkPlanPath = @"E:\untiy\_work\canyon_geo\pad_plan_current.json";
    private const string AssetPlanPath = "Assets/Canyon/Editor/canyon_pad_plan.json";

    [Serializable]
    private class PadEntry
    {
        public string name;
        public string kind;
        public float x, y, z, rot, sx, sz;
    }

    [Serializable]
    private class PadPlan
    {
        public PadEntry[] pads;
    }

    private class Item
    {
        public Transform tr;
        public MapCube cube;
        public string slot;
    }

    [MenuItem("Tools/Tower6/Canyon/Rename Pads By Slot")]
    public static void RenameFromMenu()
    {
        DoRename();
    }

    public static void RenameFromCLI()
    {
        try
        {
            DoRename();
            EditorApplication.Exit(0);
        }
        catch (Exception e)
        {
            Debug.LogError("PAD-RENAME-ERROR " + e);
            EditorApplication.Exit(1);
        }
    }

    private static void DoRename()
    {
        var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        Transform buildSites = null;
        foreach (var root in scene.GetRootGameObjects())
        {
            if (root.name == "BuildSites") { buildSites = root.transform; break; }
        }
        if (buildSites == null) throw new Exception("找不到 BuildSites 根物体");

        var items = new List<Item>();
        foreach (Transform c in buildSites)
        {
            var mc = c.GetComponent<MapCube>();
            if (mc == null) { Debug.LogWarning("PAD-RENAME-SKIP (no MapCube) " + c.name); continue; }
            items.Add(new Item { tr = c, cube = mc, slot = mc.slot.ToString() });
        }

        var grass = items.Where(i => i.slot == "Grass")
            .OrderBy(i => Mathf.Round(i.tr.localPosition.z * 100f)).ThenBy(i => i.tr.localPosition.x).ToList();
        var road = items.Where(i => i.slot == "StoneRoad")
            .OrderBy(i => i.tr.localPosition.z).ThenBy(i => i.tr.localPosition.x).ToList();
        var tower = items.Where(i => i.slot == "TowerWall")
            .OrderBy(i => i.tr.localPosition.x).ToList();
        var groups = new List<Item>[] { grass, road, tower };

        var map = new List<string>();
        var entries = new List<PadEntry>();
        foreach (var g in groups)
        {
            int n = 0;
            foreach (var it in g)
            {
                n++;
                string newName = "Tile_" + it.slot + "_" + n.ToString("00");
                map.Add(it.tr.name + " -> " + newName);
                it.tr.name = newName;
                EditorUtility.SetDirty(it.tr.gameObject);
                entries.Add(new PadEntry
                {
                    name = newName,
                    kind = it.slot,
                    x = it.tr.localPosition.x,
                    y = it.tr.localPosition.y,
                    z = it.tr.localPosition.z,
                    rot = it.tr.localEulerAngles.y,
                    sx = it.tr.localScale.x,
                    sz = it.tr.localScale.z
                });
            }
        }

        string json = JsonUtility.ToJson(new PadPlan { pads = entries.ToArray() }, true);
        Directory.CreateDirectory(Path.GetDirectoryName(WorkPlanPath));
        File.WriteAllText(WorkPlanPath, json, new UTF8Encoding(false));
        File.WriteAllText(AssetPlanPath, json, new UTF8Encoding(false));

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.Refresh();

        Debug.Log("PAD-RENAME-OK total=" + items.Count +
            " grass=" + grass.Count + " road=" + road.Count + " tower=" + tower.Count);
        foreach (var s in map) Debug.Log("PAD-RENAME-MAP " + s);
    }
}
