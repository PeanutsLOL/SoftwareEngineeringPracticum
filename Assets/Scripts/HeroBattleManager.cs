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
    private readonly List<SpawnOrder> spawnOrders = new List<SpawnOrder>();

    private BattlePhase phase = BattlePhase.Preparing;
    private int currentWaveNumber = 1;
    private int nextSpawnIndex;
    private float phaseTimer;
    private float waveStartTime;
    private float salaryTimer;
    private float noticeDuration = 2.2f;

    private Camera battleCamera;
    private int mapCubeMask;
    private Transform unitsRoot;
    private Transform enemiesRoot;
    private LineRenderer rangeRing;
    private LineRenderer spawnRing;
    private LineRenderer goalRing;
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
        return def != null && GetUnit(kind) == null && !IsCooldown(kind) && Money >= def.cost;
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
        }

        UpdateRangeRing();
        UpdateMapHover();
    }

    private void UpdateBattle(float dt)
    {
        if (ResultResolved) return;

        salaryTimer += dt;
        while (Content.salaryInterval > 0.01f && salaryTimer >= Content.salaryInterval)
        {
            salaryTimer -= Content.salaryInterval;
            Money += Mathf.Max(0, Content.salaryAmount);
            TotalIncome += Mathf.Max(0, Content.salaryAmount);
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
        if (!Input.GetMouseButtonDown(0)) return;
        if (UnityEngine.EventSystems.EventSystem.current != null &&
            UnityEngine.EventSystems.EventSystem.current.IsPointerOverGameObject())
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
        if (Content.WaveList == null || waveNumber < 1 || waveNumber > Content.WaveList.Length)
        {
            CompleteVictory();
            return;
        }

        WaveDefinition wave = Content.WaveList[waveNumber - 1];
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
            enemy.Configure(def, Difficulty);
        }
    }

    private void CompleteWave()
    {
        WavesCleared = currentWaveNumber;
        spawnOrders.Clear();
        nextSpawnIndex = 0;

        if (WavesCleared >= TotalWaves)
        {
            CompleteVictory();
            return;
        }

        currentWaveNumber++;
        phase = BattlePhase.Preparing;
        phaseTimer = Content.prepDuration;
        SetNotice("第 " + WavesCleared + " 波已清剿，准备下一波");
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

        float cooldown = GetCooldownRemaining(kind);
        if (cooldown > 0.01f)
        {
            SetNotice(def.displayName + "冷却中，" + cooldown.ToString("0.0") + " 秒后可再部署");
            return;
        }

        if (Money < def.cost)
        {
            SetNotice("军饷不足，还差 ¥" + (def.cost - Money));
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

        float cooldown = GetCooldownRemaining(kind);
        if (cooldown > 0.01f)
        {
            SetNotice(def.displayName + "冷却中，" + cooldown.ToString("0.0") + " 秒后可再部署");
            return false;
        }

        if (Money < def.cost)
        {
            SetNotice("军饷不足，还差 ¥" + (def.cost - Money));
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
        unit.Setup(def, this, cube, rosterUpgraded[(int)kind] ? 1 : 0);

        units[(int)kind] = unit;
        cube.heroUnit = unit;
        Money -= def.cost;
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
        if (Money < def.upgradeCost)
        {
            SetNotice("军饷不足，还差 ¥" + (def.upgradeCost - Money));
            return false;
        }

        Money -= def.upgradeCost;
        unit.ApplyUpgrade();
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
        if (!IsTowerWallRanged(definition.kind, host)) return range;

        float pathDistance = GetNearestPathDistance(host.transform.position);
        return range + Mathf.Max(0f, pathDistance + HighGroundRangeMargin - definition.range[0]);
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

    public void DealAreaDamage(Vector3 center, float radius, float damage)
    {
        List<Enemy> targets = GetLivingEnemies();
        for (int i = 0; i < targets.Count; i++)
        {
            Enemy e = targets[i];
            if (e == null || !e.IsAlive) continue;
            if (FlatDistance(center, e.transform.position) <= radius)
                e.TakeDamage(damage);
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
        Money += Mathf.Max(0, enemy.Bounty);
        TotalIncome += Mathf.Max(0, enemy.Bounty);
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
        bool show = showSelected || showPending;
        rangeRing.enabled = show;
        if (!show) return;

        Vector3 center;
        float radius;
        Color color;
        if (showSelected)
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
                             GetCooldownRemaining(kind) <= 0.01f && Money >= def.cost;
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
