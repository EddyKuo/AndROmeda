# ro_client 對 roBrowserLegacy 的涵蓋盤點（coverage）

這份文件逐項對照 roBrowserLegacy 的介面元件和封包處理，記下 ro_client 做到哪裡，也記下這一輪補上的部分。協定版本以 PACKETVER 20260219 Main 為準（`docs/project/version-matrix.md`）。

狀態只有四種：

- **已實作**：附 ro_client 的檔案與行號。封包列寫的是 opcode 定義的位置，處理流程從那個識別字往下找。
- **部分**：有處理，但少了 roBrowser 有的某一塊，說明欄寫少了什麼。
- **未做**：rathena 會送（或會收），ro_client 沒有處理。
- **不適用**：rathena 在這個 PACKETVER 不送也不收，或是 roBrowser 專用的工具畫面。說明欄寫理由和出處。

## 1. 怎麼盤點的

- 元件：`upstream/roBrowserLegacy/src/UI/Components/` 底下 101 個資料夾，版本子資料夾（如 `BasicInfo/BasicInfoV3`）併在同一列。對照基準是 `docs/archive/ro-client-features/ui-windows.md` §1 的舊表，再用 `grep` 在 `ro_client/src/*.hpp` 找對應類別確認行號。
- 收到的封包：`upstream/roBrowserLegacy/src` 裡所有 `Network.hookPacket(PACKET.ZC|HC|AC…)`。除了 `src/Engine/MapEngine/*.js`、`CharEngine.js`、`LoginEngine.js`，`src/UI/Components/*`（如 `Refine.js`、`Reputation.js`）和 `src/DB/Bootstrap/DBLoadPlan.js` 裡的 hook 也算進來。共 570 個呼叫、563 種封包名稱。
- 送出的封包：所有 `new PACKET.CZ|CH|CA.…` 的位置，共 276 種。
- rathena 會不會送：用 MSVC 對 `upstream/rathena/src/map/clif.cpp`、`upstream/rathena/src/char/char.cpp`、`upstream/rathena/src/login/loginclif.cpp` 做 `cl /EP /DPACKETVER=20260219` 預處理，從結果找 `HEADER_*` 定義和 `WFIFOW`／`WBUFW` 寫入的 opcode，只算真的有被引用的。只出現在列舉值裡的數字不算（例如 0x0800 是 `EQP_COSTUME_HEAD_MID`）。
- 送出的封包對應哪個 rathena 處理函式：roBrowser 的 `src/Network/PacketVersions.js` 依日期給 opcode，和 rathena 的 shuffle 表（`upstream/rathena/src/map/clif_packetdb.hpp`、`clif_shuffle.hpp`）對不起來，所以改用處理函式的語意對應（例如 CZ.REQUEST_ACT2 對 `clif_parse_ActionRequest`），再看 ro_client 有沒有送那個函式在 20260219 的 opcode。對不上的幾筆手動修正，見 §4.2 的說明欄。
- 分析腳本和預處理結果放在暫存資料夾，沒有進 repo。

## 2. 統計

| 項目 | 總數 | 已實作 | 部分 | 未做 | 不適用 |
| :-- | --: | --: | --: | --: | --: |
| 介面元件 | 101 | 92 | 0 | 0 | 9 |
| 收到的封包（ZC／HC／AC） | 563 | 393 | 0 | 0 | 170 |
| 送出的封包（CZ／CH／CA） | 276 | 263 | 0 | 0 | 13 |

（2026-12-06 final-polish 之後逐列重新計數：HC_CHARLIST_NOTIFY、ZC_AID、ZC_NOTIFY_TIME、ZC_PET_ACT、CZ_PET_ACT 從「部分」改成「已實作」，見 [final-polish.md](../../archive/ro-client-features/final-polish.md)。）

（2026-12-06 fx-family：結婚／收養封包 ZC_REQ_COUPLE 0x01e2、ZC_COUPLENAME 0x01e6、ZC_CONGRATULATION 0x01ea、ZC_REQ_BABY 0x01f6、ZC_DIVORCE 0x0205、ZC_BABYMSG 0x0216，以及 CZ_JOIN_COUPLE 0x01e3、CZ_JOIN_BABY 0x01f7、CZ_REQ_JOIN_BABY 0x01f9 已實作，見 [fx-family.md](../../archive/ro-client-features/fx-family.md) §2。roBrowser 只在 `upstream/roBrowserLegacy/src/Network/PacketRegister.js` 登記這些封包，沒有 `hookPacket`，也沒有 `new PACKET.CZ`，所以不在上表的母體裡，總數不變。）

（2026-12-08 memorial：記憶迷宮封包 ZC_MEMORIALDUNGEON_SUBSCRIPTION_INFO 0x02cb、ZC_MEMORIALDUNGEON_SUBSCRIPTION_NOTIFY 0x02cc、ZC_MEMORIALDUNGEON_INFO 0x02cd、ZC_MEMORIALDUNGEON_NOTIFY 0x02ce，以及 CZ_MEMORIALDUNGEON_COMMAND 0x02cf 已實作，見 [memorial.md](memorial.md)。roBrowser 同樣只在 `upstream/roBrowserLegacy/src/Network/PacketRegister.js:409-412` 登記，沒有 `hookPacket`，`src/UI/Components/` 也沒有對應元件，所以不在上表的母體裡，總數不變。）

收到的封包裡「不適用」偏多，因為 roBrowser 一個名稱常對到好幾個舊版 opcode（例如 ZC.NOTIFY_EXP 和 ZC.NOTIFY_EXP2），rathena 在 20260219 只會送其中一個。

## 3. 介面元件（101 個）

| # | 元件 | 版本子資料夾 | 狀態 | ro_client 位置 | 說明／文件 |
| --: | :-- | :-- | :-- | :-- | :-- |
| 1 | Achievement |  | 已實作 | `ro_client/src/windows/achievement_window.hpp:19` | [ui-world-info.md](../../archive/ro-client-features/ui-world-info.md) |
| 2 | Announce |  | 已實作 | `ro_client/src/windows/partials_hud.hpp:26` `AnnounceBar` | [ui-partials.md](../../archive/ro-client-features/ui-partials.md) |
| 3 | Bank |  | 已實作 | `ro_client/src/windows/info_windows.hpp:21` `BankWindow` | [ui-world-info.md](../../archive/ro-client-features/ui-world-info.md) |
| 4 | BasicInfo | BasicInfoV0、V1、V3、V4、V5 | 已實作 | `ro_client/src/windows/status_window.hpp:40` `BasicInfo`、ui_polish.hpp:103 `BasicInfoMenu` | 只做一種版面；roBrowser 依 PACKETVER／設定選版本 |
| 5 | Captcha |  | 已實作 | `ro_client/src/windows/info_windows.hpp:117`、`139`、`151` | [ui-world-info.md](../../archive/ro-client-features/ui-world-info.md) |
| 6 | CardIllustration |  | 已實作 | `ro_client/src/app/main.cpp:1470` `cutin` | [ui-windows.md](../../archive/ro-client-features/ui-windows.md) §1 |
| 7 | CartDecoration |  | 已實作 | `ro_client/src/windows/cart_windows.hpp:34` | [ui-shop-enchant.md](../../archive/ro-client-features/ui-shop-enchant.md) |
| 8 | CartItems |  | 已實作 | `ro_client/src/app/main.cpp:4684` `cart_window` | 沿用 `InventoryWindow` |
| 9 | CashShop |  | 已實作 | `ro_client/src/windows/cash_shop_window.hpp:18` | [ui-shop-enchant.md](../../archive/ro-client-features/ui-shop-enchant.md) |
| 10 | CashShopIcon |  | 已實作 | `ro_client/src/windows/cash_shop_window.hpp:87` `ShopIcons` | [ui-partials.md](../../archive/ro-client-features/ui-partials.md) |
| 11 | ChangeCart |  | 已實作 | `ro_client/src/windows/cart_windows.hpp:16` | [ui-shop-enchant.md](../../archive/ro-client-features/ui-shop-enchant.md) |
| 12 | CharCreate | CharCreate、v2、v3、v4 | 已實作 | `ro_client/src/login/login_screen.cpp:1236` `create_panel`、:648 `make_char` | [login-screens.md](../../archive/ro-client-features/login-screens.md)、[char-manage.md](../../archive/ro-client-features/char-manage.md) |
| 13 | CharSelect | CharSelect、V2、V3、V4 | 已實作 | `ro_client/src/login/login_screen.cpp:1052` `char_panels` | [login-screens.md](../../archive/ro-client-features/login-screens.md) |
| 14 | ChatBox |  | 已實作 | `ro_client/src/ui/chat_box.hpp:17` |  |
| 15 | ChatBoxSettings |  | 已實作 | `ro_client/src/windows/misc_windows.hpp:166` `ChatSettingsWindow` | [ui-equip-misc.md](../../archive/ro-client-features/ui-equip-misc.md) |
| 16 | ChatRoom |  | 已實作 | `ro_client/src/app/main.cpp:4094` `room_window` |  |
| 17 | ChatRoomCreate |  | 已實作 | `ro_client/src/windows/social_windows.cpp:224` `submit_room`（視窗在 `social_windows.hpp:28`） | Alt+C／`/chat`；人數 20/12/8/4/2、公開／密碼；[social.md](../../archive/ro-client-features/social.md)。`/chatroom` 指令仍在 |
| 18 | CheckAttendance |  | 已實作 | `ro_client/src/windows/info_windows.hpp:44` | [ui-world-info.md](../../archive/ro-client-features/ui-world-info.md) |
| 19 | Clan |  | 已實作 | `ro_client/src/windows/info_windows.hpp:59` | [ui-world-info.md](../../archive/ro-client-features/ui-world-info.md) |
| 20 | ContextMenu |  | 已實作 | `ro_client/src/windows/social_windows.cpp:39` `open_unit_menu`、`:82` `open_party_menu` | 其他角色、自己的寵物、隊伍成員的右鍵選單；[social.md](../../archive/ro-client-features/social.md) |
| 21 | EffectViewer |  | 不適用 | — | roBrowser 的檢視工具，本專案對應 ro_studio |
| 22 | Emoticons |  | 已實作 | `ro_client/src/windows/settings_window.hpp:47` `EmotionMenu` | [ui-equip-misc.md](../../archive/ro-client-features/ui-equip-misc.md) |
| 23 | Enchant |  | 已實作 | `ro_client/src/windows/enchant_window.hpp:19` | [ui-shop-enchant.md](../../archive/ro-client-features/ui-shop-enchant.md) |
| 24 | EnchantGrade |  | 已實作 | `ro_client/src/windows/enchant_window.hpp:49` | [ui-shop-enchant.md](../../archive/ro-client-features/ui-shop-enchant.md) |
| 25 | EntityRoom |  | 已實作 | `ro_client/src/app/main.cpp:1475` `room_signs` | 聊天室招牌 |
| 26 | EntitySignboard |  | 已實作 | `ro_client/src/app/main.cpp:1195` `vend_signs` | 商店招牌 |
| 27 | Equipment | EquipmentV0～V4 | 已實作 | `ro_client/src/windows/equip_window.hpp:17` | 只做一種版面 |
| 28 | Error |  | 不適用 | — | ro_client 用 SDL 錯誤對話框 |
| 29 | Escape |  | 已實作 | `ro_client/src/windows/misc_windows.hpp:36` `EscapeMenu` | [ui-equip-misc.md](../../archive/ro-client-features/ui-equip-misc.md) |
| 30 | FPS |  | 已實作 | `ro_client/src/app/session_hud.hpp:14` | [session-hud.md](../../archive/ro-client-features/session-hud.md) |
| 31 | GrannyModelViewer |  | 不適用 | — | roBrowser 檢視工具 |
| 32 | GraphicsOption |  | 已實作 | `ro_client/src/render/graphics_option.hpp:72` `GraphicsOptionWindow`、`post_process.hpp:20` `PostProcess` | `/graphics` 開啟；基本、進階兩頁全部選項，[entity-fx.md](../../archive/ro-client-features/entity-fx.md) |
| 33 | GrfViewer | Icons | 不適用 | — | roBrowser 檢視工具 |
| 34 | Guild |  | 已實作 | `ro_client/src/windows/guild_window.hpp:59` |  |
| 35 | GuildCompanion |  | 已實作 | `ro_client/src/windows/cart_windows.hpp:69` | [ui-shop-enchant.md](../../archive/ro-client-features/ui-shop-enchant.md) |
| 36 | HomunInformations |  | 已實作 | `ro_client/src/windows/homun_window.hpp:13` | [companions.md](../../archive/ro-client-features/companions.md) |
| 37 | InputBox |  | 已實作 | `ro_client/src/ui/npc_dialog.hpp:16`、`equip_window.hpp:40` `AmountPrompt` |  |
| 38 | Intro | images | 不適用 | — | roBrowser 網頁版的啟動設定頁（選 GRF、伺服器） |
| 39 | Inventory | InventoryV0～V3 | 已實作 | `ro_client/src/windows/inventory_window.hpp:19` | 只做一種版面；擴充背包與「最愛」分頁見 [shops-inv.md](../../archive/ro-client-features/shops-inv.md) |
| 40 | ItemCompare |  | 已實作 | `ro_client/src/windows/misc_windows.hpp:97` | [ui-equip-misc.md](../../archive/ro-client-features/ui-equip-misc.md) |
| 41 | ItemInfo |  | 已實作 | `ro_client/src/windows/partials_ui.hpp:32` | [ui-partials.md](../../archive/ro-client-features/ui-partials.md)；製作者名稱見 `partials_ui.cpp:119`（[social.md](../../archive/ro-client-features/social.md)） |
| 42 | ItemObtain |  | 已實作 | `ro_client/src/windows/partials_hud.hpp:42` `ObtainBox` | [ui-partials.md](../../archive/ro-client-features/ui-partials.md) |
| 43 | ItemPreview |  | 已實作 | `ro_client/src/windows/misc_windows.hpp:118` | [ui-equip-misc.md](../../archive/ro-client-features/ui-equip-misc.md) |
| 44 | ItemReform |  | 已實作 | `ro_client/src/windows/enchant_window.hpp:73` | [ui-shop-enchant.md](../../archive/ro-client-features/ui-shop-enchant.md) |
| 45 | ItemSelection |  | 已實作 | `ro_client/src/windows/item_pick_window.hpp:15` | 道具清單選擇（ZC_ITEMLISTWIN_OPEN）在 `ro_client/src/windows/shops_inv_windows.cpp:375`，見 [shops-inv.md](../../archive/ro-client-features/shops-inv.md) |
| 46 | JoystickUI |  | 不適用 | — | 手把介面 |
| 47 | LaphineSys |  | 已實作 | `ro_client/src/windows/laphine_window.hpp:18` | [ui-shop-enchant.md](../../archive/ro-client-features/ui-shop-enchant.md) |
| 48 | LaphineUpg |  | 已實作 | `ro_client/src/windows/laphine_window.hpp:46` | [ui-shop-enchant.md](../../archive/ro-client-features/ui-shop-enchant.md) |
| 49 | Mail |  | 已實作 | `ro_client/src/windows/mail_window.hpp:26`、`58`、`75` | [mail-refine.md](../../archive/ro-client-features/mail-refine.md)；退件未做 |
| 50 | MakeArrowSelection |  | 已實作 | `ro_client/src/windows/misc_windows.hpp:183` `MakeSelectionWindow` | [ui-equip-misc.md](../../archive/ro-client-features/ui-equip-misc.md) |
| 51 | MakeItemSelection | ItemConvertSelection | 已實作 | `ro_client/src/windows/misc_windows.hpp:183`、`partials_ui.hpp:124` `ForgeWindow` | [ui-partials.md](../../archive/ro-client-features/ui-partials.md) |
| 52 | MakeReadBook |  | 已實作 | `ro_client/src/windows/misc_windows.hpp:202` `BookWindow` | [ui-equip-misc.md](../../archive/ro-client-features/ui-equip-misc.md) |
| 53 | MapName |  | 已實作 | `ro_client/src/windows/partials_hud.hpp:60` `MapNameBanner` | [ui-partials.md](../../archive/ro-client-features/ui-partials.md) |
| 54 | MercenaryInformations |  | 已實作 | `ro_client/src/windows/homun_window.hpp:38` | [companions.md](../../archive/ro-client-features/companions.md) |
| 55 | MiniMap | MiniMap、MiniMapV2 | 已實作 | `ro_client/src/ui/minimap.hpp:17` | BOSS 位置用紅色標記（entity-fx，`ro_client/src/app/main.cpp:1851`） |
| 56 | MobileUI |  | 不適用 | — | 手機介面 |
| 57 | ModelViewer |  | 不適用 | — | roBrowser 檢視工具 |
| 58 | Navigation |  | 已實作 | `ro_client/src/windows/world_map_window.hpp:55`、`navigation.hpp:21` | [ui-world-info.md](../../archive/ro-client-features/ui-world-info.md) |
| 59 | NpcBox |  | 已實作 | `ro_client/src/ui/npc_dialog.hpp:16` `NpcWindow` |  |
| 60 | NpcMenu |  | 已實作 | `ro_client/src/ui/npc_dialog.hpp:16` | 本輪也拿來顯示傳送點、自動施法選單 |
| 61 | NpcStore |  | 已實作 | `ro_client/src/windows/shop_window.hpp:17`、`shops_inv_windows.cpp:253` | 一般商店在 `shop_window`；NPC 市場、以物易物、點數商店見 [shops-inv.md](../../archive/ro-client-features/shops-inv.md) |
| 62 | PCGoldTimer |  | 已實作 | `ro_client/src/windows/info_windows.hpp:103` | [ui-world-info.md](../../archive/ro-client-features/ui-world-info.md) |
| 63 | PartyFriends | PartyFriendsV0、V1、PartyHelper、PartyMemberExternal | 已實作 | `ro_client/src/windows/party_window.hpp:31`、`friend_window.hpp:25`、`social_windows.cpp:189` PartyHelper、`:463` PartyMemberExternal | 隊長轉移、隊伍設定與浮動框見 [social.md](../../archive/ro-client-features/social.md) |
| 64 | PetEvolution |  | 已實作 | `ro_client/src/windows/companion_windows.hpp:66` | [companions.md](../../archive/ro-client-features/companions.md) |
| 65 | PetInformations |  | 已實作 | `ro_client/src/windows/pet_window.hpp:13` | 寵物表演（CZ_PET_ACT）見 [social.md](../../archive/ro-client-features/social.md) |
| 66 | PincodeWindow |  | 已實作 | `ro_client/src/login/pincode_pad.hpp:27` | [npc-bgm-pin.md](../../archive/ro-client-features/npc-bgm-pin.md) |
| 67 | PlayerViewEquip | PlayerViewEquipV0～V2 | 已實作 | `ro_client/src/windows/misc_windows.hpp:60` | [ui-equip-misc.md](../../archive/ro-client-features/ui-equip-misc.md) |
| 68 | PrivateAirship |  | 已實作 | `ro_client/src/windows/partials_ui.hpp:86` | [ui-partials.md](../../archive/ro-client-features/ui-partials.md) |
| 69 | PvPCount |  | 已實作 | `ro_client/src/windows/world_info_windows.cpp:499` | [ui-world-info.md](../../archive/ro-client-features/ui-world-info.md) |
| 70 | PvPTimer |  | 已實作 | `ro_client/src/windows/world_info_windows.cpp:499` | [ui-world-info.md](../../archive/ro-client-features/ui-world-info.md) |
| 71 | Quest | Quest、QuestV1 | 已實作 | `ro_client/src/windows/quest_window.hpp:36` |  |
| 72 | Refine |  | 已實作 | `ro_client/src/windows/refine_window.hpp:22` | [mail-refine.md](../../archive/ro-client-features/mail-refine.md) |
| 73 | RefineWeaponSelection |  | 已實作 | `ro_client/src/windows/item_pick_window.hpp:15` |  |
| 74 | Reputation |  | 已實作 | `ro_client/src/windows/info_windows.hpp:74` | [ui-world-info.md](../../archive/ro-client-features/ui-world-info.md) |
| 75 | Rodex |  | 已實作 | `ro_client/src/windows/mail_window.hpp:26` | [mail-refine.md](../../archive/ro-client-features/mail-refine.md) |
| 76 | Roulette |  | 已實作 | `ro_client/src/windows/cash_shop_window.hpp:68` | [ui-shop-enchant.md](../../archive/ro-client-features/ui-shop-enchant.md) |
| 77 | Sense |  | 已實作 | `ro_client/src/windows/info_windows.hpp:91` | [ui-world-info.md](../../archive/ro-client-features/ui-world-info.md) |
| 78 | ShortCut |  | 已實作 | `ro_client/src/ui/hotkey_bar.hpp:21` |  |
| 79 | ShortCutOption |  | 已實作 | `ro_client/src/ui/shortcut_window.hpp:19` | [char-manage.md](../../archive/ro-client-features/char-manage.md) |
| 80 | ShortCuts |  | 已實作 | `ro_client/src/ui/hotkey_bar.hpp:21` |  |
| 81 | SkillDescription |  | 已實作 | `ro_client/src/windows/misc_windows.hpp:145` | [ui-equip-misc.md](../../archive/ro-client-features/ui-equip-misc.md) |
| 82 | SkillList | SkillList、SkillListV2 | 已實作 | `ro_client/src/windows/skill_window.hpp:20` |  |
| 83 | SkillListMH |  | 已實作 | `ro_client/src/windows/companion_windows.hpp:29` | [companions.md](../../archive/ro-client-features/companions.md) |
| 84 | SkillTargetSelection |  | 已實作 | `ro_client/src/app/main.cpp:5199` `aiming` |  |
| 85 | SlotMachine |  | 已實作 | `ro_client/src/windows/partials_hud.hpp:85` | [ui-partials.md](../../archive/ro-client-features/ui-partials.md) |
| 86 | SoundOption |  | 已實作 | `ro_client/src/windows/settings_window.hpp:29` |  |
| 87 | StatusIcons |  | 已實作 | `ro_client/src/app/main.cpp:1989`、`9300` |  |
| 88 | Storage | StorageV0、V3 | 已實作 | `ro_client/src/app/main.cpp:4657` `storage_window` | 沿用 `InventoryWindow` |
| 89 | StrViewer |  | 不適用 | — | roBrowser 檢視工具 |
| 90 | SwitchEquip |  | 已實作 | `ro_client/src/windows/misc_windows.hpp:81` | [ui-equip-misc.md](../../archive/ro-client-features/ui-equip-misc.md) |
| 91 | Trade |  | 已實作 | `ro_client/src/windows/trade_window.hpp:17` |  |
| 92 | Vending | VendingModelMessage | 已實作 | `ro_client/src/app/main.cpp:1201` `vend_open`、shop_window.hpp:17 |  |
| 93 | VendingReport |  | 已實作 | `ro_client/src/windows/cart_windows.hpp:49` | [ui-shop-enchant.md](../../archive/ro-client-features/ui-shop-enchant.md) |
| 94 | VendingShop |  | 已實作 | `ro_client/src/windows/shop_window.hpp:17` |  |
| 95 | WhisperBox |  | 已實作 | `ro_client/src/windows/partials_ui.hpp:67` | [ui-partials.md](../../archive/ro-client-features/ui-partials.md)；本輪補 `/ex`、`/in` 拒收設定 |
| 96 | WinList |  | 已實作 | `ro_client/src/login/login_screen.cpp:1014` `server_panel` | [login-screens.md](../../archive/ro-client-features/login-screens.md) |
| 97 | WinLogin | WinLogin、V2、V3 | 已實作 | `ro_client/src/login/login_screen.cpp:987` `login_panel` | [login-screens.md](../../archive/ro-client-features/login-screens.md) |
| 98 | WinPopup |  | 已實作 | `ro_client/src/ui/notice_window.hpp:15` |  |
| 99 | WinPrompt |  | 已實作 | `ro_client/src/windows/partials_ui.hpp:103` `PromptWindow` | [ui-partials.md](../../archive/ro-client-features/ui-partials.md) |
| 100 | WinStats | WinStats、V1、V2 | 已實作 | `ro_client/src/windows/status_window.hpp:54` |  |
| 101 | WorldMap |  | 已實作 | `ro_client/src/windows/world_map_window.hpp:21` | [ui-world-info.md](../../archive/ro-client-features/ui-world-info.md) |

## 4. 封包

### 4.1 收到的封包（ZC／HC／AC，563 種）

依 roBrowser 檔案排序。opcode 欄：已實作寫 ro_client 處理的 opcode；未做寫 rathena 20260219 實際送的 opcode；不適用寫 roBrowser 登記的 opcode。

