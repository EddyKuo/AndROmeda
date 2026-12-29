#pragma once

// The free teleporter of ro_server names a map "卡米達山麓（dic_fild01）": the code tells ro-agent, which reads the
// menu, two maps of one name apart. A player gets a number instead: "卡米達山麓 1", "卡米達山麓 2"; and no code at
// all when the name is alone. Only the picture of the menu is changed, never the options themselves.

#include <functional>
#include <map>
#include <string>
#include <vector>

namespace menu_labels {

using IsMap = std::function<bool(const std::string&)>;

// "name（code）" -> "name" when the code is a map's; anything else as it is.
[[nodiscard]] inline std::string without_code(const std::string& label, const IsMap& is_map) {
    static const std::string open = "（", close = "）";
    const auto at = label.rfind(open);
    if (!is_map || at == std::string::npos || at == 0 || !label.ends_with(close)) return label;
    const auto from = at + open.size();
    return is_map(label.substr(from, label.size() - close.size() - from)) ? label.substr(0, at) : label;
}

[[nodiscard]] inline std::vector<std::string> as_drawn(const std::vector<std::string>& options, const IsMap& is_map) {
    std::vector<std::string> out;
    std::map<std::string, int> same;
    for (const auto& option : options) {
        out.push_back(without_code(option, is_map));
        ++same[out.back()];
    }
    std::map<std::string, int> number;
    for (std::size_t i = 0; i < out.size(); ++i) {
        if (out[i] != options[i] && same[out[i]] > 1) out[i] += " " + std::to_string(++number[out[i]]);
    }
    return out;
}

} // namespace menu_labels
