# 232 C# NPC 操作參考（RoServer.Content）

新的 NPC、任務和系統寫成 C# 類別，放在 `ro_server/src/RoServer.Content/`，只透過 Game API 改遊戲狀態（PRD §3.2 #22、§6.6）。新物品、新魔物照 rAthena 的 YAML 格式放 `ro_server/data/import/`（§3.2 #30）。開發時改完 C# 重新建置就會熱重載，不用重開 server（§3.2 #31）。

第一次寫請先看 [231 新增劇情流程](231-adding-story-quests.md)，這份用來查細節。

範例是 `ro_server/src/RoServer.Content/Npcs/PronteraGreeter.cs`：普隆德拉出生點旁的迎賓員（`prontera` 153,188），每個角色可以領一次「Welcome Apple」（物品 990001，定義在 `ro_server/data/import/db/item_db.yml`）。

## 寫一個 NPC

繼承 `ContentNpc`（`ro_server/src/RoServer.Content/Authoring/ContentNpc.cs`），填兩樣東西：

| 成員 | 內容 |
| --- | --- |
| `Spec` | `ContentNpcSpec(名稱, 地圖, X, Y, Dir, Sprite)`。名稱照 rAthena 腳本行的寫法：`顯示名::唯一名`，或 `顯示名#後綴`（整串就是唯一名，client 不顯示 `#` 後面）。`Dir` 是 0～7；`Sprite` 是 `upstream/rathena/src/map/npc.hpp` 的 `JT_*` 數值或魔物 ID |
| `OnClick(Talk talk)` | 玩家點 NPC 時執行的 `async` 方法 |

```csharp
public sealed class MyGuide : ContentNpc
{
    protected override ContentNpcSpec Spec => new("嚮導::MyGuide#prt", "prontera", 150, 180, Dir: 4, Sprite: 109);

    protected override async Task OnClick(Talk talk)
    {
        talk.Say("[嚮導]");
        talk.Say($"{talk.Player.Name}，要去哪裡？");
        switch (await talk.Choose("伊斯魯得", "算了"))
        {
            case 1:
                await talk.Warp("izlude", 128, 114);
                return;
            default:
                await talk.Close();
                return;
        }
    }
}
```

類別要是 `public`、不是 `abstract`、有無參數的建構子，載入時才找得到（`RoServer.Architecture.Tests` 的 `ContentRules` 會檢查）。

## Talk 提供的操作

`Talk`（`ro_server/src/RoServer.Content/Authoring/Talk.cs`）包一段對話 session，底下都是 Game API 呼叫：

| 操作 | 對應的 rAthena 指令 | Game API |
| --- | --- | --- |
| `Say(文字)` | `mes` | `Dialog.Say` |
| `await Next()` | `next` | `Dialog.Next` |
| `await Choose(選項...)` | `select`（回傳從 1 起算） | `Dialog.Choose` |
| `await InputNumber()`、`await InputText()` | `input` | `Dialog.InputNumber`、`Dialog.InputText` |
| `await Close()` | `close` | `Dialog.Close` |
| `End()` | `next` 之後的 `end`、`close2` 之後 | `Dialog.End` |
| `Cutin(圖, 位置)` | `cutin` | `Dialog.Cutin` |
| `Player` | `strcharinfo`、`readparam` 等 | `Player.Get` |
| `Count(物品)`、`Give(物品, 數量)`、`Take(物品, 數量)` | `countitem`、`getitem`、`delitem` | `Inventory.*` |
| `await Warp(地圖, X, Y)` | `warp` | `Movement.Warp` |
| `GetVar(名稱, 索引)`、`SetVar(名稱, 值, 索引)` | 讀寫腳本變數（`set`） | `Variables.Get`、`Variables.Set` |

其他操作直接用 `talk.Api` 加 `talk.Context` 呼叫，例如 `talk.Api.Npc.Emotion(talk.Context, 0, 1)`。

