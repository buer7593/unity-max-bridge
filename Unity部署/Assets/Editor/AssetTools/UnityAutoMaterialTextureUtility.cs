using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

public static class UnityAutoMaterialTextureUtility
{
    private static Shader ResolveEnvironmentShader()
    {
        var name = System.Environment.GetEnvironmentVariable("UNITY_MAX_ENV_SHADER");
        if (!string.IsNullOrWhiteSpace(name))
        {
            var explicitShader = Shader.Find(name);
            if (explicitShader != null) return explicitShader;
        }
        var exact = Shader.Find("Env_Lit");
        if (exact != null) return exact;
        Shader match = null;
        foreach (var guid in AssetDatabase.FindAssets("t:Shader"))
        {
            var asset = AssetDatabase.LoadAssetAtPath<Shader>(AssetDatabase.GUIDToAssetPath(guid));
            if (asset == null || !asset.name.EndsWith("/Env_Lit", System.StringComparison.Ordinal)) continue;
            if (match != null && match != asset)
            {
                Debug.LogWarning("Multiple Env_Lit shaders found. Set UNITY_MAX_ENV_SHADER to select the full shader name.");
                return null;
            }
            match = asset;
        }
        return match;
    }

    private const string LogPrefix = "[Unity自动赋予材质贴图]";
    private const string FallbackMaterialPath = "Assets/Res/Art/Maps/BattleMap/BakeMaterial/BakeMaterial_White.mat";

    private enum TextureKind
    {
        Base,
        Mask,
        Normal
    }

    public sealed class AutoAssignResult
    {
        public string MaterialFolder;
        public string TextureFolder;
        public int RendererCount;
        public int CreatedMaterialCount;
        public int ReusedMaterialCount;
        public int AssignedSlotCount;
        public int TextureAssignedCount;
        public readonly List<string> Logs = new List<string>();
    }

    private sealed class TextureCandidate
    {
        public Texture2D Texture;
        public string NameKey;
        public string KindlessNameKey;
        public int Tile;
    }

    public static AutoAssignResult CreateEnvLitMaterialsForRoot(GameObject root, string sourceAssetPath, bool logToConsole)
    {
        var renderers = new List<Renderer>();
        if (root != null)
        {
            renderers.AddRange(root.GetComponentsInChildren<Renderer>(true));
        }

        return CreateEnvLitMaterialsForRenderers(renderers, sourceAssetPath, logToConsole);
    }

