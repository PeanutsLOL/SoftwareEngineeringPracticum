using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Moves an enemy along the ordered waypoints from Start to End.
/// </summary>
public class Enemy : MonoBehaviour
{
    public float speed = 10f;
    [Tooltip("Turn speed in degrees per second.")]
    public float turnSpeed = 720f;
    [Tooltip("Optional looping animation played while the enemy is walking.")]
    public AnimationClip walkClip;

    [Header("战斗属性")]
    [Tooltip("最大生命值；不同敌人预制体可以分别配置。")]
    public float maxHp = 60f;

    [Tooltip("被击杀时播放的专属死亡特效预制体。")]
    public GameObject deathEffect;

    [Tooltip("死亡特效的整体缩放。")]
    public float deathEffectScale = 1f;

    [Tooltip("死亡特效相对敌人根节点的生成高度偏移。")]
    public float deathEffectHeight = 0f;

    [SerializeField] private Color hitFlashColor = new Color(1.45f, 1.45f, 1.45f, 1f);
    [SerializeField] private float hitFlashTime = 0.07f;

    [Header("血条锚点")]
    [Tooltip("血条底边相对碰撞体顶部再抬高多少世界单位，避免压住敌人的模型。")]
    [SerializeField] private float healthBarHeightOffset = 0.32f;

    [Header("模型贴地")]
    [Tooltip("缩放后把模型最低点抬到根节点（路点）上方这么多，避免脚陷入地面。")]
    [SerializeField] private float visualGroundClearance = 0.02f;

    private Transform[] positions;
    private int index = 0;
    private bool finished = false;
    private Animation animationHost;
    private bool dead = false;
    private float hp = 60f;
    private float hitFlashEnd = -1f;
    private bool hitFlashActive = false;
    private Renderer[] renderers;
    private MaterialPropertyBlock flashBlock;
    private Collider aimCollider;
    private Transform[] visualRoots;
    private Vector3[] visualRootBasePositions;
    private Vector3 sourceLocalScale = Vector3.one;
    private bool groundingBaselineCaptured;

    // ---- Hero-defense combat data (filled by Configure from DefenseContent) ----
    private float attackDamage;
    private float attackInterval = 1f;
    private float attackRange = 0f;
    private float splashRadius;
    private int physicalDamageReductionPercent;
    private int magicalDamageReductionPercent;
    private int physicalDamageAmplificationPercent;
    private int magicalDamageAmplificationPercent;
    private int bounty;
    private bool ranged;
    private float attackTimer;
    private float routeProgress;
    private HeroUnit attackTarget;
    private bool supportHealer;
    private float healAmount;
    private float healRadius;
    private float healInterval = 2.5f;
    private float healTimer;
    private bool boss;
    private float bossTriggerHealthPercent = 50f;
    private float bossStunRadius = 4.5f;
    private float bossStunSeconds = 1.5f;
    private int bossSummonCount;
    private EnemyKind bossSummonKind;
    private bool bossPhaseTriggered;
    private float burnRemaining;
    private float burnTickTimer;
    private float burnDamagePerSecond;
    private float stunRemaining;

    private static readonly List<Enemy> active = new List<Enemy>();

    /// <summary>当前存活的敌人（只读），炮台用它做目标搜索，避免依赖额外的物理触发器。</summary>
    public static IReadOnlyList<Enemy> All
    {
        get { return active; }
    }

    public bool IsAlive
    {
        get { return !dead && !finished; }
    }

    public float CurrentHp
    {
        get { return hp; }
    }

    /// <summary>中文显示名，来自当前波次使用的敌人定义，用于头顶名牌。</summary>
    public string DisplayName { get; private set; } = string.Empty;

    public float MaxHp
    {
        get { return maxHp; }
    }

    public int Bounty { get { return bounty; } }
    public float AttackDamage { get { return attackDamage; } }
    public float AttackInterval { get { return attackInterval; } }
    public float AttackRange { get { return attackRange; } }
    public float SplashRadius { get { return splashRadius; } }
    public bool IsRanged { get { return ranged; } }
    public float RouteProgress { get { return routeProgress; } }
    public bool IsSupportHealer { get { return supportHealer; } }
    public bool IsBoss { get { return boss; } }
    public bool BossPhaseTriggered { get { return bossPhaseTriggered; } }
    public float HealAmount { get { return healAmount; } }
    public float HealRadius { get { return healRadius; } }
    public float HealInterval { get { return healInterval; } }
    public bool IsBurning { get { return !dead && !finished && burnRemaining > 0f; } }
    public bool IsStunned { get { return !dead && !finished && stunRemaining > 0f; } }
    public float BurnRemaining { get { return Mathf.Max(0f, burnRemaining); } }
    public float StunRemaining { get { return Mathf.Max(0f, stunRemaining); } }

