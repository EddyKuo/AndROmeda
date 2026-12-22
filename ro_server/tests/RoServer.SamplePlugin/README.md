# ro_server/tests/RoServer.SamplePlugin

只給測試用的外掛（L2 plugin）。跟一般外掛一樣只引用 `RoServer.GameApi`。`RoServer.Scripting.Tests` 的 `PluginHostTests` 把它的 DLL 複製到外掛資料夾再載入，用來測載入、卸載、熱重載、權限宣告。`RoServer.Integration.Tests` 也引用它。

## 內容

- `SamplePlugin.cs` — 每種宣告各一個：GM 指令 `@sampleping`、`@samplekv`、`@samplecall`，一個 NPC，道具和技能的 Hook。行為由外掛資料夾裡的 `config.json` 決定，測試改這個檔就能改外掛的行為。
- `RoServer.SamplePlugin.csproj` — 專案檔。

## 怎麼修改

- 這不是測試專案，裡面不放測試。要測新的外掛功能時，在這裡加對應的宣告，測試寫在 `RoServer.Scripting.Tests` 或 `RoServer.Integration.Tests`。
- 檔頭註解列了 `config.json` 能設的鍵和預設值，加新鍵時一起更新。

## 相關文件

- [225 擴充手冊 §4A](../../../docs/2-dev/22-server/225-how-to-extend.md)：寫一個 L2 外掛
