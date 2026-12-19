# 338 表情泡泡的位置（2026-12-08）

使用者回報：打 `/!` 之後，驚嘆號泡泡畫在頭上很高的地方，比原版高很多（手冊截圖 `assets/manual/37_emote.png`）。分支 `fix/emote-anchor`。

## 1. 原本的做法和問題

`ro_client/src/render/render_overlays.cpp` 把表情畫在 `heads` 的位置再往上 78 個螢幕像素。`heads` 是身體圖的頂端（`render_labels()` 用 `origin_y` 往上抬，再減 4），所以泡泡等於從頭頂再往上 78 px。這個 78 沒有出處；而且它是固定的螢幕像素，鏡頭拉遠拉近都不會跟著縮放。

實測（舊版 `dist/ro_client.exe`）：SkillTest1 的泡泡中心在頭頂上方約 140 個螢幕像素；prt_fild07 的蝗蟲（Rocker）自己做表情時，泡泡也離頭頂約 140 px，看起來像飄在空中。

## 2. 參考來源

| 來源 | 做法 |
| --- | --- |
| roBrowserLegacy `src/Engine/MapEngine/Entity.js` `onEntityEmotion`、`onEntityQuestNotifyEffect` | 表情和任務圖示都用 `head: true` 掛在單位身上 |
| roBrowserLegacy `src/Renderer/Entity/EntityAttachments.js` `renderAttachment`（第 301 行） | `head: true` 時位置是 `(0, -100)`，從**腳底**算起，單位和身體圖層一樣是精靈像素（`SpriteRenderer.js` 的 `offset / 175 * 5`，一格 35 px） |
| `emotion.act`（twRO `data.grf`，`data/sprite/이팩트/emotion.act`，版本 2.05） | 圖層自己的位移很小：action 0 第 0 格 `(-9, -10)`，後面幾格 `(-9, -7)`；沒有錨點（anchor）。泡泡中心就在掛點附近 |
| rustnarok-client `src/head_marks.rs` `ANCHOR = 20.0`（MIT） | 從腳底往上 20 個世界單位。`world.rs` 的 `SPRITE_SCALE = CELL / 35`（一格 5 單位、35 px），等於 140 px 的世界高度；鏡頭俯角 40–50 度（`main.rs` 的 `pitch_in 40`、`PITCH_RESET 50`）投影後約 90–107 px（推論：投影換算是我們算的，原始碼沒寫） |

兩邊都是「從腳底往上約 100 精靈像素」，不是從頭頂再往上。roBrowserLegacy 是 GPL，只參考行為，程式是自己寫的。

## 3. 修正

- 新檔 `ro_client/src/world/emotion_anchor.hpp`（不依賴 GL）：`lift_px = 100`，以及 `screen_over_feet()`：把腳底座標轉到眼座標，沿鏡頭的上方向抬 `lift_px * sprite_scale`，再投影到螢幕。做法和 `render_labels()` 抬名字的方式一樣，所以會跟著鏡頭遠近縮放。
- `render_labels()` 算 `heads` 時一併算 `emotion_spots`；表情（`ZC_EMOTION`）和 NPC 的任務圖示（`ZC_QUEST_NOTIFY_EFFECT`）都改畫在 `emotion_spots`，ACT 的 (0, 0) 對在這個點上，圖層位移照 ACT。
- rustnarok-client 的任務圖示另外往左移 3 單位（`quest_anchor`），roBrowserLegacy 沒有。這次沒跟進。

## 4. 驗證

- 單元測試 `ro_emotion_anchor_test`：`lift_px` 是 100；俯角 30、45、60 度時泡泡都在腳底正上方（x 不變）；和 80 px 高的身體頂端比例是 100:80；鏡頭距離加倍時抬高的螢幕像素減半；畫面邊上的單位泡泡在自己腳底上方；在鏡頭後面時不畫。
- 全部 81 項 ctest 通過；`--list-modules --check`、`--list-handlers --check` 都通過。
- 實測：skilltest1，腳本 `<tmp>/emote_check.py`（沒進 git）。在 prontera 156,191 打 `/!`、`/?`、`/lv` 各拍一張，再到 prt_fild07 等蝗蟲自己做表情（`mob_skill_db.txt` 的 `Rocker@NPC_EMOTION,idle`），拍三張。舊版和新版各跑一次：
  - 修正前：`assets/emote-anchor/before/`（`hero_surprise.png`、`hero_question.png`、`hero_heart.png`、`unit_emotion_0..2.png`）
  - 修正後：`assets/emote-anchor/after/`（同樣檔名）
  - 新版的泡泡貼在頭頂上方：SkillTest1 的泡泡下緣碰到頭髮上方的名字列；蝗蟲的泡泡在牠的名字旁、頭頂上方約 35 px（目測）。
  - 兩次的 `report.json` 都是 `restored_equal: true`。
- 手冊截圖 `assets/manual/37_emote.png` 用新版重拍。

## 5. 還沒做的

- 名字和 HP 條：這個 client 把它們畫在頭頂上方，原版畫在腳下。照原版的 100 px，泡泡會蓋到名字列，所以 `render_labels()` 畫完名字後，用 `emotion_anchor::above_labels()` 把泡泡往上移，讓泡泡下緣停在名字上方（`below_anchor = 8`，由 emotion.act 的位移 -10 和泡泡約 32 px 高推算，推論）。本來就比名字高的泡泡不動。2026-12-08 用同一支檢查腳本重拍，`/!`、`/?`、`/lv` 的泡泡都在名字正上方，沒有蓋到，截圖在 `assets/emote-anchor/after2/`，資料庫還原後和快照一致。
- 泡泡圖是用 `draw_overlay` 畫的固定大小，不會跟鏡頭遠近縮放，原版的會。這次沒改，也沒有和原版比對大小。