    /// <summary>
    /// Final damage multiplier after this enemy's independent physical/magical
    /// reduction and amplification values. Amplification is applied before the
    /// reduction, both clamped so malformed content cannot produce negative
    /// damage or division by zero.
    /// </summary>
    public float GetIncomingDamageMultiplier(DamageType damageType)
    {
        int reduction = damageType == DamageType.Magical
            ? magicalDamageReductionPercent
            : physicalDamageReductionPercent;
        int amplification = damageType == DamageType.Magical
            ? magicalDamageAmplificationPercent
            : physicalDamageAmplificationPercent;
        float amplified = 1f + Mathf.Max(0, amplification) / 100f;
        float resisted = 1f - Mathf.Clamp(reduction, 0, 90) / 100f;
        return amplified * resisted;
    }

    /// <summary>
    /// 沿剩余路线检查目标之后是否会进入指定圆形射程（只看水平面）。
    /// 用于区分路线上的 B 段（尚未进入射程，继续锁定等待）和 C 段（已走过射程，可以解除锁定）。
    /// </summary>
    public bool RemainingPathEntersRange(Vector3 center, float radius)
    {
        if (radius <= 0f) return false;
        Transform[] route = positions != null ? positions : Waypoints.positions;
        if (route == null || route.Length == 0) return false;

        float radiusSquared = radius * radius;
        Vector3 from = transform.position;
        for (int i = Mathf.Max(0, index); i < route.Length; i++)
        {
            if (route[i] == null) continue;
            Vector3 to = route[i].position;
            if (FlatDistanceSquaredToSegment(center, from, to) <= radiusSquared)
                return true;
            from = to;
        }
        return false;
    }

    private static float FlatDistanceSquaredToSegment(Vector3 point, Vector3 a, Vector3 b)
    {
        float dx = b.x - a.x;
        float dz = b.z - a.z;
        float lengthSquared = dx * dx + dz * dz;
        float t = lengthSquared > 0.000001f
            ? Mathf.Clamp01(((point.x - a.x) * dx + (point.z - a.z) * dz) / lengthSquared)
            : 0f;
        float px = a.x + dx * t - point.x;
        float pz = a.z + dz * t - point.z;
        return px * px + pz * pz;
    }

    /// <summary>用来瞄准的身体中心；根据根节点的碰撞体自动计算。</summary>
    public Vector3 AimPoint
    {
        get
        {
            if (aimCollider == null)
                aimCollider = GetComponent<Collider>();

            return aimCollider != null
                ? aimCollider.bounds.center
                : transform.position + Vector3.up * 0.6f;
        }
    }

    public float HitRadius
    {
        get
        {
            if (aimCollider == null)
                aimCollider = GetComponent<Collider>();
            if (aimCollider == null)
                return 0.55f;

            Bounds b = aimCollider.bounds;
            return Mathf.Max(0.2f, Mathf.Min(b.extents.x, b.extents.z));
        }
    }

