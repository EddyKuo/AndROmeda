# Claude 接手實作手冊：全技能補齊、音效診斷與跨 Repo 參考指南

> 建立日期：2026-12-07｜適用分支：**`feature/ro-client-skill-complete`**（已自合併完 `feature/ro-client-skills` 的最新 `main` 切出）
> 給接手寫程式的 Claude Code：本文件整理了**你先前尚未閱讀過的新上游 client 研究**（`rustnarok-client`、`korangar`）、**已完成的技能修復與截圖掃描現況**，以及**依序執行的寫碼與測試清單**。
> **重要補充**：針對目前 `assets/skill-test/full/` 實測暴露的 **24 個具體 Bug（B1–B24）與修法**，以及**全專案對比開源 Repo 的 12 大功能缺口（G1–G12）與 6 批執行順序（Batch 1 → Batch 6）**，請務必先看 **[20-project-gap-and-bug-master.md](20-project-gap-and-bug-master.md)**，先修完 B1–B24 再重跑全職業掃描！

掃描分類已重現的問題及整合基準見 [本輪證據核對](21-history-and-code-audit.md) 與 [跨客戶端實作差距](../research/client-research/09-client-gap-review.md)。先釐清分類，再使用「成功但無效果」的清單排定補做順序。

---

## 一、目前程式碼與測試基線（你在什麼起點上）

1. **`feature/ro-client-skills` 已合併進 `main`**（包含 `skill-flow`、`skill-fx`、`skill-sweep` 全部 45 檔變更）：
   - 右側狀態圖示欄、多段累計傷害數字、施法動作與技能喊話（[skill-flow.md](ro-client-features/skill-flow.md)）。
   - `DST_ALPHA` 混色修正（`ro_client/src/render/map_renderer.cpp` D3D blend 7/8/11 → `GL_ONE`/`GL_ZERO`，修掉 155 個隱形特效與水邊黑框）、`..` 路徑修正、`--effect-sweep` + `tools/testing/effect_scan.py`（[skill-fx.md](ro-client-features/skill-fx.md)，1,922 個 ID 掃描 `not_drawn = 0`）。
   - `tools/testing/skill_sweep_list.py`（79 職、1,356 格、1,137 不重複技能）、`ro_client --skill-sweep`、`tools/testing/skill_sweep.py`（[skill-sweep.md](ro-client-features/skill-sweep.md)）。
2. **`assets/skill-test/full/` 實測現況**：
   - `raw.tsv` 已跑 **71 / 79 職、869 列**（`shots/` 有 934 張 PNG）：145 被動、342 有效果、**164 成功但無效果**、**117 伺服器拒絕**、**62 無回應**、**43 `@allskill` 未學會**。
   - 還差最後 **8 個職業**，且 `results.tsv` 目前只停在 Sorcerer 的 28 列，還沒對完整 `raw.tsv` 跑 `report`。
3. **為什麼使用者仍回報「很多技能沒動畫、也沒聲音」**：
   - 本專案 `appearance_db.json` 目前來自 `roBrowserLegacy`，對全 1,605 個技能覆蓋率只有 **42.5% 有動畫、36.6% 有 WAV**（746 技完全沒映射、103 技只有 WAV 沒動畫、95 技指向 91 個不存在的 Effect ID）。
   - `ro_client/src/audio/audio.cpp` 讀檔失敗或 `SDL_LoadWAV_IO` 解碼失敗時完全靜默，連 `--trace` 都只印 `(skipped)`；而且先前所有 `--skill-sweep` 都開 `--mute`，音效尚未系統性驗證。
   - `online_skills.cpp:275` 註明 `groundEffectId` 交給 `skill_units`，但有 **19 個** `groundEffectId` 不在 `skill_units` 裡，`ro_client` 完全沒讀 `ro::SkillEffects::ground`。

---

## 二、必讀：兩個新研究的上游 Client Repo（你之前沒看過）

> 注意：`upstream/rustnarok-client/` 與 `upstream/korangar/` 皆為**唯讀參考**，嚴禁在裡面修改、建置或產生檔案。

