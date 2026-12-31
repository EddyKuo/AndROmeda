# RoServer.Scripting/Commands

rAthena 腳本指令的轉接層，307 個檔案。每個類別實作 `IScriptCommand`：從腳本堆疊讀參數，呼叫 Game API，把結果推回堆疊。多數檔案一個指令；用法相近的放在一起，例如 `ScStart.cs` 處理 `sc_start`、`sc_start2`、`sc_start4`，`Setr.cs` 處理 `set`、`setr`。

## 內容

一格裡的名稱都是檔名（省略 `.cs`）。

| 分類 | 做什麼 | 檔案 |
| --- | --- | --- |
| 流程控制與函式 | 跳到標籤、呼叫函式、結束腳本、等一段時間、關掉無限迴圈檢查。`JumpZero` 由解析器替 `if`、`for`、`while` 產生 | `Goto`、`Callfunc`、`Callsub`、`Return`、`Getarg`、`Getargcount`、`End`、`JumpZero`、`Freeloop`、`Sleep`、`Sleep2`、`Awake` |
| 對話與輸入 | 對話框的文字、下一頁、選單、輸入框、關閉、立繪與進度條 | `Mes`、`Next`、`Close`、`Close2`、`Menu`、`Select`、`Prompt`、`Input`、`Cutin`、`Progressbar` |
| 變數與陣列 | 設定變數、用字串組變數名、讀別的 NPC 的變數、陣列的建立、複製、刪除與搜尋 | `Setr`、`Setd`、`Setarray`、`Cleararray`、`Copyarray`、`Deletearray`、`Getarraysize`、`Getelementofarray`、`Inarray`、`Getvariableofnpc` |
| 字串 | 長度、切割、取代、大小寫、比較、格式化、取出數值 | `Atoi`、`Charat`、`Compare`、`Delchar`、`Getstrlen`、`Implode`、`Explode`、`Insertchar`、`Replacestr`、`Sprintf`、`Sscanf`、`Strpos`、`Strtolower`、`Strtoupper`、`Substr` |
| 數學與亂數 | 次方、開根號、上下限、最大最小值、亂數 | `Pow`、`Sqrt`、`CapValue`、`Minmax`、`Rand` |
| 時間與除錯 | 取得現在時間、格式化日期、在主控台印訊息、查詢伺服器是否為 Renewal 等設定 | `Gettime`、`Gettimestr`、`Gettimetick`、`Debugmes`、`Checkre` |
| NPC 事件與計時器 | NPC 計時器、玩家的事件計時器、觸發別的 NPC 事件 | `Initnpctimer`、`Startnpctimer`、`Stopnpctimer`、`Setnpctimer`、`Getnpctimer`、`Attachnpctimer`、`Detachnpctimer`、`Addtimer`、`Doevent`、`Donpcevent`、`Cmdothernpc` |
| NPC 顯示與控制 | 啟用、隱藏、複製 NPC，改外觀與走動，說話、施法，更新商店內容與移動 NPC | `Enablenpc`、`Duplicate`、`Setnpcdisplay`、`Npcshopupdate`、`Npcskill`、`Npctalk`、`Getnpcid`、`Strnpcinfo` |
| 腳本附掛的玩家 | 把玩家接上或移開腳本、查玩家編號與名稱、是否在線、閒置多久、鎖住玩家操作 | `Attachrid`、`Detachrid`、`Playerattached`、`Isloggedin`、`Getcharid`、`Strcharinfo`、`Checkidle`、`Checkidlehom`、`Setpcblock`、`Rid2name`、`Distance` |
| 公告、特效與音效 | 全伺服器、地圖、範圍公告，表情、特效、音樂音效、導航與特殊視窗 | `Announce`、`Areaannounce`、`Mapannounce`、`Emotion`、`Specialeffect`、`Specialeffect2`、`Removespecialeffect`、`Skilleffect`、`Soundeffect`、`PlayBGM`、`Navigateto`、`Specialpopup` |
| 角色能力與狀態 | 讀角色參數、補血補 SP／AP、給經驗、加素質、上狀態、重置等級、限時加成 | `Readparam`、`Heal`、`Healap`、`Itemheal`、`Percentheal`、`Areapercentheal`、`Getexp`、`Showscript`、`Resetlvl`、`ScStart`、`Getstatus`、`Bonus`、`BonusScript`、`Autobonus` |
| 職業與技能 | 轉職、職業名稱與系別、給技能、讓玩家施放道具技能、製作清單 | `Jobchange`、`Jobname`、`Basicskillcheck`、`Skill`、`Getskilllv`、`Itemskill`、`Produce`、`Makerune` |
| 外觀與坐騎 | 變身、頭飾特效、造型師、獵鷹、騎乘、魔導機甲，以及脫裝備、隱形牆等混合指令（`Setfalcon`） | `Disguise`、`Hateffect`、`Openstylist`、`Setfalcon`、`Consumeitem` |
| 移動與地圖 | 傳送玩家或隊伍、推動、地圖旗標、查地圖人數與座標、判斷格子 | `Warp`、`Warpparty`、`Mapwarp`、`Pushpc`、`Checkcell`、`Getmapxy`、`Getmapusers`、`Getareausers`、`Setmapflag`、`Getmapflag`、`Removemapflag`、`Jobcanentermap` |
| 道具與背包 | 給、拿、計算道具，負重檢查，租用道具，道具群組，把道具放到地上，查道具資料與身上裝備 | `Getitem`、`Getitem2`、`Delitem`、`Countitem`、`Rentalcountitem`、`Checkweight`、`Getgroupitem`、`Getinventorylist`、`Getitemname`、`Isequipped`、`Getequipid`、`Getequipname`、`Getequipisequiped`、`Makeitem` |
| 倉庫、手推車與商店 | 開倉庫、裝手推車、開收購商店、開商店搜尋 | `Openstorage`、`Setcart`、`Buyingstore`、`Searchstores` |
| 精煉、附魔與道具視窗 | 精煉成功、失敗與降級，裝備品階、附魔、改造、拉芬、輪盤視窗，隨機屬性 | `Refineui`、`Successrefitem`、`Failedrefitem`、`Downrefitem`、`Getrefine`、`Getequiprefinerycnt`、`Getequippercentrefinery`、`Getequipisenableref`、`Getenchantgrade`、`Enchantgradeui`、`Item_enchant`、`Item_reform`、`Laphine_synthesis`、`Laphine_upgrade`、`Open_roulette`、`Setrandomoption`、`Getequiprandomoption`、`Getrandomoptinfo`、`Randomoptgroup` |
| 魔物與單位 | 召喚、分身、殺死、計數魔物，讀寫單位資料，讓單位說話或死亡 | `Monster`、`Areamonster`、`Clone`、`Killmonster`、`Killmonsterall`、`Mobcount`、`Getmonsterinfo`、`Getunitdata`、`Unittalk` |
| 任務 | 接、改、完成、刪除、檢查任務，NPC 頭上的任務圖示 | `Setquest`、`Changequest`、`Completequest`、`Erasequest`、`Checkquest`、`Isbegin_quest`、`Questinfo`、`Questinfo_refresh`、`Showevent` |
| 成就 | 加入、完成、移除、更新、查詢成就，以及成就條件的判斷 | `Achievementadd`、`Achievementcomplete`、`Achievementexists`、`Achievementinfo`、`Achievementremove`、`Achievementupdate`、`Achievement_condition` |
| 隊伍 | 建立、解散、加入、移除、換隊長、分配設定與查詢 | `Party_create`、`Party_destroy`、`Party_addmember`、`Party_delmember`、`Party_changeleader`、`Party_changeoption`、`Getpartyname`、`Getpartymember`、`Getpartyleader`、`Is_party_leader` |
| 公會 | 公會資料、會長、同盟、公會技能與公會倉庫 | `Getguildname`、`Getguildmaster`、`Getguildmasterid`、`Getguildalliance`、`Is_guild_leader`、`Guild_has_permission`、`Requestguildinfo`、`Guildskill`、`Getgdskilllv`、`Guildopenstorage`、`Guildopenstorage_log` |
| 公會城與攻城戰 | 三種攻城戰的開始、結束與查詢，城堡資料、守護者、旗幟徽章、GvG 地圖開關 | `Agitstart`、`Agitstart2`、`Agitstart3`、`Agitend`、`Agitend2`、`Agitend3`、`Agitcheck`、`Agitcheck2`、`Agitcheck3`、`Getcastledata`、`Setcastledata`、`Getcastlename`、`Guardian`、`Guardianinfo`、`Flagemblem`、`Maprespawnguildid`、`Gvgon`、`Gvgon3`、`Gvgoff`、`Gvgoff3` |
| 戰場 | 戰場隊伍的建立、加入、離開、報名、計分、重生點、傳送與戰場魔物 | `Bg_create`、`Bg_join`、`Bg_leave`、`Bg_reserve`、`Bg_info`、`Bg_get_data`、`Bg_getareausers`、`Bg_team_setxy`、`Bg_warp`、`Bg_monster`、`Waitingroom2bg`、`Waitingroom2bg_single` |
| 等待室 | NPC 頭上的等待室：開關、人數、踢人、滿人事件與傳送 | `Waitingroom`、`Delwaitingroom`、`Enablewaitingroomevent`、`Getwaitingroomstate`、`Getwaitingroomusers`、`Waitingroomkick`、`Kickwaitingroomall`、`Warpwaitingpc` |
| 副本 | 副本的建立、進入、銷毀、公告、全員傳送、人數檢查，以及副本內的地圖與 NPC 名稱 | `Instance_create`、`Instance_destroy`、`Instance_enter`、`Instance_id`、`Instance_info`、`Instance_live_info`、`Instance_list`、`Instance_mapname`、`Instance_npcname`、`Instance_announce`、`Instance_warpall`、`Instance_check_party`、`Instance_check_guild`、`Instance_check_clan` |
| 寵物、生命體與傭兵 | 捕捉與孵化寵物、寵物加成，生命體進化與查詢，雇用傭兵 | `Birthpet`、`Catchpet`、`Makepet`、`Getpetinfo`、`Petautobonus`、`Gethominfo`、`Homevolution`、`Mercenary_create` |
| 婚姻與家庭 | 結婚、離婚、收養、婚禮特效，查伴侶、父母與小孩 | `Marriage`、`Divorce`、`Wedding_effect`、`Adopt`、`Getpartnerid`、`Ispartneron`、`Getchildid`、`Getfatherid`、`Getmotherid` |
| 氏族與名聲 | 加入與離開氏族，增加與查詢名聲點數與排名 | `Clan_join`、`Clan_leave`、`Addfame`、`Getfame`、`Getfamerank` |
| 權限、GM 指令與反外掛 | 讀玩家群組等級、檢查與增減權限、綁定自訂的 `@` 指令、圖形驗證 | `Getgmlevel`、`Permission_check`、`Permission_add`、`Bindatcmd`、`MacroDetector` |
| 共用輔助（不是指令） | 陣列、道具視窗、數值轉型與單位指令共用的程式 | `Arrays`、`ItemUiCommand`、`MathCast`、`UnitCommand` |

