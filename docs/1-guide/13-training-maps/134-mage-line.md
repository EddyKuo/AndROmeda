# 134 魔法師系單人練功地圖，10 到 275 級

> 更新日期：2026-12-26。所有網頁都在這一天讀的。地圖、怪物、入口取自 `upstream/rathena/npc/re/` 與 `upstream/rathena/db/re/mob_db.yml`。

巫師、超魔導士、咒術士、禁咒魔導士，以及賢者、智者、妖術師、元素支配者。地圖裡有什麼怪、怎麼去、有沒有王，查 [136 §3](136-archer-line.md#3-地圖資料134135136-共用)；沒有的地圖和查不到的網站也在 136。

先記住這幾件事：

- **屬性決定去處。** 火系 100 級以後一路有地屬性的怪可打：`lasa_dun02`、`lasa_dun03`、`tur_d03_i`、`ant_d02_i`。冰雷系的對應是 `ice_d03_i`、`ba_bath`、`iz_d04_i`、`com_d02_i`。兩邊同等級的最佳地圖不同，不要共用一條路線。
- **地屬性魔法 160～200 級是少數不用任務的**：`sp_rudus3`、`ba_pw03` 都是傳送師直接到。
- **血比弓箭手少，先看「幾下會倒」。** `ant_d02_i` 一下 4000～5600，剛滿 160 級大約九下就倒，先在 `tur_d03_i` 多留幾級，或開能量外套。
- **單體箭術的咒術士比範圍魔法慢**，路線抓「血少、屬性單純」的圖。

## 1. 每個等級段去哪裡

表裡第一個字是地圖，第二個字是打它用的屬性。記號：

| 記號 | 意思 |
| --- | --- |
| ＋ | 有玩家文章在這個等級段推薦它；沒有這個記號的是只靠伺服器資料算出來的 |
| △ | 要跟 NPC 講話或踩傳點才進得去，看等級，不用解任務 |
| ＊ | 要先解一次任務 |
| ! | 地圖上有 MVP，看到就飛走 |

排名是推論，不是實測：用伺服器的怪物等級、血量、經驗、數量和重生時間算每小時經驗，乘上「這張圖幾下會倒」的安全折扣，有玩家推薦的再加 25%。角色的輸出取自 `ro_agent/routes/` 現有的估計，前提是商店裝或伊甸園裝。**沒有用角色實際走過。**

轉生後的第二輪走同一張表，進階一轉起步比較快，可以提早一段換圖。

### 1.1 火（`mage_fire`）

技能順序：火球術、火焰之壁、隕石術→碧血隕石、地獄火焰。

| Base | 第一 | 第二 | 第三 | 不靠任務和 NPC 的前兩張 |
| --- | --- | --- | --- | --- |
| 10–18 | `pay_dun00` 火＋ | `prt_sewb2` 火 | `treasure_n1` 火 | `pay_dun00` 火、`prt_sewb2` 火 |
| 18–26 | `pay_dun00` 火＋ | `anthell01` 火＋ | `prt_sewb2` 火 | `pay_dun00` 火、`anthell01` 火 |
| 26–34 | `pay_dun00` 火＋ | `anthell01` 火＋ | `prt_sewb2` 火 | `pay_dun00` 火、`anthell01` 火 |
| 34–44 | `treasure01` 火 | `orcsdun01` 火＋ | `orcsdun02` 火 | `treasure01` 火、`orcsdun01` 火 |
| 44–54 | `orcsdun01` 火＋ | `orcsdun02` 火 | `treasure01` 火 | `orcsdun01` 火、`orcsdun02` 火 |
| 54–62 | `orcsdun01` 火＋ | `moc_fild16` 火＋ | `orcsdun02` 火 | `orcsdun01` 火、`moc_fild16` 火 |
| 62–70 | `yuno_fild12` 火＋ | `orcsdun01` 火＋ | `orcsdun02` 火 | `yuno_fild12` 火、`orcsdun01` 火 |
| 70–78 | `ein_fild06` 火＋ | `ein_fild09` 火＋ | `alde_dun03` 火 | `ein_fild06` 火、`ein_fild09` 火 |
| 78–86 | `ein_fild06` 火＋ | `ein_dun01` 火 | `ein_fild03` 火 | `ein_fild06` 火、`ein_dun01` 火 |
| 86–99 | `ve_fild07` 火＋ | `gl_prison1` 火＋ | `ein_dun01` 火 | `ve_fild07` 火、`gl_prison1` 火 |
| 99–110 | `juperos_02` 火＋ | `gl_dun01` 火 | `ma_dun01` 火 | `juperos_02` 火、`gl_dun01` 火 |
| 110–120 | `abbey02` 火!＋ | `ra_san01` 火＋ | `man_fild03` 火 | `abbey02` 火!、`ra_san01` 火 |
| 120–130 | `ice_d03_i` 火△＋ | `abbey02` 火!＋ | `lasa_dun02` 火＋ | `abbey02` 火!、`lasa_dun02` 火 |
| 130–140 | `lasa_dun02` 火＋ | `ba_lib` 火 | `ice_d03_i` 火△＋ | `lasa_dun02` 火、`ba_lib` 火 |
| 140–150 | `lasa_dun03` 火＋ | `ba_lib` 火 | `lasa_dun02` 火 | `lasa_dun03` 火、`ba_lib` 火 |
| 150–160 | `tur_d03_i` 火＊＋ | `ba_lib` 火 | `iz_d04_i` 火＊＋ | `ba_lib` 火、`lasa_dun02` 火 |
| 160–175 | `ant_d02_i` 火＊＋ | `tur_d03_i` 火＊ | `sp_rudus3` 火 | `sp_rudus3` 火、`ra_fild10` 火 |
| 175–185 | `ant_d02_i` 火＊ | `tur_d03_i` 火＊ | `mag_dun03` 火△ | `sp_rudus3` 火、`ba_2whs01` 火 |
| 185–200 | `ant_d02_i` 火＊ | `tur_d03_i` 火＊ | `ba_pw03` 火＋ | `ba_pw03` 火、`sp_rudus3` 火 |
| 200–215 | `ant_d02_i` 火＊ | `tur_d03_i` 火＊ | `ein_dun03` 火△ | `ba_pw03` 火、`gw_fild01` 火 |
| 215–230 | `ant_d02_i` 火＊ | `tur_d03_i` 火＊ | `iz_d05_i` 火＊ | `ba_pw03` 火、`ba_2whs01` 火 |
| 230–250 | `ant_d02_i` 火＊ | `tur_d03_i` 火＊ | `iz_d05_i` 火＊ | `ba_pw03` 火、`sp_rudus3` 火 |
| 250–275 | `ant_d02_i` 火＊ | `iz_d05_i` 火＊ | `tur_d03_i` 火＊ | `ba_pw03` 火、`ba_2whs01` 火 |

### 1.2 冰雷（`mage_ice`）

技能順序：冰凍術、暴風雪、怒雷強擊→凍僵術、連鎖電擊。

| Base | 第一 | 第二 | 第三 | 不靠任務和 NPC 的前兩張 |
| --- | --- | --- | --- | --- |
| 10–18 | `pay_dun00` 水＋ | `prt_sewb2` 風 | `treasure_n1` 風 | `pay_dun00` 水、`prt_sewb2` 風 |
| 18–26 | `pay_dun00` 水＋ | `anthell01` 水＋ | `prt_sewb2` 風 | `pay_dun00` 水、`anthell01` 水 |
| 26–34 | `pay_dun00` 水＋ | `anthell01` 水＋ | `treasure01` 風 | `pay_dun00` 水、`anthell01` 水 |
| 34–44 | `treasure01` 風 | `orcsdun01` 水＋ | `orcsdun02` 水 | `treasure01` 風、`orcsdun01` 水 |
| 44–54 | `orcsdun01` 水＋ | `treasure01` 風 | `orcsdun02` 水 | `orcsdun01` 水、`treasure01` 風 |
| 54–62 | `orcsdun01` 水＋ | `moc_fild16` 水＋ | `orcsdun02` 水 | `orcsdun01` 水、`moc_fild16` 水 |
| 62–70 | `yuno_fild08` 水＋ | `yuno_fild12` 水＋ | `orcsdun01` 水＋ | `yuno_fild08` 水、`yuno_fild12` 水 |
| 70–78 | `dew_dun02` 水 | `yuno_fild07` 水＋ | `ein_fild06` 水＋ | `dew_dun02` 水、`yuno_fild07` 水 |
| 78–86 | `dew_dun02` 水 | `ein_fild06` 水＋ | `yuno_fild07` 水＋ | `dew_dun02` 水、`ein_fild06` 水 |
| 86–99 | `mag_dun01` 水 | `mag_dun02` 水＋ | `dew_dun02` 水 | `mag_dun01` 水、`mag_dun02` 水 |
| 99–110 | `mag_dun02` 水＋ | `ve_fild03` 水＋ | `ice_dun03` 風 | `mag_dun02` 水、`ve_fild03` 水 |
| 110–120 | `ra_san01` 水＋ | `abbey02` 水!＋ | `dic_fild01` 風 | `ra_san01` 水、`abbey02` 水! |
| 120–130 | `ice_d03_i` 風△＋ | `ba_bath` 風＋ | `ra_san01` 水＋ | `ba_bath` 風、`ra_san01` 水 |
| 130–140 | `ice_d03_i` 風△＋ | `ba_bath` 風＋ | `ba_lib` 水 | `ba_bath` 風、`ba_lib` 水 |
| 140–150 | `iz_d04_i` 風＊＋ | `ice_d03_i` 風△ | `ba_bath` 風 | `ba_bath` 風、`ba_lib` 水 |
| 150–160 | `iz_d04_i` 風＊＋ | `tur_d03_i` 水＊＋ | `ice_d03_i` 風△ | `ba_bath` 風、`ba_lib` 水 |
| 160–175 | `com_d02_i` 水△＋ | `iz_d04_i` 風＊ | `ant_d02_i` 水＊＋ | `sp_rudus3` 水、`ra_fild10` 水 |
| 175–185 | `com_d02_i` 水△ | `iz_d04_i` 風＊ | `ant_d02_i` 水＊ | `sp_rudus3` 水、`gw_fild02` 水 |
| 185–200 | `com_d02_i` 水△ | `iz_d04_i` 風＊ | `ant_d02_i` 水＊ | `ba_pw03` 水、`gw_fild02` 水 |
| 200–215 | `com_d02_i` 水△ | `ant_d02_i` 水＊ | `iz_d04_i` 風＊ | `ba_pw03` 水、`gw_fild02` 水 |
| 215–230 | `com_d02_i` 水△ | `ant_d02_i` 水＊ | `tur_d03_i` 水＊ | `ba_pw03` 水、`gw_fild02` 水 |
| 230–250 | `com_d02_i` 水△ | `ant_d02_i` 水＊ | `tur_d03_i` 水＊ | `ba_pw03` 水、`gw_fild02` 水 |
| 250–275 | `com_d02_i` 水△ | `ant_d02_i` 水＊ | `tur_d03_i` 水＊ | `ba_pw03` 水、`gw_fild02` 水 |

### 1.3 念（`mage_soul`）

技能順序：聖靈召喚、念力連擊→靈魂爆炸。

| Base | 第一 | 第二 | 第三 | 不靠任務和 NPC 的前兩張 |
| --- | --- | --- | --- | --- |
| 10–18 | `pay_dun00` 無＋ | `prt_sewb2` 無 | `treasure_n1` 念 | `pay_dun00` 無、`prt_sewb2` 無 |
| 18–26 | `pay_dun00` 無＋ | `anthell01` 無＋ | `prt_sewb2` 無 | `pay_dun00` 無、`anthell01` 無 |
| 26–34 | `pay_dun00` 無＋ | `anthell01` 無＋ | `prt_sewb2` 無 | `pay_dun00` 無、`anthell01` 無 |
| 34–44 | `treasure01` 念 | `orcsdun01` 無＋ | `orcsdun02` 無 | `treasure01` 念、`orcsdun01` 無 |
| 44–54 | `orcsdun01` 無＋ | `orcsdun02` 無 | `treasure01` 念 | `orcsdun01` 無、`orcsdun02` 無 |
| 54–62 | `orcsdun01` 無＋ | `moc_fild16` 念＋ | `orcsdun02` 無 | `orcsdun01` 無、`moc_fild16` 念 |
| 62–70 | `yuno_fild08` 念＋ | `yuno_fild12` 念＋ | `orcsdun01` 無＋ | `yuno_fild08` 念、`yuno_fild12` 念 |
| 70–78 | `ein_fild06` 無＋ | `dew_dun02` 念 | `ein_fild09` 無＋ | `ein_fild06` 無、`dew_dun02` 念 |
| 78–86 | `ein_fild06` 無＋ | `dew_dun02` 念 | `lhz_fild02` 無 | `ein_fild06` 無、`dew_dun02` 念 |
| 86–99 | `ve_fild07` 念＋ | `mag_dun01` 念 | `gl_prison1` 無＋ | `ve_fild07` 念、`mag_dun01` 念 |
| 99–110 | `juperos_01` 無＋ | `mag_dun02` 無＋ | `juperos_02` 無＋ | `juperos_01` 無、`mag_dun02` 無 |
| 110–120 | `abbey02` 念!＋ | `ra_san01` 無＋ | `juperos_01` 無 | `abbey02` 念!、`ra_san01` 無 |
| 120–130 | `ice_d03_i` 念△＋ | `abbey02` 念!＋ | `ra_san01` 無＋ | `abbey02` 念!、`ra_san01` 無 |
| 130–140 | `ice_d03_i` 念△＋ | `ba_bath` 無＋ | `ba_lib` 無 | `ba_bath` 無、`ba_lib` 無 |
| 140–150 | `iz_d04_i` 念＊＋ | `ice_d03_i` 念△ | `ba_lib` 無 | `ba_lib` 無、`ba_pw01` 念 |
| 150–160 | `tur_d04_i` 無＊＋ | `tur_d03_i` 無＊＋ | `iz_d04_i` 念＊＋ | `ba_lost` 無!、`ba_lib` 無 |
| 160–175 | `com_d02_i` 無△＋ | `tur_d04_i` 無＊＋ | `ant_d02_i` 無＊＋ | `sp_rudus3` 無、`ba_2whs01` 無 |
| 175–185 | `com_d02_i` 無△ | `ant_d02_i` 無＊ | `gl_cas01_` 無△＋ | `sp_rudus3` 無、`ba_2whs01` 無 |
| 185–200 | `com_d02_i` 無△ | `ant_d02_i` 無＊ | `tur_d04_i` 無＊ | `ba_pw03` 念、`sp_rudus3` 無 |
| 200–215 | `com_d02_i` 無△ | `ant_d02_i` 無＊ | `tur_d04_i` 無＊ | `ba_pw03` 念、`gw_fild02` 無 |
| 215–230 | `com_d02_i` 無△ | `ant_d02_i` 無＊ | `iz_d05_i` 念＊ | `ba_pw03` 念、`gw_fild02` 無 |
| 230–250 | `com_d02_i` 無△ | `ant_d02_i` 無＊ | `iz_d05_i` 念＊ | `ba_pw03` 念、`ba_2whs01` 無 |
| 250–275 | `com_d02_i` 無△ | `ant_d02_i` 無＊ | `iz_d05_i` 念＊ | `ba_pw03` 念、`gw_fild02` 無 |

### 1.4 地（`mage_earth`）

技能順序：崩裂術→地牛翻身→四轉的地系魔法。

| Base | 第一 | 第二 | 第三 | 不靠任務和 NPC 的前兩張 |
| --- | --- | --- | --- | --- |
| 44–54 | `orcsdun01` 地＋ | `treasure01` 地 | `orcsdun02` 地 | `orcsdun01` 地、`treasure01` 地 |
| 54–62 | `orcsdun01` 地＋ | `orcsdun02` 地 | `treasure01` 地 | `orcsdun01` 地、`orcsdun02` 地 |
| 62–70 | `orcsdun01` 地＋ | `orcsdun02` 地 | `in_sphinx3` 地 | `orcsdun01` 地、`orcsdun02` 地 |
| 70–78 | `alde_dun03` 地 | `yuno_fild07` 地 | `dew_dun01` 地! | `alde_dun03` 地、`yuno_fild07` 地 |
| 78–86 | `lhz_fild02` 地 | `ama_dun02` 地 | `lhz_fild03` 地 | `lhz_fild02` 地、`ama_dun02` 地 |
| 86–99 | `gl_prison1` 地＋ | `tur_dun03` 地 | `mag_dun02` 地＋ | `gl_prison1` 地、`tur_dun03` 地 |
| 99–110 | `mag_dun02` 地＋ | `ma_dun01` 地 | `nif_fild02` 地 | `mag_dun02` 地、`ma_dun01` 地 |
| 110–120 | `ra_san01` 地＋ | `abbey02` 地!＋ | `dic_fild01` 地 | `ra_san01` 地、`abbey02` 地! |
| 120–130 | `ice_d03_i` 地△＋ | `ra_san01` 地＋ | `abyss_02` 地 | `ra_san01` 地、`abyss_02` 地 |
| 130–140 | `ice_d03_i` 地△＋ | `ba_bath` 地＋ | `ba_pw02` 地 | `ba_bath` 地、`ba_pw02` 地 |
| 140–150 | `iz_d04_i` 地＊＋ | `ice_d03_i` 地△ | `ba_pw02` 地 | `ba_pw02` 地、`ba_bath` 地 |
| 150–160 | `iz_d04_i` 地＊＋ | `ein_d02_i` 地＊＋ | `ice_d03_i` 地△ | `ba_pw02` 地、`sp_rudus2` 地! |
| 160–175 | `sp_rudus3` 地 | `iz_d04_i` 地＊ | `ba_2whs01` 地 | `sp_rudus3` 地、`ba_2whs01` 地 |
| 175–185 | `mag_dun03` 地△ | `sp_rudus3` 地 | `ba_2whs01` 地 | `sp_rudus3` 地、`ba_2whs01` 地 |
| 185–200 | `ba_pw03` 地＋ | `iz_d05_i` 地＊＋ | `ein_dun03` 地△ | `ba_pw03` 地、`ba_2whs01` 地 |
| 200–215 | `iz_d05_i` 地＊ | `iz_d04_i` 地＊ | `ein_dun03` 地△ | `ba_pw03` 地、`gw_fild02` 地 |
| 215–230 | `iz_d05_i` 地＊ | `iz_d04_i` 地＊ | `ein_d02_i` 地＊ | `ba_pw03` 地、`gw_fild02` 地 |
| 230–250 | `iz_d05_i` 地＊ | `iz_d04_i` 地＊ | `ein_d02_i` 地＊ | `ba_pw03` 地、`ba_2whs01` 地 |
| 250–275 | `iz_d05_i` 地＊ | `iz_d04_i` 地＊ | `ein_d02_i` 地＊ | `ba_pw03` 地、`gw_fild02` 地 |

### 1.5 精靈與大範圍（`sage_elemental`）

技能順序：大地墳場、鑽石星塵、超自然波，旁邊帶一隻精靈。

| Base | 第一 | 第二 | 第三 | 不靠任務和 NPC 的前兩張 |
| --- | --- | --- | --- | --- |
| 10–18 | `pay_dun00` 火＋ | `prt_sewb2` 風 | `treasure_n1` 風 | `pay_dun00` 火、`prt_sewb2` 風 |
| 18–26 | `pay_dun00` 火＋ | `anthell01` 火＋ | `prt_sewb2` 風 | `pay_dun00` 火、`anthell01` 火 |
| 26–34 | `pay_dun00` 火＋ | `anthell01` 火＋ | `prt_sewb2` 風 | `pay_dun00` 火、`anthell01` 火 |
| 34–44 | `treasure01` 風 | `orcsdun01` 火＋ | `anthell01` 火＋ | `treasure01` 風、`orcsdun01` 火 |
| 44–54 | `orcsdun01` 火＋ | `orcsdun02` 火 | `treasure01` 風 | `orcsdun01` 火、`orcsdun02` 火 |
| 54–62 | `orcsdun01` 火＋ | `orcsdun02` 火＋ | `moc_fild16` 火＋ | `orcsdun01` 火、`orcsdun02` 火 |
| 62–70 | `yuno_fild08` 水＋ | `yuno_fild12` 火＋ | `orcsdun02` 火＋ | `yuno_fild08` 水、`yuno_fild12` 火 |
| 70–78 | `ein_fild06` 火＋ | `dew_dun02` 水 | `ein_fild09` 火＋ | `ein_fild06` 火、`dew_dun02` 水 |
| 78–86 | `dew_dun02` 水 | `ein_dun01` 火＋ | `ein_fild06` 火＋ | `dew_dun02` 水、`ein_dun01` 火 |
| 86–99 | `mag_dun01` 水 | `ve_fild07` 火＋ | `dew_dun02` 水 | `mag_dun01` 水、`ve_fild07` 火 |
| 99–110 | `mag_dun02` 水＋ | `juperos_02` 火＋ | `ice_dun03` 風＋ | `mag_dun02` 水、`juperos_02` 火 |
| 110–120 | `abbey02` 火!＋ | `ra_san01` 地＋ | `dic_fild01` 風 | `abbey02` 火!、`ra_san01` 地 |
| 120–130 | `ice_d03_i` 風△＋ | `abbey02` 火!＋ | `ba_bath` 風＋ | `abbey02` 火!、`ba_bath` 風 |
| 130–140 | `ice_d03_i` 風△＋ | `ba_bath` 風＋ | `lasa_dun02` 火＋ | `ba_bath` 風、`lasa_dun02` 火 |
| 140–150 | `iz_d04_i` 風＊＋ | `lasa_dun03` 火＋ | `ice_d03_i` 風△ | `lasa_dun03` 火、`ba_lib` 火 |
| 150–160 | `iz_d04_i` 風＊＋ | `tur_d03_i` 火＊＋ | `ice_d03_i` 風△ | `ba_lib` 火、`c_tower2_` 火 |
| 160–175 | `com_d02_i` 水△＋ | `ant_d02_i` 火＊＋ | `iz_d04_i` 風＊ | `sp_rudus3` 火、`ba_2whs01` 地 |
| 175–185 | `ant_d02_i` 火＊ | `com_d02_i` 水△ | `iz_d04_i` 風＊ | `gw_fild02` 水、`sp_rudus3` 火 |
| 185–200 | `ant_d02_i` 火＊ | `com_d02_i` 水△ | `iz_d04_i` 風＊ | `ba_pw03` 火、`gw_fild02` 水 |
| 200–215 | `ant_d02_i` 火＊ | `com_d02_i` 水△ | `iz_d04_i` 風＊ | `ba_pw03` 火、`gw_fild02` 水 |
| 215–230 | `ant_d02_i` 火＊ | `com_d02_i` 水△ | `tur_d03_i` 火＊ | `ba_pw03` 火、`gw_fild02` 水 |
| 230–250 | `ant_d02_i` 火＊ | `com_d02_i` 水△ | `iz_d05_i` 地＊ | `gw_fild02` 水、`ba_pw03` 火 |
| 250–275 | `ant_d02_i` 火＊ | `com_d02_i` 水△ | `iz_d05_i` 地＊ | `ba_pw03` 火、`gw_fild02` 水 |

### 1.6 箭術與咒術（`sage_fist`）

技能順序：自動念咒、魔力拳帶箭術。

| Base | 第一 | 第二 | 第三 | 不靠任務和 NPC 的前兩張 |
| --- | --- | --- | --- | --- |
| 10–18 | `pay_dun00` 火＋ | `prt_sewb2` 風 | `treasure_n1` 風 | `pay_dun00` 火、`prt_sewb2` 風 |
| 18–26 | `pay_dun00` 火＋ | `anthell01` 火＋ | `prt_sewb2` 風 | `pay_dun00` 火、`anthell01` 火 |
| 26–34 | `pay_dun00` 火＋ | `anthell01` 火＋ | `prt_sewb2` 風 | `pay_dun00` 火、`anthell01` 火 |
| 34–44 | `treasure01` 風 | `orcsdun01` 火＋ | `anthell01` 火＋ | `treasure01` 風、`orcsdun01` 火 |
| 44–54 | `orcsdun01` 火＋ | `orcsdun02` 火 | `treasure01` 風 | `orcsdun01` 火、`orcsdun02` 火 |
| 54–62 | `orcsdun01` 火＋ | `moc_fild16` 火＋ | `orcsdun02` 火＋ | `orcsdun01` 火、`moc_fild16` 火 |
| 62–70 | `yuno_fild12` 火＋ | `yuno_fild08` 水＋ | `orcsdun02` 火＋ | `yuno_fild12` 火、`yuno_fild08` 水 |
| 70–78 | `ein_fild06` 火＋ | `dew_dun02` 水 | `ein_fild09` 火＋ | `ein_fild06` 火、`dew_dun02` 水 |
| 78–86 | `dew_dun02` 水 | `ein_dun01` 火＋ | `ein_fild06` 火＋ | `dew_dun02` 水、`ein_dun01` 火 |
| 86–99 | `mag_dun01` 水 | `ve_fild07` 火＋ | `dew_dun02` 水 | `mag_dun01` 水、`ve_fild07` 火 |
| 99–110 | `mag_dun02` 水＋ | `ice_dun03` 風＋ | `ve_fild03` 水＋ | `mag_dun02` 水、`ice_dun03` 風 |
| 110–120 | `abbey02` 火!＋ | `ra_san01` 火＋ | `dic_fild01` 風 | `abbey02` 火!、`ra_san01` 火 |
| 120–130 | `ice_d03_i` 風△＋ | `abbey02` 火!＋ | `ba_bath` 風＋ | `abbey02` 火!、`ba_bath` 風 |
| 130–140 | `ice_d03_i` 風△＋ | `ba_bath` 風＋ | `lasa_dun02` 火＋ | `ba_bath` 風、`lasa_dun02` 火 |
| 140–150 | `iz_d04_i` 風＊＋ | `ice_d03_i` 風△ | `lasa_dun03` 火＋ | `lasa_dun03` 火、`ba_bath` 風 |
| 150–160 | `iz_d04_i` 風＊＋ | `tur_d03_i` 火＊＋ | `ice_d03_i` 風△ | `ba_lib` 火、`c_tower2_` 火 |
| 160–175 | `com_d02_i` 水△＋ | `ant_d02_i` 火＊＋ | `iz_d04_i` 風＊ | `sp_rudus3` 火、`sp_rudus2` 火! |
| 175–185 | `ant_d02_i` 火＊ | `com_d02_i` 水△ | `iz_d04_i` 風＊ | `gw_fild02` 水、`sp_rudus3` 火 |
| 185–200 | `ant_d02_i` 火＊ | `com_d02_i` 水△ | `iz_d04_i` 風＊ | `ba_pw03` 火、`gw_fild02` 水 |
| 200–215 | `ant_d02_i` 火＊ | `com_d02_i` 水△ | `iz_d04_i` 風＊ | `ba_pw03` 火、`gw_fild02` 水 |
| 215–230 | `ant_d02_i` 火＊ | `com_d02_i` 水△ | `tur_d03_i` 火＊ | `ba_pw03` 火、`gw_fild02` 水 |
| 230–250 | `ant_d02_i` 火＊ | `com_d02_i` 水△ | `tur_d03_i` 火＊ | `gw_fild02` 水、`ba_pw03` 火 |
| 250–275 | `ant_d02_i` 火＊ | `com_d02_i` 水△ | `tur_d03_i` 火＊ | `gw_fild02` 水、`ba_pw03` 火 |

## 2. 玩家怎麼說

| 說了什麼 | 來源 |
| --- | --- |
| 2026-10 的各級練功點：40～70 獸人洞一樓、70～85 畢帝特地龍、95～110 岩漿波利、110～125 `abbey02`、125～140 `lasa_dun02`、135～140 `lasa_dun03`、140～155 `iz_d04_i`、150～160 `tur_d03_i`、155～170 `tur_d04_i`、160～170 `ant_d02_i`、175～180 `gl_cas01_`、180～200 `iz_d05_i`、200～215 `nif_dun01` | [인벤 1957/2242](https://www.inven.co.kr/board/ro/1957/2242) |
| 咒術士：36～71 獸人洞用火球術、火焰之壁；71～85 畢帝特地龍；85～95 暗黑祭司；95～99 岩漿波利用冰箭；109～125 無名島碧血隕石，撐不住就開能量外套；125～135 `lasa_dun02`；135～150 `lasa_dun03`；150～165 `tur_d03_i` | [인벤 1957/1693](https://www.inven.co.kr/board/ro/1957/1693) |
| 碧血隕石咒術士：125～130 `lasa_dun02`、135～140 `lasa_dun03`、140～160 `iz_d04_i`、160～170 烏龜島、185～192 `iz_d05_i` 或 `ein_dun03` | [인벤 1957/1752](https://www.inven.co.kr/board/ro/1957/1752) |
| 大魔導士 99～150：無名島練到 130，之後靠隊伍 | [인벤 1957/1938](https://www.inven.co.kr/board/ro/1957/1938) |
| 妖術師：12～40 斐揚洞穴一樓和獸人村、41～55 泥人、71～84 畢帝特地龍、85～94 暗黑祭司、95～107 岩漿波利、之後優配擂斯、125～133 `lasa_dun02` | [인벤 1957/1405](https://www.inven.co.kr/board/ro/1957/1405) |
| 冰雷巫師可以單人 | [巴哈 422887](https://forum.gamer.com.tw/C.php?bsn=4212&snA=422887) |
| 聖槍妖術單人打幻影海洞（`iz_d04_i`） | [巴哈 430689](https://forum.gamer.com.tw/C.php?bsn=4212&snA=430689) |
| 超自然波妖術單人打死者之塔 12 樓 | [巴哈 431347](https://forum.gamer.com.tw/C.php?bsn=4212&snA=431347) |
| 元素支配者打大地墳場 | [巴哈 432456](https://forum.gamer.com.tw/C.php?bsn=4212&snA=432456) |
| 妖術師單人練到 200 | [PTT M.1630512656](https://www.ptt.cc/bbs/RO/M.1630512656.A.754.html) |
| 自動念咒賢者單練：11～30 海底洞穴 1～2 樓、31～55 長老樹精、56～70 獸人洞二樓用水球、71～80 礦山 1～2 樓、81～90 修道院二樓、100～106 冰洞三樓 | [PTT M.1642965215](https://www.ptt.cc/bbs/RO/M.1642965215.A.31B.html) |
| 自動念咒賢者單人到 168，125 級以後變慢 | [PTT M.1493406814](https://www.ptt.cc/bbs/RO/M.1493406814.A.E03.html) |
| 巫師舊路線：`yuno_fild01`、`yuno_fild12` 63～70（火）、`yuno_fild11` 65～80、`ein_fild09` 75～85、`ve_fild07` 85～95（火）、`ve_fild03` 95～99 | [iRO Wiki 舊版練功點](https://www.irowiki.org/wiki/Leveling_Spots/Old) |
| 四轉技能的屬性和範圍 | [Arch Mage](https://irowiki.org/wiki/Arch_Mage)、[Elemental Master](https://irowiki.org/wiki/Elemental_Master)、[Warlock](https://irowiki.org/wiki/Warlock)、[Sorcerer](https://irowiki.org/wiki/Sorcerer) |

### 2.1 說法互相衝突的地方

| 題目 | 說法 | 這裡的處理 |
| --- | --- | --- |
| 畢帝特地龍 `gef_fild06` 70～85 | 韓服每一篇都推 | 沒有進前三：這個伺服器上 `ein_fild06`、`dew_dun02` 的經驗和血量比更好。照樣列在 JSON 裡當第四、五選擇 |
| 火系打岩漿波利 | 韓服說 95～110 級去 | 岩漿波利是火屬性，火魔法打它只有一點點傷害；火系改去 `juperos_02`、`gl_dun01`。冰系才去岩漿波利 |
| 125 級去龍巢穴還是無名島 | 韓、台都換龍巢穴 | 火系 120～130 先走 `ice_d03_i` 或留在 `abbey02`，龍巢穴的怪 18 萬血，太早去打不動 |
| `iz_d04_i` 140 級 | 碧血隕石咒術士也去 | 那裡的怪是水屬性，火系留在 `lasa_dun03` 比較快；冰雷系才是第一選擇 |

## 3. 還沒確認的

- 沒有用角色走過，也沒有量過 SP。魔法師的瓶頸常常是藍水，模型沒有算這個。
- `mage_earth`（地系）沒有找到專門的單練文章，表裡 ＋ 記號來自三條線共用的攻略。
- 念系在暗、不死屬性的圖會打折，選圖時看 136 §3 的屬性欄。

[回索引](README.md)
