using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

/// <summary>
/// One-shot (and idempotent) importer setup for the free KayKit Adventurers 2.0 pack.
/// Menu: Tools/KayKit/Setup Import + Animator + Prefabs
/// Batch: Unity.exe -batchmode -quit -projectPath ... -executeMethod KayKitSetup.Run
/// </summary>
public static class KayKitSetup
{
    private const string Root = "Assets/Art/Characters/KayKit_Adventurers";
    private const string CharDir = Root + "/Characters/fbx";
    private const string AnimDir = Root + "/Animations/fbx/Rig_Medium";
    private const string ControllerDir = Root + "/Animations/Controllers";
    private const string PrefabDir = Root + "/Prefabs";

    // Locomotion / idle loops. One-shot actions (Death_*, Hit_*, Throw, Use_Item, ...) stay non-looping.
    private static readonly HashSet<string> LoopClips = new HashSet<string>
    {
        "Idle_A", "Idle_B", "Walking_A", "Walking_B", "Walking_C", "Running_A", "Running_B"
    };

    [MenuItem("Tools/KayKit/Setup Import + Animator + Prefabs")]
    public static void Run()
    {
        try
        {
            Setup();
            Debug.Log("[KayKitSetup] SUCCESS");
        }
        catch (Exception ex)
        {
            Debug.LogError("[KayKitSetup] FAILED: " + ex);
            if (Application.isBatchMode)
                EditorApplication.Exit(1);
            else
                throw;
        }
    }

    [MenuItem("Tools/KayKit/Validate Setup")]
    public static void Validate()
    {
        try
        {
            ValidateInternal();
            Debug.Log("[KayKitValidate] SUCCESS");
        }
        catch (Exception ex)
        {
            Debug.LogError("[KayKitValidate] FAILED: " + ex);
            if (Application.isBatchMode)
                EditorApplication.Exit(1);
            else
                throw;
        }
    }

    private static void ValidateInternal()
    {
        string[] names = { "Barbarian", "Knight", "Mage", "Ranger", "Rogue", "Rogue_Hooded" };

        // --- controllers: default state + loop flags ---
        foreach (string controllerPath in new[]
        {
            ControllerDir + "/KayKit_TowerIdle.controller",
            ControllerDir + "/KayKit_EnemyWalk.controller"
        })
        {
            AnimatorController ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath);
            if (ctrl == null) throw new Exception("Missing controller " + controllerPath);
            AnimatorStateMachine sm = ctrl.layers[0].stateMachine;
            AnimatorState def = sm.defaultState;
            if (def == null || def.motion == null) throw new Exception(controllerPath + ": no default state/motion");
            AnimationClipSettings cs = AnimationUtility.GetAnimationClipSettings((AnimationClip)def.motion);
            Debug.Log("[KayKitValidate] controller " + ctrl.name + " states=" + sm.states.Length +
                      " default=" + def.name + " motion=" + def.motion.name + " loop=" + cs.loopTime);
        }