| # | 封包 | roBrowser 位置 | opcode | 狀態 | ro_client 位置／理由 |
| --: | :-- | :-- | :-- | :-- | :-- |
| 1 | ZC.ACK_REQNAME_BYGID | `upstream/roBrowserLegacy/src/DB/Bootstrap/DBLoadPlan.js:464` | 0x0194 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 2 | ZC.ACK_REQNAME_BYGID2 | `upstream/roBrowserLegacy/src/DB/Bootstrap/DBLoadPlan.js:465` | 0x0af7 | 已實作 | `ro_client/src/windows/social_data.hpp:59`；ItemInfo 製作者名稱 |
| 3 | HC.ACCEPT_ENTER_NEO_UNION | `upstream/roBrowserLegacy/src/Engine/CharEngine.js:107` | 0x006b | 已實作 | `ro_core/include/ro/protocol.hpp:33` |
| 4 | HC.REFUSE_ENTER | `upstream/roBrowserLegacy/src/Engine/CharEngine.js:108` | 0x006c | 已實作 | `ro_core/include/ro/protocol.hpp:34` |
| 5 | HC.REFUSE_SELECTCHAR | `upstream/roBrowserLegacy/src/Engine/CharEngine.js:109` | 0x02ca | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 6 | HC.ACCEPT_MAKECHAR_NEO_UNION | `upstream/roBrowserLegacy/src/Engine/CharEngine.js:110` | 0x006d | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 7 | HC.ACCEPT_MAKECHAR | `upstream/roBrowserLegacy/src/Engine/CharEngine.js:111` | 0x0b6f | 已實作 | `ro_core/include/ro/char_select.hpp:23` |
| 8 | HC.REFUSE_MAKECHAR | `upstream/roBrowserLegacy/src/Engine/CharEngine.js:112` | 0x006e | 已實作 | `ro_core/include/ro/char_select.hpp:24` |
| 9 | HC.ACCEPT_DELETECHAR | `upstream/roBrowserLegacy/src/Engine/CharEngine.js:113` | 0x006f | 不適用 | 回應舊的 CH_DELETE_CHAR；ro_client 走 CH_DELETE_CHAR3 預約刪除（`upstream/rathena/src/char/char_clif.cpp`） |
| 10 | HC.DELETE_CHAR3 | `upstream/roBrowserLegacy/src/Engine/CharEngine.js:114` | 0x082a | 已實作 | `ro_core/include/ro/char_select.hpp:28` |
| 11 | HC.REFUSE_DELETECHAR | `upstream/roBrowserLegacy/src/Engine/CharEngine.js:115` | 0x0070 | 不適用 | 回應舊的 CH_DELETE_CHAR；ro_client 走 CH_DELETE_CHAR3 預約刪除（`upstream/rathena/src/char/char_clif.cpp`） |
| 12 | HC.NOTIFY_ZONESVR | `upstream/roBrowserLegacy/src/Engine/CharEngine.js:116` | 0x0ac5 | 已實作 | `ro_core/include/ro/protocol.hpp:39`（以 0x0ac5 涵蓋） |
| 13 | HC.NOTIFY_ZONESVR2 | `upstream/roBrowserLegacy/src/Engine/CharEngine.js:117` | 0x0ac5 | 已實作 | `ro_core/include/ro/protocol.hpp:39` |
| 14 | HC.ACCEPT_ENTER_NEO_UNION_HEADER | `upstream/roBrowserLegacy/src/Engine/CharEngine.js:118` | 0x082d | 已實作 | `ro_core/include/ro/protocol.hpp:32` |
| 15 | HC.ACCEPT_ENTER_NEO_UNION_LIST | `upstream/roBrowserLegacy/src/Engine/CharEngine.js:119` | 0x099d | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 16 | HC.ACCEPT_ENTER_NEO_UNION_LIST2 | `upstream/roBrowserLegacy/src/Engine/CharEngine.js:120` | 0x0b72 | 不適用 | 0x0b72 只回應 CH_CHARLIST_REQ（0x09a1），ro_client 不送這個請求（推論，`upstream/rathena/src/char/char_clif.cpp`） |
| 17 | HC.NOTIFY_ACCESSIBLE_MAPNAME | `upstream/roBrowserLegacy/src/Engine/CharEngine.js:121` | 0x0840 | 已實作 | `ro_core/include/ro/protocol.hpp:40` |
| 18 | HC.SECOND_PASSWD_LOGIN | `upstream/roBrowserLegacy/src/Engine/CharEngine.js:122` | 0x08b9 | 已實作 | `ro_core/include/ro/protocol.hpp:37` |
| 19 | HC.DELETE_CHAR3_RESERVED | `upstream/roBrowserLegacy/src/Engine/CharEngine.js:123` | 0x0828 | 已實作 | `ro_core/include/ro/char_select.hpp:26` |
| 20 | HC.CHARLIST_NOTIFY | `upstream/roBrowserLegacy/src/Engine/CharEngine.js:124` | 0x09a0 | 已實作 | `ro_core/src/char_select.cpp:271`；照 `CharEngine.js` onCharListNotify 送 max(TotalCnt, 1) 次 CH_CHARLIST_REQ 0x09a1，回來的 HC_ACK_CHARINFO_PER_PAGE 0x0b72 依欄位號合併（`ro_core/src/char_list_pages.cpp`），見 [final-polish.md](../../archive/ro-client-features/final-polish.md) |
| 21 | AC.ACCEPT_LOGIN | `upstream/roBrowserLegacy/src/Engine/LoginEngine.js:175` | 0x0ac4 | 已實作 | `ro_core/include/ro/protocol.hpp:28`（以 0x0ac4 涵蓋） |
| 22 | AC.ACCEPT_LOGIN3 | `upstream/roBrowserLegacy/src/Engine/LoginEngine.js:177` | 0x0ac4 | 已實作 | `ro_core/include/ro/protocol.hpp:28` |
| 23 | AC.REFUSE_LOGIN | `upstream/roBrowserLegacy/src/Engine/LoginEngine.js:181` | 0x006a | 已實作 | `ro_core/include/ro/protocol.hpp:44` |
| 24 | AC.REFUSE_LOGIN_R2 | `upstream/roBrowserLegacy/src/Engine/LoginEngine.js:182` | 0x083e | 已實作 | `ro_core/include/ro/protocol.hpp:29` |
| 25 | AC.REFUSE_LOGIN3 | `upstream/roBrowserLegacy/src/Engine/LoginEngine.js:183` | 0x09a5 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 26 | AC.REFUSE_LOGIN_EX | `upstream/roBrowserLegacy/src/Engine/LoginEngine.js:184` | 0x0b02 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 27 | AC.REFUSE_LOGIN_USA | `upstream/roBrowserLegacy/src/Engine/LoginEngine.js:187` | 0x0ae0 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 28 | AC.LOGIN_TAREN_REFUSE | `upstream/roBrowserLegacy/src/Engine/LoginEngine.js:190` | 0x0aca | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 29 | AC.LOGIN_TAREN_REFUSE2 | `upstream/roBrowserLegacy/src/Engine/LoginEngine.js:191` | 0x0acd | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 30 | SC.NOTIFY_BAN | `upstream/roBrowserLegacy/src/Engine/LoginEngine.js:194` | 0x0081 | 已實作 | `ro_core/include/ro/protocol.hpp:30` |
| 31 | ZC.AID | `upstream/roBrowserLegacy/src/Engine/MapEngine.js:258` | 0x0283 | 已實作 | `ro_client/src/app/main.cpp:1952`；照 `MapEngine.js` onReceiveAccountID 記下 AID（`Session.AID`），見 [final-polish.md](../../archive/ro-client-features/final-polish.md) |
| 32 | ZC.ACCEPT_ENTER | `upstream/roBrowserLegacy/src/Engine/MapEngine.js:259` | 0x02eb | 已實作 | `ro_core/include/ro/protocol.hpp:45`（以 0x02eb 涵蓋） |
| 33 | ZC.ACCEPT_ENTER2 | `upstream/roBrowserLegacy/src/Engine/MapEngine.js:260` | 0x02eb | 已實作 | `ro_core/include/ro/protocol.hpp:45` |
| 34 | ZC.ACCEPT_ENTER3 | `upstream/roBrowserLegacy/src/Engine/MapEngine.js:261` | 0x0a18 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 35 | ZC.NPCACK_MAPMOVE | `upstream/roBrowserLegacy/src/Engine/MapEngine.js:262` | 0x0091 | 已實作 | `ro_core/include/ro/protocol.hpp:46` |
| 36 | ZC.NPCACK_SERVERMOVE | `upstream/roBrowserLegacy/src/Engine/MapEngine.js:263` | 0x0092 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 37 | ZC.NPCACK_SERVERMOVE2 | `upstream/roBrowserLegacy/src/Engine/MapEngine.js:264` | 0x0ac7 | 不適用 | 只在換 map-server 時送；測試環境只有一台 map-server（推論） |
| 38 | ZC.ACCEPT_QUIT | `upstream/roBrowserLegacy/src/Engine/MapEngine.js:265` | 0x0083 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 39 | ZC.REFUSE_QUIT | `upstream/roBrowserLegacy/src/Engine/MapEngine.js:266` | 0x0084 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 40 | ZC.RESTART_ACK | `upstream/roBrowserLegacy/src/Engine/MapEngine.js:267` | 0x00b3 | 已實作 | `ro_client/src/windows/equip_misc_data.hpp:36` |
| 41 | ZC.ACK_REQ_DISCONNECT | `upstream/roBrowserLegacy/src/Engine/MapEngine.js:268` | 0x018b | 已實作 | `ro_client/src/windows/equip_misc_data.hpp:38` |
| 42 | ZC.NOTIFY_TIME | `upstream/roBrowserLegacy/src/Engine/MapEngine.js:269` | 0x007f | 已實作 | `ro_client/src/app/main.cpp:1958`、`server_clock.hpp:10`；照 `MapEngine.js` onPong 算伺服器時間，走路起點照 `EntityWalk.js` computeWalkStartTick 往前推，見 [final-polish.md](../../archive/ro-client-features/final-polish.md) |
| 43 | ZC.PING_LIVE | `upstream/roBrowserLegacy/src/Engine/MapEngine.js:270` | 0x0b1d | 已實作 | `ro_client/src/windows/coverage_extras.hpp:47` |
| 44 | ZC.CONFIG_NOTIFY | `upstream/roBrowserLegacy/src/Engine/MapEngine.js:271` | 0x02da | 已實作 | `ro_client/src/windows/equip_misc_data.hpp:43` |
| 45 | ZC.CONFIG_NOTIFY2 | `upstream/roBrowserLegacy/src/Engine/MapEngine.js:272` | 0x0a95 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 46 | ZC.CONFIG_NOTIFY3 | `upstream/roBrowserLegacy/src/Engine/MapEngine.js:273` | 0x0aa8 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 47 | ZC.CONFIG_NOTIFY4 | `upstream/roBrowserLegacy/src/Engine/MapEngine.js:274` | 0x0adc | 已實作 | `ro_client/src/windows/companion_data.hpp:32` |
| 48 | ZC.CONFIG | `upstream/roBrowserLegacy/src/Engine/MapEngine.js:275` | 0x02d9 | 已實作 | `ro_client/src/windows/companion_data.hpp:32` |
| 49 | ZC.REFUSE_ENTER | `upstream/roBrowserLegacy/src/Engine/MapEngine.js:276` | 0x006a | 已實作 | `ro_core/include/ro/protocol.hpp:44`（以 0x006a 涵蓋） |
| 50 | ZC.REASSEMBLY_AUTH01～42 | `upstream/roBrowserLegacy/src/Engine/MapEngine.js:286` |  | 不適用 | 封包重組驗證（推論：給 Gepard 類防護用）；rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 51 | ZC.ALL_ACH_LIST | `upstream/roBrowserLegacy/src/Engine/MapEngine/Achievement.js:113` | 0x0a23 | 已實作 | `ro_client/src/windows/world_info_data.hpp:31` |
| 52 | ZC.ACH_UPDATE | `upstream/roBrowserLegacy/src/Engine/MapEngine/Achievement.js:114` | 0x0a24 | 已實作 | `ro_client/src/windows/world_info_data.hpp:31` |
| 53 | ZC.REQ_ACH_REWARD_ACK | `upstream/roBrowserLegacy/src/Engine/MapEngine/Achievement.js:115` | 0x0a26 | 已實作 | `ro_client/src/windows/world_info_data.hpp:31` |
| 54 | ZC.ACK_OPEN_BANKING | `upstream/roBrowserLegacy/src/Engine/MapEngine/Bank.js:18` | 0x09b7 | 已實作 | `ro_client/src/windows/world_info_data.hpp:33` |
| 55 | ZC.BANKING_CHECK | `upstream/roBrowserLegacy/src/Engine/MapEngine/Bank.js:19` | 0x09a6 | 已實作 | `ro_client/src/windows/world_info_data.hpp:34` |
| 56 | ZC.ACK_BANKING_DEPOSIT | `upstream/roBrowserLegacy/src/Engine/MapEngine/Bank.js:20` | 0x09a8 | 已實作 | `ro_client/src/windows/world_info_data.hpp:35` |
| 57 | ZC.ACK_BANKING_WITHDRAW | `upstream/roBrowserLegacy/src/Engine/MapEngine/Bank.js:21` | 0x09aa | 已實作 | `ro_client/src/windows/world_info_data.hpp:36` |
| 58 | ZC.ACK_CLOSE_BANKING | `upstream/roBrowserLegacy/src/Engine/MapEngine/Bank.js:22` | 0x09b9 | 已實作 | `ro_client/src/windows/world_info_data.hpp:34` |
| 59 | ZC.ACK_UPLOAD_MACRO_DETECTOR | `upstream/roBrowserLegacy/src/Engine/MapEngine/Captcha.js:356` | 0x0a53 | 已實作 | `ro_client/src/windows/world_info_data.hpp:53` |
| 60 | ZC.COMPLETE_UPLOAD_MACRO_DETECTOR_CAPTCHA | `upstream/roBrowserLegacy/src/Engine/MapEngine/Captcha.js:357` | 0x0a55 | 已實作 | `ro_client/src/windows/world_info_data.hpp:54` |
| 61 | ZC.ACK_APPLY_MACRO_DETECTOR | `upstream/roBrowserLegacy/src/Engine/MapEngine/Captcha.js:358` | 0x0a57 | 已實作 | `ro_client/src/windows/world_info_data.hpp:55` |
| 62 | ZC.APPLY_MACRO_DETECTOR | `upstream/roBrowserLegacy/src/Engine/MapEngine/Captcha.js:359` | 0x0a58 | 已實作 | `ro_client/src/windows/world_info_data.hpp:55` |
| 63 | ZC.APPLY_MACRO_DETECTOR_CAPTCHA | `upstream/roBrowserLegacy/src/Engine/MapEngine/Captcha.js:360` | 0x0a59 | 已實作 | `ro_client/src/windows/world_info_data.hpp:56` |
| 64 | ZC.REQ_ANSWER_MACRO_DETECTOR | `upstream/roBrowserLegacy/src/Engine/MapEngine/Captcha.js:361` | 0x0a5b | 已實作 | `ro_client/src/windows/world_info_data.hpp:57` |
| 65 | ZC.CLOSE_MACRO_DETECTOR | `upstream/roBrowserLegacy/src/Engine/MapEngine/Captcha.js:362` | 0x0a5d | 已實作 | `ro_client/src/windows/world_info_data.hpp:57` |
| 66 | ZC.ACK_PREVIEW_MACRO_DETECTOR | `upstream/roBrowserLegacy/src/Engine/MapEngine/Captcha.js:363` | 0x0a6a | 已實作 | `ro_client/src/windows/world_info_data.hpp:58` |
| 67 | ZC.PREVIEW_MACRO_DETECTOR_CAPTCHA | `upstream/roBrowserLegacy/src/Engine/MapEngine/Captcha.js:364` | 0x0a6b | 已實作 | `ro_client/src/windows/world_info_data.hpp:59` |
| 68 | ZC.ACK_PLAYER_AID_IN_RANGE | `upstream/roBrowserLegacy/src/Engine/MapEngine/Captcha.js:365` | 0x0a6d | 已實作 | `ro_client/src/windows/world_info_data.hpp:60` |
| 69 | ZC.SE_CASHSHOP_OPEN | `upstream/roBrowserLegacy/src/Engine/MapEngine/CashShop.js:36` | 0x0b6e | 已實作 | `ro_client/src/windows/shop_enchant_data.hpp:37` |
| 70 | ZC.SE_CASHSHOP_OPEN2 | `upstream/roBrowserLegacy/src/Engine/MapEngine/CashShop.js:37` | 0x0a2b | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 71 | ZC.SE_CASHSHOP_OPEN3 | `upstream/roBrowserLegacy/src/Engine/MapEngine/CashShop.js:38` | 0x0845 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 72 | ZC.ACK_SCHEDULER_CASHITEM | `upstream/roBrowserLegacy/src/Engine/MapEngine/CashShop.js:39` | 0x08ca | 已實作 | `ro_client/src/windows/shop_enchant_data.hpp:40` |
| 73 | ZC.SE_PC_BUY_CASHITEM_RESULT | `upstream/roBrowserLegacy/src/Engine/MapEngine/CashShop.js:40` | 0x0849 | 已實作 | `ro_client/src/windows/shop_enchant_data.hpp:42` |
| 74 | ZC.ACK_CREATE_CHATROOM | `upstream/roBrowserLegacy/src/Engine/MapEngine/ChatRoom.js:264` | 0x00d6 | 已實作 | `ro_core/include/ro/protocol.hpp:234` |
| 75 | ZC.ROOM_NEWENTRY | `upstream/roBrowserLegacy/src/Engine/MapEngine/ChatRoom.js:265`（另 1 處） | 0x00d7 | 已實作 | `ro_core/include/ro/protocol.hpp:235` |
| 76 | ZC.CHANGE_CHATROOM | `upstream/roBrowserLegacy/src/Engine/MapEngine/ChatRoom.js:266` | 0x00df | 已實作 | `ro_core/include/ro/protocol.hpp:241` |
| 77 | ZC.DESTROY_ROOM | `upstream/roBrowserLegacy/src/Engine/MapEngine/ChatRoom.js:267`（另 1 處） | 0x00d8 | 已實作 | `ro_core/include/ro/protocol.hpp:236` |
| 78 | ZC.ENTER_ROOM | `upstream/roBrowserLegacy/src/Engine/MapEngine/ChatRoom.js:268` | 0x00db | 已實作 | `ro_core/include/ro/protocol.hpp:238` |
| 79 | ZC.MEMBER_NEWENTRY | `upstream/roBrowserLegacy/src/Engine/MapEngine/ChatRoom.js:269` | 0x00dc | 已實作 | `ro_core/include/ro/protocol.hpp:239` |
| 80 | ZC.ROLE_CHANGE | `upstream/roBrowserLegacy/src/Engine/MapEngine/ChatRoom.js:270` | 0x00e1 | 已實作 | `ro_core/include/ro/protocol.hpp:242` |
| 81 | ZC.MEMBER_EXIT | `upstream/roBrowserLegacy/src/Engine/MapEngine/ChatRoom.js:271` | 0x00dd | 已實作 | `ro_core/include/ro/protocol.hpp:240` |
| 82 | ZC.REFUSE_ENTER_ROOM | `upstream/roBrowserLegacy/src/Engine/MapEngine/ChatRoom.js:272` | 0x00da | 已實作 | `ro_core/include/ro/protocol.hpp:237` |
| 83 | ZC.CLANINFO | `upstream/roBrowserLegacy/src/Engine/MapEngine/Clan.js:107` | 0x098a | 已實作 | `ro_client/src/windows/world_info_data.hpp:40` |
| 84 | ZC.NOTIFY_CLAN_CONNECTINFO | `upstream/roBrowserLegacy/src/Engine/MapEngine/Clan.js:108` | 0x0988 | 已實作 | `ro_client/src/windows/world_info_data.hpp:40` |
| 85 | ZC.ACK_CLAN_LEAVE | `upstream/roBrowserLegacy/src/Engine/MapEngine/Clan.js:109` | 0x0989 | 已實作 | `ro_client/src/windows/world_info_data.hpp:40` |
| 86 | ZC.NOTIFY_CLAN_CHAT | `upstream/roBrowserLegacy/src/Engine/MapEngine/Clan.js:110` | 0x098e | 已實作 | `ro_client/src/windows/world_info_data.hpp:41` |
| 87 | ZC.NOTIFY_STANDENTRY | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:2983` | 0x0078 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 88 | ZC.NOTIFY_NEWENTRY | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:2984` | 0x0079 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 89 | ZC.NOTIFY_ACTENTRY | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:2985` | 0x007a | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 90 | ZC.NOTIFY_MOVEENTRY | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:2986` | 0x007b | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 91 | ZC.NOTIFY_STANDENTRY_NPC | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:2987` | 0x007c | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 92 | ZC.NOTIFY_STANDENTRY2 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:2988` | 0x01d8 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 93 | ZC.NOTIFY_NEWENTRY2 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:2989` | 0x01d9 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 94 | ZC.NOTIFY_MOVEENTRY2 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:2990` | 0x01da | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 95 | ZC.NOTIFY_STANDENTRY3 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:2991` | 0x022a | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 96 | ZC.NOTIFY_NEWENTRY3 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:2992` | 0x022b | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 97 | ZC.NOTIFY_MOVEENTRY3 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:2993` | 0x022c | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 98 | ZC.NOTIFY_STANDENTRY4 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:2994` | 0x02ee | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 99 | ZC.NOTIFY_NEWENTRY4 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:2995` | 0x02ed | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 100 | ZC.NOTIFY_MOVEENTRY4 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:2996` | 0x02ec | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 101 | ZC.NOTIFY_STANDENTRY5 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:2997` | 0x07f9 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 102 | ZC.NOTIFY_NEWENTRY5 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:2998` | 0x07f8 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 103 | ZC.NOTIFY_MOVEENTRY5 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:2999` | 0x07f7 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 104 | ZC.NOTIFY_STANDENTRY6 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:3000` | 0x0858 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 105 | ZC.NOTIFY_NEWENTRY6 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:3001` | 0x0857 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 106 | ZC.NOTIFY_MOVEENTRY6 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:3002` | 0x0856 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 107 | ZC.NOTIFY_NEWENTRY7 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:3003` | 0x090f | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 108 | ZC.NOTIFY_MOVEENTRY8 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:3004` | 0x0914 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 109 | ZC.NOTIFY_STANDENTRY9 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:3005` | 0x0915 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 110 | ZC.NOTIFY_MOVEENTRY10 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:3006` | 0x09db | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 111 | ZC.NOTIFY_NEWENTRY10 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:3007` | 0x09dc | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 112 | ZC.NOTIFY_STANDENTRY10 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:3008` | 0x09dd | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 113 | ZC.NOTIFY_NEWENTRY11 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:3009` | 0x09fe | 已實作 | `ro_core/include/ro/protocol.hpp:59` |
| 114 | ZC.NOTIFY_MOVEENTRY11 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:3010` | 0x09fd | 已實作 | `ro_core/include/ro/protocol.hpp:60` |
| 115 | ZC.NOTIFY_STANDENTRY11 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:3011` | 0x09ff | 已實作 | `ro_core/include/ro/protocol.hpp:58` |
| 116 | ZC.STORE_ASSISTANT_ENTRY | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:3012` | 0x0a89 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 117 | ZC.STORE_ASSISTANT_ENTRY_V2 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:3013` | 0x0b05 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 118 | ZC.NOTIFY_VANISH | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:3014` | 0x0080 | 已實作 | `ro_core/include/ro/protocol.hpp:55` |
| 119 | ZC.STORE_ASSISTANT_DISAPPEAR | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:3015` | 0x0a8a | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 120 | ZC.NOTIFY_MOVE | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:3016` | 0x0086 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 121 | ZC.STOPMOVE | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:3017` | 0x0088 | 已實作 | `ro_core/include/ro/protocol.hpp:54` |
| 122 | ZC.NOTIFY_ACT | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:3018` | 0x08c8 | 已實作 | `ro_core/include/ro/protocol.hpp:66`（以 0x08c8 涵蓋） |
| 123 | ZC.NOTIFY_ACT2 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:3019` | 0x02e1 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 124 | ZC.NOTIFY_ACT3 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:3020` | 0x08c8 | 已實作 | `ro_core/include/ro/protocol.hpp:66` |
| 125 | ZC.NOTIFY_ACT_POSITION | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:3021` | 0x008b | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 126 | ZC.NOTIFY_CHAT | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:3022` | 0x008d | 已實作 | `ro_core/include/ro/protocol.hpp:123` |
| 127 | ZC.SHOWSCRIPT | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:3023` | 0x08b3 | 已實作 | `ro_client/src/effects/entity_fx.hpp:35` `zc_showscript`；改寫成 ZC_NOTIFY_CHAT 走頭頂文字，[entity-fx.md](../../archive/ro-client-features/entity-fx.md) |
| 128 | ZC.NPC_CHAT | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:3024` | 0x02c1 | 已實作 | `ro_core/include/ro/protocol.hpp:130` |
| 129 | ZC.ACK_REQNAME | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:3025` | 0x0095 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 130 | ZC.ACK_REQNAMEALL | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:3026` | 0x0195 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 131 | ZC.ACK_REQNAMEALL2 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:3027` | 0x0a30 | 已實作 | `ro_core/include/ro/protocol.hpp:312` |
| 132 | ZC.ACK_REQNAMEALL3 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:3028` | 0x0adf | 已實作 | `ro_client/src/effects/entity_fx.hpp:38` `zc_ack_reqnameall_npc`；更新頭上名字，[entity-fx.md](../../archive/ro-client-features/entity-fx.md) |
| 133 | ZC.CHANGE_DIRECTION | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:3029` | 0x009c | 已實作 | `ro_core/include/ro/protocol.hpp:56` |
| 134 | ZC.SPRITE_CHANGE | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:3030` | 0x01d7 | 已實作 | `ro_core/include/ro/protocol.hpp:156`（以 0x01d7 涵蓋） |
| 135 | ZC.SPRITE_CHANGE2 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:3031` | 0x01d7 | 已實作 | `ro_core/include/ro/protocol.hpp:156` |
| 136 | ZC.NPCSPRITE_CHANGE | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:3032` | 0x01b0 | 已實作 | `ro_client/src/effects/entity_fx.hpp:35` `zc_npcsprite_change`；改寫成 ZC_SPRITE_CHANGE2 type 0；實機沒觸發到，只有單元測試，[entity-fx.md](../../archive/ro-client-features/entity-fx.md) |
| 137 | ZC.USE_SKILL | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:3033` | 0x09cb | 已實作 | `ro_core/include/ro/protocol.hpp:115`（以 0x09cb 涵蓋） |
| 138 | ZC.USE_SKILL2 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:3034` | 0x09cb | 已實作 | `ro_core/include/ro/protocol.hpp:115` |
| 139 | ZC.NOTIFY_SKILL | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:3035` | 0x01de | 已實作 | `ro_core/include/ro/protocol.hpp:114`（以 0x01de 涵蓋） |
| 140 | ZC.NOTIFY_SKILL2 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:3036` | 0x01de | 已實作 | `ro_core/include/ro/protocol.hpp:114` |
| 141 | ZC.NOTIFY_SKILL_POSITION | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:3037` | 0x0115 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 142 | ZC.USESKILL_ACK | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:3038` | 0x0b1a | 已實作 | `ro_core/include/ro/protocol.hpp:113`（以 0x0b1a 涵蓋） |
| 143 | ZC.USESKILL_ACK2 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:3039` | 0x07fb | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 144 | ZC.USESKILL_ACK3 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:3040` | 0x0b1a | 已實作 | `ro_core/include/ro/protocol.hpp:113` |
| 145 | ZC.STATE_CHANGE | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:3041` | 0x0119 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 146 | ZC.STATE_CHANGE3 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:3042` | 0x0229 | 已實作 | `ro_client/src/app/main.cpp:1971` |
| 147 | ZC.MSG_STATE_CHANGE | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:3043` | 0x0196 | 已實作 | `ro_core/include/ro/protocol.hpp:309` |
| 148 | ZC.MSG_STATE_CHANGE2 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:3044` | 0x0983 | 已實作 | `ro_core/include/ro/protocol.hpp:310`（以 0x0983 涵蓋） |
| 149 | ZC.MSG_STATE_CHANGE3 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:3045` | 0x08ff | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 150 | ZC.MSG_STATE_CHANGE4 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:3046` | 0x0983 | 已實作 | `ro_core/include/ro/protocol.hpp:310` |
| 151 | ZC.MSG_STATE_CHANGE5 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:3047` | 0x0984 | 已實作 | `ro_core/include/ro/protocol.hpp:311` |
| 152 | ZC.STORE_ENTRY | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:3048` | 0x0131 | 已實作 | `ro_core/include/ro/protocol.hpp:266` |
| 153 | ZC.DISAPPEAR_ENTRY | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:3049` | 0x0132 | 已實作 | `ro_core/include/ro/protocol.hpp:267` |
| 154 | ZC.BUYING_STORE_ENTRY | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:3050` | 0x0814 | 已實作 | `ro_core/include/ro/protocol.hpp:290` |
| 155 | ZC.DISAPPEAR_BUYING_STORE_ENTRY | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:3051` | 0x0816 | 已實作 | `ro_core/include/ro/protocol.hpp:292` |
| 156 | ZC.SKILL_ENTRY | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:3054` | 0x011f | 不適用 | `upstream/rathena/src/map/clif.cpp` 技能地面單位的封包頭固定是 0x09ca（ZC_SKILL_ENTRY5，已處理） |
| 157 | ZC.SKILL_ENTRY2 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:3055` | 0x01c9 | 已實作 | `ro_client/src/effects/entity_fx.hpp:36` `zc_skill_entry2`；改寫成 ZC_SKILL_ENTRY5，[entity-fx.md](../../archive/ro-client-features/entity-fx.md) |
| 158 | ZC.SKILL_ENTRY3 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:3056` | 0x08c7 | 不適用 | 技能地面單位的封包頭固定是 0x09ca（`upstream/rathena/src/map/clif.cpp`） |
| 159 | ZC.SKILL_ENTRY4 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:3057` | 0x099f | 不適用 | 技能地面單位的封包頭固定是 0x09ca（`upstream/rathena/src/map/clif.cpp`） |
| 160 | ZC.SKILL_ENTRY5 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:3058` | 0x09ca | 已實作 | `ro_core/include/ro/protocol.hpp:343` |
| 161 | ZC.SKILL_DISAPPEAR | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:3059` | 0x0120 | 已實作 | `ro_core/include/ro/protocol.hpp:344` |
| 162 | ZC.DISPEL | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:3060` | 0x01b9 | 已實作 | `ro_core/include/ro/protocol.hpp:118` |
| 163 | ZC.HIGHJUMP | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:3061` | 0x01ff | 已實作 | `ro_client/src/effects/entity_fx.hpp:35` `zc_highjump`；改寫成 ZC_STOPMOVE，[entity-fx.md](../../archive/ro-client-features/entity-fx.md) |
| 164 | ZC.FASTMOVE | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:3062` | 0x08d2 | 已實作 | `ro_client/src/effects/entity_fx.hpp:35` `zc_fastmove`；rathena `clif_snap` 沒有呼叫點，只有單元測試，[entity-fx.md](../../archive/ro-client-features/entity-fx.md) |
| 165 | ZC.RESURRECTION | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:3063` | 0x0148 | 已實作 | `ro_core/include/ro/protocol.hpp:159` |
| 166 | ZC.EMOTION | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:3064` | 0x00c0 | 已實作 | `ro_core/include/ro/protocol.hpp:177` |
| 167 | ZC.NOTIFY_MONSTER_HP | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:3065` | 0x0977 | 已實作 | `ro_core/include/ro/protocol.hpp:61` |
| 168 | ZC.HP_INFO_TINY | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:3066` | 0x0a36 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 169 | ZC.QUEST_NOTIFY_EFFECT | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:3067` | 0x0446 | 已實作 | `ro_client/src/effects/entity_fx.hpp:36` `zc_quest_notify_effect`；NPC 頭上圖示＋小地圖標記，[entity-fx.md](../../archive/ro-client-features/entity-fx.md) |
| 170 | ZC.BLADESTOP | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:3068` | 0x01d1 | 已實作 | `ro_client/src/effects/entity_fx.hpp:36` `zc_bladestop`；互相面對、READYFIGHT 動作，[entity-fx.md](../../archive/ro-client-features/entity-fx.md) |
| 171 | ZC.NOTIFY_EXP | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:3069` | 0x07f6 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 172 | ZC.NOTIFY_EXP2 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:3070` | 0x0acc | 已實作 | `ro_client/src/windows/coverage_extras.hpp:42` |
| 173 | ZC.BOSS_INFO | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:3071` | 0x0293 | 已實作 | `ro_client/src/windows/coverage_extras.hpp:43`（訊息）、`ro_client/src/effects/entity_fx.hpp:40` `zc_boss_info`（小地圖紅色標記，[entity-fx.md](../../archive/ro-client-features/entity-fx.md)） |
| 174 | ZC.MVP | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:3072` | 0x010c | 已實作 | `ro_client/src/effects/entity_fx.hpp:37` `zc_mvp`；EF_MVP 特效，[entity-fx.md](../../archive/ro-client-features/entity-fx.md) |
| 175 | ZC.MVP_GETTING_ITEM | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:3073` | 0x010a | 已實作 | `ro_client/src/windows/coverage_extras.hpp:43` |
| 176 | ZC.ACK_CHANGE_TITLE | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:3074` | 0x0a2f | 已實作 | `ro_client/src/windows/social_data.hpp:48` |
| 177 | ZC.HAT_EFFECT | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:3075` | 0x0a3b | 已實作 | `ro_client/src/effects/entity_fx.hpp:37` `zc_hat_effect`；hateffectinfo.lub 特效（`tools/datagen/build_hat_effects.py`），[entity-fx.md](../../archive/ro-client-features/entity-fx.md) |
| 178 | ZC.FRIENDS_LIST | `upstream/roBrowserLegacy/src/Engine/MapEngine/Friends.js:36` | 0x0201 | 已實作 | `ro_core/include/ro/protocol.hpp:247` |
| 179 | ZC.FRIENDS_STATE | `upstream/roBrowserLegacy/src/Engine/MapEngine/Friends.js:37` | 0x0206 | 已實作 | `ro_core/include/ro/protocol.hpp:248` |
| 180 | ZC.REQ_ADD_FRIENDS | `upstream/roBrowserLegacy/src/Engine/MapEngine/Friends.js:38` | 0x0207 | 已實作 | `ro_core/include/ro/protocol.hpp:249` |
| 181 | ZC.ADD_FRIENDS_LIST | `upstream/roBrowserLegacy/src/Engine/MapEngine/Friends.js:39` | 0x0209 | 已實作 | `ro_core/include/ro/protocol.hpp:250` |
| 182 | ZC.DELETE_FRIENDS | `upstream/roBrowserLegacy/src/Engine/MapEngine/Friends.js:40` | 0x020a | 已實作 | `ro_core/include/ro/protocol.hpp:251` |
| 183 | ZC.NOTIFY_HP_TO_GROUPM | `upstream/roBrowserLegacy/src/Engine/MapEngine/Group.js:41` | 0x080e | 已實作 | `ro_core/include/ro/protocol.hpp:204`（以 0x080e 涵蓋） |
| 184 | ZC.NOTIFY_HP_TO_GROUPM_R2 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Group.js:42` | 0x080e | 已實作 | `ro_core/include/ro/protocol.hpp:204` |
| 185 | ZC.NOTIFY_CHAT_PARTY | `upstream/roBrowserLegacy/src/Engine/MapEngine/Group.js:43` | 0x0109 | 已實作 | `ro_core/include/ro/protocol.hpp:206` |
| 186 | ZC.GROUPINFO_CHANGE | `upstream/roBrowserLegacy/src/Engine/MapEngine/Group.js:44` | 0x0101 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 187 | ZC.REQ_GROUPINFO_CHANGE_V2 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Group.js:45` | 0x07d8 | 已實作 | `ro_client/src/windows/social_data.hpp:33` |
| 188 | ZC.PARTY_CONFIG | `upstream/roBrowserLegacy/src/Engine/MapEngine/Group.js:46` | 0x02c9 | 已實作 | `ro_client/src/windows/social_data.hpp:34` |
| 189 | ZC.NOTIFY_POSITION_TO_GROUPM | `upstream/roBrowserLegacy/src/Engine/MapEngine/Group.js:47` | 0x0107 | 已實作 | `ro_core/include/ro/protocol.hpp:205` |
| 190 | ZC.PARTY_JOIN_REQ | `upstream/roBrowserLegacy/src/Engine/MapEngine/Group.js:48` | 0x02c6 | 已實作 | `ro_core/include/ro/protocol.hpp:199` |
| 191 | ZC.PARTY_JOIN_REQ_ACK | `upstream/roBrowserLegacy/src/Engine/MapEngine/Group.js:49` | 0x02c5 | 已實作 | `ro_core/include/ro/protocol.hpp:200` |
| 192 | ZC.ACK_REQ_JOIN_GROUP | `upstream/roBrowserLegacy/src/Engine/MapEngine/Group.js:50` | 0x00fd | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 193 | ZC.GROUP_LIST | `upstream/roBrowserLegacy/src/Engine/MapEngine/Group.js:51` | 0x0ae5 | 已實作 | `ro_core/include/ro/protocol.hpp:202`（以 0x0ae5 涵蓋） |
| 194 | ZC.GROUP_LIST2 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Group.js:52` | 0x0a44 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 195 | ZC.GROUP_LIST3 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Group.js:53` | 0x0ae5 | 已實作 | `ro_core/include/ro/protocol.hpp:202` |
| 196 | ZC.ADD_MEMBER_TO_GROUP | `upstream/roBrowserLegacy/src/Engine/MapEngine/Group.js:54` | 0x0ae4 | 已實作 | `ro_core/include/ro/protocol.hpp:201`（以 0x0ae4 涵蓋） |
| 197 | ZC.ADD_MEMBER_TO_GROUP2 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Group.js:55` | 0x01e9 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 198 | ZC.ADD_MEMBER_TO_GROUP3 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Group.js:56` | 0x0a43 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 199 | ZC.ADD_MEMBER_TO_GROUP4 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Group.js:57` | 0x0ae4 | 已實作 | `ro_core/include/ro/protocol.hpp:201` |
| 200 | ZC.DELETE_MEMBER_FROM_GROUP | `upstream/roBrowserLegacy/src/Engine/MapEngine/Group.js:58` | 0x0105 | 已實作 | `ro_core/include/ro/protocol.hpp:203` |
| 201 | ZC.ACK_MAKE_GROUP | `upstream/roBrowserLegacy/src/Engine/MapEngine/Group.js:59` | 0x00fa | 已實作 | `ro_core/include/ro/protocol.hpp:198` |
| 202 | ZC.GROUP_ISALIVE | `upstream/roBrowserLegacy/src/Engine/MapEngine/Group.js:60` | 0x0ab2 | 已實作 | `ro_client/src/windows/social_data.hpp:35` |
| 203 | ZC.GUILD_CHAT | `upstream/roBrowserLegacy/src/Engine/MapEngine/Guild.js:72` | 0x017f | 已實作 | `ro_core/include/ro/protocol.hpp:318` |
| 204 | ZC.NOTIFY_POSITION_TO_GUILDM | `upstream/roBrowserLegacy/src/Engine/MapEngine/Guild.js:73` | 0x01eb | 已實作 | `ro_client/src/windows/social_data.hpp:41`；小地圖藍點 |
| 205 | ZC.GUILD_INFO | `upstream/roBrowserLegacy/src/Engine/MapEngine/Guild.js:74` | 0x0b7b | 已實作 | `ro_core/include/ro/protocol.hpp:322`（以 0x0b7b 涵蓋） |
| 206 | ZC.GUILD_INFO2 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Guild.js:75` | 0x01b6 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 207 | ZC.GUILD_INFO3 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Guild.js:76` | 0x0a84 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 208 | ZC.GUILD_INFO4 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Guild.js:77` | 0x0b7b | 已實作 | `ro_core/include/ro/protocol.hpp:322` |
| 209 | ZC.MYGUILD_BASIC_INFO | `upstream/roBrowserLegacy/src/Engine/MapEngine/Guild.js:78` | 0x014c | 已實作 | `ro_core/include/ro/protocol.hpp:332` |
| 210 | ZC.GUILD_EMBLEM_IMG | `upstream/roBrowserLegacy/src/Engine/MapEngine/Guild.js:79` | 0x0152 | 已實作 | `ro_core/include/ro/protocol.hpp:336` |
| 211 | ZC.MEMBERMGR_INFO | `upstream/roBrowserLegacy/src/Engine/MapEngine/Guild.js:80` | 0x0b7d | 已實作 | `ro_core/include/ro/protocol.hpp:359`（以 0x0b7d 涵蓋） |
| 212 | ZC.MEMBERMGR_INFO2 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Guild.js:81` | 0x0aa5 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 213 | ZC.MEMBERMGR_INFO3 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Guild.js:82` | 0x0b7d | 已實作 | `ro_core/include/ro/protocol.hpp:359` |
| 214 | ZC.ACK_GUILD_MEMBER_INFO | `upstream/roBrowserLegacy/src/Engine/MapEngine/Guild.js:83` | 0x0176 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 215 | ZC.ACK_OPEN_MEMBER_INFO | `upstream/roBrowserLegacy/src/Engine/MapEngine/Guild.js:84` | 0x0158 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 216 | ZC.POSITION_INFO | `upstream/roBrowserLegacy/src/Engine/MapEngine/Guild.js:85` | 0x0160 | 已實作 | `ro_core/include/ro/protocol.hpp:326` |
| 217 | ZC.POSITION_ID_NAME_INFO | `upstream/roBrowserLegacy/src/Engine/MapEngine/Guild.js:86` | 0x0166 | 已實作 | `ro_core/include/ro/protocol.hpp:328` |
| 218 | ZC.ACK_CHANGE_GUILD_POSITIONINFO | `upstream/roBrowserLegacy/src/Engine/MapEngine/Guild.js:87` | 0x0174 | 已實作 | `ro_core/include/ro/protocol.hpp:329` |
| 219 | ZC.GUILD_SKILLINFO | `upstream/roBrowserLegacy/src/Engine/MapEngine/Guild.js:88` | 0x0162 | 已實作 | `ro_core/include/ro/protocol.hpp:330` |
| 220 | ZC.GUILD_NOTICE | `upstream/roBrowserLegacy/src/Engine/MapEngine/Guild.js:89` | 0x016f | 已實作 | `ro_core/include/ro/protocol.hpp:317` |
| 221 | ZC.ACK_REQ_CHANGE_MEMBERS | `upstream/roBrowserLegacy/src/Engine/MapEngine/Guild.js:90` | 0x0156 | 已實作 | `ro_core/include/ro/protocol.hpp:325` |
| 222 | ZC.ACK_GUILD_MENUINTERFACE | `upstream/roBrowserLegacy/src/Engine/MapEngine/Guild.js:91` | 0x014e | 已實作 | `ro_client/src/windows/social_data.hpp:39` |
| 223 | ZC.RESULT_MAKE_GUILD | `upstream/roBrowserLegacy/src/Engine/MapEngine/Guild.js:92` | 0x0167 | 已實作 | `ro_core/include/ro/protocol.hpp:314` |
| 224 | ZC.UPDATE_GDID | `upstream/roBrowserLegacy/src/Engine/MapEngine/Guild.js:93` | 0x02f7 | 已實作 | `ro_core/include/ro/protocol.hpp:320`（以 0x02f7 涵蓋） |
| 225 | ZC.UPDATE_GDID2 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Guild.js:94` | 0x02f7 | 已實作 | `ro_core/include/ro/protocol.hpp:320` |
| 226 | ZC.BAN_LIST | `upstream/roBrowserLegacy/src/Engine/MapEngine/Guild.js:95` | 0x0163 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 227 | ZC.BAN_LIST2 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Guild.js:96` | 0x0a87 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 228 | ZC.BAN_LIST3 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Guild.js:97` | 0x0b7c | 已實作 | `ro_client/src/windows/social_data.hpp:43` |
| 229 | ZC.CHANGE_GUILD | `upstream/roBrowserLegacy/src/Engine/MapEngine/Guild.js:98` | 0x0b47 | 已實作 | `ro_core/include/ro/protocol.hpp:338`（以 0x0b47 涵蓋） |
| 230 | ZC.CHANGE_GUILD2 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Guild.js:99` | 0x0b1f | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 231 | ZC.CHANGE_GUILD3 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Guild.js:100` | 0x0b47 | 已實作 | `ro_core/include/ro/protocol.hpp:338` |
| 232 | ZC.ACK_DISORGANIZE_GUILD_RESULT | `upstream/roBrowserLegacy/src/Engine/MapEngine/Guild.js:101` | 0x015e | 已實作 | `ro_core/include/ro/protocol.hpp:313` |
| 233 | ZC.REQ_JOIN_GUILD | `upstream/roBrowserLegacy/src/Engine/MapEngine/Guild.js:102` | 0x016a | 已實作 | `ro_core/include/ro/protocol.hpp:316` |
| 234 | ZC.ACK_REQ_JOIN_GUILD | `upstream/roBrowserLegacy/src/Engine/MapEngine/Guild.js:103` | 0x0169 | 已實作 | `ro_core/include/ro/protocol.hpp:315` |
| 235 | ZC.UPDATE_CHARSTAT | `upstream/roBrowserLegacy/src/Engine/MapEngine/Guild.js:104` | 0x01f2 | 已實作 | `ro_core/include/ro/protocol.hpp:319`（以 0x01f2 涵蓋） |
| 236 | ZC.UPDATE_CHARSTAT2 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Guild.js:105` | 0x01f2 | 已實作 | `ro_core/include/ro/protocol.hpp:319` |
| 237 | ZC.ACK_BAN_GUILD | `upstream/roBrowserLegacy/src/Engine/MapEngine/Guild.js:106` | 0x0a82 | 已實作 | `ro_core/include/ro/protocol.hpp:283`（以 0x0a82 涵蓋） |
| 238 | ZC.ACK_BAN_GUILD_SSO | `upstream/roBrowserLegacy/src/Engine/MapEngine/Guild.js:107` | 0x0839 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 239 | ZC.ACK_BAN_GUILD_DELNAME | `upstream/roBrowserLegacy/src/Engine/MapEngine/Guild.js:108` | 0x0a82 | 已實作 | `ro_core/include/ro/protocol.hpp:283` |
| 240 | ZC.ACK_LEAVE_GUILD | `upstream/roBrowserLegacy/src/Engine/MapEngine/Guild.js:109` | 0x0a83 | 已實作 | `ro_core/include/ro/protocol.hpp:321`（以 0x0a83 涵蓋） |
| 241 | ZC.ACK_LEAVE_GUILD_DELNAME | `upstream/roBrowserLegacy/src/Engine/MapEngine/Guild.js:110` | 0x0a83 | 已實作 | `ro_core/include/ro/protocol.hpp:321` |
| 242 | ZC.DELETE_RELATED_GUILD | `upstream/roBrowserLegacy/src/Engine/MapEngine/Guild.js:111` | 0x0184 | 已實作 | `ro_core/include/ro/protocol.hpp:358` |
| 243 | ZC.ADD_RELATED_GUILD | `upstream/roBrowserLegacy/src/Engine/MapEngine/Guild.js:112` | 0x0185 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 244 | ZC.REQ_ALLY_GUILD | `upstream/roBrowserLegacy/src/Engine/MapEngine/Guild.js:113` | 0x0171 | 已實作 | `ro_core/include/ro/protocol.hpp:352` |
| 245 | ZC.ACK_REQ_ALLY_GUILD | `upstream/roBrowserLegacy/src/Engine/MapEngine/Guild.js:114` | 0x0173 | 已實作 | `ro_core/include/ro/protocol.hpp:354` |
| 246 | ZC.ACK_REQ_HOSTILE_GUILD | `upstream/roBrowserLegacy/src/Engine/MapEngine/Guild.js:115` | 0x0181 | 已實作 | `ro_core/include/ro/protocol.hpp:356` |
| 247 | ZC.GUILD_AGIT_INFO | `upstream/roBrowserLegacy/src/Engine/MapEngine/Guild.js:116` | 0x0b27 | 已實作 | `ro_client/src/windows/social_data.hpp:42`；只列 castle client_id（roBrowser 是 TODO）；沒實測，rathena 只在公會有據點時送 |
| 248 | ZC.PROPERTY_HOMUN | `upstream/roBrowserLegacy/src/Engine/MapEngine/Homun.js:346` | 0x0ba4 | 已實作 | `ro_client/src/ui/window_data.hpp:38`（以 0x0ba4 涵蓋） |
| 249 | ZC.PROPERTY_HOMUN2 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Homun.js:347` | 0x09f7 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 250 | ZC.PROPERTY_HOMUN3 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Homun.js:348` | 0x0b2f | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 251 | ZC.PROPERTY_HOMUN4 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Homun.js:349` | 0x0b76 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 252 | ZC.PROPERTY_HOMUN5 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Homun.js:350` | 0x0ba4 | 已實作 | `ro_client/src/ui/window_data.hpp:38` |
| 253 | ZC.CHANGESTATE_MER | `upstream/roBrowserLegacy/src/Engine/MapEngine/Homun.js:351` | 0x0230 | 已實作 | `ro_client/src/ui/window_data.hpp:38` |
| 254 | ZC.FEED_MER | `upstream/roBrowserLegacy/src/Engine/MapEngine/Homun.js:352` | 0x022f | 已實作 | `ro_client/src/ui/window_data.hpp:38` |
| 255 | ZC.HO_PAR_CHANGE | `upstream/roBrowserLegacy/src/Engine/MapEngine/Homun.js:353` | 0x0ba5 | 已實作 | `ro_client/src/ui/window_data.hpp:39`（以 0x0ba5 涵蓋） |
| 256 | ZC.HO_PAR_CHANGE2 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Homun.js:354` | 0x0ba5 | 已實作 | `ro_client/src/ui/window_data.hpp:39` |
| 257 | ZC.HOSKILLINFO_LIST | `upstream/roBrowserLegacy/src/Engine/MapEngine/Homun.js:355` | 0x0235 | 已實作 | `ro_client/src/windows/companion_data.hpp:27` |
| 258 | ZC.HOSKILLINFO_UPDATE | `upstream/roBrowserLegacy/src/Engine/MapEngine/Homun.js:356` | 0x0239 | 已實作 | `ro_client/src/windows/companion_data.hpp:27` |
| 259 | ZC.MER_INIT | `upstream/roBrowserLegacy/src/Engine/MapEngine/Homun.js:358`（另 1 處） | 0x029b | 已實作 | `ro_client/src/ui/window_data.hpp:42` |
| 260 | ZC.MER_PROPERTY | `upstream/roBrowserLegacy/src/Engine/MapEngine/Homun.js:359`（另 1 處） | 0x029c | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 261 | ZC.MER_PAR_CHANGE | `upstream/roBrowserLegacy/src/Engine/MapEngine/Homun.js:360`（另 1 處） | 0x02a2 | 已實作 | `ro_client/src/ui/window_data.hpp:42` |
| 262 | ZC.HOMUN_ACT | `upstream/roBrowserLegacy/src/Engine/MapEngine/Homun.js:361` |  | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 263 | ZC.ITEM_ENTRY | `upstream/roBrowserLegacy/src/Engine/MapEngine/Item.js:744` | 0x009d | 已實作 | `ro_core/include/ro/protocol.hpp:76` |
| 264 | ZC.ITEM_FALL_ENTRY | `upstream/roBrowserLegacy/src/Engine/MapEngine/Item.js:745` | 0x0add | 已實作 | `ro_core/include/ro/protocol.hpp:77`（以 0x0add 涵蓋） |
| 265 | ZC.ITEM_FALL_ENTRY2 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Item.js:746` | 0x084b | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 266 | ZC.ITEM_FALL_ENTRY3 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Item.js:747` | 0x0add | 已實作 | `ro_core/include/ro/protocol.hpp:77` |
| 267 | ZC.ITEM_DISAPPEAR | `upstream/roBrowserLegacy/src/Engine/MapEngine/Item.js:748` | 0x00a1 | 已實作 | `ro_core/include/ro/protocol.hpp:78` |
| 268 | ZC.ITEM_PICKUP_ACK | `upstream/roBrowserLegacy/src/Engine/MapEngine/Item.js:749` | 0x0b41 | 已實作 | `ro_client/src/windows/shop_enchant_data.hpp:97`（以 0x0b41 涵蓋） |
| 269 | ZC.ITEM_PICKUP_ACK2 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Item.js:750` | 0x029a | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 270 | ZC.ITEM_PICKUP_ACK3 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Item.js:751` | 0x02d4 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 271 | ZC.ITEM_PICKUP_ACK5 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Item.js:752` | 0x0990 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 272 | ZC.ITEM_PICKUP_ACK6 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Item.js:753` | 0x0a0c | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 273 | ZC.ITEM_PICKUP_ACK7 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Item.js:754` | 0x0a37 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 274 | ZC.ITEM_PICKUP_ACK8 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Item.js:755` | 0x0b41 | 已實作 | `ro_client/src/windows/shop_enchant_data.hpp:97` |
| 275 | ZC.ITEM_THROW_ACK | `upstream/roBrowserLegacy/src/Engine/MapEngine/Item.js:756` | 0x00af | 已實作 | `ro_core/include/ro/protocol.hpp:87` |
| 276 | ZC.NORMAL_ITEMLIST | `upstream/roBrowserLegacy/src/Engine/MapEngine/Item.js:757` | 0x00a3 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 277 | ZC.NORMAL_ITEMLIST2 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Item.js:758` | 0x01ee | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 278 | ZC.NORMAL_ITEMLIST3 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Item.js:759` | 0x02e8 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 279 | ZC.NORMAL_ITEMLIST4 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Item.js:760` | 0x0991 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 280 | ZC.CART_NORMAL_ITEMLIST3 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Item.js:761` | 0x02e9 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 281 | ZC.CART_NORMAL_ITEMLIST4 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Item.js:762` | 0x0993 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 282 | ZC.CART_EQUIPMENT_ITEMLIST3 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Item.js:763` | 0x02d2 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 283 | ZC.CART_EQUIPMENT_ITEMLIST4 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Item.js:764` | 0x0994 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 284 | ZC.CART_EQUIPMENT_ITEMLIST5 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Item.js:765` | 0x0a0f | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 285 | ZC.NOTIFY_CARTITEM_COUNTINFO | `upstream/roBrowserLegacy/src/Engine/MapEngine/Item.js:766`（另 1 處） | 0x0121 | 已實作 | `ro_core/include/ro/protocol.hpp:255` |
| 286 | ZC.EQUIPMENT_ITEMLIST | `upstream/roBrowserLegacy/src/Engine/MapEngine/Item.js:767` | 0x00a4 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 287 | ZC.EQUIPMENT_ITEMLIST2 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Item.js:768` | 0x0295 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 288 | ZC.EQUIPMENT_ITEMLIST3 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Item.js:769` | 0x02d0 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 289 | ZC.EQUIPMENT_ITEMLIST4 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Item.js:770` | 0x0992 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 290 | ZC.EQUIPMENT_ITEMLIST5 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Item.js:771` | 0x0a0d | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 291 | ZC.REQ_TAKEOFF_EQUIP_ACK | `upstream/roBrowserLegacy/src/Engine/MapEngine/Item.js:772` | 0x099a | 已實作 | `ro_core/include/ro/protocol.hpp:154`（以 0x099a 涵蓋） |
| 292 | ZC.REQ_TAKEOFF_EQUIP_ACK2 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Item.js:773` | 0x08d1 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 293 | ZC.ACK_TAKEOFF_EQUIP_V5 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Item.js:774` | 0x099a | 已實作 | `ro_core/include/ro/protocol.hpp:154` |
| 294 | ZC.REQ_WEAR_EQUIP_ACK | `upstream/roBrowserLegacy/src/Engine/MapEngine/Item.js:775` | 0x0999 | 已實作 | `ro_core/include/ro/protocol.hpp:152`（以 0x0999 涵蓋） |
| 295 | ZC.REQ_WEAR_EQUIP_ACK2 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Item.js:776` | 0x08d0 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 296 | ZC.ACK_WEAR_EQUIP_V5 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Item.js:777` | 0x0999 | 已實作 | `ro_core/include/ro/protocol.hpp:152` |
| 297 | ZC.DELETE_ITEM_FROM_BODY | `upstream/roBrowserLegacy/src/Engine/MapEngine/Item.js:778` | 0x07fa | 已實作 | `ro_core/include/ro/protocol.hpp:88` |
| 298 | ZC.DELETE_ITEM_FROM_CART | `upstream/roBrowserLegacy/src/Engine/MapEngine/Item.js:779` | 0x0125 | 已實作 | `ro_core/include/ro/protocol.hpp:256` |
| 299 | ZC.CARTOFF | `upstream/roBrowserLegacy/src/Engine/MapEngine/Item.js:780` | 0x012b | 已實作 | `ro_core/include/ro/protocol.hpp:257` |
| 300 | ZC.USE_ITEM_ACK | `upstream/roBrowserLegacy/src/Engine/MapEngine/Item.js:781` | 0x01c8 | 已實作 | `ro_core/include/ro/protocol.hpp:90`（以 0x01c8 涵蓋） |
| 301 | ZC.USE_ITEM_ACK2 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Item.js:782` | 0x01c8 | 已實作 | `ro_core/include/ro/protocol.hpp:90` |
| 302 | ZC.EQUIP_ARROW | `upstream/roBrowserLegacy/src/Engine/MapEngine/Item.js:783` | 0x013c | 已實作 | `ro_core/include/ro/protocol.hpp:155` |
| 303 | ZC.ITEMCOMPOSITION_LIST | `upstream/roBrowserLegacy/src/Engine/MapEngine/Item.js:784` | 0x017b | 已實作 | `ro_client/src/ui/window_data.hpp:46` |
| 304 | ZC.ACK_ITEMCOMPOSITION | `upstream/roBrowserLegacy/src/Engine/MapEngine/Item.js:785` | 0x017d | 已實作 | `ro_client/src/ui/window_data.hpp:47` |
| 305 | ZC.ACK_ITEMREFINING | `upstream/roBrowserLegacy/src/Engine/MapEngine/Item.js:786` | 0x0188 | 已實作 | `ro_client/src/windows/mail_refine_data.hpp:60` |
| 306 | ZC.ADD_ITEM_TO_CART | `upstream/roBrowserLegacy/src/Engine/MapEngine/Item.js:787` | 0x0b45 | 已實作 | `ro_core/include/ro/protocol.hpp:259`（以 0x0b45 涵蓋） |
| 307 | ZC.ADD_ITEM_TO_CART2 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Item.js:788` | 0x01c5 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 308 | ZC.ADD_ITEM_TO_CART3 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Item.js:789` | 0x0a0b | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 309 | ZC.ADD_ITEM_TO_CART4 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Item.js:790` | 0x0b45 | 已實作 | `ro_core/include/ro/protocol.hpp:259` |
| 310 | ZC.MAKABLEITEMLIST | `upstream/roBrowserLegacy/src/Engine/MapEngine/Item.js:791` | 0x018d | 已實作 | `ro_client/src/windows/equip_misc_data.hpp:53` |
| 311 | ZC.MAKINGITEM_LIST | `upstream/roBrowserLegacy/src/Engine/MapEngine/Item.js:792` | 0x025a | 已實作 | `ro_client/src/windows/equip_misc_data.hpp:56` |
| 312 | ZC.ACK_ADDITEM_TO_CART | `upstream/roBrowserLegacy/src/Engine/MapEngine/Item.js:793` | 0x012c | 已實作 | `ro_core/include/ro/protocol.hpp:258` |
| 313 | ZC.ITEMLISTWIN_OPEN | `upstream/roBrowserLegacy/src/Engine/MapEngine/Item.js:794` | 0x07e3 | 已實作 | `ro_client/src/windows/shops_inv_data.cpp:373`（視窗 `shops_inv_windows.cpp:375`） |
| 314 | ZC.EXTEND_BODYITEM_SIZE | `upstream/roBrowserLegacy/src/Engine/MapEngine/Item.js:795` | 0x0b18 | 已實作 | `ro_client/src/windows/shops_inv_data.cpp:361` |
| 315 | ZC.RECOVER_PENALTY_OVERWEIGHT | `upstream/roBrowserLegacy/src/Engine/MapEngine/Item.js:796` | 0x0ade | 已實作 | `ro_client/src/effects/entity_fx.hpp:40` `zc_overweight_percent`；背包重量從這個百分比起變紅（`ro_client/src/windows/inventory_window.hpp:48`），[entity-fx.md](../../archive/ro-client-features/entity-fx.md) |
| 316 | ZC.SPLIT_SEND_ITEMLIST_NORMAL | `upstream/roBrowserLegacy/src/Engine/MapEngine/Item.js:797` | 0x0b09 | 已實作 | `ro_core/include/ro/protocol.hpp:84` |
| 317 | ZC.SPLIT_SEND_ITEMLIST_EQUIP | `upstream/roBrowserLegacy/src/Engine/MapEngine/Item.js:798` | 0x0b0a | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 318 | ZC.SPLIT_SEND_ITEMLIST_EQUIP2 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Item.js:799` | 0x0b39 | 已實作 | `ro_client/src/windows/shop_enchant_data.hpp:97` |
| 319 | ZC.EQUIPWIN_MICROSCOPE | `upstream/roBrowserLegacy/src/Engine/MapEngine/Item.js:801` | 0x0b37 | 已實作 | `ro_client/src/windows/equip_misc_data.hpp:40`（以 0x0b37 涵蓋） |
| 320 | ZC.EQUIPWIN_MICROSCOPE_V2 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Item.js:802` | 0x0859 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 321 | ZC.EQUIPWIN_MICROSCOPE_V3 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Item.js:803` | 0x0906 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 322 | ZC.EQUIPWIN_MICROSCOPE_V4 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Item.js:804` | 0x0997 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 323 | ZC.EQUIPWIN_MICROSCOPE_V5 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Item.js:805` | 0x0a2d | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 324 | ZC.EQUIPWIN_MICROSCOPE_V6 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Item.js:806` | 0x0b03 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 325 | ZC.EQUIPWIN_MICROSCOPE_V7 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Item.js:807` | 0x0b37 | 已實作 | `ro_client/src/windows/equip_misc_data.hpp:40` |
| 326 | ZC.ITEM_FAVORITE | `upstream/roBrowserLegacy/src/Engine/MapEngine/Item.js:810` | 0x0908 | 已實作 | `ro_client/src/windows/shops_inv_data.cpp:366` |
| 327 | ZC.SEND_SWAP_EQUIPITEM_INFO | `upstream/roBrowserLegacy/src/Engine/MapEngine/Item.js:813` | 0x0a9b | 已實作 | `ro_client/src/windows/equip_misc_data.hpp:48` |
| 328 | ZC.REQ_WEAR_SWITCHEQUIP_ADD_RESULT | `upstream/roBrowserLegacy/src/Engine/MapEngine/Item.js:814` | 0x0a98 | 已實作 | `ro_client/src/windows/equip_misc_data.hpp:45` |
| 329 | ZC.REQ_WEAR_SWITCHEQUIP_REMOVE_RESULT | `upstream/roBrowserLegacy/src/Engine/MapEngine/Item.js:815` | 0x0a9a | 已實作 | `ro_client/src/windows/equip_misc_data.hpp:47` |
| 330 | ZC.MAIL_WINDOWS | `upstream/roBrowserLegacy/src/Engine/MapEngine/Mail.js:285` | 0x0260 | 不適用 | 舊信箱：`upstream/rathena/src/map/script.cpp` buildin_openmail 只在 PACKETVER < 20150513 呼叫 `mail_openmail` |
| 331 | ZC.MAIL_REQ_GET_LIST | `upstream/roBrowserLegacy/src/Engine/MapEngine/Mail.js:286` | 0x0240 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 332 | ZC.ACK_MAIL_ADD_ITEM | `upstream/roBrowserLegacy/src/Engine/MapEngine/Mail.js:287` | 0x0255 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 333 | ZC.MAIL_REQ_SEND | `upstream/roBrowserLegacy/src/Engine/MapEngine/Mail.js:288` | 0x0249 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 334 | ZC.MAIL_RECEIVE | `upstream/roBrowserLegacy/src/Engine/MapEngine/Mail.js:289` | 0x024a | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 335 | ZC.MAIL_REQ_OPEN | `upstream/roBrowserLegacy/src/Engine/MapEngine/Mail.js:290` | 0x0242 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 336 | ZC.ACK_MAIL_DELETE | `upstream/roBrowserLegacy/src/Engine/MapEngine/Mail.js:291` | 0x0257 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 337 | ZC.ACK_MAIL_RETURN | `upstream/roBrowserLegacy/src/Engine/MapEngine/Mail.js:292` | 0x0274 | 已實作 | `ro_client/src/windows/social_data.hpp:57`；rathena 在這個版本不回 RODEX 退件，沒實測到 |
| 338 | ZC.MAIL_REQ_GET_ITEM | `upstream/roBrowserLegacy/src/Engine/MapEngine/Mail.js:293` | 0x0245 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 339 | ZC.NOTIFY_PLAYERMOVE | `upstream/roBrowserLegacy/src/Engine/MapEngine/Main.js:1008` | 0x0087 | 已實作 | `ro_core/include/ro/protocol.hpp:53` |
| 340 | ZC.PAR_CHANGE | `upstream/roBrowserLegacy/src/Engine/MapEngine/Main.js:1009` | 0x00b0 | 已實作 | `ro_core/include/ro/protocol.hpp:57` |
| 341 | ZC.LONGPAR_CHANGE | `upstream/roBrowserLegacy/src/Engine/MapEngine/Main.js:1010` | 0x00b1 | 已實作 | `ro_core/include/ro/protocol.hpp:93` |
| 342 | ZC.LONGLONGPAR_CHANGE | `upstream/roBrowserLegacy/src/Engine/MapEngine/Main.js:1011` | 0x0acb | 已實作 | `ro_core/include/ro/protocol.hpp:94` |
| 343 | ZC.STATUS_CHANGE | `upstream/roBrowserLegacy/src/Engine/MapEngine/Main.js:1012` | 0x00be | 已實作 | `ro_core/include/ro/protocol.hpp:96` |
| 344 | ZC.COUPLESTATUS | `upstream/roBrowserLegacy/src/Engine/MapEngine/Main.js:1014` | 0x0141 | 已實作 | `ro_core/include/ro/protocol.hpp:97` |
| 345 | ZC.STATUS | `upstream/roBrowserLegacy/src/Engine/MapEngine/Main.js:1015` | 0x00bd | 已實作 | `ro_core/include/ro/protocol.hpp:95` |
| 346 | ZC.STATUS_CHANGE_ACK | `upstream/roBrowserLegacy/src/Engine/MapEngine/Main.js:1016` | 0x00bc | 已實作 | `ro_core/include/ro/protocol.hpp:99` |
| 347 | ZC.ATTACK_RANGE | `upstream/roBrowserLegacy/src/Engine/MapEngine/Main.js:1017` | 0x013a | 已實作 | `ro_core/include/ro/protocol.hpp:68` |
| 348 | ZC.BROADCAST | `upstream/roBrowserLegacy/src/Engine/MapEngine/Main.js:1018` | 0x009a | 已實作 | `ro_core/include/ro/protocol.hpp:128` |
| 349 | ZC.BROADCAST2 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Main.js:1019` | 0x01c3 | 已實作 | `ro_core/include/ro/protocol.hpp:129` |
| 350 | ZC.USER_COUNT | `upstream/roBrowserLegacy/src/Engine/MapEngine/Main.js:1020` | 0x00c2 | 已實作 | `ro_client/src/windows/coverage_extras.hpp:25` |
| 351 | ZC.NOTIFY_PLAYERCHAT | `upstream/roBrowserLegacy/src/Engine/MapEngine/Main.js:1021` | 0x008e | 已實作 | `ro_core/include/ro/protocol.hpp:124` |
| 352 | ZC.ATTACK_FAILURE_FOR_DISTANCE | `upstream/roBrowserLegacy/src/Engine/MapEngine/Main.js:1022` | 0x0139 | 已實作 | `ro_core/include/ro/protocol.hpp:67` |
| 353 | ZC.ACTION_FAILURE | `upstream/roBrowserLegacy/src/Engine/MapEngine/Main.js:1023` | 0x013b | 已實作 | `ro_client/src/windows/coverage_extras.hpp:42` |
| 354 | ZC.MSG | `upstream/roBrowserLegacy/src/Engine/MapEngine/Main.js:1024` | 0x0291 | 已實作 | `ro_core/include/ro/protocol.hpp:131` |
| 355 | ZC.MSG_COLOR | `upstream/roBrowserLegacy/src/Engine/MapEngine/Main.js:1025` | 0x09cd | 已實作 | `ro_core/include/ro/protocol.hpp:132` |
| 356 | ZC.RECOVERY | `upstream/roBrowserLegacy/src/Engine/MapEngine/Main.js:1027` | 0x0a27 | 已實作 | `ro_core/include/ro/protocol.hpp:119`（以 0x0a27 涵蓋） |
| 357 | ZC.RECOVERY2 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Main.js:1029` | 0x0a27 | 已實作 | `ro_core/include/ro/protocol.hpp:119` |
| 358 | ZC.BLACKSMITH_RANK | `upstream/roBrowserLegacy/src/Engine/MapEngine/Main.js:1031` | 0x0219 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 359 | ZC.ALCHEMIST_RANK | `upstream/roBrowserLegacy/src/Engine/MapEngine/Main.js:1032` | 0x021a | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 360 | ZC.TAEKWON_RANK | `upstream/roBrowserLegacy/src/Engine/MapEngine/Main.js:1033` | 0x0226 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 361 | ZC.KILLER_RANK | `upstream/roBrowserLegacy/src/Engine/MapEngine/Main.js:1034` |  | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 362 | ZC.ACK_RANKING | `upstream/roBrowserLegacy/src/Engine/MapEngine/Main.js:1035` | 0x097d | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 363 | ZC.ACK_RANKING2 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Main.js:1036` | 0x0af6 | 已實作 | `ro_client/src/effects/rank_names.hpp:27` `zc_ack_ranking2`；送 CZ_REQNAME_BYGID 查名字，最多等 5 秒，[entity-fx.md](../../archive/ro-client-features/entity-fx.md) |
| 364 | ZC.UPDATE_MAPINFO | `upstream/roBrowserLegacy/src/Engine/MapEngine/Main.js:1037` | 0x0192 | 已實作 | `ro_core/include/ro/protocol.hpp:346` |
| 365 | ZC.PERSONAL_INFORMATION | `upstream/roBrowserLegacy/src/Engine/MapEngine/Main.js:1038` | 0x08cb | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 366 | ZC.PERSONAL_INFORMATION2 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Main.js:1039` | 0x097b | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 367 | ZC.ACK_STATUS_GM | `upstream/roBrowserLegacy/src/Engine/MapEngine/Main.js:1040` | 0x0214 | 已實作 | `ro_client/src/windows/coverage_extras.hpp:35` |
| 368 | ZC.NOTIFY_MAPPROPERTY | `upstream/roBrowserLegacy/src/Engine/MapEngine/MapState.js:74` | 0x0199 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 369 | ZC.NOTIFY_MAPPROPERTY2 | `upstream/roBrowserLegacy/src/Engine/MapEngine/MapState.js:75` | 0x01d6 | 已實作 | `ro_client/src/windows/social_data.hpp:60`；只記下地圖種類（同 roBrowser）；只在戰場地圖送，沒實測 |
| 370 | ZC.MAPPROPERTY_R2 | `upstream/roBrowserLegacy/src/Engine/MapEngine/MapState.js:76` | 0x099b | 已實作 | `ro_client/src/windows/world_info_data.hpp:45` |
| 371 | ZC.MAPPROPERTY | `upstream/roBrowserLegacy/src/Engine/MapEngine/MapState.js:77` | 0x02e7 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 372 | ZC.NOTIFY_RANKING | `upstream/roBrowserLegacy/src/Engine/MapEngine/MapState.js:78` | 0x019a | 已實作 | `ro_client/src/windows/world_info_data.hpp:45` |
| 373 | ZC.MER_SKILLINFO_LIST | `upstream/roBrowserLegacy/src/Engine/MapEngine/Mercenary.js:194` | 0x029d | 已實作 | `ro_client/src/windows/companion_data.hpp:28` |
| 374 | ZC.MER_SKILLINFO_UPDATE | `upstream/roBrowserLegacy/src/Engine/MapEngine/Mercenary.js:195` | 0x029e | 已實作 | `ro_client/src/windows/companion_data.hpp:28` |
| 375 | ZC.SAY_DIALOG | `upstream/roBrowserLegacy/src/Engine/MapEngine/NPC.js:405` | 0x00b4 | 已實作 | `ro_core/include/ro/protocol.hpp:136` |
| 376 | ZC.WAIT_DIALOG | `upstream/roBrowserLegacy/src/Engine/MapEngine/NPC.js:406` | 0x00b5 | 已實作 | `ro_core/include/ro/protocol.hpp:137` |
| 377 | ZC.CLOSE_DIALOG | `upstream/roBrowserLegacy/src/Engine/MapEngine/NPC.js:407` | 0x00b6 | 已實作 | `ro_core/include/ro/protocol.hpp:138` |
| 378 | ZC.OPEN_EDITDLG | `upstream/roBrowserLegacy/src/Engine/MapEngine/NPC.js:408` | 0x0142 | 已實作 | `ro_core/include/ro/protocol.hpp:142` |
| 379 | ZC.OPEN_EDITDLGSTR | `upstream/roBrowserLegacy/src/Engine/MapEngine/NPC.js:409` | 0x01d4 | 已實作 | `ro_core/include/ro/protocol.hpp:145` |
| 380 | ZC.MENU_LIST | `upstream/roBrowserLegacy/src/Engine/MapEngine/NPC.js:410` | 0x00b7 | 已實作 | `ro_core/include/ro/protocol.hpp:139` |
| 381 | ZC.SELECT_DEALTYPE | `upstream/roBrowserLegacy/src/Engine/MapEngine/NPC.js:411` | 0x00c4 | 已實作 | `ro_core/include/ro/protocol.hpp:167` |
| 382 | ZC.SHOW_IMAGE | `upstream/roBrowserLegacy/src/Engine/MapEngine/NPC.js:412` | 0x01b3 | 已實作 | `ro_core/include/ro/protocol.hpp:223`（以 0x01b3 涵蓋） |
| 383 | ZC.SHOW_IMAGE2 | `upstream/roBrowserLegacy/src/Engine/MapEngine/NPC.js:413` | 0x01b3 | 已實作 | `ro_core/include/ro/protocol.hpp:223` |
| 384 | ZC.COMPASS | `upstream/roBrowserLegacy/src/Engine/MapEngine/NPC.js:414` | 0x0144 | 已實作 | `ro_core/include/ro/protocol.hpp:225` |
| 385 | ZC.PROGRESS | `upstream/roBrowserLegacy/src/Engine/MapEngine/NPC.js:415` | 0x02f0 | 已實作 | `ro_client/src/windows/coverage_extras.hpp:45` |
| 386 | ZC.PROGRESS_CANCEL | `upstream/roBrowserLegacy/src/Engine/MapEngine/NPC.js:416` | 0x02f2 | 已實作 | `ro_client/src/windows/coverage_extras.hpp:45` |
| 387 | ZC.SOUND | `upstream/roBrowserLegacy/src/Engine/MapEngine/NPC.js:417` | 0x01d3 | 已實作 | `ro_client/src/ui/npc_media.hpp:33` |
| 388 | ZC.PLAY_NPC_BGM | `upstream/roBrowserLegacy/src/Engine/MapEngine/NPC.js:418` | 0x07fe | 已實作 | `ro_client/src/ui/npc_media.hpp:32` |
| 389 | ZC.CLOSE_SCRIPT | `upstream/roBrowserLegacy/src/Engine/MapEngine/NPC.js:419` | 0x08d6 | 已實作 | `ro_core/include/ro/protocol.hpp:147` |
| 390 | ZC.DYNAMICNPC_CREATE_RESULT | `upstream/roBrowserLegacy/src/Engine/MapEngine/NPC.js:420` | 0x0a17 | 不適用 | 請求 0x0a16 在 20260219 封包表沒有登記（`upstream/rathena/src/map/clif_packetdb.hpp`），不會有回應 |
| 391 | ZC.GOLDPCCAFE_POINT | `upstream/roBrowserLegacy/src/Engine/MapEngine/PCGoldTimer.js:27` | 0x0a15 | 已實作 | `ro_client/src/windows/world_info_data.hpp:49` |
| 392 | ZC.START_CAPTURE | `upstream/roBrowserLegacy/src/Engine/MapEngine/Pet.js:388` | 0x019e | 已實作 | `ro_client/src/windows/companion_data.hpp:30` |
| 393 | ZC.TRYCAPTURE_MONSTER | `upstream/roBrowserLegacy/src/Engine/MapEngine/Pet.js:389` | 0x01a0 | 已實作 | `ro_client/src/windows/companion_data.hpp:31` |
| 394 | ZC.PETEGG_LIST | `upstream/roBrowserLegacy/src/Engine/MapEngine/Pet.js:390` | 0x01a6 | 已實作 | `ro_client/src/ui/window_data.hpp:32` |
| 395 | ZC.PROPERTY_PET | `upstream/roBrowserLegacy/src/Engine/MapEngine/Pet.js:391` | 0x01a2 | 已實作 | `ro_client/src/ui/window_data.hpp:32` |
| 396 | ZC.FEED_PET | `upstream/roBrowserLegacy/src/Engine/MapEngine/Pet.js:392` | 0x01a3 | 已實作 | `ro_client/src/ui/window_data.hpp:32` |
| 397 | ZC.CHANGESTATE_PET | `upstream/roBrowserLegacy/src/Engine/MapEngine/Pet.js:393` | 0x01a4 | 已實作 | `ro_client/src/ui/window_data.hpp:33` |
| 398 | ZC.PET_ACT | `upstream/roBrowserLegacy/src/Engine/MapEngine/Pet.js:394` | 0x01aa | 已實作 | `ro_client/src/windows/social_data.hpp:52`（表情）、`pet_talk.hpp:66`（data ≥ 5000 讀 GRF 的 `data/pettalktable.xml`，台詞進聊天框並顯示在寵物頭上），見 [final-polish.md](../../archive/ro-client-features/final-polish.md) |
| 399 | ZC.WHISPER | `upstream/roBrowserLegacy/src/Engine/MapEngine/PrivateMessage.js:154` | 0x09de | 已實作 | `ro_core/include/ro/protocol.hpp:126`（以 0x09de 涵蓋） |
| 400 | ZC.WHISPER2 | `upstream/roBrowserLegacy/src/Engine/MapEngine/PrivateMessage.js:155` | 0x09de | 已實作 | `ro_core/include/ro/protocol.hpp:126` |
| 401 | ZC.ACK_WHISPER | `upstream/roBrowserLegacy/src/Engine/MapEngine/PrivateMessage.js:156` | 0x09df | 已實作 | `ro_core/include/ro/protocol.hpp:127`（以 0x09df 涵蓋） |
| 402 | ZC.ACK_WHISPER2 | `upstream/roBrowserLegacy/src/Engine/MapEngine/PrivateMessage.js:157` | 0x09df | 已實作 | `ro_core/include/ro/protocol.hpp:127` |
| 403 | ZC.SETTING_WHISPER_PC | `upstream/roBrowserLegacy/src/Engine/MapEngine/PrivateMessage.js:158` | 0x00d1 | 已實作 | `ro_client/src/windows/coverage_extras.hpp:26` |
| 404 | ZC.SETTING_WHISPER_STATE | `upstream/roBrowserLegacy/src/Engine/MapEngine/PrivateMessage.js:159` | 0x00d2 | 已實作 | `ro_client/src/windows/coverage_extras.hpp:27` |
| 405 | ZC.WHISPER_LIST | `upstream/roBrowserLegacy/src/Engine/MapEngine/PrivateMessage.js:160` | 0x00d4 | 已實作 | `ro_client/src/windows/coverage_extras.hpp:27` |
| 406 | ZC.ALL_QUEST_LIST | `upstream/roBrowserLegacy/src/Engine/MapEngine/Quest.js:201` | 0x02b1 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 407 | ZC.ALL_QUEST_MISSION | `upstream/roBrowserLegacy/src/Engine/MapEngine/Quest.js:202` | 0x02b2 | 不適用 | `upstream/rathena/src/map/quest.cpp` quest_pc_login 只在 PACKETVER < 20141022 呼叫 `clif_quest_send_mission` |
| 408 | ZC.ALL_QUEST_LIST_V2 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Quest.js:203` | 0x097a | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 409 | ZC.ALL_QUEST_LIST_V3 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Quest.js:204` | 0x09f8 | 已實作 | `ro_client/src/ui/window_data.hpp:27` |
| 410 | ZC.ALL_QUEST_LIST_V4 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Quest.js:205` | 0x0aff | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 411 | ZC.ADD_QUEST | `upstream/roBrowserLegacy/src/Engine/MapEngine/Quest.js:206` | 0x02b3 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 412 | ZC.ADD_QUEST2 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Quest.js:207` | 0x09f9 | 已實作 | `ro_client/src/ui/window_data.hpp:27` |
| 413 | ZC.ADD_QUEST3 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Quest.js:208` | 0x0b0c | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 414 | ZC.UPDATE_MISSION_HUNT | `upstream/roBrowserLegacy/src/Engine/MapEngine/Quest.js:209` | 0x02b5 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 415 | ZC.UPDATE_MISSION_HUNT2 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Quest.js:210` | 0x08fe | 已實作 | `ro_client/src/ui/window_data.hpp:28` |
| 416 | ZC.UPDATE_MISSION_HUNT3 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Quest.js:211` | 0x09fa | 已實作 | `ro_client/src/ui/window_data.hpp:28` |
| 417 | ZC.UPDATE_MISSION_HUNT4 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Quest.js:212` | 0x0afe | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 418 | ZC.ACTIVE_QUEST | `upstream/roBrowserLegacy/src/Engine/MapEngine/Quest.js:213` | 0x02b7 | 已實作 | `ro_client/src/ui/window_data.hpp:29` |
| 419 | ZC.DEL_QUEST | `upstream/roBrowserLegacy/src/Engine/MapEngine/Quest.js:214` | 0x02b4 | 已實作 | `ro_client/src/ui/window_data.hpp:29` |
| 420 | ZC.RODEX_ICON | `upstream/roBrowserLegacy/src/Engine/MapEngine/Rodex.js:414` | 0x09e7 | 已實作 | `ro_client/src/windows/mail_refine_data.hpp:28` |
| 421 | ZC.ACK_RODEX_LIST | `upstream/roBrowserLegacy/src/Engine/MapEngine/Rodex.js:415` | 0x09f0 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 422 | ZC.ACK_RODEX_LIST2 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Rodex.js:416` | 0x0a7d | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 423 | ZC.ACK_RODEX_LIST3 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Rodex.js:417` | 0x0ac2 | 已實作 | `ro_client/src/windows/mail_refine_data.hpp:32` |
| 424 | ZC.ACK_RODEX_LIST4 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Rodex.js:418` | 0x0b5f | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 425 | ZC.ACK_FAILED_ALL_RODEX_LIST | `upstream/roBrowserLegacy/src/Engine/MapEngine/Rodex.js:419` | 0x0ac3 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 426 | ZC.ACK_READ_RODEX | `upstream/roBrowserLegacy/src/Engine/MapEngine/Rodex.js:420` | 0x0b63 | 已實作 | `ro_client/src/windows/mail_refine_data.hpp:34`（以 0x0b63 涵蓋） |
| 427 | ZC.ACK_READ_RODEX2 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Rodex.js:421` | 0x0b63 | 已實作 | `ro_client/src/windows/mail_refine_data.hpp:34` |
| 428 | ZC.ACK_ZENY_FROM_RODEX | `upstream/roBrowserLegacy/src/Engine/MapEngine/Rodex.js:422` | 0x09f2 | 已實作 | `ro_client/src/windows/mail_refine_data.hpp:36` |
| 429 | ZC.ACK_ITEM_FROM_RODEX | `upstream/roBrowserLegacy/src/Engine/MapEngine/Rodex.js:423` | 0x09f4 | 已實作 | `ro_client/src/windows/mail_refine_data.hpp:38` |
| 430 | ZC.ACK_OPEN_WRITE_RODEX | `upstream/roBrowserLegacy/src/Engine/MapEngine/Rodex.js:424` | 0x0a12 | 已實作 | `ro_client/src/windows/mail_refine_data.hpp:42` |
| 431 | ZC.ACK_ADD_ITEM_RODEX | `upstream/roBrowserLegacy/src/Engine/MapEngine/Rodex.js:425` | 0x0b3f | 已實作 | `ro_client/src/windows/mail_refine_data.hpp:45`（以 0x0b3f 涵蓋） |
| 432 | ZC.ACK_ADD_ITEM_RODEX2 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Rodex.js:426` | 0x0b3f | 已實作 | `ro_client/src/windows/mail_refine_data.hpp:45` |
| 433 | ZC.ACK_REMOVE_RODEX_ITEM | `upstream/roBrowserLegacy/src/Engine/MapEngine/Rodex.js:427` | 0x0a07 | 已實作 | `ro_client/src/windows/mail_refine_data.hpp:47` |
| 434 | ZC.ACK_SEND_RODEX | `upstream/roBrowserLegacy/src/Engine/MapEngine/Rodex.js:428` | 0x09ed | 已實作 | `ro_client/src/windows/mail_refine_data.hpp:51` |
| 435 | ZC.ACK_DELETE_RODEX | `upstream/roBrowserLegacy/src/Engine/MapEngine/Rodex.js:429` | 0x09f6 | 已實作 | `ro_client/src/windows/mail_refine_data.hpp:40` |
| 436 | ZC.CHECK_RECEIVE_CHARACTER_NAME | `upstream/roBrowserLegacy/src/Engine/MapEngine/Rodex.js:430` | 0x0a14 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 437 | ZC.CHECK_RECEIVE_CHARACTER_NAME2 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Rodex.js:431` | 0x0a51 | 已實作 | `ro_client/src/windows/mail_refine_data.hpp:49` |
| 438 | ZC.ACK_OPEN_ROULETTE | `upstream/roBrowserLegacy/src/Engine/MapEngine/Roulette.js:175` | 0x0a1a | 已實作 | `ro_client/src/windows/shop_enchant_data.hpp:49` |
| 439 | ZC.ACK_ROULETTE_INFO | `upstream/roBrowserLegacy/src/Engine/MapEngine/Roulette.js:176` | 0x0a1c | 已實作 | `ro_client/src/windows/shop_enchant_data.hpp:51` |
| 440 | ZC.ACK_GENERATE_ROULETTE | `upstream/roBrowserLegacy/src/Engine/MapEngine/Roulette.js:177` | 0x0a20 | 已實作 | `ro_client/src/windows/shop_enchant_data.hpp:54` |
| 441 | ZC.ACK_CLOSE_ROULETTE | `upstream/roBrowserLegacy/src/Engine/MapEngine/Roulette.js:178` | 0x0a1e | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 442 | ZC.RECV_ROULETTE_ITEM | `upstream/roBrowserLegacy/src/Engine/MapEngine/Roulette.js:179` | 0x0a22 | 已實作 | `ro_client/src/windows/shop_enchant_data.hpp:56` |
| 443 | ZC.SKILLINFO_LIST | `upstream/roBrowserLegacy/src/Engine/MapEngine/Skill.js:963` | 0x010f | 已實作 | `ro_core/include/ro/protocol.hpp:105` |
| 444 | ZC.SKILLINFO_LIST2 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Skill.js:964` | 0x0b32 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 445 | ZC.SKILLINFO_UPDATE | `upstream/roBrowserLegacy/src/Engine/MapEngine/Skill.js:965` | 0x010e | 已實作 | `ro_core/include/ro/protocol.hpp:107` |
| 446 | ZC.SKILLINFO_UPDATE2 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Skill.js:966` | 0x07e1 | 已實作 | `ro_core/include/ro/protocol.hpp:108` |
| 447 | ZC.SKILLINFO_UPDATE3 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Skill.js:967` | 0x0b33 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 448 | ZC.ADD_SKILL | `upstream/roBrowserLegacy/src/Engine/MapEngine/Skill.js:968` | 0x0111 | 已實作 | `ro_core/include/ro/protocol.hpp:106` |
| 449 | ZC.ADD_SKILL2 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Skill.js:969` | 0x0b2a | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 450 | ZC.ADD_SKILL3 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Skill.js:970` | 0x0b31 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 451 | ZC.SHORTCUT_KEY_LIST | `upstream/roBrowserLegacy/src/Engine/MapEngine/Skill.js:971` | 0x0b20 | 已實作 | `ro_core/include/ro/protocol.hpp:162`（以 0x0b20 涵蓋） |
| 452 | ZC.SHORTCUT_KEY_LIST_V2 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Skill.js:972` | 0x07d9 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 453 | ZC.SHORTCUT_KEY_LIST_V3 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Skill.js:973` | 0x0a00 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 454 | ZC.SHORTCUT_KEY_LIST_V4 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Skill.js:974` | 0x0b20 | 已實作 | `ro_core/include/ro/protocol.hpp:162` |
| 455 | ZC.ACK_TOUSESKILL | `upstream/roBrowserLegacy/src/Engine/MapEngine/Skill.js:975` | 0x0110 | 已實作 | `ro_core/include/ro/protocol.hpp:71` |
| 456 | ZC.NOTIFY_EFFECT | `upstream/roBrowserLegacy/src/Engine/MapEngine/Skill.js:976` | 0x019b | 已實作 | `ro_core/include/ro/protocol.hpp:100` |
| 457 | ZC.NOTIFY_EFFECT2 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Skill.js:977` | 0x01f3 | 已實作 | `ro_core/include/ro/protocol.hpp:341` |
| 458 | ZC.NOTIFY_EFFECT3 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Skill.js:978` | 0x0b69 | 已實作 | `ro_core/include/ro/protocol.hpp:347`（以 0x0b69 涵蓋） |
| 459 | ZC.NOTIFY_GROUNDSKILL | `upstream/roBrowserLegacy/src/Engine/MapEngine/Skill.js:979` | 0x0117 | 已實作 | `ro_core/include/ro/protocol.hpp:116` |
| 460 | ZC.SKILL_SCALE | `upstream/roBrowserLegacy/src/Engine/MapEngine/Skill.js:980` | 0x0a41 | 已實作 | `ro_client/src/effects/entity_fx.hpp:36` `zc_skill_scale`；改寫成 ZC_NOTIFY_GROUNDSKILL，保留詠唱條，[entity-fx.md](../../archive/ro-client-features/entity-fx.md) |
| 461 | ZC.AUTORUN_SKILL | `upstream/roBrowserLegacy/src/Engine/MapEngine/Skill.js:981` | 0x0147 | 已實作 | `ro_client/src/effects/entity_fx.hpp:38` `zc_autorun_skill`；道具技能：自身技能直接放，其他進入瞄準，[entity-fx.md](../../archive/ro-client-features/entity-fx.md) |
| 462 | ZC.ITEMIDENTIFY_LIST | `upstream/roBrowserLegacy/src/Engine/MapEngine/Skill.js:982` | 0x0177 | 已實作 | `ro_client/src/ui/window_data.hpp:44` |
| 463 | ZC.ACK_ITEMIDENTIFY | `upstream/roBrowserLegacy/src/Engine/MapEngine/Skill.js:983` | 0x0179 | 已實作 | `ro_client/src/ui/window_data.hpp:45` |
| 464 | ZC.AUTOSPELLLIST | `upstream/roBrowserLegacy/src/Engine/MapEngine/Skill.js:984` | 0x0afb | 已實作 | `ro_client/src/windows/coverage_extras.hpp:39`；選項是技能名稱（`coverage_extras.hpp:129` `skill_label`，[entity-fx.md](../../archive/ro-client-features/entity-fx.md)） |
| 465 | ZC.AUTOSPELLLIST2 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Skill.js:985` | 0x0afb | 已實作 | `ro_client/src/windows/coverage_extras.hpp:39`；選項是技能名稱（`coverage_extras.hpp:129` `skill_label`，[entity-fx.md](../../archive/ro-client-features/entity-fx.md)） |
| 466 | ZC.SKILL_SELECT_REQUEST | `upstream/roBrowserLegacy/src/Engine/MapEngine/Skill.js:986` | 0x0442 | 已實作 | `ro_client/src/windows/coverage_extras.hpp:39`；選項是技能名稱（`coverage_extras.hpp:129` `skill_label`，[entity-fx.md](../../archive/ro-client-features/entity-fx.md)） |
| 467 | ZC.WARPLIST | `upstream/roBrowserLegacy/src/Engine/MapEngine/Skill.js:987` | 0x0abe | 已實作 | `ro_client/src/windows/coverage_extras.hpp:37`（以 0x0abe 涵蓋） |
| 468 | ZC.WARPLIST2 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Skill.js:988` | 0x0abe | 已實作 | `ro_client/src/windows/coverage_extras.hpp:37` |
| 469 | ZC.NOTIFY_MAPINFO | `upstream/roBrowserLegacy/src/Engine/MapEngine/Skill.js:989` | 0x0189 | 已實作 | `ro_client/src/windows/coverage_extras.hpp:37` |
| 470 | ZC.ACK_REMEMBER_WARPPOINT | `upstream/roBrowserLegacy/src/Engine/MapEngine/Skill.js:990` | 0x011e | 已實作 | `ro_client/src/windows/coverage_extras.hpp:29` |
| 471 | ZC.MAKINGARROW_LIST | `upstream/roBrowserLegacy/src/Engine/MapEngine/Skill.js:991` | 0x01ad | 已實作 | `ro_client/src/windows/equip_misc_data.hpp:51` |
| 472 | ZC.NOTIFY_WEAPONITEMLIST | `upstream/roBrowserLegacy/src/Engine/MapEngine/Skill.js:992` | 0x0221 | 已實作 | `ro_client/src/ui/window_data.hpp:47` |
| 473 | ZC.REPAIRITEMLIST | `upstream/roBrowserLegacy/src/Engine/MapEngine/Skill.js:993` | 0x0b65 | 已實作 | `ro_client/src/ui/window_data.hpp:49`（以 0x0b65 涵蓋） |
| 474 | ZC.REPAIRITEMLIST2 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Skill.js:994` | 0x0b65 | 已實作 | `ro_client/src/ui/window_data.hpp:49` |
| 475 | ZC.SPIRITS | `upstream/roBrowserLegacy/src/Engine/MapEngine/Skill.js:995` | 0x01d0 | 已實作 | `ro_core/include/ro/protocol.hpp:349` |
| 476 | ZC.SPIRITS2 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Skill.js:996` | 0x01e1 | 已實作 | `ro_core/include/ro/protocol.hpp:350` |
| 477 | ZC.MILLENNIUMSHIELD | `upstream/roBrowserLegacy/src/Engine/MapEngine/Skill.js:997` | 0x0440 | 已實作 | `ro_client/src/effects/entity_fx.hpp:37` `zc_millenniumshield`；EF_MILSHIELD_STR，[entity-fx.md](../../archive/ro-client-features/entity-fx.md) |
| 478 | ZC.SKILL_POSTDELAY | `upstream/roBrowserLegacy/src/Engine/MapEngine/Skill.js:998` | 0x043d | 已實作 | `ro_core/include/ro/protocol.hpp:117` |
| 479 | ZC.STARSKILL | `upstream/roBrowserLegacy/src/Engine/MapEngine/Skill.js:999` | 0x020e | 已實作 | `ro_client/src/windows/coverage_extras.hpp:42` |
| 480 | ZC.MSG_SKILL | `upstream/roBrowserLegacy/src/Engine/MapEngine/Skill.js:1000` | 0x07e6 | 已實作 | `ro_client/src/windows/coverage_extras.hpp:42` |
| 481 | ZC.MONSTER_INFO | `upstream/roBrowserLegacy/src/Engine/MapEngine/Skill.js:1001` | 0x018c | 已實作 | `ro_client/src/windows/world_info_data.hpp:47` |
| 482 | ZC.DEVOTIONLIST | `upstream/roBrowserLegacy/src/Engine/MapEngine/Skill.js:1002` | 0x01cf | 已實作 | `ro_client/src/effects/entity_fx.hpp:37` `zc_devotionlist`；EF_LINELINK 連線；要兩個玩家，只有單元測試，[entity-fx.md](../../archive/ro-client-features/entity-fx.md) |
| 483 | ZC.SELECTCART | `upstream/roBrowserLegacy/src/Engine/MapEngine/Skill.js:1003` | 0x097f | 已實作 | `ro_client/src/windows/shop_enchant_data.hpp:93` |
| 484 | ZC.STORE_NORMAL_ITEMLIST | `upstream/roBrowserLegacy/src/Engine/MapEngine/Storage.js:196` | 0x00a5 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 485 | ZC.STORE_NORMAL_ITEMLIST2 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Storage.js:197` | 0x01f0 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 486 | ZC.STORE_NORMAL_ITEMLIST3 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Storage.js:198` | 0x02ea | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 487 | ZC.STORE_NORMAL_ITEMLIST4 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Storage.js:199` | 0x0995 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 488 | ZC.STORE_EQUIPMENT_ITEMLIST | `upstream/roBrowserLegacy/src/Engine/MapEngine/Storage.js:200` | 0x00a6 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 489 | ZC.STORE_EQUIPMENT_ITEMLIST2 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Storage.js:201` | 0x0296 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 490 | ZC.STORE_EQUIPMENT_ITEMLIST3 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Storage.js:202` | 0x02d1 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 491 | ZC.STORE_EQUIPMENT_ITEMLIST4 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Storage.js:203` | 0x0996 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 492 | ZC.STORE_EQUIPMENT_ITEMLIST5 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Storage.js:204` | 0x0a10 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 493 | ZC.NOTIFY_STOREITEM_COUNTINFO | `upstream/roBrowserLegacy/src/Engine/MapEngine/Storage.js:205` | 0x00f2 | 已實作 | `ro_core/include/ro/protocol.hpp:188` |
| 494 | ZC.ADD_ITEM_TO_STORE | `upstream/roBrowserLegacy/src/Engine/MapEngine/Storage.js:206` | 0x0b44 | 已實作 | `ro_core/include/ro/protocol.hpp:186`（以 0x0b44 涵蓋） |
| 495 | ZC.ADD_ITEM_TO_STORE2 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Storage.js:207` | 0x01c4 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 496 | ZC.ADD_ITEM_TO_STORE3 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Storage.js:208` | 0x0a0a | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 497 | ZC.ADD_ITEM_TO_STORE4 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Storage.js:209` | 0x0b44 | 已實作 | `ro_core/include/ro/protocol.hpp:186` |
| 498 | ZC.CLOSE_STORE | `upstream/roBrowserLegacy/src/Engine/MapEngine/Storage.js:210` | 0x00f8 | 已實作 | `ro_core/include/ro/protocol.hpp:189` |
| 499 | ZC.DELETE_ITEM_FROM_STORE | `upstream/roBrowserLegacy/src/Engine/MapEngine/Storage.js:211` | 0x00f6 | 已實作 | `ro_core/include/ro/protocol.hpp:187` |
| 500 | ZC.SPLIT_SEND_ITEMLIST_SET | `upstream/roBrowserLegacy/src/Engine/MapEngine/Storage.js:212` | 0x0b08 | 已實作 | `ro_core/include/ro/protocol.hpp:83` |
| 501 | ZC.SPLIT_SEND_ITEMLIST_RESULT | `upstream/roBrowserLegacy/src/Engine/MapEngine/Storage.js:213` | 0x0b0b | 已實作 | `ro_core/include/ro/protocol.hpp:86` |
| 502 | ZC.PC_CASH_POINT_ITEMLIST | `upstream/roBrowserLegacy/src/Engine/MapEngine/Store.js:515` | 0x0287 | 已實作 | `ro_client/src/windows/shops_inv_data.cpp:297` |
| 503 | ZC.PC_CASH_POINT_UPDATE | `upstream/roBrowserLegacy/src/Engine/MapEngine/Store.js:516` | 0x0289 | 已實作 | `ro_client/src/windows/shops_inv_data.cpp:306` |
| 504 | ZC.PC_PURCHASE_ITEMLIST | `upstream/roBrowserLegacy/src/Engine/MapEngine/Store.js:517` | 0x0b77 | 已實作 | `ro_core/include/ro/protocol.hpp:169`（以 0x0b77 涵蓋） |
| 505 | ZC.PC_PURCHASE_ITEMLIST2 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Store.js:518` | 0x0b77 | 已實作 | `ro_core/include/ro/protocol.hpp:169` |
| 506 | ZC.PC_PURCHASE_RESULT | `upstream/roBrowserLegacy/src/Engine/MapEngine/Store.js:519` | 0x00ca | 已實作 | `ro_core/include/ro/protocol.hpp:173` |
| 507 | ZC.PC_SELL_ITEMLIST | `upstream/roBrowserLegacy/src/Engine/MapEngine/Store.js:520` | 0x00c7 | 已實作 | `ro_core/include/ro/protocol.hpp:170` |
| 508 | ZC.PC_SELL_RESULT | `upstream/roBrowserLegacy/src/Engine/MapEngine/Store.js:521` | 0x00cb | 已實作 | `ro_core/include/ro/protocol.hpp:174` |
| 509 | ZC.PC_PURCHASE_ITEMLIST_FROMMC | `upstream/roBrowserLegacy/src/Engine/MapEngine/Store.js:522` | 0x0b3d | 已實作 | `ro_core/include/ro/protocol.hpp:271`（以 0x0b3d 涵蓋） |
| 510 | ZC.PC_PURCHASE_ITEMLIST_FROMMC2 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Store.js:523` | 0x0800 | 不適用 | 0x0800 在 rathena 只是 `EQP_COSTUME_HEAD_MID` 列舉值；露天商店清單實際送 0x0b3d（已處理） |
| 511 | ZC.PC_PURCHASE_ITEMLIST_FROMMC3 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Store.js:524`（另 1 處） | 0x0b3d | 已實作 | `ro_core/include/ro/protocol.hpp:271` |
| 512 | ZC.PC_PURCHASE_RESULT_FROMMC | `upstream/roBrowserLegacy/src/Engine/MapEngine/Store.js:525` | 0x0135 | 已實作 | `ro_core/include/ro/protocol.hpp:268` |
| 513 | ZC.PC_PURCHASE_MYITEMLIST | `upstream/roBrowserLegacy/src/Engine/MapEngine/Store.js:526` | 0x0b40 | 已實作 | `ro_core/include/ro/protocol.hpp:272`（以 0x0b40 涵蓋） |
| 514 | ZC.PC_PURCHASE_MYITEMLIST2 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Store.js:527` | 0x0b40 | 已實作 | `ro_core/include/ro/protocol.hpp:272` |
| 515 | ZC.DELETEITEM_FROM_MCSTORE | `upstream/roBrowserLegacy/src/Engine/MapEngine/Store.js:528` | 0x0137 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 516 | ZC.DELETEITEM_FROM_MCSTORE2 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Store.js:529` | 0x09e5 | 已實作 | `ro_core/include/ro/protocol.hpp:269` |
| 517 | ZC.OPENSTORE | `upstream/roBrowserLegacy/src/Engine/MapEngine/Store.js:530` | 0x012d | 已實作 | `ro_core/include/ro/protocol.hpp:265` |
| 518 | ZC.ACK_OPENSTORE2 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Store.js:531` | 0x0a28 | 已實作 | `ro_core/include/ro/protocol.hpp:270` |
| 519 | ZC.OPEN_BUYING_STORE | `upstream/roBrowserLegacy/src/Engine/MapEngine/Store.js:532` | 0x0810 | 已實作 | `ro_core/include/ro/protocol.hpp:286` |
| 520 | ZC.FAILED_OPEN_BUYING_STORE_TO_BUYER | `upstream/roBrowserLegacy/src/Engine/MapEngine/Store.js:533` | 0x0812 | 已實作 | `ro_core/include/ro/protocol.hpp:288` |
| 521 | ZC.MYITEMLIST_BUYING_STORE | `upstream/roBrowserLegacy/src/Engine/MapEngine/Store.js:534` | 0x0813 | 已實作 | `ro_core/include/ro/protocol.hpp:289` |
| 522 | ZC.ACK_ITEMLIST_BUYING_STORE | `upstream/roBrowserLegacy/src/Engine/MapEngine/Store.js:536` | 0x0818 | 已實作 | `ro_core/include/ro/protocol.hpp:294` |
| 523 | ZC.FAILED_TRADE_BUYING_STORE_TO_SELLER | `upstream/roBrowserLegacy/src/Engine/MapEngine/Store.js:537` | 0x0824 | 已實作 | `ro_core/include/ro/protocol.hpp:298` |
| 524 | ZC.NPC_MARKET_OPEN2 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Store.js:538` | 0x0b7a | 已實作 | `ro_client/src/windows/shops_inv_data.cpp:271` |
| 525 | ZC.NPC_MARKET_PURCHASE_RESULT | `upstream/roBrowserLegacy/src/Engine/MapEngine/Store.js:539` | 0x09d7 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 526 | ZC.NPC_MARKET_PURCHASE_RESULT2 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Store.js:540` | 0x0b4e | 已實作 | `ro_client/src/windows/shops_inv_data.cpp:275` |
| 527 | ZC.NPC_BARTER_MARKET_ITEMINFO | `upstream/roBrowserLegacy/src/Engine/MapEngine/Store.js:541` | 0x0b78 | 已實作 | `ro_client/src/windows/shops_inv_data.cpp:289` |
| 528 | ZC.NPC_EXPANDED_BARTER_MARKET_ITEMINFO | `upstream/roBrowserLegacy/src/Engine/MapEngine/Store.js:542` | 0x0b79 | 已實作 | `ro_client/src/windows/shops_inv_data.cpp:293` |
| 529 | ZC.REQ_EXCHANGE_ITEM | `upstream/roBrowserLegacy/src/Engine/MapEngine/Trade.js:220` | 0x01f4 | 已實作 | `ro_core/include/ro/protocol.hpp:215`（以 0x01f4 涵蓋） |
| 530 | ZC.REQ_EXCHANGE_ITEM2 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Trade.js:221` | 0x01f4 | 已實作 | `ro_core/include/ro/protocol.hpp:215` |
| 531 | ZC.ACK_EXCHANGE_ITEM | `upstream/roBrowserLegacy/src/Engine/MapEngine/Trade.js:222` | 0x01f5 | 已實作 | `ro_core/include/ro/protocol.hpp:216`（以 0x01f5 涵蓋） |
| 532 | ZC.ACK_EXCHANGE_ITEM2 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Trade.js:223` | 0x01f5 | 已實作 | `ro_core/include/ro/protocol.hpp:216` |
| 533 | ZC.ACK_ADD_EXCHANGE_ITEM | `upstream/roBrowserLegacy/src/Engine/MapEngine/Trade.js:224` | 0x00ea | 已實作 | `ro_core/include/ro/protocol.hpp:218` |
| 534 | ZC.ADD_EXCHANGE_ITEM | `upstream/roBrowserLegacy/src/Engine/MapEngine/Trade.js:225` | 0x0b42 | 已實作 | `ro_core/include/ro/protocol.hpp:217`（以 0x0b42 涵蓋） |
| 535 | ZC.ADD_EXCHANGE_ITEM2 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Trade.js:226` | 0x080f | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 536 | ZC.ADD_EXCHANGE_ITEM3 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Trade.js:227` | 0x0a09 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 537 | ZC.ADD_EXCHANGE_ITEM4 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Trade.js:228` | 0x0a96 | 不適用 | rathena 在 PACKETVER 20260219 不送（預處理後的 `clif.cpp`／`char.cpp`／`loginclif.cpp` 找不到送出點） |
| 538 | ZC.ADD_EXCHANGE_ITEM5 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Trade.js:229` | 0x0b42 | 已實作 | `ro_core/include/ro/protocol.hpp:217` |
| 539 | ZC.CANCEL_EXCHANGE_ITEM | `upstream/roBrowserLegacy/src/Engine/MapEngine/Trade.js:230` | 0x00ee | 已實作 | `ro_core/include/ro/protocol.hpp:220` |
| 540 | ZC.CONCLUDE_EXCHANGE_ITEM | `upstream/roBrowserLegacy/src/Engine/MapEngine/Trade.js:231` | 0x00ec | 已實作 | `ro_core/include/ro/protocol.hpp:219` |
| 541 | ZC.EXEC_EXCHANGE_ITEM | `upstream/roBrowserLegacy/src/Engine/MapEngine/Trade.js:232` | 0x00f0 | 已實作 | `ro_core/include/ro/protocol.hpp:221` |
| 542 | ZC.UI_OPEN | `upstream/roBrowserLegacy/src/Engine/MapEngine/UIOpen.js:75` | 0x0ae2 | 已實作 | `ro_client/src/windows/shop_enchant_data.hpp:59` |
| 543 | ZC.UI_OPEN_V3 | `upstream/roBrowserLegacy/src/Engine/MapEngine/UIOpen.js:76` | 0x0b9a | 已實作 | `ro_client/src/windows/shop_enchant_data.hpp:60` |
| 544 | ZC.RESPONSE_ENCHANT | `upstream/roBrowserLegacy/src/UI/Components/Enchant/Enchant.js:1983` | 0x0b9f | 已實作 | `ro_client/src/windows/shop_enchant_data.hpp:75` |
| 545 | ZC.GRADE_ENCHANT_MATERIAL_LIST | `upstream/roBrowserLegacy/src/UI/Components/EnchantGrade/EnchantGrade.js:1067` | 0x0b5a | 已實作 | `ro_client/src/windows/shop_enchant_data.hpp:62` |
| 546 | ZC.GRADE_ENCHANT_ACK | `upstream/roBrowserLegacy/src/UI/Components/EnchantGrade/EnchantGrade.js:1068` | 0x0b5d | 已實作 | `ro_client/src/windows/shop_enchant_data.hpp:65` |
| 547 | ZC.GRADE_ENCHANT_BROADCAST_RESULT | `upstream/roBrowserLegacy/src/UI/Components/EnchantGrade/EnchantGrade.js:1069` | 0x0b5e | 已實作 | `ro_client/src/windows/shop_enchant_data.hpp:66` |
| 548 | ZC.ACK_OPEN_MSGBOX_EXTEND_BODYITEM_SIZE | `upstream/roBrowserLegacy/src/UI/Components/Inventory/InventoryCommon.js:1733` | 0x0b15 | 已實作 | `ro_client/src/windows/shops_inv_data.cpp:329` |
| 549 | ZC.ACK_EXTEND_BODYITEM_SIZE | `upstream/roBrowserLegacy/src/UI/Components/Inventory/InventoryCommon.js:1734` | 0x0b17 | 已實作 | `ro_client/src/windows/shops_inv_data.cpp:348` |
| 550 | ZC.CHANGE_ITEM_OPTION | `upstream/roBrowserLegacy/src/UI/Components/ItemInfo/ItemInfo.js:873` | 0x0b43 | 已實作 | `ro_client/src/windows/shop_enchant_data.hpp:98` |
| 551 | ZC.OPEN_REFORM_UI | `upstream/roBrowserLegacy/src/UI/Components/ItemReform/ItemReform.js:851` | 0x0b8f | 已實作 | `ro_client/src/windows/shop_enchant_data.hpp:67` |
| 552 | ZC.ITEM_REFORM_ACK | `upstream/roBrowserLegacy/src/UI/Components/ItemReform/ItemReform.js:852` | 0x0b92 | 已實作 | `ro_client/src/windows/shop_enchant_data.hpp:70` |
| 553 | ZC.RANDOM_COMBINE_ITEM_UI_OPEN | `upstream/roBrowserLegacy/src/UI/Components/LaphineSys/LaphineSys.js:920` | 0x0a4e | 已實作 | `ro_client/src/windows/shop_enchant_data.hpp:82` |
| 554 | ZC.ACK_RANDOM_COMBINE_ITEM | `upstream/roBrowserLegacy/src/UI/Components/LaphineSys/LaphineSys.js:921` | 0x0a50 | 已實作 | `ro_client/src/windows/shop_enchant_data.hpp:84` |
| 555 | ZC.RANDOM_UPGRADE_ITEM_UI_OPEN | `upstream/roBrowserLegacy/src/UI/Components/LaphineUpg/LaphineUpg.js:874` | 0x0ab4 | 已實作 | `ro_client/src/windows/shop_enchant_data.hpp:86` |
| 556 | ZC.ACK_RANDOM_UPGRADE_ITEM | `upstream/roBrowserLegacy/src/UI/Components/LaphineUpg/LaphineUpg.js:875` | 0x0ab7 | 已實作 | `ro_client/src/windows/shop_enchant_data.hpp:89` |
| 557 | ZC.PET_EVOLUTION_RESULT | `upstream/roBrowserLegacy/src/UI/Components/PetEvolution/PetEvolution.js:333` | 0x09fc | 已實作 | `ro_client/src/windows/companion_data.hpp:33` |
| 558 | ZC.PRIVATE_AIRSHIP_RESPONSE | `upstream/roBrowserLegacy/src/UI/Components/PrivateAirship/PrivateAirship.js:368` | 0x0a4a | 已實作 | `ro_client/src/windows/partials_data.hpp:24` |
| 559 | ZC.OPEN_REFINING_UI | `upstream/roBrowserLegacy/src/UI/Components/Refine/Refine.js:1591` | 0x0aa0 | 已實作 | `ro_client/src/windows/mail_refine_data.hpp:54` |
| 560 | ZC.REFINING_MATERIAL_LIST | `upstream/roBrowserLegacy/src/UI/Components/Refine/Refine.js:1592` | 0x0aa2 | 已實作 | `ro_client/src/windows/mail_refine_data.hpp:56` |
| 561 | ZC.BROADCAST_ITEMREFINING_RESULT | `upstream/roBrowserLegacy/src/UI/Components/Refine/Refine.js:1593` | 0x0ada | 已實作 | `ro_client/src/windows/mail_refine_data.hpp:59` |
| 562 | ZC.REPUTE_INFO | `upstream/roBrowserLegacy/src/UI/Components/Reputation/Reputation.js:733` | 0x0b8d | 已實作 | `ro_client/src/windows/world_info_data.hpp:43` |
| 563 | ZC.REPUTE_OPEN | `upstream/roBrowserLegacy/src/UI/Components/Reputation/Reputation.js:734` | 0x0b8e | 已實作 | `ro_client/src/windows/world_info_data.hpp:43`（以 0x0b8e 涵蓋） |

### 4.2 送出的封包（CZ／CH／CA，276 種）

「rathena 處理函式」欄是語意對應的結果，opcode 欄是那個函式在 20260219 封包表登記的所有 opcode（舊 opcode 也還登記著，所以常有好幾個）。

| # | 封包 | roBrowser 送出位置 | rathena 處理函式 | opcode（20260219） | 狀態 | ro_client 位置／理由 |
| --: | :-- | :-- | :-- | :-- | :-- | :-- |
| 1 | CA.CONNECT_INFO_CHANGED | `upstream/roBrowserLegacy/src/Engine/LoginEngine.js:419` |  |  | 不適用 | 登入伺服器保持連線（rathena `upstream/rathena/src/login/loginclif.cpp:486` logclif_parse_keepalive）。roBrowser 在顯示伺服器清單時送；ro_core 收到 AC_ACCEPT_LOGIN 就關掉登入連線（`ro_core/src/char_select.cpp:154`），沒有閒置的登入連線要保持 |
| 2 | CA.EXE_HASHCHECK | `upstream/roBrowserLegacy/src/Engine/LoginEngine.js:294` |  |  | 不適用 | 回報執行檔雜湊；rathena 收下後記錄（`upstream/rathena/src/login/loginclif.cpp:487` logclif_parse_updclhash），只有開啟 client_hash_check 才影響登入（推論） |
| 3 | CA.LOGIN | `upstream/roBrowserLegacy/src/Engine/LoginEngine.js:329` |  |  | 已實作 | `ro_core/include/ro/protocol.hpp:27` `ca_login` |
| 4 | CA.LOGIN_HAN | `upstream/roBrowserLegacy/src/Engine/LoginEngine.js:318` |  |  | 不適用 | rathena login-server 沒有這個封包的處理函式（`upstream/rathena/src/login/loginclif.cpp`） |
| 5 | CH.CHARLIST_REQ | `upstream/roBrowserLegacy/src/Engine/CharEngine.js:806` |  |  | 已實作 | `ro_core/include/ro/char_select.hpp:32` `ch_charlist_req` |
| 6 | CH.DELETE_CHAR | `upstream/roBrowserLegacy/src/Engine/CharEngine.js:370` |  |  | 不適用 | 舊刪角；ro_client 用 CH_DELETE_CHAR3 預約刪除 |
| 7 | CH.DELETE_CHAR3 | `upstream/roBrowserLegacy/src/Engine/CharEngine.js:365` |  |  | 已實作 | `ro_core/include/ro/char_select.hpp:27` `ch_delete_char3` |
| 8 | CH.DELETE_CHAR3_CANCEL | `upstream/roBrowserLegacy/src/Engine/CharEngine.js:329` |  |  | 已實作 | `ro_core/include/ro/char_select.hpp:29` `ch_delete_char3_cancel` |
| 9 | CH.DELETE_CHAR3_RESERVED | `upstream/roBrowserLegacy/src/Engine/CharEngine.js:344` |  |  | 已實作 | `ro_core/include/ro/char_select.hpp:25` `ch_delete_char3_reserved` |
| 10 | CH.ENTER | `upstream/roBrowserLegacy/src/Engine/CharEngine.js:89` |  |  | 已實作 | `ro_core/include/ro/protocol.hpp:31` `ch_enter` |
| 11 | CH.MAKE_CHAR | `upstream/roBrowserLegacy/src/Engine/CharEngine.js:534` |  |  | 已實作 | `ro_core/include/ro/char_select.hpp:22` `ch_make_char` |
| 12 | CH.MAKE_CHAR2 | `upstream/roBrowserLegacy/src/Engine/CharEngine.js:542` |  |  | 不適用 | 舊建角；ro_client 用 0x0a39（CH_MAKE_CHAR） |
| 13 | CH.MAKE_CHAR3 | `upstream/roBrowserLegacy/src/Engine/CharEngine.js:544` |  | 0x0a39 | 已實作 | `ro_core/include/ro/char_select.hpp:22` `ch_make_char`、`ro_core/src/char_select.cpp:83` `encode_make_char`（roBrowser `PacketStructure.js` MAKE_CHAR3 也是 0x0a39） |
| 14 | CH.PINCODE_CHANGE | `upstream/roBrowserLegacy/src/Engine/CharEngine.js:629` |  | 0x08be | 已實作 | `ro_core/include/ro/pincode.hpp:28`、`ro_core/src/pincode.cpp:87`；第五輪實機測過，見 [npc-bgm-pin.md](../../archive/ro-client-features/npc-bgm-pin.md) |
| 15 | CH.PINCODE_CHECK | `upstream/roBrowserLegacy/src/Engine/CharEngine.js:608` |  | 0x08b8 | 已實作 | `ro_core/include/ro/pincode.hpp:26`、`ro_core/src/pincode.cpp:70`；第五輪實機測過 |
| 16 | CH.PINCODE_FIRST_PIN | `upstream/roBrowserLegacy/src/Engine/CharEngine.js:618` |  | 0x08ba | 已實作 | `ro_core/include/ro/pincode.hpp:27`、`ro_core/src/pincode.cpp:78`；第五輪實機測過 |
| 17 | CH.PINCODE_REQUEST | `upstream/roBrowserLegacy/src/Engine/CharEngine.js:601` |  | 0x08c5 | 已實作 | `ro_core/include/ro/pincode.hpp:29`、`ro_core/src/pincode.cpp:96` |
| 18 | CH.SELECT_CHAR | `upstream/roBrowserLegacy/src/Engine/CharEngine.js:793` |  |  | 已實作 | `ro_core/include/ro/protocol.hpp:38` `ch_select_char` |
| 19 | CZ.ACK_ANSWER_MACRO_DETECTOR | `upstream/roBrowserLegacy/src/Engine/MapEngine/Captcha.js:137` | `clif_parse_macro_detector_answer` | 0x0a5c | 已實作 | `ro_client/src/windows/world_info_data.hpp:57` `cz_ack_answer_macro_detector` |
| 20 | CZ.ACK_EXCHANGE_ITEM | `upstream/roBrowserLegacy/src/Engine/MapEngine/Trade.js:50` | `clif_parse_TradeAck` | 0x00e6 | 已實作 | `ro_core/include/ro/protocol.hpp:210` `cz_ack_exchange_item` |
| 21 | CZ.ACK_REQ_ADD_FRIENDS | `upstream/roBrowserLegacy/src/Engine/MapEngine/Friends.js:88` | `clif_parse_FriendsListReply` | 0x0208 | 已實作 | `ro_core/include/ro/protocol.hpp:246` `cz_ack_req_add_friends` |
| 22 | CZ.ACK_SELECT_DEALTYPE | `upstream/roBrowserLegacy/src/Engine/MapEngine/NPC.js:195`（共 2 處） | `clif_parse_NpcBuySellSelected` | 0x00c5 | 已實作 | `ro_core/include/ro/protocol.hpp:168` `cz_ack_select_dealtype` |
| 23 | CZ.ACTIVE_QUEST | `upstream/roBrowserLegacy/src/UI/Components/Quest/QuestCommon.js:693` | `clif_parse_questStateAck` | 0x02b6 | 已實作 | `ro_client/src/ui/window_data.hpp:29` `cz_active_quest` |
| 24 | CZ.ADD_EXCHANGE_ITEM | `upstream/roBrowserLegacy/src/Engine/MapEngine/Trade.js:107` | `clif_parse_TradeAddItem` | 0x00e8 | 已實作 | `ro_core/include/ro/protocol.hpp:211` `cz_add_exchange_item` |
| 25 | CZ.ADD_FRIENDS | `upstream/roBrowserLegacy/src/Engine/MapEngine/Friends.js:61` | `clif_parse_ActionRequest`、`clif_parse_ChangeDir`… | 0x0072, 0x007e, 0x0085, 0x0089… | 已實作 | `ro_core/include/ro/protocol.hpp:244` `cz_add_friends` |
| 26 | CZ.ALCHEMIST_RANK | `upstream/roBrowserLegacy/src/Controls/ProcessCommand.js:536` |  |  | 不適用 | rathena 在 PACKETVER_MAIN_NUM >= 20120503 只登記 CZ_REQ_RANKING（`upstream/rathena/src/map/clif_packetdb.hpp`；ro_client `coverage_extras.hpp:28`） |
| 27 | CZ.ALLY_GUILD | `upstream/roBrowserLegacy/src/Engine/MapEngine/Guild.js:1244` | `clif_parse_GuildReplyAlliance` | 0x0172 | 已實作 | `ro_core/include/ro/protocol.hpp:353` `cz_ally_guild` |
| 28 | CZ.BLACKSMITH_RANK | `upstream/roBrowserLegacy/src/Controls/ProcessCommand.js:551` |  |  | 不適用 | rathena 在 PACKETVER_MAIN_NUM >= 20120503 只登記 CZ_REQ_RANKING（`upstream/rathena/src/map/clif_packetdb.hpp`；ro_client `coverage_extras.hpp:28`） |
| 29 | CZ.BLOCKING_PLAY_CANCEL | `upstream/roBrowserLegacy/src/Engine/MapEngine.js:773` | `clif_parse_blocking_playcancel` | 0x0447 | 已實作 | `ro_client/src/windows/social_data.hpp:62` |
| 30 | CZ.BROADCAST | `upstream/roBrowserLegacy/src/Controls/ProcessCommand.js:634`（共 2 處） | `clif_parse_Broadcast` | 0x0099 | 已實作 | `ro_client/src/windows/coverage_extras.hpp:32` `cz_broadcast` |
| 31 | CZ.CANCEL_EXCHANGE_ITEM | `upstream/roBrowserLegacy/src/Engine/MapEngine/Trade.js:146` | `clif_parse_TradeCancel` | 0x00ed | 已實作 | `ro_core/include/ro/protocol.hpp:213` `cz_cancel_exchange_item` |
| 32 | CZ.CANCEL_LOCKON | `upstream/roBrowserLegacy/src/Controls/EntityControl.js:377` | `clif_parse_StopAttack` | 0x0118 | 已實作 | `ro_core/include/ro/protocol.hpp:65` `cz_cancel_lockon` |
| 33 | CZ.CASH_SHOP_CLOSE | `upstream/roBrowserLegacy/src/UI/Components/CashShop/CashShop.js:151`（共 3 處） | `clif_parse_cashshop_close` | 0x084a | 已實作 | `ro_client/src/windows/shop_enchant_data.hpp:38` `cz_cash_shop_close` |
| 34 | CZ.CHANGE_CHATROOM | `upstream/roBrowserLegacy/src/Engine/MapEngine/ChatRoom.js:50` | `clif_parse_ChatRoomStatusChange` | 0x00de | 已實作 | `ro_core/include/ro/protocol.hpp:231` `cz_change_chatroom` |
| 35 | CZ.CHANGE_DIRECTION | `upstream/roBrowserLegacy/src/Controls/EntityControl.js:202`（共 6 處） | `clif_parse_ChangeDir` | 0x0085, 0x0361, 0x0871, 0x0890… | 已實作 | `ro_client/src/windows/coverage_extras.hpp:30` `cz_change_direction` |
| 36 | CZ.CHANGE_DIRECTION2 | `upstream/roBrowserLegacy/src/Controls/EntityControl.js:200`（共 6 處） | `clif_parse_ChangeDir` | 0x0085, 0x0361, 0x0871, 0x0890… | 已實作 | `ro_client/src/windows/coverage_extras.hpp:30` `cz_change_direction` |
| 37 | CZ.CHANGE_EFFECTSTATE | `upstream/roBrowserLegacy/src/Controls/ProcessCommand.js:734` | `clif_parse_GMHide` | 0x019d | 已實作 | `ro_client/src/windows/coverage_extras.hpp:33` `cz_change_effectstate` |
| 38 | CZ.CHANGE_GROUP_MASTER | `upstream/roBrowserLegacy/src/Engine/MapEngine/Group.js:196` | `clif_parse_PartyChangeLeader` | 0x07da | 已實作 | `ro_client/src/windows/social_data.hpp:31` |
| 39 | CZ.CHECK_RECEIVE_CHARACTER_NAME | `upstream/roBrowserLegacy/src/Engine/MapEngine/Rodex.js:245` | `clif_parse_Mail_Receiver_Check` | 0x0a13, 0x0b97 | 已實作 | `ro_client/src/windows/mail_refine_data.hpp:48` `cz_checkname2` |
| 40 | CZ.CHECK_RODEX_RECEIVE | `upstream/roBrowserLegacy/src/Engine/MapEngine/Rodex.js:243` | `clif_parse_Mail_Receiver_Check` | 0x0a13, 0x0b97 | 已實作 | `ro_client/src/windows/mail_refine_data.hpp:48` `cz_checkname2` |
| 41 | CZ.CHOOSE_MENU | `upstream/roBrowserLegacy/src/Engine/MapEngine/NPC.js:121` | `clif_parse_NpcSelectMenu` | 0x00b8 | 已實作 | `ro_core/include/ro/protocol.hpp:140` `cz_choose_menu` |
| 42 | CZ.CHOPOKGI | `upstream/roBrowserLegacy/src/Engine/MapEngine.js:1041` | `clif_parse_NoviceExplosionSpirits` | 0x01ed | 已實作 | `ro_client/src/windows/social_data.hpp:61`；只有單元測試 |
| 43 | CZ.CLAN_CHAT | `upstream/roBrowserLegacy/src/Controls/ProcessCommand.js:616`（共 2 處） | `clif_parse_clan_chat` | 0x098d | 已實作 | `ro_client/src/windows/world_info_data.hpp:41` `cz_clan_chat` |
| 44 | CZ.CLOSE_DIALOG | `upstream/roBrowserLegacy/src/Engine/MapEngine/NPC.js:394` | `clif_parse_NpcCloseClicked` | 0x0146 | 已實作 | `ro_core/include/ro/protocol.hpp:144` `cz_close_dialog` |
| 45 | CZ.CLOSE_MSGBOX_EXTEND_BODYITEM_SIZE | `upstream/roBrowserLegacy/src/UI/Components/Inventory/InventoryCommon.js:1705` | `clif_parse_inventory_expansion_reject` | 0x0b19 | 已實作 | `ro_client/src/windows/shops_inv_data.cpp:542` |
| 46 | CZ.CLOSE_REFINING_UI | `upstream/roBrowserLegacy/src/UI/Components/Refine/Refine.js:401` | `clif_parse_refineui_close` | 0x0aa4 | 已實作 | `ro_client/src/windows/mail_refine_data.hpp:58` `cz_close_refining_ui` |
| 47 | CZ.CLOSE_REFORM_UI | `upstream/roBrowserLegacy/src/UI/Components/ItemReform/ItemReform.js:693` | `clif_parse_item_reform_close` | 0x0b90 | 已實作 | `ro_client/src/windows/shop_enchant_data.hpp:68` `cz_close_reform_ui` |
| 48 | CZ.CLOSE_RODEXBOX | `upstream/roBrowserLegacy/src/Engine/MapEngine/Rodex.js:40` | `clif_parse_dull` | 0x08dd, 0x09e9, 0x0b1c, 0x0b4c… | 已實作 | `ro_client/src/windows/mail_refine_data.hpp:31` `cz_close_mailbox` |
| 49 | CZ.CLOSE_STORE | `upstream/roBrowserLegacy/src/Engine/MapEngine/Storage.js:89` | `clif_parse_CloseKafra`、`clif_parse_CreateParty`… | 0x009b, 0x00f7, 0x00f9, 0x0116… | 已實作 | `ro_core/include/ro/protocol.hpp:185` `cz_close_store` |
| 50 | CZ.CLOSE_UI_ENCHANT | `upstream/roBrowserLegacy/src/UI/Components/Enchant/Enchant.js:1678` | `clif_parse_enchantwindow_close` | 0x0ba0 | 已實作 | `ro_client/src/windows/shop_enchant_data.hpp:76` `cz_close_ui_enchant` |
| 51 | CZ.COMMAND_MER | `upstream/roBrowserLegacy/src/Engine/MapEngine/Homun.js:235`（共 4 處） | `clif_parse_ChangeDir`、`clif_parse_ChangeHomunculusName`… | 0x0072, 0x0085, 0x0089, 0x008c… | 已實作 | `ro_client/src/ui/window_data.hpp:39` `cz_command_mer` |
| 52 | CZ.COMMAND_PET | `upstream/roBrowserLegacy/src/Engine/MapEngine/Pet.js:313`（共 4 處） | `clif_parse_PetMenu` | 0x01a1 | 已實作 | `ro_client/src/ui/window_data.hpp:33` `cz_command_pet` |
| 53 | CZ.CONCLUDE_EXCHANGE_ITEM | `upstream/roBrowserLegacy/src/Engine/MapEngine/Trade.js:164` | `clif_parse_TradeOk` | 0x00eb | 已實作 | `ro_core/include/ro/protocol.hpp:212` `cz_conclude_exchange_item` |
| 54 | CZ.CONFIG | `upstream/roBrowserLegacy/src/Controls/ProcessCommand.js:605`（共 2 處） | `clif_parse_configuration` | 0x02d8 | 已實作 | `ro_client/src/windows/companion_data.hpp:31` `cz_config` |
| 55 | CZ.CONTACTNPC | `upstream/roBrowserLegacy/src/Controls/EntityControl.js:192`（共 2 處） | `clif_parse_NpcClicked` | 0x0090 | 已實作 | `ro_core/include/ro/protocol.hpp:135` `cz_contact_npc` |
| 56 | CZ.CREATE_CHATROOM | `upstream/roBrowserLegacy/src/Engine/MapEngine/ChatRoom.js:32` | `clif_parse_CreateChatRoom` | 0x00d5 | 已實作 | `ro_core/include/ro/protocol.hpp:228` `cz_create_chatroom` |
| 57 | CZ.DELETE_FRIENDS | `upstream/roBrowserLegacy/src/Engine/MapEngine/Friends.js:73` | `clif_parse_FriendsListRemove` | 0x0203 | 已實作 | `ro_core/include/ro/protocol.hpp:245` `cz_delete_friends` |
| 58 | CZ.DISCONNECT_ALL_CHARACTER | `upstream/roBrowserLegacy/src/Controls/ProcessCommand.js:755` | `clif_parse_GMKickAll` | 0x00ce | 已實作 | `ro_client/src/windows/coverage_extras.hpp:34` `cz_disconnect_all_character` |
| 59 | CZ.DISCONNECT_CHARACTER | `upstream/roBrowserLegacy/src/Controls/ProcessCommand.js:745` | `clif_parse_GMKick` | 0x00cc | 已實作 | `ro_client/src/windows/coverage_extras.hpp:34` `cz_disconnect_character` |
| 60 | CZ.DORIDORI | `upstream/roBrowserLegacy/src/Controls/ProcessCommand.js:313` | `clif_parse_NoviceDoriDori` | 0x01e7 | 已實作 | `ro_client/src/windows/coverage_extras.hpp:30` `cz_doridori` |
| 61 | CZ.DYNAMICNPC_CREATE_REQUEST | `upstream/roBrowserLegacy/src/UI/Components/PCGoldTimer/PCGoldTimer.js:105` |  |  | 不適用 | 0x0a16 在 20260219 封包表沒有登記（`upstream/rathena/src/map/clif_packetdb.hpp`） |
| 62 | CZ.ENTER | `upstream/roBrowserLegacy/src/Engine/MapEngine.js:182` | `clif_parse_ActionRequest`、`clif_parse_ChangeDir`… | 0x0072, 0x007d, 0x007e, 0x0085… | 已實作 | `ro_core/include/ro/protocol.hpp:42` `cz_enter` |
| 63 | CZ.ENTER2 | `upstream/roBrowserLegacy/src/Engine/MapEngine.js:180` | `clif_parse_WantToConnection` | 0x009b, 0x0436, 0x086a, 0x0888… | 已實作 | `ro_core/include/ro/protocol.hpp:42` `cz_enter` |
| 64 | CZ.EQUIPWIN_MICROSCOPE | `upstream/roBrowserLegacy/src/Engine/MapEngine/Item.js:292` | `clif_parse_ViewPlayerEquip` | 0x02d6 | 已實作 | `ro_client/src/windows/equip_misc_data.hpp:39` `cz_equipwin_microscope` |
| 65 | CZ.EXEC_EXCHANGE_ITEM | `upstream/roBrowserLegacy/src/Engine/MapEngine/Trade.js:181` | `clif_parse_TradeCommit` | 0x00ef | 已實作 | `ro_core/include/ro/protocol.hpp:214` `cz_exec_exchange_item` |
| 66 | CZ.EXIT_ROOM | `upstream/roBrowserLegacy/src/Engine/MapEngine/ChatRoom.js:87` | `clif_parse_ChatLeave` | 0x00e3 | 已實作 | `ro_core/include/ro/protocol.hpp:230` `cz_exit_room` |
| 67 | CZ.GRADE_ENCHANT_CLOSE_UI | `upstream/roBrowserLegacy/src/UI/Components/EnchantGrade/EnchantGrade.js:268` | `clif_parse_enchantgrade_close` | 0x0b5c | 已實作 | `ro_client/src/windows/shop_enchant_data.hpp:64` `cz_grade_enchant_close_ui` |
| 68 | CZ.GRADE_ENCHANT_REQ | `upstream/roBrowserLegacy/src/UI/Components/EnchantGrade/EnchantGrade.js:868` | `clif_parse_enchantgrade_start` | 0x0b5b | 已實作 | `ro_client/src/windows/shop_enchant_data.hpp:63` `cz_grade_enchant_request` |
| 69 | CZ.GRADE_ENCHANT_SELECT_EQUIPMENT | `upstream/roBrowserLegacy/src/UI/Components/EnchantGrade/EnchantGrade.js:363` | `clif_parse_enchantgrade_add` | 0x0b59 | 已實作 | `ro_client/src/windows/shop_enchant_data.hpp:61` `cz_grade_enchant_select_equipment` |
| 70 | CZ.GROUPINFO_CHANGE_V2 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Group.js:179` | `clif_parse_PartyChangeOption` | 0x0102, 0x07d7 | 已實作 | `ro_client/src/windows/social_data.hpp:32`（送 0x07d7） |
| 71 | CZ.GUILD_CHAT | `upstream/roBrowserLegacy/src/Engine/MapEngine.js:1015` | `clif_parse_GuildMessage` | 0x017e | 已實作 | `ro_core/include/ro/protocol.hpp:278` `cz_guild_chat` |
| 72 | CZ.GUILD_NOTICE | `upstream/roBrowserLegacy/src/Engine/MapEngine/Guild.js:414` | `clif_parse_GuildChangeNotice` | 0x016e | 已實作 | `ro_core/include/ro/protocol.hpp:282` `cz_guild_notice` |
| 73 | CZ.HBT | `upstream/roBrowserLegacy/src/Engine/MapEngine.js:205` |  |  | 不適用 | roBrowser 的 0x0844 心跳只在設定 `sec_HBT` 時送；rathena 的 0x0844 是開商城（`clif_parse_cashshop_open_request`） |
| 74 | CZ.INPUT_EDITDLG | `upstream/roBrowserLegacy/src/Engine/MapEngine/NPC.js:148` | `clif_parse_NpcAmountInput` | 0x0143 | 已實作 | `ro_core/include/ro/protocol.hpp:143` `cz_input_editdlg` |
| 75 | CZ.INPUT_EDITDLGSTR | `upstream/roBrowserLegacy/src/Engine/MapEngine/NPC.js:142` | `clif_parse_NpcStringInput` | 0x01d5 | 已實作 | `ro_core/include/ro/protocol.hpp:146` `cz_input_editdlgstr` |
| 76 | CZ.INVENTORY_TAB | `upstream/roBrowserLegacy/src/UI/Components/Inventory/InventoryCommon.js:1436` | `clif_parse_MoveItem` | 0x0907 | 已實作 | `ro_client/src/windows/shops_inv_data.cpp:199` |
| 77 | CZ.ITEMLISTWIN_RES | `upstream/roBrowserLegacy/src/Engine/MapEngine/Item.js:559` | `clif_parse_ItemListWindowSelected` | 0x0281, 0x07e4, 0x0868, 0x0870… | 已實作 | `ro_client/src/windows/shops_inv_data.cpp:210`（送 0x07e4） |
| 78 | CZ.ITEMLISTWIN_RES2 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Item.js:557` | `clif_parse_ItemListWindowSelected` | 0x07e4 | 已實作 | roBrowser `Item.js:556-560` 在 PACKETVER ≥ 20180307 改用 RES2 這個名稱，rathena 只登記 0x07e4（`upstream/rathena/src/map/clif_packetdb.hpp:1268`）；ro_client 送的就是它，見 #77 |
| 79 | CZ.ITEM_CREATE | `upstream/roBrowserLegacy/src/Controls/ProcessCommand.js:765` | `clif_parse_GM_Item_Monster` | 0x013f, 0x09ce | 已實作 | `ro_client/src/windows/coverage_extras.hpp:34` `cz_item_create` |
| 80 | CZ.ITEM_PICKUP | `upstream/roBrowserLegacy/src/Controls/EntityControl.js:165`（共 3 處） | `clif_parse_ActionRequest`、`clif_parse_ChangeDir`… | 0x0072, 0x007e, 0x0085, 0x0089… | 已實作 | `ro_core/include/ro/protocol.hpp:79` `cz_item_pickup` |
| 81 | CZ.ITEM_PICKUP2 | `upstream/roBrowserLegacy/src/Controls/EntityControl.js:163`（共 3 處） | `clif_parse_TakeItem` | 0x00f5, 0x0362, 0x0865, 0x089f… | 已實作 | `ro_core/include/ro/protocol.hpp:79` `cz_item_pickup` |
| 82 | CZ.ITEM_REFORM | `upstream/roBrowserLegacy/src/UI/Components/ItemReform/ItemReform.js:717` | `clif_parse_item_reform_start` | 0x0b91 | 已實作 | `ro_client/src/windows/shop_enchant_data.hpp:69` `cz_item_reform` |
| 83 | CZ.ITEM_THROW | `upstream/roBrowserLegacy/src/Engine/MapEngine.js:1245` | `clif_parse_ActionRequest`、`clif_parse_ChangeDir`… | 0x0072, 0x007e, 0x0085, 0x0089… | 已實作 | `ro_core/include/ro/protocol.hpp:157` `cz_item_throw` |
| 84 | CZ.ITEM_THROW2 | `upstream/roBrowserLegacy/src/Engine/MapEngine.js:1243` | `clif_parse_DropItem` | 0x0116, 0x0363, 0x0891, 0x089e | 已實作 | `ro_core/include/ro/protocol.hpp:157` `cz_item_throw` |
| 85 | CZ.JOIN_GUILD | `upstream/roBrowserLegacy/src/Engine/MapEngine/Guild.js:1067` | `clif_parse_GuildReplyInvite` | 0x016b | 已實作 | `ro_core/include/ro/protocol.hpp:277` `cz_join_guild` |
| 86 | CZ.LOCALBROADCAST | `upstream/roBrowserLegacy/src/Controls/ProcessCommand.js:659`（共 2 處） | `clif_parse_LocalBroadcast` | 0x019c | 已實作 | `ro_client/src/windows/coverage_extras.hpp:32` `cz_localbroadcast` |
| 87 | CZ.MAIL_ADD_ITEM | `upstream/roBrowserLegacy/src/Engine/MapEngine/Mail.js:67` | `clif_parse_Mail_setattach` | 0x0247, 0x0a04 | 已實作 | `ro_client/src/windows/mail_refine_data.hpp:44` `cz_req_add_item_to_mail` |
| 88 | CZ.MAIL_DELETE | `upstream/roBrowserLegacy/src/Engine/MapEngine/Mail.js:128` | `clif_parse_Mail_delete` | 0x0243, 0x09f5 | 已實作 | `ro_client/src/windows/mail_refine_data.hpp:39` `cz_req_delete_mail` |
| 89 | CZ.MAIL_GET_ITEM | `upstream/roBrowserLegacy/src/Engine/MapEngine/Mail.js:79` | `clif_parse_Mail_getattach` | 0x0244, 0x09f1, 0x09f3 | 已實作 | `ro_client/src/windows/mail_refine_data.hpp:37` `cz_req_item_from_mail` |
| 90 | CZ.MAIL_GET_LIST | `upstream/roBrowserLegacy/src/Engine/MapEngine/Mail.js:89` | `clif_parse_Mail_refreshinbox` | 0x023f, 0x09e8, 0x09ee, 0x09ef… | 已實作 | `ro_client/src/windows/mail_refine_data.hpp:30` `cz_refresh_mail_list2` |
| 91 | CZ.MAIL_OPEN | `upstream/roBrowserLegacy/src/Engine/MapEngine/Mail.js:112` | `clif_parse_Mail_read` | 0x0241, 0x09ea | 已實作 | `ro_client/src/windows/mail_refine_data.hpp:33` `cz_req_read_mail` |
| 92 | CZ.MAIL_RESET_ITEM | `upstream/roBrowserLegacy/src/Engine/MapEngine/Mail.js:49` | `clif_parse_Mail_winopen` | 0x0246, 0x0a06 | 已實作 | `ro_client/src/windows/mail_refine_data.hpp:46` `cz_req_remove_item_mail` |
| 93 | CZ.MAIL_SEND | `upstream/roBrowserLegacy/src/Engine/MapEngine/Mail.js:30` | `clif_parse_Mail_send` | 0x0248, 0x09ec, 0x0a6e | 已實作 | `ro_client/src/windows/mail_refine_data.hpp:50` `cz_req_write_mail2` |
| 94 | CZ.MAKE_GROUP | `upstream/roBrowserLegacy/src/Engine/MapEngine/Group.js:84` | `clif_parse_CreateParty` | 0x01e8 | 已實作 | `ro_core/include/ro/protocol.hpp:192` `cz_make_group2`（以 CZ_MAKE_GROUP2 涵蓋） |
| 95 | CZ.MAKE_GROUP2 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Group.js:102` | `clif_parse_CreateParty2` | 0x01e8 | 已實作 | `ro_core/include/ro/protocol.hpp:192` `cz_make_group2` |
| 96 | CZ.MER_COMMAND | `upstream/roBrowserLegacy/src/Engine/MapEngine/Mercenary.js:148` | `clif_parse_mercenary_action` | 0x029f | 已實作 | `ro_client/src/ui/window_data.hpp:42` `cz_mer_command` |
| 97 | CZ.MOVETO_MAP | `upstream/roBrowserLegacy/src/Controls/ProcessCommand.js:684`（共 2 處） | `clif_parse_MapMove` | 0x0140 | 已實作 | `ro_client/src/windows/coverage_extras.hpp:32` `cz_moveto_map` |
| 98 | CZ.MOVE_ITEM_FROM_BODY_TO_CART | `upstream/roBrowserLegacy/src/Engine/MapEngine/Item.js:480` | `clif_parse_PutItemToCart` | 0x0126 | 已實作 | `ro_core/include/ro/protocol.hpp:253` `cz_move_item_from_body_to_cart` |
| 99 | CZ.MOVE_ITEM_FROM_BODY_TO_STORE | `upstream/roBrowserLegacy/src/Engine/MapEngine/Storage.js:108` | `clif_parse_MoveToKafra` | 0x0094, 0x0364, 0x07ec, 0x086c… | 已實作 | `ro_core/include/ro/protocol.hpp:183` `cz_move_item_to_store` |
| 100 | CZ.MOVE_ITEM_FROM_BODY_TO_STORE2 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Storage.js:106` | `clif_parse_MoveToKafra` | 0x0094, 0x0364, 0x07ec, 0x086c… | 已實作 | `ro_core/include/ro/protocol.hpp:183` `cz_move_item_to_store` |
| 101 | CZ.MOVE_ITEM_FROM_CART_TO_BODY | `upstream/roBrowserLegacy/src/Engine/MapEngine/Item.js:469` | `clif_parse_GetItemFromCart` | 0x0127 | 已實作 | `ro_core/include/ro/protocol.hpp:254` `cz_move_item_from_cart_to_body` |
| 102 | CZ.MOVE_ITEM_FROM_CART_TO_STORE | `upstream/roBrowserLegacy/src/Engine/MapEngine/Storage.js:120` | `clif_parse_MoveToKafraFromCart` | 0x0129 | 已實作 | `ro_core/src/protocol.cpp:1189` `encode_cart_to_storage` |
| 103 | CZ.MOVE_ITEM_FROM_STORE_TO_BODY | `upstream/roBrowserLegacy/src/Engine/MapEngine/Storage.js:139` | `clif_parse_MoveFromKafra` | 0x00f7, 0x0365, 0x0861, 0x0874… | 已實作 | `ro_core/include/ro/protocol.hpp:184` `cz_move_item_from_store` |
| 104 | CZ.MOVE_ITEM_FROM_STORE_TO_BODY2 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Storage.js:137` | `clif_parse_MoveFromKafra` | 0x00f7, 0x0365, 0x0861, 0x0874… | 已實作 | `ro_core/include/ro/protocol.hpp:184` `cz_move_item_from_store` |
| 105 | CZ.MOVE_ITEM_FROM_STORE_TO_CART | `upstream/roBrowserLegacy/src/Engine/MapEngine/Storage.js:151` | `clif_parse_MoveFromKafraToCart` | 0x0128 | 已實作 | `ro_core/src/protocol.cpp:1186` `encode_storage_to_cart` |
| 106 | CZ.NOTIFY_ACTORINIT | `upstream/roBrowserLegacy/src/Engine/MapEngine.js:757` | `clif_parse_LoadEndAck` | 0x007d | 已實作 | `ro_core/include/ro/protocol.hpp:47` `cz_notify_actorinit` |
| 107 | CZ.NPC_BARTER_MARKET_CLOSE | `upstream/roBrowserLegacy/src/UI/Components/NpcStore/NpcStore.js:1266` | `clif_parse_barter_close` | 0x0b12 | 已實作 | `ro_client/src/windows/shops_inv_data.cpp:513` |
| 108 | CZ.NPC_BARTER_MARKET_PURCHASE | `upstream/roBrowserLegacy/src/Engine/MapEngine/Store.js:125` | `clif_parse_barter_buy` | 0x0b0f | 已實作 | `ro_client/src/windows/shops_inv_data.cpp:160` |
| 109 | CZ.NPC_EXPANDED_BARTER_MARKET_CLOSE | `upstream/roBrowserLegacy/src/UI/Components/NpcStore/NpcStore.js:1269` | `clif_parse_barter_extended_close` | 0x0b58 | 已實作 | `ro_client/src/windows/shops_inv_data.cpp:514` |
| 110 | CZ.NPC_EXPANDED_BARTER_MARKET_PURCHASE | `upstream/roBrowserLegacy/src/Engine/MapEngine/Store.js:153` | `clif_parse_barter_extended_buy` | 0x0b57 | 已實作 | `ro_client/src/windows/shops_inv_data.cpp:173` |
| 111 | CZ.NPC_MARKET_CLOSE | `upstream/roBrowserLegacy/src/UI/Components/NpcStore/NpcStore.js:1261` | `clif_parse_NPCMarketClosed` | 0x09d8 | 已實作 | `ro_client/src/windows/shops_inv_data.cpp:512` |
| 112 | CZ.NPC_MARKET_PURCHASE | `upstream/roBrowserLegacy/src/Engine/MapEngine/Store.js:476` | `clif_parse_NPCMarketPurchase` | 0x09d6 | 已實作 | `ro_client/src/windows/shops_inv_data.cpp:149` |
| 113 | CZ.NPC_TRADE_QUIT | `upstream/roBrowserLegacy/src/UI/Components/NpcStore/NpcStore.js:1272` | `clif_parse_NPCShopClosed` | 0x09d4 | 已實作 | `ro_client/src/windows/shops_inv_data.cpp:523`（一般商店）、`:515`（點數商店） |
| 114 | CZ.OPEN_ALL_RODEX | `upstream/roBrowserLegacy/src/Engine/MapEngine/Rodex.js:179` | `clif_parse_Mail_refreshinbox` | 0x023f, 0x09e8, 0x09ee, 0x09ef… | 已實作 | `ro_client/src/windows/mail_refine_data.hpp:29` `cz_open_mailbox2` |
| 115 | CZ.OPEN_RODEXBOX | `upstream/roBrowserLegacy/src/Engine/MapEngine/Rodex.js:29` | `clif_parse_Mail_refreshinbox` | 0x023f, 0x09e8, 0x09ee, 0x09ef… | 已實作 | `ro_client/src/windows/mail_refine_data.hpp:29` `cz_open_mailbox2` |
| 116 | CZ.PARTY_JOIN_REQ | `upstream/roBrowserLegacy/src/Engine/MapEngine/Group.js:127` | `clif_parse_ActionRequest`、`clif_parse_ChangeDir`… | 0x0072, 0x0085, 0x0089, 0x008c… | 已實作 | `ro_core/include/ro/protocol.hpp:193` `cz_party_join_req` |
| 117 | CZ.PARTY_JOIN_REQ_ACK | `upstream/roBrowserLegacy/src/Engine/MapEngine/Group.js:457` | `clif_parse_ReplyPartyInvite2` | 0x02c7 | 已實作 | `ro_core/include/ro/protocol.hpp:194` `cz_party_join_req_ack` |
| 118 | CZ.PC_BUY_CASH_POINT_ITEM | `upstream/roBrowserLegacy/src/Engine/MapEngine/Store.js:43` | `clif_parse_npccashshop_buy` | 0x0288 | 已實作 | `ro_client/src/windows/shops_inv_data.cpp:185` |
| 119 | CZ.PC_CASH_POINT_ITEMLIST | `upstream/roBrowserLegacy/src/Engine/MapEngine.js:767` | `clif_parse_cashshop_list_request` | 0x08c9 | 已實作 | `ro_client/src/windows/shop_enchant_data.hpp:39` `cz_pc_cash_point_itemlist` |
| 120 | CZ.PC_PURCHASE_ITEMLIST | `upstream/roBrowserLegacy/src/Engine/MapEngine/Store.js:101`（共 2 處） | `clif_parse_NpcBuyListSend` | 0x00c8 | 已實作 | `ro_core/include/ro/protocol.hpp:171` `cz_pc_purchase_itemlist` |
| 121 | CZ.PC_PURCHASE_ITEMLIST_FROMMC | `upstream/roBrowserLegacy/src/Engine/MapEngine/Store.js:355` | `clif_parse_PurchaseReq` | 0x0134 | 不適用 | 舊版露天商店購買；20260219 的 client 送 CZ_PC_PURCHASE_ITEMLIST_FROMMC2 0x0801（ro_client 已實作並實機測過，見 [live-verify.md](../../archive/ro-client-features/live-verify.md)），roBrowser 也依 PACKETVER 選新版 |
| 122 | CZ.PC_PURCHASE_ITEMLIST_FROMMC2 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Store.js:349`（共 2 處） | `clif_parse_PurchaseReq2` | 0x0801 | 已實作 | `ro_core/include/ro/protocol.hpp:264` `cz_pc_purchase_itemlist_frommc2` |
| 123 | CZ.PC_SELL_ITEMLIST | `upstream/roBrowserLegacy/src/Engine/MapEngine/Store.js:293`（共 2 處） | `clif_parse_NpcSellListSend` | 0x00c9 | 已實作 | `ro_core/include/ro/protocol.hpp:172` `cz_pc_sell_itemlist` |
| 124 | CZ.PET_ACT | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:900`（共 7 處） | `clif_parse_SendEmotion` | 0x01a9 | 已實作 | 餵食兩處在 `ro_client/src/windows/social_data.hpp:51`；普攻、攻擊技能、HP 危險、HP 歸零、升級五處在 `pet_talk.hpp:66`，見 [final-polish.md](../../archive/ro-client-features/final-polish.md) |
| 125 | CZ.PET_EVOLUTION | `upstream/roBrowserLegacy/src/UI/Components/PetEvolution/PetEvolution.js:246` | `clif_parse_pet_evolution` | 0x09fb | 已實作 | `ro_client/src/windows/companion_data.hpp:32` `cz_pet_evolution` |
| 126 | CZ.PING | `upstream/roBrowserLegacy/src/Engine/CharEngine.js:172` |  | 0x0187 | 已實作 | `ro_core/src/protocol.cpp:313` `encode_char_ping`，`ro_core/src/char_select.cpp:367` 定時送出 |
| 127 | CZ.PING_LIVE | `upstream/roBrowserLegacy/src/Engine/MapEngine.js:473` | `clif_parse_dull` | 0x08dd, 0x09e9, 0x0b1c, 0x0b4c… | 已實作 | `ro_client/src/windows/coverage_extras.hpp:47` `cz_ping_live` |
| 128 | CZ.PRIVATE_AIRSHIP_REQUEST | `upstream/roBrowserLegacy/src/UI/Components/PrivateAirship/PrivateAirship.js:338` | `clif_parse_private_airship_request` | 0x0a49 | 已實作 | `ro_client/src/windows/partials_data.hpp:24` `cz_private_airship_request` |
| 129 | CZ.PROGRESS | `upstream/roBrowserLegacy/src/Engine/MapEngine/NPC.js:319` | `clif_parse_progressbar` | 0x02f1 | 已實作 | `ro_client/src/windows/coverage_extras.hpp:45` `cz_progress` |
| 130 | CZ.RANDOM_COMBINE_ITEM_UI_CLOSE | `upstream/roBrowserLegacy/src/UI/Components/LaphineSys/LaphineSys.js:406` | `clif_parse_laphine_synthesis_close` | 0x0a70 | 已實作 | `ro_client/src/windows/shop_enchant_data.hpp:85` `cz_random_combine_item_ui_close` |
| 131 | CZ.RANDOM_UPGRADE_ITEM_UI_CLOSE | `upstream/roBrowserLegacy/src/UI/Components/LaphineUpg/LaphineUpg.js:432` | `clif_parse_laphine_upgrade_close` | 0x0ab5 | 已實作 | `ro_client/src/windows/shop_enchant_data.hpp:87` `cz_random_upgrade_item_ui_close` |
| 132 | CZ.RANKING | `upstream/roBrowserLegacy/src/Controls/ProcessCommand.js:532`（共 3 處） | `clif_parse_ranklist` | 0x097c | 已實作 | `ro_client/src/windows/coverage_extras.hpp:28` `cz_req_ranking` |
| 133 | CZ.RECALL | `upstream/roBrowserLegacy/src/Controls/ProcessCommand.js:723` | `clif_parse_GMRecall` | 0x01bc, 0x01bd | 已實作 | `ro_client/src/windows/coverage_extras.hpp:33` `cz_recall` |
| 134 | CZ.RECALL_GID | `upstream/roBrowserLegacy/src/Controls/ProcessCommand.js:711` | `clif_parse_GMRecall` | 0x01bc, 0x01bd | 已實作 | `ro_client/src/windows/coverage_extras.hpp:33` `cz_recall_gid` |
| 135 | CZ.RECV_ROULETTE_ITEM | `upstream/roBrowserLegacy/src/UI/Components/Roulette/Roulette.js:412` | `clif_parse_roulette_item` | 0x0a21 | 已實作 | `ro_client/src/windows/shop_enchant_data.hpp:55` `cz_recv_roulette_item` |
| 136 | CZ.REFINING_SELECT_ITEM | `upstream/roBrowserLegacy/src/UI/Components/Refine/Refine.js:475` | `clif_parse_refineui_add` | 0x0aa1 | 已實作 | `ro_client/src/windows/mail_refine_data.hpp:55` `cz_refining_select_item` |
| 137 | CZ.REGISTER_GUILD_EMBLEM_IMG | `upstream/roBrowserLegacy/src/Engine/MapEngine/Guild.js:644` | `clif_parse_GuildChangeEmblem` | 0x0153 | 已實作 | `ro_core/include/ro/protocol.hpp:337` `cz_register_guild_emblem_img` |
| 138 | CZ.REG_CHANGE_GUILD_POSITIONINFO | `upstream/roBrowserLegacy/src/Engine/MapEngine/Guild.js:389` | `clif_parse_GuildChangePositionInfo` | 0x0161 | 已實作 | `ro_core/include/ro/protocol.hpp:327` `cz_reg_change_guild_positioninfo` |
| 139 | CZ.REMEMBER_WARPPOINT | `upstream/roBrowserLegacy/src/Controls/ProcessCommand.js:388` | `clif_parse_RequestMemo` | 0x011d | 已實作 | `ro_client/src/windows/coverage_extras.hpp:29` `cz_remember_warppoint` |
| 140 | CZ.REMOVE_AID | `upstream/roBrowserLegacy/src/Controls/ProcessCommand.js:796` | `clif_parse_GMShift` | 0x01ba, 0x01bb | 已實作 | `ro_client/src/windows/coverage_extras.hpp:33` `cz_remove_aid` |
| 141 | CZ.RENAME_MER | `upstream/roBrowserLegacy/src/Engine/MapEngine/Homun.js:314` | `clif_parse_ChangeHomunculusName` | 0x0231 | 已實作 | `ro_client/src/ui/window_data.hpp:39` `cz_rename_mer` |
| 142 | CZ.RENAME_PET | `upstream/roBrowserLegacy/src/Engine/MapEngine/Pet.js:354` | `clif_parse_ChangePetName` | 0x01a5 | 已實作 | `ro_client/src/ui/window_data.hpp:34` `cz_rename_pet` |
| 143 | CZ.REQMAKINGITEM | `upstream/roBrowserLegacy/src/Engine/MapEngine/Item.js:528` | `clif_parse_ProduceMix` | 0x018e | 已實作 | `ro_client/src/windows/equip_misc_data.hpp:54` `cz_reqmakingitem` |
| 144 | CZ.REQNAME | `upstream/roBrowserLegacy/src/Controls/EntityControl.js:110`（共 2 處） | `clif_parse_ActionRequest`、`clif_parse_DropItem`… | 0x0072, 0x007e, 0x0089, 0x008c… | 已實作 | `ro_core/include/ro/protocol.hpp:284` `cz_reqname` |
| 145 | CZ.REQNAME2 | `upstream/roBrowserLegacy/src/Controls/EntityControl.js:108`（共 2 處） | `clif_parse_GetCharNameRequest` | 0x008c, 0x0368, 0x088a, 0x0898… | 已實作 | `ro_core/include/ro/protocol.hpp:284` `cz_reqname` |
| 146 | CZ.REQNAME_BYGID | `upstream/roBrowserLegacy/src/DB/System/OwnerNameResolver.js:36` | `clif_parse_SolveCharName` | 0x00a2, 0x0369, 0x0884, 0x094c | 已實作 | `ro_client/src/windows/social_data.hpp:58`（送 0x0369） |
| 147 | CZ.REQNAME_BYGID2 | `upstream/roBrowserLegacy/src/DB/System/OwnerNameResolver.js:34` | `clif_parse_SolveCharName` | 0x00a2, 0x0369, 0x0884, 0x094c | 已實作 | `ro_client/src/windows/social_data.hpp:58`（送 0x0369） |
| 148 | CZ.REQUEST_ACT | `upstream/roBrowserLegacy/src/Controls/EntityControl.js:332`（共 4 處） | `clif_parse_ActionRequest`、`clif_parse_ChangeDir`… | 0x0072, 0x007e, 0x0085, 0x0089… | 已實作 | `ro_core/include/ro/protocol.hpp:64` `cz_request_act` |
| 149 | CZ.REQUEST_ACT2 | `upstream/roBrowserLegacy/src/Controls/EntityControl.js:330`（共 4 處） | `clif_parse_ActionRequest` | 0x0190, 0x0437, 0x088e, 0x08aa | 已實作 | `ro_core/include/ro/protocol.hpp:64` `cz_request_act` |
| 150 | CZ.REQUEST_ACTNPC | `upstream/roBrowserLegacy/src/Engine/MapEngine/Homun.js:289`（共 2 處） | `clif_parse_HomAttack` | 0x0233 | 已實作 | `ro_client/src/windows/companion_data.hpp:29` `cz_request_actnpc` |
| 151 | CZ.REQUEST_CHAT | `upstream/roBrowserLegacy/src/Engine/MapEngine.js:1019` | `clif_parse_ChangeDir`、`clif_parse_GetCharNameRequest`… | 0x0085, 0x008c, 0x0090, 0x009f… | 已實作 | `ro_core/include/ro/protocol.hpp:122` `cz_request_chat` |
| 152 | CZ.REQUEST_CHAT_PARTY | `upstream/roBrowserLegacy/src/Engine/MapEngine.js:1013` | `clif_parse_PartyMessage` | 0x0108 | 已實作 | `ro_core/include/ro/protocol.hpp:197` `cz_request_chat_party` |
| 153 | CZ.REQUEST_MOVE | `upstream/roBrowserLegacy/src/Controls/EntityControl.js:176`（共 13 處） | `clif_parse_ActionRequest`、`clif_parse_ChangeDir`… | 0x0072, 0x007e, 0x0085, 0x0089… | 已實作 | `ro_core/include/ro/protocol.hpp:52` `cz_request_move` |
| 154 | CZ.REQUEST_MOVE2 | `upstream/roBrowserLegacy/src/Controls/EntityControl.js:174`（共 13 處） | `clif_parse_WalkToXY` | 0x00a7, 0x035f, 0x0881, 0x0953 | 已實作 | `ro_core/include/ro/protocol.hpp:52` `cz_request_move` |
| 155 | CZ.REQUEST_MOVENPC | `upstream/roBrowserLegacy/src/Engine/MapEngine/Homun.js:300`（共 6 處） | `clif_parse_HomMoveTo` | 0x0232 | 已實作 | `ro_client/src/windows/companion_data.hpp:29` `cz_request_movenpc` |
| 156 | CZ.REQUEST_MOVETOOWNER | `upstream/roBrowserLegacy/src/Engine/MapEngine/Homun.js:279`（共 2 處） | `clif_parse_HomMoveToMaster` | 0x0234 | 已實作 | `ro_client/src/windows/companion_data.hpp:30` `cz_request_movetoowner` |
| 157 | CZ.REQUEST_PERFECT_ENCHANT | `upstream/roBrowserLegacy/src/UI/Components/Enchant/Enchant.js:1593` | `clif_parse_enchantwindow_perfect` | 0x0b9c | 已實作 | `ro_client/src/windows/shop_enchant_data.hpp:72` `cz_request_perfect_enchant` |
| 158 | CZ.REQUEST_QUIT | `upstream/roBrowserLegacy/src/Engine/MapEngine.js:847` |  |  | 不適用 | rathena 的 0x0082 沒有處理函式（`clif_packetdb.hpp` `packet(0x0082,2)`）；ro_client 離開用 0x018a（`ro_client/src/windows/equip_misc_data.hpp:37`） |
| 159 | CZ.REQUEST_RANDOM_ENCHANT | `upstream/roBrowserLegacy/src/UI/Components/Enchant/Enchant.js:1578` | `clif_parse_enchantwindow_general` | 0x0b9b | 已實作 | `ro_client/src/windows/shop_enchant_data.hpp:71` `cz_request_random_enchant` |
| 160 | CZ.REQUEST_RESET_ENCHANT | `upstream/roBrowserLegacy/src/UI/Components/Enchant/Enchant.js:1607` | `clif_parse_enchantwindow_reset` | 0x0b9e | 已實作 | `ro_client/src/windows/shop_enchant_data.hpp:74` `cz_request_reset_enchant` |
| 161 | CZ.REQUEST_TIME | `upstream/roBrowserLegacy/src/Engine/MapEngine.js:215` | `clif_parse_ActionRequest`、`clif_parse_ChangeDir`… | 0x0072, 0x007e, 0x0085, 0x0089… | 已實作 | `ro_core/include/ro/protocol.hpp:48` `cz_request_time` |
| 162 | CZ.REQUEST_TIME2 | `upstream/roBrowserLegacy/src/Engine/MapEngine.js:213` | `clif_parse_TickSend` | 0x0089, 0x0360, 0x0887 | 已實作 | `ro_core/include/ro/protocol.hpp:48` `cz_request_time` |
| 163 | CZ.REQUEST_UPGRADE_ENCHANT | `upstream/roBrowserLegacy/src/UI/Components/Enchant/Enchant.js:1602` | `clif_parse_enchantwindow_upgrade` | 0x0b9d | 已實作 | `ro_client/src/windows/shop_enchant_data.hpp:73` `cz_request_upgrade_enchant` |
| 164 | CZ.REQ_ACH_REWARD | `upstream/roBrowserLegacy/src/UI/Components/Achievement/Achievement.js:129` | `clif_parse_AchievementCheckReward` | 0x0a25 | 已實作 | `ro_client/src/windows/world_info_data.hpp:31` `cz_req_ach_reward` |
| 165 | CZ.REQ_ADD_ITEM_RODEX | `upstream/roBrowserLegacy/src/Engine/MapEngine/Item.js:491`（共 2 處） | `clif_parse_Mail_setattach` | 0x0247, 0x0a04 | 已實作 | `ro_client/src/windows/mail_refine_data.hpp:44` `cz_req_add_item_to_mail` |
| 166 | CZ.REQ_ADD_NEW_EMBLEM | `upstream/roBrowserLegacy/src/Engine/MapEngine/Guild.js:612` | `clif_parse_GuildChangeEmblem2` | 0x0b46 | 已實作 | `ro_client/src/windows/social_data.hpp:40`；先 POST 到 web server `/emblem/upload` |
| 167 | CZ.REQ_ALLY_GUILD | `upstream/roBrowserLegacy/src/Engine/MapEngine/Guild.js:473` | `clif_parse_GuildRequestAlliance` | 0x0170 | 已實作 | `ro_core/include/ro/protocol.hpp:351` `cz_req_ally_guild` |
| 168 | CZ.REQ_APPLY_MACRO_DETECTOR | `upstream/roBrowserLegacy/src/Engine/MapEngine/Captcha.js:251` | `clif_parse_macro_reporter_ack` | 0x0a56 | 已實作 | `ro_client/src/windows/world_info_data.hpp:55` `cz_req_apply_macro_detector` |
| 169 | CZ.REQ_BANKING_CHECK | `upstream/roBrowserLegacy/src/Engine/MapEngine/Bank.js:27` | `clif_parse_BankCheck` | 0x09ab | 已實作 | `ro_client/src/windows/world_info_data.hpp:34` `cz_req_banking_check` |
| 170 | CZ.REQ_BANKING_DEPOSIT | `upstream/roBrowserLegacy/src/UI/Components/Bank/Bank.js:206` | `clif_parse_BankDeposit` | 0x09a7 | 已實作 | `ro_client/src/windows/world_info_data.hpp:35` `cz_req_banking_deposit` |
| 171 | CZ.REQ_BANKING_WITHDRAW | `upstream/roBrowserLegacy/src/UI/Components/Bank/Bank.js:253` | `clif_parse_BankWithdraw` | 0x09a9 | 已實作 | `ro_client/src/windows/world_info_data.hpp:35` `cz_req_banking_withdraw` |
| 172 | CZ.REQ_BANK_CLOSE | `upstream/roBrowserLegacy/src/UI/Components/Bank/Bank.js:362` | `clif_parse_BankClose` | 0x09b8 | 已實作 | `ro_client/src/windows/world_info_data.hpp:33` `cz_req_close_banking` |
| 173 | CZ.REQ_BANK_OPEN | `upstream/roBrowserLegacy/src/UI/Components/Bank/Bank.js:353` | `clif_parse_BankOpen` | 0x09b6 | 已實作 | `ro_client/src/windows/world_info_data.hpp:33` `cz_req_open_banking` |
| 174 | CZ.REQ_BAN_GUILD | `upstream/roBrowserLegacy/src/Engine/MapEngine/Guild.js:518` | `clif_parse_GuildExpulsion` | 0x015b | 已實作 | `ro_core/include/ro/protocol.hpp:281` `cz_req_ban_guild` |
| 175 | CZ.REQ_BUY_FROMMC | `upstream/roBrowserLegacy/src/Controls/EntityControl.js:404` | `clif_parse_VendingListReq` | 0x0130 | 已實作 | `ro_core/include/ro/protocol.hpp:263` `cz_req_buy_frommc` |
| 176 | CZ.REQ_CANCEL_WRITE_RODEX | `upstream/roBrowserLegacy/src/Engine/MapEngine/Rodex.js:127` | `clif_parse_Mail_cancelwrite` | 0x0a03 | 已實作 | `ro_client/src/windows/mail_refine_data.hpp:43` `cz_req_cancel_write_mail` |
| 177 | CZ.REQ_CARTOFF | `upstream/roBrowserLegacy/src/Engine/MapEngine.js:1054`（共 2 處） | `clif_parse_RemoveOption` | 0x012a, 0x0b35 | 已實作 | `ro_client/src/effects/entity_fx.hpp:43` `cz_req_cartoff`；裝備視窗「卸下」按鈕送 0x012a（0x0b35 是同一個處理函式），[entity-fx.md](../../archive/ro-client-features/entity-fx.md) |
| 178 | CZ.REQ_CHANGECART | `upstream/roBrowserLegacy/src/UI/Components/ChangeCart/ChangeCart.js:96` | `clif_parse_ChangeCart` | 0x01af | 已實作 | `ro_client/src/windows/shop_enchant_data.hpp:92` `cz_req_changecart` |
| 179 | CZ.REQ_CHANGE_MEMBERPOS | `upstream/roBrowserLegacy/src/Engine/MapEngine/Guild.js:401` | `clif_parse_GuildChangeMemberPosition` | 0x0155 | 已實作 | `ro_core/include/ro/protocol.hpp:324` `cz_req_change_memberpos` |
| 180 | CZ.REQ_CHANGE_TITLE | `upstream/roBrowserLegacy/src/UI/Components/Equipment/EquipmentCommon.js:1040` | `clif_parse_change_title` | 0x0a2e | 已實作 | `ro_client/src/windows/social_data.hpp:47` |
| 181 | CZ.REQ_CHECK_ATTENDANCE | `upstream/roBrowserLegacy/src/UI/Components/CheckAttendance/CheckAttendance.js:278` | `clif_parse_attendance_request` | 0x0aef | 已實作 | `ro_client/src/windows/world_info_data.hpp:38` `cz_req_check_attendance` |
| 182 | CZ.REQ_CLICK_TO_BUYING_STORE | `upstream/roBrowserLegacy/src/Controls/EntityControl.js:398` | `clif_parse_ActionRequest`、`clif_parse_ChangeDir`… | 0x0072, 0x007e, 0x0085, 0x0089… | 已實作 | `ro_core/include/ro/protocol.hpp:293` `cz_req_click_to_buying_store` |
| 183 | CZ.REQ_CLOSESTORE | `upstream/roBrowserLegacy/src/UI/Components/VendingShop/VendingShop.js:635` | `clif_parse_CloseVending` | 0x012e | 已實作 | `ro_core/include/ro/protocol.hpp:262` `cz_req_closestore` |
| 184 | CZ.REQ_CLOSE_BUYING_STORE | `upstream/roBrowserLegacy/src/UI/Components/VendingShop/VendingShop.js:637` | `clif_parse_ActionRequest`、`clif_parse_FriendsListAdd`… | 0x0072, 0x007e, 0x0089, 0x008c… | 已實作 | `ro_core/include/ro/protocol.hpp:291` `cz_req_close_buying_store` |
| 185 | CZ.REQ_CLOSE_ROULETTE | `upstream/roBrowserLegacy/src/Engine/MapEngine/Roulette.js:36`（共 2 處） | `clif_parse_roulette_close` | 0x0a1d | 已實作 | `ro_client/src/windows/shop_enchant_data.hpp:52` `cz_req_close_roulette` |
| 186 | CZ.REQ_DELETE_RELATED_GUILD | `upstream/roBrowserLegacy/src/Engine/MapEngine/Guild.js:558` | `clif_parse_GuildDelAlliance` | 0x0183 | 已實作 | `ro_core/include/ro/protocol.hpp:357` `cz_req_delete_related_guild` |
| 187 | CZ.REQ_DELETE_RODEX | `upstream/roBrowserLegacy/src/Engine/MapEngine/Rodex.js:116` | `clif_parse_Mail_delete` | 0x0243, 0x09f5 | 已實作 | `ro_client/src/windows/mail_refine_data.hpp:39` `cz_req_delete_mail` |
| 188 | CZ.REQ_DISORGANIZE_GUILD | `upstream/roBrowserLegacy/src/Engine/MapEngine/Guild.js:377` | `clif_parse_GuildBreak` | 0x015d | 已實作 | `ro_core/include/ro/protocol.hpp:280` `cz_req_disorganize_guild` |
| 189 | CZ.REQ_EMOTION | `upstream/roBrowserLegacy/src/Controls/ProcessCommand.js:1165`（共 2 處） | `clif_parse_Emotion` | 0x00bf | 已實作 | `ro_core/include/ro/protocol.hpp:176` `cz_req_emotion` |
| 190 | CZ.REQ_ENTER_ROOM | `upstream/roBrowserLegacy/src/Controls/EntityControl.js:410`（共 2 處） | `clif_parse_ChatAddMember` | 0x00d9 | 已實作 | `ro_core/include/ro/protocol.hpp:229` `cz_req_enter_room` |
| 191 | CZ.REQ_EXCHANGE_ITEM | `upstream/roBrowserLegacy/src/Engine/MapEngine/Trade.js:209` | `clif_parse_TradeRequest` | 0x00e4 | 已實作 | `ro_core/include/ro/protocol.hpp:209` `cz_req_exchange_item` |
| 192 | CZ.REQ_EXPEL_GROUP_MEMBER | `upstream/roBrowserLegacy/src/Engine/MapEngine/Group.js:161` | `clif_parse_RemovePartyMember` | 0x0103 | 已實作 | `ro_core/include/ro/protocol.hpp:196` `cz_req_expel_group_member` |
| 193 | CZ.REQ_EXPEL_MEMBER | `upstream/roBrowserLegacy/src/Engine/MapEngine/ChatRoom.js:77` | `clif_parse_KickFromChat` | 0x00e2 | 已實作 | `ro_core/include/ro/protocol.hpp:233` `cz_req_expel_member` |
| 194 | CZ.REQ_EXTEND_BODYITEM_SIZE | `upstream/roBrowserLegacy/src/UI/Components/Inventory/InventoryCommon.js:1700` | `clif_parse_inventory_expansion_confirm` | 0x0b16 | 已實作 | `ro_client/src/windows/shops_inv_data.cpp:542` |
| 195 | CZ.REQ_FULLSWITCH | `upstream/roBrowserLegacy/src/UI/Components/SwitchEquip/SwitchEquip.js:551` | `clif_parse_equipswitch_request` | 0x0a9c | 已實作 | `ro_client/src/windows/equip_misc_data.hpp:49` `cz_req_fullswitch` |
| 196 | CZ.REQ_GENERATE_ROULETTE | `upstream/roBrowserLegacy/src/UI/Components/Roulette/Roulette.js:228` | `clif_parse_roulette_generate` | 0x0a1f | 已實作 | `ro_client/src/windows/shop_enchant_data.hpp:53` `cz_req_generate_roulette` |
| 197 | CZ.REQ_GUILD_EMBLEM_IMG | `upstream/roBrowserLegacy/src/Engine/MapEngine/Guild.js:328` | `clif_parse_GuildRequestEmblem` | 0x0151 | 已實作 | `ro_core/include/ro/protocol.hpp:335` `cz_req_guild_emblem_img` |
| 198 | CZ.REQ_GUILD_MENU | `upstream/roBrowserLegacy/src/Engine/MapEngine/Guild.js:158` | `clif_parse_GuildRequestInfo` | 0x014f | 已實作 | `ro_core/include/ro/protocol.hpp:274` `cz_req_guild_menu` |
| 199 | CZ.REQ_GUILD_MENUINTERFACE | `upstream/roBrowserLegacy/src/Engine/MapEngine/Guild.js:339` | `clif_parse_GuildCheckMaster` | 0x014d | 已實作 | `ro_client/src/windows/social_data.hpp:38` |
| 200 | CZ.REQ_HOSTILE_GUILD | `upstream/roBrowserLegacy/src/Engine/MapEngine/Guild.js:487` | `clif_parse_GuildOpposition` | 0x0180 | 已實作 | `ro_core/include/ro/protocol.hpp:355` `cz_req_hostile_guild` |
| 201 | CZ.REQ_ITEMCOMPOSITION | `upstream/roBrowserLegacy/src/Engine/MapEngine/Item.js:353` | `clif_parse_InsertCard` | 0x017c | 已實作 | `ro_client/src/ui/window_data.hpp:46` `cz_req_itemcomposition` |
| 202 | CZ.REQ_ITEMCOMPOSITION_LIST | `upstream/roBrowserLegacy/src/Engine/MapEngine/Item.js:331` | `clif_parse_UseCard` | 0x017a | 已實作 | `ro_client/src/ui/window_data.hpp:45` `cz_req_itemcomposition_list` |
| 203 | CZ.REQ_ITEMIDENTIFY | `upstream/roBrowserLegacy/src/Engine/MapEngine/Skill.js:379` | `clif_parse_ItemIdentify` | 0x0178 | 已實作 | `ro_client/src/ui/window_data.hpp:44` `cz_req_itemidentify` |
| 204 | CZ.REQ_ITEMREPAIR | `upstream/roBrowserLegacy/src/Engine/MapEngine/Skill.js:615` | `clif_parse_RepairItem` | 0x01fd, 0x0b66 | 已實作 | `ro_client/src/ui/window_data.hpp:50` `cz_req_itemrepair2` |
| 205 | CZ.REQ_ITEM_FROM_RODEX | `upstream/roBrowserLegacy/src/Engine/MapEngine/Rodex.js:103` | `clif_parse_Mail_getattach` | 0x0244, 0x09f1, 0x09f3 | 已實作 | `ro_client/src/windows/mail_refine_data.hpp:37` `cz_req_item_from_mail` |
| 206 | CZ.REQ_JOIN_GROUP | `upstream/roBrowserLegacy/src/Engine/MapEngine/Group.js:131` | `clif_parse_PartyInvite2` | 0x02c4, 0x086d, 0x088d, 0x091c… | 已實作 | `ro_core/include/ro/protocol.hpp:193` `cz_party_join_req` |
| 207 | CZ.REQ_JOIN_GUILD | `upstream/roBrowserLegacy/src/Engine/MapEngine/Guild.js:431` | `clif_parse_GuildInvite` | 0x0168 | 已實作 | `ro_client/src/windows/social_data.hpp:37` |
| 208 | CZ.REQ_JOIN_GUILD2 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Guild.js:461` | `clif_parse_GuildInvite2` | 0x0916 | 已實作 | `ro_core/include/ro/protocol.hpp:279` `cz_req_join_guild2` |
| 209 | CZ.REQ_LEAVE_GROUP | `upstream/roBrowserLegacy/src/Engine/MapEngine/Group.js:146` | `clif_parse_LeaveParty` | 0x0100 | 已實作 | `ro_core/include/ro/protocol.hpp:195` `cz_req_leave_group` |
| 210 | CZ.REQ_LEAVE_GUILD | `upstream/roBrowserLegacy/src/Engine/MapEngine/Guild.js:501` | `clif_parse_GuildLeave` | 0x0159 | 已實作 | `ro_core/include/ro/protocol.hpp:275` `cz_req_leave_guild` |
| 211 | CZ.REQ_MAIL_RETURN | `upstream/roBrowserLegacy/src/Engine/MapEngine/Mail.js:100` | `clif_parse_Mail_return` | 0x0273, 0x0b98 | 已實作 | `ro_client/src/windows/social_data.hpp:56`（送 0x0b98；rathena `clif_parse_Mail_return` 在這個版本直接 return） |
| 212 | CZ.REQ_MAKE_GUILD | `upstream/roBrowserLegacy/src/Engine/MapEngine/Guild.js:364` | `clif_parse_CreateGuild` | 0x0165 | 已實作 | `ro_core/include/ro/protocol.hpp:276` `cz_req_make_guild` |
| 213 | CZ.REQ_MAKINGARROW | `upstream/roBrowserLegacy/src/Engine/MapEngine/Skill.js:569` | `clif_parse_SelectArrow` | 0x01ae | 已實作 | `ro_client/src/windows/equip_misc_data.hpp:52` `cz_req_makingarrow` |
| 214 | CZ.REQ_MAKINGITEM | `upstream/roBrowserLegacy/src/Engine/MapEngine/Item.js:597` | `clif_parse_Cooking` | 0x025b | 已實作 | `ro_client/src/windows/equip_misc_data.hpp:57` `cz_req_makingitem` |
| 215 | CZ.REQ_NEXT_RODEX | `upstream/roBrowserLegacy/src/Engine/MapEngine/Rodex.js:64` | `clif_parse_Mail_refreshinbox` | 0x023f, 0x09e8, 0x09ee, 0x09ef… | 已實作 | `ro_client/src/windows/mail_refine_data.hpp:30` `cz_refresh_mail_list2` |
| 216 | CZ.REQ_NEXT_SCRIPT | `upstream/roBrowserLegacy/src/Engine/MapEngine/NPC.js:383` | `clif_parse_NpcNextClicked` | 0x00b9 | 已實作 | `ro_core/include/ro/protocol.hpp:141` `cz_req_next_script` |
| 217 | CZ.REQ_OPENSTORE2 | `upstream/roBrowserLegacy/src/UI/Components/Vending/Vending.js:115`（共 2 處） | `clif_parse_OpenVending` | 0x012f, 0x01b2 | 已實作 | `ro_core/include/ro/protocol.hpp:261` `cz_req_openstore2` |
| 218 | CZ.REQ_OPEN_BUYING_STORE | `upstream/roBrowserLegacy/src/UI/Components/Vending/Vending.js:117`（共 2 處） | `clif_parse_ActionRequest`、`clif_parse_ChangeDir`… | 0x0072, 0x007e, 0x0085, 0x008c… | 已實作 | `ro_core/include/ro/protocol.hpp:287` `cz_req_open_buying_store` |
| 219 | CZ.REQ_OPEN_MEMBER_INFO | `upstream/roBrowserLegacy/src/Engine/MapEngine/Guild.js:533` |  |  | 不適用 | rathena 的 0x0157 沒有處理函式（`clif_packetdb.hpp`） |
| 220 | CZ.REQ_OPEN_MSGBOX_EXTEND_BODYITEM_SIZE | `upstream/roBrowserLegacy/src/UI/Components/Inventory/InventoryCommon.js:1649` | `clif_parse_inventory_expansion_request` | 0x0b14 | 已實作 | `ro_client/src/windows/shops_inv_data.cpp:535` |
| 221 | CZ.REQ_OPEN_ROULETTE | `upstream/roBrowserLegacy/src/Engine/MapEngine/Roulette.js:20`（共 2 處） | `clif_parse_roulette_open` | 0x0a19 | 已實作 | `ro_client/src/windows/shop_enchant_data.hpp:48` `cz_req_open_roulette` |
| 222 | CZ.REQ_OPEN_WRITE_RODEX | `upstream/roBrowserLegacy/src/Engine/MapEngine/Rodex.js:166` | `clif_parse_Mail_beginwrite` | 0x0a08 | 已實作 | `ro_client/src/windows/mail_refine_data.hpp:41` `cz_req_open_write_mail` |
| 223 | CZ.REQ_PLAYER_AID_IN_RANGE | `upstream/roBrowserLegacy/src/Engine/MapEngine/Captcha.js:264` | `clif_parse_macro_reporter_select` | 0x0a6c | 已實作 | `ro_client/src/windows/world_info_data.hpp:59` `cz_req_player_aid_in_range` |
| 224 | CZ.REQ_PREVIEW_MACRO_DETECTOR | `upstream/roBrowserLegacy/src/Controls/ProcessCommand.js:852` | `clif_parse_captcha_preview_request` | 0x0a69 | 已實作 | `ro_client/src/windows/world_info_data.hpp:58` `cz_req_preview_macro_detector` |
| 225 | CZ.REQ_RANDOM_COMBINE_ITEM | `upstream/roBrowserLegacy/src/UI/Components/LaphineSys/LaphineSys.js:686` | `clif_parse_laphine_synthesis` | 0x0a4f | 已實作 | `ro_client/src/windows/shop_enchant_data.hpp:83` `cz_req_random_combine_item` |
| 226 | CZ.REQ_RANDOM_UPGRADE_ITEM | `upstream/roBrowserLegacy/src/UI/Components/LaphineUpg/LaphineUpg.js:650` | `clif_parse_laphine_upgrade` | 0x0ab6 | 已實作 | `ro_client/src/windows/shop_enchant_data.hpp:88` `cz_req_random_upgrade_item` |
| 227 | CZ.REQ_READ_RODEX | `upstream/roBrowserLegacy/src/Engine/MapEngine/Rodex.js:51` | `clif_parse_Mail_read` | 0x0241, 0x09ea | 已實作 | `ro_client/src/windows/mail_refine_data.hpp:33` `cz_req_read_mail` |
| 228 | CZ.REQ_REFINING | `upstream/roBrowserLegacy/src/UI/Components/Refine/Refine.js:1141` | `clif_parse_refineui_refine` | 0x0aa3 | 已實作 | `ro_client/src/windows/mail_refine_data.hpp:57` `cz_req_refining` |
| 229 | CZ.REQ_REFRESH_RODEX | `upstream/roBrowserLegacy/src/Engine/MapEngine/Rodex.js:77` | `clif_parse_Mail_refreshinbox` | 0x023f, 0x09e8, 0x09ee, 0x09ef… | 已實作 | `ro_client/src/windows/mail_refine_data.hpp:30` `cz_refresh_mail_list2` |
| 230 | CZ.REQ_REMOVE_RODEX_ITEM | `upstream/roBrowserLegacy/src/Engine/MapEngine/Rodex.js:154` | `clif_parse_Mail_winopen` | 0x0246, 0x0a06 | 已實作 | `ro_client/src/windows/mail_refine_data.hpp:46` `cz_req_remove_item_mail` |
| 231 | CZ.REQ_ROLE_CHANGE | `upstream/roBrowserLegacy/src/Engine/MapEngine/ChatRoom.js:65` | `clif_parse_ChangeChatOwner` | 0x00e0 | 已實作 | `ro_core/include/ro/protocol.hpp:232` `cz_req_role_change` |
| 232 | CZ.REQ_ROULETTE_INFO | `upstream/roBrowserLegacy/src/Engine/MapEngine/Roulette.js:28` | `clif_parse_roulette_info` | 0x0a1b | 已實作 | `ro_client/src/windows/shop_enchant_data.hpp:50` `cz_req_roulette_info` |
| 233 | CZ.REQ_SEND_RODEX | `upstream/roBrowserLegacy/src/Engine/MapEngine/Rodex.js:227` | `clif_parse_Mail_send` | 0x0248, 0x09ec, 0x0a6e | 已實作 | `ro_client/src/windows/mail_refine_data.hpp:50` `cz_req_write_mail2` |
| 234 | CZ.REQ_SEND_RODEX2 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Rodex.js:225` | `clif_parse_Mail_send` | 0x0248, 0x09ec, 0x0a6e | 已實作 | `ro_client/src/windows/mail_refine_data.hpp:50` `cz_req_write_mail2` |
| 235 | CZ.REQ_STATUS_GM | `upstream/roBrowserLegacy/src/Controls/ProcessCommand.js:823` | `clif_parse_Check` | 0x0213 | 已實作 | `ro_client/src/windows/coverage_extras.hpp:35` `cz_req_status_gm` |
| 236 | CZ.REQ_TAKEOFF_EQUIP | `upstream/roBrowserLegacy/src/Engine/MapEngine.js:1299` | `clif_parse_UnequipItem` | 0x00ab | 已實作 | `ro_core/include/ro/protocol.hpp:153` `cz_req_takeoff_equip` |
| 237 | CZ.REQ_TRADE_BUYING_STORE | `upstream/roBrowserLegacy/src/Engine/MapEngine/Store.js:392` | `clif_parse_ChangeDir`、`clif_parse_DropItem`… | 0x0072, 0x007e, 0x0085, 0x0089… | 已實作 | `ro_core/include/ro/protocol.hpp:295` `cz_req_trade_buying_store` |
| 238 | CZ.REQ_UPLOAD_MACRO_DETECTOR | `upstream/roBrowserLegacy/src/Engine/MapEngine/Captcha.js:239` | `clif_parse_captcha_register` | 0x0a52 | 已實作 | `ro_client/src/windows/world_info_data.hpp:53` `cz_req_upload_macro_detector` |
| 239 | CZ.REQ_USER_COUNT | `upstream/roBrowserLegacy/src/Controls/ProcessCommand.js:378` | `clif_parse_HowManyConnections` | 0x00c1 | 已實作 | `ro_client/src/windows/coverage_extras.hpp:25` `cz_req_user_count` |
| 240 | CZ.REQ_WEAPONREFINE | `upstream/roBrowserLegacy/src/Engine/MapEngine/Skill.js:591` | `clif_parse_WeaponRefine` | 0x0222 | 已實作 | `ro_client/src/ui/window_data.hpp:48` `cz_req_weaponrefine` |
| 241 | CZ.REQ_WEAR_EQUIP | `upstream/roBrowserLegacy/src/Engine/MapEngine.js:1287` | `clif_parse_EquipItem`、`clif_parse_UnequipItem` | 0x00ab, 0x0998 | 已實作 | `ro_core/include/ro/protocol.hpp:151` `cz_req_wear_equip` |
| 242 | CZ.REQ_WEAR_SWITCHEQUIP_ADD | `upstream/roBrowserLegacy/src/Engine/MapEngine.js:1308` | `clif_parse_equipswitch_add` | 0x0a97 | 已實作 | `ro_client/src/windows/equip_misc_data.hpp:44` `cz_switchequip_add` |
| 243 | CZ.REQ_WEAR_SWITCHEQUIP_REMOVE | `upstream/roBrowserLegacy/src/Engine/MapEngine.js:1318` | `clif_parse_equipswitch_remove` | 0x0a99 | 已實作 | `ro_client/src/windows/equip_misc_data.hpp:46` `cz_switchequip_remove` |
| 244 | CZ.REQ_WHISPER_LIST | `upstream/roBrowserLegacy/src/Controls/ProcessCommand.js:457` | `clif_parse_PMIgnoreList` | 0x00d3 | 已實作 | `ro_client/src/windows/coverage_extras.hpp:27` `cz_req_whisper_list` |
| 245 | CZ.REQ_ZENY_FROM_RODEX | `upstream/roBrowserLegacy/src/Engine/MapEngine/Rodex.js:90` | `clif_parse_Mail_getattach` | 0x0244, 0x09f1, 0x09f3 | 已實作 | `ro_client/src/windows/mail_refine_data.hpp:35` `cz_req_zeny_from_mail` |
| 246 | CZ.RESET | `upstream/roBrowserLegacy/src/Controls/ProcessCommand.js:776`（共 2 處） | `clif_parse_ResetChar` | 0x0197 | 已實作 | `ro_client/src/windows/coverage_extras.hpp:35` `cz_reset` |
| 247 | CZ.RESTART | `upstream/roBrowserLegacy/src/Engine/MapEngine.js:903`（共 2 處） | `clif_parse_Restart` | 0x00b2 | 已實作 | `ro_client/src/windows/equip_misc_data.hpp:35` `cz_restart` |
| 248 | CZ.SELECTAUTOSPELL | `upstream/roBrowserLegacy/src/Engine/MapEngine/Skill.js:433` | `clif_parse_AutoSpell` | 0x01ce | 已實作 | `ro_client/src/windows/coverage_extras.hpp:39` `cz_selectautospell` |
| 249 | CZ.SELECTCART | `upstream/roBrowserLegacy/src/UI/Components/CartDecoration/CartDecoration.js:99` | `clif_parse_SelectCart` | 0x0980 | 已實作 | `ro_client/src/windows/shop_enchant_data.hpp:94` `cz_selectcart` |
| 250 | CZ.SELECT_PETEGG | `upstream/roBrowserLegacy/src/Engine/MapEngine/Pet.js:81` | `clif_parse_SelectEgg` | 0x01a7 | 已實作 | `ro_client/src/ui/window_data.hpp:33` `cz_select_petegg` |
| 251 | CZ.SELECT_WARPPOINT | `upstream/roBrowserLegacy/src/Engine/MapEngine/Skill.js:495` | `clif_parse_UseSkillMap` | 0x011b | 已實作 | `ro_client/src/windows/coverage_extras.hpp:37` `cz_select_warppoint` |
| 252 | CZ.SETTING_WHISPER_PC | `upstream/roBrowserLegacy/src/Controls/ProcessCommand.js:1115` | `clif_parse_PMIgnore` | 0x00cf | 已實作 | `ro_client/src/windows/coverage_extras.hpp:26` `cz_setting_whisper_pc` |
| 253 | CZ.SETTING_WHISPER_STATE | `upstream/roBrowserLegacy/src/Controls/ProcessCommand.js:478`（共 2 處） | `clif_parse_PMIgnoreAll` | 0x00d0 | 已實作 | `ro_client/src/windows/coverage_extras.hpp:26` `cz_setting_whisper_state` |
| 254 | CZ.SE_CASHSHOP_OPEN1 | `upstream/roBrowserLegacy/src/UI/Components/CashShopIcon/CashShopIcon.js:53` | `clif_parse_cashshop_open_request` | 0x0844, 0x0b6d | 已實作 | `ro_client/src/windows/shop_enchant_data.hpp:36` `cz_se_cashshop_open2` |
| 255 | CZ.SE_CASHSHOP_OPEN2 | `upstream/roBrowserLegacy/src/UI/Components/CashShopIcon/CashShopIcon.js:49` | `clif_parse_cashshop_open_request` | 0x0844, 0x0b6d | 已實作 | `ro_client/src/windows/shop_enchant_data.hpp:36` `cz_se_cashshop_open2` |
| 256 | CZ.SE_PC_BUY_CASHITEM_LIST | `upstream/roBrowserLegacy/src/UI/Components/CashShop/CashShop.js:985` | `clif_parse_cashshop_buy` | 0x0848 | 已實作 | `ro_client/src/windows/shop_enchant_data.hpp:41` `cz_se_pc_buy_cashitem_list` |
| 257 | CZ.SHIFT | `upstream/roBrowserLegacy/src/Controls/ProcessCommand.js:699` | `clif_parse_GMShift` | 0x01ba, 0x01bb | 已實作 | `ro_client/src/windows/coverage_extras.hpp:32` `cz_shift` |
| 258 | CZ.SHORTCUT_KEY_CHANGE1 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Skill.js:639` | `clif_parse_Hotkey` | 0x02ba, 0x0b21 | 已實作 | `ro_core/include/ro/protocol.hpp:163` `cz_shortcut_key_change` |
| 259 | CZ.SHORTCUT_KEY_CHANGE2 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Skill.js:637` | `clif_parse_Hotkey` | 0x02ba, 0x0b21 | 已實作 | `ro_core/include/ro/protocol.hpp:163` `cz_shortcut_key_change` |
| 260 | CZ.SKILL_SELECT_RESPONSE | `upstream/roBrowserLegacy/src/Engine/MapEngine/Skill.js:477` | `clif_parse_SkillSelectMenu` | 0x0443 | 已實作 | `ro_client/src/windows/coverage_extras.hpp:40` `cz_skill_select_response` |
| 261 | CZ.STANDING_RESURRECTION | `upstream/roBrowserLegacy/src/Engine/MapEngine.js:921` | `clif_parse_AutoRevive` | 0x0292 | 已實作 | `ro_client/src/windows/social_data.hpp:55` |
| 262 | CZ.STATUS_CHANGE | `upstream/roBrowserLegacy/src/Controls/ProcessCommand.js:1144`（共 3 處） | `clif_parse_traitstatus_up` | 0x0b24 | 已實作 | `ro_core/include/ro/protocol.hpp:98` `cz_status_change` |
| 263 | CZ.TAEKWON_RANK | `upstream/roBrowserLegacy/src/Controls/ProcessCommand.js:566` |  |  | 不適用 | rathena 在 PACKETVER_MAIN_NUM >= 20120503 只登記 CZ_REQ_RANKING（`upstream/rathena/src/map/clif_packetdb.hpp`；ro_client `coverage_extras.hpp:28`） |
| 264 | CZ.TRYCAPTURE_MONSTER | `upstream/roBrowserLegacy/src/Engine/MapEngine/Pet.js:50` | `clif_parse_CatchPet` | 0x019f | 已實作 | `ro_client/src/windows/companion_data.hpp:31` `cz_trycapture_monster` |
| 265 | CZ.UI_OPEN | `upstream/roBrowserLegacy/src/UI/Components/CheckAttendance/CheckAttendance.js:118` | `clif_parse_open_ui` | 0x0a68 | 已實作 | `ro_client/src/windows/world_info_data.hpp:38` `cz_open_ui` |
| 266 | CZ.UPDATE_ALL_RODEX | `upstream/roBrowserLegacy/src/Engine/MapEngine/Rodex.js:194` | `clif_parse_Mail_refreshinbox` | 0x023f, 0x09e8, 0x09ee, 0x09ef… | 已實作 | `ro_client/src/windows/mail_refine_data.hpp:30` `cz_refresh_mail_list2` |
| 267 | CZ.UPGRADE_SKILLLEVEL | `upstream/roBrowserLegacy/src/Engine/MapEngine/Skill.js:659` | `clif_parse_SkillUp` | 0x0112 | 已實作 | `ro_core/include/ro/protocol.hpp:110` `cz_upgrade_skill` |
| 268 | CZ.UPLOAD_MACRO_DETECTOR_CAPTCHA | `upstream/roBrowserLegacy/src/Engine/MapEngine/Captcha.js:226` | `clif_parse_captcha_upload` | 0x0a54 | 已實作 | `ro_client/src/windows/world_info_data.hpp:54` `cz_upload_macro_detector_captcha` |
| 269 | CZ.USE_ITEM | `upstream/roBrowserLegacy/src/Engine/MapEngine.js:1273` | `clif_parse_ActionRequest`、`clif_parse_TakeItem`… | 0x0072, 0x009f, 0x00a7, 0x00ab… | 已實作 | `ro_core/include/ro/protocol.hpp:89` `cz_use_item` |
| 270 | CZ.USE_ITEM2 | `upstream/roBrowserLegacy/src/Engine/MapEngine.js:1271` | `clif_parse_UseItem` | 0x009f, 0x0439 | 已實作 | `ro_core/include/ro/protocol.hpp:89` `cz_use_item` |
| 271 | CZ.USE_SKILL | `upstream/roBrowserLegacy/src/Core/AIDriver.js:339`（共 2 處） | `clif_parse_ActionRequest`、`clif_parse_ChangeDir`… | 0x0072, 0x007e, 0x0085, 0x008c… | 已實作 | `ro_core/include/ro/protocol.hpp:111` `cz_use_skill` |
| 272 | CZ.USE_SKILL2 | `upstream/roBrowserLegacy/src/Core/AIDriver.js:337`（共 2 處） | `clif_parse_UseSkillToId` | 0x0072, 0x0438, 0x0862, 0x089b | 已實作 | `ro_core/include/ro/protocol.hpp:111` `cz_use_skill` |
| 273 | CZ.USE_SKILL_TOGROUND | `upstream/roBrowserLegacy/src/Core/AIDriver.js:365`（共 2 處） | `clif_parse_UseSkillToPos` | 0x0113, 0x0366, 0x0863, 0x0959… | 已實作 | `ro_core/include/ro/protocol.hpp:112` `cz_use_skill_ground` |
| 274 | CZ.USE_SKILL_TOGROUND2 | `upstream/roBrowserLegacy/src/Core/AIDriver.js:363`（共 2 處） | `clif_parse_UseSkillToPos` | 0x0113, 0x0366, 0x0863, 0x0959… | 已實作 | `ro_core/include/ro/protocol.hpp:112` `cz_use_skill_ground` |
| 275 | CZ.USE_SKILL_TOGROUND3 | `upstream/roBrowserLegacy/src/Core/AIDriver.js:361`（共 2 處） | `clif_parse_UseSkillToPos` | 0x0113, 0x0366, 0x0863, 0x0959… | 已實作 | `ro_core/include/ro/protocol.hpp:112` `cz_use_skill_ground` |
| 276 | CZ.WHISPER | `upstream/roBrowserLegacy/src/Engine/MapEngine.js:993`（共 3 處） | `clif_parse_WisMessage` | 0x0096 | 已實作 | `ro_core/include/ro/protocol.hpp:125` `cz_whisper` |

