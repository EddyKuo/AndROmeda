# 225 ro_server 擴充操作手冊（如何新增）

> 依據 commit：`9ad16e0`（分支 `feature/ro-server/m0`）｜日期：2026-12-16
>
> 本手冊整理在 `ro_server/` 新增各類功能的標準步驟。所有路徑皆相對於 repo 根目錄，範例程式碼均取自現行實作並標註來源行號；改動完成後請依第 10 節執行本地閘門。

---

## 1. 新增一個封包處理（收／送）

### 要改哪些檔（有序清單）

1. `protocol/packets.yaml`：宣告封包名稱、Packet ID（以 PACKETVER `20260219` 為準）、方向（`c2s` / `s2c`）、所屬伺服器（`login` / `char` / `map`）、長度（固定長度或 `-1` 變長）與欄位定義。
2. `protocol/packet_lengths_20260219.txt`：確認該 Packet ID 的長度與 `protocol/packets.yaml` 一致（此檔由 `tools/datagen/gen_packet_lengths.py` 自 rAthena 產生，供 `ro_server/src/RoServer.Protocol/PacketLengths.cs` 切 TCP 封包）。
3. 執行 `python tools/datagen/gen_packets.py`：自動更新
   - `ro_server/src/RoServer.Protocol/Generated/Packets.g.cs`（切勿手改）
   - `ro_core/include/ro/packets_gen.hpp`、`ro_core/src/packets_gen.cpp`
   - `protocol/vectors/<PACKET_NAME>.bin` 與 `.json`
4. `ro_server/src/RoServer.Host/Network/MapServer.cs`（或 `Login/`、`Char/` 對應處理檔）：在 `switch (id)` 或 `default:` 區塊的模組派發函式（如 `FamePackets.HandleAsync`、`DialogPackets` 等）加入收包派發；若邏輯屬於特定領域，可新增或擴充 `ro_server/src/RoServer.Host/Network/*Packets.cs`。送包端則在 `RoServer.Core` 或 `RoServer.Host/Network` 透過 `player.Send(new Zc... { ... })` 或 `map.SendArea(...)` 送出。
5. `ro_server/tests/RoServer.Protocol.Tests/` 與 `ro_server/tests/RoServer.Integration.Tests/`：補上封包測試與端對端連線測試。

### 最小範例（取自現有實作並說明）

**1) 定義封包**（取自 `protocol/packets.yaml:6996-7014`）：

```yaml
  - name: CZ_REQ_RANKING
    id: 0x097c
    dir: c2s
    server: map
    length: 4
    source: "upstream/rathena/src/map/packets.hpp:1613-1617"
    fields:
      - {name: type, type: u16}

  - name: ZC_UPDATE_RANKING_POINT
    id: 0x097e
    dir: s2c
    server: map
    length: 12
    source: "upstream/rathena/src/map/packets.hpp:1632-1638"
    fields:
      - {name: type, type: u16}
      - {name: points, type: u32}
      - {name: points_total, type: u32}
```

**2) 收包派發與送包**（取自 `ro_server/src/RoServer.Host/Network/FamePackets.cs:14-51`，由 `ro_server/src/RoServer.Host/Network/MapServer.cs:587` 呼叫）：

```csharp
public static async Task<bool> HandleAsync(GameWorld world, Func<int, Task<string>> loadName, Player p, ushort id, byte[] bytes)
{
    switch (id)
    {
        case CzReqRanking.PacketId:
        {
            var type = CzReqRanking.Decode(bytes).Type;
            var map = p.Map ?? p.PendingMap;
            map?.Actor.Post(() =>
            {
                if (p.Map == map) Core.Social.Fame.RequestRanking(p, world.Data, world.Fame, type);
            });
            return true;
        }
        case CzReqnameBygid2.PacketId:
        {
            var charId = (int)CzReqnameBygid2.Decode(bytes).Cid;
            var name = world.OnlineByChar(charId)?.Character.Name ?? await loadName(charId);
            p.Send(SolvedCharName(charId, name));
            return true;
        }
        default:
            return false;
    }
}
```

說明：
- 所有接觸地圖或玩家狀態的收包邏輯必須用 `map.Actor.Post(...)`（或 `MapServer.cs` 內的 `Post(p, map => ...)`）排進玩家所在 `MapActor` 佇列，避免跨執行緒競爭。
- `PacketLengths.Load`（`ro_server/src/RoServer.Protocol/PacketLengths.cs:42-47`）會讀 `protocol/packet_lengths_20260219.txt`，再疊上 `PacketTable.All`（由 `Packets.g.cs` 產生）。
- 送包只需建構產生的 `IPacket` 物件並呼叫 `p.Send(...)`（另見 `ro_server/src/RoServer.Host/Network/DialogPackets.cs:11-23`）。

**3) 連線整合測試**（取自 `ro_server/tests/RoServer.Integration.Tests/DialogWireTests.cs:35-46`）：

```csharp
var say = ZcSayDialog.Decode(await c.Map.ExpectAsync(ZcSayDialog.PacketId));
Assert.Equal((uint)npc, say.NpcId);
await c.Map.ExpectAsync(ZcWaitDialog.PacketId);
await c.Map.SendAsync(new CzReqNextScript { NpcId = npc });
```

### 如何驗證

```bash
# 1. 檢查 packets.yaml 與產物（C++/C#/vectors）同步
python3 tools/datagen/gen_packets.py --check

# 2. 封包向量與長度表測試（VectorTests.DecodeMatchesVectorAndEncodeRoundTrips / EveryPacketHasAVector、LengthTableTests.TableLengthsMatchTheClientLengthFile）
dotnet test ro_server/tests/RoServer.Protocol.Tests

# 3. 實際 TCP 封包收發整合測試（需 Docker / Testcontainers PostgreSQL）
dotnet test ro_server/tests/RoServer.Integration.Tests --filter "FullyQualifiedName~DialogWireTests"
```

### 常見錯誤

- **直接手改 `Packets.g.cs`**：G0 閘門（`gen_packets.py --check`）會立即失敗。
- **`packets.yaml` 長度與 `packet_lengths_20260219.txt` 不一致**：`RoServer.Protocol.Tests/LengthTableTests.cs:7`（`TableLengthsMatchTheClientLengthFile`）會報錯。
- **在網路執行緒直接修改 `Player`／`MapInstance` 狀態**：未透過 `Post(p, map => ...)` 排進 `MapActor` 會造成資料競爭，且 `p.Map == map` 檢查不可省（防止換圖競態）。
- **重複欄位名稱或變長封包多寫了 length 欄位**：`gen_packets.py` 會拒絕重複欄位；`length: -1` 的封包會自動在 offset 2 寫入 `u16` 長度，不可在 `fields` 重複宣告。

---

## 2. 新增一個腳本指令（rAthena script command 轉接）

### 要改哪些檔（有序清單）

