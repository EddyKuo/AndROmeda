#include "windows/coverage_extras.hpp"
#include "locale/fallback_names.hpp"
#include "locale/map_titles.hpp"

#include <algorithm>
#include <cctype>
#include <cstring>

namespace coverage {
namespace {

using ro::protocol::Bytes;

std::uint16_t u16(std::span<const std::uint8_t> p, std::size_t at) {
    return at + 2 <= p.size() ? std::uint16_t(p[at] | p[at + 1] << 8) : 0;
}
std::uint32_t u32(std::span<const std::uint8_t> p, std::size_t at) {
    return at + 4 <= p.size() ? std::uint32_t(p[at] | p[at + 1] << 8 | p[at + 2] << 16 | std::uint32_t(p[at + 3]) << 24) : 0;
}
std::int64_t i64(std::span<const std::uint8_t> p, std::size_t at) {
    return std::int64_t(std::uint64_t(u32(p, at)) | std::uint64_t(u32(p, at + 4)) << 32);
}
std::string text(std::span<const std::uint8_t> p, std::size_t at, std::size_t size) {
    std::string out;
    for (std::size_t i = at; i < at + size && i < p.size() && p[i]; ++i) out += char(p[i]);
    return out;
}
void put16(Bytes& b, std::uint16_t v) {
    b.push_back(std::uint8_t(v));
    b.push_back(std::uint8_t(v >> 8));
}
void put32(Bytes& b, std::uint32_t v) {
    put16(b, std::uint16_t(v));
    put16(b, std::uint16_t(v >> 16));
}
// A zero-padded fixed field (names are cut at size - 1 so they stay terminated).
void put_text(Bytes& b, const std::string& s, std::size_t size) {
    for (std::size_t i = 0; i < size; ++i) b.push_back(i + 1 < size && i < s.size() ? std::uint8_t(s[i]) : 0);
}
Bytes only(std::uint16_t id) {
    Bytes b;
    put16(b, id);
    return b;
}
Bytes with_name(std::uint16_t id, const std::string& name) { // 26 bytes: id + char[24]
    Bytes b;
    put16(b, id);
    put_text(b, name, 24);
    return b;
}
std::string trim(std::string s) {
    while (!s.empty() && std::isspace(static_cast<unsigned char>(s.back()))) s.pop_back();
    std::size_t start = 0;
    while (start < s.size() && std::isspace(static_cast<unsigned char>(s[start]))) ++start;
    return s.substr(start);
}
// ProcessCommand.js strips quotes around names: /^cmd\s+(")?([^"]+)(")?/.
std::string unquote(std::string s) {
    s = trim(std::move(s));
    if (!s.empty() && s.front() == '"') s.erase(s.begin());
    if (const auto q = s.find('"'); q != std::string::npos) s.resize(q);
    return trim(s);
}
bool number(const std::string& s, std::uint32_t& out) {
    if (s.empty() || s.size() > 9 || !std::ranges::all_of(s, [](char c) { return c >= '0' && c <= '9'; })) return false;
    out = std::uint32_t(std::stoul(s));
    return true;
}

} // namespace

ChatCommand parse_chat_command(const std::string& line) {
    ChatCommand c;
    if (line.size() < 2 || line[0] != '/') return c;
    const auto space = line.find(' ');
    const std::string cmd = line.substr(1, space == std::string::npos ? std::string::npos : space - 1);
    const std::string rest = space == std::string::npos ? std::string{} : trim(line.substr(space + 1));
    using K = ChatCommand::Kind;
    if (cmd == "who" || cmd == "w") {
        // "/w name text" is a whisper in ro_client; only a bare "/w" asks for the count.
        if (cmd == "w" && !rest.empty()) return c;
        c.kind = K::who;
    } else if (cmd == "memo" && rest.empty()) {
        c.kind = K::memo;
    } else if (cmd == "where" && rest.empty()) {
        c.kind = K::where;
    } else if (cmd == "ex") {
        c.kind = rest.empty() ? K::ex_list : K::ex;
        c.text = rest;
    } else if (cmd == "in") {
        c.kind = rest.empty() ? K::in_usage : K::in;
        c.text = rest;
    } else if (cmd == "exall" && rest.empty()) {
        c.kind = K::exall;
    } else if (cmd == "inall" && rest.empty()) {
        c.kind = K::inall;
    } else if ((cmd == "blacksmith" || cmd == "alchemist" || cmd == "taekwon") && rest.empty()) {
        // DB/Jobs/RankingTypes.js: BLACKSMITH 0, ALCHEMIST 1, TAEKWON 2.
        c.kind = K::ranking;
        c.value = cmd == "blacksmith" ? 0 : cmd == "alchemist" ? 1 : 2;
    } else if (cmd == "doridori" && rest.empty()) {
        c.kind = K::doridori;
    } else if ((cmd == "bangbang" || cmd == "bingbing") && rest.empty()) {
        c.kind = cmd == "bangbang" ? K::bangbang : K::bingbing;
    } else if ((cmd == "broadcast" || cmd == "b" || cmd == "nb") && !rest.empty()) {
        c.kind = K::broadcast;
        c.text = rest;
        c.with_name = cmd != "nb";
    } else if ((cmd == "localbroadcast" || cmd == "lb" || cmd == "nlb") && !rest.empty()) {
        c.kind = K::localbroadcast;
        c.text = rest;
        c.with_name = cmd != "nlb";
    } else if (cmd == "mapmove" || cmd == "mm") {
        // /^(mapmove|mm)\s+([\w.]+)\s+(\d+)\s+(\d+)/
        const auto a = rest.find(' ');
        const auto b = a == std::string::npos ? std::string::npos : rest.find(' ', a + 1);
        std::uint32_t x = 0, y = 0;
        if (b != std::string::npos && number(trim(rest.substr(a + 1, b - a - 1)), x) && number(trim(rest.substr(b + 1)), y)) {
            c.kind = K::mapmove;
            c.text = rest.substr(0, a);
            c.value = std::uint16_t(x);
            c.value2 = std::uint16_t(y);
        }
    } else if ((cmd == "shift" || cmd == "summon" || cmd == "check") && !unquote(rest).empty()) {
        c.kind = cmd == "shift" ? K::shift : cmd == "summon" ? K::summon : K::check;
        c.text = unquote(rest);
    } else if ((cmd == "recall" || cmd == "remove") && !rest.empty()) {
        c.kind = cmd == "recall" ? K::recall : K::remove;
        c.text = rest;
    } else if (cmd == "hide" && rest.empty()) {
        c.kind = K::hide;
    } else if (cmd == "kill") {
        std::uint32_t aid = 0;
        if (number(rest, aid)) {
            c.kind = K::kill;
            c.text = rest;
        }
    } else if (cmd == "killall" && rest.empty()) {
        c.kind = K::killall;
    } else if ((cmd == "item" || cmd == "monster") && !unquote(rest).empty()) {
        c.kind = K::item;
        c.text = unquote(rest);
    } else if ((cmd == "resetstate" || cmd == "resetskill") && rest.empty()) {
        c.kind = cmd == "resetstate" ? K::resetstate : K::resetskill;
    }
    return c;
}

Bytes encode_whisper_setting(const std::string& name, std::uint8_t type) {
    // CZ_SETTING_WHISPER_PC (0x00cf, 27): name[24], type (0 block, 1 allow).
    Bytes b;
    put16(b, cz_setting_whisper_pc);
    put_text(b, name, 24);
    b.push_back(type);
    return b;
}

Bytes encode_select_warppoint(std::uint16_t skill, const std::string& map) {
    // PACKET_CZ_SELECT_WARPPOINT (0x011b, 20): skill_id, mapname[16].
    Bytes b;
    put16(b, cz_select_warppoint);
    put16(b, skill);
    put_text(b, map, 16);
    return b;
}

Bytes encode_moveto_map(const std::string& map, std::uint16_t x, std::uint16_t y) {
    // PACKET_CZ_MOVETO_MAP (0x0140, 22): map[16], x, y.
    Bytes b;
    put16(b, cz_moveto_map);
    put_text(b, map, 16);
    put16(b, x);
    put16(b, y);
    return b;
}

Bytes encode_broadcast(std::uint16_t id, const std::string& message) {
    // PACKET_CZ_BROADCAST / _LOCALBROADCAST: packetSize, message (NUL-terminated).
    Bytes b;
    put16(b, id);
    put16(b, std::uint16_t(4 + message.size() + 1));
    b.insert(b.end(), message.begin(), message.end());
    b.push_back(0);
    return b;
}

} // namespace coverage

