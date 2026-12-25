using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Edit-mode camera framing probe: renders the scene (with HUD, as in game) from several candidate
/// perspective cameras into E:\untiy\_work\canyon\cam_N.png. Does not save the scene.
/// </summary>
public static class CanyonCamProbe
{
    private const int W = 1920, H = 1080;
    private static readonly string Dir = @"E:\untiy\_work\canyon";

    private struct Candidate { public Vector3 pos, look; public float fov; public Candidate(float x, float y, float z, float lx, float ly, float lz, float f) { pos = new Vector3(x, y, z); look = new Vector3(lx, ly, lz); fov = f; } }

    private static readonly Candidate[] Candidates = new[]
    {
        new Candidate(-3.2f, 38.3f, -55.6f, 4.8f, 0, -8.9f, 47.9f),
        new Candidate(-3.7f, 34.8f, -53.7f, 5.8f, 0, -8.6f, 49.6f),
        new Candidate(-3.5f, 37.0f, -46.7f, 3.9f, 0, -8.8f, 56.0f),
        new Candidate( 0.4f, 34.2f, -65.7f, 7.5f, 0, -9.1f, 40.0f),
        new Candidate(-3.4f, 34.2f, -67.7f, 4.3f, 0, -9.1f, 39.3f),
        new Candidate(-2.7f, 39.1f, -66.3f, 4.7f, 0, -9.0f, 40.8f),
        new Candidate( 0.0f, 42.0f, -60.0f, 4.0f, 0, -6.0f, 46.0f),
        new Candidate( 0.0f, 40.0f, -56.0f, 4.0f, 0, -8.0f, 48.0f),
    };

    public static void Run()
    {
        var log = new StringBuilder();
        try
        {
            EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity", OpenSceneMode.Single);
            Camera cam = Camera.main;
            if (cam == null) throw new Exception("no main camera");
            Vector3 p0 = cam.transform.position; Quaternion r0 = cam.transform.rotation; float f0 = cam.fieldOfView;

            // Temporarily force overlay canvases through the camera so the HUD is composited into the RT.
            var saved = new List<(Canvas c, RenderMode m, Camera wc, float pd)>();
            foreach (Canvas c in UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (c.renderMode == RenderMode.ScreenSpaceOverlay)
                {
                    saved.Add((c, c.renderMode, c.worldCamera, c.planeDistance));
                    c.renderMode = RenderMode.ScreenSpaceCamera;
                    c.worldCamera = cam;
                    c.planeDistance = 5f;
                }
            }

            RenderTexture rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            rt.antiAliasing = 4; rt.Create();
            cam.targetTexture = rt;
            cam.cullingMask |= (1 << 5);
            Canvas.ForceUpdateCanvases();

            for (int i = 0; i < Candidates.Length; i++)
            {
                Candidate c = Candidates[i];
                cam.transform.position = c.pos;
                cam.transform.rotation = Quaternion.LookRotation((c.look - c.pos).normalized, Vector3.up);
                cam.fieldOfView = c.fov;
                Canvas.ForceUpdateCanvases();
                cam.Render();
                RenderTexture prev = RenderTexture.active;
                RenderTexture.active = rt;
                Texture2D tex = new Texture2D(W, H, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, W, H), 0, 0, false);
                tex.Apply(false, false);
                File.WriteAllBytes(Path.Combine(Dir, "cam_" + i + ".png"), tex.EncodeToPNG());
                RenderTexture.active = prev;
                UnityEngine.Object.DestroyImmediate(tex);
                log.AppendLine("cam_" + i + " pos=" + c.pos + " look=" + c.look + " fov=" + c.fov);
            }

            cam.transform.position = p0; cam.transform.rotation = r0; cam.fieldOfView = f0;
            cam.targetTexture = null;
            rt.Release();
            UnityEngine.Object.DestroyImmediate(rt);
            foreach (var s in saved) { if (s.c != null) { s.c.renderMode = s.m; s.c.worldCamera = s.wc; s.c.planeDistance = s.pd; } }
            Canvas.ForceUpdateCanvases();
            log.AppendLine("PROBE OK");
        }
        catch (Exception e) { log.AppendLine("PROBE FAILED " + e); }
        File.WriteAllText(Path.Combine(Dir, "probe.txt"), log.ToString());
        Debug.Log("[CanyonCamProbe]\n" + log);
        EditorApplication.Exit(0);
    }
}
