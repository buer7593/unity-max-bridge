# Unity 到 3ds Max 桥接工具交接说明

更新时间：2026-06-10 16:34  
当前阶段：Unity 侧自动导入、自动创建场景物体、自动赋材质逻辑已实现并做过脚本校验。下一轮对话建议优先做 Unity 编辑器内实测。

---

## 1. 项目目标

实现 Unity 与 3ds Max 2022 之间的半自动桥接流程：

- Unity 端一键导出选中模型 FBX。
- 3ds Max 2022 后台监听 Unity 导出目录，检测到新 FBX 后自动导入。
- Unity 端也支持监听指定 `Assets` 目录下新导入的 FBX。
- Max 导回 Unity 的 FBX 导入后，Unity 自动在当前场景根节点创建实例，并自动赋予材质贴图。
- 如果是同一路径 FBX 覆盖/替换，则不重复创建场景物体，只刷新已有实例材质。

核心目标是减少手动导出、手动导入、手动创建场景实例、手动挂材质贴图的重复操作。

---

## 2. 关键项目路径

### Unity 工程

```text
D:\项目文件夹\Disney\Client
```

### Unity 桥接导出工具

```text
D:\项目文件夹\Disney\Client\Assets\UnityMaxBridge\Editor\UnityMaxBridgeExporter.cs
```

### Unity FBX 导入后处理器

```text
D:\项目文件夹\Disney\Client\Assets\UnityMaxBridge\Editor\UnityMaxBridgeUnityImportPostprocessor.cs
```

### Unity 自动材质贴图工具

```text
D:\项目文件夹\Disney\Client\Assets\Editor\AssetTools\UnityAutoMaterialTextureUtility.cs
D:\项目文件夹\Disney\Client\Assets\Editor\AssetTools\UnityAutoMaterialTextureWindow.cs
```

### 默认兜底材质

```text
Assets/Res/Art/Maps/BattleMap/BakeMaterial/BakeMaterial_White.mat
```

该材质下已有：

- `Color_D`
- `Color_Mask`
- `Color_N`

### 3ds Max 脚本安装路径

```text
C:\Users\Administrator\AppData\Local\Autodesk\3dsMax\2022 - 64bit\CHS\scripts\UnityMaxBridge
```

### 桥接部署包

```text
G:\Wrok\Unity → 3ds Max 的桥接工具\UnityToMaxBridge_最新部署包.zip
```

---

## 3. 当前 Unity 菜单入口

### Unity 到 Max 导出

```text
Tools / Xx工具箱 / Unity到Max桥接 / 导出选中模型到Max 2022
```

窗口里包含：

- 导出目录
- 是否通知 Max 后台自动导入服务
- 是否导出时复制材质贴图
- 是否启用 Unity 导入后自动创建场景物体
- Unity FBX 导入监听目录
- 清空 Unity 自动导入创建记录

### 手动自动赋材质工具

```text
Tools / Xx工具箱 / Unity自动赋予材质贴图
```

该手动工具现在和自动导入流程共用 `UnityAutoMaterialTextureUtility`。

---

## 4. Unity 到 Max 原有流程

Unity 端导出时生成：

```text
xxx.fbx
xxx.unitymax.json
xxx.unitymax.materials.tsv
unitymax_latest.txt
textures/
```

Max 端每 1 秒读取：

```text
unitymax_latest.txt
```

该文件只保存一行：最新 `.unitymax.json` 的完整路径。

Max 端用 latest 指向的 manifest 路径和内部 `lastManifest` 对比：

- 路径没变：不导入。
- 路径变化：自动导入新模型。
- 点击“立即导入最新 FBX”：强制导入当前 latest 指向的模型。

---

## 5. Unity 侧新增自动导入逻辑

新增文件：

```text
Assets/UnityMaxBridge/Editor/UnityMaxBridgeUnityImportPostprocessor.cs
```

核心逻辑：

