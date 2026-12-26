using System;
using UnityEngine;

/// <summary>
/// The six playable defenders. Order is also the order used by the bottom hero bar
/// and by the codex.
/// </summary>
public enum HeroKind
{
    ShieldGuard = 0,
    Warrior = 1,
    Cavalry = 2,
    Archer = 3,
    Cleric = 4,
    Mage = 5
}

public enum HeroRole
{
    Melee = 0,
    Ranged = 1,
    Healer = 2
}

public enum EnemyKind
{
    GoblinInfantry = 0,
    OrcAxe = 1,
    FallenKnightSquire = 2,
    GoblinArcher = 3,
    OrcShaman = 4,
    OgreChieftain = 5
}

public enum DifficultyTier
{
    Easy = 0,
    Normal = 1,
    Hard = 2,
    Endless = 3
}

public enum DamageType
{
    Physical = 0,
    Magic = 1
}

public enum TacticalSkillKind
{
    None = 0,
    Oil = 1,
    Rock = 2
}

public enum ArmyOrderKind
{
    Recruit = 0,
    Forge = 1,
    Salary = 2,
    Bounty = 3,
    Haste = 4,
    Assault = 5,
    Fortify = 6,
    FarSight = 7,
    Arcane = 8,
    Piercing = 9,
    Breaker = 10,
    HolyLight = 11,
    ArmorBreak = 12,
    FireAttack = 13,
    Supply = 14
}

[Serializable]
public class HeroDefinition
{
    public HeroKind kind;
    public string displayName;
    public string glyph;
    public string tagline;
    public string specialText;
    public Color accent;

    public HeroRole role;
    public GameObject prefab;

    public int cost;
    public int upgradeCost;
    public int[] maxHp = new int[2];
    public float[] power = new float[2];
    public float[] interval = new float[2];
    public float[] range = new float[2];
    public int[] damageReductionPercent = new int[2];
    public int[] cleaveTargets = new int[2];
    public float[] aoeRadius = new float[2];
    public float deathCooldown;
    public float visualScale = 0.82f;

    public bool CanStandOn(MapCubeSlot slot)
    {
        if (slot == MapCubeSlot.Grass) return true;
        if (role == HeroRole.Melee) return slot == MapCubeSlot.StoneRoad;
        return slot == MapCubeSlot.TowerWall;
    }
}

[Serializable]
public class EnemyDefinition
{
    public EnemyKind kind;
    public string displayName;
    public string glyph;
    public string tagline;
    public Color tint = Color.white;
    public GameObject prefab;
    public float visualScale = 1f;

    public float maxHp;
    public float moveSpeed;
    public float attackDamage;
    public float attackInterval;
    public float attackRange;
    public int damageReductionPercent;
    public int physicalReductionPercent;
    public int physicalVulnerabilityPercent;
    public int magicReductionPercent;
    public int magicVulnerabilityPercent;
    public int bounty;
    public bool ranged;
    public float splashRadius;
    public bool isSupport;
    public float healAmount;
    public float healRadius;
    public bool isBoss;
    public float bossTriggerHealthPercent = 0.5f;
    public float bossStunRadius = 4.5f;
    public float bossStunDuration = 1.5f;
    public int bossSummonCount = 4;
    public EnemyKind bossSummonKind = EnemyKind.GoblinInfantry;
}

[Serializable]
public class DifficultyDefinition
{
    public DifficultyTier tier;
    public string displayName;
    public string subtitle;
    public string description;
    public float enemyHealthMultiplier = 1f;
    public float enemyAttackMultiplier = 1f;
    public int leakLimit;
    public bool endless;
    public float endlessHealthGrowthPerWave;
    public float endlessAttackGrowthPerWave;
    public int endlessSpeedStepWaves;
    public float endlessSpeedStepPercent;
}

[Serializable]
public class ArmyOrderDefinition
{
    public ArmyOrderKind kind;
    public string displayName;
    public string effectText;
    public Color accent = Color.white;
}

[Serializable]
public class WaveGroupDefinition
{
    public EnemyKind enemy;
    public int count;
    public float interval;
}

[Serializable]
public class WaveDefinition
{
    public WaveGroupDefinition[] groups = new WaveGroupDefinition[0];
}

/// <summary>
/// Editable, serialized source of truth for heroes, enemies, waves and the three
/// difficulty tiers. Runtime gameplay reads from this object only. Art prefabs are
/// references on the definitions, so placeholder models can be replaced without
/// changing any rule or UI code.
/// </summary>
[CreateAssetMenu(menuName = "Tower Defense/Defense Content", fileName = "HeroDefenseContent")]
public class DefenseContent : ScriptableObject
{
    [Header("Global rules")]
    public int startingMoney = 350;
    public float firstWaveDelay = 25f;
    public float prepDuration = 15f;
    public float prepHealPerSecond = 0.02f;
    public float salaryInterval = 20f;
    public int salaryAmount = 20;
    public float meleeBlockRange = 1.5f;
    public int retreatRefundPercent = 80;
    public float retreatCooldown = 8f;
    public float cavalrySplashRadius = 2.2f;
    public float cavalrySplashFactor = 0.5f;
    public float cleaveSecondaryFactor = 0.5f;
    public int maxDeployedHeroes = 4;
    public int earlyStartSecondsPerCoin = 2;
    public int earlyStartMaxBonus = 12;
    public int tacticalOilCost = 60;
    public float tacticalOilRadius = 2.6f;
    public float tacticalOilDamage = 55f;
    public float tacticalOilBurnDuration = 3.5f;
    public float tacticalOilBurnPerSecond = 18f;
    public int tacticalOilUsesPerWave = 1;
    public int tacticalRockCost = 80;
    public float tacticalRockRadius = 3.0f;
    public float tacticalRockDamage = 130f;
    public float tacticalRockStunDuration = 1.8f;
    public int tacticalRockUsesPerRun = 1;
    public int armyOrderIntervalWaves = 3;
    public int armyOrderChoices = 3;

