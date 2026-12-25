using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Verifies the approved tower-wall high-ground range rule: no tile is moved,
/// archer/mage effective range reaches the road from every one of the six tower walls,
/// the range ring is drawn on the road plane, the panel marks high ground, and every
/// wall x ranged-hero combination actually lands a hit on a live enemy.
/// </summary>
public static class HeroTowerRangeVerify
{
    public const string Key = "HeroTowerRangeVerify.Pending";
    public const float WallMargin = 1.5f;

    public static string Dir
    {
        get { return Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "..", "_work", "hero_tower_range")); }
    }

    public static string StatusPath { get { return Path.Combine(Dir, "status.txt"); } }

    [MenuItem("Tools/Hero Defense/Verify Tower-Wall High Ground")]
    public static void Run()
    {
        Directory.CreateDirectory(Dir);
        try { if (File.Exists(StatusPath)) File.Delete(StatusPath); } catch { }
        SessionState.SetBool(Key, true);
        EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity", OpenSceneMode.Single);
        EditorApplication.update -= Tick;
        EditorApplication.update += Tick;
        EditorApplication.EnterPlaymode();
    }

    [InitializeOnLoadMethod]
    private static void OnScriptsLoaded()
    {
        if (!SessionState.GetBool(Key, false)) return;
        EditorApplication.update -= Tick;
        EditorApplication.update += Tick;
    }

    private static void Tick()
    {
        if (!SessionState.GetBool(Key, false))
        {
            EditorApplication.update -= Tick;
            return;
        }
        if (!EditorApplication.isPlaying) return;
        if (GameObject.Find("HeroTowerRangeVerifyRunner") != null) return;
        GameObject go = new GameObject("HeroTowerRangeVerifyRunner");
        UnityEngine.Object.DontDestroyOnLoad(go);
        go.AddComponent<HeroTowerRangeVerifyRunner>();
        EditorApplication.update -= Tick;
    }
}

public class HeroTowerRangeVerifyRunner : MonoBehaviour
{
    private const int W = 1920;
    private const int H = 1080;

    private struct CanvasState
    {
        public Canvas canvas;
        public RenderMode mode;
        public Camera camera;
        public float plane;
    }

    private readonly StringBuilder report = new StringBuilder();
    private int passes;
    private int failures;
    private bool finished;
    private float startedAt;
    private HeroBattleManager battle;
    private HeroBattleHud hud;
    private float originalTimeScale = 1f;

    private void Awake()
    {
        startedAt = Time.realtimeSinceStartup;
        originalTimeScale = Time.timeScale;
    }

    private void Update()
    {
        if (!finished && Time.realtimeSinceStartup - startedAt > 120f)
        {
            Debug.LogError("[HeroTowerRangeVerify] TIMEOUT");
            Finish(2);
        }
    }

    private IEnumerator Start()
    {
        yield return new WaitForSecondsRealtime(0.8f);
        battle = HeroBattleManager.Instance;
        hud = FindFirstObjectByType<HeroBattleHud>();
        Check(battle != null, "battle manager is available");
        Check(hud != null, "hero HUD is available");
        if (battle == null || hud == null || battle.Content == null)
        {
            Finish(1);
            yield break;
        }

        yield return Verify();
        Finish(failures == 0 ? 0 : 1);
    }

