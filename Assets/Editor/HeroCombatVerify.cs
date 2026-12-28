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
/// Play-mode verification for step 4: all six enemy definitions, difficulty scaling,
/// blocking, enemy ranged attacks and splash, hero armor/healing, and the hero-specific
/// attack rules (cleave, every-third-hit splash, front-most targeting, cluster AoE).
/// </summary>
public static class HeroCombatVerify
{
    public const string Key = "HeroCombatVerify.Pending";

    public static string Dir
    {
        get { return Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "..", "_work", "hero_combat")); }
    }

    public static string StatusPath { get { return Path.Combine(Dir, "status.txt"); } }

    [MenuItem("Tools/Hero Defense/Verify Enemy Combat")]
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
        if (GameObject.Find("HeroCombatVerifyRunner") != null) return;
        GameObject go = new GameObject("HeroCombatVerifyRunner");
        UnityEngine.Object.DontDestroyOnLoad(go);
        go.AddComponent<HeroCombatVerifyRunner>();
        EditorApplication.update -= Tick;
    }
}

public class HeroCombatVerifyRunner : MonoBehaviour
{
    private readonly StringBuilder report = new StringBuilder();
    private int passes;
    private int failures;
    private bool finished;
    private float startedAt;
    private HeroBattleManager battle;

    private void Awake()
    {
        startedAt = Time.realtimeSinceStartup;
    }

    private void Update()
    {
        if (!finished && Time.realtimeSinceStartup - startedAt > 100f)
        {
            Debug.LogError("[HeroCombatVerify] TIMEOUT");
            Finish(2);
        }
    }

    private IEnumerator Start()
    {
        yield return new WaitForSecondsRealtime(0.7f);
        battle = HeroBattleManager.Instance;
        Check(battle != null, "battle manager is available");
        if (battle == null)
        {
            Finish(1);
            yield break;
        }

        yield return Verify();
        Finish(failures == 0 ? 0 : 1);
    }

