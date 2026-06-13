# Unity 到 3ds Max 桥接工具协作指南

## 仓库定位

本仓库根目录固定为：

```text
G:\Wrok\提效工具目录\Unity → 3ds Max 的桥接工具
```

这里保存 Unity 到 3ds Max 桥接工具的交付包、Unity 部署资源、Max 脚本、交接文档和资料汇总。不要把本工具的新资料写回 `C:\Users\Administrator\Documents\Unity提效工具`。

## 目录规则

- `Unity部署\Assets\` 保存可合并到 Unity 项目的脚本和 `.meta` 文件。
- `资料汇总\` 保存历史更新日志、继续交接说明、截图和展示页。
- 根目录只放当前交付必需入口：部署包、Max 脚本、README、AGENTS、项目交接日志。
- 不要重建额外归档目录或独立备份目录。

## 行为规则

- 同路径覆盖导入 FBX 时必须保留已有场景实例材质，不自动创建、不重绑、不刷新材质。
- 首次导入或场景实例不存在时，仍可按原流程创建实例并自动赋材质。
- 清理重复文件前先比较 SHA-256 或确认目标目录已有更新版本。
- 更新部署脚本后同步更新 `UnityToMaxBridge_项目交接与更新日志.md` 和 `UnityToMaxBridge_最新部署包.zip`。
- 本仓库只做本地提交；确认正确 Git remote 后再 push。
