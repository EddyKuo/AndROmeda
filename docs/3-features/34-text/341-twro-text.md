# 341 怪物、NPC 名稱與 NPC 對話改成 twRO 中文（2026-12-07）

## 1. 問題與做法

rathena 送給 client 的怪物名、NPC 名和 NPC 對話都是英文：怪物名來自 `upstream/rathena/db/re/mob_db.yml` 的 `Name`，NPC 名與對話寫在 `upstream/rathena/npc/` 的腳本裡。NPC 對話是伺服器用 `0x00b4` 一句句送來的，twRO 的中文對話只在官方伺服器上；2026-12-07 列出 `assets/twro/` 三個 GRF 的 245,176 個檔，沒有 NPC 對話檔。GRF 裡有的中文文字是名稱表、物品與技能說明、系統訊息，以及任務視窗用的 `data/questid2display.txt`。

使用者 2026-12-07 選定的做法：

| 項目 | 做法 |
| --- | --- |
| 怪物、NPC 名 | client 端查 twRO 自己的表，不改伺服器 |
| 對話 | 自己翻譯，常用 NPC 先做，之後逐輪增加 |
| twRO 沒有的怪物、NPC | 保留英文，另外列出清單。2026-12-29 起全部都有中文，見 [345](345-own-names.md) |

client 端換掉伺服器送來的英文，不改 rathena 設定，也不用重啟。

## 2. 資料來源

| 內容 | 來源 | 對應方式 |
| --- | --- | --- |
| 怪物名 | twRO `data/luafiles514/lua files/navigation/navi_mob_tw.lub`（`Navi_Mob`：欄 5 名稱 CP950、欄 6 AegisName） | 用 AegisName 對 `upstream/rathena/db/re/mob_db.yml` 取得怪物 ID |
| NPC 名 | twRO `navi_npc_tw.lub`（`Navi_Npc`：欄 1 地圖、欄 5 名稱、欄 7、8 座標） | 對 rathena 腳本裡 NPC 的地圖與座標，取 3 格內最近的一筆 |
| 對話 | `tools/twro_text/tables/*.tsv`，手工翻譯 | 見 §4 |
| 任務相關的人名、地名 | twRO `data/questid2display.txt`（官方任務名稱與說明，經 `tools/datagen/build_quest_db.py` 轉成 `build/quest_db.tsv`） | 用任務編號對 `upstream/rathena/db/re/quest_db.yml` 的英文標題，再找同一段劇情裡的名字，見 §7 |

查過的其他來源：

- rAthenaCN 的 NPC 腳本仍是英文。
- rathena-intl 沒看到中文檔。

兩者都記在 [../references.md](../../5-research/502-references.md)。

## 3. 覆蓋率（2026-12-07）

| 項目 | 有 twRO 中文 | 沒有 |
| --- | --- | --- |
| 怪物（`mob_db.yml` 的 ID） | 1,184 | 1,491 |
| NPC（rathena 腳本中有名字的 NPC，以地圖＋座標＋名稱計） | 6,604 | 10,600 |
| 對話列 | 100,058（見下表），伺服器載入的 NPC 腳本全部有翻 | 無 |

對話列按檔案分：

