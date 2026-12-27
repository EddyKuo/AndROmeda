"""Maps from where no way that is free leads to Prontera. Made by tools/datagen/build_agent_routes.py."""

ONE_WAY = frozenset(
    """
    06guild_01 06guild_02 06guild_03 06guild_04 06guild_05 06guild_06 06guild_07 06guild_08 06guild_r 1@20cn1
    1@20cn2 1@bamn 1@exse 1@gat 1@iwp 1@mdtem 1@nyr 1@os_a 1@pop2 1@pop3 1@sara 1@slug 1@twsd 1@vrclo 1@vrev
    1@vrgen 1@vrhha 1@vrpo 2@nyr 2@vrclo NULL abyss_01 abyss_02 abyss_03 abyss_03_a abyss_03_b abyss_04
    abyss_04a abyss_04b air_if airplane airplane_01 alb2trea ama_dun01 ama_dun02 ama_dun03 ama_fild01 ama_in01
    ama_in02 ama_test amatsu amic1_A amic1_B amic2_A amic2_B ant_d02_i anthell01 anthell02 arug_que01 ayo_dun01
    ayo_dun02 ayo_fild01 ayo_fild02 ayo_in01 ayo_in02 ayothaya ba_chess ba_go beach_dun beach_dun2 beach_dun3
    bif_fild01 bif_fild02 bl_depth1 bl_depth2 bra_dun01 bra_dun02 bra_fild01 bra_in01 brasilis c_tower2_
    c_tower3_ cmd_bhole cmd_fild01 cmd_fild02 cmd_fild03 cmd_fild04 cmd_fild05 cmd_fild06 cmd_fild07 cmd_fild08
    cmd_fild09 cmd_in01 cmd_in02 com_d02_i comodo conch_in d_mond01 d_mond02 d_mond03 dali dali02 dew_dun01
    dew_dun02 dew_fild01 dew_in01 dewata dic_dun01 dic_dun02 dic_dun03 dic_fild01 dic_fild02 dic_in01 dicastes01
    dicastes02 e_tower ecl_fild01 ecl_hub01 ecl_in01 ecl_in02 ecl_in03 ecl_tdun01 ecl_tdun02 ecl_tdun03
    ecl_tdun04 eclage ecltd02_a ecltd02_b ecltd03_a ecltd03_b ein_d02_i ein_fild02 evt_mobroom for_dun01
    for_dun02 gef_d01_i gef_fild12 gef_fild14 gefenia01 gefenia02 gefenia03 gefenia04 gl_c01_a gl_c01_b
    gl_cas01_ gl_cas02_ gl_ch_a gl_ch_b gl_chy_a gl_chy_b gl_chyard_ gon_dun01 gon_dun02 gon_dun03 gon_fild01
    gon_in gonryun gw_fild01 gw_fild02 har_in01 harboro1 harboro2 hero_dun1 hero_ent1 hero_ent2 hero_ent3
    hero_in1 hero_in2 hero_in3 hero_in4 hero_lb hero_out1 hero_out2 hero_out3 hero_out4 hero_tra herosria
    httyd_01 httyd_02 hu_fild03 hu_fild07 icas_in icas_in2 ice_d03_i icecastle in_moc_16 in_rogue in_sphinx1
    in_sphinx2 in_sphinx3 in_sphinx4 in_sphinx5 itemmall iz_d04_i iz_d05_i iz_du05_a iz_du05_b iz_dun00 iz_dun01
    iz_dun02 iz_dun03 iz_dun04 iz_dun05 izlu2dun jalbe_in jawaii jawaii_in job3_rune01 job4_bio job4_mag
    job4_tro job_duncer jor_ab01 jor_ab02 jor_albe jor_back1 jor_back2 jor_back3 jor_back4 jor_back5 jor_back6
    jor_base jor_crk jor_crk_p jor_dun01 jor_dun02 jor_dun03 jor_maze jor_mbase jor_nest jor_que jor_raise1
    jor_raise2 jor_root1 jor_root2 jor_root3 jor_safty1 jor_safty2 jor_sanct jor_sklf1 jor_sklf2 jor_tail
    jor_tmple1 jor_tmple2 jor_twice jor_twig jupe_area1 jupe_area2 jupe_core jupe_core2 jupe_ele jupe_ele_r
    jupe_gate lasa_d02_a lasa_d02_b lasa_d03_a lasa_d03_b lasa_dun01 lasa_dun02 lasa_dun03 lasa_dun_q
    lasa_fild01 lasa_fild02 lasa_in01 lasa_sea lasagna lhz_d_n2 lhz_dun_n lou_dun01 lou_dun02 lou_dun03
    lou_fild01 lou_in01 lou_in02 louyang ma_dun01 ma_fild01 ma_fild02 ma_in01 ma_scene01 mag_d01_a mag_d01_b
    mag_d02_a mag_d02_b mag_d03_a mag_d03_b mal_dun01 mal_in01 mal_in02 malangdo malaya man_fild01 man_fild02
    man_fild03 man_in01 manuk mbase_in mid_camp mid_campin moc_akhet moc_castle moc_fild04 moc_fild05 moc_fild06
    moc_fild07 moc_fild08 moc_fild09 moc_fild10 moc_fild11 moc_fild12 moc_fild14 moc_fild15 moc_fild16
    moc_fild17 moc_fild18 moc_fild19 moc_fild20 moc_fild21 moc_fild22 moc_fild22b moc_para01 moc_pryd01
    moc_pryd02 moc_pryd03 moc_pryd04 moc_pryd05 moc_pryd06 moc_prydb1 moc_prydn1 moc_prydn2 moc_ruins mora
    moro_cav moro_vol morocc morocc_in moscovia mosk_dun01 mosk_dun02 mosk_dun03 mosk_fild01 mosk_fild02 mosk_in
    nguild_gef nguild_prt nif_dun01 nif_dun02 nif_fild01 nif_fild02 nif_fild03 nif_in nifd01_A nifd01_B nifd02_A
    nifd02_B niflheim nyd_dun01 nyd_dun02 odin_p_a odin_p_b odin_past odin_tem01 odin_tem02 odin_tem03 orcsd01a
    orcsd01b ordeal_3-1 ordeal_3-2 ordeal_3-3 ordeal_3-4 oz_dun01 oz_dun02 paramk pay_d03_i pay_fild05
    pay_fild11 poring_tw prontera1 prt_evt_in prt_f05_tw prt_lib_q prt_mk prt_q que_job01 que_moc_16 que_moon
    que_rachel que_swat ra_fild02 ra_fild07 ra_fild09 ra_san01_a ra_san01_b rockmi1 rockmi2 rockrdg1 rockrdg2
    slabw01 sp_rud4_A sp_rud4_B sp_rudus2 sp_rudus3 sp_rudus4 spl_fild01 spl_fild02 spl_fild03 spl_in01 spl_in02
    splendide t_garden thana_boss thor_camp tra_fild treasure01 treasure02 treasure_n1 treasure_n2 tur_d03_i
    tur_d03ia tur_d03ib tur_d04_i tur_d04ia tur_d04ib tur_dun01 tur_dun02 tur_dun03 tur_dun04 tur_dun05
    tur_dun06 um_fild01 um_fild02 um_fild03 um_fild04 um_in umbala ve_fild03_a ve_fild03_b ve_fild07_a
    ve_fild07_b verus01_a verus01_b verus02_a verus02_b verus03_a verus03_b vr_bob wolfvill x_prt_evt
    yggdrasil01 yuno_fild05 yuno_fild10
    """.split()
)
# From these one can walk to where the money for the way home is earned (ro_agent/routes: castaway).
NEAR_MOROCC = frozenset(
    """
    ant_d02_i anthell01 anthell02 beach_dun beach_dun2 beach_dun3 cmd_bhole cmd_fild01 cmd_fild02 cmd_fild03
    cmd_fild04 cmd_fild06 cmd_fild07 cmd_fild08 cmd_fild09 cmd_in01 cmd_in02 com_d02_i comodo in_moc_16 in_rogue
    in_sphinx1 in_sphinx2 in_sphinx3 in_sphinx4 in_sphinx5 job_duncer moc_akhet moc_fild07 moc_fild11 moc_fild12
    moc_fild16 moc_fild17 moc_fild18 moc_fild19 moc_pryd01 moc_pryd02 moc_pryd03 moc_pryd04 moc_pryd05
    moc_pryd06 moc_prydb1 moc_ruins morocc morocc_in que_job01 um_fild01 um_fild02 um_fild03 um_fild04 um_in
    umbala
    """.split()
)
# More than 8 portals away from Prontera: a quarter of an hour on foot, and more.
LONG_WALK = frozenset(
    """
    abbey01 abbey02 abbey03 airport alb_ship alberta_in alde_dun01 alde_dun02 alde_dun03 alde_dun04 amicitia1
    amicitia2 aru_gld ba_2whs01 ba_2whs02 ba_bath ba_in01 ba_lib ba_lost ba_maison ba_pw01 ba_pw02 ba_pw03
    bl_death bl_grass bl_ice bl_lava bl_soul bl_temple bl_venom c_tower2 c_tower3 c_tower4 cave clock_01
    ein_dun01 ein_dun02 ein_dun03 ein_fild01 ein_fild03 ein_fild04 ein_fild05 ein_fild06 ein_fild07 ein_fild08
    ein_fild09 ein_fild10 ein_in01 einbech einbroch gef_dun00 gef_dun01 gef_dun02 gef_dun03 gl_cas01 gl_cas02
    gl_church gl_chyard gl_dun01 gl_dun02 gl_in01 gl_knt01 gl_knt02 gl_prison gl_prison1 gl_sew01 gl_sew02
    gl_sew03 gl_sew04 gl_step glast_01 hu_fild01 hu_fild02 hu_fild04 hu_fild05 hu_fild06 hu_in01 hugel ice_dun01
    ice_dun02 ice_dun03 ice_dun04 job3_gen01 job3_guil01 jupe_cave juperos_01 juperos_02 kh_dun01 kh_dun02
    kh_mansion kh_rossi kh_school kh_vila lhz_airport lhz_dun01 lhz_dun02 lhz_dun03 lhz_dun04 lhz_fild01
    lhz_fild02 lhz_fild03 lhz_in01 lhz_in02 lhz_in03 lighthalzen mag_dun01 mag_dun02 mag_dun03 mjo_dun03
    mjo_wst01 nameless_i nameless_in nameless_n pay_dun02 pay_dun03 pay_dun04 pub_cat que_dan02 que_god01 que_ng
    que_thor que_thr ra_fild01 ra_fild03 ra_fild04 ra_fild05 ra_fild06 ra_fild08 ra_fild10 ra_fild11 ra_fild12
    ra_fild13 ra_in01 ra_pol01 ra_san01 ra_san02 ra_san03 ra_san04 ra_san05 ra_temin ra_temple ra_temsky rachel
    rebel_in rgsr_in sch_gld sp_cor sp_os sp_rudus tha_t01 tha_t02 tha_t03 tha_t04 tha_t05 tha_t06 tha_t07
    tha_t08 tha_t09 tha_t10 tha_t11 tha_t12 thana_step thor_v01 thor_v02 thor_v03 turbo_room un_bk_q un_bunker
    un_myst ve_fild01 ve_fild02 ve_fild03 ve_fild04 ve_fild05 ve_fild06 ve_fild07 ve_in ve_in02 veins ver_eju
    ver_tunn verus01 verus02 verus03 verus04 xmas xmas_dun01 xmas_dun02 xmas_in y_airport yuno yuno_fild02
    yuno_fild03 yuno_fild04 yuno_fild06 yuno_fild07 yuno_fild08 yuno_fild09 yuno_fild11 yuno_fild12 yuno_in01
    yuno_in02 yuno_in03 yuno_in04 yuno_pre
    """.split()
)
# Where the portals of each map lead to, whatever lies between them.
PORTALS = {
    name: tuple(to.split(","))
    for name, _, to in (
        line.partition(":")
        for line in """
    1@nyr:1@nyr,2@nyr 1@sara:1@sara 1@vrac1:1@vrac2,prt_elib 1@vrac2:1@vrac1,1@vrac2 1@vrcas:1@vrcas,prt_elib
    2@nyr:1@nyr,2@nyr abbey01:abbey01,abbey02,nameless_n abbey02:abbey01,abbey03 abbey03:abbey02
    abyss_01:abyss_02,hu_fild05 abyss_02:abyss_01,abyss_03 abyss_03:abyss_02 airplane:airplane
    airplane_01:airplane_01 airport:airport,einbroch alb2trea:treasure01 alb_ship:alb_ship,alberta
    alberta:alb_ship,alberta_in,pay_fild03 alberta_in:alberta,alberta_in alde_alche:alde_alche,aldebaran
    alde_dun01:alde_dun02,c_tower1,c_tower2 alde_dun02:alde_dun01,alde_dun02,alde_dun03,c_tower3
    alde_dun03:alde_dun02,alde_dun03,c_tower1,c_tower2,c_tower3
    alde_dun04:alde_dun02,alde_dun03,alde_dun04,c_tower2,c_tower3 alde_gld:alde_gld,aldebaran,turbo_room
    aldeba_in:aldeba_in,aldebaran aldebaran:alde_alche,alde_gld,aldeba_in,c_tower1,mjolnir_12,yuno_fild01
    ama_dun01:ama_dun02 ama_dun02:ama_dun01,ama_dun03 ama_dun03:ama_dun02 ama_fild01:ama_in01,amatsu
    ama_in01:ama_fild01,ama_in01,amatsu ama_in02:ama_in02,amatsu amatsu:ama_fild01,ama_in01,ama_in02,que_ng
    amicitia1:amicitia2,ein_fild08 amicitia2:amicitia1 ant_d02_i:anthell02 anthell01:anthell02,cmd_fild08
    anthell02:anthell01,cmd_fild08 aru_gld:ve_fild02 ayo_dun01:ayo_fild02 ayo_dun02:ayo_dun01
    ayo_fild01:ayothaya ayo_fild02:ayo_dun01 ayo_in01:ayo_in01,ayothaya ayo_in02:ayothaya
    ayothaya:ayo_fild01,ayo_in01,ayo_in02 ba_2whs01:ba_maison ba_2whs02:ba_2whs01,ba_2whs02 ba_bath:ba_in01
    ba_in01:ba_bath,ba_in01,ba_lib,ba_maison,ba_pw01,bl_death,bl_grass,bl_ice,bl_lava,bl_soul,bl_temple,bl_venom
    ba_lib:ba_in01 ba_lost:ba_maison ba_maison:ba_2whs01,ba_in01,ba_lost,ba_pw03 ba_pw01:ba_in01,ba_pw02
    ba_pw02:ba_pw01,sp_cor ba_pw03:ba_maison beach_dun:comodo beach_dun2:comodo,um_fild01
    beach_dun3:cmd_fild01,comodo bif_fild01:splendide bif_fild02:ecl_fild01 bl_death:ba_in01 bl_grass:ba_in01
    bl_ice:ba_in01 bl_lava:ba_in01 bl_soul:ba_in01 bl_temple:ba_in01 bl_venom:ba_in01 bra_dun01:bra_dun02
    bra_dun02:bra_dun01 bra_fild01:brasilis bra_in01:bra_in01,brasilis brasilis:bra_fild01,bra_in01
    c_tower1:alde_dun01,aldebaran,c_tower2 c_tower2:alde_dun03,c_tower1,c_tower2,c_tower3
    c_tower3:alde_dun01,alde_dun02,alde_dun03,c_tower1,c_tower2,c_tower3
    c_tower4:alde_dun01,alde_dun02,alde_dun03,alde_dun04,c_tower2,c_tower3,c_tower4 cave:cave,ein_fild01
    clock_01:c_tower1 cmd_bhole:comodo cmd_fild01:beach_dun3,cmd_fild02,cmd_fild03,um_fild03
    cmd_fild02:cmd_fild01,cmd_fild04 cmd_fild03:cmd_fild01,cmd_fild04
    cmd_fild04:cmd_fild02,cmd_fild03,cmd_fild06,in_rogue cmd_fild06:cmd_fild04,cmd_fild07,cmd_fild08
    cmd_fild07:cmd_fild06,cmd_fild09,in_rogue cmd_fild08:anthell01,anthell02,cmd_fild06,cmd_fild09,moc_fild12
    cmd_fild09:cmd_fild07,cmd_fild08,in_rogue,moc_fild18 cmd_in01:comodo cmd_in02:cmd_in02,comodo
    com_d02_i:beach_dun2 comodo:beach_dun,beach_dun2,beach_dun3,cmd_in01,cmd_in02 conch_in:conch_in,lasagna
    dali:bif_fild01,dali02,dic_fild02,mid_camp,moc_fild22b dali02:dali dew_dun02:dew_fild01
    dew_fild01:dew_dun02,dew_in01,dewata dew_in01:dew_fild01 dewata:dew_fild01 dic_dun01:dic_dun01,dic_fild01
    dic_dun02:dic_dun01 dic_dun03:dic_dun01 dic_fild01:dic_dun01,dic_fild02 dic_fild02:dic_fild01
    dic_in01:dic_in01,dicastes01,dicastes02 dicastes01:dic_fild01,dic_in01,dicastes02
    dicastes02:dic_in01,dicastes01 ecl_fild01:bif_fild02,ecl_tdun01,ecl_tdun04,eclage
    ecl_hub01:ecl_hub01,ecl_in01,ecl_in02,ecl_in03 ecl_in01:ecl_hub01,eclage ecl_in02:ecl_hub01,ecl_in02
    ecl_in03:ecl_hub01 ecl_tdun01:ecl_fild01,ecl_tdun02 ecl_tdun02:ecl_tdun01,ecl_tdun03
    ecl_tdun03:ecl_tdun02,ecl_tdun04 ecl_tdun04:ecl_fild01,ecl_tdun03 eclage:ecl_fild01,ecl_in01
    ein_dun01:ein_dun02,einbech ein_dun02:ein_dun01,ein_dun02,ein_dun03 ein_dun03:ein_dun02
    ein_fild01:cave,ein_fild05 ein_fild03:ein_fild04,lhz_fild02,sp_os ein_fild04:ein_fild03,ein_fild05,einbroch
    ein_fild05:ein_fild01,ein_fild04,ein_fild06 ein_fild06:ein_fild05,ein_fild07,yuno_fild04,yuno_fild07
    ein_fild07:ein_fild06,ein_fild10,yuno_fild11 ein_fild08:ein_fild09,einbroch,lhz_fild03,mjo_wst01
    ein_fild09:ein_fild08,ein_fild10,einbech ein_fild10:ein_fild07,ein_fild09 ein_in01:ein_in01,einbech,einbroch
    einbech:ein_dun01,ein_fild09,ein_in01,rebel_in
    einbroch:airplane,airport,ein_fild04,ein_fild08,ein_in01,einbroch,pub_cat,que_ng
    gef_dun00:gef_dun01,gef_tower gef_dun01:gef_dun00,gef_dun02 gef_dun02:gef_dun01 gef_dun03:gef_dun02
    gef_fild00:geffen,mjolnir_06,prt_fild00 gef_fild01:gef_fild03,gef_fild09,prt_fild04
    gef_fild02:gef_fild03,prt_fild07,prt_fild10 gef_fild03:gef_fild01,gef_fild02,gef_fild10,prt_fild11
    gef_fild04:gef_fild05,geffen,mjolnir_01,mjolnir_06 gef_fild05:gef_fild04,gef_fild06,gef_fild07
    gef_fild06:gef_fild05,gef_fild08,glast_01 gef_fild07:gef_fild05,gef_fild08,gef_fild13,geffen
    gef_fild08:gef_fild06,gef_fild07 gef_fild09:gef_fild01,gef_fild10,gef_fild13
    gef_fild10:gef_fild03,gef_fild09,gef_fild11,in_orcs01 gef_fild11:gef_fild10,prt_fild11
    gef_fild13:gef_fild07,gef_fild09 gef_tower:gef_dun00,gef_tower,geffen gefenia01:gefenia02,gefenia04
    gefenia02:gefenia01,gefenia03 gefenia03:gefenia02,gefenia04 gefenia04:gefenia01,gefenia03
    geffen:gef_fild00,gef_fild04,gef_fild07,gef_tower,gefenia01,gefenia02,gefenia03,gefenia04,geffen_in
    geffen_in:geffen,geffen_in gl_cas01:gl_cas01,gl_cas02,gl_prison,glast_01 gl_cas02:gl_cas01,glast_01
    gl_church:gl_chyard,glast_01 gl_chyard:gl_church,gl_sew02 gl_dun01:gl_dun02,gl_sew04 gl_dun02:gl_dun01
    gl_in01:glast_01 gl_knt01:gl_knt01,gl_knt02,gl_sew02,glast_01 gl_knt02:gl_knt01
    gl_prison:gl_cas01,gl_prison1 gl_prison1:gl_prison,gl_sew01 gl_sew01:gl_prison1,gl_sew02
    gl_sew02:gl_chyard,gl_knt01,gl_prison1,gl_sew01,gl_sew03,gl_step gl_sew03:gl_sew02,gl_sew04
    gl_sew04:gl_dun01,gl_sew03 gl_step:gl_sew02,glast_01
    glast_01:gef_fild06,gl_cas01,gl_cas02,gl_church,gl_in01,gl_knt01,gl_step gon_dun01:gon_dun02,gonryun
    gon_dun02:gon_dun01,gon_dun02,gon_dun03 gon_dun03:gon_dun02 gon_fild01:gonryun gon_in:gon_in,gonryun
    gonryun:gon_dun01,gon_fild01,gon_in grademk:prontera gw_fild01:gw_fild02 gw_fild02:gw_fild01
    har_in01:har_in01,harboro1 harboro1:har_in01,rockrdg1 harboro2:harboro1 hero_ent3:hero_ent2 hero_tra:hero_lb
    herosria:hero_ent3 hu_fild01:hu_fild02,yuno_fild06 hu_fild02:hu_fild01,hu_fild04
    hu_fild04:hu_fild02,hu_fild05,yuno_fild02,yuno_fild06 hu_fild05:abyss_01,hu_fild04,hu_fild06
    hu_fild06:hu_fild05,hugel hu_in01:hu_in01,hugel hugel:hu_fild06,hu_in01 icas_in:icas_in,icecastle
    icas_in2:icas_in2,icecastle ice_dun01:ice_dun02,ra_fild01 ice_dun02:ice_dun01,ice_dun03
    ice_dun03:ice_dun02,ice_dun04 ice_dun04:ice_dun03 icecastle:icas_in,icas_in2,jor_back1
    in_moc_16:in_moc_16,moc_fild16 in_orcs01:gef_fild10,orcsdun01,orcsdun02
    in_rogue:cmd_fild04,cmd_fild07,cmd_fild09,in_rogue in_sphinx1:in_sphinx2,moc_fild19
    in_sphinx2:in_sphinx1,in_sphinx3 in_sphinx3:in_sphinx2,in_sphinx3,in_sphinx4
    in_sphinx4:in_sphinx3,in_sphinx5 in_sphinx5:in_sphinx4,in_sphinx5 int_land:izlude iz_ac01:iz_ac02,izlude
    iz_ac02:iz_ac01,iz_ac02 iz_dun00:iz_dun01,izlu2dun iz_dun01:iz_dun00,iz_dun02 iz_dun02:iz_dun01,iz_dun03
    iz_dun03:iz_dun02,iz_dun04 iz_dun04:iz_dun03 iz_int:int_land,iz_int izlu2dun:iz_dun00
    izlude:iz_ac01,izlude_in,prt_fild08 izlude_in:izlude,izlude_in jalbe_in:jalbe_in,jor_albe jawaii:jawaii_in
    jawaii_in:jawaii,jawaii_in job3_gen01:job3_gen01,lighthalzen job3_guil01:job3_guil01,veins job_duncer:comodo
    jor_ab01:jor_ab02,jor_back2 jor_ab02:jor_ab01 jor_albe:jalbe_in jor_back1:icecastle,jor_back2,jor_tail
    jor_back2:jor_ab01,jor_back1,jor_back3 jor_back3:jor_back2,jor_back4,jor_dun01 jor_back4:jor_back3,jor_back5
    jor_back5:jor_back4,jor_back6 jor_back6:jor_back5,jor_root3 jor_base:jor_raise1
    jor_dun01:jor_back3,jor_dun02,jor_que jor_dun02:jor_dun01,jor_nest jor_dun03:jor_nest
    jor_maze:jor_maze,jor_sanct,jor_twice jor_mbase:mbase_in jor_nest:jor_dun02,jor_root1
    jor_raise1:jor_base,jor_raise2,jor_sklf1,jor_tmple1 jor_raise2:jor_raise1 jor_root1:jor_nest,jor_root2
    jor_root2:jor_root1,jor_safty2,jor_sanct jor_root3:jor_back6 jor_safty2:jor_maze,jor_root1,jor_root2
    jor_sanct:jor_maze,jor_root2 jor_sklf1:jor_raise1,jor_sklf2 jor_sklf2:jor_sklf1 jor_tail:jor_back1
    jor_tmple1:jor_raise1,jor_tmple2 jor_tmple2:jor_tmple1 jor_twice:jor_maze jor_twig:jor_twice
    jupe_area1:jupe_gate jupe_area2:jupe_gate jupe_cave:juperos_01,yuno_fild07 jupe_ele:jupe_core
    jupe_gate:jupe_area1,jupe_area2,jupe_ele_r juperos_01:jupe_cave,ver_eju juperos_02:juperos_01
    kh_dun01:kh_dun01,yuno_fild08 kh_dun02:kh_dun01 kh_mansion:kh_mansion,lighthalzen kh_rossi:kh_rossi,yuno
    kh_school:kh_school,yuno_fild08 kh_vila:kh_vila,yuno_fild02 lasa_dun01:lasa_dun02,lasa_fild02
    lasa_dun02:lasa_dun01,lasa_dun03 lasa_dun03:lasa_dun02 lasa_dun_q:lasa_dun01 lasa_fild01:lasagna
    lasa_fild02:lasa_dun01,lasagna lasa_in01:lasagna lasagna:lasa_fild01,lasa_fild02,lasa_in01
    lhz_airport:lhz_airport,lighthalzen lhz_dun01:lhz_dun02,lhz_in01 lhz_dun02:lhz_dun01,lhz_dun02,lhz_dun03
    lhz_dun03:lhz_dun02,lhz_dun04 lhz_dun04:lhz_dun03 lhz_fild01:lhz_fild02,lighthalzen,ra_fild06
    lhz_fild02:ein_fild03,lhz_fild01,lhz_fild03 lhz_fild03:ein_fild08,lhz_fild02 lhz_in01:lhz_in01,lighthalzen
    lhz_in02:lhz_in02,lighthalzen lhz_in03:lhz_in03,lighthalzen
    lighthalzen:airplane,job3_gen01,kh_mansion,lhz_airport,lhz_fild01,lhz_in01,lhz_in02,lhz_in03,rgsr_in,s_atelier
    lou_dun01:lou_dun02,louyang lou_dun02:lou_dun01,lou_dun03 lou_dun03:lou_dun02 lou_fild01:louyang
    lou_in01:lou_in01,louyang lou_in02:lou_in02,louyang louyang:lou_dun01,lou_fild01,lou_in01,lou_in02
    ma_fild01:ma_fild02,ma_in01,ma_scene01,malaya ma_fild02:ma_fild01 ma_in01:ma_fild01,malaya
    ma_scene01:ma_fild01 mag_dun01:mag_dun02,yuno_fild03 mag_dun02:mag_dun01,mag_dun03 mag_dun03:mag_dun02
    mal_dun01:malangdo mal_in01:mal_in01,malangdo mal_in02:mal_in02,malangdo
    malangdo:mal_dun01,mal_in01,mal_in02 malaya:ma_fild01,ma_in01 man_fild01:man_fild02,man_fild03,mid_camp
    man_fild02:man_fild01,manuk man_fild03:man_fild01 man_in01:man_in01,manuk manuk:man_fild02,man_in01
    mbase_in:jor_mbase,mbase_in mid_camp:mid_campin mid_campin:mid_camp,mid_campin
    mjo_dun01:mjo_dun02,mjolnir_02 mjo_dun02:mjo_dun01,mjo_dun03 mjo_dun03:mjo_dun02 mjo_wst01:ein_fild08
    mjolnir_01:gef_fild04,mjolnir_02 mjolnir_02:mjo_dun01,mjolnir_01,mjolnir_03,mjolnir_06
    mjolnir_03:mjolnir_02,mjolnir_04,mjolnir_07 mjolnir_04:mjolnir_03,mjolnir_05,mjolnir_08
    mjolnir_05:mjolnir_04,mjolnir_10,mjolnir_12 mjolnir_06:gef_fild00,gef_fild04,mjolnir_02,mjolnir_07
    mjolnir_07:mjolnir_03,mjolnir_06,mjolnir_08,prt_fild00
    mjolnir_08:mjolnir_04,mjolnir_07,mjolnir_09,mjolnir_10
    mjolnir_09:mjolnir_08,prt_fild00,prt_fild01,prt_fild05
    mjolnir_10:mjolnir_05,mjolnir_08,mjolnir_11,prt_fild01 mjolnir_11:mjolnir_10,prt_fild02
    mjolnir_12:aldebaran,mjolnir_05,prt_maze01 moc_akhet:moc_fild11
    moc_fild01:moc_fild02,pay_fild04,prt_fild08,prt_fild09
    moc_fild02:moc_fild01,moc_fild03,moc_fild13,pay_fild04,pay_gld moc_fild03:moc_fild02,moc_fild13,pay_fild01
    moc_fild07:morocc moc_fild11:moc_fild12,moc_fild17,moc_fild20 moc_fild12:moc_fild11,moc_fild18,morocc
    moc_fild13:moc_fild02,moc_fild03 moc_fild16:in_moc_16,moc_fild17 moc_fild17:moc_fild11,moc_fild16,moc_fild18
    moc_fild18:cmd_fild09,moc_fild12,moc_fild17 moc_fild19:in_sphinx1,moc_ruins,morocc moc_fild21:moc_fild20
    moc_fild22:moc_fild20 moc_para01:moc_para01,paramk moc_pryd01:moc_pryd02,moc_prydb1,moc_ruins
    moc_pryd02:moc_pryd01,moc_pryd03 moc_pryd03:moc_pryd02,moc_pryd04 moc_pryd04:moc_pryd03
    moc_pryd05:moc_pryd06,moc_prydb1 moc_pryd06:moc_pryd05 moc_prydb1:moc_pryd01,moc_pryd05,moc_prydb1
    moc_prydn1:moc_prydn2 moc_prydn2:moc_prydn1 moc_ruins:moc_fild19,moc_pryd01,morocc monk_in:monk_in,prt_monk
    monk_test:monk_test,prt_monk mora:bif_fild02 moro_cav:moro_vol
    morocc:moc_fild07,moc_fild12,moc_fild19,moc_fild20,moc_para01,moc_ruins,morocc_in,que_job01
    morocc_in:morocc,morocc_in moscovia:mosk_in mosk_dun01:mosk_fild02 mosk_dun02:mosk_in mosk_fild02:mosk_dun01
    mosk_in:moscovia,mosk_dun02,mosk_in nameless_i:nameless_in nameless_in:nameless_i,nameless_n
    nameless_n:abbey01,ve_fild07 nguild_gef:nguild_gef nguild_prt:nguild_prt nif_dun01:nif_dun02,niflheim
    nif_dun02:nif_dun01 nif_fild01:nif_fild02 nif_fild02:nif_fild01,niflheim nif_fild03:niflheim
    nif_in:nif_in,niflheim niflheim:nif_dun01,nif_fild02,nif_fild03,nif_in nyd_dun01:nyd_dun02
    nyd_dun02:nyd_dun01 odin_p_a:odin_tem03 odin_p_b:odin_tem03 odin_past:odin_tem03 odin_tem01:odin_tem02
    odin_tem02:odin_tem01,odin_tem03 odin_tem03:odin_past,odin_tem02 orcsdun01:in_orcs01,orcsdun02
    orcsdun02:in_orcs01,orcsdun01 ordeal_3-1:ordeal_3-1 ordeal_3-2:ordeal_3-2 oz_dun01:oz_dun02
    oz_dun02:oz_dun01 paramk:moc_para01,paramk pay_arche:pay_dun00,payon,payon_in02
    pay_dun00:pay_arche,pay_dun01 pay_dun01:pay_dun00,pay_dun02 pay_dun02:pay_dun01,pay_dun03
    pay_dun03:pay_dun02,pay_dun04 pay_dun04:pay_dun03 pay_fild01:moc_fild03,pay_fild02,pay_fild07,payon
    pay_fild02:pay_fild01,pay_fild03 pay_fild03:alberta,pay_fild02,pay_fild06,pay_fild07
    pay_fild04:moc_fild01,moc_fild02 pay_fild06:pay_fild03
    pay_fild07:pay_fild01,pay_fild03,pay_fild08,pay_fild10 pay_fild08:pay_fild07,pay_fild09,payon
    pay_fild09:pay_fild08,pay_fild10 pay_fild10:pay_fild07,pay_fild09,pay_fild10 pay_gld:moc_fild02,payon
    payon:pay_arche,pay_fild01,pay_fild08,pay_gld,payon_in01,payon_in03 payon_in01:payon,payon_in01
    payon_in02:pay_arche,payon_in02 payon_in03:payon,payon_in03
    prontera:grademk,prt_cas,prt_church,prt_fild05,prt_fild06,prt_fild08,prt_in,s_atelier
    prt_cas:prontera,prt_cas,prt_cas_q,prt_gld,prt_pri00 prt_cas_q:prt_cas,prt_cas_q
    prt_church:prontera,prt_church prt_elib:prontera prt_fild00:gef_fild00,mjolnir_07,mjolnir_09,prt_fild04
    prt_fild01:mjolnir_09,mjolnir_10,prt_fild02,prt_gld,prt_maze01
    prt_fild02:mjolnir_11,prt_fild01,prt_fild03,prt_fild06 prt_fild03:prt_fild02,prt_monk
    prt_fild04:gef_fild01,prt_fild00,prt_fild05 prt_fild05:mjolnir_09,prontera,prt_fild04,prt_fild07
    prt_fild06:prontera,prt_fild02 prt_fild07:gef_fild02,prt_fild05,prt_fild08,prt_fild09
    prt_fild08:izlude,moc_fild01,prontera,prt_fild07 prt_fild09:moc_fild01,prt_fild07,prt_fild10
    prt_fild10:gef_fild02,prt_fild09,prt_fild11 prt_fild11:gef_fild03,gef_fild11,prt_fild10
    prt_gld:prt_cas,prt_fild01 prt_in:prontera,prt_elib,prt_in prt_lib:prt_lib,prt_pri00 prt_lib_q:prt_q
    prt_m3_ia:prt_m3_ia,prt_maze02 prt_m3_ib:prt_m3_ib,prt_maze02
    prt_maze01:mjolnir_12,prt_fild01,prt_maze01,prt_maze02 prt_maze02:prt_maze01,prt_maze03
    prt_maze03:prt_maze02,prt_maze03 prt_monk:monk_in,monk_test,prt_fild03 prt_mz03_i:prt_maze02,prt_mz03_i
    prt_pri00:prt_cas prt_prison:prt_pri00 prt_q:prt_lib_q prt_sewb1:prt_fild05,prt_sewb2
    prt_sewb2:prt_sewb1,prt_sewb2,prt_sewb3 prt_sewb3:prt_sewb2,prt_sewb4 prt_sewb4:prt_sewb3
    pub_cat:einbroch,pub_cat que_dan02:que_dan02,yuno_fild09 que_god01:que_god01,yuno que_job01:morocc,que_job01
    que_ng:amatsu,einbroch,que_ng que_rachel:que_rachel que_swat:slabw01 que_thor:thor_v02 que_thr:thor_v01
    ra_fild01:ice_dun01,ra_fild04 ra_fild03:ra_fild04 ra_fild04:ra_fild01,ra_fild03,ra_fild05,ra_fild08
    ra_fild05:ra_fild04,ra_fild06 ra_fild06:lhz_fild01,ra_fild05 ra_fild08:ra_fild04,ra_fild12
    ra_fild10:ra_fild11 ra_fild11:ra_fild10,rachel,ve_fild01 ra_fild12:airplane_01,ra_fild08,rachel
    ra_fild13:ve_fild02 ra_in01:morocc,ra_in01,rachel ra_pol01:ra_fild10
    ra_san01:ra_san02,ra_san03,ra_san04,ra_temin,ra_temple ra_san02:ra_san01,ra_san03,ra_san04,ra_san05
    ra_san03:ra_san01,ra_san02,ra_san04,ra_san05 ra_san04:ra_san01,ra_san02,ra_san03,ra_san05 ra_san05:ra_temple
    ra_temin:ra_san01,ra_temin,ra_temple,ra_temsky ra_temple:ra_temin,rachel ra_temsky:ra_temin,ra_temsky
    rachel:ra_fild11,ra_fild12,ra_in01,ra_temple,s_atelier,ve_fild02 rebel_in:einbech,rebel_in
    rgsr_in:lighthalzen rockmi1:rockrdg2 rockrdg1:harboro1,rockrdg2 rockrdg2:rockmi1,rockrdg1
    s_atelier:lighthalzen,prontera,rachel,s_atelier,yuno sch_gld:yuno slabw01:que_swat sp_cor:ba_pw02,sp_os
    sp_os:ein_fild03,sp_cor sp_rudus:ein_fild05,sp_rudus2 sp_rudus2:sp_rudus,sp_rudus3 sp_rudus3:sp_rudus2
    sp_rudus4:sp_rudus3 spl_fild01:spl_fild02 spl_fild02:mid_camp,spl_fild01,spl_fild03,splendide
    spl_fild03:spl_fild02 spl_in01:spl_in01,splendide spl_in02:splendide
    splendide:bif_fild01,spl_fild02,spl_in01,spl_in02 star_frst:mjolnir_03,star_in star_in:star_frst
    t_garden:t_garden tha_t01:hu_fild01,tha_t02 tha_t02:tha_t01 tha_t03:tha_t02,tha_t04 tha_t04:tha_t03,tha_t05
    tha_t05:tha_t04,tha_t05,tha_t06 tha_t06:tha_t05,thana_step tha_t07:thana_step tha_t08:thana_step
    tha_t09:thana_step tha_t10:thana_step tha_t11:thana_step tha_t12:thana_step
    thana_step:tha_t06,tha_t07,tha_t08,tha_t09,tha_t10,tha_t11,tha_t12 thor_v01:thor_v02,ve_fild03
    thor_v02:que_thor,thor_v01,thor_v03 thor_v03:thor_v02 treasure01:alb2trea,treasure01,treasure02
    treasure02:treasure01,treasure02 treasure_n1:treasure_n1,treasure_n2 treasure_n2:treasure_n1,treasure_n2
    tur_d03_i:tur_d04_i tur_d04_i:tur_d03_i tur_dun01:tur_dun02 tur_dun02:tur_dun01,tur_dun03
    tur_dun03:tur_dun02,tur_dun04 tur_dun04:tur_dun03 tur_dun05:tur_dun01,tur_dun02 turbo_room:alde_gld
    um_fild01:beach_dun2,um_fild02 um_fild02:um_fild01,um_fild03,um_fild04 um_fild03:cmd_fild01,um_fild02
    um_fild04:um_fild02,umbala um_in:um_in,umbala umbala:um_fild04,um_in,yggdrasil01 un_bk_q:un_bk_q,un_bunker
    un_bunker:un_bunker,verus01 un_myst:un_bunker,un_myst ve_fild01:ra_fild11,ve_fild02,ve_fild04
    ve_fild02:aru_gld,ra_fild13,rachel,ve_fild01 ve_fild03:thor_v01,ve_fild04,ve_fild05
    ve_fild04:ve_fild01,ve_fild03,ve_fild06 ve_fild05:ve_fild03,ve_fild06 ve_fild06:ve_fild04,veins
    ve_fild07:veins ve_in:ve_in,veins ve_in02:veins veins:job3_guil01,ve_fild06,ve_fild07,ve_in,ve_in02
    ver_eju:juperos_01,ver_tunn ver_tunn:ver_eju,verus04 verus01:verus03 verus02:verus03
    verus03:verus01,verus02,verus04 verus04:ver_tunn,verus03 vr_bob:vr_bob wolfvill:gw_fild01
    xmas:xmas_dun01,xmas_fild01,xmas_in xmas_dun01:xmas,xmas_dun02 xmas_dun02:xmas_dun01
    xmas_fild01:aldebaran,xmas xmas_in:xmas y_airport:y_airport,yuno yggdrasil01:nif_fild01,yggdrasil01
    yuno:airplane,airplane_01,kh_rossi,que_god01,s_atelier,sch_gld,y_airport,yuno,yuno_fild04,yuno_in01,yuno_in02,yuno_in03,yuno_in04,yuno_pre
    yuno_fild01:aldebaran,yuno_fild09,yuno_fild12 yuno_fild02:hu_fild04,yuno_fild03,yuno_fild08
    yuno_fild03:mag_dun01,yuno_fild02,yuno_fild04,yuno_fild06,yuno_fild07
    yuno_fild04:ein_fild06,yuno,yuno_fild03 yuno_fild06:hu_fild01,hu_fild04,yuno_fild03
    yuno_fild07:ein_fild06,jupe_cave,yuno_fild03,yuno_fild08,yuno_fild11
    yuno_fild08:kh_dun01,yuno_fild02,yuno_fild07,yuno_fild09,yuno_fild12
    yuno_fild09:que_dan02,yuno_fild01,yuno_fild08 yuno_fild11:ein_fild07,yuno_fild07,yuno_fild12
    yuno_fild12:yuno_fild01,yuno_fild08,yuno_fild11 yuno_in01:yuno,yuno_in01 yuno_in02:yuno
    yuno_in03:yuno,yuno_in03 yuno_in04:yuno,yuno_in04 yuno_pre:yuno,yuno_pre
        """.split()
    )
}
