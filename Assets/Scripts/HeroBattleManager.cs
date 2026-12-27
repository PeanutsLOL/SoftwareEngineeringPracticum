using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

public enum BattlePhase
{
    Preparing,
    Fighting
}

/// <summary>
/// The whole "hero defense" battle loop: choosing cards, placing the six heroes,
/// upgrades/retreats, cooldowns, salary, twelve data-driven waves and result routing.
/// It deliberately reads from DefenseContent instead of hard-coding the balance table.
/// </summary>
[DefaultExecutionOrder(-40)]
public class HeroBattleManager : MonoBehaviour
{
    public static HeroBattleManager Instance { get; private set; }
    public const float LocationRingRadius = 2.4f;
    public const int MaxDeployedHeroes = 4;
    public const int MaxEarlyStartBonus = 12;
    public const float EarlyStartBonusSeconds = 2f;

    private static readonly Color SpawnRingColor = new Color(0.95f, 0.42f, 0.32f, 1f);
    private static readonly Color GoalRingColor = new Color(0.40f, 0.84f, 0.69f, 1f);
    private static readonly Color PriorityTargetRingColor = new Color(1f, 0.48f, 0.24f, 1f);
    private static readonly Color FireOilRingColor = new Color(1f, 0.42f, 0.12f, 1f);
    private static readonly Color RockfallRingColor = new Color(0.58f, 0.78f, 1f, 1f);

    private struct SpawnOrder
    {
        public float time;
        public EnemyKind kind;
    }

    public DefenseContent Content { get; private set; }
    public DifficultyDefinition Difficulty { get; private set; }

    public int Money { get; private set; }
    public int Leaked { get; private set; }
    public int LeakLimit { get { return Difficulty != null ? Difficulty.leakLimit : 0; } }
    public int Kills { get; private set; }
    public int TotalWaves { get { return Content != null ? Content.WaveCount : 0; } }
    /// <summary>All enemies actually created this run, including Boss reinforcements.</summary>
    public int TotalSpawnedEnemyCount { get; private set; }
    public int CurrentWave { get { return currentWaveNumber; } }
    public int WavesCleared { get; private set; }
    public BattlePhase Phase { get { return phase; } }
    public float PhaseTimeRemaining { get { return Mathf.Max(0f, phaseTimer); } }
    public bool ResultResolved { get; private set; }
    public bool Victory { get; private set; }
    public bool Defeat { get { return ResultResolved && !Victory; } }
    public bool IsEndless { get { return Difficulty != null && Difficulty.endless; } }
    public bool IsArmyOrderChoiceOpen { get; private set; }
    public IReadOnlyList<ArmyOrderKind> ArmyOrderChoices { get { return armyOrderChoices; } }
    public int BestEndlessWave { get; private set; }
    public int TotalEnemyCount { get { return Content != null ? Content.TotalEnemyCount : 0; } }
    public int AliveEnemies { get { return CountAliveEnemies(); } }
    public int DeployedHeroCount
    {
        get
        {
            int count = 0;
            for (int i = 0; i < units.Length; i++)
                if (units[i] != null && units[i].IsAlive) count++;
            return count;
        }
    }
    public bool IsRosterFull { get { return DeployedHeroCount >= MaxDeployedHeroes; } }

    public string LastNotice { get; private set; }
    public float LastNoticeUnscaledTime { get; private set; }
    public HeroKind? ArmedKind { get; private set; }
    public HeroUnit SelectedHero { get; private set; }
    public int TotalIncome { get; private set; }

    /// <summary>已点选、等待玩家按 ✓ 确认的部署地块。确认之前不扣军饷、不生成英雄。</summary>
    public MapCube PendingCube { get; private set; }
    public bool HasPendingPlacement { get { return PendingCube != null && ArmedKind.HasValue; } }
    public MapCube HoveredCube { get; private set; }
    public MapCubeHighlightState HoveredState { get; private set; }
    public BattleSkillKind ArmedSkill { get; private set; }
    public Vector3 SkillPreviewPoint { get; private set; }
    public bool HasSkillPreview { get; private set; }
    public int FireOilUsesRemaining
    {
        get { return Content == null ? 0 : Mathf.Max(0, Content.fireOilUsesPerWave - fireOilUsesThisWave); }
    }
    public int RockfallUsesRemaining
    {
        get { return Content == null ? 0 : Mathf.Max(0, Content.rockfallUsesPerBattle - rockfallUsesThisBattle); }
    }

    private int fireOilUsesThisWave;
    private int rockfallUsesThisBattle;

    public Vector3 SpawnPoint
    {
        get
        {
            return Waypoints.positions != null && Waypoints.positions.Length > 0
                ? Waypoints.positions[0].position
                : Vector3.zero;
        }
    }

    public Vector3 EndPoint
    {
        get
        {
            return Waypoints.positions != null && Waypoints.positions.Length > 0
                ? Waypoints.positions[Waypoints.positions.Length - 1].position
                : Vector3.zero;
        }
    }

    public LineRenderer SpawnMarkerRing { get { return spawnRing; } }
    public LineRenderer GoalMarkerRing { get { return goalRing; } }

    private readonly HeroUnit[] units = new HeroUnit[6];
    private readonly bool[] rosterUpgraded = new bool[6];
    private readonly float[] heroReadyAt = new float[6];
    private readonly Enemy[] priorityTargets = new Enemy[6];
    private readonly bool[] priorityLockEnteredRange = new bool[6];
    private readonly List<SpawnOrder> spawnOrders = new List<SpawnOrder>();
    private readonly int[] armyOrderStacks = new int[15];
    private readonly List<ArmyOrderKind> armyOrderChoices = new List<ArmyOrderKind>();

    private BattlePhase phase = BattlePhase.Preparing;
    private int currentWaveNumber = 1;
    private int nextSpawnIndex;
    private float phaseTimer;
    private float waveStartTime;
    private float salaryTimer;
    private float noticeDuration = 2.2f;

    private Camera battleCamera;
    private int mapCubeMask;
    private int enemyMask;
    private Transform unitsRoot;
    private Transform enemiesRoot;
    private LineRenderer rangeRing;
    private LineRenderer spawnRing;
    private LineRenderer goalRing;
    private readonly LineRenderer[] priorityRings = new LineRenderer[6];
    private Material rangeRingMaterial;

    private void Awake()
    {
        Instance = this;

        unitsRoot = new GameObject("HeroUnits").transform;
        unitsRoot.SetParent(transform, false);
        enemiesRoot = new GameObject("HeroEnemies").transform;
        enemiesRoot.SetParent(transform, false);

        Content = Resources.Load<DefenseContent>("HeroDefenseContent");
        if (Content != null)
        {
            Difficulty = Content.GetDifficulty(CampaignProgress.SelectedDifficulty);
            if (Difficulty == null && Content.DifficultyCount > 0)
                Difficulty = Content.DifficultyList[0];
            currentWaveNumber = 1;
            phase = BattlePhase.Preparing;
            phaseTimer = Content.firstWaveDelay;
            Money = Content.startingMoney;
            BestEndlessWave = CampaignProgress.BestEndlessWave;
            MapCube[] cubes = FindObjectsByType<MapCube>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            for (int i = 0; i < cubes.Length; i++)
            {
                cubes[i].heroUnit = null;
            }
        }
        else
        {
            Debug.LogError("[HeroBattleManager] Missing Resources/HeroDefenseContent.", this);
        }

        fireOilUsesThisWave = 0;
        rockfallUsesThisBattle = 0;
        ArmedSkill = BattleSkillKind.None;
        HasSkillPreview = false;
        IsArmyOrderChoiceOpen = false;
        armyOrderChoices.Clear();
    }

    private void Start()
    {
        battleCamera = Camera.main;
        if (battleCamera == null) battleCamera = FindFirstObjectByType<Camera>();
        mapCubeMask = LayerMask.GetMask("MapCube");
        enemyMask = LayerMask.GetMask("Enemy");
        EnsureRangeRing();
        EnsureLocationRings();
        EnsurePriorityTargetRings();
        UpdateRangeRing();
        UpdatePriorityTargetRings();
    }

    private void OnDestroy()
    {
        if (PendingCube != null) PendingCube.SetPendingPlacement(false);
        if (HoveredCube != null) HoveredCube.SetHoverHighlight(MapCubeHighlightState.None);
        if (Instance == this) Instance = null;
        if (rangeRingMaterial != null) Destroy(rangeRingMaterial);
    }

    public HeroUnit GetUnit(HeroKind kind)
    {
        HeroUnit unit = units[(int)kind];
        return unit != null && unit.IsAlive ? unit : null;
    }

    public float GetCooldownRemaining(HeroKind kind)
    {
        return Mathf.Max(0f, heroReadyAt[(int)kind] - Time.time);
    }

    /// <summary>
    /// 准备阶段点击“提前开战”立刻可得的军饷：每提前完整 2 秒 +1，
    /// 不足 2 秒的零头不算，单次封顶 12。
    /// </summary>
    public int GetEarlyStartBonus()
    {
        if (phase != BattlePhase.Preparing || ResultResolved) return 0;
        int wholeSeconds = Mathf.FloorToInt(PhaseTimeRemaining / EarlyStartBonusSeconds);
        return Mathf.Clamp(wholeSeconds, 0, MaxEarlyStartBonus);
    }

    private bool ShouldOfferArmyOrderAfterWave()
    {
        if (Content == null || Content.armyOrderEveryWaves <= 0) return false;
        if (WavesCleared <= 0 || WavesCleared % Content.armyOrderEveryWaves != 0) return false;
        return IsEndless || WavesCleared < TotalWaves;
    }

