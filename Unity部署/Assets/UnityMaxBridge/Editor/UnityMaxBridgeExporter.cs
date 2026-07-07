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
        private const string GlobalLatestManifestFileName = "unitymax_latest_global.txt";
        private const string GlobalBridgeFolderName = "UnityMaxBridge";
        private const string ExportFolderPrefsKey = "UnityMaxBridge.ExportFolder";
        public const string UnityImportEnabledPrefsKey = "UnityMaxBridge.UnityImport.Enabled";
        public const string UnityImportWatchFolderPrefsKey = "UnityMaxBridge.UnityImport.WatchFolder";
        private const string UnityImportWatchFolderManualOverridePrefsKey = "UnityMaxBridge.UnityImport.WatchFolder.ManualOverride";
        private const string PreferOriginalFbxPrefsKey = "UnityMaxBridge.Export.PreferOriginalFbx";
        private const string BattleMapFolder = "Assets/Res/Art/Maps/BattleMap";
        private static readonly string[] ColorTextureProperties = { "_BaseMap", "_MainTex", "_BaseColorMap", "_AlbedoMap", "_DiffuseMap", "_ColorMap" };

        private string exportFolder;
        private string unityImportWatchFolder;
        private bool includeInactive = true;
        private bool notifyMaxListener = true;
        private bool copyTextures = true;
        private bool unityImportEnabled;
        private bool preferOriginalFbx = true;

        [MenuItem("Tools/Xx工具箱/Unity到Max桥接/导出选中模型到Max 2022")]
        public static void ShowWindow()
        {
            GetWindow<UnityMaxBridgeExporter>("通往Max的桥");
        }

        private void OnEnable()
        {
            exportFolder = EditorPrefs.GetString(ExportFolderPrefsKey, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop), DefaultExportFolder));
            unityImportEnabled = EditorPrefs.GetBool(UnityImportEnabledPrefsKey, false);
            unityImportWatchFolder = GetCurrentBattleMapSceneRoot();
            EditorPrefs.SetString(UnityImportWatchFolderPrefsKey, unityImportWatchFolder ?? string.Empty);
            EditorPrefs.SetBool(UnityImportWatchFolderManualOverridePrefsKey, false);
            preferOriginalFbx = EditorPrefs.GetBool(PreferOriginalFbxPrefsKey, true);
        }

        private void OnGUI()
        {
            EditorGUILayout.LabelField("FBX 自动桥接到 Autodesk 3ds Max 2022", EditorStyles.boldLabel);
            EditorGUILayout.Space(6);

            using (new EditorGUILayout.HorizontalScope())
            {
                exportFolder = EditorGUILayout.TextField("导出目录", exportFolder);
                if (GUILayout.Button("浏览", GUILayout.Width(72)))
                {
                    var picked = EditorUtility.OpenFolderPanel("选择导出目录", exportFolder, string.Empty);
                    if (!string.IsNullOrEmpty(picked))
                    {
                        exportFolder = picked;
                    }
                }
            }

            includeInactive = EditorGUILayout.ToggleLeft("允许导出未激活的选中根节点", includeInactive);

            EditorGUILayout.Space(8);
            notifyMaxListener = EditorGUILayout.ToggleLeft("通知 Max 后台自动导入服务", notifyMaxListener);
            copyTextures = EditorGUILayout.ToggleLeft("导出时复制材质贴图", copyTextures);
            EditorGUI.BeginChangeCheck();
            preferOriginalFbx = EditorGUILayout.ToggleLeft("优先使用原始 FBX（保留原始拓扑）", preferOriginalFbx);
            if (EditorGUI.EndChangeCheck())
            {
                EditorPrefs.SetBool(PreferOriginalFbxPrefsKey, preferOriginalFbx);
            }

            EditorGUILayout.Space(8);
            DrawUnityImportSettings();

            EditorGUILayout.Space(8);
            EditorGUILayout.HelpBox("请先在 3ds Max 2022 中安装并启动后台监听服务。Unity 每次导出都会写入全局 latest 指针，Max 会自动跟随当前导出目录并导入最新 FBX。", MessageType.Info);

            using (new EditorGUI.DisabledScope(Selection.gameObjects.Length == 0))
            {
                if (GUILayout.Button("导出 FBX 到 Max", GUILayout.Height(34)))
                {
                    ExportSelection();
                }
            }

            if (Selection.gameObjects.Length == 0)
            {
                EditorGUILayout.HelpBox("请先在场景中选择一个或多个要导出的模型对象。", MessageType.Warning);
            }
        }

        private void ExportSelection()
        {
            if (string.IsNullOrWhiteSpace(exportFolder))
            {
                EditorUtility.DisplayDialog("Unity到Max桥接", "请先选择导出目录。", "确定");
                return;
            }

            var selectedRoots = CollectSelectedRoots();
            if (selectedRoots.Length == 0)
            {
                EditorUtility.DisplayDialog("Unity到Max桥接", "请先选择一个或多个要导出的 GameObject。", "确定");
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
                var geometryExport = TryCopyOriginalFbxForExport(selectedRoots, fbxPath, preferOriginalFbx);
                if (!geometryExport.UsedOriginalFbx)
                {
                    var modelExporterType = FindFbxModelExporterType();
                    if (modelExporterType == null)
                    {
                        EditorUtility.DisplayDialog(
                            "Unity到Max桥接",
                            "当前项目没有安装 Unity FBX Exporter。\n\n原始 FBX 转发不可用，回退导出需要先在 Package Manager 中安装 com.unity.formats.fbx。",
                            "确定");
                        return;
                    }

                    InvokeFbxExport(modelExporterType, fbxPath, selectedRoots);
                    geometryExport = GeometryExportResult.UnityFbxExport(geometryExport.FallbackReason);
                }

                var sourceFbxAliases = BuildSourceFbxAliases(geometryExport.SourceAssetPath, fbxPath);
                var materials = CollectMaterialExports(selectedRoots, copyTextures ? textureFolder : string.Empty, sourceFbxAliases);
                WriteMaterialMap(materialMapPath, materials);
                WriteManifest(manifestPath, fbxPath, selectedRoots, copyTextures ? textureFolder : string.Empty, materialMapPath, materials.CopiedTextureCount, geometryExport.GeometrySource, geometryExport.SourceAssetPath);
                if (notifyMaxListener)
                {
                    WriteLatestManifestPointer(exportFolder, manifestPath);
                    WriteGlobalLatestManifestPointer(manifestPath);
                }

                AssetDatabase.Refresh();
                Debug.Log("Unity到Max桥接：已导出 FBX，几何来源=" + geometryExport.GeometrySource + "，" + geometryExport.Message + "，Manifest=" + manifestPath);
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
                EditorUtility.DisplayDialog("Unity到Max桥接", "FBX 导出失败：\n" + ex.Message, "确定");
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
            EditorGUILayout.LabelField("Unity 导入后自动处理", EditorStyles.boldLabel);

            var autoWatchFolder = GetCurrentBattleMapSceneRoot();
            var hasAutoWatchFolder = !string.IsNullOrEmpty(autoWatchFolder) && AssetDatabase.IsValidFolder(autoWatchFolder);
            unityImportWatchFolder = hasAutoWatchFolder ? autoWatchFolder : string.Empty;

            EditorGUI.BeginChangeCheck();
            unityImportEnabled = EditorGUILayout.ToggleLeft("启用 Unity 导入后自动创建场景物体", unityImportEnabled);
            using (new EditorGUI.DisabledScope(true))
            {
                EditorGUILayout.TextField("Unity FBX 导入监听目录", unityImportWatchFolder);
            }
            EditorGUILayout.LabelField("当前场景资源目录", hasAutoWatchFolder ? autoWatchFolder : "未找到", EditorStyles.miniLabel);

            if (EditorGUI.EndChangeCheck())
            {
                EditorPrefs.SetBool(UnityImportEnabledPrefsKey, unityImportEnabled);
            }
            EditorPrefs.SetString(UnityImportWatchFolderPrefsKey, unityImportWatchFolder ?? string.Empty);
            EditorPrefs.SetBool(UnityImportWatchFolderManualOverridePrefsKey, false);

            if (GUILayout.Button("清空 Unity 自动导入创建记录"))
            {
                UnityMaxBridgeUnityImportPostprocessor.ClearCreatedAssetPathCache();
            }

            var effectiveWatchFolder = GetEffectiveUnityImportWatchFolder();
            var assetFolder = global::UnityAutoMaterialTextureUtility.NormalizeToAssetPath(effectiveWatchFolder);
            if (unityImportEnabled && (string.IsNullOrEmpty(assetFolder) || !AssetDatabase.IsValidFolder(assetFolder)))
            {
                EditorGUILayout.HelpBox("未找到当前场景对应的 BattleMap 资源目录。请确认当前场景位于 BattleMap 资源目录下，或存在 Assets/Res/Art/Maps/BattleMap/<当前场景名>。", MessageType.Warning);
            }
            else
            {
                EditorGUILayout.HelpBox("当前生效监听目录: " + effectiveWatchFolder + "\n来源: 当前场景资源目录\n开启后，当前场景资源目录内首次导入的 FBX 会自动在场景根节点创建实例并赋材质；同路径重导入保留已有场景实例材质。", MessageType.Info);
            }
        }

        private static string GetEffectiveUnityImportWatchFolder()
        {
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

        private static GeometryExportResult TryCopyOriginalFbxForExport(GameObject[] selectedRoots, string fbxPath, bool preferOriginal)
        {
            if (!preferOriginal)
            {
                return GeometryExportResult.Fallback("已关闭原始 FBX 优先模式");
            }

            if (selectedRoots.Length != 1)
            {
                return GeometryExportResult.Fallback("选择了多个根对象，回退到 Unity Mesh 导出；该路径可能会三角化");
            }

            var root = selectedRoots[0];
            var outermostRoot = PrefabUtility.GetOutermostPrefabInstanceRoot(root);
            if (outermostRoot == null)
            {
                return GeometryExportResult.Fallback("选中对象不是 Prefab/FBX 实例，回退到 Unity Mesh 导出；该路径可能会三角化");
            }

            if (outermostRoot != root)
            {
                return GeometryExportResult.Fallback("选中对象不是 FBX 实例根节点，回退到 Unity Mesh 导出以保持选区精确；该路径可能会三角化");
            }

            var sourceAssetPath = GetOriginalFbxAssetPath(root);
            if (string.IsNullOrEmpty(sourceAssetPath))
            {
                return GeometryExportResult.Fallback("未找到可转发的原始 FBX 资产，回退到 Unity Mesh 导出；该路径可能会三角化");
            }

            var projectRoot = Path.GetDirectoryName(Application.dataPath);
            var sourceFullPath = Path.GetFullPath(Path.Combine(projectRoot, sourceAssetPath));
            if (!File.Exists(sourceFullPath))
            {
                return GeometryExportResult.Fallback("原始 FBX 文件不存在，回退到 Unity Mesh 导出；该路径可能会三角化: " + sourceAssetPath);
            }

            Directory.CreateDirectory(Path.GetDirectoryName(fbxPath));
            File.Copy(sourceFullPath, fbxPath, true);
            return GeometryExportResult.OriginalFbx(sourceAssetPath, "已转发原始 FBX，保留源文件拓扑: " + sourceAssetPath);
        }

        private static string GetOriginalFbxAssetPath(GameObject root)
        {
            var source = PrefabUtility.GetCorrespondingObjectFromOriginalSource(root);
            var sourceAssetPath = AssetDatabase.GetAssetPath(source);
            if (IsFbxAssetPath(sourceAssetPath))
            {
                return sourceAssetPath;
            }

            source = PrefabUtility.GetCorrespondingObjectFromSource(root);
            sourceAssetPath = AssetDatabase.GetAssetPath(source);
            if (IsFbxAssetPath(sourceAssetPath))
            {
                return sourceAssetPath;
            }

            var prefabAssetPath = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(root);
            return IsFbxAssetPath(prefabAssetPath) ? prefabAssetPath : string.Empty;
        }

        private static bool IsFbxAssetPath(string assetPath)
        {
            return !string.IsNullOrEmpty(assetPath) && assetPath.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase);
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

            throw new MissingMethodException("没有在 Unity FBX Exporter 中找到可用的 ModelExporter.ExportObjects 导出接口。");
        }

        private static MaterialExportCollection CollectMaterialExports(GameObject[] selectedRoots, string textureFolder, string sourceFbxAliases)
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
                                RendererNames = BuildNameAliases(renderer.name),
                                RootNames = BuildNameAliases(root.name),
                                SourceFbxNames = sourceFbxAliases ?? string.Empty,
                                Color = GetMaterialColor(material),
                                ColorTexturePath = string.Empty
                            });
                        }
                        else
                        {
                            var materialInfo = materials[materialName];
                            materialInfo.RendererNames = AppendNameAliases(materialInfo.RendererNames, renderer.name);
                            materialInfo.RootNames = AppendNameAliases(materialInfo.RootNames, root.name);
                            materialInfo.SourceFbxNames = AppendAliases(materialInfo.SourceFbxNames, sourceFbxAliases);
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
            text.AppendLine("materialName\tcolorR\tcolorG\tcolorB\tcolorTexturePath\trendererName\trootName\tsourceFbxName");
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
                text.Append("\t");
                text.Append(EscapeTsv(material.RendererNames));
                text.Append("\t");
                text.Append(EscapeTsv(material.RootNames));
                text.Append("\t");
                text.Append(EscapeTsv(material.SourceFbxNames));
                text.AppendLine();
            }

            File.WriteAllText(materialMapPath, text.ToString(), Encoding.UTF8);
        }

        private static string BuildSourceFbxAliases(string sourceAssetPath, string copiedFbxPath)
        {
            var aliases = string.Empty;
            if (!string.IsNullOrEmpty(sourceAssetPath))
            {
                aliases = AppendAlias(aliases, Path.GetFileNameWithoutExtension(sourceAssetPath));
                aliases = AppendAlias(aliases, Path.GetFileName(sourceAssetPath));
            }

            if (!string.IsNullOrEmpty(copiedFbxPath))
            {
                aliases = AppendAlias(aliases, Path.GetFileNameWithoutExtension(copiedFbxPath));
                aliases = AppendAlias(aliases, Path.GetFileName(copiedFbxPath));
            }

            return aliases;
        }

        private static string BuildNameAliases(string name)
        {
            return AppendNameAliases(string.Empty, name);
        }

        private static string AppendNameAliases(string aliases, string name)
        {
            aliases = AppendAlias(aliases, name);
            aliases = AppendAlias(aliases, StripUnityDuplicateSuffix(name));
            return aliases;
        }

        private static string AppendAliases(string aliases, string aliasesToAppend)
        {
            var parts = (aliasesToAppend ?? string.Empty).Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (var part in parts)
            {
                aliases = AppendAlias(aliases, part);
            }

            return aliases ?? string.Empty;
        }

        private static string AppendAlias(string aliases, string alias)
        {
            alias = (alias ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(alias))
            {
                return aliases ?? string.Empty;
            }

            var existing = (aliases ?? string.Empty).Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (var item in existing)
            {
                if (string.Equals(item.Trim(), alias, StringComparison.OrdinalIgnoreCase))
                {
                    return aliases ?? string.Empty;
                }
            }

            return string.IsNullOrEmpty(aliases) ? alias : aliases + ";" + alias;
        }

        private static string StripUnityDuplicateSuffix(string name)
        {
            name = (name ?? string.Empty).Trim();
            if (!name.EndsWith(")", StringComparison.Ordinal))
            {
                return name;
            }

            var openIndex = name.LastIndexOf(" (", StringComparison.Ordinal);
            if (openIndex < 0)
            {
                return name;
            }

            var suffix = name.Substring(openIndex + 2, name.Length - openIndex - 3);
            int number;
            return int.TryParse(suffix, out number) ? name.Substring(0, openIndex) : name;
        }

        private static void WriteManifest(string manifestPath, string fbxPath, GameObject[] selectedRoots, string textureFolder, string materialMapPath, int copiedTextureCount, string geometrySource, string sourceAssetPath)
        {
            var json = new StringBuilder();
            json.AppendLine("{");
            json.AppendLine("  \"bridge\": \"UnityMaxBridge\",");
            json.AppendLine("  \"version\": \"0.8.0-original-fbx-topology\",");
            json.AppendLine("  \"sourceApplication\": \"Unity\",");
            json.AppendLine("  \"targetApplication\": \"Autodesk 3ds Max 2022\",");
            json.AppendLine("  \"exporterPackage\": \"" + FbxExporterPackageName + "\",");
            json.AppendLine("  \"exportedAtUtc\": \"" + DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture) + "\",");
            json.AppendLine("  \"geometrySource\": \"" + EscapeJson(geometrySource) + "\",");
            json.AppendLine("  \"sourceAssetPath\": \"" + EscapeJson(sourceAssetPath ?? string.Empty) + "\",");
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
            WritePointerFile(pointerPath, manifestPath);
        }

        private static void WriteGlobalLatestManifestPointer(string manifestPath)
        {
            var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrEmpty(localAppData))
            {
                return;
            }

            var pointerPath = Path.Combine(localAppData, GlobalBridgeFolderName, GlobalLatestManifestFileName);
            WritePointerFile(pointerPath, manifestPath);
        }

        private static void WritePointerFile(string pointerPath, string manifestPath)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(pointerPath));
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
            return (value ?? string.Empty).Replace("\\", "\\\\").Replace("\"", "\\\"");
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
            public string RendererNames;
            public string RootNames;
            public string SourceFbxNames;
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

        private sealed class GeometryExportResult
        {
            public bool UsedOriginalFbx;
            public string GeometrySource;
            public string SourceAssetPath;
            public string FallbackReason;
            public string Message;

            public static GeometryExportResult OriginalFbx(string sourceAssetPath, string message)
            {
                return new GeometryExportResult
                {
                    UsedOriginalFbx = true,
                    GeometrySource = "OriginalFbx",
                    SourceAssetPath = sourceAssetPath ?? string.Empty,
                    FallbackReason = string.Empty,
                    Message = message
                };
            }

            public static GeometryExportResult Fallback(string reason)
            {
                return new GeometryExportResult
                {
                    UsedOriginalFbx = false,
                    GeometrySource = "UnityFbxExporter",
                    SourceAssetPath = string.Empty,
                    FallbackReason = reason ?? string.Empty,
                    Message = reason ?? string.Empty
                };
            }

            public static GeometryExportResult UnityFbxExport(string reason)
            {
                return new GeometryExportResult
                {
                    UsedOriginalFbx = false,
                    GeometrySource = "UnityFbxExporter",
                    SourceAssetPath = string.Empty,
                    FallbackReason = reason ?? string.Empty,
                    Message = "已使用 Unity Mesh 导出。原因: " + (string.IsNullOrEmpty(reason) ? "未使用原始 FBX 转发" : reason)
                };
            }
        }
    }
}