### 一個檔案有多個指令

多數檔案的類別名就是指令名稱首字母大寫。下面這些檔案放了一組指令，要找指令時先看這裡，或搜尋 `Names`：

| 檔案 | 指令 |
| --- | --- |
| `Addtimer.cs` | `addtimer`、`deltimer` |
| `Addhomintimacy.cs` | `addhomintimacy` |
| `Geteleminfo.cs` | `geteleminfo` |
| `Getitempos.cs` | `getitempos` |
| `Guildgetexp.cs` | `guildgetexp` |
| `Mercenary_heal.cs` | `mercenary_heal`、`mercenary_sc_start` |
| `Recalculatestat.cs` | `recalculatestat` |
| `Atoi.cs` | `atoi`、`axtoi`、`strtol` |
| `Autobonus.cs` | `autobonus`、`autobonus2`、`autobonus3` |
| `Bg_getareausers.cs` | `bg_getareausers`、`bg_updatescore` |
| `Bg_leave.cs` | `bg_leave`、`bg_desert`、`bg_destroy` |
| `Bg_monster.cs` | `bg_monster`、`bg_monster_set_team` |
| `Bg_reserve.cs` | `bg_reserve`、`bg_unbook` |
| `Bindatcmd.cs` | `bindatcmd`、`unbindatcmd`、`addrid`、`atcommand`、`charcommand` |
| `Birthpet.cs` | `birthpet`、`bpet` |
| `Bonus.cs` | `bonus`、`bonus2`、`bonus3`、`bonus4`、`bonus5` |
| `BonusScript.cs` | `bonus_script`、`bonus_script_clear` |
| `Catchpet.cs` | `catchpet`、`pet` |
| `Checkcell.cs` | `checkcell`、`getbaseexp_ratio` |
| `Checkidlehom.cs` | `checkidlehom`、`checkidlemer` |
| `Checkre.cs` | `checkre`、`getbattleflag`、`eaclass` |
| `Close.cs` | `close`、`close3` |
| `Compare.cs` | `compare`、`strcmp` |
| `Consumeitem.cs` | `consumeitem`、`checkoption`、`checkcart`、`checkfalcon`、`checkriding`、`checkwug`、`checkmadogear`、`checkdragon`、`ismounting`、`setmounting`、`setunittitle`、`unitwarp` |
| `Disguise.cs` | `disguise`、`undisguise` |
| `Distance.cs` | `distance`、`getattachedrid`、`vip_status` |
| `Duplicate.cs` | `duplicate`、`duplicate_dynamic` |
| `Enablenpc.cs` | `enablenpc`、`disablenpc`、`hideoffnpc`、`hideonnpc`、`cloakoffnpc`、`cloakonnpc`、`cloakoffnpcself`、`cloakonnpcself` |
| `Enablewaitingroomevent.cs` | `enablewaitingroomevent`、`disablewaitingroomevent` |
| `Getgmlevel.cs` | `getgmlevel`、`logmes` |
| `Getgroupitem.cs` | `getgroupitem`、`getequipweaponlv`、`getequiparmorlv`、`getnameditem` |
| `Gethominfo.cs` | `gethominfo`、`checkhomcall`、`morphembryo`、`hommutate`、`getfreecell` |
| `Getinventorylist.cs` | `getinventorylist`、`countitem2`、`delitem2`、`countinarray` |
| `Getitem2.cs` | `getitem2`、`getitembound2`、`rentitem`、`rentitem2` |
| `Getunitdata.cs` | `getunitdata`、`setunitdata` |
| `Hateffect.cs` | `hateffect`、`has_hateffect` |
| `Isequipped.cs` | `isequipped`、`getequipcardid`、`getiteminfo`、`mesitemlink` |
| `Jobname.cs` | `jobname`、`roclass`、`readbook`、`open_quest_ui`、`unitstopwalk`、`getexp2`、`convertpcinfo` |
| `Makeitem.cs` | `makeitem`、`makeitem2` |
| `Minmax.cs` | `min`、`minimum`、`max`、`maximum` |
| `Npcshopupdate.cs` | `npcshopupdate`、`callshop`、`unloadnpc`、`savepoint`、`unitskilluseid`、`unitskillusepos`、`npcshopdelitem`、`movenpc` |
| `Openstylist.cs` | `openstylist`、`setlook`、`changebase`、`getlook`、`mergeitem` |
| `Permission_add.cs` | `permission_add`、`permission_remove` |
| `Petautobonus.cs` | `petautobonus`、`petautobonus2`、`petautobonus3` |
| `PlayBGM.cs` | `playBGM`、`playBGMall` |
| `Progressbar.cs` | `progressbar`、`progressbar_npc` |
| `Pushpc.cs` | `pushpc`、`setcell` |
| `Removespecialeffect.cs` | `removespecialeffect`、`removespecialeffect2`、`isnpccloaked`、`enable_items`、`disable_items`、`isequippedcnt` |
| `Replacestr.cs` | `replacestr`、`countstr` |
| `Resetlvl.cs` | `setoption`、`resetlvl`、`resetstatus`、`resetskill`、`get_reputation_points`、`add_reputation_points`、`mercenary_get_faith`、`mercenary_set_faith`、`openbank` |
| `Rid2name.cs` | `rid2name`、`getunittype`、`message`、`getsavepoint`、`getitemslots`、`mesitemicon`、`getbrokenid`、`repair`、`repairall`、`setbattleflag` |
| `ScStart.cs` | `sc_start`、`sc_start2`、`sc_start4`、`sc_end`、`sc_end_class`、`transform`、`active_transform` |
| `Setd.cs` | `setd`、`getd` |
| `Setfalcon.cs` | `openmail`、`openauction`、`setfalcon`、`setriding`、`setmadogear`、`setdragon`、`getequiprefinecost`、`classchange`、`nude`、`delequip`、`setwall`、`checkwall`、`delwall` |
| `Setnpcdisplay.cs` | `setnpcdisplay`、`npcspeed`、`npcwalkto`、`npcstop`、`unitwalk`、`unitwalkto`、`unitexists`、`getmercinfo` |
| `Setpcblock.cs` | `setpcblock`、`getpcblock` |
| `Setr.cs` | `set`、`setr` |
| `Showscript.cs` | `showscript`、`statusup`、`statusup2`、`traitstatusup`、`traitstatusup2`、`needed_status_point`、`needed_trait_point` |
| `Skill.cs` | `skill`、`addtoskill` |
| `Skilleffect.cs` | `skilleffect`、`npcskilleffect`、`areamobuseskill` |
| `Soundeffect.cs` | `soundeffect`、`soundeffectall`、`viewpoint`、`viewpointmap`、`dispbottom`、`showdigit` |
| `Strpos.cs` | `charisalpha`、`charisupper`、`charislower`、`strpos`、`preg_match` |
| `Unittalk.cs` | `unittalk`、`unitkill` |
| `Warp.cs` | `warp`、`warpchar` |
| `Warpparty.cs` | `warpparty`、`warpguild`、`areawarp` |