    private IEnumerator Verify()
    {
        // Keep this isolated from the authored first-wave timer. Normal-difficulty
        // expectations are then exactly the values stored in DefenseContent.
        SetPrivate(battle, "phaseTimer", 5000f);
        SetProperty(battle, "Difficulty", battle.Content.GetDifficulty(DifficultyTier.Normal));
        yield return null;

        Check(battle.Difficulty != null && battle.Difficulty.tier == DifficultyTier.Normal,
            "verification runs against the Normal difficulty definition");
        Check(battle.Difficulty.enemyHealthMultiplier == 1f &&
              battle.Difficulty.enemyAttackMultiplier == 1.7f,
            "Normal keeps authored health and scales enemy attack by 1.70");

        // ---------------------------------------------------------------
        // Enemy data contract: all six kinds exist and have usable prefabs.
        // ---------------------------------------------------------------
        EnemyKind[] kinds = (EnemyKind[])Enum.GetValues(typeof(EnemyKind));
        Check(kinds.Length == 6, "six enemy kinds are defined, got " + kinds.Length);
        foreach (EnemyKind kind in kinds)
        {
            EnemyDefinition def = battle.Content.GetEnemy(kind);
            Check(def != null && def.prefab != null && def.prefab.GetComponent<Enemy>() != null,
                kind + " definition has an Enemy prefab");
            if (def == null) continue;
            Check(def.maxHp > 0f && def.moveSpeed >= 0f && def.attackInterval > 0f && def.bounty >= 0,
                kind + " has complete combat data");
        }

        EnemyDefinition infantry = battle.Content.GetEnemy(EnemyKind.GoblinInfantry);
        EnemyDefinition knight = battle.Content.GetEnemy(EnemyKind.FallenKnightSquire);
        EnemyDefinition shaman = battle.Content.GetEnemy(EnemyKind.OrcShaman);
        EnemyDefinition ogre = battle.Content.GetEnemy(EnemyKind.OgreChieftain);
        Check(infantry.moveSpeed > 2f, "goblin infantry is a fast enemy");
        Check(knight.physicalDamageReductionPercent == 45 &&
              knight.magicalDamageReductionPercent == 0 &&
              knight.magicalDamageAmplificationPercent == 20,
            "FallenKnightSquire resists physical damage by 45% but takes 20% extra magic damage");
        Check(shaman.supportHealer && !shaman.ranged && shaman.attackDamage <= 0f &&
              shaman.healAmount > 0f && shaman.healRadius > 0f,
            "OrcShaman is a non-attacking support healer");
        Check(ogre.boss && ogre.maxHp >= 1000f && ogre.bounty >= 50 &&
              ogre.bossSummonCount == 4,
            "OgreChieftain is the heavy boss that summons four reinforcements");
        // The Ogre carries armour against both damage types, so the legacy hero-skill
        // expectations stay net of 20% mitigation. "Full splash" means no additional
        // AoE falloff on top of that mitigation.
        float ogreMitigation = 1f - ogre.physicalDamageReductionPercent / 100f;

        // ---------------------------------------------------------------
        // Enemy nameplates: every spawned kind carries its Chinese name.
        // ---------------------------------------------------------------
        yield return ResetArena();
        Enemy[] namedEnemies = new Enemy[kinds.Length];
        for (int i = 0; i < kinds.Length; i++)
            namedEnemies[i] = MakeEnemy(kinds[i], battle.SpawnPoint + new Vector3(i * 1.2f, 0f, 1.0f));
        yield return null;
        yield return null;

        Canvas hud = null;
        Canvas[] canvases = FindObjectsByType<Canvas>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        for (int i = 0; i < canvases.Length; i++)
            if (canvases[i] != null && canvases[i].name == "HeroBattleHudCanvas") hud = canvases[i];
        Check(hud != null, "battle HUD is available for enemy nameplate verification");

        HashSet<string> plateLabels = new HashSet<string>();
        if (hud != null)
        {
            Text[] texts = hud.GetComponentsInChildren<Text>(true);
            for (int i = 0; i < texts.Length; i++)
            {
                Transform parent = texts[i] != null ? texts[i].transform.parent : null;
                if (parent != null && parent.name == "EnemyWorldBar" && texts[i].name == "Label" &&
                    !string.IsNullOrEmpty(texts[i].text))
                    plateLabels.Add(texts[i].text);
            }
        }
        for (int i = 0; i < kinds.Length; i++)
        {
            EnemyDefinition def = battle.Content.GetEnemy(kinds[i]);
            Check(namedEnemies[i] != null && namedEnemies[i].DisplayName == def.displayName,
                kinds[i] + " Enemy carries its Chinese display name");
            Check(!string.IsNullOrEmpty(def.displayName) && plateLabels.Contains(def.displayName),
                "the HUD creates a head label for " + kinds[i] + " named " + def.displayName);
        }
        yield return ResetArena();

        // ---------------------------------------------------------------
        // Configure: Normal values, Hard scaling, armor reduction.
        // ---------------------------------------------------------------
        yield return ResetArena();
        Vector3 safe = battle.SpawnPoint + new Vector3(30f, 0f, 30f);
        Enemy hard = MakeEnemy(EnemyKind.FallenKnightSquire, safe);
        hard.Configure(knight, battle.Content.GetDifficulty(DifficultyTier.Hard));
        Check(Approx(hard.MaxHp, knight.maxHp * 1.55f, 0.05f),
            "Hard scales enemy health by 1.55, got " + hard.MaxHp.ToString("0.00"));
        Check(Approx(hard.AttackDamage, knight.attackDamage * 1.7f, 0.05f),
            "Hard scales enemy attack by 1.70, got " + hard.AttackDamage.ToString("0.00"));
        Check(Approx(hard.GetIncomingDamageMultiplier(DamageType.Physical), 0.55f, 0.001f) &&
              Approx(hard.GetIncomingDamageMultiplier(DamageType.Magical), 1.2f, 0.001f),
            "physical and magical multipliers survive Configure");
        hard.SetSpeed(0f);
        Destroy(hard.gameObject);
        yield return null;

        Enemy armored = MakeEnemy(EnemyKind.FallenKnightSquire, safe);
        float bluntBefore = armored.CurrentHp;
        armored.TakeDamage(100f);
        float expectedLoss = 100f * armored.GetIncomingDamageMultiplier(DamageType.Physical);
        Check(Approx(armored.CurrentHp, bluntBefore - expectedLoss, 0.05f),
            "45% armor turns 100 raw damage into 55 HP loss, got " + (bluntBefore - armored.CurrentHp).ToString("0.00"));
        armored.SetSpeed(0f);
        SetPrivate(armored, "attackDamage", 0f);
        yield return null;

        // ---------------------------------------------------------------
        // ShieldGuard damage reduction and Cleric healing.
        // ---------------------------------------------------------------
        yield return ResetArena();
        Vector3 p = SafeWaypoint(4);
        HeroUnit shield = MakeHero(HeroKind.ShieldGuard, p);
        float shieldMax = shield.MaxHp;
        shield.TakeDamage(100f);
        Check(Approx(shield.CurrentHp, shieldMax - 80f, 0.05f),
            "ShieldGuard takes 20% less damage at level 1 (100 -> 80)");
        HeroUnit cleric = MakeHero(HeroKind.Cleric, p + new Vector3(1.0f, 0f, 0f));
        Check(Approx(cleric.Power, 55f, 0.01f) && Approx(cleric.CurrentRange, 6.5f, 0.01f),
            "Cleric starts with 55 healing, 6.5 range and a 2 second interval");
        yield return null;
        yield return null;
        float afterFirstHeal = shield.CurrentHp;
        Check(Approx(afterFirstHeal, Mathf.Min(shieldMax, shieldMax - 80f + cleric.Power), 0.1f),
            "Cleric heals the damaged lowest-HP ally in range, got " + afterFirstHeal.ToString("0.00"));

        Enemy dummy = MakeEnemy(EnemyKind.GoblinInfantry, p + new Vector3(5.0f, 0f, 0f));
        dummy.SetSpeed(0f);
        SetPrivate(dummy, "attackDamage", 0f);
        float dummyBefore = dummy.CurrentHp;
        yield return new WaitForSeconds(2.15f);
        Check(Approx(dummy.CurrentHp, dummyBefore, 0.05f),
            "Cleric does not deal attack damage to enemies");

        shield.ApplyUpgrade();
        shield.TakeDamage(100f);
        float prior = shield.CurrentHp;
        shield.TakeDamage(100f);
        Check(Approx(prior - shield.CurrentHp, 70f, 0.05f),
            "ShieldGuard's level-2 armor takes 30% less damage (100 -> 70)");
        yield return ResetArena();

        // ---------------------------------------------------------------
        // Melee blocking + ranged enemy stops to attack and splashes.
        // ---------------------------------------------------------------
        Vector3 roadPoint = SafeWaypoint(8);
        MapCube road = NearestCube(MapCubeSlot.StoneRoad, roadPoint);
        Check(road != null, "found a stone-road slot for the blocking test");
        HeroUnit blocker = road != null ? MakeHero(HeroKind.ShieldGuard, road.transform.position, road) : null;
        Check(blocker != null && blocker.BlocksRoad, "a melee hero on a stone-road slot blocks the road");
        Enemy orc = MakeEnemy(EnemyKind.OrcAxe, road != null ? road.transform.position : roadPoint);
        float orcStart = orc.CurrentHp;
        Vector3 orcPosition = orc.transform.position;
        float blockerBefore = blocker != null ? blocker.CurrentHp : 0f;
        yield return new WaitForSeconds(1.15f);
        Check(blocker != null && blocker.CurrentHp < blockerBefore, "a blocked melee enemy attacks the road blocker");
        Check(Approx(HeroBattleManager.FlatDistance(orc.transform.position, orcPosition), 0f, 0.05f),
            "a blocked melee enemy stops moving and remains in melee contact");
        Check(orc.CurrentHp < orcStart, "the road blocker fights back and damages the blocked enemy");
        yield return ResetArena();

        Vector3 rangedPoint = SafeWaypoint(12);
        HeroUnit splashShield = MakeHero(HeroKind.ShieldGuard, rangedPoint);
        HeroUnit splashWarrior = MakeHero(HeroKind.Warrior, rangedPoint + new Vector3(0.5f, 0f, 0f));
        // Use a controlled splash profile on a real ranged enemy prefab: this exercises
        // the engine's ranged-attack splash path independently from the shaman's new
        // support-only role.
        Enemy ranged = MakeEnemy(EnemyKind.GoblinArcher, rangedPoint + new Vector3(4.5f, 0f, 0f));
        SetPrivate(ranged, "attackDamage", 30f);
        SetPrivate(ranged, "attackInterval", 0.75f);
        SetPrivate(ranged, "attackRange", 5.0f);
        SetPrivate(ranged, "splashRadius", 1.8f);
        ranged.SetSpeed(2f);
        Vector3 rangedPosition = ranged.transform.position;
        float shieldBeforeHit = splashShield.CurrentHp;
        float warriorBeforeHit = splashWarrior.CurrentHp;
        yield return new WaitForSeconds(0.55f);
        float expectedShieldLoss = ranged.AttackDamage * (1f - splashShield.DamageReductionPercent / 100f);
        float expectedWarriorLoss = ranged.AttackDamage;
        Check(splashShield.CurrentHp < shieldBeforeHit && splashWarrior.CurrentHp < warriorBeforeHit,
            "a ranged enemy stops and its splash attack hits both nearby heroes");
        Check(Approx(shieldBeforeHit - splashShield.CurrentHp, expectedShieldLoss, 0.1f),
            "ranged splash respects the primary target's armor");
        Check(Approx(warriorBeforeHit - splashWarrior.CurrentHp, expectedWarriorLoss, 0.1f),
            "ranged splash deals full damage to a secondary target");
        Check(Approx(HeroBattleManager.FlatDistance(ranged.transform.position, rangedPosition), 0f, 0.05f),
            "a ranged enemy with a target in range does not keep walking");
        yield return ResetArena();

        // ---------------------------------------------------------------
        // Death uses the hero-specific cooldown.
        // ---------------------------------------------------------------
        HeroUnit doomed = MakeHero(HeroKind.ShieldGuard, SafeWaypoint(6));
        float shieldCooldown = doomed.Definition.deathCooldown;
        doomed.TakeDamage(99999f);
        yield return null;
        float remaining = battle.GetCooldownRemaining(HeroKind.ShieldGuard);
        Check(remaining > shieldCooldown - 0.5f && remaining <= shieldCooldown + 0.1f,
            "a fallen hero enters its per-hero death cooldown (" + shieldCooldown + "s), got " + remaining.ToString("0.00"));
        yield return ResetArena();

        // ---------------------------------------------------------------
        // Warrior cleave: primary + (N-1) nearby targets at 50%.
        // ---------------------------------------------------------------
        Time.timeScale = 4f;
        HeroUnit warrior = MakeHero(HeroKind.Warrior, SafeWaypoint(16));
        Enemy w1 = MakeEnemy(EnemyKind.OgreChieftain, warrior.transform.position + new Vector3(0.2f, 0f, 0f));
        Enemy w2 = MakeEnemy(EnemyKind.OgreChieftain, warrior.transform.position + new Vector3(0.4f, 0f, 0f));
        Enemy w3 = MakeEnemy(EnemyKind.OgreChieftain, warrior.transform.position + new Vector3(-0.3f, 0f, 0f));
        FreezeCombatant(w1);
        FreezeCombatant(w2);
        FreezeCombatant(w3);
        yield return new WaitForSeconds(0.25f);
        List<float> warriorHp = SortedHps(new[] { w1, w2, w3 });
        Check(Approx(warriorHp[0], ogre.maxHp - warrior.Power * ogreMitigation, 0.1f) &&
              Approx(warriorHp[1], ogre.maxHp - warrior.Power * 0.5f * ogreMitigation, 0.1f) &&
              Approx(warriorHp[2], ogre.maxHp, 0.1f),
            "level-1 Warrior cleaves one extra target for 50%, hitting only two enemies; HP=" + Show(warriorHp));
        yield return ResetArena();

        Time.timeScale = 4f;
        warrior = MakeHero(HeroKind.Warrior, SafeWaypoint(16));
        warrior.ApplyUpgrade();
        Enemy w4 = MakeEnemy(EnemyKind.OgreChieftain, warrior.transform.position + new Vector3(0.2f, 0f, 0f));
        Enemy w5 = MakeEnemy(EnemyKind.OgreChieftain, warrior.transform.position + new Vector3(0.4f, 0f, 0f));
        Enemy w6 = MakeEnemy(EnemyKind.OgreChieftain, warrior.transform.position + new Vector3(-0.3f, 0f, 0f));
        Enemy w7 = MakeEnemy(EnemyKind.OgreChieftain, warrior.transform.position + new Vector3(-0.5f, 0f, 0f));
        FreezeCombatant(w4);
        FreezeCombatant(w5);
        FreezeCombatant(w6);
        FreezeCombatant(w7);
        yield return new WaitForSeconds(0.25f);
        List<float> warrior2Hp = SortedHps(new[] { w4, w5, w6, w7 });
        Check(Approx(warrior2Hp[0], ogre.maxHp - warrior.Power * ogreMitigation, 0.1f) &&
              Approx(warrior2Hp[1], ogre.maxHp - warrior.Power * 0.5f * ogreMitigation, 0.1f) &&
              Approx(warrior2Hp[2], ogre.maxHp - warrior.Power * 0.5f * ogreMitigation, 0.1f) &&
              Approx(warrior2Hp[3], ogre.maxHp, 0.1f),
            "level-2 Warrior cleaves two extra targets (three total) for 50%; HP=" + Show(warrior2Hp));
        yield return ResetArena();

        // ---------------------------------------------------------------
        // Cavalry: every third attack splashes nearby enemies for 50%.
        // ---------------------------------------------------------------
        Time.timeScale = 4f;
        HeroUnit cavalry = MakeHero(HeroKind.Cavalry, SafeWaypoint(20));
        Enemy c1 = MakeEnemy(EnemyKind.OgreChieftain, cavalry.transform.position + new Vector3(0.2f, 0f, 0f));
        Enemy c2 = MakeEnemy(EnemyKind.OgreChieftain, cavalry.transform.position + new Vector3(0.4f, 0f, 0f));
        Enemy c3 = MakeEnemy(EnemyKind.OgreChieftain, cavalry.transform.position + new Vector3(-0.3f, 0f, 0f));
        Enemy c4 = MakeEnemy(EnemyKind.OgreChieftain, cavalry.transform.position + new Vector3(-0.5f, 0f, 0f));
        FreezeCombatant(c1);
        FreezeCombatant(c2);
        FreezeCombatant(c3);
        FreezeCombatant(c4);
        yield return new WaitForSeconds(1.5f);
        List<float> cavAfterTwo = SortedHps(new[] { c1, c2, c3, c4 });
        Check(Approx(cavAfterTwo[0], ogre.maxHp - cavalry.Power * 2f * ogreMitigation, 0.1f) &&
              Approx(cavAfterTwo[1], ogre.maxHp, 0.1f) &&
              Approx(cavAfterTwo[2], ogre.maxHp, 0.1f) &&
              Approx(cavAfterTwo[3], ogre.maxHp, 0.1f),
            "Cavalry's first two attacks are single-target only; HP=" + Show(cavAfterTwo));
        yield return new WaitForSeconds(1.4f);
        List<float> cavAfterThree = SortedHps(new[] { c1, c2, c3, c4 });
        Check(Approx(cavAfterThree[0], ogre.maxHp - cavalry.Power * 3f * ogreMitigation, 0.1f) &&
              Approx(cavAfterThree[1], ogre.maxHp - cavalry.Power * 0.5f * ogreMitigation, 0.1f) &&
              Approx(cavAfterThree[2], ogre.maxHp - cavalry.Power * 0.5f * ogreMitigation, 0.1f) &&
              Approx(cavAfterThree[3], ogre.maxHp - cavalry.Power * 0.5f * ogreMitigation, 0.1f),
            "the third Cavalry attack splashes three nearby enemies for 50% each; HP=" + Show(cavAfterThree));
        yield return ResetArena();

        // ---------------------------------------------------------------
        // Archer picks the greatest route progress within its own range.
        // ---------------------------------------------------------------
        Time.timeScale = 4f;
        HeroUnit archer = MakeHero(HeroKind.Archer, SafeWaypoint(24));
        Enemy closeLow = MakeEnemy(EnemyKind.OgreChieftain, archer.transform.position + new Vector3(1.0f, 0f, 0f));
        Enemy farHigh = MakeEnemy(EnemyKind.OgreChieftain, archer.transform.position + new Vector3(2.2f, 0f, 0f));
        FreezeCombatant(closeLow);
        FreezeCombatant(farHigh);
        SetPrivate(closeLow, "routeProgress", 0.4f);
        SetPrivate(farHigh, "routeProgress", 0.9f);
        Enemy chosen = battle.FindAttackTarget(archer);
        Check(chosen == farHigh, "Archer prefers the enemy with the greatest route progress, not the nearest");
        yield return new WaitForSeconds(0.35f);
        Check(farHigh.CurrentHp < ogre.maxHp && Approx(closeLow.CurrentHp, ogre.maxHp, 0.1f),
            "the Archer's arrow damages only the selected front-most target");
        yield return ResetArena();

        // ---------------------------------------------------------------
        // Mage picks the densest cluster and splashes it for full damage.
        // ---------------------------------------------------------------
        Time.timeScale = 4f;
        Vector3 magePoint = SafeWaypoint(26);
        HeroUnit mage = MakeHero(HeroKind.Mage, magePoint);
        Enemy m1 = MakeEnemy(EnemyKind.OgreChieftain, magePoint + new Vector3(1.0f, 0f, 0.0f));
        Enemy m2 = MakeEnemy(EnemyKind.OgreChieftain, magePoint + new Vector3(1.7f, 0f, 0.0f));
        Enemy m3 = MakeEnemy(EnemyKind.OgreChieftain, magePoint + new Vector3(2.4f, 0f, 0.0f));
        Enemy alone = MakeEnemy(EnemyKind.OgreChieftain, magePoint + new Vector3(0.0f, 0f, 4.0f));
        FreezeCombatant(m1);
        FreezeCombatant(m2);
        FreezeCombatant(m3);
        FreezeCombatant(alone);
        Enemy clusterTarget = battle.FindAttackTarget(mage);
        Check(clusterTarget == m1 || clusterTarget == m2 || clusterTarget == m3,
            "Mage's target search picks the densest three-enemy cluster");
        yield return new WaitForSeconds(0.45f);
        Check(Approx(m1.CurrentHp, ogre.maxHp - mage.Power * ogreMitigation, 0.1f) &&
              Approx(m2.CurrentHp, ogre.maxHp - mage.Power * ogreMitigation, 0.1f) &&
              Approx(m3.CurrentHp, ogre.maxHp - mage.Power * ogreMitigation, 0.1f) &&
              Approx(alone.CurrentHp, ogre.maxHp, 0.1f),
            "Mage's spell deals full damage to all three clustered enemies and spares the distant one");
        yield return ResetArena();

        // ---------------------------------------------------------------
        // Priority target locks: only Archer and Mage. Clicking an enemy
        // locks it, overtakes the default target search and shows a thin ground
        // ring. Locks hold on the approach (B) and inside range (A), then clear
        // on the way out (C), or when the target dies, is gone, or retreats.
        // ---------------------------------------------------------------
        yield return ResetArena();
        Time.timeScale = 4f;
        HeroUnit lockArcher = MakeHero(HeroKind.Archer, SafeWaypoint(24));
        Enemy frontByDefault = MakeEnemy(EnemyKind.OgreChieftain,
            lockArcher.transform.position + new Vector3(2.0f, 0f, 0f));
        Enemy chosenByClick = MakeEnemy(EnemyKind.OgreChieftain,
            lockArcher.transform.position + new Vector3(0f, 0f, 1.4f));
        FreezeCombatant(frontByDefault);
        FreezeCombatant(chosenByClick);
        SetPrivate(frontByDefault, "routeProgress", 0.9f);
        SetPrivate(chosenByClick, "routeProgress", 0.2f);
        HeroUnit nonLocking = MakeHero(HeroKind.Warrior, SafeWaypoint(0));

        Check(HeroBattleManager.SupportsPriorityTarget(HeroKind.Archer) &&
              HeroBattleManager.SupportsPriorityTarget(HeroKind.Mage) &&
              !HeroBattleManager.SupportsPriorityTarget(HeroKind.Warrior) &&
              !HeroBattleManager.SupportsPriorityTarget(HeroKind.Cleric),
            "only Archer and Mage support a manual priority target");
        Check(!battle.SetPriorityTarget(nonLocking, chosenByClick) &&
              battle.GetPriorityTarget(nonLocking) == null,
            "a Warrior cannot assign a priority target");

        battle.SelectHero(lockArcher);
        Vector3 lockScreen = Camera.main.WorldToScreenPoint(chosenByClick.AimPoint);
        bool lockClick = lockScreen.z > 0f && battle.ProcessWorldClick(lockScreen);
        Check(lockClick && battle.GetPriorityTarget(lockArcher) == chosenByClick,
            "clicking an enemy while an Archer is selected locks that enemy");
        Check(battle.FindAttackTarget(lockArcher) == chosenByClick,
            "the Archer's locked target overrides the default front-most pick");

        yield return new WaitForSeconds(0.35f);
        Check(chosenByClick.CurrentHp < ogre.maxHp &&
              Approx(frontByDefault.CurrentHp, ogre.maxHp, 0.1f),
            "the Archer shoots its locked target, not the higher-progress enemy");
        LineRenderer archerLockRing = battle.GetPriorityTargetRing(HeroKind.Archer);
        Check(archerLockRing != null && archerLockRing.enabled &&
              HeroBattleManager.FlatDistance(archerLockRing.bounds.center, chosenByClick.transform.position) < 0.3f,
            "the Archer target lock shows a ground ring that follows the chosen enemy");
        ScreenCapture.CaptureScreenshot(Path.Combine(HeroCombatVerify.Dir, "target-lock-archer.png"));
        yield return new WaitForSeconds(0.25f);

        chosenByClick.transform.position = lockArcher.transform.position + new Vector3(11f, 0f, 0f);
        yield return new WaitForSeconds(0.4f);
        Check(battle.GetPriorityTarget(lockArcher) == null &&
              archerLockRing != null && !archerLockRing.enabled,
            "moving the locked target outside range releases the Archer lock and marker");
        Check(battle.FindAttackTarget(lockArcher) == frontByDefault,
            "the Archer immediately resumes automatic targeting after the lock is released");
        yield return new WaitForSeconds(0.35f);
        Check(frontByDefault.CurrentHp < ogre.maxHp - 0.1f,
            "the Archer attacks the automatic target after its out-of-range lock clears");

        Vector3 switchScreen = Camera.main.WorldToScreenPoint(frontByDefault.AimPoint);
        bool switchClick = switchScreen.z > 0f && battle.ProcessWorldClick(switchScreen);
        Check(switchClick && battle.GetPriorityTarget(lockArcher) == frontByDefault,
            "clicking another enemy replaces the Archer's priority target");
        yield return new WaitForSeconds(0.35f);
        Check(frontByDefault.CurrentHp < ogre.maxHp,
            "the replacement priority target becomes the enemy being attacked");

        chosenByClick.transform.position = lockArcher.transform.position + new Vector3(0f, 0f, 2.2f);
        yield return null;
        float autoTargetHpBefore = chosenByClick.CurrentHp;
        frontByDefault.TakeDamage(100000f);
        yield return null;
        yield return null;
        Check(battle.GetPriorityTarget(lockArcher) == null &&
              archerLockRing != null && !archerLockRing.enabled,
            "destroying the locked target clears the lock and hides the Archer marker");
        yield return new WaitForSeconds(0.35f);
        Check(battle.FindAttackTarget(lockArcher) == chosenByClick &&
              chosenByClick.CurrentHp < autoTargetHpBefore,
            "the Archer returns to automatic targeting after its locked target dies");

        battle.SetPriorityTarget(lockArcher, chosenByClick);
        battle.SelectHero(lockArcher);
        battle.TryRetreatSelected();
        yield return null;
        yield return null;
        Check(battle.GetPriorityTarget(lockArcher) == null &&
              archerLockRing != null && !archerLockRing.enabled,
            "retreating the Archer clears its lock and hides the marker");
        yield return ResetArena();

        // Mage uses the same manual lock, but its splash still follows the
        // locked enemy instead of jumping to the densest cluster.
        Time.timeScale = 4f;
        Vector3 lockMagePoint = SafeWaypoint(26);
        HeroUnit lockMage = MakeHero(HeroKind.Mage, lockMagePoint);
        Enemy lockM1 = MakeEnemy(EnemyKind.OgreChieftain, lockMagePoint + new Vector3(1.0f, 0f, 0.0f));
        Enemy lockM2 = MakeEnemy(EnemyKind.OgreChieftain, lockMagePoint + new Vector3(1.7f, 0f, 0.0f));
        Enemy lockM3 = MakeEnemy(EnemyKind.OgreChieftain, lockMagePoint + new Vector3(2.4f, 0f, 0.0f));
        Enemy lockAlone = MakeEnemy(EnemyKind.OgreChieftain, lockMagePoint + new Vector3(0.0f, 0f, 4.0f));
        FreezeCombatant(lockM1);
        FreezeCombatant(lockM2);
        FreezeCombatant(lockM3);
        FreezeCombatant(lockAlone);
        battle.SelectHero(lockMage);
        Vector3 mageLockScreen = Camera.main.WorldToScreenPoint(lockAlone.AimPoint);
        bool mageClick = mageLockScreen.z > 0f && battle.ProcessWorldClick(mageLockScreen);
        Check(mageClick && battle.GetPriorityTarget(lockMage) == lockAlone &&
              battle.FindAttackTarget(lockMage) == lockAlone,
            "clicking an enemy while a Mage is selected makes it the priority target over the densest cluster");
        yield return new WaitForSeconds(0.3f);
        Check(lockAlone.CurrentHp < ogre.maxHp &&
              Approx(lockM1.CurrentHp, ogre.maxHp, 0.1f) &&
              Approx(lockM2.CurrentHp, ogre.maxHp, 0.1f) &&
              Approx(lockM3.CurrentHp, ogre.maxHp, 0.1f),
            "the Mage spell centers on its locked target and leaves the denser cluster unhit");
        LineRenderer mageLockRing = battle.GetPriorityTargetRing(HeroKind.Mage);
        Check(mageLockRing != null && mageLockRing.enabled &&
              HeroBattleManager.FlatDistance(mageLockRing.bounds.center, lockAlone.transform.position) < 0.3f,
            "the Mage target lock shows its own ground ring on the chosen enemy");

        lockAlone.transform.position = lockMagePoint + new Vector3(9f, 0f, 0f);
        // The lock entered range before it was moved, so this is C: it should
        // clear immediately. Wait long enough for one automatic cluster shot.
        yield return new WaitForSeconds(2.5f);
        Check(battle.GetPriorityTarget(lockMage) == null &&
              mageLockRing != null && !mageLockRing.enabled,
            "moving the locked target outside range releases the Mage lock and marker");
        Check(lockM1.CurrentHp < ogre.maxHp - 0.1f ||
              lockM2.CurrentHp < ogre.maxHp - 0.1f ||
              lockM3.CurrentHp < ogre.maxHp - 0.1f,
            "the Mage goes back to firing at the densest cluster after its lock clears");
        Check(!archerLockRing.enabled,
            "the Mage's lock does not reuse or light up the Archer's marker");
        yield return ResetArena();

        // A real moving target on the authored route: B (outside, approaching)
        // keeps the lock and the Archer waits; A attacks; C exits and auto-clears.
        Time.timeScale = 4f;
        Vector3 routeLockPoint = SafeWaypoint(24);
        HeroUnit routeLockArcher = MakeHero(HeroKind.Archer, routeLockPoint);
        Transform[] routePoints = Waypoints.positions;
        float routeRange = routeLockArcher.CurrentRange;
        int enterIndex = -1;
        for (int i = 1; i < routePoints.Length; i++)
        {
            if (HeroBattleManager.FlatDistance(routePoints[i].position, routeLockPoint) <= routeRange - 0.5f)
            {
                enterIndex = i;
                break;
            }
        }

        int startIndex = enterIndex > 0 ? enterIndex - 1 : -1;
        while (startIndex > 0 &&
               HeroBattleManager.FlatDistance(routePoints[startIndex].position, routeLockPoint) <= routeRange + 0.5f)
            startIndex--;

        Check(startIndex >= 0 &&
              HeroBattleManager.FlatDistance(routePoints[startIndex].position, routeLockPoint) > routeRange + 0.1f,
            "the route test finds a B-segment start outside the Archer's range");
        Enemy approaching = MakeEnemy(EnemyKind.OgreChieftain, routePoints[Mathf.Max(0, startIndex)].position);
        yield return null;
        SetPrivate(approaching, "index", startIndex + 1);
        approaching.transform.position = routePoints[Mathf.Max(0, startIndex)].position;
        FreezeCombatant(approaching);
        approaching.SetSpeed(3f);

        bool bLockAccepted = battle.SetPriorityTarget(routeLockArcher, approaching);
        bool bWaiting = battle.GetPriorityTarget(routeLockArcher) == approaching &&
                        battle.FindAttackTarget(routeLockArcher) == null;
        Check(bLockAccepted && bWaiting,
            "an advancing target in B can be locked and the Archer waits for it without picking another enemy");
        yield return null;
        LineRenderer routeLockRing = battle.GetPriorityTargetRing(HeroKind.Archer);
        Check(routeLockRing != null && routeLockRing.enabled &&
              HeroBattleManager.FlatDistance(routeLockRing.bounds.center, approaching.transform.position) < 0.3f,
            "the Approach (B) lock keeps its ground marker on the moving enemy");

        float routeDeadline = Time.time + 10f;
        bool enteredA = false;
        while (Time.time < routeDeadline)
        {
            if (battle.GetPriorityTarget(routeLockArcher) != approaching) break;
            if (HeroBattleManager.FlatDistance(routeLockArcher.transform.position, approaching.transform.position) <= routeRange - 0.05f)
            {
                enteredA = true;
                break;
            }
            yield return null;
        }

        Check(enteredA && battle.GetPriorityTarget(routeLockArcher) == approaching &&
              battle.FindAttackTarget(routeLockArcher) == approaching,
            "the B lock is kept when the target reaches A and becomes the Archer's attack target");

        float routeHpBefore = approaching.CurrentHp;
        routeDeadline = Time.time + 3f;
        while (Time.time < routeDeadline && approaching.CurrentHp >= routeHpBefore - 0.1f)
            yield return null;
        Check(approaching.CurrentHp < routeHpBefore - 0.1f,
            "the Archer fires at its locked target while it crosses A (inside range)");

        routeDeadline = Time.time + 12f;
        bool exitedToC = false;
        while (Time.time < routeDeadline)
        {
            if (HeroBattleManager.FlatDistance(routeLockArcher.transform.position, approaching.transform.position) > routeRange + 0.15f)
            {
                exitedToC = true;
                break;
            }
            yield return null;
        }
        yield return null;
        Check(exitedToC && battle.GetPriorityTarget(routeLockArcher) == null &&
              routeLockRing != null && !routeLockRing.enabled,
            "when the target leaves A into C the automatic lock releases and its marker hides");
        yield return ResetArena();

        // ---------------------------------------------------------------
        // Facing: fresh deployments look toward the enemy spawn, track the
        // selected target while fighting, and settle back toward the spawn
        // once there is nothing to attack or heal.
        // ---------------------------------------------------------------
        yield return ResetArena();
        Time.timeScale = 1f;
        Vector3 spawnDirection = battle.SpawnPoint - safe;
        spawnDirection.y = 0f;
        spawnDirection.Normalize();
        Vector3 sideDirection = Vector3.Cross(Vector3.up, spawnDirection).normalized;
        HeroKind[] turningKinds =
        {
            HeroKind.ShieldGuard, HeroKind.Warrior, HeroKind.Cavalry,
            HeroKind.Archer, HeroKind.Mage
        };
        foreach (HeroKind kind in turningKinds)
        {
            HeroUnit unit = MakeHero(kind, safe);
            Check(unit != null && Vector3.Dot(unit.transform.forward, spawnDirection) > 0.985f,
                kind + " is placed facing the enemy spawn point");

            Enemy facingDummy = MakeEnemy(EnemyKind.OgreChieftain, safe + sideDirection * 3f);
            FreezeCombatant(facingDummy);
            yield return new WaitForSeconds(0.55f);
            Check(unit != null && Vector3.Dot(unit.transform.forward, sideDirection) > 0.985f,
                kind + " turns its model toward the enemy it is targeting");

            if (facingDummy != null)
                facingDummy.transform.position = safe - sideDirection * 3f;
            yield return new WaitForSeconds(0.55f);
            Check(unit != null && Vector3.Dot(unit.transform.forward, -sideDirection) > 0.985f,
                kind + " keeps turning toward a target that moves to another side");

            if (facingDummy != null)
                Destroy(facingDummy.gameObject);
            yield return null;
            yield return new WaitForSeconds(0.55f);
            Check(unit != null && Vector3.Dot(unit.transform.forward, spawnDirection) > 0.985f,
                kind + " turns back toward the enemy spawn after the target is lost");
            yield return ResetArena();
        }

        HeroUnit healer = MakeHero(HeroKind.Cleric, safe);
        Check(healer != null && Vector3.Dot(healer.transform.forward, spawnDirection) > 0.985f,
            "Cleric is placed facing the enemy spawn point");
        HeroUnit wounded = MakeHero(HeroKind.ShieldGuard, safe + sideDirection * 3f);
        wounded.TakeDamage(250f);
        yield return new WaitForSeconds(0.55f);
        Check(healer != null && Vector3.Dot(healer.transform.forward, sideDirection) > 0.985f,
            "Cleric turns to face the wounded ally it is healing");
        Destroy(wounded.gameObject);
        yield return null;
        yield return new WaitForSeconds(0.55f);
        Check(healer != null && Vector3.Dot(healer.transform.forward, spawnDirection) > 0.985f,
            "Cleric turns back toward the enemy spawn after no ally needs healing");
        yield return ResetArena();

        yield return VerifyEnemyRoles();

        Time.timeScale = 1f;
    }

