using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

/// <summary>
/// Hard numerical acceptance checks for the rebuilt content. The dataset is small
/// enough that checking the agreed totals and every special-rule field catches a
/// mistyped table before it reaches the combat code.
/// </summary>
public static class DefenseContentValidator
{
    private static readonly string[] ExpectedWaves =
    {
        "GoblinInfantry:8:0.8",
        "GoblinInfantry:12:0.65",
        "GoblinInfantry:8:0.7|OrcAxe:2:1.4|GoblinInfantry:6:0.6",
        "GoblinInfantry:12:0.6|OrcAxe:4:1.5",
        "GoblinArcher:4:1.2|GoblinInfantry:10:0.6",
        "GoblinInfantry:10:0.55|OrcAxe:4:1.2|GoblinArcher:4:1.1",
        "GoblinInfantry:10:0.5|OrcAxe:4:1.4|FallenKnightSquire:2:2.0",
        "GoblinArcher:5:1.0|FallenKnightSquire:4:1.8|GoblinInfantry:10:0.5",
        "FallenKnightSquire:3:1.8|OrcShaman:3:2.2|GoblinInfantry:12:0.45",
        "GoblinInfantry:12:0.4|GoblinArcher:6:0.9|OrcShaman:4:2.0|FallenKnightSquire:4:1.6",
        "OrcAxe:6:1.3|OrcShaman:4:1.8|GoblinArcher:8:0.8|FallenKnightSquire:5:1.8",
        "GoblinInfantry:12:0.35|GoblinArcher:6:0.8|OrcShaman:4:1.8|FallenKnightSquire:4:1.6|OgreChieftain:1:1.0"
    };

    private static readonly int[] ExpectedWaveBounties =
    {
        24, 36, 58, 68, 54, 86, 92, 120, 117, 180, 219, 240
    };