| 檔案（`tools/twro_text/tables/`） | 列數 | 內容 |
| --- | --- | --- |
| `kafra.tsv` | 90 | Kafra 職員 |
| `guides.tsv`、`guides_more.tsv` | 802 | 各城鎮解說員（含 `<NAVI>` 地點名） |
| `jobs_first.tsv` | 226 | 一轉 |
| `jobs2_*.tsv`（15 個） | 5,306 | 二轉：騎士、祭司、巫師、鐵匠、獵人、刺客、武僧、賢者、鍊金術師、詩人、舞孃、流氓、十字軍、拳聖、悲憫之子 |
| `prontera.tsv` | 185 | 普隆德拉城內 |
| `city_*.tsv`（32 個） | 4,521 | 其他城鎮：alberta aldebaran amatsu ayothaya brasilis comodo dewata dicastes eclage einbech einbroch geffen gonryun hugel izlude jawaii lighthalzen louyang lutie malangdo malaya manuk mora morocc moscovia niflheim payon rachel splendide umbala veins yuno |
| `terms_common.tsv` | 34 | 腳本執行時填進 `{*}` 的英文字，例如依性別放的 lad／lass、he／she |
| `re_jobs_novice_*.tsv`（4 個） | 2,820 | 初學者學院（Novice Academy） |
| `jobs*`、`re_jobs*`（共 15 個） | 5,100 | 進階一轉、進階二轉、三轉、擴充職業（忍者、神槍手、跆拳等）、喵族 |
| `quests*`、`re_quests*`（共 94 個） | 64,042 | 任務、技能任務、封印任務、新裝備任務、伊甸園 |
| `instances.tsv`、`re_instances_*.tsv`（7 個） | 5,714 | 副本 |
| `re_custom_lasagna_*.tsv`（3 個） | 2,081 | 拉薩尼亞（喵族新手村） |
| `airports`、`battleground*`、`guild*`、`re_guild*`（9 個） | 1,183 | 飛行船、戰場、攻城 |
| `events`、`merchants`、`re_merchants_*`、`other*`、`re_other`、`kafras`、`re_kafras`（14 個） | 7,886 | 節慶活動、商人、其他 NPC |
| `terms_fills.tsv` | 68 | 任務裡填進 `{*}` 的詞：方位、顏色、猜拳、序數、賢者任務的屬性名等 |

沒有中文的清單由 `--report` 產生在 `build/twro_text_missing.tsv`。

NPC 沒對到的多半是以下幾類：

- 隱形觸發點與副本 NPC，例如 `1@ge`。
- Turbo Track（`turbo_*`）。
- 任務地圖（`que_*`、`job_*`）。
- 位置跟 twRO 不同的 NPC。

## 4. 對話翻譯的格式與比對

`tools/twro_text/extract_npc_text.py OUT.tsv SCRIPT...` 從腳本抽出要翻的列，格式是 `種類<TAB>英文<TAB>中文`：

| 種類 | 內容 |
| --- | --- |
| `say` | 一段連續的 `mes`。英文的換行在檔案裡寫成 `\n`，中文可以自己重新斷行 |
| `menu` | `select()`、`prompt()`、`menu`、`setarray ...$` 裡的選項。Kafra 選單是用 `setarray` 組出來的，見 `upstream/rathena/npc/kafras/functions_kafras.txt` |
| `term` | 填進 `{*}` 的詞：解說員 `F_Navi("地點", ...)` 的地點名，以及 `terms_common.tsv` 手加的詞。中文寫 `{empty}` 表示這個英文字在中文句子裡不需要（is／are、the、複數 s），顯示時拿掉 |
| `mate` | 種類編號、英文、中文：寵物、生命體、精靈、傭兵剛得到時的名字（「Poring」「Lif」）。種類和名字都相同才換，主人取的名字照原樣 |
| `foe` | 腳本給個別怪物取的名字，手寫在 `quest_monsters.tsv`，不是抽出來的。client 先查這個名字，查不到才用該種類的中文名。獵人考場的「Job Change Monster」因此顯示成「轉職用魔物」，不會每隻都寫「腐屍」 |

- 不是字串常值的部分（玩家名、數字、變數）寫成 `{*}`。中文要保留相同數量、相同順序的 `{*}`。
- `^RRGGBB` 色碼數量也要一樣。
- 已翻好的列重跑 extract 時會保留；中文還空著的列，`build_twro_text.py` 會跳過。
- 除了 `{*}`、`
` 與色碼外沒有任何英文字母的列（例如 `[{*}]
{*}.`、`{*}...`）不會寫出，client 載入時也會略過。這種列會把任何同樣形狀的句子吃掉：原本 `jobs2_star_gladiator.tsv` 有一列 `[{*}]
{*}.`，造成騎士團長的歡迎詞沒被翻到。
- 腳本字串裡的 TAB 會換成空白（`upstream/rathena/npc/cities/splendide.txt:422`），免得把一列切成四格。

client 端（`ro_client/src/locale/twro_text.cpp`）的處理順序：

