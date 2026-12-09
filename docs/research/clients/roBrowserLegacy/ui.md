# UI：GUIComponent、元件樹與版本選擇

目錄：`src/UI/`。主要參考文件：`docs/UIComponent_to_GUIComponent.md`（L1 主要規則）、`docs/UIComponent_to_GUIComponent_Firmware.md`（L2 速查）、`docs/UIComponent_to_GUIComponent_Scars.md`（L0 歷史坑，2,092 行）、`docs/GUIComponent_Version_Dedup_Factory.md`、`docs/CustomElements.md`、`docs/Scrollbar.md`、`docs/how-to/ui-component-development.md`。

## 1. 基礎架構

- **全部元件都繼承 `GUIComponent`**（`src/UI/GUIComponent.js`）：每個元件一個 Shadow DOM，舊的 `UIComponent`／jQuery DOM 寫法已移除。
- DSL：`new GUIComponent('Name', cssText)`；`Component.render = () => htmlText`；hook 有 `init()`（一次）、`onAppend()`（每次顯示）、`onRemove()`（每次隱藏，存偏好）、`onKeyDown`、`onResize`、`onRestore`；註冊 `export default UIManager.addComponent(Component)`。
- `this.ui`：jQuery 相容的最小 proxy（`src/UI/GUI/UIProxy.js`），只為舊程式互通；新程式必須用原生 DOM（`this.getRoot().querySelector(...)`）。
- Custom Elements（`src/UI/Elements/`）：`<ui-button bg hover down>`、`<ui-text msg>`、`<ui-image src>`；舊式 `data-background/hover/down/active/text/preload` 屬性由 `GUI/DataAttrs.js` 處理。
- **外觀以官方資產為主**：視窗框、按鈕、背景是從 GRF 讀 BMP／TGA（`DB.INTERFACE_PATH` = `data/texture/유저인터페이스/`，以 CP949 位元組寫死在 `src/DB/DBManager.js` 第 50 行），CSS 只負責結構與定位；隱藏中的視窗等 `WhenDrawn.js` 才抓圖。
- `Common.css` 同時注入 document 與每個 shadow root；不能用 jQuery `.show()/.hide()`、不能用 `closest('body')`（改 `isConnected`）。
- 尺寸規則：外部尺寸放 `:host`，內部版面放 `#ComponentName`；`prepare()` 會設 `position:absolute; z-index:50`。
- 有 `<input>` 的元件要 `captureKeyEvents = true` 並以 `isEditableFocused()` 保護快捷鍵。
- 文字含 `^RRGGBB` 顏色碼時用 `DB.formatMsgToHtml()`；解碼一律走 `Utils/CodepageManager.js`。
- `GUI/` 底層模組：`GUIDeps.js`（延遲載入重量級依賴，讓 viewer bundle 變小）、`Draggable.js`（拖曳、螢幕邊緣吸附、視窗互相吸附、格點）、`MouseMode.js`（`CROSS`/`STOP`/`FREEZE`，決定滑鼠在 UI 上時是否穿透到 3D 場景）、`NoCursorFallback.js`、`Scrollbars.js`（自訂 RO 風捲軸）、`UIProxy.js`。
- 全域例外：`window._OBJ_DRAG_`（HTML5 `dataTransfer` 在 `dragover` 讀不到資料，所以約 20 個元件共用這個全域傳遞拖曳物件）。

## 2. 依 PACKETVER 選 UI 版本（`src/UI/UIVersionManager.js`）

- 每個多版本元件宣告 `versionInfo`：`default`、`common`、`re`、`prere`、可選 `job`，鍵為日期。選擇規則：取「≤ PACKETVER 的最大日期」；先看 `common`，再依 `renewal` 看 `re` 或 `prere`。
- 例：
  - `Inventory`（`src/UI/Components/Inventory/Inventory.js`）：V0 預設 → 20111207 V1（最愛分頁）→ 20170208 V2（裝備切換）→ 20181219 V3（背包擴充）。
  - `BasicInfo`：V0 → 20090601 V1 → 20160101 V3 → 20180124 V4 → 20200520 V5（註解「不確定四轉支援的確切日期」）；另有 `job` 版本，進圖後依職業再選（`selectUIVersionWithJob`）。