### 2.1 `upstream/rustnarok-client/`（HEAD `a44ffce`）— 最接近本專案的技能、封包與渲染對照組
完整報告見 [docs/research/clients/rustnarok-client/analysis.md](../research/clients/rustnarok-client/analysis.md)、[client-facing-notes.md](../research/clients/rustnarok-client/client-facing-notes.md)、[skill-effects-audio.md](../research/clients/rustnarok-client/skill-effects-audio.md)。

| 要解決的問題 | 直接去查 `upstream/rustnarok-client/` 的檔案 | 重點摘要 |
|---|---|---|
| **補齊缺失的技能特效與 WAV 對照** | `upstream/rustnarok-client/src/fx/effects.txt`（5,972 行）<br>`upstream/rustnarok-client/src/fx/world_str.txt`（1,317 行） | 分記 `str`、`wav`、`cast`、`struck`、`used`、`skillwav`、`hitwav`、`unit`、`minid`，覆蓋遠高於 `roBrowserLegacy`。**不要只抄 Effect ID，要看該事件實際選中的資料列與時間軸**。 |
| **補齊一二轉硬編碼特效與三／四轉 3D 特效** | `upstream/rustnarok-client/src/fx/prims/`（57 檔）<br>`upstream/rustnarok-client/src/fx/world_fx/`（12 檔，`world_fx.rs:48-78`） | 逐 tick（16 ms）還原官方 `CPrim`（聖靈、冰柱、石柱、歌舞、火牆等）與 7 層繪製排序（`Opaque`→`Top`）。 |
| **核對技能事件路由與成功施放音效** | `upstream/rustnarok-client/src/events.rs:3634`（`SkillHit`）<br>`upstream/rustnarok-client/src/events.rs:3841`（`SkillUsed` + `play_skill_sounds`） | 獨立的 `skillwav`／`hitwav` 讓技能命中音效不依賴圖像特效是否存在。 |
| **已知路徑差異（已靜態核對本機 GRF）** | 見 [skill-effects-audio.md](../research/clients/rustnarok-client/skill-effects-audio.md) | 1. 連鎖閃電 `2214`/`2215`（效果 `734`）：本機 GRF 實檔在 `data/wav/chainlight.wav`，不是 `effect/chainlight.wav`。<br>2. 碧血隕石 `2211`（效果 `727`）：本機 GRF 實檔在 `data/wav/crimson_r.wav`，不是 `effect/crimson_r.wav`。<br>3. 安全之壁 `13`：表寫 `effect/safetywall` 拼成 `effect/effect/safetywall.str`，實檔在 `data/texture/effect/safetywall.str`（線上另常用 `315`）。<br>4. Renovatio `2050`：rustnarok 有 `skillwav 2050 effect/AB_renovatio`，但本機三個 GRF 查無此檔（記為缺檔不硬補）。 |
| **多 PACKETVER 與 2023–2026 封包差異** | `upstream/rustnarok-client/tools/packet-lengths/run.sh`<br>`upstream/rustnarok-client/src/net.rs:24-34`<br>`upstream/rustnarok-client/src/net/packet_lengths*.txt` | 自動編譯 rAthena 標頭產出長度表；含 20230705 擴充表情（`0x0BE9`/`0x0BEA`）、20230906 全部卸下含時裝（`0x0BF5`）、20250122 倉庫移最愛（`0x0C22`）、20250402 以物易物。 |
| **多層角色 Sprite 防 Z-fighting** | `upstream/rustnarok-client/src/world.rs:476-495` | 雙階段 `alpha >= 159/255` 實心 pass ＋ `< 159/255` 半透明 pass，搭配 fragment `@builtin(frag_depth)` `tilted_depth`＋圖層 `nudge`。 |
| **自動化可重現測試（含音效記錄）** | `upstream/rustnarok-client/src/control.rs:63,545` | 支援時鐘暫停／步進與 `sound_played` 記錄，可作本專案擴充 `--skill-sweep` 記錄音效排程事件的參考。 |

