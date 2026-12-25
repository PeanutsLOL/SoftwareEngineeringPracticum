using UnityEngine;

/// <summary>一次性粒子特效在指定时间后自动回收。</summary>
public class VfxLifetime : MonoBehaviour
{
    [Min(0.05f)] public float lifetime = 2.2f;

    private void Start()
    {
        Destroy(gameObject, Mathf.Max(0.05f, lifetime));
    }
}