    private IEnumerator Verify()
    {
        // Isolate this test from the authored wave timer and from progress on the machine.
        SetPrivate(battle, "phaseTimer", 5000f);
        SetProperty(battle, "Difficulty", battle.Content.GetDifficulty(DifficultyTier.Normal));
        Time.timeScale = 4f;
        yield return null;

        List<MapCube> walls = new List<MapCube>();
        MapCube[] allCubes = FindObjectsByType<MapCube>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        MapCube grass = null;
        for (int i = 0; i < allCubes.Length; i++)
        {
            if (allCubes[i] == null) continue;
            if (allCubes[i].slot == MapCubeSlot.TowerWall) walls.Add(allCubes[i]);
            if (grass == null && allCubes[i].slot == MapCubeSlot.Grass) grass = allCubes[i];
        }
        walls.Sort((a, b) =>
            battle.GetNearestPathDistance(a.transform.position)
                .CompareTo(battle.GetNearestPathDistance(b.transform.position)));

        Check(walls.Count == 6, "six tower-wall pads exist, got " + walls.Count);
        Check(grass != null, "a grass pad exists for the baseline range check");

        HeroDefinition archerDef = battle.Content.GetHero(HeroKind.Archer);
        HeroDefinition mageDef = battle.Content.GetHero(HeroKind.Mage);
        HeroDefinition healerDef = battle.Content.GetHero(HeroKind.Cleric);
        Check(archerDef != null && mageDef != null && healerDef != null,
            "archer, mage and healer definitions are available");
        if (walls.Count != 6 || archerDef == null || mageDef == null || healerDef == null)
        {
            Finish(1);
            yield break;
        }

        Check(Approx(battle.GetEffectiveRange(archerDef, 0, grass), archerDef.range[0], 0.001f) &&
              Approx(battle.GetEffectiveRange(mageDef, 1, grass), mageDef.range[1], 0.001f),
            "non-wall tiles keep the ordinary archer and mage range");
        Check(Approx(battle.GetEffectiveRange(healerDef, 0, walls[0]), healerDef.range[0], 0.001f) &&
              Approx(battle.GetEffectiveRange(healerDef, 1, walls[0]), healerDef.range[1], 0.001f),
            "a healer on a tower wall does not receive the ranged high-ground extension");

        // ---------------------------------------------------------------
        // 1. Formula: every wall covers the road plus the 1.5 margin.
        // ---------------------------------------------------------------
        foreach (MapCube wall in walls)
        {
            float pathDistance = battle.GetNearestPathDistance(wall.transform.position);
            float archerBonus = Mathf.Max(0f, pathDistance + HeroTowerRangeVerify.WallMargin - archerDef.range[0]);
            float mageBonus = Mathf.Max(0f, pathDistance + HeroTowerRangeVerify.WallMargin - mageDef.range[0]);
            float archer0 = battle.GetEffectiveRange(archerDef, 0, wall);
            float archer1 = battle.GetEffectiveRange(archerDef, 1, wall);
            float mage0 = battle.GetEffectiveRange(mageDef, 0, wall);
            float mage1 = battle.GetEffectiveRange(mageDef, 1, wall);

            Check(Approx(archer0, archerDef.range[0] + archerBonus, 0.001f) &&
                  Approx(archer1, archerDef.range[1] + archerBonus, 0.001f),
                wall.name + " archer Lv1/Lv2 range = base + high-ground bonus (" +
                archer0.ToString("0.00") + " / " + archer1.ToString("0.00") + ")");
            Check(Approx(mage0, mageDef.range[0] + mageBonus, 0.001f) &&
                  Approx(mage1, mageDef.range[1] + mageBonus, 0.001f),
                wall.name + " mage Lv1/Lv2 range = base + high-ground bonus (" +
                mage0.ToString("0.00") + " / " + mage1.ToString("0.00") + ")");
            Check(archer0 + 0.001f >= pathDistance + HeroTowerRangeVerify.WallMargin &&
                  mage0 + 0.001f >= pathDistance + HeroTowerRangeVerify.WallMargin,
                wall.name + " Lv1 archer and mage both reach the road plus 1.5 (" +
                pathDistance.ToString("0.00") + " -> " + archer0.ToString("0.00") + " / " +
                mage0.ToString("0.00") + ")");
            Check(Approx(archer1 - archer0, archerDef.range[1] - archerDef.range[0], 0.001f) &&
                  Approx(mage1 - mage0, mageDef.range[1] - mageDef.range[0], 0.001f),
                wall.name + " upgrade keeps its original range growth");
        }

        // ---------------------------------------------------------------
        // 2. Real deployment, real projectiles: six walls x two ranged jobs.
        // ---------------------------------------------------------------
        HeroKind[] ranged = { HeroKind.Archer, HeroKind.Mage };
        for (int kindIndex = 0; kindIndex < ranged.Length; kindIndex++)
        {
            HeroKind kind = ranged[kindIndex];
            HeroDefinition def = kind == HeroKind.Archer ? archerDef : mageDef;
            for (int i = 0; i < walls.Count; i++)
            {
                MapCube wall = walls[i];
                float pathDistance = battle.GetNearestPathDistance(wall.transform.position);
                float oldRange = def.range[0];
                float effectiveRange = battle.GetEffectiveRange(def, 0, wall);
                bool extended = effectiveRange > oldRange + 0.01f;

                SetProperty(battle, "Money", 5000);
                ResetCooldown(kind);
                battle.ClearSelection();
                yield return null;

                battle.OnHeroCardClicked(kind);
                Check(battle.ArmedKind.HasValue && battle.ArmedKind.Value == kind,
                    kind + " on " + wall.name + ": card starts placement");
                bool began = battle.BeginPlacement(wall);
                Check(began, kind + " on " + wall.name + ": BeginPlacement accepts the tower wall");
                yield return null;

                if (i == 0 || i == walls.Count - 1)
                {
                    LineRenderer pendingRing = GetRangeRing();
                    Vector3 pendingCenter = new Vector3(wall.transform.position.x,
                        battle.GetNearestPathPoint(wall.transform.position).y + 0.12f,
                        wall.transform.position.z);
                    Check(pendingRing != null && pendingRing.enabled &&
                          Approx(HeroBattleManager.FlatDistance(pendingRing.GetPosition(0), pendingCenter), effectiveRange, 0.05f) &&
                          Approx(pendingRing.GetPosition(0).y, pendingCenter.y, 0.01f),
                        kind + " pending range ring uses the effective range on the road plane (" +
                        wall.name + ")");
                    Text info = FindText(hud.transform, "InfoTip");
                    Check(info != null && info.text.Contains("高台视野"),
                        kind + " pending placement hint announces the active high-ground range");
                }

                bool confirmed = battle.ConfirmPendingPlacement();
                Check(confirmed, kind + " on " + wall.name + ": confirm deploys the hero");
                HeroUnit unit = battle.GetUnit(kind);
                Check(unit != null && unit.Host == wall,
                    kind + " on " + wall.name + ": deployed unit is hosted by that tower wall");
                if (unit == null) continue;

                Check(Approx(unit.CurrentRange, effectiveRange, 0.001f),
                    kind + " on " + wall.name + ": live CurrentRange is the effective range (" +
                    unit.CurrentRange.ToString("0.00") + ")");
                Check(unit.CurrentRange + 0.001f >= pathDistance + HeroTowerRangeVerify.WallMargin,
                    kind + " on " + wall.name + ": live range covers the road plus 1.5");
                yield return null;

                if (i == 0 || i == walls.Count - 1)
                {
                    LineRenderer selectedRing = GetRangeRing();
                    Vector3 ringCenter = new Vector3(wall.transform.position.x,
                        battle.GetNearestPathPoint(wall.transform.position).y + 0.12f,
                        wall.transform.position.z);
                    float ringRadius = HeroBattleManager.FlatDistance(selectedRing.GetPosition(0), ringCenter);
                    Check(selectedRing.enabled &&
                          Approx(ringRadius, effectiveRange, 0.05f) &&
                          Approx(selectedRing.GetPosition(0).y, ringCenter.y, 0.01f),
                        kind + " selected range ring is centered on the road plane with effective radius (" +
                        ringRadius.ToString("0.00") + ")");

                    Text meta = FindText(hud.transform, "Meta");
                    Check(meta != null && meta.text == "未升级",
                        kind + " upgrade card starts in the simple 未升级 state");
                    Check(FindText(hud.transform, "Stats") == null && FindText(hud.transform, "Note") == null &&
                          FindText(hud.transform, "Refund") == null,
                        kind + " upgrade card leaves out stats, skill text and refund details");
                }

                // Choose a real road point that the OLD range could not reach when this wall
                // actually has a bonus. That proves the bonus is what enables the hit.
                float minDistance = extended ? oldRange + 0.20f : 0f;
                Vector3 target;
                float targetDistance;
                bool found = FindPathTarget(wall.transform.position, effectiveRange - 0.10f,
                    minDistance, out target, out targetDistance);
                Check(found, kind + " on " + wall.name + ": found a live road target inside the effective range");
                if (!found)
                {
                    battle.TryRetreatSelected();
                    ResetCooldown(kind);
                    yield break;
                }
                if (extended)
                    Check(targetDistance > oldRange + 0.01f,
                        kind + " on " + wall.name + ": target lies beyond the old range (" +
                        targetDistance.ToString("0.00") + " > " + oldRange.ToString("0.00") + ")");

                Enemy targetEnemy = MakeEnemy(EnemyKind.OgreChieftain, target);
                float beforeHp = targetEnemy.CurrentHp;
                Enemy neighbourA = null;
                Enemy neighbourB = null;
                if (kind == HeroKind.Mage)
                {
                    Vector3 radial = target - wall.transform.position;
                    radial.y = 0f;
                    Vector3 side = new Vector3(-radial.z, 0f, radial.x).normalized * 0.45f;
                    neighbourA = MakeEnemy(EnemyKind.OgreChieftain, target + side);
                    neighbourB = MakeEnemy(EnemyKind.OgreChieftain, target - side);
                }

                // Wait for the slow mage spell to finish its flight at the far walls.
                float hitDeadline = Time.realtimeSinceStartup + 2.2f;
                while (targetEnemy != null && targetEnemy.CurrentHp >= beforeHp - 0.01f &&
                       Time.realtimeSinceStartup < hitDeadline)
                    yield return null;
                Check(targetEnemy != null && targetEnemy.CurrentHp < beforeHp - 0.01f,
                    kind + " on " + wall.name + ": actually damages a live target beyond the old range (HP " +
                    beforeHp.ToString("0.0") + " -> " + (targetEnemy != null ? targetEnemy.CurrentHp.ToString("0.0") : "null") + ")");
                if (kind == HeroKind.Mage && neighbourA != null && neighbourB != null)
                    Check(neighbourA.CurrentHp < beforeHp - 0.01f && neighbourB.CurrentHp < beforeHp - 0.01f,
                        "mage on " + wall.name + ": the landed spell also splashes both nearby targets");

                if (i == walls.Count - 1 && kind == HeroKind.Archer)
                    yield return Shot(kind + "-" + wall.name + "-high-ground.png");

                Destroy(targetEnemy != null ? targetEnemy.gameObject : null);
                Destroy(neighbourA != null ? neighbourA.gameObject : null);
                Destroy(neighbourB != null ? neighbourB.gameObject : null);
                DestroyProjectiles();
                yield return null;
                Check(battle.TryRetreatSelected(), kind + " on " + wall.name + ": retreat clears the test hero");
                ResetCooldown(kind);
                yield return null;
            }
        }

        ResetCooldown(HeroKind.Archer);
        battle.ClearSelection();
        yield return null;

        // ---------------------------------------------------------------
        // 3. Upgrade keeps the same high-ground bonus and adds the normal +0.5.
        // ---------------------------------------------------------------
        SetProperty(battle, "Money", 5000);
        yield return null;
        battle.OnHeroCardClicked(HeroKind.Archer);
        Check(battle.BeginPlacement(walls[0]) && battle.ConfirmPendingPlacement(),
            "upgrade range test deploys an archer on the first tower wall");
        HeroUnit upgraded = battle.GetUnit(HeroKind.Archer);
        float beforeUpgradeRange = upgraded != null ? upgraded.CurrentRange : 0f;
        bool upgradeOk = battle.TryUpgradeSelected();
        Check(upgradeOk && upgraded != null && upgraded.Level == 1,
            "upgrade range test upgrades the archer to Lv2");
        if (upgraded != null)
        {
            float expectedUpgraded = battle.GetEffectiveRange(archerDef, 1, walls[0]);
            Check(Approx(upgraded.CurrentRange, expectedUpgraded, 0.001f) &&
                  Approx(upgraded.CurrentRange - beforeUpgradeRange, archerDef.range[1] - archerDef.range[0], 0.001f),
                "upgraded high-ground archer gains the normal +0.5 range (" +
                beforeUpgradeRange.ToString("0.00") + " -> " + upgraded.CurrentRange.ToString("0.00") + ")");
            Check(upgraded.CurrentRange >= battle.GetNearestPathDistance(walls[0].transform.position) +
                  HeroTowerRangeVerify.WallMargin,
                "upgraded high-ground archer still clears the road");
        }

        Time.timeScale = originalTimeScale;
    }