- 使用 `AssetPostprocessor.OnPostprocessAllAssets` 监听 Unity 导入资源。
- 只处理配置的监听目录下的 `.fbx/.FBX`。
- 监听目录必须是 `Assets` 下的有效目录。
- 第一次导入某个 FBX asset path：
  - `AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath)`
  - `PrefabUtility.InstantiatePrefab`
  - 创建到当前场景根节点。
  - 命名为 FBX 文件名。
  - 自动选中。
  - 自动赋材质贴图。
- 同一路径 FBX 重导入：
  - 如果当前场景中已经有该 FBX 对应实例，只刷新材质，不创建第二个物体。
  - 如果缓存中有旧记录，但当前场景实例已被删除，则自动清理过期记录，并重新创建场景实例。

---

## 6. 最新修复：新导入 FBX 不自动创建

用户反馈：

```text
现在新导入的fbx不会被监听了，没有自动创建
```

排查结果：

Unity Console 中能看到类似日志：

```text
[Unity到Max桥接][Unity导入] 同路径重导入，未找到场景同名实例，不创建新物体: xxx.fbx
```

说明监听其实已经触发，但旧逻辑只要 `CreatedAssetPaths` 里存在该 FBX 路径，就直接视为“同路径重导入”，然后只尝试按名字刷新已有场景实例。  
如果场景物体已经被删除，工具找不到实例，又不创建新物体，就表现成“没有监听 / 没有自动创建”。

已修复：

- 新逻辑不再只依赖 `CreatedAssetPaths`。
- 每次导入 FBX 时，先检查当前场景里是否真的存在对应实例。
- 优先用 Prefab 源路径匹配：

```csharp
PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(instance)
```

- 兜底用 GameObject 名称匹配 FBX 文件名。
- 如果场景实例存在：只刷新材质。
- 如果场景实例不存在：即使缓存里有旧记录，也会清理旧记录并重新创建场景实例。

新增手动恢复按钮：

```text
清空 Unity 自动导入创建记录
```

作用：

```text
EditorPrefs.DeleteKey("UnityMaxBridge.UnityImport.CreatedAssetPaths")
```

---

## 7. 自动创建物体的位置逻辑

创建实例后先设置根节点 Transform：

```text
position = Vector3.zero
rotation = Quaternion.identity
scale = Vector3.one
parent = null
```

然后额外计算所有 Renderer 的世界包围盒中心，将模型可见几何中心对齐到世界原点：

```text
root.transform.position -= bounds.center
```

这样可以处理 FBX 内部 mesh 或子节点自带 localPosition 导致视觉上不在原点的问题。

注意：

- Inspector 上根节点 Position 可能不是完全 `0,0,0`。
- 当前定义的“在原点”是模型可见几何中心对齐世界原点。

---

## 8. 自动材质贴图逻辑

公共工具：

```text
Assets/Editor/AssetTools/UnityAutoMaterialTextureUtility.cs
```

自动流程：

1. 从 FBX / Mesh 路径推导 `Mats` 目录。
2. 从 `Mats` 目录推导同级或上级 `Texs` 目录。
3. 查找 Shader：

```text
Disney/Env_Lit
```

4. 按 SubMesh UV 象限创建或复用材质。
5. 匹配贴图：

```text
_D     -> _BaseMap
_Mask  -> _MaskMap
_N     -> _BumpMap
```

6. 赋回 Renderer 的 sharedMaterials。

---

## 9. 默认材质回退逻辑

当自动流程无法拿到有效场景材质或贴图时，回退使用：

```text
Assets/Res/Art/Maps/BattleMap/BakeMaterial/BakeMaterial_White.mat
```

触发条件：

- 找不到有效 `Mats` 目录。
- 找不到有效 `Texs` 目录。
- 正常流程执行后 `TextureAssignedCount == 0`，也就是没有成功匹配任何贴图。

回退行为：

- 不复制材质。
- 不新建 `Lit` 材质。
- 直接将 `BakeMaterial_White.mat` 作为 shared material 赋给所有 Renderer 材质槽。
- 材质槽数量按 Mesh `subMeshCount` 对齐。

---

## 10. 当前已完成内容

