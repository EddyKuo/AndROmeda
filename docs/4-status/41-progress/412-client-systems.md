# 412 ro_client 已完成的系統總表

2026-12-06 整理，`feature/ro-client-systems` 合併進 `main` 時寫下。這份只列「做了哪些系統」，每項的做法、對照來源和驗證細節寫在連結的功能筆記；命令列和操作方法見[工具使用說明](../../1-guide/103-tools-usage.md)，里程碑見開發進度（未公開）。

目標環境：rathena（PACKETVER 20260219 Main）＋ twRO 資源，介面行為以 roBrowserLegacy 為對照，畫面外觀是本專案自己的設計。

## 1. 基礎（整合分支之前，已在 `main`）

| 系統 | 內容 | 說明 |
| --- | --- | --- |
| 資源讀取 | GRF（0x102／0x200／0x300）、多來源掛載、CP949 路徑 | － |
| 角色繪製 | SPR／ACT／PAL、紙娃娃排序、外觀表 `appearance_db.json` | － |
| 地圖 | RSW／GND／GAT、lightmap、靜態 RSM 模型、平面水面、A* 尋路 | － |
| 初版線上流程 | 登入、選角、進地圖、伺服器權威移動、傳送、攻擊、坐下／站起、撿物品 | 開發進度（未公開）、[工具使用說明](../../1-guide/103-tools-usage.md) §4 |
| 工具 | `ro_studio`、`ro_grf_tool`、`ro_lub_dump`、外觀表產生器、外觀稽核 | [工具使用說明](../../1-guide/103-tools-usage.md) |

## 2. 登入、角色與連線

| 系統 | 功能筆記 |
| --- | --- |
| 登入、伺服器選擇、選角、建立／刪除角色畫面；不帶參數啟動直接進登入畫面 | login-screens.md（未公開）、[103-tools-usage.md](../../1-guide/103-tools-usage.md) §4 |
| PIN 碼數字鍵盤、斷線自動重連、斷線回登入畫面 | － |
| 喵族建立、改名、換欄位、設定與快捷鍵存檔 | － |

## 3. 地圖、環境與音訊

| 系統 | 功能筆記 |
| --- | --- |
| RSM 模型動畫、水面、霧、腳下陰影、建築遮擋淡出 | － |
| 背景音樂、NPC 指定音樂與音效 | － |
| 畫面效果（中毒、黑暗、幻覺）、天氣、天空、夜晚、雨的閃電與水窪、打雷音效 | － |
| 點地走路的平滑、地面格子選取框、按住左鍵連續走 | － |
| 高 DPI：視窗、介面與字型依系統縮放 | － |
| 遊戲游標（`cursors.act` 動畫，依情境切換） | － |

## 4. 戰鬥、技能與效果

| 系統 | 功能筆記 |
| --- | --- |
| 效果表各類型：PRIM、WATERFALL、TRAIL、AREA_SPAWN、FUNC、RSM 效果、地圖效果物件 | prim-trail.md（未公開）、func-effects.md（未公開）、rsm-effects.md（未公開） |
| 角色身體效果、99 級光環、殘影、火把等 | body-effects.md（未公開）、effects-extra.md（未公開）、effects-final.md（未公開） |
| 技能命中效果與動作、武器外觀與攻擊動作、弓與箭、繪製順序 | skill-hit-items.md（未公開）、render-gaps.md（未公開）、skill-polish.md（未公開） |
| 最後 9 種技能效果（Endure、Soul Strike 等） | － |
| 取消詠唱、鎖定目標的 LOCK 箭頭 | － |
| 頭頂文字、跳躍、塗鴉、任務圖示、頭飾特效、MVP 特效等角色表現 | － |

## 5. 生命體、傭兵與寵物

| 系統 | 功能筆記 |
| --- | --- |
| 生命體與傭兵的技能、指令、視窗；寵物捕捉、自動餵食、進化、表演 | － |
| 生命體／傭兵自動戰鬥（`/homai`、`/mercai`、Alt+T、Ctrl+T），主動攻擊範圍照 roBrowserLegacy | － |
| 右鍵點自己的生命體／傭兵選單（觀看狀態、餵食、協助／待命） | － |

## 6. 介面與視窗

