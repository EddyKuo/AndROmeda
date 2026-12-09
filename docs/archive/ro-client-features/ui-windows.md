# 遊戲內視窗（任務、寵物、生命體、傭兵、物品操作、設定、表情、指令說明）

分支 `feature/ro-client-ui-windows`。這次補上 roBrowserLegacy 有、ro_client 還沒有的遊戲內視窗，照重要度排序做。登入、選角、選伺服器、PIN 碼畫面由別的分支負責，這裡沒有動。視窗外觀是本專案自己的樣式（沿用 `ro_client/src/ui/ui.cpp` 的 `ui::window`、`button` 等畫法），沒有用官方介面圖。

## 1. roBrowserLegacy 介面元件盤點

> 完整的盤點（101 個元件含版本子資料夾、收送封包逐項對照、行號）見 [coverage.md](../../development/ro-client-features/coverage.md)。下表保留這個分支當時的紀錄。

來源：`upstream/roBrowserLegacy/src/UI/Components/` 底下的 98 個資料夾，對照 ro_client 現有的視窗（`ro_client/src/*_window.cpp`、`main.cpp`）與 `docs/guides/12-tools-usage.md` §4.1。

狀態說明：

- **已有**：這個分支開始前就有。
- **本次**：這個分支新做的。
- **部分**：有對應功能，但沒有獨立視窗，或只做了一部分。
- **未做**：還沒做。
- **後續**：這個分支沒做，第四輪起（2026-12-05）由別的分支補上，說明欄寫了是哪一份文件。
- **不適用**：roBrowser 自己的工具或網頁專用畫面，或者別的分支負責。