    private void OpenArmyOrderChoice()
    {
        if (Content == null || Content.ArmyOrderCount == 0) return;

        CancelPendingPlacement(false);
        CancelSkillTargeting(false);
        ArmedKind = null;
        SelectedHero = null;
        armyOrderChoices.Clear();

        List<ArmyOrderKind> pool = new List<ArmyOrderKind>();
        for (int i = 0; i < Content.ArmyOrderCount; i++)
        {
            ArmyOrderDefinition order = Content.ArmyOrderList[i];
            if (order == null) continue;
            if (!IsEndless && GetArmyOrderStacks(order.kind) > 0) continue;
            if (!pool.Contains(order.kind)) pool.Add(order.kind);
        }

        int wanted = Mathf.Clamp(Content.armyOrderChoices, 1, 3);
        while (armyOrderChoices.Count < wanted && pool.Count > 0)
        {
            int pick = UnityEngine.Random.Range(0, pool.Count);
            armyOrderChoices.Add(pool[pick]);
            pool.RemoveAt(pick);
        }
        if (armyOrderChoices.Count == 0) return;

        IsArmyOrderChoiceOpen = true;
        if (PauseMenuController.Instance != null)
            PauseMenuController.Instance.ReapplyPauseState();
    }

    /// <summary>
    /// Claims one of the army-order cards offered after this wave. The modal freezes
    /// the battlefield until a card is picked; in endless mode the same order may
    /// appear again and keep stacking without a cap.
    /// </summary>
    public bool ChooseArmyOrder(ArmyOrderKind kind)
    {
        if (!IsArmyOrderChoiceOpen || !armyOrderChoices.Contains(kind)) return false;
        if (!IsEndless && GetArmyOrderStacks(kind) > 0) return false;

        if (kind == ArmyOrderKind.MaxHealth)
        {
            float[] before = new float[units.Length];
            for (int i = 0; i < units.Length; i++)
                before[i] = units[i] != null && units[i].IsAlive ? units[i].MaxHp : 0f;
            armyOrderStacks[(int)kind]++;
            for (int i = 0; i < units.Length; i++)
            {
                HeroUnit unit = units[i];
                if (unit == null || !unit.IsAlive) continue;
                unit.ReceiveHeal(unit.MaxHp - before[i]);
            }
        }
        else
        {
            armyOrderStacks[(int)kind]++;
        }

        ArmyOrderDefinition definition = Content.GetArmyOrder(kind);
        IsArmyOrderChoiceOpen = false;
        armyOrderChoices.Clear();
        SetNotice("军令生效：" + (definition != null ? definition.displayName : kind.ToString()) +
                  "（已叠 " + GetArmyOrderStacks(kind) + " 层）");
        if (PauseMenuController.Instance != null)
            PauseMenuController.Instance.ReapplyPauseState();
        return true;
    }

    public bool IsCooldown(HeroKind kind)
    {
        return GetCooldownRemaining(kind) > 0.01f;
    }

    public string GetCooldownLabel(HeroKind kind)
    {
        return "冷却 " + GetCooldownRemaining(kind).ToString("0.0") + "秒";
    }

    // ---------------------------------------------------------------------
    // Army orders: temporary, stackable modifiers for the current run.
    // ---------------------------------------------------------------------

    public int GetArmyOrderStacks(ArmyOrderKind kind)
    {
        return armyOrderStacks[(int)kind];
    }

    public int GetDeployCost(HeroKind kind)
    {
        HeroDefinition def = Content != null ? Content.GetHero(kind) : null;
        if (def == null) return 0;
        float multiplier = Mathf.Pow(0.85f, GetArmyOrderStacks(ArmyOrderKind.RecruitDiscount));
        return Mathf.Max(0, Mathf.RoundToInt(def.cost * multiplier));
    }

    public int GetUpgradeCost(HeroKind kind)
    {
        HeroDefinition def = Content != null ? Content.GetHero(kind) : null;
        if (def == null) return 0;
        float multiplier = Mathf.Pow(0.85f, GetArmyOrderStacks(ArmyOrderKind.UpgradeDiscount));
        return Mathf.Max(0, Mathf.RoundToInt(def.upgradeCost * multiplier));
    }

    public float GetHeroMaxHp(HeroDefinition definition, int level)
    {
        if (definition == null || definition.maxHp == null || definition.maxHp.Length == 0) return 1f;
        int index = Mathf.Clamp(level, 0, definition.maxHp.Length - 1);
        return definition.maxHp[index] *
               (1f + 0.20f * GetArmyOrderStacks(ArmyOrderKind.MaxHealth));
    }

    public float GetHeroPower(HeroDefinition definition, int level)
    {
        if (definition == null || definition.power == null || definition.power.Length == 0) return 0f;
        int index = Mathf.Clamp(level, 0, definition.power.Length - 1);
        float value = definition.power[index] *
                      (1f + 0.15f * GetArmyOrderStacks(ArmyOrderKind.AllAttack));
        if (definition.role == HeroRole.Melee)
            value *= 1f + 0.25f * GetArmyOrderStacks(ArmyOrderKind.MeleeAttack);
        else if (definition.kind == HeroKind.Archer)
            value *= 1f + 0.25f * GetArmyOrderStacks(ArmyOrderKind.ArcherAttack);
        else if (definition.kind == HeroKind.Mage)
            value *= 1f + 0.25f * GetArmyOrderStacks(ArmyOrderKind.MageAttack);
        else if (definition.role == HeroRole.Healer)
            value *= 1f + 0.30f * GetArmyOrderStacks(ArmyOrderKind.HealBonus);
        return value;
    }

    public float GetHeroAttackInterval(HeroDefinition definition, int level)
    {
        if (definition == null || definition.interval == null || definition.interval.Length == 0) return 1f;
        int index = Mathf.Clamp(level, 0, definition.interval.Length - 1);
        float haste = 1f + 0.10f * GetArmyOrderStacks(ArmyOrderKind.AttackSpeed);
        return definition.interval[index] / Mathf.Max(0.1f, haste);
    }

    public int GetBountyAmount(int baseBounty)
    {
        return Mathf.Max(0, Mathf.RoundToInt(baseBounty *
            (1f + 0.20f * GetArmyOrderStacks(ArmyOrderKind.BountyBonus))));
    }

    public int GetSalaryAmount()
    {
        if (Content == null) return 0;
        return Mathf.Max(0, Content.salaryAmount) +
               5 * GetArmyOrderStacks(ArmyOrderKind.SalaryBonus);
    }

    public float GetSkillPowerMultiplier()
    {
        return 1f + 0.25f * GetArmyOrderStacks(ArmyOrderKind.SkillPower);
    }

    public float GetEnemyVulnerabilityMultiplier()
    {
        return 1f + 0.08f * GetArmyOrderStacks(ArmyOrderKind.EnemyVulnerability);
    }

    public float GetEndlessHealthMultiplier(int waveNumber)
    {
        if (Content == null || !IsEndless || waveNumber <= TotalWaves) return 1f;
        return 1f + Mathf.Max(0f, Content.endlessHealthGrowthPerWave) * (waveNumber - TotalWaves);
    }

    public float GetEndlessAttackMultiplier(int waveNumber)
    {
        if (Content == null || !IsEndless || waveNumber <= TotalWaves) return 1f;
        return 1f + Mathf.Max(0f, Content.endlessAttackGrowthPerWave) * (waveNumber - TotalWaves);
    }

    public float GetEndlessSpeedMultiplier(int waveNumber)
    {
        if (Content == null || !IsEndless || waveNumber <= TotalWaves) return 1f;
        int every = Mathf.Max(1, Content.endlessSpeedGrowthEveryWaves);
        int steps = (waveNumber - TotalWaves) / every;
        return 1f + Mathf.Max(0f, Content.endlessSpeedGrowthPerWave) * steps;
    }

    public bool CanDeploy(HeroKind kind)
    {
        HeroDefinition def = Content != null ? Content.GetHero(kind) : null;
        return def != null && GetUnit(kind) == null && !IsRosterFull &&
               !IsCooldown(kind) && Money >= GetDeployCost(kind);
    }

    public void SetNotice(string text)
    {
        LastNotice = text ?? string.Empty;
        LastNoticeUnscaledTime = Time.unscaledTime;
    }

    private bool CanAct()
    {
        if (IsArmyOrderChoiceOpen) return false;
        if (GameManager.Instance != null && !GameManager.Instance.IsPlaying) return false;
        if (PauseMenuController.IsPaused) return false;
        return true;
    }

    private void Update()
    {
        if (Content == null) return;

        bool playing = GameManager.Instance == null || GameManager.Instance.IsPlaying;
        if (playing && IsArmyOrderChoiceOpen)
        {
            UpdateRangeRing();
            UpdatePriorityTargetRings();
            UpdateMapHover();
            return;
        }
        if (playing && PauseMenuController.IsPaused)
        {
            // 暂停不保留半完成的部署，避免恢复后把旧候选误认为当前选择。
            CancelPendingPlacement(false);
            CancelSkillTargeting(false);
        }
        else if (playing)
        {
            float dt = Time.deltaTime;
            if (dt > 0f)
                UpdateBattle(dt);
        }
        else
        {
            CancelPendingPlacement(false);
            CancelSkillTargeting(false);
        }

        UpdateRangeRing();
        UpdatePriorityTargetRings();
        UpdateMapHover();
    }

