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

fn UMB_Trim value =
(
    if value == undefined then "" else trimLeft (trimRight value)
)

fn UMB_NormalizePath value =
(
    if value == undefined then "" else substituteString value "/" "\\"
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

fn UMB_JsonFloatArrayValue json key =
(
    local token = "\"" + key + "\""
    local start = findString json token
    if start == undefined do return undefined
    local fromKey = substring json start (json.count - start + 1)
    local bracketStart = findString fromKey "["
    if bracketStart == undefined do return undefined
    local arrayStart = start + bracketStart
    local tail = substring json arrayStart (json.count - arrayStart + 1)
    local bracketEnd = findString tail "]"
    if bracketEnd == undefined do return undefined
    local content = substring tail 1 (bracketEnd - 1)
    local fields = filterString content ","
    if fields.count < 3 do return undefined
    #(fields[1] as float, fields[2] as float, fields[3] as float)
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
    version = "1.2.0",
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
        watchFolder = UMB_NormalizePath (UMB_ConfigValue "watchFolder" "")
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

    fn markCurrentLatestAsSeen =
    (
        local pointerPath = latestPointerPath()
        if pointerPath != "" and doesFileExist pointerPath do
        (
            local manifestPath = UMB_Trim (UMB_ReadText pointerPath)
            if manifestPath != undefined and manifestPath != "" do lastManifest = UMB_NormalizePath manifestPath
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
                    append bindings #(fields[1], (fields[2] as integer), (fields[3] as integer), (fields[4] as integer), UMB_NormalizePath fields[5], rendererName, rootName)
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

    fn findRendererMaterialBinding objectName bindings =
    (
        for binding in bindings do
        (
            if binding.count >= 6 and aliasContains binding[6] objectName do return binding
        )
        undefined
    ),

    fn findRootMaterialBinding objectName bindings =
    (
        for binding in bindings do
        (
            if binding.count >= 7 and aliasContains binding[7] objectName do return binding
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

    fn applyMaterialMap importedObjects bindings =
    (
        if bindings.count == 0 do return false
        for obj in importedObjects do
        (
            if (isValidNode obj) and (isProperty obj #material) do
            (
                local matchedByMaterial = false
                if obj.material != undefined do matchedByMaterial = (findMaterialBinding obj.material.name bindings) != undefined
                local mappedMat = applyMaterialMapToMaterial obj.material bindings
                if mappedMat != undefined do obj.material = mappedMat
                if not matchedByMaterial and not (materialHasBitmapTexture obj.material) do
                (
                    local objectBinding = findRendererMaterialBinding obj.name bindings
                    if objectBinding == undefined and importedObjects.count == 1 do objectBinding = findRootMaterialBinding obj.name bindings
                    if objectBinding != undefined do obj.material = makeMappedMaterial objectBinding
                )
            )
        )
        true
    ),

    fn applyUnityRootTransform importedObjects positionArray rotationArray scaleArray =
    (
        if importedObjects.count == 0 do return false
        if positionArray == undefined and rotationArray == undefined and scaleArray == undefined do return false

        local groupName = "UnityMaxBridge_ImportedRoot"
        local rootNode = undefined
        if importedObjects.count == 1 then
        (
            rootNode = importedObjects[1]
        )
        else
        (
            try(rootNode = group importedObjects name:groupName)catch(rootNode = undefined)
        )

        if rootNode == undefined do return false

        if positionArray != undefined do
        (
            try(rootNode.position = [positionArray[1], positionArray[2], positionArray[3]])catch()
        )
        if rotationArray != undefined do
        (
            try(rootNode.rotation = eulerAngles rotationArray[1] rotationArray[2] rotationArray[3])catch()
        )
        if scaleArray != undefined do
        (
            try(rootNode.scale = [scaleArray[1], scaleArray[2], scaleArray[3]])catch()
        )

        true
    ),

    fn makeDefaultMaterial =
    (
        local mat = StandardMaterial name:"UnityToMax_Default_Material"
        mat.diffuse = color 180 180 180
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

    fn importFbxFile fbxPath textureFolder materialMapPath rootPosition rootRotation rootScale =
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
        try(ambientColor = savedAmbientColor)catch()
        try(backgroundColor = savedBackgroundColor)catch()
        try(environmentMap = savedEnvironmentMap)catch()
        try(useEnvironmentMap = savedUseEnvironmentMap)catch()
        local materialBindings = readMaterialMap materialMapPath
        applyMaterialMap importedObjects materialBindings
        applyDefaultMaterial importedObjects
        applyUnityRootTransform importedObjects rootPosition rootRotation rootScale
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
        local geometrySource = UMB_JsonStringValue json "geometrySource"
        local textureFolder = UMB_NormalizePath (UMB_JsonStringValue json "textureFolder")
        local materialMapPath = UMB_NormalizePath (UMB_JsonStringValue json "materialMapPath")
        local rootPosition = UMB_JsonFloatArrayValue json "position"
        local rootRotation = UMB_JsonFloatArrayValue json "rotationEuler"
        local rootScale = UMB_JsonFloatArrayValue json "scale"
        if geometrySource != "OriginalFbx" do
        (
            rootPosition = undefined
            rootRotation = undefined
            rootScale = undefined
        )
        if fbxPath == undefined or fbxPath == "" do
        (
            UMB_Log ("manifest missing fbxPath: " + manifestPath)
            return false
        )

        if clearSceneBeforeImport do delete objects

        local ok = importFbxFile fbxPath textureFolder materialMapPath rootPosition rootRotation rootScale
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

        local pointerPath = latestPointerPath()
        if pointerPath == "" or not (doesFileExist pointerPath) do return false

        local manifestPath = UMB_Trim (UMB_ReadText pointerPath)
        if manifestPath == undefined or manifestPath == "" do return false
        manifestPath = UMB_NormalizePath manifestPath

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
        if watchFolder == "" do
        (
            UMB_Log "watch folder is empty"
            return false
        )

        stop()
        timer = dotNetObject "System.Windows.Forms.Timer"
        timer.Interval = 1000
        dotNet.addEventHandler timer "Tick" ::UMB_Tick2022
        markCurrentLatestAsSeen()
        timer.Start()
        UMB_Log ("listening: " + watchFolder)
        true
    )
)

fn UMB_StartService =
(
    UMB_ConfigPath2022 = UMB_InstallDir() + "\\UnityMaxBridge.config"
    UMB_Service2022 = UMB_ServiceStruct()
    UMB_Service2022.start()
)

fn UMB_ShowSettings =
(
    try(destroyDialog UMB_SettingsRollout)catch()

    rollout UMB_SettingsRollout "UnityToMax Settings" width:460 height:230
    (
        editText watchFolderText "Watch Folder" width:434
        button chooseFolderButton "Choose Unity Export Folder..." width:214 height:30 align:#left across:2
        button saveButton "Save And Start" width:214 height:30 align:#right
        checkbox enabledCheckbox "Enable background auto import" checked:true
        checkbox quietImportCheckbox "Quiet FBX import" checked:true
        checkbox clearSceneCheckbox "Clear scene before import" checked:false
        button importNowButton "Import Latest FBX Now" width:434 height:30
        label statusLabel "Status: not loaded" width:434

        fn refreshUi =
        (
            watchFolderText.text = UMB_ConfigValue "watchFolder" ""
            enabledCheckbox.checked = ((toLower (UMB_ConfigValue "enabled" "true")) != "false")
            quietImportCheckbox.checked = ((toLower (UMB_ConfigValue "quietImport" "true")) != "false")
            clearSceneCheckbox.checked = ((toLower (UMB_ConfigValue "clearSceneBeforeImport" "false")) == "true")

            if watchFolderText.text == "" then statusLabel.text = "Status: choose Unity export folder first" else statusLabel.text = "Status: watching " + watchFolderText.text
        )

        fn saveAndStart =
        (
            UMB_SaveConfig watchFolderText.text enabledCheckbox.checked quietImportCheckbox.checked clearSceneCheckbox.checked
            UMB_StartService()
            statusLabel.text = "Status: saved and listening"
        )

        on UMB_SettingsRollout open do refreshUi()

        on chooseFolderButton pressed do
        (
            local picked = getSavePath caption:"Choose Unity FBX export folder" initialDir:watchFolderText.text
            if picked != undefined do watchFolderText.text = picked
        )

        on saveButton pressed do
        (
            if watchFolderText.text == "" then messageBox "Please choose the Unity FBX export folder first." title:"UnityToMax" else saveAndStart()
        )

        on importNowButton pressed do
        (
            saveAndStart()
            if UMB_Service2022 != undefined do
            (
                local ok = UMB_Service2022.importLatestForce()
                if ok then statusLabel.text = "Status: imported latest FBX" else statusLabel.text = "Status: no importable FBX found"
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
    on execute do UMB_ShowSettings()
)

fn UMB_Install =
(
    local sourceFile = getSourceFileName()
    local installDir = UMB_InstallDir()
    local startupDir = UMB_StartupDir()
    UMB_EnsureDir installDir
    UMB_EnsureDir startupDir

    local runtimePath = installDir + "\\UnityToMaxRuntime_2022.ms"
    local startupPath = startupDir + "\\UnityToMaxStartup_2022.ms"

    copyFile sourceFile runtimePath

    local startup = ""
    startup += "-- Auto-generated by UnityToMax Bridge.\n"
    startup += "try(fileIn @\"" + runtimePath + "\")catch(format \"[UnityToMax] startup failed\\n\")\n"
    UMB_WriteText startupPath startup

    if not (doesFileExist (installDir + "\\UnityMaxBridge.config")) do
    (
        UMB_SaveConfig "" true true false
    )

    fileIn runtimePath
    UMB_ShowSettings()

    messageBox "UnityToMax installed. Add toolbar button from category: UnityToMaxBridge, command: UnityToMax." title:"UnityToMax"
)

local currentSource = ""
try(currentSource = getSourceFileName())catch()

if matchPattern currentSource pattern:"*UnityToMaxRuntime_2022.ms" then
(
    UMB_StartService()
)
else
(
    UMB_Install()
)