    private IEnumerator Shot(string fileName)
    {
        Camera camera = Camera.main;
        Check(camera != null, "capture camera exists for " + fileName);
        if (camera == null) yield break;

        List<CanvasState> states = new List<CanvasState>();
        foreach (Canvas canvas in FindObjectsByType<Canvas>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (!canvas.gameObject.activeInHierarchy || !canvas.enabled ||
                canvas.renderMode != RenderMode.ScreenSpaceOverlay) continue;
            states.Add(new CanvasState { canvas = canvas, mode = canvas.renderMode, camera = canvas.worldCamera, plane = canvas.planeDistance });
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = camera;
            canvas.planeDistance = 5f;
        }

        RenderTexture rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        rt.name = "HeroTowerRangeVerifyRT";
        rt.Create();
        int mask = camera.cullingMask;
        camera.cullingMask = mask | (1 << 5);
        camera.targetTexture = rt;
        yield return null;
        yield return new WaitForSecondsRealtime(0.14f);
        Canvas.ForceUpdateCanvases();
        camera.Render();

        Texture2D texture = new Texture2D(W, H, TextureFormat.RGB24, false);
        string path = Path.Combine(HeroTowerRangeVerify.Dir, fileName);
        RenderTexture previous = RenderTexture.active;
        try
        {
            RenderTexture.active = rt;
            texture.ReadPixels(new Rect(0, 0, W, H), 0, 0, false);
            texture.Apply(false, false);
            byte[] png = texture.EncodeToPNG();
            File.WriteAllBytes(path, png);
            Check(png.Length > 5000, "screenshot has content: " + fileName + " (" + png.Length + " bytes)");
            report.AppendLine("SHOT " + fileName + " bytes=" + png.Length);
        }
        finally
        {
            RenderTexture.active = previous;
            Destroy(texture);
        }

        camera.targetTexture = null;
        camera.cullingMask = mask;
        rt.Release();
        Destroy(rt);
        for (int i = 0; i < states.Count; i++)
        {
            CanvasState state = states[i];
            if (state.canvas == null) continue;
            state.canvas.renderMode = state.mode;
            state.canvas.worldCamera = state.camera;
            state.canvas.planeDistance = state.plane;
        }
        Canvas.ForceUpdateCanvases();
        yield return null;
    }