    /// <summary>屏幕空间血条的底部中心应当对齐的世界坐标：碰撞体正上方一点。</summary>
    public Vector3 HealthBarAnchor
    {
        get
        {
            if (aimCollider == null)
                aimCollider = GetComponent<Collider>();

            // CapsuleCollider 的几何在本地空间计算，再随 transform 立即变换到世界空间。
            // 直接读 collider.bounds 会受物理同步时机影响：敌人移动后的同一帧里它可能仍是旧值，
            // 血条就会在敌人身后拖一步。这里不依赖物理同步，因此每帧都能贴着头顶。
            CapsuleCollider capsule = aimCollider as CapsuleCollider;
            if (capsule != null)
            {
                Vector3 scale = transform.lossyScale;
                float sx = Mathf.Abs(scale.x);
                float sy = Mathf.Abs(scale.y);
                float sz = Mathf.Abs(scale.z);
                Vector3 axis = Vector3.up;
                float halfHeight;
                if (capsule.direction == 0)
                {
                    axis = Vector3.right;
                    halfHeight = Mathf.Max(capsule.height * sx * 0.5f,
                        capsule.radius * Mathf.Max(sy, sz));
                }
                else if (capsule.direction == 2)
                {
                    axis = Vector3.forward;
                    halfHeight = Mathf.Max(capsule.height * sz * 0.5f,
                        capsule.radius * Mathf.Max(sx, sy));
                }
                else
                {
                    halfHeight = Mathf.Max(capsule.height * sy * 0.5f,
                        capsule.radius * Mathf.Max(sx, sz));
                }

                Vector3 center = transform.TransformPoint(capsule.center);
                Vector3 top = center + transform.TransformDirection(axis).normalized * halfHeight;
                return new Vector3(top.x, top.y + healthBarHeightOffset, top.z);
            }

            if (aimCollider != null)
            {
                Bounds b = aimCollider.bounds;
                return new Vector3(b.center.x, b.max.y + healthBarHeightOffset, b.center.z);
            }
            return transform.position + Vector3.up * (2.4f + healthBarHeightOffset);
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetRegistry()
    {
        active.Clear();
    }

    private void Awake()
    {
        hp = Mathf.Max(1f, maxHp);
        CacheReferences();
        CaptureGroundingBaseline();
    }

    private void OnEnable()
    {
        if (!active.Contains(this))
            active.Add(this);
    }

    private void OnDisable()
    {
        active.Remove(this);
    }

    private void CacheReferences()
    {
        if (renderers == null)
            renderers = GetComponentsInChildren<Renderer>(true);
        if (flashBlock == null)
            flashBlock = new MaterialPropertyBlock();
        if (aimCollider == null)
            aimCollider = GetComponent<Collider>();
    }

    public int CurrentWaypointIndex
    {
        get { return index; }
    }

    public bool ReachedEnd
    {
        get { return finished; }
    }

    private void Start()
    {
        positions = Waypoints.positions;

        if (positions == null || positions.Length == 0)
        {
            Debug.LogWarning("[Enemy] No waypoints were found.", this);
            enabled = false;
            return;
        }

        StartWalkAnimation();
    }

    private void Update()
    {
        if (dead || finished) return;

        float dt = Time.deltaTime;
        if (dt <= 0f) return;
        if (GameManager.Instance != null && !GameManager.Instance.IsPlaying) return;

        if (stunRemaining > 0f)
        {
            stunRemaining = Mathf.Max(0f, stunRemaining - dt);
            UpdateBurn(dt);
            UpdateHitFlash();
            return;
        }

        // Burns keep ticking even while a unit is stunned, and can finish an enemy
        // before its normal update runs for this frame.
        UpdateBurn(dt);
        if (dead || finished) return;

        if (supportHealer)
        {
            UpdateSupportHealing(dt);
            Move();
            UpdateHitFlash();
            return;
        }

        if (!UpdateCombat(dt))
            Move();
        UpdateHitFlash();
    }

    /// <summary>短时间持续伤害；同一敌人被多次点燃时刷新时长并保留更高的每秒伤害。</summary>
    public void ApplyBurn(float damagePerSecond, float duration)
    {
        if (dead || finished || damagePerSecond <= 0f || duration <= 0f) return;
        burnDamagePerSecond = Mathf.Max(burnDamagePerSecond, damagePerSecond);
        bool wasBurning = burnRemaining > 0f;
        burnRemaining = Mathf.Max(burnRemaining, duration);
        if (!wasBurning) burnTickTimer = 0.25f;
    }

    /// <summary>眩晕期间不移动、不攻击、不治疗，持续伤害仍然生效。</summary>
    public void ApplyStun(float seconds)
    {
        if (dead || finished || seconds <= 0f) return;
        stunRemaining = Mathf.Max(stunRemaining, seconds);
    }

    private void UpdateBurn(float dt)
    {
        if (burnRemaining <= 0f || dead || finished) return;
        burnRemaining = Mathf.Max(0f, burnRemaining - dt);
        burnTickTimer -= dt;
        while (burnTickTimer <= 0f && !dead && !finished)
        {
            burnTickTimer += 0.25f;
            float tickDamage = burnDamagePerSecond * 0.25f;
            TakeDamage(tickDamage, DamageType.Magical);
        }
        if (burnRemaining <= 0f)
        {
            burnDamagePerSecond = 0f;
            burnTickTimer = 0f;
        }
    }

    /// <summary>
    /// Configures difficulty-scaled combat values after the prefab has been instantiated.
    /// Keeps the model transform scale so placeholder prefabs of different sizes fit the tiles.
    /// </summary>
    public void Configure(EnemyDefinition definition, DifficultyDefinition difficulty, int startingWaypoint = 0,
        float endlessHealthMultiplier = 1f, float endlessAttackMultiplier = 1f, float endlessSpeedMultiplier = 1f)
    {
        if (definition == null) return;

        DisplayName = string.IsNullOrWhiteSpace(definition.displayName)
            ? "敌人"
            : definition.displayName;

        float hpMul = difficulty != null ? Mathf.Max(0.01f, difficulty.enemyHealthMultiplier) : 1f;
        float atkMul = difficulty != null ? Mathf.Max(0.01f, difficulty.enemyAttackMultiplier) : 1f;
        hpMul *= Mathf.Max(0.01f, endlessHealthMultiplier);
        atkMul *= Mathf.Max(0.01f, endlessAttackMultiplier);

        maxHp = Mathf.Max(1f, definition.maxHp * hpMul);
        hp = maxHp;
        speed = Mathf.Max(0f, definition.moveSpeed * Mathf.Max(0.01f, endlessSpeedMultiplier));
        attackDamage = Mathf.Max(0f, definition.attackDamage * atkMul);
        attackInterval = Mathf.Max(0.05f, definition.attackInterval);
        attackRange = Mathf.Max(0f, definition.attackRange);
        physicalDamageReductionPercent = Mathf.Clamp(definition.physicalDamageReductionPercent, 0, 90);
        magicalDamageReductionPercent = Mathf.Clamp(definition.magicalDamageReductionPercent, 0, 90);
        physicalDamageAmplificationPercent = Mathf.Clamp(definition.physicalDamageAmplificationPercent, 0, 200);
        magicalDamageAmplificationPercent = Mathf.Clamp(definition.magicalDamageAmplificationPercent, 0, 200);
        bounty = Mathf.Max(0, definition.bounty);
        ranged = definition.ranged;
        splashRadius = Mathf.Max(0f, definition.splashRadius);
        supportHealer = definition.supportHealer;
        healAmount = Mathf.Max(0f, definition.healAmount);
        healRadius = Mathf.Max(0f, definition.healRadius);
        healInterval = Mathf.Max(0.25f, definition.healInterval);
        healTimer = healInterval;
        boss = definition.boss;
        bossTriggerHealthPercent = Mathf.Clamp(definition.bossTriggerHealthPercent, 1f, 100f);
        bossStunRadius = Mathf.Max(0f, definition.bossStunRadius);
        bossStunSeconds = Mathf.Max(0f, definition.bossStunSeconds);
        bossSummonCount = Mathf.Max(0, definition.bossSummonCount);
        bossSummonKind = definition.bossSummonKind;
        bossPhaseTriggered = false;
        index = Mathf.Max(0, startingWaypoint);
        attackTimer = 0f;
        attackTarget = null;
        routeProgress = 0f;

        if (definition.visualScale > 0f)
            ApplyVisualScaleAndGrounding(definition.visualScale);
        else
            ApplyVisualScaleAndGrounding(1f);

        CacheReferences();
    }

    /// <summary>
    /// Stores the authored scale and the original positions of each visual child once, so
    /// configuring/reconfiguring an instance never accumulates a scale or a ground offset.
    /// </summary>
    private void CaptureGroundingBaseline()
    {
        if (groundingBaselineCaptured) return;

        sourceLocalScale = transform.localScale;
        var roots = new List<Transform>();
        var positions = new List<Vector3>();
        for (int i = 0; i < transform.childCount; i++)
        {
            Transform child = transform.GetChild(i);
            if (child.GetComponentInChildren<Renderer>(true) == null) continue;
            roots.Add(child);
            positions.Add(child.localPosition);
        }

        visualRoots = roots.ToArray();
        visualRootBasePositions = positions.ToArray();
        groundingBaselineCaptured = true;
    }

    /// <summary>
    /// The KayKit enemy prefabs were authored with a negative local Y on their visual
    /// child. Scaling the root by visualScale also shrinks that negative offset and drags
    /// the model into the terrain. After scaling, lift the visual subtree until its lowest
    /// mesh vertex sits on the waypoint ground, then fit the hit collider to the visible
    /// body so the health bar and projectile aim point also follow the corrected height.
    /// </summary>
    private void ApplyVisualScaleAndGrounding(float visualScale)
    {
        CaptureGroundingBaseline();
        transform.localScale = sourceLocalScale * Mathf.Max(0.01f, visualScale);
        for (int i = 0; i < visualRoots.Length; i++)
        {
            if (visualRoots[i] == null) continue;
            visualRoots[i].localPosition = visualRootBasePositions[i];
        }

        Physics.SyncTransforms();

        Bounds bounds;
        if (!TryGetVisualBounds(out bounds)) return;

        float groundY = transform.position.y + visualGroundClearance;
        float liftWorld = groundY - bounds.min.y;
        float scaleY = Mathf.Max(0.0001f, Mathf.Abs(transform.lossyScale.y));
        float liftLocal = liftWorld / scaleY;
        for (int i = 0; i < visualRoots.Length; i++)
        {
            if (visualRoots[i] == null) continue;
            Vector3 local = visualRoots[i].localPosition;
            local.y += liftLocal;
            visualRoots[i].localPosition = local;
        }

        if (TryGetVisualBounds(out bounds))
            FitColliderToVisual(bounds);

        renderers = GetComponentsInChildren<Renderer>(true);
        aimCollider = GetComponent<Collider>();
        Physics.SyncTransforms();
    }

    private bool TryGetVisualBounds(out Bounds bounds)
    {
        bounds = new Bounds(transform.position, Vector3.zero);
        bool hasBounds = false;
        Renderer[] all = GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < all.Length; i++)
        {
            Renderer r = all[i];
            if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
            if (!(r is MeshRenderer) && !(r is SkinnedMeshRenderer)) continue;
            if (!hasBounds)
            {
                bounds = r.bounds;
                hasBounds = true;
            }
            else
            {
                bounds.Encapsulate(r.bounds);
            }
        }

        return hasBounds;
    }

    private void FitColliderToVisual(Bounds bounds)
    {
        Vector3 scale = transform.lossyScale;
        float sx = Mathf.Max(0.0001f, Mathf.Abs(scale.x));
        float sy = Mathf.Max(0.0001f, Mathf.Abs(scale.y));
        float sz = Mathf.Max(0.0001f, Mathf.Abs(scale.z));
        Vector3 localCenter = transform.InverseTransformPoint(bounds.center);
        Vector3 localSize = new Vector3(bounds.size.x / sx, bounds.size.y / sy, bounds.size.z / sz);

        CapsuleCollider capsule = GetComponent<CapsuleCollider>();
        if (capsule != null)
        {
            float radius = capsule.radius;
            capsule.direction = 1;
            capsule.center = localCenter;
            capsule.height = Mathf.Max(localSize.y + 0.04f, radius * 2f + 0.04f);
            return;
        }

        BoxCollider box = GetComponent<BoxCollider>();
        if (box != null)
        {
            box.center = localCenter;
            box.size = new Vector3(Mathf.Max(0.2f, localSize.x),
                Mathf.Max(0.2f, localSize.y), Mathf.Max(0.2f, localSize.z));
        }
    }

    private bool UpdateCombat(float dt)
    {
        HeroBattleManager manager = HeroBattleManager.Instance;
        if (manager == null || manager.Content == null) return false;

        HeroUnit target = ValidateCurrentTarget(manager);
        if (target == null)
        {
            if (ranged)
                target = manager.FindRangedAttackTarget(transform.position, attackRange);
            if (target == null)
                target = manager.FindBlockingHero(transform.position);
        }

        if (target == null)
        {
            attackTarget = null;
            return false;
        }

        if (attackTarget != target)
        {
            attackTarget = target;
            attackTimer = Mathf.Max(0.05f, attackInterval * 0.5f);
        }

        Vector3 flat = target.transform.position - transform.position;
        flat.y = 0f;
        if (flat.sqrMagnitude > 0.0001f)
        {
            Quaternion look = Quaternion.LookRotation(flat.normalized, Vector3.up);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, look, turnSpeed * dt);
        }

        attackTimer -= dt;
        if (attackTimer <= 0f)
        {
            attackTimer = Mathf.Max(0.05f, attackInterval);
            DealAttack(target, manager);
        }
        return true;
    }

