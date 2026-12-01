#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Game.EditorTools
{
    /// <summary>
    /// Repairs the MNBQ character package after importing it into this URP project.
    /// The source package was authored for a different render pipeline and in centimetres.
    /// </summary>
    public static class MnbqCharacterAssetRepair
    {
        private const string RootPath = "Assets/Art/Character/MNBQ";
        private const string PreviewScenePath = RootPath + "/MNBQ.unity";
        private const string ToonShaderName = "SimpleURPToonLitExample(With Outline)";
        private const float ModelScaleCompensation = 100f;
        private const string RepairVersion = "2026-11-29-v6";

        private static string MarkerPath => Path.Combine("Library", $"MnbqCharacterAssetRepair-{RepairVersion}.done");
        private static string ReportPath => Path.Combine("Library", "MnbqCharacterAssetRepairReport.txt");

        [InitializeOnLoadMethod]
        private static void ScheduleFirstRepair()
        {
            if (!File.Exists(MarkerPath))
            {
                EditorApplication.delayCall += TryRunFirstRepair;
            }
        }

        [MenuItem("Tools/MNBQ Characters/Repair And Validate")]
        public static void RepairAndValidateFromMenu()
        {
            RunRepair(writeMarker: true);
        }

        [MenuItem("Tools/MNBQ Characters/Validate Only")]
        public static void ValidateFromMenu()
        {
            string report = ValidateAssets();
            File.WriteAllText(ReportPath, report, Encoding.UTF8);
            Debug.Log(report);
        }

        private static void TryRunFirstRepair()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                EditorApplication.delayCall += TryRunFirstRepair;
                return;
            }

            RunRepair(writeMarker: true);
        }

        private static void RunRepair(bool writeMarker)
        {
            try
            {
                if (!AssetDatabase.IsValidFolder(RootPath))
                {
                    throw new DirectoryNotFoundException($"MNBQ character folder was not found: {RootPath}");
                }

                Shader toonShader = Shader.Find(ToonShaderName);
                if (toonShader == null || !toonShader.isSupported)
                {
                    throw new InvalidOperationException(
                        $"The project's URP toon shader is missing or unsupported: {ToonShaderName}");
                }

                int repairedMaterials = RepairMaterials(toonShader);
                ModelRepairResult modelResult = RepairModelImporters();
                int adjustedSceneRoots = RepairPreviewSceneScale();
                AnimatorRepairResult animatorResult = RepairAnimatorControllers();
                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();

                string report = ValidateAssets();
                var summary = new StringBuilder();
                summary.AppendLine("[MNBQ Repair] Completed");
                summary.AppendLine($"Repaired materials: {repairedMaterials}");
                summary.AppendLine($"Reimported models: {modelResult.ReimportedModels}");
                summary.AppendLine($"Enabled looping clips: {modelResult.EnabledLoopingClips}");
                summary.AppendLine($"Adjusted preview-scene roots: {adjustedSceneRoots}");
                summary.AppendLine($"Created Animator Controllers: {animatorResult.CreatedControllers}");
                summary.AppendLine($"Updated Animator Controllers: {animatorResult.UpdatedControllers}");
                summary.AppendLine($"Animation states generated: {animatorResult.GeneratedStates}");
                summary.AppendLine($"Preview-scene Animators bound: {animatorResult.BoundAnimators}");
                summary.AppendLine();
                summary.Append(report);

                string finalReport = summary.ToString();
                File.WriteAllText(ReportPath, finalReport, Encoding.UTF8);
                if (writeMarker)
                {
                    File.WriteAllText(MarkerPath, DateTime.Now.ToString("O"), Encoding.UTF8);
                }

                if (report.Contains("RESULT: PASS"))
                {
                    Debug.Log(finalReport);
                }
                else
                {
                    Debug.LogError(finalReport);
                }
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
            }
        }

        private static int RepairMaterials(Shader toonShader)
        {
            string[] materialPaths = AssetDatabase.FindAssets("t:Material", new[] { RootPath })
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(path => path.EndsWith(".mat", StringComparison.OrdinalIgnoreCase))
                .Distinct(StringComparer.Ordinal)
                .OrderBy(path => path, StringComparer.Ordinal)
                .ToArray();

            int repairedCount = 0;
            foreach (string path in materialPaths)
            {
                Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (material == null)
                {
                    continue;
                }

                Texture mainTexture = material.HasProperty("_BaseMap")
                    ? material.GetTexture("_BaseMap")
                    : null;
                if (mainTexture == null && material.HasProperty("_MainTex"))
                {
                    mainTexture = material.GetTexture("_MainTex");
                }

                if (mainTexture == null)
                {
                    mainTexture = FindTextureForMaterial(path, material.name);
                }

                if (material.shader == toonShader)
                {
                    if (material.GetTexture("_BaseMap") != mainTexture)
                    {
                        material.SetTexture("_BaseMap", mainTexture);
                        EditorUtility.SetDirty(material);
                        repairedCount++;
                    }

                    continue;
                }

                Vector2 textureScale = material.HasProperty("_MainTex")
                    ? material.GetTextureScale("_MainTex")
                    : Vector2.one;
                Vector2 textureOffset = material.HasProperty("_MainTex")
                    ? material.GetTextureOffset("_MainTex")
                    : Vector2.zero;
                Color baseColor = material.HasProperty("_Color") ? material.GetColor("_Color") : Color.white;
                Color outlineColor = material.HasProperty("_OutlineColor")
                    ? material.GetColor("_OutlineColor")
                    : new Color(0.2f, 0.2f, 0.2f, 1f);

                using (var replacement = new TemporaryMaterial(toonShader))
                {
                    replacement.Material.name = material.name;
                    replacement.Material.SetTexture("_BaseMap", mainTexture);
                    replacement.Material.SetTextureScale("_BaseMap", textureScale);
                    replacement.Material.SetTextureOffset("_BaseMap", textureOffset);
                    replacement.Material.SetColor("_BaseColor", baseColor);
                    replacement.Material.SetColor("_OutlineColor", outlineColor);
                    replacement.Material.SetFloat("_OutlineWidth", 1f);
                    replacement.Material.SetFloat("_UseAlphaClipping", 0f);
                    replacement.Material.SetFloat("_IsFace", 0f);
                    material.shader = toonShader;
                    material.CopyPropertiesFromMaterial(replacement.Material);
                }

                EditorUtility.SetDirty(material);
                repairedCount++;
            }

            AssetDatabase.SaveAssets();
            return repairedCount;
        }

        private static ModelRepairResult RepairModelImporters()
        {
            Dictionary<string, Dictionary<string, Material>> previewSceneRemaps = BuildPreviewSceneMaterialRemaps();
            string[] modelPaths = AssetDatabase.FindAssets("t:Model", new[] { RootPath })
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(path => path.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase))
                .OrderBy(path => path, StringComparer.Ordinal)
                .ToArray();

            var changedPaths = new List<string>();
            int enabledLoopingClips = 0;

            foreach (string path in modelPaths)
            {
                var importer = AssetImporter.GetAtPath(path) as ModelImporter;
                if (importer == null)
                {
                    continue;
                }

                bool changed = false;
                if (!Mathf.Approximately(importer.globalScale, ModelScaleCompensation))
                {
                    importer.globalScale = ModelScaleCompensation;
                    changed = true;
                }

                ModelImporterClipAnimation[] clips = importer.clipAnimations;
                if (clips == null || clips.Length == 0)
                {
                    clips = importer.defaultClipAnimations;
                }

                bool clipsChanged = false;
                foreach (ModelImporterClipAnimation clip in clips)
                {
                    if (!clip.loopTime && ShouldLoop(clip.name))
                    {
                        clip.loopTime = true;
                        clip.loopPose = true;
                        clipsChanged = true;
                        enabledLoopingClips++;
                    }
                }

                if (clipsChanged)
                {
                    importer.clipAnimations = clips;
                    changed = true;
                }

                // Bind every FBX source material slot explicitly to its extracted local material.
                // Name search alone misses several multi-material models in this package.
                previewSceneRemaps.TryGetValue(path, out Dictionary<string, Material> sceneRemaps);
                if (EnsureLocalMaterialRemaps(path, importer, sceneRemaps))
                {
                    changed = true;
                }

                if (changed)
                {
                    AssetDatabase.WriteImportSettingsIfDirty(path);
                    changedPaths.Add(path);
                }
            }

            try
            {
                AssetDatabase.StartAssetEditing();
                foreach (string path in changedPaths)
                {
                    AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }

            return new ModelRepairResult(changedPaths.Count, enabledLoopingClips);
        }

        private static bool EnsureLocalMaterialRemaps(
            string modelPath,
            ModelImporter importer,
            IReadOnlyDictionary<string, Material> previewSceneRemaps)
        {
            GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
            if (model == null)
            {
                return false;
            }

            string modelFolder = Path.GetDirectoryName(modelPath)?.Replace('\\', '/');
            if (string.IsNullOrEmpty(modelFolder))
            {
                return false;
            }

            IReadOnlyDictionary<AssetImporter.SourceAssetIdentifier, UnityEngine.Object> existing =
                importer.GetExternalObjectMap();
            bool changed = false;

            if (previewSceneRemaps != null)
            {
                foreach (KeyValuePair<string, Material> pair in previewSceneRemaps)
                {
                    var identifier = new AssetImporter.SourceAssetIdentifier(typeof(Material), pair.Key);
                    if (existing.TryGetValue(identifier, out UnityEngine.Object mapped) && mapped == pair.Value)
                    {
                        continue;
                    }

                    importer.AddRemap(identifier, pair.Value);
                    changed = true;
                }
            }

            IEnumerable<string> sourceMaterialNames = model.GetComponentsInChildren<Renderer>(includeInactive: true)
                .SelectMany(renderer => renderer.sharedMaterials)
                .Where(material => material != null)
                .Select(material => material.name)
                .Distinct(StringComparer.Ordinal);

            foreach (string sourceName in sourceMaterialNames)
            {
                string materialPath = $"{modelFolder}/Materials/{sourceName}.mat";
                Material localMaterial = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
                if (localMaterial == null)
                {
                    continue;
                }

                var identifier = new AssetImporter.SourceAssetIdentifier(typeof(Material), sourceName);
                if (existing.TryGetValue(identifier, out UnityEngine.Object mapped) && mapped == localMaterial)
                {
                    continue;
                }

                importer.AddRemap(identifier, localMaterial);
                changed = true;
            }

            return changed;
        }

        private static Dictionary<string, Dictionary<string, Material>> BuildPreviewSceneMaterialRemaps()
        {
            var result = new Dictionary<string, Dictionary<string, Material>>(StringComparer.Ordinal);
            if (!File.Exists(PreviewScenePath))
            {
                return result;
            }

            Scene scene = SceneManager.GetSceneByPath(PreviewScenePath);
            bool wasAlreadyLoaded = scene.IsValid() && scene.isLoaded;
            if (!wasAlreadyLoaded)
            {
                scene = EditorSceneManager.OpenScene(PreviewScenePath, OpenSceneMode.Additive);
            }

            foreach (GameObject root in scene.GetRootGameObjects())
            {
                string modelPath = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(root);
                if (string.IsNullOrEmpty(modelPath) ||
                    !modelPath.StartsWith(RootPath + "/", StringComparison.Ordinal))
                {
                    continue;
                }

                PropertyModification[] modifications = PrefabUtility.GetPropertyModifications(root);
                if (modifications == null)
                {
                    continue;
                }

                foreach (PropertyModification modification in modifications)
                {
                    if (!(modification.target is Renderer sourceRenderer) ||
                        !(modification.objectReference is Material externalMaterial) ||
                        !TryGetMaterialIndex(modification.propertyPath, out int materialIndex))
                    {
                        continue;
                    }

                    Material[] sourceMaterials = sourceRenderer.sharedMaterials;
                    if (materialIndex < 0 || materialIndex >= sourceMaterials.Length ||
                        sourceMaterials[materialIndex] == null)
                    {
                        continue;
                    }

                    if (!result.TryGetValue(modelPath, out Dictionary<string, Material> modelRemaps))
                    {
                        modelRemaps = new Dictionary<string, Material>(StringComparer.Ordinal);
                        result.Add(modelPath, modelRemaps);
                    }

                    modelRemaps[sourceMaterials[materialIndex].name] = externalMaterial;
                }
            }

            if (!wasAlreadyLoaded)
            {
                EditorSceneManager.CloseScene(scene, removeScene: true);
            }

            return result;
        }

        private static bool TryGetMaterialIndex(string propertyPath, out int materialIndex)
        {
            const string prefix = "m_Materials.Array.data[";
            materialIndex = -1;
            if (string.IsNullOrEmpty(propertyPath) ||
                !propertyPath.StartsWith(prefix, StringComparison.Ordinal) ||
                !propertyPath.EndsWith("]", StringComparison.Ordinal))
            {
                return false;
            }

            string indexText = propertyPath.Substring(prefix.Length, propertyPath.Length - prefix.Length - 1);
            return int.TryParse(indexText, out materialIndex);
        }

        private static Texture FindTextureForMaterial(string materialPath, string materialName)
        {
            string characterFolder = Path.GetDirectoryName(Path.GetDirectoryName(materialPath))?.Replace('\\', '/');
            if (string.IsNullOrEmpty(characterFolder))
            {
                return null;
            }

            // The source package has these two mob_100 material/texture names crossed.
            string textureName = materialName;
            if (characterFolder.EndsWith("/mob_100", StringComparison.Ordinal))
            {
                if (materialName == "5_m_188")
                {
                    textureName = "5_m_188_w";
                }
                else if (materialName == "5_m_188_w")
                {
                    textureName = "5_m_188";
                }
            }

            Texture exact = AssetDatabase.LoadAssetAtPath<Texture>($"{characterFolder}/{textureName}.png");
            if (exact != null)
            {
                return exact;
            }

            string[] candidates = AssetDatabase.FindAssets("t:Texture2D", new[] { characterFolder })
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(path => string.Equals(
                    Path.GetDirectoryName(path)?.Replace('\\', '/'),
                    characterFolder,
                    StringComparison.Ordinal))
                .Where(path => !Path.GetFileNameWithoutExtension(path)
                    .StartsWith("MatCap_Toon", StringComparison.OrdinalIgnoreCase))
                .ToArray();
            return candidates.Length == 1 ? AssetDatabase.LoadAssetAtPath<Texture>(candidates[0]) : null;
        }

        private static int RepairPreviewSceneScale()
        {
            if (!File.Exists(PreviewScenePath))
            {
                return 0;
            }

            Scene scene = SceneManager.GetSceneByPath(PreviewScenePath);
            bool wasAlreadyLoaded = scene.IsValid() && scene.isLoaded;
            if (wasAlreadyLoaded && scene.isDirty)
            {
                Debug.LogWarning("[MNBQ Repair] Preview scene is already open with unsaved changes; scale adjustment was skipped.");
                return 0;
            }

            if (!wasAlreadyLoaded)
            {
                scene = EditorSceneManager.OpenScene(PreviewScenePath, OpenSceneMode.Additive);
            }

            int adjustedCount = 0;
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                string sourcePath = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(root);
                if (string.IsNullOrEmpty(sourcePath) ||
                    !sourcePath.StartsWith(RootPath + "/", StringComparison.Ordinal))
                {
                    continue;
                }

                Vector3 scale = root.transform.localScale;
                if (Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z)) < 10f)
                {
                    continue;
                }

                root.transform.localScale = scale / ModelScaleCompensation;
                EditorUtility.SetDirty(root.transform);
                adjustedCount++;
            }

            if (adjustedCount > 0)
            {
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
            }

            if (!wasAlreadyLoaded)
            {
                EditorSceneManager.CloseScene(scene, removeScene: true);
            }

            return adjustedCount;
        }

        private static AnimatorRepairResult RepairAnimatorControllers()
        {
            string[] modelPaths = AssetDatabase.FindAssets("t:Model", new[] { RootPath })
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(path => path.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase))
                .OrderBy(path => path, StringComparer.Ordinal)
                .ToArray();

            int createdControllers = 0;
            int updatedControllers = 0;
            int generatedStates = 0;
            var controllersByModelPath = new Dictionary<string, RuntimeAnimatorController>(StringComparer.Ordinal);

            foreach (string modelPath in modelPaths)
            {
                string modelFolder = Path.GetDirectoryName(modelPath)?.Replace('\\', '/');
                string characterName = Path.GetFileNameWithoutExtension(modelPath);
                if (string.IsNullOrEmpty(modelFolder) || string.IsNullOrEmpty(characterName))
                {
                    continue;
                }

                AnimationClip[] clips = AssetDatabase.LoadAllAssetsAtPath(modelPath)
                    .OfType<AnimationClip>()
                    .Where(clip => !clip.name.StartsWith("__preview__", StringComparison.OrdinalIgnoreCase))
                    .OrderBy(clip => clip.name, StringComparer.Ordinal)
                    .ToArray();
                if (clips.Length == 0)
                {
                    Debug.LogWarning($"[MNBQ Repair] No AnimationClip was found in {modelPath}.");
                    continue;
                }

                string controllerPath = $"{modelFolder}/{characterName}.controller";
                AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath);
                bool wasCreated = controller == null;
                if (wasCreated)
                {
                    controller = AnimatorController.CreateAnimatorControllerAtPath(controllerPath);
                    createdControllers++;
                }

                RebuildControllerStates(controller, clips);
                generatedStates += clips.Length;
                if (!wasCreated)
                {
                    updatedControllers++;
                }

                controllersByModelPath[modelPath] = controller;
            }

            AssetDatabase.SaveAssets();
            int boundAnimators = BindPreviewSceneAnimators(controllersByModelPath);
            return new AnimatorRepairResult(
                createdControllers,
                updatedControllers,
                generatedStates,
                boundAnimators);
        }

        private static void RebuildControllerStates(AnimatorController controller, IReadOnlyCollection<AnimationClip> clips)
        {
            AnimatorControllerLayer layer = controller.layers[0];
            AnimatorStateMachine stateMachine = layer.stateMachine;
            ChildAnimatorState[] oldStates = stateMachine.states;
            foreach (ChildAnimatorState childState in oldStates)
            {
                stateMachine.RemoveState(childState.state);
                if (childState.state != null && AssetDatabase.IsSubAsset(childState.state))
                {
                    UnityEngine.Object.DestroyImmediate(childState.state, allowDestroyingAssets: true);
                }
            }

            AnimationClip defaultClip = ChooseDefaultClip(clips);
            AnimatorState defaultState = null;
            int index = 0;
            const int columns = 4;
            foreach (AnimationClip clip in clips)
            {
                float x = 260f + (index % columns) * 260f;
                float y = 40f + (index / columns) * 90f;
                AnimatorState state = stateMachine.AddState(clip.name, new Vector3(x, y, 0f));
                state.motion = clip;
                if (clip == defaultClip)
                {
                    defaultState = state;
                }

                index++;
            }

            stateMachine.defaultState = defaultState ?? stateMachine.states.FirstOrDefault().state;
            EditorUtility.SetDirty(stateMachine);
            EditorUtility.SetDirty(controller);
        }

        private static AnimationClip ChooseDefaultClip(IEnumerable<AnimationClip> clips)
        {
            AnimationClip[] array = clips.ToArray();
            string[] priorities = { "standby", "idle", "standready", "stand" };
            foreach (string priority in priorities)
            {
                AnimationClip match = array.FirstOrDefault(clip =>
                    clip.name.IndexOf(priority, StringComparison.OrdinalIgnoreCase) >= 0);
                if (match != null)
                {
                    return match;
                }
            }

            return array.FirstOrDefault(clip =>
                       clip.name.IndexOf("dead", StringComparison.OrdinalIgnoreCase) < 0 &&
                       clip.name.IndexOf("attacked", StringComparison.OrdinalIgnoreCase) < 0)
                   ?? array.FirstOrDefault();
        }

        private static int BindPreviewSceneAnimators(
            IReadOnlyDictionary<string, RuntimeAnimatorController> controllersByModelPath)
        {
            if (!File.Exists(PreviewScenePath))
            {
                return 0;
            }

            Scene scene = SceneManager.GetSceneByPath(PreviewScenePath);
            bool wasAlreadyLoaded = scene.IsValid() && scene.isLoaded;
            if (wasAlreadyLoaded && scene.isDirty)
            {
                Debug.LogWarning("[MNBQ Repair] Preview scene has unsaved changes; Animator binding was skipped.");
                return 0;
            }

            if (!wasAlreadyLoaded)
            {
                scene = EditorSceneManager.OpenScene(PreviewScenePath, OpenSceneMode.Additive);
            }

            int boundCount = 0;
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                string modelPath = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(root);
                if (string.IsNullOrEmpty(modelPath) ||
                    !controllersByModelPath.TryGetValue(modelPath, out RuntimeAnimatorController controller))
                {
                    continue;
                }

                Animator animator = root.GetComponentInChildren<Animator>(includeInactive: true);
                if (animator == null)
                {
                    Debug.LogWarning($"[MNBQ Repair] Animator component is missing on preview instance {root.name}.");
                    continue;
                }

                if (animator.runtimeAnimatorController == controller)
                {
                    boundCount++;
                    continue;
                }

                animator.runtimeAnimatorController = controller;
                EditorUtility.SetDirty(animator);
                PrefabUtility.RecordPrefabInstancePropertyModifications(animator);
                boundCount++;
            }

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            if (!wasAlreadyLoaded)
            {
                EditorSceneManager.CloseScene(scene, removeScene: true);
            }

            return boundCount;
        }

        private static string ValidateAssets()
        {
            Shader toonShader = Shader.Find(ToonShaderName);
            string[] materialPaths = AssetDatabase.FindAssets("t:Material", new[] { RootPath })
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(path => path.EndsWith(".mat", StringComparison.OrdinalIgnoreCase))
                .Distinct(StringComparer.Ordinal)
                .ToArray();
            string[] modelPaths = AssetDatabase.FindAssets("t:Model", new[] { RootPath })
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(path => path.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase))
                .ToArray();

            int invalidMaterialShaders = 0;
            int missingBaseTextures = 0;
            foreach (string path in materialPaths)
            {
                Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (material == null || material.shader != toonShader)
                {
                    invalidMaterialShaders++;
                    continue;
                }

                if (material.GetTexture("_BaseMap") == null)
                {
                    missingBaseTextures++;
                }
            }

            int invalidModelScales = 0;
            int loopingClipFailures = 0;
            int nonGenericRigs = 0;
            int missingRendererMaterials = 0;
            int incompatibleRendererMaterials = 0;
            int rendererCount = 0;
            var incompatibleRendererDetails = new List<string>();
            int missingControllers = 0;
            int controllerClipMismatches = 0;
            int invalidDefaultStates = 0;
            foreach (string path in modelPaths)
            {
                var importer = AssetImporter.GetAtPath(path) as ModelImporter;
                if (importer == null)
                {
                    invalidModelScales++;
                    continue;
                }

                if (!Mathf.Approximately(importer.globalScale, ModelScaleCompensation))
                {
                    invalidModelScales++;
                }

                if (importer.animationType != ModelImporterAnimationType.Generic)
                {
                    nonGenericRigs++;
                }

                ModelImporterClipAnimation[] clips = importer.clipAnimations;
                if (clips == null || clips.Length == 0)
                {
                    clips = importer.defaultClipAnimations;
                }

                loopingClipFailures += clips.Count(clip => ShouldLoop(clip.name) && !clip.loopTime);

                string modelFolder = Path.GetDirectoryName(path)?.Replace('\\', '/');
                string controllerPath = $"{modelFolder}/{Path.GetFileNameWithoutExtension(path)}.controller";
                AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath);
                if (controller == null)
                {
                    missingControllers++;
                }
                else
                {
                    HashSet<AnimationClip> sourceClips = AssetDatabase.LoadAllAssetsAtPath(path)
                        .OfType<AnimationClip>()
                        .Where(clip => !clip.name.StartsWith("__preview__", StringComparison.OrdinalIgnoreCase))
                        .ToHashSet();
                    HashSet<AnimationClip> controllerClips = controller.layers[0].stateMachine.states
                        .Select(state => state.state.motion)
                        .OfType<AnimationClip>()
                        .ToHashSet();
                    if (!sourceClips.SetEquals(controllerClips))
                    {
                        controllerClipMismatches++;
                    }

                    AnimatorState defaultState = controller.layers[0].stateMachine.defaultState;
                    if (defaultState == null || !(defaultState.motion is AnimationClip))
                    {
                        invalidDefaultStates++;
                    }
                }

                GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (model == null)
                {
                    missingRendererMaterials++;
                    continue;
                }

                foreach (Renderer renderer in model.GetComponentsInChildren<Renderer>(includeInactive: true))
                {
                    rendererCount++;
                    foreach (Material material in renderer.sharedMaterials)
                    {
                        if (material == null)
                        {
                            missingRendererMaterials++;
                        }
                        else if (material.shader != toonShader)
                        {
                            incompatibleRendererMaterials++;
                            incompatibleRendererDetails.Add(
                                $"  - {path} | {renderer.name} | {material.name} | {AssetDatabase.GetAssetPath(material)}");
                        }
                    }
                }
            }

            bool passed = toonShader != null && toonShader.isSupported &&
                          invalidMaterialShaders == 0 && missingBaseTextures == 0 &&
                          invalidModelScales == 0 && loopingClipFailures == 0 && nonGenericRigs == 0 &&
                          missingRendererMaterials == 0 && incompatibleRendererMaterials == 0 &&
                          missingControllers == 0 && controllerClipMismatches == 0 && invalidDefaultStates == 0;

            var report = new StringBuilder();
            report.AppendLine("[MNBQ Validation]");
            report.AppendLine($"Shader supported: {toonShader != null && toonShader.isSupported}");
            report.AppendLine($"Materials: {materialPaths.Length}");
            report.AppendLine($"Materials with wrong shader: {invalidMaterialShaders}");
            report.AppendLine($"Materials missing Base Map: {missingBaseTextures}");
            report.AppendLine($"Models: {modelPaths.Length}");
            report.AppendLine($"Models with wrong import scale: {invalidModelScales}");
            report.AppendLine($"Looping clips still not looping: {loopingClipFailures}");
            report.AppendLine($"Models not using Generic rig: {nonGenericRigs}");
            report.AppendLine($"Renderers checked: {rendererCount}");
            report.AppendLine($"Missing renderer material slots: {missingRendererMaterials}");
            report.AppendLine($"Renderer material slots with wrong shader: {incompatibleRendererMaterials}");
            report.AppendLine($"Models missing Animator Controller: {missingControllers}");
            report.AppendLine($"Controllers with incomplete/wrong clip sets: {controllerClipMismatches}");
            report.AppendLine($"Controllers missing a valid default state: {invalidDefaultStates}");
            if (incompatibleRendererDetails.Count > 0)
            {
                report.AppendLine("Wrong renderer material details:");
                foreach (string detail in incompatibleRendererDetails)
                {
                    report.AppendLine(detail);
                }
            }
            report.AppendLine($"RESULT: {(passed ? "PASS" : "FAIL")}");
            return report.ToString();
        }

        private static bool ShouldLoop(string clipName)
        {
            if (string.IsNullOrWhiteSpace(clipName))
            {
                return false;
            }

            string normalized = clipName.ToLowerInvariant();
            return normalized.Contains("run") ||
                   normalized.Contains("walk") ||
                   normalized.Contains("idle") ||
                   normalized.Contains("standby") ||
                   normalized.Contains("standready") ||
                   normalized.Contains("flyloop") ||
                   normalized.Contains("_loop") ||
                   normalized.Contains("loop_");
        }

        private readonly struct ModelRepairResult
        {
            public ModelRepairResult(int reimportedModels, int enabledLoopingClips)
            {
                ReimportedModels = reimportedModels;
                EnabledLoopingClips = enabledLoopingClips;
            }

            public int ReimportedModels { get; }
            public int EnabledLoopingClips { get; }
        }

        private readonly struct AnimatorRepairResult
        {
            public AnimatorRepairResult(
                int createdControllers,
                int updatedControllers,
                int generatedStates,
                int boundAnimators)
            {
                CreatedControllers = createdControllers;
                UpdatedControllers = updatedControllers;
                GeneratedStates = generatedStates;
                BoundAnimators = boundAnimators;
            }

            public int CreatedControllers { get; }
            public int UpdatedControllers { get; }
            public int GeneratedStates { get; }
            public int BoundAnimators { get; }
        }

        private sealed class TemporaryMaterial : IDisposable
        {
            public TemporaryMaterial(Shader shader)
            {
                Material = new Material(shader);
            }

            public Material Material { get; }

            public void Dispose()
            {
                UnityEngine.Object.DestroyImmediate(Material);
            }
        }
    }
}
#endif
