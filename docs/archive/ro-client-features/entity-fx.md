# 實體表現、卸下手推車、GraphicsOption 與上一輪的「部分」項目（entity-fx）

這份文件記錄 coverage.md §8 中由這個分支處理的項目：

- 第 4 項：實體表現的 14 種封包。
- 第 7 項：只做卸下手推車。
- 第 8 項：只做 GraphicsOption 的完整選項。
- 第 9 項：上一輪留下的四個「部分」，分別是排行榜查名字、自動施法選單的技能名稱、小地圖 BOSS 標記、超重圖示。

商店、擴充背包與道具清單選擇屬於 shops-inv 分支；隊伍、公會、右鍵選單、聊天室建立、稱號、其他零散項目和製作者名稱屬於 social 分支，這裡都沒有做。

協定版本是 PACKETVER 20260219 Main（`docs/project/version-matrix.md`）。封包格式以 rathena `src/map/packets.hpp`、`packets_struct.hpp`、`clif.cpp` 為準，能在 Hercules `src/map/packets_struct.h` 找到的也一併對過。

## 1. 程式放在哪裡

| 檔案 | 內容 |
| :-- | :-- |
| `ro_client/src/effects/entity_fx.hpp`／`.cpp` | `EntityFx`：第 4 項的 14 種封包、BOSS 標記、超重百分比、卸下手推車的封包 |
| `ro_client/src/effects/rank_names.hpp`／`.cpp` | `CharNames`（角色 ID 查名字的快取）、`RankNames`（排行榜等名字回來再印） |
| `ro_client/src/render/graphics_option.hpp`／`.cpp` | `GraphicsOptions` 數值、偏好設定的讀寫、`/graphics` 指令 |
| `ro_client/src/render/graphics_option_window.cpp`、`graphics_option_tables.hpp` | `GraphicsOptionWindow` 視窗、`FpsCounter` |
| `ro_client/src/render/post_process.hpp`／`.cpp` | `PostProcess`：場景先畫進離屏緩衝，再依序跑後製效果 |
| `tools/datagen/build_hat_effects.py` | 從 GRF 的 `hateffectinfo.lub` 產生 `hat_effect_db.tsv` |
| `ro_client/tests/entity_fx_test.cpp` | 單元測試 `ro_entity_fx_test` |

`main.cpp` 只加了接點：

- 封包長度登記：`EntityFx::add_lengths`。
- 分派鏈：在 `extras.handle` 前面先呼叫 `ranks.handle` 和 `fx.handle`，處理結果交給 `apply_fx`（`ro_client/src/app/main.cpp:3777`）。
- 其他：每格畫面把任務與 BOSS 標記放回小地圖（`main.cpp:1851` 附近）、`has_status` 對特效 token 的判斷、特效表查不到時改查 `fx.effect_rows`、任務圖示和表情共用同一段繪製、道具技能的瞄準等級、背包變紅百分比、裝備視窗的「卸下」按鈕、GraphicsOption 的套用與後製呼叫。

有些封包帶的資料和 ro_client 已經處理的某個封包相同，就改寫成那個封包、再送回分派器，直接用現有的畫法。roBrowserLegacy 本身也是把它們接到同一個處理函式（見下表「roBrowser 處理」欄）。

## 2. 第 4 項：14 種封包