    private HeroUnit ValidateCurrentTarget(HeroBattleManager manager)
    {
        if (attackTarget == null || !attackTarget.IsAlive) return null;
        if (ranged)
        {
            float d = HeroBattleManager.FlatDistance(transform.position, attackTarget.transform.position);
            return d <= attackRange ? attackTarget : null;
        }

        if (!attackTarget.BlocksRoad) return null;
        float blockDistance = HeroBattleManager.FlatDistance(transform.position, attackTarget.transform.position);
        return blockDistance <= manager.Content.meleeBlockRange ? attackTarget : null;
    }

    private void UpdateSupportHealing(float dt)
    {
        healTimer -= dt;
        if (healTimer > 0f) return;
        healTimer = healInterval;
        if (healAmount <= 0f || healRadius <= 0f) return;

        List<Enemy> snapshot = new List<Enemy>(active);
        for (int i = 0; i < snapshot.Count; i++)
        {
            Enemy ally = snapshot[i];
            if (ally == null || ally == this || !ally.IsAlive) continue;
            if (ally.CurrentHp >= ally.MaxHp - 0.01f) continue;
            if (HeroBattleManager.FlatDistance(transform.position, ally.transform.position) > healRadius)
                continue;
            ally.ReceiveHealing(healAmount);
        }
    }