`openmail` 在這個封包版本一律回報錯誤，`openauction` 只送出「拍賣系統已停用」的訊息；信件請用 RODEX，伺服器沒有拍賣場。

## 從哪裡開始看

`../ScriptCommand.cs` 的 `IScriptCommand` 和 `CommandRegistry.CreateDefault()`，再看一個短的指令，例如 `Atoi.cs`。參數讀法在 `../Rathena/ScriptState.cs`。

## 怎麼修改

1. 確認指令存在於 rAthena 的 `buildin_func[]`；名稱和參數簽章由 `../Rathena/BuildinTable.cs` 在啟動時讀出。
2. 缺少遊戲操作時，先加到 `RoServer.GameApi`。這裡不能引用 `RoServer.Core`。
3. 新增 `public sealed class <指令名>`，放在命名空間 `RoServer.Scripting.Commands`，實作 `IScriptCommand`，要有無參數建構子。`CommandRegistry.CreateDefault()` 會自動找到，不用登記。
4. `Names` 要跟 rAthena 的 `BUILDIN_DEF` 名稱完全相同（區分大小寫）。
5. 參數從索引 2 開始讀（`st.GetNum(2)`、`st.GetStr(2)`、`st.HasData(i)`），回傳值用 `st.PushInt`、`st.PushStr`。`Run` 回傳 `false` 等於 `SCRIPT_CMD_FAILURE`，會中斷腳本；照 rAthena 該指令的行為決定回傳值。
6. 在 `ro_server/tests/RoServer.Scripting.Tests/<功能>CommandTests.cs` 用 `NpcTestApi` 寫測試；需要跟 rAthena 對照時，在 `ro_server/tests/script_conformance/` 加一支測試 NPC。

```bash
dotnet test ro_server/tests/RoServer.Scripting.Tests --filter "FullyQualifiedName~CommandTests|FullyQualifiedName~CommandRegistryTests"
dotnet run --project ro_server/src/RoServer.Host -- --script-check --script-mode strict
```

## 相關文件

- [224 Script 設計](../../../../docs/2-dev/22-server/224-script-design.md)：§2.4 指令轉接層
- [225 擴充手冊](../../../../docs/2-dev/22-server/225-how-to-extend.md)：§2 新增一個腳本指令
