# 236 twRO 任務攻略的線上來源

2026-12-15 查證。目的是替 ro_server 寫 NPC 任務腳本的自動走查（walkthrough），讓 `npc_coverage.py` 那種「選單廣度優先、深度 3」的 crawler 走不到的長任務鏈也有固定路徑可跑。走查目前的基準與做法見 本地閘門〈NPC bytecode 涵蓋率〉（未公開）。

這份是來源目錄：每個來源記網址、伺服器、語言、涵蓋範圍、細節程度、份量、新舊和轉載規則。各 EP 的年代與 rathena 腳本位置另見 [twRO 版本與任務年表](237-quest-history.md)。

**規則**：repo 只放網址、metadata 和自己的摘要，不抄任務文字。走查腳本裡的 NPC 名、座標、選項序號一律從 rathena 腳本或 twRO 客戶端資料取得，網路來源只用來確認流程和順序。理由見 §6。

## 1. 已知的三個來源

使用者先前已整理，這次不重查，只列出來。

| 來源 | 網址 | 摘要 | 轉載 |
| --- | --- | --- | --- |
| 銀雪的 RO 筆記本 | https://ro.ginyuki.com/ | 劇情任務、轉職 | 禁止轉載 |
| 仙境全書 | https://ro.ntome.com/ | 轉職攻略、伊甸園 150 個看板任務 | 註明出處可轉載 |
| 卡哞哞 任務筆記 | https://s010381.blogspot.com/ | 座標與步驟，2013–2022 | 未聲明 |

