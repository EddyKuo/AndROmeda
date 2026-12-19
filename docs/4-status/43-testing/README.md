# 43 測試說明

全職業技能實測、技能總帳，以及對照 roBrowserLegacy 和遊戲內容的覆蓋率盤點。測試帳號、Docker 與 GM 指令見 [操作手冊](../../1-guide/README.md)，單一功能的實測寫在各自的 [功能文件](../../3-features/README.md)。

## 覆蓋率盤點

| 文件 | 內容 |
| --- | --- |
| [421-client-coverage.md](../42-coverage/421-client-coverage.md) | 對照 roBrowserLegacy 的窮舉盤點（101 介面元件、563 入站封包、276 出站封包） |
| [422-mechanics-coverage.md](../42-coverage/422-mechanics-coverage.md) | 遊戲內容盤點（技能、物品、經驗能力值、職業外觀、狀態圖示） |

## 自研 server

| 文件 | 內容 |
| --- | --- |
| [411 ro_server 現況](../41-progress/411-ro-server-status.md) §5 | ro_server 七個測試專案怎麼跑、各有幾個測試（`0e33e63` 共 1,497 個）、整合測試涵蓋哪些流程；驗收對照見 227 號 PRD §14（未公開） |

## 自研 server 測試怎麼跑得快

2026-12-18 起，ro_server 的測試在專案內、專案之間都並行。平常全跑用這一行：

```
dotnet test ro_server/RoServer.slnx -c Debug
```

不要再加 `-m:1`。`-m:1` 讓七個測試專案一個接一個跑，總時間是各專案相加；不加的話，測試專案同時開跑，總時間大約等於最慢的 Integration。

| 量測（24 執行緒、48 GB，旁邊有其他 agent） | 改之前，`-m:1` | 改之後，`-m:1` | 改之後，不加 `-m:1` |
| --- | --- | --- | --- |
| 全部（已建置好，含 build 檢查） | 7 分 59 秒 | 2 分 43 秒 | 1 分 44 秒 |
| Integration 308 個 | 6 分 41 秒 | 1 分 29 秒 | 1 分 33 秒（同時跑） |
| Scripting 470 個 | 26 秒 | 21 秒（單獨跑 12～15 秒） | 22 秒（同時跑） |
| Core 2342 個、GameApi 2261 個 | 16 秒、13 秒 | 16 秒、13 秒 | 27 秒、22 秒（同時跑） |
| 測試行程的記憶體高峰（每秒取樣） | 約 1.0 GB | 約 5.3 GB | 約 5.2 GB |

各專案的秒數是 `dotnet test` 印的「持續時間」；同時跑時彼此搶 CPU，單一專案會比單獨跑慢，但總時間短。

### 記憶體

- 跑之前先看可用記憶體：`powershell -c "(Get-CimInstance Win32_OperatingSystem).FreePhysicalMemory/1MB"`。不加 `-m:1` 的全跑，本機量到的測試行程高峰約 5.2 GB，另外 Docker 的 WSL VM 多九個 PostgreSQL 容器（各幾十 MB）。可用記憶體低於 12 GB 時先等。加 `-m:1` 省不了多少記憶體（高峰幾乎都是 Integration），只會變慢。
- Integration 一個行程裡同時開九個 ro_server，各自載一份 GameData，所以 Integration 自己就要約 5～6 GB。

### Integration：每個 collection 一台 server

`ro_server/tests/RoServer.Integration.Tests/ServerFixture.cs` 定義九個 collection：

| collection | 用途 |
| --- | --- |
| `ServerCollection`、`ServerCollection2` ～ `ServerCollection8` | 一般的 server 測試。每個 collection 有自己的 `ServerFixture`：自己的 ro_server、自己的 PostgreSQL 容器、自己的 GameData。八個 collection 同時跑，同一個 collection 裡的類別依序跑 |
| `PluginServerCollection` | 會掛外掛技能 Hook 的類別（`PluginPlatformTests`、`PluginAdminTests`）。`SkillHooks` 整個行程只有一份，掛上去會影響其他 server 的技能（例如 `SkillWireTests` 放的 AL_HEAL），所以這個 collection 等其他都跑完才單獨跑。它的 server 由第一個 `ServerFixture` 先在背景啟動，輪到時不用再等 |

