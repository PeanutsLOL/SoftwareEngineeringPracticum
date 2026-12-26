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
    public static int LastSkillCancelFrame { get; private set; } = -1;
    public const float LocationRingRadius = 2.4f;

    private static readonly Color SpawnRingColor = new Color(0.95f, 0.42f, 0.32f, 1f);
    private static readonly Color GoalRingColor = new Color(0.40f, 0.84f, 0.69f, 1f);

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
    public int CurrentWave { get { return currentWaveNumber; } }
    public int WavesCleared { get; private set; }
    public BattlePhase Phase { get { return phase; } }
    public float PhaseTimeRemaining { get { return Mathf.Max(0f, phaseTimer); } }
    public bool ResultResolved { get; private set; }
    public bool Victory { get; private set; }
    public bool Defeat { get { return ResultResolved && !Victory; } }
    public int TotalEnemyCount { get { return Content != null ? Content.TotalEnemyCount : 0; } }
    public int AliveEnemies { get { return CountAliveEnemies(); } }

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
    private readonly int[] armyOrderStacks = new int[15];
    private readonly List<SpawnOrder> spawnOrders = new List<SpawnOrder>();
    private readonly List<ArmyOrderKind> orderChoices = new List<ArmyOrderKind>();
    private readonly Enemy[] lockedTargets = new Enemy[6];
    private readonly ManualLockMarker[] lockMarkers = new ManualLockMarker[6];

    private BattlePhase phase = BattlePhase.Preparing;
    private int currentWaveNumber = 1;
    private int nextSpawnIndex;
    private float phaseTimer;
    private float waveStartTime;
    private float salaryTimer;
    private float noticeDuration = 2.2f;
    private int oilUsesRemaining;
    private int rockUsesRemaining;
    private TacticalSkillKind aimedSkill = TacticalSkillKind.None;
    private Vector3 aimWorldPoint;
    private bool hasAimPoint;

    private Camera battleCamera;
    private int mapCubeMask;
    private Transform unitsRoot;
    private Transform enemiesRoot;
    private LineRenderer rangeRing;
    private LineRenderer spawnRing;
    private LineRenderer goalRing;
    private Material rangeRingMaterial;

    public bool IsEndless { get { return Difficulty != null && Difficulty.tier == DifficultyTier.Endless; } }
    public bool IsOrderChoiceOpen { get { return orderChoices.Count > 0; } }
    public IReadOnlyList<ArmyOrderKind> OrderChoices { get { return orderChoices; } }
    public int MaxDeployedHeroes { get { return Content != null ? Mathf.Max(1, Content.maxDeployedHeroes) : 4; } }
    public TacticalSkillKind AimedSkill { get { return aimedSkill; } }
    public bool IsAimingSkill { get { return aimedSkill != TacticalSkillKind.None; } }
    public int OilUsesRemaining { get { return oilUsesRemaining; } }
    public int RockUsesRemaining { get { return rockUsesRemaining; } }
    public int DeployedHeroCount { get { return CountDeployedHeroes(); } }
    public Vector3 AimWorldPoint { get { return aimWorldPoint; } }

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
            oilUsesRemaining = Mathf.Max(0, Content.tacticalOilUsesPerWave);
            rockUsesRemaining = Mathf.Max(0, Content.tacticalRockUsesPerRun);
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

    }

    private void Start()
    {
        battleCamera = Camera.main;
        if (battleCamera == null) battleCamera = FindFirstObjectByType<Camera>();
        mapCubeMask = LayerMask.GetMask("MapCube");
        EnsureRangeRing();
        EnsureLocationRings();
        UpdateRangeRing();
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

    public bool IsCooldown(HeroKind kind)
    {
        return GetCooldownRemaining(kind) > 0.01f;
    }

    public string GetCooldownLabel(HeroKind kind)
    {
        return "冷却 " + GetCooldownRemaining(kind).ToString("0.0") + "秒";
    }

    public bool CanDeploy(HeroKind kind)
    {
        HeroDefinition def = Content != null ? Content.GetHero(kind) : null;
        return def != null && GetUnit(kind) == null && !IsCooldown(kind) &&
               CountDeployedHeroes() < MaxDeployedHeroes && Money >= GetDeployCost(kind);
    }

    public int CountDeployedHeroes()
    {
        int count = 0;
        for (int i = 0; i < units.Length; i++)
            if (units[i] != null && units[i].IsAlive) count++;
        return count;
    }

    public int GetArmyOrderStacks(ArmyOrderKind kind)
    {
        int index = (int)kind;
        return index >= 0 && index < armyOrderStacks.Length ? armyOrderStacks[index] : 0;
    }

    public int GetDeployCost(HeroKind kind)
    {
        HeroDefinition def = Content != null ? Content.GetHero(kind) : null;
        if (def == null) return 0;
        return Mathf.Max(1, Mathf.RoundToInt(def.cost * Mathf.Pow(0.85f, GetArmyOrderStacks(ArmyOrderKind.Recruit))));
    }

    public int GetUpgradeCost(HeroKind kind)
    {
        HeroDefinition def = Content != null ? Content.GetHero(kind) : null;
        if (def == null) return 0;
        return Mathf.Max(1, Mathf.RoundToInt(def.upgradeCost * Mathf.Pow(0.85f, GetArmyOrderStacks(ArmyOrderKind.Forge))));
    }

    public int GetSalaryAmount()
    {
        if (Content == null) return 0;
        return Mathf.Max(0, Content.salaryAmount) + 5 * GetArmyOrderStacks(ArmyOrderKind.Salary);
    }

    public float GetBountyMultiplier()
    {
        return 1f + 0.20f * GetArmyOrderStacks(ArmyOrderKind.Bounty);
    }

    public float GetAttackSpeedMultiplier()
    {
        return 1f + 0.10f * GetArmyOrderStacks(ArmyOrderKind.Haste);
    }

    public float GetMaxHpMultiplier()
    {
        return 1f + 0.20f * GetArmyOrderStacks(ArmyOrderKind.Fortify);
    }

    public float GetRangeMultiplier()
    {
        return 1f + 0.10f * GetArmyOrderStacks(ArmyOrderKind.FarSight);
    }

    public float GetArmorBreakMultiplier()
    {
        return 1f + 0.08f * GetArmyOrderStacks(ArmyOrderKind.ArmorBreak);
    }

    public float GetSkillDamageMultiplier()
    {
        return 1f + 0.25f * GetArmyOrderStacks(ArmyOrderKind.FireAttack);
    }

    public int GetSupplyBonusPerWave()
    {
        return 25 * GetArmyOrderStacks(ArmyOrderKind.Supply);
    }

    /// <summary>Effective hero power after global and specialty army orders. Healers use healing orders.</summary>
    public float GetHeroPower(HeroDefinition def, int level)
    {
        if (def == null || def.power == null || def.power.Length == 0) return 0f;
        float power = def.power[Mathf.Clamp(level, 0, def.power.Length - 1)];
        if (def.role == HeroRole.Healer)
            return power * (1f + 0.30f * GetArmyOrderStacks(ArmyOrderKind.HolyLight));
        float multiplier = 1f + 0.15f * GetArmyOrderStacks(ArmyOrderKind.Assault);
        switch (def.kind)
        {
            case HeroKind.Mage:
                multiplier += 0.25f * GetArmyOrderStacks(ArmyOrderKind.Arcane);
                break;
            case HeroKind.Archer:
                multiplier += 0.25f * GetArmyOrderStacks(ArmyOrderKind.Piercing);
                break;
            case HeroKind.ShieldGuard:
            case HeroKind.Warrior:
            case HeroKind.Cavalry:
                multiplier += 0.25f * GetArmyOrderStacks(ArmyOrderKind.Breaker);
                break;
        }
        return power * multiplier;
    }

    public float GetAttackInterval(HeroDefinition def, int level)
    {
        if (def == null || def.interval == null || def.interval.Length == 0) return 1f;
        float interval = def.interval[Mathf.Clamp(level, 0, def.interval.Length - 1)];
        return Mathf.Max(0.05f, interval / Mathf.Max(0.05f, GetAttackSpeedMultiplier()));
    }

    public void SetNotice(string text)
    {
        LastNotice = text ?? string.Empty;
        LastNoticeUnscaledTime = Time.unscaledTime;
    }

    private static bool CanAct()
    {
        if (GameManager.Instance != null && !GameManager.Instance.IsPlaying) return false;
        if (PauseMenuController.IsPaused) return false;
        return true;
    }

    private void Update()
    {
        if (Content == null) return;

        bool playing = GameManager.Instance == null || GameManager.Instance.IsPlaying;
        if (playing && PauseMenuController.IsPaused)
        {
            // 暂停不保留半完成的部署，避免恢复后把旧候选误认为当前选择。
            CancelPendingPlacement(false);
            CancelSkillAim(false);
        }
        else if (playing)
        {
            if (IsOrderChoiceOpen)
            {
                CancelPendingPlacement(false);
                CancelSkillAim(false);
            }
            else
            {
                HandleSkillHotkeys();
                if (!IsAimingSkill || !Input.GetMouseButtonDown(0))
                {
                    float dt = Time.deltaTime;
                    if (dt > 0f)
                        UpdateBattle(dt);
                }
                else
                {
                    // 技能瞄准的左键消耗在本帧；不触发部署/选择地块。
                    HandleSkillPointerClick();
                }
            }
        }
        else
        {
            CancelPendingPlacement(false);
            CancelSkillAim(false);
        }

        if (playing) UpdateManualLocks();
        UpdateRangeRing();
        UpdateMapHover();
    }

    private void UpdateBattle(float dt)
    {
        if (ResultResolved) return;
        if (IsOrderChoiceOpen) return;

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
        if (IsAimingSkill)
        {
            if (Input.GetMouseButtonDown(1)) CancelSkillAim();
            return;
        }
        if (!Input.GetMouseButtonDown(0)) return;
        if (UnityEngine.EventSystems.EventSystem.current != null &&
            UnityEngine.EventSystems.EventSystem.current.IsPointerOverGameObject())
            return;

        if (TryPickEnemyForManualLock(Input.mousePosition))
            return;

        if (battleCamera == null) battleCamera = Camera.main;
        if (battleCamera == null) return;

        Ray ray = battleCamera.ScreenPointToRay(Input.mousePosition);
        RaycastHit hit;
        if (!Physics.Raycast(ray, out hit, 1000f, mapCubeMask)) return;

        MapCube cube = hit.collider.GetComponentInParent<MapCube>();
        if (cube == null) return;

        if (cube.heroUnit != null && cube.heroUnit.IsAlive)
        {
            SelectHero(cube.heroUnit);
            return;
        }

        if (ArmedKind.HasValue)
        {
            BeginPlacement(cube);
            return;
        }

        ClearSelection();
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

    private void StartWave(int waveNumber)
    {
        if (Content.WaveList == null || waveNumber < 1 ||
            (!IsEndless && waveNumber > Content.WaveList.Length) ||
            (IsEndless && Content.WaveList.Length == 0))
        {
            CompleteVictory();
            return;
        }

        WaveDefinition wave = waveNumber <= Content.WaveList.Length
            ? Content.WaveList[waveNumber - 1]
            : BuildEndlessWave(waveNumber);
        spawnOrders.Clear();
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
        oilUsesRemaining = Mathf.Max(0, Content.tacticalOilUsesPerWave);
        aimedSkill = TacticalSkillKind.None;
        hasAimPoint = false;
        if (IsEndless) CampaignProgress.RecordEndlessWave(waveNumber);
        SetNotice("第 " + waveNumber + " 波来袭");
    }

    /// <summary>
    /// Endless has no authored WaveDefinition. From wave 13 it cycles the late
    /// wave compositions (9→10→11→12) while Enemy.Configure applies the per-wave
    /// health/attack growth and the speed steps every five waves.
    /// </summary>
    private WaveDefinition BuildEndlessWave(int waveNumber)
    {
        int templateIndex = 8 + ((waveNumber - 13) % 4);
        templateIndex = Mathf.Clamp(templateIndex, 0, Content.WaveList.Length - 1);
        WaveDefinition template = Content.WaveList[templateIndex];
        WaveGroupDefinition[] copy = new WaveGroupDefinition[template != null && template.groups != null ? template.groups.Length : 0];
        for (int i = 0; i < copy.Length; i++)
        {
            WaveGroupDefinition g = template.groups[i];
            copy[i] = g == null ? null : new WaveGroupDefinition { enemy = g.enemy, count = g.count, interval = g.interval };
        }
        return new WaveDefinition { groups = copy };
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
            enemy.Configure(def, Difficulty, currentWaveNumber);
        }
    }

    private void CompleteWave()
    {
        WavesCleared = currentWaveNumber;
        spawnOrders.Clear();
        nextSpawnIndex = 0;
        if (GetSupplyBonusPerWave() > 0)
        {
            Money += GetSupplyBonusPerWave();
            TotalIncome += GetSupplyBonusPerWave();
        }

        if (!IsEndless && WavesCleared >= TotalWaves)
        {
            CompleteVictory();
            return;
        }

        currentWaveNumber++;
        phase = BattlePhase.Preparing;
        phaseTimer = Content.prepDuration;
        SetNotice("第 " + WavesCleared + " 波已清剿，准备下一波");
        if (Content.armyOrderIntervalWaves > 0 && WavesCleared % Content.armyOrderIntervalWaves == 0)
            BeginArmyOrderChoice();
    }

    private void CompleteVictory()
    {
        if (ResultResolved) return;
        ResultResolved = true;
        Victory = true;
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
        SetNotice("漏怪超过上限，防线失守");
        if (GameManager.Instance != null)
            GameManager.Instance.Fail();
    }

    // ---------------------------------------------------------------------
    // Army orders: every third cleared wave offers three choices and freezes battle.
    // ---------------------------------------------------------------------

    private void BeginArmyOrderChoice()
    {
        if (Content == null || Content.ArmyOrderCount <= 0) return;
        List<ArmyOrderKind> pool = new List<ArmyOrderKind>();
        for (int i = 0; i < Content.ArmyOrderCount; i++)
        {
            ArmyOrderDefinition definition = Content.ArmyOrderList[i];
            if (definition == null) continue;
            if (!IsEndless && GetArmyOrderStacks(definition.kind) > 0) continue;
            pool.Add(definition.kind);
        }
        orderChoices.Clear();
        int wanted = Mathf.Clamp(Content.armyOrderChoices, 1, 3);
        while (orderChoices.Count < wanted && pool.Count > 0)
        {
            int pick = Random.Range(0, pool.Count);
            orderChoices.Add(pool[pick]);
            pool.RemoveAt(pick);
        }
        if (orderChoices.Count > 0)
        {
            CancelPendingPlacement(false);
            CancelSkillAim(false);
            SetNotice("选择一张军令 · 战场已暂停");
        }
    }

    public bool ChooseArmyOrder(int index)
    {
        if (!IsOrderChoiceOpen || index < 0 || index >= orderChoices.Count) return false;
        ArmyOrderKind kind = orderChoices[index];
        orderChoices.Clear();
        float oldHpMult = GetMaxHpMultiplier();
        armyOrderStacks[(int)kind]++;
        if (kind == ArmyOrderKind.Fortify)
        {
            float newHpMult = GetMaxHpMultiplier();
            float deltaFactor = newHpMult - oldHpMult;
            for (int i = 0; i < HeroUnit.All.Count; i++)
            {
                HeroUnit unit = HeroUnit.All[i];
                if (unit == null || !unit.IsAlive || unit.Definition == null) continue;
                float baseMax = unit.Definition.maxHp[Mathf.Clamp(unit.Level, 0, unit.Definition.maxHp.Length - 1)];
                unit.AddMaxHpDelta(baseMax * deltaFactor);
            }
        }
        ArmyOrderDefinition definition = Content.GetArmyOrder(kind);
        SetNotice("军令生效 · " + (definition != null ? definition.displayName : kind.ToString()) +
                  "（" + GetArmyOrderStacks(kind) + " 层）");
        Debug.Log("[HeroBattleManager] ArmyOrder " + kind + " stacks=" + GetArmyOrderStacks(kind));
        return true;
    }

    public bool ChooseArmyOrder(ArmyOrderKind kind)
    {
        for (int i = 0; i < orderChoices.Count; i++)
            if (orderChoices[i] == kind) return ChooseArmyOrder(i);
        return false;
    }

    /// <summary>Grants money immediately for the remaining preparation time and starts the wave.</summary>
    public bool TryEarlyStart()
    {
        if (!CanAct() || ResultResolved || IsOrderChoiceOpen || phase != BattlePhase.Preparing) return false;
        float remaining = Mathf.Max(0f, phaseTimer);
        int step = Mathf.Max(1, Content.earlyStartSecondsPerCoin);
        int bonus = Mathf.Min(Mathf.Max(0, Content.earlyStartMaxBonus), Mathf.FloorToInt(remaining / step));
        if (bonus > 0)
        {
            Money += bonus;
            TotalIncome += bonus;
        }
        SetNotice("提前开战 · 奖励 ¥" + bonus);
        StartWave(currentWaveNumber);
        return true;
    }

    public int GetEarlyStartBonus()
    {
        if (Content == null || phase != BattlePhase.Preparing) return 0;
        int step = Mathf.Max(1, Content.earlyStartSecondsPerCoin);
        return Mathf.Min(Mathf.Max(0, Content.earlyStartMaxBonus), Mathf.FloorToInt(Mathf.Max(0f, phaseTimer) / step));
    }

    // ---------------------------------------------------------------------
    // Hero selection, deployment, upgrade and retreat
    // ---------------------------------------------------------------------

    public void OnHeroCardClicked(HeroKind kind)
    {
        if (Content == null || !CanAct()) return;

        HeroDefinition def = Content.GetHero(kind);
        if (def == null) return;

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

        if (CountDeployedHeroes() >= MaxDeployedHeroes)
        {
            SetNotice("上阵已满 " + MaxDeployedHeroes + " 人，请先让场上一名英雄退下");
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
        ArmedKind = null;
        SelectedHero = unit;
    }

    public void ClearSelection()
    {
        CancelPendingPlacement(false);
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

        if (CountDeployedHeroes() >= MaxDeployedHeroes)
        {
            SetNotice("上阵已满 " + MaxDeployedHeroes + " 人，请先让场上一名英雄退下");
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
        int paid = GetDeployCost(kind);
        unit.Setup(def, this, cube, rosterUpgraded[(int)kind] ? 1 : 0, paid);

        units[(int)kind] = unit;
        cube.heroUnit = unit;
        Money -= paid;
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
        heroReadyAt[k] = Time.time + Mathf.Max(0f, cooldown);
        ClearManualLock(unit.Definition.kind);
        if (unit.Host != null && unit.Host.heroUnit == unit) unit.Host.heroUnit = null;
        if (SelectedHero == unit) SelectedHero = null;
    }

    // ---------------------------------------------------------------------
    // Shared tactical skills: aimed by Q/E or the HUD buttons, paid on cast.
    // ---------------------------------------------------------------------

    public int GetSkillCost(TacticalSkillKind kind)
    {
        if (Content == null) return 0;
        if (kind == TacticalSkillKind.Oil) return Content.tacticalOilCost;
        if (kind == TacticalSkillKind.Rock) return Content.tacticalRockCost;
        return 0;
    }

    public float GetSkillRadius(TacticalSkillKind kind)
    {
        if (Content == null) return 0f;
        if (kind == TacticalSkillKind.Oil) return Content.tacticalOilRadius;
        if (kind == TacticalSkillKind.Rock) return Content.tacticalRockRadius;
        return 0f;
    }

    public bool CanUseSkill(TacticalSkillKind kind, out string reason)
    {
        reason = string.Empty;
        if (kind == TacticalSkillKind.None || Content == null) { reason = "没有可用技能"; return false; }
        if (ResultResolved || !CanAct()) { reason = "当前无法使用技能"; return false; }
        if (IsOrderChoiceOpen) { reason = "请先选择军令"; return false; }
        if (phase != BattlePhase.Fighting) { reason = "战术技能只能在战斗阶段使用"; return false; }
        if (kind == TacticalSkillKind.Oil && oilUsesRemaining <= 0) { reason = "本波火油次数已用完"; return false; }
        if (kind == TacticalSkillKind.Rock && rockUsesRemaining <= 0) { reason = "本局落石次数已用完"; return false; }
        if (Money < GetSkillCost(kind))
        {
            reason = "军饷不足，还差 ¥" + (GetSkillCost(kind) - Money);
            return false;
        }
        return true;
    }

    public bool ToggleSkillAim(TacticalSkillKind kind)
    {
        if (kind == TacticalSkillKind.None) { CancelSkillAim(); return false; }
        if (aimedSkill == kind) { CancelSkillAim(); return false; }
        string reason;
        if (!CanUseSkill(kind, out reason))
        {
            SetNotice(reason);
            return false;
        }
        CancelPendingPlacement(false);
        ArmedKind = null;
        SelectedHero = null;
        aimedSkill = kind;
        hasAimPoint = false;
        SetNotice((kind == TacticalSkillKind.Oil ? "火油" : "落石") + "瞄准中 · 点击地面释放，右键或 Esc 取消");
        return true;
    }

    public bool CancelSkillAim(bool announce = true)
    {
        if (aimedSkill == TacticalSkillKind.None) return false;
        aimedSkill = TacticalSkillKind.None;
        hasAimPoint = false;
        if (announce) SetNotice("已取消战术技能，不扣军饷");
        return true;
    }

    private void HandleSkillHotkeys()
    {
        if (Input.GetKeyDown(KeyCode.Q)) ToggleSkillAim(TacticalSkillKind.Oil);
        if (Input.GetKeyDown(KeyCode.E))
        {
            if (SaveLoadSettingsTyping()) return;
            ToggleSkillAim(TacticalSkillKind.Rock);
        }
        if (Input.GetKeyDown(KeyCode.T) && phase == BattlePhase.Preparing && !IsOrderChoiceOpen)
            TryEarlyStart();
        if (Input.GetKeyDown(KeyCode.Escape) && IsAimingSkill)
        {
            CancelSkillAim();
            LastSkillCancelFrame = Time.frameCount;
        }
    }

    private static bool SaveLoadSettingsTyping()
    {
        // Settings are slider-only today; no text input can consume E. Kept as a hook
        // for future overlays that capture keyboard input.
        return false;
    }

    private void HandleSkillPointerClick()
    {
        if (!IsAimingSkill) return;
        if (Input.GetMouseButtonDown(1)) { CancelSkillAim(); return; }
        if (!Input.GetMouseButtonDown(0)) return;
        if (UnityEngine.EventSystems.EventSystem.current != null &&
            UnityEngine.EventSystems.EventSystem.current.IsPointerOverGameObject()) return;
        Vector3 point;
        if (!TryRaycastGround(Input.mousePosition, out point)) return;
        TryCastSkillAt(point);
    }

    /// <summary>Casts the currently aimed skill at a world-space ground point.</summary>
    public bool TryCastSkillAt(Vector3 worldPoint)
    {
        if (!IsAimingSkill) return false;
        TacticalSkillKind kind = aimedSkill;
        string reason;
        if (!CanUseSkill(kind, out reason)) { SetNotice(reason); CancelSkillAim(false); return false; }

        worldPoint.y = 0f;
        int cost = GetSkillCost(kind);
        Money -= cost;
        float multiplier = GetSkillDamageMultiplier();
        List<Enemy> targets = GetLivingEnemies();
        if (kind == TacticalSkillKind.Oil)
        {
            oilUsesRemaining--;
            for (int i = 0; i < targets.Count; i++)
            {
                Enemy enemy = targets[i];
                if (enemy == null || !enemy.IsAlive) continue;
                if (FlatDistance(worldPoint, enemy.transform.position) > Content.tacticalOilRadius) continue;
                enemy.TakeDamage(Content.tacticalOilDamage * multiplier, DamageType.Magic);
                if (enemy != null && enemy.IsAlive)
                    enemy.ApplyBurn(Content.tacticalOilBurnPerSecond * multiplier, Content.tacticalOilBurnDuration);
            }
            BattleSkillFx.PlayOil(worldPoint, Content.tacticalOilRadius);
            SetNotice("火油释放 · 消耗 ¥" + cost);
        }
        else
        {
            rockUsesRemaining--;
            for (int i = 0; i < targets.Count; i++)
            {
                Enemy enemy = targets[i];
                if (enemy == null || !enemy.IsAlive) continue;
                if (FlatDistance(worldPoint, enemy.transform.position) > Content.tacticalRockRadius) continue;
                enemy.TakeDamage(Content.tacticalRockDamage * multiplier, DamageType.Physical);
                if (enemy != null && enemy.IsAlive)
                    enemy.ApplyStun(Content.tacticalRockStunDuration);
            }
            BattleSkillFx.PlayRock(worldPoint, Content.tacticalRockRadius);
            SetNotice("落石释放 · 消耗 ¥" + cost);
        }
        aimedSkill = TacticalSkillKind.None;
        hasAimPoint = false;
        return true;
    }

    /// <summary>Used by automated aim tests and the real mouse path alike.</summary>
    public bool TryCastAimedSkillFromScreen(Vector2 screenPosition)
    {
        Vector3 point;
        if (!TryRaycastGround(screenPosition, out point)) return false;
        return TryCastSkillAt(point);
    }

    private bool TryRaycastGround(Vector2 screenPosition, out Vector3 point)
    {
        point = Vector3.zero;
        if (battleCamera == null) battleCamera = Camera.main;
        if (battleCamera == null) return false;
        Ray ray = battleCamera.ScreenPointToRay(screenPosition);
        RaycastHit hit;
        if (Physics.Raycast(ray, out hit, 1000f))
        {
            point = new Vector3(hit.point.x, 0f, hit.point.z);
            return true;
        }
        if (Mathf.Abs(ray.direction.y) < 0.0001f) return false;
        float distance = -ray.origin.y / ray.direction.y;
        if (distance < 0f) return false;
        Vector3 planePoint = ray.origin + ray.direction * distance;
        point = new Vector3(planePoint.x, 0f, planePoint.z);
        return true;
    }

    public void OnBossThresholdReached(Enemy boss)
    {
        if (boss == null || Content == null) return;
        EnemyDefinition definition = Content.GetEnemy(EnemyKind.OgreChieftain);
        float radius = definition != null ? definition.bossStunRadius : 4.5f;
        float stun = definition != null ? definition.bossStunDuration : 1.5f;
        for (int i = 0; i < HeroUnit.All.Count; i++)
        {
            HeroUnit hero = HeroUnit.All[i];
            if (hero == null || !hero.IsAlive) continue;
            if (FlatDistance(boss.transform.position, hero.transform.position) <= radius)
                hero.ApplyStun(stun);
        }

        int count = definition != null ? definition.bossSummonCount : 4;
        EnemyKind kind = definition != null ? definition.bossSummonKind : EnemyKind.GoblinInfantry;
        EnemyDefinition summonDef = Content.GetEnemy(kind);
        if (summonDef == null || summonDef.prefab == null) return;
        for (int i = 0; i < count; i++)
        {
            float angle = Mathf.PI * 2f * i / Mathf.Max(1, count);
            Vector3 pos = boss.transform.position + new Vector3(Mathf.Cos(angle) * 1.2f, 0f, Mathf.Sin(angle) * 1.2f);
            GameObject go = Instantiate(summonDef.prefab, pos, Quaternion.identity, enemiesRoot);
            Enemy summon = go.GetComponent<Enemy>();
            if (summon == null) summon = go.AddComponent<Enemy>();
            summon.Configure(summonDef, Difficulty, currentWaveNumber);
            summon.SetRouteProgressForSummon(boss.CurrentWaypointIndex, boss.RouteProgress);
        }
        Debug.Log("[HeroBattleManager] Boss threshold triggered: stunned heroes and summoned " + count + " adds.");
    }

    // ---------------------------------------------------------------------
    // Archer / mage manual focus. The target may wait in the approach (B)
    // segment, is fired on inside range (A), and unlocks after it passes (C).
    // ---------------------------------------------------------------------

    public Enemy GetLockedTarget(HeroKind kind)
    {
        if (kind != HeroKind.Archer && kind != HeroKind.Mage) return null;
        Enemy target = lockedTargets[(int)kind];
        return target != null && target.IsAlive ? target : null;
    }

    /// <summary>Distance along the waypoint polyline of the point closest to a world position.</summary>
    public float GetPathProgress(Vector3 worldPoint)
    {
        Transform[] path = Waypoints.positions;
        if (path == null || path.Length < 2) return 0f;
        float bestDistance = float.MaxValue;
        float bestProgress = 0f;
        float traversed = 0f;
        for (int i = 0; i < path.Length - 1; i++)
        {
            if (path[i] == null || path[i + 1] == null) continue;
            Vector3 a = path[i].position;
            Vector3 b = path[i + 1].position;
            float dx = b.x - a.x;
            float dz = b.z - a.z;
            float lengthSquared = dx * dx + dz * dz;
            float length = Mathf.Sqrt(lengthSquared);
            float t = lengthSquared > 0.000001f
                ? Mathf.Clamp01(((worldPoint.x - a.x) * dx + (worldPoint.z - a.z) * dz) / lengthSquared)
                : 0f;
            float cx = a.x + dx * t;
            float cz = a.z + dz * t;
            float ex = worldPoint.x - cx;
            float ez = worldPoint.z - cz;
            float distance = ex * ex + ez * ez;
            if (distance < bestDistance)
            {
                bestDistance = distance;
                bestProgress = traversed + length * t;
            }
            traversed += length;
        }
        return bestProgress;
    }

    public bool TryLockTarget(Enemy enemy)
    {
        return TryLockSelectedTarget(enemy);
    }

    public bool TryLockSelectedTarget(Enemy enemy)
    {
        HeroUnit hero = SelectedHero;
        if (hero == null || !hero.IsAlive)
        {
            SetNotice("先选中场上的射手或法师，再点击敌人锁定");
            return false;
        }
        if (hero.Definition.kind != HeroKind.Archer && hero.Definition.kind != HeroKind.Mage)
        {
            SetNotice("只有射手和法师可以手动锁定目标");
            return false;
        }
        if (enemy == null || !enemy.IsAlive)
        {
            SetNotice("目标已经不在了");
            return false;
        }
        float distance = FlatDistance(hero.transform.position, enemy.transform.position);
        if (distance > hero.CurrentRange && enemy.RouteProgress > GetPathProgress(hero.transform.position) + 0.05f)
        {
            SetNotice("目标已经走出射程，无法锁定");
            return false;
        }
        lockedTargets[(int)hero.Definition.kind] = enemy;
        EnsureLockMarker(hero.Definition.kind, enemy);
        SetNotice("已锁定 " + enemy.DisplayName + " · 再次点击其他敌人可换目标");
        return true;
    }

    private bool TryPickEnemyForManualLock(Vector2 screenPosition)
    {
        HeroUnit hero = SelectedHero;
        if (hero == null || !hero.IsAlive) return false;
        if (hero.Definition.kind != HeroKind.Archer && hero.Definition.kind != HeroKind.Mage) return false;
        if (battleCamera == null) battleCamera = Camera.main;
        if (battleCamera == null) return false;
        Ray ray = battleCamera.ScreenPointToRay(screenPosition);
        RaycastHit[] hits = Physics.RaycastAll(ray, 1000f);
        Enemy picked = null;
        float nearest = float.MaxValue;
        for (int i = 0; i < hits.Length; i++)
        {
            Enemy enemy = hits[i].collider != null ? hits[i].collider.GetComponentInParent<Enemy>() : null;
            if (enemy == null || !enemy.IsAlive) continue;
            if (hits[i].distance < nearest)
            {
                nearest = hits[i].distance;
                picked = enemy;
            }
        }
        if (picked == null) return false;
        TryLockSelectedTarget(picked);
        return true;
    }

    public void ClearManualLock(HeroKind kind, bool announce = false)
    {
        int index = (int)kind;
        if (index < 0 || index >= lockedTargets.Length) return;
        lockedTargets[index] = null;
        if (lockMarkers[index] != null)
        {
            Destroy(lockMarkers[index].gameObject);
            lockMarkers[index] = null;
        }
        if (announce) SetNotice("已解除锁定");
    }

    private void EnsureLockMarker(HeroKind kind, Enemy target)
    {
        int index = (int)kind;
        if (lockMarkers[index] == null)
        {
            GameObject go = new GameObject("ManualLockMarker_" + kind);
            lockMarkers[index] = go.AddComponent<ManualLockMarker>();
        }
        lockMarkers[index].SetTarget(target, kind == HeroKind.Archer
            ? new Color(0.96f, 0.74f, 0.28f, 1f)
            : new Color(0.78f, 0.55f, 0.98f, 1f));
    }

    private void UpdateManualLocks()
    {
        for (int i = 0; i < lockedTargets.Length; i++)
        {
            HeroKind kind = (HeroKind)i;
            if (kind != HeroKind.Archer && kind != HeroKind.Mage) continue;
            Enemy target = lockedTargets[i];
            if (target == null || !target.IsAlive)
            {
                if (target != null || lockMarkers[i] != null) ClearManualLock(kind);
                continue;
            }
            HeroUnit hero = GetUnit(kind);
            if (hero == null)
            {
                ClearManualLock(kind);
                continue;
            }
            if (FlatDistance(hero.transform.position, target.transform.position) > hero.CurrentRange &&
                target.RouteProgress > GetPathProgress(hero.transform.position) + 0.05f)
            {
                ClearManualLock(kind);
                SetNotice("锁定目标已离开射程");
            }
        }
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
            range = range + Mathf.Max(0f, pathDistance + HighGroundRangeMargin - definition.range[0]);
        }
        return range * GetRangeMultiplier();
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

    public Enemy FindAttackTarget(HeroUnit hero)
    {
        if (hero == null || !hero.IsAlive) return null;
        if (hero.Definition.kind == HeroKind.Archer || hero.Definition.kind == HeroKind.Mage)
        {
            Enemy locked = lockedTargets[(int)hero.Definition.kind];
            if (locked != null && locked.IsAlive)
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

    public void DealAreaDamage(Vector3 center, float radius, float damage, DamageType damageType = DamageType.Physical)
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
        int reward = Mathf.Max(0, Mathf.RoundToInt(enemy.Bounty * GetBountyMultiplier()));
        Money += reward;
        TotalIncome += reward;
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
        bool showSelected = live && SelectedHero != null && SelectedHero.IsAlive;
        bool showPending = live && PendingCube != null && ArmedKind.HasValue && Content != null;
        bool showAim = live && IsAimingSkill && !IsOrderChoiceOpen;
        if (showAim)
        {
            if (battleCamera == null) battleCamera = Camera.main;
            hasAimPoint = battleCamera != null && TryRaycastGround(Input.mousePosition, out aimWorldPoint);
        }
        bool show = showAim || showSelected || showPending;
        rangeRing.enabled = show;
        if (!show) return;

        Vector3 center;
        float radius;
        Color color;
        if (showAim)
        {
            if (!hasAimPoint)
            {
                rangeRing.enabled = false;
                return;
            }
            center = aimWorldPoint + Vector3.up * 0.12f;
            radius = Mathf.Max(0.1f, GetSkillRadius(aimedSkill));
            color = aimedSkill == TacticalSkillKind.Oil ? FlatUi.Hex("F2A24B") : FlatUi.Hex("D8D3C5");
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
        if (!CanAct())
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
        if (!CanAct() || pointerOverUI)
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
                             GetCooldownRemaining(kind) <= 0.01f &&
                             CountDeployedHeroes() < MaxDeployedHeroes && Money >= GetDeployCost(kind);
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
