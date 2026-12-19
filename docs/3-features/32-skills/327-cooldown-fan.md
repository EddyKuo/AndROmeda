# 327 冷卻扇形：技能與物品圖示上的冷卻效果

2026-12-07 補上。技能或物品進入冷卻時，快捷列、技能視窗、背包裡的圖示會蓋上一層半透明黑色扇形。扇形從 12 點鐘方向開始，順時針慢慢退開，冷卻結束時完全消失。

## 1. 伺服器怎麼通知

| 冷卻 | 伺服器送的 | 出處 |
| --- | --- | --- |
| 單一技能的冷卻（skill_db `Cooldown`） | `ZC_SKILL_POSTDELAY` 0x043d：技能 ID、毫秒數，0 表示解除 | `upstream/rathena/src/map/clif.cpp:6034` `clif_skill_cooldown`；`upstream/rathena/src/map/skill.cpp:13928` |
| 施放後延遲（`AfterCastActDelay`），這段時間所有技能都不能用 | 狀態圖示 `EFST_POSTDELAY`（46），剩餘時間就是延遲 | `upstream/rathena/src/map/skill.cpp:5108`、`:5344` `clif_status_change(src, EFST_POSTDELAY, 1, delay, ...)`；`upstream/roBrowserLegacy/src/DB/Status/StatusConst.js` `POSTDELAY: 46` |
| 物品，item_db 的 `Delay` 有寫 `Status` | 啟動該狀態（如 `Reuse_Limit_F`），val1 是物品 ID，時間是延遲；同一個 Status 的物品一起冷卻 | `upstream/rathena/src/map/pc.cpp:14783` `sc_start(sd, sd, id->delay.sc, 100, id->nameid, id->delay.duration)` |
| 物品，`Delay` 沒寫 `Status` | 伺服器只自己記在 `sd->item_delay`，不會通知 client | `upstream/rathena/src/map/pc.cpp:14720-14755` `pc_itemcd_add` |

物品冷卻沒有專用封包，所以 client 要自己讀 rathena 的 item_db，才知道每個物品的延遲多久。`tools/datagen/build_item_delays.py` 從 `upstream/rathena/db/re/item_db_*.yml` 的 `Delay` 區塊產生 `item_delay_db.tsv`，目前有 55 筆。

## 2. 參考做法