1. 確認指令已存在於 rAthena 上游 `buildin_func[]`（`upstream/rathena/src/map/script.cpp`），因 `ro_server/src/RoServer.Scripting/Rathena/BuildinTable.cs:23-33` 啟動時直接從該檔讀取指令名稱與參數簽章，不需手動複製表格。
2. （若缺少對應的遊戲操作）先依第 3 節在 `RoServer.GameApi` 與 `RoServer.Core/Api` 新增 API 方法，確保指令轉接層只呼叫 Game API（`RoServer.Architecture.Tests/ReferenceRules.cs` 強制規定）。
3. `ro_server/src/RoServer.Scripting/Commands/<CommandName>.cs`：新增一個實作 `IScriptCommand`（`ro_server/src/RoServer.Scripting/ScriptCommand.cs:8-15`）的 `public sealed class`。
   - **自動註冊**：`CommandRegistry.CreateDefault()`（`ro_server/src/RoServer.Scripting/ScriptCommand.cs:32-40`）會自動掃描命名空間 `RoServer.Scripting.Commands` 下所有非抽象、實作 `IScriptCommand` 且具無參數建構子的類別，不需手動改清單。
4. `ro_server/tests/RoServer.Scripting.Tests/<Feature>CommandTests.cs`：使用 `NpcTestApi` 撰寫單元測試。
5. （建議補齊 V3 一致性測試）
   - `ro_server/tests/script_conformance/<command>.txt`：新增測試 NPC，檔頭標註 `//! command:`、`//! forms:`、`//! npc:`、`//! choices:`。
   - `ro_server/tests/script_conformance/scripts_conformance.conf`：加入一行 `npc: npc/custom/conformance/<command>.txt`。
6. 若 `--script-check` 或涵蓋率上升，可檢視是否更新 `ro_server/tools/gate/baseline.json`（透過 `gate.ps1 -UpdateBaseline`）。

### 最小範例（取自現有實作並說明）

**1) 指令轉接**（取自 `ro_server/src/RoServer.Scripting/Commands/Addfame.cs:1-20`）：

```csharp
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>addfame(&lt;amount&gt;{,&lt;char id&gt;}): adds fame points; fails for a class without a fame list.</summary>
public sealed class Addfame : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["addfame"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        if (!st.Vm.CharId2Sd(st, 3, "buildin_addfame", out var cid)) return false;
        return h.Api!.Player.AddFame(new CallContext(Caller.Npc(st.Oid), cid), st.GetNum(2)).Ok;
    }
}
```

參數讀取說明：
- rAthena 腳本堆疊參數索引從 `2` 起算（`st.GetNum(2)`、`st.GetStr(2)`、`st.HasData(3)`）。
- 選擇性 `<char id>` 參數可透過 `st.Vm.CharId2Sd(st, argIndex, "buildin_xxx", out var cid)` 取得（無傳入時自動回退為附加玩家 `st.Rid`）。
- 需要透過 `CommandApi` 取得 `IGameApi` 與 `CallContext` 的另一種寫法見 `ro_server/src/RoServer.Scripting/Commands/Percentheal.cs:13-22`。

**2) 單元測試**（取自 `ro_server/tests/RoServer.Scripting.Tests/FameCommandTests.cs:10-40`）：

```csharp
var t = new NpcTestApi();
t.Player.Handlers["AddFame"] = a => ApiResult.Success;
t.Click("""
    {
        addfame 25;
        end;
    }
    """);
var add = t.Player.Calls.First(c => c.Method == "AddFame").Args;
var ctx = (CallContext)add[0]!;
Assert.Equal((CallerKind.NpcScript, NpcTestApi.CharId, 25), (ctx.Caller.Kind, ctx.Subject, (int)add[1]!));
```

**3) `script_conformance` 測試 NPC**（取自 `ro_server/tests/script_conformance/getitem.txt:1-14`）：

```text
//! command: getitem, countitem
//! forms: getitem <id>,<amount> twice; countitem(<id>)
//! npc: c_getitem
//! choices: 
prontera,154,196,4	script	c_getitem	86,{
	mes "[c_getitem]";
	getitem 501,3;
	mes "red potion " + countitem(501);
	close;
}
```

### 對 `--script-check` 涵蓋數的影響

`ScriptCheck.Report`（`ro_server/src/RoServer.Scripting/ScriptCheck.cs:95`）會比對所有載入的 NPC 腳本呼叫到的指令與 `CommandRegistry.CreateDefault()`：
- 新增轉接後，`commandsAdapted` 會增加；若該指令先前為未轉接且被 NPC 使用，則 `commandsUsedAdapted` 上升、`commandsUsedNotAdapted` 與 `npcsDisabled` 下降。
- G-S1 閘門規定 `commandsUsedNotAdapted` 與 `npcsDisabled` **只能降不能升**（對照 `ro_server/tools/gate/baseline.json:3-20`，目前皆為 `0`）。
- G-S4 閘門（`ro_server/tools/gate/gs4_coverage.py`）會統計單元測試與 `script_conformance` 的涵蓋率，同樣只能升不能降。

### 如何驗證

```bash
# 1. 執行腳本單元測試
dotnet test ro_server/tests/RoServer.Scripting.Tests --filter "FullyQualifiedName~FameCommandTests"

# 2. 執行 --script-check（G-S1）
dotnet run --project ro_server/src/RoServer.Host -- --script-check --script-mode strict

# 3. 執行 G-S3 一致性測試（單一 NPC，需 Docker）
python3 ro_server/tools/RoServer.Diff/conformance.py --only getitem
```

### 常見錯誤

- **命名空間寫錯**：類別未放在 `RoServer.Scripting.Commands` 或未設為 `public` / 非 `abstract`，`CommandRegistry.CreateDefault()` 會掃描不到。
- **`Names` 大小寫不符**：`CommandRegistry` 使用 `StringComparer.Ordinal`（`ScriptCommand.cs:20`），名稱須與 rAthena `BUILDIN_DEF` 完全一致。
- **在 `RoServer.Scripting` 直接引用 `RoServer.Core`**：違反 F1 架構邊界，`RoServer.Architecture.Tests/ReferenceRules.cs` 會失敗；所有遊戲狀態讀寫必須走 `IGameApi`。
- **回傳 `false` 導致腳本中斷**：`Run` 回傳 `false` 代表 `SCRIPT_CMD_FAILURE`，請對照 rAthena 原始 `BUILDIN_FUNC` 確認失敗時應回 `SCRIPT_CMD_SUCCESS` 還是 `SCRIPT_CMD_FAILURE`。

---

## 3. 新增一個 GameApi 方法

### 要改哪些檔（有序清單）

1. `ro_server/src/RoServer.GameApi/Operations.cs`（或所屬子檔，如 `QuestsStorage.cs`、`Skills.cs`、`Social.cs`、`ItemUi.cs` 等）：在對應介面（例如 `IPlayerApi`）新增方法簽章，參數與回傳值必須是純值型別／record，回傳 `ApiResult` 或 `ApiResult<T>`（不使用例外表達遊戲規則失敗）。
2. `ro_server/src/RoServer.GameApi/ApiCore.cs`：將 `ApiVersion.Minor` 加 1（破壞性變更或移除才升 `Major`）。
3. `ro_server/src/RoServer.GameApi/Permissions.cs`：在 `Rules` 字典註冊 `"Group.Operation"` 的權限判斷（例如 `ScriptGmOrControl` 或 `_ => true`）；**未列出的操作預設只允許 `CallerKind.System`**。
4. `ro_server/src/RoServer.Core/Api/<Group>ApiService.cs`：在該群組的服務類別（例如 `PlayerApiService`，繼承 `ApiServiceBase`）實作該方法，依序檢查權限（`Denied(ctx, "Group.Operation")`）、目標玩家（`Subject(ctx)`）並透過 `OnMapSync`／`OnMapAsync` 排進目標所在的 `MapActor` 佇列。
5. `ro_server/tests/RoServer.GameApi.Tests/api-surface.txt`：以 `RO_UPDATE_API_SNAPSHOT=1` 執行 `SnapshotTests` 更新公開介面快照。`PermissionSyncTests` 會檢查第 3 步的權限名稱和第 4 步 `Denied` 用的名稱都對得上這個操作，名稱打錯或漏註冊都會失敗。
6. `ro_server/tests/RoServer.GameApi.Tests/<Feature>ApiTests.cs`：撰寫功能、邊界條件與權限拒絕（`ResultCode.NotPermitted`）測試。