新增整合測試類別時：

1. 一般情況：挑一個 collection，寫 `[Collection(ServerCollectionN.Name)]`，建構子收 `ServerFixture f`。八個 collection 依 2026-12-18 量到的類別時間分好，各約 47 秒；新類別放進目前最輕的那個。要看各 collection 實際時間，跑 `dotnet test ro_server/tests/RoServer.Integration.Tests -c Debug --logger "trx;LogFileName=<路徑>.trx"`，再按 collection 加總各測試的 duration。舊寫法 `[Collection(ServerCollection.Name)]` 照樣能用，只是會讓第一個 collection 變重。
2. 會改到整個行程共用的東西（外掛技能 Hook、靜態欄位、環境變數）：放 `PluginServerCollection`，建構子收 `PluginServerFixture f`。
3. 不需要 server 的類別（例如 `AuthRegistryTests`、`PacketConnection*Tests`）不用掛 collection，xunit 會讓它自己並行。

同一個 collection 的類別共用一台 server，測試本來就不能依賴其他類別留下的狀態；改成多台以後，這條規則不變。GameData 不在 fixture 之間共用：server 會寫入它（`Status.Scripts`、`CompanionServerAi`），測試也會改（`@setbattleflag`、`@reloadbarterdb`）。

### 等封包：固定時間窗與晚到的回應

`TestConnection.DrainAsync(seconds)` 收固定一段時間，用來檢查「這段時間裡有什麼、沒有什麼」。並行時機器比較忙，回應偶爾晚於時間窗。要檢查「某個東西一定會到」時，改用 `DrainAsync(seconds, enough)`：先收同樣的 `seconds`，不夠才繼續收到夠為止（最多 10 秒），然後再收一段 `seconds`。「不該出現」的檢查時間窗不變，只有晚到的回應多拿到時間。`GmGroupCommandTests.ExpectLinesAsync`、`GmGuildTests.SayAsync(..., expect)` 是這種寫法的例子。

### 其他測試專案

- Scripting：類別之間並行。共用的 `ScriptTestEnv` 解析時一律經過 `ScriptTestEnv.WithParser` 的鎖；用自己的鎖解析到共用環境的類別（物品、成就腳本 runner）和改 `UserFunctions` 的類別放在 `SharedEnvWriters`，最後單獨跑（`ro_server/tests/RoServer.Scripting.Tests/AssemblyInfo.cs`）。
- Core、GameApi、Protocol、Architecture、Proxy 本來就是 xunit 預設的類別並行；GameApi 改共用 GameData 的類別在 `SharedDataWriters`（不並行）。

## 物品與畫面實測

| 文件 | 內容 |
| --- | --- |
| [喝藥水的特效與打死魔物後的血條](../../3-features/32-skills/328-item-use-effects.md) §3、§4 | 用物品的封包（ro_server 整合測試 `ItemUseEffectTests`）、client 的特效表與死亡標籤（ctest `ro_item_use_effect_test`）、線上腳本 `tools/mcp/scenarios/item_use_case.py`（紅、橙、黃、白、藍藥水、覺醒藥水、STR 料理），2026-12-14 ro_server 與 rAthena 都 7/7 通過 |

## 測試環境

| 文件 | 內容 |
| --- | --- |
| [105-test-shops.md](../../1-guide/105-test-shops.md) | 本機伺服器的免費服飾商店（zeny 0）與商城（每件 1 點）：2181 件 twRO 服飾、rathena 的價格限制、一行過長讓 map-server 當機的原因、給玩家帳號的點數與物品 |

[回現況與測試](../README.md) · [回文件總索引](../../README.md)
