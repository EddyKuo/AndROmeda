# Community Projects（社群專案）

來源：`docs/community-projects.md`；各格式頁「References」段落

更完整的 repo 清單：<https://github.com/RagnarokResearchLab/CommunityProjects>（mirror）

## 第三方 client（依首次公開時間）

| 名稱 | 語言 | 首次公開 | 備註 |
|---|---|---|---|
| Shinryo's Custom Client | C++（Ogre3D） | — | rathena 論壇宣布，未釋出 |
| curiosity's "Sakexe" | C++ | — | rathena 論壇宣布，未釋出 |
| OpenRagnarok（open-ragnarok/open-ragnarok） | C（SDL） | 2008-07-11 | |
| Fimbulwinter Client（greenboxal/fimbulclient） | C++（OpenGL） | 2012-09-29 | |
| RagnarokJS（GodLesZ/rangarok-js） | JavaScript（瀏覽器） | 2013-08-21 | |
| roBrowser（vthibault/roBrowser） | JavaScript（瀏覽器） | 2013-10-22 | 延續為 **MrAntares/roBrowserLegacy**（本機 `upstream/roBrowserLegacy/`） |
| Dolori（gitlab Dolori/Dolori） | C++（OpenGL） | 2017-08-15 | 有 IMF 解碼器 |
| Aesir（Temtaime/aesir） | D | 2017-12-20 | |
| UnityRO（guilhermelhr/unityro） | C#（Unity） | 2018-04-24 | 延續為 def-not-a-game-studio/unityro-core |
| Rustarok（bbodi/rustarok） | Rust（OpenGL） | 2019-05-29 | 不算 RO client，但相關 |
| RagnarokRebuild（Doddler/RagnarokRebuild） | C#（Unity） | 2020-03-02 | 延續為 RagnarokRebuildTcp |
| Midgarts Client（drgomesp/midgarts） | Go | 2020-11-04 | |
| Korangar（vE5li/korangar） | Rust（Vulkan） | 2021-08-05 | 有 ACT/SPR 解碼器（MIT） |

## 伺服器模擬器

| 名稱 | 語言 | 首次公開 | 備註 |
|---|---|---|---|
| Hercules（HerculesWS/Hercules） | C/C++ | TBD | 2023 年兩大主流之一（本機 `upstream/Hercules/`） |
| rAthena（upstream/rathena/rathena） | C++ | TBD | 2023 年兩大主流之一（本機 `upstream/rathena/`） |
| RagnarokRebuild/Tcp | C#（Unity） | 2020-03-02 | 似乎只能配合其 Unity client（?） |
| rust-ro（nmeylan/rust-ro） | Rust | 2021-08-22 | 新的實驗性模擬器，狀態不明（?） |

原作者坦言對早期模擬器歷史不熟。

上表照 RRL 原文記錄。RagnarokRebuildTcp、rust-ro 和其他模擬器在 2026-12-08 的授權與狀態，見 [502-references.md §4.1](../../502-references.md)。

## 編輯工具

| 名稱 | 語言 | 備註 |
|---|---|---|
| GndEdit（dotalux.com） | ? | 原始碼可能不公開（?） |
| BrowEdit（Borf/browedit） | C++ | 延續為 Borf/BrowEdit3 |
| GRF Editor | C# | 原始碼可能不公開（?） |
| ACT Editor | C# | 原始碼可能不公開（?） |
| STR Editor | C# | 原始碼可能不公開（?） |

首次公開時間皆 TBD。

## 文件

- ximosoft 的 RO Laboratory（web.archive.org 存檔）——早期技術資料，直接啟發 RRL
- RFF / RGM：RRL 前身（rdw-archive/RagnarokFileFormats、rdw-archive/RagnarokGameMechanics），現在主要是歷史價值
- 其他被引用的外部資料：FlavioJS `eathena-devel-FlavioJS/client/file_formats/gnd.txt`、openkore wiki「Field file format」、rAthena wiki「RGZ」、Tiera 的 GRF 2.0 說明、OpenGR2 wiki、Hercules `doc/mob_db_mode_list.md`、`doc/effect_list.md`、Kokotewa RO database／blog、irowiki、Ragnarok Travels、mist.in actOR 舊 ACT 規格、neatocool 地形說明（archive）

## 各格式頁列出的「仍在維護」解碼器

| 格式 | 實作 |
|---|---|
| ACT | roBrowserLegacy `src/Loaders/Action.js`（GPL）、Korangar `src/loaders/action/mod.rs`（MIT）、RagLite `Core/FileFormats/RagnarokACT.lua`（MPL） |
| SPR | roBrowserLegacy `src/Loaders/Sprite.js`、Korangar `src/loaders/sprite/mod.rs`、RagLite `RagnarokSPR.lua` |
| IMF | Dolori `src/Files/ImfRes.cpp`（GPL）、RagLite `RagnarokIMF.lua` |
| RSW 光照 | RagLite `RagnarokRSW.lua`（基於 Borf、FlavioJS） |
| 地形光照 shader | RagLite `TerrainGeometryShader.wgsl` |

RRL 自家工具：**RagLite**（RagnarokResearchLab/RagLite，LuaJIT + WebGPU，研究用，非完整 client）。
