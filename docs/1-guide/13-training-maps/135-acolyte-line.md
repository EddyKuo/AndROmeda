# 135 服事系單人練功地圖，10 到 275 級

> 更新日期：2026-12-26。所有網頁都在這一天讀的。地圖、怪物、入口取自 `upstream/rathena/npc/re/` 與 `upstream/rathena/db/re/mob_db.yml`。

祭司、神官、大主教、樞機主教，以及武僧、武術宗師、修羅、聖裁者。地圖裡有什麼怪、怎麼去、有沒有王，查 [136 §3](136-archer-line.md#3-地圖資料134135136-共用)；沒有的地圖和查不到的網站也在 136。

先記住這幾件事：

- **祭司一個人可以練，但比別人慢。** 85 級以前沒有像樣的攻擊技能，韓國玩家是平砍上去的；十字驅魔攻擊點滿以後才開始快。
- **不死和暗屬性是祭司的主場**：`orcsdun01`、`gl_church`、`gl_prison1`、`mag_dun02`、`abbey02`。
- **100 級以後靠謳歌。** 還沒學到以前（99～100 級）還是用十字驅魔攻擊，所以轉生後照樣把它點滿。
- **修羅分兩種**：虎砲和範圍技可以清成群的怪，照 `monk_tiger` 走；阿修羅一次一隻，藍水很貴，找血多又落單的打。
- **貼身職業避開會反射的怪**：`abbey02` 的行妖術者。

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

### 1.1 聖屬性魔法（`acolyte_exorcist`）

技能順序：治癒術打不死系、十字驅魔攻擊→謳歌、審判→制裁謳歌。

| Base | 第一 | 第二 | 第三 | 不靠任務和 NPC 的前兩張 |
| --- | --- | --- | --- | --- |
| 10–18 | `pay_dun00` 聖＋ | `prt_sewb2` 聖 | `treasure_n1` 聖 | `pay_dun00` 聖、`prt_sewb2` 聖 |
| 18–26 | `pay_dun00` 聖＋ | `anthell01` 聖＋ | `prt_sewb2` 聖 | `pay_dun00` 聖、`anthell01` 聖 |
| 26–34 | `pay_dun00` 聖＋ | `prt_sewb2` 聖 | `anthell01` 聖＋ | `pay_dun00` 聖、`prt_sewb2` 聖 |
| 34–44 | `treasure01` 聖 | `orcsdun01` 聖＋ | `pay_dun00` 聖＋ | `treasure01` 聖、`orcsdun01` 聖 |
| 44–54 | `orcsdun01` 聖＋ | `orcsdun02` 聖 | `moc_pryd03` 聖 | `orcsdun01` 聖、`orcsdun02` 聖 |
| 54–62 | `orcsdun01` 聖＋ | `orcsdun02` 聖 | `moc_fild16` 聖＋ | `orcsdun01` 聖、`orcsdun02` 聖 |
| 62–70 | `gl_church` 聖＋ | `orcsdun01` 聖＋ | `yuno_fild08` 聖＋ | `gl_church` 聖、`orcsdun01` 聖 |
| 70–78 | `ein_fild06` 聖＋ | `gl_church` 聖＋ | `yuno_fild07` 聖 | `ein_fild06` 聖、`gl_church` 聖 |
| 78–86 | `ein_fild06` 聖＋ | `dew_dun02` 聖 | `gl_church` 聖＋ | `ein_fild06` 聖、`dew_dun02` 聖 |
| 86–99 | `gl_prison1` 聖＋ | `ve_fild07` 聖＋ | `mag_dun02` 聖＋ | `gl_prison1` 聖、`ve_fild07` 聖 |
| 99–110 | `mag_dun02` 聖＋ | `juperos_01` 聖＋ | `ve_fild03` 聖＋ | `mag_dun02` 聖、`juperos_01` 聖 |
| 110–120 | `abbey02` 聖!＋ | `ra_san01` 聖＋ | `mag_dun02` 聖 | `abbey02` 聖!、`ra_san01` 聖 |
| 120–130 | `ice_d03_i` 聖△＋ | `abbey02` 聖!＋ | `ra_san01` 聖＋ | `abbey02` 聖!、`ra_san01` 聖 |
| 130–140 | `ice_d03_i` 聖△＋ | `ba_bath` 聖＋ | `ba_lib` 聖 | `ba_bath` 聖、`ba_lib` 聖 |
| 140–150 | `ice_d03_i` 聖△ | `iz_d04_i` 聖＊＋ | `gef_d01_i` 聖＊＋ | `ba_lib` 聖、`ba_bath` 聖 |
| 150–160 | `ice_d03_i` 聖△ | `tur_d04_i` 聖＊＋ | `tur_d03_i` 聖＊＋ | `c_tower3_` 聖!、`ba_lib` 聖 |
| 160–175 | `com_d02_i` 聖△＋ | `ant_d02_i` 聖＊＋ | `ice_d03_i` 聖△ | `ba_2whs01` 聖、`sp_rudus3` 聖 |
| 175–185 | `com_d02_i` 聖△ | `gl_cas01_` 聖△＋ | `ice_d03_i` 聖△ | `ba_2whs01` 聖、`sp_rudus3` 聖 |
| 185–200 | `com_d02_i` 聖△ | `ant_d02_i` 聖＊ | `tur_d04_i` 聖＊ | `ba_2whs01` 聖、`sp_rudus3` 聖 |
| 200–215 | `com_d02_i` 聖△ | `ant_d02_i` 聖＊ | `tur_d04_i` 聖＊ | `gw_fild01` 聖、`gw_fild02` 聖 |
| 215–230 | `com_d02_i` 聖△ | `ant_d02_i` 聖＊ | `tur_d04_i` 聖＊ | `ba_2whs01` 聖、`gw_fild02` 聖 |
| 230–250 | `com_d02_i` 聖△ | `ant_d02_i` 聖＊ | `iz_d05_i` 聖＊ | `ba_2whs01` 聖、`gw_fild02` 聖 |
| 250–275 | `com_d02_i` 聖△ | `ant_d02_i` 聖＊ | `iz_d05_i` 聖＊ | `ba_2whs01` 聖、`gw_fild02` 聖 |

### 1.2 武器平砍（`acolyte_battle`）

技能順序：鈍器平砍，武器上聖屬性或剋制的屬性。

| Base | 第一 | 第二 | 第三 | 不靠任務和 NPC 的前兩張 |
| --- | --- | --- | --- | --- |
| 10–18 | `pay_dun00` 聖＋ | `prt_sewb2` 聖 | `treasure_n1` 風 | `pay_dun00` 聖、`prt_sewb2` 聖 |
| 18–26 | `pay_dun00` 火＋ | `anthell01` 火＋ | `prt_sewb2` 聖 | `pay_dun00` 火、`anthell01` 火 |
| 26–34 | `pay_dun00` 火＋ | `anthell01` 火＋ | `prt_sewb2` 聖 | `pay_dun00` 火、`anthell01` 火 |
| 34–44 | `treasure01` 風 | `anthell01` 火＋ | `pay_dun00` 火＋ | `treasure01` 風、`anthell01` 火 |
| 44–54 | `orcsdun01` 聖＋ | `treasure01` 風 | `orcsdun02` 聖 | `orcsdun01` 聖、`treasure01` 風 |
| 54–62 | `moc_fild16` 火＋ | `orcsdun01` 聖＋ | `orcsdun02` 聖 | `moc_fild16` 火、`orcsdun01` 聖 |
| 62–70 | `yuno_fild08` 水＋ | `gl_church` 火＋ | `yuno_fild12` 火 | `yuno_fild08` 水、`gl_church` 火 |
| 70–78 | `ein_fild06` 火＋ | `dew_dun02` 水 | `gl_church` 火＋ | `ein_fild06` 火、`dew_dun02` 水 |
| 78–86 | `dew_dun02` 水 | `ein_fild06` 火＋ | `ein_dun01` 火 | `dew_dun02` 水、`ein_fild06` 火 |
| 86–99 | `mag_dun01` 水 | `dew_dun02` 水 | `ve_fild07` 火＋ | `mag_dun01` 水、`dew_dun02` 水 |
| 99–110 | `ve_fild03` 水＋ | `mag_dun02` 聖＋ | `mag_dun01` 水 | `ve_fild03` 水、`mag_dun02` 聖 |
| 110–120 | `abbey02` 火!＋ | `ve_fild03` 水＋ | `man_fild03` 火 | `abbey02` 火!、`ve_fild03` 水 |
| 120–130 | `ice_d03_i` 風△＋ | `abbey02` 火!＋ | `man_fild02` 火 | `abbey02` 火!、`man_fild02` 火 |
| 130–140 | `ice_d03_i` 風△＋ | `ba_bath` 風＋ | `lasa_dun02` 火＋ | `ba_bath` 風、`lasa_dun02` 火 |
| 140–150 | `iz_d04_i` 風＊＋ | `ice_d03_i` 風△ | `lasa_dun03` 火＋ | `lasa_dun03` 火、`ba_bath` 風 |
| 150–160 | `iz_d04_i` 風＊＋ | `ice_d03_i` 風△ | `tur_d03_i` 火＊＋ | `lasa_dun02` 火、`c_tower2_` 火 |
| 160–175 | `ant_d02_i` 火＊＋ | `com_d02_i` 水△＋ | `iz_d04_i` 風＊ | `sp_rudus3` 火、`sp_rudus2` 火! |
| 175–185 | `ant_d02_i` 火＊ | `iz_d04_i` 風＊ | `com_d02_i` 水△ | `gw_fild02` 水、`ba_2whs02` 地 |
| 185–200 | `ant_d02_i` 火＊ | `iz_d04_i` 風＊ | `com_d02_i` 水△ | `ba_pw03` 火、`gw_fild02` 水 |
| 200–215 | `ant_d02_i` 火＊ | `com_d02_i` 水△ | `iz_d04_i` 風＊ | `ba_pw03` 火、`gw_fild02` 水 |
| 215–230 | `ant_d02_i` 火＊ | `com_d02_i` 水△ | `tur_d03_i` 火＊ | `ba_pw03` 火、`gw_fild02` 水 |
| 230–250 | `ant_d02_i` 火＊ | `com_d02_i` 水△ | `iz_d05_i` 地＊ | `gw_fild02` 水、`ba_pw03` 火 |
| 250–275 | `ant_d02_i` 火＊ | `com_d02_i` 水△ | `iz_d05_i` 地＊ | `gw_fild02` 水、`ba_pw03` 火 |

### 1.3 武僧連段（`monk_combo`）

技能順序：六合拳、連環全身掌、猛龍誇強→雙龍腳、天羅地網。

| Base | 第一 | 第二 | 第三 | 不靠任務和 NPC 的前兩張 |
| --- | --- | --- | --- | --- |
| 10–18 | `pay_dun00` 聖＋ | `prt_sewb2` 聖 | `treasure_n1` 風 | `pay_dun00` 聖、`prt_sewb2` 聖 |
| 18–26 | `pay_dun00` 火＋ | `anthell01` 火＋ | `prt_sewb2` 聖 | `pay_dun00` 火、`anthell01` 火 |
| 26–34 | `pay_dun00` 火＋ | `anthell01` 火＋ | `prt_sewb2` 聖 | `pay_dun00` 火、`anthell01` 火 |
| 34–44 | `treasure01` 風 | `orcsdun01` 聖＋ | `anthell01` 火＋ | `treasure01` 風、`orcsdun01` 聖 |
| 44–54 | `orcsdun01` 聖＋ | `treasure01` 風 | `orcsdun02` 聖 | `orcsdun01` 聖、`treasure01` 風 |
| 54–62 | `orcsdun01` 聖＋ | `moc_fild16` 火＋ | `orcsdun02` 聖 | `orcsdun01` 聖、`moc_fild16` 火 |
| 62–70 | `yuno_fild08` 水＋ | `gl_church` 火＋ | `yuno_fild12` 火 | `yuno_fild08` 水、`gl_church` 火 |
| 70–78 | `ein_fild06` 火＋ | `dew_dun02` 水 | `gl_church` 火＋ | `ein_fild06` 火、`dew_dun02` 水 |
| 78–86 | `dew_dun02` 水 | `ein_fild06` 火＋ | `ein_dun01` 火 | `dew_dun02` 水、`ein_fild06` 火 |
| 86–99 | `mag_dun01` 水 | `dew_dun02` 水 | `ve_fild07` 火＋ | `mag_dun01` 水、`dew_dun02` 水 |
| 99–110 | `mag_dun02` 聖＋ | `ve_fild03` 水＋ | `ma_dun01` 聖 | `mag_dun02` 聖、`ve_fild03` 水 |
| 110–120 | `abbey02` 火!＋ | `ve_fild03` 水＋ | `ra_san01` 聖＋ | `abbey02` 火!、`ve_fild03` 水 |
| 120–130 | `ice_d03_i` 風△＋ | `abbey02` 火!＋ | `man_fild02` 火 | `abbey02` 火!、`man_fild02` 火 |
| 130–140 | `ice_d03_i` 風△＋ | `ba_bath` 風＋ | `lasa_dun02` 火＋ | `ba_bath` 風、`lasa_dun02` 火 |
| 140–150 | `iz_d04_i` 風＊＋ | `ice_d03_i` 風△ | `lasa_dun03` 火＋ | `lasa_dun03` 火、`ba_bath` 風 |
| 150–160 | `iz_d04_i` 風＊＋ | `ice_d03_i` 風△ | `tur_d03_i` 火＊＋ | `lasa_dun02` 火、`c_tower2_` 火 |
| 160–175 | `ant_d02_i` 火＊＋ | `com_d02_i` 水△＋ | `iz_d04_i` 風＊ | `sp_rudus3` 火、`sp_rudus2` 火! |
| 175–185 | `ant_d02_i` 火＊ | `iz_d04_i` 風＊ | `com_d02_i` 水△ | `gw_fild02` 水、`ba_2whs02` 地 |
| 185–200 | `ant_d02_i` 火＊ | `iz_d04_i` 風＊ | `com_d02_i` 水△ | `ba_pw03` 火、`gw_fild02` 水 |
| 200–215 | `ant_d02_i` 火＊ | `com_d02_i` 水△ | `iz_d04_i` 風＊ | `ba_pw03` 火、`gw_fild02` 水 |
| 215–230 | `ant_d02_i` 火＊ | `com_d02_i` 水△ | `tur_d03_i` 火＊ | `ba_pw03` 火、`gw_fild02` 水 |
| 230–250 | `ant_d02_i` 火＊ | `com_d02_i` 水△ | `iz_d05_i` 地＊ | `gw_fild02` 水、`ba_pw03` 火 |
| 250–275 | `ant_d02_i` 火＊ | `com_d02_i` 水△ | `iz_d05_i` 地＊ | `ba_pw03` 火、`gw_fild02` 水 |

### 1.4 阿修羅（`monk_asura`）

技能順序：阿修羅霸凰拳，一隻一發，很吃藍水。

| Base | 第一 | 第二 | 第三 | 不靠任務和 NPC 的前兩張 |
| --- | --- | --- | --- | --- |
| 44–54 | `orcsdun01` 聖＋ | `orcsdun02` 聖 | `treasure01` 風 | `orcsdun01` 聖、`orcsdun02` 聖 |
| 54–62 | `orcsdun01` 聖＋ | `moc_fild16` 火＋ | `orcsdun02` 聖 | `orcsdun01` 聖、`moc_fild16` 火 |
| 62–70 | `yuno_fild08` 水＋ | `gl_church` 火＋ | `yuno_fild12` 火 | `yuno_fild08` 水、`gl_church` 火 |
| 70–78 | `ein_fild06` 火＋ | `dew_dun02` 水 | `gl_church` 火＋ | `ein_fild06` 火、`dew_dun02` 水 |
| 78–86 | `dew_dun02` 水 | `ein_fild06` 火＋ | `ein_dun01` 火 | `dew_dun02` 水、`ein_fild06` 火 |
| 86–99 | `mag_dun01` 水 | `dew_dun02` 水 | `ve_fild07` 火＋ | `mag_dun01` 水、`dew_dun02` 水 |
| 99–110 | `mag_dun02` 聖＋ | `ve_fild03` 水＋ | `ma_dun01` 聖 | `mag_dun02` 聖、`ve_fild03` 水 |
| 110–120 | `abbey02` 火!＋ | `ve_fild03` 水＋ | `ra_san01` 聖＋ | `abbey02` 火!、`ve_fild03` 水 |
| 120–130 | `ice_d03_i` 風△＋ | `abbey02` 火!＋ | `man_fild02` 火 | `abbey02` 火!、`man_fild02` 火 |
| 130–140 | `ice_d03_i` 風△＋ | `ba_bath` 風＋ | `lasa_dun02` 火＋ | `ba_bath` 風、`lasa_dun02` 火 |
| 140–150 | `iz_d04_i` 風＊＋ | `ice_d03_i` 風△ | `lasa_dun03` 火＋ | `lasa_dun03` 火、`ba_bath` 風 |
| 150–160 | `iz_d04_i` 風＊＋ | `ice_d03_i` 風△ | `tur_d03_i` 火＊＋ | `lasa_dun02` 火、`lasa_dun03` 火 |
| 160–175 | `ant_d02_i` 火＊＋ | `com_d02_i` 水△＋ | `iz_d04_i` 風＊ | `sp_rudus3` 火、`sp_rudus2` 火! |
| 175–185 | `ant_d02_i` 火＊ | `iz_d04_i` 風＊ | `com_d02_i` 水△ | `gw_fild01` 聖、`gw_fild02` 水 |
| 185–200 | `ant_d02_i` 火＊ | `iz_d04_i` 風＊ | `com_d02_i` 水△ | `ba_pw03` 火、`gw_fild01` 聖 |
| 200–215 | `ant_d02_i` 火＊ | `com_d02_i` 水△ | `iz_d04_i` 風＊ | `ba_pw03` 火、`gw_fild02` 水 |
| 215–230 | `ant_d02_i` 火＊ | `com_d02_i` 水△ | `tur_d03_i` 火＊ | `ba_pw03` 火、`gw_fild02` 水 |
| 230–250 | `ant_d02_i` 火＊ | `com_d02_i` 水△ | `iz_d05_i` 地＊ | `gw_fild02` 水、`ba_pw03` 火 |
| 250–275 | `ant_d02_i` 火＊ | `com_d02_i` 水△ | `iz_d05_i` 地＊ | `ba_pw03` 火、`gw_fild02` 水 |

### 1.5 修羅範圍（`monk_tiger`）

技能順序：虎砲、爆氣散彈→四轉的第三擊系列。

| Base | 第一 | 第二 | 第三 | 不靠任務和 NPC 的前兩張 |
| --- | --- | --- | --- | --- |
| 99–110 | `mag_dun02` 聖＋ | `ve_fild03` 水＋ | `ma_dun01` 聖 | `mag_dun02` 聖、`ve_fild03` 水 |
| 110–120 | `abbey02` 火!＋ | `ve_fild03` 水＋ | `ra_san01` 聖＋ | `abbey02` 火!、`ve_fild03` 水 |
| 120–130 | `ice_d03_i` 風△＋ | `abbey02` 火!＋ | `man_fild02` 火 | `abbey02` 火!、`man_fild02` 火 |
| 130–140 | `ice_d03_i` 風△＋ | `ba_bath` 風＋ | `lasa_dun02` 火＋ | `ba_bath` 風、`lasa_dun02` 火 |
| 140–150 | `iz_d04_i` 風＊＋ | `ice_d03_i` 風△ | `lasa_dun03` 火＋ | `lasa_dun03` 火、`ba_bath` 風 |
| 150–160 | `iz_d04_i` 風＊＋ | `ice_d03_i` 風△ | `tur_d03_i` 火＊＋ | `lasa_dun02` 火、`lasa_dun03` 火 |
| 160–175 | `ant_d02_i` 火＊＋ | `com_d02_i` 水△＋ | `iz_d04_i` 風＊ | `sp_rudus3` 火、`ba_2whs01` 聖 |
| 175–185 | `ant_d02_i` 火＊ | `iz_d04_i` 風＊ | `com_d02_i` 水△ | `gw_fild02` 水、`sp_rudus3` 火 |
| 185–200 | `ant_d02_i` 火＊ | `iz_d04_i` 風＊ | `com_d02_i` 水△ | `ba_pw03` 火、`gw_fild02` 水 |
| 200–215 | `ant_d02_i` 火＊ | `com_d02_i` 水△ | `iz_d04_i` 風＊ | `ba_pw03` 火、`gw_fild02` 水 |
| 215–230 | `ant_d02_i` 火＊ | `com_d02_i` 水△ | `tur_d03_i` 火＊ | `ba_pw03` 火、`gw_fild02` 水 |
| 230–250 | `ant_d02_i` 火＊ | `com_d02_i` 水△ | `iz_d05_i` 地＊ | `gw_fild02` 水、`ba_pw03` 火 |
| 250–275 | `ant_d02_i` 火＊ | `com_d02_i` 水△ | `iz_d05_i` 地＊ | `ba_pw03` 火、`gw_fild02` 水 |

## 2. 玩家怎麼說

| 說了什麼 | 來源 |
| --- | --- |
| 魔法祭司：85 級以前平砍（蜂兵、腐屍、毒魔菇，36～68 級打獸人腐屍，武器換火屬性）；85 級點滿十字驅魔攻擊後打瑞比歐（`gl_prison1` 有），看到音速投擲就飛走；92～99 級火山；100 級後謳歌，110～120 無名島打屠殺腐屍，160～170 幻影螞蟻和盧安達 | [인벤 1957/2214](https://www.inven.co.kr/board/ro/1957/2214) |
| 大主教 200 級以後的練功點 | [인벤 1957/2215](https://www.inven.co.kr/board/ro/1957/2215) |
| 虎砲修羅：1～31 斐揚一樓、31～71 獸人村和獸人洞一樓、71～85 畢帝特地龍、85～95 暗黑祭司、95～109 岩漿波利、109～125 `abbey02`、125～140 `lasa_dun02`、140～155 `iz_d04_i`、155～170 `tur_d04_i`、180～200 `iz_d05_i`、200～215 `nif_dun01` | [인벤 1957/1804](https://www.inven.co.kr/board/ro/1957/1804) |
| 虎砲修羅、聖裁者在每張圖要多少血量和裝備才能一下一隻 | [인벤 1957/1856](https://www.inven.co.kr/board/ro/1957/1856) |
| 修羅 101～104 火山、104～109 優配擂斯、109～125 無名島、125～150 龍巢穴 | [인벤 1957/1599](https://www.inven.co.kr/board/ro/1957/1599) |
| 閃光連擊修羅 150～159 `tur_d03_i`、159～175 `tur_d04_i` | [인벤 1957/1606](https://www.inven.co.kr/board/ro/1957/1606) |
| 爆氣散彈修羅 100～150 的分段 | [인벤 1957/1667](https://www.inven.co.kr/board/ro/1957/1667) |
| 主教單練要湊謳歌的裝備，慢慢練可以一個人到 243 | [巴哈 433472](https://forum.gamer.com.tw/C.php?bsn=4212&snA=433472) |
| 127 級主教在無名島 2～3 樓練到 150，靠謳歌 | [PTT M.1436033486](https://www.ptt.cc/bbs/RO/M.1436033486.A.5C6.html) |
| 修羅用爆氣散彈或虎砲的裝備和地圖 | [PTT M.1612940392](https://www.ptt.cc/bbs/RO/M.1612940392.A.C74.html)、[PTT M.1612753228](https://www.ptt.cc/bbs/RO/M.1612753228.A.657.html) |
| 閃光連擊：海底洞穴六樓、蟲洞、彩塔 | [PTT M.1488660528](https://www.ptt.cc/bbs/RO/M.1488660528.A.083.html) |
| 祭司舊路線 `gl_church` 70～80（用治癒術打不死系）、`gl_chyard` 83～99；武僧 `gl_church` 67～80、`gon_dun01` 80～90、`gl_chyard` 88～99 | [iRO Wiki 舊版練功點](https://www.irowiki.org/wiki/Leveling_Spots/Old) |
| 四轉技能的屬性和範圍 | [Cardinal](https://irowiki.org/wiki/Cardinal)、[Inquisitor](https://irowiki.org/wiki/Inquisitor)、[Arch Bishop](https://irowiki.org/wiki/Arch_Bishop)、[Sura](https://irowiki.org/wiki/Sura) |

### 2.1 說法互相衝突的地方

| 題目 | 說法 | 這裡的處理 |
| --- | --- | --- |
| 主教能不能單練 | 台服有人一個人練到 243，前提是湊齊謳歌的裝備；韓國的魔法祭司（인벤 1957/2214）也一路用攻擊技能練，但 85 級以前只能平砍 | 表照列，裝備不到就組隊 |
| 聖屬性去水、地屬性的圖 | 韓國魔法祭司 160 級去幻影螞蟻和盧安達 | 聖屬性打它們是普通傷害，前三名照排，因為幻影圖的經驗夠多 |
| 71～85 級 | 韓服推畢帝特地龍，iRO 推 `gl_church` | 這個伺服器上摩爾 `ein_fild06` 不主動打人，經驗又比兩邊都好，排第一；祭司的第二選擇是 `gl_church`，武僧是 `dew_dun02` |

## 3. 還沒確認的

- 沒有用角色走過。治癒術打不死、十字驅魔攻擊站樁這些打法 ro-agent 的腳本會不會照做，也沒有在這次試。
- 祭司 10～85 級的輸出估得很粗，表裡同一段的三張差距不大，選怪不主動的那張就好。
- 阿修羅的排名沒有算藍水的錢。

[回索引](README.md)