- `getUIController()` 回傳 proxy，`selectAll()` 選 map 階段、`selectAllChar()` 選角色階段。
- 13 個多版本家族已整併為 `*Common.js` factory：BasicInfo、CharCreate、CharSelect、Equipment、Inventory、MiniMap、PartyFriends、PlayerViewEquip、Quest、SkillList、Storage、WinLogin、WinStats。整併規則：元件名稱、`Preferences.get` key、`versionInfo` 對應都不得變動，舊 bug 原樣保留並加 TODO。
- 另有 `clientVersionMode`（`PacketVer`／`PreRenewal`）與標示 DEPRECATED 的 `getEquipmentVersion` 等舊函式（以 20090601 為界）。
- 意義：roBrowser 用「同一份程式＋日期表」重現 2003～2020s 各時期官方 UI 外觀，可以「時光旅行」到任一版本（docs/README.md FAQ）。

## 3. 元件清單（`src/UI/Components/`，101 個目錄）

AGENTS.md 說 100 個；實際 101 個（含 `GuildCompanion`、`InputBox` 等）。

| 類別 | 元件 |
|---|---|
| 進入／帳號 | `Intro`、`WinList`、`WinLogin`、`CharCreate`、`CharSelect`、`PincodeWindow` |
| 角色資訊 | `BasicInfo`、`WinStats`、`StatusIcons`、`Sense` |
| 物品／倉庫 | `Inventory`、`Equipment`、`SwitchEquip`、`PlayerViewEquip`、`Storage`、`Bank`、`CashShop`、`CashShopIcon`、`CartItems`、`ChangeCart`、`CartDecoration`、`CardIllustration`、`ItemInfo`、`ItemObtain`、`ItemPreview`、`ItemSelection`、`ItemCompare` |
| 製作／強化 | `Refine`、`RefineWeaponSelection`、`Enchant`、`EnchantGrade`、`ItemReform`、`LaphineSys`、`LaphineUpg`、`MakeArrowSelection`、`MakeItemSelection`、`MakeReadBook` |
| 技能 | `SkillList`、`SkillListMH`、`SkillDescription`、`SkillTargetSelection`、`ShortCut`、`ShortCuts`、`ShortCutOption` |
| 溝通 | `ChatBox`、`ChatBoxSettings`、`ChatRoom`、`ChatRoomCreate`、`WhisperBox`、`Emoticons`、`Announce` |
| NPC／任務／商業 | `NpcBox`、`NpcStore`、`NpcMenu`、`Quest`、`Trade`、`Vending`、`VendingShop`、`VendingReport`、`Mail`、`Rodex`、`Roulette`、`SlotMachine` |
| 社交／同伴 | `PartyFriends`、`Guild`、`GuildCompanion`、`Clan`、`EntityRoom`、`HomunInformations`、`MercenaryInformations`、`PetInformations`、`PetEvolution` |
| 導航 | `MiniMap`、`WorldMap`、`Navigation`（含 `PathFindingWorker.js`、`MapPathFinder.js`、`NavigationRouteState.js`）、`PrivateAirship`、`MapName` |
| 系統／設定 | `GraphicsOption`、`SoundOption`、`FPS`、`Escape`、`Error`、`WinPopup`、`WinPrompt`、`InputBox`、`Captcha`、`CheckAttendance`、`Reputation`、`PvPCount`、`PvPTimer`、`PCGoldTimer`、`ContextMenu`、`EntitySignboard`、`JoystickUI`、`MobileUI` |
| 資產 viewer | `GrfViewer`、`ModelViewer`、`StrViewer`、`EffectViewer`、`GrannyModelViewer` |

### 值得注意的元件

- `Intro`：拖放／點選 client 資料夾的 drop zone（`Intro.js` 第 132–148 行），另有 `Preferences.js`（`_serverEditMode` 時可在前端編輯伺服器設定）與粒子背景。
- `WinLogin`：可選 `.rrf` 回放檔（見 engine.md §7）。
- `Navigation`：讀 `navi_*_krpri.lub` 建立跨地圖路徑圖，於 Worker 內算同圖路徑。
- `ShortCut`：PACKETVER ≥ 20170315 時可把快捷列存到 rAthena web-server（`/userconfig/load|save`）。
- `MobileUI`／`JoystickUI`：行動裝置觸控操作（`src/Core/Mobile.js` 仍有 3 個 TODO：鍵盤 resize、body overflow、RWD）。

## 4. 已知 UI 缺口（程式中可見）

- `ZC.UI_OPEN` 的 0–6、9 類型未實作（engine.md §5）。
- `Inventory/InventoryCommon.js` 第 153 行 TODO：V1/V2 的頁尾工具（交易鎖、排序）永遠不會顯示。
- `Roulette.js` 第 248 行 TODO：未顯示輪盤資訊。
- `GrfViewer.js` 第 274 行：Properties 尚未支援。
- `Guild.js` 第 1813 行註解「Not implemented by gravity」。