### 最小範例（取自現有實作並說明）

**1) 介面宣告**（`ro_server/src/RoServer.GameApi/Operations.cs:140`）：

```csharp
ApiResult AddFame(CallContext ctx, int count);
```

**2) 權限表**（`ro_server/src/RoServer.GameApi/Permissions.cs:57`）：

```csharp
["Player.AddFame"] = ScriptGmOrControl,
```

**3) Core 實作**（`ro_server/src/RoServer.Core/Api/PlayerApiService.cs:320-326`）：

```csharp
internal sealed partial class PlayerApiService : ApiServiceBase, IPlayerApi
{
    public ApiResult AddFame(CallContext ctx, int count)
    {
        if (Denied(ctx, "Player.AddFame")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        // pc_addfame returns false (and logs a warning) for a class without a fame list
        return OnMapSync(p, () => Fame.AddFame(p, _world.Data, count) ? ApiResult.Success : ResultCode.Unavailable);
    }
}
```

**4) 測試**（`ro_server/tests/RoServer.GameApi.Tests/FameApiTests.cs:10-42`）：

```csharp
using var w = new TestWorld();
var smith = w.AddPlayer("FameSmith");
smith.Character.Class = JobBlacksmith;
var ctx = TestWorld.Npc(smith);

Assert.True(w.Api.Player.AddFame(ctx, 25).Ok);
Assert.Equal(ResultCode.NotPermitted,
    w.Api.Player.AddFame(new CallContext(Caller.McpTool(McpLevel.Observe), smith.CharId), 10).Code);
```

### 如何驗證

```bash
# 1. 更新 API 表面快照（在修改 ApiVersion.Minor 之後執行）
RO_UPDATE_API_SNAPSHOT=1 dotnet test ro_server/tests/RoServer.GameApi.Tests --filter "FullyQualifiedName~SnapshotTests"

# 2. 執行完整 GameApi 測試（含 SnapshotTests、PermissionTests、ContractTests、SerializationTests）
dotnet test ro_server/tests/RoServer.GameApi.Tests
```

### 常見錯誤

- **忘記升 `ApiVersion.Minor` 或未更新 `api-surface.txt`**：`SnapshotTests.PublicSurfaceMatchesTheSnapshot`（`ro_server/tests/RoServer.GameApi.Tests/SnapshotTests.cs:40-56`）與 G2-API 閘門會直接失敗。
- **忘記在 `Permissions.cs` 註冊規則**：未列入 `Rules` 的操作只有 `Caller.System` 能呼叫，NPC 腳本、C# NPC、GM 與 MCP 呼叫都會收到 `ResultCode.NotPermitted`。
- **未透過 `OnMapSync` / `OnMapAsync` 存取玩家狀態**：違反執行緒模型（P3），可能導致 `ThreadingTests` 或執行期競態失敗。
- **在 `RoServer.GameApi` 暴露 `Core` 型別或不可 JSON 序列化的型別**：會違反 `ContractTests`／`SerializationTests` 與 `RoServer.Architecture.Tests`。

---

## 4. 新增一個 C# NPC（`RoServer.Content`）

