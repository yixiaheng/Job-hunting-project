#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace Game.EditorTools
{
    /// <summary>
    /// Builds the imported MNBQ models into battle-ready ally prefabs while preserving
    /// the prefab asset paths (and therefore their existing meta GUIDs).
    /// </summary>
    public static class MnbqBattlePrefabAuthoring
    {
        private const float HealthBarClearance = 0.3f;

        private static readonly CharacterPrefabDefinition[] Definitions =
        {
            new("塞拉伊诺_法师", "mob_100"),
            new("艾米莉欧·史维特莱德_巨剑", "mob_102"),
            new("薇拉·瓦尔基里_重锤", "mob_103"),
            new("拉斐尔·戴克斯_绿色双刃", "mob_104"),
            new("高崎明良_电吉他", "mob_105"),
            new("海因里希·昆哈特_血红双刃", "mob_110"),
            new("爱丽丝_镰刀", "mob_119"),
            new("月言命_冰双手剑", "mob_124"),
            new("鸟娘_飞行翅膀", "mob_143"),
            new("弓道娘_弓箭手", "mob_400"),
        };

        private static string ProjectRoot => Directory.GetParent(Application.dataPath)!.FullName;

        private static string ReportPath =>
            Path.Combine(ProjectRoot, "Library", "MnbqBattlePrefabAuthoringReport.txt");

        [MenuItem("Tools/MNBQ Characters/Build Battle Prefabs")]
        public static void BuildBattlePrefabsFromMenu()
        {
            BuildAndValidate();
        }

        [MenuItem("Tools/MNBQ Characters/Validate Battle Prefabs")]
        public static void ValidateBattlePrefabsFromMenu()
        {
            string report = ValidateBattlePrefabs();
            File.WriteAllText(ReportPath, report, Encoding.UTF8);
            LogReport(report);
        }

        public static void BuildAndValidate()
        {
            try
            {
                AssetDatabase.StartAssetEditing();
                try
                {
                    foreach (CharacterPrefabDefinition definition in Definitions)
                    {
                        BuildPrefab(definition);
                    }
                }
                finally
                {
                    AssetDatabase.StopAssetEditing();
                }

                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();

                string report = ValidateBattlePrefabs();
                File.WriteAllText(ReportPath, report, Encoding.UTF8);
                LogReport(report);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
            }
        }

        private static void BuildPrefab(CharacterPrefabDefinition definition)
        {
            GameObject modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(definition.ModelPath);
            if (modelAsset == null)
            {
                throw new InvalidOperationException($"MNBQ model is missing: {definition.ModelPath}");
            }

            RuntimeAnimatorController controller =
                AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(definition.ControllerPath);
            if (controller == null)
            {
                throw new InvalidOperationException(
                    $"MNBQ Animator Controller is missing: {definition.ControllerPath}");
            }

            var root = new GameObject(definition.PrefabName);
            try
            {
                Transform body = new GameObject("body").transform;
                body.SetParent(root.transform, false);

                GameObject model = PrefabUtility.InstantiatePrefab(modelAsset, body) as GameObject;
                if (model == null)
                {
                    throw new InvalidOperationException(
                        $"Failed to instantiate MNBQ model: {definition.ModelPath}");
                }

                model.name = definition.ModelId;
                ResetLocalTransform(model.transform);

                Animator animator = model.GetComponent<Animator>();
                if (animator == null)
                {
                    animator = model.AddComponent<Animator>();
                }

                animator.runtimeAnimatorController = controller;

                Bounds localBounds = CalculateBounds(root.transform, model);

                Transform healthBarAnchor = new GameObject("HealthBarAnchor").transform;
                healthBarAnchor.SetParent(root.transform, false);
                healthBarAnchor.localPosition = new Vector3(
                    localBounds.center.x,
                    localBounds.max.y + HealthBarClearance,
                    localBounds.center.z);

                BattleUnitActor actor = root.AddComponent<BattleUnitActor>();
                actor.ConfigurePresentationRoot(root.transform, body);

                var serializedActor = new SerializedObject(actor);
                serializedActor.FindProperty("healthBarAnchor").objectReferenceValue = healthBarAnchor;
                serializedActor.FindProperty("fallbackHealthBarOffset").vector3Value =
                    healthBarAnchor.localPosition;
                serializedActor.FindProperty("automaticFramingBounds").boolValue = true;
                serializedActor.FindProperty("framingCenter").vector3Value = localBounds.center;
                serializedActor.FindProperty("framingSize").vector3Value = localBounds.size;
                serializedActor.ApplyModifiedPropertiesWithoutUndo();

                GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, definition.PrefabPath);
                if (saved == null)
                {
                    throw new InvalidOperationException(
                        $"Failed to save MNBQ battle prefab: {definition.PrefabPath}");
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static string ValidateBattlePrefabs()
        {
            var report = new StringBuilder();
            var failures = new List<string>();

            report.AppendLine("[MNBQ Battle Prefab Validation]");
            foreach (CharacterPrefabDefinition definition in Definitions)
            {
                ValidatePrefab(definition, failures, report);
            }

            report.AppendLine();
            if (failures.Count == 0)
            {
                report.AppendLine($"Validated prefabs: {Definitions.Length}");
                report.AppendLine("RESULT: PASS");
            }
            else
            {
                report.AppendLine($"Failures: {failures.Count}");
                foreach (string failure in failures)
                {
                    report.AppendLine($"- {failure}");
                }

                report.AppendLine("RESULT: FAIL");
            }

            return report.ToString();
        }

        private static void ValidatePrefab(
            CharacterPrefabDefinition definition,
            ICollection<string> failures,
            StringBuilder report)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(definition.PrefabPath);
            if (root == null)
            {
                AddFailure(definition, "prefab could not be loaded", failures, report);
                return;
            }

            try
            {
                Transform body = root.transform.Find("body");
                Transform healthBarAnchor = root.transform.Find("HealthBarAnchor");
                BattleUnitActor actor = root.GetComponent<BattleUnitActor>();
                bool valid = true;

                valid &= Check(root.name == definition.PrefabName,
                    definition, $"root name is '{root.name}'", failures, report);
                valid &= Check(root.transform.childCount == 2,
                    definition, "root must contain only body and HealthBarAnchor", failures, report);
                valid &= Check(body != null && body.parent == root.transform,
                    definition, "body is missing or not a direct root child", failures, report);
                valid &= Check(healthBarAnchor != null && healthBarAnchor.parent == root.transform,
                    definition, "HealthBarAnchor is missing or not a direct root child", failures, report);
                valid &= Check(actor != null,
                    definition, "BattleUnitActor is missing from the root", failures, report);

                if (body != null)
                {
                    valid &= Check(body.childCount == 1,
                        definition, "body must contain exactly one model", failures, report);
                    valid &= Check(IsIdentity(body),
                        definition, "body local transform is not identity", failures, report);
                }

                Transform model = body != null && body.childCount == 1 ? body.GetChild(0) : null;
                valid &= Check(model != null && model.name == definition.ModelId,
                    definition, $"expected model child '{definition.ModelId}'", failures, report);
                if (model != null)
                {
                    valid &= Check(IsIdentity(model),
                        definition, "model local transform is not identity", failures, report);

                    Animator animator = model.GetComponent<Animator>();
                    RuntimeAnimatorController expectedController =
                        AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(definition.ControllerPath);
                    valid &= Check(animator != null,
                        definition, "Animator is missing from the model", failures, report);
                    valid &= Check(animator != null && animator.runtimeAnimatorController == expectedController,
                        definition, "Animator Controller is not bound", failures, report);
                }

                valid &= Check(root.GetComponentsInChildren<BattleUnitActor>(true).Length == 1,
                    definition, "BattleUnitActor must exist only on the root", failures, report);

                if (actor != null)
                {
                    var serializedActor = new SerializedObject(actor);
                    Transform boundAnchor = serializedActor.FindProperty("healthBarAnchor")
                        .objectReferenceValue as Transform;
                    Transform boundVisual = serializedActor.FindProperty("visualRoot")
                        .objectReferenceValue as Transform;
                    Transform boundPresentation = serializedActor.FindProperty("presentationRoot")
                        .objectReferenceValue as Transform;

                    valid &= Check(boundAnchor == healthBarAnchor,
                        definition, "BattleUnitActor.healthBarAnchor is not locally bound", failures, report);
                    valid &= Check(boundVisual == body,
                        definition, "BattleUnitActor.visualRoot is not bound to body", failures, report);
                    valid &= Check(boundPresentation == root.transform,
                        definition, "BattleUnitActor.presentationRoot is not bound to the root", failures, report);
                }

                if (model != null && healthBarAnchor != null)
                {
                    Bounds bounds = CalculateBounds(root.transform, model.gameObject);
                    valid &= Check(healthBarAnchor.localPosition.y >= bounds.max.y + 0.2f,
                        definition, "HealthBarAnchor is not above the rendered character", failures, report);
                }

                if (valid)
                {
                    report.AppendLine(
                        $"PASS {definition.PrefabName}: root/body/model + local HealthBarAnchor + BattleUnitActor");
                }
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static Bounds CalculateBounds(Transform root, GameObject model)
        {
            Renderer[] renderers = model.GetComponentsInChildren<Renderer>(true)
                .Where(renderer => renderer.enabled)
                .ToArray();
            if (renderers.Length == 0)
            {
                return new Bounds(new Vector3(0f, 1f, 0f), new Vector3(1f, 2f, 1f));
            }

            Bounds worldBounds = renderers[0].bounds;
            for (int index = 1; index < renderers.Length; index++)
            {
                worldBounds.Encapsulate(renderers[index].bounds);
            }

            Vector3 localMin = root.InverseTransformPoint(worldBounds.min);
            Vector3 localMax = root.InverseTransformPoint(worldBounds.max);
            var localBounds = new Bounds();
            localBounds.SetMinMax(Vector3.Min(localMin, localMax), Vector3.Max(localMin, localMax));
            return localBounds;
        }

        private static void ResetLocalTransform(Transform transform)
        {
            transform.localPosition = Vector3.zero;
            transform.localRotation = Quaternion.identity;
            transform.localScale = Vector3.one;
        }

        private static bool IsIdentity(Transform transform)
        {
            return transform.localPosition == Vector3.zero &&
                   transform.localRotation == Quaternion.identity &&
                   transform.localScale == Vector3.one;
        }

        private static bool Check(
            bool condition,
            CharacterPrefabDefinition definition,
            string message,
            ICollection<string> failures,
            StringBuilder report)
        {
            if (condition)
            {
                return true;
            }

            AddFailure(definition, message, failures, report);
            return false;
        }

        private static void AddFailure(
            CharacterPrefabDefinition definition,
            string message,
            ICollection<string> failures,
            StringBuilder report)
        {
            string failure = $"{definition.PrefabName}: {message}";
            failures.Add(failure);
            report.AppendLine($"FAIL {failure}");
        }

        private static void LogReport(string report)
        {
            if (report.Contains("RESULT: PASS", StringComparison.Ordinal))
            {
                Debug.Log(report);
            }
            else
            {
                Debug.LogError(report);
            }
        }

        private readonly struct CharacterPrefabDefinition
        {
            public CharacterPrefabDefinition(string prefabName, string modelId)
            {
                PrefabName = prefabName;
                ModelId = modelId;
            }

            public string PrefabName { get; }
            public string ModelId { get; }
            public string PrefabPath => $"Assets/Prefabs/Ally/{PrefabName}.prefab";
            public string ModelPath => $"Assets/Art/Character/MNBQ/{ModelId}/{ModelId}.fbx";
            public string ControllerPath =>
                $"Assets/Art/Character/MNBQ/{ModelId}/{ModelId}.controller";
        }
    }
}
#endif