    public static AutoAssignResult CreateEnvLitMaterialsForRenderers(List<Renderer> renderers, string sourceAssetPath, bool logToConsole)
    {
        var result = new AutoAssignResult();
        if (renderers == null || renderers.Count == 0)
        {
            result.Logs.Add("没有找到 Renderer。");
            FlushLogs(result, logToConsole);
            return result;
        }

        var assetFolder = GuessMatsFolderFromAssetPath(sourceAssetPath);
        if (string.IsNullOrEmpty(assetFolder) || !AssetDatabase.IsValidFolder(assetFolder))
        {
            result.Logs.Add("没有找到有效的 Mats 目录: " + sourceAssetPath);
            ApplyFallbackMaterial(renderers, result, "找不到 Mats 目录");
            FlushLogs(result, logToConsole);
            return result;
        }

        var shader = ResolveEnvironmentShader();
        if (shader == null)
        {
            result.Logs.Add("没有找到 Shader: Env_Lit");
            FlushLogs(result, logToConsole);
            return result;
        }

        result.MaterialFolder = assetFolder;
        result.TextureFolder = ResolveTexsFolderFromMatsFolder(assetFolder);
        result.RendererCount = renderers.Count;

        if (string.IsNullOrEmpty(result.TextureFolder) || !AssetDatabase.IsValidFolder(result.TextureFolder))
        {
            result.Logs.Add("没有找到有效的 Texs 目录，使用默认 BakeMaterial。");
            ApplyFallbackMaterial(renderers, result, "找不到 Texs 目录");
            FlushLogs(result, logToConsole);
            return result;
        }

        var sceneKey = GetSceneKeyFromMatsFolder(assetFolder);
        var textureLookup = BuildTextureLookup(result.TextureFolder);
        var textureCandidates = BuildTextureCandidates(result.TextureFolder);
        result.Logs.Add("使用材质目录: " + assetFolder);
        if (!string.IsNullOrEmpty(result.TextureFolder))
        {
            result.Logs.Add("使用贴图目录: " + result.TextureFolder);
        }

        foreach (var renderer in renderers)
        {
            if (renderer == null)
            {
                continue;
            }

            var mesh = GetRendererMesh(renderer);
            if (mesh == null)
            {
                result.Logs.Add("跳过，无 Mesh: " + GetHierarchyPath(renderer.transform));
                continue;
            }

            var uvTiles = GetSubMeshUvTiles(mesh);
            if (uvTiles.Count == 0)
            {
                result.Logs.Add("跳过，无 UV: " + GetHierarchyPath(renderer.transform));
                continue;
            }

            var useTileSuffix = HasMultipleUvTiles(uvTiles);
            var slots = renderer.sharedMaterials;
            if (slots.Length < mesh.subMeshCount)
            {
                var newSlots = new Material[mesh.subMeshCount];
                for (var i = 0; i < slots.Length; i++)
                {
                    newSlots[i] = slots[i];
                }

                slots = newSlots;
            }

            Undo.RecordObject(renderer, "Unity自动赋予材质贴图");
            for (var subMeshIndex = 0; subMeshIndex < mesh.subMeshCount; subMeshIndex++)
            {
                var tile = subMeshIndex < uvTiles.Count ? uvTiles[subMeshIndex] : 1001;
                var modelName = GetModelName(renderer, mesh);
                var materialName = BuildUvTileMaterialName(modelName, tile, useTileSuffix);
                var material = LoadOrCreateMaterial(assetFolder, materialName, shader, result);
                result.TextureAssignedCount += AssignTexturesToMaterial(material, textureLookup, textureCandidates, material.name, tile, sceneKey);
                slots[subMeshIndex] = material;
                result.AssignedSlotCount++;
                result.Logs.Add("Element " + subMeshIndex + " -> " + material.name);
            }

            AssignSharedMaterials(renderer, slots);
        }

        AssetDatabase.SaveAssets();
        if (result.TextureAssignedCount == 0)
        {
            ApplyFallbackMaterial(renderers, result, "正常流程没有匹配到任何贴图");
        }

        FlushLogs(result, logToConsole);
        return result;
    }

    private static void ApplyFallbackMaterial(List<Renderer> renderers, AutoAssignResult result, string reason)
    {
        var fallback = AssetDatabase.LoadAssetAtPath<Material>(FallbackMaterialPath);
        if (fallback == null)
        {
            result.Logs.Add("默认 BakeMaterial 不存在，跳过回退赋材质: " + FallbackMaterialPath);
            return;
        }

        var assigned = 0;
        foreach (var renderer in renderers)
        {
            if (renderer == null)
            {
                continue;
            }

            var mesh = GetRendererMesh(renderer);
            var slotCount = mesh != null && mesh.subMeshCount > 0 ? mesh.subMeshCount : renderer.sharedMaterials.Length;
            if (slotCount <= 0)
            {
                slotCount = 1;
            }

            var slots = new Material[slotCount];
            for (var i = 0; i < slots.Length; i++)
            {
                slots[i] = fallback;
            }

            Undo.RecordObject(renderer, "Unity自动赋予材质贴图");
            AssignSharedMaterials(renderer, slots);
            assigned += slotCount;
        }

        result.ReusedMaterialCount++;
        result.AssignedSlotCount += assigned;
        result.Logs.Add(reason + "，已回退使用默认材质: " + FallbackMaterialPath + "，赋值槽位: " + assigned);
        AssetDatabase.SaveAssets();
    }