    private void UpdateBattle(float dt)
    {
        if (ResultResolved)
        {
            CancelSkillTargeting(false);
            return;
        }

        salaryTimer += dt;
        while (Content.salaryInterval > 0.01f && salaryTimer >= Content.salaryInterval)
        {
            salaryTimer -= Content.salaryInterval;
            int salary = GetSalaryAmount();
            Money += salary;
            TotalIncome += salary;
        }

        if (phase == BattlePhase.Preparing)
        {
            HealDuringPreparation(dt);
            phaseTimer -= dt;
            if (phaseTimer <= 0f)
            {
                phaseTimer = 0f;
                StartWave(currentWaveNumber);
            }
        }
        else
        {
            SpawnDueEnemies();

            bool allSpawned = nextSpawnIndex >= spawnOrders.Count;
            if (allSpawned && CountAliveEnemies() == 0)
                CompleteWave();
        }

        if (!CanAct()) return;
        HandleMapInput();
    }

    private void HandleMapInput()
    {
        if (ArmedSkill != BattleSkillKind.None &&
            (Input.GetMouseButtonDown(1) || Input.GetKeyDown(KeyCode.Escape)))
        {
            CancelSkillTargeting(true);
            return;
        }

        if (!Input.GetMouseButtonDown(0)) return;
        if (UnityEngine.EventSystems.EventSystem.current != null &&
            UnityEngine.EventSystems.EventSystem.current.IsPointerOverGameObject())
            return;

        ProcessWorldClick(Input.mousePosition);
    }

    /// <summary>
    /// 处理一次场景左键点击。独立成方法，便于实机输入与自动验证共用同一套
    /// 选人、选目标、部署三条路径。
    /// </summary>
    public bool ProcessWorldClick(Vector2 screenPosition)
    {
        if (!CanAct()) return false;
        if (battleCamera == null) battleCamera = Camera.main;
        if (battleCamera == null) return false;

        if (ArmedSkill != BattleSkillKind.None)
        {
            Vector3 groundPoint;
            if (!TryScreenPointToGround(screenPosition, out groundPoint)) return false;
            return TryCastArmedSkillAt(groundPoint);
        }

        Ray ray = battleCamera.ScreenPointToRay(screenPosition);
        RaycastHit enemyHit;
        if (Physics.Raycast(ray, out enemyHit, 1000f, enemyMask))
        {
            Enemy clickedEnemy = enemyHit.collider.GetComponentInParent<Enemy>();
            if (clickedEnemy != null && clickedEnemy.IsAlive && SelectedHero != null && SelectedHero.IsAlive)
            {
                if (SupportsPriorityTarget(SelectedHero.Definition.kind))
                    SetPriorityTarget(SelectedHero, clickedEnemy);
                else
                    SetNotice("只有射手和法师可以指定优先目标");
                return true;
            }
        }

        RaycastHit hit;
        if (!Physics.Raycast(ray, out hit, 1000f, mapCubeMask)) return false;

        MapCube cube = hit.collider.GetComponentInParent<MapCube>();
        if (cube == null) return false;

        if (cube.heroUnit != null && cube.heroUnit.IsAlive)
        {
            SelectHero(cube.heroUnit);
            return true;
        }

        if (ArmedKind.HasValue)
        {
            BeginPlacement(cube);
            return true;
        }

        ClearSelection();
        return true;
    }

    private void HealDuringPreparation(float dt)
    {
        float fraction = Mathf.Max(0f, Content.prepHealPerSecond) * dt;
        if (fraction <= 0f) return;
        for (int i = 0; i < units.Length; i++)
        {
            HeroUnit unit = units[i];
            if (unit == null || !unit.IsAlive) continue;
            unit.ReceiveHeal(unit.MaxHp * fraction);
        }
    }

    /// <summary>
    /// 玩家主动结束准备阶段：立刻开始当前波次，并领取按剩余时间折算的军饷。
    /// 自动倒计时仍沿用 UpdateBattle 的原路径，两者都进入 StartWave。
    /// </summary>
    public bool TryStartWaveEarly()
    {
        if (Content == null || ResultResolved || phase != BattlePhase.Preparing || !CanAct())
            return false;

        int bonus = GetEarlyStartBonus();
        if (bonus > 0)
        {
            Money += bonus;
            TotalIncome += bonus;
        }
        StartWave(currentWaveNumber);
        SetNotice("提前开战" + (bonus > 0 ? " · 奖励 +" + bonus + " 军饷" : string.Empty));
        return true;
    }

    public static string GetSkillDisplayName(BattleSkillKind kind)
    {
        if (kind == BattleSkillKind.FireOil) return "火油";
        if (kind == BattleSkillKind.Rockfall) return "落石";
        return string.Empty;
    }

    public int GetSkillCost(BattleSkillKind kind)
    {
        if (Content == null) return 0;
        if (kind == BattleSkillKind.FireOil) return Mathf.Max(0, Content.fireOilCost);
        if (kind == BattleSkillKind.Rockfall) return Mathf.Max(0, Content.rockfallCost);
        return 0;
    }

    public bool CanUseFireOil()
    {
        return Content != null && !ResultResolved && phase == BattlePhase.Fighting && CanAct() &&
               fireOilUsesThisWave < Mathf.Max(0, Content.fireOilUsesPerWave) &&
               Money >= Mathf.Max(0, Content.fireOilCost);
    }

    public bool CanUseRockfall()
    {
        return Content != null && !ResultResolved && phase == BattlePhase.Fighting && CanAct() &&
               rockfallUsesThisBattle < Mathf.Max(0, Content.rockfallUsesPerBattle) &&
               Money >= Mathf.Max(0, Content.rockfallCost);
    }

    /// <summary>进入/退出技能瞄准。再次点击同一技能即取消，不提前扣军饷也不消耗次数。</summary>
    public bool TryArmSkill(BattleSkillKind kind)
    {
        if (Content == null || ResultResolved || !CanAct()) return false;
        if (kind == BattleSkillKind.None)
        {
            CancelSkillTargeting(false);
            return true;
        }
        if (ArmedSkill == kind)
        {
            CancelSkillTargeting(true);
            return false;
        }

        string reason;
        if (!CanArmSkill(kind, out reason))
        {
            SetNotice(reason);
            return false;
        }

        CancelPendingPlacement(false);
        ArmedKind = null;
        SelectedHero = null;
        ArmedSkill = kind;
        HasSkillPreview = false;
        SetNotice(GetSkillDisplayName(kind) + "已备好，点击任意地面释放 · 右键或 Esc 取消");
        return true;
    }

    private bool CanArmSkill(BattleSkillKind kind, out string reason)
    {
        reason = string.Empty;
        if (Content == null || ResultResolved || !CanAct())
        {
            reason = "当前无法使用战术技能";
            return false;
        }
        if (phase != BattlePhase.Fighting)
        {
            reason = "开战后才能使用" + GetSkillDisplayName(kind);
            return false;
        }
        if (kind == BattleSkillKind.FireOil)
        {
            if (Content.fireOilUsesPerWave <= 0 || FireOilUsesRemaining <= 0)
            {
                reason = "本波火油已用完";
                return false;
            }
            if (Money < Content.fireOilCost)
            {
                reason = "军饷不足 · 火油需要 ¥" + Content.fireOilCost;
                return false;
            }
            return true;
        }
        if (kind == BattleSkillKind.Rockfall)
        {
            if (Content.rockfallUsesPerBattle <= 0 || RockfallUsesRemaining <= 0)
            {
                reason = "落石本场已用完";
                return false;
            }
            if (Money < Content.rockfallCost)
            {
                reason = "军饷不足 · 落石需要 ¥" + Content.rockfallCost;
                return false;
            }
            return true;
        }
        reason = "未知技能";
        return false;
    }

    public bool CancelSkillTargeting(bool announce = true)
    {
        if (ArmedSkill == BattleSkillKind.None) return false;
        BattleSkillKind previous = ArmedSkill;
        ArmedSkill = BattleSkillKind.None;
        HasSkillPreview = false;
        if (announce)
            SetNotice("已取消" + GetSkillDisplayName(previous) + "，未消耗军饷");
        return true;
    }

    /// <summary>鼠标屏幕坐标投影到地图地面（y 接近 0 的水平面）。</summary>
    public bool TryScreenPointToGround(Vector2 screenPosition, out Vector3 point)
    {
        if (battleCamera == null) battleCamera = Camera.main;
        if (battleCamera == null)
        {
            point = Vector3.zero;
            return false;
        }
        Ray ray = battleCamera.ScreenPointToRay(screenPosition);
        Plane ground = new Plane(Vector3.up, new Vector3(0f, 0.04f, 0f));
        float distance;
        if (ground.Raycast(ray, out distance) && distance >= 0f)
        {
            point = ray.GetPoint(distance);
            return true;
        }
        point = Vector3.zero;
        return false;
    }

    /// <summary>
    /// 在已瞄准的状态下，把当前技能释放到指定地面坐标。只有这里才扣军饷和次数；
    /// 取消、点击 UI 或没选落点都不会减少资源。
    /// </summary>
    public bool TryCastArmedSkillAt(Vector3 groundPoint)
    {
        if (ArmedSkill == BattleSkillKind.None || Content == null || ResultResolved || !CanAct())
            return false;

        BattleSkillKind kind = ArmedSkill;
        if (kind == BattleSkillKind.FireOil)
        {
            if (!CanUseFireOil())
            {
                string reason;
                CanArmSkill(kind, out reason);
                CancelSkillTargeting(false);
                SetNotice(reason);
                return false;
            }

            int cost = Mathf.Max(0, Content.fireOilCost);
            Money -= cost;
            fireOilUsesThisWave++;
            CancelSkillTargeting(false);
            CastFireOil(groundPoint);
            return true;
        }

        if (kind == BattleSkillKind.Rockfall)
        {
            if (!CanUseRockfall())
            {
                string reason;
                CanArmSkill(kind, out reason);
                CancelSkillTargeting(false);
                SetNotice(reason);
                return false;
            }

            int cost = Mathf.Max(0, Content.rockfallCost);
            Money -= cost;
            rockfallUsesThisBattle++;
            CancelSkillTargeting(false);
            CastRockfall(groundPoint);
            return true;
        }

        return false;
    }

