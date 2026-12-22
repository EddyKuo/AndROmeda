# docs/5-research/51-foundations

專案初期的研究與技術選擇，編號 511～519：rAthena 的版本支援和架構、社群資源、素材的法律問題、引擎選型、地圖製作方式和 C++ 路線圖。

| 編號 | 文件 | 內容 |
| --- | --- | --- |
| 511 | [rAthena client 版本支援與新封包追蹤](511-rathena-client-support.md) | 版本支援、新封包怎麼追 |
| 512 | [rAthena 架構觀察與開源生態](512-rathena-architecture.md) | 架構觀察與開源生態 |
| 513 | [社群比較](513-community-and-sources.md) | ROLab 和國外社群 |
| 514 | [素材與法律](514-new-game-assets-legal.md) | 用 RO 素材和紙娃娃系統做新遊戲的可行性 |
| 515 | [引擎選型](515-engine-choice.md) | ImGui、SDL3、SFML 3、Godot |
| 516 | [用 Blender 做 3D 地圖](516-3d-maps-blender.md) | 3D 地圖製作 |
| 517 | [用 RO 素材自製引擎](517-rebuild-with-ro-assets.md) | 不用官方 client 的做法 |
| 518 | [GRF 解包工具](518-grf-extraction-tools.md) | GRF／GPF／RGZ／THOR 的開源解包與讀取工具 |
| 519 | [C++ 技術棧與路線圖](519-cpp-stack-and-roadmap.md) | 技術選擇與三個階段 |

## 從哪裡開始看

想知道為什麼用 C++20、SDL3 這套技術，看 515 和 519。想知道程式從研究怎麼走到現在，看 [202](../../2-dev/202-from-research-to-programs.md)。

## 怎麼修改

這些是當時的研究結論，內容以文件寫的日期為準。新的研究寫成新文件。51 已經有 9 份，新文件要放到其他小分類或開新的小分類（見 [文件總索引](../../README.md) 的編號規則），並加進 [5 研究](../README.md)。改完執行 `python tools/docs/build_index.py`。

## 相關文件

- [501 參考專案的版本](../501-repos.md)
- [502 社群資源](../502-references.md)
