# `ro_client` 功能索引

本目錄現在只保留**現行活躍的覆蓋率盤點與全技能測試文件**；其餘 40 份已合併結案的單輪功能開發日誌已歸檔至 [../archive/ro-client-features/](../../archive/ro-client-features/)。
常用操作見 [工具使用說明](../../guides/12-tools-usage.md)，最新專案全貌與後續技能測試計畫見 [18-skill-testing-and-docs-master.md](../../archive/18-skill-testing-and-docs-master.md) 與 [19-skill-handoff.md](../19-skill-handoff.md)。

## 現行活躍文件

| 文件 | 內容 |
| --- | --- |
| [skill-flow.md](skill-flow.md) | 技能施放流程、多段傷害數字、施法姿勢與右側狀態圖示欄 |
| [skill-fx.md](skill-fx.md) | `DST_ALPHA` 混色根因與修正、`..` 路徑修正、`--effect-sweep` 全表 1,922 個特效離線掃描 |
| [skill-sweep.md](skill-sweep.md) | 79 職全技能清單產生器、`ro_client --skill-sweep` 與 `tools/testing/skill_sweep.py` 用法 |
| [skill-sweep-results.md](skill-sweep-results.md) | 技能逐一實測分類報表（待補完 79 職後由 `tools/testing/skill_sweep.py report` 重新產生） |
| [skill-list.md](skill-list.md) | 79 個職業、1,356 格（1,137 個不重複技能）完整技能清單 |
| [skill-ledger.md](skill-ledger.md) | **技能測試總帳**：每個技能測過沒、結果、之後修了什麼、要不要重測（`tools/testing/skill_ledger.py` 產生；人工註記在 `skill-ledger-notes.tsv`） |
| [skill-test-record.md](skill-test-record.md) | 全職業技能測試紀錄（2026-12-07）：79 個職業、1137 個技能逐一施放與截圖的總結、修掉的 client 問題、剩下的原因 |
| [fx-func.md](fx-func.md) | FUNC 類效果的實作盤點與這輪補上的種類 |
| [fx-procedural.md](fx-procedural.md) | 技能用到卻沒有效果列的效果 ID：從 rustnarok-client 匯入的列、程式移植的 prims（含第三批 22 個）、還沒畫的 ID 與原因 |
| [skill-motion.md](skill-motion.md) | 技能與攻擊的角色動作：停格、READYFIGHT、照 ACT 速度播放、攻擊切片、受擊與死亡時間；參考不一致處與詠唱結束後姿勢的選項 |
| [twro-text.md](twro-text.md) | 怪物、NPC 名稱與 NPC 對話改成 twRO 中文：資料來源、覆蓋率、翻譯檔格式（`tools/twro_text/tables/`）、產生指令與實測 |
| [twro-text-all.md](twro-text-all.md) | 第四輪：NPC 頭上的話、廣播、系統訊息、對不上座標的 NPC 名與副本怪物名改中文；多 agent 翻譯與審查流程、工具（`tools/twro_text_*.py`）與待決事項 |
| [npc-markup.md](npc-markup.md) | NPC 對話的 `<b>`、`<i>`、`<font>`、`<NAVI>` 等標籤改成粗體、斜體、顏色與連結色；查 twRO 表時保留 `<NAVI>`，原本 206 行對不上的導航句改成中文；2026-12-08 汽水販賣機與兩位解說員實測 |
| [twro-quest-names.tsv](twro-quest-names.tsv) | 依 twRO 任務文字（`questid2display.txt`）修正的 227 個譯名：英文、原譯名、官方寫法、任務編號 |
| [window-chrome.md](window-chrome.md) | 視窗關閉鈕（X）、霓虹外框（含登入與選角畫面）、離開遊戲不用等 10 秒、技能視窗顯示所有轉職前職業的技能（[skill-tree-check.tsv](skill-tree-check.tsv) 全職業檢查）與前置連線、裝備視窗改成原版排法加上會動的角色，與 2026-12-08 實測 |
| [window-alpha.md](window-alpha.md) | 視窗半透明：底色、格子、按鈕依「視窗不透明度」（預設 70%，設定視窗切換 100–50%，`--window-opacity`）透出地圖，文字、圖示、外框維持不透明；2026-12-08 實測 |
| [round-corners.md](round-corners.md) | 視窗圓角：照 twRO `titlebar_left.bmp` 等貼圖的角切掉 3 個像素，邊框沿斜邊畫，霓虹外框跟著繞；2026-12-08 實測 |
| [gps.md](gps.md) | GPS 自動尋路：小地圖左邊改成一欄 40×18 的小按鈕（商城、輪盤、GPS）；GPS 依導航路線自己走、找卡普拉付費傳送再走進目標地圖，碰到玩家操作、別的對話、Zeny 不夠就停；`state` 的 `gps` 欄位與 2026-12-08 實測；換圖後伺服器不理移動請求的補救、「指令」按鈕、拿掉左上資訊框、快捷列拖曳（2026-12-09） |
| [scrollbar.md](scrollbar.md) | 捲軸拖曳：背包、倉庫、手推車、商店、技能視窗的捲軸可以拖，點軌道翻一頁，點擊範圍 10 px；`state` 的 `scrollbars` 欄位；哪些視窗沒有捲軸；2026-12-08 實測 |
| [supersampling.md](supersampling.md) | 超取樣（SSAA）：世界用 1.5x、2x、3x 解析度畫再縮回視窗，名字與視窗維持原解析度；縮圖濾鏡與大圖 MSAA 的取捨、倍率 1 與 main 的像素比對、GPU 時間表、2026-12-09 skilltest1 實測；開景深時不作用（2026-12-10 合併 main） |
| [weather-switch.md](weather-switch.md) | 天氣開關：設定視窗「天氣（雨、雪、櫻花等）」與 `--no-weather`，關掉時立刻停掉伺服器、地圖和 `/weather` 的天氣，打開後補回這張地圖要過的天氣；2026-12-10 離線與 skilltest2 線上實測 |
| [ambient-uv.md](ambient-uv.md) | 地圖環境音（RSW 音源依範圍框距離調音量、按循環重播、換地圖停止）與 RSM 2.3 貼圖捲動（UV 軌道套到模型頂點）；用 `ro_map_media_scan` 找測試地圖，2026-12-08 prontera、ba_go 離線驗證 |
| [memorial.md](memorial.md) | 記憶迷宮（副本）視窗：`0x02cb`–`0x02ce` 收、`0x02cf` 送，副本名稱、等候順序、限制時間與進場期限倒數，「副本關閉」先問再送；2026-12-08 無限之塔實測 |
| [test-shops.md](test-shops.md) | 本機伺服器的免費服飾商店（zeny 0）與商城（每件 1 點）：2181 件 twRO 服飾、rathena 的價格限制、一行過長讓 map-server 當機的原因、給玩家帳號的點數與物品 |
| [cooldown-fan.md](cooldown-fan.md) | 冷卻扇形：技能冷卻、施放後延遲與物品延遲在快捷列、技能視窗、背包圖示上的扇形；`item_delay_db.tsv` 與 2026-12-07 線上實測 |
| [mount-bodies.md](mount-bodies.md) | 坐騎身體：職業坐騎、通用坐騎（坐騎韁繩）與服裝換身體的做法、`--mount-check` 全職業檢查（[mount-bodies.tsv](mount-bodies.tsv)）與 2026-12-07 線上實測 |
| [emotion-anchor.md](emotion-anchor.md) | 表情泡泡的位置：照 roBrowserLegacy `head: true` 與 rustnarok-client `ANCHOR`，從腳底往上 100 精靈像素，不再從頭頂多抬 78 px；`ro_emotion_anchor_test` 與 2026-12-08 `/!`、`/?`、蝗蟲表情前後對照 |
| [gr2.md](gr2.md) | Granny 2（`.gr2`）模型：公會旗、華麗金屬、守護者、寶箱改畫成 3D 模型；Oodle0、小波貼圖、骨架蒙皮與動作庫動畫，和 SDK 參考姿勢比對；`--gr2-preview` 離線截圖 |
| [hd2d.md](hd2d.md) | HD-2D 畫面：暗角、冷暖色調、色調映射、五層光暈、景深、HDR 場景、光塵與陽光束、平滑鏡頭、NPC 對話特寫（依視線選俯角、不被擋）、受擊震動、視角，全部預設關閉；一鍵模式（Alt+F11、`/graphics hd2d on`）、和 main 的逐像素比對、實機後處理變慢的原因（GPU 降頻）、數值調整、FPS 與卡普拉實測 |
| [mcp-control.md](mcp-control.md) | 測試用控制介面與 MCP 首版：`--control`、四項工具、技能／效果／音效事件欄位、施放歸因規則、回歸腳本與 2026-12-07 冰箭術實測 |
| [coverage.md](coverage.md) | 對照 roBrowserLegacy 的窮舉盤點（101 介面元件、563 入站封包、276 出站封包） |
| [mechanics-coverage.md](mechanics-coverage.md) | 遊戲內容盤點（技能、物品、經驗能力值、職業外觀、狀態圖示） |

