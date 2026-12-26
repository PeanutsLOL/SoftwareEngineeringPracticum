using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Lightweight runtime-only visual feedback for the two shared tactical skills.
/// Uses LineRenderers (no colliders) so skill effects never intercept map clicks.
/// </summary>
public class BattleSkillFx : MonoBehaviour
{
    private static readonly List<BattleSkillFx> active = new List<BattleSkillFx>();
    public static int ActiveCount { get { return active.Count; } }

    private float duration;
    private float elapsed;
    private float radius;
    private Color color;
    private LineRenderer outer;
    private LineRenderer inner;
    private Material material;

    public static void PlayOil(Vector3 point, float radius)
    {
        Create(point, radius, new Color(0.96f, 0.48f, 0.18f, 1f), 0.85f, true);
    }

    public static void PlayRock(Vector3 point, float radius)
    {
        Create(point, radius, new Color(0.86f, 0.83f, 0.74f, 1f), 0.65f, false);
    }

    private static void Create(Vector3 point, float radius, Color color, float duration, bool doubleRing)
    {
        GameObject go = new GameObject("BattleSkillFx");
        go.transform.position = new Vector3(point.x, 0.14f, point.z);
        BattleSkillFx fx = go.AddComponent<BattleSkillFx>();
        fx.duration = Mathf.Max(0.1f, duration);
        fx.radius = Mathf.Max(0.1f, radius);
        fx.color = color;
        fx.outer = fx.BuildRing("Outer", 0.18f);
        if (doubleRing) fx.inner = fx.BuildRing("Inner", 0.10f);
        active.Add(fx);
    }

    private LineRenderer BuildRing(string ringName, float width)
    {
        GameObject go = new GameObject(ringName);
        go.transform.SetParent(transform, false);
        LineRenderer ring = go.AddComponent<LineRenderer>();
        ring.useWorldSpace = false;
        ring.loop = true;
        ring.positionCount = 48;
        ring.widthMultiplier = width;
        ring.alignment = LineAlignment.View;
        ring.textureMode = LineTextureMode.Stretch;
        ring.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        ring.receiveShadows = false;
        Shader shader = Resources.Load<Shader>("HeroDefenseRangeRing");
        if (shader == null) shader = Shader.Find("Sprites/Default");
        if (shader != null)
        {
            if (material == null) material = new Material(shader);
            ring.material = material;
        }
        ring.startColor = color;
        ring.endColor = color;
        return ring;
    }

    private void Update()
    {
        elapsed += Time.deltaTime;
        float t = Mathf.Clamp01(elapsed / duration);
        float scale = outer != null ? outer.transform.localScale.x : 1f;
        float currentRadius = radius * Mathf.Lerp(0.35f, 1f, Mathf.Sqrt(t));
        SetRing(outer, currentRadius, 1f - t * 0.75f);
        if (inner != null) SetRing(inner, currentRadius * 0.58f, (1f - t) * 0.8f);
        if (elapsed >= duration)
        {
            active.Remove(this);
            if (material != null) Destroy(material);
            Destroy(gameObject);
        }
    }

    private void SetRing(LineRenderer ring, float ringRadius, float alpha)
    {
        if (ring == null) return;
        for (int i = 0; i < ring.positionCount; i++)
        {
            float angle = Mathf.PI * 2f * i / ring.positionCount;
            ring.SetPosition(i, new Vector3(Mathf.Cos(angle) * ringRadius, 0f, Mathf.Sin(angle) * ringRadius));
        }
        Color c = color;
        c.a = Mathf.Clamp01(alpha);
        ring.startColor = c;
        ring.endColor = new Color(c.r, c.g, c.b, c.a * 0.35f);
    }

    private void OnDestroy()
    {
        active.Remove(this);
        if (material != null) Destroy(material);
    }
}

/// <summary>Persistent amber ring that follows a manually focused archer/mage target.</summary>
public class ManualLockMarker : MonoBehaviour
{
    private Enemy target;
    private Color color = new Color(0.96f, 0.74f, 0.28f, 1f);
    private LineRenderer ring;

    public void SetTarget(Enemy enemy, Color tint)
    {
        target = enemy;
        color = tint;
        if (ring == null) Build();
    }

    private void Build()
    {
        GameObject go = new GameObject("LockRing");
        go.transform.SetParent(transform, false);
        ring = go.AddComponent<LineRenderer>();
        ring.useWorldSpace = true;
        ring.loop = true;
        ring.positionCount = 40;
        ring.widthMultiplier = 0.11f;
        ring.alignment = LineAlignment.View;
        ring.textureMode = LineTextureMode.Stretch;
        ring.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        ring.receiveShadows = false;
        Shader shader = Resources.Load<Shader>("HeroDefenseRangeRing");
        if (shader == null) shader = Shader.Find("Sprites/Default");
        if (shader != null) ring.material = new Material(shader);
        ring.startColor = color;
        ring.endColor = color;
    }

    private void LateUpdate()
    {
        if (target == null || !target.IsAlive || ring == null)
        {
            if (ring != null) ring.enabled = false;
            return;
        }
        ring.enabled = true;
        Vector3 center = target.transform.position;
        center.y += 0.16f;
        float radius = Mathf.Max(0.45f, target.HitRadius + 0.36f + Mathf.Sin(Time.unscaledTime * 4.5f) * 0.035f);
        for (int i = 0; i < ring.positionCount; i++)
        {
            float angle = Mathf.PI * 2f * i / ring.positionCount;
            ring.SetPosition(i, center + new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius));
        }
        ring.startColor = color;
        ring.endColor = new Color(color.r, color.g, color.b, 0.45f);
    }

    private void OnDestroy()
    {
        if (ring != null && ring.material != null) Destroy(ring.material);
    }
}
