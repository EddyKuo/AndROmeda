# 527 在地化：kRO、iRO、tRO 的翻譯方式

> 初稿：2022-11｜2026-12-03 依最新 repo 同步重核。依據是各 repo 裡的資料表、patch 和設定檔。官方內部的翻譯流程查不到公開資料，凡是從資料推出來的結論都標「推論」。

## 1. 文字放在哪三個地方

RO 的文字分散在三處，翻譯方式各自不同：

| 位置 | 內容 | 翻譯方式 |
|---|---|---|
| client 資料檔：GRF 裡的 `data/*.txt`、`System/*.lub`、`luafiles514` | 物品名與說明、技能名、地圖名、訊息表（msgstringtable）、任務 | 換成當地語言版的檔案，是翻譯工作的主體 |
| client exe 裡寫死的字串與 UI 貼圖 | 部分按鈕和選單、跆拳道系職業名、快捷鍵設定 UI 的韓文 | 官方作法在 repo 裡看不到；私服拿 kRO exe 來用時，要靠 WARP patch（§3.2） |
| 伺服器端 | NPC 對話、伺服器訊息 | 改伺服器的訊息檔或腳本翻譯檔（§3.3） |

文字編碼由 client 的 langtype 決定。roBrowser 的對照表（`upstream/roBrowserLegacy/src/Utils/CodepageManager.js`）：0 韓 `windows-949`、1 美 `windows-1252`、5 泰 `windows-874`，詳見 [clients/roBrowserLegacy/network.md](../55-upstream/551-roBrowserLegacy/network.md) §8。

## 2. 三個官方服

依據是 openkore 從各服 client 整理出的資料表（`upstream/openkore/tables/<服>/`）和連線設定（`upstream/openkore/tables/servers.txt`）。

| | kRO（韓國） | iRO（Gravity Interactive，國際服） | tRO（泰國） |
|---|---|---|---|
| `servers.txt` 編碼 | `serverEncoding Korean`（第 170、186、203 行） | `serverEncoding Western`（第 132 行） | `serverEncoding Thai`（第 287 行） |
| 資料表資料夾 | `addTableFolders kRO`，Zero、Sakray 各有子資料夾 | `addTableFolders iRO/Renewal;iRO` | `addTableFolders tRO` |
| 物品、技能、地圖名 | 韓文 | 英文 | **英文**：`tRO/items.txt` 8,585 筆中只有 21 筆含泰文字；`skillnametable.txt` 是 `SM_BASH#Bash#` |
| 物品說明、訊息表 | 韓文 | 英文：`iRO/msgstringtable.txt` 第一行是「Do you agree?」 | **泰文**：`tRO/itemsdescriptions.txt` 是「น้ำยาสำหรับฟื้น HP ประมาณ…」；`tRO/msgstringtable.txt` 第一行是「คุณตกลงหรือไม่?」 |

### 觀察

- kRO 是原版，其他官方服的資料都從 kRO 衍生。
- iRO 整套用英文。
- tRO 是混合的：**專有名詞保留英文，說明文字和介面訊息翻成泰文**。推論：tRO 以英文版的名稱為底，再翻說明和介面。
- `upstream/openkore/tables/tRO/maps.txt` 留著 kRO 的韓文註解「2021 태국 팝콘 페스티벌 (KRO 2017 버전)」，意思是「2021 泰國爆米花祭（KRO 2017 版本）」，地圖名也還是韓文（`1@crd.rsw#화산섬 코로도#`）。由此可推論：
  - tRO 直接拿 kRO 的資料檔改。
  - 有些活動內容比 kRO 晚上線好幾年（這個例子是 2017 → 2021）。
  - 還沒翻完的條目會先保留韓文。
- openkore 檔案本身都轉成 UTF-8 存放（`file tRO/*.txt`）；client 原檔用什麼編碼，要看 langtype。

## 3. 私服與社群的作法

多數私服直接用 kRO 的 exe，再疊上社群翻譯。

### 3.1 client 資料檔

- 社群翻譯包，例如 ROenglishRE：翻譯物品、技能與貼圖，物品譯名依序參考 kRO、jRO、iRO（見 [502-references.md](../502-references.md) §3）。
- openkore 的私服範本（`servers.txt` 第 305 行）用 `addTableFolders translated/kRO_english;kRO`。`upstream/openkore/tables/translated/kRO_english/` 有 20 個 kRO 資料表的英文版，包括 `items.txt`、`msgstringtable.txt`、`skillnametable.txt`、`maps.txt`、`quests.txt`。
- roBrowser 另外會載入 `SystemEN/*.lub`（`upstream/roBrowserLegacy/src/DB/Bootstrap/DBLoadPlan.js` 第 340、352、423 行，`src/Core/LuaModuleLoader.js` 第 36–37 行），包括 `Towninfo.lub`、`Sign_Data.lub`、`OngoingQuests.lub`。作者註明這些是翻譯檔，不是官方檔案（見 [clients/roBrowserLegacy/data-and-db.md](../55-upstream/551-roBrowserLegacy/data-and-db.md)）。

