using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Codex.UnityMaxBridge
{
    public sealed class UnityMaxBridgeUnityImportPostprocessor : AssetPostprocessor
    {
        private const string LogPrefix = "[Unity到Max桥接][Unity导入]";
        private const string CreatedAssetPathsKey = "UnityMaxBridge.UnityImport.CreatedAssetPaths";
        private const string TemporarilySkippedAssetPathsSessionKey = "UnityMaxBridge.UnityImport.TemporarilySkippedAssetPaths";

        private static void OnPostprocessAllAssets(string[] importedAssets, string[] deletedAssets, string[] movedAssets, string[] movedFromAssetPaths)
        {
            if (!UnityMaxBridgeExporter.UnityImportEnabled)
            {
                return;
            }

            var watchFolder = UnityAutoMaterialTextureUtility.NormalizeToAssetPath(UnityMaxBridgeExporter.UnityImportWatchFolder);
            if (string.IsNullOrEmpty(watchFolder) || !AssetDatabase.IsValidFolder(watchFolder))
            {
                Debug.Log(LogPrefix + " 未配置有效的 Unity FBX 导入监听目录。");
                return;
            }

            var createdPaths = LoadCreatedAssetPaths();
            var changed = false;
            foreach (var assetPath in importedAssets)
            {
                if (!ShouldProcessAsset(assetPath, watchFolder))
                {
                    continue;
                }

                if (IsTemporarilySkippedAssetPath(assetPath))
                {
                    Debug.Log(LogPrefix + " 已按临时跳过标记忽略自动创建场景实例: " + assetPath);
                    continue;
                }

                var existingInstance = FindSceneInstanceForAsset(assetPath);
                if (existingInstance != null)
                {
                    RefreshExistingInstance(assetPath, existingInstance);
                    if (createdPaths.Add(assetPath))
                    {
                        changed = true;
                    }

                    continue;
                }

                if (createdPaths.Remove(assetPath))
                {
                    changed = true;
                    Debug.Log(LogPrefix + " 已清理过期创建记录，重新创建场景实例: " + assetPath);
                }

                if (CreateSceneInstance(assetPath))
                {
                    createdPaths.Add(assetPath);
                    changed = true;
                }
            }

            if (changed)
            {
                SaveCreatedAssetPaths(createdPaths);
            }
        }

        private static bool ShouldProcessAsset(string assetPath, string watchFolder)
        {
            if (string.IsNullOrEmpty(assetPath))
            {
                return false;
            }

            var extension = Path.GetExtension(assetPath);
            if (!string.Equals(extension, ".fbx", System.StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            var normalizedAssetPath = assetPath.Replace("\\", "/");
            var normalizedWatchFolder = watchFolder.TrimEnd('/').Replace("\\", "/");
            return normalizedAssetPath.StartsWith(normalizedWatchFolder + "/", System.StringComparison.OrdinalIgnoreCase);
        }

        public static void AddTemporarilySkippedAssetPath(string assetPath)
        {
            if (string.IsNullOrEmpty(assetPath))
            {
                return;
            }

            var paths = LoadTemporarilySkippedAssetPaths();
            if (paths.Add(NormalizeAssetPath(assetPath)))
            {
                SaveTemporarilySkippedAssetPaths(paths);
            }
        }

        public static void RemoveTemporarilySkippedAssetPath(string assetPath)
        {
            if (string.IsNullOrEmpty(assetPath))
            {
                return;
            }

            var paths = LoadTemporarilySkippedAssetPaths();
            if (paths.Remove(NormalizeAssetPath(assetPath)))
            {
                SaveTemporarilySkippedAssetPaths(paths);
            }
        }

        private static bool IsTemporarilySkippedAssetPath(string assetPath)
        {
            return !string.IsNullOrEmpty(assetPath)
                && LoadTemporarilySkippedAssetPaths().Contains(NormalizeAssetPath(assetPath));
        }

        private static string NormalizeAssetPath(string assetPath)
        {
            return (assetPath ?? string.Empty).Replace("\\", "/").Trim();
        }

        private static bool CreateSceneInstance(string assetPath)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
            if (prefab == null)
            {
                Debug.Log(LogPrefix + " 跳过，FBX 未能作为 GameObject 载入: " + assetPath);
                return false;
            }

            GameObject instance = null;
            try
            {
                instance = PrefabUtility.InstantiatePrefab(prefab) as GameObject;
            }
            catch
            {
                instance = Object.Instantiate(prefab);
            }

            if (instance == null)
            {
                Debug.Log(LogPrefix + " 创建场景实例失败: " + assetPath);
                return false;
            }

            Undo.RegisterCreatedObjectUndo(instance, "Unity到Max桥接 自动创建导入模型");
            instance.name = Path.GetFileNameWithoutExtension(assetPath);
            instance.transform.SetParent(null);
            instance.transform.position = Vector3.zero;
            instance.transform.rotation = Quaternion.identity;
            instance.transform.localScale = Vector3.one;
            CenterVisibleBoundsAtOrigin(instance);
            Selection.activeGameObject = instance;

            var result = UnityAutoMaterialTextureUtility.CreateEnvLitMaterialsForRoot(instance, assetPath, true);
            Debug.Log(LogPrefix + " 已创建场景实例: " + instance.name
                + "  Renderer: " + result.RendererCount
                + "  创建材质: " + result.CreatedMaterialCount
                + "  复用材质: " + result.ReusedMaterialCount
                + "  贴图赋值: " + result.TextureAssignedCount);
            return true;
        }

        private static void CenterVisibleBoundsAtOrigin(GameObject root)
        {
            if (root == null)
            {
                return;
            }

            var renderers = root.GetComponentsInChildren<Renderer>(true);
            if (renderers == null || renderers.Length == 0)
            {
                return;
            }

            var hasBounds = false;
            var bounds = new Bounds();
            for (var i = 0; i < renderers.Length; i++)
            {
                var renderer = renderers[i];
                if (renderer == null)
                {
                    continue;
                }

                if (!hasBounds)
                {
                    bounds = renderer.bounds;
                    hasBounds = true;
                    continue;
                }

                bounds.Encapsulate(renderer.bounds);
            }

            if (!hasBounds)
            {
                return;
            }

            root.transform.position -= bounds.center;
            Debug.Log(LogPrefix + " 已将导入模型可见包围盒中心对齐到世界原点，偏移: " + (-bounds.center));
        }

        private static GameObject FindSceneInstanceForAsset(string assetPath)
        {
            var name = Path.GetFileNameWithoutExtension(assetPath);
            var instances = Resources.FindObjectsOfTypeAll<GameObject>();
            foreach (var instance in instances)
            {
                if (!IsSceneObject(instance))
                {
                    continue;
                }

                var prefabPath = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(instance);
                if (!string.Equals(prefabPath, assetPath, System.StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var root = PrefabUtility.GetNearestPrefabInstanceRoot(instance);
                return IsSceneObject(root) ? root : instance;
            }

            foreach (var instance in instances)
            {
                if (IsSceneObject(instance)
                    && string.Equals(instance.name, name, System.StringComparison.OrdinalIgnoreCase))
                {
                    return instance;
                }
            }

            return null;
        }

        private static bool IsSceneObject(GameObject instance)
        {
            return instance != null
                && !EditorUtility.IsPersistent(instance)
                && instance.hideFlags == HideFlags.None
                && instance.scene.IsValid();
        }

        private static void RefreshExistingInstance(string assetPath, GameObject instance)
        {
            Debug.Log(LogPrefix + " 同路径重导入，保留已有场景实例材质: " + instance.name);
        }

        public static void ClearCreatedAssetPathCache()
        {
            EditorPrefs.DeleteKey(CreatedAssetPathsKey);
            Debug.Log(LogPrefix + " 已清空 Unity 自动导入创建记录。");
        }

        private static HashSet<string> LoadCreatedAssetPaths()
        {
            var result = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase);
            var raw = EditorPrefs.GetString(CreatedAssetPathsKey, string.Empty);
            if (string.IsNullOrEmpty(raw))
            {
                return result;
            }

            var paths = raw.Split('\n');
            for (var i = 0; i < paths.Length; i++)
            {
                var path = paths[i].Trim();
                if (!string.IsNullOrEmpty(path))
                {
                    result.Add(path);
                }
            }

            return result;
        }

        private static void SaveCreatedAssetPaths(HashSet<string> paths)
        {
            var sorted = new List<string>(paths);
            sorted.Sort(System.StringComparer.OrdinalIgnoreCase);
            EditorPrefs.SetString(CreatedAssetPathsKey, string.Join("\n", sorted.ToArray()));
        }

        private static HashSet<string> LoadTemporarilySkippedAssetPaths()
        {
            var result = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase);
            var raw = SessionState.GetString(TemporarilySkippedAssetPathsSessionKey, string.Empty);
            if (string.IsNullOrEmpty(raw))
            {
                return result;
            }

            var paths = raw.Split('\n');
            for (var i = 0; i < paths.Length; i++)
            {
                var path = NormalizeAssetPath(paths[i]);
                if (!string.IsNullOrEmpty(path))
                {
                    result.Add(path);
                }
            }

            return result;
        }

        private static void SaveTemporarilySkippedAssetPaths(HashSet<string> paths)
        {
            if (paths == null || paths.Count == 0)
            {
                SessionState.EraseString(TemporarilySkippedAssetPathsSessionKey);
                return;
            }

            var sorted = new List<string>(paths);
            sorted.Sort(System.StringComparer.OrdinalIgnoreCase);
            SessionState.SetString(TemporarilySkippedAssetPathsSessionKey, string.Join("\n", sorted.ToArray()));
        }
    }
}