    /// <summary>Heal from a support enemy. Returns the health actually restored.</summary>
    public float ReceiveHealing(float amount)
    {
        if (dead || finished || amount <= 0f) return 0f;
        float before = hp;
        hp = Mathf.Min(maxHp, hp + amount);
        return hp - before;
    }

    private void DealAttack(HeroUnit target, HeroBattleManager manager)
    {
        if (target == null || !target.IsAlive) return;

        if (ranged && splashRadius > 0f)
        {
            Vector3 center = target.transform.position;
            List<HeroUnit> snapshot = new List<HeroUnit>(HeroUnit.All);
            for (int i = 0; i < snapshot.Count; i++)
            {
                HeroUnit hero = snapshot[i];
                if (hero == null || !hero.IsAlive) continue;
                if (HeroBattleManager.FlatDistance(center, hero.transform.position) <= splashRadius)
                    hero.TakeDamage(attackDamage);
            }
        }
        else
        {
            target.TakeDamage(attackDamage);
        }
    }

    private void Move()
    {
        // The tutorial used ">" here, which allowed index == positions.Length
        // to access the array once more and throw IndexOutOfRangeException.
        if (finished || index >= positions.Length)
            return;

        Vector3 target = positions[index].position;
        Vector3 direction = target - transform.position;
        Vector3 flatDirection = new Vector3(direction.x, 0f, direction.z);

        if (flatDirection.sqrMagnitude > 0.0001f)
        {
            Quaternion lookRotation = Quaternion.LookRotation(flatDirection.normalized, Vector3.up);
            transform.rotation = Quaternion.RotateTowards(
                transform.rotation, lookRotation, turnSpeed * Time.deltaTime);
        }

        Vector3 before = transform.position;
        // MoveTowards removes the overshoot that could happen with Translate
        // at a high frame rate or a high speed.
        transform.position = Vector3.MoveTowards(
            transform.position, target, speed * Time.deltaTime);
        routeProgress += Vector3.Distance(before, transform.position);

        if ((target - transform.position).sqrMagnitude < 0.000001f)
        {
            index++;

            if (index >= positions.Length)
            {
                finished = true;
                Debug.Log("[Enemy] " + name + " reached End.", this);
                if (HeroBattleManager.Instance != null)
                    HeroBattleManager.Instance.NotifyEnemyLeaked(this);
                else if (GameManager.Instance != null)
                    GameManager.Instance.NotifyEnemyReachedEnd(this);
                enabled = false;
                Destroy(gameObject);
            }
        }
    }

