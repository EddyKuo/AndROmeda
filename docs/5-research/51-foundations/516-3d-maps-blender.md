# 516 Claude + Blender 做 3D 地圖

> 紀錄日期：2026-05（配合 Blender Lab MCP 推出後評估）

結論：做 RO 風格的原創地圖可行；1:1 還原 RO 地圖屬衍生著作，不可行。若要沿用 SFML，採「Blender 預渲染背景」方案。

## Claude ↔ Blender 連接

- 官方：Blender Lab MCP server，2026-04-28 隨 Anthropic 九個創作類 connector 推出；需 Blender 5.1+。
- 社群：blender-mcp / mcp-for-blender，`claude mcp add blender uvx mcp-for-blender`。
- 或不接 MCP：Claude 寫 `bpy` 腳本，以 Blender headless 模式執行。

| 擅長（腳本化／程序化） | 不擅長（美術判斷） |
| --- | --- |
| 高度圖／規則生成方格地形（每格四角高度，類 RO GND） | 手工雕刻、精細造型 |
| 依設計擺放建築、樹、路燈 | 手繪貼圖 |
| 程序化低多邊形建築 | 整體美感與風格一致性 |
| 自動產生可行走格子（類 GAT）、碰撞、光照烘焙、批次匯出 | |

貼圖先用 CC0（Poly Haven、ambientCG）；特殊 props 請美術或用 AI 3D 生成草模再整理。

## 呈現方案

| 方案 | 做法 | 引擎 |
| --- | --- | --- |
| A. 預渲染背景（推薦搭 SFML） | Blender 固定 45° 斜俯視輸出背景圖 + 深度圖／遮擋遮罩 + 可行走格子 JSON；遊戲內全 2D | SFML |
| B. 即時 3D + 2D billboard 角色（RO 原作法） | Blender 匯出 glTF，執行期渲染 3D 地形，鏡頭可旋轉 | SDL3 + 自製 renderer，或 Godot |

方案 A 犧牲鏡頭旋轉，換來沿用 SFML、美術品質由 Blender 決定、執行期輕量。

## 驗證步驟

1. `bpy` 腳本程序化生成小廣場（方格地形、幾棟低多邊形建築、樹）。
2. Blender 固定視角輸出背景圖、遮擋遮罩、格子資料。
3. SFML 紙娃娃預覽器載入，角色可行走並被建築遮擋。

待確認：Mac 上是否已裝 Blender（版本需 5.1+ 才能用官方 MCP）。
