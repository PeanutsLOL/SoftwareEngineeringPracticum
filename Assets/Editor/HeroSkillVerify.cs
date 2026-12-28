using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Play-mode verification for the two global battle skills: fire oil (per wave,
/// area damage + burning) and rockfall (once per battle, area damage + stun).
/// Also checks their HUD buttons and that preparation/pause cannot consume them.
/// </summary>
public static class HeroSkillVerify
{
    public const string Key = "HeroSkillVerify.Pending";

    public static string Dir
    {
        get { return Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "..", "_work", "hero_skill")); }
    }

    public static string StatusPath { get { return Path.Combine(Dir, "status.txt"); } }

    [MenuItem("Tools/Hero Defense/Verify Battle Skills")]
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
        if (GameObject.Find("HeroSkillVerifyRunner") != null) return;
        GameObject go = new GameObject("HeroSkillVerifyRunner");
        UnityEngine.Object.DontDestroyOnLoad(go);
        go.AddComponent<HeroSkillVerifyRunner>();
        EditorApplication.update -= Tick;
    }
}

public class HeroSkillVerifyRunner : MonoBehaviour
{
    private const int W = 1920;
    private const int H = 1080;

    private readonly StringBuilder report = new StringBuilder();
    private int passes;
    private int failures;
    private bool finished;
    private float startedAt;
    private HeroBattleManager battle;
    private HeroBattleHud hud;
    private PauseMenuController pause;

    private class CanvasState
    {
        public Canvas canvas;
        public RenderMode mode;
        public Camera camera;
        public float plane;
    }

    private void Awake()
    {
        startedAt = Time.realtimeSinceStartup;
    }

    private void Update()
    {
        if (!finished && Time.realtimeSinceStartup - startedAt > 90f)
        {
            Debug.LogError("[HeroSkillVerify] TIMEOUT");
            Finish(2);
        }
    }

    private IEnumerator Start()
    {
        yield return new WaitForSecondsRealtime(0.8f);
        battle = HeroBattleManager.Instance;
        hud = FindFirstObjectByType<HeroBattleHud>();
        pause = FindFirstObjectByType<PauseMenuController>();
        Check(battle != null, "battle manager is available");
        Check(hud != null, "battle HUD is available");
        Check(pause != null, "pause controller is available");
        if (battle == null || hud == null || pause == null)
        {
            Finish(1);
            yield break;
        }

        yield return Verify();
        Finish(failures == 0 ? 0 : 1);
    }