1. 對話視窗在每次 next、close、選單或輸入框出現時，把這段期間收到的行合成一段來查（`NpcWindow::translate_block`）。
2. 從第一行開始找「最長、能對上一個 `say` 列」的連續行。對不到時就逐行查，`[名字]` 這種說話者標籤用 NPC 名稱表換掉。腳本裡被 `if` 切開的兩段，在畫面上會連在一起出現，這個方式也能對上。
3. `{*}` 抓到的內容先查 `term`，也支援 `[地點]`、`<NAVI>[地點]<INFO>…</INFO></NAVI>`（`upstream/rathena/npc/re/guides/navigation.txt` `F_Navi`，只翻地名，標籤保留）與 `^RRGGBB地點^000000` 三種包法。查表時一行裡的 `<NAVI>` 保留不拿掉，表的英文欄也有這些標籤；顯示方式見 [343-npc-markup.md](343-npc-markup.md)。
4. 選單選項先查 `menu`，再查 `say`。

查不到的一律照英文顯示。

## 5. 產生與使用

```sh
# 抽出要翻的列（新腳本或腳本更新後）
python tools/twro_text/extract_npc_text.py tools/twro_text/tables/<名稱>.tsv upstream/rathena/npc/.../xxx.txt
# 產生 client 用的表（放在 appearance_db.json 旁邊）
python tools/twro_text/build_twro_text.py --lub-tool <絕對路徑>/ro_lub_dump.exe \
  --grf assets/twro/data.grf --grf assets/twro/data0.grf --rathena upstream/rathena \
  --appearance build/appearance_db.json --out build/twro_text.tsv --report build/twro_text_missing.tsv
```

- client 啟動時會讀 `appearance_db.json` 同目錄的 `twro_text.tsv`。讀到時 log 會印出怪物、NPC 與對話列數，例如 `twro_text.tsv: 1184 monsters, 6604 NPCs, 99735 dialogue rows`。client 的數字比 `build_twro_text.py` 印的少，是因為不同檔案裡英文相同的列只算一次。
- `--appearance` 不能省：少了它，約 1.9 萬列道具名稱（`noun`）會不見，指令也不會報錯。
- 沒有這個檔就照舊顯示英文。
- 角色身上保留伺服器原名（`Actor::server_name`），`--npc-test` 用英文或中文名都找得到 NPC。

## 6. 實測（2026-12-07，skilltest1，測完已把位置改回 prt_fild05 200,198）

| 畫面 | 截圖（`assets/twro-text/`） |
| --- | --- |
| 普隆德拉西門：卡普拉 職員、解說員 | `npc_names_prontera.png` |
| prt_fild05：蜂兵、盜蟲 | `monster_names_prt_fild05.png` |
| Kafra 歡迎詞 | `kafra_dialog.png` |
| 解說員選單與 `[道具店]` 地點連結 | `guide_menu_navi.png` |
| 劍士公會服務人員對話與選單 | `swordman_menu.png` |
| 騎士團長 赫曼（`prt_in`，騎士轉職） | `knight_captain.png` |
| 斐揚的小姐（`payon` 246,154） | `payon_lady.png` |

第三輪（2026-12-07）：client 載入新表時印出 `twro_text.tsv: 1184 monsters, 6604 NPCs, 99735 dialogue rows`。在普隆德拉點「青年」（`upstream/rathena/npc/quests/skills/bard_skills.txt`）與「騎士團長」（`knight_skills.txt`），頭上名字是中文，`--trace` 看得到 `0x0090` 點 NPC 後收到 `0x00b4` 對話與 `0x00b5`／`0x00b6`。這兩段對話是一頁接一頁自動按掉的，截圖沒抓到對話視窗，所以只對照 `build/twro_text.tsv` 確認兩段英文都有中文列。另外，這次用英文名 `--npc-test "Young Man"`、`"Grand Master"` 都沒點到 NPC，改用中文名才點到，跟 §5 說的「英文或中文名都找得到」不符，還沒查原因。

## 7. 待確認與還沒做的

