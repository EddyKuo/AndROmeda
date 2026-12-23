# ro_client/src/effects/fx_prims

程式繪製的特效形狀：特效表沒有對應列、要用程式畫出來的效果，以 16 ms 為一個 tick。做法參考 rustnarok-client（MIT OR Apache-2.0），每段在 `.cpp` 註解裡寫出參考的檔案與行號。

## 內容

技能和效果用原始碼裡的英文名稱，括號內是效果 ID。

| 檔案 | 會畫的技能或效果 |
| --- | --- |
| `all.hpp`、`all.cpp` | 彙整全部群組；`prims_handle()` 查某個效果 ID 有沒有群組會畫 |
| `group_a.hpp`、`group_a.cpp` | 武僧系與跆拳系：打擊線（330、429、431）、Storm Kick（435）、Chemical（439）、Run 的起跑與持續（442、443）、Hurricane Rage（460）、Seven Wind（461）、Piercing Lines（623）、紅色命中光（548）、地面震動（894）、身體抖動與旋轉（458、466、414）、Cloaking（744） |
| `group_b.hpp`、`group_b.cpp` | 護罩圓頂：Max Pain（1032）、Relieve（1600）、Neutral Barrier（782）；爆發：Full Strip（495）、Weapon Crush（770）、Strip Accessory（820）；Acceleration（777）、Shape Shift（779）、Magnetic Field（781）、Analyze（786）、Infrared Scan（794）、Oratio（725、755）、狀態圖示（788、789、940）等 |
| `group_c.hpp`、`group_c.cpp` | Soul Change（385）、Marionette 連線（395）、Baby 緞帶（408）、Lope（411）、Shrink（599）、Close Confine（602）、Shadow Link（819）、Adaptation（848）、Great Echo（863）、Eternal Chaos（864）、Arrullo（931）、Xeno Slasher（1082）、Eswhoo（1206）、Soul Unity（1210）等 |
| `group_d.hpp`、`group_d.cpp` | 屬性變化（172–179）、Ganbantein（223）、Axe Throw（494）、Slim Pitcher（497）、Cart Termination（518）、Kamaitachi（624）、Spear Flash（723）、Release（751）、Boost Knuckle（806）、Wall of Thorns（912）、Demonic Fire（916–918）、Vacuum Extreme（921）、Typhoon Missile（935）、Stone Rain（944）、Ground Drive（1399）、Fighter Rises（2338）等 |
| `group_e.hpp`、`group_e.cpp` | 跟在角色身上的精靈圖（1231、1233–1237、1242）和地上的星辰書（1232）、Nova Explosion 與 Star Emperor 的球體（1202、1203）、Neutral Barrier 與 Stealth Field 的光帶（783、784）、地面爆炸（990）、貓薄荷流星（1106、1112）、施法光環（564、826、367）、粉紅與反射的身體光（396、419） |
| `group_f.hpp`、`group_f.cpp` | 跟著狀態顯示的外觀：星帝四種姿勢的紋章（1214–1217）、Moonlight Fantasy 的霧（1005）、Tuna Party 的鮪魚（1097）、Zangetsu 的藍影（1003）、身體變灰（963） |
| `group_g.hpp`、`group_g.cpp` | Cold Slower 擲出的雪花（791） |
| `group_h.hpp`、`group_h.cpp` | Reverberation 的光環與音符（1569、1594） |
| `group_i.hpp`、`group_i.cpp` | Sprinkle Sand 的沙粒（310）、Ki Explosion 的藍色光環（514）、Shadow Trampling 的方框（991）、Swirling Petal 的花瓣（1002） |

每個群組的效果 ID 清單在各自的 `.cpp`。共用型別在上一層的 `fx_proc_types.hpp`，呼叫端是 `../fx_procedural.*` 和 `../../render/render_effects_procedural.cpp`。

## 怎麼修改

- 這些檔案列在 `../../../CMakeLists.txt` 的 `RO_FX_PRIMS` 變數裡，`ro_client` 和各 `ro_fx_*` 測試都用它；新群組的 `.cpp`／`.hpp` 加進這個清單，並在 `all.cpp` 接上。
- 一個群組一支測試：在 `../../../tests/` 照 `fx_prims_group_a_test.cpp` 的寫法加一支，檔名換成新群組的字母，再照 `ro_fx_prims_group_a_test` 的區塊加 `add_executable` 和 `add_test`。`group_e` 沒有自己的測試檔，它的檢查寫在 `fx_procedural_test.cpp` 和 `fx_prims_group_i_test.cpp`。
- 參考別的專案時，在註解寫出來源檔案和行號；沒有依據的數字標 `inference`。
- 單獨看一個效果：`ro_client --effect-test ID`，截圖要自己看過。

```powershell
ctest --test-dir build -C Release -R "^ro_fx_(procedural|prims_group_.)_test$"
```

## 相關文件

- [324 程式繪製的技能效果（fx-proc）](../../../../docs/3-features/32-skills/324-fx-procedural.md)
- [253 ro_client 設計 §4.6](../../../../docs/2-dev/25-programs/253-ro-client-design.md)