    private IEnumerator VerifyEnemyRoles()
    {
        Time.timeScale = 1f;
        Vector3 safePoint = battle.SpawnPoint + new Vector3(30f, 0f, 30f);

        // ---------------------------------------------------------------
        // Damage types: physical is the default; squires resist physical
        // but take extra magic damage. The Orc resists physical and is
        // vulnerable to magic, proving the two profiles are independent.
        // ---------------------------------------------------------------
        yield return ResetArena();
        Enemy squireDummy = MakeEnemy(EnemyKind.FallenKnightSquire, safePoint);
        SetPrivate(squireDummy, "attackDamage", 0f);
        float hpBefore = squireDummy.CurrentHp;
        squireDummy.TakeDamage(100f);
        Check(Approx(hpBefore - squireDummy.CurrentHp, 55f, 0.05f),
            "default physical damage is reduced by 45% on FallenKnightSquire (100 -> 55)");
        hpBefore = squireDummy.CurrentHp;
        squireDummy.TakeDamage(100f, DamageType.Magical);
        Check(Approx(hpBefore - squireDummy.CurrentHp, 120f, 0.05f),
            "magic bypasses physical resistance and gets a 20% amplification (100 -> 120)");
        yield return ResetArena();

        Enemy orcDummy = MakeEnemy(EnemyKind.OrcAxe, safePoint);
        SetPrivate(orcDummy, "attackDamage", 0f);
        hpBefore = orcDummy.CurrentHp;
        orcDummy.TakeDamage(20f, DamageType.Physical);
        Check(Approx(hpBefore - orcDummy.CurrentHp, 18f, 0.05f),
            "OrcAxe's physical resistance reduces 20 physical damage to 18");
        hpBefore = orcDummy.CurrentHp;
        orcDummy.TakeDamage(20f, DamageType.Magical);
        Check(Approx(hpBefore - orcDummy.CurrentHp, 22f, 0.05f),
            "OrcAxe's magic vulnerability raises 20 magic damage to 22");
        yield return ResetArena();

        // ---------------------------------------------------------------
        // Shaman support: heals a wounded nearby ally, does not heal
        // itself, and never attacks a hero even when one stands in the
        // range that would have been its old spell range.
        // ---------------------------------------------------------------
        Vector3 camp = SafeWaypoint(6);
        Enemy shamanLive = MakeEnemy(EnemyKind.OrcShaman, camp);
        Enemy woundedAlly = MakeEnemy(EnemyKind.GoblinInfantry, camp + new Vector3(1.0f, 0f, 0f));
        // Put the hero on the opposite side of the shaman from the wounded ally,
        // outside the ShieldGuard's 3.0 attack range (and distance 4.5 from the
        // goblin), so the support pulse is observed without interference.
        HeroUnit bystander = MakeHero(HeroKind.ShieldGuard, camp + new Vector3(-3.5f, 0f, 0f));
        SetPrivate(woundedAlly, "attackDamage", 0f);
        float bystanderStart = bystander.CurrentHp;
        shamanLive.TakeDamage(20f, DamageType.Physical);
        float shamanWoundedHp = shamanLive.CurrentHp;
        woundedAlly.TakeDamage(30f, DamageType.Physical);
        float allyWoundedHp = woundedAlly.CurrentHp;
        float allyMaxHp = woundedAlly.MaxHp;
        Check(allyWoundedHp < allyMaxHp - 20f, "the goblin ally is genuinely wounded before the support pulse");
        yield return new WaitForSeconds(2.8f);
        Check(woundedAlly.CurrentHp > allyWoundedHp + 1f &&
              Approx(woundedAlly.CurrentHp, Mathf.Min(allyMaxHp, allyWoundedHp + 50f), 0.1f),
            "OrcShaman heals a nearby wounded ally for 50 HP");
        Check(Approx(shamanLive.CurrentHp, shamanWoundedHp, 0.05f),
            "OrcShaman does not heal itself");
        Check(Approx(bystander.CurrentHp, bystanderStart, 0.05f),
            "OrcShaman does not attack the hero in its former spell range");
        yield return ResetArena();

        // ---------------------------------------------------------------
        // Ogre boss: calm above 50%, one 1.5s/4.5-range stun plus four
        // summoned infantry when crossing the threshold, freeze for the
        // duration, and no retrigger or lethal-spike trigger.
        // ---------------------------------------------------------------
        Vector3 bossPoint = SafeWaypoint(16);
        Enemy boss = MakeEnemy(EnemyKind.OgreChieftain, bossPoint, true);
        HeroUnit nearShield = MakeHero(HeroKind.ShieldGuard, bossPoint + new Vector3(1.2f, 0f, 0f));
        HeroUnit nearWarrior = MakeHero(HeroKind.Warrior, bossPoint + new Vector3(-1.2f, 0f, 0f));
        HeroUnit farCleric = MakeHero(HeroKind.Cleric, bossPoint + new Vector3(5.2f, 0f, 0f));
        HashSet<Enemy> beforeBoss = new HashSet<Enemy>(Enemy.All);
        float physicalMultiplier = boss.GetIncomingDamageMultiplier(DamageType.Physical);
        float rawTo55 = (boss.CurrentHp - boss.MaxHp * 0.55f) / physicalMultiplier;
        boss.TakeDamage(rawTo55, DamageType.Physical);
        Check(!boss.BossPhaseTriggered && boss.CurrentHp > boss.MaxHp * 0.5f,
            "the Ogre boss does not trigger above 50% health");
        float rawTo49 = (boss.CurrentHp - boss.MaxHp * 0.49f) / physicalMultiplier;
        boss.TakeDamage(rawTo49, DamageType.Physical);
        Check(boss.BossPhaseTriggered && boss.CurrentHp < boss.MaxHp * 0.5f,
            "the Ogre boss triggers its one-time phase when health crosses 50%");
        Check(nearShield.IsStunned && nearWarrior.IsStunned && !farCleric.IsStunned,
            "the Ogre boss stuns living heroes within 4.5 and leaves the hero at 5.2 unstunned");

        int spawned = 0;
        bool allGoblinInfantry = true;
        bool allNearBoss = true;
        foreach (Enemy e in Enemy.All)
        {
            if (e == null || beforeBoss.Contains(e)) continue;
            spawned++;
            if (e.DisplayName != "哥布林步兵") allGoblinInfantry = false;
            if (HeroBattleManager.FlatDistance(e.transform.position, bossPoint) > 2.1f) allNearBoss = false;
        }
        Check(spawned == 4 && allGoblinInfantry && allNearBoss,
            "the Ogre boss summons exactly four Goblin Infantry beside itself, got " + spawned);

        ScreenCapture.CaptureScreenshot(Path.Combine(HeroCombatVerify.Dir, "boss-stun-summon.png"));
        float bossHpAfterTrigger = boss.CurrentHp;
        yield return new WaitForSeconds(0.25f);
        Check(nearShield.IsStunned && nearWarrior.IsStunned &&
              Approx(boss.CurrentHp, bossHpAfterTrigger, 0.05f),
            "stunned heroes stop attacking the boss during the stun");
        yield return new WaitForSeconds(1.15f);
        Check(nearShield.IsStunned && nearWarrior.IsStunned,
            "the Ogre boss stun still holds just before 1.5 seconds");
        yield return new WaitForSeconds(0.25f);
        Check(!nearShield.IsStunned && !nearWarrior.IsStunned,
            "the Ogre boss stun ends after 1.5 seconds");

        int countAfterTrigger = Enemy.All.Count;
        boss.TakeDamage(100f, DamageType.Physical);
        Check(boss.BossPhaseTriggered && Enemy.All.Count == countAfterTrigger,
            "the Ogre boss phase does not trigger a second time");
        yield return ResetArena();

        Enemy lethalBoss = MakeEnemy(EnemyKind.OgreChieftain, safePoint, true);
        int beforeLethal = Enemy.All.Count;
        lethalBoss.TakeDamage(99999f, DamageType.Magical);
        Check(!lethalBoss.BossPhaseTriggered && Enemy.All.Count == beforeLethal - 1,
            "lethal damage skips the 50% phase and summons nothing");
        yield return ResetArena();
    }

