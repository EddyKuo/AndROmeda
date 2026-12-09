# WARP Patch 目錄（全部 262 個）

> 來源：`upstream/WARP/Patches.yml`（`include` 清單）＋ `upstream/WARP/Patches/*.yml`（9 個檔、59 個群組、262 個 patch）。實作檔在 `upstream/WARP/Scripts/Patches/`。
> 中文說明依 yml 的 `desc` 翻譯整理，括號內補充來自實作腳本的事實。★ = yml 標 `recommend: yes`（共 39 個）。「互斥」= 群組 `mutex: true`，群組內只能選一個。
> 注意：`Patches.yml` 還 include 了 `Patches/Misc.yml`、`Patches/Premium.yml`，但這兩個檔在 repo 中不存在。
> 實作欄的 `.ejs` 為加密腳本，內容無法閱讀。

## 統計

| yml 檔 | 群組數 | patch 數 |
|---|---|---|
| `Patches/Character.yml` | 8 | 31 |
| `Patches/Client.yml` | 14 | 39 |
| `Patches/Data.yml` | 8 | 57 |
| `Patches/Env.yml` | 5 | 18 |
| `Patches/Network.yml` | 3 | 19 |
| `Patches/Sound.yml` | 1 | 4 |
| `Patches/Special.yml` | 2 | 7 |
| `Patches/UI.yml` | 7 | 59 |
| `Patches/Window.yml` | 11 | 28 |
| **合計** | **59** | **262** |

## 依主題快速索引（跨 yml 檔）

| 主題 | 相關 patch |
|---|---|
| 登入流程／登入視窗 | `RestoreLoginWindow`★、`UseOldLogin`★、`UseSSOLogin`、`SkipServiceSelect`、`OpenToServiceSelect`★、`CancelToLogin`★、`DisConnToLogin`、`ShowCancelBtn`、`ShowRegisterBtn`、`NoLoginOTP`、`HideLicense`/`ShowLicense` |
| 伺服器位址／clientinfo | `RestoreClientInfo`、`CustomClientInfo`、`CallKoreaClientInfo`★、`NoHardCodedAddr`★、`NoHardCodedIP`、`EnableDnsSupport`★、`EnableProxy`、`IgnoreAccArg` |
| 封包加密／混淆 | `NoPacketEncr`、`NoEncrForLC`、`NoLoginEncr`★、`NoPassEncr`、`CustomFirstKey`/`Second`/`Third`、`HidePacketsFromPEEK`、`NoCDefender`★ |
| GRF／data 讀取 | `DataFolderFirst`、`GRFsFromIni`★、`GRFsEmbedded` |
| lua/lub／txt 載入 | `CustomItemInfoLub`★ 等 12 個 `Custom*Lub`、`ItemInfoPerServer`、`LoadKrExtSettings`、`CustomQuestLua`、`SkipSignBoard`、`SkipTownInfo`、`UseStateLubIcon`、`NoMapInfo`、`MsgStrings`★、`QuestDisplay`★、`AddLuaOverrides` |
| 職業／外觀表 | `CustomJobs`、`CustomHomuns`、`CustomShields`、`CustomPlayerSkills` 等、`Allow65kHairs`、`IncrHairStyles`、`IncrViewID`、`No3DBoneLimit`、`OfficialPal`、`BodyPal*`、`HeadPal*` |
| 防護／檢查移除 | `NoHShield`★、`NoGGuard`★、`NoCDefender`★、`NoFilenameCheck`★、`No1and1Arg`★、`IgnoreDebugger`、`NoAdminNeeded`、`HKLMtoHKCU` |
| 多開 | `NoMultiWindow`（注意：這是**禁止**多開，不是允許多開） |

---

## Character.yml

### CustomChar — CHARACTER CUSTOMIZATION
| Patch ID | 英文標題 | 說明 | 實作 |
|---|---|---|---|
| `OfficialPal` | Use official cloth palettes | 所有 Langtype 都使用官方衣服調色盤；與 Enable Custom Jobs 不能並用 | `OfficialPal.qjs` |
| `NoGMSprite` | Disable GM sprite | 停用 GM 專用 sprite，但保留黃色名字與管理員右鍵選單等功能 | `NoGMSprite.qjs` |
| `ShowBGEmblem` | Enable Emblem hover for BG [Experimental] | 戰場（Battleground）模式也在角色頭上顯示公會徽章（原本只有 GvG） | `ShowBGEmblem.qjs` |
| `RestoreModelCulling` | Restore model culling | 擋在角色前面的模型變半透明 | `RestoreModelCulling.qjs` |
| `Intravision` | Always see hidden/cloaked objects | 永遠看得到隱身物件的黑影（如同有 Intravision 狀態） | `Intravision.qjs` |
| `CustomQSDelay` | Customize Quick Switch delay | 自訂快速換裝延遲 tick | `CustomQSDelay.qjs` |
| `AllowPL2Leave` | Allow party leader to leave | 同地圖沒有隊員時允許隊長離隊 | `AllowPL2Leave.qjs` |
| `AllowSkillSpam` | Allow spam skills by hotkey | 按住快捷鍵可連續施放技能 | `AllowSkillSpam.qjs` |
| `AllowGuildInClan` | Allow guild activities in clan | 移除加入 clan 時的公會功能限制 | `AllowGuildInClan.qjs` |
| `RestoreAutoFollow` | Restore auto follow | 在 RO Zero client 恢復自動跟隨 | `RestoreAutoFollow.qjs` |
| `CustomAFStopDelay` | Customize auto follow stop delay | 自訂自動跟隨「停止」延遲（patch 預設輸入 10000） | `CustomAutoFollow.qjs` |
| `DrawShieldOnTop` | Draw Shield on top | 盾牌 sprite 拉近鏡頭，畫在其他玩家 sprite 之上 | `DrawShieldOnTop.qjs` |
| `ShowGvGDamage` | Show Damage for GvG | GvG 地圖顯示傷害數字 | `ShowGvGDamage.qjs` |

### IncrHairs — INCREASE HAIRS（互斥）
| Patch ID | 英文標題 | 說明 | 實作 |
|---|---|---|---|
| `Allow65kHairs` | Allow 65k hair styles | 髮型上限拉到 65535 | `IncrHairs.qjs` |
| `IncrHairStyles` | Increase hair styles | 髮型上限改為自訂值（最多 65535，預設輸入 100） | `IncrHairs.qjs` |

### CustomAutoFollow — AUTO FOLLOW CUSTOMIZATION（互斥）
| Patch ID | 英文標題 | 說明 | 實作 |
|---|---|---|---|
| `NoAutoFollow` | Disable auto follow | 停用 Shift+右鍵 自動跟隨 | `CustomAutoFollow.qjs` |
| `DecrAFDelay` | Decrease auto follow delay | 縮短自動跟隨延遲（預設輸入 1000，上限 1000） | `CustomAutoFollow.qjs` |

