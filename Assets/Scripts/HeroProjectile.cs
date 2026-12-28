using UnityEngine;

public enum HeroProjectileStyle
{
    ArcherArrow,
    MageOrb
}

/// <summary>
/// A lightweight unlit stand-in for an arrow or spell. Archer arrows are slender
/// cylinders that deal single-target damage; mage orbs are spheres that splash on
/// arrival. No animation asset is required.
/// </summary>
public class HeroProjectile : MonoBehaviour
{
    private HeroBattleManager manager;
    private Enemy target;
    private HeroProjectileStyle style;
    private float damage;
    private float speed;
    private float radius;
    private DamageType damageType;
    private Vector3 lastTargetPoint;
    private bool hasTargetPoint;
    private Material material;

    public static HeroProjectile Launch(HeroBattleManager manager, Vector3 from, Enemy target, float damage,
        float speed, HeroProjectileStyle style, Color color, float splashRadius,
        DamageType damageType = DamageType.Physical)
    {
        if (manager == null) return null;

        GameObject go = new GameObject("HeroProjectile_" + style);
        go.transform.SetParent(manager.transform, true);
        go.transform.position = from;

        HeroProjectile projectile = go.AddComponent<HeroProjectile>();
        projectile.manager = manager;
        projectile.target = target;
        projectile.style = style;
        projectile.damage = Mathf.Max(0f, damage);
        projectile.speed = Mathf.Max(0.1f, speed);
        projectile.radius = splashRadius;
        projectile.damageType = damageType;
        projectile.hasTargetPoint = target != null;
        if (target != null)
            projectile.lastTargetPoint = style == HeroProjectileStyle.ArcherArrow
                ? target.AimPoint
                : target.transform.position;
        projectile.BuildVisual(color);
        return projectile;
    }

    private void BuildVisual(Color color)
    {
        GameObject visual = GameObject.CreatePrimitive(
            style == HeroProjectileStyle.ArcherArrow ? PrimitiveType.Cylinder : PrimitiveType.Sphere);
        visual.name = style == HeroProjectileStyle.ArcherArrow ? "Arrow" : "SpellOrb";
        visual.transform.SetParent(transform, false);
        visual.transform.localPosition = Vector3.zero;
        visual.transform.localRotation = Quaternion.identity;

        Collider collider = visual.GetComponent<Collider>();
        if (collider != null)
            Destroy(collider);

        if (style == HeroProjectileStyle.ArcherArrow)
            visual.transform.localScale = new Vector3(0.075f, 0.27f, 0.075f);
        else
            visual.transform.localScale = new Vector3(0.36f, 0.36f, 0.36f);

        Renderer renderer = visual.GetComponent<Renderer>();
        Shader shader = Shader.Find("Standard");
        if (shader == null) shader = Shader.Find("Sprites/Default");
        if (shader == null) shader = Shader.Find("UI/Default");
        if (shader == null) shader = Shader.Find("Hidden/Internal-Colored");
        if (shader != null)
        {
            material = new Material(shader);
            material.color = color;
            if (material.HasProperty("_Glossiness")) material.SetFloat("_Glossiness", 0.12f);
            if (material.HasProperty("_Color")) material.SetColor("_Color", color);
            if (material.HasProperty("_EmissionColor"))
            {
                material.EnableKeyword("_EMISSION");
                material.SetColor("_EmissionColor", color * 0.45f);
            }
            renderer.sharedMaterial = material;
        }
    }

    private void Update()
    {
        if (manager == null)
        {
            Destroy(gameObject);
            return;
        }

        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        if (target != null && target.IsAlive)
        {
            lastTargetPoint = style == HeroProjectileStyle.ArcherArrow
                ? target.AimPoint
                : target.transform.position;
            hasTargetPoint = true;
        }

        Vector3 destination = hasTargetPoint ? lastTargetPoint : transform.position;
        Vector3 delta = destination - transform.position;
        float step = speed * dt;
        if (delta.sqrMagnitude <= step * step)
        {
            transform.position = destination;
            Impact();
            Destroy(gameObject);
            return;
        }

        Vector3 direction = delta.normalized;
        transform.position += direction * step;
        if (style == HeroProjectileStyle.ArcherArrow)
            transform.rotation = Quaternion.FromToRotation(Vector3.up, direction);
        else
            transform.Rotate(Vector3.one, 240f * dt, Space.Self);
    }

    private void Impact()
    {
        if (manager == null) return;

        if (style == HeroProjectileStyle.ArcherArrow)
        {
            if (target != null && target.IsAlive)
                target.TakeDamage(damage, damageType);
        }
        else
        {
            manager.DealAreaDamage(lastTargetPoint, Mathf.Max(0.1f, radius), damage, damageType);
        }
    }

    private void OnDestroy()
    {
        if (material != null)
            Destroy(material);
    }
}
