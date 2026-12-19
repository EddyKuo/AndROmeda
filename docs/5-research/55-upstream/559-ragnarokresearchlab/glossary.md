# Glossary（術語表）

來源：`docs/glossary.md`；另補充其他頁面中出現、有特定意義的詞（標註出處）。

## 原站術語表

| 術語 | 意義 | 例子 | 別名 |
|---|---|---|---|
| **Actor** | 遊戲世界中獨立存在的實體 | 玩家角色、怪物、技能物件、地上物品 | Entity、Game Object、Ingame Actor、Game Actor |
| **Area of Effect (AOE)** | 技能物件影響的地表區域（效果本身或其範圍） | Storm Gust、Quagmire | Ground Effect |
| **Area of Interest (AOI)** | actor 周圍大致圓形的「視野」；伺服器只提供此半徑內的資訊 | | |
| **Aura** | 綁在特定 actor 上、有持續時間的增益／減益 | Blessing、Kyrie Eleison、Provoke | Status Effect、Effect State（常縮寫 `EFST`） |
| **Friend (Creature)** | 同類、設定為在 AOI 內有玩家攻擊時協助同伴的生物 | | Ally |
| **Minion** | 被其他實體（通常是 boss）召喚的生物；通常隨之消失、不掉寶 | | Slave |
| **Parent (Creature)** | 召喚者（通常是 boss），minion 與之連結 | | Master、Summoner |
| **Unit** | 「有知覺」的 actor（排除技能物件、物品等人工 actor；實作細節） | 玩家、生物、NPC | |
| **Zone Server** | 執行持久遊戲世界模擬的伺服器程式 | | World Server |

## 其他頁面出現的專門用語

| 術語 | 意義 | 出處 |
|---|---|---|
| Tile | GAT 的一格，遊戲邏輯基本單位，5 world units | `docs/rendering/02-coordinate-systems.md` |
| Cube / Surface | GND 的 2×2 tile 區塊；cube 最多定義 TOP/NORTH/EAST 三個 surface | `docs/rendering/03-ground-mesh.md` |
| `GROUND` / `WALL` | surface 的兩種類型（上表面／牆） | 同上 |
| World units / Normalized | 世界單位；normalized = ÷5（1 tile = 1） | 同上 |
| Colormap / Shadowmap | lightmap 的 RGB（彩色光）／alpha（AO 陰影） | `docs/rendering/03-ground-mesh.md`、`scene-lighting.md` |
| Interval | ACT 影格時間單位，1 interval = 24 ms | `docs/rendering/animation-systems.md` |
| AI preset | 指派給生物的一組 FSM 狀態轉移 | `docs/game-mechanics/04-creature-ai.md` |
| Skillset | 每種怪依 AI 狀態與機率使用技能的規則表 | 同上 |
| BMP segment / TGA segment | SPR 中索引色／truecolor 圖片區段 | `docs/file-formats/SPR.md` |
| Classic / Renewal | Renewal 大改版之前／之後；Game Mechanics 只談 classic | `docs/game-mechanics/01-index.md` |
| Aegis | 官方伺服器軟體（與 *Athena 模擬器對照） | `docs/game-mechanics/02-world-state-updates.md`、`03-movement-and-pathfinding.md` |