- Unity 一键导出 FBX。
- Max 2022 后台监听自动导入。
- Max 端拖拽安装脚本。
- Max 端工具栏按钮打开设置窗口。
- Unity 插件中文界面。
- Max 端设置窗口中文界面。
- 自动生成 latest 指针文件。
- 自动读取最新导出文件。
- 自动复制材质贴图。
- 自动生成材质映射表。
- Max 导入后自动绑定颜色贴图。
- 无贴图模型自动赋默认材质球。
- 修复重复导入导致 Max 卡死。
- 修复 Max 重启后自动导入旧模型。
- 修复 FBX 导入改变 Max 环境光/背景色。
- 新增紧急停止脚本 `Stop_AutoImport_2022.ms`。
- Unity 菜单已移动到 `Tools/Xx工具箱`。
- Unity 端新增 FBX 导入后自动创建场景物体。
- Unity 端新增自动赋材质贴图服务。
- Unity 端新增 `BakeMaterial_White` 默认材质回退。
- Unity 端新增按可见包围盒中心对齐世界原点。
- 修复旧缓存导致“新导入 FBX 不自动创建”的问题。
- 新增“清空 Unity 自动导入创建记录”按钮。

---

## 11. 最近验证结果

已通过 Unity MCP 脚本校验：

```text
Assets/UnityMaxBridge/Editor/UnityMaxBridgeUnityImportPostprocessor.cs
errors: 0
warnings: 0

Assets/UnityMaxBridge/Editor/UnityMaxBridgeExporter.cs
errors: 0
warnings: 0
```

Unity refresh scripts：

```text
success: true
editor is ready
```

Unity Console 当前仍有项目原本已有错误：

```text
Assembly 'Assets/Plugins/Roslyn/Microsoft.CodeAnalysis.dll' will not be loaded due to errors:
```

该错误是项目既有 Roslyn 插件问题，不是本次桥接脚本新增问题。

Unity Console 也有项目既有 warning，例如：

```text
ExportSimulationData.cs using System.IO repeated
EditorWindowEx.Show hides inherited member
BattleTestEditor nullable annotation warning
```

这些也不是本次改动引入。

---

## 12. 下一轮对话建议优先测试

### 测试 1：旧缓存但场景物体已删除

步骤：

1. 在 Unity 场景里删除之前自动创建的 qizi2 或其他 FBX 实例。
2. 保持 Unity 导入监听目录启用。
3. 重新导入同路径 FBX。

预期：

- Console 输出清理过期记录相关日志。
- 场景根节点重新出现同名实例。
- 不再出现“未找到场景同名实例，不创建新物体”的旧行为。

### 测试 2：同路径替换

步骤：

1. 场景里保留该 FBX 实例。
2. 覆盖导入同一路径 FBX。

预期：

- 不创建第二个场景物体。
- 只刷新已有实例材质。

### 测试 3：材质回退

步骤：

1. 导入一个没有有效 `Mats/Texs` 或贴图匹配失败的 FBX。

预期：

- 自动创建场景实例。
- 材质槽显示 `BakeMaterial_White`。
- 不应该显示默认 `Lit` 材质。

### 测试 4：监听目录隔离

步骤：

1. 导入监听目录外的 FBX。

预期：

- 不自动创建场景物体。
- 不自动改材质。

---

## 13. 注意事项

- Max 更新脚本后必须重启 Max，因为后台监听脚本已经在 Max 内存中运行，只改磁盘文件不会立即生效。
- 如果 Max 出现重复导入或卡死前兆，先运行：

```text
Stop_AutoImport_2022.ms
```

- Unity 的导出目录和 Max 的监听目录必须一致。
- Unity 的导入监听目录必须是 `Assets` 下的有效目录。
- `CreatedAssetPaths` 是本机 EditorPrefs，不是团队共享资产。
- 如果出现自动创建异常，优先点 Unity 桥接窗口里的：

```text
清空 Unity 自动导入创建记录
```

---

## 14. 新对话继续时可以直接说

```text
继续 Unity 到 Max 桥接工具。请先读取：
C:\Users\Administrator\Documents\Unity提效工具\UnityToMaxBridge_新对话继续交接说明_2026-06-10.md

当前重点是验证 Unity 端 FBX 导入后自动创建场景物体、同路径替换不重复创建、BakeMaterial_White 材质回退是否都正常。
```