寫法、`Talk` 操作、熱重載和測試指令都在 [232 C# NPC 操作參考](../23-story/232-content-npc-howto.md)。要做一段完整的任務，從 [231 新增劇情流程](../23-story/231-adding-story-quests.md) 開始。

---

## 4A. 寫一個 L2 外掛（`plugins/<id>/`）

2026-12-18（Wave 3，Game API 0.46）起，`RoServer.Content` 以外的玩法可以寫成獨立的外掛 DLL，放在 `ro_server/plugins/<id>/`，伺服器啟動時載入，不必改 server 的程式。外掛除了 C# NPC 能做的事（NPC、事件、計時器），還能加 `@`／`#` 指令、接管道具使用、包住技能效果、收到單位進出地圖的通知、跑背景工作，並讀自己的 `config.json`。設計見 `docs/9-archive/91-plans/917-plugin-platform-architecture.md` §10；0.55 起加了權限宣告、`plugin.Store` 和不重啟換外掛的指令，見同一份文件 §11。

### 要改哪些檔（有序清單）

1. 新增一個類別庫專案（放在 repo 外或自己的目錄），**只參考 `RoServer.GameApi`**。外掛 DLL 參考到其他 `RoServer.*` 組件時，載入會被拒絕。
2. 寫一個 `public sealed class`，實作 `IRoPlugin`（`ro_server/src/RoServer.GameApi/Plugins.cs`），要有無參數建構子；`Meta.Id` 在所有已載入的外掛中不能重複。
3. 在 `Load(IPluginContext plugin)` 裡**只做宣告**；真正改遊戲狀態的是各個 handler，而且一律透過 `plugin.Api`。
4. 建置後把 DLL（和它自己的相依 DLL）複製到 `ro_server/plugins/<id>/`，需要設定就放一個 `config.json`。`plugins/` 不進 git。

### 最小範例（取自現有實作並說明）

取自 `ro_server/tests/RoServer.SamplePlugin/SamplePlugin.cs`（測試用外掛，節錄）：

```csharp
public sealed class SamplePlugin : IRoPlugin
{
    public PluginMetadata Meta { get; } = new("sample", new Version(1, 0, 0), "plugin host test plugin");

    public void Load(IPluginContext plugin)
    {
        var greeting = plugin.Config.TryGetValue("Greeting", out var g) ? g : "pong";
        plugin.Command(new CommandSpec("sampleping", [99], "answers the configured greeting"),
            cmd => ValueTask.FromResult(CommandResult.Done(greeting)));
        plugin.HookItemUse(501, _ => true);                      // 接管紅色藥水的腳本部分
        plugin.HookSkill(28, new SkillHook(After: _ => { }));    // AL_HEAL 效果之後
        plugin.OnMapUnit(e => { }, null);                        // 單位進入地圖
        plugin.Background(async stop => await Task.Delay(Timeout.Infinite, stop));
    }

    public void Unload() { }
}
```

說明：
- **指令**：名稱只能用英數字和 `_`，不能和 rAthena 的指令或 `conf/atcommands.yml` 的別名同名，也不能和其他外掛重複。誰能用：`groups.yml` 有 `all_commands` 的群組，加上 `CommandSpec.DefaultGroups`（`#` 版是 `CharGroups`，預設沒有）列的群組 Id。要改群組寫在外掛的 `config.json`：`"CommandGroups": {"sampleping": [2, 99]}`、`"CharCommandGroups": {...}`。`groups.yml` 的 `Commands` 清單寫不進外掛指令：rAthena 的 `parseCommands` 遇到不存在的指令名會整筆群組略過（`pc_groups.cpp:32-41`），外掛又是在 `groups.yml` 之後才載入。沒權限的玩家打出來會當一般聊天，和內建指令一樣。指令也能從 MCP `gm_command` 和腳本 `atcommand` 呼叫。
- **道具 Hook**：在 `pc_useitem` 跑道具腳本的位置呼叫，檢查、回應封包、扣道具都已經做完；回傳 `true` 表示外掛處理掉了（不跑腳本），`false` 照常跑腳本。在玩家所在地圖的 actor 上執行，不要在裡面等別張地圖。
- **技能 Hook**：包住技能的效果（`castend_nodamage_id`／`damage_id`／`pos2`）。`Before` 回傳 `true` 會略過內建效果，`After` 在效果之後執行。技能的檢查、詠唱時間、消耗照內建類別。`TrapTargetSkill`（例如 `HT_REMOVETRAP`）不能掛，因為核心會檢查它的類別。
- **同一個道具 Id、技能 Id、指令名只能被一個外掛拿走**，衝突時後載入的那個整個被拒絕，先載入的照常運作。
- **卸載**：`UnloadPlugin`／熱重載時，對話先關、NPC、指令、Hook、事件、計時器先拿掉，再等還在跑的指令、背景工作和 Hook 呼叫結束（最多 `StopWait`，預設 5 秒），最後呼叫 `Unload()` 並卸載組件。背景工作要看 `stop` token。
- **熱重載（開發用）**：`conf/ro_server.json` 的 `"Plugins": {"HotReload": true}`，或啟動時帶 `--content-reload`。外掛資料夾裡任何檔案（含 `config.json`）變動後約 500 ms 重新載入那一個外掛；新版本有錯就保留舊版本，DLL 刪掉就卸載。
- **權限宣告（Game API 0.55）**：外掛呼叫 Game API 時是 `CallerKind.Plugin`，只能用宣告過的區域，而且只能做 C# 內容可以做的事；指令另外也可以做打指令的 GM 能做的事。在 `Meta` 寫 `new PluginMetadata("sample", ...) { Permissions = ["Player.Get", "Inventory"] }`，每一項是 `"*"`、群組（`"Player"` 或 `"Player.*"`）或單一操作（`"Player.Get"`），名稱照 `Permissions.cs` 的規則表。伺服器管理者可以在 `config.json` 寫 `"Permissions": [...]` 整個取代。沒宣告的操作回 `NotPermitted`，寫錯的宣告讓外掛載入失敗。`Dialog` 不用宣告。自己 `new CallContext(Caller.System)` 沒有用，host 會換成外掛的呼叫者；要對某個角色做事，用 handler 給的 `Context`，或 `new CallContext(cmd.Context.Caller, charId)`。
- **儲存（`plugin.Store`，0.55）**：`await plugin.Store.SetAsync(PluginStoreScope.Character, charId, "quest", json)`，範圍有 `Server`（`owner` 填 0）、`Account`、`Character`。值是 JSON 字串（最多 65,536 bytes），讀回來是原文。值存在伺服器的 `plugin_kv` 表，熱重載、卸載後再載入都還在；刪角色會一起刪掉該角色的值，卸載外掛不會刪。要存遊戲變數（腳本也看得到的）照舊用 `plugin.Api.Variables`。
- **不重啟換外掛（0.55）**：把新的 DLL 複製進 `plugins/<id>/` 後，GM 打 `@reloadplugin <id>`（`@plugins` 列出、`@loadplugin` 載入新資料夾、`@unloadplugin` 卸載），或用 MCP Admin 的 `plugin_reload` 等工具。誰能用 GM 指令看 `groups.yml`：有 `all_commands` 的群組，或在 `Commands` 寫上 `reloadplugin: true` 等名稱。新版本有錯時保留舊版本，錯誤訊息回給打指令的人。

### 如何驗證

```bash
# 1. 外掛宿主：衝突、回滾、卸載等待、WeakReference 卸載、熱重載
dotnet test ro_server/tests/RoServer.Scripting.Tests --filter "FullyQualifiedName~PluginHostTests"

# 2. 在伺服器上：聊天指令與 groups.yml、道具 Hook、技能 Hook、進出地圖、L1 模組載入（需 Docker）
dotnet test ro_server/tests/RoServer.Integration.Tests --filter "FullyQualifiedName~PluginPlatformTests|FullyQualifiedName~ModuleLoaderTests"

# 3. 指令表與 groups.yml
dotnet test ro_server/tests/RoServer.Core.Tests --filter "FullyQualifiedName~PluginCommandTableTests|FullyQualifiedName~PluginAdminCommandNameTests"

# 4. 權限宣告、plugin.Store、重載指令與 MCP 工具（後兩項需 Docker）
dotnet test ro_server/tests/RoServer.GameApi.Tests --filter "FullyQualifiedName~PluginPermissionTests"
dotnet test ro_server/tests/RoServer.Scripting.Tests --filter "FullyQualifiedName~PluginPermissionStoreTests"
dotnet test ro_server/tests/RoServer.Integration.Tests --filter "FullyQualifiedName~PluginAdminTests"
```

### 常見錯誤

- **在 `Load` 裡呼叫 `plugin.Api` 改遊戲狀態**：`Load` 時外掛還沒啟用，衝突檢查失敗時整批宣告會丟掉。
- **把型別塞進靜態集合或長壽物件**：卸載後組件收不掉（`UnloadedContext(id).IsAlive` 一直是 true）。
- **在 Hook 裡做耗時工作**：Hook 跑在地圖 actor 上，會拖慢整張地圖；耗時工作放 `Background` 或指令 handler。
- **以為 `config.json` 只在啟動時讀**：開了熱重載時，改 `config.json` 也會重新載入外掛。
- **忘了宣告權限**：呼叫回 `NotPermitted`，不會丟例外。先在 `Meta.Permissions` 列出用到的群組或操作。
- **在 `Store` 存大型或非 JSON 的資料**：超過 65,536 bytes 或不是 JSON 會丟 `ArgumentException`。

---

## 5. 新增一個 GM 指令

### 要改哪些檔（有序清單）

1. （若缺少對應的 Game API）先依第 3 節在 `RoServer.GameApi` 與 `RoServer.Core/Api` 新增方法，並在 `Permissions.cs` 確認允許 `CallerKind.Gm`（通常為 `ScriptGmOrControl` 或檢查 `GmLevel >= 10`）。
2. `ro_server/src/RoServer.Host/Gm/GmCommands.<Feature>.cs`（或直接加在 `GmCommands.cs`）：在 `public sealed partial class GmCommands` 新增處理方法，參數解析可用 `Scan.Sscanf`（`ro_server/src/RoServer.Host/Gm/Scan.cs`），回覆文字透過 `M(msgId)` / `F(msgId, ...)` 讀取 `conf/msg_conf/map_msg.conf`。
3. `ro_server/src/RoServer.Host/Gm/GmCommands.cs`：在 `RunCoreAsync` 的 `switch (command)`（`GmCommands.cs:73` 起）加入指令名稱與別名（小寫，對應 `upstream/rathena/conf/atcommands.yml`）。
4. `ro_server/tests/RoServer.Integration.Tests/Gm<Feature>CommandTests.cs`：以 `f.Server.Gm.RunAsync(Caller.Gm(1, 99), charId, "@...")` 撰寫測試，驗證正常路徑、用法提示與失敗訊息。

### 最小範例（取自現有實作並說明）

**1) 指令派發**（`ro_server/src/RoServer.Host/Gm/GmCommands.cs:270`）：