### CustomAura — AURA CUSTOMIZATION
| Patch ID | 英文標題 | 說明 | 實作 |
|---|---|---|---|
| `CustomAuraSprites` | Customize Aura sprites | 讓傳送點不受光環 sprite 影響；需自備 `data\texture\effect` 下的 `aurafloat.tga`、`auraring.bmp` | `CustomAura.qjs` |
| `CustomAuraLimits` | Customize Aura display limits | 依職業與等級自訂顯示光環的門檻（輸入 `Inputs/AuraSpec.yml`） | `CustomAura.qjs` |

### CustomChatColor — CHAT COLOR CUSTOMIZATION
| Patch ID | 英文標題 | 說明 | 實作 |
|---|---|---|---|
| `CustomGMColor` | Customize chat color (GM) | GM 聊天顏色，預設 ffff00（黃） | `CustomChatColor.qjs` |
| `CustomGuildColor` | Customize chat color (Guild) | 公會聊天顏色，預設 b4ffb4（淺綠） | `CustomChatColor.qjs` |
| `CustomPartyColor` | Customize chat color (Party - Others) | 隊伍聊天（他人），預設 ffc8c8 | `CustomChatColor.qjs` |
| `CustomPartyColorSelf` | Customize chat color (Party - Self) | 隊伍聊天（自己），預設 ffc800 | `CustomChatColor.qjs` |
| `CustomPublicColor` | Customize chat color (Public - Others) | 公開聊天（他人），預設 ffffff | `CustomChatColor.qjs` |
| `CustomPublicColorSelf` | Customize chat color (Public - Self) | 公開聊天（自己），預設 00ff00 | `CustomChatColor.qjs` |

### SkipCheatCheck — SKIP CHEATER CHECK
| Patch ID | 英文標題 | 說明 | 實作 |
|---|---|---|---|
| `SkipInFriendList` | Skip Friend list cheat check | 密語者名字跟好友相似時不跳警告 | `SkipCheatCheck.qjs` |
| `SkipInGuildList` | Skip Guild Member cheat check | 密語者名字跟公會成員相似時不跳警告 | `SkipCheatCheck.qjs` |

### WalkDelay — WALK DELAY（互斥）
| Patch ID | 英文標題 | 說明 | 實作 |
|---|---|---|---|
| `NoWalkDelay` | Remove Walk Delay | 走路點擊無延遲（client 可能送出更多／重複封包） | `WalkDelay.qjs` |
| `CustomWalkDelay` | Customize Walk Delay | 自訂走路點擊延遲（預設輸入 600，0–1000） | `WalkDelay.qjs` |

### ResButtonVis — RESURRECT BUTTON VISIBILITY（互斥）
| Patch ID | 英文標題 | 說明 | 實作 |
|---|---|---|---|
| `HideResButton` | Skip Resurrection button | 身上有 Token of Ziegfried 死亡時不顯示復活按鈕 | `ResButtonVis.qjs` |
| `ShowResButton` | Always show Resurrection button | 不論地圖類型，有 Token of Ziegfried 就顯示復活按鈕 | `ResButtonVis.qjs` |

---

## Client.yml

### ResizeHealthBar — RESIZE HP BAR
| Patch ID | 英文標題 | 說明 | 實作 |
|---|---|---|---|
| `ResizePlayerBar` | Resize Player HP/SP bar | 自訂玩家 HP/SP 條大小（預設輸入 60×9） | `ResizePlayerBar.qjs` |
| `ResizeNormalBar` | Resize Normal mob HP bar | 自訂一般怪 HP 條大小 | `ResizeMobBar.qjs` |
| `ResizeMiniBossBar` | Resize Mini-Boss mob HP bar | 自訂小王 HP 條大小 | `ResizeMobBar.qjs` |
| `ResizeBossBar` | Resize Boss mob HP bar | 自訂 Boss HP 條大小 | `ResizeMobBar.qjs` |

### DisableEffect — DISABLE EFFECT
| Patch ID | 英文標題 | 說明 | 實作 |
|---|---|---|---|
| `NoEarthQuake` | Disable Quake skill effect | 停用地震技能畫面效果 | `DisableEffect.qjs` |
| `NoWavyScreen` ★ | Disable Hallucination wavy screen | 停用幻覺（畫面波動）效果 | `DisableEffect.qjs` |
| `NoBlindness` | Disable Blind skills effect | 停用致盲（畫面變暗）效果 | `DisableEffect.qjs` |

### EnableSlashCmd — SLASH COMMANDS
| Patch ID | 英文標題 | 說明 | 實作 |
|---|---|---|---|
| `EnableWho` ★ | Always enable '/who' command | 所有 Langtype 開放 `/w`、`/who` | `EnableSlashCmd.qjs` |
| `EnableShowName` ★ | Always enable '/showname' command | 所有 Langtype 開放 `/showname` | `EnableSlashCmd.qjs` |
| `EnableUnknCmds` | Allow unknown '/command's [Experimental] | 未知的 `/指令` 送給伺服器處理，而不是顯示「Invalid command」 | `EnableSlashCmd.qjs` |

### NoSkillChatter — SKILL CHATTER REMOVAL
| Patch ID | 英文標題 | 說明 | 實作 |
|---|---|---|---|
| `NoDancerScream` | Remove Dancer's Scream chatter | 移除 Dancer's Scream 從 `dc_scream.txt` 隨機喊話 | `NoSkillChatter.qjs` |
| `NoBardFrostJoke` | Remove Bard's Frost Joke chatter | 移除 Frost Joke 從 `ba_frostjoke.txt` 隨機喊話 | `NoSkillChatter.qjs` |

### ResizeBox — RESIZE BOX
| Patch ID | 英文標題 | 說明 | 實作 |
|---|---|---|---|
| `ResizeChatBox` | Resize Chat Box | 主／戰鬥聊天輸入上限 70 字改為自訂（常用 234） | `ResizeBox.qjs` |
| `ResizeChatRoomBox` | Resize Chat Room Box | 聊天室輸入上限 70 字改為自訂 | `ResizeBox.qjs` |
| `ResizePMBox` | Resize PM Box | 密語輸入上限 70 字改為自訂 | `ResizeBox.qjs` |
| `ResizeNpcBox` | Resize NPC Dialog Box | NPC 對話輸入上限改為 2052–4096 | `ResizeBox.qjs` |

### RouletteVis — ROULETTE VISIBILITY（互斥）
| Patch ID | 英文標題 | 說明 | 實作 |
|---|---|---|---|
| `HideRoulette` | Hide Roulette icon | 隱藏輪盤圖示 | `RouletteVis.qjs` |
| `ShowRoulette` | Show Roulette icon | 在新 client 恢復輪盤圖示 | `RouletteVis.qjs` |

### CashShop — CASH SHOP CUSTOMIZATION
| Patch ID | 英文標題 | 說明 | 實作 |
|---|---|---|---|
| `MoveShopIcon` | Move Cash Shop icon | 移動商城圖示座標（正值相對左上、負值相對右下；預設輸入 -187,16） | `CashShop.qjs` |
| `ZeroCinShop` | Enforce 0 C in Cash Shop | 商城的 C 欄位固定用 0，不用亂數 | `CashShop.qjs` |
| `DefShopBrowser` | Use default web browser in Cash Shop | 商城內 URL 用預設瀏覽器開，不用 IE | `CashShop.qjs` |