## 5. 這一輪補上的項目

新檔 `ro_client/src/windows/coverage_extras.hpp`／`.cpp`（類別 `CoverageExtras`）和測試 `ro_client/tests/coverage_extras_test.cpp`。`main.cpp` 只加接點：封包分派鏈最前面呼叫 `extras.handle`、`add_lengths` 登記長度、聊天輸入先交給 `extras.command`、NPC 對話框的選項轉給 `extras.choose`、每幀 `extras.tick` 並把進度條畫在主角頭上。封包格式以 `upstream/rathena/src/map/packets.hpp`、`packets_struct.hpp` 為準，CZ 的 opcode 和長度取自預處理後的封包表（最後一筆登記為準）。

### 5.1 聊天指令（`upstream/roBrowserLegacy/src/Controls/ProcessCommand.js`）

| 指令 | 送出 | 回應 | 顯示 |
| :-- | :-- | :-- | :-- |
| `/who`、`/w` | CZ_REQ_USER_COUNT 0x00c1 | ZC_USER_COUNT 0x00c2 | msgstringtable 178（`Main.js` onPlayerCountAnswer） |
| `/ex 名字`、`/in 名字` | CZ_SETTING_WHISPER_PC 0x00cf | ZC_SETTING_WHISPER_PC 0x00d1 | `PrivateMessage.js` onWhisperSettingResult；回應不帶名字，照 roBrowser 用先進先出的待回名單對應 |
| `/ex`（不帶名字） | CZ_REQ_WHISPER_LIST 0x00d3 | ZC_WHISPER_LIST 0x00d4 | 列出拒收名單 |
| `/exall`、`/inall` | CZ_SETTING_WHISPER_STATE 0x00d0 | ZC_SETTING_WHISPER_STATE 0x00d2 | |
| `/blacksmith`、`/alchemist`、`/taekwon` | CZ_REQ_RANKING 0x097c（type 0／1／2，`DB/Jobs/RankingTypes.js`） | ZC_ACK_RANKING2 0x0af6 | 前 10 名；名字先送 CZ_REQNAME_BYGID 0x0369 查（entity-fx `rank_names.hpp`） |
| `/memo` | CZ_REMEMBER_WARPPOINT 0x011d | ZC_ACK_REMEMBER_WARPPOINT 0x011e | msgstringtable 217／214／216（`Skill.js` onMemoResult） |
| `/where` | 不送 | | 「地圖 : x, y」 |
| `/doridori` | CZ_CHANGE_DIRECTION2 0x0361（只改頭向） | 無 | 坐著時 1.5～3 秒內連打五次，另送 CZ_DORIDORI 0x01e7 |
| `/bangbang`、`/bingbing` | CZ_CHANGE_DIRECTION2 0x0361 | 無 | 主角順／逆時針轉一格。rathena 的 `clif_parse_ChangeDir` 用 `AREA_WOS` 廣播，不會回給自己（`upstream/rathena/src/map/clif.cpp`），所以 client 自己改方向 |