> **不要從 `rustnarok-client` 抄的坑**：它的 `symphonia` 漏開 `adpcm`（導致 ADPCM WAV 靜默失敗）、`cpal` 寫死要求 `F32`、音訊 callback 鎖 `Mutex`。**請保留本專案既有的 SDL3 `Audio` 後端（`SDL_LoadWAV_IO` 原生支援 PCM + MS/IMA-ADPCM）。**

### 2.2 `upstream/korangar/`（HEAD `639eaab`）— 音訊診斷與格式對照組
完整報告見 [docs/research/clients/korangar/analysis.md](../research/clients/korangar/analysis.md)、[client-facing-notes.md](../research/clients/korangar/client-facing-notes.md)、[skill-effects-audio.md](../research/clients/korangar/skill-effects-audio.md)。

| 要解決的問題 | 直接去查 `upstream/korangar/` 的檔案 | 重點摘要 |
|---|---|---|
| **音訊錯誤分階段診斷** | `upstream/korangar/korangar-audio/src/lib.rs:682,839` | 明確區分「找不到檔案」、「解碼失敗」、「播放失敗」，比本專案目前的單一 `(skipped)` 好排查得多。 |
| **STR 載入與播放分離／容錯** | `upstream/korangar/korangar/src/loaders/effect/mod.rs:21` | 單一圖層失敗時不應阻斷同事件的其他圖層與音效排程。 |
| **空間環境音與無鎖架構** | `upstream/korangar/korangar-audio/src/lib.rs:294,468-615` | 2D 技能音與 3D 地圖環境音分離、換圖清理規則。 |
| **地面單位生命週期對照** | `upstream/korangar/korangar/src/lib.rs:1723` | 依伺服器技能單位 ID 建立／去重／移除與換圖清理。 |

> **不要從 `korangar` 抄的坑**：它跳過 GND lightmap、只支援 `20220406` 且線上寫死 UTF-8、技能特效只有 2D STR 與 2 個硬編碼地面技（Firewall／Pneuma），技能行為不要拿它當標準。

---

## 三、給 Claude 的分階段寫碼與測試清單（請依序執行）

### P0：驗證基線並跑完 79 職全技能掃描
1. 確認目標分支、commit 與建置選項，建置 Release，跑 `ctest --test-dir build -C Release --output-on-failure`，記下該 build 測試數，並檢查 `--list-modules`／`--list-handlers`。12/07 現有 Windows Release 基準為 40/40。
2. 先修分類、單職覆寫全表和重測刪原始列問題。保留既有 `assets/skill-test/full/` 的 71 職紀錄，以同一版本計畫補完或重測至 79 職。
3. 執行 `tools/testing/skill_sweep.py report` 產出與完整計畫相符的 `results.tsv`，再更新 [技能結果文件](ro-client-features/skill-sweep-results.md)。

### P1：強化音效診斷＋全 WAV 離線解碼掃描（定位無聲問題）
1. **改進 `ro_client/src/audio/audio.hpp`／`audio.cpp` 與 `render_effects.cpp:458-461`**（參考 `korangar-audio`）：
   - `Audio::play` 回傳明確結果列舉（`played`、`no_device`、`muted`、`missing_file`、`decode_failed`、`throttled`、`stream_failed`），`--trace` 印出具體原因與嘗試讀取的完整路徑（例如 `data/wav/effect/chainlight.wav`）。
   - 記錄每次成功排入播放的音效清單（參考 `upstream/rustnarok-client/src/control.rs:545` `sound_played`），讓 `--skill-sweep` 也能寫進 `raw.tsv`（就算測試時開 `--mute`，仍能驗證「找檔＋解碼＋排程」是否成功！）。
2. **新增離線 WAV 掃描**（可擴充 `tools/testing/effect_scan.py` 或新增獨立測試）：對 `appearance_db.json` 全部 **536 個不重複 WAV 路徑**跑一遍 GRF 查找＋`SDL_LoadWAV_IO` 解碼，列出所有 `missing_file` 與 `decode_failed`。
3. **實機有聲驗證（不開 `--mute`、帶 `--trace`）**：用冰箭術 `14`（正例）、狂擊 `5`、治癒術 `28`、連鎖閃電 `2214`、碧血隕石 `2211`、安全之壁 `12` 驗證。

