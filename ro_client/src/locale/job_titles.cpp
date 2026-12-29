#include "locale/job_titles.hpp"

#include <utility>

namespace job_titles {
namespace {

// rathena src/common/mmo.hpp enum e_job -> twRO msgstringtable (ID = line - 1).
const std::map<std::uint16_t, const char*> chinese_names{
    {0, "初學者"}, // JOB_NOVICE: msgstringtable ID 1680
    {1, "劍士"}, // JOB_SWORDMAN: msgstringtable ID 1629
    {2, "魔法師"}, // JOB_MAGE: msgstringtable ID 1630
    {3, "弓箭手"}, // JOB_ARCHER: msgstringtable ID 1631
    {4, "服事"}, // JOB_ACOLYTE: msgstringtable ID 1632
    {5, "商人"}, // JOB_MERCHANT: msgstringtable ID 1633
    {6, "盜賊"}, // JOB_THIEF: msgstringtable ID 1634
    {7, "騎士"}, // JOB_KNIGHT: msgstringtable ID 1635
    {8, "祭司"}, // JOB_PRIEST: msgstringtable ID 1636
    {9, "巫師"}, // JOB_WIZARD: msgstringtable ID 1637
    {10, "鐵匠"}, // JOB_BLACKSMITH: msgstringtable ID 1638
    {11, "獵人"}, // JOB_HUNTER: msgstringtable ID 1639
    {12, "刺客"}, // JOB_ASSASSIN: msgstringtable ID 1640
    {13, "騎士"}, // JOB_KNIGHT2: msgstringtable ID 1635 (推論: 同名)
    {14, "十字軍"}, // JOB_CRUSADER: msgstringtable ID 1641
    {15, "武道家"}, // JOB_MONK: msgstringtable ID 1642
    {16, "賢者"}, // JOB_SAGE: msgstringtable ID 1643
    {17, "流氓"}, // JOB_ROGUE: msgstringtable ID 1644
    {18, "鍊金術師"}, // JOB_ALCHEMIST: msgstringtable ID 1645
    {19, "吟遊詩人"}, // JOB_BARD: msgstringtable ID 1646
    {20, "舞孃"}, // JOB_DANCER: msgstringtable ID 1647
    {21, "十字軍"}, // JOB_CRUSADER2: msgstringtable ID 1641 (推論: 同名)
    {23, "超級初學者"}, // JOB_SUPER_NOVICE: msgstringtable ID 1682
    {24, "神槍手"}, // JOB_GUNSLINGER: msgstringtable ID 1683
    {25, "忍者"}, // JOB_NINJA: msgstringtable ID 1684
    {4001, "進階初學者"}, // JOB_NOVICE_HIGH: msgstringtable ID 1681
    {4002, "進階劍士"}, // JOB_SWORDMAN_HIGH: msgstringtable ID 1661
    {4003, "進階魔法師"}, // JOB_MAGE_HIGH: msgstringtable ID 1662
    {4004, "進階弓箭手"}, // JOB_ARCHER_HIGH: msgstringtable ID 1663
    {4005, "進階服事"}, // JOB_ACOLYTE_HIGH: msgstringtable ID 1664
    {4006, "進階商人"}, // JOB_MERCHANT_HIGH: msgstringtable ID 1665
    {4007, "進階盜賊"}, // JOB_THIEF_HIGH: msgstringtable ID 1666
    {4008, "騎士領主"}, // JOB_LORD_KNIGHT: msgstringtable ID 1667
    {4009, "神官"}, // JOB_HIGH_PRIEST: msgstringtable ID 1668
    {4010, "超魔導師"}, // JOB_HIGH_WIZARD: msgstringtable ID 1669
    {4011, "神工匠"}, // JOB_WHITESMITH: msgstringtable ID 1670
    {4012, "神射手"}, // JOB_SNIPER: msgstringtable ID 1671
    {4013, "十字刺客"}, // JOB_ASSASSIN_CROSS: msgstringtable ID 1672
    {4014, "騎士領主"}, // JOB_LORD_KNIGHT2: msgstringtable ID 1667 (推論: 同名)
    {4015, "聖殿十字軍"}, // JOB_PALADIN: msgstringtable ID 1673
    {4016, "武術宗師"}, // JOB_CHAMPION: msgstringtable ID 1674
    {4017, "智者"}, // JOB_PROFESSOR: msgstringtable ID 1675
    {4018, "神行太保"}, // JOB_STALKER: msgstringtable ID 1676
    {4019, "創造者"}, // JOB_CREATOR: msgstringtable ID 1677
    {4020, "搞笑藝人"}, // JOB_CLOWN: msgstringtable ID 1678
    {4021, "冷豔舞姬"}, // JOB_GYPSY: msgstringtable ID 1679
    {4022, "聖殿十字軍"}, // JOB_PALADIN2: msgstringtable ID 1673 (推論: 同名)
    {4046, "跆拳少年少女"}, // JOB_TAEKWON: msgstringtable ID 1685
    {4047, "拳聖"}, // JOB_STAR_GLADIATOR: msgstringtable ID 1686
    {4048, "拳聖"}, // JOB_STAR_GLADIATOR2: msgstringtable ID 1686 (推論: 同名)
    {4049, "悟靈士"}, // JOB_SOUL_LINKER: msgstringtable ID 1687
    {4054, "盧恩騎士"}, // JOB_RUNE_KNIGHT: msgstringtable ID 1648
    {4055, "咒術士"}, // JOB_WARLOCK: msgstringtable ID 1649
    {4056, "遊俠"}, // JOB_RANGER: msgstringtable ID 1650
    {4057, "大主教"}, // JOB_ARCH_BISHOP: msgstringtable ID 1651
    {4058, "機械工匠"}, // JOB_MECHANIC: msgstringtable ID 1652
    {4059, "十字斬首者"}, // JOB_GUILLOTINE_CROSS: msgstringtable ID 1653
    {4060, "盧恩騎士"}, // JOB_RUNE_KNIGHT_T: msgstringtable ID 1648 (推論: 同名)
    {4061, "咒術士"}, // JOB_WARLOCK_T: msgstringtable ID 1649 (推論: 同名)
    {4062, "遊俠"}, // JOB_RANGER_T: msgstringtable ID 1650 (推論: 同名)
    {4063, "大主教"}, // JOB_ARCH_BISHOP_T: msgstringtable ID 1651 (推論: 同名)
    {4064, "機械工匠"}, // JOB_MECHANIC_T: msgstringtable ID 1652 (推論: 同名)
    {4065, "十字斬首者"}, // JOB_GUILLOTINE_CROSS_T: msgstringtable ID 1653 (推論: 同名)
    {4066, "皇家禁衛隊"}, // JOB_ROYAL_GUARD: msgstringtable ID 1654
    {4067, "妖術師"}, // JOB_SORCERER: msgstringtable ID 1655
    {4068, "宮廷樂師"}, // JOB_MINSTREL: msgstringtable ID 1656
    {4069, "浪姬舞者"}, // JOB_WANDERER: msgstringtable ID 1657
    {4070, "修羅"}, // JOB_SURA: msgstringtable ID 1658
    {4071, "基因學者"}, // JOB_GENETIC: msgstringtable ID 1659
    {4072, "魅影追蹤者"}, // JOB_SHADOW_CHASER: msgstringtable ID 1660
    {4073, "皇家禁衛隊"}, // JOB_ROYAL_GUARD_T: msgstringtable ID 1654 (推論: 同名)
    {4074, "妖術師"}, // JOB_SORCERER_T: msgstringtable ID 1655 (推論: 同名)
    {4075, "宮廷樂師"}, // JOB_MINSTREL_T: msgstringtable ID 1656 (推論: 同名)
    {4076, "浪姬舞者"}, // JOB_WANDERER_T: msgstringtable ID 1657 (推論: 同名)
    {4077, "修羅"}, // JOB_SURA_T: msgstringtable ID 1658 (推論: 同名)
    {4078, "基因學者"}, // JOB_GENETIC_T: msgstringtable ID 1659 (推論: 同名)
    {4079, "魅影追蹤者"}, // JOB_SHADOW_CHASER_T: msgstringtable ID 1660 (推論: 同名)
    {4080, "盧恩騎士"}, // JOB_RUNE_KNIGHT2: msgstringtable ID 1648 (推論: 同名)
    {4081, "盧恩騎士"}, // JOB_RUNE_KNIGHT_T2: msgstringtable ID 1648 (推論: 同名)
    {4082, "皇家禁衛隊"}, // JOB_ROYAL_GUARD2: msgstringtable ID 1654 (推論: 同名)
    {4083, "皇家禁衛隊"}, // JOB_ROYAL_GUARD_T2: msgstringtable ID 1654 (推論: 同名)
    {4084, "遊俠"}, // JOB_RANGER2: msgstringtable ID 1650 (推論: 同名)
    {4085, "遊俠"}, // JOB_RANGER_T2: msgstringtable ID 1650 (推論: 同名)
    {4086, "機械工匠"}, // JOB_MECHANIC2: msgstringtable ID 1652 (推論: 同名)
    {4087, "機械工匠"}, // JOB_MECHANIC_T2: msgstringtable ID 1652 (推論: 同名)
    // The later jobs are not in msgstringtable; so they are called in the texts of twRO's own System/iteminfo_new.lub.
    {4190, "擴充型超級初學者"}, // JOB_SUPER_NOVICE_E; the item texts call it 超級初學者 like the job before (推論)
    {4211, "日影忍者"}, // JOB_KAGEROU
    {4212, "月影忍者"}, // JOB_OBORO
    {4215, "叛亂者"}, // JOB_REBELLION
    {4218, "召喚師"}, // JOB_SUMMONER: msgstringtable ID 3019
    {4239, "拳皇"}, // JOB_STAR_EMPEROR
    {4240, "獵靈士"}, // JOB_SOUL_REAPER
    {4243, "拳皇"}, // JOB_STAR_EMPEROR2
    {4252, "盧恩龍爵"}, // JOB_DRAGON_KNIGHT
    {4253, "機甲神匠"}, // JOB_MEISTER
    {4254, "十字影武"}, // JOB_SHADOW_CROSS
    {4255, "禁咒魔導士"}, // JOB_ARCH_MAGE
    {4256, "樞機主教"}, // JOB_CARDINAL
    {4257, "風鷹狩獵者"}, // JOB_WINDHAWK
    {4258, "帝國聖衛軍"}, // JOB_IMPERIAL_GUARD
    {4259, "生命締造者"}, // JOB_BIOLO
    {4260, "深淵追跡者"}, // JOB_ABYSS_CHASER
    {4261, "元素支配者"}, // JOB_ELEMENTAL_MASTER
    {4262, "聖裁者"}, // JOB_INQUISITOR
    {4263, "天籟頌者"}, // JOB_TROUBADOUR
    {4264, "樂之舞靈"}, // JOB_TROUVERE
    {4278, "風鷹狩獵者"}, // JOB_WINDHAWK2
    {4279, "機甲神匠"}, // JOB_MEISTER2
    {4280, "盧恩龍爵"}, // JOB_DRAGON_KNIGHT2
    {4281, "帝國聖衛軍"}, // JOB_IMPERIAL_GUARD2
    {4302, "天帝"}, // JOB_SKY_EMPEROR
    {4303, "契靈士"}, // JOB_SOUL_ASCETIC
    {4304, "流浪忍者"}, // JOB_SHINKIRO
    {4305, "疾風忍者"}, // JOB_SHIRANUI
    {4306, "夜行使"}, // JOB_NIGHT_WATCH
    {4307, "終極初學者"}, // JOB_HYPER_NOVICE
    {4308, "魂靈師"}, // JOB_SPIRIT_HANDLER
    {4316, "天帝"}, // JOB_SKY_EMPEROR2
};

std::map<std::uint16_t, std::string>& titles() {
    static std::map<std::uint16_t, std::string> table;
    return table;
}

} // namespace

namespace {

// The grown-up job of a child's (mmo.hpp e_job); the job itself when it is no child's.
std::uint16_t grown_up(std::uint16_t job) {
    if (job >= 4023 && job <= 4044) return std::uint16_t(job - 4023); // JOB_BABY .. JOB_BABY_CRUSADER2
    if (job == 4045) return 23;                                      // JOB_SUPER_BABY
    if (job >= 4096 && job <= 4101) return std::uint16_t(job - 4096 + 4054);
    if (job >= 4102 && job <= 4108) return std::uint16_t(job - 4102 + 4066);
    constexpr std::pair<std::uint16_t, std::uint16_t> others[]{
        {4109, 4080}, {4110, 4082}, {4111, 4084}, {4112, 4086}, {4191, 4190}, {4220, 4218}, {4222, 25},
        {4223, 4211}, {4224, 4212}, {4225, 4046}, {4226, 4047}, {4227, 4049}, {4228, 24},   {4229, 4215},
        {4238, 4048}, {4241, 4239}, {4242, 4240}, {4244, 4243}};
    for (const auto& [child, adult] : others) {
        if (job == child) return adult;
    }
    return job;
}

} // namespace

const char* chinese(std::uint16_t job) {
    if (const auto found = chinese_names.find(job); found != chinese_names.end()) return found->second;
    const auto adult = grown_up(job);
    if (adult == job) return nullptr;
    // twRO calls a child's character 小孩 (msgstringtable 899, 2965); it has no names for their jobs.
    static std::map<std::uint16_t, std::string> children;
    auto& name = children[job];
    if (name.empty()) {
        const auto found = chinese_names.find(adult);
        if (found == chinese_names.end()) return nullptr;
        name = std::string(found->second) + "（小孩）";
    }
    return name.c_str();
}

void set_titles(std::map<std::uint16_t, std::string> table) { titles() = std::move(table); }

const std::string* title(std::uint16_t job) {
    const auto found = titles().find(job);
    return found == titles().end() || found->second.empty() ? nullptr : &found->second;
}

bool is_baby(std::uint16_t job) {
    // BabyTable.js through JobConst.js (SOUL_REAPER2_B is not in JobConst.js).
    return (job >= 4023 && job <= 4045) || (job >= 4096 && job <= 4110) || (job >= 4158 && job <= 4182) ||
           job == 4191 || (job >= 4193 && job <= 4196) || (job >= 4205 && job <= 4210) || job == 4220 ||
           (job >= 4222 && job <= 4229) || job == 4238 || job == 4241 || job == 4242 || job == 4244;
}

} // namespace job_titles