GM 指令（同一個檔案的 GM COMMANDS 段）：`/b`、`/nb` 0x0099，`/lb`、`/nlb` 0x019c，`/mm`、`/mapmove` 0x0140，`/shift` 0x01bb，`/summon` 0x01bd，`/recall` 0x01bc，`/remove` 0x01ba，`/check` 0x0213（回應 ZC_ACK_STATUS_GM 0x0214，顯示三行素質，`Main.js` onGMCheckStatus），`/hide` 0x019d（0x40），`/kill` 0x00cc，`/killall` 0x00ce，`/item`、`/monster` 0x013f，`/resetstate`、`/resetskill` 0x0197。

`/doridori` 原本只送 CZ_DORIDORI。對照 roBrowser 後改成先送轉頭封包、坐著連打才送 CZ_DORIDORI，和 `ProcessCommand.js` doridori 一致。

### 5.2 伺服器送來的封包

| 封包 | 對照 | 做法 |
| :-- | :-- | :-- |
| ZC_WARPLIST 0x0abe → CZ_SELECT_WARPPOINT 0x011b | `Skill.js` onTeleportList | 借用 NPC 對話框顯示地圖清單，最後一項「取消」送 `cancel` |
| ZC_NOTIFY_MAPINFO 0x0189 | `Skill.js` onTeleportResult | msgstringtable 500／501 |
| ZC_AUTOSPELLLIST 0x0afb → CZ_SELECTAUTOSPELL 0x01ce | `Skill.js` onAutoSpellList | NPC 對話框選單；選項是技能名稱（entity-fx） |
| ZC_SKILL_SELECT_REQUEST 0x0442 → CZ_SKILL_SELECT_RESPONSE 0x0443 | `Skill.js` onSelectSkillList | 同上 |
| ZC_ACTION_FAILURE 0x013b | `Main.js` onActionFailure | msgstringtable 242～245 |
| ZC_MSG_SKILL 0x07e6 | `Skill.js` onMessageSkill | 「[技能] 訊息」 |
| ZC_STARSKILL 0x020e | `Skill.js` onTaekwonMission | msgstringtable 927 |
| ZC_NOTIFY_EXP2 0x0acc | `Entity.js` onNotifyExp | msgstringtable 1613／1614 |
| ZC_MVP_GETTING_ITEM 0x010a | `Entity.js` onEntityMvpRewardItemMessage | msgstringtable 143 |
| ZC_BOSS_INFO 0x0293 | `Entity.js` onMarkMvp | 訊息；小地圖紅色標記在 entity-fx 補上 |
| ZC_RECOVER_PENALTY_OVERWEIGHT 0x0ade | `Item.js` | 收下封包；超重變紅的百分比在 entity-fx 補上 |
| ZC_PROGRESS 0x02f0／ZC_PROGRESS_CANCEL 0x02f2 → CZ_PROGRESS 0x02f1 | `NPC.js` onProgressBar／onProgressBarStop | 主角頭上畫進度條，跑完送 CZ_PROGRESS |
| ZC_PING_LIVE 0x0b1d → CZ_PING_LIVE 0x0b1c | `MapEngine.js` onPingLive | 收到就回 |