| 專案 | 做法 | 出處 |
| --- | --- | --- |
| roBrowserLegacy（GPL-3.0，只參考行為） | `ZC_SKILL_POSTDELAY` 呼叫 `ShortCut.setSkillDelay`，`POSTDELAY` 狀態呼叫 `setGlobalSkillDelay`；每格畫一個黑色 conic 扇形（`rgba(0,0,0,0.75)`）。新延遲比目前的更早結束時不更新 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Skill.js:650`；`upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:2445-2450`；`upstream/roBrowserLegacy/src/UI/Components/ShortCut/ShortCut.js:642-740` |
| rustnarok-client（MIT OR Apache-2.0） | 只處理 `ZC_SKILL_POSTDELAY`，存成 `Cooldowns`；扇形是預先畫好的 33 張 32×32 圖，黑色 alpha 170，從 12 點順時針退開；快捷列與技能視窗都會畫 | `upstream/rustnarok-client/src/main.rs:3191-3200` `cooldown_fan`；`upstream/rustnarok-client/src/ui/skills.rs:323-375`；`upstream/rustnarok-client/src/ui/hotkeys.rs:351` |

兩個參考 client 都沒有畫物品冷卻。本專案的物品冷卻是照伺服器規則（§1）自己推出來的（推論）。

## 3. 實作

| 檔案 | 內容 |
| --- | --- |
| `ro_client/src/cooldowns.{hpp,cpp}` | `Cooldowns`：技能、全域延遲、物品、物品 Status 各自的起訖時間；`skill_share`／`item_share` 回傳已經過的比例（0..1）；`key()` 在任一扇形走到下一格（一圈分 48 格）時改變，用來決定視窗要不要重畫 |
| `ro_client/src/ui/ui.cpp` `cooldown_fan` | 在圖示上畫扇形，算法照 rustnarok-client `cooldown_fan`（黑色 alpha 170），高 DPI 的清晰版本也一起畫 |
| `ro_client/src/net/online_skills.cpp` | `ZC_SKILL_POSTDELAY` 寫入單一技能冷卻 |
| `ro_client/src/net/online_units.cpp` | 自己的 `EFST_POSTDELAY` 寫入全域延遲；其他狀態的 val1 若是有 `Delay.Status` 的物品，就用伺服器給的時間 |
| `ro_client/src/net/online_items.cpp` | `ZC_USE_ITEM_ACK` 使用成功時，照 item_db 的延遲開始計時 |
| `ro_client/src/hotkey_bar.*`、`skill_window.*`、`inventory_window.*` | 圖示畫完後疊上扇形 |
| `ro_client/src/app/client_actions.cpp` | 從 `appearance_db.json` 旁邊載入 `item_delay_db.tsv` |
| `ro_client/src/app/client_control.cpp` | 控制介面 `state.hero.cooldowns`：`kind`（`skill`／`global`／`item`／`status`）、`id` 或 `status`、`passed`、`left_ms`（[214-mcp-control.md](../../2-dev/21-client/214-mcp-control.md)） |

同一個技能同時有自己的冷卻和全域延遲時，顯示比較晚結束的那個。

`item_delay_db.tsv` 要放在 `appearance_db.json` 旁邊。`cmake --install` 不會複製它，要手動放進 `dist/`：

```sh
python tools/datagen/build_item_delays.py --rathena upstream/rathena > build/item_delay_db.tsv
cp build/item_delay_db.tsv dist/
```

## 4. 驗證

單元測試：`ro_client/tests/cooldowns_test.cpp`，已放進 ctest。

線上實測（`tools/mcp/scenarios/cooldown_case.py`）在 2026-12-07 用 `skilltest1` 跑。測試前先在 DB 把 F1–F4 設成天使之賜福（AL_ANGELUS，Cooldown 30 秒）、治癒術、世界樹果實 607（5 秒，`Reuse_Limit_F`）、藍色糖漿 11624（10 秒，沒有 Status），結束後還原職業、快捷鍵與物品。

| 步驟 | `state.hero.cooldowns` | 截圖 |
| --- | --- | --- |
| 按 F1 後 0.6 秒 | 技能 33 剩 29.5 秒；`global` 剩 24 毫秒 | — |
| 再按 F3、F4 | 技能 33；物品 11624 剩 9.4 秒；`Reuse_Limit_F` 剩 4.2 秒 | 快捷列三格都蓋上扇形 |
| 約 1.5 秒後，開技能視窗與背包 | `Reuse_Limit_F` 已過 58% | 背包的果實和糖漿也有扇形，和快捷列一致 |
| 再 4 秒 | 果實結束；糖漿已過 70% | 果實的扇形消失，糖漿只剩左上一塊 |
| 再 26 秒 | 空 | 全部消失 |

還沒確認的部分：
- 技能視窗的扇形沒有拍到。天使之賜福在列表下方，不在可見範圍內，不過它和快捷列走的是同一個畫法。
- 治癒術要選目標，按 F2 只進入瞄準狀態，所以這次沒有測到「施放後延遲讓所有技能都蓋上扇形」。`global` 有出現在 F1 之後的狀態裡。

```sh
python tools/mcp/scenarios/cooldown_case.py --client build/ro_client/Release/ro_client.exe \
    --cwd <repo> --out OUT --user skilltest1 --char-id 150008
```

## 5. 還沒做

- rustnarok-client 可以在圖示中間顯示剩餘秒數（`cooldown_numbers`，`upstream/rustnarok-client/src/ui/skills.rs:368-373`），本專案沒有做。
- 重新登入時，技能冷卻會由伺服器補送：char-server 把存下的冷卻交回 map-server，`skill_blockpc_start` 再送一次 `ZC_SKILL_POSTDELAY`（`upstream/rathena/src/map/chrif.cpp:1422`、`upstream/rathena/src/map/skill.cpp:13927-13928`）。不帶 Status 的物品冷卻不會補送，重新登入後扇形就不見了，但伺服器仍然擋著。
- 技能冷卻封包要 `battle_config.display_status_timers` 開著才會送（`upstream/rathena/src/map/skill.cpp:13927`），關掉的伺服器上看不到技能扇形。
- 物品冷卻用的是 `db/re`（renewal）的 item_db。伺服器如果改用 pre-renewal 或 import 覆寫，要重新產生表；`db/import/item_db.yml` 已經會一起讀。