    private void CastFireOil(Vector3 point)
    {
        int hits = 0;
        float power = GetSkillPowerMultiplier();
        List<Enemy> snapshot = new List<Enemy>(Enemy.All);
        for (int i = 0; i < snapshot.Count; i++)
        {
            Enemy enemy = snapshot[i];
            if (enemy == null || !enemy.IsAlive) continue;
            if (FlatDistance(point, enemy.transform.position) > Content.fireOilRadius) continue;
            hits++;
            enemy.TakeDamage(Content.fireOilDamage * power, DamageType.Magical);
            if (enemy.IsAlive)
                enemy.ApplyBurn(Content.fireOilBurnDamagePerSecond * power, Content.fireOilBurnDuration);
        }
        SpawnFireOilFx(point);
        SetNotice(hits > 0
            ? "火油命中 " + hits + " 名敌人 · 灼烧 " + Content.fireOilBurnDuration.ToString("0.#") + " 秒"
            : "火油落空 · 本波次数已消耗");
    }

    private void CastRockfall(Vector3 point)
    {
        int hits = 0;
        float power = GetSkillPowerMultiplier();
        List<Enemy> snapshot = new List<Enemy>(Enemy.All);
        for (int i = 0; i < snapshot.Count; i++)
        {
            Enemy enemy = snapshot[i];
            if (enemy == null || !enemy.IsAlive) continue;
            if (FlatDistance(point, enemy.transform.position) > Content.rockfallRadius) continue;
            hits++;
            enemy.TakeDamage(Content.rockfallDamage * power, DamageType.Physical);
            if (enemy.IsAlive)
                enemy.ApplyStun(Content.rockfallStunSeconds);
        }
        SpawnRockfallFx(point);
        SetNotice(hits > 0
            ? "落石命中 " + hits + " 名敌人 · 眩晕 " + Content.rockfallStunSeconds.ToString("0.#") + " 秒"
            : "落石落空 · 本场次数已消耗");
    }

    private void StartWave(int waveNumber)
    {
        if (Content.WaveList == null || waveNumber < 1 || Content.WaveList.Length == 0)
        {
            CompleteVictory();
            return;
        }

        WaveDefinition wave;
        if (waveNumber <= Content.WaveList.Length)
        {
            wave = Content.WaveList[waveNumber - 1];
        }
        else if (IsEndless)
        {
            // Endless keeps the final wave's composition and grows it numerically.
            wave = Content.WaveList[Content.WaveList.Length - 1];
        }
        else
        {
            CompleteVictory();
            return;
        }
        spawnOrders.Clear();
        fireOilUsesThisWave = 0;
        CancelSkillTargeting(false);
        float t = 0f;
        if (wave != null && wave.groups != null)
        {
            for (int g = 0; g < wave.groups.Length; g++)
            {
                WaveGroupDefinition group = wave.groups[g];
                if (group == null || group.count <= 0) continue;
                for (int c = 0; c < group.count; c++)
                {
                    spawnOrders.Add(new SpawnOrder { time = t, kind = group.enemy });
                    t += Mathf.Max(0.05f, group.interval);
                }
                t += 1f;
            }
        }

        phase = BattlePhase.Fighting;
        phaseTimer = 0f;
        waveStartTime = Time.time;
        nextSpawnIndex = 0;
        if (IsEndless && waveNumber > BestEndlessWave)
        {
            BestEndlessWave = waveNumber;
            CampaignProgress.RecordEndlessWave(waveNumber);
        }
        SetNotice("第 " + waveNumber + " 波来袭");
    }

    private void SpawnDueEnemies()
    {
        float elapsed = Time.time - waveStartTime;
        while (nextSpawnIndex < spawnOrders.Count && elapsed >= spawnOrders[nextSpawnIndex].time)
        {
            EnemyKind kind = spawnOrders[nextSpawnIndex].kind;
            nextSpawnIndex++;
            if (Content == null) continue;
            EnemyDefinition def = Content.GetEnemy(kind);
            if (def == null || def.prefab == null) continue;

            Vector3 pos = SpawnPoint;
            GameObject go = Instantiate(def.prefab, pos, Quaternion.identity, enemiesRoot);
            Enemy enemy = go.GetComponent<Enemy>();
            if (enemy == null) enemy = go.AddComponent<Enemy>();
            enemy.Configure(def, Difficulty, 0,
                GetEndlessHealthMultiplier(currentWaveNumber),
                GetEndlessAttackMultiplier(currentWaveNumber),
                GetEndlessSpeedMultiplier(currentWaveNumber));
            TotalSpawnedEnemyCount++;
        }
    }

    /// <summary>
    /// Boss reinforcements appear around the boss at its current route position
    /// and continue along the remaining waypoints. They are ordinary Enemy
    /// instances, so kills, bounties, leaks and wave-clear checks stay in sync.
    /// </summary>
    public int SpawnBossReinforcements(EnemyKind kind, Vector3 center, int count, int startingWaypoint)
    {
        if (Content == null || count <= 0) return 0;
        EnemyDefinition def = Content.GetEnemy(kind);
        if (def == null || def.prefab == null) return 0;

        int spawned = 0;
        for (int i = 0; i < count; i++)
        {
            float angle = (22f + i * (360f / count)) * Mathf.Deg2Rad;
            float ring = 0.95f + (i % 2) * 0.35f;
            Vector3 pos = center + new Vector3(Mathf.Cos(angle) * ring, 0f, Mathf.Sin(angle) * ring);
            GameObject go = Instantiate(def.prefab, pos, Quaternion.identity, enemiesRoot);
            Enemy enemy = go.GetComponent<Enemy>();
            if (enemy == null) enemy = go.AddComponent<Enemy>();
            enemy.Configure(def, Difficulty, startingWaypoint,
                GetEndlessHealthMultiplier(currentWaveNumber),
                GetEndlessAttackMultiplier(currentWaveNumber),
                GetEndlessSpeedMultiplier(currentWaveNumber));
            TotalSpawnedEnemyCount++;
            spawned++;
        }
        return spawned;
    }

    private void CompleteWave()
    {
        WavesCleared = currentWaveNumber;
        spawnOrders.Clear();
        nextSpawnIndex = 0;
        CancelSkillTargeting(false);

        if (!IsEndless && WavesCleared >= TotalWaves)
        {
            CompleteVictory();
            return;
        }

        currentWaveNumber++;
        phase = BattlePhase.Preparing;
        phaseTimer = Content.prepDuration;
        int supply = 25 * GetArmyOrderStacks(ArmyOrderKind.WaveSupply);
        if (supply > 0)
        {
            Money += supply;
            TotalIncome += supply;
        }
        SetNotice("第 " + WavesCleared + " 波已清剿，准备下一波");
        if (ShouldOfferArmyOrderAfterWave())
            OpenArmyOrderChoice();
    }

    private void CompleteVictory()
    {
        if (ResultResolved) return;
        ResultResolved = true;
        Victory = true;
        CancelSkillTargeting(false);
        WavesCleared = TotalWaves;
        SetNotice("全部敌潮已击退");
        if (Content != null && Difficulty != null)
            CampaignProgress.RecordVictory(Difficulty.tier);
        if (GameManager.Instance != null)
            GameManager.Instance.Win();
    }

    private void CompleteDefeat()
    {
        if (ResultResolved) return;
        ResultResolved = true;
        Victory = false;
        CancelSkillTargeting(false);
        SetNotice(IsEndless
            ? "防线失守 · 无尽最高 " + BestEndlessWave + " 波"
            : "漏怪超过上限，防线失守");
        if (GameManager.Instance != null)
            GameManager.Instance.Fail();
    }

    // ---------------------------------------------------------------------
    // Hero selection, deployment, upgrade and retreat
    // ---------------------------------------------------------------------

    public void OnHeroCardClicked(HeroKind kind)
    {
        if (Content == null || !CanAct()) return;

        HeroDefinition def = Content.GetHero(kind);
        if (def == null) return;
        CancelSkillTargeting(false);

        HeroKind? active = ArmedKind;
        HeroUnit activeUnit = SelectedHero;
        if ((active.HasValue && active.Value == kind) ||
            (activeUnit != null && activeUnit.Definition.kind == kind && activeUnit.IsAlive))
        {
            ClearSelection();
            return;
        }

        HeroUnit existing = GetUnit(kind);
        if (existing != null)
        {
            SelectHero(existing);
            return;
        }

        if (IsRosterFull)
        {
            SetNotice("最多上阵 " + MaxDeployedHeroes + " 位英雄，先点场上英雄并按“退下”换人");
            return;
        }

        float cooldown = GetCooldownRemaining(kind);
        if (cooldown > 0.01f)
        {
            SetNotice(def.displayName + "冷却中，" + cooldown.ToString("0.0") + " 秒后可再部署");
            return;
        }

        int deployCost = GetDeployCost(kind);
        if (Money < deployCost)
        {
            SetNotice("军饷不足，还差 ¥" + (deployCost - Money));
            return;
        }

        CancelPendingPlacement(false);
        ArmedKind = kind;
        SelectedHero = null;
        SetNotice("已选择 " + def.displayName + "，请点击可部署地块");
    }