### EquipPreview — SHOP EQ PREVIEW
| Patch ID | 英文標題 | 說明 | 實作 |
|---|---|---|---|
| `PreviewInShop` | Enable equipment preview in Cash Shop | 商城右鍵出現裝備預覽按鈕（伺服器端也要開） | `PreviewInShop.qjs` |
| `PreviewInTrader` | Enable equipment preview in Trader Shop | 舊式 Trader 商店的裝備預覽（2017+ client） | `PreviewInTrader.ejs` |

### CashShopVis — CASH SHOP VISIBILITY（互斥）
| Patch ID | 英文標題 | 說明 | 實作 |
|---|---|---|---|
| `HideCashShop` | Hide Cash Shop icon | 隱藏商城圖示 | `CashShopVis.qjs` |
| `ShowCashShop` | Show Cash Shop icon | 恢復商城圖示（主要是 RE client 會藏） | `CashShopVis.qjs` |

### IncrCamAngle — CAMERA ANGLES（互斥）
| Patch ID | 英文標題 | 說明 | 實作 |
|---|---|---|---|
| `LowCamAngle` | Increase Camera Angles (LOW) | 鏡頭角度範圍放寬到約 30 度（程式值 29.5） | `IncrCamAngle.qjs` |
| `MediumCamAngle` ★ | Increase Camera Angles (MEDIUM) | 約 42 度 | `IncrCamAngle.qjs` |
| `HighCamAngle` | Increase Camera Angles (HIGH) | 約 65 度，接近地面視角 | `IncrCamAngle.qjs` |

### IncrZoom — ZOOM OUT（互斥）
| Patch ID | 英文標題 | 說明 | 實作 |
|---|---|---|---|
| `Zoom25Percent` | Decrease Zoom Out (to 25%) | 拉遠上限約 25%（FAR_DIST 改 256.0） | `IncrZoom.qjs` |
| `Zoom50Percent` | Increase Zoom Out (to 50%) | 約 50%（510.0） | `IncrZoom.qjs` |
| `Zoom75Percent` | Increase Zoom Out (to 75%) | 約 75%（816.0） | `IncrZoom.qjs` |
| `ZoomMax` | Increase Zoom Out (to Max) | 最大（1224.0） | `IncrZoom.qjs` |

### LoginMode — LOGIN MODE（互斥）
| Patch ID | 英文標題 | 說明 | 實作 |
|---|---|---|---|
| `RestoreLoginWindow` ★ | Restore Login Window | 繞過 Gravity 的 token 登入，恢復帳密登入視窗（內部也會套 `UseOldLogin`） | `LoginMode.qjs` |
| `UseSSOLogin` | Use SSO Login Packet | 所有 Langtype 都用 SSO 登入封包（給 launcher 帶帳密用） | `LoginMode.qjs` |
| `UseOldLogin` ★ | Use Old Login Packet | 啟用舊的 0x64 登入封包；給已無法恢復登入視窗的新 client | `LoginMode.qjs` |

### ChatRepeat — CHAT REPEAT（互斥）
| Patch ID | 英文標題 | 說明 | 實作 |
|---|---|---|---|
| `UnlimitedChatRepeat` | Allow unlimited chat repeat | 移除重複發言行數限制 | `ChatRepeat.qjs` |
| `LimitedChatRepeat` | Customize chat repeat limit | 重複發言上限從 2 改為自訂 | `ChatRepeat.qjs` |

### CustomSleep — SLEEP DELAY CUSTOMIZATION
| Patch ID | 英文標題 | 說明 | 實作 |
|---|---|---|---|
| `AddInpDelay` | Add Input Delay | 增加輸入延遲 | `CustomSleep.qjs` |
| `CustomGameLoopDelay` | Customize game loop delay | 自訂遊戲迴圈內的 sleep 延遲 | `CustomSleep.qjs` |

---

## Data.yml

### CustomData — DATA CUSTOMIZATION
| Patch ID | 英文標題 | 說明 | 實作 |
|---|---|---|---|
| `CustomMaxEmbFileSize` | Customize Max Emblem file size | 公會徽章檔案大小上限（預設輸入 0xC800 = 51200） | `CustomMaxEmbFileSize.qjs` |
| `CustomRodexTax` | Customize Rodex tax | 自訂 Rodex 寄物稅（預設輸入 0x9C4 = 2500） | `CustomRodexTax.qjs` |
| `CustomGuildExpLimit` | Customize guild exp limit | 公會經驗上繳上限，預設 50% | `CustomGuildExpLimit.qjs` |
| `CustomAdvAgencyLimits` | Customize adventurer agency levels | 冒險者仲介所預設等級範圍（預設輸入 -5,5） | `CustomAdvAgencyLimits.qjs` |
| `EnableEotFonts` | Enable Official custom .eot Fonts | 所有 Langtype 可用 data 下的官方 EOT 字型 | `EnableEotFonts.qjs` |
| `FixFontsCharset` | Fix charset for Fonts | 官方 EOT/OTF 字型使用正確 charset | `FixFontsCharset.qjs` |
| `AlwaysAscii` ★ | Use Ascii on All | 不論字型或 Langtype 都啟用 ASCII | `AlwaysAscii.qjs` |
| `CustomSSQuality` | Customize screenshot quality | 截圖 JPEG 品質（預設輸入 50） | `CustomSSQuality.qjs` |
| `CallKoreaClientInfo` ★ | Always call SelectKoreaClientInfo() | 呼叫 `SelectClientInfo()` 時一併呼叫 `SelectKoreaClientInfo()`，開出韓服限定功能 | `CallKoreaClientInfo.qjs` |
| `RestoreClientInfo` | Restore the use of clientinfo xml | 恢復讀取 clientinfo.xml（檔名可自訂），同時停用硬編碼伺服器位址 | `RestoreClientInfo.ejs` |
| `DataFolderFirst` | Read data folder first | `data` 資料夾內容優先於 GRF | `DataFolderFirst.qjs` |
| `PlainTextDesc` ★ | Use plain text descriptions | txt 內容當 ASCII 處理，不當編碼 | `PlainTextDesc.qjs` |
| `LoadKrExtSettings` | Always load korea ExternalSettings lua file | 所有 Langtype 載入韓服 `ExternalSettings_kr` | `LoadKrExtSettings.qjs` |
| `IncrViewID` | Increase headgear viewID limit | 頭飾 ViewID 上限（依 client 1000–3000）改為自訂（最大 64000） | `IncrViewID.qjs` |
| `No3DBoneLimit` | Remove 3D bones limit | 移除 3D 怪（Granny）的硬編碼 ID 限制 | `No3DBoneLimit.qjs` |
| `CustomQuestLua` | Load custom Quest Lua/Lub files | 依 YAML 清單載入自訂任務 lua（須放 `lua files\quest`；`Inputs/QuestLuaList.yml`） | `CustomQuestLua.qjs` |
| `IncrMapQuality` | Increase map quality | 地圖貼圖用 32-bit 色彩 | `IncrMapQuality.qjs` |
| `EnableEffectTool` | Enable effect for all maps | 所有地圖都載入 EffectTool 資料夾對應檔 | `EnableEffectTool.qjs` |
| `ItemInfoPerServer` | Load iteminfo based on char server | 載入 ItemInfo 時以選擇的角色伺服器名稱當 `main` 參數 | `ItemInfoPerServer.qjs` |
| `UseStateLubIcon` | Use icons from stateiconimginfo.lub | 停用硬編碼狀態圖示，只讀 `stateiconimginfo.lub` | `UseStateLubIcon.qjs` |
| `FixActDelay` | Fix act delay | 修正大量影格 act 檔的延遲 | `FixActDelay.qjs` |
| `CustomDLL` | Add custom DLLs | 讓 client 載入指定 DLL 與函式（重建 import table；`Inputs/DLLSpec.yml`；2014-07～2017-07 client 不支援） | `CustomDLL.qjs` |
| `HideBuildInfo` ★ | Hide build info | 把 client 內建 build 資訊全部「NULL 化」 | `HideBuildInfo.ejs` |
| `NoCameraLock` | Disable camera lock | 停用 `ViewPointTable.txt` 的鏡頭旋轉鎖定 | `NoCameraLock.qjs` |
| `NoMapInfo` | Disable map signs | 停用 mapInfo lub 的進圖地名牌 | `NoMapInfo.qjs` |
| `FixArrowsCharset` | Translate arrows to English | 熱鍵設定 UI 的箭頭與選單按鈕文字改英文 | `FixArrowsCharset.qjs` |
| `BossDropIdentified` | Use 'identified' drops for Boss (MVP) mob | MVP 掉落物顯示已鑑定名稱 | `BossDropIdentified.qjs` |
| `TranslateClient` ★ | Translate client | 依對照檔（預設 `Inputs/Translations_EN.yml`）翻譯硬編碼韓文字串 | `TranslateClient.qjs` |
| `TranslateTaekwon` ★ | Translate taekwon names | 跆拳系職業韓文名改英文 | `TranslateTaekwon.qjs` |
| `CustomCaptchaDecomp` | Customize Captcha Decomp size | captcha 圖片 zlib 最大解壓大小 | `CustomCaptchaDecomp.qjs` |