    private static void AssignSharedMaterials(Renderer renderer, Material[] slots)
    {
        if (renderer == null || slots == null)
        {
            return;
        }

        renderer.sharedMaterials = slots;
        PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
        EditorUtility.SetDirty(renderer);
        if (renderer.gameObject != null && renderer.gameObject.scene.IsValid())
        {
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(renderer.gameObject.scene);
        }
    }

    public static string NormalizeToAssetPath(string rawPath)
    {
        if (string.IsNullOrEmpty(rawPath))
        {
            return null;
        }

        var path = rawPath.Trim().Trim('"').Replace("\\", "/");
        if (path.StartsWith("Assets", System.StringComparison.OrdinalIgnoreCase))
        {
            return "Assets" + path.Substring("Assets".Length);
        }

        var assetsIndex = path.IndexOf("/Assets/", System.StringComparison.OrdinalIgnoreCase);
        if (assetsIndex >= 0)
        {
            return "Assets" + path.Substring(assetsIndex + "/Assets".Length);
        }

        var dataPath = Application.dataPath.Replace("\\", "/");
        if (path.StartsWith(dataPath, System.StringComparison.OrdinalIgnoreCase))
        {
            return "Assets" + path.Substring(dataPath.Length);
        }

        return null;
    }

    public static string GuessMatsFolderFromAssetPath(string assetPath)
    {
        if (string.IsNullOrEmpty(assetPath))
        {
            return null;
        }

        var dir = Path.GetDirectoryName(assetPath);
        while (!string.IsNullOrEmpty(dir) && dir.Replace("\\", "/").StartsWith("Assets"))
        {
            var mats = Path.Combine(dir, "Mats").Replace("\\", "/");
            if (AssetDatabase.IsValidFolder(mats))
            {
                return mats;
            }

            if (Path.GetFileName(dir) == "Models")
            {
                var parent = Path.GetDirectoryName(dir);
                if (!string.IsNullOrEmpty(parent))
                {
                    mats = Path.Combine(parent, "Mats").Replace("\\", "/");
                    if (AssetDatabase.IsValidFolder(mats))
                    {
                        return mats;
                    }
                }
            }

            dir = Path.GetDirectoryName(dir);
        }

        return null;
    }

    private static Material LoadOrCreateMaterial(string folder, string materialName, Shader shader, AutoAssignResult result)
    {
        var path = folder.TrimEnd('/') + "/" + materialName + ".mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material != null)
        {
            result.ReusedMaterialCount++;
            return material;
        }

        material = new Material(shader);
        material.name = materialName;
        AssetDatabase.CreateAsset(material, path);
        result.CreatedMaterialCount++;
        return material;
    }

    private static string ResolveTexsFolderFromMatsFolder(string matsFolder)
    {
        if (string.IsNullOrEmpty(matsFolder))
        {
            return null;
        }

        var normalized = matsFolder.Replace("\\", "/");
        var parent = Path.GetDirectoryName(normalized);
        if (!string.IsNullOrEmpty(parent))
        {
            var sibling = Path.Combine(parent, "Texs").Replace("\\", "/");
            if (AssetDatabase.IsValidFolder(sibling))
            {
                return sibling;
            }
        }

        var dir = normalized;
        while (!string.IsNullOrEmpty(dir) && dir.StartsWith("Assets"))
        {
            var texs = Path.Combine(dir, "Texs").Replace("\\", "/");
            if (AssetDatabase.IsValidFolder(texs))
            {
                return texs;
            }

            dir = Path.GetDirectoryName(dir);
        }

        return null;
    }

    private static Dictionary<string, Texture2D> BuildTextureLookup(string texFolder)
    {
        var lookup = new Dictionary<string, Texture2D>();
        if (string.IsNullOrEmpty(texFolder) || !AssetDatabase.IsValidFolder(texFolder))
        {
            return lookup;
        }

        var guids = AssetDatabase.FindAssets("t:Texture2D", new[] { texFolder });
        foreach (var guid in guids)
        {
            var path = AssetDatabase.GUIDToAssetPath(guid);
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (texture == null)
            {
                continue;
            }

            var key = NormalizeTextureKey(texture.name);
            if (!lookup.ContainsKey(key))
            {
                lookup.Add(key, texture);
            }
        }

        return lookup;
    }

