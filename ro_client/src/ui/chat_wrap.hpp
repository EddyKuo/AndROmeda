#pragma once

#include "render/text.hpp"
#include "ui/line_break.hpp"

#include <algorithm>
#include <string>
#include <vector>

// Byte length of the UTF-8 sequence that starts with c (1 for stray bytes).
[[nodiscard]] inline std::size_t sequence_length(unsigned char c) {
    return c < 0xc0 ? 1 : c < 0xe0 ? 2 : c < 0xf0 ? 3 : 4;
}

// Splits text into pieces whose pictures (TextRenderer::render at 13 px) are no
// wider than width pixels. Measured, not drawn: a full chat box drew some 900
// pictures for each new line (tests/chat_wrap_test.cpp).
[[nodiscard]] inline std::vector<std::string> wrap_chat(const TextRenderer& text, const std::string& line, int width) {
    constexpr int outline = 4; // render()'s room for it, both sides
    std::vector<std::string> pieces;
    std::size_t start = 0;
    while (start < line.size()) {
        std::size_t end = start, fits = start;
        while (end < line.size()) {
            end = std::min(line.size(), end + sequence_length(static_cast<unsigned char>(line[end])));
            if (text.measure(std::string_view(line).substr(start, end - start), 13) + outline > width) break;
            fits = end;
        }
        if (fits == start) fits = end; // one glyph wider than the box
        else if (fits < line.size()) {
            const auto rest = std::string_view(line).substr(fits);
            fits = start + line_break::cut(std::string_view(line).substr(start, fits - start),
                                           rest.substr(0, sequence_length(static_cast<unsigned char>(rest[0]))));
        }
        pieces.push_back(line.substr(start, fits - start));
        start = fits;
    }
    if (pieces.empty()) pieces.emplace_back();
    return pieces;
}
