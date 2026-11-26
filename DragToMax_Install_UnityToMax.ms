/*
UnityToMax Bridge - 3ds Max 2022 all-in-one installer/runtime.

Usage:
1. In 3ds Max: Scripting > Run Script... > choose this file.
2. Or drag DragToMax_Install_UnityToMax.ms into 3ds Max.
3. Add toolbar button from category: UnityToMaxBridge, command: UnityToMax.
*/

global UMB_Service2022
global UMB_Tick2022
global UMB_RuntimePath2022
global UMB_ConfigPath2022
global UMB_SilentInstall2022
global UMB_CurrentSource2022
global UMB_GlobalLatestPointer2022
global UMB_SettingsOnly2022
global UMB_ShowSettings
global UMB_SettingsRollout

fn UMB_Log msg =
(
    format "[UnityToMax] %\n" msg
)

fn UMB_InstallDir =
(
    getDir #userScripts + "\\UnityMaxBridge"
)

fn UMB_StartupDir =
(
    local dir = undefined
    try(dir = getDir #userStartupScripts)catch()
    if dir == undefined do
    (
        try(dir = getDir #startupScripts)catch()
    )
    if dir == undefined do dir = getDir #userScripts + "\\startup"
    dir
)

fn UMB_GlobalLatestPointerPath =
(
    if UMB_GlobalLatestPointer2022 != undefined and UMB_GlobalLatestPointer2022 != "" do return UMB_GlobalLatestPointer2022

    local localAppData = ""
    try
    (
        local environmentClass = dotNetClass "System.Environment"
        local specialFolderClass = dotNetClass "System.Environment+SpecialFolder"
        localAppData = environmentClass.GetFolderPath specialFolderClass.LocalApplicationData
    )
    catch
    (
        localAppData = ""
    )
    if localAppData == undefined or localAppData == "" then
    (
        UMB_GlobalLatestPointer2022 = ""
    )
    else
    (
        UMB_GlobalLatestPointer2022 = localAppData + "\\UnityMaxBridge\\unitymax_latest_global.txt"
    )

    UMB_GlobalLatestPointer2022
)

fn UMB_EnsureDir dir =
(
    if not (doesFileExist dir) do makeDir dir all:true
)

fn UMB_ReadText filePath =
(
    local stream = openFile filePath mode:"rt"
    if stream == undefined do return undefined
    local content = ""
    while not eof stream do
    (
        content += readLine stream + "\n"
    )
    close stream
    content
)

fn UMB_WriteText filePath content =
(
    local stream = createFile filePath
    if stream == undefined do return false
    format "%" content to:stream
    close stream
    true
)

fn UMB_DisableFileIfExists filePath =
(
    if filePath == undefined or filePath == "" do return false
    if not (doesFileExist filePath) do return false

    local disabledPath = filePath + ".disabled"
    try(if doesFileExist disabledPath do deleteFile disabledPath)catch()
    try
    (
        renameFile filePath disabledPath
        true
    )
    catch
    (
        false
    )
)

fn UMB_Trim value =
(
    if value == undefined then "" else trimLeft (trimRight value)
)

fn UMB_NormalizePath value =
(
    if value == undefined then "" else substituteString value "/" "\\"
)

fn UMB_TrimTrailingPathSlash value =
(
    local text = UMB_NormalizePath value
    while text.count > 0 and (substring text text.count 1) == "\\" do
    (
        text = substring text 1 (text.count - 1)
    )
    text
)

fn UMB_ConfigValue key defaultValue =
(
    if UMB_ConfigPath2022 == undefined do UMB_ConfigPath2022 = UMB_InstallDir() + "\\UnityMaxBridge.config"
    if not (doesFileExist UMB_ConfigPath2022) do return defaultValue

    local text = UMB_ReadText UMB_ConfigPath2022
    if text == undefined do return defaultValue

    local prefix = key + "="
    local lines = filterString text "\n"
    for rawLine in lines do
    (
        local line = UMB_Trim rawLine
        if matchPattern line pattern:(prefix + "*") do return substring line (prefix.count + 1) (line.count - prefix.count)
    )
    defaultValue
)

fn UMB_SaveConfig watchFolder enabled quietImport clearScene =
(
    UMB_EnsureDir (UMB_InstallDir())
    UMB_ConfigPath2022 = UMB_InstallDir() + "\\UnityMaxBridge.config"

    local content = ""
    content += "watchFolder=" + watchFolder + "\n"
    content += "enabled=" + (enabled as string) + "\n"
    content += "quietImport=" + (quietImport as string) + "\n"
    content += "clearSceneBeforeImport=" + (clearScene as string) + "\n"
    UMB_WriteText UMB_ConfigPath2022 content
)

fn UMB_JsonStringValue json key =
(
    local token = "\"" + key + "\""
    local start = findString json token
    if start == undefined do return undefined
    local fromKey = substring json start (json.count - start + 1)
    local colon = findString fromKey ":"
    if colon == undefined do return undefined
    local afterColonIndex = start + colon
    local rest = substring json afterColonIndex (json.count - afterColonIndex + 1)
    local firstQuote = findString rest "\""
    if firstQuote == undefined do return undefined
    local valueStart = afterColonIndex + firstQuote
    local tail = substring json valueStart (json.count - valueStart + 1)
    local endQuote = findString tail "\""
    if endQuote == undefined do return undefined
    substring tail 1 (endQuote - 1)
)

fn UMB_Tick2022 sender args =
(
    try
    (
        if UMB_Service2022 != undefined do UMB_Service2022.importLatestIfChanged()
    )
    catch
    (
        UMB_Log "auto import check failed"
    )
)

struct UMB_ServiceStruct
(
    version = "1.2.3",
    watchFolder = "",
    latestFileName = "unitymax_latest.txt",
    lastManifest = "",
    timer = undefined,
    enabled = true,
    quietImport = true,
    clearSceneBeforeImport = false,
    forceNextImport = false,
    isImporting = false,

    fn loadConfig =
    (
        watchFolder = UMB_TrimTrailingPathSlash (UMB_ConfigValue "watchFolder" "")
        enabled = ((toLower (UMB_ConfigValue "enabled" "true")) != "false")
        quietImport = ((toLower (UMB_ConfigValue "quietImport" "true")) != "false")
        clearSceneBeforeImport = ((toLower (UMB_ConfigValue "clearSceneBeforeImport" "false")) == "true")
        watchFolder != ""
    ),

    fn saveConfig =
    (
        UMB_SaveConfig watchFolder enabled quietImport clearSceneBeforeImport
    ),

    fn latestPointerPath =
    (
        if watchFolder == "" then "" else watchFolder + "\\" + latestFileName
    ),

    fn activeLatestPointerPath =
    (
        local globalPointerPath = UMB_GlobalLatestPointerPath()
        if globalPointerPath != undefined and globalPointerPath != "" and doesFileExist globalPointerPath do return globalPointerPath
        latestPointerPath()
    ),

    fn updateWatchFolderFromManifest manifestPath =
    (
        if manifestPath == undefined or manifestPath == "" do return false
        local manifestDir = getFilenamePath manifestPath
        manifestDir = UMB_TrimTrailingPathSlash manifestDir
        if manifestDir == "" do return false
        if manifestDir != "" and manifestDir != watchFolder do
        (
            watchFolder = manifestDir
            UMB_Log ("auto switched watch folder: " + watchFolder)
        )
        true
    ),

    fn markCurrentLatestAsSeen =
    (
        local pointerPath = activeLatestPointerPath()
        if pointerPath != "" and doesFileExist pointerPath do
        (
            local manifestPath = UMB_Trim (UMB_ReadText pointerPath)
            if manifestPath != undefined and manifestPath != "" do
            (
                manifestPath = UMB_NormalizePath manifestPath
                updateWatchFolderFromManifest manifestPath
                lastManifest = manifestPath
            )
        )
        true
    ),

    fn setFbxImportParam paramName paramValue =
    (
        try(FBXImporterSetParam paramName paramValue)catch()
    ),

    fn addTextureSearchPath textureFolder =
    (
        if textureFolder != undefined and textureFolder != "" do
        (
            try(pathConfig.appendPath #bitmap textureFolder)catch()
            try(mapPaths.add textureFolder)catch()
            UMB_Log ("texture path: " + textureFolder)
        )
        true
    ),

    fn readMaterialMap materialMapPath =
    (
        local bindings = #()
        if materialMapPath == undefined or materialMapPath == "" do return bindings
        if not (doesFileExist materialMapPath) do return bindings

        local text = UMB_ReadText materialMapPath
        if text == undefined do return bindings

        local lines = filterString text "\n"
        for i = 2 to lines.count do
        (
            local line = UMB_Trim lines[i]
            if line != "" do
            (
                local fields = filterString line "\t"
                if fields.count >= 5 do
                (
                    local rendererName = if fields.count >= 6 then fields[6] else ""
                    local rootName = if fields.count >= 7 then fields[7] else ""
                    local sourceFbxName = if fields.count >= 8 then fields[8] else ""
                    append bindings #(fields[1], (fields[2] as integer), (fields[3] as integer), (fields[4] as integer), UMB_NormalizePath fields[5], rendererName, rootName, sourceFbxName)
                )
            )
        )
        bindings
    ),

    fn cleanMaterialName materialName =
    (
        local nameText = if materialName == undefined then "" else materialName as string
        nameText = substituteString nameText " (Instance)" ""
        toLower (UMB_Trim nameText)
    ),

    fn stripTrailingDigitsFromKey key =
    (
        local text = cleanMaterialName key
        local lastIndex = text.count
        while lastIndex > 0 do
        (
            local ch = substring text lastIndex 1
            if (findString "0123456789" ch) == undefined do exit
            lastIndex -= 1
        )

        if lastIndex > 0 and lastIndex < text.count then substring text 1 lastIndex else text
    ),

    fn findMaterialBinding materialName bindings =
    (
        local key = cleanMaterialName materialName
        for binding in bindings do
        (
            if (cleanMaterialName binding[1]) == key do return binding
        )
        undefined
    ),

    fn aliasContains aliases objectName =
    (
        local key = cleanMaterialName objectName
        if key == "" do return false
        if aliases == undefined do return false

        local parts = filterString (aliases as string) ";"
        for part in parts do
        (
            if (cleanMaterialName part) == key do return true
        )
        false
    ),

    fn sourceAliasContains aliases objectName =
    (
        local key = cleanMaterialName objectName
        if key == "" do return false
        if aliases == undefined do return false

        local keyWithoutDigits = stripTrailingDigitsFromKey key
        local parts = filterString (aliases as string) ";"
        for part in parts do
        (
            local aliasKey = cleanMaterialName part
            if aliasKey != "" do
            (
                local aliasWithoutDigits = stripTrailingDigitsFromKey aliasKey
                if aliasKey == key do return true
                if aliasKey == keyWithoutDigits do return true
                if aliasWithoutDigits == key do return true
                if aliasWithoutDigits == keyWithoutDigits do return true
            )
        )

        false
    ),

    fn findRendererMaterialBinding objectName bindings =
    (
        for binding in bindings do
        (
            if (binding.count >= 6 and (aliasContains binding[6] objectName)) do return binding
        )
        undefined
    ),

    fn findRootMaterialBinding objectName bindings =
    (
        for binding in bindings do
        (
            if (binding.count >= 7 and (aliasContains binding[7] objectName)) do return binding
        )
        undefined
    ),

    fn findSourceFbxMaterialBinding objectName bindings =
    (
        for binding in bindings do
        (
            if (binding.count >= 8 and (sourceAliasContains binding[8] objectName)) do return binding
        )
        undefined
    ),

    fn makeMappedMaterial binding =
    (
        local mat = StandardMaterial name:binding[1]
        mat.diffuse = color binding[2] binding[3] binding[4]

        local texturePath = binding[5]
        if texturePath != undefined and texturePath != "" and doesFileExist texturePath do
        (
            local bitmapMap = Bitmaptexture filename:texturePath
            mat.diffuseMap = bitmapMap
            try(showTextureMap mat bitmapMap true)catch()
        )

        mat
    ),

    fn applyMaterialMapToMaterial mat bindings =
    (
        if mat == undefined do return undefined

        local binding = findMaterialBinding mat.name bindings
        if binding != undefined do return makeMappedMaterial binding

        local materialCount = 0
        try(materialCount = getNumSubMtls mat)catch(materialCount = 0)
        for i = 1 to materialCount do
        (
            local subMat = undefined
            try(subMat = getSubMtl mat i)catch()
            local mappedSubMat = applyMaterialMapToMaterial subMat bindings
            if mappedSubMat != undefined do
            (
                try(setSubMtl mat i mappedSubMat)catch()
            )
        )
        mat
    ),

    fn materialHasBitmapTexture mat =
    (
        if mat == undefined do return false

        local textureCount = 0
        try(textureCount = getNumSubTexmaps mat)catch(textureCount = 0)
        for i = 1 to textureCount do
        (
            local tex = undefined
            try(tex = getSubTexmap mat i)catch()
            if tex != undefined do
            (
                if (isKindOf tex Bitmaptexture) do return true
                if (materialHasBitmapTexture tex) do return true
            )
        )

        local materialCount = 0
        try(materialCount = getNumSubMtls mat)catch(materialCount = 0)
        for i = 1 to materialCount do
        (
            local subMat = undefined
            try(subMat = getSubMtl mat i)catch()
            if (materialHasBitmapTexture subMat) do return true
        )

        false
    ),

    fn applyMaterialMap importedObjects bindings =
    (
        if bindings.count == 0 do return false
        local assignedCount = 0
        for obj in importedObjects do
        (
            if (isValidNode obj) and (isProperty obj #material) do
            (
                local mappedMat = applyMaterialMapToMaterial obj.material bindings
                if mappedMat != undefined do
                (
                    obj.material = mappedMat
                    if (materialHasBitmapTexture obj.material) do
                    (
                        assignedCount += 1
                        UMB_Log ("material matched by material name: " + obj.name + " -> " + obj.material.name)
                    )
                )
                if not (materialHasBitmapTexture obj.material) do
                (
                    local objectBinding = findRendererMaterialBinding obj.name bindings
                    local matchReason = "rendererName"
                    if objectBinding == undefined do
                    (
                        objectBinding = findRootMaterialBinding obj.name bindings
                        matchReason = "rootName"
                    )
                    if objectBinding == undefined do
                    (
                        objectBinding = findSourceFbxMaterialBinding obj.name bindings
                        matchReason = "sourceFbxName"
                    )
                    if (objectBinding == undefined and bindings.count == 1) do
                    (
                        objectBinding = bindings[1]
                        matchReason = "singleBinding"
                    )
                    if objectBinding != undefined do
                    (
                        obj.material = makeMappedMaterial objectBinding
                        if (materialHasBitmapTexture obj.material) do assignedCount += 1
                        UMB_Log ("material matched by " + matchReason + ": " + obj.name + " -> " + objectBinding[1])
                    )
                )
            )
        )
        UMB_Log ("material bindings applied: " + (assignedCount as string) + "/" + (importedObjects.count as string))
        true
    ),

    fn appendUniqueNode nodes node =
    (
        if node == undefined do return nodes
        if (findItem nodes node) == 0 do append nodes node
        nodes
    ),

    fn collectAliasMaterialTargets importedObjects bindings =
    (
        local targets = #()
        for obj in importedObjects do appendUniqueNode targets obj
        targets
    ),

    fn makeDefaultMaterial =
    (
        local mat = StandardMaterial name:"UnityToMax_Default_Material"
        mat.diffuse = color 180 180 180
        mat
    ),

    fn applyDefaultMaterial importedObjects =
    (
        local defaultMat = undefined
        for obj in importedObjects do
        (
            if (isValidNode obj) and (isProperty obj #material) and not (materialHasBitmapTexture obj.material) do
            (
                if defaultMat == undefined do defaultMat = makeDefaultMaterial()
                obj.material = defaultMat
            )
        )
        true
    ),

    fn importedObjectsAfter beforeObjects =
    (
        for obj in objects where (findItem beforeObjects obj) == 0 collect obj
    ),

    fn importFbxFile fbxPath textureFolder materialMapPath =
    (
        if not (doesFileExist fbxPath) do
        (
            UMB_Log ("fbx not found: " + fbxPath)
            return false
        )

        addTextureSearchPath textureFolder
        local beforeObjects = for obj in objects collect obj
        local savedAmbientColor = undefined
        local savedBackgroundColor = undefined
        local savedEnvironmentMap = undefined
        local savedUseEnvironmentMap = undefined
        try(savedAmbientColor = ambientColor)catch()
        try(savedBackgroundColor = backgroundColor)catch()
        try(savedEnvironmentMap = environmentMap)catch()
        try(savedUseEnvironmentMap = useEnvironmentMap)catch()

        setFbxImportParam "Animation" true
        setFbxImportParam "Cameras" false
        setFbxImportParam "Lights" false
        setFbxImportParam "Mode" #merge

        if quietImport then
        (
            importFile fbxPath #noPrompt
        )
        else
        (
            importFile fbxPath
        )

        local importedObjects = importedObjectsAfter beforeObjects
        UMB_Log ("imported object count: " + (importedObjects.count as string))
        try(ambientColor = savedAmbientColor)catch()
        try(backgroundColor = savedBackgroundColor)catch()
        try(environmentMap = savedEnvironmentMap)catch()
        try(useEnvironmentMap = savedUseEnvironmentMap)catch()
        local materialBindings = readMaterialMap materialMapPath
        UMB_Log ("material binding count: " + (materialBindings.count as string))
        local materialTargets = collectAliasMaterialTargets importedObjects materialBindings
        applyMaterialMap materialTargets materialBindings
        applyDefaultMaterial importedObjects
        true
    ),

    fn importManifest manifestPath =
    (
        if manifestPath == undefined or manifestPath == "" do return false
        manifestPath = UMB_NormalizePath manifestPath
        if not (doesFileExist manifestPath) do
        (
            UMB_Log ("manifest not found: " + manifestPath)
            return false
        )

        local json = UMB_ReadText manifestPath
        if json == undefined do return false

        local fbxPath = UMB_NormalizePath (UMB_JsonStringValue json "fbxPath")
        local textureFolder = UMB_NormalizePath (UMB_JsonStringValue json "textureFolder")
        local materialMapPath = UMB_NormalizePath (UMB_JsonStringValue json "materialMapPath")
        if fbxPath == undefined or fbxPath == "" do
        (
            UMB_Log ("manifest missing fbxPath: " + manifestPath)
            return false
        )

        if clearSceneBeforeImport do delete objects

        local ok = importFbxFile fbxPath textureFolder materialMapPath
        if ok do
        (
            lastManifest = manifestPath
            UMB_Log ("imported: " + fbxPath)
            try(max zoomext sel all)catch()
        )
        ok
    ),

    fn importLatestCore =
    (
        if not enabled do return false
        if isImporting do return false

        local pointerPath = activeLatestPointerPath()
        if pointerPath == "" or not (doesFileExist pointerPath) do return false

        local manifestPath = UMB_Trim (UMB_ReadText pointerPath)
        if manifestPath == undefined or manifestPath == "" do return false
        manifestPath = UMB_NormalizePath manifestPath
        updateWatchFolderFromManifest manifestPath

        local shouldImport = forceNextImport or manifestPath != lastManifest
        forceNextImport = false

        if shouldImport then
        (
            local ok = false
            local shouldRestartTimer = timer != undefined
            isImporting = true
            lastManifest = manifestPath
            try(if timer != undefined do timer.Stop())catch()
            try(ok = importManifest manifestPath)catch(UMB_Log "import failed")
            try(if shouldRestartTimer and timer != undefined do timer.Start())catch()
            isImporting = false
            ok
        )
        else false
    ),

    fn importLatestIfChanged =
    (
        importLatestCore()
    ),

    fn importLatestForce =
    (
        forceNextImport = true
        importLatestCore()
    ),

    fn stop =
    (
        if timer != undefined do
        (
            try(timer.Stop())catch()
            timer = undefined
        )
        true
    ),

    fn start =
    (
        loadConfig()
        local globalPointerPath = UMB_GlobalLatestPointerPath()
        local hasGlobalPointer = globalPointerPath != undefined and globalPointerPath != "" and doesFileExist globalPointerPath
        if watchFolder == "" and not hasGlobalPointer do
        (
            UMB_Log "watch folder is empty and global latest pointer was not found"
            return false
        )

        stop()
        timer = dotNetObject "System.Windows.Forms.Timer"
        timer.Interval = 1000
        dotNet.addEventHandler timer "Tick" ::UMB_Tick2022
        markCurrentLatestAsSeen()
        timer.Start()
        UMB_Log ("runtime " + version + " listening: " + (if watchFolder == "" then "<auto global latest>" else watchFolder))
        if hasGlobalPointer do UMB_Log ("global latest pointer: " + globalPointerPath)
        if UMB_RuntimePath2022 != undefined do UMB_Log ("runtime path: " + UMB_RuntimePath2022)
        true
    )
)

fn UMB_StartService =
(
    UMB_ConfigPath2022 = UMB_InstallDir() + "\\UnityMaxBridge.config"
    try(UMB_RuntimePath2022 = getSourceFileName())catch()
    UMB_Service2022 = UMB_ServiceStruct()
    UMB_Service2022.start()
)

fn UMB_ShowSettings =
(
    try(destroyDialog UMB_SettingsRollout)catch()

    rollout UMB_SettingsRollout "UnityToMax Settings" width:460 height:250
    (
        editText watchFolderText "Fallback Watch Folder" width:434
        button chooseFolderButton "Choose Fallback Folder..." width:214 height:30 align:#left across:2
        button saveButton "Save And Start" width:214 height:30 align:#right
        checkbox enabledCheckbox "Enable background auto import" checked:true
        checkbox quietImportCheckbox "Quiet FBX import" checked:true
        checkbox clearSceneCheckbox "Clear scene before import" checked:false
        button importNowButton "Import Latest FBX Now" width:434 height:30
        label statusLabel "Status: not loaded" width:434
        label globalStatusLabel "Auto follows Unity global latest pointer when available." width:434

        fn refreshUi =
        (
            watchFolderText.text = UMB_ConfigValue "watchFolder" ""
            enabledCheckbox.checked = ((toLower (UMB_ConfigValue "enabled" "true")) != "false")
            quietImportCheckbox.checked = ((toLower (UMB_ConfigValue "quietImport" "true")) != "false")
            clearSceneCheckbox.checked = ((toLower (UMB_ConfigValue "clearSceneBeforeImport" "false")) == "true")

            local globalPointerPath = UMB_GlobalLatestPointerPath()
            if globalPointerPath != undefined and globalPointerPath != "" and doesFileExist globalPointerPath then
            (
                local manifestPath = UMB_NormalizePath (UMB_Trim (UMB_ReadText globalPointerPath))
                statusLabel.text = "Status: auto follows Unity export"
                globalStatusLabel.text = "Current auto manifest: " + manifestPath
            )
            else
            (
                if watchFolderText.text == "" then statusLabel.text = "Status: choose fallback folder or export once from Unity" else statusLabel.text = "Status: fallback watching " + watchFolderText.text
                globalStatusLabel.text = "Global latest pointer not found yet."
            )
        )

        fn saveAndStart =
        (
            UMB_SaveConfig watchFolderText.text enabledCheckbox.checked quietImportCheckbox.checked clearSceneCheckbox.checked
            UMB_StartService()
            if UMB_Service2022 != undefined then statusLabel.text = "Status: v" + UMB_Service2022.version + " saved and listening" else statusLabel.text = "Status: failed to start"
        )

        on UMB_SettingsRollout open do refreshUi()

        on chooseFolderButton pressed do
        (
            local picked = getSavePath caption:"Choose fallback Unity FBX export folder" initialDir:watchFolderText.text
            if picked != undefined do watchFolderText.text = picked
        )

        on saveButton pressed do
        (
            local globalPointerPath = UMB_GlobalLatestPointerPath()
            local hasGlobalPointer = globalPointerPath != undefined and globalPointerPath != "" and doesFileExist globalPointerPath
            if watchFolderText.text == "" and not hasGlobalPointer then messageBox "Please export once from Unity or choose a fallback folder first." title:"UnityToMax" else saveAndStart()
        )

        on importNowButton pressed do
        (
            saveAndStart()
            if UMB_Service2022 != undefined do
            (
                local ok = UMB_Service2022.importLatestForce()
                if ok then statusLabel.text = "Status: v" + UMB_Service2022.version + " imported latest FBX" else statusLabel.text = "Status: v" + UMB_Service2022.version + " no importable FBX found"
            )
        )
    )

    createDialog UMB_SettingsRollout
)

macroScript UnityToMaxSettings
category:"UnityToMaxBridge"
toolTip:"Open UnityToMax settings"
buttonText:"UnityToMax"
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

fn UMB_Install =
(
    local sourceFile = getSourceFileName()
    local installDir = UMB_InstallDir()
    local startupDir = UMB_StartupDir()
    UMB_EnsureDir installDir
    UMB_EnsureDir startupDir

    local runtimePath = installDir + "\\UnityToMaxRuntime_2022.ms"
    local legacyRuntimePath = installDir + "\\UnityMaxBridgeBackground_2022.ms"
    local startupPath = startupDir + "\\UnityToMaxStartup_2022.ms"
    local legacyStartupPath = startupDir + "\\UnityMaxBridgeStartup_2022.ms"

    try(if doesFileExist runtimePath do deleteFile runtimePath)catch()
    try(if doesFileExist legacyRuntimePath do deleteFile legacyRuntimePath)catch()
    copyFile sourceFile runtimePath
    copyFile sourceFile legacyRuntimePath

    local startup = ""
    startup += "-- Auto-generated by UnityToMax Bridge.\n"
    startup += "try(fileIn @\"" + runtimePath + "\")catch(format \"[UnityToMax] startup failed\\n\")\n"
    UMB_WriteText startupPath startup

    UMB_DisableFileIfExists legacyStartupPath

    if not (doesFileExist (installDir + "\\UnityMaxBridge.config")) do
    (
        UMB_SaveConfig "" true true false
    )

    fileIn runtimePath

    local settingsMacro = (getFilenamePath sourceFile) + "\\scripts\\UnityMaxBridgeToolbar_2022.mcr"
    if doesFileExist settingsMacro do
    (
        local installedMacro = (getDir #userMacros) + "\\UnityMaxBridgeToolbar_2022.mcr"
        (dotNetClass "System.IO.File").Copy settingsMacro installedMacro true
        fileIn installedMacro quiet:true
    )

    local toolbarRegisterPath = startupDir + "\\XxTools_QtToolbar_Register.ms"
    local toolbarIconPath = (getFilenamePath sourceFile) + "assets\\unity_max.svg"
    if doesFileExist toolbarRegisterPath and doesFileExist toolbarIconPath do
    (
        try
        (
            fileIn toolbarRegisterPath quiet:true
            XxToolsQt_Register "Unity到Max桥接" "UnityMaxBridgeSettings2022" "Unity 到 Max" toolbarIconPath
            UMB_Log "registered Unity to Max icon on XxTools toolbar"
        )
        catch
        (
            UMB_Log "XxTools toolbar registration skipped"
        )
    )

    if UMB_SilentInstall2022 != true do UMB_ShowSettings()

    if UMB_SilentInstall2022 != true do messageBox ("UnityToMax v1.2.3 installed.\nRuntime: " + runtimePath + "\nLegacy startup disabled if present.") title:"UnityToMax"
)

UMB_CurrentSource2022 = ""
try(UMB_CurrentSource2022 = getSourceFileName())catch()

if ::UMB_SettingsOnly2022 != true do
(
    if (matchPattern UMB_CurrentSource2022 pattern:"*UnityToMaxRuntime_2022.ms") or (matchPattern UMB_CurrentSource2022 pattern:"*UnityMaxBridgeBackground_2022.ms") then
    (
        UMB_StartService()
    )
    else
    (
        UMB_Install()
    )
)