| 元件 | 狀態 | ro_client 的對應 |
| :-- | :-- | :-- |
| BasicInfo | 已有 | 左上角基本資訊框 |
| ChatBox | 已有 | `chat_box.cpp` |
| ChatBoxSettings | 後續 | 聊天分頁與篩選，見 [ui-equip-misc.md](ui-equip-misc.md) |
| ChatRoom、ChatRoomCreate | 已有／部分 | 聊天室視窗；建立用 `/chatroom` 指令，沒有建立視窗 |
| EntityRoom、EntitySignboard | 已有 | 聊天室與商店招牌 |
| Equipment | 已有 | `equip_window.cpp` |
| Inventory | 已有 | `inventory_window.cpp` |
| CartItems | 已有 | 手推車視窗（沿用背包視窗） |
| CartDecoration、ChangeCart | 後續 | 見 [ui-shop-enchant.md](ui-shop-enchant.md)；角色身上沒畫手推車，看不到外觀變化 |
| Storage | 已有 | 倉庫 |
| Trade | 已有 | `trade_window.cpp` |
| Vending、VendingShop | 已有 | 露天商店、收購商店 |
| VendingReport | 後續 | 見 [ui-shop-enchant.md](ui-shop-enchant.md)；要第二個帳號購買，沒有實機測 |
| NpcBox、NpcMenu、InputBox | 已有 | `npc_dialog.hpp`（含數字／文字輸入）、數量輸入框 |
| NpcStore | 已有 | `shop_window.cpp` |
| CardIllustration | 已有 | NPC 卡片插圖（cutin） |
| WinStats | 已有 | `status_window.cpp` |
| SkillList | 已有 | `skill_window.cpp` |
| SkillTargetSelection | 已有 | 選技能目標（瞄準模式） |
| SkillDescription | 後續 | 技能右鍵說明，見 [ui-equip-misc.md](ui-equip-misc.md) |
| SkillListMH | 後續 | 生命體、傭兵的技能清單，見 [companions.md](companions.md) |
| ShortCut、ShortCuts | 已有 | `hotkey_bar.cpp` |
| ShortCutOption | 後續 | 改快捷鍵，見 [char-manage.md](char-manage.md) |
| StatusIcons | 已有 | 畫面上方狀態列 |
| PartyFriends | 已有 | `party_window.cpp`、`friend_window.cpp` |
| Guild | 已有 | `guild_window.cpp` |
| GuildCompanion | 後續 | 建立、解散公會的對話框，見 [ui-shop-enchant.md](ui-shop-enchant.md) |
| MiniMap | 已有 | `minimap.cpp` |
| MapName、FPS | 後續 | `session_hud.cpp` 顯示地圖名稱和 FPS；進地圖的地圖名稱橫幅見 [ui-partials.md](ui-partials.md) |
| WinPopup、WinPrompt | 後續 | `notice_window.cpp`（死亡、邀請等確認框）；退出隊伍、刪除好友等確認見 [ui-partials.md](ui-partials.md) |
| Announce | 後續 | 畫面上方的公告條，見 [ui-partials.md](ui-partials.md) |
| ItemObtain | 後續 | 畫面上方的取得物品提示，見 [ui-partials.md](ui-partials.md) |
| ItemInfo | 後續 | 背包滑鼠提示；右鍵的詳細資訊視窗見 [ui-partials.md](ui-partials.md) |
| WhisperBox | 後續 | 每個對象一個密語視窗，見 [ui-partials.md](ui-partials.md) |
| Quest | 本次 | `quest_window.cpp` |
| PetInformations | 本次 | `pet_window.cpp` |
| HomunInformations | 本次 | `homun_window.cpp` 的 `HomunWindow` |
| MercenaryInformations | 本次 | `homun_window.cpp` 的 `MercWindow` |
| ItemSelection | 本次 | `item_pick_window.cpp`（寵物蛋、鑑定、插卡） |
| RefineWeaponSelection | 本次 | `item_pick_window.cpp`（精煉武器、修理） |
| SoundOption | 本次 | `settings_window.cpp` 的 `SettingsWindow` |
| GraphicsOption | 已有 | `graphics_option.cpp`、`graphics_option_window.cpp`、`post_process.cpp`（`/graphics`，基本與進階兩頁；[entity-fx.md](entity-fx.md)）。光環、霧、陰影、地圖特效仍在設定視窗 |
| Emoticons | 本次 | `settings_window.cpp` 的 `EmotionMenu`；表情圖示後來補上，見 [ui-equip-misc.md](ui-equip-misc.md) |
| （`/commands` 指令說明） | 本次 | `settings_window.cpp` 的 `CommandHelp`；roBrowser 是把說明印在聊天框（`src/Controls/ProcessCommand.js`） |
| Mail、Rodex | 後續 | 見 [mail-refine.md](mail-refine.md) |
| Refine | 後續 | 新式精煉 UI，見 [mail-refine.md](mail-refine.md) |
| Escape | 後續 | Esc 選單（回儲存點、回選角、離開），見 [ui-equip-misc.md](ui-equip-misc.md) |
| PlayerViewEquip、SwitchEquip、ItemCompare、ItemPreview | 後續 | 見 [ui-equip-misc.md](ui-equip-misc.md) |
| MakeArrowSelection、MakeItemSelection、MakeReadBook | 後續 | 見 [ui-equip-misc.md](ui-equip-misc.md)；MakeItemSelection 的打造材料步驟見 [ui-partials.md](ui-partials.md) |
| Enchant、EnchantGrade、ItemReform、LaphineSys、LaphineUpg | 後續 | 見 [ui-shop-enchant.md](ui-shop-enchant.md) |
| PetEvolution、SlotMachine（捕捉寵物） | 後續 | 進化與捕捉，見 [companions.md](companions.md)；捕捉的拉霸動畫見 [ui-partials.md](ui-partials.md) |
| CashShop、CashShopIcon、Bank、Roulette、CheckAttendance | 後續 | 商城、輪盤見 [ui-shop-enchant.md](ui-shop-enchant.md)（商城按鈕的圖層修正見 [ui-partials.md](ui-partials.md)）；銀行、簽到見 [ui-world-info.md](ui-world-info.md)（伺服器的簽到表是空的，沒有實際簽到） |
| Achievement、Clan、Reputation、Sense | 後續 | 見 [ui-world-info.md](ui-world-info.md) |
| Navigation、WorldMap、PrivateAirship | 後續 | 導航、世界地圖、任務小幫手見 [ui-world-info.md](ui-world-info.md)；PrivateAirship 見 [ui-partials.md](ui-partials.md) |
| PvPCount、PvPTimer、PCGoldTimer、Captcha | 後續 | 見 [ui-world-info.md](ui-world-info.md)；rathena 不送 Gold PC 點數，只做接收 |
| Intro、WinLogin、WinList、CharSelect、CharCreate、PincodeWindow | 不適用 | 別的分支負責 |
| Error | 不適用 | ro_client 用 SDL 的錯誤對話框 |
| EffectViewer、GrannyModelViewer、GrfViewer、ModelViewer、StrViewer | 不適用 | roBrowser 的檢視工具（本專案對應的是 ro_studio） |
| JoystickUI、MobileUI | 不適用 | 手把、手機介面 |

