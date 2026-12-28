using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// One deployed defender. The unit owns combat behaviour (attacks, healing, cooldowns,
/// ability counters and health) and forwards roster/currency/selection changes to
/// HeroBattleManager. All numbers come from its HeroDefinition.
/// </summary>
public class HeroUnit : MonoBehaviour
{
    public static readonly List<HeroUnit> All = new List<HeroUnit>();

    public HeroDefinition Definition { get; private set; }
    public HeroBattleManager Manager { get; private set; }
    public MapCube Host { get; private set; }
    public int Level { get; private set; }
    public float CurrentHp { get; private set; }
    public int InvestedCost { get; private set; }
    public bool IsAlive { get; private set; }

    public float MaxHp
    {
        get
        {
            if (Definition == null || Definition.maxHp == null || Definition.maxHp.Length == 0) return 1f;
            int index = Mathf.Clamp(Level, 0, Definition.maxHp.Length - 1);
            return Manager != null
                ? Manager.GetHeroMaxHp(Definition, index)
                : Definition.maxHp[index];
        }
    }

    public float Power
    {
        get
        {
            if (Definition == null || Definition.power == null || Definition.power.Length == 0) return 0f;
            int index = Mathf.Clamp(Level, 0, Definition.power.Length - 1);
            return Manager != null
                ? Manager.GetHeroPower(Definition, index)
                : Definition.power[index];
        }
    }

    public float AttackInterval
    {
        get
        {
            if (Definition == null || Definition.interval == null || Definition.interval.Length == 0) return 1f;
            int index = Mathf.Clamp(Level, 0, Definition.interval.Length - 1);
            return Manager != null
                ? Manager.GetHeroAttackInterval(Definition, index)
                : Definition.interval[index];
        }
    }

    public float CurrentRange
    {
        get
        {
            if (Definition == null || Definition.range == null || Definition.range.Length == 0) return 0f;
            int index = Mathf.Clamp(Level, 0, Definition.range.Length - 1);
            return Manager != null
                ? Manager.GetEffectiveRange(Definition, index, Host)
                : Definition.range[index];
        }
    }

    public int DamageReductionPercent
    {
        get
        {
            if (Definition == null || Definition.damageReductionPercent == null ||
                Definition.damageReductionPercent.Length == 0)
                return 0;
            return Definition.damageReductionPercent[Mathf.Clamp(Level, 0, Definition.damageReductionPercent.Length - 1)];
        }
    }

    public bool IsMaxLevel
    {
        get
        {
            if (Definition == null || Definition.maxHp == null) return true;
            return Level >= Definition.maxHp.Length - 1;
        }
    }

    public bool BlocksRoad
    {
        get
        {
            return IsAlive && Definition != null && Definition.role == HeroRole.Melee &&
                   Host != null && Host.slot == MapCubeSlot.StoneRoad;
        }
    }

    public float HealthFraction
    {
        get { return MaxHp > 0f ? Mathf.Clamp01(CurrentHp / MaxHp) : 0f; }
    }

    public bool IsStunned
    {
        get { return IsAlive && Time.time < stunUntil; }
    }

    public float StunRemaining
    {
        get { return IsAlive ? Mathf.Max(0f, stunUntil - Time.time) : 0f; }
    }

    public Vector3 Center
    {
        get { return transform.position; }
    }

    public Vector3 HealthBarAnchor
    {
        get { return transform.position + healthBarOffset; }
    }

    private Vector3 healthBarOffset = new Vector3(0f, 2.2f, 0f);
    private float attackTimer;
    private int attacksMade;
    private float stunUntil;
    private const float TurnSpeedDegrees = 360f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetRegistry()
    {
        All.Clear();
    }

    public void Setup(HeroDefinition definition, HeroBattleManager manager, MapCube host, int startLevel,
        int deployedCost = -1)
    {
        Definition = definition;
        Manager = manager;
        Host = host;
        Level = Mathf.Clamp(startLevel, 0, definition.maxHp.Length - 1);
        CurrentHp = MaxHp;
        InvestedCost = deployedCost >= 0 ? deployedCost : definition.cost;
        IsAlive = true;

        if (!All.Contains(this)) All.Add(this);
        if (host != null) host.heroUnit = this;
        name = "Hero_" + definition.kind;

        if (definition.visualScale > 0f)
            transform.localScale *= definition.visualScale;

        SnapFacing(SpawnFacingPosition());
        CacheHealthBarAnchor();
    }

