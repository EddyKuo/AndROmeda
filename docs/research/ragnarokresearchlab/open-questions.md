# Open Questions（原站標示未知／未完成／待研究）

彙整原站以 `:::info`（佔位）、`:::caution`（未驗證／推測）、「More research is needed」、「TBD」、「(?)」、「unknown」標註的項目。路徑相對於 `upstream/ragnarokresearchlab.github.io/`。另附本整理時發現的原站表格不一致（標「本整理發現」）。

## A. 整頁佔位（完全沒內容）

| 項目 | 原始檔 |
|---|---|
| EZV 格式 | `docs/file-formats/EZV.md` |
| LUB 格式 | `docs/file-formats/LUB.md` |
| **RSM 格式（3D 模型）** | `docs/file-formats/RSM.md` |
| **STR 格式（特效）** | `docs/file-formats/STR.md` |
| Arcturus INI / RMA / RSA / RSX / SCR | `docs/arcturus/*.md` |
| Arcturus 總覽的 Objectives / Limitations / Prerequisites | `docs/arcturus/01-index.md` |
| 伺服器訊息處理（Message Handling） | `docs/game-mechanics/02-world-state-updates.md` |
| 跨伺服器溝通（Cross-Server Communication） | 同上 |
| **尋路（Pathfinding）** | `docs/game-mechanics/03-movement-and-pathfinding.md` |
| GRF 1.2（fRO）、GRF 1.3（2003 iRO Beta） | `docs/file-formats/GRF.md` |

## B. 檔案格式

| 問題 | 原始檔 |
|---|---|
| ACT 版本 byte 為何 minor/major 顛倒 | `docs/file-formats/ACT.md` |
| ACT `UnusedMysteryBytes[32]`（frame）、`UnusedHeaderField[10]`、錨點 `UnusedMysteryBytes[4]` 與 `UnknownFlag` 的意義 | 同上 |
| ACT 在 Arcturus／舊 client 是否有 `atk`、`.wav` 以外的事件 | 同上 |
| 只有身體錨點生效、其他錨點「似乎」被忽略 | 同上 |
| GAT 其他地形類型（0/1/5 以外）是否影響 client 碰撞 | `docs/file-formats/GAT.md` |
| GAT 1.3 水面旗標的用途；原文遮罩描述（`0x08` vs 實際 `0x80` 高位 byte）有歧義（本整理發現） | 同上 |
| GND 無版本 cube 中值恆為 `1` 的 TBD 欄位 | `docs/file-formats/GND.md` |
| GND 1.6 只有未驗證資料，無已知檔案 | 同上 |
| GND lightmap `PixelFormat` 似乎被忽略 | 同上 |
| GND 1.9 中「原始那份」水面設定的用途（猜測是 u,v 為 0 時 fallback） | 同上 |
| GND 1.8 多水面時後續 float 是否為各平面 WaterLevel（從未出現） | 同上 |
| 本整理發現：GND 1.7 header offset（Scale 後應為 18 而非 16）、surface 表 56 vs 實際 40 bytes、無版本 cube 表標 28 vs 欄位合計 68 bytes、lightmap slice offset 欄不精確 | 同上 |
| RSW `MapBoundaries`（Top/Bottom/Left/Right）意義不明、似未使用 | `docs/file-formats/RSW.md` |
| RSW 2.3、2.4 有無結構變化 | 同上 |
| RSW 2.5 `UnknownRenderFlag`、2.6.162 模型多出的 `uint8` 的意義 | 同上 |
| RSW `AnimationTypeID` 是否有 0/2 以外的值 | 同上 |
| RSW 模型 `CollisionFlags`、`NodeName` 確切語意 | 同上 |
| RSW 音源 `Width`/`Height` 是否用於衰減 | 同上 |
| RSW 粒子 `LaunchParameterA～D` 需逐特效研究 | 同上 |
| 本整理發現：RSW 2.1 表格漏列 ini/gnd/gat/src 檔名欄位 | 同上 |
| GRF PAK record `Type`（1 檔案／2 目錄？） | `docs/file-formats/GRF.md` |
| GRF 2.0 entry `Type`（raw／壓縮／加密？）、`ScramblingSeed` 用途 | 同上 |
| PAL：「接近」透明色的顏色是否也透明（未驗證） | `docs/file-formats/PAL.md` |
| IMF 實際繪製方式、`DrawLayers` 語意、用途是否多餘 | `docs/file-formats/IMF.md` |
| GR2 Oodle-0 算術編碼細節、data track 壓縮參數 | `docs/file-formats/GR2.md` |
| GR2 段落 2～6 的內容（全部是推測） | 同上 |
| 尚無不依賴 `granny2.dll` 的 GR2 實作 | 同上 |

