# Korangar 技能特效與音效對照

2026-12-06 靜態核對本機子模組 `639eaabfeb6901b68697739ea84f7375e4c26783`。本頁聚焦技能與音效。整體 workspace、網路及渲染架構見[技術分析](analysis.md)，技能行為案例見 [rustnarok-client 對照](../554-rustnarok-client/skill-effects-audio.md)。本次未建置或執行上游客戶端。[上游固定版本](https://github.com/vE5li/korangar/tree/639eaabfeb6901b68697739ea84f7375e4c26783)

## 從封包到效果

| 路徑 | Korangar 在此版本的行為 | 與本專案的比較 |
| --- | --- | --- |
| 技能傷害 | `DisplaySkillEffectAndDamagePacket` 註冊成 noop。 | `ro_client` 的傷害處理已有施放動作、受擊及資料表 cue。要核對哪個技能在命中時該播哪個效果，rustnarok 的事件分支提供較多對照材料。 [Korangar 封包處理](../../../../upstream/korangar/korangar-networking/src/packet_versions/version_20220406.rs#L536) · [本專案處理](../../../../ro_client/src/net/online_skills.cpp#L186) |
| 無傷害技能 | `DisplaySkillEffectNoDamagePacket` 轉成 `HealEffect`，遊戲層依回復量顯示數字。 | 本專案用技能 ID 查施放者、目標及成功效果。Korangar 的回血數字只能作為這條事件有被接收的對照。 [封包](../../../../upstream/korangar/korangar-networking/src/packet_versions/version_20220406.rs#L537) · [顯示](../../../../upstream/korangar/korangar/src/lib.rs#L1528) |
| 地面施放與技能單位 | `NotifyGroundSkillPacket` 是 noop。技能單位建立則可產生 Firewall 的 `firewall.str` 與 Pneuma 的 `pneuma1.str`，附帶光源，消失封包按 entity ID 清理。 | 這條路徑適合對照效果所有權。地面單位應隨伺服器物件出生和移除，避免換圖或物件消失後殘留。 [建立與移除封包](../../../../upstream/korangar/korangar-networking/src/packet_versions/version_20220406.rs#L788) · [遊戲端效果](../../../../upstream/korangar/korangar/src/lib.rs#L1723) |

Korangar 的封包基準是 `20220406`，本專案是 `20260219` Main。對照時從事件語意與生命週期著手，封包長度及欄位仍以各自的 rAthena 建置版本核對。 [Korangar 版本](../../../../upstream/korangar/korangar-networking/src/packet_versions/mod.rs) · [本專案版本矩陣](../../../1-guide/106-version-matrix.md)

## STR 與音訊的可參考做法

- **STR 載入和播放分開。** `ragnarok-formats` 負責解碼，`EffectLoader` 依路徑組裝圖層與材質並快取，遊戲物件保留 frame timer 和位置。Loader 已能回傳載入錯誤，但兩個地面效果入口仍用 `unwrap()`。本專案可沿用現有 STR 解析器，補上單次診斷與失敗快取，並讓其他圖層及音效繼續播放。 [STR 格式](../../../../upstream/korangar/ragnarok-formats/src/effect.rs) · [EffectLoader](../../../../upstream/korangar/korangar/src/loaders/effect/mod.rs#L21) · [本專案 STR 載入](../../../../ro_client/src/render/render_effects.cpp#L1324)
- **播放錯誤可區分檔案階段。** `korangar-audio` 的 debug 路徑會區分找不到檔案、解碼失敗或播放失敗。這比本專案 trace 的單一 `(skipped)` 更容易定位。可先改善 trace，保留現有 SDL3 後端。 [音訊載入診斷](../../../../upstream/korangar/korangar-audio/src/lib.rs#L839) · [播放診斷](../../../../upstream/korangar/korangar-audio/src/lib.rs#L682) · [SDL 音效](../../../../ro_client/src/audio/audio.cpp#L18)
- **環境音與技能聲源分開管理。** Audio engine 有一般音效與空間音效入口，角色動作可帶座標及範圍。地圖環境音另以位置和範圍登錄，並更新聽者位置。這適合參考長音效及地圖切換的清理規則。對近期技能無聲，先核對事件和 WAV 路徑，再評估更換音訊架構。 [空間音效介面](../../../../upstream/korangar/korangar-audio/src/lib.rs#L294) · [角色聲源](../../../../upstream/korangar/korangar/src/world/entity/mod.rs#L147)

## 建議驗證

1. 用自製事件序列測 Firewall 與 Pneuma 的建立、重複通知、移除和換圖，確認依同一技能單位 ID 管理效果，重複封包不會多建一份。
2. 用合法 STR、無檔案和解碼失敗三種資料輸入，記錄來源路徑與結果。再測同一事件含音效的情況，確認單一圖層失敗時仍會排程音效。
3. 在本專案的 `--trace` 比對「事件觸發、資源找到、解碼、排入播放」，用已知可播的冰箭作對照。這些測試可在 SDL3 上完成，無需引入 Korangar 的 wgpu 或音訊引擎。
