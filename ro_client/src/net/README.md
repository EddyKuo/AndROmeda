# ro_client/src/net

連上 map server 之後的狀態和封包處理。`Online`（`online.hpp`）是一次連線的全部狀態：角色、附近單位、地上物品、背包、技能、狀態、聊天，以及各功能模組的資料。

## 內容

- `online.hpp`／`online.cpp`：`Online` 本體、`update()`、`handle()`、`apply_fx()`。
- 封包處理，一個主題一個檔，各有自己的 `register_*_handlers()`：`online_session.cpp`（連線、進圖、換圖）、`online_units.cpp`（移動、單位出現與消失、攻擊、外觀）、`online_character.cpp`（數值、熱鍵）、`online_items.cpp`（地上物品、背包、裝備）、`online_storage.cpp`（手推車、倉庫）、`online_vending.cpp`（擺攤、收購）、`online_party.cpp`、`online_guild.cpp`、`online_friends.cpp`、`online_chat.cpp`、`online_trade.cpp`、`online_skills.cpp`、`online_npc.cpp`。
- `online_motion.cpp`：攻擊和技能的動作串接；`online_control.cpp`：給控制介面的技能事件。
- 分派：`packet_dispatcher.hpp`（封包 ID 對處理函式的表，重複登記會記進 `conflicts()`）、`online_dispatch.hpp`／`.cpp`（`Online::dispatcher()` 和 `--list-handlers` 的檢查）。
- `server_clock.*`：推估伺服器時間；`login_channel.hpp`：登入工作執行緒交回主執行緒的資料。

## 從哪裡開始看

`online.hpp` 的 `RO_ONLINE_HANDLER` 宣告 → `online_dispatch.cpp` 的 `dispatcher()`（13 組 `register_*_handlers()`）→ 想看的主題的 `online_*.cpp`。沒有登記的封包會依順序交給 `ClientModule`，見 `../app/client_module.hpp`。

## 怎麼修改

處理一個新封包：

1. 封包結構在 `protocol/packets.yaml` 的，改表後執行 `python tools/datagen/gen_packets.py`，不要手改 `ro/packets_gen.*`。
2. 在 `online.hpp` 用 `RO_ONLINE_HANDLER(on_zc_...)` 宣告，函式寫在對應的 `online_*.cpp`，並在該檔的 `register_*_handlers()` 登記。
3. 更新 `../../tests/packet_handlers_expected.txt`，跑 CTest `ro_packet_dispatch`、`ro_packet_lengths_builtin`。

封包欄位與長度以 rAthena 在 `PACKETVER` 20260219 的定義為準。新檔加進 `../../CMakeLists.txt` 的 `target_sources(ro_client PRIVATE ...)`。

```powershell
ctest --test-dir build -C Release -R "^ro_packet"
```

## 相關文件

- [253 ro_client 設計 §3.3、§4.2](../../../docs/2-dev/25-programs/253-ro-client-design.md)
- [213 封包表與產生的編解碼](../../../docs/2-dev/21-client/213-packet-table.md)
- [211 Client 開發指南 §4.1](../../../docs/2-dev/21-client/211-client-development.md)
- [106 Server／Client 版本對照表](../../../docs/1-guide/106-version-matrix.md)
