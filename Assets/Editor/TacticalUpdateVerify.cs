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
/// Play-mode acceptance for the 2026-12-26 rules update: damage types and boss,
/// tactical skills, four-hero cap, early start, army orders, manual focus and Endless.
/// </summary>
public static class TacticalUpdateVerify
{
    public const string Key = "TacticalUpdateVerify.Pending";
    public static string Dir
    {
        get { return Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "..", "_work", "tactical_update")); }
    }
    public static string StatusPath { get { return Path.Combine(Dir, "status.txt"); } }

    [MenuItem("Tools/Hero Defense/Verify Tactical Update")]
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
        if (!SessionState.GetBool(Key, false)) { EditorApplication.update -= Tick; return; }
        if (!EditorApplication.isPlaying) return;
        if (GameObject.Find("TacticalUpdateVerifyRunner") != null) return;
        GameObject go = new GameObject("TacticalUpdateVerifyRunner");
        UnityEngine.Object.DontDestroyOnLoad(go);
        go.AddComponent<TacticalUpdateVerifyRunner>();
        EditorApplication.update -= Tick;
    }
}

public class TacticalUpdateVerifyRunner : MonoBehaviour
{
    private readonly StringBuilder report = new StringBuilder();
    private int passes;
    private int failures;
    private bool finished;
    private float startedAt;
    private HeroBattleManager battle;
    private DefenseContent content;
    private CampaignProgress.Snapshot originalProgress;

    private void Awake()
    {
        startedAt = Time.realtimeSinceStartup;
    }

    private void Update()
    {
        if (!finished && Time.realtimeSinceStartup - startedAt > 85f)
        {
            report.AppendLine("FAIL | watchdog timeout");
            Finish(2);
        }
    }