    private void StartWalkAnimation()
    {
        if (walkClip == null)
            return;

        animationHost = GetComponentInChildren<Animation>(true);
        if (animationHost == null)
            animationHost = gameObject.AddComponent<Animation>();

        string clipName = walkClip.name;
        if (animationHost.GetClip(clipName) == null)
            animationHost.AddClip(walkClip, clipName);

        animationHost.wrapMode = WrapMode.Loop;
        animationHost.clip = walkClip;
        animationHost.Play(clipName);
    }

    /// <summary>
    /// 受到伤害。伤害会先扣血并触发短暂高光；血量归零时播放该敌人的死亡特效。
    /// 已经死亡或已到达终点的敌人不会重复结算。
    /// </summary>
    public void TakeDamage(float amount, DamageType damageType = DamageType.Physical)
    {
        if (dead || finished || amount <= 0f)
            return;

        float multiplier = GetIncomingDamageMultiplier(damageType);
        HeroBattleManager manager = HeroBattleManager.Instance;
        if (manager != null)
            multiplier *= manager.GetEnemyVulnerabilityMultiplier();
        hp -= amount * multiplier;
        if (hp <= 0f)
        {
            Die();
            return;
        }

        hitFlashEnd = Time.time + hitFlashTime;
        if (!hitFlashActive)
            SetHitFlash(true);

        if (boss && !bossPhaseTriggered && hp / Mathf.Max(1f, maxHp) <= bossTriggerHealthPercent / 100f)
        {
            bossPhaseTriggered = true;
            TriggerBossPhase();
        }
    }

