using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// One-shot migration of the three game scenes to the runtime-built flat UI.
/// MainMenu and LevelSelect get a single clean Flat* root; the battle scene keeps all of its
/// gameplay objects and simply hides the legacy canvases while adding the new HUD component.
/// </summary>
public static class FlatUiSceneBuilder
{
    private const string MenuPath = "Assets/Scenes/MainMenu.unity";
    private const string LevelPath = "Assets/Scenes/LevelSelect.unity";
    private const string BattlePath = "Assets/Scenes/SampleScene.unity";

    // These were the authored canvases of the retired turret HUD. The hero-defense HUD is
    // built at runtime by HeroBattleHud, so these roots are only dead scene weight now.
    private static readonly string[] LegacyBattleUiRoots =
    {
        "Canvas",
        "EnemyEndCanvas",
        "PauseSettingsCanvas",
        "WaveInfoCanvas",
        "UpgradeCanvas",
        "EnemyHealthBarsCanvas"
    };

    [MenuItem("Tools/Flat UI/Rebuild All Scenes")]
    public static void BuildAll()
    {
        BuildMenus();
        ApplyBattleHud();
        AssetDatabase.SaveAssets();
        Debug.Log("[FlatUiSceneBuilder] All three scenes updated for the flat UI.");
    }

    [MenuItem("Tools/Flat UI/Rebuild Menu Scenes")]
    public static void BuildMenus()
    {
        BuildSingleRootScene(MenuPath, "FlatMainMenu", typeof(FlatMainMenu));
        BuildSingleRootScene(LevelPath, "FlatLevelSelect", typeof(FlatLevelSelect));
        EditorBuildSettings.scenes = new[]
        {
            new EditorBuildSettingsScene(MenuPath, true),
            new EditorBuildSettingsScene(LevelPath, true),
            new EditorBuildSettingsScene(BattlePath, true)
        };
        AssetDatabase.SaveAssets();
        Debug.Log("[FlatUiSceneBuilder] MainMenu and LevelSelect rebuilt.");
    }

    private static void BuildSingleRootScene(string scenePath, string rootName, Type componentType)
    {
        Scene scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
        foreach (GameObject existing in scene.GetRootGameObjects())
            UnityEngine.Object.DestroyImmediate(existing);

        GameObject cameraObject = new GameObject("Main Camera");
        cameraObject.tag = "MainCamera";
        cameraObject.transform.position = new Vector3(0f, 0f, -10f);
        Camera camera = cameraObject.AddComponent<Camera>();
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = FlatUi.Green;
        camera.orthographic = true;
        camera.orthographicSize = 5f;
        camera.cullingMask = 0;
        camera.depth = -1;
        camera.allowHDR = false;
        camera.allowMSAA = false;
        cameraObject.AddComponent<AudioListener>();

        GameObject root = new GameObject(rootName);
        root.AddComponent(componentType);

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene, scenePath);
    }

    [MenuItem("Tools/Flat UI/Apply Battle HUD")]
    public static void ApplyBattleHud()
    {
        Scene scene = EditorSceneManager.OpenScene(BattlePath, OpenSceneMode.Single);

        // Running the migration twice must not leave a duplicate runtime HUD behind.
        foreach (GameObject rootObject in scene.GetRootGameObjects())
        {
            if (rootObject.name == "FlatBattleHud" || rootObject.name == "HeroBattleHud")
                UnityEngine.Object.DestroyImmediate(rootObject);
        }

        int removedUiRoots = RemoveLegacyBattleUiObjects(scene);

        // The hero-defense manager owns all battle simulation. The companion HUD is entirely
        // runtime-built, matching the flat green UI of the main menu and difficulty selector.
        GameObject hud = new GameObject("HeroBattleHud");
        hud.AddComponent<HeroBattleManager>();
        hud.AddComponent<HeroBattleHud>();

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene, BattlePath);
        AssetDatabase.SaveAssets();
        Debug.Log("[FlatUiSceneBuilder] Battle HUD added; legacy UI roots removed: " + removedUiRoots);
    }

    /// <summary>
    /// Removes the scene-side leftovers of the old turret HUD. The active hero-defense flow owns
    /// its own runtime HUD and never reads these objects; GameManager and PauseMenuController keep
    /// working with their now-null legacy references thanks to their existing null guards.
    /// </summary>
    public static int RemoveLegacyBattleUiObjects(Scene scene)
    {
        int removed = 0;
        GameObject[] roots = scene.GetRootGameObjects();
        for (int i = roots.Length - 1; i >= 0; i--)
        {
            GameObject root = roots[i];
           if (Array.IndexOf(LegacyBattleUiRoots, root.name) < 0)
                continue;
            UnityEngine.Object.DestroyImmediate(root);
            removed++;
        }
        return removed;
    }

    [MenuItem("Tools/Flat UI/Clean Legacy Battle UI")]
    public static void CleanLegacyBattleUi()
    {
        Scene scene = EditorSceneManager.OpenScene(BattlePath, OpenSceneMode.Single);
        int removed = RemoveLegacyBattleUiObjects(scene);
        if (removed > 0)
        {
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, BattlePath);
            AssetDatabase.SaveAssets();
        }
        Debug.Log("[FlatUiSceneBuilder] Legacy battle UI cleanup removed " + removed + " root object(s).");
    }
}
