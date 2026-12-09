# rAthena 內建指令完整索引

來源為本專案 rAthena `1c3305835`。註冊表共 **313 個指令名稱**（含共用 handler 的註冊名稱），隨附設定對這些指令另外定義 **97 個別名**。GM 指令和玩家指令都收在內。實際能不能用，仍要看群組權限、編譯條件與伺服器匯入設定。

輸入 `@help <名稱>` 可查參數，`@commands` 查此帳號可用的自用指令，`@charcommands` 查可用的他人指令。「另註冊名稱的 handler」欄列出該名稱共用的 C++ handler，handler 內仍可能依指令名稱走不同分支。「限制」欄是註冊旗標：`NOCONSOLE` 限制從伺服器控制台使用，`NOSCRIPT` 限制腳本呼叫，`NOAUTOTRADE` 限制離線掛賣時使用。

[GM 測試功能與情境](../guides/13-gm-test-command-list.md) · [指令註冊表](../../upstream/rathena/src/map/atcommand.cpp#L11496) · [群組權限](../../upstream/rathena/conf/groups.yml) · [別名與說明匯入](../../upstream/rathena/conf/atcommands.yml) · [上游參數手冊](../../upstream/rathena/doc/atcommands.txt)

## A

| 指令 | 用途 | 設定別名 | 另註冊名稱的 handler | 限制 | 上游說明 |
| --- | --- | --- | --- | --- | --- |
| [`@accept`](../../upstream/rathena/src/map/atcommand.cpp#L11737) | 接受決鬥邀請。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L36) |
| [`@accinfo`](../../upstream/rathena/src/map/atcommand.cpp#L11776) | 依角色名或帳號 ID 查詢帳號資料。 | `@accountinfo` | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L39) |
| [`@addfame`](../../upstream/rathena/src/map/atcommand.cpp#L11811) | 增減角色的名聲點數。 | `@famepoint`、`@famepoints` | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L46) |
| [`@addperm`](../../upstream/rathena/src/map/atcommand.cpp#L11782) | 暫時授予目前角色指定權限。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L53) |
| [`@addwarp`](../../upstream/rathena/src/map/atcommand.cpp#L11659) | 在當前位置建立通往指定地圖與座標的傳送點。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L57) |
| [`@adjgroup`](../../upstream/rathena/src/map/atcommand.cpp#L11681) | 暫時調整指定角色使用的權限群組。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L60) |
| [`@adopt`](../../upstream/rathena/src/map/atcommand.cpp#L11798) | 收養指定角色。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L64) |
| [`@agi`](../../upstream/rathena/src/map/atcommand.cpp#L11564) | 增減 AGI。 | — | `param` | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L68) |
| [`@agitend`](../../upstream/rathena/src/map/atcommand.cpp#L11599) | 結束一般攻城戰。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L72) |
| [`@agitend2`](../../upstream/rathena/src/map/atcommand.cpp#L11766) | 結束 SE 攻城戰。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L75) |
| [`@agitend3`](../../upstream/rathena/src/map/atcommand.cpp#L11800) | 結束 TE 攻城戰。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L78) |
| [`@agitstart`](../../upstream/rathena/src/map/atcommand.cpp#L11598) | 開始一般攻城戰。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L81) |
| [`@agitstart2`](../../upstream/rathena/src/map/atcommand.cpp#L11765) | 開始 SE 攻城戰。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L84) |
| [`@agitstart3`](../../upstream/rathena/src/map/atcommand.cpp#L11799) | 開始 TE 攻城戰。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L87) |
| [`@alive`](../../upstream/rathena/src/map/atcommand.cpp#L11524) | 復活自己。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L90) |
| [`@allowks`](../../upstream/rathena/src/map/atcommand.cpp#L11762) | 切換目前地圖是否允許搶怪。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L93) |
| [`@allskill`](../../upstream/rathena/src/map/atcommand.cpp#L11590) | 批次提升技能並將剩餘技能點歸零。 | `@allskills`、`@skillall`、`@skillsall` | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L96) |
| [`@auction`](../../upstream/rathena/src/map/atcommand.cpp#L11759) | 開啟拍賣介面。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L103) |
| [`@autoloot`](../../upstream/rathena/src/map/atcommand.cpp#L11711) | 依掉落率門檻切換自動拾取。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L106) |
| [`@autolootitem`](../../upstream/rathena/src/map/atcommand.cpp#L11712) | 管理按物品名稱或 ID 設定的自動拾取清單。 | `@alootid` | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L110) |
| [`@autoloottype`](../../upstream/rathena/src/map/atcommand.cpp#L11713) | 管理按物品類型設定的自動拾取清單。 | `@aloottype` | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L119) |
| [`@autotrade`](../../upstream/rathena/src/map/atcommand.cpp#L11730) | 讓擺攤角色離線後繼續交易。 | `@at` | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L131) |

## B

| 指令 | 用途 | 設定別名 | 另註冊名稱的 handler | 限制 | 上游說明 |
| --- | --- | --- | --- | --- | --- |
| [`@ban`](../../upstream/rathena/src/map/atcommand.cpp#L11631) | 在指定期間封鎖帳號。 | `@banish` | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L136) |
| [`@baselevelup`](../../upstream/rathena/src/map/atcommand.cpp#L11539) | 增減角色的 Base 等級。 | `@baselevel`、`@baselvl`、`@baselvup`、`@baselvlup`、`@blevel`、`@blvl`、`@lvup` | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L143) |
| [`@bodystyle`](../../upstream/rathena/src/map/atcommand.cpp#L11797) | 變更角色的身體造型。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L155) |
| [`@breakguild`](../../upstream/rathena/src/map/atcommand.cpp#L11597) | 解散公會。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L160) |
| [`@broadcast`](../../upstream/rathena/src/map/atcommand.cpp#L11602) | 向全服廣播訊息。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L164) |

## C

| 指令 | 用途 | 設定別名 | 另註冊名稱的 handler | 限制 | 上游說明 |
| --- | --- | --- | --- | --- | --- |
| [`@camerainfo`](../../upstream/rathena/src/map/atcommand.cpp#L11803) | 查詢或調整客戶端鏡頭設定。 | `@viewpointvalue`、`@setcamera` | — | `NOCONSOLE`、`NOAUTOTRADE` | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L168) |
| [`@cart`](../../upstream/rathena/src/map/atcommand.cpp#L11785) | 取得、移除手推車或變更手推車造型。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L174) |
| [`@cartlist`](../../upstream/rathena/src/map/atcommand.cpp#L11770) | 列出角色手推車內的物品。 | — | `itemlist` | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L182) |
| [`@cash`](../../upstream/rathena/src/map/atcommand.cpp#L11763) | 增減 Cash Points。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L185) |
| [`@changecharsex`](../../upstream/rathena/src/map/atcommand.cpp#L11689) | 變更角色性別。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L206) |
| [`@changedress`](../../upstream/rathena/src/map/atcommand.cpp#L11802) | 解除角色目前的婚禮或節慶服裝狀態。 | `@nocosplay` | — | `NOCONSOLE`、`NOAUTOTRADE` | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L188) |
| [`@changegm`](../../upstream/rathena/src/map/atcommand.cpp#L11731) | 移交公會會長。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L193) |
| [`@changeleader`](../../upstream/rathena/src/map/atcommand.cpp#L11732) | 移交隊伍隊長。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L197) |
| [`@changelook`](../../upstream/rathena/src/map/atcommand.cpp#L11710) | 變更指定的外觀欄位。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L209) |
| [`@changesex`](../../upstream/rathena/src/map/atcommand.cpp#L11688) | 變更帳號性別。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L222) |
| [`@channel`](../../upstream/rathena/src/map/atcommand.cpp#L11788) | 管理聊天頻道和頻道成員。 | `@main` | — | `NOSCRIPT` | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L201) |
| [`@char_ban`](../../upstream/rathena/src/map/atcommand.cpp#L11632) | 在指定期間封鎖角色。 | `@charban` | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L225) |
| [`@char_block`](../../upstream/rathena/src/map/atcommand.cpp#L11630) | 依角色名稱無期限封鎖其登入帳號。 | `@block` | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L233) |
| [`@char_unban`](../../upstream/rathena/src/map/atcommand.cpp#L11635) | 解除角色的期限封鎖。 | `@charunban` | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L239) |
| [`@char_unblock`](../../upstream/rathena/src/map/atcommand.cpp#L11633) | 依角色名稱解除其登入帳號封鎖。 | `@unblock` | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L245) |
| [`@charcommands`](../../upstream/rathena/src/map/atcommand.cpp#L11774) | 列出目前群組可對他人執行的指令。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L251) |
| [`@checkquest`](../../upstream/rathena/src/map/atcommand.cpp#L11808) | 查詢指定任務的狀態。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L254) |
| [`@clanspy`](../../upstream/rathena/src/map/atcommand.cpp#L11639) | 切換監聽指定家族的聊天。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L258) |
| [`@cleanarea`](../../upstream/rathena/src/map/atcommand.cpp#L11699) | 清除當前地圖指定座標範圍的地面物品。 | `@cleararea` | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L262) |
| [`@cleanmap`](../../upstream/rathena/src/map/atcommand.cpp#L11698) | 清除當前地圖的地面物品。 | `@clearmap` | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L267) |
| [`@clearcart`](../../upstream/rathena/src/map/atcommand.cpp#L11538) | 清空手推車的物品。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L272) |
| [`@cleargstorage`](../../upstream/rathena/src/map/atcommand.cpp#L11537) | 清空公會倉庫的物品。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L275) |
| [`@clearstorage`](../../upstream/rathena/src/map/atcommand.cpp#L11536) | 清空個人倉庫的物品。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L278) |
| [`@clearweather`](../../upstream/rathena/src/map/atcommand.cpp#L11686) | 清除目前地圖的天氣效果。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L281) |
| [`@clone`](../../upstream/rathena/src/map/atcommand.cpp#L11739) | 依指定角色建立友善分身魔物。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L284) |
| [`@cloneequip`](../../upstream/rathena/src/map/atcommand.cpp#L11795) | 複製指定角色的穿戴裝備。 | `@eqclone` | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L288) |
| [`@clonestat`](../../upstream/rathena/src/map/atcommand.cpp#L11796) | 複製指定角色的能力值。 | `@stclone` | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L295) |
| [`@clouds`](../../upstream/rathena/src/map/atcommand.cpp#L11675) | 切換目前地圖的雲層效果。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L302) |
| [`@clouds2`](../../upstream/rathena/src/map/atcommand.cpp#L11676) | 切換目前地圖的另一種雲層效果。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L305) |
| [`@commands`](../../upstream/rathena/src/map/atcommand.cpp#L11743) | 列出目前群組可用的自用指令。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L308) |
| [`@completequest`](../../upstream/rathena/src/map/atcommand.cpp#L11807) | 將指定任務標為完成。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L311) |
| [`@con`](../../upstream/rathena/src/map/atcommand.cpp#L11573) | 增減特性能力 CON。 | — | `param` | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L315) |
| [`@costume`](../../upstream/rathena/src/map/atcommand.cpp#L11794) | 切換指定的變裝狀態。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L319) |
| [`@crt`](../../upstream/rathena/src/map/atcommand.cpp#L11574) | 增減特性能力 CRT。 | — | `param` | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L329) |

## D

| 指令 | 用途 | 設定別名 | 另註冊名稱的 handler | 限制 | 上游說明 |
| --- | --- | --- | --- | --- | --- |
| [`@day`](../../upstream/rathena/src/map/atcommand.cpp#L11583) | 將伺服器切換為白天。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L333) |
| [`@delitem`](../../upstream/rathena/src/map/atcommand.cpp#L11773) | 刪除角色持有的指定物品與數量。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L336) |
| [`@dex`](../../upstream/rathena/src/map/atcommand.cpp#L11567) | 增減 DEX。 | — | `param` | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L341) |
| [`@disguise`](../../upstream/rathena/src/map/atcommand.cpp#L11654) | 將角色外觀偽裝成指定的魔物或 NPC。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L345) |
| [`@disguiseall`](../../upstream/rathena/src/map/atcommand.cpp#L11709) | 對所有在線角色套用指定偽裝。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L349) |
| [`@disguiseguild`](../../upstream/rathena/src/map/atcommand.cpp#L11779) | 對指定公會的在線成員套用偽裝。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L353) |
| [`@displayskill`](../../upstream/rathena/src/map/atcommand.cpp#L11670) | 顯示指定技能的施放效果。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L357) |
| [`@displayskillcast`](../../upstream/rathena/src/map/atcommand.cpp#L11671) | 顯示指定技能的詠唱效果。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L361) |
| [`@displayskillunit`](../../upstream/rathena/src/map/atcommand.cpp#L11672) | 顯示指定技能的地面單位效果。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L365) |
| [`@displaystatus`](../../upstream/rathena/src/map/atcommand.cpp#L11558) | 只顯示狀態效果與計時，角色實際狀態不變。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L369) |
| [`@divorce`](../../upstream/rathena/src/map/atcommand.cpp#L11706) | 解除角色婚姻。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L373) |
| [`@doom`](../../upstream/rathena/src/map/atcommand.cpp#L11584) | 讓全服在線角色死亡，受指令權限及目標群組限制。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L376) |
| [`@doommap`](../../upstream/rathena/src/map/atcommand.cpp#L11585) | 讓目前地圖的角色死亡，受指令權限及目標群組限制。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L379) |
| [`@dropall`](../../upstream/rathena/src/map/atcommand.cpp#L11665) | 將背包物品丟到地上。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L382) |
| [`@duel`](../../upstream/rathena/src/map/atcommand.cpp#L11735) | 建立決鬥並可邀請指定角色。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L386) |
| [`@dye`](../../upstream/rathena/src/map/atcommand.cpp#L11625) | 更改角色服裝顏色。 | `@ccolor` | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L389) |

## E

| 指令 | 用途 | 設定別名 | 另註冊名稱的 handler | 限制 | 上游說明 |
| --- | --- | --- | --- | --- | --- |
| [`@effect`](../../upstream/rathena/src/map/atcommand.cpp#L11657) | 播放指定的特效。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L395) |
| [`@email`](../../upstream/rathena/src/map/atcommand.cpp#L11656) | 變更帳號登記的電子郵件。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L399) |
| [`@enchantgradeui`](../../upstream/rathena/src/map/atcommand.cpp#L11812) | 開啟裝備品級強化介面。 | — | — | `NOCONSOLE`、`NOAUTOTRADE` | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L403) |
| [`@erasequest`](../../upstream/rathena/src/map/atcommand.cpp#L11806) | 從角色移除指定任務。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L406) |
| [`@evilclone`](../../upstream/rathena/src/map/atcommand.cpp#L11741) | 依指定角色建立敵對分身魔物。 | — | `clone` | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L410) |
| [`@exp`](../../upstream/rathena/src/map/atcommand.cpp#L11715) | 查詢 Base 與 Job 經驗及升級進度。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L414) |

## F

| 指令 | 用途 | 設定別名 | 另註冊名稱的 handler | 限制 | 上游說明 |
| --- | --- | --- | --- | --- | --- |
| [`@fakename`](../../upstream/rathena/src/map/atcommand.cpp#L11725) | 設定或清除對其他玩家顯示的替代名稱。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L417) |
| [`@feelreset`](../../upstream/rathena/src/map/atcommand.cpp#L11757) | 重置跆拳系角色登記的太陽、月亮與星星地圖。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L421) |
| [`@fireworks`](../../upstream/rathena/src/map/atcommand.cpp#L11678) | 切換目前地圖的煙火效果。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L424) |
| [`@fog`](../../upstream/rathena/src/map/atcommand.cpp#L11677) | 切換目前地圖的霧氣效果。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L427) |
| [`@follow`](../../upstream/rathena/src/map/atcommand.cpp#L11658) | 跟隨指定玩家。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L449) |
| [`@font`](../../upstream/rathena/src/map/atcommand.cpp#L11775) | 切換角色聊天文字的字型樣式。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L430) |
| [`@fontcolor`](../../upstream/rathena/src/map/atcommand.cpp#L11789) | 設定聊天文字顏色。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L445) |
| [`@fullstrip`](../../upstream/rathena/src/map/atcommand.cpp#L11793) | 卸下指定角色穿戴的裝備。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L453) |

## G

| 指令 | 用途 | 設定別名 | 另註冊名稱的 handler | 限制 | 上游說明 |
| --- | --- | --- | --- | --- | --- |
| [`@gat`](../../upstream/rathena/src/map/atcommand.cpp#L11557) | 顯示角色附近的 GAT 格位資料，供地圖除錯。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L457) |
| [`@gmotd`](../../upstream/rathena/src/map/atcommand.cpp#L11695) | 將伺服器登入公告廣播給在線玩家。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L471) |
| [`@go`](../../upstream/rathena/src/map/atcommand.cpp#L11547) | 傳送到預設城市或其他已登記的目的地。 | — | — | `NOCONSOLE` | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L474) |
| [`@grade`](../../upstream/rathena/src/map/atcommand.cpp#L11554) | 對指定部位的已穿戴裝備增減品級。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L495) |
| [`@guild`](../../upstream/rathena/src/map/atcommand.cpp#L11596) | 建立指定名稱的公會。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L498) |
| [`@guildlevelup`](../../upstream/rathena/src/map/atcommand.cpp#L11575) | 調整公會等級。 | `@glevel`、`@glvl`、`@guildlevel`、`@guildlvl`、`@guildlvlup`、`@guildlvup` | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L460) |
| [`@guildrecall`](../../upstream/rathena/src/map/atcommand.cpp#L11641) | 將符合條件的在線公會成員召到自己身邊。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L502) |
| [`@guildspy`](../../upstream/rathena/src/map/atcommand.cpp#L11637) | 切換監聽指定公會的聊天。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L506) |
| [`@guildstorage`](../../upstream/rathena/src/map/atcommand.cpp#L11518) | 開啟公會倉庫。 | `@gstorage` | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L510) |
| [`@gvgoff`](../../upstream/rathena/src/map/atcommand.cpp#L11544) | 關閉目前地圖的公會戰模式。 | `@gpvpoff` | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L515) |
| [`@gvgon`](../../upstream/rathena/src/map/atcommand.cpp#L11545) | 開啟目前地圖的公會戰模式。 | `@gpvpon` | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L520) |

## H

| 指令 | 用途 | 設定別名 | 另註冊名稱的 handler | 限制 | 上游說明 |
| --- | --- | --- | --- | --- | --- |
| [`@hair_color`](../../upstream/rathena/src/map/atcommand.cpp#L11627) | 更改髮色。 | `@haircolor`、`@hcolor` | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L525) |
| [`@hair_style`](../../upstream/rathena/src/map/atcommand.cpp#L11626) | 更改髮型。 | `@hairstyle`、`@hstyle` | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L532) |
| [`@hatch`](../../upstream/rathena/src/map/atcommand.cpp#L11577) | 開啟孵蛋介面，從背包的寵物蛋選一顆孵化。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L539) |
| [`@hatereset`](../../upstream/rathena/src/map/atcommand.cpp#L11758) | 重置跆拳系角色登記的太陽、月亮與星星目標。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L542) |
| [`@heal`](../../upstream/rathena/src/map/atcommand.cpp#L11529) | 回復或依指定數值調整 HP 與 SP。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L545) |
| [`@healap`](../../upstream/rathena/src/map/atcommand.cpp#L11530) | 回復或依指定數值調整 AP。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L549) |
| [`@help`](../../upstream/rathena/src/map/atcommand.cpp#L11541) | 查詢指定伺服器指令的用法。 | `@h` | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L553) |
| [`@hide`](../../upstream/rathena/src/map/atcommand.cpp#L11520) | 切換 GM 隱身。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L559) |
| [`@hidenpc`](../../upstream/rathena/src/map/atcommand.cpp#L11645) | 隱藏指定 NPC。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L562) |
| [`@homevolution`](../../upstream/rathena/src/map/atcommand.cpp#L11747) | 讓生命體進化。 | `@homevolve` | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L566) |
| [`@homfriendly`](../../upstream/rathena/src/map/atcommand.cpp#L11750) | 設定生命體的親密度。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L571) |
| [`@homhungry`](../../upstream/rathena/src/map/atcommand.cpp#L11751) | 設定生命體的飢餓值。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L575) |
| [`@hominfo`](../../upstream/rathena/src/map/atcommand.cpp#L11753) | 顯示目前生命體的基本資料。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L579) |
| [`@homlevel`](../../upstream/rathena/src/map/atcommand.cpp#L11746) | 提升生命體等級。 | `@hlvl`、`@hlevel`、`@homlvl`、`@homlvup` | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L582) |
| [`@hommutate`](../../upstream/rathena/src/map/atcommand.cpp#L11748) | 將符合條件的生命體進化為生命體 S。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L591) |
| [`@homshuffle`](../../upstream/rathena/src/map/atcommand.cpp#L11755) | 依原本等級重新擲算生命體的成長能力值。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L595) |
| [`@homstats`](../../upstream/rathena/src/map/atcommand.cpp#L11754) | 顯示生命體的成長能力統計。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L598) |
| [`@homtalk`](../../upstream/rathena/src/map/atcommand.cpp#L11752) | 讓生命體顯示指定對話。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L601) |

## I

| 指令 | 用途 | 設定別名 | 另註冊名稱的 handler | 限制 | 上游說明 |
| --- | --- | --- | --- | --- | --- |
| [`@identify`](../../upstream/rathena/src/map/atcommand.cpp#L11693) | 開啟物品鑑定選擇介面。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L605) |
| [`@identifyall`](../../upstream/rathena/src/map/atcommand.cpp#L11694) | 鑑定背包內所有未鑑定物品。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L608) |
| [`@idsearch`](../../upstream/rathena/src/map/atcommand.cpp#L11601) | 用部分名稱搜尋物品 ID。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L611) |
| [`@int`](../../upstream/rathena/src/map/atcommand.cpp#L11566) | 增減 INT。 | — | `param` | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L615) |
| [`@invite`](../../upstream/rathena/src/map/atcommand.cpp#L11734) | 邀請角色加入自己的決鬥。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L619) |
| [`@item`](../../upstream/rathena/src/map/atcommand.cpp#L11531) | 依名稱或 ID 建立指定數量的物品。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L622) |
| [`@item2`](../../upstream/rathena/src/map/atcommand.cpp#L11532) | 建立物品，並指定鑑定、精煉、損壞旗標與卡片。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L626) |
| [`@itembound`](../../upstream/rathena/src/map/atcommand.cpp#L11533) | 建立指定綁定類型的物品。 | — | `item` | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L630) |
| [`@itembound2`](../../upstream/rathena/src/map/atcommand.cpp#L11534) | 建立綁定物品，並指定鑑定、精煉、損壞旗標與卡片。 | — | `item2` | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L640) |
| [`@iteminfo`](../../upstream/rathena/src/map/atcommand.cpp#L11719) | 查詢物品基本資料。 | `@ii` | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L650) |
| [`@itemlist`](../../upstream/rathena/src/map/atcommand.cpp#L11771) | 列出角色背包的物品。 | `@inventorylist` | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L656) |
| [`@itemreset`](../../upstream/rathena/src/map/atcommand.cpp#L11535) | 刪除角色背包中的物品。 | `@clearinventory` | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L661) |

## J

| 指令 | 用途 | 設定別名 | 另註冊名稱的 handler | 限制 | 上游說明 |
| --- | --- | --- | --- | --- | --- |
| [`@jail`](../../upstream/rathena/src/map/atcommand.cpp#L11650) | 將角色送進監獄。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L666) |
| [`@jailfor`](../../upstream/rathena/src/map/atcommand.cpp#L11652) | 將角色關入監獄並設定期限。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L670) |
| [`@jailtime`](../../upstream/rathena/src/map/atcommand.cpp#L11653) | 顯示剩餘監禁時間。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L674) |
| [`@jobchange`](../../upstream/rathena/src/map/atcommand.cpp#L11522) | 切換角色職業。 | `@job` | — | `NOCONSOLE` | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L677) |
| [`@joblevelup`](../../upstream/rathena/src/map/atcommand.cpp#L11540) | 增減角色的 Job 等級。 | `@jlevel`、`@jlvl`、`@joblevel`、`@joblvl`、`@joblvlup`、`@joblvup` | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L739) |
| [`@join`](../../upstream/rathena/src/map/atcommand.cpp#L11787) | 加入指定聊天頻道。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L750) |
| [`@jump`](../../upstream/rathena/src/map/atcommand.cpp#L11506) | 隨機傳送到目前地圖的另一格，也可指定座標。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L754) |
| [`@jumpto`](../../upstream/rathena/src/map/atcommand.cpp#L11505) | 傳送到指定角色所在的位置。 | `@goto`、`@warpto` | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L758) |

## K

| 指令 | 用途 | 設定別名 | 另註冊名稱的 handler | 限制 | 上游說明 |
| --- | --- | --- | --- | --- | --- |
| [`@kami`](../../upstream/rathena/src/map/atcommand.cpp#L11525) | 以黃色文字匿名廣播全服。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L765) |
| [`@kamib`](../../upstream/rathena/src/map/atcommand.cpp#L11526) | 以藍色文字匿名廣播全服。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L769) |
| [`@kamic`](../../upstream/rathena/src/map/atcommand.cpp#L11527) | 以指定顏色匿名廣播全服。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L773) |
| [`@kick`](../../upstream/rathena/src/map/atcommand.cpp#L11588) | 讓指定角色強制斷線。 | — | — | `NOAUTOTRADE` | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L777) |
| [`@kickall`](../../upstream/rathena/src/map/atcommand.cpp#L11589) | 讓在線角色強制斷線，受目標群組限制。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L781) |
| [`@kill`](../../upstream/rathena/src/map/atcommand.cpp#L11523) | 讓指定角色在遊戲內死亡。 | `@die` | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L784) |
| [`@killable`](../../upstream/rathena/src/map/atcommand.cpp#L11664) | 允許其他玩家在非 PvP 地圖攻擊自己。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L789) |
| [`@killer`](../../upstream/rathena/src/map/atcommand.cpp#L11662) | 允許自己在非 PvP 地圖攻擊其他玩家。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L792) |
| [`@killmonster`](../../upstream/rathena/src/map/atcommand.cpp#L11551) | 清除目標地圖的魔物，照常掉落物品。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L795) |
| [`@killmonster2`](../../upstream/rathena/src/map/atcommand.cpp#L11552) | 清除目標地圖的魔物，不產生掉落。 | — | `killmonster` | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L799) |
| [`@ksprotection`](../../upstream/rathena/src/map/atcommand.cpp#L11761) | 切換自己的防搶怪設定。 | `@noks` | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L802) |

## L

| 指令 | 用途 | 設定別名 | 另註冊名稱的 handler | 限制 | 上游說明 |
| --- | --- | --- | --- | --- | --- |
| [`@langtype`](../../upstream/rathena/src/map/atcommand.cpp#L11790) | 切換伺服器訊息語言，省略參數時列出可選語言。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L811) |
| [`@leave`](../../upstream/rathena/src/map/atcommand.cpp#L11736) | 離開目前的決鬥。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L815) |
| [`@leaves`](../../upstream/rathena/src/map/atcommand.cpp#L11679) | 切換目前地圖的落葉效果。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L818) |
| [`@limitedsale`](../../upstream/rathena/src/map/atcommand.cpp#L11801) | 開啟限量販售介面。 | — | — | `NOCONSOLE`、`NOAUTOTRADE` | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L821) |
| [`@lkami`](../../upstream/rathena/src/map/atcommand.cpp#L11528) | 在目前地圖匿名發送黃色廣播。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L824) |
| [`@load`](../../upstream/rathena/src/map/atcommand.cpp#L11515) | 傳送到自己的儲存點。 | `@return` | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L828) |
| [`@loadnpc`](../../upstream/rathena/src/map/atcommand.cpp#L11646) | 載入指定 NPC 腳本檔案。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L833) |
| [`@localbroadcast`](../../upstream/rathena/src/map/atcommand.cpp#L11603) | 在目前地圖廣播訊息。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L837) |
| [`@lostskill`](../../upstream/rathena/src/map/atcommand.cpp#L11592) | 移除指定的任務技能。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L841) |
| [`@luk`](../../upstream/rathena/src/map/atcommand.cpp#L11568) | 增減 LUK。 | — | `param` | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L865) |

## M

| 指令 | 用途 | 設定別名 | 另註冊名稱的 handler | 限制 | 上游說明 |
| --- | --- | --- | --- | --- | --- |
| [`@macrochecker`](../../upstream/rathena/src/map/atcommand.cpp#L11815) | 對指定地圖內的玩家發起巨集檢查。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L869) |
| [`@mail`](../../upstream/rathena/src/map/atcommand.cpp#L11760) | 開啟郵件介面。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L873) |
| [`@makeegg`](../../upstream/rathena/src/map/atcommand.cpp#L11576) | 依寵物資料庫的魔物 ID 建立寵物蛋。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L876) |
| [`@makehomun`](../../upstream/rathena/src/map/atcommand.cpp#L11749) | 建立指定種類的生命體。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L880) |
| [`@mapexit`](../../upstream/rathena/src/map/atcommand.cpp#L11600) | 中斷在線玩家連線並停止 map-server。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L884) |
| [`@mapflag`](../../upstream/rathena/src/map/atcommand.cpp#L11722) | 檢視、啟用或關閉目前地圖的規則旗標。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L887) |
| [`@mapinfo`](../../upstream/rathena/src/map/atcommand.cpp#L11624) | 查詢地圖資料，可選擇列出玩家、NPC 或聊天室。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L892) |
| [`@mapmove`](../../upstream/rathena/src/map/atcommand.cpp#L11503) | 傳送到指定地圖與座標。 | `@rura`、`@warp` | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L896) |
| [`@marry`](../../upstream/rathena/src/map/atcommand.cpp#L11705) | 與指定角色結婚。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L903) |
| [`@me`](../../upstream/rathena/src/map/atcommand.cpp#L11723) | 以角色動作訊息格式發送指定文字。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L907) |
| [`@memo`](../../upstream/rathena/src/map/atcommand.cpp#L11556) | 設定傳送之陣記憶點，或列出既有記憶點。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L911) |
| [`@misceffect`](../../upstream/rathena/src/map/atcommand.cpp#L11696) | 播放指定的雜項效果。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L915) |
| [`@mobinfo`](../../upstream/rathena/src/map/atcommand.cpp#L11714) | 查詢魔物能力、經驗與掉落資料。 | `@monsterinfo`、`@mi` | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L930) |
| [`@mobsearch`](../../upstream/rathena/src/map/atcommand.cpp#L11697) | 在目前地圖搜尋指定魔物的位置。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L937) |
| [`@model`](../../upstream/rathena/src/map/atcommand.cpp#L11546) | 一次更改髮型、髮色和服裝顏色。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L941) |
| [`@monster`](../../upstream/rathena/src/map/atcommand.cpp#L11548) | 依名稱或 ID 生成指定數量的魔物。 | `@spawn` | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L944) |
| [`@monsterbig`](../../upstream/rathena/src/map/atcommand.cpp#L11550) | 生成大型版本的指定魔物。 | — | `monster` | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L953) |
| [`@monsterignore`](../../upstream/rathena/src/map/atcommand.cpp#L11724) | 切換魔物是否主動鎖定自己。 | `@battleignore` | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L957) |
| [`@monstersmall`](../../upstream/rathena/src/map/atcommand.cpp#L11549) | 生成小型版本的指定魔物。 | — | `monster` | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L962) |
| [`@mount2`](../../upstream/rathena/src/map/atcommand.cpp#L11786) | 切換商城坐騎。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L972) |
| [`@mount_peco`](../../upstream/rathena/src/map/atcommand.cpp#L11636) | 切換職業相應的騎乘狀態。 | `@mount`、`@mountpeco` | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L966) |
| [`@mute`](../../upstream/rathena/src/map/atcommand.cpp#L11690) | 禁止指定角色聊天一段時間。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L975) |
| [`@mutearea`](../../upstream/rathena/src/map/atcommand.cpp#L11717) | 對畫面範圍內的角色施加指定時間的禁言。 | `@stfu` | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L979) |

## N

| 指令 | 用途 | 設定別名 | 另註冊名稱的 handler | 限制 | 上游說明 |
| --- | --- | --- | --- | --- | --- |
| [`@night`](../../upstream/rathena/src/map/atcommand.cpp#L11582) | 將伺服器切換為夜晚。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L985) |
| [`@noask`](../../upstream/rathena/src/map/atcommand.cpp#L11744) | 自動拒絕適用的互動邀請或請求。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L988) |
| [`@npcmove`](../../upstream/rathena/src/map/atcommand.cpp#L11663) | 將指定 NPC 移到指定座標。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L991) |
| [`@npctalk`](../../upstream/rathena/src/map/atcommand.cpp#L11700) | 在指定 NPC 頭上顯示對話。 | `@npctalkc` | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L995) |
| [`@nuke`](../../upstream/rathena/src/map/atcommand.cpp#L11643) | 對指定角色及附近目標施放範圍攻擊。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1001) |

## O

| 指令 | 用途 | 設定別名 | 另註冊名稱的 handler | 限制 | 上游說明 |
| --- | --- | --- | --- | --- | --- |
| [`@option`](../../upstream/rathena/src/map/atcommand.cpp#L11519) | 設定角色狀態與外觀用的 option 位元。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1005) |

## P

| 指令 | 用途 | 設定別名 | 另註冊名稱的 handler | 限制 | 上游說明 |
| --- | --- | --- | --- | --- | --- |
| [`@party`](../../upstream/rathena/src/map/atcommand.cpp#L11595) | 建立指定名稱的隊伍。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1019) |
| [`@partyoption`](../../upstream/rathena/src/map/atcommand.cpp#L11733) | 調整隊伍物品拾取與分配設定。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1023) |
| [`@partyrecall`](../../upstream/rathena/src/map/atcommand.cpp#L11642) | 將符合條件的在線隊員召到自己身邊。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1027) |
| [`@partysharelvl`](../../upstream/rathena/src/map/atcommand.cpp#L11623) | 設定隊伍均分經驗允許的等級差。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1031) |
| [`@partyspy`](../../upstream/rathena/src/map/atcommand.cpp#L11638) | 切換監聽指定隊伍的聊天。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1035) |
| [`@petfriendly`](../../upstream/rathena/src/map/atcommand.cpp#L11578) | 設定寵物親密度。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1038) |
| [`@pethungry`](../../upstream/rathena/src/map/atcommand.cpp#L11579) | 設定寵物飢餓值。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1042) |
| [`@petrename`](../../upstream/rathena/src/map/atcommand.cpp#L11580) | 允許重新命名寵物。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1046) |
| [`@pettalk`](../../upstream/rathena/src/map/atcommand.cpp#L11701) | 讓寵物顯示指定對話。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1049) |
| [`@points`](../../upstream/rathena/src/map/atcommand.cpp#L11764) | 增減 Kafra Points。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1053) |
| [`@pow`](../../upstream/rathena/src/map/atcommand.cpp#L11569) | 增減特性能力 POW。 | — | `param` | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1056) |
| [`@produce`](../../upstream/rathena/src/map/atcommand.cpp#L11555) | 建立鍛造裝備，可指定屬性及星星的角數量。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1060) |
| [`@pvpoff`](../../upstream/rathena/src/map/atcommand.cpp#L11542) | 關閉目前地圖的 PvP。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1065) |
| [`@pvpon`](../../upstream/rathena/src/map/atcommand.cpp#L11543) | 開啟目前地圖的 PvP。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1068) |

## Q

| 指令 | 用途 | 設定別名 | 另註冊名稱的 handler | 限制 | 上游說明 |
| --- | --- | --- | --- | --- | --- |
| [`@questskill`](../../upstream/rathena/src/map/atcommand.cpp#L11591) | 授予指定的任務技能。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1071) |

## R

| 指令 | 用途 | 設定別名 | 另註冊名稱的 handler | 限制 | 上游說明 |
| --- | --- | --- | --- | --- | --- |
| [`@raise`](../../upstream/rathena/src/map/atcommand.cpp#L11586) | 復活指定角色。 | `@revive` | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1095) |
| [`@raisemap`](../../upstream/rathena/src/map/atcommand.cpp#L11587) | 復活目前地圖的角色。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1101) |
| [`@rates`](../../upstream/rathena/src/map/atcommand.cpp#L11718) | 顯示伺服器經驗與掉落倍率。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1104) |
| [`@recall`](../../upstream/rathena/src/map/atcommand.cpp#L11581) | 將指定玩家傳送到自己身邊。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1107) |
| [`@recallall`](../../upstream/rathena/src/map/atcommand.cpp#L11604) | 將符合條件的全服在線玩家傳送到自己身邊。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1111) |
| [`@refine`](../../upstream/rathena/src/map/atcommand.cpp#L11553) | 對指定部位的已穿戴裝備增減精煉值。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1114) |
| [`@refineui`](../../upstream/rathena/src/map/atcommand.cpp#L11809) | 開啟精煉介面。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1120) |
| [`@refresh`](../../upstream/rathena/src/map/atcommand.cpp#L11691) | 重新整理自己的客戶端地圖畫面。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1123) |
| [`@refreshall`](../../upstream/rathena/src/map/atcommand.cpp#L11692) | 重新整理在線玩家的客戶端地圖畫面。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1126) |
| [`@reject`](../../upstream/rathena/src/map/atcommand.cpp#L11738) | 拒絕決鬥邀請。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1129) |
| [`@reload`](../../upstream/rathena/src/map/atcommand.cpp#L11605) | 依參數執行對應的伺服器重新載入。 | — | — | `NOSCRIPT` | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1132) |
| [`@reloadachievementdb`](../../upstream/rathena/src/map/atcommand.cpp#L11619) | 重新載入成就資料庫。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1141) |
| [`@reloadatcommand`](../../upstream/rathena/src/map/atcommand.cpp#L11611) | 重新載入指令設定與權限相關資料。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1144) |
| [`@reloadattendancedb`](../../upstream/rathena/src/map/atcommand.cpp#L11620) | 重新載入簽到活動資料庫。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1147) |
| [`@reloadbarterdb`](../../upstream/rathena/src/map/atcommand.cpp#L11621) | 重新載入以物易物商店資料庫。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1150) |
| [`@reloadbattleconf`](../../upstream/rathena/src/map/atcommand.cpp#L11612) | 重新載入戰鬥設定。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1153) |
| [`@reloadcashdb`](../../upstream/rathena/src/map/atcommand.cpp#L11607) | 重新載入商城資料庫。 | `@reloadcashshop` | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1156) |
| [`@reloadinstancedb`](../../upstream/rathena/src/map/atcommand.cpp#L11618) | 重新載入副本資料庫。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1161) |
| [`@reloaditemdb`](../../upstream/rathena/src/map/atcommand.cpp#L11606) | 重新載入物品資料庫。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1164) |
| [`@reloadlogconf`](../../upstream/rathena/src/map/atcommand.cpp#L11622) | 重新載入伺服器記錄設定。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1167) |
| [`@reloadmobdb`](../../upstream/rathena/src/map/atcommand.cpp#L11608) | 重新載入魔物資料庫。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1170) |
| [`@reloadmotd`](../../upstream/rathena/src/map/atcommand.cpp#L11615) | 重新載入登入公告設定。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1173) |
| [`@reloadmsgconf`](../../upstream/rathena/src/map/atcommand.cpp#L11617) | 重新載入伺服器訊息表。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1176) |
| [`@reloadnpcfile`](../../upstream/rathena/src/map/atcommand.cpp#L11648) | 重新載入指定 NPC 腳本檔案。 | `@reloadnpc` | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1179) |
| [`@reloadpcdb`](../../upstream/rathena/src/map/atcommand.cpp#L11614) | 重新載入角色職業與屬性相關資料。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1185) |
| [`@reloadquestdb`](../../upstream/rathena/src/map/atcommand.cpp#L11616) | 重新載入任務資料庫。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1188) |
| [`@reloadscript`](../../upstream/rathena/src/map/atcommand.cpp#L11610) | 重新載入 NPC 腳本。 | — | — | `NOSCRIPT` | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1191) |
| [`@reloadskilldb`](../../upstream/rathena/src/map/atcommand.cpp#L11609) | 重新載入技能資料庫。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1194) |
| [`@reloadstatusdb`](../../upstream/rathena/src/map/atcommand.cpp#L11613) | 重新載入狀態效果資料庫。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1197) |
| [`@repairall`](../../upstream/rathena/src/map/atcommand.cpp#L11640) | 修理角色持有的損壞裝備。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1200) |
| [`@request`](../../upstream/rathena/src/map/atcommand.cpp#L11745) | 將客服請求送給 GM。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1203) |
| [`@reset`](../../upstream/rathena/src/map/atcommand.cpp#L11703) | 同時重置角色能力與技能。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1207) |
| [`@resetcooltime`](../../upstream/rathena/src/map/atcommand.cpp#L11521) | 重置技能冷卻。 | `@resetcooldown` | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1210) |
| [`@resetskill`](../../upstream/rathena/src/map/atcommand.cpp#L11767) | 重置角色技能與技能點分配。 | `@skreset` | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1215) |
| [`@resetstat`](../../upstream/rathena/src/map/atcommand.cpp#L11768) | 重置角色能力點分配。 | `@streset` | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1220) |
| [`@resurrect`](../../upstream/rathena/src/map/atcommand.cpp#L11804) | 在符合自動復活道具或狀態條件時讓角色復活。 | — | — | `NOCONSOLE` | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1225) |
| [`@rmvperm`](../../upstream/rathena/src/map/atcommand.cpp#L11783) | 暫時移除目前角色的指定權限。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1228) |
| [`@roulette`](../../upstream/rathena/src/map/atcommand.cpp#L11813) | 開啟輪盤介面。 | — | — | `NOCONSOLE`、`NOAUTOTRADE` | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1232) |

## S

| 指令 | 用途 | 設定別名 | 另註冊名稱的 handler | 限制 | 上游說明 |
| --- | --- | --- | --- | --- | --- |
| [`@sakura`](../../upstream/rathena/src/map/atcommand.cpp#L11674) | 切換目前地圖的櫻花飄落效果。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1235) |
| [`@save`](../../upstream/rathena/src/map/atcommand.cpp#L11514) | 將目前位置設為角色儲存點。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1238) |
| [`@send`](../../upstream/rathena/src/map/atcommand.cpp#L11683) | 伺服器開發除錯用的封包測試指令。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1241) |
| [`@servertime`](../../upstream/rathena/src/map/atcommand.cpp#L11649) | 顯示伺服器目前時間。 | `@date`、`@serverdate`、`@time` | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1245) |
| [`@set`](../../upstream/rathena/src/map/atcommand.cpp#L11777) | 讀取或設定指定腳本變數。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1252) |
| [`@setbattleflag`](../../upstream/rathena/src/map/atcommand.cpp#L11684) | 動態調整戰鬥設定，可選擇重新載入魔物資料。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1257) |
| [`@setcard`](../../upstream/rathena/src/map/atcommand.cpp#L11814) | 將指定卡片或附魔寫入裝備的指定欄位。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1262) |
| [`@setquest`](../../upstream/rathena/src/map/atcommand.cpp#L11805) | 將指定任務加入角色的任務紀錄。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1265) |
| [`@showdelay`](../../upstream/rathena/src/map/atcommand.cpp#L11729) | 切換是否顯示技能延遲失敗訊息。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1269) |
| [`@showexp`](../../upstream/rathena/src/map/atcommand.cpp#L11727) | 切換取得經驗時的訊息顯示。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1272) |
| [`@showmobs`](../../upstream/rathena/src/map/atcommand.cpp#L11756) | 在小地圖標示指定魔物的位置。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1275) |
| [`@shownpc`](../../upstream/rathena/src/map/atcommand.cpp#L11644) | 顯示指定 NPC。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1281) |
| [`@showrate`](../../upstream/rathena/src/map/atcommand.cpp#L11792) | 切換換圖時顯示伺服器倍率。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1285) |
| [`@showzeny`](../../upstream/rathena/src/map/atcommand.cpp#L11728) | 切換金錢變動訊息顯示。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1288) |
| [`@size`](../../upstream/rathena/src/map/atcommand.cpp#L11726) | 調整自己的顯示大小。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1291) |
| [`@sizeall`](../../upstream/rathena/src/map/atcommand.cpp#L11780) | 調整全服在線角色的顯示大小。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1294) |
| [`@sizeguild`](../../upstream/rathena/src/map/atcommand.cpp#L11781) | 調整指定公會在線成員的顯示大小。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1297) |
| [`@skillid`](../../upstream/rathena/src/map/atcommand.cpp#L11668) | 依名稱搜尋技能與技能 ID。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1300) |
| [`@skilloff`](../../upstream/rathena/src/map/atcommand.cpp#L11661) | 關閉目前地圖的技能施放。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1304) |
| [`@skillon`](../../upstream/rathena/src/map/atcommand.cpp#L11660) | 開啟目前地圖的技能施放。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1307) |
| [`@skillpoint`](../../upstream/rathena/src/map/atcommand.cpp#L11561) | 增減可分配的技能點。 | `@skpoint` | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1310) |
| [`@skilltree`](../../upstream/rathena/src/map/atcommand.cpp#L11704) | 查詢指定角色學習某技能需要的技能樹條件。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1315) |
| [`@slaveclone`](../../upstream/rathena/src/map/atcommand.cpp#L11740) | 建立會跟隨自己的角色分身魔物。 | — | `clone` | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1319) |
| [`@snow`](../../upstream/rathena/src/map/atcommand.cpp#L11673) | 切換目前地圖的飄雪效果。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1323) |
| [`@soulball`](../../upstream/rathena/src/map/atcommand.cpp#L11594) | 設定角色周圍的靈魂球數量。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1326) |
| [`@sound`](../../upstream/rathena/src/map/atcommand.cpp#L11707) | 播放指定音效。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1330) |
| [`@speed`](../../upstream/rathena/src/map/atcommand.cpp#L11516) | 調整角色移動速度。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1334) |
| [`@spiritball`](../../upstream/rathena/src/map/atcommand.cpp#L11593) | 召喚指定數量的氣彈。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1338) |
| [`@spl`](../../upstream/rathena/src/map/atcommand.cpp#L11572) | 增減特性能力 SPL。 | — | `param` | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1342) |
| [`@sta`](../../upstream/rathena/src/map/atcommand.cpp#L11570) | 增減特性能力 STA。 | — | `param` | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1346) |
| [`@stat_all`](../../upstream/rathena/src/map/atcommand.cpp#L11628) | 同時增減六項基本能力。 | `@allstat`、`@allstats`、`@statall`、`@statsall` | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1350) |
| [`@stats`](../../upstream/rathena/src/map/atcommand.cpp#L11772) | 顯示角色的能力與狀態資料。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1359) |
| [`@statuspoint`](../../upstream/rathena/src/map/atcommand.cpp#L11559) | 增減可分配的基本能力點。 | `@stpoint` | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1362) |
| [`@stockall`](../../upstream/rathena/src/map/atcommand.cpp#L11666) | 將手推車物品移回背包，可依物品類型篩選。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1367) |
| [`@storage`](../../upstream/rathena/src/map/atcommand.cpp#L11517) | 開啟個人倉庫。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1371) |
| [`@storagelist`](../../upstream/rathena/src/map/atcommand.cpp#L11769) | 列出角色倉庫內的物品。 | — | `itemlist` | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1377) |
| [`@storeall`](../../upstream/rathena/src/map/atcommand.cpp#L11667) | 將背包物品移到個人倉庫。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1374) |
| [`@str`](../../upstream/rathena/src/map/atcommand.cpp#L11563) | 增減 STR。 | — | `param` | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1380) |
| [`@stylist`](../../upstream/rathena/src/map/atcommand.cpp#L11810) | 開啟造型師介面。 | — | — | `NOCONSOLE`、`NOAUTOTRADE` | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1384) |
| [`@summon`](../../upstream/rathena/src/map/atcommand.cpp#L11680) | 生成受自己控制的指定魔物，可設定存續時間。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1387) |

## T

| 指令 | 用途 | 設定別名 | 另註冊名稱的 handler | 限制 | 上游說明 |
| --- | --- | --- | --- | --- | --- |
| [`@tonpc`](../../upstream/rathena/src/map/atcommand.cpp#L11742) | 傳送到指定 NPC 附近。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1392) |
| [`@trade`](../../upstream/rathena/src/map/atcommand.cpp#L11682) | 向指定角色發起交易。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1396) |
| [`@trait_all`](../../upstream/rathena/src/map/atcommand.cpp#L11629) | 同時增減六項特性能力。 | `@alltrait`、`@alltraits`、`@traitall`、`@traitsall` | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1399) |
| [`@traitpoint`](../../upstream/rathena/src/map/atcommand.cpp#L11560) | 增減可分配的特性點數。 | `@trpoint` | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1408) |

## U

| 指令 | 用途 | 設定別名 | 另註冊名稱的 handler | 限制 | 上游說明 |
| --- | --- | --- | --- | --- | --- |
| [`@unban`](../../upstream/rathena/src/map/atcommand.cpp#L11634) | 解除帳號的期限封鎖。 | `@unbanish` | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1413) |
| [`@undisguise`](../../upstream/rathena/src/map/atcommand.cpp#L11655) | 恢復自己的角色外觀。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1418) |
| [`@undisguiseall`](../../upstream/rathena/src/map/atcommand.cpp#L11708) | 恢復全服在線角色的原本外觀。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1421) |
| [`@undisguiseguild`](../../upstream/rathena/src/map/atcommand.cpp#L11778) | 恢復指定公會在線成員的原本外觀。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1424) |
| [`@unjail`](../../upstream/rathena/src/map/atcommand.cpp#L11651) | 解除指定角色的監禁。 | `@discharge` | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1427) |
| [`@unloadnpc`](../../upstream/rathena/src/map/atcommand.cpp#L11647) | 卸載指定 NPC。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1433) |
| [`@unloadnpcfile`](../../upstream/rathena/src/map/atcommand.cpp#L11784) | 卸載指定腳本檔及其 NPC。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1437) |
| [`@unmute`](../../upstream/rathena/src/map/atcommand.cpp#L11685) | 解除指定角色的禁言。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1441) |
| [`@uptime`](../../upstream/rathena/src/map/atcommand.cpp#L11687) | 顯示伺服器已持續運作多久。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1445) |
| [`@users`](../../upstream/rathena/src/map/atcommand.cpp#L11702) | 顯示在線人數在各地圖的分布。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1448) |
| [`@useskill`](../../upstream/rathena/src/map/atcommand.cpp#L11669) | 以指定等級對目標施放技能。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1451) |

## V

| 指令 | 用途 | 設定別名 | 另註冊名稱的 handler | 限制 | 上游說明 |
| --- | --- | --- | --- | --- | --- |
| [`@version`](../../upstream/rathena/src/map/atcommand.cpp#L11716) | 顯示伺服器版本。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1455) |
| [`@vip`](../../upstream/rathena/src/map/atcommand.cpp#L11791) | 設定指定角色所屬帳號的 VIP 時間。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1458) |
| [`@vit`](../../upstream/rathena/src/map/atcommand.cpp#L11565) | 增減 VIT。 | — | `param` | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1463) |

## W

| 指令 | 用途 | 設定別名 | 另註冊名稱的 handler | 限制 | 上游說明 |
| --- | --- | --- | --- | --- | --- |
| [`@where`](../../upstream/rathena/src/map/atcommand.cpp#L11504) | 查詢指定角色所在的地圖與座標。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1467) |
| [`@whereis`](../../upstream/rathena/src/map/atcommand.cpp#L11721) | 查詢指定魔物出現的地圖。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1471) |
| [`@who`](../../upstream/rathena/src/map/atcommand.cpp#L11507) | 列出在線玩家及其隊伍、公會資料。 | `@whois` | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1475) |
| [`@who2`](../../upstream/rathena/src/map/atcommand.cpp#L11508) | 列出在線玩家及其職業資料。 | — | `who` | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1481) |
| [`@who3`](../../upstream/rathena/src/map/atcommand.cpp#L11509) | 列出在線玩家及其所在位置。 | — | `who` | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1485) |
| [`@whodrops`](../../upstream/rathena/src/map/atcommand.cpp#L11720) | 查詢有哪些魔物會掉落指定物品。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1489) |
| [`@whogm`](../../upstream/rathena/src/map/atcommand.cpp#L11513) | 列出在線 GM。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1493) |
| [`@whomap`](../../upstream/rathena/src/map/atcommand.cpp#L11510) | 列出指定地圖的在線玩家與隊伍、公會資料。 | — | `who` | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1496) |
| [`@whomap2`](../../upstream/rathena/src/map/atcommand.cpp#L11511) | 列出指定地圖的在線玩家及職業。 | — | `who` | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1500) |
| [`@whomap3`](../../upstream/rathena/src/map/atcommand.cpp#L11512) | 列出指定地圖的在線玩家及位置。 | — | `who` | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1504) |
| [`@wis`](../../upstream/rathena/src/map/atcommand.cpp#L11571) | 增減特性能力 WIS。 | — | `param` | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1508) |

## Z

| 指令 | 用途 | 設定別名 | 另註冊名稱的 handler | 限制 | 上游說明 |
| --- | --- | --- | --- | --- | --- |
| [`@zeny`](../../upstream/rathena/src/map/atcommand.cpp#L11562) | 增減角色持有的 Zeny。 | — | — | — | [參數及說明](../../upstream/rathena/conf/atcommands.yml#L1512) |