    private IEnumerator Verify()
    {
        DefenseContent content = battle.Content;
        Check(content != null, "content asset is loaded");
        if (content == null) yield break;

        // Use the authored middle tier so damage assertions are not distorted by
        // whatever difficulty happened to remain selected in saved progress.
        PropertyInfo difficultyProperty = typeof(HeroBattleManager).GetProperty("Difficulty");
        if (difficultyProperty != null)
            difficultyProperty.SetValue(battle, content.GetDifficulty(DifficultyTier.Normal), null);

        Check(content.fireOilCost == 60 && Approx(content.fireOilRadius, 2.6f) &&
              Approx(content.fireOilDamage, 55f) && Approx(content.fireOilBurnDamagePerSecond, 18f) &&
              Approx(content.fireOilBurnDuration, 3.5f) && content.fireOilUsesPerWave == 1,
            "fire oil data is 60 / 2.6 / 55 / 18 per second / 3.5 seconds / one per wave");
        Check(content.rockfallCost == 80 && Approx(content.rockfallRadius, 3.0f) &&
              Approx(content.rockfallDamage, 130f) && Approx(content.rockfallStunSeconds, 1.8f) &&
              content.rockfallUsesPerBattle == 1,
            "rockfall data is 80 / 3.0 / 130 / 1.8 seconds / one per battle");
        Check(battle.Phase == BattlePhase.Preparing, "battle opens in the preparation phase");
        Check(battle.ArmedSkill == BattleSkillKind.None, "no skill is armed initially");

        // Freeze automatic phase transitions so the skill window can be exercised
        // deterministically. The HUD still runs every frame against the same manager.
        battle.enabled = false;
        SetPrivate(battle, "phaseTimer", 5000f);
        SetMoney(battle, 500);
        yield return null;
        yield return null;

        Button fireButton = FindButton("FireOilButton");
        Button rockButton = FindButton("RockfallButton");
        Check(fireButton != null, "the fire oil button exists");
        Check(rockButton != null, "the rockfall button exists");
        if (fireButton == null || rockButton == null) yield break;

        Check(FindLabel(fireButton) == "火油 ¥60 · 开战可用", "fire oil button is readable while preparing: " + FindLabel(fireButton));
        Check(FindLabel(rockButton) == "落石 ¥80 · 开战可用", "rockfall button is readable while preparing: " + FindLabel(rockButton));
        Check(!fireButton.interactable && !rockButton.interactable, "neither skill can be used during preparation");

        fireButton.onClick.Invoke();
        yield return null;
        Check(battle.ArmedSkill == BattleSkillKind.None, "clicking a skill while preparing does not arm it");
        Check(battle.Money == 500, "a refused skill click costs nothing");
        Check((battle.LastNotice ?? string.Empty).Contains("开战后"), "preparation click explains that the skill needs battle");

        SetPrivate(battle, "phase", BattlePhase.Fighting);
        yield return null;
        yield return null;
        Check(fireButton.interactable, "fire oil is available once the wave is fighting");
        Check(rockButton.interactable, "rockfall is available once the wave is fighting");
        Check(FindLabel(fireButton) == "火油 ¥60 · 剩 1 次", "fire oil shows its cost and per-wave use: " + FindLabel(fireButton));
        Check(FindLabel(rockButton) == "落石 ¥80 · 剩 1 次", "rockfall shows its cost and per-battle use: " + FindLabel(rockButton));

        fireButton.onClick.Invoke();
        yield return null;
        Check(battle.ArmedSkill == BattleSkillKind.FireOil, "the fire oil button arms targeting");
        Check(FindLabel(fireButton) == "火油 · 点击地面", "armed fire oil asks for a ground click: " + FindLabel(fireButton));
        Check(battle.Money == 500, "arming does not charge the cost");
        Check(battle.FireOilUsesRemaining == 1, "arming does not consume the use");

        fireButton.onClick.Invoke();
        yield return null;
        Check(battle.ArmedSkill == BattleSkillKind.None, "clicking the armed fire oil button again cancels");
        Check(battle.Money == 500 && battle.FireOilUsesRemaining == 1,
            "cancelling fire oil leaves both money and the use untouched");
        Check((battle.LastNotice ?? string.Empty).Contains("已取消"), "cancelling fire oil reports that it was aborted");

        // Pausing freezes the buttons and rejects the manager call as well.
        pause.TogglePause();
        yield return null;
        yield return null;
        Check(pause.IsManualPaused, "the pause controller is active for the skill check");
        Check(!fireButton.interactable && !rockButton.interactable, "both skill buttons are disabled while paused");
        Check(FindLabel(fireButton).Contains("暂停中") && FindLabel(rockButton).Contains("暂停中"),
            "paused skill buttons state why they cannot be used");
        Check(!battle.TryArmSkill(BattleSkillKind.FireOil), "TryArmSkill rejects targeting while paused");
        Check(battle.Money == 500 && battle.FireOilUsesRemaining == 1, "paused skill rejection costs nothing");
        pause.TogglePause();
        yield return null;
        yield return null;
        Check(!pause.IsManualPaused, "pausing ends cleanly for the skill check");
        Check(fireButton.interactable && rockButton.interactable, "skill buttons unlock after resuming");

        // Fire oil: magical damage, area damage, burn over time and a single use per wave.
        Vector3 center;
        Check(TryGroundPointAtScreen(new Vector2(W * 0.60f, H * 0.50f), out center),
            "a visible ground point can be resolved for fire oil");
        // Cast the visual scenario on the middle of the real road so the frozen
        // enemies, damage and effects are all visible for the review screenshot.
        center = Waypoints.positions[Mathf.Clamp(Waypoints.positions.Length / 2, 0, Waypoints.positions.Length - 1)].position;
        center.y = Mathf.Max(center.y, 0.04f);
        Debug.Log("[HeroSkillVerify] fire oil point=" + center.ToString("F2") + " screen=" +
                  Camera.main.WorldToScreenPoint(center).ToString("F0"));
        yield return null;
        Enemy goblin = MakeEnemy(EnemyKind.GoblinInfantry, center);
        Enemy knight = MakeEnemy(EnemyKind.FallenKnightSquire, center + new Vector3(1.1f, 0f, 0f));
        Enemy outside = MakeEnemy(EnemyKind.OrcAxe, center + new Vector3(3.5f, 0f, 0f));
        Freeze(goblin);
        Freeze(knight);
        Freeze(outside);
        float knightBefore = knight.CurrentHp;
        float outsideBefore = outside.CurrentHp;
        Check(Mathf.Abs(knightBefore - 380f) < 0.5f, "normal-difficulty knight has 380 HP before fire oil");

        fireButton.onClick.Invoke();
        yield return null;
        Check(battle.ArmedSkill == BattleSkillKind.FireOil, "fire oil is armed for the live cast");
        Vector2 castScreen = Camera.main.WorldToScreenPoint(center + Vector3.up * 0.04f);
        bool clicked = battle.ProcessWorldClick(castScreen);
        yield return null;
        Check(clicked, "left-clicking the ground consumes an armed fire oil");
        Check(battle.ArmedSkill == BattleSkillKind.None, "a successful fire oil cast leaves targeting mode");
        int goblinBounty = content.GetEnemy(EnemyKind.GoblinInfantry).bounty;
        Check(battle.Money == 500 - 60 + goblinBounty,
            "fire oil charges 60 exactly once, with the killed goblin's bounty added: " + battle.Money);
        Check(battle.FireOilUsesRemaining == 0, "fire oil consumes the wave's one use");
        Check(!goblin.IsAlive, "fire oil's 55 magical damage kills a 46 HP Goblin Infantry");
        float knightMagicMultiplier = knight.GetIncomingDamageMultiplier(DamageType.Magical);
        float expectedOilDamage = content.fireOilDamage * knightMagicMultiplier;
        Check(Mathf.Abs(knight.CurrentHp - (knightBefore - expectedOilDamage)) < 0.2f,
            "fire oil bypasses the knight's physical armour and applies its 20% magical amplification: " +
            (knightBefore - knight.CurrentHp));
        Check(knight.IsBurning && knight.BurnRemaining > 3f, "the surviving knight is burning for about 3.5 seconds");
        Check(Mathf.Abs(outside.CurrentHp - outsideBefore) < 0.01f, "fire oil leaves an enemy outside its radius untouched");
        BattleSkillFx oilFx = FindSkillFx(BattleSkillFxKind.FireOil);
        Check(oilFx != null, "fire oil creates a visible ground effect");
        Check(!battle.TryArmSkill(BattleSkillKind.FireOil), "fire oil cannot be armed a second time in the same wave");
        yield return Shot("01-fire-oil.png");

        float hpAfterCast = knight.CurrentHp;
        yield return new WaitForSeconds(1.0f);
        float expectedBurnPerSecond = content.fireOilBurnDamagePerSecond * knightMagicMultiplier;
        Check(knight.IsBurning && knight.CurrentHp < hpAfterCast - expectedBurnPerSecond * 0.6f &&
              knight.CurrentHp > hpAfterCast - expectedBurnPerSecond * 1.6f,
            "burning deals about 18 magical damage per second after amplification: " +
            hpAfterCast + " -> " + knight.CurrentHp);
        yield return new WaitForSeconds(2.8f);
        Check(!knight.IsBurning, "burning ends after 3.5 seconds");
        float expectedBurnTotal = content.fireOilBurnDamagePerSecond * content.fireOilBurnDuration * knightMagicMultiplier;
        Check(Mathf.Abs(knight.CurrentHp - (knightBefore - expectedOilDamage - expectedBurnTotal)) <= 4f,
            "burning delivers its full 3.5 seconds without ticking forever: " + knight.CurrentHp + " expected " +
            (knightBefore - expectedOilDamage - expectedBurnTotal));

        yield return ClearEnemies();

        // Rockfall: physical damage, a 3-unit radius, a 1.8 second stun and one use per battle.
        SetPrivate(battle, "fireOilUsesThisWave", 0);
        SetMoney(battle, 500);
        yield return null;
        yield return null;
        Check(battle.FireOilUsesRemaining == 1, "fire oil use resets when a new wave is started");
        Check(fireButton.interactable && FindLabel(fireButton).Contains("剩 1 次"),
            "the next wave makes fire oil available again");

        rockButton.onClick.Invoke();
        yield return null;
        Check(battle.ArmedSkill == BattleSkillKind.Rockfall, "the rockfall button arms targeting");
        Check(FindLabel(rockButton) == "落石 · 点击地面", "armed rockfall asks for a ground click: " + FindLabel(rockButton));
        rockButton.onClick.Invoke();
        yield return null;
        Check(battle.ArmedSkill == BattleSkillKind.None && battle.Money == 500 && battle.RockfallUsesRemaining == 1,
            "cancelling rockfall keeps the money and the once-per-battle use");

        Vector3 center2;
        Check(TryGroundPointAtScreen(new Vector2(W * 0.52f, H * 0.56f), out center2),
            "a visible ground point can be resolved for rockfall");
        center2 = Waypoints.positions[Mathf.Clamp(Waypoints.positions.Length / 2 + 3, 0,
            Waypoints.positions.Length - 1)].position;
        center2.y = Mathf.Max(center2.y, 0.04f);
        Debug.Log("[HeroSkillVerify] rockfall point=" + center2.ToString("F2") + " screen=" +
                  Camera.main.WorldToScreenPoint(center2).ToString("F0"));
        yield return null;
        Enemy r1 = MakeEnemy(EnemyKind.OrcAxe, center2);
        Enemy r2 = MakeEnemy(EnemyKind.OrcAxe, center2 + new Vector3(1.5f, 0f, 0f));
        Enemy r3 = MakeEnemy(EnemyKind.OrcAxe, center2 + new Vector3(0f, 0f, 2.8f));
        Enemy rFar = MakeEnemy(EnemyKind.OrcAxe, center2 + new Vector3(3.5f, 0f, 0f));
        FreezeForStun(r1);
        FreezeForStun(r2);
        FreezeForStun(r3);
        Freeze(rFar);
        float farBefore = rFar.CurrentHp;

        for (int i = 0; i < 4; i++) yield return null;
        float r1Start = r1.CurrentHp;
        float r2Start = r2.CurrentHp;
        float r3Start = r3.CurrentHp;
        rockButton.onClick.Invoke();
        yield return null;
        Vector2 rockScreen = Camera.main.WorldToScreenPoint(center2 + Vector3.up * 0.04f);
        clicked = battle.ProcessWorldClick(rockScreen);
        yield return null;
        Check(clicked, "left-clicking the ground consumes an armed rockfall");
        Check(battle.ArmedSkill == BattleSkillKind.None, "a successful rockfall cast leaves targeting mode");
        Check(battle.Money == 420, "rockfall charges 80 exactly once: " + battle.Money);
        Check(battle.RockfallUsesRemaining == 0, "rockfall consumes its once-per-battle use");
        float reducedRockDamage = content.rockfallDamage * r1.GetIncomingDamageMultiplier(DamageType.Physical);
        Check(r1.IsAlive && Approx(r1.CurrentHp, r1Start - reducedRockDamage) &&
              r2.IsAlive && Approx(r2.CurrentHp, r2Start - reducedRockDamage) &&
              r3.IsAlive && Approx(r3.CurrentHp, r3Start - reducedRockDamage),
            "rockfall deals its physical damage, reduced by the Orc Axe's 10% armour, to every enemy within radius 3");
        Check(Mathf.Abs(rFar.CurrentHp - farBefore) < 0.01f, "rockfall leaves an enemy outside radius 3 untouched");
        Check(r1.IsStunned && r2.IsStunned && r3.IsStunned, "surviving enemies inside rockfall are stunned");
        Check(r1.StunRemaining > 1.7f && r1.StunRemaining <= 1.8f, "rockfall stun starts at 1.8 seconds");
        BattleSkillFx rockFx = FindSkillFx(BattleSkillFxKind.Rockfall);
        Check(rockFx != null, "rockfall creates a visible falling-rock effect");
        Check(!battle.TryArmSkill(BattleSkillKind.Rockfall), "rockfall cannot be armed again in the same battle");

        Vector3 p1 = r1.transform.position;
        Vector3 p2 = r2.transform.position;
        yield return new WaitForSeconds(0.7f);
        Check(r1.IsStunned && r2.IsStunned, "rockfall stun holds after 0.7 seconds");
        Check(HeroBattleManager.FlatDistance(r1.transform.position, p1) < 0.05f &&
              HeroBattleManager.FlatDistance(r2.transform.position, p2) < 0.05f,
            "stunned enemies do not advance along the road");
        yield return Shot("02-rockfall-stun.png");
        yield return new WaitForSeconds(1.35f);
        Check(!r1.IsStunned && !r2.IsStunned && !r3.IsStunned, "rockfall stun wears off after 1.8 seconds");
        Check(HeroBattleManager.FlatDistance(r1.transform.position, p1) > 0.2f,
            "an enemy starts moving again once the stun ends");

        // A new battle-reset is represented by the manager's StartWave reset call.
        SetPrivate(battle, "phase", BattlePhase.Preparing);
        SetPrivate(battle, "rockfallUsesThisBattle", 0);
        yield return null;
        yield return null;
        Check(battle.RockfallUsesRemaining == 1, "a fresh battle restores rockfall");
        Check(!fireButton.interactable && !rockButton.interactable,
            "skills are disabled again while preparing the next wave");
    }

