using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// 按 E:\untiy\_work\canyon_geo\plan_pads.py 生成的 pad 计划，重建 BuildSites 下的 Tile_Build_* 占位地块。
/// 菜单：Tools/Tower6/Canyon/Build Pads From Plan
/// 命令行：-executeMethod CanyonPadBuilder.BuildFromCLI
/// 地块位置 / 尺寸 / 朝向来自 Assets/Canyon/Editor/canyon_pad_plan.json（由 plan_pads.py 的 pad_plan.json 去掉 route 后得到）。
/// 地块类型通过 MapCube.slot 写入；颜色通过每类一个 Standard 材质区分（CanyonPad_Grass / CanyonPad_StoneRoad / CanyonPad_TowerWall）。
/// </summary>
public static class CanyonPadBuilder
{
    private const string ScenePath = "Assets/Scenes/SampleScene.unity";
    private const string PlanPath = "Assets/Canyon/Editor/canyon_pad_plan.json";
    private const string PrefabPath = "Assets/Prefab/MapCube.prefab";
    private const string BaseMatPath = "Assets/Canyon/CanyonBuildPad.mat";
    private const string MatDir = "Assets/Canyon";

    private const float PadScaleY = 0.12f;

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

    private static readonly Dictionary<string, Color> KindColors = new Dictionary<string, Color>
    {
        { "Grass", new Color(0.44f, 0.58f, 0.35f, 1f) },       // 草地：柔和的草绿
        { "StoneRoad", new Color(0.70f, 0.60f, 0.43f, 1f) },   // 石头路：暖沙色（沿用原来的 CanyonBuildPad 色）
        { "TowerWall", new Color(0.43f, 0.54f, 0.64f, 1f) },   // 塔楼/城墙：石蓝灰
    };

    [MenuItem("Tools/Tower6/Canyon/Build Pads From Plan")]
    public static void BuildFromMenu()
    {
        Build(true);
    }

    public static void BuildFromCLI()
    {
        try
        {
            Build(false);
            EditorApplication.Exit(0);
        }
        catch (Exception e)
        {
            Debug.LogError("PAD-BUILD-FAIL " + e);
            EditorApplication.Exit(1);
        }
    }

    private static MapCubeSlot KindToSlot(string kind)
    {
        switch (kind)
        {
            case "StoneRoad": return MapCubeSlot.StoneRoad;
            case "TowerWall": return MapCubeSlot.TowerWall;
            default: return MapCubeSlot.Grass;
        }
    }

    private static Material EnsureKindMaterial(string kind, Material baseMat)
    {
        string path = MatDir + "/CanyonPad_" + kind + ".mat";
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            mat = new Material(baseMat);
            mat.name = "CanyonPad_" + kind;
            AssetDatabase.CreateAsset(mat, path);
        }
        Color c;
        if (!KindColors.TryGetValue(kind, out c)) c = Color.white;
        mat.SetColor("_Color", c);
        mat.SetFloat("_Glossiness", 0.12f);
        mat.SetFloat("_Metallic", 0f);
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static void Build(bool interactive)
    {
        // 1) 场景
        var scene = EditorSceneManager.GetActiveScene();
        if (scene.path != ScenePath)
            scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

        var plan = JsonUtility.FromJson<PadPlan>(File.ReadAllText(PlanPath));
        if (plan == null || plan.pads == null || plan.pads.Length == 0)
            throw new Exception("pad plan 为空或解析失败: " + PlanPath);

        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        var baseMat = AssetDatabase.LoadAssetAtPath<Material>(BaseMatPath);
        if (prefab == null) throw new Exception("找不到 MapCube 预制体: " + PrefabPath);
        if (baseMat == null) throw new Exception("找不到底色材质: " + BaseMatPath);

        // 2) 材质（每类一个，颜色与背景协调但互不相同）
        var mats = new Dictionary<string, Material>();
        foreach (var kind in new[] { "Grass", "StoneRoad", "TowerWall" })
            mats[kind] = EnsureKindMaterial(kind, baseMat);

        // 3) 找 BuildSites
        Transform buildSites = null;
        foreach (var root in scene.GetRootGameObjects())
        {
            if (root.name == "BuildSites") { buildSites = root.transform; break; }
        }
        if (buildSites == null) throw new Exception("场景里找不到 BuildSites 根物体");

        // 4) 清空旧地块
        int removed = 0;
        while (buildSites.childCount > 0)
        {
            UnityEngine.Object.DestroyImmediate(buildSites.GetChild(0).gameObject);
            removed++;
        }

        // 5) 按计划生成
        int created = 0;
        int grass = 0, road = 0, tower = 0;
        foreach (var p in plan.pads)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, buildSites);
            go.name = p.name;
            go.transform.localPosition = new Vector3(p.x, p.y, p.z);
            go.transform.localRotation = Quaternion.Euler(0f, p.rot, 0f);
            go.transform.localScale = new Vector3(p.sx, PadScaleY, p.sz);

