using UnityEngine;

public enum BattleSkillFxKind
{
    FireOil,
    Rockfall
}

/// <summary>
/// Lightweight world-space feedback for the two manual battle skills.
/// It fades the ground ring and drops the rock before removing its temporary
/// materials and GameObject, so skill casting does not need authored prefabs.
/// </summary>
public class BattleSkillFx : MonoBehaviour
{
    public BattleSkillFxKind kind;
    public float lifetime = 0.85f;
    public float rockFallDuration = 0.24f;
    public Transform fallingRock;
    public Vector3 rockStart;
    public Vector3 rockEnd;
    public LineRenderer ring;
    public Color ringColor = Color.white;
    public Material[] ownedMaterials;

    private float age;
    private bool started;
    private bool landed;

    private void Start()
    {
        started = true;
        if (kind == BattleSkillFxKind.Rockfall && ring != null)
            ring.enabled = false;
    }

    private void Update()
    {
        if (!started) return;
        float dt = Time.deltaTime;
        if (dt <= 0f) return;
        age += dt;

        if (kind == BattleSkillFxKind.Rockfall && fallingRock != null)
        {
            float t = Mathf.Clamp01(age / Mathf.Max(0.05f, rockFallDuration));
            fallingRock.position = Vector3.Lerp(rockStart, rockEnd, t * t);
            fallingRock.Rotate(240f * dt, 360f * dt, 120f * dt, Space.World);
            if (t >= 1f)
            {
                landed = true;
                fallingRock.gameObject.SetActive(false);
                if (ring != null) ring.enabled = true;
            }
        }

        if (ring != null)
        {
            float alpha = Mathf.Clamp01(1f - age / Mathf.Max(0.05f, lifetime));
            Color c = new Color(ringColor.r, ringColor.g, ringColor.b, ringColor.a * alpha);
            ring.startColor = c;
            ring.endColor = new Color(c.r, c.g, c.b, c.a * 0.35f);
            float pulse = landed ? 1f + Mathf.Clamp01((age - rockFallDuration) * 1.3f) * 0.35f : 1f;
            ring.transform.localScale = new Vector3(pulse, 1f, pulse);
        }

        if (age >= lifetime)
            Destroy(gameObject);
    }

    private void OnDestroy()
    {
        if (ownedMaterials == null) return;
        for (int i = 0; i < ownedMaterials.Length; i++)
            if (ownedMaterials[i] != null) Destroy(ownedMaterials[i]);
    }
}