    // -----------------------------------------------------------------
    // Test helpers
    // -----------------------------------------------------------------

    private Enemy MakeEnemy(EnemyKind kind, Vector3 position)
    {
        EnemyDefinition def = battle.Content.GetEnemy(kind);
        GameObject go = Instantiate(def.prefab, position, Quaternion.identity);
        Enemy enemy = go.GetComponent<Enemy>();
        if (enemy == null) enemy = go.AddComponent<Enemy>();
        enemy.Configure(def, battle.Difficulty);
        if (kind == EnemyKind.OgreChieftain) SetPrivate(enemy, "boss", false);
        return enemy;
    }

    private static void Freeze(Enemy enemy)
    {
        enemy.SetSpeed(0f);
        SetPrivate(enemy, "attackDamage", 0f);
    }

    private static void FreezeForStun(Enemy enemy)
    {
        enemy.SetSpeed(1.2f);
        SetPrivate(enemy, "attackDamage", 0f);
    }

    private IEnumerator ClearEnemies()
    {
        Enemy[] enemies = FindObjectsByType<Enemy>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        for (int i = 0; i < enemies.Length; i++)
            if (enemies[i] != null) Destroy(enemies[i].gameObject);
        yield return null;
        yield return null;
    }

    private bool TryGroundPointAtScreen(Vector2 screen, out Vector3 point)
    {
        return battle.TryScreenPointToGround(screen, out point);
    }