    public static bool Validate(DefenseContent content, out string report)
    {
        List<string> issues = new List<string>();
        StringBuilder sb = new StringBuilder();
        sb.AppendLine("HERO DEFENSE CONTENT VALIDATION");
        sb.AppendLine("===============================");
        if (content == null)
        {
            report = "RESULT: FAILED - content object is null.";
            return false;
        }

        Expect(issues, content.HeroCount == 6, "Hero count must be 6, got " + content.HeroCount);
        Expect(issues, content.EnemyCount == 6, "Enemy count must be 6, got " + content.EnemyCount);
        Expect(issues, content.WaveCount == 12, "Wave count must be 12, got " + content.WaveCount);
        Expect(issues, content.DifficultyCount == 4, "Difficulty count must be 4, got " + content.DifficultyCount);
        Expect(issues, content.ArmyOrderCount == 15, "Army order count must be 15, got " + content.ArmyOrderCount);

        if (content.EnemyCount == 6)
        {
            CheckEnemy(issues, content.GetEnemy(EnemyKind.GoblinInfantry), "哥布林步兵",
                46f, 3.8f, 11f, 1.0f, 1.2f, 3, false, 0f, 0, 10, 0, 0);
            CheckEnemy(issues, content.GetEnemy(EnemyKind.OrcAxe), "兽人斧手",
                175f, 1.7f, 36f, 1.8f, 1.4f, 8, false, 0f, 10, 0, 0, 10);
            CheckEnemy(issues, content.GetEnemy(EnemyKind.FallenKnightSquire), "堕落骑士侍从",
                380f, 1.4f, 26f, 1.6f, 1.5f, 15, false, 0f, 45, 0, 0, 20);
            CheckEnemy(issues, content.GetEnemy(EnemyKind.GoblinArcher), "哥布林弓手",
                70f, 2.2f, 22f, 1.5f, 5.0f, 6, true, 0f, 0, 15, 0, 0);
            CheckEnemy(issues, content.GetEnemy(EnemyKind.OrcShaman), "兽人萨满",
                140f, 1.5f, 0f, 2.6f, 4.0f, 12, false, 0f, 10, 0, 30, 0);
            CheckEnemy(issues, content.GetEnemy(EnemyKind.OgreChieftain), "食人魔酋长",
                1300f, 1.0f, 70f, 1.8f, 1.8f, 60, false, 0f, 20, 0, 20, 0);
            EnemyDefinition shaman = content.GetEnemy(EnemyKind.OrcShaman);
            if (shaman != null)
            {
                Expect(issues, shaman.isSupport && shaman.healAmount == 50f && Near(shaman.healRadius, 4f),
                    "Orc Shaman must be a support healer: 50 heal in a 4.0 circle.");
            }
            EnemyDefinition ogre = content.GetEnemy(EnemyKind.OgreChieftain);
            if (ogre != null)
            {
                Expect(issues, ogre.isBoss && Near(ogre.bossTriggerHealthPercent, 0.5f) &&
                    Near(ogre.bossStunRadius, 4.5f) && Near(ogre.bossStunDuration, 1.5f) &&
                    ogre.bossSummonCount == 4 && ogre.bossSummonKind == EnemyKind.GoblinInfantry,
                    "Ogre must be a boss with 50% trigger, 4.5 stun, 1.5s stun and four goblin summons.");
            }
        }

        if (content.HeroCount == 6)
        {
            CheckHero(issues, content.GetHero(HeroKind.ShieldGuard), "盾卫", HeroRole.Melee,
                120, 140, 560, 840, 26f, 40f, 1.1f, 1.1f, 3.0f, 3.2f, 25f, 20, 30, 0, 0);
            CheckHero(issues, content.GetHero(HeroKind.Warrior), "战士", HeroRole.Melee,
                100, 120, 360, 520, 56f, 84f, 1.0f, 1.0f, 3.2f, 3.5f, 20f, 0, 0, 2, 3);
            CheckHero(issues, content.GetHero(HeroKind.Cavalry), "骑兵", HeroRole.Melee,
                160, 180, 420, 600, 68f, 100f, 1.3f, 1.3f, 4.0f, 4.4f, 22f, 0, 0, 0, 0);
            CheckHero(issues, content.GetHero(HeroKind.Archer), "射手", HeroRole.Ranged,
                90, 110, 140, 210, 28f, 42f, 0.6f, 0.55f, 7.5f, 8.0f, 16f, 0, 0, 0, 0);
            CheckHero(issues, content.GetHero(HeroKind.Cleric), "奶妈", HeroRole.Healer,
                110, 130, 170, 250, 55f, 85f, 2.0f, 2.0f, 6.5f, 7.0f, 18f, 0, 0, 0, 0);
            CheckHero(issues, content.GetHero(HeroKind.Mage), "法师", HeroRole.Ranged,
                140, 160, 150, 220, 52f, 80f, 1.9f, 1.8f, 6.0f, 6.5f, 20f, 0, 0, 0, 0);

            HeroDefinition shield = content.GetHero(HeroKind.ShieldGuard);
            HeroDefinition cavalry = content.GetHero(HeroKind.Cavalry);
            HeroDefinition mage = content.GetHero(HeroKind.Mage);
            if (shield != null)
                Expect(issues, shield.damageReductionPercent[0] == 20 && shield.damageReductionPercent[1] == 30,
                    "Shield Guard must have 20%/30% damage reduction.");
            if (cavalry != null)
                Expect(issues, Near(cavalry.aoeRadius[0], 2.2f) && Near(cavalry.aoeRadius[1], 2.2f),
                    "Cavalry splash radius must be 2.2 on both levels.");
            if (mage != null)
                Expect(issues, Near(mage.aoeRadius[0], 2.0f) && Near(mage.aoeRadius[1], 2.4f),
                    "Mage splash radius must be 2.0 -> 2.4.");

            for (int i = 0; i < content.HeroList.Length; i++)
            {
                HeroDefinition hero = content.HeroList[i];
                if (hero == null) continue;
                Expect(issues, hero.prefab != null, "Hero " + hero.kind + " has no model prefab.");
                Expect(issues, !string.IsNullOrWhiteSpace(hero.displayName) && !string.IsNullOrWhiteSpace(hero.glyph),
                    "Hero " + hero.kind + " needs a display name and card glyph.");
            }
        }

        if (content.EnemyCount == 6)
        {
            for (int i = 0; i < content.EnemyList.Length; i++)
            {
                EnemyDefinition enemy = content.EnemyList[i];
                if (enemy == null) continue;
                Expect(issues, enemy.prefab != null, "Enemy " + enemy.kind + " has no model prefab.");
            }
        }

        CheckTunables(issues, content);
        CheckDifficulties(issues, content);
        int actualGroups = CheckWaves(issues, content);

        sb.AppendLine("Heroes: " + content.HeroCount + " (expected 6)");
        sb.AppendLine("Enemies: " + content.EnemyCount + " (expected 6)");
        sb.AppendLine("Waves: " + content.WaveCount + " / " + actualGroups + " groups (expected 12 / 34)");
        sb.AppendLine("Enemy total: " + content.TotalEnemyCount + " (expected 213)");
        sb.AppendLine("Bounty total: " + content.TotalBounty + " (expected 1294)");
        sb.AppendLine("Deployment total: " + content.TotalHeroDeploymentCost + " (expected 720)");
        sb.AppendLine("Upgrade total: " + content.TotalHeroUpgradeCost + " (expected 840)");
        sb.AppendLine("Deployment + upgrade: " + (content.TotalHeroDeploymentCost + content.TotalHeroUpgradeCost) + " (expected 1560)");
        sb.AppendLine("Army orders: " + content.ArmyOrderCount + " (expected 15)");
        sb.AppendLine("Difficulty gates: Easy always; Normal after Easy; Hard after Normal; Endless after Hard");
        sb.AppendLine("Difficulty per-tier check: HP/attack/leaks E=0.80/0.80/5, N=1.00/1.70/3, H=1.55/1.70/1, Endless=1.55/1.70/0 + growth");

        Expect(issues, content.TotalEnemyCount == 213, "Total enemy count must be 213, got " + content.TotalEnemyCount);
        Expect(issues, content.TotalBounty == 1294, "Total bounty must be 1294, got " + content.TotalBounty);
        Expect(issues, content.TotalHeroDeploymentCost == 720, "Hero deployment total must be 720, got " + content.TotalHeroDeploymentCost);
        Expect(issues, content.TotalHeroUpgradeCost == 840, "Hero upgrade total must be 840, got " + content.TotalHeroUpgradeCost);
        Expect(issues, content.TotalHeroDeploymentCost + content.TotalHeroUpgradeCost == 1560,
            "Deployment + upgrade total must be 1560.");
        Expect(issues, actualGroups == 34, "Wave group count must be 34, got " + actualGroups);

        for (int i = 0; i < issues.Count; i++)
            sb.AppendLine("ISSUE: " + issues[i]);
        sb.AppendLine(issues.Count == 0 ? "RESULT: PASSED" : "RESULT: FAILED (" + issues.Count + " issues)");
        report = sb.ToString();
        return issues.Count == 0;
    }