| 封包 | opcode | rathena 送出點 | 格式（位移） | ro_client 做法 | roBrowser 處理 |
| :-- | :-- | :-- | :-- | :-- | :-- |
| ZC_SHOWSCRIPT | 0x08b3 | `clif_showscript`（`upstream/rathena/src/map/clif.cpp:20569`） | len@2、id@4、msg@8 | 改寫成 ZC_NOTIFY_CHAT 0x008d：頭頂對話框加聊天框 | `Entity.js:1024` onEntityTalk |
| ZC_NPCSPRITE_CHANGE | 0x01b0 | `clif_class_change`（`clif.cpp:1470`） | id@2、type@6、class@7（11 bytes，`packets.hpp:1464`） | 改寫成 ZC_SPRITE_CHANGE2 0x01d7 type 0（換 job） | `Entity.js:1417` onNPCViewChange |
| ZC_HIGHJUMP | 0x01ff | `clif_slide`（`clif.cpp:10101`），`clif_blown` 擊退時和 0x0088 一起送 | id@2、x@6、y@8（`packets.hpp:1201`） | 改寫成 ZC_STOPMOVE 0x0088 | `Entity.js:460` onEntityJump |
| ZC_FASTMOVE | 0x08d2 | `clif_snap`（`clif.cpp:19939`） | id@2、x@6、y@8 | 面向目的地，直接放到該格 | `Entity.js:475` onEntityFastMove |
| ZC_BLADESTOP | 0x01d1 | `clif_bladestop`（`clif.cpp:8557`） | src@2、dst@6、active@10（`packets.hpp:1765`） | 兩邊互相面對；開始時玩家播動作 4（READYFIGHT），結束回 IDLE | `Entity.js:2689` onBladeStopVisual |
| ZC_SKILL_ENTRY2 | 0x01c9 | `clif_graffiti`（`clif.cpp:5408`） | AID@2、creator@6、x@10、y@12、job@14、visible@15、isContens@16、msg[80]@17（97 bytes） | 改寫成 ZC_SKILL_ENTRY5 0x09ca，沿用技能單位顯示 | `Entity.js:1524` onSkillAppear |
| ZC_SKILL_SCALE | 0x0a41 | `clif_skill_scale`（`clif.cpp:5889`），由 `clif_skillcasting` 對有 ShowScale 旗標的技能送 | AID@2、skill@6、lv@8、x@10、y@12、casttime@14（`packets_struct.hpp:2033`；Hercules `packets_struct.h:2109`） | 改寫成 ZC_NOTIFY_GROUNDSKILL 0x0117；重送前先存下施法者的詠唱條，改寫後放回 | `Skill.js:136` onSkillToGround |
| ZC_QUEST_NOTIFY_EFFECT | 0x0446 | `clif_quest_show_event`（`clif.cpp:18189`），`pc.cpp:15400`、`15412`、`15414` 呼叫 | npc@2、x@6、y@8、effect@10、color@12 | NPC 頭上畫 `emotion.act` 的動作 effect + 80 並重複播放；小地圖加 NPC 標記；effect 9999 加 color 0 時移除 | `Entity.js:1208` onEntityQuestNotifyEffect |
| ZC_EQUIPMENT_EFFECT | 0x0a3b | `clif_hat_effects`／`clif_hat_effect_single`（`clif.cpp:21500`、`21535`） | len@2、aid@4、status@8、effect[]@9（`packets_struct.hpp:4222`；Hercules `packets_struct.h:4427`） | 依 `hat_effect_db.tsv` 掛上無限特效；有 STR 檔的做成特效列，只有 hatEffectID 的用特效表 | `Entity.js:2907` onHatEffects |
| ZC_MVP | 0x010c | `clif_mvp_effect`（`clif.cpp:8571`，`mob.cpp:3442`） | AID@2（`packets.hpp:1773`） | 特效 68 EF_MVP | `Entity.js` 的 MVP 處理 |
| ZC_MILLENNIUMSHIELD | 0x0440 | `clif_millenniumshield`（`clif.cpp:19709`；`status.cpp:11852` 開始時送） | AID@2、num@6、state@8（`packets.hpp:617`） | num、state 都大於 0 時放特效 749 EF_MILSHIELD_STR | `Skill.js` onMillenniumShield |
| ZC_DEVOTIONLIST | 0x01cf | `clif_devotion`（`clif.cpp:8482`） | src@2、targets[5]@6、range@26 | 每個目標一條無限的 232 EF_LINELINK；新清單送來時舊的連線結束 | `Skill.js:445` onDevotionList |
| ZC_AUTORUN_SKILL | 0x0147 | `clif_item_skill`（`clif.cpp:7304`） | skill@2、inf@4、lv@8、sp@10、range@12、name[24]@14（`packets_struct.hpp:4547`；Hercules `packets_struct.h:4870`） | 有 INF_SELF 就直接以封包給的等級放；其他類型進入瞄準，用封包給的等級 | `Skill.js:360` onAutoCastSkill |
| ZC_ACK_REQNAMEALL_NPC | 0x0adf | `clif_name`（`clif.cpp:9927`），魔物出現時就送 | gid@2、groupId@6、name[24]@10、title[24]@34（`packets_struct.hpp:3581`；Hercules `packets_struct.h:3679`） | 更新頭上名字 | `Entity.js:1085` onEntityIdentity |