## 已歸檔的單輪功能開發紀錄（40 份）

所有 2026-12-06 隨 `feature/ro-client-systems` 合併進 `main` 的單輪紀錄均保留在 `docs/archive/ro-client-features/`：
- 登入與連線：[session-hud.md](../../archive/ro-client-features/session-hud.md) · [npc-bgm-pin.md](../../archive/ro-client-features/npc-bgm-pin.md) · [login-screens.md](../../archive/ro-client-features/login-screens.md) · [char-manage.md](../../archive/ro-client-features/char-manage.md)
- 地圖與音訊：[map-render.md](../../archive/ro-client-features/map-render.md) · [bgm.md](../../archive/ro-client-features/bgm.md) · [screen-weather.md](../../archive/ro-client-features/screen-weather.md) · [weather-extra.md](../../archive/ro-client-features/weather-extra.md)
- 戰鬥與效果：[prim-trail.md](../../archive/ro-client-features/prim-trail.md) · [func-effects.md](../../archive/ro-client-features/func-effects.md) · [rsm-effects.md](../../archive/ro-client-features/rsm-effects.md) · [body-effects.md](../../archive/ro-client-features/body-effects.md) · [effects-extra.md](../../archive/ro-client-features/effects-extra.md) · [effects-final.md](../../archive/ro-client-features/effects-final.md) · [skill-hit-items.md](../../archive/ro-client-features/skill-hit-items.md) · [render-gaps.md](../../archive/ro-client-features/render-gaps.md) · [skill-polish.md](../../archive/ro-client-features/skill-polish.md) · [fx-family.md](../../archive/ro-client-features/fx-family.md)
- 介面與系統：[ui-windows.md](../../archive/ro-client-features/ui-windows.md) · [mail-refine.md](../../archive/ro-client-features/mail-refine.md) · [companions.md](../../archive/ro-client-features/companions.md) · [ui-equip-misc.md](../../archive/ro-client-features/ui-equip-misc.md) · [ui-world-info.md](../../archive/ro-client-features/ui-world-info.md) · [ui-shop-enchant.md](../../archive/ro-client-features/ui-shop-enchant.md) · [ui-partials.md](../../archive/ro-client-features/ui-partials.md) · [ui-polish.md](../../archive/ro-client-features/ui-polish.md) · [live-verify.md](../../archive/ro-client-features/live-verify.md) · [shops-inv.md](../../archive/ro-client-features/shops-inv.md) · [social.md](../../archive/ro-client-features/social.md) · [entity-fx.md](../../archive/ro-client-features/entity-fx.md) · [final-polish.md](../../archive/ro-client-features/final-polish.md) · [mouse-walk.md](../../archive/ro-client-features/mouse-walk.md) · [dpi-scale.md](../../archive/ro-client-features/dpi-scale.md) · [cursor.md](../../archive/ro-client-features/cursor.md) · [refactor.md](../../archive/ro-client-features/refactor.md) · [bugfix.md](../../archive/ro-client-features/bugfix.md) · [config-types.md](../../archive/ro-client-features/config-types.md) · [ui-finish.md](../../archive/ro-client-features/ui-finish.md) · [hotkeys.md](../../archive/ro-client-features/hotkeys.md) · [verify-companions.md](../../archive/ro-client-features/verify-companions.md)

[回文件總索引](../../README.md)