| 系統 | 功能筆記 |
| --- | --- |
| 基本遊戲操作：聊天、技能、NPC 對話、背包、裝備與快捷列 | [工具使用說明](../../1-guide/103-tools-usage.md) §4.1 |
| 任務、寵物、生命體、傭兵、物品對話框、設定、表情、指令說明視窗 | － |
| Esc 選單、看別人裝備、裝備切換、比較與預覽、技能說明、聊天框設定、製作與讀書 | － |
| 世界地圖、導航、任務小幫手、成就、銀行、簽到、公會聯盟、聲望、PvP、防外掛驗證 | － |
| 廣播、獲得物品提示、地名橫幅、物品資訊、密語視窗、私人飛行船、鍛造、捕捉拉霸機 | － |
| 物品預覽、拖放、快捷列 4 排、記住視窗位置與帳號、BasicInfo 選單、精煉動畫 | － |
| 點到的視窗跨組拉到最上層、滑鼠事件交給最上層、可點按鈕的游標 | － |
| 快捷鍵 84 項全部可改鍵、巨集視窗、F10 聊天框高度、Alt+V、Alt+P 截圖、聊天歷史 | [hotkeys.md](../../3-features/35-movement/354-hotkeys.md) |

## 7. 物品、商店與經濟

| 系統 | 功能筆記 |
| --- | --- |
| 角色間交易、NPC 商店、倉庫與手推車 | [工具使用說明](../../1-guide/103-tools-usage.md) §4.1 |
| 郵件（RODEX）、新式精煉 | － |
| 現金商城（含「特賣」分頁）、輪盤、附魔、等級強化、改造、拉菲因、擺攤紀錄 | － |
| NPC 市場、以物易物、點數商店、擴充背包、最愛分頁、道具清單選擇 | － |
| 擺攤購買、看別人裝備等實機補測與修正 | － |

## 8. 社交

| 系統 | 功能筆記 |
| --- | --- |
| 隊伍設定與隊長轉移、公會邀請／權限／徽章、稱號、原地復活、右鍵選單、聊天室 | － |
| 結婚與收養的邀請和訊息 | － |
| 召喚設定（`/call`）、服裝顯示、開放裝備查看 | － |

## 9. 程式結構與品質

| 項目 | 功能筆記 |
| --- | --- |
| `main.cpp` 重構：`ClientApp`、12 個繪製階段、封包分派表、統一模組介面（15 個模組） | － |
| 重構時發現並修好的 bug | － |
| 對照 roBrowserLegacy 的窮舉盤點（介面 101、收 563、送 276 種封包） | [421-client-coverage.md](../42-coverage/421-client-coverage.md) |
| 從遊戲內容做的盤點（技能、物品、等級、職業、狀態圖示） | [422-mechanics-coverage.md](../42-coverage/422-mechanics-coverage.md) |
| 自動測試：`ctest` 36 項、`--list-modules --check`、`--list-handlers --check`、`tools/testing/refactor_baseline.py` | refactor.md（未公開）、[103-tools-usage.md](../../1-guide/103-tools-usage.md) |

## 10. 沒有做、也不打算在 client 端做的

| 項目 | 原因 | 出處 |
| --- | --- | --- |
| 網咖計時（`0x0a15`）、求婚邀請（`0x01e2`） | client 已會處理，但 rathena 不送這兩個封包 | [421-client-coverage.md](../42-coverage/421-client-coverage.md)、fx-family.md（未公開） |
| 郵件退件 | rathena 在 PACKETVER_MAIN_NUM ≥ 20201104 時不支援（`upstream/rathena/src/map/clif.cpp` `clif_parse_Mail_return`） | － |
| 約 1.04 萬種 kRO 物品的名稱與圖示、4050～4052 身體圖、物品 6909 | twRO 資料本身沒有；使用者 2026-12-06 決定跳過 | [422-mechanics-coverage.md](../42-coverage/422-mechanics-coverage.md) |
| 214 筆外觀編號 rathena 與 twRO 不同 | 使用者 2026-12-06 決定預覽沿用 twRO iteminfo，遊戲中照伺服器送的值 | [422-mechanics-coverage.md](../42-coverage/422-mechanics-coverage.md) §2 |

## 11. 使用者實測確認

- 背景音樂、雨聲、打雷聲（2026-12-06）：weather-extra.md（未公開）。
- 走路畫面不再跳動、150% 縮放下點按鈕與走路正常（2026-12-06）：mouse-walk.md（未公開）、dpi-scale.md（未公開）。

測試帳號：`tester`～`tester4`（密碼 `tester`），以及一個樞機主教滿級的玩家帳號（2026-12-06 建立，等級、能力值、特性值、技能全滿，一般權限）。