銀雪另有兩個子頁和本次任務直接相關：[TwRO 版本年表](https://ro.ginyuki.com/ep)（各 EP 的台服日期，見年表文件），以及 [Ginyuki's RO NEWS](https://ronews.ginyuki.com/)（2006-04 至 2026-10 的 kRO／jRO 翻譯與 twRO 公告，TwRO 分類 34 篇，EP／重大更新 27 篇；頁面聲明禁止轉載正文及截圖）。

## 2. 來源總表

「細節」欄的代號：**座**＝NPC 地圖座標、**序**＝步驟順序、**選**＝對話選項、**需**＝等級或道具需求、**獎**＝獎勵。「robots」欄是 2026-12-15 讀到的內容。

### 2.1 twRO 專屬（繁體中文）

| 來源 | 網址 | 涵蓋 | 細節 | 份量 | 新舊 | robots／條款 |
| --- | --- | --- | --- | --- | --- | --- |
| 巴哈姆特 RO 哈啦板（bsn=4212） | 板：https://forum.gamer.com.tw/B.php?bsn=4212 · 精華區：https://forum.gamer.com.tw/G1.php?bsn=4212 · 標籤搜尋：`search.php?bsn=4212&type=tag&q=任務` | 全時期。新手主線、EP13–EP21 主線與每日、伊甸園、轉生、轉職 | 依文章而定，好的攻略有座／序／選／需 | 精華區數千篇（推論，未逐頁點算） | 2002 至今，仍有新文 | robots 只禁 `/Bo.php`、`/embed.php`。WebFetch 會被回 403，curl 一般 UA 可讀。站規第 23 條：未經授權轉載他人著作最重停權（[巴哈站規](https://user.gamer.com.tw/help/rule.php)） |
| 〈2026年★新手主(支)線＜===＞EP14.3 任務統整★〉 | https://forum.gamer.com.tw/C.php?bsn=4212&snA=439612 | 新手島→依斯魯德→克里圖拉學院、伊甸園新手教學（Lv15–140 各階段）、新手主線 8 條線（普隆德拉、斐揚、失事船、克魔島、凱渥寶樂格詛咒＋海利翁、秀發茲發德、毀葛、最終回）、EP13 進入異界 14 個任務、EP14.1 穆拉村 5 個、EP14.2 埃克拉珠、EP14.3 | 座／序／選／需，含 `/navi` 指令和 twRO 已知錯誤（如 EP13 呈給大陸的報告接不到） | 主文約 1,300 行，「座標」出現 574 次；另有 2F、3F 補充（[sn=2912044](https://forum.gamer.com.tw/Co.php?bsn=4212&sn=2912044)、[sn=2912045](https://forum.gamer.com.tw/Co.php?bsn=4212&sn=2912045)） | 作者 cookie1010，2026-02-07 發文，樓層更新到 2026-10-26 | 同巴哈 |
| 〈常見每日／每周任務懶人包〉 | https://forum.gamer.com.tw/C.php?bsn=4212&snA=439835 | 現行每日、每周任務的冷卻與限制 | 需，無座標 | 短文 | 作者 YUTON，2026-04 | 同巴哈 |
| 巴哈 EP 攻略串 | EP16.1：[snA=410691](https://forum.gamer.com.tw/C.php?bsn=4212&snA=410691)（精華 [G2 sn=15891](https://forum.gamer.com.tw/G2.php?bsn=4212&sn=15891)）· EP17.2：[snA=429498](https://forum.gamer.com.tw/C.php?bsn=4212&snA=429498)（精華 [sn=16326](https://forum.gamer.com.tw/G2.php?bsn=4212&sn=16326)）· EP18：[snA=431256](https://forum.gamer.com.tw/C.php?bsn=4212&snA=431256) · EP19：[精華 sn=16596](https://forum.gamer.com.tw/G2.php?bsn=4212&sn=16596) · EP20：[snA=436659](https://forum.gamer.com.tw/C.php?bsn=4212&snA=436659) · EP21：[snA=438145](https://forum.gamer.com.tw/C.php?bsn=4212&snA=438145) · EP14.3 多國資料總報告：[sn=2708517](https://forum.gamer.com.tw/Co.php?bsn=4212&sn=2708517) | 各 EP 主線、支線、每日、副本前置 | 座／序／需，EP20、EP21 串標明已換成台服譯名 | 每串數千到數萬字 | 2014–2026 | 同巴哈 |
| 巴哈小屋個人攻略 | flyrabt（EP16.1 [sn=5936014](https://home.gamer.com.tw/artwork.php?sn=5936014)、EP18 [sn=5936089](https://home.gamer.com.tw/creationDetail.php?sn=5936089)、EP20 [sn=6264388](https://home.gamer.com.tw/artwork.php?sn=6264388)、EP21 [sn=6266925](https://home.gamer.com.tw/artwork.php?sn=6266925)）· jay2310（EP17.2 [sn=6309952](https://home.gamer.com.tw/artwork.php?sn=6309952)、EP18 [sn=6334844](https://home.gamer.com.tw/artwork.php?sn=6334844)、EP21 [sn=6307767](https://home.gamer.com.tw/artwork.php?sn=6307767)）· js86105〈給回鍋跟新手的資料〉[sn=5870075](https://home.gamer.com.tw/artwork.php?sn=5870075) · kathymama（穆拉村 [sn=3279396](https://home.gamer.com.tw/artwork.php?sn=3279396)、綿綿島 [sn=3608604](https://home.gamer.com.tw/artwork.php?sn=3608604)） | 主線純文字詳解、新手總整理、地區任務 | 序／需為主，部分有座 | 每篇數千到兩萬字 | 2016–2025 | 同巴哈。WebFetch 可讀小屋（見 [502-references.md](../../5-research/502-references.md) §6） |
| 巴哈攻略百科「仙境傳說」 | 選單：https://acg.gamer.com.tw/wikimenu.php?s=4708 · 頁面在 `wiki2.gamer.com.tw/wiki.php?n=4708:頁名` | 遊戲系統、職業、三轉轉職任務（12 職各一頁）、任務介紹（職業專屬、劇情、地區任務：天津、崑崙、汶巴拉、洛陽、哎喲泰雅、朱諾、凱渥寶樂格建國、夢羅克、莫斯科比亞、鯨魚島、巴西、家族）、EP13.1 聖戰黑幕（進入異界前置／本體／後續、二期神器、獸人記憶）、EP13.2 未知的遭遇（每日、重複、一般任務） | 多數頁只有幾段文字，抽查的三頁正文都很短，無座標 | 選單 272 個不重複頁名 | 內容停在 EP13.3 與三轉時期（約 2011–2012，推論：選單最新的條目是勇闖貓咪島和三轉，沒有 EP14 以後的頁） | `acg.gamer.com.tw` robots 全開。百科內容同受巴哈站規約束 |
| PTT RO 板 | https://www.ptt.cc/bbs/RO/ | 新手主線、伊甸園、EP16.1 整理（[M.1499820581](https://www.ptt.cc/bbs/RO/M.1499820581.A.2CA.html)）、2019 三人合寫的任務整理（[M.1553855468](https://www.ptt.cc/bbs/RO/M.1553855468.A.EEE.html)，附表格連結）、17.2 每日討論（[M.1622767129](https://www.ptt.cc/bbs/RO/M.1622767129.A.871.html)） | 依文章 | 數百篇任務相關文（推論） | 2005 至今 | **robots 對 Claude-User、ChatGPT-User 等使用者代理全站 `Disallow: /`**，Content-Signal `ai-train=no, use=reference`。不能用工具抓，只能人工開瀏覽器看。[使用者條款](https://www.ptt.cc/index.ua.html)：內容上傳後站方可非營利使用；轉載需原作者同意 |
| GNJOY 官方公告與改版專頁 | 公告索引：https://ro.gnjoy.com.tw/Notice/Notice_List?type=4 · EP17.2：https://roland.gnjoy.com.tw/Event/ACT_20210526_newUpdate/update · EP19：https://event.gnjoy.com.tw/Ro/ACT_20240508_ep19/ep19_UpdateInformation · EP20 公告 [id=217222](https://ro.gnjoy.com.tw/notice/notice_view.aspx?id=217222) · EP21 公告 [id=218076](https://ro.gnjoy.com.tw/notice/Notice_View?id=218076) | 每個 EP 的開放日、等級與前置條件、新地圖與副本名 | 需、獎；沒有完整步驟 | 公告數千則 | 2016 直營後至今 | `ro.gnjoy.com.tw/robots.txt` 回 404（無規則）。頁尾 © GRAVITY |
| 舊官方遊戲指南（Wayback） | 任務介紹：https://web.archive.org/web/20160607012721/http://ro.gnjoy.com.tw:80/guide/mission.aspx · 其他 `guide/*.aspx` 共 29 個網址有存檔 · 新幹線時期公告 `ro.gameflier.com/01_Bulletin/bulletin.asp?BID=…`（2007–2009 有存檔） | 2016 年官方「任務介紹」列了 33 個經典任務：四級武器製作、召還丹、四龍轉入湯、吟遊詩人、洛陽城改革、泰式 BBQ、閃亮老虎、藍寶戒指、一轉六職、戀人、礦工、飛空艇、人工生命體、企業、里希塔樂鎮抓賊、朋友、海利翁、古代透明板、潛入、總統、伊美樂心臟碎片、影子、凱渥寶樂格家的詛咒、段傣莉翁的委託、猜數字等 | 未展開子頁（推論：每項是官方流程頁） | 約 33 頁 | 2016-06 存檔，內容多為 2008–2012 的版本 | Wayback 的 CDX 查得到清單，但 2026-12-15 下午 Internet Archive 暫時離線，子頁未讀 |
| twRO 客戶端資料檔（本機） | `assets/twro/System/OngoingQuestInfoList_True.lub`、`RecommendedQuestInfoList_True.lub`、`QuestClassificationInfo.lub`；GRF 內的 `navi_npc_tw.lub` | 每個任務 ID 的繁中標題、說明、摘要、NPC 導航（`NpcNavi`、`NpcPosX`、`NpcPosY`）、經驗獎勵 | 座／需／獎；沒有步驟順序和選項 | `OngoingQuestInfoList_True.lub` 2.2 MB（2026-08-18 production patch）| 2026-08 | 官方客戶端，只供本機研究，不進 repo（`.gitignore` 已排除 `/assets/twro/`）。Lua 5.1 bytecode，GRF Editor 可反編譯，見 [518 GRF 解包](../../5-research/51-foundations/518-grf-extraction-tools.md) |
| 天空公會「幻想天空 Midgard」任務資料站 | 入口：https://sites.google.com/view/rosky/book/quest（Google Sites）；任務內容是內嵌的 Apps Script 網頁程式 `script.google.com/macros/s/AKfycbxeYcrcZNtXCJiq_JWeloQIb7vUCOmnpaLwYNxrL5moONW6yHJLOpG8vV4SfzJPcQkdEA/exec?page=catalog`（頁名「天空公會｜任務檢索目錄」） | 公會自建。程式自稱收錄任務、副本攻略與座標導引，可依分類、等級、關鍵字檢索。左側選單另有「改版網站」連到 EP16.1～EP21、CH1 的官方專頁或公告（見下列），以及冒險指引子頁（`book/guide/`：新手教學、三王密碼、埃克拉珠 buff、雪花裝備附魔模擬、艾音布羅克研究所解碼器等）和劇情故事子頁（`book/story/`） | 程式內有「複製座標」按鈕，產生 `/navi` 指令，表示每筆任務帶座標；有沒有對話選項未能確認 | 2026-12-15 用瀏覽器開過：共 146 筆，分 8 類，EP 版本 43、CH 版本 14、地區 15、職業 25、特別地圖 7、副本 5、教學 11、活動 25。EP 類有 EP13.2～13.3、EP16.1 七王家、EP16.2 星火同盟、EP17.1、EP17.2 賢者遺跡、EP18（約 20 筆，多為每日與支線）、EP19、EP20、EP21（含主線「英雄的時代」）；CH 類全是 Chapter 1。職業類以一、二轉和部分三轉為主，另有轉生、二轉初始化、幾個技能學習任務。教學類是新手任務 01～22 的一部分。資料由 `google.script.run` 動態載入，抓 HTML 看不到內容，只能用瀏覽器看 | 每筆有 `updated`、`author` 欄位（從前端程式推得）；選單已列到 CH1（2026-08），推論仍在維護 | `sites.google.com` robots 只禁 `/feeds` 和 `/*/_/`；`script.google.com/robots.txt` 無內容。頁面沒有授權或轉載聲明，視為保留所有權利 |
| 其他繁中部落格 | [MeiBe' 歷代版本](https://ao30626.pixnet.net/blog/posts/5057532290)（2014 發文，資料到 2018）· [Tw RO 各版本更新時間](https://home.gamer.com.tw/creationDetail.php?sn=482090) · [韓服與台服更新日程對照](https://forum.gamer.com.tw/C.php?bsn=4212&snA=420290)（2019-08） | 版本年表 | 日期與系統 | 短 | 已停更 | pixnet 頁尾：權利屬原作者 |
| OK 論壇（okayro.com） | 例：http://okayro.com/thread-8821-1-1.html | 早期神器任務 | 座 | 不明 | 2000 年代 | 2026-12-15 連線失敗，網站已不存在（只剩搜尋引擎快取） |

天空公會選單整理的官方改版頁可以直接當 EP 的官方入口：EP16.1 `ro.gnjoy.com.tw/event/20170623_EP16.1update`、EP16.2 `roland.gnjoy.com.tw/Event/ACT_20171128_EP16_2/update`、EP17.1 公告 [id=3661](https://ro.gnjoy.com.tw/notice/notice_view.aspx?id=3661)（2020-03-10）、EP17.2 `roland.gnjoy.com.tw/Event/ACT_20210526_newUpdate/update`、EP18 `event.gnjoy.com.tw/Ro/ACT_20230117_ep18`、EP19 `event.gnjoy.com.tw/Ro/ACT_20240508_ep19`、EP20 公告 [id=217219](https://ro.gnjoy.com.tw/notice/notice_view.aspx?id=217219)（2025-01-20）、EP21 公告 [id=218280](https://ro.gnjoy.com.tw/Notice/Notice_View?id=218280)（2026-03-24，標題含「英雄的時代－耶斯卡夫」）、CH1 公告 [id=219060](https://ro.gnjoy.com.tw/Notice/Notice_View?id=219060)（2026-08-24）。官方另有「遊戲指南」列表 `ro.gnjoy.com.tw/notice/guide_list.aspx`（版本介紹、副本介紹、遊戲攻略等分類），本次只確認頁面存在，沒逐篇看。

**排除**：搜尋常跳出的 [hackmd 謐星谷任務系統攻略](https://hackmd.io/@T8PsYcrmTa2GszyyEMhBfA/squirrel) 是楓之谷，不是 RO。vocus、BlueStacks、oslink、TapTap 上的「RO 仙境傳說：世界之旅／新世代的誕生／愛如初見／起源」都是手遊，任務和 PC 版無關。

### 2.2 其他地區（任務邏輯大致共用）

twRO 的任務腳本源自 kRO，EP 內容和 kRO 大致相同，只是開放時間晚、翻譯不同。下表都不是 twRO 專屬，用來理解流程、補 twRO 攻略沒寫到的分支。

| 來源 | 網址 | 伺服器／語言 | 涵蓋 | 細節 | 份量 | 新舊 | robots／授權 |
| --- | --- | --- | --- | --- | --- | --- | --- |
| iRO Wiki | https://irowiki.org/wiki/Episode · [Arc Quests](https://www.irowiki.org/wiki/Arc_Quests) · `wiki/16.1`、`16.2`、`17.1`、`17.2` 等 | iRO，英文 | 經典與 Renewal 全部 EP、轉職、頭飾、副本 | 座／序／選／需／獎，多數頁很完整 | `Category:Quests` 下 36 個子分類 | 持續更新（跟 iRO 進度，iRO 到 EP20 前後） | 內容 GFDL 1.3+。robots 對一般 UA `Allow: /`，Content-Signal `search=yes, ai-train=no, use=reference`；對 ClaudeBot、anthropic-ai、Claude-Web 等訓練爬蟲 `Disallow: /`。只做人工參考 |
| iRO 官方更新頁 | https://renewal.playragnarok.com/news/updatedetail.aspx?id=… 例：EP17.1 [id=324](https://renewal.playragnarok.com/news/updatedetail.aspx?id=324)、EP19 [id=405](https://renewal.playragnarok.com/news/updatedetail.aspx?id=405)、EP20 [id=422](https://renewal.playragnarok.com/news/UpdateDetail.aspx?id=422)、Clear Ticket [id=372](https://playragnarok.com/news/updatedetail.aspx?id=372)、[id=416](https://renewal.playragnarok.com/news/updatedetail.aspx?id=416) | iRO，英文 | 每 EP 的任務名、前置、副本進場條件與冷卻 | 需／獎，部分有起點座標 | 每 EP 數頁 | 2008–2026 | robots.txt 404 |
| Divine Pride | https://www.divine-pride.net/database/quest · 單筆：`/database/quest/{id}?server=twRO` | 多伺服器，可切 **twRO**、twRO Zero | 9,366 筆任務（469 頁） | 每筆有 ID、標題、說明、任務鏈、相關地圖、起訖 NPC（無座標）；「Other Servers」區塊有 twRO 繁中文字 | 9,366 筆 | 跟客戶端更新 | robots 全開。API（`/api/database/...`）需個人 key、每秒 1 次、每小時 2,500 次，**文件沒有 quest 端點**，且禁止拿 API 鏡像整個資料庫 |
| RateMyServer | https://ratemyserver.net/quest_db.php | eAthena 系私服，英文 | 頭飾、合成、白金技能、轉職、地城通行五類 | 手寫攻略，序／需 | 未標總數 | 老站（2005–），內容多停在經典 | robots.txt 讀不到內容。頁尾：內容屬原作者 |
| Inven 라그나로크 | 팁과 노하우 1951：https://www.inven.co.kr/board/ro/1951 · 가이드 5124 總目錄：https://www.inven.co.kr/board/ro/5124/215 | kRO，韓文 | EP10–EP21、Chapter、入場任務總整理、每日 | 序／選／需，常附影片 | 數百篇 | 2016–2026 | robots 只禁特定看板與 `prevnext.php`，RO 板未禁。轉載需作者同意（推論，未讀條款） |
| MuhRO Wiki | https://wiki.muhro.eu/16.2_Terra_Gloria · `Episode_17.1` · `19_Isgard_Land_of_Snow_Flowers` | 私服 wiki（kRO 內容），英文 | EP15–EP19 | 序／需 | 中 | 2020s | 未查 robots |
| FreyaWiki（RevivalRO） | https://freyawiki.ragnarevival.com/quests/muhro/… | 私服，英文 | 15.x、EP19–21 等級需求與 Clear Ticket | 需 | 中 | 2025 前後 | 未查 |
| jRO 攻略 wiki | https://wikiwiki.jp/roquedata/Prontera 等（城市別）· https://wikiwiki.jp/ragna/ | jRO，日文 | 經典城市任務（結婚、果汁、魔術等） | 座／序／需／獎 | 每城一頁 | 經典為主 | wikiwiki robots 只禁帶 `?` 的網址與 `::` 頁 |
| cRO「RO小冊子」 | https://ro.dvg.cn/news_info.php?id=261（EP17.1） | cRO，簡中 | EP 主線 | 序 | 未估 | 2020s | 未查 |
| Ragnarok Fandom | https://ragnarok.fandom.com/wiki/Category:Quests | 多伺服器，英文 | 舊版任務 | 低 | 中 | 多年未更新 | robots 對 ClaudeBot 全禁；WebFetch 回 402 |

### 2.3 結構化資料

| 來源 | 位置 | 內容 | 可否機器讀取 | 授權 |
| --- | --- | --- | --- | --- |
| rathena `quest_db.yml` | `upstream/rathena/db/re/quest_db.yml`（4,821 筆）、`db/pre-re/quest_db.yml`（2,879 筆） | 任務 ID、英文標題、時限、討伐目標、掉落 | YAML，可直接讀 | GPL-3.0 |
| rathena NPC 腳本 | `upstream/rathena/npc/`（1,138 個 `.txt`） | 任務的實際邏輯：NPC 位置、選單、變數、`setquest`／`completequest` | 文字，可用 `codebase-memory` 或 grep | GPL-3.0 |
| 本專案的 twRO 名稱對照 | `docs/3-features/34-text/341-twro-quest-names.tsv`（227 列）、[twRO 文字對照](../../3-features/34-text/341-twro-text.md) | 英文 NPC／任務名 → twRO 官方寫法 → quest id | TSV | 本專案 |
| twRO `OngoingQuestInfoList_True.lub` | `assets/twro/System/`（本機） | 繁中任務標題、說明、NPC 導航座標 | 需先反編譯 | 官方資料，不散布 |
| ROenglishRE | https://github.com/llchrisll/ROenglishRE（2026-11-07 仍有推送，356 星，未標授權） | 英文化 client lua，`Additions/SystemEN/OngoingQuests_C.lub`、`Addons/iRO QuestInfo/OngoingQuestInfoList_iRO.lub` | lub | 未標授權，只參考 |
| Divine Pride 單筆頁 | 同上 | twRO 任務繁中名與任務鏈 | HTML，API 無 quest 端點 | 不得鏡像 |

沒找到任何「twRO 任務攻略」的 JSON 或 API。GitHub 以 `OngoingQuestInfoList` 搜尋只有幾個私服 client patch（`patnawa/rathena_pn` 等），不是攻略資料。

### 2.4 在巴哈 RO 板（bsn=4212）找攻略

- 板名是「RO 仙境傳說 Online 哈啦板」，`bsn=4212`（網址有時寫成 `04212`，同一個板）。另有 `bsn=83142` 是「RO 仙境傳說 Online：樂園」（另一個伺服器），不要混用。
- 精華區列表：`https://forum.gamer.com.tw/G1.php?bsn=4212`（頁面標題「RO 仙境傳說 Online 精華區」）。精華文章網址是 `G2.php?bsn=4212&sn=…`，同一篇在哈啦板上另有 `C.php?bsn=4212&snA=…` 的串號。
- 攻略文標題前綴是【攻略】、【情報】、【心得】。搜尋用 `search.php?bsn=4212&q=關鍵字`，或用作者自訂的標籤：`search.php?bsn=4212&type=tag&q=任務`、`q=EP14.3`、`q=新手`。
- 好用的關鍵字：EP 編號加「主線」「每日」「副本」、「純文字詳解」（flyrabt 系列）、「任務流程」（jay2310 系列）、「台服翻譯」「台服版本」（表示已從 kRO 翻譯改成台服譯名）。
- 文章內的外部連結會經過 `ref.gamer.com.tw/redir.php?url=…` 轉址，真正網址在 `url` 參數。
- 一頁文章側欄會混進同板其他熱門文（例如 snA=439612 的連結裡有繪圖、公會招募、維護公告），整理連結時要先看標題。從 snA=439612 跟過去、真正和任務有關的是：2F／3F 補充、每日／每周懶人包（snA=439835）、EP14.3 多國總報告（sn=2708517）、kathymama 穆拉村與綿綿島、iRO Wiki〈Wandering Guardian Quest〉、[埃克拉珠 buff 時間表產生器](https://ro-rnai.github.io/EclageBuffTime/EclageBuff.html)，以及三則官方公告（[id=301](https://ro.gnjoy.com.tw/notice/notice_view.aspx?id=301) 2016-09、[id=216719](https://ro.gnjoy.com.tw/notice/notice_view.aspx?id=216719) 2024-04-22、[id=217300](https://ro.gnjoy.com.tw/notice/notice_view.aspx?id=217300) 2025-03-05）。

## 3. 任務家族 → 最佳來源

「腳本」欄是 rathena 位置，路徑都在 `upstream/rathena/npc/` 底下。

| 任務家族 | twRO 首選 | 補充（流程、分支） | 腳本 |
| --- | --- | --- | --- |
| 新手島、克里圖拉學院、新手主線 8 條線 | 巴哈 snA=439612（2026） | iRO Wiki Academy 頁 | `re/jobs/novice/novice.txt`、`academy.txt`；新手主線散在 `re/quests/quests_*.txt`（推論，需逐條對） |
| 一轉、二轉、進階、三轉、擴充職業轉職 | 仙境全書、銀雪 | 巴哈攻略百科（三轉 12 職各有轉職頁，舊）、iRO Wiki、RateMyServer 轉職類 | `re/jobs/1-1`、`jobs/2-1`、`2-2`、`2-1a`、`2-2a`、`2-1e`、`2-2e`、`re/jobs/3-1`、`3-2`、`2e`、`doram`、`jobs/valkyrie.txt`（轉生） |
| 伊甸園看板任務、伊甸新手教學 | 仙境全書（150 個看板） | 巴哈 snA=439612（新手教學 Lv15–140） | `re/quests/eden/`（16 個檔，依等級分段） |
| 經典地區任務（天津、崑崙、洛陽、汶巴拉、哎喲泰雅、莫斯科比亞、巴西…） | 卡哞哞、舊官方任務介紹（Wayback） | 巴哈攻略百科任務介紹、wikiwiki.jp/roquedata、iRO Wiki | `quests/quests_<城市>.txt`、`re/quests/quests_<城市>.txt` |
| 頭飾製作、四級武器、神器、果汁、料理 | 卡哞哞 | RateMyServer 頭飾／合成類、iRO Wiki | `quests/newgears/`、`quests/lvl4_weapon_quest.txt`、`quests/okolnir.txt`、`re/quests/seals/`、`quests/juice_maker.txt`、`re/quests/cooking_quest.txt` |
| 技能任務（一轉白金技能） | 卡哞哞 | RateMyServer「Job Platinum Skill」 | `re/quests/skills/`、`quests/skills/` |
| EP11–EP12（拉赫、菲音斯、無名島、戰場） | 卡哞哞 | 舊官方任務介紹、iRO Wiki | `quests/quests_rachel.txt`、`quests_veins.txt`、`quests_nameless.txt` |
| EP13.1–13.3（進入異界、德瓦他、綿綿島、巨人國都） | 巴哈 snA=439612 EP13 段 | 巴哈攻略百科 EP13.1 頁、kathymama 綿綿島 | `re/quests/quests_13_1.txt`、`quests/quests_13_2.txt`、`re/quests/quests_dicastes.txt`、`quests_malangdo.txt`、`quests_dewata.txt` |
| EP14.1–14.3（穆拉、菲律賓、埃克拉珠、夢羅克） | 巴哈 snA=439612 EP14 段 | kathymama 穆拉、巴哈 EP14.3 多國總報告、iRO Wiki | `re/quests/quests_mora.txt`、`quests_malaya.txt`、`quests_eclage.txt`、`quests_14_3.txt`、`quests_14_3_bis.txt`、`quests_morocc.txt` |
| EP15（夢幻祕境） | 銀雪、卡哞哞 | iRO Wiki | `re/quests/quests_15_1.txt`、`quests_15_2.txt` |
| EP16.1～EP21 的官方入口與快速查座標 | GNJOY 各 EP 專頁（清單見 §2.1）、天空公會任務資料站（EP 43 筆，見 §2.1） | — | — |
| EP16.1 七王 | 巴哈 snA=410691、flyrabt sn=5936014 | iRO Wiki `16.1`、PTT M.1499820581（人工） | `re/quests/quests_16_1.txt` |
| EP16.2 星火同盟 | 銀雪、卡哞哞 | MuhRO `16.2_Terra_Gloria`、Inven、iRO 更新頁 | `re/quests/quests_16_2.txt`、`quests_illusion_dungeons.txt` |
| EP17.1 虛幻浮現 | 巴哈（未找到專串，推論：散在單篇）、PTT 圖文（人工） | iRO 更新頁 id=324、iRO Wiki `17.1`、Inven、ro.dvg.cn | `re/quests/quests_17_1.txt`、`re/merchants/enchan_illusion_17_1.txt` |
| EP17.2 賢者遺跡 | 巴哈 snA=429498、卡哞哞 EP17.2、jay2310 | GNJOY EP17.2 專頁 | `re/quests/quests_17_2.txt`、`re/merchants/enchan_sage_legacy_17_2.txt` |
| EP18 祈禱的方向 | 巴哈 snA=431256、flyrabt、jay2310 | iRO 更新頁、Inven | `re/quests/quests_18.txt` |
| EP19 雪花之地 | 巴哈精華 sn=16596、GNJOY EP19 專頁 | iRO 更新頁 id=405、408–410 | **rathena 沒有腳本** |
| EP20 不死者 | 巴哈 snA=436659、flyrabt | iRO 更新頁 id=422、Inven | **沒有** |
| EP21 英雄的時代 | 巴哈 snA=438145、jay2310、flyrabt | Inven | **沒有** |
| 副本（記憶迷宮、EP 副本） | 各 EP 攻略串 | iRO 更新頁（進場條件、冷卻） | `instances/`、`re/instances/` |
| 每日、每周任務 | 巴哈 snA=439835 | 各 EP 攻略串的每日段 | 各 EP 檔內 `QTYPE_DAILYQUEST` 的 NPC |

### 3.1 來源缺口

- **EP15、EP16.2、EP17.1 沒有新的 twRO 專串**。這次只找到銀雪、卡哞哞與 PTT（只能人工看）。流程要靠 iRO Wiki 和 iRO 更新頁補，再對 twRO 客戶端的任務名。
- **經典支線（EP1–EP12 的地區任務）沒有近年的 twRO 整理**。卡哞哞與舊官方任務介紹是主要依據，舊官方子頁在 Wayback 恢復後才能讀。
- **擴充職業與四轉轉職**：這次沒找到 twRO 專文（四轉在 twRO 是 2022 開放），只能靠仙境全書和 iRO Wiki。rathena 的 `npc/` 底下 grep 不到 `Job_Dragon_Knight`（2026-12-15），也就是沒有四轉轉職腳本，這塊同樣無法提升覆蓋率。
- **活動與節慶任務**：不在本次範圍，rathena 對應 `npc/events/`，網路上 twRO 的活動頁多半活動結束就下架。
- **EP19–EP21 與 CH1**：twRO 有攻略，rathena 沒有腳本，對覆蓋率沒有幫助。

## 4. 各來源怎麼用

| 來源 | 擅長 | 陷阱 | 過時的部分 |
| --- | --- | --- | --- |
| 巴哈 snA=439612 | 一篇走完新手到 EP14.3，座標是 twRO 現行版本，註明哪些任務在 twRO 有 bug | 座標是 twRO 客戶端看到的值，rathena 腳本的 NPC 有時差幾格；同一條線分成多樓，要看 2F、3F | 2026 年的內容，伊甸園等級段以後可能再改 |
| 巴哈各 EP 串 | 主線順序、每日與副本前置、台服譯名 | 首樓常是 kRO 翻譯，1F 或回文才換成台服版；標題寫「翻譯」的要確認是否已改台服 | 早期 EP 串的步驟可能已被官方簡化 |
| 巴哈攻略百科 | 快速查「有哪些任務」 | 頁面多是短文或空殼，不能當步驟依據 | 停在 2012 前後 |
| 仙境全書 | 轉職、看板任務完整清單 | 看板任務在 2021 改成同等級段可一次全接，舊文的接取限制可能不適用（PTT 譯文提到這項計畫） | 依頁面日期 |
| 卡哞哞 | 經典任務座標、步驟，2013–2022 | 部落格以 R 版為準，pre-renewal 任務已改動的部分不適用 | 2022 後未更新 |
| 舊官方任務介紹 | 官方說法的經典任務流程 | 只有 Wayback 存檔，子頁未必都存到 | 2016 前 |
| twRO 客戶端 lub | 任務 ID 對繁中名、NPC 導航座標，可批次比對 | 沒有選項與順序；部分任務 ID 是 twRO 自訂，rathena 沒有 | 跟客戶端版本走 |
| iRO Wiki | 分支、條件、獎勵最完整 | 譯名是 iRO 的，NPC 名要經 `341-twro-quest-names.tsv` 換成 twRO；iRO 有時把任務改成 iRO 版本（rathena 的 `eden_iro.txt` 就是例子） | 跟 iRO 進度，EP19 以後少 |
| Divine Pride | 用任務 ID 查 twRO 繁中名、任務鏈 | 只能一筆一筆開，不能用 API 批次抓 | 跟客戶端 |
| Inven | 新 EP 最早有攻略，常附影片 | 韓文；kRO 版本比 twRO 早，內容可能已改 | 依文章 |
| RateMyServer | eAthena 系統時代的轉職與頭飾 | 以 eAthena 腳本為準，拿它對照 rathena 只是用前身對照後代，證明不了 twRO 怎麼做 | 經典 |

## 5. 網路攻略和 rathena 腳本怎麼對照

### 5.1 找到 NPC

1. 從攻略取「地圖名＋座標」，例如 `izlude 125,254`。twRO 攻略的座標通常是 `/navi` 或 `/where` 顯示的值。
2. 在 rathena 找同地圖、座標相近的 NPC 定義行。格式是 `地圖,X,Y,方向<TAB>script<TAB>顯示名#唯一名<TAB>外觀,{`，例：`upstream/rathena/npc/re/jobs/1-1/archer.txt:15` 的 `payon_in02,64,71,4 script Archer Guildsman#archer`。用 `rg "^izlude,12[0-9],25[0-9]," upstream/rathena/npc` 這類寫法，容許 ±3 格。
3. 名字對不上時用 [twRO 文字對照](../../3-features/34-text/341-twro-text.md)：twRO 的 NPC 名來自客戶端 `navi_npc_tw.lub`，專案翻譯時已按「同地圖、3 格內最近」對到 rathena NPC。也可以查 `docs/3-features/34-text/341-twro-quest-names.tsv`。
4. 同一個 NPC 可能有多份 `duplicate`，或只在 instance 地圖（`1@xxx`）出現。instance 的 NPC 要先跑進場流程，座標以 `instance_db.yml` 的 `Enter` 為起點。

### 5.2 讀選單與變數

- `select("A:B:C")` 回傳 1 起算的序號，`menu` 則是跳標籤。走查腳本記的是序號，不是文字，所以翻譯不影響走查。空字串選項（`::`）照樣佔序號，crawler 要照 client 的方式算。
- 任務進度大多存在角色變數，例如 `ep16_royal`、`terra_gloria_main`、`ep17_2_main`、`ep18_main`，檔頭常寫明最大值（`quests_18.txt:8` 寫 `ep18_main` 最後是 57）。走查時每一步斷言變數值，比只看對話可靠。
- 任務視窗由 `setquest`、`completequest`、`erasequest`、`changequest` 控制，條件用 `isbegin_quest`、`checkquest`。整個 `npc/` 裡這幾個指令合計約 1 萬 3 千次（2026-12-15 grep）。`questinfo(...)` 的條件字串就是「NPC 頭上什麼時候冒驚嘆號」，常是最精簡的前置條件寫法。
- 隨機分支（`rand`）、計時器（`OnTimer`、`sleep2`）和 `instance_*` 會讓走查不穩定。這類步驟要固定亂數或允許重試，`npc_coverage.py` 已遇過同樣問題。

### 5.3 twRO 和 kRO／iRO 的差異

- rathena 腳本的檔頭會標 `[Official Conversion]`（照 kRO 官方腳本轉）或 `[Walkthrough Conversion]`（照攻略重寫，例如 `quests_16_2.txt`、`quests_17_1.txt`、`quests_18.txt`）。後者的選項文字和順序不一定等於官方，網路攻略和腳本不一致時，先看檔頭是哪一種。
- 部分檔案按 iRO 改過（`quests_16_2.txt` 檔頭寫 Updated with some iRO NPC names；`re/quests/eden/eden_iro.txt`）。twRO 跟 kRO 走，遇到 iRO 專屬改動要標出來。
- twRO 有自己的已知錯誤或調整，例如巴哈 snA=439612 記錄 EP13「呈給大陸的報告」在 twRO 接不到、某任務等待時間寫 1 分鐘實際 1 小時。走查以 rathena 行為為準，twRO 差異寫在走查備註，不改腳本。
- 等級需求可能不同：twRO 公告常寫自己的等級條件（如 EP21 寫 Lv.230、部分地圖改 Lv.220），rathena 用的是 kRO 原值。

### 5.4 常見名詞

| 名詞 | 意思 | rathena 對應 |
| --- | --- | --- |
| 主線 | 每個 EP 的劇情任務鏈，做完才開下一個 EP 或副本 | 各 EP 檔的主變數，例如 `ep16_royal`、`ep18_main` |
| 支線、副線 | 主線途中的分支任務，通常不擋主線 | 同檔其他 NPC |
| 前置任務 | 開地圖、副本或下一段主線之前必須完成的任務 | `questinfo` 條件或 NPC 開頭的 `if` |
| 入場任務 | 進某張地圖或某個 EP 區域的前置，例如 EP13 的「進入異界」 | `re/quests/quests_13_1.txt` 等 |
| 看板任務 | 伊甸園一樓看板接的討伐、收集任務，依等級分段；2021 起同等級段可一次全接（推論，依 PTT 譯文的改版計畫） | `re/quests/eden/11-25.txt` 到 `91-99.txt`、`eden_100_111.txt` 起 |
| 循環任務、重複任務 | 做完可以再接的任務，通常有冷卻 | `setquest` 帶時限的任務，或 `erasequest` 後重新 `setquest` |
| 每日、每周 | 每天或每周重置一次的任務 | `questinfo(QTYPE_DAILYQUEST, …)`、`checkquest(…,PLAYTIME)` |
| 副本、記憶迷宮、MD | 組隊進的獨立地圖（memorial dungeon） | `instances/`、`re/instances/`，進場設定在 `db/re/instance_db.yml` |
| 轉職任務 | 換職業的任務，分一轉、二轉、進階（轉生後）、三轉、擴充職業、四轉 | `jobs/`、`re/jobs/` |
| EP（Episode） | 官方的內容改版代號，例如 EP13.1 聖戰黑幕、EP14.3 夢羅克魔王覺醒、EP16.1 幻色童話（七王）、EP16.2 星火同盟、EP17.1 虛幻浮現、EP17.2 賢者遺跡（銀雪寫「賢者遺產」）、EP18 祈禱的方向、EP19 雪花之地、EP20 不死者、EP21 英雄的時代、CH1 天地樹之歌 | 檔名 `quests_<EP>.txt`，完整對照見 [年表](237-quest-history.md) |
| Clear Ticket、跳關券 | iRO 等地區販售的 EP 進度直接完成道具，不給經驗與獎勵 | rathena 無對應 NPC（推論，未查） |
| `/navi` | 客戶端導航指令，攻略常寫 `/navi prt_fild08 321/228` | 座標就是 rathena NPC 行的 X,Y |
| 台服、韓服、美服、日服 | twRO、kRO、iRO、jRO | — |

## 6. 轉載與授權

| 規則 | 理由 |
| --- | --- |
| repo 不抄任何攻略文字、截圖或表格，只放網址、作者、日期和自己寫的摘要 | 銀雪、Ginyuki NEWS 明文禁止轉載；巴哈站規第 23 條禁止未經授權轉載；PTT 轉載需作者同意；多數部落格沒有授權聲明，等於保留所有權利 |
| 仙境全書可註明出處轉載，但仍只寫摘要 | 統一做法，避免不同來源適用不同規則而混淆 |
| iRO Wiki 是 GFDL 1.3+，理論上可以轉載，但不抄 | GFDL 要求整份附授權條款與修改紀錄，和 repo 的文件格式不合；且其 Content-Signal 宣告 `use=reference`、`ai-train=no` |
| 不用工具抓 PTT，也不對 iRO Wiki、Fandom 大量抓取 | PTT 的 robots 對使用者代理型 AI 全站禁止；iRO Wiki 和 Fandom 禁止 ClaudeBot 類爬蟲 |
| 不用 Divine Pride API 批次下載任務 | API 文件禁止鏡像，也沒有 quest 端點 |
| 走查腳本裡的資料一律從 rathena（GPL-3.0）或本機客戶端取 | rathena 與 ro_server 授權相容；客戶端資料只在本機使用，不進 repo |
| 需要對外引用時，連到原文並註明作者 | 尊重作者，也方便日後查證 |

## 7. 寫走查的建議順序

依「rathena 有腳本 × 台服有好來源 × 一次能帶到的 NPC 數」排序。行數取自 `wc -l`，只是份量參考。

| 順序 | 範圍 | 理由 |
| --- | --- | --- |
| 1 | 新手島、克里圖拉學院、一轉六職（`re/jobs/novice/`、`re/jobs/1-1/`） | 每個新角色都會跑，crawler 的六城鎮基準就在這附近；巴哈 snA=439612 有完整座標 |
| 2 | 伊甸園新手教學與看板任務（`re/quests/eden/`，16 檔） | 等級分段清楚、重複結構多，一套走查模板可以套很多段；仙境全書有 150 個看板清單 |
| 3 | 二轉、進階、三轉轉職（`jobs/2-*`、`re/jobs/3-*`） | 分支多但每條獨立，仙境全書與銀雪都有，iRO Wiki 可補選項 |
| 4 | 新手主線 8 條線與 EP13 進入異界（`re/quests/quests_13_1.txt` 等） | 一篇巴哈文就涵蓋，NPC 分布在許多城鎮，能帶動 crawler 沒走到的城市 |
| 5 | EP14.1–14.3（`quests_mora`、`malaya`、`eclage`、`14_3`） | 巴哈 snA=439612 有座標；檔案大（eclage 17,237 行） |
| 6 | EP16.1、16.2、17.1、17.2、18（`quests_16_1.txt` 18,841 行、`16_2` 14,727、`17_1` 8,962、`17_2` 10,609、`18` 13,109） | 單檔最大、前後相依，一次走完能覆蓋大量語句；巴哈有 16.1、17.2、18 的專串。要先解決 instance 進場 |
| 7 | 經典地區任務與頭飾、神器 | 來源舊、步驟長且常要大量道具，GM 指令先給道具再走 |
| 不做 | EP19、EP20、EP21、CH1、四轉轉職 | rathena 沒有腳本，無法提升覆蓋率。來源先記著，等日後自己移植 |
