# Unity 到 3ds Max 桥接工具项目交接与更新日志

## 项目目标

实现 Unity 一键导出模型，3ds Max 2022 自动监听并导入 FBX，减少手动导出、手动打开脚本、手动导入模型的重复操作。

美术或技术美术只需要在 Unity 中选择模型并点击导出，Max 端保持后台监听。检测到新导出后，Max 自动导入模型，并尽量还原材质、贴图和基础显示效果。

## 项目路径

```text
G:\Wrok\提效工具目录\Unity → 3ds Max 的桥接工具
```

## Unity 工程部署路径

```text
G:\Wrok\提效工具目录\Unity → 3ds Max 的桥接工具\Unity部署\Assets
```

## Max 脚本安装路径

```text
C:\Users\Administrator\AppData\Local\Autodesk\3dsMax\2022 - 64bit\CHS\scripts\UnityMaxBridge
```

## Unity 菜单入口

最新入口已归入 `Xx工具箱`：

```text
Tools/Xx工具箱/Unity到Max桥接/导出选中模型到Max 2022
```

旧入口已不再使用：

```text
Tools/Unity到Max桥接/导出选中模型到Max 2022
```

## 当前保留文件

```text
DragToMax_Install_UnityToMax.ms
Stop_AutoImport_2022.ms
UnityToMaxBridge_最新部署包.zip
```

## 整体流程

1. Unity 中通过菜单 `Tools/Xx工具箱/Unity到Max桥接/导出选中模型到Max 2022` 打开工具。
2. 选择导出目录。
3. Unity 导出时生成 FBX、manifest、材质映射表、latest 指针文件和贴图目录。
4. Unity 同时写入全局 latest 指针，Max 后台会自动跟随 Unity 当前导出目录。
5. Max 后台每 1 秒优先读取全局 latest 指针；全局指针不存在时回退到手动监听目录。
6. 如果 latest 指向新的 manifest，Max 自动导入对应 FBX。

Unity 导出文件：

```text
xxx.fbx
xxx.unitymax.json
xxx.unitymax.materials.tsv
unitymax_latest.txt
textures/
```

Unity 额外写入全局 latest 指针：

```text
%LOCALAPPDATA%\UnityMaxBridge\unitymax_latest_global.txt
```

## 自动导入判断逻辑

自动导入最新文件时，Max 不扫描文件夹里最新的 FBX，而是优先读取全局指针：

```text
%LOCALAPPDATA%\UnityMaxBridge\unitymax_latest_global.txt
```

全局指针不存在时，Max 才回退读取手动监听目录下的旧指针：

```text
unitymax_latest.txt
```

这两个文件都只保存一行：最新 `.unitymax.json` 的完整路径。

Max 会用这个路径和内部记录的 `lastManifest` 对比：

- 路径没变：不导入。
- 路径变了：自动把当前监听目录切到 manifest 所在目录，并导入新模型。
- 点击“立即导入最新 FBX”：强制导入当前 latest 指向的模型。

## 当前已完成

- Unity 一键导出 FBX。
- Max 2022 后台监听自动导入。
- 支持拖拽安装 Max 脚本。
- 支持工具栏按钮打开设置窗口。
- Unity 插件中文界面。
- Max 端设置窗口中文界面。
- 自动生成 latest 指针文件。
- 自动生成全局 latest 指针，Max 可跟随 Unity 当前导出目录自动切换监听目录。
- 自动读取最新导出文件。
- 自动复制材质贴图。
- 自动生成材质映射表。
- Max 导入后自动绑定颜色贴图。
- 无贴图模型自动赋予默认材质球。
- 修复重复导入导致 Max 卡死。
- 修复 Max 重启后自动导入旧模型。
- 修复 FBX 导入改变 Max 环境光和背景色。
- 新增紧急停止脚本 `Stop_AutoImport_2022.ms`。
- 最新部署包已整理归档。
- Unity 菜单入口已迁移到 `Tools/Xx工具箱` 下。
- 覆盖导入同路径 FBX 时保留已有场景实例材质，不再自动创建或重绑材质。
- Unity 导出到 Max 时默认优先转发原始 FBX，尽量保留源模型四边面和原始拓扑。
- 不能安全追溯原始 FBX 时回退到 Unity Mesh 导出，并在日志中提示该路径可能会三角化。
- 原始 FBX 转发模式下，Unity 额外在材质映射表记录 Renderer/Root 别名；Max 材质名匹配失败且对象无贴图时，会按对象名或单对象根名窄范围兜底绑定颜色贴图。
- 原始 FBX 转发模式下，材质映射表继续记录源 FBX 文件名别名；Max 导入对象被命名为源节点名或自动追加数字后缀时，也能按源 FBX 别名绑定贴图。
- Max 后台监听目录现在优先跟随 Unity 全局 latest 指针；手动监听目录只作为旧流程兜底。

