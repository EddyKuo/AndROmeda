# 全職業技能測試紀錄（2026-12-07）

這份是全職業、全技能逐一實測的總紀錄：測了什麼、怎麼測、結果如何、這輪修掉哪些 client 問題、還剩什麼。每個技能的逐列結果（含截圖檔名）在 [skill-sweep-results.md](skill-sweep-results.md)，由工具產生；技能清單在 [skill-list.md](skill-list.md)；測試工具的用法與分類定義在 [skill-sweep.md](skill-sweep.md)。

## 1. 測試範圍與環境

| 項目 | 內容 |
| --- | --- |
| client | 分支 `feature/ro-client-skills`，合併 `9c4e26f` 之後的版本（含 fx-func、fx-proc、skill-targets 三個分支） |
| server | 本機 docker 的 rathena（PACKETVER 對照見 `docs/project/version-matrix.md`），沒有重啟、沒有改 `server/conf` |
| 測試角色 | 帳號 `skilltest2`，角色 `SkillTest2`（char_id 150009），GM 99 |
| 地點 | `prt_fild01` 188,206；魔物用 `@monster` 叫在角色右邊 3 格（`--mob-at 3,0`） |
| 職業 | `build/skill_list.tsv` 的 79 個職業、1137 個技能（同一技能只在第一次出現的職業測） |
| 限定性別的職業 | 舞孃、吉普賽、漫遊舞者、Trouvere、Oboro、Shiranui 這 6 個只有女性能轉，測試時先把角色改成女性、測完改回男性 |
| 輸出 | `assets/skill-test/full2/`：`raw.tsv`、`results.tsv`、`client.log`，以及 `shots/` 的 1198 張截圖（Git 忽略） |

重跑指令（男性能轉的職業；女性職業要先改 DB 的 `char.sex`、`login.sex`）：

```sh
python tools/testing/skill_sweep.py run --plan build/skill_list.tsv --out assets/skill-test/full2 \
  --user skilltest2 --password tester --char-id 150009 --spot prt_fild01,188,206 --mob-at 3,0 \
  --cwd <repo> --rathena upstream/rathena \
  --packet-lengths upstream/roBrowserLegacy/src/Network/Packets/packets2025_len_main.js --jobs <職業 ID 清單>
python tools/testing/skill_sweep.py report --out assets/skill-test/full2 --markdown docs/development/ro-client-features/skill-sweep-results.md
```

## 2. 怎麼測

每個技能都照下面的順序做一次，對象是「兩者皆可」的技能各測一次（對敵人、對隊友）：

1. 換職業時：`@itemreset` 清背包、`@jobchange`、等級與技能全滿、補 zeny。
2. 每個技能前：補 HP／SP、重設冷卻、給技能需要的觸媒、箭矢、武器，等到裝上才施放。
3. 前置條件：技能要求的狀態先施放對應技能（例如 Imperial Guard 的架式），魔導機甲的零件放進背包，Soul Reaper 用 `@soulball` 補靈魂。
4. 依施放對象（`cast_on`，規則來自 rathena `skill_db.yml` 與 `skill.cpp`）選目標：敵人、自己、隊友、地面、陷阱。
5. 施放後記下：伺服器回應、client 播的效果 ID、傷害數字、自己與目標的狀態變化、左下聊天框的系統訊息，並截圖。
6. 收尾：關掉技能開的選單（鑑定、精煉、修理、製作、材料、露天商店設定），解除隱藏狀態，再進下一個。

## 3. 結果

`results.tsv` 共 1444 列（技能出現在多個職業、或兩種對象各測一次，都會多一列）：

| 分類 | 列數 | 意思 |
| --- | ---: | --- |
| 成功有效果 | 738 | 伺服器接受，client 播了這個技能的效果 |
| 伺服器拒絕 | 256 | 伺服器回失敗（原因見 §5） |
| 被動 | 179 | 被動技能，不施放 |
| 成功但無效果 | 155 | 伺服器接受，但 client 沒有播到這個技能的效果 |
| 無法測 | 75 | 測試環境做不到（§5） |
| 沒有回應 | 41 | 伺服器沒回任何封包（§5） |

和這輪開始前的第一次完整測試比：有效果從 654 增加到 738，沒有回應從 522（後段整串被卡住）降到 41。

## 4. 這輪修掉的 client 問題

玩家也會遇到的：