無限特效（頭飾、犧牲連線）沒有對應的狀態，所以 `EffectEvent::status` 放的是 `EntityFx` 自己發的 token（0x7d000000～0x7effffff）。`Online::has_status` 遇到這個範圍就問 `EntityFx::holds`。頭飾換了或連線清單更新時 token 會換一代，舊的特效就停下來。

### 2.1 各專案說法不同的地方

- **任務標記顏色**：Hercules `src/map/clif.cpp:19993` 的註解和 roBrowserLegacy `Entity.js:1208`（`switch (pkt.color + 1)`）都把 color 0 當黃色、1 橘色、2 綠色、3 紫色。rathena `src/map/script.hpp:424` 則是 `QMARK_NONE = 0`、`QMARK_YELLOW`、`QMARK_GREEN`、`QMARK_PURPLE`，數值直接寫進封包（`clif.cpp:18189` 起，`WFIFOW(fd, 12) = color`）。ro_client 照 roBrowser 的對照上色，所以 rathena 的 QMARK_YELLOW 在畫面上是橘色。兩邊說法並列，不在這裡判定哪個對。
- **移除任務標記**：rathena `pc.cpp:15412` 送 `QTYPE_NONE`（`script.hpp:420`，9999）加 `QMARK_NONE`，ro_client 收到這個組合時刪掉圖示和小地圖標記。roBrowser 遇到 9999 不畫圖示，color 0 時照樣加黃色標記（`Entity.js:1240` 之後）。這一點 ro_client 和 roBrowser 不一樣。
- **ZC_FASTMOVE**：rathena 定義了 `clif_snap`（`clif.cpp:19939`），但整個 `upstream/rathena/src` 找不到呼叫點，所以實機不會收到。

## 3. 第 7 項：卸下手推車

- 送出：CZ_REQ_CARTOFF 0x012a，2 bytes（`entity_fx.hpp:43`）。rathena 的 `clif_parse_RemoveOption`（`clif.cpp:12622`）也登記在 0x0b35（CZ_UNINSTALLATION，3 bytes），roBrowserLegacy `src/Network/PacketStructure.js` 的 REQ_CARTOFF 寫 0x12a，這裡跟著送 0x012a。
- 按鈕：裝備視窗標題列多一個「卸下」（`equip_window.hpp:33` `set_off_button`）。有手推車、獵鷹、騎乘、龍、魔導機甲時才出現，判斷方式照 `EquipmentCommon.js` 的 HasAttachmentState（`entity_fx.hpp:48` `attachment_options`）。
- 伺服器回 ZC_CARTOFF 0x012b，原本就有處理。

## 4. 第 8 項：GraphicsOption

輸入 `/graphics` 開關視窗（`graphics_option.hpp:72`）。分「基本」和「進階」兩頁，選項和預設值照 `upstream/roBrowserLegacy/src/Preferences/Graphics.js`，滑桿的範圍和間距照 `UI/Components/GraphicsOption/GraphicsOption.html`。數值存進偏好設定檔，鍵名是 `Graphics.` 加 Graphics.js 的欄位名。

| 選項 | ro_client 做法 |
| :-- | :-- |
| 畫面細節（quality 25～100） | 場景用較小的離屏緩衝畫，最後拉伸到視窗（Renderer.js resize 依 quality 縮小 canvas） |
| 解析度 | `SDL_SetWindowSize`；「全螢幕」用 `SDL_SetWindowFullscreen`；「不變」不動視窗 |
| 遊戲游標 | `data/sprite/cursors.spr/.act` 動作 0 第 0 格做成 SDL 彩色游標，原點當熱點 |
| FPS 上限 | 「同螢幕」開 vsync；30／60／90／120 關 vsync，每格用 `SDL_DelayPrecise` 補足 |
| 顯示 FPS | 畫面上方中央顯示每秒格數 |
| 像素完美 | 開：角色貼圖 NEAREST；關：LINEAR（EntityComposer.js）。ro_client 原本就畫 NEAREST，所以預設維持「開」，和 Graphics.js 的預設 false 不同 |
| Bloom、Blur、CAS、FXAA、卡通描邊、Vibrance | `post_process.cpp`，著色器從 `Renderer/Effects/Shaders/GLSL/*.fs` 移植，順序照 `MapRenderer.js` registerPostProcessModules；Bloom 在 1/4 大小的緩衝做亮部（效能模式 1/8） |
| 效能模式、可視範圍 | 場景縮到 75 %（PostProcess.validateBuffers），離主角超過 viewArea 格的單位不畫（EntityManager.js getCulling） |
| 遮擋物淡化（關閉／Dither／Alpha）、不透明度、範圍 | 接到既有的 `OccluderFade`；不透明度和範圍原本是常數，改成可設定（`map_occluder_fade.hpp`、`map_renderer.hpp` 的 `set_occluder_look`） |
| 全部重設 | 回到 Graphics.js 的預設值 |