### DisableProtect — DISABLE PROTECTION
| Patch ID | 英文標題 | 說明 | 實作 |
|---|---|---|---|
| `NoHShield` ★ | Disable HShield | 停用 HackShield（並從 import 移除 `aossdk.dll`） | `DisableProtect.qjs` |
| `NoGGuard` ★ | Disable Game Guard | 停用 nProtect GameGuard（Renewal client 有） | `DisableProtect.qjs` |
| `NoCDefender` ★ | Disable Cheat Defender Game Guard | 停用新 client 的 Cheat Defender（關閉 `CDClient.dll` 封包加密旗標，可選複製 `Inputs/CDClient.dll`） | `DisableProtect.qjs` |

### SkipLub — SKIP LUB
| Patch ID | 英文標題 | 說明 | 實作 |
|---|---|---|---|
| `SkipSignBoard` | Skip SignBoard lubs | 跳過 SignBoardList 系列 lub | `SkipLub.qjs` |
| `SkipTownInfo` | Skip Towninfo lub | 跳過 `Towninfo.lub` | `SkipLub.qjs` |

### ReadTxtFile — READ .txt FILE
| Patch ID | 英文標題 | 說明 | 實作 |
|---|---|---|---|
| `MsgStrings` ★ | Always read msgstringtable.txt | 介面訊息一律讀 `msgstringtable.txt`，不顯示內建韓文 | `ReadTxtFile.qjs` |
| `QuestDisplay` ★ | Always read questid2display.txt | 所有 Langtype 都讀 `questid2display.txt`（原本只有 0；Zero client 不適用） | `ReadTxtFile.qjs` |

### CustomPath — PATH CUSTOMIZATION
| Patch ID | 英文標題 | 說明 | 實作 |
|---|---|---|---|
| `CustomDefaultBGM` | Customize Default BGM file | 登入後預設 BGM 從 `bgm\01.mp3` 改為自訂 | `CustomPath.qjs` |
| `CustomItemInfoLub` ★ | Customize Iteminfo lub | `Iteminfo*.lub` 改為自訂檔 | `CustomPath.qjs` |
| `CustomAchieveLub` | Customize AchievementList lub | `AchievementList*.lub` 改為自訂 | `CustomPath.qjs` |
| `CustomMonSizeEffLub` | Customize MonsterSizeEffect lub | `MonsterSizeEffect*.lub` 改為自訂 | `CustomPath.qjs` |
| `CustomTownInfoLub` | Customize Towninfo lub | `Towninfo*.lub` 改為自訂 | `CustomPath.qjs` |
| `CustomPetEvoClnLub` | Customize PetEvolutionCln lub | `PetEvolutionCln*.lub` 改為自訂 | `CustomPath.qjs` |
| `CustomTipboxLub` | Customize Tipbox lub | `Tipbox*.lub` 改為自訂 | `CustomPath.qjs` |
| `CustomCheckAttLub` | Customize CheckAttendance lub | `CheckAttendance*.lub` 改為自訂 | `CustomPath.qjs` |
| `CustomPrivAirplaneLub` | Customize PrivateAirplane lub | `PrivateAirplane*.lub` 改為自訂 | `CustomPath.qjs` |
| `CustomMapInfoLub` | Customize MapInfo lub | `MapInfo*.lub` 改為自訂 | `CustomPath.qjs` |
| `CustomOngQuestInfoLub` | Customize OngoingQuestInfoList lub | `OngoingQuestInfoList*.lub` 改為自訂 | `CustomPath.qjs` |
| `CustomRcmdQuestInfoLub` | Customize RecommendedQuestInfoList lub | `RecommendedQuestInfoList*.lub` 改為自訂 | `CustomPath.qjs` |
| `CustomLicenseTxt` | Customize License File | EULA 檔名從 `..\licence.txt` 改為自訂（相對 data） | `CustomPath.qjs` |
| `CustomClientInfo` | Customize ClientInfo file | `*clientinfo.xml` 改為自訂檔名（長度 9–20） | `CustomPath.qjs` |

### SharedBodyPal — SHARED BODY PALETTES（互斥）
| Patch ID | 英文標題 | 說明 | 實作 |
|---|---|---|---|
| `BodyPalMF` | Enable shared body palettes - Male & Female | 所有職業共用一套衣服調色盤 `body_%s_%d.pal`（分性別） | `SharedPal.qjs` |
| `BodyPalUnisex` | Enable shared body palettes - Unisex | 所有職業、性別共用 `body_%d.pal` | `SharedPal.qjs` |

### SharedHeadPal — SHARED HEAD PALETTES（互斥）
| Patch ID | 英文標題 | 說明 | 實作 |
|---|---|---|---|
| `HeadPalMF` | Enable shared head palettes - Male & Female | 所有髮型共用 `head_%s_%d.pal`（分性別） | `SharedPal.qjs` |
| `HeadPalUnisex` | Enable shared head palettes - Unisex | 所有髮型、性別共用 `head_%d.pal` | `SharedPal.qjs` |

