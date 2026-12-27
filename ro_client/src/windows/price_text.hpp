#pragma once

#include <algorithm>
#include <cctype>
#include <cstdint>
#include <string>
#include <string_view>

// What an NPC's line asks for: the largest number right before "zeny" or a lone "z", as rathena's scripts
// write prices ("Izlude -> 600 z", "Alberta Marina -> 500 Zeny.", "would cost ^FF000010000^000000 Zeny!").
// -1 when it names none. ^RRGGBB colours do not count.
[[nodiscard]] inline std::int64_t price_in_text(std::string_view text) {
    const auto is = [](int (*test)(int), char c) { return test(static_cast<unsigned char>(c)) != 0; };
    std::string s;
    for (std::size_t i = 0; i < text.size(); ++i) {
        if (text[i] == '^' && i + 6 < text.size() &&
            std::ranges::all_of(text.substr(i + 1, 6), [&](char c) { return is(std::isxdigit, c); })) {
            i += 6;
            continue;
        }
        s += char(std::tolower(static_cast<unsigned char>(text[i])));
    }
    std::int64_t best = -1;
    for (std::size_t at = s.find('z'); at != std::string::npos; at = s.find('z', at + 1)) {
        const auto rest = std::string_view(s).substr(at);
        if (!rest.starts_with("zeny") && rest.size() > 1 && is(std::isalpha, rest[1])) continue;
        std::size_t end = at;
        while (end > 0 && is(std::isspace, s[end - 1])) --end;
        std::int64_t value = 0, unit = 1;
        std::size_t i = end;
        int digits = 0;
        for (; i > 0 && digits < 12 && (is(std::isdigit, s[i - 1]) || s[i - 1] == ','); --i) {
            if (s[i - 1] == ',') continue;
            value += (s[i - 1] - '0') * unit;
            unit *= 10;
            ++digits;
        }
        if (digits) best = std::max(best, value);
    }
    return best;
}