名字、視窗、天氣和畫面效果（毒、致盲）在後製之後畫，所以不會被縮小或套上效果。roBrowser 的名字和視窗是 HTML，本來就不在 WebGL 畫面裡。

## 5. 第 9 項：上一輪的「部分」

- **排行榜查名字**：`rank_names.cpp`。收到 ZC_ACK_RANKING2 0x0af6 後，對每個還不知道的角色 ID 送 CZ_REQNAME_BYGID。名字到齊或過了 5 秒就印出排行榜，查不到的寫 None。這段照 `Main.js:733` onRank 和 `src/DB/System/OwnerNameResolver.js`（同一個 ID 8 秒內不重送）。
  - opcode：rathena 編譯後的封包表把 `clif_parse_SolveCharName` 登記在 0x00a2（14）、0x0369（6）、0x0884（6）、0x094c（6），這裡送 0x0369，角色 ID 在位移 2。
  - 回應：ZC_ACK_REQNAME_BYGID 0x0af7（`packets.hpp:1735`）是 flag@2、CID@4、name[24]@8。只有自己問過的回應才會被吃掉，其他留給後面的處理（social 分支的製作者名稱）。
- **自動施法與技能選擇的技能名稱**：`CoverageExtras` 多了 `skill_name` 回呼（`coverage_extras.hpp:129` `skill_label`），接 `Online::skill_name`；查不到時才顯示「技能 N」。
- **小地圖 BOSS 標記**：ZC_BOSS_INFO 0x0293 type 1 時記下座標（`entity_fx.hpp:40`），每格畫面在小地圖放紅色標記，換地圖清掉。聊天框訊息仍由 `coverage_extras` 印。
- **超重圖示**：ZC_RECOVER_PENALTY_OVERWEIGHT 0x0ade 帶的百分比，就是 rathena `natural_heal_weight_rate`（`clif.cpp:22038` `clif_weight_limit`；`battle.cpp:8391` renewal 預設 70）。背包視窗的重量從這個百分比起變紅（`inventory_window.hpp:48` `set_heavy_percent`），原本寫死 50 %。roBrowser `Item.js` 只把值存起來，沒有畫圖示。

## 6. 測試

### 6.1 單元測試

`ro_client/tests/entity_fx_test.cpp`（`ro_entity_fx_test`）涵蓋：

- 五種改寫後的位元組。
- 白刃取、瞬移、MVP、千年盾（num 0 時不放）。
- 犧牲連線的 token 與換代。
- 頭飾特效列與移除。
- 任務圖示的顏色和移除。
- 道具技能解析、0x0adf 名字、BOSS 標記、超重百分比、CZ_REQ_CARTOFF。
- 排行榜查名字：送出 0x0369、等待、5 秒後用 None。
- GraphicsOption 指令、滑桿上下限、偏好設定讀寫。

### 6.2 實機

環境是 rathena 測試伺服器，角色 Tester3（商人，char_id 150002）。GM 等級暫時改成 99，測完改回 0。

```
ro_client.exe --mute --no-bgm --online --user tester3 --password tester --no-prefs --trace \
  --packet-lengths <repo>/upstream/roBrowserLegacy/src/Network/Packets/packets2025_len_main.js \
  --ui-test "wait 7000;say @warp prt_fild08;…"
```

`--ui-test` 這次多了兩個動作：

- `point X Y`：在視窗座標點一下，用來測裝備視窗的「卸下」。
- `use ITEMID`：遇到還沒穿上的裝備時改成穿上，用來測頭飾。

