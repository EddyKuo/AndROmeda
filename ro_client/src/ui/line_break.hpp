#pragma once

// Where a line of Chinese may end. A character that closes something ("。", "，", "」", "%") does not begin a
// line, one that opens ("「", "（") does not end one, and a number or an English word stays in one piece:
// "P.ATK+15" was drawn as "P.ATK+1" and "5". docs/3-features/34-text/344-client-text.md §2.

#include <cstddef>
#include <string>
#include <string_view>
#include <vector>

namespace line_break {

namespace detail {
[[nodiscard]] constexpr bool one_of(std::string_view all, std::string_view glyph) {
    if (glyph.empty()) return false;
    // Whole characters: none of the UTF-8 sequences here is a part of another.
    return all.find(glyph) != std::string_view::npos;
}
[[nodiscard]] constexpr bool continues(char c) { return (static_cast<unsigned char>(c) & 0xc0) == 0x80; }
[[nodiscard]] constexpr bool word(std::string_view glyph) {
    return glyph.size() == 1 && static_cast<unsigned char>(glyph[0]) > ' ' && static_cast<unsigned char>(glyph[0]) < 0x7f;
}
} // namespace detail

// Characters that stay with the one before them, and those that stay with the one after.
[[nodiscard]] constexpr bool never_first(std::string_view glyph) {
    return detail::one_of("。，、；：？！」』）】〉》〕％…‧·～.,;:?!)]}%", glyph);
}
[[nodiscard]] constexpr bool never_last(std::string_view glyph) { return detail::one_of("「『（【〈《〔([{", glyph); }

// `line` is full and `next` would come after it: the byte at which the line is cut, so that the rest begins the
// next line. The whole line when it may end as it is, or when no better place is near.
[[nodiscard]] inline std::size_t cut(std::string_view line, std::string_view next) {
    constexpr int farthest = 16; // characters; a longer word is broken where the line ends
    std::string_view right = next;
    std::size_t at = line.size();
    for (int back = 0; back <= farthest && at > 0; ++back) {
        std::size_t begin = at - 1;
        while (begin > 0 && detail::continues(line[begin])) --begin;
        const auto left = line.substr(begin, at - begin);
        if (!never_first(right) && !never_last(left) && !(detail::word(left) && detail::word(right))) return at;
        right = left;
        at = begin;
    }
    return line.size();
}

// Where the rows of `text` begin, the first one at 0. `fits(part)` says whether a part has room in one row; a
// space at which a row ends is not carried to the next one.
template <class Fits>
[[nodiscard]] std::vector<std::size_t> rows(std::string_view text, const Fits& fits) {
    std::vector<std::size_t> starts{0};
    for (std::size_t at = 0; at < text.size();) {
        std::size_t end = at + 1;
        while (end < text.size() && detail::continues(text[end])) ++end;
        while (at > starts.back() && !fits(text.substr(starts.back(), end - starts.back()))) {
            const auto next = text.substr(at, end - at);
            starts.push_back(next == " " ? end : starts.back() + cut(text.substr(starts.back(), at - starts.back()), next));
        }
        at = end;
    }
    if (starts.size() > 1 && starts.back() >= text.size()) starts.pop_back(); // a space at the very end
    return starts;
}

} // namespace line_break
