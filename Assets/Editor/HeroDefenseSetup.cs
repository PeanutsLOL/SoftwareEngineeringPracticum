using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Creates the editable gameplay dataset and runs its acceptance checks in batch
/// mode. Later steps extend this same setup with scene wiring.
/// </summary>
public static class HeroDefenseSetup
{
    public const string ContentPath = "Assets/Resources/HeroDefenseContent.asset";
    public static string WorkDir
    {
        get { return Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "..", "_work")); }
    }
    public static string ValidationPath { get { return Path.Combine(WorkDir, "hero_content_validation.txt"); } }

    private const string HeroPrefabRoot = "Assets/Art/Characters/KayKit_Adventurers/Prefabs/";

    [MenuItem("Tools/Hero Defense/Rebuild Content and Validate")]
    public static void CreateAndValidateContent()
    {
        CreateContent();
        ValidateContent();
    }

    public static DefenseContent CreateContent()
    {
        Directory.CreateDirectory("Assets/Resources");

        DefenseContent content = AssetDatabase.LoadAssetAtPath<DefenseContent>(ContentPath);
        if (content == null)
        {
            content = ScriptableObject.CreateInstance<DefenseContent>();
            AssetDatabase.CreateAsset(content, ContentPath);
        }

        content.startingMoney = 280;
        content.firstWaveDelay = 25f;
        content.prepDuration = 15f;
        content.prepHealPerSecond = 0.02f;
        content.salaryInterval = 20f;
        content.salaryAmount = 20;
        content.meleeBlockRange = 1.5f;
        content.retreatRefundPercent = 60;
        content.retreatCooldown = 8f;
        content.cavalrySplashRadius = 2.2f;
        content.cavalrySplashFactor = 0.5f;
        content.cleaveSecondaryFactor = 0.5f;
        content.maxDeployedHeroes = 4;
        content.earlyStartSecondsPerCoin = 2;
        content.earlyStartMaxBonus = 12;
        content.tacticalOilCost = 60;
        content.tacticalOilRadius = 2.6f;
        content.tacticalOilDamage = 55f;
        content.tacticalOilBurnDuration = 3.5f;
        content.tacticalOilBurnPerSecond = 18f;
        content.tacticalOilUsesPerWave = 1;
        content.tacticalRockCost = 80;
        content.tacticalRockRadius = 3.0f;
        content.tacticalRockDamage = 130f;
        content.tacticalRockStunDuration = 1.8f;
        content.tacticalRockUsesPerRun = 1;
        content.armyOrderIntervalWaves = 3;
        content.armyOrderChoices = 3;

        content.SetData(BuildHeroes(), BuildEnemies(), BuildDifficulties(), BuildWaves(), BuildArmyOrders());
        EditorUtility.SetDirty(content);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        return content;
    }

    public static void ValidateContent()
    {
        DefenseContent content = AssetDatabase.LoadAssetAtPath<DefenseContent>(ContentPath);
        string report;
        bool ok = DefenseContentValidator.Validate(content, out report);
        Directory.CreateDirectory(WorkDir);
        File.WriteAllText(ValidationPath, report);
        Debug.Log(report);
        if (!ok) throw new InvalidOperationException("Hero defense content validation failed. See " + ValidationPath);
        Debug.Log("[HeroDefenseSetup] CONTENT_READY " + ContentPath);
    }

    [MenuItem("Tools/Hero Defense/Test Campaign Progress")]
    public static void VerifyProgress()
    {
        CampaignProgress.Snapshot original = CampaignProgress.Capture();
        List<string> issues = new List<string>();
        try
        {
            CampaignProgress.ClearSaved();
            Check(issues, CampaignProgress.IsUnlocked(DifficultyTier.Easy), "Easy must start unlocked.");
            Check(issues, !CampaignProgress.IsUnlocked(DifficultyTier.Normal), "Normal must start locked.");
            Check(issues, !CampaignProgress.IsUnlocked(DifficultyTier.Hard), "Hard must start locked.");
            Check(issues, !CampaignProgress.RecordVictory(DifficultyTier.Normal),
                "A locked tier must not accept a victory record.");
            CampaignProgress.SelectedDifficulty = DifficultyTier.Normal;
            Check(issues, CampaignProgress.SelectedDifficulty == DifficultyTier.Easy,
                "Selecting a locked tier must not change the selected difficulty.");

            CampaignProgress.RecordVictory(DifficultyTier.Easy);
            Check(issues, CampaignProgress.ClearedLevels == 1, "Easy clear must advance cleared count to 1.");
            Check(issues, CampaignProgress.IsUnlocked(DifficultyTier.Normal), "Easy clear must unlock Normal.");
            Check(issues, !CampaignProgress.IsUnlocked(DifficultyTier.Hard), "Easy clear must not unlock Hard.");
            CampaignProgress.SelectedDifficulty = DifficultyTier.Normal;
            Check(issues, CampaignProgress.SelectedDifficulty == DifficultyTier.Normal,
                "Unlocked Normal must be selectable.");

            CampaignProgress.RecordVictory(DifficultyTier.Normal);
            Check(issues, CampaignProgress.ClearedLevels == 2, "Normal clear must advance cleared count to 2.");
            Check(issues, CampaignProgress.IsUnlocked(DifficultyTier.Hard), "Normal clear must unlock Hard.");
            CampaignProgress.SelectedDifficulty = DifficultyTier.Hard;
            Check(issues, CampaignProgress.SelectedDifficulty == DifficultyTier.Hard,
                "Unlocked Hard must be selectable.");

            CampaignProgress.RecordVictory(DifficultyTier.Hard);
            Check(issues, CampaignProgress.ClearedLevels == 3, "Hard clear must advance cleared count to 3.");
            Check(issues, CampaignProgress.SelectedDifficulty == DifficultyTier.Hard,
                "A completed tier must remain selected for Retry.");
            Check(issues, CampaignProgress.IsUnlocked(DifficultyTier.Endless), "Hard clear must unlock Endless.");
            CampaignProgress.SelectedDifficulty = DifficultyTier.Endless;
            Check(issues, CampaignProgress.SelectedDifficulty == DifficultyTier.Endless,
                "Unlocked Endless must be selectable.");
            CampaignProgress.RecordEndlessWave(17);
            Check(issues, CampaignProgress.BestEndlessWave == 17, "Endless best wave must be saved.");
            CampaignProgress.RecordEndlessWave(12);
            Check(issues, CampaignProgress.BestEndlessWave == 17, "Endless best record must keep the maximum.");
        }
        finally
        {
            CampaignProgress.Restore(original);
        }

        StringBuilder report = new StringBuilder();
        report.AppendLine("CAMPAIGN PROGRESS VALIDATION");
        report.AppendLine("============================");
        report.AppendLine("Gates tested: Easy always -> Easy clear unlocks Normal -> Normal clear unlocks Hard");
        report.AppendLine("Locked tiers reject selection and victory records.");
        report.AppendLine("Selected difficulty is saved for Retry; original preferences restored after the test.");
        if (issues.Count == 0) report.AppendLine("RESULT: PASSED");
        else
        {
            for (int i = 0; i < issues.Count; i++) report.AppendLine("ISSUE: " + issues[i]);
            report.AppendLine("RESULT: FAILED");
        }
        File.WriteAllText(Path.Combine(WorkDir, "hero_progress_validation.txt"), report.ToString());
        Debug.Log(report.ToString());
        if (issues.Count > 0) throw new InvalidOperationException("Campaign progress validation failed.");
    }

    private static void Check(List<string> issues, bool condition, string message)
    {
        if (!condition) issues.Add(message);
    }

    private static HeroDefinition[] BuildHeroes()
    {
        return new[]
        {
            Hero(HeroKind.ShieldGuard, "盾卫", "盾", "近战 · 减伤", "承伤减伤 20% → 30%。", Hex(0x6FAED6),
                HeroRole.Melee, "KayKit_Knight", 120, 140, 560, 840, 26, 40, 1.1f, 1.1f, 3.0f, 3.2f,
                25f, 20, 30, 0, 0,
                "承受伤害减少 20% → 30%。站在石路格时阻挡敌人。"),
            Hero(HeroKind.Warrior, "战士", "战", "近战 · 顺劈", "顺劈 2 → 3 目标，副目标 50%。", Hex(0xF1A65A),
                HeroRole.Melee, "KayKit_Barbarian", 100, 120, 360, 520, 56, 84, 1.0f, 1.0f, 3.2f, 3.5f,
                20f, 0, 0, 2, 3,
                "每次攻击顺劈 2 → 3 个目标；除主目标外的副目标受到 50% 伤害。"),
            Hero(HeroKind.Cavalry, "骑兵", "骑", "近战 · 溅射", "每第 3 击，2.2 圈内 50% 溅射。", Hex(0xF0CF77),
                HeroRole.Melee, "KayKit_Rogue", 160, 180, 420, 600, 68, 100, 1.3f, 1.3f, 4.0f, 4.4f,
                22f, 0, 0, 0, 0,
                "每第 3 次攻击，对主目标周围 2.2 圈内的其他敌人造成本次伤害 50% 的溅射。"),
            Hero(HeroKind.Archer, "射手", "射", "远程 · 单点", "攻速快，攻击圈最大。", Hex(0xB5D38A),
                HeroRole.Ranged, "KayKit_Ranger", 90, 110, 140, 210, 28, 42, 0.6f, 0.55f, 7.5f, 8.0f,
                16f, 0, 0, 0, 0,
                "远程单体攻击，攻速快；只攻击自己的攻击圈内、路线进度最靠前的敌人。"),
            Hero(HeroKind.Cleric, "奶妈", "奶", "远程 · 治疗", "只治疗血量最低的友方。", Hex(0x8DDFC4),
                HeroRole.Healer, "KayKit_Rogue_Hooded", 110, 130, 170, 250, 55, 85, 2.0f, 2.0f, 6.5f, 7.0f,
                18f, 0, 0, 0, 0,
                "每 2 秒治疗攻击圈内生命百分比最低的友方，不攻击敌人。"),
            Hero(HeroKind.Mage, "法师", "法", "远程 · 范围", "选最密处，2.0 → 2.4 圈全额溅射。", Hex(0xB595E6),
                HeroRole.Ranged, "KayKit_Mage", 140, 160, 150, 220, 52, 80, 1.9f, 1.8f, 6.0f, 6.5f,
                20f, 0, 0, 0, 0,
                "在攻击圈内选敌人最密集处，对目标周围 2.0 → 2.4 圈内每一个敌人造成全额溅射。")
        };
    }

    private static HeroDefinition Hero(HeroKind kind, string name, string glyph, string tagline,
        string shortSpecial, Color accent, HeroRole role, string prefabName, int cost, int upgradeCost,
        int hp1, int hp2, float power1, float power2, float interval1, float interval2,
        float range1, float range2, float deathCooldown, int dr1, int dr2, int cleave1, int cleave2,
        string specialText)
    {
        HeroDefinition hero = new HeroDefinition
        {
            kind = kind,
            displayName = name,
            glyph = glyph,
            tagline = tagline,
            specialText = specialText,
            accent = accent,
            role = role,
            prefab = AssetDatabase.LoadAssetAtPath<GameObject>(HeroPrefabRoot + prefabName + ".prefab"),
            cost = cost,
            upgradeCost = upgradeCost,
            maxHp = new[] { hp1, hp2 },
            power = new[] { power1, power2 },
            interval = new[] { interval1, interval2 },
            range = new[] { range1, range2 },
            damageReductionPercent = new[] { dr1, dr2 },
            cleaveTargets = new[] { cleave1, cleave2 },
            aoeRadius = new[] { 0f, 0f },
            deathCooldown = deathCooldown,
            visualScale = 0.82f
        };

        if (kind == HeroKind.Cavalry) hero.aoeRadius = new[] { 2.2f, 2.2f };
        if (kind == HeroKind.Mage) hero.aoeRadius = new[] { 2.0f, 2.4f };
        // Kept here so the short card copy and long codex copy can never drift apart.
        hero.tagline = tagline;
        return hero;
    }

    private static EnemyDefinition[] BuildEnemies()
    {
        return new[]
        {
            Enemy(EnemyKind.GoblinInfantry, "哥布林步兵", "步", "近战 · 群体", "Enemy3", 46f, 3.8f, 11f, 1.0f,
                1.2f, 0, 3, false, 0f, 0.72f, Hex(0xC7E7AE), 0, 10, 0, 0),
            Enemy(EnemyKind.OrcAxe, "兽人斧手", "斧", "近战 · 高攻慢刀", "Enemy2", 175f, 1.7f, 36f, 1.8f,
                1.4f, 10, 8, false, 0f, 0.94f, Hex(0xF2C6A2), 10, 0, 0, 10),
            Enemy(EnemyKind.FallenKnightSquire, "堕落骑士侍从", "骑", "近战肉盾 · 45% 减伤", "Enemy4", 380f, 1.4f,
                26f, 1.6f, 1.5f, 45, 15, false, 0f, 0.94f, Hex(0xAABEDC), 45, 0, 0, 20),
            Enemy(EnemyKind.GoblinArcher, "哥布林弓手", "弓", "远程 · 血少，5.0 射程", "Enemy3", 70f, 2.2f,
                22f, 1.5f, 5.0f, 0, 6, true, 0f, 0.68f, Hex(0x9ED58D), 0, 15, 0, 0),
            OrcShaman(),
            OgreChieftain()
        };
    }

    private static EnemyDefinition Enemy(EnemyKind kind, string name, string glyph, string tagline,
        string prefabName, float hp, float speed, float damage, float interval, float range, int reduction,
        int bounty, bool ranged, float splash, float visualScale, Color tint,
        int physicalReduction, int physicalVulnerability, int magicReduction, int magicVulnerability)
    {
        EnemyDefinition enemy = new EnemyDefinition
        {
            kind = kind,
            displayName = name,
            glyph = glyph,
            tagline = tagline,
            tint = tint,
            prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefab/" + prefabName + ".prefab"),
            visualScale = visualScale,
            maxHp = hp,
            moveSpeed = speed,
            attackDamage = damage,
            attackInterval = interval,
            attackRange = range,
            damageReductionPercent = reduction,
            physicalReductionPercent = physicalReduction,
            physicalVulnerabilityPercent = physicalVulnerability,
            magicReductionPercent = magicReduction,
            magicVulnerabilityPercent = magicVulnerability,
            bounty = bounty,
            ranged = ranged,
            splashRadius = splash
        };
        return enemy;
    }

    private static EnemyDefinition OrcShaman()
    {
        EnemyDefinition enemy = Enemy(EnemyKind.OrcShaman, "兽人萨满", "萨", "远程 · 纯辅助", "Enemy2", 140f, 1.5f,
            0f, 2.6f, 4.0f, 10, 12, false, 0f, 0.88f, Hex(0xBCA4EF), 10, 0, 30, 0);
        enemy.isSupport = true;
        enemy.healAmount = 50f;
        enemy.healRadius = 4.0f;
        return enemy;
    }

    private static EnemyDefinition OgreChieftain()
    {
        EnemyDefinition enemy = Enemy(EnemyKind.OgreChieftain, "食人魔酋长", "酋", "近战 · Boss", "Enemy4", 1300f, 1.0f,
            70f, 1.8f, 1.8f, 20, 60, false, 0f, 1.45f, Hex(0xF19A8B), 20, 0, 20, 0);
        enemy.isBoss = true;
        enemy.bossTriggerHealthPercent = 0.5f;
        enemy.bossStunRadius = 4.5f;
        enemy.bossStunDuration = 1.5f;
        enemy.bossSummonCount = 4;
        enemy.bossSummonKind = EnemyKind.GoblinInfantry;
        return enemy;
    }

    private static DifficultyDefinition[] BuildDifficulties()
    {
        return new[]
        {
            Difficulty(DifficultyTier.Easy, "简单", "先熟悉英雄与站位", "敌人更弱，可漏 5 只。始终开放。", 0.8f, 0.8f, 5),
            Difficulty(DifficultyTier.Normal, "正常", "标准防线，正面迎战", "标准生命 ×1.70 攻击，可漏 3 只。通关简单后解锁。", 1f, 1.7f, 3),
            Difficulty(DifficultyTier.Hard, "困难", "多漏一只，防线即破", "生命 ×1.55、攻击 ×1.70，可漏 1 只。通关正常后解锁。", 1.55f, 1.7f, 1),
            Difficulty(DifficultyTier.Endless, "无尽", "敌潮无休，挑战最高波次", "继承困难倍率，第 13 波起逐波变强；漏 1 只即败。通关困难后解锁。", 1.55f, 1.7f, 0)
        };
    }

    private static DifficultyDefinition Difficulty(DifficultyTier tier, string name, string subtitle,
        string description, float hpMultiplier, float attackMultiplier, int leakLimit)
    {
        DifficultyDefinition definition = new DifficultyDefinition
        {
            tier = tier,
            displayName = name,
            subtitle = subtitle,
            description = description,
            enemyHealthMultiplier = hpMultiplier,
            enemyAttackMultiplier = attackMultiplier,
            leakLimit = leakLimit
        };
        if (tier == DifficultyTier.Endless)
        {
            definition.endless = true;
            definition.endlessHealthGrowthPerWave = 0.18f;
            definition.endlessAttackGrowthPerWave = 0.12f;
            definition.endlessSpeedStepWaves = 5;
            definition.endlessSpeedStepPercent = 0.02f;
        }
        return definition;
    }

    private static ArmyOrderDefinition[] BuildArmyOrders()
    {
        return new[]
        {
            Order(ArmyOrderKind.Recruit, "募兵令", "部署费用 ×0.85 / 层", 0x8FC6A8),
            Order(ArmyOrderKind.Forge, "铸兵令", "升级费用 ×0.85 / 层", 0xD8B57A),
            Order(ArmyOrderKind.Salary, "军饷令", "每 20 秒军饷 +5 / 层", 0xF0D487),
            Order(ArmyOrderKind.Bounty, "赏金令", "击杀赏金 +20% / 层", 0xF0CF77),
            Order(ArmyOrderKind.Haste, "疾风令", "全体攻击速度 +10% / 层", 0xB6D9E8),
            Order(ArmyOrderKind.Assault, "强袭令", "全体英雄攻击 +15% / 层", 0xF0A07A),
            Order(ArmyOrderKind.Fortify, "铁壁令", "全体生命上限 +20% / 层", 0x91B8D9),
            Order(ArmyOrderKind.FarSight, "远望令", "全体射程 +10% / 层", 0xA9C7DD),
            Order(ArmyOrderKind.Arcane, "奥术令", "法师攻击 +25% / 层", 0xC3A0F0),
            Order(ArmyOrderKind.Piercing, "穿杨令", "射手攻击 +25% / 层", 0xC8DD9B),
            Order(ArmyOrderKind.Breaker, "破阵令", "近战英雄攻击 +25% / 层", 0xF1B27B),
            Order(ArmyOrderKind.HolyLight, "圣光令", "奶妈治疗 +30% / 层", 0x9CDCC7),
            Order(ArmyOrderKind.ArmorBreak, "破甲令", "敌人受到的所有伤害 +8% / 层", 0xE2B09A),
            Order(ArmyOrderKind.FireAttack, "火攻令", "火油与落石伤害 +25% / 层", 0xF29B68),
            Order(ArmyOrderKind.Supply, "补给令", "每清一波额外 +25 军饷 / 层", 0xDBD28A)
        };
    }

    private static ArmyOrderDefinition Order(ArmyOrderKind kind, string name, string effect, int rgb)
    {
        return new ArmyOrderDefinition
        {
            kind = kind,
            displayName = name,
            effectText = effect,
            accent = Hex(rgb)
        };
    }

    private static WaveDefinition[] BuildWaves()
    {
        return new[]
        {
            Wave(G(EnemyKind.GoblinInfantry, 8, 0.8f)),
            Wave(G(EnemyKind.GoblinInfantry, 12, 0.65f)),
            Wave(G(EnemyKind.GoblinInfantry, 8, 0.7f), G(EnemyKind.OrcAxe, 2, 1.4f), G(EnemyKind.GoblinInfantry, 6, 0.6f)),
            Wave(G(EnemyKind.GoblinInfantry, 12, 0.6f), G(EnemyKind.OrcAxe, 4, 1.5f)),
            Wave(G(EnemyKind.GoblinArcher, 4, 1.2f), G(EnemyKind.GoblinInfantry, 10, 0.6f)),
            Wave(G(EnemyKind.GoblinInfantry, 10, 0.55f), G(EnemyKind.OrcAxe, 4, 1.2f), G(EnemyKind.GoblinArcher, 4, 1.1f)),
            Wave(G(EnemyKind.GoblinInfantry, 10, 0.5f), G(EnemyKind.OrcAxe, 4, 1.4f), G(EnemyKind.FallenKnightSquire, 2, 2.0f)),
            Wave(G(EnemyKind.GoblinArcher, 5, 1.0f), G(EnemyKind.FallenKnightSquire, 4, 1.8f), G(EnemyKind.GoblinInfantry, 10, 0.5f)),
            Wave(G(EnemyKind.FallenKnightSquire, 3, 1.8f), G(EnemyKind.OrcShaman, 3, 2.2f), G(EnemyKind.GoblinInfantry, 12, 0.45f)),
            Wave(G(EnemyKind.GoblinInfantry, 12, 0.4f), G(EnemyKind.GoblinArcher, 6, 0.9f), G(EnemyKind.OrcShaman, 4, 2.0f), G(EnemyKind.FallenKnightSquire, 4, 1.6f)),
            Wave(G(EnemyKind.OrcAxe, 6, 1.3f), G(EnemyKind.OrcShaman, 4, 1.8f), G(EnemyKind.GoblinArcher, 8, 0.8f), G(EnemyKind.FallenKnightSquire, 5, 1.8f)),
            Wave(G(EnemyKind.GoblinInfantry, 12, 0.35f), G(EnemyKind.GoblinArcher, 6, 0.8f), G(EnemyKind.OrcShaman, 4, 1.8f), G(EnemyKind.FallenKnightSquire, 4, 1.6f), G(EnemyKind.OgreChieftain, 1, 1.0f))
        };
    }

    private static WaveGroupDefinition G(EnemyKind kind, int count, float interval)
    {
        return new WaveGroupDefinition { enemy = kind, count = count, interval = interval };
    }

    private static WaveDefinition Wave(params WaveGroupDefinition[] groups)
    {
        return new WaveDefinition { groups = groups };
    }

    private static Color Hex(int rgb)
    {
        return new Color(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f, 1f);
    }
}
