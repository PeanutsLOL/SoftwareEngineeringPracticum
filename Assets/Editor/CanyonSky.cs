using System;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Replaces the procedural-skybox horizon band (grey-brown) with a flat water-toned background.</summary>
public static class CanyonSky
{
    private const string LogPath = @"E:\untiy\_work\canyon_sky.log";

    public static void Run()
    {
        var log = new StringBuilder();
        try
        {
            Scene scene = EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity", OpenSceneMode.Single);
            Camera cam = Camera.main;
            if (cam == null) throw new Exception("no main camera");
            log.AppendLine("before clearFlags=" + cam.clearFlags + " bg=" + cam.backgroundColor);
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(91f / 255f, 126f / 255f, 143f / 255f, 1f);
            log.AppendLine("after clearFlags=" + cam.clearFlags + " bg=" + cam.backgroundColor);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            log.AppendLine("RESULT OK");
        }
        catch (Exception e) { log.AppendLine("RESULT FAILED " + e); }
        System.IO.File.WriteAllText(LogPath, log.ToString(), new UTF8Encoding(false));
        Debug.Log("[CanyonSky]\n" + log);
        EditorApplication.Exit(log.ToString().Contains("RESULT OK") ? 0 : 1);
    }
}