## 2. 做了什麼

### 新檔案

- `ro_client/src/ui/window_data.hpp/.cpp`：`WindowData`。負責這些視窗用到的封包：
  - 收封包、解析、存狀態（任務、寵物、生命體、傭兵、選物品對話框）。
  - 組要送出的封包，放進 outbox，由 `Online::update()` 送出。
  - 產生背包修正（鑑定成功、插卡、精煉）和聊天框提示。
- `ro_client/src/ui/ui_panel.hpp/.cpp`：`ui::Panel`，視窗共用的畫布、標題列、關閉鈕、按鈕、文字框與點擊區。
- `ro_client/src/ui/window_context.hpp`：視窗畫圖時需要的東西（字型、`WindowData`、背包、物品名稱、物品圖示）。
- `ro_client/src/windows/quest_window.hpp/.cpp`：`QuestDb`、`QuestWindow`。
- `ro_client/src/windows/pet_window.hpp/.cpp`：`PetWindow`。
- `ro_client/src/windows/homun_window.hpp/.cpp`：`HomunWindow`、`MercWindow`。
- `ro_client/src/windows/item_pick_window.hpp/.cpp`：`ItemPickWindow`，寵物蛋、鑑定、插卡、精煉、修理共用的選物品對話框。
- `ro_client/src/windows/settings_window.hpp/.cpp`：`ClientSettings`、`SettingsWindow`、`EmotionMenu`、`CommandHelp`。
- `ro_client/src/ui/game_windows.hpp/.cpp`：`GameWindows`。集中處理上面所有視窗的快捷鍵、聊天指令、滑鼠、圖層順序，以及 `--ui-test` 測試腳本。
- `tools/datagen/build_quest_db.py`：把客戶端的 `System/OngoingQuestInfoList_True.lub` 轉成 `quest_db.tsv`。

### 改到的既有檔案

- `ro_client/src/app/main.cpp`，只加接點：
  - `Online` 加 `WindowData window_data` 成員。
  - `handle()` 的 `default:` 交給 `window_data.handle()`，再套用背包修正。
  - `update()` 送出 outbox、把提示加進聊天框。
  - `use_item()`：卡片改成要求插卡清單。
  - 背包雙擊時，卡片也會走 `use_item()`；滑鼠提示加「雙擊插卡」。
  - 載入封包長度表後呼叫 `WindowData::add_lengths()`。
  - `run()` 建立 `GameWindows`，轉發按鍵、文字輸入、滑鼠、滾輪、聊天指令、繪圖和測試腳本。
  - 霧、陰影、99 級光環、地圖特效改讀 `game_windows.settings`（初值仍來自原本的命令列選項）。
  - 設定變更時開關 BGM、調整 BGM 與效果音音量。
  - 新選項 `--ui-test`。
- `ro_client/src/audio/audio.hpp/.cpp`：加 `Audio::set_volume()`。預設 0.5，和原本寫死的 0.5 一樣；0 代表不播。
- `ro_client/src/audio/bgm.hpp/.cpp`：加 `Bgm::set_volume()`。正在播的曲子也會跟著改，背景執行緒每次餵資料前讀一個 atomic 的 gain。
- `ro_client/CMakeLists.txt`：把新檔案加進 `ro_client`。

### 各視窗

