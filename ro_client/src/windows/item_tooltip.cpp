#include "windows/item_tooltip.hpp"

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
    lines.push_back((item.refine ? "+" + std::to_string(item.refine) + " " : std::string{}) + item.name +
                    (item.amount > 1 ? " x" + std::to_string(item.amount) : ""));
    if (!item.identified) lines.emplace_back("未鑑定");
    if (item.in_equip_window) {
        lines.emplace_back("雙擊脫下");
    } else {
        if (item.worn) lines.emplace_back("已裝備");
        if (item.usable) lines.emplace_back("雙擊使用");
        if (item.card) lines.emplace_back("雙擊插卡");
    }
    return lines;
}

} // namespace item_tooltip