    private void TriggerBossPhase()
    {
        HeroBattleManager manager = HeroBattleManager.Instance;
        if (manager == null) return;

        int stunned = 0;
        List<HeroUnit> heroes = new List<HeroUnit>(HeroUnit.All);
        for (int i = 0; i < heroes.Count; i++)
        {
            HeroUnit hero = heroes[i];
            if (hero == null || !hero.IsAlive) continue;
            if (HeroBattleManager.FlatDistance(transform.position, hero.transform.position) > bossStunRadius)
                continue;
            hero.Stun(bossStunSeconds);
            stunned++;
        }

        if (bossSummonCount > 0)
            manager.SpawnBossReinforcements(bossSummonKind, transform.position, bossSummonCount, Mathf.Max(0, index));

        manager.SetNotice("食人魔酋长狂暴！震晕 " + stunned + " 位英雄，并召唤援军");
    }

    private void Die()
    {
        dead = true;
        hp = 0f;
        active.Remove(this);

        Collider col = GetComponent<Collider>();
        if (col != null)
            col.enabled = false;

        if (deathEffect != null)
        {
            GameObject fx = Instantiate(
                deathEffect,
                transform.position + Vector3.up * deathEffectHeight,
                Quaternion.identity);
            fx.transform.localScale = Vector3.one * deathEffectScale;
        }

        if (HeroBattleManager.Instance != null)
            HeroBattleManager.Instance.NotifyEnemyKilled(this);

        Destroy(gameObject);
    }

    /// <summary>沿当前路线预测 seconds 秒后根节点的位置，用于炮弹预判和子弹提前量。</summary>
    public Vector3 PredictPosition(float seconds)
    {
        if (positions == null || positions.Length == 0)
            return transform.position + transform.forward * (speed * Mathf.Max(0f, seconds));

        Vector3 pos = transform.position;
        int i = index;
        float remaining = Mathf.Max(0f, seconds) * Mathf.Max(0f, speed);

        while (remaining > 0f && i < positions.Length)
        {
            Vector3 target = positions[i].position;
            Vector3 delta = target - pos;
            float distance = delta.magnitude;
            if (distance <= 0.0001f)
            {
                i++;
                continue;
            }

            if (distance <= remaining)
            {
                pos = target;
                remaining -= distance;
                i++;
            }
            else
            {
                pos += delta / distance * remaining;
                remaining = 0f;
            }
        }

        return pos;
    }

    private void UpdateHitFlash()
    {
        if (hitFlashActive && Time.time >= hitFlashEnd)
            SetHitFlash(false);
    }

    private void SetHitFlash(bool on)
    {
        hitFlashActive = on;
        if (renderers == null || flashBlock == null)
            return;

        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer r = renderers[i];
            if (r == null)
                continue;
            r.GetPropertyBlock(flashBlock);
            flashBlock.SetColor("_EmissionColor", on ? hitFlashColor : Color.black);
            r.SetPropertyBlock(flashBlock);
        }
    }

    public void SetSpeed(float newSpeed)
    {
        speed = Mathf.Max(0f, newSpeed);
    }

    /// <summary>
    /// Applies difficulty scaling once, immediately after the enemy has been spawned.
    /// The current HP is scaled together with max HP so enemies never start below full health.
    /// </summary>
    public void ScaleVitality(float hpMultiplier, float speedMultiplier)
    {
        float healthFactor = Mathf.Max(0.01f, hpMultiplier);
        maxHp = Mathf.Max(1f, maxHp * healthFactor);
        hp = Mathf.Max(1f, hp * healthFactor);
        speed = Mathf.Max(0f, speed * Mathf.Max(0f, speedMultiplier));
    }

}