傳送點、自動施法、技能選擇的選單用假的 NPC ID（0xffffff01～0xffffff03）掛在現有的 NPC 對話框上，`CoverageExtras::owns_dialog` 判斷，選完不會送 NPC 封包。rathena 的單位 ID 不會到 0xff000000 以上，所以不會撞到（推論）。

## 6. 測試

### 6.1 單元測試

`ro_client/tests/coverage_extras_test.cpp`（`ro_coverage_extras_test`）：指令解析、各編碼器的長度、`/ex` 的回應對到最早的待回名字、傳送點清單的選單與選擇／取消、進度條時間、ping 回應、`/bangbang` 的方向換算（精靈方向 1 = rathena 方向 3）。

### 6.2 實機（rathena 測試伺服器，Tester4，prontera 160,191）

```
ro_client.exe --online --user tester4 --password tester --no-prefs --mute --no-bgm --trace \
  --packet-lengths <repo>/upstream/roBrowserLegacy/src/Network/Packets/packets2025_len_main.js \
  --ui-test "wait 9000;say /who;…"
```

第一次（一般指令，GM 等級暫時改 99）：

```
[map] -> 0x00c1 (2)     [map] <- 0x00c2 (6)      /who
[map] -> 0x00cf (27)    [map] <- 0x00d1 (4)      /ex
[map] -> 0x00d3 (2)     [map] <- 0x00d4 (28)     /ex 名單
[map] -> 0x00d0 (3)     [map] <- 0x00d2 (4)      /exall、/inall
[map] -> 0x097c (4)     [map] <- 0x0af6 (88)     /blacksmith
[map] -> 0x011d (2)     [map] <- 0x011e (3)      /memo
[map] -> 0x0213 (26)    [map] <- 0x0214 (42)     /check Tester4
[map] -> 0x01e7 (2)                              /doridori（當時的舊做法）
[map] -> 0x0140 (22)                             /mm
```

