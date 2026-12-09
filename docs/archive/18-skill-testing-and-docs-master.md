# 全文件盤點、全技能測試總結與後續行動計畫

> 本文保留合併與歸檔前的 AGY 盤點，基準是 `main @ b78711c` 及技能整合提交 `137514c`。後續已在 `076f789` 合併、`56e97d1` 歸檔。使用原始掃描數字時一併參照 [本輪證據核對](../development/21-history-and-code-audit.md) 與 [分支狀態](../project/16-branch-status.md)。

---

## 第一章：`./docs` 全目錄盤點與精簡整理（必要 vs 非必要）

歸檔前原盤點記為 160 份 Markdown，約 2.2 MB。下表保留當時的文件結構與建議，現行路徑見 [主索引](../README.md) 和 [歸檔索引](README.md)。

| 目錄 | 檔數 | 總大小 | 性質判定 | 整理建議 |
|---|---:|---:|---|---|
| `docs/`（根目錄） | 22 | 431.5 KB | 混合（核心＋早期沿革） | **核心保留** `README`、`00`、`10`–`13`、`16`–`18`、`version-matrix`、`repos`、`references`；`01`–`09` 凍結為歷史沿革；`14`（60 KB rAthena GM 全表）與 `15`（舊重構 review）可歸檔 |
| `docs/development/ro-client-features/` | 43 | 1,017.3 KB | **最大宗過程紀錄** | **核心保留** `README.md`、`coverage.md`、`mechanics-coverage.md`，以及合併後的 `skill-flow.md`、`skill-fx.md`、`skill-sweep.md`、`skill-sweep-results.md`、`skill-list.md`；**其餘 38 份已合併結案的單輪開發筆記（> 850 KB）建議移至 `archive/`**，只留索引不主動維護 |
| `docs/development/issues/` | 9 | 193.2 KB | 新舊重疊 | **核心保留** `README.md`、`full-review-2026-12-06.md`、`ro-client-fix-list-2026-12-06.md`；其餘 6 份早期分冊 review（`code-review-2026-12-05.md`、`ro-core-review.md`、`ro-client-review.md`、`ro-studio-review.md`、`tools-server-build-review.md`、`terrain-flat-shading.md`）已被彙整吸收，可歸檔 |
| `docs/research/clients/rustnarok-client/` | 4 | 29.3 KB | **核心必要（最接近對照）** | 全部保留（`README`、`analysis`、`client-facing-notes`、`skill-effects-audio`） |
| `docs/research/clients/korangar/` | 4 | 26.9 KB | **核心必要（架構／音訊對照）** | 全部保留（`README`、`analysis`、`client-facing-notes`、`skill-effects-audio`） |
| `docs/research/clients/roBrowserLegacy/` | 13 | 108.3 KB | **核心必要（目前特效資料上游）** | 保留作唯讀技術手冊 |
| `docs/research/clients/WARP/` | 8 | 117.4 KB | 參考（官方 client patch） | 保留作唯讀參考；日常技能測試不需要讀 |
| `docs/research/clients/open-midgard/` | 2 | 1.6 KB | 佔位筆記 | 僅 2 份短筆記，低優先度，不需擴充 |
| `docs/research/client-research/` | 9 | 55.9 KB | 必要（基礎協定與格式） | 保留作唯讀基礎規格（協定、格式、紙娃娃、本地化） |
| `docs/research/server-research/` | 6 | 54.4 KB | 必要（含 `m1b-packets-20260219.md`） | 保留，尤其 `m1b-packets-20260219.md` 為封包基準 |
| `docs/research/servers/rathena/`、`hercules/` | 20 | 168.6 KB | 唯讀參考（伺服器規格） | 保留作唯讀參考（排查技能拒絕 cause、DB 規則時必查） |
| `docs/research/bots/openkore/` | 9 | 84.0 KB | 唯讀參考 | 保留作唯讀參考；日常不維護 |
| `docs/research/ragnarokresearchlab/` | 17 | 80.0 KB | 唯讀參考（檔案格式規格） | 保留作唯讀參考 |

### 精簡結論（給使用者的快速判斷）
- **真正需要持續更新的「活文件」其實只有 12 份**：`docs/README.md`、`11-ro-core-progress.md`、`12-tools-usage.md`、`16-branch-status.md`、`17-client-systems.md`、**本文件 `18-skill-testing-and-docs-master.md`**、`version-matrix.md`、`ro-client-features/coverage.md`、`mechanics-coverage.md`、`skill-sweep-results.md`、`issues/full-review-2026-12-06.md`、`issues/ro-client-fix-list-2026-12-06.md`。
- 原提案約 46 份。實際歸檔 48 份，包含 40 份功能日誌、6 份分冊審查與編號 14、15。 [歸檔索引](README.md)