- **翻譯者自訂的名稱（推論，非 twRO 官方）**：對話中提到、但 twRO 導航表沒有的名字是音譯或意譯的，例如：
  - Kafra Leilah 卡普拉 萊拉
  - Father Mareusis 馬雷烏西斯神父、Mother Mathilda 瑪蒂爾達修女
  - Library Girl Ellen 圖書館少女 艾倫
  - Royal Guard 皇家禁衛軍、Magic Gear Master 魔導戰甲管理員
  - Geffen Tower 吉芬魔法塔（twRO 地圖名是「吉芬 中央塔」）
  - 酒保菜名「酥脆酸溜溜」「香噴噴好好吃」
- **twRO 表裡自己的寫法**：保持原樣，例如：
  - 「卡普拉 職員」中間有空白。
  - 弓箭手公會的 NPC 名是「工會服務人員」。
- **第二輪的名稱統一**：翻譯分多批做，最後把各檔的寫法統一：
  - 地名照 twRO `data/mapnametable.txt`：菲音斯（Veins）、汶巴拉（Umbala）、龍之城（Louyang）、哎喲泰雅（Ayothaya）、阿盧納貝茲（Arunafeltz）。Moscovia 在 `navi_npc_tw.lub` 的 NPC 名裡是「莫斯科比亞」，地圖名是「莫斯科」，兩種都保留。
  - Cool Event Corp. 照 `navi_npc_tw.lub` 的 NPC 名寫成准它企劃公司。
  - Kafra 職員的名字 twRO 表裡沒有，統一用萊拉（Leilah）、帕薇安（Pavianne）、蘿希（Roxie）、卷毛蘇（Curly Sue）。這是自訂譯名（推論，非官方）。
- **第二輪自訂的名稱（推論，非 twRO 官方）**：每份檔案都有一些 twRO 表裡沒有的人名、地名，由翻譯者音譯或意譯，例如：
  - 巫師：勞勒爾（Raulel）、凱瑟琳‧梅迪奇
  - 拳聖：武剛、達如、沸流、雉姬（從韓文名猜的）
  - 汶巴拉：雨檀族各人名（哈坦、柯坦……）
  - 龍之城：智清麗、張小吉、紅苗
  - 爪哇：調酒名與服務生名
  - 穆拉村：草精族各 NPC
  完整清單在各批翻譯的工作紀錄，沒有放進 repo；要查某個名字時，先看 twRO 的 `navi_npc_tw.lub` 有沒有，沒有就是自訂。
- **玩家要打字回答的地方**：伺服器拿玩家打的字和英文比對（`compare()` 或 `==`）。2026-12-29 起可以直接打中文：`tables/answers.tsv` 的 `answer` 列寫英文和中文，client 收到中文就送出英文（`TwroText::answer`），伺服器不用改。打英文照樣會過。
  - 德瓦他神殿的許願、盧恩石的名稱、拉赫的誓詞、神器封印任務的三個暗號、賓果都是這樣做，提示裡的「請用英文輸入」也拿掉了。
  - 流氓轉職的密碼片語和修士轉職的禱詞是用選的，不必打字。選項以前寫成「中文（English）」才分得出單複數，現在每個選項的中文都不同，例如「升級一件道具。」和「製造一件道具。」。
  - 比對時不看空白、標點、底線和大小寫，所以兩個答案的中文不能只差在這些地方。`Bingo` 是「賓果」，`BINGO` 就得另外取名，叫「賓果連線」。`twro_text_check.py` 會擋下一個中文對到兩個英文的列。
  - `answers.tsv` 裡標 `{keep}` 的有 78 列，分三種：打字比賽的亂碼和咒文；字母本身就是題目的，例如魅影追蹤者的位移密碼 `HONESTY`→`IPOFTUZ`、用英文鍵盤打的韓文；同一題的另一種寫法（`stein`、`STEIN`、`S.T.E.I.N`），中文已經對到其中一個。詩人轉職的歌詞和鍊金術師的字母重組題不在這份表裡，也是照打英文。