    // -----------------------------------------------------------------
    // Test helpers
    // -----------------------------------------------------------------

    private HeroUnit MakeHero(HeroKind kind, Vector3 position, MapCube host = null)
    {
        HeroDefinition def = battle.Content.GetHero(kind);
        GameObject go = Instantiate(def.prefab, position, Quaternion.identity);
        HeroUnit unit = go.GetComponent<HeroUnit>();
        if (unit == null) unit = go.AddComponent<HeroUnit>();
        unit.Setup(def, battle, host, 0);
        go.transform.position = position;
        return unit;
    }

    private Enemy MakeEnemy(EnemyKind kind, Vector3 position, bool enableBoss = false)
    {
        EnemyDefinition def = battle.Content.GetEnemy(kind);
        GameObject go = Instantiate(def.prefab, position, Quaternion.identity);
        Enemy enemy = go.GetComponent<Enemy>();
        if (enemy == null) enemy = go.AddComponent<Enemy>();
        enemy.Configure(def, battle.Difficulty);
        enemy.SetSpeed(0f);
        // Most legacy skill tests use the Ogre as a high-HP dummy. Disable its
        // boss trigger there; the dedicated boss section opts in explicitly.
        if (kind == EnemyKind.OgreChieftain && !enableBoss)
            SetPrivate(enemy, "boss", false);
        return enemy;
    }