    private IEnumerator Start()
    {
        yield return new WaitForSecondsRealtime(0.8f);
        battle = HeroBattleManager.Instance;
        if (battle == null) { Check(false, "battle manager exists"); Finish(1); yield break; }
        content = battle.Content;
        originalProgress = CampaignProgress.Capture();

        VerifyProgressChain();
        Check(content != null, "defense content loaded");
        Check(battle.Money == 280, "run starts with 280 money, got " + battle.Money);
        Check(battle.MaxDeployedHeroes == 4, "deployed cap is 4");
        Check(battle.OilUsesRemaining == 1 && battle.RockUsesRemaining == 1, "skill uses start at 1 / 1");
        Check(battle.Phase == BattlePhase.Preparing, "first wave starts in preparation");
        Check(!battle.ToggleSkillAim(TacticalSkillKind.Oil), "preparation cannot aim tactical skills");
        SetProperty(battle, "Difficulty", content.GetDifficulty(DifficultyTier.Normal));
        yield return null;

        int expectedBonus = battle.GetEarlyStartBonus();
        Check(expectedBonus == 12, "25-second prep offers the 12-gold early-start cap, got " + expectedBonus);
        bool early = battle.TryEarlyStart();
        Check(early && battle.Phase == BattlePhase.Fighting, "early start begins the next wave immediately");
        Check(battle.Money == 280 + expectedBonus, "early start pays its advertised bonus, money=" + battle.Money);
        yield return null;
        battle.enabled = false;
        KillAllEnemies();
        yield return null;

        // ---- physical / magic damage and enemy special roles -----------------
        Enemy knight = SpawnEnemy(EnemyKind.FallenKnightSquire, new Vector3(300f, 0f, 300f));
        float startHp = knight.CurrentHp;
        knight.TakeDamage(100f, DamageType.Physical);
        Check(Near(startHp - knight.CurrentHp, 55f), "knight takes 100 physical -> 55 damage, got " + (startHp - knight.CurrentHp));
        knight.TakeDamage(100f, DamageType.Magic);
        Check(Near(startHp - knight.CurrentHp, 175f), "knight takes 100 magic -> 120 damage (45% phys DR bypassed), total loss " + (startHp - knight.CurrentHp));
        KillEnemy(knight);
        yield return null;

        Enemy shaman = SpawnEnemy(EnemyKind.OrcShaman, new Vector3(400f, 0f, 400f));
        Enemy patient = SpawnEnemy(EnemyKind.OrcAxe, new Vector3(401.5f, 0f, 400f));
        patient.TakeDamage(100f, DamageType.Physical);
        float wounded = patient.CurrentHp;
        yield return new WaitForSecondsRealtime(0.25f);
        Check(shaman.IsSupport && shaman.HealAmount == 50f, "shaman is a 50-point support healer");
        Check(Near(patient.CurrentHp - wounded, 50f), "shaman heals a wounded ally for 50, got " + (patient.CurrentHp - wounded));
        KillEnemy(patient);
        KillEnemy(shaman);
        yield return null;

        // ---- oil / rock aiming, payment, uses, burn and stun -----------------
        SetProperty(battle, "Money", 600);
        Enemy oilTarget = SpawnEnemy(EnemyKind.OrcAxe, new Vector3(500f, 0f, 500f));
        float oilStart = oilTarget.CurrentHp;
        Check(battle.ToggleSkillAim(TacticalSkillKind.Oil), "Q oil enters aiming during combat");
        Check(battle.AimedSkill == TacticalSkillKind.Oil, "aimed skill is Oil");
        Check(battle.TryCastSkillAt(oilTarget.transform.position), "left-click ground casts Oil");
        Check(Near(oilStart - oilTarget.CurrentHp, 60.5f), "oil immediate damage 55 magic ×1.10 = 60.5, got " + (oilStart - oilTarget.CurrentHp));
        Check(battle.Money == 540, "oil deducts 60 money, now " + battle.Money);
        Check(battle.OilUsesRemaining == 0, "oil has one use per wave");
        Check(oilTarget.IsBurning && oilTarget.BurnRemaining > 3f, "oil applies a 3.5 second burn");
        yield return new WaitForSecondsRealtime(3.8f);
        Check(oilTarget != null && oilTarget.IsAlive && Near(oilTarget.CurrentHp, oilStart - 60.5f - 69.3f),
            "oil burn ticks 18 magic/s ×1.10 for 3.5s = 69.3, hp=" + (oilTarget != null ? oilTarget.CurrentHp : -1f));
        Check(!battle.ToggleSkillAim(TacticalSkillKind.Oil), "used oil cannot be aimed again this wave");
        Invoke(battle, "StartWave", 2);
        Check(battle.OilUsesRemaining == 1, "next wave start restores oil");
        KillEnemy(oilTarget);
        yield return null;

        Enemy rockTarget = SpawnEnemy(EnemyKind.OrcAxe, new Vector3(600f, 0f, 600f));
        float rockStart = rockTarget.CurrentHp;
        int rockMoneyBefore = battle.Money;
        Check(battle.ToggleSkillAim(TacticalSkillKind.Rock), "E rock enters aiming during combat");
        Check(battle.TryCastSkillAt(rockTarget.transform.position), "left-click ground casts Rock");
        Check(Near(rockStart - rockTarget.CurrentHp, 117f), "rock deals 130 physical ×0.90 = 117, got " + (rockStart - rockTarget.CurrentHp));
        Check(battle.Money == rockMoneyBefore - 80, "rock deducts 80 money, now " + battle.Money);
        Check(battle.RockUsesRemaining == 0, "rock has only one use per run");
        Check(rockTarget.IsStunned && rockTarget.StunRemaining > 1f, "rock stuns for 1.8s");
        rockTarget.SetSpeed(3f);
        Vector3 rest = rockTarget.transform.position;
        yield return new WaitForSecondsRealtime(0.45f);
        Check(Vector3.Distance(rest, rockTarget.transform.position) < 0.02f, "stunned enemy cannot move");
        yield return new WaitForSecondsRealtime(1.8f);
        Check(!rockTarget.IsStunned && Vector3.Distance(rest, rockTarget.transform.position) > 0.2f, "enemy resumes moving after stun ends");
        Check(!battle.ToggleSkillAim(TacticalSkillKind.Rock), "used rock cannot be aimed again this run");
        KillEnemy(rockTarget);
        yield return null;

        // ---- four-hero cap, actual paid costs and 60% refund ----------------
        SetProperty(battle, "Money", 2000);
        HeroKind[] picked = { HeroKind.ShieldGuard, HeroKind.Warrior, HeroKind.Archer, HeroKind.Mage };
        for (int i = 0; i < picked.Length; i++)
        {
            MapCube cube = FreeGrass(i);
            Check(cube != null && battle.TryDeploy(picked[i], cube), "deploy " + picked[i] + " within four slots");
        }
        Check(battle.DeployedHeroCount == 4, "four heroes are deployed");
        MapCube fifth = FreeGrass(4);
        Check(fifth != null && !battle.TryDeploy(HeroKind.Cavalry, fifth), "fifth hero is rejected by the four-hero cap");
        Check(battle.DeployedHeroCount == 4, "fifth hero did not enter the field");
        Check(battle.LastNotice.Contains("上阵已满"), "full-roster notice is shown");
        HeroUnit shield = battle.GetUnit(HeroKind.ShieldGuard);
        Check(shield != null && battle.GetRefund(shield) == 72, "retreat refund is 60% of 120 = 72, got " +
            (shield != null ? battle.GetRefund(shield) : -1));
        for (int i = 0; i < HeroUnit.All.Count; i++)
            SetField(HeroUnit.All[i], "attackTimer", 9999f);
        yield return null;

        // ---- boss 50% trigger, stun/summon, and lethal-window bypass --------
        int goblinsBefore = CountEnemies("哥布林步兵");
        Enemy boss = SpawnEnemy(EnemyKind.OgreChieftain, shield.transform.position + Vector3.right * 1.2f);
        boss.SetSpeed(0f);
        for (int i = 0; i < 8; i++) boss.TakeDamage(100f, DamageType.Physical);
        Check(!boss.BossTriggered && boss.CurrentHp > boss.MaxHp * 0.5f, "boss does not trigger above 50% hp");
        boss.TakeDamage(100f, DamageType.Physical);
        Check(boss.BossTriggered, "boss crosses 50% and triggers once");
        Check(CountEnemies("哥布林步兵") == goblinsBefore + 4, "boss summons four goblin infantry");
        Check(shield.IsStunned, "boss stun hits heroes within 4.5");
        int afterTrigger = CountEnemies("哥布林步兵");
        boss.TakeDamage(20f, DamageType.Physical);
        Check(CountEnemies("哥布林步兵") == afterTrigger, "boss trigger does not repeat");
        KillEnemy(boss);
        KillEnemiesByName("哥布林步兵");
        yield return null;

        Enemy doomedBoss = SpawnEnemy(EnemyKind.OgreChieftain, shield.transform.position + Vector3.right * 1.2f);
        doomedBoss.TakeDamage(1000000000f, DamageType.Physical);
        Check(!doomedBoss.BossTriggered && CountEnemies("哥布林步兵") == 0,
            "one-shot kill skips the 50% trigger and summons nothing");
        yield return null;

        // ---- army orders: three distinct choices, regular exclusion, effects -
        List<ArmyOrderKind> owned = new List<ArmyOrderKind>();
        for (int round = 0; round < 4; round++)
        {
            ResetOrderStacks();
            for (int i = 0; i < owned.Count; i++) GetStacks()[ (int)owned[i] ] = 1;
            Invoke(battle, "BeginArmyOrderChoice");
            if (round == 0)
            {
                yield return null;
                GameObject orderPanel = GameObject.Find("ArmyOrderOverlay");
                Check(orderPanel != null && orderPanel.activeInHierarchy, "army order tri-choice overlay is shown in the HUD");
            }
            Check(battle.IsOrderChoiceOpen && battle.OrderChoices.Count == 3, "army order choice opens with three cards, round " + round);
            HashSet<ArmyOrderKind> inRound = new HashSet<ArmyOrderKind>();
            for (int i = 0; i < battle.OrderChoices.Count; i++)
            {
                inRound.Add(battle.OrderChoices[i]);
                Check(!owned.Contains(battle.OrderChoices[i]), "regular tiers never re-offer an owned order");
            }
            Check(inRound.Count == 3, "three offered army orders are distinct");
            Check(!battle.TryEarlyStart(), "early start is locked while choosing an army order");
            ArmyOrderKind chosen = battle.OrderChoices[0];
            Check(battle.ChooseArmyOrder(0) && !battle.IsOrderChoiceOpen, "choosing one order closes the panel");
            Check(battle.GetArmyOrderStacks(chosen) == 1, "chosen order is owned at one stack");
            owned.Add(chosen);
        }
        ResetOrderStacks();
        for (int i = 0; i < 15; i++) GetStacks()[i] = 2;
        Check(battle.GetDeployCost(HeroKind.ShieldGuard) == Mathf.RoundToInt(120 * 0.85f * 0.85f), "two Recruit stacks multiply deployment by 0.85²");
        Check(battle.GetUpgradeCost(HeroKind.ShieldGuard) == Mathf.RoundToInt(140 * 0.85f * 0.85f), "two Forge stacks multiply upgrade by 0.85²");
        Check(battle.GetSalaryAmount() == 30, "two Salary stacks add +10 per salary tick");
        Check(Near(battle.GetBountyMultiplier(), 1.4f), "two Bounty stacks add +40% bounty");
        Check(Near(battle.GetAttackSpeedMultiplier(), 1.2f), "two Haste stacks add +20% attack speed");
        Check(Near(battle.GetMaxHpMultiplier(), 1.4f), "two Fortify stacks add +40% max hp");
        Check(Near(battle.GetRangeMultiplier(), 1.2f), "two FarSight stacks add +20% range");
        Check(Near(battle.GetArmorBreakMultiplier(), 1.16f), "two ArmorBreak stacks add +16% damage taken");
        Check(Near(battle.GetSkillDamageMultiplier(), 1.5f), "two FireAttack stacks add +50% skill damage");
        Check(battle.GetSupplyBonusPerWave() == 50, "two Supply stacks add +50 per cleared wave");
        HeroUnit archer = battle.GetUnit(HeroKind.Archer);
        HeroUnit mage = battle.GetUnit(HeroKind.Mage);
        Check(Near(archer.Power, 28f * 1.8f), "archer power receives Assault and Piercing stacks");
        Check(Near(mage.Power, 52f * 1.8f), "mage power receives Assault and Arcane stacks");
        Check(Near(archer.AttackInterval, 0.6f / 1.2f), "Haste shortens attack interval proportionally");
        Check(Near(archer.MaxHp, 140f * 1.4f), "Fortify multiplies hero max hp");
        Check(Near(archer.CurrentRange, 7.5f * 1.2f), "FarSight multiplies hero range");
        ResetOrderStacks();
        yield return null;

        // ---- archer/mage manual focus A/B/C, death release, role restriction -
        Enemy focus = SpawnEnemy(EnemyKind.OrcAxe, archer.transform.position + new Vector3(1.5f, 0f, 0f));
        float archerPath = battle.GetPathProgress(archer.transform.position);
        focus.SetRouteProgressForSummon(0, archerPath);
        battle.SelectHero(archer);
        Check(battle.TryLockSelectedTarget(focus), "archer can lock an enemy inside range (A)");
        Check(battle.GetLockedTarget(HeroKind.Archer) == focus && battle.GetLockedTarget(HeroKind.Mage) == null, "lock belongs to the selected archer only");
        Check(battle.FindAttackTarget(archer) == focus, "locked target overrides automatic priority");
        focus.transform.position = archer.transform.position + new Vector3(100f, 0f, 0f);
        focus.SetRouteProgressForSummon(0, Mathf.Max(0f, archerPath - 1f));
        Invoke(battle, "UpdateManualLocks");
        Check(battle.GetLockedTarget(HeroKind.Archer) == focus, "lock is kept while target is still approaching (B)");
        Check(battle.FindAttackTarget(archer) == null, "locked archer waits instead of shooting another target");
        focus.SetRouteProgressForSummon(0, archerPath + 1f);
        Invoke(battle, "UpdateManualLocks");
        Check(battle.GetLockedTarget(HeroKind.Archer) == null, "lock auto-clears after target leaves range into C");
        Check(!battle.TryLockSelectedTarget(focus), "a target already in C cannot be locked");
        focus.transform.position = archer.transform.position + new Vector3(1.5f, 0f, 0f);
        focus.SetRouteProgressForSummon(0, archerPath);
        Check(battle.TryLockSelectedTarget(focus), "target can be locked again after re-entering A");
        KillEnemy(focus);
        Invoke(battle, "UpdateManualLocks");
        Check(battle.GetLockedTarget(HeroKind.Archer) == null, "locked target death releases the lock");
        yield return null;
        Enemy notForShield = SpawnEnemy(EnemyKind.OrcAxe, shield.transform.position + new Vector3(1.5f, 0f, 0f));
        battle.SelectHero(shield);
        Check(!battle.TryLockSelectedTarget(notForShield), "non-ranged heroes cannot manually lock");
        KillEnemy(notForShield);
        yield return null;

        // ---- Endless unlock/scaling/growth and completion bypass --------------
        DifficultyDefinition endless = content.GetDifficulty(DifficultyTier.Endless);
        Enemy scaling = SpawnEnemy(EnemyKind.OrcAxe, new Vector3(700f, 0f, 700f));
        scaling.Configure(content.GetEnemy(EnemyKind.OrcAxe), endless, 12);
        Check(Near(scaling.MaxHp, 175f * 1.55f), "Endless wave 12 has only the base 1.55 HP multiplier");
        scaling.Configure(content.GetEnemy(EnemyKind.OrcAxe), endless, 13);
        Check(Near(scaling.MaxHp, 175f * 1.55f * 1.18f), "Endless wave 13 adds +18% HP");
        Check(Near(scaling.AttackDamage, 36f * 1.7f * 1.12f), "Endless wave 13 adds +12% attack");
        scaling.Configure(content.GetEnemy(EnemyKind.OrcAxe), endless, 17);
        Check(Near(scaling.speed, 1.7f * 1.02f), "Endless wave 17 first adds +2% speed");
        scaling.Configure(content.GetEnemy(EnemyKind.OrcAxe), endless, 22);
        Check(Near(scaling.speed, 1.7f * 1.04f), "Endless wave 22 adds another +2% speed");
        KillEnemy(scaling);
        yield return null;

        SetProperty(battle, "Difficulty", endless);
        Check(battle.IsEndless, "manager switches to Endless definition");
        CampaignProgress.ClearSaved();
        SetField(battle, "currentWaveNumber", 12);
        SetField(battle, "phase", BattlePhase.Fighting);
        Invoke(battle, "CompleteWave");
        Check(!battle.Victory && !battle.ResultResolved, "Endless clearing wave 12 does not resolve victory");
        Check(battle.CurrentWave == 13 && battle.Phase == BattlePhase.Preparing, "Endless advances to wave 13 preparation");
        Check(battle.IsOrderChoiceOpen, "Endless also offers the every-three-wave army order after wave 12");
        if (battle.IsOrderChoiceOpen) battle.ChooseArmyOrder(0);
        Invoke(battle, "StartWave", 13);
        Check(battle.Phase == BattlePhase.Fighting && battle.OilUsesRemaining == 1, "Endless wave 13 starts normally and restores oil");
        Check(CampaignProgress.BestEndlessWave == 13, "reaching wave 13 saves best record 13");
        battle.NotifyEnemyLeaked(null);
        Check(battle.Defeat && battle.ResultResolved, "Endless ends on the first leaked enemy");
        Check(battle.WavesCleared == 12 && battle.CurrentWave == 13,
            "mid-wave-13 defeat keeps 12 cleared waves but current wave 13");
        yield return null;
        GameObject endlessResult = GameObject.Find("ResultOverlay");
        string endlessSummary = endlessResult != null ? CollectText(endlessResult.transform) : string.Empty;
        Check(endlessSummary.Contains("止步于第 13 波"),
            "Endless result reports the in-progress wave 13, not only the 12 cleared waves");
        Check(endlessSummary.Contains("最佳纪录第 13 波"), "Endless result reports the saved best wave 13");

        Debug.Log("[TacticalUpdateVerify] DONE pass=" + passes + " fail=" + failures + "\n" + report);
        Finish(failures == 0 ? 0 : 1);
    }