- **刻意不翻的**：精靈語、沙巴赫族語這類腳本自己造的語言（`city_splendide.tsv`、`city_manuk.tsv`、`city_dicastes.tsv`）照原文，只翻說話者標籤。`upstream/rathena/npc/re/cities/dicastes.txt` 的沙巴赫族語句不是 UTF-8 編碼，extract 讀成 U+FFFD，所以 `city_dicastes.tsv` 有 47 列含 U+FFFD。這些列照抄英文欄，跟伺服器送來的位元組對不上，不會有作用。
- **第三輪（全部腳本）的做法**：伺服器載入的 449 個 NPC 腳本裡，前兩輪沒翻的這一輪全部翻完。檔案太長時拆成 `_01`、`_02`……，extract 會跳過已經在同資料夾其他 `.tsv` 裡的列（`tools/twro_text/extract_npc_text.py` 的 `elsewhere`），所以同一句不會在兩個檔裡各翻一次。有 83 個腳本沒有自己的 `# source:` 行，因為它們的句子全都已經在別的檔案裡（例如攻城的城堡腳本彼此相同）；用 extract 重抽一次，新增 0 列。
- **第三輪的名稱統一**：分批翻完後，用一份規則表把同一個名字的不同寫法改成一種，大約改了 1,000 列。以 twRO 表裡有的寫法為準，例如：
  - 地名：莫斯科（地圖名；NPC 名「莫斯科比亞 解說員」「莫斯科比亞 宣傳使節」照 `navi_npc_tw.lub` 保留）、雷根貝勒、愛芙海姆、魔物終結塔（地圖名 `1@tower`）。
  - Phantasmagorika 用「夢幻祕境」，來源是 `navi_npc_tw.lub` 的 NPC 名「夢幻祕境工作人員」。
  - 說話者標籤 `[名字]` 的英文名在 twRO NPC 表裡有、而且只差空白或間隔號時，改成 twRO 的寫法，例如「傑德 大神官」「莫斯科比亞 解說員」，共 1,039 列。
  - 三轉職業名照 twRO 裝備說明（`build/ui_partials.tsv` 的「可裝備職業」行）：盧恩騎士、咒術士、遊俠、大主教、機械工匠、十字斬首者、皇家禁衛隊、妖術師、宮廷樂師、浪姬舞者、修羅、基因學者、魅影追蹤者。原本寫的「大法師、元素使、浪跡舞者」不是官方寫法，第四輪已改正（見 [342-twro-text-all.md](342-twro-text-all.md)）。
- **對照 twRO 任務文字修正譯名（2026-12-07）**：`data/questid2display.txt` 有 twRO 官方的任務名稱與說明，裡面提到很多 NPC、地名與道具。做法：
  1. 找出翻譯者自訂、而且在官方任務文字裡完全找不到的中文名，共 3,178 個。
  2. 逐一用任務編號（腳本的 `setquest` 等）或英文任務標題找到同一段劇情，比對官方寫法。只收有任務編號佐證的，共 227 筆，清單在 341-twro-quest-names.tsv（未公開）（英文、原譯名、官方寫法、任務編號）。例如 Father Mareusis 改成馬勒西斯神父（任務 1001），Raspuchin 改成拉斯普琴（2031）。
  3. 只改英文欄有那個名字的列，共約 6,000 列。同名不同人的（Robert、Strom、Alice、Theodore、Recruiter、Jenny、Margaret）只改清單註明的檔案。
  - 跟 `navi_npc_tw.lub` 的 NPC 名一樣的譯名不改，NPC 表優先，例如「李大人」「菲依雅祭司」「傷心的阿姨」。所以同一人可能在說話者標籤用 NPC 表的名字、在任務視窗用任務文字的名字，這是 twRO 兩份資料本身不一致。
  - 官方原文「小醜皮埃爾」照「小丑」修正。
  - 沒改的：Gloria（攻城地名，任務裡對到的是技能名「幸運之頌歌」，無法確認）；只出現名不出現姓、或頭銜對不上的（例如 Shurank Chainlier、Tadde）。
