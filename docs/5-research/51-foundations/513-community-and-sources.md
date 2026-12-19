# 513 社群比較：ROLab vs 國外

> 研究期間：2023-06 起整理繁中與國外社群生態｜最近更新：2026-12（核對社群套件與活躍現況）

## ROLab（rolab.org，繁中）

- Discuz! X3.2，約 2.7 萬帖、2.8 萬會員；帖子內文需登入，下載多需「肝指數」購買。
- 肝指數取得：信箱驗證 +10（一次）、每日登入 +1、研究幣儲值（台幣 1:1，不退款）。一般版發文扣 3 點。

| 套件 | Source | 備註 |
| --- | --- | --- |
| rathena 2026-05-07 中文化 Linux 版（billy8080，2 點） | 有，完整 | 可用 VS 開 `rathena.sln` 自編 Windows 版 |
| POPLAB rAthena 繁中 V2.0.6（5 點） | 幾乎確定沒有 | 已編譯 Windows x64 binary；PACKETVER 20250716；有「防護」與新增道具限制；不符 GPL |
| POPLAB v1.0.0 | 不確定 | 付費區明寫「無下載點，請勿購買」 |
| iRO 2025-04-16 中文化補丁（2 點） | — | client 本體官方原檔；補丁為翻譯 lua/lub，itemInfo 不完整 |
| KRO 繁中客戶端 V2.0.6（POPLAB） | — | 中文 itemInfo 不公開，登入器改過被防毒報毒 |

Client（Ragexe）本身是 Gravity 閉源 binary，任何包都不會有 source；可改的只有 exe patch、GRF 資料、Lua/Lub 三層。

## 國外社群

| 社群 | 定位 |
| --- | --- |
| rathena.org 論壇 + Discord（約 6,000 成員） | 主要大本營；Client Releases、Source、Script 分區 |
| Hercules（herc.ws） | NEMO 系 patcher 討論；活躍度低於 rAthena |
| 日文：ROエミュ鯖 wiki + 5ch | auriga + rAthena 雙線；有私服合法性討論 |
| GitHub 開源專案 | rAthena、roBrowserLegacy、WARP、OpenKore、Ragnarok Research Lab、rpatchur、BrowEdit3 |

可重現發布的範例：[ragnarokoffline.github.io](https://ragnarokoffline.github.io) 把 WARP、原始 exe、patch profile 一起附上，讓使用者自行 diff。

## 建議

研究主線：rathena.org Discord（問問題）+ GitHub rAthena（server）+ WARP（自行 patch）+ Ragnarok Research Lab（client 格式）+ roBrowserLegacy（client 封包實作）。ROLab Linux 版僅作中文化資料參考。
