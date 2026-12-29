"""Which menu entries of 免費傳送師 lead to which map.

Written by tools/datagen/build_warper_npc.py together with the NPC itself (warper_tw.txt): do not edit it by hand.
A map that is not here is not offered by the warper. What the menus really show is compared again when talking.
"""

from __future__ import annotations

# Kind of place to its regions: (menu entry, maps). The towns have no menu of regions.
REGIONS: dict[str, tuple[tuple[str, str], ...]] = {
    "城鎮": (
        (
            "",
            "prontera morocc geffen payon alberta izlude aldebaran xmas comodo yuno amatsu gonryun "
            "umbala niflheim louyang jawaii ayothaya einbroch lighthalzen einbech hugel rachel veins "
            "moscovia mid_camp manuk splendide brasilis dicastes01 mora dewata malangdo malaya eclage "
            "lasagna moc_ruins pay_arche wolfvill harboro1",
        ),
    ),
    "野外": (
        (
            "盧恩 米德加茲王國 首都普隆德拉地區",
            "prt_fild00 prt_fild01 prt_fild02 prt_fild03 prt_fild04 prt_fild05 prt_fild06 prt_fild07 "
            "prt_fild08 prt_fild09 prt_fild10 prt_fild11",
        ),
        (
            "沙漠之都 夢羅克地區",
            "moc_fild01 moc_fild02 moc_fild03 moc_fild07 moc_fild11 moc_fild12 moc_fild13 moc_fild16 "
            "moc_fild17 moc_fild18 moc_fild20 moc_fild21 moc_fild22",
        ),
        (
            "魔法之都 吉芬地區",
            "gef_fild00 gef_fild01 gef_fild02 gef_fild03 gef_fild04 gef_fild05 gef_fild06 gef_fild07 "
            "gef_fild08 gef_fild09 gef_fild10 gef_fild11",
        ),
        (
            "山岳之都 斐揚地區",
            "pay_fild01 pay_fild02 pay_fild03 pay_fild04 pay_fild06 pay_fild07 pay_fild08 pay_fild09 pay_fild10",
        ),
        (
            "海邊之都 克魔島地區",
            "cmd_fild01 cmd_fild02 cmd_fild03 cmd_fild04 cmd_fild06 cmd_fild07 cmd_fild08 cmd_fild09",
        ),
        (
            "秀發茲發德共和國首都朱諾地區",
            "yuno_fild01 yuno_fild02 yuno_fild03 yuno_fild04 yuno_fild06 yuno_fild07 yuno_fild08 "
            "yuno_fild09 yuno_fild11 yuno_fild12",
        ),
        ("天水之國 天津町地區", "ama_fild01"),
        ("神仙之島崑崙地區", "gon_fild01"),
        ("雨檀族村落 汶巴拉地區", "um_fild01 um_fild02 um_fild03 um_fild04"),
        ("亡者國都 尼芙菲姆地區", "nif_fild01 nif_fild02"),
        ("古都龍之城地區", "lou_fild01"),
        ("哎喲泰雅地區", "ayo_fild01 ayo_fild02"),
        ("鋼鐵之都 艾音布羅克地區", "ein_fild03 ein_fild04 ein_fild05 ein_fild06 ein_fild07 ein_fild08 ein_fild09"),
        ("企業之都里希塔樂鎮地區", "lhz_fild01 lhz_fild02 lhz_fild03"),
        ("田園都市 毀葛地區", "hu_fild01 hu_fild02 hu_fild04 hu_fild05 hu_fild06"),
        ("阿盧納貝茲 教國首都 拉赫地區", "ra_fild01 ra_fild03 ra_fild04 ra_fild05 ra_fild06 ra_fild08 ra_fild12"),
        ("峽谷村 菲音斯地區", "ve_fild01 ve_fild02 ve_fild03 ve_fild04 ve_fild07"),
        ("莫斯科地區", "mosk_fild02"),
        ("礦村魔怒克地區", "man_fild01 man_fild02 man_fild03"),
        ("守護精靈前線陣地史波浪壯麗地區", "spl_fild01 spl_fild02 spl_fild03"),
        ("德瓦他地區", "dew_fild01"),
        ("馬來港地區", "ma_fild01 ma_fild02"),
        ("守護精靈首都埃克拉珠地區", "ecl_fild01"),
        ("特別警戒區歐斯", "sp_os"),
        ("優配擂斯東邊廢墟", "ver_eju ver_tunn verus01 verus02 verus03 un_bunker"),
        ("失落的山谷飼養場", "ba_lost"),
        ("霸肋門德大宅庭院", "ba_maison"),
        ("彩虹橋", "bif_fild01 bif_fild02"),
        ("卡米達山麓", "dic_fild01 dic_fild02"),
        ("薑餅城原野", "xmas_fild01"),
        (
            "妙勒妙勒尼山脈",
            "mjolnir_01 mjolnir_02 mjolnir_03 mjolnir_04 mjolnir_05 mjolnir_06 mjolnir_07 mjolnir_08 "
            "mjolnir_09 mjolnir_10 mjolnir_11 mjolnir_12",
        ),
        ("契瓦瓦沙漠", "rockrdg1 rockrdg2"),
    ),
    "迷宮": (
        ("無名島", "nameless_n abbey01 abbey02 abbey03"),
        ("毀葛深淵湖水 地下洞穴", "abyss_01 abyss_02 abyss_03"),
        ("艾爾帕蘭鐘塔（alde_dun）", "alde_dun01 alde_dun02 alde_dun03 alde_dun04"),
        ("天津町", "ama_dun01 ama_dun02 ama_dun03"),
        ("夢羅克螞蟻地獄密穴", "anthell01 anthell02"),
        ("哎喲泰雅 古神殿", "ayo_dun01 ayo_dun02"),
        ("塔耳塔羅斯儲藏室", "ba_2whs01 ba_2whs02"),
        ("冥想大浴池", "ba_bath"),
        ("圖書館記憶迴廊", "ba_lib"),
        ("第一魔力發電廠", "ba_pw01 ba_pw02 ba_pw03"),
        ("克魔島", "beach_dun beach_dun2 beach_dun3"),
        ("艾爾帕蘭鐘塔（c_tower）", "c_tower1 c_tower2 c_tower3 c_tower4 c_tower2_ c_tower3_"),
        ("喀拉喀托火山島", "dew_dun01 dew_dun02"),
        ("卡米達隧道", "dic_dun01 dic_dun02 dic_dun03"),
        ("彩虹橋高塔", "ecl_tdun01 ecl_tdun02 ecl_tdun03"),
        ("艾音貝赫礦山", "ein_dun01 ein_dun02"),
        ("吉芬地下密穴", "gef_dun00 gef_dun01 gef_dun02 gef_dun03"),
        ("葛帔尼亞", "gefenia01 gefenia02 gefenia03 gefenia04"),
        (
            "克雷斯特漢姆古城",
            "glast_01 gl_cas01 gl_cas02 gl_church gl_chyard gl_dun01 gl_dun02 gl_in01 gl_knt01 gl_knt02 "
            "gl_prison gl_prison1 gl_sew01 gl_sew02 gl_sew03 gl_sew04 gl_step gl_cas02_ gl_chyard_",
        ),
        ("崑崙", "gon_dun01 gon_dun02 gon_dun03"),
        ("拉赫冰穴", "ice_dun01 ice_dun02 ice_dun03"),
        ("夢羅克人面獅身像", "in_sphinx1 in_sphinx2 in_sphinx3 in_sphinx4 in_sphinx5"),
        ("依斯魯得島 海盜地洞密穴", "iz_dun00 iz_dun01 iz_dun02 iz_dun03 iz_dun04 iz_dun05"),
        ("優配擂斯", "juperos_01 juperos_02 jupe_core"),
        ("機械娃娃工廠", "kh_dun01 kh_dun02"),
        ("活體實驗研究所", "lhz_dun01 lhz_dun02 lhz_dun03 lhz_dun04"),
        ("戰死者之墓", "lhz_dun_n"),
        ("龍之城", "lou_dun01 lou_dun02 lou_dun03"),
        ("噩夢醫院", "ma_dun01"),
        ("朱諾 諾可羅德", "mag_dun01 mag_dun02"),
        ("星光珊瑚地區", "mal_dun01"),
        ("妙勒尼廢礦", "mjo_dun01 mjo_dun02 mjo_dun03"),
        ("夢羅克金字塔", "moc_pryd01 moc_pryd02 moc_pryd03 moc_pryd04 moc_pryd05 moc_pryd06 moc_prydn1 moc_prydn2"),
        ("莫斯科森林", "mosk_dun01 mosk_dun02 mosk_dun03"),
        ("史波浪壯麗粗暴者的傷口", "nyd_dun01"),
        ("毀葛奧丁神殿", "odin_tem01 odin_tem02 odin_tem03"),
        ("吉芬獸人地下洞穴", "orcsdun01 orcsdun02"),
        ("斐揚洞穴", "pay_dun00 pay_dun01 pay_dun02 pay_dun03 pay_dun04 pay_d03_i"),
        ("普隆德拉迷宮森林", "prt_maze01 prt_maze02 prt_maze03"),
        ("普隆德拉地下監獄", "prt_prison"),
        ("被入侵的普隆德拉", "prt_q"),
        ("普隆德拉地下水道", "prt_sewb1 prt_sewb2 prt_sewb3 prt_sewb4"),
        ("拉赫神殿聖域", "ra_san01 ra_san02 ra_san03 ra_san04 ra_san05"),
        ("洛克理奇岩嶺礦山", "rockmi1 rockmi2 harboro2"),
        ("實驗體廢棄場魯杜斯", "sp_rudus sp_rudus2 sp_rudus3"),
        (
            "達納托斯塔台",
            "tha_t01 tha_t02 tha_t03 tha_t04 tha_t05 tha_t06 tha_t07 tha_t08 tha_t09 tha_t10 tha_t11 tha_t12",
        ),
        ("菲音斯 托爾火山洞穴", "thor_v01 thor_v02 thor_v03"),
        ("艾爾貝塔沈船", "treasure01 treasure02 treasure_n1 treasure_n2"),
        ("烏龜島", "tur_dun01 tur_dun02 tur_dun03 tur_dun04 tur_dun05"),
        ("薑餅城玩具", "xmas_dun01 xmas_dun02"),
        ("禾貝勒開米勒之泉(天地樹葉樹幹)", "yggdrasil01"),
    ),
}
