# 515 引擎選型：ImGui、SDL3、SFML 3、Godot

> 初稿：2024-04｜2025–2026 補齊 SDL3／SFML 3 正式版評估

結論：純 2D 紙娃娃遊戲、目標 PC → **SFML 3 + imgui-sfml**；需 3D 地圖／Metal／Web → SDL3 + 自製 renderer；最重交付速度 → Godot。

## Dear ImGui

- 是 immediate-mode GUI 函式庫，不是引擎：無渲染、資源、動畫、音效、網路。
- **適合**：素材檢視器（SPR/ACT 播放、錨點、PAL 預覽）、紙娃娃疊圖測試台、地圖格子／資料表編輯、執行期除錯面板（AOI、封包 log、timer、實體）。
- **不適合**：sprite／地圖渲染、玩家 UI（換皮、九宮格、動畫、拖放）、進階中文排版、手把觸控。

## SFML 3

2024-12 發布，C++17 必要，音效後端改 miniaudio。

| 需求 | SFML 對應 |
| --- | --- |
| Sprite 疊圖 | `sf::Texture` / `sf::Sprite`，`sf::RenderTexture` 先合成紙娃娃 |
| 批次繪製 | `sf::VertexArray` + atlas，一次 draw call |
| 調色盤換色 | `sf::Shader`（GLSL）：索引色 sprite + PAL 1D 查表貼圖 |
| 中文 | `sf::Text`（FreeType，字形按需產生） |
| 連線 | `SFML::Network` TCP socket / packet |
| 工具 UI | 官方 imgui-sfml（master 分支針對 SFML 3） |

限制：
1. 只有 OpenGL 後端（macOS 停在 4.1、已棄用但可用）；多後端尚未實作。
2. 無 3D。
3. 一個 `sf::Sprite` = 一次 draw call，大量角色需改 `VertexArray` 批次。
4. Win/Mac/Linux 穩；iOS/Android 弱；無 Web。

## SDL3

- 平台層（視窗、輸入、音效、GPU API 在 Mac 走 Metal）；sprite batcher、renderer 需自寫。
- 遊戲 UI 可用 RmlUi；ImGui 做工具。適合學引擎架構、需完全掌控或 3D。

## Godot（MIT）

- 內建 2D 分層、動畫、UI、多語系；紙娃娃可用多個 `Sprite2D`；寫 importer 轉 SPR/ACT。交付最快。

## 第一個里程碑

SFML 3 + imgui-sfml 紙娃娃預覽器：讀 SPR/ACT/PAL（或先用 LPC 素材），切換身體／頭／頭飾／武器、8 方向、各動作；SFML 負責疊圖與 palette shader，ImGui 負責選單。CMake FetchContent 拉 SFML 3 與 imgui-sfml。
