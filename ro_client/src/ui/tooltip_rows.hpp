#pragma once

// The text of a tooltip in rows that fit beside the mouse. The box itself draws each line whole (ui::tooltip): a
// skill's description of 180 characters ran off the screen.

#include "render/text.hpp"
#include "ui/line_break.hpp"

#include <cstddef>
#include <string>
#include <string_view>
#include <vector>

namespace ui {

// `lines` broken to `width` pixels (13 px text), at most `max_rows` rows; with more, the last one is `note`.
[[nodiscard]] inline std::vector<std::string> tooltip_rows(const TextRenderer& text, const std::vector<std::string>& lines,
                                                           int width, std::size_t max_rows, const std::string& note) {
    std::vector<std::string> rows;
    for (const auto& line : lines) {
        if (line.empty()) { // a row of its own, with the height of one
            rows.emplace_back(" ");
            continue;
        }
        const auto starts = line_break::rows(line, [&](std::string_view part) { return text.measure(part, 13) <= width; });
        for (std::size_t i = 0; i < starts.size(); ++i) {
            const auto end = i + 1 < starts.size() ? starts[i + 1] : line.size();
            rows.push_back(line.substr(starts[i], end - starts[i]));
        }
    }
    if (max_rows > 0 && rows.size() > max_rows) {
        rows.resize(max_rows - 1);
        rows.push_back(note);
    }
    return rows;
}

} // namespace ui
