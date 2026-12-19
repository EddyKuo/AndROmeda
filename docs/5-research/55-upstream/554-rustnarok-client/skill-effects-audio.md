# rustnarok-client 技能特效與音效對照

2026-12-06 靜態核對本機子模組 `a44ffce34282335221497750dbbd5e8cb7bb5e4f`。本頁把程式路徑與本專案先前的離線 trace、`dist/appearance_db.json` 和 twRO GRF 檔表交叉核對。未執行 rustnarok-client，也未驗證官方客戶端是否會在所有版本使用同一套效果。整體架構見[技術分析](analysis.md)，另一套實作見 [Korangar 對照](../555-korangar/skill-effects-audio.md)。[上游固定版本](https://github.com/kindraywind/rustnarok-client/tree/a44ffce34282335221497750dbbd5e8cb7bb5e4f)

## 事件、時間軸與音效分工

| 層 | rustnarok-client | 對本專案的用途 |
| --- | --- | --- |
| 事件路由 | `events.rs` 分開處理 `SkillHit`、`SkillUsed`、`GroundSkill`、`SkillUnit` 與通用 `Effect`。命中可按施放者／目標、方向、命中數及攻擊動作排程。成功的無傷害施放另有 `play_skill_sounds()`。 | 依技能 ID 和封包類型逐項驗證，區分施放、命中、狀態和地面單位。本專案已有這些入口，可用同一事件比對 queue 出來的 cue。 [命中](../../../../upstream/rustnarok-client/src/events.rs#L3634) · [成功施放](../../../../upstream/rustnarok-client/src/events.rs#L3841) · [本專案事件](../../../../ro_client/src/net/online_skills.cpp) |
| 資料表 | `effects.txt` 分記 `str`、`wav`、`cast`、`struck`、`used`、`skillwav`、`hitwav` 等。`world_str.txt` 另記普通／簡化 STR、位置和時間軸聲音事件。`prims/` 與 `world_fx/` 另外處理程式化效果。 | 技能命中聲音可獨立於圖像資源。對照時要讀被事件選中的資料列，單用效果 ID 或出現次數容易把舊資料、替代路徑及不同時機混在一起。 [表載入](../../../../upstream/rustnarok-client/src/fx/effects.rs#L217) · [STR 時間軸](../../../../upstream/rustnarok-client/src/fx/world_str.rs#L81) |
| 音訊 | `Sound::play()` 以呼叫方提供的名稱讀 `data/wav/`，將未找到或無法解碼收斂成 `None`；成功加入 mixer 時記錄 `sound_played`。Cargo 明列 Symphonia 的 `mp3`、`pcm`、`wav`。 | 資料表提供正確路徑才是本次關鍵。保留本專案 SDL3 播放器，診斷可參考 `sound_played` 並擴充錯誤原因。只看依賴宣告或日誌，無法確定某份 ADPCM 實檔能否播放，也無法證明喇叭可聽見。 [音效查找](../../../../upstream/rustnarok-client/src/sound.rs#L225) · [依賴](../../../../upstream/rustnarok-client/Cargo.toml#L23) · [控制端記錄](../../../../upstream/rustnarok-client/src/control.rs#L545) |

## 與本機問題逐項比對

| 案例 | 可查到的證據與判讀 |
| --- | --- |
| 冰箭術 `14`、效果 `26` | rustnarok 的資料表各自記錄命中 `51` 與命中前 `26`，效果 `26` 的 WAV 為 `effect/ef_icearrow%d`。本專案用 `--effect-test 26` 已看到 `BoltRain cold` 和音效播放記錄，適合當離線正例。這個探針不經技能封包。 [技能列](../../../../upstream/rustnarok-client/src/fx/effects.txt#L291) · [音效列](../../../../upstream/rustnarok-client/src/fx/effects.txt#L1593) |
| 連鎖閃電 `2214`／`2215` | rustnarok 仍有舊效果 `734` 與 `effect/chainlight`，同時在 `struck` 把兩個技能指向 `1638`，後者的 `world_str` 事件引用 `chainlight.wav`。本專案離線測 `734` 有載入 `chainlight.str` 的 trace，音效 `effect/chainlight.wav` 顯示 `(skipped)`。三個本機 GRF 中實際存在的是 `data/wav/chainlight.wav`。這是資料路徑差異；完整換到 `1638` 還涉及新版 STR、事件選擇和時序，不應只更換 ID。 [舊音效](../../../../upstream/rustnarok-client/src/fx/effects.txt#L1982) · [命中規則](../../../../upstream/rustnarok-client/src/fx/effects.txt#L4494) · [新版 STR 聲音](../../../../upstream/rustnarok-client/src/fx/world_str.txt#L421) |
| Crimson Rock `2211` | `effects.txt` 保留 `727` 的 `effect/crimson_r`，也另有 `hitwav 2211 crimson_r`。本機 GRF 只有 `data/wav/crimson_r.wav`，因此可優先驗證將音效路徑修正到根目錄，或用技能命中事件提供獨立聲音。兩條方案都要測單次命中只播一次。 [效果映射](../../../../upstream/rustnarok-client/src/fx/effects.txt#L674) · [舊音效](../../../../upstream/rustnarok-client/src/fx/effects.txt#L1979) · [命中音效](../../../../upstream/rustnarok-client/src/fx/effects.txt#L5942) |
| 安全之壁 `13`／`315` | rustnarok 的兩個效果列都使用 `safetywall`。本專案本次檔表檢查發現效果 `13` 會拼成 `data/texture/effect/effect/safetywall.str` 且無檔案；既有線上安全之壁紀錄使用 `315` 並曾看到畫面。兩個 ID 要各自重跑，單一錯誤路徑不足以認定所有安全之壁施放都失敗。 [rustnarok 效果 13](../../../../upstream/rustnarok-client/src/fx/effects.txt#L34) · [效果 315](../../../../upstream/rustnarok-client/src/fx/effects.txt#L157) · [本專案實測](../../../1-guide/103-tools-usage.md#41-線上模式--online) |
| Renovatio `2050` | rustnarok 有 `skillwav 2050 effect/AB_renovatio`。本機三個 GRF 查不到這個 basename。這是有外部規則可對照、目前資源仍缺的例子。先記錄缺檔，待取得對應版本資料再驗證。 [技能音效列](../../../../upstream/rustnarok-client/src/fx/effects.txt#L5939) |

本機資料先前盤點有 91 個技能引用的效果 ID 無效果定義。按本專案路徑規則展開資料表後，536 個相異 WAV 路徑中有 9 個不在 GRF 上的指定位置，1,204 個 STR 路徑中有 5 個不存在。這些是靜態路徑比對，未涵蓋 STR 裡的全部貼圖、程式化效果的資源與現場封包序列。檔案存在也仍須通過解碼與播放。[本專案效果排程與查找](../../../../ro_client/src/render/render_effects.cpp#L83) · [既有覆蓋紀錄](../../../4-status/42-coverage/422-mechanics-coverage.md)

## 落地順序與驗收

1. **先修對得上的資料。** 為 `734`、`727` 和 `13` 建立版本化的資源路徑 fixture。保留原始來源名稱，根目錄 fallback 限於已確認替代檔案的項目。驗收時比對候選路徑、找到的 GRF、解碼結果和是否只排入一次。
2. **再核對實際技能事件。** 以冰箭術、連鎖閃電、Crimson Rock 和安全之壁各測一次線上施放，依技能 ID、事件名稱、效果 ID、目標與最終路徑記錄。先看 `--effect-test` 的資源隔離結果，再看線上 trace，便能定位到事件或素材。
3. **用可控制的時間驗證動畫與聲音。** rustnarok 的測試介面可以暫停、步進，並紀錄聲音加入 mixer 的時點。本專案可先沿用 `--effect-shot-ms` 與現有測試工具，在固定鏡頭和時點比對畫面，另外對 cue 順序、延遲、去重和取消詠唱寫離線測試。 [控制介面](../../../../upstream/rustnarok-client/src/control.rs#L63) · [音效事件](../../../../upstream/rustnarok-client/src/control.rs#L545) · [本專案用法](../../../1-guide/103-tools-usage.md)
