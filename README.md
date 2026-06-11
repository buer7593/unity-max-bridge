# Unity 到 3ds Max 桥接工具

本仓库用于交付 Unity 到 3ds Max 2022 的桥接工具：Unity 端一键导出 FBX，Max 端监听导入，并配套材质贴图映射与 Unity 覆盖导入保护逻辑。

## 主要入口

| 内容 | 路径 |
| --- | --- |
| 最新部署包 | `UnityToMaxBridge_最新部署包.zip` |
| Unity 部署资源 | `Unity部署/Assets/` |
| Max 拖拽安装脚本 | `DragToMax_Install_UnityToMax.ms` |
| Max 紧急停止脚本 | `Stop_AutoImport_2022.ms` |
| 项目交接与更新日志 | `UnityToMaxBridge_项目交接与更新日志.md` |
| 历史资料与继续交接 | `资料汇总/` |

## 当前部署内容

- `UnityMaxBridgeExporter.cs`：Unity 端导出窗口和 FBX/manifest/materials.tsv 导出。
- `UnityMaxBridgeUnityImportPostprocessor.cs`：Unity 导入后处理，同路径覆盖导入时保留已有场景实例材质。
- `UnityAutoMaterialTextureUtility.cs` / `UnityAutoMaterialTextureWindow.cs`：自动材质贴图辅助工具。
- `DragToMax_Install_UnityToMax.ms`：Max 2022 拖拽安装脚本。
- `Stop_AutoImport_2022.ms`：Max 监听异常时的紧急停止脚本。

## 维护注意

- 覆盖导入 FBX 时不要自动创建、重绑或刷新已有场景实例材质。
- 不要删除 Unity 项目里的实际部署源文件；本仓库是整理后的交付目录。
- 重新打包时以本目录当前文件为准，确保 zip 内不包含旧版重复脚本。
- 中文 Markdown、HTML 和路径检查统一使用 UTF-8。
