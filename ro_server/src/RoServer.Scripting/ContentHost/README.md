# RoServer.Scripting/ContentHost

C# 內容（`RoServer.Content`）和 L2 外掛（`ro_server/plugins/<id>/`）的宿主：載入組件、檢查宣告、放置 NPC、加上指令與 Hook、每次點擊開一個對話 session，並負責卸載和開發時的熱重載。

## 內容

- `PluginHost.cs` — 宿主本體。載入的東西放在「槽位」裡，整槽替換：預設槽是 `RoServer.Content`（或熱重載資料夾），每個外掛資料夾一槽。NPC 名稱、指令、道具和技能 Hook 跨所有槽位檢查，不能重複。熱重載時先建好並檢查新的載入，通過才關掉舊對話、拿掉舊的 NPC 與 Hook、卸載舊的組件；檢查失敗就保留原本的。
- `ContentLoadContext.cs` — 可卸載的 `AssemblyLoadContext`。組件先讀進記憶體再載入，檔案不會被鎖住；`RoServer.GameApi` 一律用伺服器自己的那份。
- `PluginApi.cs` — 外掛看到的 Game API：每次呼叫都以外掛自己的 `Caller`（`CallerKind.Plugin`，帶它宣告的權限範圍）執行，宣告以外的操作回 `NotPermitted`。
- `PluginStore.cs` — 外掛的鍵值儲存（`IPluginContext.Store`），值必須是 JSON 且不超過 65,536 位元組；資料放在宿主端，重載和卸載後還在。
- `IContentWorld.cs`、`IPluginWorld.cs` — 宿主需要遊戲世界提供的能力，由 `RoServer.Bootstrap/ContentSetup*.cs` 實作。

## 從哪裡開始看

`PluginHost.cs` 檔頭的說明 → `Load` 與 `LoadPluginDirectory` → `ContentLoadContext.cs`。

## 怎麼修改

- 本資料夾只能用 `RoServer.GameApi` 的型別跟內容和外掛溝通，不能把伺服器內部型別交給它們。
- 卸載後舊的 `AssemblyLoadContext` 要能被回收，拿掉一個槽位時要放掉對它的 NPC、指令、Hook、計時器、事件訂閱的所有參照。`PluginHostTests` 用 `WeakReference` 檢查。
- 外掛放進呼叫裡的其他 `Caller` 會被換成外掛自己的呼叫者；內建槽的內容模組用一般的 Game API。
- 測試：

```bash
dotnet test ro_server/tests/RoServer.Scripting.Tests --filter "FullyQualifiedName~PluginHostTests|FullyQualifiedName~ContentRuntimeTests|FullyQualifiedName~PluginPermissionStoreTests|FullyQualifiedName~PluginApiGroupTests"
dotnet test ro_server/tests/RoServer.Integration.Tests --filter "FullyQualifiedName~PluginPlatformTests|FullyQualifiedName~PluginAdminTests|FullyQualifiedName~ContentTests"
```

整合測試需要 Docker。範例外掛在 `ro_server/tests/RoServer.SamplePlugin/`。

## 相關文件

- [225 擴充手冊](../../../../docs/2-dev/22-server/225-how-to-extend.md)：§4A 寫一個 L2 外掛
- [232 C# NPC 操作參考](../../../../docs/2-dev/23-story/232-content-npc-howto.md)：熱重載
