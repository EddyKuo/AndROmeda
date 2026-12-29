// ui/chat_wrap.hpp: the same pieces as from drawing every beginning of the line, in a fraction of the time.
#include "ui/chat_wrap.hpp"
#include "ui/tooltip_rows.hpp"

#include <chrono>
#include <iostream>
#include <string>
#include <utility>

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
        else if (fits < line.size()) {
            const auto n = sequence_length(static_cast<unsigned char>(line[fits]));
            fits = start + line_break::cut(line.substr(start, fits - start), line.substr(fits, n));
        }
        pieces.push_back(line.substr(start, fits - start));
        start = fits;
    }
    if (pieces.empty()) pieces.emplace_back();
    return pieces;
}
double ms_since(std::chrono::steady_clock::time_point begin) {
    return std::chrono::duration<double, std::milli>(std::chrono::steady_clock::now() - begin).count();
}

// The cut of a full line, as "first|rest".
std::string cut(std::string line, const std::string& next) { return line.insert(line_break::cut(line, next), "|") + next; }

int line_breaks() {
    const std::pair<std::string, std::string> cases[]{
        {cut("防禦力增加", "了"), "防禦力增加|了"},         // Chinese breaks anywhere
        {cut("防禦力增加了", "。"), "防禦力增加|了。"},       // no line begins with a full stop
        {cut("P.ATK+1", "5"), "P.ATK+1|5"},              // nothing but one word: where the line ends
        {cut("階級時，P.ATK+1", "5"), "階級時，|P.ATK+15"}, // a number stays whole
        {cut("10秒內STR+100", "。"), "10秒內|STR+100。"},
        {cut("搭配「", "威"), "搭配|「威"},                 // "「" goes along
        {cut("Hello wor", "l"), "Hello |worl"},
        {cut("abcdefghijklmnopqrstuvwxyz", "0"), "abcdefghijklmnopqrstuvwxyz|0"},
    };
    int failures = 0;
    for (const auto& [got, wanted] : cases) {
        if (got != wanted) std::cerr << "FAILED: " << got << ", wanted " << wanted << '\n', ++failures;
    }
    // Whole texts in rows of `room` bytes, "/" between them (the descriptions of items and skills, the equipment
    // window): the cases seen in the description of item 470291.
    const auto rows = [](const std::string& text, std::size_t room) {
        const auto starts = line_break::rows(text, [room](std::string_view part) { return part.size() <= room; });
        std::string out;
        for (std::size_t i = 0; i < starts.size(); ++i) {
            const auto end = i + 1 < starts.size() ? starts[i + 1] : text.size();
            out += (i ? "/" : "") + text.substr(starts[i], end - starts[i]);
        }
        return out;
    };
    const std::pair<std::string, std::string> texts[]{
        {rows("", 9), ""},
        {rows("短劍", 9), "短劍"},
        {rows("秒內STR+100。", 13), "秒內/STR+100。"},
        {rows("MHP再+15%，P.ATK+15，傷害", 21), "MHP再+15%，/P.ATK+15，傷害"},
        {rows("one two three", 7), "one two /three"},
        {rows("one two ", 7), "one two "},
        {rows("abcdefghijklmnopqrstuvwxyz", 10), "abcdefghij/klmnopqrst/uvwxyz"},
    };
    for (const auto& [got, wanted] : texts) {
        if (got != wanted) std::cerr << "FAILED: rows " << got << ", wanted " << wanted << '\n', ++failures;
    }
    return failures;
}
} // namespace

int main() {
    if (const int failures = line_breaks()) return failures;
    const auto font = TextRenderer::find_system_font();
    if (!font) {
        std::cout << "chat_wrap_test: no system font, skipped\n";
        return 0;
    }
    const TextRenderer text(*font);
    // A tooltip: no row wider than asked for, an empty line keeps its row, the rest is behind the note.
    std::string longest;
    for (int i = 0; i < 20; ++i) longest += "使用偽裝戰術的同時，SP會減少3%。";
    const auto tip = ui::tooltip_rows(text, {"系列：主動", "", longest}, 300, 8, "more");
    bool narrow = tip.size() == 8 && tip[0] == "系列：主動" && tip[1] == " " && tip.back() == "more";
    for (const auto& row : tip) narrow = narrow && text.measure(row, 13) <= 300;
    if (!narrow) return std::cerr << "FAILED: tooltip rows\n", 1;
    if (ui::tooltip_rows(text, {"a", "b"}, 300, 2, "more").size() != 2) return std::cerr << "FAILED: a full tooltip\n", 1;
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