    private static void FreezeCombatant(Enemy enemy)
    {
        enemy.SetSpeed(0f);
        SetPrivate(enemy, "attackDamage", 0f);
    }

    private IEnumerator ResetArena()
    {
        Time.timeScale = 1f;
        HeroProjectile[] projectiles = FindObjectsByType<HeroProjectile>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        for (int i = 0; i < projectiles.Length; i++)
            if (projectiles[i] != null) Destroy(projectiles[i].gameObject);
        Enemy[] enemies = FindObjectsByType<Enemy>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        for (int i = 0; i < enemies.Length; i++)
            if (enemies[i] != null) Destroy(enemies[i].gameObject);
        HeroUnit[] heroes = FindObjectsByType<HeroUnit>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        for (int i = 0; i < heroes.Length; i++)
            if (heroes[i] != null) Destroy(heroes[i].gameObject);
        yield return null;
        yield return null;

        FieldInfo cooldowns = typeof(HeroBattleManager).GetField("heroReadyAt", BindingFlags.Instance | BindingFlags.NonPublic);
        float[] ready = cooldowns != null ? cooldowns.GetValue(battle) as float[] : null;
        if (ready != null)
            for (int i = 0; i < ready.Length; i++) ready[i] = 0f;
        SetPrivate(battle, "phaseTimer", 5000f);
    }