using namespace coverage;

namespace {
constexpr ro::Rgba info{200, 220, 255, 255}, error{255, 120, 120, 255}, blue{150, 190, 255, 255},
    announce{255, 255, 160, 255}, whisper{255, 200, 120, 255};

std::string replace(std::string s, std::string_view what, const std::string& with) {
    if (const auto at = s.find(what); at != std::string::npos) s.replace(at, what.size(), with);
    return s;
}
} // namespace

void CoverageExtras::add_lengths(ro::protocol::PacketLengths& lengths) {
    constexpr std::pair<std::uint16_t, int> known[]{
        {zc_user_count, 6},           // PACKET_ZC_USER_COUNT
        {zc_setting_whisper_pc, 4},   // PACKET_ZC_SETTING_WHISPER_PC
        {zc_setting_whisper_state, 4},
        {zc_whisper_list, -1},
        {zc_ack_ranking2, 88},        // PACKET_ZC_ACK_RANKING2 (handled by rank_names.hpp; bugfix.md §4)
        {zc_ack_remember_warppoint, 3},
        {zc_ack_status_gm, 42},
        {zc_warplist, -1},            // PACKET_ZC_WARPLIST (with packetLength since 20170502)
        {zc_notify_mapinfo, 4},
        {zc_autospelllist, -1},
        {zc_skill_select_request, -1},
        {zc_action_failure, 4},
        {zc_msg_skill, 8},
        {zc_starskill, 32},           // clif_starskill: name[24], monster, star, result
        {zc_starplace, 3},            // clif_feel_req: which.B
        {zc_notify_exp2, 18},         // clif_displayexp (PACKETVER >= 20170830: 64-bit exp)
        {zc_mvp_getting_item, 6},     // PACKET_ZC_MVP_GETTING_ITEM (uint32 item since 20181121)
        {zc_boss_info, 70},           // PACKET_ZC_BOSS_INFO
        {zc_recover_penalty_overweight, 6},
        {zc_progress, 10},
        {zc_progress_cancel, 2},
        {zc_ping_live, 2},
    };
    for (const auto& [id, length] : known) lengths.set(id, length);
}