## 已修复的重要问题

### 重复导入导致 Max 卡死

原因：导入大 FBX 时，定时器又触发下一次导入。

解决：增加 `isImporting` 锁，导入期间暂停 timer，并提前记录 `lastManifest`。

### Max 重启后自动导入旧模型

原因：启动监听时立即消费当前 latest。

解决：启动时只把当前 latest 标记为已见过，不导入。只有 Unity 重新导出新文件才自动导入。

### FBX 导入改变 Max 环境光和背景色

解决：导入前保存 `ambientColor`、`backgroundColor`、`environmentMap`、`useEnvironmentMap`，导入后恢复。

### 材质白色

原因：FBX 本身不能稳定保留 Unity 自定义 Shader 的贴图关系。

解决：Unity 额外导出 `.unitymax.materials.tsv`，Max 按材质名重新绑定贴图。

### 覆盖导入 FBX 后自动创建新材质

原因：Unity 覆盖导入同路径 FBX 时，场景里已经存在对应实例，但导入后处理仍调用自动赋材质流程，导致按 FBX 或 Renderer 名称创建新的 `.mat`。

解决：同路径重导入只刷新 FBX/场景实例引用，保留已有 Renderer 材质槽，不自动创建、不重绑、不刷新材质。首次导入或场景实例不存在时仍按原流程创建实例并自动赋材质。

### Unity 导出到 Max 后模型被三角化

原因：Unity FBX Exporter 从 `MeshFilter.sharedMesh` 或 `SkinnedMeshRenderer` 读取 Unity Mesh 数据重新导出。Unity Mesh 通常已经只保留三角索引，原始四边面或多边形拓扑无法从 Unity Mesh 中稳定还原。

解决：导出窗口新增默认开启的“优先使用原始 FBX（保留原始拓扑）”。当选中对象是单个 FBX 实例根节点，并且能追溯到原始 `.fbx` 资产时，工具直接复制并转发源 FBX 到 Max 监听目录；如果选择多个根对象、选择的是子对象、对象不是 FBX 实例或源文件不存在，则回退到 Unity FBX Exporter，并在日志中说明可能三角化。

### Unity FBX 导入监听目录需要手动切换

原因：旧版窗口保留“选择”和“使用当前场景资源目录”按钮，且旧的 `EditorPrefs` 手动覆盖路径会优先于当前场景自动目录，容易导致新场景仍监听旧场景目录。

解决：监听目录现在始终由当前 active scene 自动推导，窗口只读显示当前生效目录，不再提供手动覆盖入口。旧手动覆盖开关会被写回 `false`，Postprocessor 读取的 `UnityImportWatchFolder` 永远跟随当前场景资源目录。

### 原始 FBX 转发后 Max 没有材质贴图

原因：Unity 已经复制贴图并写出 `.unitymax.materials.tsv`，但原始 FBX 在 Max 中导入后的材质名可能是 `07 - Default`、`lambert1` 等源文件材质名，和 Unity 场景材质名不一致。旧版 Max 脚本只按材质名完全匹配，导致贴图文件存在但没有绑定到导入对象。

解决：Unity 材质映射表扩展为 `materialName/color/colorTexturePath/rendererName/rootName`，并记录 Unity 原名和去掉 ` (1)` 这类重复后缀的别名。Max 端保持材质名优先匹配；当对象当前仍没有 Bitmaptexture 时，再按导入对象名匹配 `rendererName`，单对象导入时按 `rootName` 兜底绑定。

### Max 端仍加载旧桥接脚本导致贴图不生效