```csharp
case "addfame" or "famepoint" or "famepoints": return AddFame(ctx, message);
```

**2) 指令實作**（`ro_server/src/RoServer.Host/Gm/GmCommands.Fame.cs:7-26`）：

```csharp
public sealed partial class GmCommands
{
    private Result AddFame(CallContext ctx, string message)
    {
        if (Scan.Sscanf(message, "%11d", out var v) < 1 || Scan.Int(v, 0) == 0)
            return new(false, F(1516, _typed)); // Usage: %s <fame points>.
        var famepoint = Scan.Int(v, 0);
        var r = api.Player.AddFame(ctx, famepoint);
        if (r.Code == ResultCode.Unavailable)
        {
            var job = api.Player.Get(ctx, ctx.Subject) is { Ok: true, Value: { } p } && api.Unit.JobName(ctx, p.Class) is { Ok: true, Value: { } n }
                ? n.ToString() : "";
            return new(false, F(1517, job)); // Cannot add fame to class '%s'.
        }
        if (!r.Ok) return Failed(new(r.Code));
        var name = api.Player.Get(ctx, ctx.Subject) is { Ok: true, Value: { } me } ? me.Name : "";
        return new(true, F(1518, famepoint, name)); // %d points were added to '%s'.
    }
}
```

**3) 整合測試**（`ro_server/tests/RoServer.Integration.Tests/GmFameCommandTests.cs:27-37`）：

```csharp
Assert.Equal("Usage: @addfame <fame points>.\n@addfame failed.", (await Gm(cid, "@addfame")).Message);
Assert.True((await Gm(cid, "@jobchange 10")).Ok); // Blacksmith
var r = await Gm(cid, "@addfame 10");
Assert.True(r.Ok);
Assert.Equal($"10 points were added to '{name}'.", r.Message);
```

說明：
- `GmCommands` 只透過 `IGameApi` 操作遊戲狀態，聊天室輸入 `@cmd` / `#cmd` 與 MCP `gm_command` 共用同一支解析器與同一套 `Permissions.cs` 權限檢查。
- 失敗時 `RunAsync`（`GmCommands.cs:57`）會自動附加 msg 154（`"%s failed."`），實作方法內不需自己再補一次。

### 如何驗證

```bash
dotnet test ro_server/tests/RoServer.Integration.Tests --filter "FullyQualifiedName~GmFameCommandTests"
```

### 常見錯誤

- **在實作中手寫 `"@xxx failed."`**：`RunAsync` 已統一附加 msg 154，手寫會出現兩行失敗訊息。
- **硬寫英文提示而非使用 `M(id)`／`F(id, ...)`**：會偏離 `conf/msg_conf/map_msg.conf`，與 rAthena 回覆不一致。
- **忘記處理 `#command <char name>`（charcommand）**：`RunAsync` 會先呼叫 `CharCommandAsync` 找出目標角色並替換 `callerCharId`，因此實作內應以 `ctx.Subject` 為準，不要假設一定是發話者自己。

---

## 6. 新增一個技能、一種狀態或一項物品 bonus

### 查表資料來源（rAthena YAML）

`ro_server` 不複製靜態資料，而是於啟動時直接解析 rAthena 上游 YAML（含 `Footer: Imports` 對應到 `ro_server/data/import/db/`）：

| 類別 | rAthena YAML 來源 | ro_server 載入器 |
| --- | --- | --- |
| 技能資料 | `db/skill_db.yml`（匯入 `db/re/skill_db.yml`、`db/import/skill_db.yml`） | `ro_server/src/RoServer.Core/Data/SkillDb.cs` |
| 技能樹 | `db/skill_tree.yml` | `ro_server/src/RoServer.Core/Data/SkillTreeDb.cs` |
| 狀態資料 | `db/status.yml`（匯入 `db/re/status.yml`、`db/import/status.yml`） | `ro_server/src/RoServer.Core/Data/StatusDb.cs` |
| 物品與 Script | `db/item_db.yml`（`db/re/item_db_*.yml`、`db/import/item_db.yml`） | `ro_server/src/RoServer.Core/Data/ItemDb.cs` |

### 要改哪些檔（有序清單）

#### A. 新增一個技能（`RoServer.Core/Skills`）

1. `ro_server/src/RoServer.Core/Skills/SkillIds.cs`（若該 `SKILL_*` 常數尚未定義）：對照 `upstream/rathena/src/map/skill.hpp` 加入常數。
2. `ro_server/src/RoServer.Core/Skills/<Job>Skills.cs`：新增繼承 `SkillImpl`（或 `WeaponSkillImpl`、`SplashSkillImpl`、`StatusSkillImpl`）的技能類別，並在該職業的 `Register(Action<SkillImpl> add)` 加入 `add(new ...())`；若為地面技能，另在 `ro_server/src/RoServer.Core/Skills/SkillUnits.cs` 處理 `UNT_*` 單位行為。
3. `ro_server/src/RoServer.Core/Skills/SkillImpl.cs`：若是全新職業檔案，在 `SkillImpls` 靜態建構子（`SkillImpl.cs:157-219`）呼叫 `<Job>Skills.Register(Add);`。
4. `ro_server/tests/RoServer.Core.Tests/<Job>SkillTests.cs`：補上單元測試。
5. `docs/4-status/42-coverage/423-server-skills-coverage.md`（若為地面技能另更新 `docs/4-status/42-coverage/424-server-skill-units-coverage.md`）：依實作補記涵蓋範圍與對應 rAthena 行號。

#### B. 新增一種狀態（`RoServer.Core/Status`）

1. `ro_server/src/RoServer.Core/Status/StatusChange.cs`：若需在程式指名該狀態，於 `Sc`（`StatusChange.cs:29-42`）或該職業檔案加入對應 `status.hpp` 的 `SC_*` 數值；並在 `StatusChange` 處理起始 `val1..val4` 計算、計時器週期效果或結束清理（若 YAML 的 `Icon`/`States`/`Flags`/`Fail` 已足夠，不需額外硬寫）。
2. `ro_server/src/RoServer.Core/Status/StatusChangeCalc.cs`：若狀態影響能力值（STR..LUK、DEF、MDEF、HIT、FLEE、移速、ASPD、屬性等），在對應計算函式（如 `Stats`、`StatusChangeCalc.cs:22-69`）掛入效果。
3. `ro_server/tests/RoServer.Core.Tests/`：撰寫狀態啟動、數值套用、到期／解除與登出保存（`ScData`）測試。

#### C. 新增一項物品 bonus（`RoServer.Core/Status/BonusPort.cs`）

