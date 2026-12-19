# open-midgard 參考筆記

> 來源：`upstream/open-midgard/`（GitHub `Sziadan/open-midgard` 的 clone，基準 `b750963`，2026-12-04）。2026-12-06 依使用者要求列入參考，當作唯讀參考。

- 一句話：C++ 重寫的 Ragnarok Online client，目標是 2008 年前後的經典（pre-Renewal）版本，介面用 Qt 6／QML，繪圖用 Vulkan，Windows MSVC 版另有 Direct3D（`upstream/open-midgard/README.md`）。
- 授權：GPL-3.0（`upstream/open-midgard/LICENSE`）。本專案只參考做法，不要複製程式碼。
- 狀態：README 寫可登入、建角選角、進地圖、移動、戰鬥、NPC 對話、商店、背包、裝備與倉庫；技能樹、快捷列、技能效果、傷害數字、狀態效果也已實作（`upstream/open-midgard/README.md` Current status）。
- 封包：送往 map server 的封包選 `packet_ver 23`（`2008-09-10aSakexe`），收包解析對齊 eAthena 2011 實際送出的格式（`upstream/open-midgard/PACKET_VERSION_ALIGNMENT.md`）。跟本專案的 PACKETVER 20260219 差很多，封包格式不能直接對照，見 [client-facing-notes.md](client-facing-notes.md)。