### MultiGRFs — MULTIPLE GRFS（互斥）
| Patch ID | 英文標題 | 說明 | 實作 |
|---|---|---|---|
| `GRFsFromIni` ★ | Enable Multiple GRFs ( INI ) | 啟動時從 client 資料夾的 INI 讀 GRF 清單，最多 10 個（預設檔名 `DATA.INI`） | `MultiGRFs.qjs` |
| `GRFsEmbedded` | Enable Multiple GRFs ( Embedded ) | 不需 INI；patch 時把 INI 中的 GRF 名稱直接嵌進 exe（範例 `Inputs/Sample_DATA.INI`） | `MultiGRFs.qjs` |

---

## Env.yml

### CustomEnv — ENVIRONMENT CUSTOMIZATION
| Patch ID | 英文標題 | 說明 | 實作 |
|---|---|---|---|
| `NoFilenameCheck` ★ | Disable filename check | 停用「執行檔不叫官方名稱（如 ragexe.exe）就結束」的檢查 | `NoFilenameCheck.qjs` |
| `HKLMtoHKCU` | HKLM To HKCU | 登錄檔改用 HKEY_CURRENT_USER（非管理員可用） | `HKLMtoHKCU.qjs` |
| `UseDefaultBrowser` | Use default browser for <URL> | `<URL>` 用預設瀏覽器開，不用內建 ROWebBrowser | `UseDefaultBrowser.qjs` |
| `NoAdminNeeded` | Remove admin privilege requirement | 移除 manifest 的系統管理員權限要求 | `NoAdminNeeded.qjs` |
| `LoadClientPlugins` | Always load client plugins [Experimental] | 不論音效設定都載入 client plug-in | `LoadClientPlugins.qjs` |
| `NoMultiWindow` | Disable multiple windows | 所有 Langtype 都禁止開第二個 client 視窗 | `NoMultiWindow.qjs` |
| `CustomMinResolution` | Customize minimum screen resolution | 最低解析度（預設 1024×768）改為自訂 | `CustomMinResolution.qjs` |
| `IgnoreDebugger` | Ignore Debugger | 略過 `IsDebuggerPresent` 檢查（不建議用於正式 client） | `IgnoreDebugger.qjs` |

### WindowFrame — WINDOW FRAME CUSTOMIZATION
| Patch ID | 英文標題 | 說明 | 實作 |
|---|---|---|---|
| `EnableSysMenu` ★ | Enable title buttons | 啟用標題列最小化／最大化／關閉按鈕與視窗圖示 | `WindowFrame.qjs` |
| `UseMiniTitle` | Use Miniature title bar | 使用小型標題列 | `WindowFrame.qjs` |
| `CustomWinTitle` ★ | Customize Window title | 自訂視窗標題（原值 `Ragnarok`，Zero 為 `Ragnarok : Zero`） | `WindowFrame.qjs` |
| `BorderlessFSW` | Enable Borderless full screen | 解析度等於螢幕時去除邊框（無邊框全螢幕） | `WindowFrame.qjs` |

### ClientArgs — CLIENT ARGUMENTS
| Patch ID | 英文標題 | 說明 | 實作 |
|---|---|---|---|
| `No1and1Arg` ★ | Disable '1*1' arguments | 停用 `1rag1`、`1sak1` 等參數檢查，不經 patcher 直接啟動 | `ClientArgs.qjs` |
| `IgnoreAccArg` | Ignore '/account:' argument | 忽略 `/account:` 參數，避免自訂 clientinfo.xml 被覆蓋 | `ClientArgs.qjs` |

### EnableIcon — ENABLE ICON（互斥）
| Patch ID | 英文標題 | 說明 | 實作 |
|---|---|---|---|
| `RestoreIcon` ★ | Restore Inbuilt App icon | 使用內建圖示而非 Win32 預設圖示（2022-10 起新 client 用較大的新圖示） | `EnableIcon.ejs` |
| `CustomIcon` | Customize App icon | 使用自訂圖示（任何大小／色深；建議 256×256 32bit + 16×16） | `EnableIcon.ejs` |

### AlterPriority — PRIORITY ALTERATION
| Patch ID | 英文標題 | 說明 | 實作 |
|---|---|---|---|
| `Idle2NormalPriority` | Change Priority (Idle to Normal) | 非作用中視窗的執行緒優先權改 Normal | `AlterPriority.qjs` |
| `Normal2HighPriority` | Change Priority (Normal to High) | 作用中 client 的執行緒優先權改 High | `AlterPriority.qjs` |

---

## Network.yml

### CustomNW — NETWORK CUSTOMIZATION
| Patch ID | 英文標題 | 說明 | 實作 |
|---|---|---|---|
| `EnableDnsSupport` ★ | Enable DNS support | clientinfo.xml 裡的位址可填網域名稱（client 端 `gethostbyname`） | `EnableDnsSupport.qjs` |
| `SendMD5Hash` | Send MD5 hash packet | 所有 LangType 送出 client MD5 雜湊封包（伺服器要開） | `SendMD5Hash.qjs` |
| `NoNagle` ★ | Disable nagle algorithm | 關閉 Nagle 演算法，降低延遲 | `NoNagle.qjs` |
| `NoLoginOTP` | Disable OTP login packet | 停用 OTP 登入封包（斷線後會造成連線問題） | `NoLoginOTP.qjs` |
| `EnableProxy` | Enable proxy support | 換伺服器時忽略伺服器給的 IP（沿用第一個 IP） | `EnableProxy.qjs` |
| `NoHardCodedIP` | Remove hardcoded HTTP IP | 移除硬編碼的官方 HTTP 服務 IP（2017+） | `NoHardCodedIP.qjs` |
| `NoHardCodedAddr` ★ | Remove hardcoded address/port | 移除硬編碼的連線位址與埠，改用 clientinfo | `NoHardCodedAddr.qjs` |
| `EnableHttpEmblem` | Fix HTTP emblem in client | 修正有 Cheat Defender 的 client 的 HTTP 公會徽章（需 HTTP 服務） | `EnableHttpEmblem.qjs` |
| `NoGNJoyLaunch` | Disable kRO site launch | 改遊戲設定後不再自動開 `ro.gnjoy.com` 等網站 | `NoGNJoyLaunch.qjs` |
| `CustomMerchantURL` | Customize Merchant store URLs | 改 MerchantStore 存取用的硬編碼 URL（需 HTTP 服務） | `CustomMerchantURL.qjs` |
| `SendClientFlags` ★ | Send client flags | 更新送出的 version 值以帶上 client flag，避免 client/server 旗標不一致 | `SendClientFlags.qjs` |
| `HidePacketsFromPEEK` | Hide packets from PEEK & BPE | 讓 PEEK、BPE 工具找不到擷取封包所需資訊 | `HidePacketsFromPEEK.ejs` |