    private static List<TextureCandidate> BuildTextureCandidates(string texFolder)
    {
        var candidates = new List<TextureCandidate>();
        if (string.IsNullOrEmpty(texFolder) || !AssetDatabase.IsValidFolder(texFolder))
        {
            return candidates;
        }

        var guids = AssetDatabase.FindAssets("t:Texture2D", new[] { texFolder });
        foreach (var guid in guids)
        {
            var path = AssetDatabase.GUIDToAssetPath(guid);
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (texture == null)
            {
                continue;
            }

            candidates.Add(new TextureCandidate
            {
                Texture = texture,
                NameKey = NormalizeTextureKey(texture.name),
                Tile = ExtractTileFromName(texture.name),
                KindlessNameKey = RemoveKnownTextureSuffix(NormalizeTextureKey(texture.name))
            });
        }

        return candidates;
    }

    private static int AssignTexturesToMaterial(Material material, Dictionary<string, Texture2D> textures, List<TextureCandidate> textureCandidates, string modelName, int uvTile, string sceneKey)
    {
        if (material == null)
        {
            return 0;
        }

        var assigned = 0;
        assigned += TryAssignTexture(material, textures, textureCandidates, "_BaseMap", GetTextureSearchKeys(material.name, TextureKind.Base), TextureKind.Base, modelName, uvTile, sceneKey);
        assigned += TryAssignTexture(material, textures, textureCandidates, "_MaskMap", GetTextureSearchKeys(material.name, TextureKind.Mask), TextureKind.Mask, modelName, uvTile, sceneKey);
        assigned += TryAssignTexture(material, textures, textureCandidates, "_BumpMap", GetTextureSearchKeys(material.name, TextureKind.Normal), TextureKind.Normal, modelName, uvTile, sceneKey);

        if (assigned > 0)
        {
            EditorUtility.SetDirty(material);
        }

        return assigned;
    }

    private static int TryAssignTexture(Material material, Dictionary<string, Texture2D> textures, List<TextureCandidate> textureCandidates, string propertyName, List<string> searchKeys, TextureKind kind, string modelName, int uvTile, string sceneKey)
    {
        if (!material.HasProperty(propertyName))
        {
            return 0;
        }

        if (textures != null)
        {
            foreach (var key in searchKeys)
            {
                Texture2D texture;
                if (textures.TryGetValue(key, out texture))
                {
                    SetMaterialTexture(material, propertyName, texture);
                    Debug.LogFormat("{0} 精确匹配: {1}.{2} -> {3}", LogPrefix, material.name, propertyName, texture.name);
                    return 1;
                }
            }
        }

        var fuzzy = FindFuzzyTexture(textureCandidates, kind, modelName, uvTile, sceneKey);
        if (fuzzy != null)
        {
            SetMaterialTexture(material, propertyName, fuzzy);
            Debug.LogFormat("{0} 模糊匹配: {1}.{2} -> {3}", LogPrefix, material.name, propertyName, fuzzy.name);
            return 1;
        }

        return 0;
    }

    private static void SetMaterialTexture(Material material, string propertyName, Texture2D texture)
    {
        material.SetTexture(propertyName, texture);
        if (propertyName == "_BumpMap")
        {
            material.EnableKeyword("_NORMALMAP");
        }
    }