| 視窗 | 開法 | 內容 | 照的 roBrowserLegacy |
| :-- | :-- | :-- | :-- |
| 任務 | Alt+U、`/quest` | 三個分頁：進行中、暫停、計時（結束時間在未來的任務歸到計時）。每列有暫停／啟用鈕；選取的任務顯示標題、摘要、討伐目標（已打／總數）、期限、經驗獎勵、說明文字 | `src/UI/Components/Quest/QuestCommon.js`（分頁規則：`end_time > 現在` → cooldown，`active == 1` → active，其他 → inactive）、`src/Engine/MapEngine/Quest.js`、`src/Preferences/ShortCutControls.js`（Alt+U） |
| 寵物 | Alt+J、`/pet` | 名字（還沒改過名才能改）、等級、飽食度、親密度、飾品；餵食、表演、回到蛋裡、卸下飾品 | `src/UI/Components/PetInformations/PetInformations.js`、`src/Engine/MapEngine/Pet.js` |
| 寵物蛋選擇 | 用寵物孵化器（或 `@hatch`） | 列出背包裡的蛋，選一個孵化 | `src/Engine/MapEngine/Pet.js` `onPetList`、`ItemSelection` |
| 生命體 | Alt+R、`/homun` | 名字、改名、HP／SP／EXP 條、飽食度、親密度、ATK／MATK／HIT／CRI／DEF／MDEF／FLEE／ASPD、技能點、休息中或死亡；餵食、刪除（兩者都先確認） | `src/UI/Components/HomunInformations/HomunInformations.js`、`src/Engine/MapEngine/Homun.js` |
| 傭兵 | Ctrl+R、`/merc` | 名字、等級、HP／SP、能力值、忠誠度、召喚次數、擊殺數、剩餘時間；解除契約（先確認，送出後關窗） | `src/UI/Components/MercenaryInformations/MercenaryInformations.js`、`src/Engine/MapEngine/Mercenary.js` |
| 鑑定 | 放大鏡等道具、`@identify` | 列出未鑑定物品，選一個鑑定 | `src/Engine/MapEngine/Skill.js` `onIdentifyList`、`onIdentifyResult` |
| 插卡 | 在背包雙擊卡片 | 列出能插這張卡的裝備 | `src/Engine/MapEngine/Item.js` `onItemCompositionList`、`onItemCompositionResult` |
| 精煉武器 | 技能「武器精煉」（WS_WEAPONREFINE） | 列出可精煉的武器 | `src/Engine/MapEngine/Skill.js` `onRefineList`、`src/Engine/MapEngine/Item.js` `onRefineResult` |
| 修理 | 技能「武器修理」（BS_REPAIRWEAPON） | 列出損壞的物品 | `src/Engine/MapEngine/Skill.js` `onRepairList`（標題 msg 812） |
| 設定 | Alt+O、`/option` | BGM、效果音的開關與音量（每次 ±10，0～100）；99 級光環（關閉／簡化／完整）、霧、地面陰影、地圖特效 | `src/UI/Components/SoundOption/`、`src/Preferences/Audio.js`（音量預設 0.5）、`src/Controls/ProcessCommand.js` |
| 表情 | Alt+L、`/emotion` | 每個有指令的表情一個按鈕，點了就送出 | `src/UI/Components/Emoticons/Emoticons.js`、`src/Preferences/ShortCutControls.js`（Alt+L） |
| 指令說明 | Alt+/、`/help`、`/h`、`/cmd`、`/commands` | 這個 client 支援的快捷鍵和 `/` 指令，可捲動 | roBrowser 的 `/commands` 把說明印在聊天框（`src/Controls/ProcessCommand.js`）；這裡改成視窗，內容是本專案實際有的指令 |

其他行為：

- Esc 先關最上層的新視窗；選物品對話框按 Esc 等於取消。沒有新視窗開著時，Esc 維持原本的行為。
- 在新視窗上點按鈕以外的地方可以拖曳視窗。最後點的視窗畫在最上面；選物品對話框出現時永遠在最上層。
- 打開寵物或生命體視窗時，會送一次「查看資訊」（`CZ_COMMAND_PET` 0、`CZ_COMMAND_MER` type 0），讓數值是最新的。
- `/bgm`、`/sound`、`/aura`、`/aura2`、`/fog` 會切換設定，並在聊天框回一行。切換規則照 `ProcessCommand.js`：`/aura` 在簡化（1）和完整（2）之間切，`/aura2` 在關（0）和開（1）之間切。
- 設定只存在記憶體，關掉程式就回到命令列給的值。roBrowser 會存進 localStorage（`src/Preferences/`），這裡還沒做存檔。

### 文字

twRO 的 `data/msgstringtable.csv` 裡，這次要用的幾行（例如 356、491、591、667～675）讀出來是亂碼（U+FFFD）。所以視窗文字改用本專案自己寫的中文，程式註解保留原本的 msg 編號（`WindowData::msg(id, 文字)`），方便以後換回字串表。

任務標題、摘要、說明來自 `quest_db.tsv`，由 `tools/datagen/build_quest_db.py` 從 `OngoingQuestInfoList_True.lub` 產生。roBrowser 也是讀同一張表（`src/DB/DBManager.js` 的 `getQuestInfo`）。說明文字裡的 `^RRGGBB` 顏色碼會先去掉。