    public void SelectHero(HeroUnit unit)
    {
        if (unit == null || !unit.IsAlive) return;
        CancelPendingPlacement(false);
        CancelSkillTargeting(false);
        ArmedKind = null;
        SelectedHero = unit;
    }

    public void ClearSelection()
    {
        CancelPendingPlacement(false);
        CancelSkillTargeting(false);
        ArmedKind = null;
        SelectedHero = null;
    }

    /// <summary>
    /// 选好地块后的第一步：只校验并显示确认按钮，不扣钱也不生成单位。
    /// 真正部署由 ConfirmPendingPlacement / TryDeploy 完成。
    /// </summary>
    public bool BeginPlacement(MapCube cube)
    {
        if (Content == null || !CanAct() || cube == null || !ArmedKind.HasValue) return false;
        if (!ValidatePlacement(ArmedKind.Value, cube)) return false;
        if (PendingCube == cube) return true;

        if (PendingCube != null) PendingCube.SetPendingPlacement(false);
        PendingCube = cube;
        cube.SetPendingPlacement(true);
        SelectedHero = null;
        SetNotice("已选好位置，点击 ✓ 确认部署，或点击 × 取消");
        return true;
    }

    public bool ConfirmPendingPlacement()
    {
        if (PendingCube == null || !ArmedKind.HasValue || !CanAct()) return false;
        HeroKind kind = ArmedKind.Value;
        MapCube cube = PendingCube;
        if (!ValidatePlacement(kind, cube))
        {
            CancelPendingPlacement(false);
            return false;
        }
        return TryDeploy(kind, cube);
    }

    public bool CancelPendingPlacement(bool announce = true)
    {
        if (PendingCube == null) return false;
        MapCube cube = PendingCube;
        PendingCube = null;
        cube.SetPendingPlacement(false);
        if (announce && Content != null && ArmedKind.HasValue)
        {
            HeroDefinition def = Content.GetHero(ArmedKind.Value);
            if (def != null) SetNotice("已取消部署 " + def.displayName + "，可重新选择地块");
        }
        return true;
    }

    private bool ValidatePlacement(HeroKind kind, MapCube cube)
    {
        if (Content == null || cube == null) return false;
        HeroDefinition def = Content.GetHero(kind);
        if (def == null || def.prefab == null) return false;

        HeroUnit existing = GetUnit(kind);
        if (existing != null)
        {
            SetNotice(def.displayName + "已经在场，每位英雄同时只能部署一个");
            return false;
        }

        if (IsRosterFull)
        {
            SetNotice("最多上阵 " + MaxDeployedHeroes + " 位英雄，先点场上英雄并按“退下”换人");
            return false;
        }

        float cooldown = GetCooldownRemaining(kind);
        if (cooldown > 0.01f)
        {
            SetNotice(def.displayName + "冷却中，" + cooldown.ToString("0.0") + " 秒后可再部署");
            return false;
        }

        int deployCost = GetDeployCost(kind);
        if (Money < deployCost)
        {
            SetNotice("军饷不足，还差 ¥" + (deployCost - Money));
            return false;
        }

        if (cube.heroUnit != null && cube.heroUnit.IsAlive)
        {
            SetNotice("这块地已经站了一位英雄");
            return false;
        }

        if (!def.CanStandOn(cube.slot))
        {
            if (cube.slot == MapCubeSlot.StoneRoad)
                SetNotice("石路只允许近战英雄；远程英雄和奶妈不能站这里");
            else if (cube.slot == MapCubeSlot.TowerWall)
                SetNotice("塔楼与城墙只允许远程英雄和奶妈；近战英雄不能站这里");
            else
                SetNotice("这块地无法部署这位英雄");
            return false;
        }

        return true;
    }

    public bool TryDeploy(HeroKind kind, MapCube cube)
    {
        if (Content == null || !CanAct() || cube == null) return false;
        if (!ValidatePlacement(kind, cube)) return false;
        HeroDefinition def = Content.GetHero(kind);

        CancelPendingPlacement(false);
        Vector3 pos = cube.transform.position;
        GameObject go = Instantiate(def.prefab, pos, Quaternion.identity, unitsRoot);
        HeroUnit unit = go.GetComponent<HeroUnit>();
        if (unit == null) unit = go.AddComponent<HeroUnit>();
        int startLevel = rosterUpgraded[(int)kind] ? 1 : 0;
        int deployCost = GetDeployCost(kind);
        unit.Setup(def, this, cube, startLevel, deployCost);
        if (startLevel > 0) unit.AddInvestedCost(GetUpgradeCost(kind));

        units[(int)kind] = unit;
        cube.heroUnit = unit;
        Money -= deployCost;
        ArmedKind = null;
        SelectedHero = unit;
        SetNotice("已部署 " + def.displayName);
        return true;
    }

    public bool TryUpgradeSelected()
    {
        if (Content == null || !CanAct()) return false;
        HeroUnit unit = SelectedHero;
        if (unit == null || !unit.IsAlive) return false;
        HeroDefinition def = unit.Definition;
        if (unit.IsMaxLevel)
        {
            SetNotice(def.displayName + "已经升到最高级");
            return false;
        }
        int upgradeCost = GetUpgradeCost(def.kind);
        if (Money < upgradeCost)
        {
            SetNotice("军饷不足，还差 ¥" + (upgradeCost - Money));
            return false;
        }

        Money -= upgradeCost;
        unit.ApplyUpgrade(upgradeCost);
        rosterUpgraded[(int)def.kind] = true;
        SetNotice(def.displayName + "已升级并永久保留在本局");
        return true;
    }

    public bool TryRetreatSelected()
    {
        if (Content == null || !CanAct()) return false;
        HeroUnit unit = SelectedHero;
        if (unit == null || !unit.IsAlive) return false;
        unit.Retreat();
        return true;
    }

    public int GetRefund(HeroUnit unit)
    {
        if (unit == null || Content == null) return 0;
        return Mathf.RoundToInt(unit.InvestedCost * Mathf.Clamp01(Content.retreatRefundPercent / 100f));
    }

    public void NotifyHeroDied(HeroUnit unit)
    {
        RemoveUnit(unit, unit != null ? unit.Definition.deathCooldown : 0f);
        if (unit != null && unit.Definition != null)
            SetNotice(unit.Definition.displayName + "阵亡，等待 " + unit.Definition.deathCooldown.ToString("0.#") + " 秒");
    }

    public void NotifyHeroRetreated(HeroUnit unit)
    {
        if (unit == null || unit.Definition == null) return;
        int refund = GetRefund(unit);
        Money += refund;
        RemoveUnit(unit, Content.retreatCooldown);
        SetNotice("已退下 " + unit.Definition.displayName + "，返还 ¥" + refund);
    }

    private void RemoveUnit(HeroUnit unit, float cooldown)
    {
        if (unit == null) return;
        int k = (int)unit.Definition.kind;
        if (units[k] == unit) units[k] = null;
        priorityTargets[k] = null;
        priorityLockEnteredRange[k] = false;
        heroReadyAt[k] = Time.time + Mathf.Max(0f, cooldown);
        if (unit.Host != null && unit.Host.heroUnit == unit) unit.Host.heroUnit = null;
        if (SelectedHero == unit) SelectedHero = null;
    }

    // ---------------------------------------------------------------------
    // Combat queries used by HeroUnit, Enemy and HeroHud
    // ---------------------------------------------------------------------

    public static float FlatDistance(Vector3 a, Vector3 b)
    {
        float dx = a.x - b.x;
        float dz = a.z - b.z;
        return Mathf.Sqrt(dx * dx + dz * dz);
    }

    /// <summary>
    /// Extra reach granted to a ranged hero on a tower wall so the range always clears
    /// the path below with a small, readable buffer.
    /// </summary>
    public const float HighGroundRangeMargin = 1.5f;

    public bool IsTowerWallRanged(HeroKind kind, MapCube host)
    {
        return host != null && host.slot == MapCubeSlot.TowerWall &&
               (kind == HeroKind.Archer || kind == HeroKind.Mage);
    }

    /// <summary>Closest point on the road polyline, in the horizontal plane.</summary>
    public Vector3 GetNearestPathPoint(Vector3 worldPoint)
    {
        Transform[] path = Waypoints.positions;
        if (path == null || path.Length == 0) return worldPoint;

        Vector3 best = path[0] != null ? path[0].position : worldPoint;
        if (path.Length == 1) return best;

        float bestSquared = float.MaxValue;
        for (int i = 0; i < path.Length - 1; i++)
        {
            if (path[i] == null || path[i + 1] == null) continue;
            Vector3 a = path[i].position;
            Vector3 b = path[i + 1].position;
            float dx = b.x - a.x;
            float dz = b.z - a.z;
            float lengthSquared = dx * dx + dz * dz;
            float t = lengthSquared > 0.000001f
                ? Mathf.Clamp01(((worldPoint.x - a.x) * dx + (worldPoint.z - a.z) * dz) / lengthSquared)
                : 0f;
            Vector3 candidate = new Vector3(
                a.x + dx * t,
                Mathf.Lerp(a.y, b.y, t),
                a.z + dz * t);
            float ex = worldPoint.x - candidate.x;
            float ez = worldPoint.z - candidate.z;
            float squared = ex * ex + ez * ez;
            if (squared < bestSquared)
            {
                bestSquared = squared;
                best = candidate;
            }
        }
        return best;
    }