    private static Texture2D FindFuzzyTexture(List<TextureCandidate> candidates, TextureKind kind, string modelName, int uvTile, string sceneKey)
    {
        if (candidates == null || candidates.Count == 0)
        {
            return null;
        }

        var requiredMaterialKey = GetMaterialKeyForMatching(modelName, sceneKey);
        if (string.IsNullOrEmpty(requiredMaterialKey))
        {
            requiredMaterialKey = RemoveKnownTextureSuffix(NormalizeTextureKey(modelName));
        }

        TextureCandidate best = null;
        var bestScore = -1;
        foreach (var candidate in candidates)
        {
            if (!TextureMatchesKind(candidate.NameKey, kind))
            {
                continue;
            }

            var score = GetTextureMatchScore(candidate, requiredMaterialKey, uvTile);
            if (score > bestScore)
            {
                best = candidate;
                bestScore = score;
            }
        }

        return bestScore > 0 && best != null ? best.Texture : null;
    }

    private static int GetTextureMatchScore(TextureCandidate candidate, string requiredMaterialKey, int uvTile)
    {
        var score = 0;
        if (!string.IsNullOrEmpty(requiredMaterialKey) && candidate.KindlessNameKey.Contains(requiredMaterialKey))
        {
            score += 10;
        }

        if (uvTile > 0 && candidate.Tile == uvTile)
        {
            score += 5;
        }

        if (uvTile <= 0 || candidate.Tile == 0)
        {
            score += 1;
        }

        return score;
    }

    private static List<string> GetTextureSearchKeys(string materialName, TextureKind kind)
    {
        var keys = new List<string>();
        var baseKey = NormalizeTextureKey(materialName);
        var kindless = RemoveKnownTextureSuffix(baseKey);
        AddTextureKey(keys, baseKey);
        AddTextureKey(keys, kindless);

        switch (kind)
        {
            case TextureKind.Base:
                AddTextureKey(keys, kindless + "_d");
                AddTextureKey(keys, kindless + "_base");
                AddTextureKey(keys, kindless + "_albedo");
                break;
            case TextureKind.Mask:
                AddTextureKey(keys, kindless + "_mask");
                break;
            case TextureKind.Normal:
                AddTextureKey(keys, kindless + "_n");
                AddTextureKey(keys, kindless + "_normal");
                break;
        }

        return keys;
    }

    private static void AddTextureKey(List<string> keys, string key)
    {
        if (!string.IsNullOrEmpty(key) && !keys.Contains(key))
        {
            keys.Add(key);
        }
    }

    private static bool TextureMatchesKind(string nameKey, TextureKind kind)
    {
        switch (kind)
        {
            case TextureKind.Base:
                return nameKey.EndsWith("_d") || nameKey.Contains("_base") || nameKey.Contains("_albedo") || nameKey.Contains("_color");
            case TextureKind.Mask:
                return nameKey.EndsWith("_mask");
            case TextureKind.Normal:
                return nameKey.EndsWith("_n") || nameKey.Contains("_normal");
            default:
                return false;
        }
    }

    private static string RemoveKnownTextureSuffix(string key)
    {
        if (string.IsNullOrEmpty(key))
        {
            return string.Empty;
        }

        var suffixes = new[] { "_basecolor", "_albedo", "_color", "_base", "_diffuse", "_mask", "_normal", "_d", "_n" };
        foreach (var suffix in suffixes)
        {
            if (key.EndsWith(suffix))
            {
                return key.Substring(0, key.Length - suffix.Length);
            }
        }

        return key;
    }

    private static string NormalizeTextureKey(string value)
    {
        return SanitizeAssetName(value).ToLowerInvariant();
    }

    private static int ExtractTileFromName(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return 0;
        }

        for (var i = 0; i <= value.Length - 4; i++)
        {
            int tile;
            if (int.TryParse(value.Substring(i, 4), out tile) && tile >= 1001 && tile <= 1999)
            {
                return tile;
            }
        }