- 箭矢、子彈裝不上：`Online::equip` 要求物品有裝備位置，彈藥沒有。改成彈藥一律裝到彈藥欄（rathena `clif_parse_EquipItem`）。
- 關掉露天商店設定視窗沒通知伺服器，之後所有技能都被丟掉。改成送 `CZ_REQ_OPENSTORE2` 取消（roBrowserLegacy `Vending.js` 的取消鈕）。
- 武器精煉、武器修理清單按取消沒通知伺服器，同樣卡住所有技能。改成送 index -1／0xFFFF（`Skill.js`、rathena `skill_repairweapon`）。
- 很多技能 roBrowserLegacy 的 `SkillEffect.js` 沒列，client 不知道要播什麼。改從 rustnarok-client 的 `src/fx/effects.txt`（MIT／Apache-2.0）補 204 個技能，大主教的讚美詩、拉姆斯、Renovatio 都在裡面。
- 209 個技能會用到、但效果表沒定義的效果 ID，其中 134 個現在畫得出來：46 個靠資料補，88 個移植自 rustnarok-client 的程式畫法（[fx-procedural.md](fx-procedural.md)）。
- 帶 EZ2 偏移的 STR 效果放在單位身上時高了約 2.3 格，畫在頭上。改成和 roBrowserLegacy `StrEffect.js` 一樣置中在身體（[skill-sweep.md](skill-sweep.md) §6）。
- 身體位移類技能（MO_BODYRELOCATION、NJ_SHADOWJUMP 等）的施放姿勢，以及 SkillAction.js 的連續揮擊（音速投擲 8 下、奧義箭亂舞 9 下）。

測試工具本身的修正（不影響玩家）：測試點改在能站的格子、不再反覆傳送；換職業清背包避免超重；Summoner 的躲藏用 `@die`／`@alive` 解除；每個技能前關掉所有會卡技能的選單；連續 5 個技能沒回應時在 log 印警告。

## 5. 還沒成功的部分與原因

**伺服器拒絕（256）**：大多是伺服器的正常規則，client 有照實顯示失敗。

- `cause 0`（150）：機率型或條件型失敗，例如偷竊、卸除裝備、合奏要搭檔、陷阱要陷阱道具、天使之淚要水。
- 地圖不允許（34）：漫遊舞者／Minstrel 的歌曲只能在 PvP 地圖用（rathena `skill.cpp` `skill_isNotOk` 的 `mapdata_flag_vs`）。
- 其他：缺召喚物或元素（`SUMMON_NONE`、`EL_SUMMON`）、目標不對（`TOTARGET`）、條件不符（`CONDITION`）、武器不符。

**成功但無效果（155）**：

- 95 列是 `SkillEffect.js` 和 rustnarok 都沒有這個技能的效果對照，多半是只有狀態圖示或傷害數字、本來就沒有額外特效的技能（推論：沒有官方 client 可以逐一對照）。
- 其餘是效果表有列、但這次沒播到，要逐一看截圖再查。

**沒有回應（41）**：伺服器沒回封包。

- 連擊技（MO_CHAINCOMBO、CH_TIGERFIST 等）要在連擊時間內接著用。
- 跆拳道的踢技要先進入對應的架式。
- 獵人的解除陷阱、彈簧陷阱要有陷阱當目標。
- 靈魂連結（SL_*）、部分十字軍與 Kagerou 技能要特定職業或隊友當目標。

**無法測（75）**：44 列是 `@allskill` 之後伺服器技能清單裡沒有這個技能（任務技能、結婚技能等）；23 列是要隊友才能放（這輪沒有第二個角色）；其餘是必要武器或彈藥裝不上。

## 6. 尚未完成

- 隊友技能用第二個角色測：工具已經支援（`--ally-user` 等參數，見 skill-sweep.md），但這輪沒有用，要不要建專用的測試帳號等使用者決定。
- 75 個效果 ID 還畫不出來：62 個連 rustnarok 都沒畫；其餘缺渲染功能（狀態結束事件、不做深度測試的繪製、精靈旋轉等），見 [fx-procedural.md](fx-procedural.md) §5。
- 2026-12-07 第三批（`feature/ro-client-fx-rest`）補上上述渲染功能，再畫 22 個 ID；noeffect 60 列的原因與修正、還沒畫的 ID 與原因，見 [fx-procedural.md](fx-procedural.md) §6、§7。
- 動作細節：停格、施放後接戰鬥待機、依 ACT 原速播放已經在 `feature/ro-client-motion` 完成；詠唱結束後的姿勢和三個參考不一致的地方還等使用者決定，見 [skill-motion.md](skill-motion.md)。
- 效果的位置和時間點都還沒有和官方 client 逐格比對。