    public float GetNearestPathDistance(Vector3 worldPoint)
    {
        return FlatDistance(worldPoint, GetNearestPathPoint(worldPoint));
    }

    /// <summary>
    /// Effective horizontal attack range for a hero standing on a host tile.
    /// Only archers and mages on tower walls receive the high-ground extension;
    /// healers keep their normal support radius.
    /// </summary>
    public float GetEffectiveRange(HeroDefinition definition, int level, MapCube host)
    {
        if (definition == null || definition.range == null || definition.range.Length == 0) return 0f;
        int index = Mathf.Clamp(level, 0, definition.range.Length - 1);
        float range = definition.range[index];
        if (IsTowerWallRanged(definition.kind, host))
        {
            float pathDistance = GetNearestPathDistance(host.transform.position);
            range += Mathf.Max(0f, pathDistance + HighGroundRangeMargin - definition.range[0]);
        }
        return range * (1f + 0.10f * GetArmyOrderStacks(ArmyOrderKind.Range));
    }

    private Vector3 RangeRingCenter(Vector3 worldPoint, MapCube host)
    {
        if (host != null && host.slot == MapCubeSlot.TowerWall)
            worldPoint.y = GetNearestPathPoint(worldPoint).y;
        return worldPoint + Vector3.up * 0.12f;
    }

    public bool IsInRange(HeroUnit hero, Enemy enemy, float range)
    {
        if (hero == null || enemy == null) return false;
        return FlatDistance(hero.transform.position, enemy.transform.position) <= range;
    }

    public List<Enemy> GetLivingEnemies()
    {
        List<Enemy> result = new List<Enemy>();
        IReadOnlyList<Enemy> all = Enemy.All;
        for (int i = 0; i < all.Count; i++)
        {
            Enemy e = all[i];
            if (e != null && e.IsAlive) result.Add(e);
        }
        return result;
    }

    /// <summary>只有射手和法师支持手动指定优先目标。</summary>
    public static bool SupportsPriorityTarget(HeroKind kind)
    {
        return kind == HeroKind.Archer || kind == HeroKind.Mage;
    }

    private Enemy GetPriorityTargetInternal(HeroKind kind)
    {
        if (!SupportsPriorityTarget(kind)) return null;
        Enemy locked = priorityTargets[(int)kind];
        if (locked == null || !locked.IsAlive)
        {
            priorityTargets[(int)kind] = null;
            priorityLockEnteredRange[(int)kind] = false;
            return null;
        }
        return locked;
    }

    /// <summary>
    /// 当前仍有效的指定目标。把目标路线按射程分成三段：
    /// B 段（起点到射程入口）和 A 段（射程内）保持锁定；
    /// C 段（从射程出口到终点）在离开射程的瞬间自动解除。
    /// </summary>
    public Enemy GetPriorityTarget(HeroUnit hero)
    {
        if (hero == null || hero.Definition == null) return null;
        int kindIndex = (int)hero.Definition.kind;
        Enemy locked = GetPriorityTargetInternal(hero.Definition.kind);
        if (locked == null) return null;

        if (IsInRange(hero, locked, hero.CurrentRange))
        {
            priorityLockEnteredRange[kindIndex] = true;
            return locked;
        }

        // Still in B: the target has not reached the range boundary yet.
        // Keep watching it instead of silently picking another enemy.
        if (!priorityLockEnteredRange[kindIndex])
            return locked;

        // Entered A and is now in C: it has left the range for good on this route.
        priorityTargets[kindIndex] = null;
        priorityLockEnteredRange[kindIndex] = false;
        SetNotice(hero.Definition.displayName + "的优先目标已走出射程，恢复自动索敌");
        return null;
    }

    /// <summary>
    /// 给一位射手或法师指定优先目标。目标在射程内或在 B 段（尚未进入射程）时可以锁定；
    /// 已经走过射程的 C 段目标不再接受锁定。目标死亡、离场、走出射程，
    /// 或英雄退下/阵亡时自动解除，然后恢复正常索敌。
    /// </summary>
    public bool SetPriorityTarget(HeroUnit hero, Enemy enemy)
    {
        if (hero == null || !hero.IsAlive || hero.Definition == null) return false;
        if (!SupportsPriorityTarget(hero.Definition.kind)) return false;
        if (enemy == null || !enemy.IsAlive) return false;

        int kindIndex = (int)hero.Definition.kind;
        bool currentlyInRange = IsInRange(hero, enemy, hero.CurrentRange);
        if (!currentlyInRange &&
            !enemy.RemainingPathEntersRange(hero.transform.position, hero.CurrentRange))
        {
            SetNotice(enemy.DisplayName + "已走过射程，无法锁定");
            return false;
        }

        priorityTargets[kindIndex] = enemy;
        priorityLockEnteredRange[kindIndex] = currentlyInRange;
        SetNotice(hero.Definition.displayName + "锁定 " + enemy.DisplayName +
                  (currentlyInRange ? " · 走出射程自动解除" : " · 等待其进入射程"));
        return true;
    }

    public Enemy FindAttackTarget(HeroUnit hero)
    {
        if (hero == null || !hero.IsAlive) return null;
        if (SupportsPriorityTarget(hero.Definition.kind))
        {
            Enemy locked = GetPriorityTarget(hero);
            if (locked != null)
                return IsInRange(hero, locked, hero.CurrentRange) ? locked : null;
        }
        if (hero.Definition.kind == HeroKind.Mage)
            return FindDensestClusterEnemy(hero, hero.CurrentRange);

        Enemy best = null;
        float bestProgress = float.NegativeInfinity;
        IReadOnlyList<Enemy> all = Enemy.All;
        for (int i = 0; i < all.Count; i++)
        {
            Enemy e = all[i];
            if (e == null || !e.IsAlive) continue;
            if (!IsInRange(hero, e, hero.CurrentRange)) continue;
            if (e.RouteProgress > bestProgress)
            {
                bestProgress = e.RouteProgress;
                best = e;
            }
        }
        return best;
    }

    private Enemy FindDensestClusterEnemy(HeroUnit hero, float attackRange)
    {
        float splashRadius = hero.Definition.aoeRadius != null && hero.Definition.aoeRadius.Length > 0
            ? hero.Definition.aoeRadius[Mathf.Clamp(hero.Level, 0, hero.Definition.aoeRadius.Length - 1)]
            : 2f;

        Enemy best = null;
        int bestCount = 0;
        IReadOnlyList<Enemy> all = Enemy.All;
        for (int i = 0; i < all.Count; i++)
        {
            Enemy candidate = all[i];
            if (candidate == null || !candidate.IsAlive) continue;
            if (!IsInRange(hero, candidate, attackRange)) continue;

            int count = 0;
            for (int j = 0; j < all.Count; j++)
            {
                Enemy other = all[j];
                if (other == null || !other.IsAlive) continue;
                if (FlatDistance(candidate.transform.position, other.transform.position) <= splashRadius)
                    count++;
            }

            if (count > bestCount || (count == bestCount && best != null &&
                                      candidate.RouteProgress > best.RouteProgress))
            {
                bestCount = count;
                best = candidate;
            }
        }
        return best;
    }

    public HeroUnit FindHealTarget(HeroUnit healer, float range)
    {
        HeroUnit best = null;
        float lowest = 1f;
        for (int i = 0; i < HeroUnit.All.Count; i++)
        {
            HeroUnit ally = HeroUnit.All[i];
            if (ally == null || !ally.IsAlive) continue;
            if (FlatDistance(healer.transform.position, ally.transform.position) > range) continue;
            if (ally.CurrentHp >= ally.MaxHp - 0.01f) continue;
            if (ally.HealthFraction < lowest)
            {
                lowest = ally.HealthFraction;
                best = ally;
            }
        }
        return best;
    }

    public void DealAreaDamage(Vector3 center, float radius, float damage,
        DamageType damageType = DamageType.Physical)
    {
        List<Enemy> targets = GetLivingEnemies();
        for (int i = 0; i < targets.Count; i++)
        {
            Enemy e = targets[i];
            if (e == null || !e.IsAlive) continue;
            if (FlatDistance(center, e.transform.position) <= radius)
                e.TakeDamage(damage, damageType);
        }
    }

    public Enemy FindBlockingHeroTarget(Vector3 enemyPosition)
    {
        // Called by enemies while choosing between continuing to walk and stopping to fight.
        if (Content == null) return null;
        return null;
    }

    public HeroUnit FindBlockingHero(Vector3 enemyPosition)
    {
        if (Content == null) return null;
        HeroUnit best = null;
        float bestDistance = float.PositiveInfinity;
        for (int i = 0; i < HeroUnit.All.Count; i++)
        {
            HeroUnit hero = HeroUnit.All[i];
            if (hero == null || !hero.IsAlive || !hero.BlocksRoad) continue;
            float d = FlatDistance(enemyPosition, hero.transform.position);
            if (d <= Content.meleeBlockRange && d < bestDistance)
            {
                bestDistance = d;
                best = hero;
            }
        }
        return best;
    }

    public HeroUnit FindRangedAttackTarget(Vector3 enemyPosition, float attackRange)
    {
        HeroUnit best = null;
        float bestDistance = float.PositiveInfinity;
        for (int i = 0; i < HeroUnit.All.Count; i++)
        {
            HeroUnit hero = HeroUnit.All[i];
            if (hero == null || !hero.IsAlive) continue;
            float d = FlatDistance(enemyPosition, hero.transform.position);
            if (d <= attackRange && d < bestDistance)
            {
                bestDistance = d;
                best = hero;
            }
        }
        return best;
    }

