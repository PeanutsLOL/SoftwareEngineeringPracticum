using System.Globalization;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>Read-only probe used before moving path-side build pads.</summary>
public static class CanyonGroundProbe
{
    private static readonly Vector2[] Candidates =
    {
        new Vector2(7.0f, -11.0f), new Vector2(6.5f, -10.5f),
        new Vector2(6.0f, 6.0f), new Vector2(3.5f, 10.0f),
        new Vector2(5.5f, -9.5f), new Vector2(4.5f, -8.5f),
        new Vector2(7.0f, -9.66f), new Vector2(3.11f, 9.84f)
    };

    public static void Run()
    {
        EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity", OpenSceneMode.Single);
        StringBuilder sb = new StringBuilder();
        foreach (Vector2 c in Candidates)
        {
            Ray ray = new Ray(new Vector3(c.x, 60f, c.y), Vector3.down);
            RaycastHit hit;
            bool ok = Physics.Raycast(ray, out hit, 120f, ~0, QueryTriggerInteraction.Ignore);
            sb.AppendLine(c.x.ToString("F2", CultureInfo.InvariantCulture) + "," +
                          c.y.ToString("F2", CultureInfo.InvariantCulture) + " -> " +
                          (ok ? hit.point.y.ToString("F3", CultureInfo.InvariantCulture) + " " + hit.collider.name +
                                " (" + hit.collider.GetType().Name + ")" : "NO HIT"));
        }
        System.IO.File.WriteAllText("E:/untiy/_work/canyon_ground_probe.txt", sb.ToString());
        Debug.Log("[CanyonGroundProbe] done\n" + sb);
        EditorApplication.Exit(0);
    }
}