    private Vector3 SafeWaypoint(int index)
    {
        Transform[] points = Waypoints.positions;
        if (points == null || points.Length == 0) return Vector3.zero;
        index = Mathf.Clamp(index, 0, points.Length - 1);
        return points[index].position;
    }

    private MapCube NearestCube(MapCubeSlot slot, Vector3 point)
    {
        MapCube best = null;
        float distance = float.PositiveInfinity;
        MapCube[] cubes = FindObjectsByType<MapCube>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        for (int i = 0; i < cubes.Length; i++)
        {
            if (cubes[i].slot != slot) continue;
            float d = HeroBattleManager.FlatDistance(cubes[i].transform.position, point);
            if (d < distance)
            {
                distance = d;
                best = cubes[i];
            }
        }
        return best;
    }

    private static List<float> SortedHps(Enemy[] enemies)
    {
        List<float> values = new List<float>();
        for (int i = 0; i < enemies.Length; i++)
            if (enemies[i] != null) values.Add(enemies[i].CurrentHp);
        values.Sort();
        return values;
    }

    private static bool Approx(float a, float b, float tolerance)
    {
        return Mathf.Abs(a - b) <= tolerance;
    }

    private static string Show(List<float> values)
    {
        StringBuilder sb = new StringBuilder();
        for (int i = 0; i < values.Count; i++)
        {
            if (i > 0) sb.Append(", ");
            sb.Append(values[i].ToString("0.0"));
        }
        return "[" + sb + "]";
    }

    private static void SetPrivate(object target, string fieldName, object value)
    {
        if (target == null) return;
        FieldInfo field = target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
        if (field != null) field.SetValue(target, value);
        else Debug.LogError("[HeroCombatVerify] Missing private field " + fieldName + " on " + target.GetType().Name);
    }

    private static void SetProperty(object target, string propertyName, object value)
    {
        if (target == null) return;
        PropertyInfo property = target.GetType().GetProperty(propertyName, BindingFlags.Instance | BindingFlags.Public);
        MethodInfo setter = property != null ? property.GetSetMethod(true) : null;
        if (setter != null) setter.Invoke(target, new[] { value });
        else Debug.LogError("[HeroCombatVerify] Missing property setter " + propertyName + " on " + target.GetType().Name);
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
            File.WriteAllText(HeroCombatVerify.StatusPath, report.ToString(), Encoding.UTF8);
            Debug.Log("[HeroCombatVerify] DONE pass=" + passes + " fail=" + failures);
        }
        catch (Exception e)
        {
            Debug.LogError("[HeroCombatVerify] Could not write status: " + e);
            code = 1;
        }
        SessionState.SetBool(HeroCombatVerify.Key, false);
        if (Application.isBatchMode) EditorApplication.Exit(code);
    }
}
