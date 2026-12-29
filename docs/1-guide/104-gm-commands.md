# 104 RO GM 指令與測試功能清單

本文以本專案的 `ro_client` 與 rAthena `1c3305835`、`PACKETVER=20260219` Main 為基準。完整指令查找見 rAthena 內建指令索引（未公開）。

## 目前怎麼使用

線上模式按 Enter 開啟一般聊天，可輸入 `@help refine`、`@commands` 或其他有權限的 `@` 指令。支援他人目標的命令可用 `#<指令> <角色名> <參數>`，以 `@charcommands` 查帳號可用範圍。`@` 與 `#` 都由伺服器依群組驗證。測試帳號初始群組為 `0`，本機曾暫時使用 `99` 實測 `@die`。批次測試可使用既有 `--chat-test` 傳一行。指令成功後，仍須確認 client 有處理對應的狀態更新，例如轉職後外觀、精煉後背包欄位和換圖後的場景。

[聊天實作](../../ro_client/src/app/client_actions.cpp#L422) · [群組設定](../../upstream/rathena/conf/groups.yml) · [測試帳號](../../server/sql/03-test-account.sql) · [client 實測](103-tools-usage.md#41-線上模式--online)

## 經典 RO 斜線 GM 指令

下表取自公開社群遊戲指南的歷史清單，再補上本機 rAthena 封包註解查得到的 GM 操作。Gravity Game Hub 的公開指南只列玩家快捷鍵。能核對的只有公開記錄和本機行為，官方營運內部的完整指令及各地區版本都還沒取得。表中「rAthena 斜線行為」指對應的專用封包。現有 `ro_client` 先用聊天 `@` 指令即可，要相容斜線指令得另做輸入轉接或封包支援。

| 經典命令 | 功能及本機測試方式 |
| --- | --- |
| `/hide` | GM 隱身，使用 `@hide`。 |
| `/mm`、`/mapmove` | 地圖傳送，使用 `@warp <地圖> <x> <y>`。 |
| `/shift` | 移動到指定角色，使用 `@jumpto <角色名>`。 |
| `/summon`、`/recall` | 將指定玩家移到 GM 身旁，使用 `@recall <角色名>`。原版 `/recall` 的識別方式依封包版本而變。rAthena 的 `@summon` 用於魔物。 |
| `/remove` | 依帳號識別移動到玩家，測試時可先選定角色再用 `@jumpto`。 |
| `/b`、`/nb` | 全服廣播，使用 `@broadcast`。順便驗證有沒有 GM 名稱和訊息顏色。 |
| `/lb`、`/nlb` | 本地廣播，使用 `@localbroadcast`。 |
| `/kill`、`/killall` | 本機 rAthena 的斜線封包用途是強制斷線。需要測遊戲內死亡時用 `@die` 或有權限的角色死亡指令。批次斷線對應 `@kickall`。 |
| `/check` | 查指定角色能力資料。可用 `#stats <角色名>` 測相近的查詢功能，專用檢視有自己的伺服器權限。 |
| `/item`、`/monster` | 本機伺服器有建立物品或魔物的傳統封包入口。測試發物品用 `@item`，生怪用 `@monster`，指定精煉及卡片用 `@item2`。舊 `/item` 另有金錢子命令及若干只在註解中記載的測試子命令。 |
| `/resetcooltime` | 技能冷卻重置，使用 `@resetcooltime`。 |
| `/rc` | 依角色名調整 manner 值。可用 `@mute`、`@unmute` 測聊天限制與解除。 |

[社群歷史清單](https://ragnaplace.com/en/ro/wiki/irowiki/Basic_Game_Control#GM_Commands) · [Gravity Game Hub 玩家快捷鍵](https://ro.gnjoy.asia/gameguide/?gg=3) · [地圖傳送](../../upstream/rathena/src/map/clif.cpp#L11547) · [本地廣播](../../upstream/rathena/src/map/clif.cpp#L13593) · [斷線與傳送](../../upstream/rathena/src/map/clif.cpp#L14775) · [物品、魔物與隱身](../../upstream/rathena/src/map/clif.cpp#L14905) · [角色檢查](../../upstream/rathena/src/map/clif.cpp#L15832)

## 本機常用 GM 功能

| 用途 | 現有指令與測試重點 |
| --- | --- |
| 指令查找、伺服器狀態 | `@help`、`@commands`、`@charcommands`、`@version`、`@uptime`、`@servertime`、`@rates`、`@users`。 |
| 發道具、建裝備 | `@item 501 10`、`@item2 <ID> <數量> <鑑定> <精煉> <損壞> <卡1> <卡2> <卡3> <卡4>`、`@itembound`、`@itembound2`、`@produce`、`@setcard`、`@identifyall`、`@repairall`。 |
| 精煉、移除、檢查 | `@refine 2 5` 對已穿戴的右手裝備加 5 級。另有 `@refineui`、`@enchantgradeui`、`@delitem`、`@itemlist`、`@cartlist`、`@storagelist`、`@storage`、`@guildstorage`。 |
| 轉職與成長 | `@jobchange 1`、`@baselevelup`、`@joblevelup`、`@statuspoint`、`@skillpoint`、`@stat_all`、`@trait_all`、`@resetstat`、`@resetskill`、`@reset`、`@zeny`、`@cash`、`@points`。 |
| 戰鬥、技能、生死 | `@heal`、`@healap`、`@die`、`@alive`、`@raise`、`@raisemap`、`@allskill`、`@useskill`、`@displayskill`、`@displayskillcast`、`@displayskillunit`、`@resetcooltime`、`@monsterignore`。 |
| 生怪、清場、掉寶 | `@mobinfo 1002`、`@monster 1002 5`、`@mobsearch`、`@showmobs`、`@whodrops`、`@whereis`、`@killmonster <地圖>`（有掉落）、`@killmonster2`（無掉落）、`@cleanmap`、`@cleanarea`、`@autoloot`、`@autolootitem`。驗證地面掉落時先關自動拾取。 |
| 全服倍率（只有 `ro_server` 有） | `@exprate 100` 讓經驗變 100 倍（魔物、MVP、任務），`@droprate 100` 讓掉寶變 100 倍（寶箱、地圖掉落 `db/re/map_drops.yml`，以及身上裝備另外加的掉落也算）。範圍 1～1000（上限可以用設定檔的 `MaxRateCommand` 改），`1` 是原本的倍率，不加數字會顯示目前倍率。馬上生效，不寫入設定檔，server 重開後回到原本倍率。每種物品的掉落率最高 100%。 |
| 經驗、倍率、地圖規則 | `@showexp`、`@showrate`、`@rates`、`@mapflag`、`@mapinfo`、`@setbattleflag`、`@reloadmobdb`。比對全服倍率、每圖規則、角色加成與實測結果。變更倍率後要確認是否重載魔物資料。 |
| 移動與存檔 | `@warp prontera 156 191`、`@where`、`@jump`、`@jumpto`、`@tonpc`、`@recall`、`@save`、`@load`、`@speed`、`@addwarp`。 |
| 外觀、特效與音效 | `@model`、`@dye`、`@changelook`、`@changedress`、`@bodystyle`、`@costume`、`@disguise`、`@undisguise`、`@size`、`@effect`、`@misceffect`、`@sound`、`@snow`、`@fog`、`@clearweather`。 |
| NPC、任務、活動 | `@shownpc`、`@hidenpc`、`@npcmove`、`@npctalk`、`@loadnpc`、`@unloadnpc`、`@reloadnpcfile`、`@reloadscript`、`@setquest`、`@checkquest`、`@completequest`、`@erasequest`、`@agitstart`、`@agitend` 及 SE／TE 版本。 |
| 多人與寵物 | `@who`、`@whomap`、`@stats`、`@trade`、`@invite`、`@changeleader`、`@changegm`、`@partyrecall`、`@guildrecall`、`@clone`、`@makehomun`、`@homlevel`、`@homfriendly`、`@homhungry`、`@homevolution`、`@pettalk`、`@makeegg`、`@hatch`、`@petfriendly <0-1000>`（寵物親密度）、`@pethungry <0-100>`（寵物飽足度）。 |
| 營運與管理 | `@broadcast`、`@localbroadcast`、`@kick`、`@kickall`、`@mute`、`@unmute`、`@jail`、`@unjail`、`@ban`、`@unban`、`@accinfo`、`@adjgroup`、`@addperm`、`@rmvperm`、`@reloadatcommand`、`@reloadbattleconf`。 |

完整註冊清單與別名（未公開） · [道具參數](../../upstream/rathena/conf/atcommands.yml#L622) · [清怪參數](../../upstream/rathena/conf/atcommands.yml#L795) · [精煉參數](../../upstream/rathena/conf/atcommands.yml#L1114) · [倍率變更參數](../../upstream/rathena/conf/atcommands.yml#L1257)

## 建議新增的 GM 測試功能

下面是還沒實作的功能。既有 GM 指令做得到的操作，優先包成表單或測試預設；需要看伺服器內部狀態的功能放在本機測試伺服器。

| 優先 | 功能 | 建議操作與驗收 |
| --- | --- | --- |
| P0 | 可搜尋的 GM 面板 | 依名稱、別名及用途搜尋，自動顯示 `@help`，支援最近使用、收藏、複製指令及顯示伺服器回覆。依伺服器可用指令清單顯示權限。 |
| P0 | 角色、物品、技能及地圖選擇器 | 支援繁中名稱、英文代號、ID、圖示、裝備部位與可穿戴條件。角色目標可從自己、同圖名單和畫面選取。 |
| P0 | 建立指定裝備 | 用欄位輸入數量、鑑定、精煉、卡片、綁定。隨機詞條、品級與附魔依伺服器支援提供可重現的測試配方。結果顯示實際建立的物品與槽位。 |
| P0 | 測試角色配方 | 一鍵準備指定職業、Base／Job 等級、能力、技能點、金錢及一組裝備。確認背包、角色外觀和能力值畫面同步。 |
| P0 | 地圖與座標工具 | 顯示當前地圖、GAT 格位、可走性與目標格。點圖傳送、書籤、召回第二測試角色、快速切到跨圖或跨伺服器測試入口。 |
| P0 | 生怪、訓練假人與清場 | 選魔物種類、數量、出生格和排列方式。預設可包括固定位置、高 HP、指定元素／體型的訓練目標，並能只清除本次佈置。 |
| P0 | 戰鬥、死亡與重登入 | 一鍵補滿或設定 HP／SP／AP、套用指定狀態、清冷卻、死亡、復活、回儲存點。腳本核對傷害、死亡畫面、斷線重登後裝備與狀態。 |
| P0 | 測試步驟與證據 | 每次操作記錄地圖、角色、命令、結果與時間戳。可加預期事件、逾時、截圖，匯出成重跑步驟與差異報表。記錄以可分享的角色識別及必要欄位為主。 |
| P1 | 掉寶與經驗解算 | 選魔物及角色，列出基礎值、全服倍率、地圖規則、等級差、角色加成與最終值。明確標示物品掉落表與地圖額外掉落的不同分母。 |
| P1 | 掉寶統計與固定種子測試 | 在測試伺服器執行 N 次掉落計算，統計命中數、樣本誤差和各掉落來源。若加入固定種子，需核對同一配置可重跑。 |
| P1 | 背包與角色狀態快照 | 存取測試角色的槽位、品項、精煉、穿戴、能力、技能和任務旗標。支援回復測試基線，驗證精煉、重疊視窗和丟棄後的狀態同步。 |
| P1 | NPC／任務測試器 | 跳至指定 NPC 或任務步驟，檢查對話、選單、數字與繁中輸入、商店、任務旗標及重登入後的進度。 |
| P1 | 兩帳號同步測試 | 在同圖／跨圖比較出入視野、移動、換裝、技能特效、聊天、隊伍共享經驗、交易與拾取歸屬。標出雙方的事件與時間差。 |
| P1 | 地形與渲染檢視 | 切換 GAT、GND 格線、頂點高度和法線、lightmap、模型邊界、點擊射線和路徑。固定鏡頭與光源批次截圖，用於坡面明暗和紙娃娃層順比較。 |
| P1 | 開發環境網路測試 | 使用本機測試連線模擬延遲、斷線與重連。顯示伺服器座標、client 插值座標、指令回覆時間與目前連線狀態。 |
| P2 | 地圖事件與版本比對 | 儲存地圖旗標、天氣、背景音樂、NPC 與生怪配置，對照調整前後。批次檢查資源路徑、伺服器資料 ID、場景和規則版本。 |
| P2 | 營運操作面板 | 公告預覽、客服查詢、禁言期限與原因、踢線、解封。影響其他玩家或全圖的操作可先預覽對象與範圍，並連到伺服器紀錄。 |

第一批可以用三條流程驗收：第一條從發裝備、穿戴、精煉到重登入，核對存檔；第二條從傳送、生怪、擊殺到拾取，比對畫面上的經驗和掉落；第三條用兩個帳號，驗證換裝、換圖與重新登入後雙方看到的結果。
