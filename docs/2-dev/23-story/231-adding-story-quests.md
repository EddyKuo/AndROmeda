# 231 新增劇情流程

從找資料到在遊戲裡玩得到，一段劇情怎麼加進來。分兩種情況：

| 情況 | 做法 |
| --- | --- |
| rAthena 已經有腳本（大約到 EP18） | 不用重寫，`ro_server` 會直接載入。照 §2 找到腳本，翻譯、測試就好 |
| rAthena 沒有（EP19～EP21、CH1、四轉轉職），或是自己原創的劇情 | 照 §3 用 C# 寫 |

先把 [221 Server 開發指南](../22-server/221-server-development.md) 的環境跑起來。

## 1. 劇情參考哪些網站

下面的網站用來了解**流程和順序**：先找誰、要幾等、去哪張地圖。最後查證日是 2026-12-15。

### 1.1 台服（繁體中文，先看這些）

| 網站 | 適合查 | 轉載規則 |
| --- | --- | --- |
| [巴哈姆特 RO 哈啦板](https://forum.gamer.com.tw/B.php?bsn=4212)（[精華區](https://forum.gamer.com.tw/G1.php?bsn=4212)） | 各 EP 主線、每日、新手任務，最完整 | 未經授權不得轉載 |
| [銀雪的 RO 筆記本](https://ro.ginyuki.com/)（[版本年表](https://ro.ginyuki.com/ep)、[新聞](https://ronews.ginyuki.com/)） | 劇情任務、轉職、各版本日期 | 禁止轉載 |
| [仙境全書](https://ro.ntome.com/) | 轉職攻略、伊甸園 150 個看板任務 | 註明出處可轉載 |
| [卡哞哞任務筆記](https://s010381.blogspot.com/) | 經典任務的座標和步驟（2013～2022） | 未聲明 |
| [天空公會任務資料站](https://sites.google.com/view/rosky/book/quest) | EP16.1 之後，每筆帶座標 | 未聲明 |
| [巴哈攻略百科](https://acg.gamer.com.tw/wikimenu.php?s=4708) | 查有哪些舊任務，內容停在 2012 年前後 | 未經授權不得轉載 |
| [PTT RO 板](https://www.ptt.cc/bbs/RO/) | 玩家整理與討論。只能自己用瀏覽器看，不要用程式抓 | 要原作者同意 |
| [GNJOY 官方公告](https://ro.gnjoy.com.tw/Notice/Notice_List?type=4) | 開放日、等級條件、前置任務 | © GRAVITY |
| [舊官方任務介紹](https://web.archive.org/web/20160607012721/http://ro.gnjoy.com.tw:80/guide/mission.aspx)（Wayback 存檔） | 33 個經典任務的官方流程 | © GRAVITY |

常用的巴哈文章：

| 範圍 | 文章 |
| --- | --- |
| 新手到 EP14.3 | [2026 年新手主（支）線任務統整](https://forum.gamer.com.tw/C.php?bsn=4212&snA=439612) |
| 每日、每周任務 | [常見每日／每周任務懶人包](https://forum.gamer.com.tw/C.php?bsn=4212&snA=439835) |
| EP16.1 七王 | [攻略串](https://forum.gamer.com.tw/C.php?bsn=4212&snA=410691)、[flyrabt](https://home.gamer.com.tw/artwork.php?sn=5936014) |
| EP17.2 賢者遺跡 | [攻略串](https://forum.gamer.com.tw/C.php?bsn=4212&snA=429498)、[jay2310](https://home.gamer.com.tw/artwork.php?sn=6309952) |
| EP18 祈禱的方向 | [攻略串](https://forum.gamer.com.tw/C.php?bsn=4212&snA=431256)、[jay2310](https://home.gamer.com.tw/artwork.php?sn=6334844) |
| EP19 雪花之地 | [精華文章](https://forum.gamer.com.tw/G2.php?bsn=4212&sn=16596)、[官方專頁](https://event.gnjoy.com.tw/Ro/ACT_20240508_ep19/ep19_UpdateInformation) |
| EP20 不死者 | [攻略串](https://forum.gamer.com.tw/C.php?bsn=4212&snA=436659)、[flyrabt](https://home.gamer.com.tw/artwork.php?sn=6264388) |
| EP21 英雄的時代 | [攻略串](https://forum.gamer.com.tw/C.php?bsn=4212&snA=438145)、[jay2310](https://home.gamer.com.tw/artwork.php?sn=6307767) |

### 1.2 其他地區（補台服沒寫到的分支）

| 網站 | 語言 | 適合查 |
| --- | --- | --- |
| [iRO Wiki](https://irowiki.org/wiki/Episode) | 英文 | 分支、條件、獎勵最完整 |
| [iRO 官方更新頁](https://renewal.playragnarok.com/news/) | 英文 | 副本條件與冷卻時間 |
| [Divine Pride](https://www.divine-pride.net/database/quest) | 多語，可切 twRO | 用任務 ID 查名稱和任務鏈 |
| [RateMyServer](https://ratemyserver.net/quest_db.php) | 英文 | 經典轉職、頭飾任務 |
| [Inven](https://www.inven.co.kr/board/ro/1951) | 韓文 | 新 EP 最早有攻略 |
| [MuhRO Wiki](https://wiki.muhro.eu/) | 英文 | EP15～EP19 |
| [jRO 攻略 wiki](https://wikiwiki.jp/roquedata/) | 日文 | 經典城市任務 |
| [RO 小冊子](https://ro.dvg.cn/) | 簡體中文 | EP17 前後的主線 |

每個網站的涵蓋範圍、陷阱，以及「哪一類任務先看哪裡」的對照表，見 [twRO 任務攻略的線上來源](236-quest-sources.md)。各版本的日期、主線順序和對應的腳本檔見 [twRO 版本與任務年表](237-quest-history.md)。

### 1.3 使用這些網站的規則

- **不要把攻略的文字、截圖、表格放進 repo。** 看懂流程後，對話自己寫。
- 在程式註解或 commit 裡留網址，方便之後查證。
- 不要用程式大量抓網頁。PTT、iRO Wiki、Fandom 都禁止自動抓取，Divine Pride 的 API 禁止拿來複製整個資料庫。
- 攻略和 rAthena 腳本說法不一樣時，`ro_server` 照腳本，差異記下來。

## 2. rAthena 已經有腳本的劇情

1. **找到檔案。** 查 [任務年表](237-quest-history.md) 的「rathena」欄，或用攻略上的地圖和座標搜尋：

   ```powershell
   rg "^izlude_in,7[0-9],17[0-9]," upstream/rathena/npc
   ```

2. **確認有載入。** 檔名要出現在 `upstream/rathena/npc/re/scripts_athena.conf` 這類設定檔。
3. **讀出流程。** 追任務變數：誰把它設成 1，誰在檢查 1，依序往下。步驟和實例見 [234 從 NPC 腳本反推任務流程](234-deriving-quest-flow.md)。
4. **補中文。** 對話的中文在 `tools/twro_text/tables/`，格式見 [CONTRIBUTING](../../../CONTRIBUTING.md#翻譯)。
5. **測試。** 寫一份走查，讓程式照順序把整段任務走完：[235 NPC 任務走查測試](235-npc-quest-walkthrough-tests.md)。

要改 rAthena 腳本的行為時，不要動 `upstream/`。把自己的腳本放在 `ro_server/data/import/npc/`，再從那裡的 `.conf` 載入。

## 3. 自己寫一段劇情

以一個三段的小故事「失蹤的信差」為例，完整檔案在 [`examples/courier-story/`](examples/courier-story/)：

```mermaid
stateDiagram-v2
    direction LR
    s0: 0 還沒接
    s1: 1 去找信差
    s2: 2 打 5 隻波利
    s3: 3 回去報告
    s4: 4 完成
    [*] --> s0
    s0 --> s1: 衛兵隊長（普隆德拉）
    s1 --> s2: 迷路的信差（南門外）
    s2 --> s3: 打完，回頭找信差
    s3 --> s4: 衛兵隊長給獎勵
```

| 接任務 | 野外找到信差 |
| --- | --- |
| ![衛兵隊長問要不要幫忙](../../images/story_accept.jpg) | ![信差請你打倒 5 隻波利](../../images/story_field.jpg) |

### 3.1 先寫流程，再寫程式

動手前把這張表填好：

| 進度 | 找誰 | 在哪裡 | 條件 | 做完之後 |
| --- | --- | --- | --- | --- |
| 0 | 衛兵隊長 | `prontera` 158,188 | 無 | 進度 1 |
| 1 | 迷路的信差 | `prt_fild08` 165,360 | 無 | 登錄任務 900001，進度 2 |
| 2 | 迷路的信差 | 同上 | 打 5 隻波利 | 任務完成，進度 3 |
| 3 | 衛兵隊長 | 同第一格 | 無 | 給獎勵，進度 4 |

也要想好每個 NPC 在**其他**進度時說什麼。玩家會亂點，不能沒反應。

決定編號：任務 ID 從 900001 開始編，自訂物品從 990001，避開官方用過的。座標在遊戲裡站到想要的位置，打 `@where` 就看得到。

### 3.2 定義任務

新增 `ro_server/data/import/db/quest_db.yml`：

```yaml
Header:
  Type: QUEST_DB
  Version: 3

Body:
  - Id: 900001
    Title: Lost Courier
    Targets:
      - Mob: PORING
        Count: 5
```

`Mob` 填 rAthena `mob_db` 的 `AegisName`。時限、指定地圖、掉落任務物品等欄位見 `upstream/rathena/db/re/quest_db.yml` 開頭的說明。

只靠對話推進、沒有打怪或時限的段落，不用登錄任務，存一個進度變數就夠了。

### 3.3 寫 NPC

在 `ro_server/src/RoServer.Content/Npcs/` 新增 `.cs` 檔。一個 NPC 一個類別，同一段劇情共用進度變數的名稱：

```csharp
internal static class CourierStory
{
    public const int QuestId = 900001;
    public const string Stage = "CN_CourierStage"; // 跟著角色存檔
}

public sealed class LostCourier : ContentNpc
{
    protected override ContentNpcSpec Spec =>
        new("迷路的信差::LostCourier#prt_f08", "prt_fild08", 165, 360, Dir: 4, Sprite: 97);

    protected override async Task OnClick(Talk talk)
    {
        talk.Say("[迷路的信差]");
        switch (talk.GetVar(CourierStory.Stage))
        {
            case 1:
                talk.Say("信被波利黏走了，幫我打倒 5 隻就能拿回來。");
                if (talk.Api.Quest.Set(talk.Context, CourierStory.QuestId).Ok)
                    talk.SetVar(CourierStory.Stage, 2);
                break;
            case 2 when talk.Api.Quest.State(talk.Context, CourierStory.QuestId, QuestCheckType.Hunting)
                        is { Ok: true, Value: 2 }: // 2：全部打完
                if (talk.Api.Quest.Complete(talk.Context, CourierStory.QuestId).Ok)
                    talk.SetVar(CourierStory.Stage, 3);
                talk.Say("信都找回來了！請替我交給隊長。");
                break;
            case 2:
                talk.Say("還沒打完 5 隻波利嗎？小心別被黏住。");
                break;
            default:
                talk.Say("呼……這裡的波利真多。");
                break;
        }
        await talk.Close();
    }
}
```

這是節錄，另一個 NPC 和所有分支在 [CourierStory.cs](examples/courier-story/CourierStory.cs)。

常用的動作：

| 要做的事 | 寫法 |
| --- | --- |
| 說話、換頁、選單 | `talk.Say`、`await talk.Next()`、`await talk.Choose("甲", "乙")`（回傳 1、2） |
| 給、收、數物品 | `talk.Give(501, 5)`、`talk.Take`、`talk.Count` |
| 給經驗 | `talk.Api.Unit.GainExp(talk.Context, base, job)` |
| 傳送 | `await talk.Warp("prontera", 156, 191)` |
| 立繪 | `talk.Cutin("kafra_01", 2)`，收起來用 `talk.Cutin("", 255)` |

四個容易出錯的地方：

- **先改進度，再給獎勵。** 反過來的話，中途斷線就能領兩次。
- **進度存在變數裡**，不要存在 C# 類別的欄位，重開就不見了。
- **最後一頁一定要 `await talk.Close()`**，不然玩家看不到關閉按鈕。
- **選項文字不能有半形冒號 `:`**，它是選單的分隔符號。

NPC 名稱的寫法、所有操作、計時器和事件見 [用 C# 寫新 NPC](232-content-npc-howto.md)。

### 3.4 讓 client 顯示任務說明

任務視窗的文字在 client 這邊，查 `build/quest_db.tsv`（跟 `appearance_db.json` 放同一個資料夾）。在檔案最後加一行，欄位之間用 Tab，存成 UTF-8：

```text
900001	失蹤的信差	幫信差拿回被波利黏走的信	在南門外打倒 5 隻波利，\n再回頭找迷路的信差。	500	200	4_M_MANAGER	165	360
```

欄位依序是：編號、標題、摘要、說明（`\n` 換行）、Base 經驗、Job 經驗、NPC 圖檔名、X、Y。經驗在這裡只是顯示用，真正給多少由 server 決定。

![任務視窗顯示標題、討伐數和獎勵](../../images/story_quest.jpg)

`build/quest_db.tsv` 由 `build_quest_db.py` 產生，重新產生後要再加一次，所以自己的那幾行另外存一份。討伐目標顯示 `Poring`，是因為那個名稱由 server 送來，`mob_db` 裡是英文。

NPC 對話直接寫中文就會顯示，不用加翻譯表。用到新的圖片、物品圖示或立繪時，打包方式見 [內容製作指南](233-content-pipeline.md) §7。

### 3.5 在遊戲裡試

```powershell
dotnet build ro_server/RoServer.slnx -c Debug
dotnet run --project ro_server/src/RoServer.Host -- --content-reload
dist/ro_client.exe --online --host 127.0.0.1 --port 7900
```

改對話只要重新 `dotnet build ro_server/src/RoServer.Content`，server 會自動換上新的。改 `quest_db.yml` 要重開 server。

用 GM 帳號可以跳著測：

| 指令 | 作用 |
| --- | --- |
| `@warp prt_fild08 163 357` | 直接到 NPC 旁邊 |
| `@monster 1002 5` | 叫出 5 隻波利 |
| `@set CN_CourierStage 3` | 把進度改成 3 |
| `@setquest 900001`、`@erasequest 900001` | 登錄、刪除任務 |

### 3.6 寫測試

劇情很容易被之後的修改弄壞，所以要有一個測試從頭走到尾。範例 [CourierStoryTests.cs](examples/courier-story/CourierStoryTests.cs) 用真的連線點 NPC，檢查拒絕時進度不變、每一步進度正確、獎勵只給一次。把它放進 `ro_server/tests/RoServer.Integration.Tests/`，再跑：

```powershell
dotnet test ro_server/tests/RoServer.Integration.Tests --filter "FullyQualifiedName~CourierStoryTests"
```

### 3.7 自己跑一次這個範例

| 檔案 | 複製到 |
| --- | --- |
| `CourierStory.cs` | `ro_server/src/RoServer.Content/Npcs/` |
| `quest_db.yml` | `ro_server/data/import/db/` |
| `CourierStoryTests.cs` | `ro_server/tests/RoServer.Integration.Tests/` |
| `quest_db.tsv` | 內容加到 `build/quest_db.tsv` 最後 |

2026-12-19 測過：測試通過，也用 `ro_client` 連上去接了任務，上面三張圖就是那時候截的。

## 4. 完成前檢查

- [ ] 每個 NPC 在每個進度都有話說
- [ ] 選「不要」或中途關掉，進度沒有亂掉
- [ ] 下線再上線，進度還在
- [ ] 背包滿的時候，獎勵不會消失（給不出去就把進度改回去，寫法見範例的衛兵隊長）
- [ ] 獎勵不能重複領
- [ ] 任務視窗的文字、NPC 位置看過一遍
- [ ] 有從頭走到尾的測試
- [ ] 對話是自己寫的，參考的網址記在註解裡

## 5. 想接著做的話

rAthena 還沒有腳本、台服已經開放的主線有 EP19 雪花之地、EP20 不死者、EP21 英雄的時代、CH1 天地樹之歌，四轉轉職任務也沒有。來源都列在 §1，地圖和魔物要先確認你的 GRF 和 rAthena 資料庫裡有。建議從單一支線開始，不要一次做整個 EP。

[回操作手冊](../../1-guide/README.md)
