using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Codex.UnityMaxBridge
{
    public sealed class UnityMaxBridgeExporter : EditorWindow
    {
        private const string DefaultExportFolder = "UnityMaxBridgeExports";
        private const string FbxExporterPackageName = "com.unity.formats.fbx";
        private const string LatestManifestFileName = "unitymax_latest.txt";
        private const string ExportFolderPrefsKey = "UnityMaxBridge.ExportFolder";
        public const string UnityImportEnabledPrefsKey = "UnityMaxBridge.UnityImport.Enabled";
        public const string UnityImportWatchFolderPrefsKey = "UnityMaxBridge.UnityImport.WatchFolder";
        private const string UnityImportWatchFolderManualOverridePrefsKey = "UnityMaxBridge.UnityImport.WatchFolder.ManualOverride";
        private const string BattleMapFolder = "Assets/Res/Art/Maps/BattleMap";
        private static readonly string[] ColorTextureProperties = { "_BaseMap", "_MainTex", "_BaseColorMap", "_AlbedoMap", "_DiffuseMap", "_ColorMap" };

        private string exportFolder;
        private string unityImportWatchFolder;
        private bool includeInactive = true;
        private bool notifyMaxListener = true;
        private bool copyTextures = true;
        private bool unityImportEnabled;
        private bool unityImportWatchFolderManualOverride;

        [MenuItem("Tools/Xx\u5de5\u5177\u7bb1/Unity\u5230Max\u6865\u63a5/\u5bfc\u51fa\u9009\u4e2d\u6a21\u578b\u5230Max 2022")]
        public static void ShowWindow()
        {
            GetWindow<UnityMaxBridgeExporter>("\u901a\u5f80Max\u7684\u6865");
        }

        private void OnEnable()
        {
            exportFolder = EditorPrefs.GetString(ExportFolderPrefsKey, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop), DefaultExportFolder));
            unityImportEnabled = EditorPrefs.GetBool(UnityImportEnabledPrefsKey, false);
            unityImportWatchFolder = EditorPrefs.GetString(UnityImportWatchFolderPrefsKey, string.Empty);
            unityImportWatchFolderManualOverride = EditorPrefs.GetBool(UnityImportWatchFolderManualOverridePrefsKey, false);
        }

        private void OnGUI()
        {
            EditorGUILayout.LabelField("FBX \u81ea\u52a8\u6865\u63a5\u5230 Autodesk 3ds Max 2022", EditorStyles.boldLabel);
            EditorGUILayout.Space(6);

            using (new EditorGUILayout.HorizontalScope())
            {
                exportFolder = EditorGUILayout.TextField("\u5bfc\u51fa\u76ee\u5f55", exportFolder);
                if (GUILayout.Button("\u6d4f\u89c8", GUILayout.Width(72)))
                {
                    var picked = EditorUtility.OpenFolderPanel("\u9009\u62e9\u5bfc\u51fa\u76ee\u5f55", exportFolder, string.Empty);
                    if (!string.IsNullOrEmpty(picked))
                    {
                        exportFolder = picked;
                    }
                }
            }

            includeInactive = EditorGUILayout.ToggleLeft("\u5141\u8bb8\u5bfc\u51fa\u672a\u6fc0\u6d3b\u7684\u9009\u4e2d\u6839\u8282\u70b9", includeInactive);

            EditorGUILayout.Space(8);
            notifyMaxListener = EditorGUILayout.ToggleLeft("\u901a\u77e5 Max \u540e\u53f0\u81ea\u52a8\u5bfc\u5165\u670d\u52a1", notifyMaxListener);
            copyTextures = EditorGUILayout.ToggleLeft("\u5bfc\u51fa\u65f6\u590d\u5236\u6750\u8d28\u8d34\u56fe", copyTextures);

            EditorGUILayout.Space(8);
            DrawUnityImportSettings();

            EditorGUILayout.Space(8);
            EditorGUILayout.HelpBox("\u8bf7\u5148\u5728 3ds Max 2022 \u4e2d\u5b89\u88c5\u5e76\u542f\u52a8\u540e\u53f0\u76d1\u542c\u670d\u52a1\uff0c\u5e76\u786e\u4fdd Max \u76d1\u542c\u76ee\u5f55\u548c\u8fd9\u91cc\u7684\u5bfc\u51fa\u76ee\u5f55\u4e00\u81f4\u3002\u4e4b\u540e\u5728 Unity \u70b9\u51fb\u5bfc\u51fa\uff0cMax \u4f1a\u81ea\u52a8\u5bfc\u5165\u6700\u65b0 FBX\u3002", MessageType.Info);

            using (new EditorGUI.DisabledScope(Selection.gameObjects.Length == 0))
            {
                if (GUILayout.Button("\u5bfc\u51fa FBX \u5230 Max", GUILayout.Height(34)))
                {
                    ExportSelection();
                }
            }

            if (Selection.gameObjects.Length == 0)
            {
                EditorGUILayout.HelpBox("\u8bf7\u5148\u5728\u573a\u666f\u4e2d\u9009\u62e9\u4e00\u4e2a\u6216\u591a\u4e2a\u8981\u5bfc\u51fa\u7684\u6a21\u578b\u5bf9\u8c61\u3002", MessageType.Warning);
            }
        }

        private void ExportSelection()
        {
            var modelExporterType = FindFbxModelExporterType();
            if (modelExporterType == null)
            {
                EditorUtility.DisplayDialog(
                    "Unity\u5230Max\u6865\u63a5",
                    "\u5f53\u524d\u9879\u76ee\u6ca1\u6709\u5b89\u88c5 Unity FBX Exporter\u3002\n\n\u8bf7\u5148\u5728 Package Manager \u4e2d\u5b89\u88c5 com.unity.formats.fbx\uff0c\u7136\u540e\u518d\u5bfc\u51fa\u3002",
                    "\u786e\u5b9a");
                return;
            }

            if (string.IsNullOrWhiteSpace(exportFolder))
            {
                EditorUtility.DisplayDialog("Unity\u5230Max\u6865\u63a5", "\u8bf7\u5148\u9009\u62e9\u5bfc\u51fa\u76ee\u5f55\u3002", "\u786e\u5b9a");
                return;
            }

            var selectedRoots = CollectSelectedRoots();
            if (selectedRoots.Length == 0)
            {
                EditorUtility.DisplayDialog("Unity\u5230Max\u6865\u63a5", "\u8bf7\u5148\u9009\u62e9\u4e00\u4e2a\u6216\u591a\u4e2a\u8981\u5bfc\u51fa\u7684 GameObject\u3002", "\u786e\u5b9a");
                return;
            }

            Directory.CreateDirectory(exportFolder);
            EditorPrefs.SetString(ExportFolderPrefsKey, exportFolder);

            var stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            var sceneName = SanitizeName(UnityEngine.SceneManagement.SceneManager.GetActiveScene().name);
            var baseName = string.IsNullOrEmpty(sceneName) ? "UnitySelection" : sceneName;
            var fbxPath = Path.Combine(exportFolder, baseName + "_" + stamp + ".fbx");
            var manifestPath = Path.ChangeExtension(fbxPath, ".unitymax.json");
            var materialMapPath = Path.ChangeExtension(fbxPath, ".unitymax.materials.tsv");
            var textureFolder = Path.Combine(exportFolder, "textures");

            try
            {
                InvokeFbxExport(modelExporterType, fbxPath, selectedRoots);
                var materials = CollectMaterialExports(selectedRoots, copyTextures ? textureFolder : string.Empty);
                WriteMaterialMap(materialMapPath, materials);
                WriteManifest(manifestPath, fbxPath, selectedRoots, copyTextures ? textureFolder : string.Empty, materialMapPath, materials.CopiedTextureCount);
                if (notifyMaxListener)
                {
                    WriteLatestManifestPointer(exportFolder, manifestPath);
                }

                AssetDatabase.Refresh();
                Debug.Log("Unity\u5230Max\u6865\u63a5\uff1a\u5df2\u5bfc\u51fa FBX\uff0c\u5e76\u901a\u77e5 Max \u81ea\u52a8\u5bfc\u5165\u670d\u52a1\uff1a" + manifestPath);
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
                EditorUtility.DisplayDialog("Unity\u5230Max\u6865\u63a5", "FBX \u5bfc\u51fa\u5931\u8d25\uff1a\n" + ex.Message, "\u786e\u5b9a");
            }
        }

        public static bool UnityImportEnabled
        {
            get { return EditorPrefs.GetBool(UnityImportEnabledPrefsKey, false); }
        }

        public static string UnityImportWatchFolder
        {
            get { return GetEffectiveUnityImportWatchFolder(); }
        }

        private void DrawUnityImportSettings()
        {
            EditorGUILayout.LabelField("Unity \u5bfc\u5165\u540e\u81ea\u52a8\u5904\u7406", EditorStyles.boldLabel);

            var autoWatchFolder = GetCurrentBattleMapSceneRoot();
            var hasAutoWatchFolder = !string.IsNullOrEmpty(autoWatchFolder) && AssetDatabase.IsValidFolder(autoWatchFolder);
            if (!unityImportWatchFolderManualOverride)
            {
                unityImportWatchFolder = hasAutoWatchFolder ? autoWatchFolder : string.Empty;
            }

            EditorGUI.BeginChangeCheck();
            unityImportEnabled = EditorGUILayout.ToggleLeft("\u542f\u7528 Unity \u5bfc\u5165\u540e\u81ea\u52a8\u521b\u5efa\u573a\u666f\u7269\u4f53", unityImportEnabled);
            using (new EditorGUILayout.HorizontalScope())
            {
                var editedWatchFolder = EditorGUILayout.TextField("Unity FBX \u5bfc\u5165\u76d1\u542c\u76ee\u5f55", unityImportWatchFolder);
                if (editedWatchFolder != unityImportWatchFolder)
                {
                    unityImportWatchFolder = editedWatchFolder;
                    unityImportWatchFolderManualOverride = !string.IsNullOrWhiteSpace(editedWatchFolder);
                }

                if (GUILayout.Button("\u9009\u62e9", GUILayout.Width(72)))
                {
                    var picked = EditorUtility.OpenFolderPanel("\u9009\u62e9 Unity FBX \u5bfc\u5165\u76d1\u542c\u76ee\u5f55", Application.dataPath, string.Empty);
                    if (!string.IsNullOrEmpty(picked))
                    {
                        unityImportWatchFolder = global::UnityAutoMaterialTextureUtility.NormalizeToAssetPath(picked) ?? picked;
                        unityImportWatchFolderManualOverride = true;
                    }
                }
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField("当前场景资源目录", hasAutoWatchFolder ? autoWatchFolder : "未找到", EditorStyles.miniLabel);
                using (new EditorGUI.DisabledScope(!hasAutoWatchFolder))
                {
                    if (GUILayout.Button("使用当前场景资源目录", GUILayout.Width(150)))
                    {
                        unityImportWatchFolder = autoWatchFolder;
                        unityImportWatchFolderManualOverride = false;
                    }
                }
            }

            if (EditorGUI.EndChangeCheck())
            {
                if (unityImportWatchFolderManualOverride && string.IsNullOrWhiteSpace(unityImportWatchFolder))
                {
                    unityImportWatchFolderManualOverride = false;
                }

                EditorPrefs.SetBool(UnityImportEnabledPrefsKey, unityImportEnabled);
                EditorPrefs.SetString(UnityImportWatchFolderPrefsKey, unityImportWatchFolder ?? string.Empty);
                EditorPrefs.SetBool(UnityImportWatchFolderManualOverridePrefsKey, unityImportWatchFolderManualOverride);
            }

            if (GUILayout.Button("\u6e05\u7a7a Unity \u81ea\u52a8\u5bfc\u5165\u521b\u5efa\u8bb0\u5f55"))
            {
                UnityMaxBridgeUnityImportPostprocessor.ClearCreatedAssetPathCache();
            }

            var effectiveWatchFolder = GetEffectiveUnityImportWatchFolder();
            var assetFolder = global::UnityAutoMaterialTextureUtility.NormalizeToAssetPath(effectiveWatchFolder);
            if (unityImportEnabled && (string.IsNullOrEmpty(assetFolder) || !AssetDatabase.IsValidFolder(assetFolder)))
            {
                EditorGUILayout.HelpBox("未找到当前场景对应的 BattleMap 资源目录，请手动选择 Assets 下的有效监听目录。", MessageType.Warning);
            }
            else
            {
                var source = unityImportWatchFolderManualOverride ? "手动覆盖" : "当前场景资源目录";
                EditorGUILayout.HelpBox("当前生效监听目录: " + effectiveWatchFolder + "\n来源: " + source + "\n开启后，指定目录内首次导入的 FBX 会自动在场景根节点创建实例并赋材质；同路径重导入保留已有场景实例材质。", MessageType.Info);
            }
        }

        private static string GetEffectiveUnityImportWatchFolder()
        {
            var manualOverride = EditorPrefs.GetBool(UnityImportWatchFolderManualOverridePrefsKey, false);
            var savedFolder = EditorPrefs.GetString(UnityImportWatchFolderPrefsKey, string.Empty);
            if (manualOverride && !string.IsNullOrWhiteSpace(savedFolder))
            {
                return savedFolder;
            }

            return GetCurrentBattleMapSceneRoot();
        }

        private static string GetCurrentBattleMapSceneRoot()
        {
            var scene = EditorSceneManager.GetActiveScene();
            if (!scene.IsValid() || string.IsNullOrEmpty(scene.path))
            {
                return string.Empty;
            }

            var sceneName = Path.GetFileNameWithoutExtension(scene.path);
            if (string.IsNullOrEmpty(sceneName))
            {
                return string.Empty;
            }

            var directFolder = (BattleMapFolder + "/" + sceneName).Replace("\\", "/");
            if (AssetDatabase.IsValidFolder(directFolder))
            {
                return directFolder;
            }

            var sceneFolder = Path.GetDirectoryName(scene.path);
            while (!string.IsNullOrEmpty(sceneFolder) && sceneFolder.Replace("\\", "/").StartsWith("Assets", StringComparison.OrdinalIgnoreCase))
            {
                var normalized = sceneFolder.Replace("\\", "/");
                if (normalized.StartsWith(BattleMapFolder + "/", StringComparison.OrdinalIgnoreCase) && AssetDatabase.IsValidFolder(normalized))
                {
                    return normalized;
                }

                sceneFolder = Path.GetDirectoryName(sceneFolder);
            }

            return string.Empty;
        }

        private GameObject[] CollectSelectedRoots()
        {
            var roots = new List<GameObject>();
            var seen = new HashSet<GameObject>();
            foreach (var gameObject in Selection.gameObjects)
            {
                if (gameObject == null || !includeInactive && !gameObject.activeInHierarchy)
                {
                    continue;
                }

                var parentSelected = false;
                var parent = gameObject.transform.parent;
                while (parent != null)
                {
                    if (Array.IndexOf(Selection.gameObjects, parent.gameObject) >= 0)
                    {
                        parentSelected = true;
                        break;
                    }

                    parent = parent.parent;
                }

                if (!parentSelected && seen.Add(gameObject))
                {
                    roots.Add(gameObject);
                }
            }

            return roots.ToArray();
        }

        private static Type FindFbxModelExporterType()
        {
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                var type = assembly.GetType("UnityEditor.Formats.Fbx.Exporter.ModelExporter");
                if (type != null)
                {
                    return type;
                }
            }

            return Type.GetType("UnityEditor.Formats.Fbx.Exporter.ModelExporter, Unity.Formats.Fbx.Editor");
        }

        private static void InvokeFbxExport(Type modelExporterType, string fbxPath, GameObject[] selectedRoots)
        {
            var objectArray = new UnityEngine.Object[selectedRoots.Length];
            for (var i = 0; i < selectedRoots.Length; i++)
            {
                objectArray[i] = selectedRoots[i];
            }

            var exportObjects = modelExporterType.GetMethod("ExportObjects", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(string), typeof(UnityEngine.Object[]) }, null);
            if (exportObjects != null)
            {
                exportObjects.Invoke(null, new object[] { fbxPath, objectArray });
                return;
            }

            exportObjects = modelExporterType.GetMethod("ExportObjects", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(string), typeof(GameObject[]) }, null);
            if (exportObjects != null)
            {
                exportObjects.Invoke(null, new object[] { fbxPath, selectedRoots });
                return;
            }

            var exportObject = modelExporterType.GetMethod("ExportObject", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(string), typeof(GameObject) }, null);
            if (exportObject != null && selectedRoots.Length == 1)
            {
                exportObject.Invoke(null, new object[] { fbxPath, selectedRoots[0] });
                return;
            }

            throw new MissingMethodException("\u6ca1\u6709\u5728 Unity FBX Exporter \u4e2d\u627e\u5230\u53ef\u7528\u7684 ModelExporter.ExportObjects \u5bfc\u51fa\u63a5\u53e3\u3002");
        }

        private static MaterialExportCollection CollectMaterialExports(GameObject[] selectedRoots, string textureFolder)
        {
            var copied = 0;
            var materials = new Dictionary<string, MaterialExportInfo>(StringComparer.OrdinalIgnoreCase);
            var copiedTargets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (!string.IsNullOrEmpty(textureFolder))
            {
                Directory.CreateDirectory(textureFolder);
            }

            foreach (var root in selectedRoots)
            {
                var renderers = root.GetComponentsInChildren<Renderer>(true);
                foreach (var renderer in renderers)
                {
                    foreach (var material in renderer.sharedMaterials)
                    {
                        if (material == null)
                        {
                            continue;
                        }

                        var materialName = material.name;
                        if (!materials.ContainsKey(materialName))
                        {
                            materials.Add(materialName, new MaterialExportInfo
                            {
                                Name = materialName,
                                Color = GetMaterialColor(material),
                                ColorTexturePath = string.Empty
                            });
                        }

                        var dependencies = EditorUtility.CollectDependencies(new UnityEngine.Object[] { material });
                        var colorTexture = GetColorTexture(material) ?? GetFallbackColorTexture(dependencies);
                        if (colorTexture != null && !string.IsNullOrEmpty(textureFolder))
                        {
                            var copiedTexturePath = CopyTextureAsset(colorTexture, textureFolder, copiedTargets, ref copied);
                            if (!string.IsNullOrEmpty(copiedTexturePath))
                            {
                                materials[materialName].ColorTexturePath = copiedTexturePath;
                            }
                        }

                        foreach (var dependency in dependencies)
                        {
                            if (!(dependency is Texture))
                            {
                                continue;
                            }

                            CopyTextureAsset((Texture)dependency, textureFolder, copiedTargets, ref copied);
                        }
                    }
                }
            }

            return new MaterialExportCollection(new List<MaterialExportInfo>(materials.Values), copied);
        }

        private static string CopyTextureAsset(Texture texture, string textureFolder, HashSet<string> copiedTargets, ref int copied)
        {
            if (texture == null || string.IsNullOrEmpty(textureFolder))
            {
                return string.Empty;
            }

            var textureAssetPath = AssetDatabase.GetAssetPath(texture);
            if (string.IsNullOrEmpty(textureAssetPath) || !File.Exists(textureAssetPath))
            {
                return string.Empty;
            }

            var textureFileName = SanitizeName(Path.GetFileName(textureAssetPath));
            var targetPath = Path.Combine(textureFolder, textureFileName);
            if (copiedTargets.Add(targetPath))
            {
                File.Copy(textureAssetPath, targetPath, true);
                copied++;
            }

            return targetPath;
        }

        private static Texture GetColorTexture(Material material)
        {
            foreach (var propertyName in ColorTextureProperties)
            {
                if (material.HasProperty(propertyName))
                {
                    var texture = material.GetTexture(propertyName);
                    if (texture != null)
                    {
                        return texture;
                    }
                }
            }

            return null;
        }

        private static Texture GetFallbackColorTexture(UnityEngine.Object[] dependencies)
        {
            Texture firstTexture = null;
            foreach (var dependency in dependencies)
            {
                var texture = dependency as Texture;
                if (texture == null)
                {
                    continue;
                }

                if (firstTexture == null)
                {
                    firstTexture = texture;
                }

                var textureAssetPath = AssetDatabase.GetAssetPath(texture).ToLowerInvariant();
                var textureName = texture.name.ToLowerInvariant();
                var identity = textureAssetPath + " " + textureName;
                if (identity.Contains("_d") || identity.Contains("diffuse") || identity.Contains("albedo") || identity.Contains("base") || identity.Contains("color"))
                {
                    return texture;
                }
            }

            return firstTexture;
        }

        private static Color GetMaterialColor(Material material)
        {
            if (material.HasProperty("_BaseColor"))
            {
                return material.GetColor("_BaseColor");
            }

            if (material.HasProperty("_Color"))
            {
                return material.GetColor("_Color");
            }

            return Color.white;
        }

        private static void WriteMaterialMap(string materialMapPath, MaterialExportCollection materials)
        {
            var text = new StringBuilder();
            text.AppendLine("materialName\tcolorR\tcolorG\tcolorB\tcolorTexturePath");
            foreach (var material in materials.Items)
            {
                text.Append(EscapeTsv(material.Name));
                text.Append("\t");
                text.Append(ColorByte(material.Color.r));
                text.Append("\t");
                text.Append(ColorByte(material.Color.g));
                text.Append("\t");
                text.Append(ColorByte(material.Color.b));
                text.Append("\t");
                text.Append(EscapeTsv(material.ColorTexturePath.Replace("\\", "/")));
                text.AppendLine();
            }

            File.WriteAllText(materialMapPath, text.ToString(), Encoding.UTF8);
        }

        private static void WriteManifest(string manifestPath, string fbxPath, GameObject[] selectedRoots, string textureFolder, string materialMapPath, int copiedTextureCount)
        {
            var json = new StringBuilder();
            json.AppendLine("{");
            json.AppendLine("  \"bridge\": \"UnityMaxBridge\",");
            json.AppendLine("  \"version\": \"0.7.0-max2022-material-map\",");
            json.AppendLine("  \"sourceApplication\": \"Unity\",");
            json.AppendLine("  \"targetApplication\": \"Autodesk 3ds Max 2022\",");
            json.AppendLine("  \"exporterPackage\": \"" + FbxExporterPackageName + "\",");
            json.AppendLine("  \"exportedAtUtc\": \"" + DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture) + "\",");
            json.AppendLine("  \"fbxPath\": \"" + EscapeJson(fbxPath.Replace("\\", "/")) + "\",");
            json.AppendLine("  \"textureFolder\": \"" + EscapeJson(textureFolder.Replace("\\", "/")) + "\",");
            json.AppendLine("  \"materialMapPath\": \"" + EscapeJson(materialMapPath.Replace("\\", "/")) + "\",");
            json.AppendLine("  \"copiedTextureCount\": " + copiedTextureCount + ",");
            json.AppendLine("  \"rootCount\": " + selectedRoots.Length + ",");
            json.AppendLine("  \"roots\": [");
            for (var i = 0; i < selectedRoots.Length; i++)
            {
                json.Append("    \"" + EscapeJson(selectedRoots[i].name) + "\"");
                json.AppendLine(i + 1 < selectedRoots.Length ? "," : string.Empty);
            }

            json.AppendLine("  ]");
            json.AppendLine("}");
            File.WriteAllText(manifestPath, json.ToString(), Encoding.UTF8);
        }

        private static void WriteLatestManifestPointer(string exportFolder, string manifestPath)
        {
            var pointerPath = Path.Combine(exportFolder, LatestManifestFileName);
            var tempPath = pointerPath + ".tmp";
            File.WriteAllText(tempPath, manifestPath, Encoding.UTF8);
            if (File.Exists(pointerPath))
            {
                File.Delete(pointerPath);
            }

            File.Move(tempPath, pointerPath);
        }

        private static string SanitizeName(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return "UnitySelection";
            }

            var builder = new StringBuilder(value.Length);
            foreach (var c in value)
            {
                builder.Append(char.IsLetterOrDigit(c) || c == '_' || c == '-' || c == '.' ? c : '_');
            }

            return builder.ToString();
        }

        private static string EscapeJson(string value)
        {
            return value.Replace("\\", "\\\\").Replace("\"", "\\\"");
        }

        private static string EscapeTsv(string value)
        {
            return (value ?? string.Empty).Replace("\t", " ").Replace("\r", " ").Replace("\n", " ");
        }

        private static int ColorByte(float value)
        {
            return Mathf.Clamp(Mathf.RoundToInt(value * 255f), 0, 255);
        }

        private sealed class MaterialExportInfo
        {
            public string Name;
            public Color Color;
            public string ColorTexturePath;
        }

        private sealed class MaterialExportCollection
        {
            public MaterialExportCollection(List<MaterialExportInfo> items, int copiedTextureCount)
            {
                Items = items;
                CopiedTextureCount = copiedTextureCount;
            }

            public List<MaterialExportInfo> Items { get; private set; }
            public int CopiedTextureCount { get; private set; }
        }
    }
}