std::string CoverageExtras::skill_label(std::uint32_t id) const {
    if (skill_name) {
        if (auto name = skill_name(id); !name.empty()) return name;
    }
    return "技能 " + std::to_string(id);
}

std::string CoverageExtras::msg(std::size_t id, const char* fallback) const {
    if (messages && id < messages->size() && !(*messages)[id].empty()) return (*messages)[id];
    return fallback;
}

void CoverageExtras::menu(std::uint32_t id, std::string title, const std::vector<std::string>& options) {
    using Kind = ro::protocol::NpcDialog::Kind;
    dialogs_.push_back({Kind::clear, id, {}, {}});
    dialogs_.push_back({Kind::say, id, std::move(title), {}});
    dialogs_.push_back({Kind::menu, id, {}, options});
}

bool CoverageExtras::handle(std::span<const std::uint8_t> p, double now_ms) {
    if (p.size() < 2) return false;
    switch (u16(p, 0)) {
    case zc_ping_live: // MapEngine.js onPingLive: answer at once.
        outbox_.push_back(only(cz_ping_live));
        return true;
    case zc_user_count: // Main.js onPlayerCountAnswer, msg 178.
        say(replace(msg(178, "目前上線人數 %d 人"), "%d", std::to_string(u32(p, 2))), info);
        return true;
    case zc_setting_whisper_pc: {
        // PrivateMessage.js onWhisperSettingResult: every reply answers the
        // oldest /ex or /in; a block that went through is not announced.
        const std::uint8_t type = p.size() > 2 ? p[2] : 0, result = p.size() > 3 ? p[3] : 0;
        std::string name;
        if (!whisper_names_.empty()) name = whisper_names_.front(), whisper_names_.pop_front();
        if (type > 1 || result > 2 || (type == 0 && result == 0)) return true;
        say(name + msg(193 + type * 3 + result, "悄悄話設定失敗"), whisper);
        return true;
    }
    case zc_setting_whisper_state: { // onWhisperStateResult, msg 58..61.
        const std::uint8_t type = p.size() > 2 ? p[2] : 0, result = p.size() > 3 ? p[3] : 0;
        if (type > 1 || result > 1) return true;
        say(msg(58 + type * 2 + result, type ? "已開啟接收所有悄悄話" : "已拒絕所有悄悄話"), whisper);
        return true;
    }
    case zc_whisper_list: { // onWhisperList, msg 62 / 63.
        const std::size_t count = p.size() > 4 ? (p.size() - 4) / 24 : 0;
        say(msg(count ? 63 : 62, count ? "拒絕悄悄話的名單" : "沒有拒絕悄悄話的對象"), blue);
        for (std::size_t i = 0; i < count; ++i) say(text(p, 4 + i * 24, 24), blue);
        return true;
    }
    case zc_ack_remember_warppoint: { // Skill.js onMemoResult, msg 217 / 214 / 216.
        const std::uint8_t code = p.size() > 2 ? p[2] : 0;
        if (code == 0) say(msg(217, "已記憶空間移動場所"), blue);
        else if (code == 1) say(msg(214, "技能等級不足"), error);
        else if (code == 2) say(msg(216, "還沒學會空間移動"), error);
        return true;
    }
    case zc_notify_mapinfo: { // Skill.js onTeleportResult, msg 500 / 501.
        const auto type = u16(p, 2);
        if (type == 0) say(msg(500, "這個地區無法瞬間移動"), error);
        else if (type == 1) say(msg(501, "無法記憶這個地點"), error);
        return true;
    }
    case zc_warplist: { // Skill.js onTeleportList (NpcMenu with a trailing Cancel).
        warp_skill_ = u16(p, 4);
        warp_maps_.clear();
        for (std::size_t at = 6; at + 16 <= p.size(); at += 16) warp_maps_.push_back(text(p, at, 16));
        std::vector<std::string> options;
        for (const auto& map : warp_maps_) options.push_back(map_titles::of_warp(map));
        options.push_back("取消");
        menu(warp_menu_id, msg(213, "請選擇空間移動的位置"), options);
        return true;
    }
    case zc_autospelllist: { // Skill.js onAutoSpellList (ItemSelection).
        autospell_skills_.clear();
        for (std::size_t at = 4; at + 4 <= p.size(); at += 4) {
            if (const auto id = u32(p, at)) autospell_skills_.push_back(id);
        }
        if (autospell_skills_.empty()) return true;
        std::vector<std::string> options;
        for (const auto id : autospell_skills_) options.push_back(skill_label(id)); // entity-fx: SkillInfo name
        menu(autospell_menu_id, "自動施放", options);
        return true;
    }
    case zc_skill_select_request: { // Skill.js onSelectSkillList.
        select_flag_ = std::int32_t(u32(p, 4));
        select_skills_.clear();
        for (std::size_t at = 8; at + 2 <= p.size(); at += 2) {
            if (const auto id = u16(p, at)) select_skills_.push_back(id);
        }
        if (select_skills_.empty()) return true;
        std::vector<std::string> options;
        for (const auto id : select_skills_) options.push_back(skill_label(id)); // entity-fx: SkillInfo name
        menu(skill_select_menu_id, "選擇技能", options);
        return true;
    }
    case zc_action_failure: { // Main.js onActionFailure, msg 242..245.
        const auto code = u16(p, 2);
        no_ammunition_ = no_ammunition_ || code == 0;
        if (code == 0) say(msg(242, "請先裝備箭矢"), error);
        else if (code == 1) say(msg(243, "負重過大，無法攻擊或使用技能"), error);
        else if (code == 2) say(msg(244, "負重過大，無法使用技能"), error);
        else if (code == 3) say(msg(245, "已裝備箭矢"), blue);
        return true;
    }
    case zc_msg_skill: { // Skill.js onMessageSkill: "[skill] message".
        const auto skill = u16(p, 2);
        const auto id = u32(p, 4);
        say("[技能 " + std::to_string(skill) + "] " + msg(id, fallback_names::message(id).c_str()), {184, 190, 235, 255});
        return true;
    }
    case zc_starskill: {
        // rathena clif_starskill (clif.cpp:10223) result: 0 place registered,
        // 1 place info, 10 monster registered, 11 monster info (feel / hate,
        // star 0 sun 1 moon 2 star), 20 Taekwon mission, 30 reset
        // (clif_feel_hate_reset). roBrowserLegacy Skill.js onTaekwonMission
        // only has 20; the others take msgstringtable MSI_STARPLACE1-6
        // (837-842), MSI_STARMONSTER1-6 (843-848) and MSI_STAR_ANGEL (1033),
        // "%s" the hero then the map / monster (twRO rows). The hero's
        // effect as open-midgard HandleStarSkill (GameModePacket.cpp:9538-9593,
        // GPL, behaviour only): 543 (and piring.wav, which twRO lacks) for an info (1, 11),
        // 543 for the mission, 432 EF_ELECTRIC for the reset.
        const auto name = text(p, 2, 24);
        const int star = p.size() > 30 ? p[30] : 0;
        const int result = p.size() > 31 ? p[31] : 20;
        const ro::Rgba white{248, 248, 255, 255};
        if (result == 20) { // Skill.js onTaekwonMission, msg 927.
            auto line = replace(msg(927, "[太極任務] 目標魔物：%s (%d%%)"), "%s", name);
            line = replace(line, "%d%", std::to_string(star)); // star / 100 * 100
            say(line, white);
            self_effects_.push_back("543");
        } else if (result == 30) {
            say(msg(1033, "[太陽和月亮和星星的天使] 被儲存的場所及魔物們已經洗白了"), white);
            self_effects_.push_back("432");
        } else if ((result == 0 || result == 1 || result == 10 || result == 11) && star >= 0 && star <= 2) {
            const bool monster = result >= 10, info = result == 1 || result == 11;
            const std::size_t id = (monster ? 843 : 837) + (info ? 3 : 0) + std::size_t(star);
            static constexpr const char* fallback[2][2][3]{
                {{"指定為拳聖的 %s太陽的場所了 %s", "指定為拳聖的 %s月亮的場所了 %s", "指定為拳聖的 %s星星的場所了 %s"},
                 {"這裡是拳聖的 %s太陽的場所 %s", "這裡是拳聖的 %s月亮的場所 %s", "這裡是拳聖的 %s星星的場所 %s"}},
                {{"指定為拳聖的 %s太陽的魔物了 %s", "指定為拳聖的 %s月亮的魔物了 %s", "指定為拳聖的 %s星星的魔物了%s"},
                 {"這是拳聖的 %s太陽的魔物 %s", "這是拳聖的 %s月亮的魔物 %s", "這是拳聖的 %s星星的魔物 %s"}}};
            auto line = replace(msg(id, fallback[monster][info][star]), "%s", hero_name ? hero_name() : std::string());
            say(replace(line, "%s", name), white);
            if (info) self_effects_.push_back("543"); // piring.wav is not in the twRO GRFs
        }
        return true;
    }
    case zc_starplace: {
        // rathena clif_feel_req (clif.cpp:15678): SG_FEEL asks before it
        // keeps the map; the answer is CZ_AGREE_STARPLACE (clif_parse_FeelSaveOk,
        // 15651). roBrowserLegacy registers the packet only
        // (PacketRegister.js:333). Shown as a yes / no menu with
        // MSI_STARPLACE_ACCEPT (msgstringtable 1028); no answer sends
        // nothing, as rathena then keeps nothing.
        if (p.size() < 3 || p[2] > 2) return true;
        starplace_ = p[2];
        menu(starplace_menu_id, msg(1028, "被指定一次的話再也不能更改了! 請問你要把這張地圖做為指定嗎?"), {"是", "否"});
        return true;
    }
    case zc_notify_exp2: { // Entity.js onNotifyExp uses msg 1613 / 1614, half a sentence in twRO ("%d'經驗值"); 487 / 488 are whole.
        const auto amount = i64(p, 6);
        const auto var = u16(p, 14);
        const auto type = u16(p, 16);
        if (type == 0 && (var == 1 || var == 2)) {
            say(replace(msg(var == 1 ? 487 : 488, var == 1 ? "取得%d經驗值" : "取得%d職業經驗值"), "%d", std::to_string(amount)),
                info);
        } else if (type == 1 && (var == 1 || var == 2)) {
            say(std::string(var == 1 ? "任務獲得 Base 經驗值：" : "任務獲得 Job 經驗值：") + std::to_string(amount),
                {164, 66, 220, 255});
        }
        return true;
    }
    case zc_mvp_getting_item: // Entity.js onEntityMvpRewardItemMessage, msg 143.
        say(msg(143, "MVP 道具：") + " #" + std::to_string(u32(p, 2)), blue);
        return true;
    case zc_boss_info: { // Entity.js onMarkMvp (the minimap cross is entity_fx's).
        // minimap-markers: twRO msgstringtable.csv 1223 MSI_NOTFIND_BOSSMON,
        // 1225 MSI_SHOW_POSITION_OF_BOSSMON (the first answer,
        // BOSS_INFO_ALIVE_WITHMSG) and 1224 MSI_APPEARANCE_TIME_OF_BOSSMON
        // (BOSS_INFO_DEAD, minHours.W 11 / minMinutes.W 13), as openkore Receive.pm
        // boss_map_info splits the types. Type 1 comes every interval of
        // SC_BOSSMAPINFO (rathena status.cpp) and only moves the mark; before
        // 2026-12-19 it printed a line each time.
        const std::uint8_t type = p.size() > 2 ? p[2] : 0;
        auto name = text(p, 19, 51);
        if (boss_name && (type == 2 || type == 3)) name = boss_name(name); // twRO mob name (2026-12-19)
        if (type == 0) say(msg(1223, "在此地區還沒有看到 Boss級魔物的痕跡"), error);
        else if (type == 2) say(replace(msg(1225, "Boss級魔物 '%s' 的位置會在小地圖上顯示"), "%s", name), announce);
        else if (type == 3) {
            auto line = replace(msg(1224, "Boss級魔物 '%s'(甲)在 %d小時 %d分鐘後會登場"), "%s", name);
            line = replace(line, "%d", std::to_string(u16(p, 11)));
            say(replace(line, "%d", std::to_string(u16(p, 13))), announce);
        }
        return true;
    }
    case zc_recover_penalty_overweight: // Item.js stores the percentage only.
        return true;
    case zc_progress: { // NPC.js onProgressBar: hero cast bar, then CZ_PROGRESS.
        const auto color = u32(p, 2);
        progress_on_ = true;
        progress_start_ = now_ms;
        progress_total_ = double(u32(p, 6)) * 1000.0;
        progress_color_ = color ? ro::Rgba{std::uint8_t(color >> 16), std::uint8_t(color >> 8), std::uint8_t(color), 255}
                                : ro::Rgba{90, 200, 255, 255};
        return true;
    }
    case zc_progress_cancel: // onProgressBarStop
        // The server waits for CZ_PROGRESS here too (clif_parse_progressbar, "Check if the progress was canceled"):
        // without it the script never ends and every NPC answers "busy".
        if (progress_on_) outbox_.push_back(only(cz_progress));
        progress_on_ = false;
        return true;
    case zc_ack_status_gm: { // Main.js onGMCheckStatus (stats of /check NAME)
        static constexpr const char* names[] = {"STR", "AGI", "VIT", "INT", "DEX", "LUK"};
        std::string line;
        for (int i = 0; i < 6; ++i) {
            line += std::string(i ? "  " : "") + names[i] + " " + std::to_string(p.size() > std::size_t(2 + i * 2) ? p[2 + i * 2] : 0) +
                    "+" + std::to_string(p.size() > std::size_t(3 + i * 2) ? p[3 + i * 2] : 0);
        }
        say(line, info);
        say("ATK " + std::to_string(u16(p, 14)) + "+" + std::to_string(u16(p, 16)) + "  MATK " + std::to_string(u16(p, 20)) +
                "~" + std::to_string(u16(p, 18)) + "  DEF " + std::to_string(u16(p, 22)) + "+" + std::to_string(u16(p, 24)) +
                "  MDEF " + std::to_string(u16(p, 26)) + "+" + std::to_string(u16(p, 28)),
            info);
        say("HIT " + std::to_string(u16(p, 30)) + "  FLEE " + std::to_string(u16(p, 32)) + "+" + std::to_string(u16(p, 34)) +
                "  CRI " + std::to_string(u16(p, 36)) + "  ASPD " + std::to_string(u16(p, 38)) + "+" + std::to_string(u16(p, 40)),
            info);
        return true;
    }
    default: return false;
    }
}