- 文字用 UTF-8 送出，中文直接寫。我們的 client 把對話當 UTF-8 顯示；新內容的字串不在 twRO 翻譯表裡（PRD §5.9）。
- 選項不能含 `:`，它是 rAthena 的選單分隔符號。
- 對話被取消（玩家按選單的取消、離開、換圖、斷線，或內容重載）時，正在等的那一步會丟 `DialogEndedException`，handler 就此結束。要清理就用 `try`／`finally`。
- `OnClick` 結束時對話 session 一起結束，不會送任何封包給 client，跟腳本走到 `end` 一樣。所以最後一頁要 `await talk.Close()`。

## 存玩家的狀態

要記住「這個角色做過什麼」，用 Game API 的 Variables 組（PRD §5.4），不要放在 NPC 類別的欄位裡：欄位只在記憶體，server 重開或內容重載就沒了。Variables 組讀寫的就是 rAthena 腳本用的同一批變數，角色和帳號變數會跟著角色一起存進資料庫。

| 名稱 | 範圍 | 存檔 |
| --- | --- | --- |
| `name` | 角色 | 存（`char_var`） |
| `@name` | 角色，下線就清掉 | 不存 |
| `#name`、`##name` | 帳號 | 存（`account_var`） |
| `$name` | 整台 server | 存（`server_var`） |
| `$@name` | 整台 server | 不存 |

名稱結尾是 `$` 的放文字（`Api.Variables.GetText`、`SetText`），其他放數字；大小寫不分，最長 32 個位元組。`.name`、`.@name`、`'name` 只屬於腳本執行期，API 不收，會回 `InvalidArgument`。角色和帳號範圍要有 subject，角色不在線上或變數還沒載入時回 `NotFound`。誰都可以讀；寫入只開放給腳本、內容、10 級以上的 GM，以及 Control 等級以上的 MCP。

迎賓員就是這樣記「送過了」：

```csharp
var given = talk.GetVar("ContentGreeterGift"); // 讀不到時是 null
if (given is 0 && talk.SetVar("ContentGreeterGift", 1) == ResultCode.Ok)
    talk.Give(GiftItem);
```

先寫旗標再給物品，存不進去就不給，避免同一個角色拿兩次；給不出去（背包滿）再把旗標改回 0。整合測試 `TheGiftFlagIsACharacterVariableThatSurvivesARelog` 會下線、重新上線、拿掉蘋果，再確認迎賓員還記得。

## 事件與計時器

覆寫 `Setup(IContentRegistry content)`：

```csharp
protected override void Setup(IContentRegistry content)
{
    content.On<PlayerLogin>(e => content.Log($"{e.Name} 上線"));
    content.Every(TimeSpan.FromMinutes(10), () =>
    {
        var ctx = new CallContext(new Caller(CallerKind.Content, NpcId: Api.Npc.Find(ContextFor(0), "MyGuide#prt").Value));
        Api.Npc.Talk(ctx, 0, Talk.Text("歡迎來到普隆德拉！"), NpcTalkTarget.Area, 0xFFFFFF);
        return ValueTask.CompletedTask;
    });
}
```

訂閱和計時器的壽命跟內容一樣長，重載時會先停掉舊的。事件在產生事件的地圖佇列上送達（PRD §5.5）；計時器在執行緒集區上跑，Game API 會自己排到正確的地圖佇列（P3）。

不想用 `ContentNpc` 也可以直接實作 `IContentModule`（`ro_server/src/RoServer.GameApi/Content.cs`），在 `Register` 裡呼叫 `content.Npc`、`content.On`、`content.Every`。

## 跟 rAthena NPC 的關係

- 內容 NPC 跟腳本 NPC 一樣是地圖上的 NPC 單位（`Source` 是 `content:類別名稱`），出現、點擊、對話封包完全相同，client 分不出來。點擊同樣經過 `npc_checknear` 的距離檢查，對話也用同一套 session（PRD §5.7）。
- **同一個唯一名不能兩邊都定義**。載入時如果 rAthena 的 NPC 檔（含 `data/import/npc/`）已經有同名的 NPC，server 不會啟動，錯誤會列出衝突的 rAthena 檔名和行號，例如：

  ```
  content failed to load:
    RoServer.Content.Npcs.X: NPC 'Imposter::Smile Assistance#prt': the unique name 'Smile Assistance#prt' is already defined by the rAthena NPC at npc/re/...:12; ...
  ```

  兩個內容類別用同一個名稱、地圖不存在、座標在地圖外、`Dir` 不在 0～7，也一樣會擋下來。
