# ZC_CONFIG 的召喚與服裝設定（type 1、5）

2026-12-06 補上。bugfix 第 1 項（[bugfix.md](bugfix.md)）讓 `ZC_CONFIG`（`0x02d9`）的 type 2／3 交到 companions 之後，type 1（召喚）和 type 5（服裝）還沒有模組處理。

## 各 type 的處理者

| type | rathena 名稱（`upstream/rathena/src/map/clif.hpp` `e_config_type`） | roBrowserLegacy（`src/Engine/MapEngine.js` `onConfig`，第 482～506 行） | ro_client 模組 |
| --- | --- | --- | --- |
| 0 | `CONFIG_OPEN_EQUIPMENT_WINDOW` | `Equipment.setEquipConfig`，訊息 1358／1359 | equip_misc |
| 1 | `CONFIG_CALL` | `Session.Entity.call_flag = Value`，訊息 2978 + (Value ? 0 : 1) | equip_misc（本次新增） |
| 2 | `CONFIG_PET_AUTOFEED` | `PetInformations.setFeedConfig`，訊息 2579／2580 | companions |
| 3 | `CONFIG_HOMUNCULUS_AUTOFEED` | `HomunInformations.setFeedConfig`，訊息 3282／3283 | companions |
| 5 | `CONFIG_DISABLE_SHOWCOSTUMES` | `Equipment.setCostumeConfig`，沒有訊息 | equip_misc（本次新增） |

## 做了什麼

- `ro_client/src/windows/equip_misc_data.cpp` 的 `zc_config`：收 type 0、1、5，其他回傳 false 交給後面的模組。type 0 和 type 1 的訊息改用 twRO `data/msgstringtable.csv` 的原文：
  - 1358「不開放裝備視窗」、1359「開放裝備視窗」
  - 2978「呼叫功能開啟中 (呼叫功能 ON)」、2979「呼叫功能關閉中 (呼叫功能 OFF)」
- 送出：`set_call`、`set_hide_costumes`，都是 `CZ_CONFIG`（`0x02d8`，type.L value.L）。
- `/call`：照 `upstream/roBrowserLegacy/src/Controls/ProcessCommand.js` 的 `call`，送 type 1、值為目前 `call_flag` 的反向（`ro_client/src/windows/equip_misc_windows.cpp` `command`）。
- 裝備視窗下方的長條多一個「顯示服裝」勾選框。照 `upstream/roBrowserLegacy/src/UI/Components/Equipment/EquipmentCommon.js` 第 505～512 行，`_hideCostume` 為真時不勾，點下去送 type 5、值為 `_hideCostume` 的反向（`ro_client/src/windows/misc_windows.cpp` `EquipBar::refresh`）。
- `--list-modules --check` 多四個 finding：type 1、5 都由 equip_misc 接手並記下值（`ro_client/src/app/module_check.cpp`、`ro_client/tests/modules_expected.txt`）。

## 兩方說法不同

rathena 把 type 1 的值存成 `status.disable_call`（`upstream/rathena/src/map/clif.cpp` `clif_parse_configuration`），值 1 代表「拒絕被呼叫」；roBrowserLegacy 把同一個值當 `call_flag`，值 1 時印 2978「呼叫功能開啟中」。兩者對值 1 的解讀相反，這裡照 roBrowserLegacy 的顯示方式，沒有自行裁決。

## 驗證

線上 tester4（prontera 160,191，不移動）：

- 登入時伺服器送 type 0、1、2、3 各一次，聊天框印「呼叫功能關閉中 (呼叫功能 OFF)」。
- `/call` 兩次：送出 `0x02d8` 兩次、收到 `0x02d9` 兩次，聊天框依序印 ON、OFF。
- 裝備視窗的「顯示服裝」按兩次：由「[v]」變「[ ]」再變回「[v]」，每次都送 `0x02d8`、收到 `0x02d9`。
- 兩項都切回原值。測試後 `char` 整列只有 `last_login` 不同，`disable_call`、`disable_showcostumes` 都是原值。
- ctest 34 項全過；`--list-modules --check`：`OK 15 modules, 15 phases, 184 module claims, 4 shared IDs, 0 failures`。

## 登入時的設定通知

- `ZC_CONFIG_NOTIFY`（`0x02da`，show_eq_flag）：rathena 登入時送一次（`upstream/rathena/src/map/clif.cpp` `clif_equipcheckbox`，第 10304、11017 行）。roBrowserLegacy `onConfigNotify` 會印 1358／1359，這裡原本只記值，現在也印出（`equip_misc_data.cpp`）。
- `ZC_CONFIG_NOTIFY4`（`0x0adc`，含 call 與兩個自動餵食值）：roBrowserLegacy 會處理，但 rathena 原始碼裡沒有送它的程式（`grep` `upstream/rathena/src/map/clif.cpp`、`packets.hpp` 都找不到 `0x0adc`），登入時改送四個 `ZC_CONFIG`（type 2、1、3、5）。companions 仍記下其中的自動餵食值；call 值因為收不到，沒有另外接。
- 寵物與生命體自動餵食的訊息原本是本專案自己的寫法（「寵物自動餵食：關」），2026-12-06 換成 twRO msgstringtable 原文：2579「開放自動餵食 On」、2580「開放自動餵食 Off」、3282「生命體主動吃飼料 On」、3283「生命體主動吃飼料 Off」（`companion_data.cpp`）。