    [Header("Roster and enemy book")]
    [SerializeField] private HeroDefinition[] heroList = new HeroDefinition[0];
    [SerializeField] private EnemyDefinition[] enemyList = new EnemyDefinition[0];
    [SerializeField] private DifficultyDefinition[] difficultyList = new DifficultyDefinition[0];
    [SerializeField] private WaveDefinition[] waveList = new WaveDefinition[0];
    [SerializeField] private ArmyOrderDefinition[] armyOrderList = new ArmyOrderDefinition[0];

    public HeroDefinition[] HeroList { get { return heroList; } }
    public EnemyDefinition[] EnemyList { get { return enemyList; } }
    public DifficultyDefinition[] DifficultyList { get { return difficultyList; } }
    public WaveDefinition[] WaveList { get { return waveList; } }
    public ArmyOrderDefinition[] ArmyOrderList { get { return armyOrderList; } }
    public int HeroCount { get { return heroList != null ? heroList.Length : 0; } }
    public int EnemyCount { get { return enemyList != null ? enemyList.Length : 0; } }
    public int DifficultyCount { get { return difficultyList != null ? difficultyList.Length : 0; } }
    public int WaveCount { get { return waveList != null ? waveList.Length : 0; } }
    public int ArmyOrderCount { get { return armyOrderList != null ? armyOrderList.Length : 0; } }

    public void SetData(HeroDefinition[] heroes, EnemyDefinition[] enemies,
        DifficultyDefinition[] difficulties, WaveDefinition[] waves, ArmyOrderDefinition[] armyOrders = null)
    {
        heroList = heroes ?? new HeroDefinition[0];
        enemyList = enemies ?? new EnemyDefinition[0];
        difficultyList = difficulties ?? new DifficultyDefinition[0];
        waveList = waves ?? new WaveDefinition[0];
        if (armyOrders != null) armyOrderList = armyOrders;
        if (armyOrderList == null) armyOrderList = new ArmyOrderDefinition[0];
    }

    private void OnValidate()
    {
        if (heroList == null) heroList = new HeroDefinition[0];
        if (enemyList == null) enemyList = new EnemyDefinition[0];
        if (difficultyList == null) difficultyList = new DifficultyDefinition[0];
        if (waveList == null) waveList = new WaveDefinition[0];
        if (armyOrderList == null) armyOrderList = new ArmyOrderDefinition[0];
    }

    public HeroDefinition GetHero(HeroKind kind)
    {
        for (int i = 0; i < heroList.Length; i++)
            if (heroList[i] != null && heroList[i].kind == kind) return heroList[i];
        return null;
    }

    public EnemyDefinition GetEnemy(EnemyKind kind)
    {
        for (int i = 0; i < enemyList.Length; i++)
            if (enemyList[i] != null && enemyList[i].kind == kind) return enemyList[i];
        return null;
    }

    public DifficultyDefinition GetDifficulty(DifficultyTier tier)
    {
        for (int i = 0; i < difficultyList.Length; i++)
            if (difficultyList[i] != null && difficultyList[i].tier == tier) return difficultyList[i];
        return null;
    }

    public ArmyOrderDefinition GetArmyOrder(ArmyOrderKind kind)
    {
        for (int i = 0; i < armyOrderList.Length; i++)
            if (armyOrderList[i] != null && armyOrderList[i].kind == kind) return armyOrderList[i];
        return null;
    }

    public int TotalEnemyCount
    {
        get
        {
            int total = 0;
            for (int w = 0; w < waveList.Length; w++)
            {
                WaveDefinition wave = waveList[w];
                if (wave == null || wave.groups == null) continue;
                for (int g = 0; g < wave.groups.Length; g++)
                    if (wave.groups[g] != null) total += Mathf.Max(0, wave.groups[g].count);
            }
            return total;
        }
    }

    public int TotalBounty
    {
        get
        {
            int total = 0;
            for (int w = 0; w < waveList.Length; w++)
            {
                WaveDefinition wave = waveList[w];
                if (wave == null || wave.groups == null) continue;
                for (int g = 0; g < wave.groups.Length; g++)
                {
                    WaveGroupDefinition group = wave.groups[g];
                    if (group == null) continue;
                    EnemyDefinition enemy = GetEnemy(group.enemy);
                    if (enemy != null) total += Mathf.Max(0, group.count) * enemy.bounty;
                }
            }
            return total;
        }
    }

    public int TotalHeroDeploymentCost
    {
        get
        {
            int total = 0;
            for (int i = 0; i < heroList.Length; i++)
                if (heroList[i] != null) total += heroList[i].cost;
            return total;
        }
    }

    public int TotalHeroUpgradeCost
    {
        get
        {
            int total = 0;
            for (int i = 0; i < heroList.Length; i++)
                if (heroList[i] != null) total += heroList[i].upgradeCost;
            return total;
        }
    }
}
