# RoServer.Content/Authoring

寫 C# NPC 時繼承和呼叫的兩個類別。

## 內容

- `ContentNpc.cs` — NPC 的基底類別。子類別填 `Spec`（`ContentNpcSpec`：名稱、地圖、X、Y、方向 0～7、外觀編號）和 `OnClick(Talk talk)`；需要事件或計時器時覆寫 `Setup(IContentRegistry content)`。對話以外的呼叫用 `Api` 和 `ContextFor(charId)`。
- `Talk.cs` — 一次對話的包裝：`Say`、`Next`、`Choose`、`InputNumber`、`InputText`、`Close`、`End`、`Cutin`，以及 `Player`、`Count`、`Give`、`Take`、`Warp`、`GetVar`、`SetVar` 等常用操作。玩家離開或對話被中斷時，等待中的呼叫會丟 `DialogEndedException`。

## 怎麼修改

- 這裡的方法只能轉呼叫 `IGameApi`，不能引用伺服器內部型別。缺少的操作先加到 `RoServer.GameApi`。
- `Talk` 新增方法後，在 232 文件的〈Talk 提供的操作〉補上一行。
- 測試：`dotnet test ro_server/tests/RoServer.Scripting.Tests --filter "FullyQualifiedName~ContentRuntimeTests"`。

## 相關文件

- [232 C# NPC 操作參考](../../../../docs/2-dev/23-story/232-content-npc-howto.md)
