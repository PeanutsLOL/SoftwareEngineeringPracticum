using UnityEngine;

/// <summary>
/// Collects the ordered waypoint children so enemies can follow the road.
/// </summary>
public class Waypoints : MonoBehaviour
{
    public static Transform[] positions;

    private void Awake()
    {
        positions = new Transform[transform.childCount];
        for (int i = 0; i < positions.Length; i++)
        {
            positions[i] = transform.GetChild(i);
        }
    }
}