截圖 `c1.png`：聊天框依序出現排行榜「[8] None : 0 點數」到「[10]」、「尚無可空間移動場所之技能」（`/memo`，初心者沒有傳送之陣）、「prontera : 160, 191」（`/where`）、`/check` 的三行素質（STR 5+2…、ATK 7+0 MATK 9~9…、HIT 182 FLEE 107+1…）。伺服器上沒有鍛造師，所以排行榜全是 None。

第二次（傳送點）：用 `@useskill 26 2 Tester4` 讓伺服器送清單。trace 是 `<- 0x0abe (38)`、選第二項後 `-> 0x011b (20)`、`<- 0x0091 (22)`（換地圖）。截圖 `w1.png`：對話框標題「請選擇空間移動的位置」，選項 Random.gat／prontera.gat／取消。

第三次（經驗值訊息）：`@monster poring 1` 加 `--auto-attack`，收到兩次 `<- 0x0acc (18)`，聊天框顯示「150'經驗值」「40'的職業經驗值」（截圖 `e1.png`）。

第四次（轉向）：`/bangbang` 兩次、`/doridori`、`/bingbing` 兩次，trace 是五個 `-> 0x0361 (5)`，伺服器沒有斷線（截圖 `d1.bmp`）。

截圖和 log 留在暫存資料夾，沒有進 repo。