### CustomEncKeys — ENCRYPTION KEY CUSTOMIZATION
| Patch ID | 英文標題 | 說明 | needs | 實作 |
|---|---|---|---|---|
| `CustomFirstKey` | Customize Packet Key (1st) | 改封包加密第 1 把 key；勿同時選 Disable Packet Encryption | `NoEncrForLC` | `CustomEncKeys.qjs` |
| `CustomSecondKey` | Customize Packet Key (2nd) | 改第 2 把 key | `NoEncrForLC` | `CustomEncKeys.qjs` |
| `CustomThirdKey` | Customize Packet Key (3rd) | 改第 3 把 key | `NoEncrForLC` | `CustomEncKeys.qjs` |

### DisableEncr — DISABLE ENCRYPTION
| Patch ID | 英文標題 | 說明 | needs | 實作 |
|---|---|---|---|---|
| `NoLoginEncr` ★ | Disable Login password encryption | 舊 client 的 0x2b0 登入封包不加密密碼（2008-06～2010-08） | — | `DisableEncr.qjs` |
| `NoPacketEncr` | Disable Map packet encryption | 送往 map server 的封包不做加密（又稱 Skip Packet Obfuscation） | — | `DisableEncr.qjs` |
| `NoEncrForLC` | Disable Login/Char packet encryption | 送往 login/char server 的封包不加密（2018-03-09 之後） | — | `DisableEncr.qjs` |
| `NoPassEncr` | Disable Login password encryption | langtype 4、7 的 0x64 登入封包不加密密碼 | `UseOldLogin` | `DisableEncr.qjs` |

---

## Sound.yml

### CustomSound — SOUND CUSTOMIZATION
| Patch ID | 英文標題 | 說明 | 實作 |
|---|---|---|---|
| `Enable44kHzAudio` | Enable 44.1 kHz audio sampling frequency | 音效取樣頻率提高到 44.1 kHz | `CustomSound.qjs` |
| `AutoMute` | Auto mute audio [Experimental] | 視窗非作用中時自動靜音 | `CustomSound.qjs` |
| `NoBGMAudio` | Disable BGM audio | 停用依 `mp3NameTable.txt` 播 BGM | `NoBGMAudio.qjs` |
| `RestoreSongsEffect` | Restore songs effect | 在最新 client 恢復詩人／舞孃合奏地面效果 | `RestoreSongsEffect.qjs` |

---

## Special.yml

### CustomSpecials — SPECIAL CUSTOMIZATIONS
| Patch ID | 英文標題 | 說明 | 實作 |
|---|---|---|---|
| `CustomShields` | Enable Custom Shields | 以 lua（類似 Xray）定義自訂盾牌類型（`ShieldTable`、`ShieldTable_F`） | `CustomShields.qjs` |
| `CustomJobs` | Enable Custom Jobs | 以 lua（類似 Xray）定義自訂職業（`Lua Files\JobInfo\PC*.lub`） | `CustomJobs.qjs` |
| `CustomHomuns` | Enable Custom Homunculi | 以 lua 定義自訂生命體；沿用 `ReqJobName` 函式，不需另外檔案 | `CustomHomuns.qjs` |
| `AddLuaOverrides` | Add Chris' lua overrides [Experimental] | 加入 llchrisll 提供的 lua 覆寫檔（`Inputs/LuaOvrdSpec.yml`） | `AddLuaOverrides.qjs` |

### CustomSkills — SKILL CUSTOMIZATIONS
| Patch ID | 英文標題 | 說明 | 實作 |
|---|---|---|---|
| `CustomPlayerSkills` | Enable Custom Player skills [Experimental] | lua 定義可對玩家施放的自訂技能 | `CustomSkills.qjs` |
| `CustomHomunSkills` | Enable Custom Homunculus skills [Experimental] | lua 定義生命體自訂技能 | `CustomSkills.qjs` |
| `CustomMerceSkills` | Enable Custom Mercenary skills [Experimental] | lua 定義傭兵自訂技能 | `CustomSkills.qjs` |

---

## UI.yml

### CustomUI — UI CUSTOMIZATION
| Patch ID | 英文標題 | 說明 | 實作 |
|---|---|---|---|
| `AllowShortcutsInWine` | Allow shortcuts in WINE [Experimental] | 讓 WINE 下可用鍵盤快捷鍵 | `AllowShortcutsInWine.qjs` |
| `CustomMissingLauncherMsg` | Customize missing launcher message | 沒經 launcher 啟動時的空白訊息改成自訂文字 | `CustomMissingLauncherMsg.qjs` |
| `TildeForMatk` | Use Tilde for Matk | 狀態視窗 Matk 用 `~` 取代 `+` | `TildeForMatk.qjs` |
| `NoSwearFilter` | Disable Swear Filter | 忽略 `manner.txt`，允許髒話 | `NoSwearFilter.qjs` |
| `SkipServiceSelect` | Skip service selection screen | 直接跳到登入介面，不選服務 | `SkipServiceSelect.qjs` |
| `OpenToServiceSelect` ★ | Use 'Opening' for service selection | 新登入畫面的「Opening」按鈕可重新打開服務選擇 | `OpenToServiceSelect.qjs` |
| `GuildBrackets` ★ | Use normal guild brackets | Langtype 0 的日式括號改回 `[ ]` | `GuildBrackets.qjs` |
| `FixChatAt` ★ | @ Bug fix | 修正聊天視窗無法輸入 `@` | `FixChatAt.qjs` |
| `AlwaysOfficialBG` | Use official login BG | 所有 Langtype 使用官方登入背景 | `AlwaysOfficialBG.qjs` |
| `NoHourly` ★ | Remove Hourly announcement | 移除每小時遊戲分級與遊玩時間提醒 | `NoHourly.qjs` |
| `EnableFlagEmotes` | Enable flag emoticons | 所有 Langtype 開放指定國旗表情（輸入檔對應 1–9；`Inputs/FlagSpec.yml`） | `EnableFlagEmotes.qjs` |
| `NoSerialDisplay` ★ | Remove serial display | 移除登入視窗右下角 client 序號 | `NoSerialDisplay.qjs` |
| `AllowSpaceInGName` | Allow blank space in guild name | 公會名稱可含空白 | `AllowSpaceInGName.qjs` |
| `CustomInventoryLimit` | Custom inventory limit | 背包顯示上限改為自訂（伺服器端也要改；預設輸入 100、上限 999） | `CustomInventoryLimit.qjs` |
| `DeleteCharWithEmail` | Always use email for Char Deletion | 所有 Langtype 刪角都用 email 當密碼 | `DeleteCharWithEmail.qjs` |
| `CustomVendingLimit` | Customize vending limit | 擺攤上限 10 億 zeny 改自訂 | `CustomVendingLimit.qjs` |
| `NoHelpMsg` ★ | No Help Message on Login | 登入時不顯示說明訊息 | `NoHelpMsg.qjs` |
| `HideWorldView` | Hide World View Interface | 隱藏右上角世界地圖介面 | `HideWorldView.qjs` |
| `CloseCutinOnEsc` | Close cutin on Esc key | Esc 關閉 cutin 圖 | `CloseCutinOnEsc.qjs` |
| `EnableMailAccess` | Enable Mail Box access for All Langtypes | 全 Langtype 開放信箱與 @mail（2013 client 部分 Langtype 禁寫） | `EnableMailAccess.qjs` |
| `EnableNoticeMails` | Enable "Notice" email section | RE client 新信件視窗的「Notice」分頁 | `EnableNoticeMails.qjs` |
| `MoveUpItemCount` | Move Item Count Upwards | 快捷列物品數量上移，與技能等級對齊 | `MoveUpItemCount.qjs` |
| `IncrDigits` | Increase Digit Display | 攻擊傷害顯示位數 6 → 10 | `IncrDigits.qjs` |
| `CustomFadeDelay` | Customize fade in/out delay | 同地圖傳送的淡入淡出時間（預設輸入 255） | `CustomFadeDelay.qjs` |
| `RemoveBookingJobs` | Remove Jobs from Booking Window | 從組隊招募視窗移除指定職業（`Inputs/BookSkipList.yml`） | `RemoveBookingJobs.qjs` |
| `RelativeDelay4CharDel` | Change Deletion time to relative | 角色刪除時間改顯示剩餘時間 | `RelativeDelay4CharDel.qjs` |
| `RestoreChatFocus` | Restore chat focus | 左鍵點擊後恢復輸入焦點 | `RestoreChatFocus.qjs` |
| `FixItemDescBug` | Fix item description bug | 修正物品說明 `[` 的 bug | `FixItemDescBug.qjs` |
| `NoEquipPreview` | Disable equipment preview | 移除物品說明視窗的裝備預覽按鈕 | `NoEquipPreview.qjs` |
| `HideZeroDateInGuildWin` | Hide Zero Date in Guild Window | 公會成員視窗隱藏 1969-01-01 | `HideZeroDateInGuildWin.qjs` |
| `CustomSlotHLColor` | Customize skill slot highlight | 技能格高亮顏色（預設輸入 0xB4FFB4） | `CustomSlotHLColor.qjs` |
| `ShortcutForAll` | Allow all items in Shortcut | 所有類型物品都能放快捷列 | `ShortcutForAll.qjs` |
| `FixAchieveCounters` | Fix Achievement counters | 修正各類成就計數 | `FixAchieveCounters.qjs` |
| `HideGameWindows` | Hide in-game windows | 依 YAML 的 Window ID 清單隱藏遊戲內視窗（`Inputs/WindowIDs.yml`） | `HideGameWindows.qjs` |
| `FixHomunAI` | Fix homunculus attack AI | 修正 2017-09-20 之後 client 生命體 AI 不會自動攻擊 | `FixHomunAI.qjs` |