### P2：建立本地特效／音效覆寫表＋修已知路徑與 `groundEffectId`
> 嚴禁修改 `upstream/roBrowserLegacy/`！所有修正都放在本專案 `tools/` 或 `ro_core/` 的本地覆寫檔（例如 `tools/skill_effect_overrides.json` 由 `tools/datagen/build_appearance.py` 合併進 `appearance_db.json`）。
1. 先納入已驗證的 3 筆路徑修正並加上單元測試（確認不重複播放）：
   - Effect `13`：`effect/safetywall` → `safetywall`（`data/texture/effect/safetywall.str`）
   - Effect `734`（連鎖閃電 `2214`/`2215`）：WAV 路徑補根目錄 `chainlight`（`data/wav/chainlight.wav`）
   - Effect `727`（碧血隕石 `2211`）：WAV 路徑補根目錄 `crimson_r`（`data/wav/crimson_r.wav`）
   - 以及 P1 全 WAV 掃描找出的其餘「檔在 `data/wav/` 根目錄但表寫 `effect/`」項目。
2. 檢視 `ro_client/src/net/online_skills.cpp:275`，確認不在 `skill_units` 裡的 19 個 `groundEffectId`（`224`、`411`、`442`、`487`、`604`、`728`、`739`–`742`、`866`–`879`、`ef_anklesnare`）應補進 `skill_units` 對應或於 `on_zc_notify_groundskill` 播放（對照 `upstream/rustnarok-client/src/fx/effects.txt` 的 `unit` 規則）。

### P3：補測剩餘線上盲點（`needs_unit`、水邊 `ef_cd`、被拒／無回應技能）
1. 線上實測 `skill-fx.md` §6 列出的 **19 個 `needs_unit` 特效**與投射物方向，以及 `prt_fild01 (194,208)` 水邊施放 `ef_cd_*` 確認無黑框。
2. 增強 `tools/testing/skill_sweep.py` 與 `ro_client/src/sweep/skill_sweep.cpp` 以攻克 `full/raw.tsv` 裡還沒成功測到的技能：
   - 支援 `--sweep-party` 測隊伍限定技；
   - 支援切普通（非 Boss）魔物假人重測控場／挑釁／冰凍等對 Boss 無效技；
   - 對 `@allskill` 沒給的 43 個白金／任務技改用 `@skill <id> <lv>`；
   - 針對 62 個無回應技能逐一查 `upstream/rathena/src/map/clif.cpp`，修掉目標型別錯誤或補接遺漏封包。

### P4：對照 `rustnarok-client` 批次補齊高優先空白技能（164 空白＋103 純音效）
1. 從 P0 的 79 職完整報表中，抽出「成功施放但無效果」與「只有 WAV 沒動畫」的高優先技能（經典一二轉、三轉、四轉主力技）。
2. 對照 `upstream/rustnarok-client/src/fx/effects.txt`、`world_str.txt`、`prims/`、`world_fx/`，優先將資料驅動型（STR／SPR／WAV／`skillwav`／`hitwav`）補進本地覆寫表並重跑 `build_appearance.py` 與 `--skill-sweep` 截圖驗證；需程式化幾何繪製的再分批實作。

---

## 四、寫完後的收尾要求

- 每次改動都跑 `ctest --test-dir build -C Release --output-on-failure`，並檢查所有 9 個唯讀上游子資料夾 `git -C <dir> status` 皆為乾淨。
- 更新結果至：
  - [docs/development/ro-client-features/skill-sweep-results.md](ro-client-features/skill-sweep-results.md)
  - [docs/project/11-ro-core-progress.md](../project/11-ro-core-progress.md)
  - [docs/archive/18-skill-testing-and-docs-master.md](../archive/18-skill-testing-and-docs-master.md)
  - 若有新增封包或改 PACKETVER，同步更新 [docs/project/version-matrix.md](../project/version-matrix.md) 與 [docs/development/ro-client-features/coverage.md](ro-client-features/coverage.md)。