| 項目 | 觸發方式 | trace | 截圖（暫存資料夾） |
| :-- | :-- | :-- | :-- |
| 0x0adf | prt_fild08 `@monster poring 2` | `<- 0x0adf (58)` | `02_names`：Poring 名字 |
| 0x0a41、0x01ff | `@useskill 661 1 Tester3`（NPC_PULSESTRIKE） | `<- 0x0a41 (18)`、`<- 0x01ff (10)` ×2 | `03_pulse`：脈震衝撞特效，兩隻 Poring 被擊退 |
| 0x01d1 | `@spiritball 5`、`@monster 1005`、`@useskill 269 5 Tester3` | `<- 0x01d1 (14)` 開、關各一次 | `04_bladestop` |
| 0x08b3 | `@item 11536 5`，吃三次（F_Cat_Hard_Biscuit，`npc/re/quests/quests_malangdo.txt`） | `<- 0x08b3 (46/42/38)` | `05a～c`：頭上「Arrrrgggg...!! Bu. Bu. Bugggggg!!!!」 |
| 0x0a3b | `@item 5914` 後穿上（C_Flutter_Butterfly） | `<- 0x0a3b (11)` | `07_hat`：主角身邊的黃色蝴蝶 |
| 0x01c9 | `@item 716 2`、`@useskill 220 1 Tester3`（塗鴉） | `<- 0x01c9 (97)` | `08_graffiti`（GM 指令放的塗鴉沒有文字） |
| 0x0293 | `@hide`、`@warp prt_sewb4`、使用 BOSS 雷達 12214 | `<- 0x0293 (70)` | `23_boss_mirror`：小地圖左側紅點，聊天框「Golden Thief Bug (50, 78)」 |
| 0x010c | `@monster 1086`、`@useskill 653 1 Tester3`（NPC_EARTHQUAKE，無視防禦）、`@killmonster` | `<- 0x010c (6)` | `24_mvp`、`26_mvp`：MVP 特效 |
| 卸下手推車 | `key Alt+Q`、`point 840 152` | `-> 0x012a (2)`、`<- 0x012b (2)` | `11_equip_before`／`after`：按鈕在手推車卸下後消失 |
| 0x0147 | `@item 601 1`，使用 | `<- 0x0147 (39)`，log「autorun skill 26 level 1」 | `18_flywing`：傳送到 203,139 |
| 技能名稱 | `@jobchange 16`、`@allskill`、`@int 60`、`@heal`、`@useskill 279 1 Tester3` | `<- 0x0afb (16)` | `23`、`28_autospell`：選單是「火箭術」「冰箭術」「雷擊術」 |
| 0x0446 | `@warp izlude 170 205` | `<- 0x0446 (14)` ×6 | `20_izlude_quest`：Charlie 頭上的圖示，小地圖的標記 |
| 0x0440 | `@jobchange 4054`、`@allskill`、`@useskill 2011 1 Tester3` | `<- 0x0440 (10)`，log「effect 749: data/texture/effect/mil_shield.str」 | `29_milshield` |
| 0x0ade | 登入時伺服器送 | `<- 0x0ade (6)` | — |
| GraphicsOption | `open graphics` 和 `click graphics …` | log「graphics: quality 50 …」等 | `12`～`17`、`25`：兩頁視窗、卡通描邊加 Vibrance、Bloom 加 FXAA 加 CAS、畫面細節 50 % 加 FPS、效能模式 |

截圖和 log 留在暫存資料夾，沒有進 repo。

#### 實機沒測到的

- **0x01b0**：要 `setnpcdisplay` 腳本、bClassChange 武器或卡片、生命體進化才會送，測試伺服器沒有現成的觸發點。只做了單元測試。
- **0x01cf**：要另一個玩家或傭兵當犧牲目標，規則不准對其他測試者動手。只做了單元測試。
- **0x08d2**：rathena 不送（見 §2.1）。
- **排行榜名字**：測試伺服器沒有角色有名聲點數，排行榜全是空的，查名字的流程只做了單元測試。
- **千年盾的畫面**：`29_milshield` 截圖時看不到盾牌（推論：mil_shield.str 只播一次，截圖前已經播完）。trace 有收到封包，也有載入 STR。
- **試過但沒成功的做法**：
  - RK_DRAGONHOWLING 2009：第一輪誤用了這個技能 ID，失敗。
  - RK_MILLENNIUMSHIELD 2011 用商人和賢者放：失敗，原因是 `upstream/rathena/src/map/skills/swordman/milleniumshield.cpp` 要求 RK_RUNEMASTERY 9 級以上。
  - 見習貝爾卡諾盧恩石 12390：同樣的原因，沒有效果。
  - 隱身時 `@useskill` 和使用道具不會成功。
  - NPC_PULSESTRIKE 打黃金蟲是 0 傷害，沒有留下 MVP 判定用的傷害紀錄，後來改用 NPC_EARTHQUAKE。