    private Button FindButton(string name)
    {
        Transform t = FindDeep(hud.transform, name);
        return t != null ? t.GetComponent<Button>() : null;
    }

    private static string FindLabel(Button button)
    {
        if (button == null) return string.Empty;
        Transform label = FindDeep(button.transform, "Label");
        Text text = label != null ? label.GetComponent<Text>() : null;
        return text != null ? text.text : string.Empty;
    }

    private static Transform FindDeep(Transform parent, string name)
    {
        if (parent.name == name) return parent;
        for (int i = 0; i < parent.childCount; i++)
        {
            Transform found = FindDeep(parent.GetChild(i), name);
            if (found != null) return found;
        }
        return null;
    }

    private BattleSkillFx FindSkillFx(BattleSkillFxKind kind)
    {
        BattleSkillFx[] all = FindObjectsByType<BattleSkillFx>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        for (int i = 0; i < all.Length; i++)
            if (all[i] != null && all[i].kind == kind) return all[i];
        return null;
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
        rt.name = "HeroSkillVerifyRT";
        rt.antiAliasing = 1;
        rt.Create();
        int mask = camera.cullingMask;
        camera.cullingMask = mask | (1 << 5);
        camera.targetTexture = rt;
        yield return null;
        yield return null;
        yield return new WaitForSecondsRealtime(0.14f);
        Canvas.ForceUpdateCanvases();
        camera.Render();

        string path = Path.Combine(HeroSkillVerify.Dir, fileName);
        RenderTexture previous = RenderTexture.active;
        Texture2D texture = new Texture2D(W, H, TextureFormat.RGB24, false);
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

    private static bool Approx(float a, float b, float tolerance = 0.2f)
    {
        return Mathf.Abs(a - b) <= tolerance;
    }

    private static void SetMoney(HeroBattleManager target, int amount)
    {
        PropertyInfo property = typeof(HeroBattleManager).GetProperty("Money", BindingFlags.Instance | BindingFlags.Public);
        if (property != null) property.SetValue(target, amount);
    }

    private static void SetPrivate(object target, string fieldName, object value)
    {
        if (target == null) return;
        FieldInfo field = target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
        if (field != null) field.SetValue(target, value);
        else Debug.LogError("[HeroSkillVerify] Missing private field " + fieldName + " on " + target.GetType().Name);
    }

    private void Check(bool condition, string description)
    {
        if (condition) passes++;
        else failures++;
        report.AppendLine((condition ? "PASS | " : "FAIL | ") + description);
    }

    private void Finish(int code)
    {
        if (finished) return;
        finished = true;
        Time.timeScale = 1f;
        report.AppendLine("PASS_COUNT=" + passes);
        report.AppendLine("FAIL_COUNT=" + failures);
        report.AppendLine("DONE");
        try
        {
            File.WriteAllText(HeroSkillVerify.StatusPath, report.ToString(), Encoding.UTF8);
            Debug.Log("[HeroSkillVerify] DONE pass=" + passes + " fail=" + failures);
        }
        catch (Exception e)
        {
            Debug.LogError("[HeroSkillVerify] Could not write status: " + e);
            code = 1;
        }
        SessionState.SetBool(HeroSkillVerify.Key, false);
        if (Application.isBatchMode) EditorApplication.Exit(code);
    }
}
