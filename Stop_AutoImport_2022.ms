/*
Emergency stop for UnityToMax / UnityMaxBridge background auto import.
Run this in 3ds Max if an old in-memory listener is repeatedly importing.
*/

try
(
    if UMB_Service2022 != undefined do
    (
        UMB_Service2022.enabled = false
        UMB_Service2022.stop()
    )
)catch()

try
(
    if UnityMaxBridgeService2022 != undefined do
    (
        UnityMaxBridgeService2022.enabled = false
        UnityMaxBridgeService2022.stop()
    )
)catch()

messageBox "UnityToMax auto import listener stopped. Restart Max and run the latest installer to load the fixed listener." title:"UnityToMax"