bool CoverageExtras::command(const std::string& line, const Hero& hero) {
    const auto c = parse_chat_command(line);
    const auto& hero_name = hero.name;
    // CZ_CHANGE_DIRECTION2: headDir, then the server direction
    // (PacketStructure.js servDirection = [4, 3, 2, 1, 0, 7, 6, 5]).
    const auto change_direction = [&](unsigned sprite_dir) {
        static constexpr std::uint8_t server[]{4, 3, 2, 1, 0, 7, 6, 5};
        ro::protocol::Bytes b = only(cz_change_direction);
        put16(b, std::uint16_t(head_dir_));
        b.push_back(server[sprite_dir % 8]);
        outbox_.push_back(b);
    };
    using K = ChatCommand::Kind;
    switch (c.kind) {
    case K::none: return false;
    case K::who: outbox_.push_back(only(cz_req_user_count)); break;
    case K::memo: outbox_.push_back(only(cz_remember_warppoint)); break;
    case K::where: say(map_titles::of(hero.map) + "：" + std::to_string(hero.x) + ", " + std::to_string(hero.y), info); break;
    case K::ex:
        outbox_.push_back(encode_whisper_setting(c.text, 0));
        whisper_names_.push_back(c.text);
        break;
    case K::in:
        outbox_.push_back(encode_whisper_setting(c.text, 1));
        whisper_names_.push_back(c.text);
        break;
    case K::ex_list: outbox_.push_back(only(cz_req_whisper_list)); break;
    case K::in_usage: say(msg(44, "/in 名稱：接受某人的悄悄話"), info); break;
    case K::exall:
    case K::inall: {
        ro::protocol::Bytes b = only(cz_setting_whisper_state);
        b.push_back(c.kind == K::inall ? 1 : 0);
        outbox_.push_back(b);
        break;
    }
    case K::ranking: {
        ro::protocol::Bytes b = only(cz_req_ranking);
        b.push_back(std::uint8_t(c.value));
        b.push_back(0);
        outbox_.push_back(b);
        break;
    }
    case K::doridori:
        // ProcessCommand.js doridori: shake the head; five times within
        // 1.5 to 3 s while sitting also sends CZ_DORIDORI (the recovery bonus).
        head_dir_ = head_dir_ == 1 ? 2 : 1;
        change_direction(hero.direction);
        if (hero.sitting) {
            dori_times_.push_back(hero.now_ms);
            while (dori_times_.size() > 5) dori_times_.pop_front();
            if (dori_times_.size() == 5) {
                const double span = dori_times_.back() - dori_times_.front();
                if (span > 1500 && span < 3000) {
                    outbox_.push_back(only(cz_doridori));
                    dori_times_.clear();
                }
            }
        }
        break;
    case K::bangbang:
    case K::bingbing: {
        const unsigned dir = (hero.direction + (c.kind == K::bangbang ? 1u : 7u)) % 8;
        change_direction(dir);
        turn_ = dir;
        break;
    }
    case K::broadcast:
    case K::localbroadcast:
        outbox_.push_back(encode_broadcast(c.kind == K::broadcast ? cz_broadcast : cz_localbroadcast,
                                           c.with_name ? hero_name + " : " + c.text : c.text));
        break;
    case K::mapmove: outbox_.push_back(encode_moveto_map(c.text, c.value, c.value2)); break;
    case K::shift: outbox_.push_back(with_name(cz_shift, c.text)); break;
    case K::summon: outbox_.push_back(with_name(cz_recall_gid, c.text)); break;
    case K::recall: outbox_.push_back(with_name(cz_recall, c.text)); break;
    case K::remove: outbox_.push_back(with_name(cz_remove_aid, c.text)); break;
    case K::check: outbox_.push_back(with_name(cz_req_status_gm, c.text)); break;
    case K::item: outbox_.push_back(with_name(cz_item_create, c.text)); break;
    case K::hide: { // StatusState.EffectState.INVISIBLE = 0x40
        ro::protocol::Bytes b = only(cz_change_effectstate);
        put32(b, 0x40);
        outbox_.push_back(b);
        break;
    }
    case K::kill: {
        ro::protocol::Bytes b = only(cz_disconnect_character);
        put32(b, std::uint32_t(std::stoul(c.text)));
        outbox_.push_back(b);
        break;
    }
    case K::killall: outbox_.push_back(only(cz_disconnect_all_character)); break;
    case K::resetstate:
    case K::resetskill: {
        ro::protocol::Bytes b = only(cz_reset);
        put16(b, c.kind == K::resetskill ? 1 : 0);
        outbox_.push_back(b);
        break;
    }
    }
    return true;
}