1. `ro_server/src/RoServer.Core/Status/BonusPort.cs`：
   - 於 `SpType`（`BonusPort.cs:25-80` 起）確認有對應 `SP_*` 常數（對照 `upstream/rathena/src/map/map.hpp`）。
   - 於 `pc_bonus`～`pc_bonus5` 對應的 `switch` 寫入欄位。欄位本身宣告在 `ro_server/src/RoServer.Core/Data/BonusState.cs` 的 `BonusState`（2026-12-18 從 `BonusPort.cs` 移出，讓 `Core/Data` 不必參考 `Status`）；新欄位加在那裡。
2. 實際讀取端（例如 `StatusCalcPort.cs`、`Battle/WeaponAttack.cs`、`Battle/MagicCardFix.cs`、`Skills/SkillItemBonus.cs`、`Skills/ItemAutoEffects.cs`）：讀取該欄位並套入公式。
3. `ro_server/tests/RoServer.Core.Tests/ItemBonusTests.cs`（或 `ItemBonusReadTests.cs`）：補上該 bonus 的效果測試。
4. 執行 `python3 ro_server/tools/gate/bonus_coverage.py`（或跑 G-S4 閘門）：自動重新產生 `docs/4-status/42-coverage/425-server-item-bonus-coverage.md`（**不要手改此表**）。

### 最小範例（取自現有實作並說明）

**1) 技能實作**（取自 `ro_server/src/RoServer.Core/Skills/ArcherSkills.cs:12-56`）：

```csharp
public static class ArcherSkills
{
    public static void Register(Action<SkillImpl> add)
    {
        add(new Concentration());
        add(new DoubleStrafe());
        add(new ArrowShower());
    }

    public sealed class DoubleStrafe() : WeaponSkillImpl(SkillIds.AC_DOUBLE)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) =>
            ratio += 10 * (lv - 1);
    }
}
```

**2) 狀態能力值掛鉤**（取自 `ro_server/src/RoServer.Core/Status/StatusChangeCalc.cs:25-39`）：

```csharp
if (sc.Get(Sc.Blessing) is { } bless)
{
    if (bless.Val2 != 0) { s.Str += bless.Val2; s.Int += bless.Val2; s.Dex += bless.Val2; }
    else { s.Str -= s.Str / 2; s.Int -= s.Int / 2; s.Dex -= s.Dex / 2; }
}
if (sc.Get(Sc.IncreaseAgi) is { } inc) s.Agi += inc.Val2;
```

### 如何驗證

```bash
# 1. 技能／狀態／物品加成單元測試
dotnet test ro_server/tests/RoServer.Core.Tests --filter "FullyQualifiedName~BonusCoverageTests|FullyQualifiedName~ItemBonusTests|FullyQualifiedName~ClassicGapSkillTests"

# 2. 更新並檢查物品加成涵蓋表（G-S4 也會執行）
python3 ro_server/tools/gate/bonus_coverage.py

# 3. 檢查地面技能單元涵蓋率（若動到 SkillUnits.cs）
python3 ro_server/tools/gate/unit_coverage.py
```

### 常見錯誤

- **手改 `docs/4-status/42-coverage/425-server-item-bonus-coverage.md`**：該檔由 `ro_server/tools/gate/bonus_coverage.py` 自動產生，下次跑 G-S4 會被覆寫；且若只把 bonus 寫進 `BonusPort.cs` 卻沒有在其他檔案讀取，會被判為 `unread`，無法提升 `read` 數。
- **忘記在 `SkillImpls` 靜態建構子註冊**：新建的 `<Job>Skills.cs` 若沒在 `SkillImpl.cs:157-219` 呼叫 `Register(Add)`，施放時不會執行覆寫邏輯。
- **把 `SC_*` 或 `SKILL_*` 編號抄錯**：應一律核對 `upstream/rathena/src/map/status.hpp` 與 `skill.hpp`。
- **忽略狀態登出持久化規則**：`ScData.Capture`（`ro_server/src/RoServer.Core/Status/ScData.cs:37-64`）會依 `db/status.yml` 的 `NoSave`、`NoSaveInfinite`、`Debuff` 旗標決定是否存檔，請勿繞過 `StatusDb`。

---

## 7. 新增一筆 DB 遷移與 Persistence 讀寫

### 要改哪些檔（有序清單）

1. `ro_server/db/migrations/<NNNN>_<name>.sql`：以遞增的四位數編號（目前最新為 `0020_barter.sql`，下一筆為 `0021_...sql`）建立新的 PostgreSQL DDL 腳本。
   - **硬規則：已套用的遷移檔不可修改**。`Db.Migrate()`（`ro_server/src/RoServer.Host/Persistence/Db.cs:42-53`）透過 DbUp 記錄已執行檔名，修改舊檔不會在既有資料庫重跑，且會造成新舊環境 schema 分歧；需要修改欄位一律新增下一號遷移檔。
   - `ro_server/src/RoServer.Host/RoServer.Host.csproj:24` 使用 `<EmbeddedResource Include="../../db/migrations/*.sql" LinkBase="Migrations" />`，新檔會自動內嵌，不需手改 `.csproj`。
2. （若 `Core` 需要呼叫儲存層）在 `ro_server/src/RoServer.Core/` 定義儲存介面（例如 `IBarterStore`），維持 `Core` 不依賴 PostgreSQL／Dapper 的架構邊界。
3. `ro_server/src/RoServer.Host/Persistence/<Feature>Store.cs`：使用 `Db`（Npgsql + Dapper，已開啟 `DefaultTypeMap.MatchNamesWithUnderscores = true`，見 `Db.cs:15`）實作讀寫。
4. `ro_server/src/RoServer.Host/GameServer.cs`（或 `PlayerStore.cs`、`SaveSnapshot.cs`）：將新 Store 接進啟動載入、批次存檔或對應服務。
5. `ro_server/tests/RoServer.Integration.Tests/PersistenceTests.cs`（或專屬整合測試檔）：用 Testcontainers PostgreSQL 驗證遷移套用、存檔與重啟回讀。

### 最小範例（取自現有實作並說明）

**1) 遷移腳本**（`ro_server/db/migrations/0020_barter.sql:1-12`）：

```sql
CREATE TABLE barter (
    name   varchar(50) NOT NULL,
    "index" integer    NOT NULL,
    amount integer     NOT NULL,
    PRIMARY KEY (name, "index")
);
```

**2) Persistence Store**（`ro_server/src/RoServer.Host/Persistence/NpcBarterStore.cs:10-33`）：

```csharp
public sealed class NpcBarterStore(Db db) : IBarterStore
{
    public async Task<IReadOnlyList<BarterStockRow>> LoadAllAsync()
    {
        await using var c = await db.OpenAsync();
        var rows = await c.QueryAsync<(string Name, int Index, int Amount)>(
            "SELECT name, \"index\", amount FROM barter ORDER BY name, \"index\"");
        return [.. rows.Select(r => new BarterStockRow(r.Name, r.Index, r.Amount))];
    }

    public async Task SaveAsync(BarterStockRow row)
    {
        await using var c = await db.OpenAsync();
        await c.ExecuteAsync(
            "INSERT INTO barter (name, \"index\", amount) VALUES (@name, @index, @amount) " +
            "ON CONFLICT (name, \"index\") DO UPDATE SET amount = EXCLUDED.amount",
            new { name = row.Name, index = row.Index, amount = row.Amount });
    }
}
```