    private LineRenderer GetRangeRing()
    {
        FieldInfo field = typeof(HeroBattleManager).GetField("rangeRing", BindingFlags.Instance | BindingFlags.NonPublic);
        return field != null ? field.GetValue(battle) as LineRenderer : null;
    }

    private Enemy MakeEnemy(EnemyKind kind, Vector3 position)
    {
        EnemyDefinition def = battle.Content.GetEnemy(kind);
        GameObject go = Instantiate(def.prefab, position, Quaternion.identity);
        Enemy enemy = go.GetComponent<Enemy>();
        if (enemy == null) enemy = go.AddComponent<Enemy>();
        enemy.Configure(def, battle.Difficulty);
        enemy.SetSpeed(0f);
        SetPrivate(enemy, "attackDamage", 0f);
        return enemy;
    }

    private void DestroyProjectiles()
    {
        HeroProjectile[] projectiles = FindObjectsByType<HeroProjectile>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        for (int i = 0; i < projectiles.Length; i++)
            if (projectiles[i] != null) Destroy(projectiles[i].gameObject);
    }

    private bool FindPathTarget(Vector3 wallPosition, float maxDistance, float minDistance,
        out Vector3 bestPoint, out float bestDistance)
    {
        bestPoint = Vector3.zero;
        bestDistance = float.NegativeInfinity;
        Transform[] path = Waypoints.positions;
        if (path == null || path.Length < 2) return false;

        for (int i = 0; i < path.Length - 1; i++)
        {
            if (path[i] == null || path[i + 1] == null) continue;
            Vector3 a = path[i].position;
            Vector3 b = path[i + 1].position;
            const int samples = 24;
            for (int s = 0; s <= samples; s++)
            {
                Vector3 point = Vector3.Lerp(a, b, s / (float)samples);
                float distance = HeroBattleManager.FlatDistance(wallPosition, point);
                if (distance > maxDistance || distance < minDistance) continue;
                if (distance > bestDistance)
                {
                    bestDistance = distance;
                    bestPoint = point;
                }
            }
        }
        return bestDistance > float.NegativeInfinity;
    }