        return 0;
    }

    private static string GetSceneKeyFromMatsFolder(string matsFolder)
    {
        if (string.IsNullOrEmpty(matsFolder))
        {
            return string.Empty;
        }

        var parent = Path.GetDirectoryName(matsFolder.Replace("\\", "/"));
        return string.IsNullOrEmpty(parent) ? string.Empty : NormalizeTextureKey(Path.GetFileName(parent));
    }

    private static string GetMaterialKeyForMatching(string modelName, string sceneKey)
    {
        var key = RemoveKnownTextureSuffix(NormalizeTextureKey(modelName));
        if (!string.IsNullOrEmpty(sceneKey) && key.StartsWith(sceneKey))
        {
            key = key.Substring(sceneKey.Length).TrimStart('_');
        }

        return key;
    }

    private static List<int> GetSubMeshUvTiles(Mesh mesh)
    {
        var result = new List<int>();
        var uvs = mesh.uv;
        if (uvs == null || uvs.Length == 0)
        {
            return result;
        }

        for (var subMeshIndex = 0; subMeshIndex < mesh.subMeshCount; subMeshIndex++)
        {
            var triangles = mesh.GetTriangles(subMeshIndex);
            result.Add(GetDominantUvTile(uvs, triangles));
        }

        return result;
    }

    private static int GetDominantUvTile(Vector2[] uvs, int[] triangles)
    {
        var tileCounts = new Dictionary<int, int>();
        for (var i = 0; i < triangles.Length; i++)
        {
            var vertexIndex = triangles[i];
            if (vertexIndex < 0 || vertexIndex >= uvs.Length)
            {
                continue;
            }

            var tile = GetUvTile(uvs[vertexIndex]);
            int count;
            tileCounts.TryGetValue(tile, out count);
            tileCounts[tile] = count + 1;
        }

        var bestTile = 1001;
        var bestCount = -1;
        foreach (var pair in tileCounts)
        {
            if (pair.Value > bestCount)
            {
                bestTile = pair.Key;
                bestCount = pair.Value;
            }
        }

        return bestTile;
    }

    private static int GetUvTile(Vector2 uv)
    {
        var u = Mathf.FloorToInt(uv.x);
        var v = Mathf.FloorToInt(uv.y);
        return 1001 + u + v * 10;
    }

    private static bool HasMultipleUvTiles(List<int> tiles)
    {
        if (tiles.Count <= 1)
        {
            return false;
        }

        var first = tiles[0];
        for (var i = 1; i < tiles.Count; i++)
        {
            if (tiles[i] != first)
            {
                return true;
            }
        }

        return false;
    }

    private static string BuildUvTileMaterialName(string meshName, int tile, bool useTileSuffix)
    {
        var baseName = SanitizeAssetName(meshName);
        return useTileSuffix ? baseName + "_" + tile : baseName;
    }

    private static string GetModelName(Renderer renderer, Mesh mesh)
    {
        if (renderer != null && renderer.gameObject != null && !string.IsNullOrEmpty(renderer.gameObject.name))
        {
            return renderer.gameObject.name;
        }

        return mesh != null ? mesh.name : "Material";
    }

    private static string SanitizeAssetName(string rawName)
    {
        if (string.IsNullOrEmpty(rawName))
        {
            return "Material";
        }

        var invalid = Path.GetInvalidFileNameChars();
        var result = rawName;
        for (var i = 0; i < invalid.Length; i++)
        {
            result = result.Replace(invalid[i], '_');
        }

        return result;
    }

    private static Mesh GetRendererMesh(Renderer renderer)
    {
        var meshFilter = renderer.GetComponent<MeshFilter>();
        if (meshFilter != null)
        {
            return meshFilter.sharedMesh;
        }

        var skinned = renderer as SkinnedMeshRenderer;
        return skinned != null ? skinned.sharedMesh : null;
    }

    private static string GetHierarchyPath(Transform transform)
    {
        if (transform == null)
        {
            return string.Empty;
        }

        var path = transform.name;
        while (transform.parent != null)
        {
            transform = transform.parent;
            path = transform.name + "/" + path;
        }

        return path;
    }

    private static void FlushLogs(AutoAssignResult result, bool logToConsole)
    {
        if (!logToConsole || result == null)
        {
            return;
        }

        for (var i = 0; i < result.Logs.Count; i++)
        {
            Debug.Log(LogPrefix + " " + result.Logs[i]);
        }
    }
}