## C. 渲染

| 問題 | 原始檔 |
|---|---|
| Models、Sprites、UI 的管線階段（尤其 lightmap 是否參與）只是推測 | `docs/rendering/scene-lighting.md` |
| diffuse 相乘時是否忽略 alpha；colormap 相加後是否 clamp | 同上 |
| `mapobjlighttable.txt`（RSM 物件光照）機制壞掉或未使用 | 同上 |
| 水面以外的 blend mode（2D 特效、sprite 等） | 同上 |
| 垂直 FOV 15° 來自 curiosity 的說法，未獨立驗證 | `docs/rendering/camera-controls.md` |
| far plane「似乎」在 1500 | 同上 |
| 固定視角地圖與高垂直角的 clamp 規則（`abbey01` 4 vs 5 步） | 同上 |
| 水平旋轉是否依螢幕尺寸正規化 | 同上 |
| Zoom 精確最小距離、步距、最大距離（classic/Renewal 皆不確定） | 同上 |
| ACT 用 interval 的原因（推測為固定時脈狀態機） | `docs/rendering/animation-systems.md` |
| Map 座標原點描述（「以世界原點為中心」與「原點在西南角」）原文略矛盾（本整理發現） | `docs/rendering/02-coordinate-systems.md` |
| GR2 與 RSM 座標系的確切關係與縮放 | 同上 |

## D. 遊戲機制

| 問題 | 原始檔 |
|---|---|
| 20 ms tick 來自無法驗證的第三方說法（有間接佐證） | `docs/game-mechanics/02-world-state-updates.md` |
| 過載時是否有對策（caution：推測沒有） | 同上 |
| 移動速度單位與「先抵達後動畫」（caution：未驗證）；統計數字需審查 | `docs/game-mechanics/03-movement-and-pathfinding.md` |
| 輸出事件早於狀態轉移的推論（caution：純推測） | `docs/game-mechanics/04-creature-ai.md` |
| 多個 input/output 事件語意帶 `(?)`：`ARENASTART_IN`、`ENERGY_RECHARGED_IN`、`G_CHARACTER_*`、`LOWERLEVEL_INSIGHT_IN`、`TOUCHED2_IN`、`TOUCHEDNPC_IN`、`NONE_OUT`、`REVENGE_*_OUT`、`TRY_REVIVAL_OUT` 等 | 同上 |
| 完整 AI preset 清單（≥ 27 種）未整理 | 同上 |
| emote 在施法被打斷時是否仍觸發 | 同上 |
| 官方是否曾啟用 monster talk | 同上 |
| `IF_TRICKCASTING` 意義不明；`IF_SKILLUSE` 是否須造成傷害；`IF_RUDEATTACK` 確切條件 | 同上 |
| Fire Wall 擊退方向（TBD） | `docs/game-mechanics/effects/fire-wall.md` |

## E. Arcturus ADP

| 問題 | 原始檔 |
|---|---|
| predictor 是否有種子 | `docs/arcturus/ADP.md` |
| 溢位 clip 的處理、遊戲播放前是否改動樣本 | 同上 |
| 與 MP3 OST 波形差異是否僅因壓縮方式 | 同上 |

## F. 社群資料

| 問題 | 原始檔 |
|---|---|
| Hercules、rAthena、編輯工具的首次公開日期（TBD）；多個工具原始碼是否公開（?）；rust-ro 狀態 | `docs/community-projects.md` |