    private static void CheckTunables(List<string> issues, DefenseContent c)
    {
        Expect(issues, c.startingMoney == 280, "Starting money must be 280, got " + c.startingMoney);
        ExpectNear(issues, "firstWaveDelay", c.firstWaveDelay, 25f);
        ExpectNear(issues, "prepDuration", c.prepDuration, 15f);
        ExpectNear(issues, "prepHealPerSecond", c.prepHealPerSecond, 0.02f);
        ExpectNear(issues, "salaryInterval", c.salaryInterval, 20f);
        Expect(issues, c.salaryAmount == 20, "Salary amount must be 20.");
        ExpectNear(issues, "meleeBlockRange", c.meleeBlockRange, 1.5f);
        Expect(issues, c.retreatRefundPercent == 60, "Retreat refund must be 60%.");
        ExpectNear(issues, "retreatCooldown", c.retreatCooldown, 8f);
        ExpectNear(issues, "cavalrySplashRadius", c.cavalrySplashRadius, 2.2f);
        ExpectNear(issues, "cavalrySplashFactor", c.cavalrySplashFactor, 0.5f);
        ExpectNear(issues, "cleaveSecondaryFactor", c.cleaveSecondaryFactor, 0.5f);
        Expect(issues, c.maxDeployedHeroes == 4, "Max deployed heroes must be 4.");
        Expect(issues, c.earlyStartSecondsPerCoin == 2 && c.earlyStartMaxBonus == 12,
            "Early start must pay 1 per full 2 seconds, capped at 12.");
        Expect(issues, c.tacticalOilCost == 60 && Near(c.tacticalOilRadius, 2.6f) && Near(c.tacticalOilDamage, 55f) &&
            Near(c.tacticalOilBurnDuration, 3.5f) && Near(c.tacticalOilBurnPerSecond, 18f) && c.tacticalOilUsesPerWave == 1,
            "Oil must cost 60, hit radius 2.6 for 55 magic, burn 18/s for 3.5s, once per wave.");
        Expect(issues, c.tacticalRockCost == 80 && Near(c.tacticalRockRadius, 3.0f) && Near(c.tacticalRockDamage, 130f) &&
            Near(c.tacticalRockStunDuration, 1.8f) && c.tacticalRockUsesPerRun == 1,
            "Rock must cost 80, hit radius 3.0 for 130 physical, stun 1.8s, once per run.");
        Expect(issues, c.armyOrderIntervalWaves == 3 && c.armyOrderChoices == 3,
            "Army orders must be offered every 3 waves as a three-choice pick.");
    }