### CaseInsensitiveSearch — CASE INSENSITIVE SEARCH
| Patch ID | 英文標題 | 說明 | 實作 |
|---|---|---|---|
| `InsensitiveStorageSearch` | Case-Insensitive storage search | 倉庫搜尋不分大小寫 | `CaseInsensitiveSearch.qjs` |
| `InsensitiveShopSearch` | Case-Insensitive cash shop search | 商城搜尋不分大小寫 | `CaseInsensitiveSearch.qjs` |

### SelectLoginBG — LOGIN BACKGROUND（互斥）
| Patch ID | 英文標題 | 說明 | 實作 |
|---|---|---|---|
| `OnlyFirstBG` | Use only first login BG | 永遠只顯示第一張登入背景 | `SelectLoginBG.qjs` |
| `OnlySecondBG` | Use only second login BG | 永遠只顯示第二張登入背景 | `SelectLoginBG.qjs` |

### NoGravityImages — GRAVITY IMAGE REMOVAL
| Patch ID | 英文標題 | 說明 | 實作 |
|---|---|---|---|
| `NoGravityAds` ★ | Remove gravity ads | 登入背景不顯示 Gravity 廣告 | `NoGravityImages.qjs` |
| `NoGravityLogo` ★ | Remove gravity logo | 登入背景不顯示 Gravity logo | `NoGravityImages.qjs` |

### CustomFont — FONT CUSTOMIZATION
| Patch ID | 英文標題 | 說明 | 實作 |
|---|---|---|---|
| `CustomFontName` | Customize Font name | 所有 Langtype 使用指定字型（仍強制 Langtype charset，不支援時退回其他字型） | `CustomFont.qjs` |
| `CustomFontHeight` | Customize Font height (Character) | 所有字型高度（字元高） | `CustomFont.qjs` |
| `CustomFontCellHeight` | Customize Font Height (Cell) | 所有字型高度（cell 高） | `CustomFont.qjs` |
| `CustomFontHgtOffset` | Customize Font Height (Offset) | 字型高度加上偏移值 | `CustomFont.qjs` |
| `CustomFontHgtLimits` | Enable Font Height Limits | 限制字型高度範圍 | `CustomFont.qjs` |
| `CustomFontWeight` | Customize Font Weight (All) | 所有字型粗細 | `CustomFont.qjs` |
| `CustomNormalFontWeight` | Customize Font Weight (Normal) | 一般字型粗細 | `CustomFont.qjs` |
| `CustomBoldFontWeight` | Customize Font Weight (Bold) | 粗體字型粗細 | `CustomFont.qjs` |
| `CustomFontWgtOffset` | Customize Font Weight (Offset) | 粗細加上偏移值 | `CustomFont.qjs` |
| `CustomFontCharset` | Customize Font charset | 所有字型改用指定 charset | `CustomFont.qjs` |

### IgnoreErrors — IGNORE ERRORS
| Patch ID | 英文標題 | 說明 | 實作 |
|---|---|---|---|
| `IgnoreRsrcErr` | Ignore Resource errors | 多數資源錯誤（含缺檔）不跳視窗，改送 debugger | `IgnoreErrors.qjs` |
| `IgnorePalErr` | Ignore Palette errors | 缺調色盤錯誤改送 debugger | `IgnoreErrors.qjs` |
| `IgnoreLuaErr` | Ignore Lua errors | lua 錯誤（如 attempt to call nil value）改送 debugger | `IgnoreErrors.qjs` |
| `IgnoreQuestErr` | Ignore Quest errors | `Not found Quest Info = XXXX` 類錯誤改送 debugger | `IgnoreErrors.qjs` |
| `IgnoreEntryQueueErr` | Ignore Entry Queue errors | Entry Queue 錯誤改送 debugger | `IgnoreErrors.qjs` |

### MessageBox — MSGBOX CUSTOMIZATIONS（互斥）
| Patch ID | 英文標題 | 說明 | 實作 |
|---|---|---|---|
| `MsgBox2Beep` | Change MessageBox to Beep | MessageBox 改成 `MessageBeep` 聲音 | `MessageBox.qjs` |
| `ShowMsgIcon` | Show icon in MessageBox | MessageBox 顯示指定圖示 | `MessageBox.qjs` |
| `NoMsgBox` | Disable MessageBoxes | 停用所有 MessageBox | `MessageBox.qjs` |

---

## Window.yml

### ButtonVis — BASIC BUTTON VISIBILITY
| Patch ID | 英文標題 | 說明 | 實作 |
|---|---|---|---|
| `HideOldButtons` | Hide Buttons (Old UI) | 隱藏舊 UI 基本資訊視窗 HP/SP 條下的按鈕（多選；合併了 NEMO 的 105–113 號） | `HideOldButtons.qjs` |
| `HideNewButtons` | Hide Buttons (New UI) | 隱藏新 UI 的按鈕 | `NewButtonVisibility.qjs` |
| `ShowNewButtons` | Show Buttons (New UI) | 顯示新 UI 中被隱藏的按鈕 | `NewButtonVisibility.qjs` |