- 內容 NPC 沒有 OnTouch 範圍，也沒有事件標籤；要有範圍觸發時再加。

## 熱重載（只在開發時）

設定 `ro_server/conf/ro_server.json`（預設值在 `ro_server/src/RoServer.Bootstrap/ServerConfig.cs`）：

| 鍵 | 預設 | 說明 |
| --- | --- | --- |
| `ContentEnabled` | `true` | 啟動時放上 RoServer.Content 的 NPC |
| `ContentHotReload` | `false` | 開發用。也可以加參數 `--content-reload` |
| `ContentPath` | `../build/ro_server/bin/RoServer.Content/Debug/net10.0` | 熱重載讀的 DLL 資料夾，預設就是 RoServer.Content 自己的建置輸出 |

正式執行保持 `ContentHotReload: false`，這時用 server 建置時一起編好的 RoServer.Content。

開發流程：

```powershell
cd ro_server
dotnet run --project src/RoServer.Host -- --content-reload
# 改 src/RoServer.Content/ 的程式後，另開一個視窗：
dotnet build src/RoServer.Content
```

`ContentPath` 裡的 DLL 一變動（等 500 ms 讓建置寫完），server 就做以下幾步（`ro_server/src/RoServer.Scripting/ContentHost/PluginHost.cs`）：

1. 把新的 DLL 讀進記憶體，載入新的可卸載 `AssemblyLoadContext`（檔案不會被鎖住，可以繼續建置）。`RoServer.GameApi` 一律用 server 自己的那份，兩邊的型別才對得上。
2. 建立所有模組、做上面的名稱與位置檢查。**有錯就保留原本的內容**，log 印出錯誤，等下一次變動再試。
3. 檢查通過才換掉：正在跟舊 NPC 對話的玩家，對話視窗會關掉（送 `ZC_CLEAR_DIALOG`，等待中的那一步收到 `Cancelled`）；舊 NPC 從地圖消失，事件訂閱和計時器停掉；新 NPC 放上地圖（單位 ID 會換新）；最後卸載舊的 `AssemblyLoadContext`。

刪掉資料夾裡的 DLL，它的 NPC 也會跟著消失。

## 新資料：data/import

`ro_server/data/import/` 對應 rAthena 的 `db/import/`、`conf/import/`、`npc/import/`（`ro_server/src/RoServer.Core/Data/RathenaYaml.cs` 的 `RathenaPaths.Resolve`）。rAthena 的 YAML 在結尾的 `Footer: Imports` 讀入 `db/import/*.yml`，ro_server 在這一步改讀 `data/import/db/*.yml`。

| 資料 | 讀入方式 | 2026-12-11 狀態 |
| --- | --- | --- |
| `item_db`、`mob_db`、`pet_db`、`refine`、`statpoint`、`level_penalty`、`size_fix`、`attr_fix`、`exp_guild`、`guild_skill_tree`、`job_stats`、`quest_db`、`instance_db` | 從 rAthena 的最上層檔案（例如 `db/item_db.yml`）讀，跟著 `Footer: Imports` 讀到 import | 已會讀 import |
| `skill_db`、`skill_tree`、`status` | 原本直接讀 `db/re/*.yml`，漏掉 import；改成讀最上層的 `db/skill_db.yml`、`db/skill_tree.yml`、`db/status.yml`（rAthena 的 `getDefaultLocation` 也是這幾個檔，`upstream/rathena/src/map/skill.cpp:14701`、`upstream/rathena/src/map/status.cpp:15862`） | 已修正 |
| `map_cache.dat`、`const.yml`、`conf/import/*.txt`、`npc/` | 載入程式自己讀 import 路徑 | 已會讀；物品腳本用的常數表現在也讀 `data/import/db/const.yml` |