## 3. 封包（PACKETVER 20260219 Main）

client→server 的長度與 handler 以 rathena 編譯後的封包表為準（`upstream/rathena/src/map/clif_packetdb.hpp`、`upstream/rathena/src/map/packets.hpp`）。server→client 的欄位對照 rathena `src/map/clif.cpp` 的送出函式和 Hercules `src/map/packets_struct.h`。長度也加進 `PacketLengths`（`WindowData::add_lengths`），所以就算 roBrowser 的長度表少了，也讀得到。

| 功能 | 收 | 送 |
| :-- | :-- | :-- |
| 任務 | `0x09f8` 清單（每筆 id、active、開始、結束、目標數，目標每個 44 bytes）、`0x09f9` 新增（143）、`0x09fa` 討伐數更新、`0x08fe`、`0x02b4` 刪除、`0x02b7` 啟用狀態 | `0x02b6` CZ_ACTIVE_QUEST（7） |
| 寵物 | `0x01a6` 蛋清單、`0x01a2` 屬性（37）、`0x01a3` 餵食結果（7）、`0x01a4` 狀態變化（11） | `0x01a7` 選蛋（4）、`0x01a1` 指令（3；0 資訊、1 餵食、2 表演、3 回蛋、4 卸飾品）、`0x01a5` 改名（26） |
| 生命體 | `0x0ba4` ZC_PROPERTY_HOMUN4（85）、`0x0230` 狀態（12）、`0x022f` 餵食結果（7）、`0x0ba5` 數值變化（12） | `0x022d` CZ_COMMAND_MER（5；餵食、刪除時 type 填 0x22f，照 `Homun.js`）、`0x0231` 改名（26） |
| 傭兵 | `0x029b` ZC_MER_INIT（80，到期時間是 unix 秒）、`0x02a2` 數值變化（8） | `0x029f` CZ_MER_COMMAND（3；2 解除） |
| 鑑定 | `0x0177` 清單、`0x0179` 結果（5） | `0x0178`（4）；取消送 index 0xffff，讓 rathena 解除「處理中」狀態 |
| 插卡 | `0x017b` 清單、`0x017d` 結果（7） | `0x017a` 要清單（4）、`0x017c` 插卡（6） |
| 精煉武器 | `0x0221` 清單（每筆 23 bytes）、`0x0223` 結果（10）、`0x0188` 精煉結果（8） | `0x0222`（6） |
| 修理 | `0x0b65` 清單（每筆 24 bytes 的 REPAIRITEM_INFO2）、`0x01fe` 結果（5） | `0x0b66` CZ_REQ_ITEMREPAIR2（26，原樣送回選到的那筆） |
| 表情 | | `0x00bf` CZ_REQ_EMOTION（`ro::protocol::encode_emotion`） |

### 兩邊說法不一的地方

- **`0x0ba4` 的 flags bit 2**：Hercules `src/map/packets_struct.h` 的註解寫「bit 2：homunc dead（1 = true）」；rathena `src/map/clif.cpp` `clif_hominfo` 的註解也這樣寫，但程式碼是 `hd->homunculus.hp > 0 ? 0x4 : 0`，也就是活著才是 1。這裡照 rathena 的程式碼：bit 2 為 0 時顯示「死亡」。
- **寵物回到蛋裡的確認框**：roBrowser 的 `Pet.js` `reqBackToEgg` 不問就直接送，這裡多問一次。這是本專案自己加的；送出後照 roBrowser 關掉視窗（`PetInformations.remove()`）。
- **生命體刪除後**：rathena 送回的 `0x0ba4` 親密度是 0、狀態是休息中。roBrowser `Homun.js` 刪除後不關視窗，這裡也照做，所以視窗會留著最後的數值。

## 4. 新選項

`--ui-test "步驟;步驟;..."`：線上模式的測試腳本，給這次的視窗用。步驟有：

- `wait 毫秒`
- `say 文字`：照聊天框送出，`@` GM 指令和 `/` 指令都可以。
- `open 視窗`：`quest`、`pet`、`homun`、`merc`、`option`、`emotion`、`help`。
- `click 視窗 動作 [參數]`、`dclick 視窗 動作 [參數]`：點視窗裡某個按鈕的中心。找不到按鈕時，每格重試，5 秒後放棄。
- `use 物品ID`：對背包裡第一個該物品呼叫使用；卡片會開插卡對話框。
- `shot 檔案.bmp`：這一格畫完後存截圖。
- `quit`