### CharCreation — CHARACTER CREATION
| Patch ID | 英文標題 | 說明 | 實作 |
|---|---|---|---|
| `CustomNewCharNameHeight` | Customize new Char Name field height | 創角名稱輸入欄高度 | `CustomNewCharNameHeight.qjs` |
| `IncrNewCharHairs` | Increase char create Hair limits | 創角視窗髮型／髮色上限 | `IncrNewCharHairs.qjs` |
| `CustomCharCreateId` | Customize job id in char create dialog | 創角封包的職業 id 改為自訂（預設輸入 1） | `CustomCharCreateId.qjs` |
| `FixLatestNCWin` ★ | Fix latest new char window | 修正最新創角視窗（背景錯位、置中） | `FixLatestNCWin.qjs` |

### DoramCharCreation — CHARACTER CREATION (DORAM)（互斥）
| Patch ID | 英文標題 | 說明 | 實作 |
|---|---|---|---|
| `CustomCharCreateSecond` | Customize second job id in char create dialog | 創角視窗中 Doram 改成指定職業 id（預設輸入 0x107A = 4218） | `CustomCharCreateSecond.qjs` |
| `NoDoramCreation` | Disable Doram character creation UI [Experimental] | 創角 UI 停用 Doram 種族（建議伺服器端也停） | `NoDoramCreation.qjs` |

### CustomFriendWin — FRIEND/PARTY WINDOW CUSTOMIZATION
| Patch ID | 英文標題 | 說明 | 實作 |
|---|---|---|---|
| `CustomFriendsLimit` | Customize max friends | Alt+H 好友上限（預設輸入 40） | `CustomFriendWin.qjs` |
| `CustomPartyLimit` | Customize party limit | Alt+Z 隊伍顯示上限（預設輸入 12） | `CustomFriendWin.qjs` |
| `NoAdvAgencyInParty` | Remove Adventurer Agency from Party | 隊伍視窗移除冒險者仲介所按鈕 | `NoAdvAgencyInParty.qjs` |

### CustomEquipWin — EQUIP WINDOW CUSTOMIZATION
| Patch ID | 英文標題 | 說明 | 實作 |
|---|---|---|---|
| `NoEquipSwap` | Remove Eq Swap button | 移除裝備視窗換裝按鈕 | `CustomEquipWin.qjs` |
| `NoEquipWinTitle` | Remove Eq Window title | 移除裝備視窗標題 | `CustomEquipWin.qjs` |

### CustomExpBars — EXP BAR CUSTOMIZATION
| Patch ID | 英文標題 | 說明 | 實作 |
|---|---|---|---|
| `CustomBarLimits` | Customize Experience bar limits | 依輸入檔自訂 Base/Job 經驗條等級上限（`Inputs/ExpSpec.yml`） | `CustomExpBars.qjs` |
| `ShowExpNumbers` | Show Experience numbers | 在經驗條上顯示數字 | `CustomExpBars.qjs` |

### ReturnToLogin — RETURN TO LOGIN
| Patch ID | 英文標題 | 說明 | needs | 實作 |
|---|---|---|---|---|
| `DisConnToLogin` | Disconnect to Login Window | 斷線時回到登入視窗 | — | `ReturnToLogin.qjs` |
| `CancelToLogin` ★ | Cancel to Login Window | 選角視窗的 Cancel 回到登入視窗而非結束 | `RestoreLoginWindow` | `ReturnToLogin.qjs` |

### ShowButton — SHOW BUTTON
| Patch ID | 英文標題 | 說明 | 實作 |
|---|---|---|---|
| `ShowReplayBtn` | Always show Replay button in Service Select | 服務選擇畫面顯示 Replay 按鈕 | `ShowButton.qjs` |
| `ShowCancelBtn` | Always show Cancel button in Login | 登入視窗恢復 Cancel 按鈕（回服務選擇） | `ShowButton.qjs` |
| `ShowRegisterBtn` | Always show Register button in Login | 登入視窗一律顯示註冊按鈕；點擊開啟 clientinfo 的 `<registrationweb>` 並關閉 client | `ShowButton.qjs` |

### NoLetterLimit — 4/6 LETTER LIMIT REMOVAL
| Patch ID | 英文標題 | 說明 | 實作 |
|---|---|---|---|
| `NoCharnameLimit` | Remove 4/6 letter Character Name limit | 角色名可少於 4 字 | `NoLetterLimit.qjs` |
| `NoUsernameLimit` | Remove 4/6 letter User Name limit | 帳號可少於 4 字 | `NoLetterLimit.qjs` |
| `NoPasswordLimit` | Remove 4/6 letter Password limit | 密碼可少於 4 字 | `NoLetterLimit.qjs` |

### LicenseScreenVis — LICENSE SCREEN VISIBILITY（互斥）
| Patch ID | 英文標題 | 說明 | 實作 |
|---|---|---|---|
| `HideLicense` | Always hide License Screen | 跳過授權畫面直接到服務選擇 | `LicenseScreenVis.qjs` |
| `ShowLicense` | Always show License Screen | 所有 Langtype 都顯示授權畫面 | `LicenseScreenVis.qjs` |

### TraitStatusButton — TRAIT STATUS BUTTON BEHAVIOR
| Patch ID | 英文標題 | 說明 | 實作 |
|---|---|---|---|
| `DisableTraitStatusButton` | Disable Trait Status Button | Trait Status 按鈕無作用 | `TraitStatusButton.qjs` |
| `HideTraitStatusButton` | Hide Trait Status Button | 隱藏狀態視窗的 Trait Status 擴充按鈕 | `TraitStatusButton.qjs` |

---

## ★ 推薦 patch 一覽（39 個）

`NoWavyScreen`、`EnableWho`、`EnableShowName`、`MediumCamAngle`、`RestoreLoginWindow`、`UseOldLogin`、`AlwaysAscii`、`CallKoreaClientInfo`、`PlainTextDesc`、`HideBuildInfo`、`TranslateClient`、`TranslateTaekwon`、`NoHShield`、`NoGGuard`、`NoCDefender`、`MsgStrings`、`QuestDisplay`、`CustomItemInfoLub`、`GRFsFromIni`、`NoFilenameCheck`、`EnableSysMenu`、`CustomWinTitle`、`No1and1Arg`、`RestoreIcon`、`EnableDnsSupport`、`NoNagle`、`NoHardCodedAddr`、`SendClientFlags`、`NoLoginEncr`、`OpenToServiceSelect`、`GuildBrackets`、`FixChatAt`、`NoHourly`、`NoSerialDisplay`、`NoHelpMsg`、`NoGravityAds`、`NoGravityLogo`、`FixLatestNCWin`、`CancelToLogin`

（注意：`RestoreLoginWindow` 與 `UseOldLogin` 同在互斥群組 `LoginMode`，實際只能擇一；`RestoreLoginWindow` 內部會呼叫 `UseOldLogin`。）