    private static void CheckDifficulties(List<string> issues, DefenseContent c)
    {
        CheckDifficulty(issues, c.GetDifficulty(DifficultyTier.Easy), DifficultyTier.Easy, "简单", 0.8f, 0.8f, 5);
        CheckDifficulty(issues, c.GetDifficulty(DifficultyTier.Normal), DifficultyTier.Normal, "正常", 1f, 1.7f, 3);
        CheckDifficulty(issues, c.GetDifficulty(DifficultyTier.Hard), DifficultyTier.Hard, "困难", 1.55f, 1.7f, 1);
        CheckDifficulty(issues, c.GetDifficulty(DifficultyTier.Endless), DifficultyTier.Endless, "无尽", 1.55f, 1.7f, 0);
        DifficultyDefinition endless = c.GetDifficulty(DifficultyTier.Endless);
        if (endless != null)
        {
            Expect(issues, endless.endless && Near(endless.endlessHealthGrowthPerWave, 0.18f) &&
                Near(endless.endlessAttackGrowthPerWave, 0.12f) && endless.endlessSpeedStepWaves == 5 &&
                Near(endless.endlessSpeedStepPercent, 0.02f),
                "Endless must grow +18% HP and +12% attack per wave after 12, +2% speed every 5 waves from 17.");
        }
        if (c.ArmyOrderCount == 15)
        {
            HashSet<ArmyOrderKind> seen = new HashSet<ArmyOrderKind>();
            for (int i = 0; i < c.ArmyOrderCount; i++)
            {
                ArmyOrderDefinition order = c.ArmyOrderList[i];
                Expect(issues, order != null && !string.IsNullOrWhiteSpace(order.displayName) &&
                    !string.IsNullOrWhiteSpace(order.effectText), "Army order " + i + " needs name and effect copy.");
                if (order != null) seen.Add(order.kind);
            }
            Expect(issues, seen.Count == 15, "All 15 distinct army order kinds must be present.");
        }
    }

    private static void CheckDifficulty(List<string> issues, DifficultyDefinition d, DifficultyTier tier,
        string name, float hpMult, float attackMult, int leakLimit)
    {
        if (d == null) { issues.Add("Missing difficulty " + tier); return; }
        Expect(issues, d.tier == tier, "Difficulty tier mismatch: " + tier);
        Expect(issues, d.displayName == name, "Difficulty " + tier + " name must be " + name);
        ExpectNear(issues, tier + ".enemyHealthMultiplier", d.enemyHealthMultiplier, hpMult);
        ExpectNear(issues, tier + ".enemyAttackMultiplier", d.enemyAttackMultiplier, attackMult);
        Expect(issues, d.leakLimit == leakLimit, "Difficulty " + tier + " leak limit must be " + leakLimit);
        Expect(issues, !string.IsNullOrWhiteSpace(d.subtitle) && !string.IsNullOrWhiteSpace(d.description),
            "Difficulty " + tier + " needs menu copy.");
    }

    private static void CheckHero(List<string> issues, HeroDefinition h, string name, HeroRole role,
        int cost, int upgradeCost, int hp1, int hp2, float p1, float p2, float i1, float i2,
        float r1, float r2, float cd, int dr1, int dr2, int cleave1, int cleave2)
    {
        if (h == null) { issues.Add("Missing hero " + name); return; }
        Expect(issues, h.displayName == name, "Hero " + h.kind + " name must be " + name);
        Expect(issues, h.role == role, "Hero " + name + " role must be " + role);
        Expect(issues, h.cost == cost, "Hero " + name + " cost must be " + cost);
        Expect(issues, h.upgradeCost == upgradeCost, "Hero " + name + " upgrade cost must be " + upgradeCost);
        CheckPair(issues, name + ".maxHp", h.maxHp, hp1, hp2);
        CheckPair(issues, name + ".power", h.power, p1, p2);
        CheckPair(issues, name + ".interval", h.interval, i1, i2);
        CheckPair(issues, name + ".range", h.range, r1, r2);
        CheckPair(issues, name + ".damageReductionPercent", h.damageReductionPercent, dr1, dr2);
        CheckPair(issues, name + ".cleaveTargets", h.cleaveTargets, cleave1, cleave2);
        ExpectNear(issues, name + ".deathCooldown", h.deathCooldown, cd);
        Expect(issues, !string.IsNullOrWhiteSpace(h.specialText) && !string.IsNullOrWhiteSpace(h.tagline),
            "Hero " + name + " needs tagline and special-rule copy.");
    }