### 6.3 資料還原

每次測完都把 `char`、`login`、`achievement` 逐列和測前 dump 比對：`char` 完全相同（last_login 改回 2026-12-05 13:49:14），`login` 的 group_id 改回 0、logincount 19、lastlogin、web_auth_token 都改回測前值，`achievement` 刪掉測試時新增的一列（id 230201）後和測前相同。log 類資料表（`atcommandlog`、`charlog`）照常增加，沒動。

## 7. 沒測到的

- 進度條（ZC_PROGRESS）：要有呼叫 `progressbar` 的 NPC 腳本，測試伺服器沒有放；只做了單元測試。
- 自動施法、技能選擇、ZC_STARSKILL、ZC_BOSS_INFO、ZC_MVP_GETTING_ITEM：要賢者／跆拳／影子職業或 MVP，Tester4 是初心者。
- `/b`、`/lb`、`/shift`、`/summon`、`/recall`、`/remove`、`/hide`、`/kill`、`/killall`、`/item`、`/monster`、`/resetstate`、`/resetskill`：會影響共用伺服器上的其他角色或物品，沒有實機送，只測了封包長度。
- `/doridori` 坐著連打五次送 CZ_DORIDORI 的計時：只測到轉頭封包。

## 8. 還沒做的，建議順序

