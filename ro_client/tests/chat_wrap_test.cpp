// ui/chat_wrap.hpp: the same pieces as from drawing every beginning of the line, in a fraction of the time.
#include "ui/chat_wrap.hpp"

#include <chrono>
#include <iostream>

namespace ui {
float detail_scale() { return 0; } // no sharper copy (ui_scale.cpp)
} // namespace ui

namespace {
// The way it was: every beginning of the rest is drawn for its width.
std::vector<std::string> drawn(const TextRenderer& text, const std::string& line, int width) {
    std::vector<std::string> pieces;
    std::size_t start = 0;
    while (start < line.size()) {
        std::size_t end = start, fits = start;
        while (end < line.size()) {
            end = std::min(line.size(), end + sequence_length(static_cast<unsigned char>(line[end])));
            if (int(text.render(line.substr(start, end - start), 13, {255, 255, 255, 255}).image.width) > width) break;
            fits = end;
        }
        if (fits == start) fits = end;
        pieces.push_back(line.substr(start, fits - start));
        start = fits;
    }
    if (pieces.empty()) pieces.emplace_back();
    return pieces;
}
double ms_since(std::chrono::steady_clock::time_point begin) {
    return std::chrono::duration<double, std::milli>(std::chrono::steady_clock::now() - begin).count();
}
} // namespace

int main() {
    const auto font = TextRenderer::find_system_font();
    if (!font) {
        std::cout << "chat_wrap_test: no system font, skipped\n";
        return 0;
    }
    const TextRenderer text(*font);
    const std::vector<std::string> lines{
        "",
        "Hi",
        "WWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWW",
        "你撿到了 蘋果 3 個。 AVAVAVAV To Yo 波利島 (120, 88)，經驗值 +1,234，職業經驗值 +567，剩下 98 % 才升級",
        "\xff\xfe broken bytes \x80 and on they go until the line is much longer than the box can show in one piece",
    };
    int failures = 0;
    double before = 0, after = 0;
    for (const int width : {3, 40, 200, 458}) {
        for (const auto& line : lines) {
            auto begin = std::chrono::steady_clock::now();
            const auto wanted = drawn(text, line, width);
            before += ms_since(begin);
            begin = std::chrono::steady_clock::now();
            const auto got = wrap_chat(text, line, width);
            after += ms_since(begin);
            if (got != wanted) std::cerr << "FAILED: width " << width << ", line " << line << '\n', ++failures;
        }
    }
    std::cout << "drawn " << before << " ms, measured " << after << " ms\n";
    if (!failures) std::cout << "chat_wrap_test: all passed\n";
    return failures ? 1 : 0;
}
