# Unity 到 3ds Max 桥接工具

2026-11-25 更新到 **1.2.3 r2**。现役及两处备用设置入口首次和再次打开通过。验证未启动自动导入。 [当日交接](<audit/历史版本/1.2.3_20261207/交接/docs/Unity → 3ds Max 的桥接工具_详细交接说明_20261125.md>)

<!-- DOC-NAV:BEGIN -->
文档治理维护：2026-12-07 · [当前详细交接](<docs/Unity → 3ds Max 的桥接工具_详细交接说明_20261207.md>)
<!-- DOC-NAV:END -->

本仓库用于交付 Unity 到 3ds Max 2022 的桥接工具：Unity 端一键导出 FBX，Max 端监听导入，并配套材质贴图映射与 Unity 覆盖导入保护逻辑。

## 主要入口

| 内容 | 路径 |
| --- | --- |
| 最新部署包 | `UnityToMaxBridge_最新部署包.zip` |
| Unity 部署资源 | `Unity部署/Assets/` |
| Max 拖拽安装脚本 | `DragToMax_Install_UnityToMax.ms` |
| Max 顶部栏图标 | `assets/unity_max.svg` |
| Max 紧急停止脚本 | `Stop_AutoImport_2022.ms` |
| 项目交接与更新日志 | `UnityToMaxBridge_项目交接与更新日志.md` |
| 历史资料与继续交接 | `资料汇总/` |

## 当前部署内容

- `UnityMaxBridgeExporter.cs`：Unity 端导出窗口和 FBX/manifest/materials.tsv 导出。
- `UnityMaxBridgeUnityImportPostprocessor.cs`：Unity 导入后处理，同路径覆盖导入时保留已有场景实例材质。
- `UnityAutoMaterialTextureUtility.cs` / `UnityAutoMaterialTextureWindow.cs`：自动材质贴图辅助工具。
- `DragToMax_Install_UnityToMax.ms`：Max 2022 拖拽安装脚本。
- `Stop_AutoImport_2022.ms`：Max 监听异常时的紧急停止脚本。

## Max 顶部工具栏

安装 `Max顶部工具栏图标工具` 后，再把本项目的 `DragToMax_Install_UnityToMax.ms` 拖入 3ds Max。安装器会自动注册 `Unity 到 Max` 宏和 `unity_max.svg` 图标，顶部的 `XxTools 插件图标` 工具栏会出现 Unity 到 Max 按钮。

如果顶部图标底座尚未安装，可先安装 `G:\Wrok\提效工具目录\小风工具箱\Max\Max顶部工具栏图标工具\拖入Max安装_顶部工具栏图标工具.ms`，再重新运行本项目安装脚本。按钮调用的是现有 UnityToMax 设置入口，不改变导出和 Max 后台监听逻辑。

## 维护注意

- 覆盖导入 FBX 时不要自动创建、重绑或刷新已有场景实例材质。
- 不要删除 Unity 项目里的实际部署源文件；本仓库是整理后的交付目录。
- 重新打包时以本目录当前文件为准，确保 zip 内不包含旧版重复脚本。
- 中文 Markdown、HTML 和路径检查统一使用 UTF-8。


<!-- MAX-DIRECTORY-20261009 -->
2026-10-09 目录整理：当前正式位置为 `G:\Wrok\提效工具目录\小风工具箱\Max\Unity → 3ds Max 的桥接工具`。最新记录见 [项目交接说明](项目交接说明.md)。

<!-- MAX-LATEST-DELIVERY-20261009 -->
## 当前正式交付

版本：**1.2.3**。整理日期：2026-10-09。

唯一推荐入口：[UnityToMaxBridge_最新部署包.zip](UnityToMaxBridge_最新部署包.zip)。

当前交接：[项目交接说明](项目交接说明.md)。旧版本与被替换文件保存在本项目 `audit/历史版本/`，不参与安装。