- **第三輪留下的待確認（推論，非官方）**：
  - 說話者標籤有約 1,250 列跟 twRO NPC 表的同英文名不一樣，多半是表裡同名的其他 NPC（例如 Mingmin 在表裡對到「王者狩獵委託」），翻譯者改用自訂名，例如明明、露娜妮、老丁。
  - 同一人不同寫法還沒統一的：Holgren 霍格倫 與表中 Hollgrehenn 忽克連；Gunslinger 任務的 Selena 瑟琳娜 與 Celena 賽蕾娜；Kar 在 `re_quests_30` 是卡爾、在 `re_quests_04` 是柯杜威；Lutie 有薑餅城與路緹兩種。
  - 官方任務文字沒提到的自訂名稱（3,178 個裡的大多數）維持自訂。
  - `re_quests_08` 的 Thorn 與 Michael 都翻成米賀爾。
  - 照 `idnum2itemdisplaynametable.txt` 物品名翻的：Hammer of Blacksmith 是「高級鐵砧」、Ashura 是「匕首」，在句子裡讀起來可能怪。
  - 封印任務的地屬性：測驗答案是「大地」，共用選單是「地」。
  - 用色碼包起來的填空詞，例如 `^FF45FFRed`，查不到 term，照英文顯示。
  - 自訂名稱清單（翻譯者音譯或意譯）沒有放進 repo，要查某個名字時先看 twRO 的 `navi_npc_tw.lub`，沒有就是自訂。
- **不在這次範圍**：伺服器系統訊息，例如登入時的 `Welcome to rAthena!...` 來自 rathena 的 motd 與 `conf/msg_conf/`，不屬於 NPC 對話。

## 8. 連自研的 ro_server 時（2026-12-11，PRD M3-5）

翻譯全在 client 端查表，伺服器送的仍是英文。所以 ro_server 不用載入翻譯表，只要送出跟 rAthena 逐 byte 相同的名稱和對話，client 就會顯示一樣的中文（PRD §5.9（未公開））。

docker 裡的 rAthena 讀的是：

| 來源 | 怎麼進到 rAthena | ro_server 怎麼讀 |
| --- | --- | --- |
| `upstream/rathena` 的 `npc/`、`db/`、`conf/` | `server/docker-compose.yml` 以 `../upstream/rathena` 為 build context，`server/rathena.Dockerfile` 把整個樹 `COPY` 進映像 | 經 `ro_server/rathena` 目錄連結讀同一批檔（PRD §4.4 F10） |
| 測試 NPC `server/npc/ro_client_test.txt`（Input Tester、14 個免費服飾商店等） | 唯讀掛到 `/rathena/npc/custom/`，`server/conf/map_conf.txt` 的 `npc:` 行載入 | `ro_server/data/import/npc/ro_client_test.conf` 的 `npc:` 行直接讀原檔，不複製 |
| `server/db/import/item_cash.yml` | 沒有掛載，要手動 `docker compose cp`（`docs/1-guide/103-tools-usage.md`） | 沒有讀。商城（`0e33e63`）讀 `upstream/rathena/db/item_cash.yml` 和 `ro_server/data/import/db/item_cash.yml`（`ro_server/src/RoServer.Core/Economy/CashShop.cs` 第 31、55 行），後者目前不存在，所以 `server/db/import/item_cash.yml` 的內容還不在 ro_server 的商城裡 |

順序有一點不同：rAthena 先讀 `ro_client_test.txt`（`map_athena.conf` 的 import），再讀 `npc/re/scripts_main.conf`；ro_server 是後讀，只影響 NPC 編號的先後。

字串怎麼走（ro_server）：

- NPC 腳本以 Latin-1 讀入（`ro_server/src/RoServer.Scripting/Rathena/NpcFileParser.cs`、`ro_server/src/RoServer.Core/Data/NpcFiles.cs`），一個 byte 對一個 char，再用 Latin-1 寫回 byte，所以 CP949 的韓文、UTF-8 的中文商店名都原樣保留。`mes` 的字串從字串表取出 bytes，經 Game API 的 `TextBytes` 送到 `ZC_SAY_DIALOG`，中間不轉碼。
- 魔物名用生怪行寫的名字（`npc_parse_mob` 的 `%23[^,]`），`--en--`、`--ja--` 才用 `mob_db.yml` 的 `Name`、`JapaneseName`。
- YAML 由 YamlDotNet 當 UTF-8 解碼，rAthena 的 rapidyaml 則保留原始 bytes。`RathenaYaml.Str` 會把非 ASCII 的值轉回檔案裡的 UTF-8 bytes，例如 `Cleaning Robot Ω`（`upstream/rathena/db/re/mob_db.yml` 第 105449 行）送出的是 `CE A9`；檔案若有不是 UTF-8 的 byte，載入時直接報錯，不會悄悄換成 U+FFFD。

