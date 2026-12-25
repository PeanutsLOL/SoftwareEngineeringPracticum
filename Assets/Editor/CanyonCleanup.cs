using System;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Removes the leftover placeholder art root ("Art_Placeholders") that is no longer part of the map.</summary>
public static class CanyonCleanup
{
    private const string LogPath = @"E:\untiy\_work\canyon_cleanup.log";

    public static void Run()
    {
        var log = new StringBuilder();
        try
        {
            Scene scene = EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity", OpenSceneMode.Single);
            GameObject art = scene.GetRootGameObjects().FirstOrDefault(g => g.name == "Art_Placeholders");
            if (art != null)
            {
                log.AppendLine("removing Art_Placeholders children: " + string.Join(",", art.transform.Cast<Transform>().Select(t => t.name)));
                UnityEngine.Object.DestroyImmediate(art);
            }
            else log.AppendLine("Art_Placeholders not found");
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            log.AppendLine("RESULT OK");
        }
        catch (Exception e) { log.AppendLine("RESULT FAILED " + e); }
        System.IO.File.WriteAllText(LogPath, log.ToString(), new UTF8Encoding(false));
        Debug.Log("[CanyonCleanup]\n" + log);
        EditorApplication.Exit(log.ToString().Contains("RESULT OK") ? 0 : 1);
    }
}