    private void VerifyProgressChain()
    {
        CampaignProgress.ClearSaved();
        Check(CampaignProgress.IsUnlocked(DifficultyTier.Easy) && !CampaignProgress.IsUnlocked(DifficultyTier.Normal), "Easy open, Normal locked fresh");
        Check(!CampaignProgress.RecordVictory(DifficultyTier.Normal), "locked Normal rejects victory record");
        CampaignProgress.SelectedDifficulty = DifficultyTier.Normal;
        Check(CampaignProgress.SelectedDifficulty == DifficultyTier.Easy, "locked tier cannot be selected");
        CampaignProgress.RecordVictory(DifficultyTier.Easy);
        Check(CampaignProgress.IsUnlocked(DifficultyTier.Normal) && !CampaignProgress.IsUnlocked(DifficultyTier.Hard), "Easy clear unlocks only Normal");
        CampaignProgress.RecordVictory(DifficultyTier.Normal);
        Check(CampaignProgress.IsUnlocked(DifficultyTier.Hard) && !CampaignProgress.IsUnlocked(DifficultyTier.Endless), "Normal clear unlocks only Hard");
        CampaignProgress.RecordVictory(DifficultyTier.Hard);
        Check(CampaignProgress.IsUnlocked(DifficultyTier.Endless), "Hard clear unlocks Endless");
        CampaignProgress.SelectedDifficulty = DifficultyTier.Endless;
        Check(CampaignProgress.SelectedDifficulty == DifficultyTier.Endless, "Endless can be selected after Hard");
        CampaignProgress.RecordEndlessWave(17);
        CampaignProgress.RecordEndlessWave(12);
        Check(CampaignProgress.BestEndlessWave == 17, "best Endless wave only keeps the max");
        CampaignProgress.Restore(originalProgress);
    }

