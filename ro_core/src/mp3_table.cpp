#include "ro/mp3_table.hpp"

#include <cctype>

namespace ro {

namespace {

// JS String.prototype.trim for the ASCII whitespace this file can hold.
std::string trim(std::string_view text) {
    const auto space = [](char c) { return c == ' ' || c == '\t' || c == '\r' || c == '\n' || c == '\v' || c == '\f'; };
    while (!text.empty() && space(text.front())) text.remove_prefix(1);
    while (!text.empty() && space(text.back())) text.remove_suffix(1);
    return std::string(text);
}

bool word(char c) { return std::isalnum(static_cast<unsigned char>(c)) || c == '_'; }

char lower(char c) { return char(std::tolower(static_cast<unsigned char>(c))); }

} // namespace

std::map<std::string, std::string> parse_mp3_name_table(std::string_view text) {
    // TableLoader.js: ('\n' + data).replace(/\n(\/\/[^\n]+)/g, '') removes the
    // newline and the comment after it, up to (not including) the next '\n'.
    std::string content = "\n";
    content.append(text);
    std::string kept;
    kept.reserve(content.size());
    for (std::size_t i = 0; i < content.size();) {
        if (content[i] == '\n' && i + 3 < content.size() && content.compare(i + 1, 2, "//") == 0 &&
            content[i + 3] != '\n') {
            i += 3;
            while (i < content.size() && content[i] != '\n') ++i;
            continue;
        }
        kept.push_back(content[i++]);
    }
    // content.split('#'), then pairs: a pair is handed over when the next one
    // starts, so a trailing unpaired piece (after the last '#') is dropped.
    std::map<std::string, std::string> table;
    std::string key, value;
    std::size_t index = 0, start = 0;
    for (;;) {
        const auto end = kept.find('#', start);
        const std::string piece = trim(std::string_view(kept).substr(start, end == std::string::npos ? std::string::npos : end - start));
        if (index % 2 == 0) {
            if (index) table[key] = value;
            key = piece;
        } else {
            value = piece;
        }
        ++index;
        if (end == std::string::npos) break;
        start = end + 1;
    }
    return table;
}

std::map<std::string, std::string> parse_mp3_name_table(std::span<const std::byte> bytes) {
    return parse_mp3_name_table(std::string_view(reinterpret_cast<const char*>(bytes.data()), bytes.size()));
}

std::string bgm_file_name(std::string_view value) {
    std::string folded;
    for (const char c : value) folded.push_back(lower(c));
    if (folded.find("bgm") == std::string::npos) return std::string(value);
    // First match of /\w+\.mp3/i: the leftmost start that is followed by
    // word characters, then ".mp3".
    for (std::size_t i = 0; i < value.size(); ++i) {
        if (!word(value[i])) continue;
        std::size_t j = i;
        while (j < value.size() && word(value[j])) ++j;
        // Backtracking: \w+ can give back characters, but '.' is not a word
        // character, so the only candidate end is j.
        if (j + 4 <= value.size() && value[j] == '.' && lower(value[j + 1]) == 'm' && lower(value[j + 2]) == 'p' &&
            value[j + 3] == '3') {
            return std::string(value.substr(i, j + 4 - i));
        }
    }
    return {};
}

std::string map_bgm_file(const std::map<std::string, std::string>& table, std::string_view map) {
    const auto found = table.find(std::string(map) + ".rsw");
    if (found == table.end()) return "01.mp3";
    // BGM.play((mapInfo && mapInfo.mp3) || '01.mp3'): an empty value falls back too.
    if (found->second.empty()) return "01.mp3";
    return bgm_file_name(found->second);
}

} // namespace ro