---

## 第二章：現況總結 — Worktree 技能分支與 Claude 截圖實測成果

### 2.1 四條技能分支的交付快照

`feature/ro-client-skills`（`137514c`）整合前三條分支，之後由 `076f789` 合併進本機 `main`。下表的測試結果屬各自的建置。 [分支狀態](../project/16-branch-status.md)

| 分支 | HEAD | 核心內容 | 關鍵成果 |
|---|---|---|---|
| `feature/ro-client-skill-flow` | `9f86931` | 施放流程、傷害數字、施法姿勢、狀態圖示 | 右側小地圖下方狀態圖示欄（32×32＋扇形計時＋hover 說明，支援 100%/150% DPI）、多段累計黃色傷害數字、技能喊話；`ctest` 41 項全過 |
| `feature/ro-client-skill-fx` | `2f218dd` | 特效繪製根因修正＋離線全效果掃描工具 | **根治 `DST_ALPHA` 混色 bug**（D3D blend 7/8/11 改為 `GL_ONE`/`GL_ZERO`，修掉主角格 155 個完全隱形的特效與水邊深色方塊）、修正 `..` 路徑解析、新增 `--effect-sweep` 與 `tools/testing/effect_scan.py` |
| `feature/ro-client-skill-sweep` | `773dde6` | 全職業技能清單產生器＋自動施放截圖工具 | `tools/testing/skill_sweep_list.py`（79 職業、1,356 格、1,137 不重複技能：主動 991、被動 146）、`ro_client --skill-sweep`、`tools/testing/skill_sweep.py`（自動續跑＋分類報表） |
| `feature/ro-client-skills` | `137514c` | 上述三分支整合分支 | 由 `076f789` 合併進本機 `main` |

### 2.2 離線全效果表掃描結果（`assets/skill-test/skill-fx/effect_scan.tsv`）

在 `feature/ro-client-skill-fx` 上，針對 `appearance_db.json`＋`SkillEffect.js` 全部 **1,922 個 Effect ID** 跑完離線像素變化掃描（修完 `DST_ALPHA` 與 `..` 路徑後）：

| 分類 | 數量 | 說明 |
|---|---:|---|
| `drawn` | **1,600** | 確定有畫出像素變化（含 `..` 路徑修正後多出 2 個） |
| `sound_only` | **167** | 上游 `EffectTable.js` 本身只有 WAV 列、沒有視覺動畫列 |
| `not_in_table` | **91** | `SkillEffect.js` 有引用，但 `EffectTable.js` 完全沒定義的 Effect ID |
| `missing_file` | **22** | twRO GRF 缺檔或上游路徑寫錯（如 `13` 號 `effect/safetywall`、`ef_s_storm`、`ef_ag_storm_cannon_cast`） |
| `needs_unit` | **19** | 需真實施放者／目標單位才能觸發（122、166、27、295、296、60、775、805、`ef_moonslasher`、`ef_windmill` 等） |
| `faint` | **11** | 極淡半透明地面圖案（在淺色石板幾乎看不見，如 `203` 沒寫 `size`） |
| `weather` | **7** | 天氣類特效（2.5 秒掃描視窗內粒子太少） |
| `empty` / `drawn_partly` | **5** | 3 個空定義（`450`、`517`、`white_pulse`）＋2 個部分繪製 |
| `not_drawn` | **0** | **渲染器層面已無不明原因畫不出來的特效** |

### 2.3 Claude 線上全職業技能截圖實測結果（`assets/skill-test/`）

`assets/skill-test/` 下保存了多批截圖與紀錄（`skill-flow/` 代表職業實測、`skill-fx/` 修前修後對照、`skill-sweep/` 5 職試跑 67 張圖，以及主實測 **`assets/skill-test/full/`**）：

- **主實測 `assets/skill-test/full/` 實測數據**（量測 `raw.tsv` 與 `shots/`）：
  - **已測職業**：**71 / 79 個職業**（尚缺 8 個職業未跑完；`results.tsv` 目前只停在 Sorcerer 的 28 列，尚未對整份 `raw.tsv` 重跑 `report`）
  - **已記錄技能列數**：**869 列**（`shots/` 內共 **934 張 PNG 截圖**）
  - **細項分布**：
    - 被動技能（`Passive`）：**145**（預期不施放）
    - 主動技能（724 列）之中：
      - **有成功截圖**：**681**
      - **有播放施放後效果（`effects`）**：**342**（另 `cast_effects` 292、`popups` 229、`status` 380、地面 `units` 59）
      - **成功施放但完全無效果／無詠唱效果**：**164**（主因為 `SkillEffect.js` 未收錄或 `EffectTable.js` 缺定義）
      - **伺服器拒絕（`failed`）**：**117**（主因為前置條件不符：`cause 0` ×77、`cause 72` ×8、`cause 74` ×8、`cause 79` ×3 缺精靈等）
      - **未學會跳過（`skip:not-learned`）**：**43**（`@allskill` 不給的白金／任務技能）
      - **完全無任何伺服器回應**：**62**（需逐一排查目標型別、裝備／狀態需求或封包遺漏）