### 如何驗證

```bash
# 需 Docker（Testcontainers 自動建立乾淨 PostgreSQL 並執行全部 migrations）
dotnet test ro_server/tests/RoServer.Integration.Tests --filter "FullyQualifiedName~PersistenceTests|FullyQualifiedName~BarterWireTests"
```

### 常見錯誤

- **修改已提交或已套用的舊 `.sql` 遷移檔**：既有資料庫（含本機開發與測試庫）不會重跑舊遷移，導致 SQL 查詢找不到欄位。
- **使用 MySQL 語法而非 PostgreSQL 語法**：rAthena 上游為 MySQL（如 `UNSIGNED`、`REPLACE INTO`、反引號 `` `index` ``）；PostgreSQL 須改用 `ON CONFLICT ... DO UPDATE`、雙引號 `"index"` 與標準整數型別。
- **把連線字串或密碼寫死在程式中**：SEC 閘門（`secret_scan.py`）會擋下未審核的硬編碼憑證。
- **在 `MapActor` 執行緒上同步阻塞 DB I/O**：DB 讀寫應為 `async` 並在背景／非同步流程執行，避免拉高 `map_loop` p95 延遲（G6 閘門）。

---

## 8. 新增一個 MCP 工具（`RoServer.Host/Mcp`）

### 要改哪些檔（有序清單）

1. （若為查詢／控制類工具且缺少 Game API）先依第 3 節在 `RoServer.GameApi` 與 `Permissions.cs` 新增對應操作與權限（`McpLevel.Observe` / `Control` / `Admin`）。
2. `ro_server/src/RoServer.Host/Mcp/McpTools.cs`：在 `McpTools` 實作純邏輯方法，回傳 `ToolResult`（或 `Task<ToolResult>`）。
   - 一般查詢／控制工具透過 `Ctx(level, subject)`（`Caller.McpTool(level)`）呼叫 `api.*`，由 `Permissions.cs` 統一把關。
   - 僅測試資料庫或底層診斷工具（如 `db_*`、`gc_heap(collect: true)`、`clock`）才直接檢查 `level < McpLevel.Admin` 並確認設定開關（如 `db is null` 回傳 `NotPermitted`）。
3. `ro_server/src/RoServer.Host/Mcp/McpToolSet.cs`：在 `[McpServerToolType] public sealed class McpToolSet` 新增對應方法，加上 `[McpServerTool(Name = "snake_case_name", ReadOnly = true | Destructive = true)]` 與 `[Description("...")]`，以 `J(tools.YourMethod(Level, ...))` 包成 JSON 回傳。
4. （若工具需要新相依物件）於 `ro_server/src/RoServer.Host/GameServer.cs` 建構 `McpTools` 時注入參數。
5. `ro_server/tests/RoServer.Integration.Tests/McpTests.cs`（或 `McpTraceTests.cs`）：補上直接呼叫 `McpTools` 的權限與功能測試。

### 最小範例（取自現有實作並說明）

**1) 工具邏輯**（`ro_server/src/RoServer.Host/Mcp/McpTools.cs:54-57, 104-110`）：

```csharp
public ToolResult ServerInfo(McpLevel level) => ToolResult.Of(api.World.Info(Ctx(level)));

public ToolResult GetPlayer(McpLevel level, string player)
{
    var p = Find(level, player);
    return p.Ok ? ToolResult.Of(api.Player.GetDetail(Ctx(level), p.Value!.CharId)) : new(p.Code);
}
```

**2) MCP SDK 匯出**（`ro_server/src/RoServer.Host/Mcp/McpToolSet.cs:19-26`）：

```csharp
[McpServerTool(Name = "server_info", ReadOnly = true), Description("API version, server clock, online count, loaded maps, item and monster database sizes.")]
public string ServerInfo() => J(tools.ServerInfo(Level));

[McpServerTool(Name = "get_player", ReadOnly = true), Description("One online player: levels, exp, HP/SP, zeny, stats, points, dead or not, weight and inventory.")]
public string GetPlayer([Description("Character name or char id.")] string player) => J(tools.GetPlayer(Level, player));
```

**3) 權限與功能測試**（`ro_server/tests/RoServer.Integration.Tests/McpTests.cs:96-99`）：

```csharp
Assert.Equal(ResultCode.NotPermitted, tools.GiveItem(McpLevel.Observe, name, "Jellopy", 1).Code);
Assert.Equal(ResultCode.NotPermitted, (await tools.DbSnapshotAsync(McpLevel.Control, "x")).Code);
```

### 如何驗證

```bash
# 1. MCP 整合測試（含 HTTP + Bearer token 端對端呼叫）
dotnet test ro_server/tests/RoServer.Integration.Tests --filter "FullyQualifiedName~McpTests|FullyQualifiedName~McpTraceTests"

# 2. G4 閘門（啟動獨立 ro_server 並跑 MCP 情境，需本機 PostgreSQL 5440）
python3 ro_server/tools/gate/g4_mcp.py
```

### 常見錯誤

- **繞過 `McpTools` 直接在 `McpToolSet` 寫邏輯**：導致單元／整合測試無法在不開 HTTP transport 的情況下直接測工具行為。
- **忘記傳入 `Level` 或未檢查權限**：`Observe` token 不得執行寫入操作，`Control` token 不得執行 `Admin` 專屬操作（如 `kick`、`db_*`、`gc_heap(collect: true)`）。
- **回傳格式不統一**：所有工具都應回傳 `ToolResult` 並由 `McpTools.ToJson` 序列化為 `{"code": ..., "value": ..., "message": ...}`。

---

## 9. 新增 `db/import` 覆蓋資料（`ro_server/data/import`）

### 要改哪些檔（有序清單）

1. `ro_server/data/import/db/<db_name>.yml`（例如 `item_db.yml`、`battleground_db.yml`、`mob_db.yml`、`skill_db.yml`、`status.yml`、`const.yml`）：依 rAthena YAML 格式撰寫 `Header`（`Type` 與 `Version` 須與上游一致）與 `Body`。
   - 機制：`RathenaPaths.Resolve`（`ro_server/src/RoServer.Core/Data/RathenaYaml.cs:20-30`）會把 rAthena `Footer: Imports` 裡的 `db/import/*`、`conf/import/*`、`npc/import/*` 導向 `ro_server/data/import/db/*`、`conf/*`、`npc/*`。
   - 新增條目使用不衝突的 `Id`；覆蓋 rAthena 既有條目則使用相同 `Id`（依各 DB 載入器規則更新有寫的欄位）。
2. `ro_server/tests/RoServer.Core.Tests/<Db>Tests.cs`：撰寫載入測試，驗證新條目存在或覆蓋生效且未破壞其他既有條目。

### 最小範例（取自現有實作並說明）

**1) 新增自訂物品**（`ro_server/data/import/db/item_db.yml:7-18`）：