        // --- clip loop flags ---
        List<string> animPaths = AssetDatabase.FindAssets("t:Model", new[] { AnimDir })
            .Select(AssetDatabase.GUIDToAssetPath)
            .Where(p => p.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase))
            .ToList();
        AnimationClip walkClip = null;
        AnimationClip idleClip = null;
        foreach (string path in animPaths)
        {
            foreach (UnityEngine.Object o in AssetDatabase.LoadAllAssetsAtPath(path))
            {
                AnimationClip c = o as AnimationClip;
                if (c == null || c.name.StartsWith("__preview__", StringComparison.Ordinal)) continue;
                if (c.name == "Walking_A") walkClip = c;
                if (c.name == "Idle_A") idleClip = c;
            }
        }
        if (walkClip == null || idleClip == null) throw new Exception("Walking_A/Idle_A clip missing");
        EditorCurveBinding[] walkBindings = AnimationUtility.GetCurveBindings(walkClip);
        Debug.Log("[KayKitValidate] Walking_A bindings=" + walkBindings.Length +
                  " firstPath=" + (walkBindings.Length > 0 ? walkBindings[0].path : "<none>"));
        HashSet<string> topSegments = new HashSet<string>();
        foreach (EditorCurveBinding b in walkBindings)
        {
            int slash = b.path.IndexOf('/');
            topSegments.Add(slash < 0 ? b.path : b.path.Substring(0, slash));
        }
        Debug.Log("[KayKitValidate] Walking_A top path segments: " + string.Join(" | ", topSegments));

        // --- prefabs: Animator, materials/textures, capsule, real bone movement when sampled ---
        foreach (string name in names)
        {
            string path = PrefabDir + "/KayKit_" + name + ".prefab";
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null) throw new Exception("Missing prefab " + path);

            Animator animator = prefab.GetComponent<Animator>();
            if (animator == null || animator.runtimeAnimatorController == null)
                throw new Exception(name + ": Animator/controller missing");
            if (animator.avatar == null)
                throw new Exception(name + ": Avatar missing");

            Renderer[] renderers = prefab.GetComponentsInChildren<Renderer>(true);
            HashSet<string> texNames = new HashSet<string>();
            HashSet<string> matNames = new HashSet<string>();
            bool missingTexture = false;
            foreach (Renderer r in renderers)
            {
                foreach (Material m in r.sharedMaterials)
                {
                    if (m == null) { missingTexture = true; continue; }
                    matNames.Add(m.name);
                    Texture t = m.HasProperty("_MainTex") ? m.mainTexture : null;
                    if (t == null && m.HasProperty("_BaseMap")) t = m.GetTexture("_BaseMap");
                    if (t == null) missingTexture = true; else texNames.Add(t.name);
                }
            }
            Material sampleMat = null;
            if (renderers.Length > 0 && renderers[0].sharedMaterials.Length > 0) sampleMat = renderers[0].sharedMaterials[0];
            string shaderName = sampleMat != null && sampleMat.shader != null ? sampleMat.shader.name : "NULL";
            Debug.Log("[KayKitValidate] " + name + " avatarValid=" + animator.avatar.isValid +
                      " human=" + animator.avatar.isHuman +
                      " controller=" + animator.runtimeAnimatorController.name +
                      " renderers=" + renderers.Length +
                      " materials=" + string.Join(",", matNames) +
                      " shader=" + shaderName +
                      " textures=" + string.Join(",", texNames) +
                      " missingTexture=" + missingTexture);

            CapsuleCollider cap = prefab.GetComponent<CapsuleCollider>();
            if (cap == null) throw new Exception(name + " missing CapsuleCollider");
            Debug.Log("[KayKitValidate] " + name + " capsule h=" + cap.height.ToString("0.00") +
                      " r=" + cap.radius.ToString("0.00"));

            // Sample Walking_A on an instance; a leg bone must actually rotate if the clip bindings match.
            GameObject instance = UnityEngine.Object.Instantiate(prefab);
            try
            {
                Transform bone = FindDeep(instance.transform, "upperleg.l");
                if (bone == null)
                    throw new Exception(name + ": bone upperleg.l not found");

                Quaternion before = bone.localRotation;
                float angle;
                AnimationMode.StartAnimationMode();
                try
                {
                    AnimationMode.SampleAnimationClip(instance, walkClip, 0.5f);
                    // Must be read before StopAnimationMode: stopping reverts the sampled values.
                    angle = Quaternion.Angle(before, bone.localRotation);
                }
                finally
                {
                    AnimationMode.StopAnimationMode();
                }
                Debug.Log("[KayKitValidate] " + name + " sample Walking_A@0.5s boneDelta=" + angle.ToString("0.00") + "deg");
                if (angle < 0.01f)
                    throw new Exception(name + ": Walking_A sampled with no bone rotation (binding mismatch?)");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(instance);
            }
        }
    }

    private static Transform FindDeep(Transform root, string name)
    {
        if (root.name == name) return root;
        for (int i = 0; i < root.childCount; i++)
        {
            Transform hit = FindDeep(root.GetChild(i), name);
            if (hit != null) return hit;
        }
        return null;
    }

    private static void Setup()
    {
        AssetDatabase.Refresh();
        EnsureFolder(ControllerDir);
        EnsureFolder(PrefabDir);

        // ---------------------------------------------------------------
        // 1) Character models: Generic rig + avatar, no embedded clips.
        // ---------------------------------------------------------------
        List<string> characterPaths = AssetDatabase.FindAssets("t:Model", new[] { CharDir })
            .Select(AssetDatabase.GUIDToAssetPath)
            .Where(p => p.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase))
            .OrderBy(p => p, StringComparer.Ordinal)
            .ToList();

        if (characterPaths.Count == 0)
            throw new Exception("No character FBX found under " + CharDir);

        foreach (string path in characterPaths)
        {
            ModelImporter mi = (ModelImporter)AssetImporter.GetAtPath(path);
            bool changed = false;

            if (mi.animationType != ModelImporterAnimationType.Generic)
            {
                mi.animationType = ModelImporterAnimationType.Generic;
                changed = true;
            }
            if (mi.avatarSetup != ModelImporterAvatarSetup.CreateFromThisModel)
            {
                mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                changed = true;
            }
            if (mi.importAnimation) { mi.importAnimation = false; changed = true; }
            if (mi.importCameras) { mi.importCameras = false; changed = true; }
            if (mi.importLights) { mi.importLights = false; changed = true; }
            if (mi.importBlendShapes) { mi.importBlendShapes = false; changed = true; }

            if (changed)
                mi.SaveAndReimport();

            Debug.Log("[KayKitSetup] character OK: " + path);
        }

        // ---------------------------------------------------------------
        // 2) Animation FBX: Generic rig, loop flags set per clip.
        // ---------------------------------------------------------------
        List<string> animPaths = AssetDatabase.FindAssets("t:Model", new[] { AnimDir })
            .Select(AssetDatabase.GUIDToAssetPath)
            .Where(p => p.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase))
            .OrderBy(p => p, StringComparer.Ordinal)
            .ToList();

        if (animPaths.Count == 0)
            throw new Exception("No animation FBX found under " + AnimDir);

        foreach (string path in animPaths)
        {
            ModelImporter mi = (ModelImporter)AssetImporter.GetAtPath(path);
            mi.animationType = ModelImporterAnimationType.Generic;
            mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            mi.importAnimation = true;
            mi.importCameras = false;
            mi.importLights = false;
            mi.importBlendShapes = false;
            mi.SaveAndReimport();

            ModelImporterClipAnimation[] clips = mi.defaultClipAnimations;
            foreach (ModelImporterClipAnimation clip in clips)
            {
                bool loop = LoopClips.Contains(clip.name);
                clip.loopTime = loop;
                clip.loopPose = loop;
                Debug.Log("[KayKitSetup] take: " + clip.name + " -> loop=" + loop);
            }
            mi.clipAnimations = clips;
            mi.SaveAndReimport();

            Debug.Log("[KayKitSetup] animations OK: " + path);
        }

        AssetDatabase.Refresh();

        // ---------------------------------------------------------------
        // 3) Collect clips and build the two shared AnimatorControllers.
        // ---------------------------------------------------------------
        Dictionary<string, AnimationClip> clipByName = new Dictionary<string, AnimationClip>();
        foreach (string path in animPaths)
        {
            UnityEngine.Object[] assets = AssetDatabase.LoadAllAssetsAtPath(path);
            foreach (UnityEngine.Object obj in assets)
            {
                AnimationClip clip = obj as AnimationClip;
                if (clip == null || clip.name.StartsWith("__preview__", StringComparison.Ordinal))
                    continue;
                clipByName[clip.name] = clip;
                Debug.Log("[KayKitSetup] clip: " + clip.name + "  len=" + clip.length.ToString("0.00") +
                          "s  loop=" + clip.isLooping + "  curves=" + AnimationUtility.GetCurveBindings(clip).Length);
            }
        }

        AnimationClip idleClip = RequireClip(clipByName, "Idle_A");
        AnimationClip walkClip = RequireClip(clipByName, "Walking_A");

        string idleControllerPath = ControllerDir + "/KayKit_TowerIdle.controller";
        string walkControllerPath = ControllerDir + "/KayKit_EnemyWalk.controller";

        AnimatorController idleController = CreateOrUpdateController(idleControllerPath, "Idle", idleClip);
        AnimatorController walkController = CreateOrUpdateController(walkControllerPath, "Walk", walkClip);

        // ---------------------------------------------------------------
        // 4) One prefab per character (Animator + matching CapsuleCollider).
        //    Purely additive: existing Enemy/Turret prefabs are NOT touched.
        // ---------------------------------------------------------------
        foreach (string path in characterPaths)
        {
            string baseName = Path.GetFileNameWithoutExtension(path);
            string prefabPath = PrefabDir + "/KayKit_" + baseName + ".prefab";

            GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (model == null)
                throw new Exception("Could not load model " + path);

            GameObject go = UnityEngine.Object.Instantiate(model);
            go.name = "KayKit_" + baseName;
            go.transform.position = Vector3.zero;
            go.transform.rotation = Quaternion.identity;

            Animator animator = go.GetComponent<Animator>();
            if (animator == null)
                animator = go.AddComponent<Animator>();
            animator.runtimeAnimatorController = idleController;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

            // Size a capsule from the renderer bounds so it can be used as an enemy straight away.
            Renderer[] renderers = go.GetComponentsInChildren<Renderer>();
            if (renderers.Length > 0)
            {
                Bounds bounds = renderers[0].bounds;
                for (int i = 1; i < renderers.Length; i++)
                    bounds.Encapsulate(renderers[i].bounds);

                Vector3 scale = go.transform.lossyScale;
                float sx = Mathf.Max(0.0001f, Mathf.Abs(scale.x));
                float sy = Mathf.Max(0.0001f, Mathf.Abs(scale.y));
                float sz = Mathf.Max(0.0001f, Mathf.Abs(scale.z));

                CapsuleCollider cap = go.AddComponent<CapsuleCollider>();
                cap.direction = 1;
                cap.center = go.transform.InverseTransformPoint(bounds.center);
                cap.height = Mathf.Max(0.5f, bounds.size.y / sy);
                float radius = Mathf.Min(bounds.extents.x / sx, bounds.extents.z / sz) * 0.75f;
                cap.radius = Mathf.Clamp(radius, 0.15f, cap.height * 0.5f);

                Debug.Log("[KayKitSetup] prefab " + baseName + " bounds size=" + bounds.size +
                          " collider h=" + cap.height.ToString("0.00") + " r=" + cap.radius.ToString("0.00"));
            }
            else
            {
                Debug.LogWarning("[KayKitSetup] " + baseName + " has no renderers; skipped collider.");
            }

            PrefabUtility.SaveAsPrefabAsset(go, prefabPath);
            UnityEngine.Object.DestroyImmediate(go);
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Debug.Log("[KayKitSetup] characters=" + characterPaths.Count +
                  " animFiles=" + animPaths.Count +
                  " clips=" + clipByName.Count +
                  " controllers=2 prefabs=" + characterPaths.Count);
    }

    private static AnimationClip RequireClip(Dictionary<string, AnimationClip> clips, string name)
    {
        AnimationClip clip;
        if (!clips.TryGetValue(name, out clip))
            throw new Exception("Required clip '" + name + "' was not found. Available: " + string.Join(", ", clips.Keys.OrderBy(k => k)));
        return clip;
    }

    private static AnimatorController CreateOrUpdateController(string path, string stateName, AnimationClip clip)
    {
        AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(path);
        if (controller == null)
            controller = AnimatorController.CreateAnimatorControllerAtPath(path);

        AnimatorControllerLayer[] layers = controller.layers;
        AnimatorStateMachine stateMachine = layers[0].stateMachine;

        AnimatorState state = null;
        foreach (ChildAnimatorState child in stateMachine.states)
        {
            if (child.state.name == stateName)
            {
                state = child.state;
                break;
            }
        }
        if (state == null)
            state = stateMachine.AddState(stateName);

        state.motion = clip;
        state.writeDefaultValues = true;
        stateMachine.defaultState = state;
        layers[0].stateMachine = stateMachine;
        controller.layers = layers;
        EditorUtility.SetDirty(controller);

        Debug.Log("[KayKitSetup] controller OK: " + path + " default=" + stateName + " (" + clip.name + ")");
        return controller;
    }

    private static void EnsureFolder(string assetFolder)
    {
        if (AssetDatabase.IsValidFolder(assetFolder))
            return;

        string parent = Path.GetDirectoryName(assetFolder).Replace('\\', '/');
        string leaf = Path.GetFileName(assetFolder);
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, leaf);
    }
}