這次修掉的差異：

| 問題 | 修正 |
| --- | --- |
| 魔物、物品名裡的非 ASCII 字元被 Latin-1 編成 `?` | `ro_server/src/RoServer.Core/Data/RathenaYaml.cs` 的 `RawBytes` |
| 公告 `ZC_BROADCAST`／`ZC_BROADCAST2` 結尾多一個 0（rAthena 的長度是 `strlen + 1`，`upstream/rathena/src/map/clif.cpp` 的 `clif_broadcast`） | `ro_server/src/RoServer.Core/Api/BroadcastApiService.cs` 的 `BroadcastPacket` 不再自己補 0，由編碼器補 |
| 點 NPC、魔物名字的 `CZ_REQNAME` 沒有回應 | `ro_server/src/RoServer.Modules.Network/MapServer.cs` 照 `clif_name` 回 `ZC_ACK_REQNAMEALL_NPC`（`show_mob_info` 為 0 時） |

驗證：

- 2026-12-11 用 skilltest1 連 docker rAthena（站在 prontera 156,191，沒有移動，測完登出），寫了一支一次性的探測程式（沒有放進 repo）：
  - `YuNa#pront` 的 `ZC_NOTIFY_STANDENTRY` 名稱是 `59754E612370726F6E74`（`YuNa#pront`）。
  - `免費頭上3#cs3` 是 `E5858DE8B2BBE9A0ADE4B88A3323637333`，也就是檔案裡的 UTF-8。
  - 兩個 NPC 的 `CZ_REQNAME` 都回 `0x0adf`，group 0、title 空白。
  - 點 YuNa 收到的第一個 `ZC_SAY_DIALOG` 是 `B4000F00…5B59754E615D00`，長度 15 = 8 + `[YuNa]` 6 bytes + 結尾 0。
- ro_server 這邊由 `ro_server/tests/RoServer.Integration.Tests/StringFidelityTests.cs` 走真的 socket 檢查同樣三件事，期望值直接從腳本原檔取 bytes。另外檢查 prt_fild08 每隻魔物的名稱都等於 `npc/re/mobs/fields/prontera.txt`、`npc/re/mobs/academy.txt` 生怪行上的名字。`ro_server/tests/RoServer.Core.Tests/StringFidelityTests.cs` 檢查 `mob_db.yml`、`item_db_etc.yml` 的非 ASCII 名稱。
- 2026-12-16 用 `dist/ro_client.exe` 連 ro_server 看畫面（PRD M3-5）：新帳號 `m35zh`，角色站在 prontera 156,185，ro_server 用自己的埠 7930～7932 和資料庫 `ro_m35`，client 加 `--control` 自動操作。
  - 普隆德拉解說員（prontera 154,187）：標題「[普隆德拉解說員]」和三行介紹是中文，下一頁之後的選單是「[ 主要設施 ]」「[ 商人與服務人員 ]」「清除小地圖上的標記」「取消」。選「取消」，收到 0x00b6 後按關閉，送出 0x0146。
  - 聊天框：`@heal`、`@zeny`、`@item` 的回覆是「HP 和 SP 已經恢復。」「目前的 Zeny 已變更。」「道具已建立。」；玩家說話照原文顯示。
  - 背包：紅色藥水的名稱和說明是中文。
  - `twro_text_missing.tsv` 沒有新增任何一行。截圖在 `<work>\prd-close\m35\run2\`（`1_npc_dialog.png`、`2_npc_menu.png`、`3_chat_system.png`、`4_item_names.png`）。
  - 登入時的 `Cannot determine SVN/Git version.`、`Welcome to rAthena!` 照英文顯示，rAthena 的 motd 也一樣。`@broadcast` 在 ro_server 是未知指令，rAthena 有這個指令。
- 還沒對照的：GM 指令回覆。`ro_server/src/RoServer.Modules.Gm/GmCommands.cs` 有 17 句不在 `upstream/rathena/conf/msg_conf/map_msg.conf` 裡，例如 `This command needs a character.`、`{名字} kicked.`，`sys_map_msg.tsv` 查不到，client 會照英文顯示。