#### 違反測試規則的一次

第三輪測試時角色中毒死亡，回到存檔點 prontera，我沒有發現。第四輪因此在 prontera 用 `@monster 1086` 叫出黃金蟲，大約 4 秒內用 `@killmonster` 清掉（角色當時是隱身）。這一次違反了「不准在 prontera 叫魔物」的規則。

### 6.3 資料還原

測試前 dump 了 Tester3 的 17 張表：

- `char`、`login`、`inventory`、`cart_inventory`、`skill`、`sc_data`、`hotkey`、`quest`、`memo`、`achievement`
- `char_reg_num`、`char_reg_str`、`acc_reg_num`、`acc_reg_str`、`storage`、`skillcooldown`、`bonus_script`

測後有差異的表：

- `char`：職業、等級、經驗、INT、HP／SP、位置、`uniqueitem_counter`、`last_login`。
- `login`：group_id、logincount、lastlogin、web_auth_token。
- `inventory`：新增 7 列。
- `skill`：新增 30 列。
- `sc_data`：手推車 518 被換成 314。
- `achievement`：新增 5 列。
- `char_reg_num`：新增 3 列。

逐表改回去後重新 dump，17 張表排序後都和測前相同。重點值如下：

- `char`：class 5、base_level 10、job_level 10、base_exp 142、prontera 154,191、hp 118、sp 37、option 0。
- `login`：group_id 0。
- `sc_data`：只剩 518，tick -1，val1 1。
- `skill`：1／9、36／5、39／10、41／1。
- `inventory`：909×5、501×3。

log 資料庫（例如 MVP 紀錄）沒有動。

## 7. 沒做或和 roBrowser 不同的地方

- **瞬移**：ZC_FASTMOVE 直接放到目的地。roBrowser 用 15 ms 一格的移動動畫。
- **GraphicsOption**：
  - 游標只用第一格，沒有做游標動畫，也沒有隨狀態（攻擊、對話等）換游標。
  - 效能模式只剔除單位，特效沒有依距離剔除（roBrowser `EffectManager.js` 也會剔除）。
  - 「FPS 上限：同螢幕」靠驅動程式的 vsync。在這台機器上看起來沒有作用，畫面仍是 500～600 FPS（推論：驅動程式設定覆寫）。
- **千年盾**：roBrowser 用 `spiritNum` 決定畫幾面盾，ro_client 的特效列沒有這個參數，只放一次 749 特效。
- **製作者名稱**：0x0af7 由 social 分支處理，這裡只處理自己送出的查詢。

## 8. 查過的資料

- roBrowserLegacy：
  - `src/Engine/MapEngine/Entity.js`、`Skill.js`、`Main.js`、`Item.js`
  - `src/DB/System/OwnerNameResolver.js`
  - `src/UI/Components/Equipment/EquipmentCommon.js`
  - `src/UI/Components/GraphicsOption/GraphicsOption.js`、`.html`
  - `src/Preferences/Graphics.js`
  - `src/Renderer/Effects/PostProcess.js`、`Renderer/Effects/Shaders/*.js`、`GLSL/*.fs`
  - `src/Renderer/MapRenderer.js`、`EntityManager.js`、`EffectManager.js`
  - `src/Renderer/Entity/EntityAction.js`
  - `src/DB/Effects/EffectTable.js`
  - `src/Network/PacketStructure.js`
- rathena：
  - `src/map/clif.cpp`、`packets.hpp`、`packets_struct.hpp`、`clif_packetdb.hpp`、`clif_shuffle.hpp`
  - `src/map/mob.cpp`、`pc.cpp`、`status.cpp`、`battle.cpp`、`atcommand.cpp`、`unit.cpp`、`script.hpp`
  - `src/map/skills/swordman/milleniumshield.cpp`
  - `db/re/skill_db.yml`、`db/re/item_db_usable.yml`、`db/re/mob_db.yml`
  - `conf/battle/player.conf`、`drops.conf`、`client.conf`
  - `npc/re/quests/HelpMeShorty.txt`、`quests_malangdo.txt`
- Hercules：`src/map/packets_struct.h`、`src/map/clif.cpp`。