    private void ResetCooldown(HeroKind kind)
    {
        FieldInfo field = typeof(HeroBattleManager).GetField("heroReadyAt", BindingFlags.Instance | BindingFlags.NonPublic);
        float[] ready = field != null ? field.GetValue(battle) as float[] : null;
        if (ready != null) ready[(int)kind] = 0f;
    }

    private static Text FindText(Transform parent, string name)
    {
        Transform found = FindDeep(parent, name);
        return found != null ? found.GetComponent<Text>() : null;
    }

    private static Transform FindDeep(Transform parent, string name)
    {
        if (parent == null) return null;
        if (parent.name == name) return parent;
        for (int i = 0; i < parent.childCount; i++)
        {
            Transform found = FindDeep(parent.GetChild(i), name);
            if (found != null) return found;
        }
        return null;
    }

    private static bool Approx(float a, float b, float tolerance)
    {
        return Mathf.Abs(a - b) <= tolerance;
    }

    private static void SetPrivate(object target, string fieldName, object value)
    {
        if (target == null) return;
        FieldInfo field = target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
        if (field != null) field.SetValue(target, value);
        else Debug.LogError("[HeroTowerRangeVerify] Missing private field " + fieldName + " on " + target.GetType().Name);
    }

    private static void SetProperty(object target, string propertyName, object value)
    {
        if (target == null) return;
        PropertyInfo property = target.GetType().GetProperty(propertyName, BindingFlags.Instance | BindingFlags.Public);
        MethodInfo setter = property != null ? property.GetSetMethod(true) : null;
        if (setter != null) setter.Invoke(target, new[] { value });
        else Debug.LogError("[HeroTowerRangeVerify] Missing property setter " + propertyName + " on " + target.GetType().Name);
    }

    private void Check(bool condition, string message)
    {
        if (condition) passes++;
        else failures++;
        report.AppendLine((condition ? "PASS | " : "FAIL | ") + message);
    }

    private void Finish(int code)
    {
        if (finished) return;
        finished = true;
        Time.timeScale = originalTimeScale;
        report.AppendLine("PASS_COUNT=" + passes);
        report.AppendLine("FAIL_COUNT=" + failures);
        report.AppendLine("DONE");
        try { File.WriteAllText(HeroTowerRangeVerify.StatusPath, report.ToString(), new UTF8Encoding(false)); }
        catch (Exception e) { Debug.LogError("[HeroTowerRangeVerify] status write failed " + e); }
        try { SessionState.SetBool(HeroTowerRangeVerify.Key, false); } catch { }
        Debug.Log("[HeroTowerRangeVerify] DONE code=" + code + " pass=" + passes + " fail=" + failures + "\n" + report);
        EditorApplication.Exit(code);
    }
}