原因：工具仓库和部署包已经更新，但 Max 本机用户脚本目录仍由旧 `UnityMaxBridgeStartup_2022.ms` 加载 2026-06-01 的 `UnityMaxBridgeBackground_2022.ms`。旧后台没有 `rendererName/rootName` 兜底逻辑，因此即使 Unity 导出的 TSV 已包含贴图路径，Max 仍不会绑定贴图。

解决：安装脚本版本提升到 `1.2.1`，安装时同时写入新 `UnityToMaxRuntime_2022.ms`，并覆盖旧兼容入口 `UnityMaxBridgeBackground_2022.ms`。后续安装只保留新版启动入口 `UnityToMaxStartup_2022.ms`；旧启动入口 `UnityMaxBridgeStartup_2022.ms` 会被改名为 `.disabled` 备份，避免 Max 启动时重复加载同一个 runtime。

### 原始 FBX 导入对象名与 Unity 材质别名不一致

原因：保留拓扑时桥接器转发原始 FBX，Max 导入后的对象名可能来自源 FBX 内部节点或源文件名，并可能自动追加数字后缀，例如 `BXQY1cbn_pillar03a0`、`Scene_ZD_BXQY1_cbn2_zhuzi01`。Unity 侧上一版 TSV 只记录材质名、Renderer 名和 Root 名，遇到这种源节点命名时仍可能匹配不到。

解决：Unity TSV 扩展为 8 列，新增 `sourceFbxName`，记录源 FBX 文件名、无扩展名以及桥接复制后的 FBX 文件名别名。Max runtime 提升到 `1.2.2`，保持材质名优先匹配；失败后依次尝试 `rendererName`、`rootName`、`sourceFbxName`。源 FBX 别名匹配允许剥离 Max 自动追加的尾部数字，但只作用于本次导入对象，不再扫描全场历史残留对象，避免误贴材质。

### Max 监听目录不能跟随 Unity 导出目录

原因：旧版 Max 后台只读取本机 `UnityMaxBridge.config` 中保存的固定 `watchFolder`，Unity 改导出目录后只会在新目录写 `unitymax_latest.txt`，Max 端不知道新目录，必须手动改 Max 监听目录。

解决：Unity 导出时继续写当前导出目录内的 `unitymax_latest.txt`，同时写入 `%LOCALAPPDATA%\UnityMaxBridge\unitymax_latest_global.txt`。Max runtime 提升到 `1.2.3`，timer 每秒优先读取全局指针；当全局 manifest 路径变化时，自动把当前监听目录切到 manifest 所在目录并导入。全局指针不存在时仍兼容旧手动目录。

## 使用注意事项

- Max 更新脚本后需要重新运行安装脚本或重启 Max；只改磁盘文件不会刷新内存中已经运行的监听服务。
- 如果 Max 出现重复导入或卡死前兆，先运行 `Stop_AutoImport_2022.ms`。
- Max 日常会优先跟随 Unity 写入的全局 latest 指针；Max 手动监听目录只作为全局指针不存在时的兜底。
- Max startup 目录只保留 `UnityToMaxStartup_2022.ms` 作为启动入口；如果存在 `UnityMaxBridgeStartup_2022.ms.disabled`，它只是旧入口备份，不会被 Max 启动加载。
- 如果更新部署包，不要删除 Unity 工程里的实际部署文件。只删除旧版本包，保留最新包和当前 Unity 插件。

## 最新部署包

```text
G:\Wrok\提效工具目录\Unity → 3ds Max 的桥接工具\UnityToMaxBridge_最新部署包.zip
```

## 更新日志

### 2026-07-09

- 修复 Max startup 目录存在两个启动入口导致可能重复加载同一个 bridge runtime 的问题。
- 安装脚本现在只生成 `UnityToMaxStartup_2022.ms`，并将旧兼容启动入口 `UnityMaxBridgeStartup_2022.ms` 改名为 `.disabled` 备份。
- 已在本机 Max startup 目录验证：`UnityToMaxStartup_2022.ms` 存在，`UnityMaxBridgeStartup_2022.ms` 不再存在，`UnityMaxBridgeStartup_2022.ms.disabled` 作为备份保留。

### 2026-07-07

