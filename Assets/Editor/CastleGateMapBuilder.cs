using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>
/// 一次性构建器：把 SampleScene 的旧 15x15 方块地图重排为"城堡关卡"占位布局。
/// 菜单：Tools/Tower Defense/Rebuild Map (Castle Gate Layout)
/// 命令行：Unity -batchmode -projectPath <proj> -executeMethod CastleGateMapBuilder.BuildFromCLI -quit
/// 成功后本脚本会被移除，场景里的结果不依赖本脚本。
/// </summary>
public static class CastleGateMapBuilder
{
    private const string ScenePath = "Assets/Scenes/SampleScene.unity";
    private const string PrefabPath = "Assets/Prefab/MapCube.prefab";
    private const string Folder = "Assets/MapPlaceholders";
    private const string WaterMatPath = "Assets/Material/Plane.mat";

    // ---- camera (tentative framing; ViewController only adds relative movement) ----
    private static readonly Vector3 CameraPos = new Vector3(-25f, 42f, -30f);
    private const float CameraPitch = 40f;
    private const float CameraFov = 60f;

    // ---- layout constants (must match Docs/TowerDefense/CastleGateLayout.md) ----
    private static readonly float A = 35f * Mathf.Deg2Rad;
    private static readonly Vector2 U = new Vector2(Mathf.Cos(A), -Mathf.Sin(A));
    private static readonly Vector2 V = new Vector2(Mathf.Sin(A), Mathf.Cos(A));
    private static readonly Vector2 S = new Vector2(-25f, 33f);
    private const float T0 = 2f;
    private static readonly Vector2 Gate = new Vector2(-40f, 72.6f);

    // z, xmin, xmax (cell centres)
    private static readonly int[][] Rows =
    {
        new[] { 35, -55, -25 },
        new[] { 40, -60, -20 },
        new[] { 45, -65, -15 },
        new[] { 50, -70, -10 },
        new[] { 55, -70, -10 },
        new[] { 60, -65, -15 },
        new[] { 65, -60, -20 },
        new[] { 70, -55, -25 },
    };

    // ordered from courtyard entrance to the gate
    private static readonly int[,] RoadCells =
    {
        { -25, 35 }, { -30, 40 }, { -35, 45 }, { -40, 50 },
        { -45, 55 }, { -45, 60 }, { -45, 65 }, { -40, 70 },
    };

    private static Vector2 BP(float t, float lat) => S + U * t + V * lat;

    [MenuItem("Tools/Tower Defense/Rebuild Map (Castle Gate Layout)")]
    public static void BuildFromMenu() { Build(false); }

    public static void BuildFromCLI() { Build(true); }

    private static GameObject FindRoot(Scene scene, string name)
    {
        foreach (var go in scene.GetRootGameObjects())
            if (go.name == name) return go;
        return null;
    }

