macroScript UnityMaxBridgeSettings2022
category:"Unity到Max桥接"
toolTip:"打开 Unity 到 Max 桥接设置"
buttonText:"Unity 到 Max"
(
    on execute do
    (
        if ::UMB_ShowSettings == undefined do
        (
            local runtime = (getDir #userScripts) + "\\UnityMaxBridge\\UnityToMaxRuntime_2022.ms"
            if not doesFileExist runtime do throw "找不到 Unity 到 Max 桥接运行脚本，请重新安装。"
            local previousMode = ::UMB_SettingsOnly2022
            ::UMB_SettingsOnly2022 = true
            try (fileIn runtime quiet:true) catch
            (
                ::UMB_SettingsOnly2022 = previousMode
                throw()
            )
            ::UMB_SettingsOnly2022 = previousMode
            if ::UMB_ShowSettings == undefined do throw "Unity 到 Max 设置核心加载失败。"
        )
        ::UMB_ShowSettings()
    )
)