            var mc = go.GetComponent<MapCube>();
            if (mc == null) throw new Exception("MapCube 预制体缺少 MapCube 组件: " + p.name);
            var slot = KindToSlot(p.kind);
            mc.slot = slot;

            // 用 SerializedObject 写入 slot，确保 PrefabInstance 上生成 property override。
            var so = new SerializedObject(mc);
            so.FindProperty("slot").enumValueIndex = (int)slot;
            so.ApplyModifiedPropertiesWithoutUndo();

            // 材质覆盖
            var rend = go.GetComponent<Renderer>();
            if (rend == null) rend = go.GetComponentInChildren<Renderer>(true);
            if (rend == null) throw new Exception("地块没有 Renderer: " + p.name);
            var soR = new SerializedObject(rend);
            var arr = soR.FindProperty("m_Materials");
            if (arr == null || arr.arraySize == 0) throw new Exception("Renderer 没有材质槽: " + p.name);
            arr.GetArrayElementAtIndex(0).objectReferenceValue = mats[p.kind];
            soR.ApplyModifiedPropertiesWithoutUndo();

            created++;
            if (slot == MapCubeSlot.Grass) grass++;
            else if (slot == MapCubeSlot.StoneRoad) road++;
            else tower++;
        }

        // 6) 保存
        EditorSceneManager.MarkSceneDirty(scene);
        if (!EditorSceneManager.SaveScene(scene))
            throw new Exception("保存场景失败: " + ScenePath);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Debug.Log("PAD-BUILD-OK created=" + created + " (Grass=" + grass + ", StoneRoad=" + road + ", TowerWall=" + tower +
                  ") removedOld=" + removed + " prefab=" + prefab.name + " planPads=" + plan.pads.Length);
        if (interactive)
            EditorUtility.DisplayDialog("Canyon Pad Builder",
                "已按计划重建 " + created + " 个占位地块：\n草地 " + grass + " / 石头路 " + road + " / 塔楼城墙 " + tower, "好");
    }

    /// <summary>只读核对：打印当前场景 BuildSites 下的数量、类型、材质与是否落在 Terrain 以外。</summary>
    public static void VerifyFromCLI()
    {
        try
        {
            var scene = EditorSceneManager.GetActiveScene();
            if (scene.path != ScenePath)
                scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            Transform buildSites = null;
            foreach (var root in scene.GetRootGameObjects())
                if (root.name == "BuildSites") { buildSites = root.transform; break; }
            if (buildSites == null) throw new Exception("no BuildSites");

            int grass = 0, road = 0, tower = 0, nonPrefab = 0, missing = 0, noRenderer = 0;
            var matNames = new HashSet<string>();
            for (int i = 0; i < buildSites.childCount; i++)
            {
                var c = buildSites.GetChild(i);
                var mc = c.GetComponent<MapCube>();
                if (mc == null) { missing++; Debug.Log("PAD-VERIFY-MISSING " + c.name); continue; }
                if (PrefabUtility.GetCorrespondingObjectFromSource(c.gameObject) == null) nonPrefab++;
                if (mc.slot == MapCubeSlot.Grass) grass++;
                else if (mc.slot == MapCubeSlot.StoneRoad) road++;
                else tower++;
                var r = c.GetComponent<Renderer>();
                if (r == null) noRenderer++; else matNames.Add(r.sharedMaterial != null ? r.sharedMaterial.name : "null");
                Debug.Log("PAD " + c.name + " kind=" + mc.slot + " pos=" + c.localPosition.ToString("F3") +
                          " rot=" + c.localEulerAngles.ToString("F2") + " scale=" + c.localScale.ToString("F3") +
                          " layer=" + c.gameObject.layer + " mat=" + (r && r.sharedMaterial ? r.sharedMaterial.name : "null") +
                          " prefab=" + (PrefabUtility.GetCorrespondingObjectFromSource(c.gameObject) != null) +
                          " xRay=" + (c.GetComponent<Collider>() != null));
            }
            Debug.Log("PAD-VERIFY total=" + buildSites.childCount + " grass=" + grass + " road=" + road + " tower=" + tower +
                      " nonPrefab=" + nonPrefab + " missing=" + missing + " noRenderer=" + noRenderer +
                      " mats=" + string.Join(",", matNames));
            EditorApplication.Exit(0);
        }
        catch (Exception e)
        {
            Debug.LogError("PAD-VERIFY-FAIL " + e);
            EditorApplication.Exit(1);
        }
    }
}
