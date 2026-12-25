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

    // ---- Hero-defense combat data (filled by Configure from DefenseContent) ----
    private float attackDamage;
    private float attackInterval = 1f;
    private float attackRange = 0f;
    private float splashRadius;
    private int damageReductionPercent;
    private int bounty;
    private bool ranged;
    private float attackTimer;
    private float routeProgress;
    private HeroUnit attackTarget;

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
    public int DamageReductionPercent { get { return damageReductionPercent; } }
    public float SplashRadius { get { return splashRadius; } }
    public bool IsRanged { get { return ranged; } }
    public float RouteProgress { get { return routeProgress; } }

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

        if (!UpdateCombat(dt))
            Move();
        UpdateHitFlash();
    }

    /// <summary>
    /// Configures difficulty-scaled combat values after the prefab has been instantiated.
    /// Keeps the model transform scale so placeholder prefabs of different sizes fit the tiles.
    /// </summary>
    public void Configure(EnemyDefinition definition, DifficultyDefinition difficulty)
    {
        if (definition == null) return;

        DisplayName = string.IsNullOrWhiteSpace(definition.displayName)
            ? "敌人"
            : definition.displayName;

        float hpMul = difficulty != null ? Mathf.Max(0.01f, difficulty.enemyHealthMultiplier) : 1f;
        float atkMul = difficulty != null ? Mathf.Max(0.01f, difficulty.enemyAttackMultiplier) : 1f;

        maxHp = Mathf.Max(1f, definition.maxHp * hpMul);
        hp = maxHp;
        speed = Mathf.Max(0f, definition.moveSpeed);
        attackDamage = Mathf.Max(0f, definition.attackDamage * atkMul);
        attackInterval = Mathf.Max(0.05f, definition.attackInterval);
        attackRange = Mathf.Max(0f, definition.attackRange);
        damageReductionPercent = Mathf.Clamp(definition.damageReductionPercent, 0, 90);
        bounty = Mathf.Max(0, definition.bounty);
        ranged = definition.ranged;
        splashRadius = Mathf.Max(0f, definition.splashRadius);
        attackTimer = 0f;
        attackTarget = null;
        routeProgress = 0f;

        if (definition.visualScale > 0f)
            transform.localScale *= definition.visualScale;

        CacheReferences();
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
    public void TakeDamage(float amount)
    {
        if (dead || finished || amount <= 0f)
            return;

        float multiplier = 1f - Mathf.Clamp(damageReductionPercent, 0, 90) / 100f;
        hp -= amount * multiplier;
        if (hp > 0f)
        {
            hitFlashEnd = Time.time + hitFlashTime;
            if (!hitFlashActive)
                SetHitFlash(true);
            return;
        }

        Die();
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