    private static void CheckEnemy(List<string> issues, EnemyDefinition e, string name,
        float hp, float speed, float damage, float interval, float range, int bounty,
        bool ranged, float splash, int physicalReduction, int physicalVulnerability,
        int magicReduction, int magicVulnerability)
    {
        if (e == null) { issues.Add("Missing enemy " + name); return; }
        Expect(issues, e.displayName == name, "Enemy " + e.kind + " name must be " + name);
        ExpectNear(issues, name + ".maxHp", e.maxHp, hp);
        ExpectNear(issues, name + ".moveSpeed", e.moveSpeed, speed);
        ExpectNear(issues, name + ".attackDamage", e.attackDamage, damage);
        ExpectNear(issues, name + ".attackInterval", e.attackInterval, interval);
        ExpectNear(issues, name + ".attackRange", e.attackRange, range);
        Expect(issues, e.bounty == bounty, "Enemy " + name + " bounty must be " + bounty);
        Expect(issues, e.ranged == ranged, "Enemy " + name + " ranged flag must be " + ranged);
        ExpectNear(issues, name + ".splashRadius", e.splashRadius, splash);
        Expect(issues, e.physicalReductionPercent == physicalReduction, "Enemy " + name + " physical reduction must be " + physicalReduction + "%");
        Expect(issues, e.physicalVulnerabilityPercent == physicalVulnerability, "Enemy " + name + " physical vulnerability must be +" + physicalVulnerability + "%");
        Expect(issues, e.magicReductionPercent == magicReduction, "Enemy " + name + " magic reduction must be " + magicReduction + "%");
        Expect(issues, e.magicVulnerabilityPercent == magicVulnerability, "Enemy " + name + " magic vulnerability must be +" + magicVulnerability + "%");
    }

    private static int CheckWaves(List<string> issues, DefenseContent content)
    {
        int groups = 0;
        if (content.WaveCount != 12)
        {
            issues.Add("Wave count must be 12, got " + content.WaveCount);
            return 0;
        }
        for (int w = 0; w < 12; w++)
        {
            WaveDefinition wave = content.WaveList[w];
            string[] expectedGroups = ExpectedWaves[w].Split('|');
            if (wave == null || wave.groups == null)
            {
                issues.Add("Wave " + (w + 1) + " is null.");
                continue;
            }
            groups += wave.groups.Length;
            Expect(issues, wave.groups.Length == expectedGroups.Length,
                "Wave " + (w + 1) + " group count must be " + expectedGroups.Length + ", got " + wave.groups.Length);
            int waveBounty = 0;
            int limit = Mathf.Min(wave.groups.Length, expectedGroups.Length);
            for (int g = 0; g < limit; g++)
            {
                string[] parts = expectedGroups[g].Split(':');
                EnemyKind kind = (EnemyKind)Enum.Parse(typeof(EnemyKind), parts[0]);
                int count = int.Parse(parts[1], CultureInfo.InvariantCulture);
                float interval = float.Parse(parts[2], CultureInfo.InvariantCulture);
                WaveGroupDefinition actual = wave.groups[g];
                string tag = "Wave " + (w + 1) + " group " + (g + 1);
                if (actual == null) { issues.Add(tag + " is null."); continue; }
                Expect(issues, actual.enemy == kind, tag + " enemy must be " + kind + ", got " + actual.enemy);
                Expect(issues, actual.count == count, tag + " count must be " + count + ", got " + actual.count);
                ExpectNear(issues, tag + ".interval", actual.interval, interval);
                EnemyDefinition enemy = content.GetEnemy(kind);
                if (enemy != null) waveBounty += enemy.bounty * actual.count;
            }
            Expect(issues, waveBounty == ExpectedWaveBounties[w],
                "Wave " + (w + 1) + " bounty must be " + ExpectedWaveBounties[w] + ", got " + waveBounty);
        }
        return groups;
    }

    private static void CheckPair(List<string> issues, string label, int[] values, int a, int b)
    {
        Expect(issues, values != null && values.Length == 2, label + " must have exactly two levels.");
        if (values == null || values.Length != 2) return;
        Expect(issues, values[0] == a && values[1] == b, label + " must be " + a + " -> " + b);
    }

    private static void CheckPair(List<string> issues, string label, float[] values, float a, float b)
    {
        Expect(issues, values != null && values.Length == 2, label + " must have exactly two levels.");
        if (values == null || values.Length != 2) return;
        Expect(issues, Near(values[0], a) && Near(values[1], b), label + " must be " + a + " -> " + b);
    }

    private static bool Near(float a, float b)
    {
        return Mathf.Abs(a - b) < 0.0005f;
    }

    private static void ExpectNear(List<string> issues, string label, float actual, float expected)
    {
        Expect(issues, Near(actual, expected), label + " must be " + expected + ", got " + actual);
    }

    private static void Expect(List<string> issues, bool condition, string message)
    {
        if (!condition) issues.Add(message);
    }
}