    public void NotifyEnemyKilled(Enemy enemy)
    {
        if (enemy == null) return;
        Kills++;
        if (ResultResolved) return;
        int payout = GetBountyAmount(enemy.Bounty);
        Money += payout;
        TotalIncome += payout;
    }

    public void NotifyEnemyLeaked(Enemy enemy)
    {
        if (ResultResolved) return;
        Leaked++;
        if (Leaked > LeakLimit)
        {
            CompleteDefeat();
        }
        else
        {
            SetNotice("漏怪 " + Leaked + " / " + LeakLimit);
        }
    }

    public int CountAliveEnemies()
    {
        int count = 0;
        IReadOnlyList<Enemy> all = Enemy.All;
        for (int i = 0; i < all.Count; i++)
            if (all[i] != null && all[i].IsAlive) count++;
        return count;
    }

    public bool IsSpawningFinished()
    {
        return nextSpawnIndex >= spawnOrders.Count;
    }

    // ---------------------------------------------------------------------
    // Global battle skills: fire oil and rockfall
    // ---------------------------------------------------------------------

    private LineRenderer CreateSkillFxRing(Transform parent, float radius, Color color, float width,
        List<Material> ownedMaterials)
    {
        GameObject ringGo = new GameObject("SkillRing");
        ringGo.transform.SetParent(parent, false);
        LineRenderer ring = ringGo.AddComponent<LineRenderer>();
        ring.useWorldSpace = false;
        ring.loop = true;
        ring.positionCount = 48;
        ring.widthMultiplier = width;
        ring.alignment = LineAlignment.View;
        ring.textureMode = LineTextureMode.Stretch;
        ring.numCornerVertices = 2;
        ring.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        ring.receiveShadows = false;
        Shader shader = rangeRingMaterial != null ? rangeRingMaterial.shader : Shader.Find("Sprites/Default");
        if (shader == null) shader = Shader.Find("Unlit/Color");
        if (shader != null)
        {
            Material material = new Material(shader);
            material.name = "SkillRing (Runtime)";
            ring.material = material;
            ownedMaterials.Add(material);
        }
        ring.startColor = color;
        ring.endColor = new Color(color.r, color.g, color.b, 0.55f);
        for (int i = 0; i < ring.positionCount; i++)
        {
            float angle = i * Mathf.PI * 2f / ring.positionCount;
            ring.SetPosition(i, new Vector3(Mathf.Cos(angle) * radius, 0.12f, Mathf.Sin(angle) * radius));
        }
        return ring;
    }

    private Material CreateSkillFxMaterial(string name, Color color, float emission)
    {
        Shader shader = Shader.Find("Standard");
        if (shader == null) shader = Shader.Find("Sprites/Default");
        if (shader == null) shader = Shader.Find("Unlit/Color");
        if (shader == null) return null;
        Material material = new Material(shader);
        material.name = name + " (Runtime)";
        material.color = color;
        if (material.HasProperty("_Glossiness")) material.SetFloat("_Glossiness", 0.12f);
        if (material.HasProperty("_Color")) material.SetColor("_Color", color);
        if (emission > 0f && material.HasProperty("_EmissionColor"))
        {
            material.EnableKeyword("_EMISSION");
            material.SetColor("_EmissionColor", color * emission);
        }
        return material;
    }