    private Enemy SpawnEnemy(EnemyKind kind, Vector3 position)
    {
        EnemyDefinition def = content.GetEnemy(kind);
        GameObject go = UnityEngine.Object.Instantiate(def.prefab, position, Quaternion.identity);
        Enemy enemy = go.GetComponent<Enemy>();
        if (enemy == null) enemy = go.AddComponent<Enemy>();
        enemy.Configure(def, battle.Difficulty, battle.CurrentWave);
        enemy.SetSpeed(0f);
        return enemy;
    }

    private void KillEnemy(Enemy enemy)
    {
        if (enemy != null && enemy.IsAlive) enemy.TakeDamage(1000000000f, DamageType.Magic);
    }

    private void KillAllEnemies()
    {
        List<Enemy> enemies = new List<Enemy>(Enemy.All);
        for (int i = 0; i < enemies.Count; i++) KillEnemy(enemies[i]);
    }

    private int CountEnemies(string displayName)
    {
        int count = 0;
        IReadOnlyList<Enemy> all = Enemy.All;
        for (int i = 0; i < all.Count; i++)
            if (all[i] != null && all[i].IsAlive && all[i].DisplayName == displayName) count++;
        return count;
    }

    private void KillEnemiesByName(string displayName)
    {
        List<Enemy> enemies = new List<Enemy>(Enemy.All);
        for (int i = 0; i < enemies.Count; i++)
            if (enemies[i] != null && enemies[i].IsAlive && enemies[i].DisplayName == displayName) KillEnemy(enemies[i]);
    }