    private static void Build(bool cli)
    {
        string statusFull = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "CastleGateMap.status.txt"));
        Directory.CreateDirectory(Path.GetDirectoryName(statusFull));
        var log = new StringBuilder();
        try
        {
            BuildInternal(log);
            log.Insert(0, "SUCCESS\n");
            File.WriteAllText(statusFull, log.ToString(), Encoding.UTF8);
            Debug.Log("[CastleGateMapBuilder] " + log);
        }
        catch (System.Exception e)
        {
            string failure = "FAILED\n" + e;
            File.WriteAllText(statusFull, failure, Encoding.UTF8);
            Debug.LogException(e);
            if (cli) throw;
        }
    }

    private static void BuildInternal(StringBuilder log)
    {
        // ---------------------------------------------------------------- scene
        if (!File.Exists(ScenePath)) throw new System.Exception("scene missing: " + ScenePath);
        var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        if (!scene.IsValid()) throw new System.Exception("scene failed to open");
        log.AppendLine("scene=" + scene.path);

        var mapRoot = FindRoot(scene, "MapCube");
        if (mapRoot == null) throw new System.Exception("MapCube root not found");
        var waypointsRoot = FindRoot(scene, "Waypoints");
        if (waypointsRoot == null) throw new System.Exception("Waypoints root not found");
        var startGo = FindRoot(scene, "Start");
        var endGo = FindRoot(scene, "End");
        var camGo = FindRoot(scene, "Main Camera");
        var planeGo = FindRoot(scene, "Plane");
        var gmGo = FindRoot(scene, "GameManager");
        if (startGo == null || endGo == null || camGo == null || planeGo == null || gmGo == null)
            throw new System.Exception("one of Start/End/Main Camera/Plane/GameManager roots is missing");

        // ------------------------------------------------------- prefab structure
        if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets", "MapPlaceholders");
        EnsureVisualChildOnPrefab(log);
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        if (prefab == null) throw new System.Exception("MapCube prefab missing");

        // ------------------------------------------------------------- materials
        var grassMat = EnsureMaterial("PH_Grass", new Color(0.35f, 0.46f, 0.25f, 1f), 0.05f);
        var roadMat = EnsureMaterial("PH_Road", new Color(0.56f, 0.53f, 0.47f, 1f), 0.18f);
        var bridgeMat = EnsureMaterial("PH_Bridge", new Color(0.48f, 0.32f, 0.20f, 1f), 0.15f);
        var platformMat = EnsureMaterial("PH_Platform", new Color(0.62f, 0.58f, 0.49f, 1f), 0.18f);
        var stoneMat = EnsureMaterial("PH_Stone", new Color(0.45f, 0.47f, 0.46f, 1f), 0.12f);

        // ------------------------------------------------- clear old MapCube tiles
        mapRoot.transform.position = Vector3.zero;
        mapRoot.transform.rotation = Quaternion.identity;
        mapRoot.transform.localScale = Vector3.one;
        int removed = 0;
        while (mapRoot.transform.childCount > 0)
        {
            UnityEngine.Object.DestroyImmediate(mapRoot.transform.GetChild(0).gameObject);
            removed++;
        }
        log.AppendLine("removed_old_tiles=" + removed);

        var oldRoad = FindRoot(scene, "RoadCube");
        if (oldRoad != null) { UnityEngine.Object.DestroyImmediate(oldRoad); log.AppendLine("removed RoadCube root"); }

        // ------------------------------------------------------------- tile data
        var roadSet = new HashSet<Vector2Int>();
        for (int i = 0; i < RoadCells.GetLength(0); i++) roadSet.Add(new Vector2Int(RoadCells[i, 0], RoadCells[i, 1]));

        var kinds = new List<KeyValuePair<string, Vector3>>(); // name -> world pos
        var rotY = new List<float>();

        // courtyard: buildable (cream) + road (grey stone)
        var buildIdx = 0; var roadIdx = 0;
        var courtyard = new List<Vector2Int>();
        for (int r = 0; r < Rows.Length; r++)
        {
            int z = Rows[r][0];
            for (int x = Rows[r][1]; x <= Rows[r][2]; x += 5)
            {
                var c = new Vector2Int(x, z);
                courtyard.Add(c);
                if (roadSet.Contains(c))
                    kinds.Add(new KeyValuePair<string, Vector3>("Tile_Road_" + (roadIdx++).ToString("00"), new Vector3(x, 0f, z)));
                else
                    kinds.Add(new KeyValuePair<string, Vector3>("Tile_Build_" + (buildIdx++).ToString("00"), new Vector3(x, 0f, z)));
                rotY.Add(0f);
            }
        }

        // bridge: 4 rows x 2 columns, heading 35 degrees down-right from S
        int bridgeIdx = 0;
        for (int i = 0; i < 4; i++)
        {
            foreach (float lat in new[] { -2.5f, 2.5f })
            {
                var p = BP(T0 + 2.5f + i * 5f, lat);
                kinds.Add(new KeyValuePair<string, Vector3>("Tile_Bridge_" + (bridgeIdx++).ToString("00"), new Vector3(p.x, 0f, p.y)));
                rotY.Add(-35f);
            }
        }
        // bridgehead platform: 2 x 2 tiles
        int platIdx = 0;
        foreach (float du in new[] { -2.5f, 2.5f })
        {
            foreach (float dv in new[] { -2.5f, 2.5f })
            {
                var p = BP(T0 + 25f + du, dv);
                kinds.Add(new KeyValuePair<string, Vector3>("Tile_Platform_" + (platIdx++).ToString("00"), new Vector3(p.x, 0f, p.y)));
                rotY.Add(-35f);
            }
        }

        // ----------------------------------------------------------- instantiate
        for (int i = 0; i < kinds.Count; i++)
        {
            string name = kinds[i].Key;
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            go.name = name;
            go.transform.SetParent(mapRoot.transform, false);
            go.transform.localPosition = kinds[i].Value;
            go.transform.localRotation = Quaternion.Euler(0f, rotY[i], 0f);
            // Tiles sit on a 4-unit (courtyard) / 5-unit (bridge) pitch. Scale them up to nearly fill
            // the pitch so the playable surface reads as a continuous deck instead of tiny floating cubes.
            float tileScale = (name.StartsWith("Tile_Bridge_") || name.StartsWith("Tile_Platform_")) ? 4.6f : 3.9f;
            go.transform.localScale = new Vector3(tileScale, 1f, tileScale);

            Material m = null;
            if (name.StartsWith("Tile_Road_")) m = roadMat;
            else if (name.StartsWith("Tile_Bridge_")) m = bridgeMat;
            else if (name.StartsWith("Tile_Platform_")) m = platformMat;
            if (m != null)
            {
                var mr = go.GetComponentInChildren<MeshRenderer>(true);
                if (mr == null) throw new System.Exception("no MeshRenderer under " + name);
                mr.sharedMaterial = m;
            }
        }
        log.AppendLine("tiles=" + mapRoot.transform.childCount + " build=" + buildIdx + " road=" + roadIdx + " bridge=" + bridgeIdx + " platform=" + platIdx);

        // ------------------------------------------------------------- waypoints
        var wps = new List<Vector2>();
        wps.Add(BP(T0 + 27.5f, 0f));      // on bridgehead platform
        wps.Add(BP(T0 + 20f, 0f));        // platform / bridge junction
        wps.Add(S);                    // courtyard entrance tile bottom-middle
        for (int i = 0; i < RoadCells.GetLength(0); i++) wps.Add(new Vector2(RoadCells[i, 0], RoadCells[i, 1]));
        wps.Add(Gate);

        while (waypointsRoot.transform.childCount > 0)
            UnityEngine.Object.DestroyImmediate(waypointsRoot.transform.GetChild(0).gameObject);
        for (int i = 0; i < wps.Count; i++)
        {
            var w = new GameObject("Waypoint_" + i.ToString("00"));
            w.transform.SetParent(waypointsRoot.transform, false);
            w.transform.position = new Vector3(wps[i].x, 2f, wps[i].y);
        }
        log.AppendLine("waypoints=" + wps.Count);
        for (int i = 0; i < wps.Count; i++) log.AppendLine("  wp" + i + "=" + wps[i].x.ToString("0.00") + "," + wps[i].y.ToString("0.00"));

        // --------------------------------------------------------- start / end
        var spawn = BP(T0 + 33f, 0f);
        var startCube = BP(T0 + 37.5f, 0f);
        startGo.transform.position = new Vector3(startCube.x, 3f, startCube.y);
        endGo.transform.position = new Vector3(Gate.x, 3f, Gate.y);

        var startMarker = gmGo.transform.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "START");
        if (startMarker == null) throw new System.Exception("GameManager/START not found");
        startMarker.position = new Vector3(spawn.x, 2f, spawn.y);
        log.AppendLine("ENEMY_START=" + spawn.x.ToString("0.00") + ",2," + spawn.y.ToString("0.00"));
        log.AppendLine("StartCube=" + startCube.x.ToString("0.00") + ",3," + startCube.y.ToString("0.00"));
        log.AppendLine("EndCube=" + Gate.x.ToString("0.00") + ",3," + Gate.y.ToString("0.00"));

        // ---------------------------------------------------------------- camera
        camGo.transform.position = CameraPos;
        camGo.transform.rotation = Quaternion.Euler(CameraPitch, 0f, 0f);
        var cam = camGo.GetComponent<Camera>();
        if (cam != null) cam.fieldOfView = CameraFov;
        log.AppendLine("camera pos=" + CameraPos + " pitch=" + CameraPitch + " fov=" + CameraFov);

        // -------------------------------------------- plane becomes placeholder water
        planeGo.transform.position = new Vector3(-20f, -1.5f, 40f);
        planeGo.transform.rotation = Quaternion.identity;
        planeGo.transform.localScale = new Vector3(80f, 1f, 80f);
        var waterMat = AssetDatabase.LoadAssetAtPath<Material>(WaterMatPath);
        if (waterMat != null)
        {
            waterMat.SetColor("_Color", new Color(0.09f, 0.27f, 0.35f, 1f));
            if (waterMat.HasProperty("_Glossiness")) waterMat.SetFloat("_Glossiness", 0.25f);
            EditorUtility.SetDirty(waterMat);
        }
        // The legacy Plane root does not actually use Plane.mat (it carries its own materials),
        // so point every submesh of its renderer at the recoloured water material explicitly.
        var planeRenderer = planeGo.GetComponent<Renderer>();
        if (planeRenderer != null && waterMat != null)
        {
            var mats = planeRenderer.sharedMaterials;
            for (int i = 0; i < mats.Length; i++) mats[i] = waterMat;
            planeRenderer.sharedMaterials = mats;
            log.AppendLine("water plane materials=" + planeRenderer.sharedMaterials.Length);
        }
        log.AppendLine("water plane scaled 800x800 at y=-1.5");

        // -------------------------------------------------- placeholder art (visual only, layer 0, no gameplay meaning)
        var oldArt = FindRoot(scene, "Art_Placeholders");
        if (oldArt != null) UnityEngine.Object.DestroyImmediate(oldArt);
        var art = new GameObject("Art_Placeholders");
        BuildPlaceholderArt(art.transform, scene, courtyard, grassMat, stoneMat, roadMat);
        log.AppendLine("placeholder art built: ground grass mesh, spawn plate, gate, cliffs");

        // ------------------------------------------------------------------ save
        EditorSceneManager.MarkSceneDirty(scene);
        if (!EditorSceneManager.SaveScene(scene)) throw new System.Exception("SaveScene failed");
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        // -------------------------------------------------------------- validate
        Validate(log, scene, mapRoot, waypointsRoot, camGo, spawn, Gate);
    }

    // ====================================================================== prefab
    private static void EnsureVisualChildOnPrefab(StringBuilder log)
    {
        var root = PrefabUtility.LoadPrefabContents(PrefabPath);
        if (root == null) throw new System.Exception("LoadPrefabContents returned null");
        try
        {
            var existing = root.transform.Find("Visual");
            if (existing != null) { log.AppendLine("prefab already has Visual child"); return; }

            var rootMF = root.GetComponent<MeshFilter>();
            var rootMR = root.GetComponent<MeshRenderer>();
            if (rootMF == null || rootMR == null) throw new System.Exception("prefab root has no MeshFilter/MeshRenderer to move");

            var vg = new GameObject("Visual");
            vg.transform.SetParent(root.transform, false);
            vg.transform.localPosition = Vector3.zero;
            vg.transform.localRotation = Quaternion.identity;
            vg.transform.localScale = Vector3.one;
            vg.layer = root.layer;

            vg.AddComponent<MeshFilter>().sharedMesh = rootMF.sharedMesh;
            var nr = vg.AddComponent<MeshRenderer>();
            nr.sharedMaterials = rootMR.sharedMaterials;
            nr.shadowCastingMode = rootMR.shadowCastingMode;
            nr.receiveShadows = rootMR.receiveShadows;
            nr.lightProbeUsage = rootMR.lightProbeUsage;
            nr.reflectionProbeUsage = rootMR.reflectionProbeUsage;
            nr.allowOcclusionWhenDynamic = rootMR.allowOcclusionWhenDynamic;

            UnityEngine.Object.DestroyImmediate(rootMR);
            UnityEngine.Object.DestroyImmediate(rootMF);
            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            log.AppendLine("prefab restructured: MeshFilter/MeshRenderer moved to child 'Visual'");
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    // ====================================================================== materials
    private static Material EnsureMaterial(string name, Color color, float gloss)
    {
        string path = Folder + "/" + name + ".mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            var shader = Shader.Find("Standard");
            if (shader == null) throw new System.Exception("Standard shader not found");
            mat = new Material(shader);
            AssetDatabase.CreateAsset(mat, path);
        }
        mat.color = color;
        if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", gloss);
        if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0f);
        EditorUtility.SetDirty(mat);
        return mat;
    }

    // ====================================================================== ground mesh
    private static Mesh BuildGroundMesh(List<Vector2Int> cells, string assetPath)
    {
        const float h = 2.5f;
        var pts = new List<Vector2>();
        foreach (var c in cells)
        {
            pts.Add(new Vector2(c.x - h, c.y - h));
            pts.Add(new Vector2(c.x + h, c.y - h));
            pts.Add(new Vector2(c.x + h, c.y + h));
            pts.Add(new Vector2(c.x - h, c.y + h));
        }
        // convex hull (monotone chain)
        pts = pts.Distinct().OrderBy(p => p.x).ThenBy(p => p.y).ToList();
        var hull = new List<Vector2>();
        foreach (var p in pts)
        {
            while (hull.Count >= 2 && Cross(hull[hull.Count - 2], hull[hull.Count - 1], p) <= 0) hull.RemoveAt(hull.Count - 1);
            hull.Add(p);
        }
        int lower = hull.Count;
        for (int i = pts.Count - 2; i >= 0; i--)
        {
            var p = pts[i];
            while (hull.Count > lower && Cross(hull[hull.Count - 2], hull[hull.Count - 1], p) <= 0) hull.RemoveAt(hull.Count - 1);
            hull.Add(p);
        }
        hull.RemoveAt(hull.Count - 1); // closing duplicate
        if (hull.Count < 3) throw new System.Exception("degenerate ground hull");

        var c0 = Vector2.zero;
        foreach (var p in hull) c0 += p;
        c0 /= hull.Count;

        var verts = new List<Vector3>();
        verts.Add(new Vector3(c0.x, 0f, c0.y)); // centroid
        foreach (var p in hull) verts.Add(new Vector3(p.x, 0f, p.y));
        var tris = new List<int>();
        for (int i = 0; i < hull.Count; i++)
        {
            var a = hull[i];
            var b = hull[(i + 1) % hull.Count];
            var pa = a - c0; var pb = b - c0;
            float crossY = pa.y * pb.x - pa.x * pb.y; // y component of (pa3) x (pb3)
            int ia = i + 1, ib = (i + 1) % hull.Count + 1;
            if (crossY > 0f) { tris.Add(0); tris.Add(ia); tris.Add(ib); }
            else { tris.Add(0); tris.Add(ib); tris.Add(ia); }
        }

        var mesh = new Mesh();
        mesh.name = "PH_Ground";
        mesh.SetVertices(verts);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();

        var normals = mesh.normals;
        if (normals.Length > 0 && normals[0].y < 0f)
        {
            for (int i = 0; i < tris.Count; i += 3) { int t = tris[i + 1]; tris[i + 1] = tris[i + 2]; tris[i + 2] = t; }
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            normals = mesh.normals;
        }
        if (normals.Length == 0 || normals[0].y < 0f) throw new System.Exception("ground mesh normals are not facing up");

        if (AssetDatabase.LoadAssetAtPath<Mesh>(assetPath) != null) AssetDatabase.DeleteAsset(assetPath);
        AssetDatabase.CreateAsset(mesh, assetPath);
        return mesh;
    }

    private static float Cross(Vector2 o, Vector2 a, Vector2 b)
    {
        return (a.x - o.x) * (b.y - o.y) - (a.y - o.y) * (b.x - o.x);
    }

    // ====================================================================== placeholder art
    private static void BuildPlaceholderArt(Transform art, Scene scene, List<Vector2Int> courtyard, Material grassMat, Material stoneMat, Material roadMat)
    {
        // grass plane mesh (visual only)
        var mesh = BuildGroundMesh(courtyard, Folder + "/PH_Ground.asset");
        var grass = new GameObject("Ground_Grass");
        grass.transform.SetParent(art, false);
        grass.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mgr = grass.AddComponent<MeshRenderer>();
        mgr.sharedMaterial = grassMat;
        mgr.shadowCastingMode = ShadowCastingMode.Off;
        mgr.receiveShadows = true;

        // spawn approach plate (under START / Start cube, from platform end towards the spawn)
        var plateCenter = BP(T0 + 38f, 0f);
        AddPrim("SpawnApproach", PrimitiveType.Cube, art, new Vector3(plateCenter.x, 0.1f, plateCenter.y), Quaternion.Euler(0f, -35f, 0f), new Vector3(9f, 0.3f, 16f), roadMat);

        // gate group
        var gateT = new GameObject("Gate").transform;
        gateT.SetParent(art, false);
        AddPrim("Gate_Threshold", PrimitiveType.Cube, gateT, new Vector3(-40f, 0.12f, 73.8f), Quaternion.identity, new Vector3(9f, 0.3f, 4.2f), roadMat);
        AddPrim("Gate_LeftPillar", PrimitiveType.Cylinder, gateT, new Vector3(-50f, 6.5f, 76.5f), Quaternion.identity, new Vector3(7f, 13f, 7f), stoneMat);
        AddPrim("Gate_RightPillar", PrimitiveType.Cylinder, gateT, new Vector3(-30f, 6.5f, 76.5f), Quaternion.identity, new Vector3(7f, 13f, 7f), stoneMat);
        AddPrim("Gate_Lintel", PrimitiveType.Cube, gateT, new Vector3(-40f, 11.7f, 76.5f), Quaternion.identity, new Vector3(17.5f, 2.6f, 3.4f), stoneMat);
        AddPrim("Gate_LeftWall", PrimitiveType.Cube, gateT, new Vector3(-64f, 4.5f, 78.6f), Quaternion.identity, new Vector3(28f, 9f, 3f), stoneMat);
        AddPrim("Gate_RightWall", PrimitiveType.Cube, gateT, new Vector3(-16f, 4.5f, 78.6f), Quaternion.identity, new Vector3(28f, 9f, 3f), stoneMat);

        // cliff blocks (visual only; placed outside the playable footprint)
        var cliffT = new GameObject("Cliffs").transform;
        cliffT.SetParent(art, false);
        AddPrim("Cliff_L1", PrimitiveType.Cube, cliffT, new Vector3(-82f, 3.5f, 54f), Quaternion.Euler(0f, 12f, 0f), new Vector3(14f, 7f, 15f), stoneMat);
        AddPrim("Cliff_L2", PrimitiveType.Cube, cliffT, new Vector3(-79f, 5.5f, 68f), Quaternion.Euler(0f, -20f, 0f), new Vector3(11f, 11f, 11f), stoneMat);
        AddPrim("Cliff_L3", PrimitiveType.Cube, cliffT, new Vector3(-77f, 2.5f, 42f), Quaternion.Euler(0f, 30f, 0f), new Vector3(10f, 5f, 10f), stoneMat);
        AddPrim("Cliff_R1", PrimitiveType.Cube, cliffT, new Vector3(8f, 3.5f, 54f), Quaternion.Euler(0f, -12f, 0f), new Vector3(14f, 7f, 14f), stoneMat);
        AddPrim("Cliff_R2", PrimitiveType.Cube, cliffT, new Vector3(6f, 5.5f, 68f), Quaternion.Euler(0f, 15f, 0f), new Vector3(12f, 11f, 11f), stoneMat);
        AddPrim("Cliff_R3", PrimitiveType.Cube, cliffT, new Vector3(2f, 2.5f, 40f), Quaternion.Euler(0f, 35f, 0f), new Vector3(9f, 5f, 9f), stoneMat);
        AddPrim("Cliff_B1", PrimitiveType.Cube, cliffT, new Vector3(-74f, 7f, 89f), Quaternion.Euler(0f, 8f, 0f), new Vector3(20f, 14f, 12f), stoneMat);
        AddPrim("Cliff_B2", PrimitiveType.Cube, cliffT, new Vector3(-10f, 7f, 89f), Quaternion.Euler(0f, -8f, 0f), new Vector3(20f, 14f, 12f), stoneMat);
    }

    private static GameObject AddPrim(string name, PrimitiveType type, Transform parent, Vector3 pos, Quaternion rot, Vector3 scale, Material mat)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.position = pos;
        go.transform.rotation = rot;
        go.transform.localScale = scale;
        var mr = go.GetComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = ShadowCastingMode.On;
        mr.receiveShadows = true;
        return go;
    }

    // ====================================================================== validation
    private static void Validate(StringBuilder log, Scene scene, GameObject mapRoot, GameObject wpRoot, GameObject camGo, Vector2 spawn, Vector2 gate)
    {
        var tiles = mapRoot.GetComponentsInChildren<MapCube>(true);
        if (tiles.Length != 92) throw new System.Exception("expected 92 MapCube tiles, got " + tiles.Length);
        if (mapRoot.transform.childCount != 92) throw new System.Exception("MapCube root child count != 92: " + mapRoot.transform.childCount);
        int noVisual = 0, wrongLayer = 0;
        foreach (var t in tiles)
        {
            if (t.transform.Find("Visual") == null) noVisual++;
            if (t.gameObject.layer != 8) wrongLayer++;
        }
        if (noVisual > 0) throw new System.Exception("tiles without Visual child: " + noVisual);
        if (wrongLayer > 0) throw new System.Exception("tiles with wrong layer: " + wrongLayer);

        var waypoints = wpRoot.GetComponentsInChildren<Transform>(true).Where(t => t != wpRoot.transform).ToArray();
        if (waypoints.Length != 12) throw new System.Exception("expected 12 waypoints, got " + waypoints.Length);
        var first = waypoints[0].position; var last = waypoints[waypoints.Length - 1].position;
        if (Vector2.Distance(new Vector2(first.x, first.z), new Vector2(-0.84f, 16.08f)) > 0.05f) throw new System.Exception("first waypoint wrong: " + first);
        if (Mathf.Abs(last.x - gate.x) > 0.01f || Mathf.Abs(last.z - gate.y) > 0.01f) throw new System.Exception("last waypoint wrong: " + last);

        if (camGo.transform.position != CameraPos) throw new System.Exception("camera position not applied");
        if (Mathf.Abs((camGo.transform.eulerAngles.x + 360f) % 360f - CameraPitch) > 0.01f) throw new System.Exception("camera pitch not applied: " + camGo.transform.eulerAngles);

        // all waypoints must be above the map tile extent (sanity: within x[-75,15], z[0,80])
        foreach (var w in waypoints)
        {
            if (w.position.x < -75f || w.position.x > 15f || w.position.z < 0f || w.position.z > 80f)
                throw new System.Exception("waypoint outside expected area: " + w.name + " " + w.position);
        }

        log.AppendLine("VALIDATION OK: tiles=" + tiles.Length + " all have Visual + layer 8; waypoints=" + waypoints.Length);
        log.AppendLine("first_wp=" + first + " last_wp=" + last);
        log.AppendLine("roots_after=" + string.Join(",", scene.GetRootGameObjects().Select(g => g.name).ToArray()));
    }
}
