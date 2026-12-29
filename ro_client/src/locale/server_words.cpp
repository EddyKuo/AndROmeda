#include "locale/server_words.hpp"

#include "locale/twro_text.hpp"

#include <algorithm>
#include <array>
#include <cctype>
#include <string_view>
#include <utility>

namespace server_words {
namespace {

// clif_quest_string (rathena clif.cpp); the Chinese of msgstringtable 414..423, 443..445 and 2276..2285.
constexpr std::array<std::pair<std::string_view, std::string_view>, 23> target_words{{
    {"Formless", "無形系"},        {"Undead", "不死系"},        {"Brute", "動物系"},          {"Plant", "植物系"},
    {"Insect", "昆蟲系"},          {"Fish", "魚貝系"},          {"Demon", "惡魔系"},          {"Demihuman", "人類系"},
    {"Angel", "天使系"},           {"Dragon", "龍族"},        {"Small", "小型"},          {"Medium", "中型"},
    {"Large", "大型"},           {"Neutral Element", "無屬性"}, {"Water Element", "水屬性"}, {"Earth Element", "地屬性"},
    {"Fire Element", "火屬性"},  {"Wind Element", "風屬性"}, {"Poison Element", "毒屬性"}, {"Holy Element", "聖屬性"},
    {"Shadow Element", "暗屬性"}, {"Ghost Element", "念力屬性"}, {"Undead Element", "不死屬性"},
}};

std::string target_word(const std::string& word, bool cut) {
    for (const auto& [english, chinese] : target_words) {
        if (word == english) return std::string(chinese);
    }
    if (cut && word.size() >= 3) {
        for (const auto& [english, chinese] : target_words) {
            if (english.starts_with(word)) return std::string(chinese);
        }
    }
    return word;
}

// "pay_d03_i", "1@bamq"; "Moonlight Dungeon" is a name already.
bool map_code(std::string_view word) {
    return !word.empty() && std::ranges::all_of(word, [](unsigned char c) {
        return (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_' || c == '-' || c == '@';
    });
}

bool digits(std::string_view text) {
    return !text.empty() && std::ranges::all_of(text, [](unsigned char c) { return std::isdigit(c) != 0; });
}

} // namespace

std::string name(const TwroText* table, const std::string& sent) {
    return table && !sent.empty() ? table->menu_option(sent) : sent;
}

bool any_monster(const TwroText* table, std::uint32_t mob_id, const std::string& sent) {
    constexpr std::uint32_t poring = 1002; // rathena mob.hpp MOBID_PORING
    if (mob_id != poring) return mob_id == 0;
    const auto* chinese = table ? table->monster(poring) : nullptr; // of a server whose own mob_db is in Chinese
    return sent != "Poring" && !(chinese && sent == *chinese);
}

std::string hunting_target(const TwroText* table, std::uint32_t mob_id, const std::string& sent, const MapTitle& map_title) {
    if (!any_monster(table, mob_id, sent)) {
        const auto* chinese = table ? table->monster(mob_id) : nullptr;
        return chinese ? *chinese : sent;
    }
    constexpr std::size_t sent_most = 23; // NAME_LENGTH - 1
    std::string out;
    for (std::size_t at = 0; at <= sent.size();) {
        auto end = sent.find(", ", at);
        const bool last = end == std::string::npos;
        if (last) end = sent.size();
        const auto word = sent.substr(at, end - at);
        auto shown = target_word(word, last && sent.size() == sent_most);
        if (at == 0 && shown == word && map_title && map_code(word)) shown = map_title(word);
        if (!out.empty() && !shown.empty()) out += "、";
        out += shown;
        at = last ? sent.size() + 1 : end + 2;
    }
    return out;
}

std::string guild_position(const std::string& sent) {
    if (sent == "GuildMaster") return "公會會長";
    if (sent == "Newbie") return "新進成員";
    constexpr std::string_view numbered = "Position ";
    if (sent.starts_with(numbered) && digits(std::string_view(sent).substr(numbered.size()))) {
        return "職位 " + sent.substr(numbered.size());
    }
    return sent;
}

std::string message_tags(std::string text, std::span<const std::string> rows) {
    constexpr std::string_view open = "<MSG>", close = "</MSG>";
    for (std::size_t from = 0;;) {
        const auto at = text.find(open, from);
        if (at == std::string::npos) return text;
        const auto end = text.find(close, at);
        if (end == std::string::npos) return text;
        const auto inside = text.substr(at + open.size(), end - at - open.size());
        const auto comma = inside.find(',');
        const auto number = inside.substr(0, comma);
        from = end + close.size();
        if (!digits(number) || number.size() > 5) continue;
        const auto id = std::size_t(std::stoul(number));
        if (id >= rows.size() || rows[id].empty()) continue;
        auto shown = rows[id];
        if (comma != std::string::npos) {
            for (const std::string_view field : {"%d", "%s"}) {
                if (const auto hit = shown.find(field); hit != std::string::npos) {
                    shown.replace(hit, field.size(), inside.substr(comma + 1));
                    break;
                }
            }
        }
        text.replace(at, end + close.size() - at, shown);
        from = at + shown.size();
    }
}

std::string letter(const std::string& text, std::span<const std::string> rows) {
    if (text == "Achievement Reward Mail") return "成就獎勵";
    if (text.starts_with('[') && text.ends_with("] Achievement Reward.")) return "這是完成成就的獎勵。";
    if (text == "(no message)") return "（沒有內容）";
    return message_tags(text, rows);
}

bool of_the_server(const std::string& sender, const std::string& title) {
    // No player is called "GM": a name has four letters at least.
    return title.find("<MSG>") != std::string::npos || sender == "GM";
}

} // namespace server_words