    private MapCube FreeGrass(int ordinal)
    {
        int seen = 0;
        MapCube[] cubes = FindObjectsByType<MapCube>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < cubes.Length; i++)
        {
            if (cubes[i] == null || cubes[i].slot != MapCubeSlot.Grass) continue;
            if (cubes[i].heroUnit != null && cubes[i].heroUnit.IsAlive) continue;
            if (seen == ordinal) return cubes[i];
            seen++;
        }
        return null;
    }

    private int[] GetStacks()
    {
        return (int[])GetField(battle, "armyOrderStacks");
    }

    private void ResetOrderStacks()
    {
        int[] stacks = GetStacks();
        for (int i = 0; i < stacks.Length; i++) stacks[i] = 0;
    }

    private static bool Near(float a, float b) { return Mathf.Abs(a - b) < 0.02f; }

    private static string CollectText(Transform root)
    {
        if (root == null) return string.Empty;
        StringBuilder sb = new StringBuilder();
        Text[] texts = root.GetComponentsInChildren<Text>(true);
        for (int i = 0; i < texts.Length; i++)
            if (texts[i] != null && !string.IsNullOrEmpty(texts[i].text))
                sb.Append(texts[i].text).Append(' ');
        return sb.ToString();
    }

    private void Check(bool condition, string message)
    {
        if (condition) passes++; else failures++;
        report.AppendLine((condition ? "PASS | " : "FAIL | ") + message);
    }

    private static object GetField(object target, string name)
    {
        FieldInfo field = target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
        if (field == null) { Debug.LogError("[TacticalUpdateVerify] missing field " + name); return null; }
        return field.GetValue(target);
    }

    private static void SetField(object target, string name, object value)
    {
        FieldInfo field = target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
        if (field == null) { Debug.LogError("[TacticalUpdateVerify] missing field " + name); return; }
        field.SetValue(target, value);
    }

    private static void SetProperty(object target, string name, object value)
    {
        PropertyInfo property = target.GetType().GetProperty(name, BindingFlags.Instance | BindingFlags.Public);
        MethodInfo setter = property != null ? property.GetSetMethod(true) : null;
        if (setter == null) { Debug.LogError("[TacticalUpdateVerify] missing property setter " + name); return; }
        setter.Invoke(target, new[] { value });
    }

    private static object Invoke(object target, string name, params object[] args)
    {
        MethodInfo method = target.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic);
        if (method == null) { Debug.LogError("[TacticalUpdateVerify] missing method " + name); return null; }
        return method.Invoke(target, args);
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
            CampaignProgress.Restore(originalProgress);
            File.WriteAllText(TacticalUpdateVerify.StatusPath, report.ToString(), new UTF8Encoding(false));
            Debug.Log("[TacticalUpdateVerify] DONE code=" + code + "\n" + report);
        }
        catch (Exception e) { Debug.LogError("[TacticalUpdateVerify] write failed " + e); code = 1; }
        try { SessionState.SetBool(TacticalUpdateVerify.Key, false); } catch { }
        EditorApplication.Exit(code);
    }
}