- 另 `assets/skill-test/full-old-1853/`、`full-jumping-1931/`、`full-stuck-2201/` 為早期工具除錯時的失敗中斷批次，可與舊測試暫存一併清理。

---

## 第三章：跨 Repo 參考對照（針對技能特效、音效與測試）

結合本機四個核心上游 repo，各專案在本專案下一階段的明確定位如下：

| 上游 Repo | 強項與核心資產 | 對「全技能測試與補齊」的直接用途 |
|---|---|---|
| **[rustnarok-client](../research/clients/rustnarok-client/README.md)** (`a44ffce`) | **60k LOC 技能特效引擎**（`src/fx/effects.txt` 5,972 行、`world_str.txt` 1,317 行、57 支原味 `CPrim`、12 支三／四轉 3D 特效）、2022–2026 多 PACKETVER、Control Socket + MCP 時間步進截圖 | **補齊技能特效與音效覆蓋率的第一手對照表**（可補 `roBrowserLegacy` 缺漏的 746 技映射、103 技純音效與 91 個缺漏 Effect ID）；另可對照 `chainlight.wav`（`734`）、`crimson_r.wav`（`727`）、`safetywall`（`13`）路徑差異 |
| **[korangar](../research/clients/korangar/README.md)** (`639eaab`) | 乾淨的 `ragnarok-formats`（RSM2／MixCrypt）、`korangar-audio`（無鎖 `rtrb`＋KD-tree 環境音＋**分階段錯誤診斷**）、STR 載入與播放分離 | 參考 `korangar-audio` 的診斷分級（區分缺檔／解碼失敗／播放失敗），改善本專案 `Audio::play` 目前全部靜默變成 `(skipped)` 的盲點；技能行為本身過於早期不需參考 |
| **[roBrowserLegacy](../research/clients/roBrowserLegacy/README.md)** (`2f9a9d6`) | 目前 `appearance_db.json` 與 `SkillEffect.js`／`EffectTable.js` 來源 | 維持既有一、二轉／四轉基準，但**明確知曉其覆蓋率上限**（全技能僅 42.5% 有動畫、36.6% 有 WAV），不再把它的缺漏當成本專案程式 bug |
| **[rathena](../research/servers/rathena/README.md)** | `db/re/skill_db.yml`、`src/map/clif.cpp`、`src/map/skill.cpp` | 查明 117 個 `failed (cause N)` 與 62 個無回應技能的真實條件（所需道具、武器、隊伍、非 Boss 目標、前置狀態） |

---

## 第四章：接下來要做什麼測試（全技能測試計畫）

### T1. 完成 79 職全技能掃描與正式報表（最優先）
1. 合併 `feature/ro-client-skills` 進 `main`（或於該分支建置最新 Release），確認 `DST_ALPHA` 修正＋`skill-flow` 修正同時生效。
2. 續跑 `tools/testing/skill_sweep.py run`，補齊 `assets/skill-test/full/raw.tsv` **尚未跑完的最後 8 個職業**（達 79/79 職、1,137 不重複技能）。
3. 執行 `tools/testing/skill_sweep.py report` 產出完整的 `assets/skill-test/full/results.tsv` 與 `docs/development/ro-client-features/skill-sweep-results.md`。

### T2. 補測離線掃描驗不到的項目（上線專項驗證）
1. **19 個 `needs_unit` 特效**：實際上線對目標施放（含 `60` LockOn、`27` 冰凍路徑、`295`/`296` 冰凍笑話／尖叫、`ef_moonslasher`、`ef_windmill` 等）。
2. **投射物方向與落點**：驗證帶 `toSrc`／`rotateToTarget` 的 3D 特效對真實目標的飛行軌跡。
3. **水邊 `ef_cd` 深色方塊複測**：在 `prt_fild01 (194, 208)` 實機施放 `CD_MEDIALE_VOTUM`（5269）、`CD_ARGUTUS_VITA`（5271）、`CD_ARBITRIUM`（5273）、`CD_PRESENS_ACIES`（5275）、`CD_REPARATIO`（5268），確認修完 `DST_ALPHA` 後水邊不再出現黑框。