    private void SpawnFireOilFx(Vector3 point)
    {
        GameObject root = new GameObject("FireOilFx");
        root.transform.SetParent(transform, false);
        root.transform.position = point;
        List<Material> materials = new List<Material>();
        LineRenderer ring = CreateSkillFxRing(root.transform, Content.fireOilRadius, FireOilRingColor, 0.16f, materials);
        Material flameMaterial = CreateSkillFxMaterial("FireOilFlame", new Color(1f, 0.33f, 0.05f, 1f), 1.15f);
        if (flameMaterial == null)
        {
            Destroy(root);
            return;
        }
        materials.Add(flameMaterial);

        for (int i = 0; i < 10; i++)
        {
            float angle = i * 137.5f * Mathf.Deg2Rad;
            float distance = Content.fireOilRadius * Mathf.Lerp(0.12f, 0.76f, (i % 4) / 3f);
            GameObject flame = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            flame.name = "Flame";
            Collider collider = flame.GetComponent<Collider>();
            if (collider != null) Destroy(collider);
            flame.transform.SetParent(root.transform, false);
            flame.transform.localPosition = new Vector3(
                Mathf.Cos(angle) * distance, 0.28f + (i % 3) * 0.13f, Mathf.Sin(angle) * distance);
            float size = 0.36f + (i % 3) * 0.08f;
            flame.transform.localScale = new Vector3(size, size * 1.35f, size);
            Renderer renderer = flame.GetComponent<Renderer>();
            if (renderer != null)
            {
                renderer.sharedMaterial = flameMaterial;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }

        BattleSkillFx fx = root.AddComponent<BattleSkillFx>();
        fx.kind = BattleSkillFxKind.FireOil;
        fx.lifetime = 0.7f;
        fx.ring = ring;
        fx.ringColor = FireOilRingColor;
        fx.ownedMaterials = materials.ToArray();
    }

    private void SpawnRockfallFx(Vector3 point)
    {
        GameObject root = new GameObject("RockfallFx");
        root.transform.SetParent(transform, false);
        root.transform.position = point;
        List<Material> materials = new List<Material>();
        LineRenderer ring = CreateSkillFxRing(root.transform, Content.rockfallRadius, RockfallRingColor, 0.18f, materials);
        Material stoneMaterial = CreateSkillFxMaterial("RockfallStone", new Color(0.46f, 0.44f, 0.40f, 1f), 0f);
        if (stoneMaterial == null)
        {
            Destroy(root);
            return;
        }
        materials.Add(stoneMaterial);

        Vector3 rockStart = point + Vector3.up * 5.5f;
        Vector3 rockEnd = point + Vector3.up * 0.52f;
        GameObject rock = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        rock.name = "FallingRock";
        Collider rockCollider = rock.GetComponent<Collider>();
        if (rockCollider != null) Destroy(rockCollider);
        rock.transform.SetParent(root.transform, false);
        rock.transform.position = rockStart;
        rock.transform.localScale = new Vector3(1.25f, 1.05f, 1.22f);
        rock.transform.localRotation = Quaternion.Euler(18f, 32f, 12f);
        Renderer renderer = rock.GetComponent<Renderer>();
        if (renderer != null) renderer.sharedMaterial = stoneMaterial;

        BattleSkillFx fx = root.AddComponent<BattleSkillFx>();
        fx.kind = BattleSkillFxKind.Rockfall;
        fx.lifetime = 1.0f;
        fx.fallingRock = rock.transform;
        fx.rockStart = rockStart;
        fx.rockEnd = rockEnd;
        fx.ring = ring;
        fx.ringColor = RockfallRingColor;
        fx.ownedMaterials = materials.ToArray();
    }

    // ---------------------------------------------------------------------
    // Range indicator (selected hero, or the candidate tile while awaiting confirmation)
    // ---------------------------------------------------------------------

    private void EnsureRangeRing()
    {
        if (rangeRing != null) return;
        // Range is measured across the ground plane even for archers and mages on
        // a hilltop, so the ring is drawn on that plane. The usual Sprites/Default
        // material is depth-tested against the cliffs and almost disappears around
        // the far tower walls. Use a small always-on-top transparent shader for
        // this UI indicator; fall back to Unity's built-in material if missing.
        Shader ringShader = Resources.Load<Shader>("HeroDefenseRangeRing");
        if (ringShader == null) ringShader = Shader.Find("Sprites/Default");
        if (ringShader == null) ringShader = Shader.Find("Unlit/Color");
        if (ringShader == null)
            return;

        GameObject go = new GameObject("HeroRangeRing");
        go.transform.SetParent(transform, false);
        rangeRing = go.AddComponent<LineRenderer>();
        rangeRing.useWorldSpace = true;
        rangeRing.loop = true;
        rangeRing.positionCount = 64;
        rangeRing.widthMultiplier = 0.15f;
        rangeRing.alignment = LineAlignment.View;
        rangeRing.textureMode = LineTextureMode.Stretch;
        rangeRing.numCornerVertices = 2;
        rangeRing.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        rangeRing.receiveShadows = false;
        rangeRingMaterial = new Material(ringShader);
        rangeRingMaterial.name = "HeroRangeRing (Runtime)";
        rangeRing.material = rangeRingMaterial;
        rangeRing.startColor = Color.white;
        rangeRing.endColor = Color.white;
        rangeRing.enabled = false;
    }

    private void UpdateRangeRing()
    {
        if (rangeRing == null) return;
        bool live = (GameManager.Instance == null || GameManager.Instance.IsPlaying) &&
                    !PauseMenuController.IsPaused;
        bool showSkill = false;
        if (live && ArmedSkill != BattleSkillKind.None && Content != null)
        {
            bool pointerOverUI = UnityEngine.EventSystems.EventSystem.current != null &&
                                 UnityEngine.EventSystems.EventSystem.current.IsPointerOverGameObject();
            if (!pointerOverUI && TryScreenPointToGround(Input.mousePosition, out Vector3 pointerPoint))
            {
                SkillPreviewPoint = pointerPoint;
                HasSkillPreview = true;
                showSkill = true;
            }
            else
            {
                HasSkillPreview = false;
            }
        }
        else
        {
            HasSkillPreview = false;
        }

        bool showSelected = live && ArmedSkill == BattleSkillKind.None &&
                            SelectedHero != null && SelectedHero.IsAlive;
        bool showPending = live && ArmedSkill == BattleSkillKind.None &&
                           PendingCube != null && ArmedKind.HasValue && Content != null;
        bool show = showSkill || showSelected || showPending;
        rangeRing.enabled = show;
        if (!show) return;

        Vector3 center;
        float radius;
        Color color;
        if (showSkill)
        {
            center = SkillPreviewPoint + Vector3.up * 0.16f;
            radius = ArmedSkill == BattleSkillKind.FireOil
                ? Content.fireOilRadius
                : Content.rockfallRadius;
            color = ArmedSkill == BattleSkillKind.FireOil ? FireOilRingColor : RockfallRingColor;
        }
        else if (showSelected)
        {
            center = RangeRingCenter(SelectedHero.transform.position, SelectedHero.Host);
            radius = Mathf.Max(0.1f, SelectedHero.CurrentRange);
            color = SelectedHero.Definition.accent;
        }
        else
        {
            HeroDefinition def = Content.GetHero(ArmedKind.Value);
            if (def == null)
            {
                rangeRing.enabled = false;
                return;
            }
            center = RangeRingCenter(PendingCube.transform.position, PendingCube);
            radius = Mathf.Max(0.1f, GetEffectiveRange(def, 0, PendingCube));
            color = def.accent;
        }
        for (int i = 0; i < rangeRing.positionCount; i++)
        {
            float angle = i * Mathf.PI * 2f / rangeRing.positionCount;
            rangeRing.SetPosition(i, center + new Vector3(Mathf.Cos(angle) * radius, 0f,
                Mathf.Sin(angle) * radius));
        }
        color.a = 0.95f;
        rangeRing.startColor = color;
        rangeRing.endColor = new Color(color.r, color.g, color.b, 0.35f);
    }

    // ---------------------------------------------------------------------
    // Priority target marker (thin warm-coloured ground ring around the enemy)
    // ---------------------------------------------------------------------

    private void EnsurePriorityTargetRings()
    {
        if (rangeRingMaterial == null) return;
        EnsurePriorityTargetRing(HeroKind.Archer);
        EnsurePriorityTargetRing(HeroKind.Mage);
    }

    private void EnsurePriorityTargetRing(HeroKind kind)
    {
        if (!SupportsPriorityTarget(kind) || priorityRings[(int)kind] != null) return;
        GameObject go = new GameObject("PriorityTargetRing_" + kind);
        go.transform.SetParent(transform, false);
        LineRenderer ring = go.AddComponent<LineRenderer>();
        ring.useWorldSpace = true;
        ring.loop = true;
        ring.positionCount = 48;
        ring.widthMultiplier = 0.10f;
        ring.alignment = LineAlignment.View;
        ring.textureMode = LineTextureMode.Stretch;
        ring.numCornerVertices = 2;
        ring.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        ring.receiveShadows = false;
        ring.sharedMaterial = rangeRingMaterial;
        ring.enabled = false;
        priorityRings[(int)kind] = ring;
    }

    public LineRenderer GetPriorityTargetRing(HeroKind kind)
    {
        return SupportsPriorityTarget(kind) ? priorityRings[(int)kind] : null;
    }

    private void UpdatePriorityTargetRings()
    {
        bool live = (GameManager.Instance == null || GameManager.Instance.IsPlaying) &&
                    !PauseMenuController.IsPaused;
        UpdatePriorityTargetRing(HeroKind.Archer, live);
        UpdatePriorityTargetRing(HeroKind.Mage, live);
    }

    private void UpdatePriorityTargetRing(HeroKind kind, bool live)
    {
        LineRenderer ring = priorityRings[(int)kind];
        if (ring == null) return;

        HeroUnit owner = live ? FindLivingHero(kind) : null;
        Enemy target = live && owner != null ? GetPriorityTarget(owner) : null;
        ring.enabled = target != null;
        if (target == null) return;

        float radius = Mathf.Max(0.95f, target.HitRadius * 1.55f);
        Vector3 center = target.transform.position + Vector3.up * 0.17f;
        for (int i = 0; i < ring.positionCount; i++)
        {
            float angle = i * Mathf.PI * 2f / ring.positionCount;
            ring.SetPosition(i, center + new Vector3(Mathf.Cos(angle) * radius, 0f,
                Mathf.Sin(angle) * radius));
        }
        ring.startColor = new Color(PriorityTargetRingColor.r, PriorityTargetRingColor.g,
            PriorityTargetRingColor.b, 0.95f);
        ring.endColor = new Color(PriorityTargetRingColor.r, PriorityTargetRingColor.g,
            PriorityTargetRingColor.b, 0.50f);
    }

    private HeroUnit FindLivingHero(HeroKind kind)
    {
        HeroUnit registered = GetUnit(kind);
        if (registered != null) return registered;
        for (int i = 0; i < HeroUnit.All.Count; i++)
        {
            HeroUnit hero = HeroUnit.All[i];
            if (hero != null && hero.IsAlive && hero.Definition != null &&
                hero.Definition.kind == kind)
                return hero;
        }
        return null;
    }

    // ---------------------------------------------------------------------
    // Spawn and goal markers. These deliberately use the same ground-plane
    // line/alpha style as the selected hero's range ring, so the three rings
    // read as one visual language. They are pure LineRenderers (no collider),
    // so they cannot intercept tile clicks.
    // ---------------------------------------------------------------------

    private void EnsureLocationRings()
    {
        if (rangeRingMaterial == null) return;
        if (spawnRing == null)
            spawnRing = CreateLocationRing("SpawnRing", SpawnPoint, SpawnRingColor);
        if (goalRing == null)
            goalRing = CreateLocationRing("GoalRing", EndPoint, GoalRingColor);
    }

    private LineRenderer CreateLocationRing(string ringName, Vector3 pathPoint, Color color)
    {
        GameObject go = new GameObject(ringName);
        go.transform.SetParent(transform, false);
        LineRenderer ring = go.AddComponent<LineRenderer>();
        ring.useWorldSpace = true;
        ring.loop = true;
        ring.positionCount = 72;
        ring.widthMultiplier = 0.15f;
        ring.alignment = LineAlignment.View;
        ring.textureMode = LineTextureMode.Stretch;
        ring.numCornerVertices = 2;
        ring.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        ring.receiveShadows = false;
        ring.sharedMaterial = rangeRingMaterial;

        Vector3 center = pathPoint + Vector3.up * 0.12f;
        for (int i = 0; i < ring.positionCount; i++)
        {
            float angle = i * Mathf.PI * 2f / ring.positionCount;
            ring.SetPosition(i, center + new Vector3(Mathf.Cos(angle) * LocationRingRadius, 0f,
                Mathf.Sin(angle) * LocationRingRadius));
        }
        ring.startColor = new Color(color.r, color.g, color.b, 0.95f);
        ring.endColor = new Color(color.r, color.g, color.b, 0.35f);
        ring.enabled = true;
        return ring;
    }

    // ---------------------------------------------------------------------
    // Tile hover / deployment preview
    // ---------------------------------------------------------------------

    private void UpdateMapHover()
    {
        if (!CanAct() || ArmedSkill != BattleSkillKind.None)
        {
            SetHoveredCube(null, MapCubeHighlightState.None);
            return;
        }
        bool pointerOverUI = UnityEngine.EventSystems.EventSystem.current != null &&
                             UnityEngine.EventSystems.EventSystem.current.IsPointerOverGameObject();
        RefreshHoverForScreenPoint(Input.mousePosition, pointerOverUI);
    }

    /// <summary>可复用的指向检测，供实机 Update 与自动验证共同调用。</summary>
    public void RefreshHoverForScreenPoint(Vector2 screenPosition, bool pointerOverUI)
    {
        if (!CanAct() || ArmedSkill != BattleSkillKind.None || pointerOverUI)
        {
            SetHoveredCube(null, MapCubeHighlightState.None);
            return;
        }
        MapCube cube = RaycastMapCube(screenPosition);
        MapCubeHighlightState state = MapCubeHighlightState.None;
        if (cube != null)
        {
            if (!ArmedKind.HasValue || (cube.heroUnit != null && cube.heroUnit.IsAlive))
            {
                state = MapCubeHighlightState.Browse;
            }
            else
            {
                HeroKind kind = ArmedKind.Value;
                HeroDefinition def = Content.GetHero(kind);
                bool valid = def != null && def.prefab != null &&
                             def.CanStandOn(cube.slot) && GetUnit(kind) == null &&
                             GetCooldownRemaining(kind) <= 0.01f && Money >= GetDeployCost(kind);
                state = valid ? MapCubeHighlightState.Valid : MapCubeHighlightState.Invalid;
            }
        }
        SetHoveredCube(cube, state);
    }

    private MapCube RaycastMapCube(Vector2 screenPosition)
    {
        if (battleCamera == null) battleCamera = Camera.main;
        if (battleCamera == null) return null;
        Ray ray = battleCamera.ScreenPointToRay(screenPosition);
        RaycastHit hit;
        if (!Physics.Raycast(ray, out hit, 1000f, mapCubeMask)) return null;
        return hit.collider.GetComponentInParent<MapCube>();
    }

    private void SetHoveredCube(MapCube cube, MapCubeHighlightState state)
    {
        if (HoveredCube != cube && HoveredCube != null)
            HoveredCube.SetHoverHighlight(MapCubeHighlightState.None);
        HoveredCube = cube;
        HoveredState = state;
        if (cube != null) cube.SetHoverHighlight(state);
    }
}
