"""Made by tools/datagen/build_agent_arrows.py from the recipes, the item database and presets/maps.json. Not to be
changed by hand."""

from __future__ import annotations

from collections.abc import Mapping
from typing import NamedTuple


class Arrow(NamedTuple):
    element: str
    attack: int
    # What a shop asks for one. 0: none has it.
    price: int


ARROWS: Mapping[int, Arrow] = {
    1750: Arrow("Neutral", 25, 1),
    1751: Arrow("Holy", 30, 5),
    1752: Arrow("Fire", 30, 5),
    1753: Arrow("Neutral", 40, 0),
    1754: Arrow("Water", 30, 5),
    1755: Arrow("Wind", 30, 5),
    1756: Arrow("Earth", 30, 5),
    1757: Arrow("Ghost", 30, 5),
    1762: Arrow("Poison", 30, 5),
    1765: Arrow("Neutral", 50, 0),
    1767: Arrow("Dark", 30, 5),
    1770: Arrow("Neutral", 30, 3),
    1772: Arrow("Holy", 50, 0),
}
# Of one piece of the loot: which arrows, and how many of each.
CRAFTS: Mapping[int, tuple[tuple[int, int], ...]] = {
    713: ((1770, 2),),
    714: ((1757, 600), (1765, 600)),
    715: ((1756, 30),),
    716: ((1762, 10),),
    717: ((1754, 30),),
    756: ((1765, 50),),
    757: ((1753, 200),),
    902: ((1750, 7),),
    904: ((1762, 3),),
    909: ((1750, 4),),
    910: ((1770, 12),),
    911: ((1753, 8),),
    912: ((1751, 50),),
    913: ((1767, 1),),
    920: ((1770, 15),),
    922: ((1770, 30), (1753, 5), (1756, 10)),
    923: ((1767, 20),),
    939: ((1762, 1),),
    947: ((1770, 35),),
    952: ((1750, 50),),
    956: ((1754, 150), (1770, 80)),
    957: ((1767, 1), (1762, 1)),
    958: ((1767, 5),),
    968: ((1765, 1),),
    969: ((1765, 50),),
    984: ((1765, 250),),
    985: ((1753, 1000),),
    990: ((1752, 600),),
    991: ((1754, 150),),
    992: ((1755, 150),),
    993: ((1756, 150),),
    994: ((1752, 1800),),
    995: ((1754, 450),),
    996: ((1755, 450),),
    997: ((1756, 450),),
    998: ((1770, 100),),
    999: ((1753, 100),),
    1002: ((1770, 50),),
    1003: ((1767, 8),),
    1010: ((1770, 50),),
    1011: ((1770, 200), (1751, 40)),
    1018: ((1770, 50), (1756, 60)),
    1019: ((1750, 40),),
    1021: ((1767, 2), (1770, 40)),
    1027: ((1750, 70), (1756, 30)),
    1035: ((1770, 50), (1765, 1)),
    1038: ((1770, 50),),
    1041: ((1770, 80),),
    1043: ((1753, 10),),
    1044: ((1762, 5),),
    1053: ((1754, 300), (1753, 20)),
    1063: ((1751, 40),),
    1064: ((1770, 100), (1753, 50)),
    1066: ((1750, 20),),
    1067: ((1750, 20),),
    1068: ((1750, 20),),
    1095: ((1750, 100),),
    1098: ((1753, 50),),
    7002: ((1762, 5), (1753, 30)),
    7010: ((1753, 250),),
    7019: ((1767, 1000),),
    7022: ((1765, 1000),),
    7023: ((1767, 200),),
    7026: ((1765, 50),),
    7027: ((1767, 100),),
    7035: ((1752, 3000),),
    7036: ((1754, 300),),
    7066: ((1754, 100),),
    7067: ((1756, 50),),
    7068: ((1752, 250),),
    7069: ((1753, 150),),
    7097: ((1752, 150),),
    7098: ((1752, 100),),
    7108: ((1757, 300), (1765, 100), (1753, 100)),
    7109: ((1765, 100),),
    7120: ((1753, 100),),
    7123: ((1753, 10),),
    7150: ((1750, 100),),
    7210: ((1767, 150),),
    7221: ((1767, 50), (1753, 50)),
    7263: ((1755, 200),),
    7315: ((1767, 50),),
    7318: ((1762, 100), (1753, 50)),
    7319: ((1762, 100), (1753, 100)),
    7323: ((1753, 50),),
    7340: ((1767, 50),),
    7435: ((1772, 300), (1751, 200)),
    7445: ((1756, 100),),
    7446: ((1755, 50), (1754, 50)),
    7447: ((1752, 100),),
    7448: ((1757, 50), (1751, 50)),
    7450: ((1767, 200), (1757, 500), (1765, 100)),
    7451: ((1752, 300),),
    7510: ((1772, 600), (1757, 600)),
    7511: ((1767, 300),),
    7561: ((1754, 50),),
    7562: ((1754, 150),),
    7566: ((1767, 100),),
    7752: ((1767, 50),),
    7753: ((1770, 10), (1762, 50)),
}
# To an arrow of the shops those of the same element that hit harder and that no shop has.
BETTER: Mapping[int, tuple[int, ...]] = {
    1750: (1765, 1753),
    1751: (1772,),
    1770: (1765, 1753),
}
# To a hunting map the arrow of the shops that kills fastest what lives there.
_ON = {
    1751: """
abbey01 abbey02 abbey03 alde_dun04 ama_dun01 ayo_dun02 ba_2whs01 einbech gef_d01_i gef_dun01 gef_dun02 gef_dun03
gl_cas01_ gl_cas02 gl_church gl_chyard gl_chyard_ gl_in01 gl_knt01 gl_knt02 gl_prison gl_prison1 gon_dun03 in_sphinx1
in_sphinx2 in_sphinx4 kh_dun01 kh_dun02 lou_dun02 ma_dun01 ma_fild01 mag_dun02 mag_dun03 moc_fild20 moc_fild21
moc_fild22 moc_pryd02 moc_pryd03 moc_pryd04 nameless_n nif_fild02 niflheim odin_tem01 odin_tem02 odin_tem03 orcsdun01
orcsdun02 pay_d03_i pay_dun01 pay_dun02 pay_dun04 prt_q prt_sewb1 prt_sewb2 prt_sewb3 prt_sewb4 ra_san01 ra_san02
ra_san03 ra_san05 tha_t03 tha_t05 tha_t06 tha_t07 tha_t08 tha_t10 tha_t12 treasure_n2
""",
    1752: """
alde_dun01 alde_dun03 ama_dun03 ant_d02_i anthell01 anthell02 ayo_dun01 ayo_fild01 ayo_fild02 ba_lib ba_maison ba_pw02
ba_pw03 beach_dun c_tower4 cmd_fild01 cmd_fild08 dew_dun01 dew_fild01 dic_dun01 dic_dun02 dic_dun03 ecl_tdun03 ein_dun01
ein_dun02 ein_dun03 ein_fild03 ein_fild04 ein_fild05 ein_fild06 ein_fild07 ein_fild08 ein_fild09 gef_fild03 gef_fild04
gef_fild06 gef_fild10 gl_dun01 gl_sew03 gon_fild01 harboro2 hu_fild01 hu_fild02 hu_fild04 lhz_fild02 lou_fild01
ma_fild02 man_fild01 man_fild02 man_fild03 mjo_dun01 mjo_dun02 mjo_dun03 mjolnir_03 mjolnir_04 mjolnir_05 mjolnir_06
mjolnir_07 mjolnir_08 mjolnir_10 mjolnir_11 moc_fild03 moc_fild16 moc_pryd01 moc_pryd06 moc_prydn2 mosk_dun01 mosk_dun02
mosk_fild02 nif_fild01 nyd_dun01 pay_dun00 prt_fild03 prt_fild07 prt_maze01 prt_maze02 prt_maze03 sp_os sp_rudus
sp_rudus2 sp_rudus3 spl_fild01 spl_fild02 tha_t01 tur_d03_i ve_fild01 ve_fild02 ve_fild04 ve_fild07 yuno_fild01
yuno_fild06 yuno_fild12
""",
    1754: """
abyss_01 ama_dun02 cmd_fild06 dew_dun02 gef_fild02 gef_fild11 in_sphinx3 in_sphinx5 lhz_dun02 lou_dun01 mag_dun01
mjolnir_02 moc_pryd05 moc_prydn1 prt_fild10 ra_fild06 rockmi1 rockrdg2 tha_t04 thor_v01 thor_v03 um_fild02 yuno_fild08
yuno_fild11
""",
    1755: """
ama_fild01 ba_bath beach_dun3 cmd_fild04 dic_fild01 dic_fild02 gef_fild01 ice_d03_i ice_dun01 ice_dun02 ice_dun03
iz_d04_i iz_dun00 iz_dun01 iz_dun02 iz_dun03 iz_dun04 iz_dun05 mal_dun01 mosk_dun03 pay_dun03 pay_fild04 tha_t02
treasure01 treasure02 treasure_n1 xmas_dun01 xmas_fild01
""",
    1756: """
ba_2whs02 c_tower1 ecl_fild01 ecl_tdun01 ecl_tdun02 gef_dun00 gl_cas01 gl_cas02_ gl_sew02 gl_step glast_01 lhz_dun03
lhz_dun04 lhz_fild03 lou_dun03 moc_fild13 prt_fild02 prt_fild05 prt_fild11 ra_fild03 ra_fild04 ra_fild05 ra_fild08
ra_fild12 un_bunker verus01 verus03
""",
    1757: """
ba_pw01 lhz_dun01
""",
    1762: """
abyss_02 alde_dun02 amicitia1 amicitia2 beach_dun2 bif_fild01 bif_fild02 c_tower2 c_tower2_ cmd_fild02 cmd_fild03
cmd_fild07 cmd_fild09 com_d02_i gef_fild00 gef_fild05 gef_fild07 gef_fild08 gef_fild09 gl_dun02 gl_sew01 gl_sew04
gon_dun01 gon_dun02 hu_fild06 iz_d05_i jawaii jupe_core juperos_01 juperos_02 lhz_fild01 mjolnir_01 mjolnir_09
mjolnir_12 moc_fild01 moc_fild02 moc_fild07 moc_fild11 moc_fild12 moc_fild17 moc_fild18 pay_fild01 pay_fild02 pay_fild03
pay_fild06 pay_fild07 pay_fild08 pay_fild09 pay_fild10 prt_fild00 prt_fild01 prt_fild04 prt_fild06 prt_fild08 prt_fild09
prt_prison ra_fild01 rockrdg1 thor_v02 tur_d04_i tur_dun01 tur_dun02 tur_dun03 tur_dun04 tur_dun05 um_fild01 um_fild03
um_fild04 ve_fild03 yuno_fild02 yuno_fild03 yuno_fild04 yuno_fild07 yuno_fild09
""",
    1767: """
abyss_03 spl_fild03 tha_t09 tha_t11 xmas_dun02
""",
    1770: """
ba_lost c_tower3 c_tower3_ ein_d02_i gefenia01 gefenia02 gefenia03 gefenia04 hu_fild05 ra_san04 ver_eju ver_tunn verus02
""",
}
BEST: Mapping[str, int] = {place: arrow for arrow, on in _ON.items() for place in on.split()}
# Where one without an element is not worth shooting, whatever else speaks for it.
GHOSTS = frozenset(
    """
ecl_tdun01 ecl_tdun02 ecl_tdun03 ein_dun03 odin_tem01 odin_tem02 odin_tem03 tha_t12
""".split()
)
# To a bow the arrow that belongs to it, and by how many per cent the two hit harder from afar.
PAIRS: Mapping[int, tuple[int, int]] = {
    1718: (1774, 50),
    1726: (1774, 50),
    1746: (1773, 50),
    18174: (1774, 50),
}
# Of those arrows: who alone has them, as in the settings (map, cell, entry of his menu), the price of one,
# and its weight in tenths.
FAR: Mapping[int, tuple[str, int, int]] = {
    1773: ("mora 106 117 2", 5, 1),
    1774: ("mora 106 117 2", 5, 1),
}