    private void CacheHealthBarAnchor()
    {
        Renderer[] renderers = GetComponentsInChildren<Renderer>(true);
        bool found = false;
        Bounds bounds = new Bounds();
        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer r = renderers[i];
            if (r == null) continue;
            if (!found)
            {
                bounds = r.bounds;
                found = true;
            }
            else
            {
                bounds.Encapsulate(r.bounds);
            }
        }

        Vector3 pos = transform.position;
        healthBarOffset = found
            ? new Vector3(bounds.center.x - pos.x, bounds.max.y - pos.y + 0.24f, bounds.center.z - pos.z)
            : new Vector3(0f, 2.2f, 0f);
    }

    private void Update()
    {
        if (!IsAlive || Definition == null || Manager == null)
            return;

        float dt = Time.deltaTime;
        if (dt <= 0f)
            return;

        if (GameManager.Instance != null && !GameManager.Instance.IsPlaying)
            return;

        if (Time.time < stunUntil)
            return;

        attackTimer -= dt;

        if (Definition.role == HeroRole.Healer)
            UpdateHealer();
        else
            UpdateAttacker();
    }

    private void UpdateAttacker()
    {
        Enemy target = Manager.FindAttackTarget(this);
        bool hasTarget = target != null && target.IsAlive;
        Enemy priority = Manager.GetPriorityTarget(this);

        // Track the current target between swings. With nothing to attack,
        // settle back toward the enemy spawn so idle defenders always look
        // toward the direction the next wave will come from. A locked priority
        // target that is outside range is still watched while the unit waits.
        FaceTowards(hasTarget
            ? target.transform.position
            : (priority != null && priority.IsAlive ? priority.transform.position : SpawnFacingPosition()));
        if (!hasTarget)
            return;

        if (attackTimer > 0f)
            return;

        attackTimer = AttackInterval;
        attacksMade++;

        switch (Definition.kind)
        {
            case HeroKind.ShieldGuard:
                target.TakeDamage(Power, DamageType.Physical);
                break;

            case HeroKind.Warrior:
                DealWarriorCleave(target);
                break;

            case HeroKind.Cavalry:
                DealCavalryAttack(target);
                break;

            case HeroKind.Archer:
                HeroProjectile.Launch(Manager, MuzzlePosition(), target, Power, 27f,
                    HeroProjectileStyle.ArcherArrow, Definition.accent, 0f, DamageType.Physical);
                break;

            case HeroKind.Mage:
                HeroProjectile.Launch(Manager, MuzzlePosition(), target, Power, 19f,
                    HeroProjectileStyle.MageOrb, Definition.accent,
                    Definition.aoeRadius != null && Definition.aoeRadius.Length > 0
                        ? Definition.aoeRadius[Mathf.Clamp(Level, 0, Definition.aoeRadius.Length - 1)]
                        : 2f, DamageType.Magical);
                break;
        }
    }

    private void UpdateHealer()
    {
        HeroUnit ally = Manager.FindHealTarget(this, CurrentRange);
        FaceTowards(ally != null ? ally.transform.position : SpawnFacingPosition());
        if (ally == null)
            return;

        if (attackTimer > 0f)
            return;

        float missing = ally.MaxHp - ally.CurrentHp;
        if (missing <= 0.01f)
            return;

        ally.ReceiveHeal(Mathf.Min(Power, missing));
        attackTimer = AttackInterval;
    }

    private Vector3 SpawnFacingPosition()
    {
        return Manager != null ? Manager.SpawnPoint : transform.position + Vector3.forward;
    }

    private void SnapFacing(Vector3 worldPosition)
    {
        Quaternion facing;
        if (TryGetFacing(worldPosition, out facing))
            transform.rotation = facing;
    }

    private void FaceTowards(Vector3 worldPosition)
    {
        Quaternion facing;
        if (!TryGetFacing(worldPosition, out facing))
            return;

        transform.rotation = Quaternion.RotateTowards(
            transform.rotation, facing, TurnSpeedDegrees * Time.deltaTime);
    }

    private bool TryGetFacing(Vector3 worldPosition, out Quaternion facing)
    {
        Vector3 flat = worldPosition - transform.position;
        flat.y = 0f;
        if (flat.sqrMagnitude < 0.0001f)
        {
            facing = transform.rotation;
            return false;
        }

        facing = Quaternion.LookRotation(flat.normalized, Vector3.up);
        return true;
    }

    private void DealWarriorCleave(Enemy primary)
    {
        primary.TakeDamage(Power, DamageType.Physical);
        int extra = Mathf.Max(0,
            Definition.cleaveTargets != null && Definition.cleaveTargets.Length > 0
                ? Definition.cleaveTargets[Mathf.Clamp(Level, 0, Definition.cleaveTargets.Length - 1)] - 1
                : 0);
        if (extra <= 0) return;

        List<Enemy> nearby = Manager.GetLivingEnemies();
        Vector3 pivot = primary != null ? primary.transform.position : transform.position;
        nearby.Sort((a, b) =>
        {
            if (a == primary) return 1;
            if (b == primary) return -1;
            float da = (a.transform.position - pivot).sqrMagnitude;
            float db = (b.transform.position - pivot).sqrMagnitude;
            return da.CompareTo(db);
        });

        float secondaryFactor = Manager.Content != null ? Manager.Content.cleaveSecondaryFactor : 0.5f;
        int hit = 0;
        for (int i = 0; i < nearby.Count && hit < extra; i++)
        {
            Enemy e = nearby[i];
            if (e == null || e == primary || !e.IsAlive) continue;
            if (!Manager.IsInRange(this, e, CurrentRange)) continue;
            e.TakeDamage(Power * secondaryFactor, DamageType.Physical);
            hit++;
        }
    }

    private void DealCavalryAttack(Enemy primary)
    {
        primary.TakeDamage(Power, DamageType.Physical);
        if (attacksMade % 3 != 0) return;

        float radius = Definition.aoeRadius != null && Definition.aoeRadius.Length > 0 &&
                       Definition.aoeRadius[Mathf.Clamp(Level, 0, Definition.aoeRadius.Length - 1)] > 0f
            ? Definition.aoeRadius[Mathf.Clamp(Level, 0, Definition.aoeRadius.Length - 1)]
            : Manager.Content.cavalrySplashRadius;
        float factor = Manager.Content.cavalrySplashFactor;

        List<Enemy> nearby = Manager.GetLivingEnemies();
        for (int i = 0; i < nearby.Count; i++)
        {
            Enemy e = nearby[i];
            if (e == null || e == primary || !e.IsAlive) continue;
            if (HeroBattleManager.FlatDistance(e.transform.position, primary.transform.position) > radius) continue;
            e.TakeDamage(Power * factor, DamageType.Physical);
        }
    }

    private Vector3 MuzzlePosition()
    {
        return transform.position + Vector3.up * 1.35f;
    }

    public void ReceiveHeal(float amount)
    {
        if (!IsAlive || amount <= 0f) return;
        CurrentHp = Mathf.Min(MaxHp, CurrentHp + amount);
    }

    /// <summary>
    /// Stops attacks, healing and facing updates for the requested duration.
    /// Timers continue from where they were when the unit recovers.
    /// </summary>
    public void Stun(float seconds)
    {
        if (!IsAlive || seconds <= 0f) return;
        stunUntil = Mathf.Max(stunUntil, Time.time + seconds);
    }

    public void TakeDamage(float amount)
    {
        if (!IsAlive || amount <= 0f) return;
        float multiplier = 1f - Mathf.Clamp(DamageReductionPercent, 0, 90) / 100f;
        CurrentHp -= amount * multiplier;
        if (CurrentHp <= 0f)
            Die();
    }

    /// <summary>Called by the manager after it has validated the purchase.</summary>
    public void ApplyUpgrade(int upgradeCostPaid = -1)
    {
        if (Definition == null || IsMaxLevel) return;
        float oldMax = MaxHp;
        Level = Mathf.Min(Level + 1, Definition.maxHp.Length - 1);
        float delta = MaxHp - oldMax;
        CurrentHp = Mathf.Min(MaxHp, CurrentHp + delta);
        InvestedCost += upgradeCostPaid >= 0 ? upgradeCostPaid : Definition.upgradeCost;
    }

    public void AddInvestedCost(int amount)
    {
        InvestedCost = Mathf.Max(0, InvestedCost + Mathf.Max(0, amount));
    }

    private void Die()
    {
        if (!IsAlive) return;
        CurrentHp = 0f;
        IsAlive = false;
        if (Manager != null) Manager.NotifyHeroDied(this);
        if (this != null) Destroy(gameObject);
    }

    /// <summary>Voluntary retreat: use the normal 8 second cooldown but no death penalty.</summary>
    public void Retreat()
    {
        if (!IsAlive) return;
        IsAlive = false;
        if (Manager != null) Manager.NotifyHeroRetreated(this);
        if (this != null) Destroy(gameObject);
    }

    private void OnDisable()
    {
        All.Remove(this);
    }

    private void OnDestroy()
    {
        All.Remove(this);
        if (Host != null && Host.heroUnit == this)
            Host.heroUnit = null;
    }
}
