#include "windows/item_tooltip.hpp"
#include "locale/fallback_names.hpp"

#include <cctype>

namespace item_tooltip {

namespace {

bool hex6(const std::string& s, std::size_t at) {
    if (at + 6 > s.size()) return false;
    for (std::size_t i = at; i < at + 6; ++i) {
        if (!std::isxdigit(static_cast<unsigned char>(s[i]))) return false;
    }
    return true;
}

// ^RRGGBB colour codes (iteminfo descriptions, as npc_markup.hpp reads them
// in NPC text) taken out; the tooltip draws one colour.
std::string strip_colours(const std::string& line) {
    std::string out;
    out.reserve(line.size());
    for (std::size_t i = 0; i < line.size(); ++i) {
        if (line[i] == '^' && hex6(line, i + 1)) {
            i += 6;
            continue;
        }
        out += line[i];
    }
    return out;
}

std::string upper(std::string s) {
    for (auto& c : s) c = char(std::toupper(static_cast<unsigned char>(c)));
    return s;
}

bool blank(const std::string& s) {
    for (const char c : s) {
        if (!std::isspace(static_cast<unsigned char>(c))) return false;
    }
    return true;
}

} // namespace

std::string strip_links(const std::string& line) {
    static constexpr const char* tags[]{"NAVI", "URL", "ITEM", "ITEMLINK", "TIPBOX", "B", "I", "FONT"};
    std::string out;
    out.reserve(line.size());
    for (std::size_t i = 0; i < line.size();) {
        if (line[i] != '<') {
            out += line[i++];
            continue;
        }
        const auto close = line.find('>', i);
        if (close == std::string::npos) {
            out.append(line, i, std::string::npos);
            break;
        }
        // The tag's name: after "<" or "</", up to a space or ">".
        std::size_t at = i + 1 + (i + 1 < line.size() && line[i + 1] == '/');
        std::size_t end = at;
        while (end < close && line[end] != ' ' && line[end] != '=') ++end;
        const auto name = upper(line.substr(at, end - at));
        if (name == "INFO" && line[i + 1] != '/') {
            // <INFO>map,x,y...</INFO>: the link target, not shown.
            const auto stop = upper(line).find("</INFO>", close);
            i = stop == std::string::npos ? line.size() : stop + 7;
            continue;
        }
        bool known = name == "INFO";
        for (const char* tag : tags) known = known || name == tag;
        // Only <font ...> has more than its name: "<item name or ID>" is text.
        if (name != "FONT" && end != close) known = false;
        if (known) {
            i = close + 1;
            continue;
        }
        out.append(line, i, close + 1 - i); // "<Alt + S>": text
        i = close + 1;
    }
    return out;
}

std::vector<std::string> description_lines(const std::string& description, std::size_t max_lines) {
    std::vector<std::string> lines;
    std::size_t at = 0;
    while (at <= description.size()) {
        auto end = description.find('\n', at);
        if (end == std::string::npos) end = description.size();
        auto line = strip_colours(strip_links(description.substr(at, end - at)));
        if (!line.empty() && line.back() == '\r') line.pop_back();
        // A lone "_" is the separator line of iteminfo descriptions
        // (before the weight / level rows): a blank row here.
        if (line == "_") line.clear();
        lines.push_back(std::move(line));
        at = end + 1;
    }
    while (!lines.empty() && blank(lines.back())) lines.pop_back();
    while (!lines.empty() && blank(lines.front())) lines.erase(lines.begin());
    if (max_lines > 0 && lines.size() > max_lines) {
        lines.resize(max_lines - 1);
        lines.emplace_back(more_note);
    }
    return lines;
}

std::vector<std::string> head_lines(const Item& item) {
    std::vector<std::string> lines;
    // "+7 [A] name": refine, then the grade's letter, as roBrowserLegacy
    // src/DB/Items/ItemDatabase.js getItemName (lines 958-965) builds it.
    static constexpr const char* grades[]{"", "D", "C", "B", "A"};
    const auto grade = item.grade > 0 && item.grade < 5 ? std::string("[") + grades[item.grade] + "] " : std::string{};
    lines.push_back((item.refine ? "+" + std::to_string(item.refine) + " " : std::string{}) + grade + item.name +
                    (item.amount > 1 ? " x" + std::to_string(item.amount) : ""));
    if (!item.identified) lines.emplace_back("未鑑定");
    if (!item.cards.empty()) {
        std::string line = "卡片：";
        for (std::size_t i = 0; i < item.cards.size(); ++i) line += (i ? "、" : "") + item.cards[i];
        lines.push_back(std::move(line));
    }
    if (!item.options.empty()) lines.emplace_back(options_title);
    for (const auto& option : item.options) lines.push_back("  " + option);
    if (item.in_equip_window) {
        lines.emplace_back("雙擊脫下");
    } else if (item.stored) {
        lines.emplace_back("雙擊取出");
    } else {
        if (item.worn) lines.emplace_back("已裝備");
        if (item.usable) lines.emplace_back("雙擊使用");
        if (item.card) lines.emplace_back("雙擊插卡");
    }
    return lines;
}

std::vector<std::uint32_t> card_ids(const std::array<std::uint32_t, 4>& cards) {
    std::vector<std::uint32_t> out;
    if (cards[0] == 0x00ff || cards[0] == 0x00fe || cards[0] == 0x0100) return out;
    for (const auto card : cards) {
        if (card) out.push_back(card);
    }
    return out;
}

std::uint32_t named_after(const std::array<std::uint32_t, 4>& cards) {
    if (cards[0] != 0x00ff && cards[0] != 0x00fe) return 0;
    return (cards[3] & 0xffff) << 16 | (cards[2] & 0xffff);
}

std::string named(std::uint32_t item_id, const std::array<std::uint32_t, 4>& cards, const std::string& name,
                  const std::string& owner, const MessageText& message) {
    if (!named_after(cards)) return name;
    const auto who = owner.empty() ? std::string("不明") : owner;
    constexpr std::uint32_t bridegroom_ring = 2634, bride_ring = 2635; // rathena pc.hpp WEDDING_RING_M / WEDDING_RING_F
    if (item_id == bridegroom_ring || item_id == bride_ring) return who + name;
    struct Row {
        std::size_t id;
        const char* text;
    };
    if (cards[0] == 0x00fe) return who + message(450, "製造物品") + " " + name;
    static constexpr Row elements[]{{450, "製造物品"}, {452, "製造冰屬性物品"}, {454, "製造地屬性物品"}, {451, "製造火屬性物品"}, {453, "製造風屬性物品"}};
    const auto strength = cards[1];
    const auto element = strength % 10 < std::size(elements) ? strength % 10 : 0;
    std::string out;
    if (strength >= 3840) out = message(461, "三級強悍") + " ";
    else if (strength >= 2560) out = message(460, "二級強悍") + " ";
    else if (strength >= 1024) out = message(459, "一級強悍") + " ";
    return out + who + message(elements[element].id, elements[element].text) + " " + name;
}

std::vector<Socket> sockets(const std::array<std::uint32_t, 4>& cards, int card_slots,
                            const std::function<std::string(std::uint32_t)>& name,
                            const std::function<std::string(std::uint32_t)>& description) {
    std::vector<Socket> out;
    if (card_ids(cards).empty()) return out;
    for (std::size_t slot = 0; slot < cards.size(); ++slot) {
        const auto id = cards[slot];
        if (!id) continue;
        Socket socket;
        socket.enchant = int(slot) >= card_slots;
        if (name) socket.name = name(id);
        if (socket.name.empty()) socket.name = fallback_names::item(id);
        if (description) {
            for (auto& line : description_lines(description(id), 0)) {
                if (blank(line) || line == socket.name || line == socket.name + "。" || line + "。" == socket.name) continue;
                const auto row = [&](std::string_view label) { return line.starts_with(label); };
                if (row("系列") || row("裝備 :") || row("裝備:") || row("裝備：") || row("裝備於") || row("裝備位置") || row("裝置 :") ||
                    row("重量"))
                    continue;
                socket.effects.push_back(std::move(line));
            }
        }
        out.push_back(std::move(socket));
    }
    return out;
}

std::string socket_title(const Socket& socket) { return (socket.enchant ? "附魔：" : "卡片：") + socket.name; }

std::vector<std::string> option_lines(const ro::protocol::ItemOptions& options, const OptionText& text) {
    std::vector<std::string> out;
    for (const auto& option : options) {
        if (!option.index) continue;
        const auto value = std::to_string(option.value);
        const auto pattern = text ? text(option.index) : std::string{};
        if (pattern.empty()) {
            // An option of the server that twRO's table does not have.
            out.push_back("第 " + std::to_string(option.index) + " 號屬性 " + value);
            continue;
        }
        std::string line;
        for (std::size_t i = 0; i < pattern.size(); ++i) {
            const char next = pattern[i] == '%' && i + 1 < pattern.size() ? pattern[i + 1] : '\0';
            if (next == 'd') line += value, ++i;
            else if (next == '%') line += '%', ++i;
            else line += pattern[i];
        }
        while (!line.empty() && line.back() == ' ') line.pop_back();
        out.push_back(std::move(line));
    }
    return out;
}

Item item_of(const Source& source, const std::function<std::string(std::uint32_t)>& name, const OptionText& option_text) {
    Item item;
    item.name = name ? name(source.item_id) : std::string{};
    if (item.name.empty()) item.name = fallback_names::item(source.item_id);
    item.refine = source.refine;
    item.amount = source.amount;
    item.identified = source.identified;
    item.options = option_lines(source.options, option_text);
    item.grade = source.grade;
    for (const auto card : card_ids(source.cards)) {
        auto card_name = name ? name(card) : std::string{};
        item.cards.push_back(card_name.empty() ? fallback_names::item(card) : std::move(card_name));
    }
    return item;
}

std::optional<Source> Spots::at(float x, float y) const {
    for (auto it = spots_.rbegin(); it != spots_.rend(); ++it) {
        if (x >= float(it->x) && y >= float(it->y) && x < float(it->x + it->w) && y < float(it->y + it->h)) {
            return it->source;
        }
    }
    return std::nullopt;
}

} // namespace item_tooltip