- Max runtime 升级到 `1.2.3`，后台监听优先读取 `%LOCALAPPDATA%\UnityMaxBridge\unitymax_latest_global.txt`，Unity 更改导出目录后 Max 会自动跟随。
- Unity 导出时会同时写入目录内 `unitymax_latest.txt` 和全局 `unitymax_latest_global.txt`；旧手动监听目录仍作为兜底兼容。
- Max 设置窗口改为显示 fallback 监听目录，并提示“自动跟随 Unity 全局 latest 指针”；已热加载本机 Max runtime 并验证自动切换目录函数。
- 已同步 `UnityMaxBridgeExporter.cs` 到 Disney 工程，SHA 与工具仓库一致；Unity MCP 校验结果为 0 errors / 0 warnings。

### 2026-07-03

- 修复原始 FBX 导入后对象名来自源 FBX 节点导致贴图仍未绑定的问题：Unity TSV 新增 `sourceFbxName`，Max runtime 升级到 `1.2.2`，支持源 FBX 别名和尾部数字剥离匹配。
- Max 材质兜底绑定现在只作用于本次导入对象，不再扫描全场历史对象；日志会输出本次导入对象数量、材质绑定数量和命中原因。
- 修复原始 FBX 转发模式下 Max 端贴图未绑定的问题：Unity 材质表新增 Renderer/Root 别名，Max 端在材质名不匹配且对象无贴图时按对象名窄范围兜底绑定。
- 修复 Max 本机仍加载旧后台脚本的问题：`UnityToMaxRuntime_2022.ms` 与旧 `UnityMaxBridgeBackground_2022.ms` 现在都会被安装脚本覆盖为同一份 `1.2.2` runtime，旧 startup 也会改为加载新 runtime。
- 修复 Max 导入复用已有节点或改写对象名时材质兜底失效的问题：上一版已用 `墙壁花纹_blender_decimated 1` 验证 Bitmaptexture 成功绑定到 `DefaultMaterial_D.png`。
- 已同步 `UnityMaxBridgeExporter.cs` 到 Disney 工程，SHA 与工具仓库一致；Disney 工程未提交资产改动。
- Unity MCP 刷新后未发现桥接器脚本编译错误；当前唯一 error 为 Disney 既有资源索引同名文件 `en_czfh_1`，非本次脚本引入。

### 2026-06-11

- 工具目录统一到 `G:\Wrok\提效工具目录\Unity → 3ds Max 的桥接工具`。
- Unity 部署资源补齐 `UnityMaxBridgeUnityImportPostprocessor.cs` 和自动材质工具脚本。
- 修复同路径覆盖导入 FBX 时自动创建新材质的问题，覆盖导入现在保留已有场景实例材质。
- 导入后处理新增临时跳过列表，可在当前 Unity 会话中让指定 FBX 导入后不自动创建场景实例。
- 自动材质窗口的预览、手动赋材质和恢复材质流程统一记录 Prefab override，并标记场景 dirty，避免场景实例材质槽改动丢失。
- Unity FBX 导入监听目录始终自动获取当前 BattleMap 场景资源根目录，不再提供手动覆盖和手动切换按钮。
- Unity 导出新增原始 FBX 优先转发混合模式；manifest 增加 `geometrySource` 和 `sourceAssetPath` 兼容字段，Max 旧脚本仍读取 `fbxPath`。
- 清理重复 Max 安装脚本，仅保留 `DragToMax_Install_UnityToMax.ms`。

### 2026-06-09

- Unity 菜单入口迁移到 `Tools/Xx工具箱/Unity到Max桥接/导出选中模型到Max 2022`。
- 保留原导出窗口、FBX 导出、latest 指针、Max 自动监听和材质贴图绑定逻辑。
- 使用 Unity MCP 校验 `UnityMaxBridgeExporter.cs`，结果为 0 errors / 0 warnings。

## 后续建议

- 增加版本号显示，方便确认 Unity 和 Max 当前使用的是不是最新版本。
- 增加导入日志文件，方便排查 Max 自动导入失败原因。
- 增加“只导入一次 / 持续监听”模式切换。
- 后续如果要支持更多材质类型，可以继续扩展 `.unitymax.materials.tsv` 字段。