動作編號見各視窗 `.hpp` 的 `enum Action`。

## 5. 怎麼測

```sh
# 產生任務文字表（放在 appearance_db.json 旁邊，ro_client 會自己找）
PYTHONIOENCODING=utf-8 python tools/datagen/build_quest_db.py --lub-tool <repo>/build/tools/Release/ro_lub_dump.exe \
  assets/twro/System/OngoingQuestInfoList_True.lub > build/quest_db.tsv
# --lub-tool 要給絕對路徑：Windows 上用相對路徑時 Python 的 subprocess 找不到程式（2026-12-05 合併時實測）。

# 例：接兩個任務、開任務視窗截圖、按「暫停」
MSYS_NO_PATHCONV=1 ./build/ro_client/Release/ro_client.exe --online --user 帳號 --password 密碼 --mute --no-bgm \
  --packet-lengths upstream/roBrowserLegacy/src/Network/Packets/packets2025_len_main.js \
  --ui-test "wait 7000;say @setquest 7054;say @setquest 7073;wait 1500;open quest;wait 800;shot q.bmp;click quest 3 7054;wait 800;shot q2.bmp;quit"
```

GM 指令要帳號 `group_id` 夠高（測試時暫時設成 99）。

## 6. 實測結果（2026-12-05，rathena 測試伺服器，角色 Tester4，prontera 160,191）

每個視窗都截了圖確認。截圖放在工作暫存資料夾，沒有進 repo。

| 項目 | 做法 | 結果 |
| :-- | :-- | :-- |
| 設定、表情、指令說明 | `open` 三個視窗截圖 | 正常顯示。表情按鈕 60 個，指令說明可捲動 |
| 任務 | `@setquest 1001`、`7054`、`7073` | 收到 `0x09f9`／`0x08fe`／`0x09fa`。7054 顯示討伐目標「Kobold Archer 0 / 1000」。7073（rathena `TimeLimit: 4h`，代表每天 04:00 UTC 重置）歸到計時，期限顯示當地時間 `2026-12-06 12:00`。按暫停送 `0x02b6`，收到 `0x02b7` 後移到暫停分頁 |
| 寵物 | `@item 9001`（波利寵物蛋）、`@hatch` | 收到 `0x01a6`，蛋選擇框列出「波利寵物蛋」，選了之後孵化。寵物視窗顯示名字、等級 1、飽食度、親密度。餵食（確認後送 `0x01a1` 1）收到 `0x01a3`，親密度變「有點生疏」（太飽時餵食，rathena 會扣親密度）。表演送 `0x01a1` 2。回到蛋裡送 `0x01a1` 3，寵物從地圖消失，視窗關閉 |
| 生命體 | `@makehomun 6001`、`@item 537` | 收到 `0x0ba4`。視窗顯示 Lif Lv1、HP 150/150、SP 40/40、飽食度 32。餵食確認後收到 `0x022f`，飽食度變 42。刪除確認後送 `0x022d`，收到 `0x0080` 與新的 `0x0ba4`（親密度 0、休息中） |
| 傭兵 | `@item 12153`（弓箭手傭兵卷軸 1）並使用 | 收到 `0x029b`、`0x02a2`。視窗顯示 Mina Lv20、HP 256/256、剩餘 0 小時 29 分。解除契約確認後送 `0x029f` 2，地圖上的傭兵消失，視窗關閉 |
| 鑑定 | `@item2 1201 1 0 ...`（未鑑定短劍）、`@identify` | 收到 `0x0177`，清單顯示「短劍（未鑑定）」。雙擊送 `0x0178`，收到 `0x0179`，聊天框「鑑定成功」 |
| 插卡 | `@item 2302`（棉襯衫[1]）、`@item 4001`（波利卡片），使用卡片 | 送 `0x017a`，收到 `0x017b`，清單顯示「棉襯衫」。確定後送 `0x017c`，收到 `0x017d`，聊天框「卡片插入成功」 |
| 精煉武器 | `@job 4011`、`@allskill`、`@item 1010 3`、`@useskill 477 10 Tester4` | 收到 `0x0221`，清單顯示「短劍」。確定後送 `0x0222`，收到 `0x0223`、`0x0188`，聊天框「武器精煉：短劍」「精煉成功！」 |
| 修理 | `@item2 1201 1 1 0 1 ...`（損壞的短劍）、`@item 1002`、`@useskill 108 1 Tester4` | 收到 `0x0b65`，清單顯示「短劍」。確定後送 `0x0b66`，收到 `0x01fe`，聊天框「修理完成」。另外測了取消：照 roBrowser `onRepairList`，取消時不送封包 |
| `/aura`、`/bgm`、設定按鈕 | `/aura`、`/bgm`、點 BGM 開關、音量 +、陰影開關 | trace 看到 BGM 停止後重新建立。設定視窗顯示光環「完整」、BGM 音量 60、陰影關 |