### 3.2 exe 裡寫死的韓文：WARP

| patch／工具 | 作用 | 位置 |
|---|---|---|
| `TranslateClient`（Ai4rei/AN、Neo-Mind，標為建議套用） | 依對照表替換 exe 裡寫死的韓文字串 | `upstream/WARP/Scripts/Patches/TranslateClient.qjs` |
| `TranslateTaekwon` | 把跆拳道系職業名改成英文 | `upstream/WARP/Scripts/Patches/TranslateTaekwon.qjs` |
| Translate arrows to English | 快捷鍵設定 UI 的箭頭和按鈕文字 | `upstream/WARP/Patches/Data.yml` 第 186–207 行附近 |
| `ExtractMsgStrings` 擴充 | 匯出 exe 內嵌的訊息表，可選擇套用英文對照 | `upstream/WARP/Scripts/Extensions/ExtractMsgStrings.qjs` 第 103 行，對照表 `upstream/WARP/Inputs/MsgStrMap_EN.yml`（13,109 行） |

`TranslateClient` 的對照表是 `upstream/WARP/Inputs/Translations_EN.yml`（1,740 行），每一筆的格式如下：

```yaml
-
  desc : Make Char
  find : <C4 C9 B8 AF C5 CD 20 B8 B8 B5 E9 B1 E2 00>   # CP949 位元組
  replace : "Make Character"
  startDate : 20120417        # Main 適用區間
  endDate : 20120716
  startDateRE : 20120320      # RE 適用區間；另有 startDate0／endDate0 給 Zero
  endDateRE : 20120716
```

- 同一句字串在不同年份的 exe 可能不一樣，所以每筆都帶 client 日期區間。
- 找不到的字串寫進 `FailedTranslations_<exe 名>.txt`（`TranslateClient.qjs` 第 49 行）。
- 對照表路徑可以自己指定（第 36 行），換一份 yml 就能翻成其他語言。

WARP 另有 `upstream/WARP/Languages/`（泰文、巴西葡萄牙文、拉美西班牙文），翻譯的是 WARP 工具本身的介面，不是 client。

### 3.3 伺服器端

| 伺服器 | 作法 | 位置 |
|---|---|---|
| rathena | 每種語言一份 map 訊息檔：英文（預設）、俄、西、德、中、馬來、印尼、法、巴西葡萄牙、泰。玩家用 `@langtype <語言>` 切換自己看到的伺服器訊息 | 檔名定義在 `upstream/rathena/src/map/map.cpp` 第 5337–5346 行；訊息檔在 `upstream/rathena/conf/msg_conf/map_msg_*.conf`；指令在 `upstream/rathena/src/map/atcommand.cpp` 第 10613 行 |
| Hercules | 用 gettext `.po` 檔翻譯腳本和訊息。各語言資料夾的目錄結構要和來源腳本一致，例如 `db/Spanish/npc/airports/airship_txt.po`。`generate-translations` 外掛負責產生範本，預設語言是 English | `upstream/Hercules/db/translations.conf`、`upstream/Hercules/src/plugins/generate-translations`、`upstream/Hercules/conf/map/map-server.conf` 第 51 行 `default_language` |

rathena 的 `map_msg_mal.conf` 只有 3 行，其實沒有內容；其他語言檔有 611 到 1,803 行，預設英文檔是 1,839 行，各語言的完整度不同。

## 4. 查不到、要再確認的部分

- iRO 和 tRO 官方怎麼處理 exe 裡寫死的字串：是由 Gravity 出在地化版的 exe，還是 patch？repo 裡沒有官方 exe，看不出來。
- 官方有沒有固定的翻譯團隊、翻譯流程，以及更新比 kRO 晚多久。iRO 的更新時間可以從 [iRO Wiki Update History](https://irowiki.org/wiki/Update_History) 一筆一筆對照。
- 「tRO 以英文名為底」只是從資料表推出來的；要確認，可以比對同一批物品在 tRO 和 iRO 的英文名稱是否一致。
- openkore 的 tRO、iRO 資料表最後更新到哪一版：`git -C upstream/openkore log -- tables/tRO tables/iRO` 可查。
