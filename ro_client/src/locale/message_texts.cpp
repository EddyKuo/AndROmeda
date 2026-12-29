#include "locale/message_texts.hpp"

#include <unordered_map>

namespace message_texts {
namespace {

constexpr Row table[]{
#include "locale/message_texts.inc"
};

} // namespace

std::span<const Row> rows() { return table; }

std::string in_chinese(std::string row) {
    static const auto by_text = [] {
        std::unordered_map<std::string_view, std::string_view> out;
        for (const auto& [was, text] : table) out.emplace(was, text);
        return out;
    }();
    const auto end = row.find_last_not_of(" \t\r\n");
    const auto begin = row.find_first_not_of(" \t\r\n");
    if (end == std::string::npos) return row;
    const auto found = by_text.find(std::string_view(row).substr(begin, end + 1 - begin));
    return found == by_text.end() ? row : std::string(found->second);
}

} // namespace message_texts