新增物品就照 rAthena 格式在 `data/import/db/item_db.yml` 加一筆（`Header` 的 `Type: ITEM_DB`、`Version: 3`）。用了 rAthena 已有的 `Id` 會蓋掉原本那筆。注意 client 的 twRO `itemInfo` 沒有新物品的名稱與圖示。

### 戰場名稱跟 rAthena 不同（2026-12-12）

`data/import/db/battleground_db.yml` 是一直保留的覆寫，只改 Id 3 的名稱：

| Id | rAthena `db/battleground_db.yml` | ro_server（跟 twRO 一樣） |
| --- | --- | --- |
| 1 | Tierra Gorge | 不變 |
| 2 | Flavius | 不變 |
| 3 | KVM (Level 80 and up) | **KVM (Above Lv80)** |
| 4、5 | KVM (Level 60~79)、KVM (Level 59 and below | 不變；twRO 清單裡沒有這兩個 |

原因是 twRO client 的戰場視窗用 grf 裡 `data/luafiles514/lua files/entryqueue/entryqueuelist.lub` 的名稱排隊，`CZ_REQ_ENTRY_QUEUE_APPLY` 送的就是這個字串。server 用 `bg_search_name` 找名稱（不分大小寫），找不到就回 result 3（名稱無效）。照 rAthena 原本的名稱，twRO 玩家永遠排不進 KVM。

覆寫只寫 `Id` 和 `Name`。rAthena 對已存在的 Id 只更新有寫的欄位（`upstream/rathena/src/map/battleground.cpp:52-65`），人數、等級、地圖都還是 rAthena 的設定。`ro_server/tests/RoServer.Core.Tests/BattlegroundDbTests.cs` 檢查 twRO 清單的三個名稱都找得到，也確認舊名稱 `KVM (Level 80 and up)` 已經不在。

docker 上的 rAthena 沒有這個覆寫，用我們的 client 連 rAthena 時，KVM 還是會回名稱無效。

## 測試

| 測試 | 位置 | 內容 |
| --- | --- | --- |
| 架構 | `ro_server/tests/RoServer.Architecture.Tests/ContentRules.cs`、`ReferenceRules.cs` | RoServer.Content 只引用 GameApi 和 .NET；型別不露出 Core／Scripting／Host 的型別；每個模組都能被建立 |
| 內容執行期 | `ro_server/tests/RoServer.Scripting.Tests/ContentRuntimeTests.cs` | 點擊走對話 session、事件與計時器的壽命、名稱衝突、重名與位置錯誤、熱重載（檔案監看、關對話、換 NPC、舊 context 被回收、壞 DLL 保留原內容、刪 DLL 移除 NPC） |
| Variables 組 | `ro_server/tests/RoServer.GameApi.Tests/VariablesApiTests.cs`、`PermissionTests.cs` | 前綴對應的範圍、大小寫、數字和文字、陣列、名稱限制、subject 與權限 |
| 整合（真的 socket） | `ro_server/tests/RoServer.Integration.Tests/ContentTests.cs` | 用 client 封包點迎賓員走完整段對話、只給一次物品，下線再上線後仍記得送過；跟 rAthena NPC 同名會被擋；重載時 client 收到 `ZC_CLEAR_DIALOG`、舊 NPC 消失、新 NPC 出現並能對話 |

```powershell
dotnet test ro_server/tests/RoServer.Architecture.Tests --filter "FullyQualifiedName~ContentRules"
dotnet test ro_server/tests/RoServer.Scripting.Tests --filter "FullyQualifiedName~ContentRuntimeTests"
dotnet test ro_server/tests/RoServer.Integration.Tests --filter "FullyQualifiedName~ContentTests"   # 要 Docker
```

## 還沒做的

- 內容 NPC 還沒有 OnTouch 範圍、商店、`OnInit` 之類的事件標籤。
- 熱重載只換 C# 內容；`data/import/` 的 YAML 改了還是要重開 server。