```yaml
Header:
  Type: ITEM_DB
  Version: 3

Body:
  - Id: 990001
    AegisName: Content_Welcome_Apple
    Name: Welcome Apple
    Type: Healing
    Weight: 20
    Script: |
      itemheal rand(16,22),0;
```

**2) 覆蓋既有戰場名稱以配合 twRO client**（`ro_server/data/import/db/battleground_db.yml:12-18`）：

```yaml
Header:
  Type: BATTLEGROUND_DB
  Version: 1

Body:
  - Id: 3
    Name: KVM (Above Lv80)
```

**3) 驗證測試**（`ro_server/tests/RoServer.Core.Tests/BattlegroundDbTests.cs:30-39`）：

```csharp
[Fact]
public void ImportRenamesOnlyTheName()
{
    var kvm = Db.Value.Get(3)!;
    Assert.Equal("KVM (Above Lv80)", kvm.Name);
    Assert.Null(Db.Value.ByName("KVM (Level 80 and up)"));
    Assert.Equal(5, kvm.RequiredPlayers);
}
```

### 如何驗證

```bash
dotnet test ro_server/tests/RoServer.Core.Tests --filter "FullyQualifiedName~BattlegroundDbTests"
```

### 常見錯誤

- **`Header.Type` 寫錯**：`RathenaYaml.Bodies`（`ro_server/src/RoServer.Core/Data/RathenaYaml.cs:52-54`）會比對 `expectedType`，不符直接丟 `InvalidDataException`。
- **檔案編碼非嚴格 UTF-8**：`RathenaYaml.Bodies` 使用 `UTF8Encoding(false, throwOnInvalidBytes: true)`（第 42 行），非法位元組會導致啟動失敗。
- **直接修改 `upstream/rathena/db/`**：上游 submodule 為唯讀參考，所有客製與覆寫都必須放在 `ro_server/data/import/`。
- **新增物品但忘記 client 端顯示**：twRO client 的 `itemInfo` 不會自動有新物品的名稱與圖示，純伺服器測試沒問題，但正式給玩家使用需同步處理 client 資料。

---

## 10. 本地閘門與建置指令

### .NET 版本與建置設定

- **SDK 版本**：`10.0.405`（`rollForward: latestFeature`，見 `ro_server/global.json:1-6`）。
- **目標框架與編譯規則**：`net10.0`、`Nullable=enable`、`TreatWarningsAsErrors=true`、`AnalysisLevel=latest`（見 `ro_server/Directory.Build.props:3-15`）。
- **產物輸出位置**：集中輸出至 `build/ro_server/bin/<ProjectName>/` 與 `build/ro_server/obj/<ProjectName>/`。

常用建置與測試指令：

```bash
# 建置整個方案（含警告視為錯誤）
dotnet build ro_server/RoServer.slnx

# 執行單一測試專案
dotnet test ro_server/tests/RoServer.Core.Tests
dotnet test ro_server/tests/RoServer.GameApi.Tests
dotnet test ro_server/tests/RoServer.Scripting.Tests
dotnet test ro_server/tests/RoServer.Protocol.Tests
dotnet test ro_server/tests/RoServer.Architecture.Tests

# 執行整合測試（需 Docker）
dotnet test ro_server/tests/RoServer.Integration.Tests
```

### 提交前要跑哪些本地閘門

閘門腳本位於 `ro_server/tools/gate/gate.ps1`（完整對照與歷史紀錄見 `docs/4-status/43-testing/439-ro-server-local-gates.md`），需 PowerShell 7（`pwsh`）、Python 3（含 PyYAML）與 .NET 10 SDK：

```bash
# 列出所有閘門
pwsh ro_server/tools/gate/gate.ps1 -List

# 快速閘門（日常提交前必跑：G0、G2/G2-VEC/G2-ARCH/G2-API、G-S1、G-S2、G-S4、F10、SEC；略過 G1 C++、G3 Docker、G4/G5/G6/G7/G-S3）
pwsh ro_server/tools/gate/gate.ps1 -Quick

# 剛建置完直接重測
pwsh ro_server/tools/gate/gate.ps1 -Quick -NoBuild

# 只跑指定閘門（支援萬用字元）
pwsh ro_server/tools/gate/gate.ps1 -Only G0,G2*,G-S1

# 完整閘門（重大改動或改動網路／DB／效能時）
pwsh ro_server/tools/gate/gate.ps1
```

主要閘門對應檢查項目（詳見 `docs/4-status/43-testing/439-ro-server-local-gates.md:28-46`）：

| 閘門 | 檢查內容 | 觸發條件（改了什麼必跑） |
| --- | --- | --- |
| `G0` | `tools/datagen/gen_packets.py --check` | 改動 `protocol/packets.yaml` |
| `G1` | C++ `ro_core`/`ro_client` 建置、`ctest`、`--check` | 改動 `protocol/packets.yaml` 或 C++ 程式 |
| `G2` / `G2-VEC` / `G2-ARCH` / `G2-API` | `dotnet build` + 除 Integration 外所有 C# 測試（封包向量、架構邊界、GameApi 快照） | 任何 `ro_server/` C# 改動 |
| `G3` | `RoServer.Integration.Tests`（Testcontainers PostgreSQL） | 改動 Host／Network／Persistence／GM／MCP／Content |
| `G4` | `tools/gate/g4_mcp.py`（MCP 端對端情境） | 改動 MCP 或核心連線流程 |
| `G5` | `tools/RoServer.Diff/diff_run.py`（與 rAthena L1 封包比對） | 改動封包順序或核心戰鬥／商店／對話行為 |
| `G6` / `G7` | `g6_load.py`（負載與混沌）、`crash_test.py`（交易／倉庫當機一致性） | 改動執行緒、GC、記憶體或交易持久化 |
| `G-S1` / `G-S2` / `G-S3` / `G-S4` | `--script-check`、反組譯比對、`conformance.py`、腳本／技能單元／物品加成涵蓋率 | 改動 `RoServer.Scripting`、`Skills`、`BonusPort` |
| `F10` / `SEC` | `f10_check.py`（授權／上游複製檢查）、`secret_scan.py`（硬編碼憑證掃描） | 所有提交皆應通過 |

### 常見錯誤

- **編譯警告導致建置失敗**：`Directory.Build.props` 開啟 `TreatWarningsAsErrors=true`，所有 nullable 或 analyzer 警告都必須修掉。
- **覆蓋率退步或未更新 `baseline.json`**：`G-S1` 與 `G-S4` 採單調遞增／遞減檢查（基準檔 `ro_server/tools/gate/baseline.json`）；若因合理調整需刷新基準，須經檢視後以 `gate.ps1 -UpdateBaseline` 更新。
- **在沒有 Docker 的環境跑 `G3`／`G-S3`**：這些閘門需要 Docker（Testcontainers 與 rAthena 容器）；日常開發先跑 `-Quick`，提交前再於有 Docker 的環境補跑 `G3`。

---

## 相關文件

- [架構總覽](222-architecture.md)
- [Game API 設計](223-api-design.md)
- [腳本引擎與相容性設計](224-script-design.md)
- [與 rAthena 的差異對照](../../4-status/42-coverage/426-rathena-diff.md)
- [使用教學與全端內容製作指南（Server ＋ Client ＋ 圖檔特效）](../23-story/233-content-pipeline.md)