### T3. 技能音效專項驗證（解決「使用技能沒聲音」）
目前所有 `--skill-sweep` 都開 `--mute`，**技能音效還沒做過系統性掃描**。建議分兩層測：
1. **離線解碼全掃描（不開喇叭也能跑）**：對 `appearance_db.json` 全部 **536 個不重複 WAV 路徑**跑一遍 `files.read("data/wav/" + name)` ＋ `SDL_LoadWAV_IO` 解碼測試，產出清單明確區分：
   - GRF 找不到檔（已知至少 9 個，含 `effect/chainlight.wav`、`effect/crimson_r.wav` 實檔在 `data/wav/` 根目錄）
   - 找到檔但 `SDL_LoadWAV_IO` 解碼失敗（檢查是否有不支援的編碼）
   - 解碼成功但 `SkillEffect.js` 未綁定 WAV
2. **實機有聲抽測（不帶 `--mute`、帶 `--trace`）**：依序測 4 組對照技能——**冰箭術 `14`（正例）**、**狂擊 `5`／治癒術 `28`**、**連鎖閃電 `2214`**、**碧血隕石 `2211`**、**安全之壁 `12`（效果 `13` vs `315`）**，核對「封包進來 → 查表 → 找檔 → 解碼 → 排入播放 → 人耳有聲」。

### T4. 攻克 117 個被拒技能與 62 個無回應技能
針對 `full/raw.tsv` 裡還沒成功測到的主動技能，在 `skill_sweep` 測試腳本補齊環境條件後重跑子集：
1. **開隊伍測試**：加上 `--sweep-party` 測隊伍限定輔助技。
2. **補非 Boss 假人**：目前 `DUMMY_100`（2410）是 `Class: Boss`，導致挑釁（`SM_PROVOKE`）、冰凍術（`MG_FROSTDIVER`）等控場技無效或失敗；補一隻普通魔物假人重測控場與異常狀態技。
3. **補白金技能與特殊條件**：`@allskill` 不給的 43 個技能改用 `@skill <id> <lv>`；補齊精靈召喚前置（修掉 `cause 79`）、符文／觸媒／陷阱格子偏移（避免重疊格 `cause 0`）。
4. **逐一排查 62 個無回應技能**：對照 `upstream/rathena/src/map/clif.cpp` 與 client log，區分是「目標型別送錯（如 Ground vs Attack）」還是「缺少封包處理」。

### T5. 抽檢 164 個「成功但無效果」與 103 個「純音效」技能
- 先從熱門職業（三轉／四轉主力技＋經典一二轉如 `速度激發`、`靈氣劍`、`背刺`、`致命塗毒`、`音速衝擊波`、`百矛穿刺`）挑出高優先清單，對照 `upstream/rustnarok-client/src/fx/effects.txt` 與 `world_str.txt` 補進本地覆寫表後重新截圖驗證。

---

## 第五章：接下來該做什麼（分階段執行路線圖）

### Phase 1：分支合併與環境紀錄

合併已完成。四個技能 worktree 仍列在本機 Git 登記中，早期失敗批次可供查核掃描問題。現行 Windows 既有 Release 建置列出 40 個測試，結果見 [核對紀錄](../development/21-history-and-code-audit.md)。

### Phase 2：診斷強化與全覆蓋掃描（短期）
1. 在 `ro_client/src/audio/audio.cpp` 與 `render_effects.cpp` 的 `--trace` 輸出中，把單一 `(skipped)` 細分為 `missing_file`／`decode_failed`／`throttled`／`muted`，並補上 WAV 全表離線解碼檢查。
2. 跑完剩餘 8 職的 `--skill-sweep` 並產出完整 79 職 `skill-sweep-results.md`。
3. 執行 T2（19 個 `needs_unit`＋水邊 `ef_cd`）與 T3（實機有聲對照）。

### Phase 3：資料補齊與缺漏修復（中期）
1. 建立本地版控的**技能特效／音效覆寫表**（不直接污染上游 `roBrowserLegacy` 參考目錄），優先修正已驗證的路徑錯誤（`13` `safetywall`、`734` `chainlight.wav`、`727` `crimson_r.wav`），並對照 `upstream/rustnarok-client/src/fx/effects.txt` 逐步補齊高頻使用卻空白的三轉／四轉與經典技能。
2. 補上 `online_skills.cpp` 中 19 個未進 `skill_units` 的 `groundEffectId` 處理。
3. 針對 T4 挖出的 62 個無回應技能逐項修復施放邏輯或補接封包。

### Phase 4：文件已歸檔

`56e97d1` 已移動 48 份過程文件，後續修復了搬移造成的文件連結。 [歸檔索引](README.md)

### 後續實作仍要驗證的行為

- 先以本機驗得的 `13`、`734`、`727` 測試覆寫表，每筆記下查找順序、解析結果與實際播放。
- 地面技能施法完成後的動作和 STR pivot 可用固定場景逐筆比對，依結果更新本專案的渲染規格。
