# 226 ro_server 自己的封包

rAthena 沒有、只有 ro_server 會送的封包。定義和其他封包一樣寫在 `protocol/packets.yaml`，多一個 `custom: ro_server`；`tools/datagen/gen_packets.py` 產生 C++ 與 C# 的編解碼，C# 另外列在 `PacketTable.RoServerOnly`。

規則：

- 封包號碼不能用 rAthena 在 PACKETVER 20260219 用到的號碼（`protocol/packet_lengths_20260219.txt`）。`ro_server/tests/RoServer.Protocol.Tests/LengthTableTests.cs` 的 `RoServerOnlyPacketsUseIdsTheClientFileLacks` 會檢查。
- 每個自己的封包都要有伺服器設定可以關掉。關掉時 ro_server 送的封包跟 rAthena 一樣，官方 client 和 roBrowser 不會收到不認得的號碼。
- 跟 rAthena 比對的工具（`ro_server/tools/RoServer.Diff/diff_run.py`、`conformance.py`）把這些設定關掉。
- ro_client 的長度表由 `packets_gen` 補上這些號碼（`ro::protocol::gen::add_lengths`），`ro_client/tests/packet_handlers_expected.txt` 用 `table 0x....` 註明它們不在 rAthena 的表裡。

## 1. `ZC_ROSERVER_BOSS_MARKS`（`0x7f00`）

整張地圖的 MVP 與 Boss 位置，給小地圖用。使用者 2026-12-19 決定 ro_server 不用凸面鏡也能在小地圖上看到同地圖所有 MVP、大王、小王（`docs/4-status/42-coverage/426-rathena-diff.md` §7.2）。

| 位移 | 型別 | 欄位 | 說明 |
| --- | --- | --- | --- |
| 0 | u16 | id | `0x7f00` |
| 2 | u16 | length | 5 + 35 × 筆數 |
| 4 | u8 | full | 1：這是完整清單，client 先清掉舊的；0：只有變動 |
| 5 | 35 × N | marks | 每筆見下表 |

每筆 35 位元組：

| 位移 | 型別 | 欄位 | 說明 |
| --- | --- | --- | --- |
| 0 | u32 | gid | 魔物的單位編號，和 `ZC_NOTIFY_STANDENTRY` 的 AID 相同 |
| 4 | u16 | mob_class | 外觀用的魔物編號（單位封包的 job） |
| 6 | u8 | boss_type | rAthena `e_mob_bosstype`：2 MVP、1 小王（`Class: Boss`）、0 表示 client 要拿掉這個標記（離開地圖、藏起來、變成一般魔物） |
| 7 | u16 | x | 格子 |
| 9 | u16 | y | 格子 |
| 11 | str 24 | name | 伺服器上的名稱（`md->name`），client 查不到中文名時用 |

什麼時候送（`ro_server/src/RoServer.Core/World/MapInstance.BossMarks.cs`）：

| 時機 | full | 收到的人 |
| --- | --- | --- |
| 玩家讀完地圖（`MapInstance.Add`，在視野內單位送完之後） | 1，沒有 Boss 時是空清單 | 這個玩家 |
| Boss 出現在地圖上（重生、召喚、傳進來） | 0 | 地圖上所有玩家 |
| Boss 離開地圖（死亡、被移除、傳走） | 0，boss_type 0 | 地圖上所有玩家 |
| Boss 藏起來（隱匿、偽裝等，見下面） | 0，boss_type 0 | 地圖上所有玩家 |
| Boss 重新現身 | 0 | 地圖上所有玩家 |
| 在地圖上變身（`mob_class_change`）：一般魔物變成 Boss、Boss 變成一般魔物、換了外觀或 Boss 種類 | 0（變成一般魔物時 boss_type 0） | 地圖上所有玩家 |
| 每 1000 毫秒，有移動過或上面幾項沒當場抓到的 Boss | 0 | 地圖上所有玩家 |

- 哪些魔物：`get_bosstype()` 不是 0 的（`upstream/rathena/src/map/mob.cpp:377-395`），跟單位封包的 `isBoss` 同一個值。
- 藏起來的 Boss 不列入：判斷跟玩家在自己視野裡看不看得到它一樣，用 `status_check_visibility` 對玩家（不是 Boss、不是偵測者）的那段（`upstream/rathena/src/map/status.cpp:2319-2341`：隱匿、隱身、追蹤步伐、偽裝、隱形力場、SU 藏身），再加上 `OPTION_INVISIBLE`（`clif.cpp:4084-4086`，只送給自己）。程式在 `Combat.HiddenFromPlayers`。進圖的完整清單也不含它們。
- 魔物身上的狀態開始或結束時（`StatusChange.Start`／`End`）當場重新判斷；腳本直接改 option（`setunitdata UMOB_SCOPTION`）這類沒經過狀態的，由下一次 1000 毫秒更新補上。
- 變身（`NPC_METAMORPHOSIS`、`NPC_TRANSFORMATION`、`SA_CLASSCHANGE`，都走 `MobSkills.ClassChange`）當場更新；每次更新也會重讀每隻 Boss 的外觀和 Boss 種類。
- 1000 毫秒照 rAthena 凸面鏡的更新間隔（`status_get_sc_interval` 的 `SC_BOSSMAPINFO`，`upstream/rathena/src/map/status.cpp:9580-9581`）。
- 每張地圖一個計時器，地圖上同時有玩家和 Boss 才跑；每次只走一遍這張圖的 Boss 清單，有變動才組一個封包，編碼一次送給所有人。不會每個玩家各掃一次。
- 一個封包最多 1000 筆（35 000 位元組），超過就拆成幾個，只有第一個帶 full 1。

設定：`conf/ro_server.json` 的 `MinimapBossMarks`，預設 `true`。設成 `false` 就跟 rAthena 一樣，不送這個封包（`ro_server/src/RoServer.Bootstrap/ServerConfig.cs`）。

凸面鏡（`SC_BOSSMAPINFO`，`ZC_BOSS_INFO` `0x0293`）照 rAthena 做，跟這個設定開或關無關（`ro_server/src/RoServer.Core/Status/BossMapInfo.cs`，2026-12-19 補上）：

- 開始時找這張圖 `boss_monster` 生出來的 Boss（`map_getmob_boss`，`map.cpp:2470-2488`；`@monster` 叫出來的不算）。找不到就送類型 0，狀態失敗（`status.cpp:11234-11245`）。
- 找到時：活著送類型 2（帶座標，client 顯示「出現了」的訊息），死了等重生就送類型 3（`status.cpp:13263-13286`）。
- 之後每 1000 毫秒：活著送類型 1 和座標；死了只送一次類型 3，帶離重生還有幾小時幾分（剩餘秒數加 60，`clif.cpp:17681-17690`）；Boss 不見了或在別張圖就結束狀態（`status.cpp:14384-14406`）。
- 名稱是 mob_db 的 `JapaneseName`（`md->db->jname`），最多 50 位元組。
- 同一張圖有好幾隻 `boss_monster` 時，rAthena 照 `bossid_db` 的雜湊順序取第一隻，順序沒有規定；ro_server 取視野表裡第一隻活著的，沒有就取等重生的第一隻（推論）。

client 的處理見 [小地圖標記](../../3-features/33-ui/335-minimap-markers.md) §8。

[回自研伺服器](../README.md)