測試前後 Tester4 的資料：

- 測試前備份了 `char` 整列（mariadb-dump）。`inventory`、`skill`、`hotkey`、`sc_data`、`quest`、`pet`、`homunculus`、`mercenary`、`mercenary_owner`、`char_reg_num` 等表原本都是 0 筆。
- 測試後刪掉測試時多出來的列（背包、技能、任務、寵物、傭兵紀錄、`jobchange_level`），用備份還原 `char` 列（重新 dump 比對結果相同），`group_id` 改回 0。

## 7. 沒做的

| 項目 | 原因 |
| :-- | :-- |
| 郵件（RODEX：`0x0ac0` 開信箱、`0x0ac2` 清單、`0x09ea` 讀信、`0x0a08` 開始寫信、`0x0b97` 查收件人、`0x0a6e` 寄信、`0x09f5` 刪信等） | 封包查過了，但寫信、附件、收件人檢查的流程比較長，這次時間不夠，沒有開始寫。第四輪已補上，見 [mail-refine.md](mail-refine.md) |
| 新式精煉 UI（`ZC_REFINE_*`，roBrowser `Refine`） | 只做了舊的技能精煉清單（`0x0221`）。第四輪已補上，見 [mail-refine.md](mail-refine.md) |
| 生命體、傭兵的技能清單（SkillListMH） | 沒做。第四輪已補上，見 [companions.md](companions.md) |
| 寵物自動餵食、寵物進化、捕捉寵物（SlotMachine） | 沒做。第四輪已補上，見 [companions.md](companions.md)；拉霸動畫後來補上，見 [ui-partials.md](ui-partials.md) |
| 設定存檔、改快捷鍵（ShortCutOption）、聊天框設定 | 設定只在記憶體裡。設定存檔與改快捷鍵在第四輪補上，見 [char-manage.md](char-manage.md)；聊天框設定仍沒做 |
| 表情按鈕用表情圖 | 按鈕只寫指令文字（`/ho` 等），沒有畫表情圖 |
| 任務 NPC 導航、任務小幫手（QuestHelper） | 沒做 |
| §1 表中其他「未做」的元件 | 優先順序較低 |

## 8. 查過的資料

- roBrowserLegacy：
  - `src/UI/Components/Quest/QuestCommon.js`、`Quest/Quest.html`
  - `src/Engine/MapEngine/Quest.js`、`Pet.js`、`Homun.js`、`Mercenary.js`、`Item.js`、`Skill.js`、`Entity.js`
  - `src/UI/Components/PetInformations/PetInformations.js`、`HomunInformations/HomunInformations.js`、`MercenaryInformations/MercenaryInformations.js`、`SoundOption/`、`Emoticons/`
  - `src/Controls/ProcessCommand.js`、`src/Preferences/ShortCutControls.js`、`src/Preferences/Audio.js`、`src/DB/DBManager.js`
  - `src/Network/Packets/packets2025_len_main.js`
- rathena：
  - `src/map/clif.cpp`（`clif_hominfo`、`clif_item_refine_list`、`clif_item_repair_list`、`clif_refine`、`clif_upgrademessage` 等）
  - `src/map/clif_packetdb.hpp`、`src/map/packets.hpp`、`src/map/atcommand.cpp`（`makehomun`、`useskill`）、`src/map/homunculus.cpp`、`src/map/mercenary.cpp`（`mercenary_delete`）、`src/map/skill.cpp`（`skill_repairweapon`）
  - `db/re/quest_db.yml`、`db/re/item_db_usable.yml`、`db/re/skill_db.yml`
- Hercules：`src/map/packets_struct.h`（`PACKET_ZC_PROPERTY_HOMUN` 0x0BA4、`packet_quest_list_info`）

這次沒有用到網路資料。
