#include "world/map_alias.hpp"

#include <cctype>
#include <iostream>
#include <string_view>

namespace {
std::string lower(std::string_view text) {
    std::string out(text);
    for (auto& c : out) c = char(std::tolower(static_cast<unsigned char>(c)));
    return out;
}
} // namespace

// "key#value#" rows; lines starting with "//" are comments.
std::map<std::string, std::string> parse_map_aliases(std::string_view text) {
    std::map<std::string, std::string> table;
    std::size_t start = 0;
    while (start < text.size()) {
        auto end = text.find('\n', start);
        if (end == std::string_view::npos) end = text.size();
        auto line = text.substr(start, end - start);
        start = end + 1;
        if (!line.empty() && line.back() == '\r') line.remove_suffix(1);
        if (line.starts_with("//")) continue;
        const auto first = line.find('#');
        if (first == std::string_view::npos) continue;
        const auto second = line.find('#', first + 1);
        const auto value = line.substr(first + 1, second == std::string_view::npos ? std::string_view::npos
                                                                                  : second - first - 1);
        if (first == 0 || value.empty()) continue;
        table.emplace(lower(line.substr(0, first)), lower(value));
    }
    return table;
}

std::string map_files_of(const ro::Vfs& files, const std::string& name) {
    // refactor-review P2: read from the VFS given each time (a map change and
    // the minimap's picture; ~4,000 rows) instead of a process-wide copy of
    // the first VFS's table.
    std::map<std::string, std::string> table;
    if (const auto bytes = files.read("data/resnametable.txt")) {
        table = parse_map_aliases(std::string_view(reinterpret_cast<const char*>(bytes->data()), bytes->size()));
    }
    const auto found = table.find(lower(name) + ".rsw");
    if (found == table.end() || !found->second.ends_with(".rsw")) return name;
    auto target = found->second.substr(0, found->second.size() - 4);
    std::cerr << "map alias: " << name << " uses " << target << " (data/resnametable.txt)\n";
    return target;
}