排序依據是 rathena 一般腳本多常用到、做了之後玩家看不看得到差別。這只是建議，實際順序由使用者決定。

1. **（已完成，見 [shops-inv.md](../../archive/ro-client-features/shops-inv.md)）NPC 市場、以物易物、現金點數商店**：ZC 0x0b7a、0x0b4e、0x0b78、0x0b79、0x0287、0x0289；CZ 0x09d6、0x09d8、0x0b0f、0x0b12、0x0b57、0x0b58、0x0288，加上關商店的 CZ_NPC_TRADE_QUIT 0x09d4。rathena 的 `marketshop`、`barter`、`pointshop` NPC 類型會送。沒做的原因：需要新的商店清單介面（數量上限、材料欄），超出這一輪的範圍。
2. ~~**隊伍**~~（已完成，見 [social.md](../../archive/ro-client-features/social.md)）：隊長轉移 CZ 0x07da、設定 CZ 0x07d7、ZC_PARTY_CONFIG 0x02c9、ZC_REQ_GROUPINFO_CHANGE_V2（目前只登記長度）、ZC_GROUP_ISALIVE 0x0ab2。需要隊伍設定視窗（roBrowser `PartyFriends/PartyHelper`）。
3. ~~**公會**~~（已完成，見 [social.md](../../archive/ro-client-features/social.md)）：邀請 CZ 0x0168、權限查詢 CZ 0x014d／ZC 0x014e、徽章上傳 CZ 0x0b46、成員位置 ZC 0x01eb、據點資訊 ZC 0x0b27、驅逐名單 ZC 0x0b7c。徽章上傳要讀 BMP／GIF 檔，其他要改公會視窗。
4. **實體表現**（entity-fx 已做，見 [entity-fx.md](../../archive/ro-client-features/entity-fx.md)）：頭頂文字 ZC_SHOWSCRIPT 0x08b3、NPC 換外觀 0x01b0、跳躍 0x01ff、瞬移 0x08d2、白刃取 0x01d1、塗鴉 ZC_SKILL_ENTRY2 0x01c9、技能範圍 0x0a41、任務圖示 0x0446、頭飾特效 0x0a3b、MVP 特效 0x010c、千年盾 0x0440、犧牲連線 0x01cf、自動施放 0x0147、NPC 名稱回覆 0x0adf。多半要接到繪圖或特效系統，每一項都要找能觸發的技能或腳本來測。
5. **（已完成，見 [shops-inv.md](../../archive/ro-client-features/shops-inv.md)）擴充背包與背包分頁**：CZ 0x0b14、0x0b16、0x0b19、0x0907；ZC 0x0b15、0x0b17、0x0b18、0x0908。需要擴充道具和確認對話框。
6. **（已完成，見 [shops-inv.md](../../archive/ro-client-features/shops-inv.md)）道具清單選擇**：ZC_ITEMLISTWIN_OPEN 0x07e3 和回應（封包表登記 0x07e4 等）。給「選材料」類腳本用，可以沿用 `item_pick_window`。
7. **零散項目**（已完成：卸下手推車見 [entity-fx.md](../../archive/ro-client-features/entity-fx.md)，其餘見 [social.md](../../archive/ro-client-features/social.md)）：稱號 CZ 0x0a2e／ZC 0x0a2f、寵物表演 CZ 0x01a9／ZC 0x01aa、卸下手推車 CZ 0x012a／0x0b35、原地復活 CZ 0x0292、郵件退件 CZ 0x0b98／ZC 0x0274、製作者名稱 CZ_REQNAME_BYGID／ZC 0x0af7、地圖屬性 ZC 0x01d6、超級初心者祈禱 CZ 0x01ed、讀圖完成 CZ 0x0447、登入伺服器保持連線 CA_CONNECT_INFO_CHANGED。
8. **介面元件**（已完成）：GraphicsOption 完整選項見 [entity-fx.md](../../archive/ro-client-features/entity-fx.md)；ContextMenu、ChatRoomCreate、PartyMemberExternal 見 [social.md](../../archive/ro-client-features/social.md)。
9. **這一輪的「部分」**（排行榜查名字、技能名稱、BOSS 標記、超重圖示已由 entity-fx 補上）：排行榜查名字、自動施法選單的技能名稱、小地圖 BOSS 標記、超重圖示。技能名稱要接 `skill_window` 的技能表，查名字要送 CZ_REQNAME_BYGID（同第 7 項）。
10. **（已完成，見 [final-polish.md](../../archive/ro-client-features/final-polish.md)）最後五個「部分」**：寵物表演的 7 個觸發點與寵物台詞（PetTalkTable）、HC_CHARLIST_NOTIFY 分頁請求、ZC_AID、ZC_NOTIFY_TIME。另外修了地名橫幅與小地圖蓋在視窗上面的問題。

## 9. 查過的資料

- `upstream/roBrowserLegacy/src/Controls/ProcessCommand.js`、`src/Controls/EntityControl.js`、`src/Engine/MapEngine.js`、`src/Engine/MapEngine/{Main,Skill,Entity,Item,NPC,PrivateMessage,Group,Guild,Store,Storage,Mail}.js`、`src/Network/PacketStructure.js`、`PacketVersions.js`、`PacketRegister.js`、`src/DB/Jobs/RankingTypes.js`
- `upstream/rathena/src/map/clif.cpp`、`clif_packetdb.hpp`、`clif_shuffle.hpp`、`packets.hpp`、`packets_struct.hpp`、`mail.cpp`、`quest.cpp`、`script.cpp`、`upstream/rathena/src/char/char_clif.cpp`、`upstream/rathena/src/login/loginclif.cpp`
- `upstream/Hercules/src/map/packets_shuffle_main.h`（用處理函式名稱交叉確認 shuffle 後的 opcode）
