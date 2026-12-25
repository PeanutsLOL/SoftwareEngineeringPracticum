using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Read-only audit of the integrated scene; writes E:\untiy\_work\canyon_audit.txt.</summary>
public static class CanyonAudit
{
    public static void Run()
    {
        var sb = new StringBuilder();
        Scene scene = EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity", OpenSceneMode.Single);
        foreach (GameObject g in scene.GetRootGameObjects())
        {
            int kids = g.transform.childCount;
            var rs = g.GetComponentsInChildren<Renderer>(true);
            int enabled = rs.Count(r => r.enabled);
            sb.AppendLine("ROOT " + g.name + " activeSelf=" + g.activeSelf + " activeInHierarchy=" + g.activeInHierarchy +
                          " childCount=" + kids + " renderers=" + rs.Length + " enabledRenderers=" + enabled +
                          " comps=" + string.Join("/", g.GetComponents<Component>().Select(c => c.GetType().Name)));
            if (g.name == "Art_Placeholders" || g.name.StartsWith("KayKit_"))
            {
                foreach (Transform t in g.transform)
                    sb.AppendLine("   child " + t.name + " active=" + t.gameObject.activeSelf + " renderers=" + t.GetComponentsInChildren<Renderer>(true).Length + " enabled=" + t.GetComponentsInChildren<Renderer>(true).Count(r => r.enabled));
            }
        }
        sb.AppendLine("AUDIT OK");
        System.IO.File.WriteAllText(@"E:\untiy\_work\canyon_audit.txt", sb.ToString());
        Debug.Log("[CanyonAudit]\n" + sb);
        EditorApplication.Exit(0);
    }
}