void CoverageExtras::choose(std::uint32_t id, std::uint8_t choice) {
    if (id == warp_menu_id) {
        // Skill.js: mapName[index - 1] || 'cancel' (the last option is Cancel).
        const std::size_t at = choice >= 1 ? std::size_t(choice - 1) : warp_maps_.size();
        outbox_.push_back(encode_select_warppoint(warp_skill_, at < warp_maps_.size() ? warp_maps_[at] : "cancel"));
    } else if (id == autospell_menu_id) {
        // ItemSelection: index >= -1 is sent (-1 = cancelled).
        ro::protocol::Bytes b;
        put16(b, cz_selectautospell);
        const std::size_t at = choice >= 1 ? std::size_t(choice - 1) : autospell_skills_.size();
        put32(b, at < autospell_skills_.size() ? autospell_skills_[at] : 0xffffffffu);
        outbox_.push_back(b);
    } else if (id == starplace_menu_id) {
        // CZ_AGREE_STARPLACE 0254 <which>.B, only for "yes" (choice 1).
        if (choice == 1 && starplace_) {
            ro::protocol::Bytes b;
            put16(b, cz_agree_starplace);
            b.push_back(*starplace_);
            outbox_.push_back(b);
        }
        starplace_.reset();
    } else if (id == skill_select_menu_id) {
        ro::protocol::Bytes b;
        put16(b, cz_skill_select_response);
        put32(b, std::uint32_t(select_flag_));
        const std::size_t at = choice >= 1 ? std::size_t(choice - 1) : select_skills_.size();
        put16(b, at < select_skills_.size() ? select_skills_[at] : 0xffff);
        outbox_.push_back(b);
    }
}

void CoverageExtras::tick(double now_ms) {
    if (progress_on_ && now_ms - progress_start_ >= progress_total_) {
        progress_on_ = false;
        outbox_.push_back(only(cz_progress));
    }
}

std::optional<CoverageExtras::Progress> CoverageExtras::progress(double now_ms) const {
    if (!progress_on_ || progress_total_ <= 0) return std::nullopt;
    return Progress{float(std::clamp((now_ms - progress_start_) / progress_total_, 0.0, 1.0)), progress_color_};
}
