using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// One-time migration helper: removes the two old turret-system components
/// from SampleScene. Active hero-defense scripts do not depend on either type.
/// </summary>
public static class HeroLegacyCleanup
{
    private const string ScenePath = "Assets/Scenes/SampleScene.unity";

    [MenuItem("Tools/Hero Defense/Remove Legacy Gameplay Components")]
    public static void CleanScene()
    {
        Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        int removed = 0;

        foreach (GameObject root in scene.GetRootGameObjects())
        {
            // The old scripts may already be deleted when this helper is re-run.
            // In that case their components appear as missing scripts.
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                int missing = GameObjectUtility.RemoveMonoBehavioursWithMissingScript(t.gameObject);
                if (missing > 0)
                {
                    Debug.Log("[HeroLegacyCleanup] Removed " + missing + " missing-script component(s) from " + t.name);
                    removed += missing;
                }
            }

            foreach (Component component in root.GetComponentsInChildren<Component>(true))
            {
                if (component is MonoBehaviour behaviour && behaviour != null &&
                    (behaviour.GetType().Name == "BuildManager" || behaviour.GetType().Name == "EnemySpawner"))
                {
                    Debug.Log("[HeroLegacyCleanup] Removing " + behaviour.GetType().Name + " from " + behaviour.gameObject.name);
                    UnityEngine.Object.DestroyImmediate(behaviour);
                    removed++;
                }
            }
        }

        if (removed > 0)
        {
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene, ScenePath))
                throw new Exception("Could not save " + ScenePath);
        }

        bool buildManagerLeft = false;
        bool enemySpawnerLeft = false;
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            foreach (Component component in root.GetComponentsInChildren<Component>(true))
            {
                if (component == null)
                    continue;
                if (component.GetType().Name == "BuildManager")
                    buildManagerLeft = true;
                if (component.GetType().Name == "EnemySpawner")
                    enemySpawnerLeft = true;
            }
        }

        Debug.Log("[HeroLegacyCleanup] DONE removed=" + removed +
                  " buildManagerLeft=" + buildManagerLeft +
                  " enemySpawnerLeft=" + enemySpawnerLeft);

        // The old MapCube fields were serialized on this prefab. Re-saving the
        // prefab drops the now-unknown serialized data and any widowed refs.
        const string mapCubePath = "Assets/Prefab/MapCube.prefab";
        GameObject mapCube = PrefabUtility.LoadPrefabContents(mapCubePath);
        PrefabUtility.SaveAsPrefabAsset(mapCube, mapCubePath);
        PrefabUtility.UnloadPrefabContents(mapCube);
        AssetDatabase.SaveAssets();
    }
}
