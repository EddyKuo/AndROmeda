#include "windows/partials_db.hpp"

#include <algorithm>
#include <cctype>
#include <fstream>

namespace {

std::string unescape(std::string_view text) {
    std::string out;
    out.reserve(text.size());
    for (std::size_t i = 0; i < text.size(); ++i) {
        if (text[i] == '\\' && i + 1 < text.size()) {
            const char c = text[++i];
            out += c == 't' ? '\t' : c == 'n' ? '\n' : c;
        } else {
            out += text[i];
        }
    }
    return out;
}

std::uint32_t to_u32(const std::string& s) {
    try {
        return std::uint32_t(std::stoul(s));
    } catch (...) {
        return 0;
    }
}

} // namespace

std::string map_stem_lower(const std::string& name) {
    std::string out = name;
    while (!out.empty() && std::isspace(static_cast<unsigned char>(out.back()))) out.pop_back();
    std::ranges::transform(out, out.begin(), [](unsigned char c) { return char(std::tolower(c)); });
    for (const char* ext : {".gat", ".rsw", ".gnd"}) {
        if (out.ends_with(ext)) {
            out.resize(out.size() - 4);
            break;
        }
    }
    return out;
}

std::size_t PartialsDb::load(const std::filesystem::path& file) {
    std::ifstream in(file, std::ios::binary);
    if (!in) return 0;
    std::size_t rows = 0;
    std::string line;
    std::vector<std::string> f;
    while (std::getline(in, line)) {
        if (!line.empty() && line.back() == '\r') line.pop_back();
        f.clear();
        std::size_t start = 0;
        for (;;) {
            const auto tab = line.find('\t', start);
            f.push_back(unescape(std::string_view(line).substr(start, tab == std::string::npos ? std::string::npos
                                                                                               : tab - start)));
            if (tab == std::string::npos) break;
            start = tab + 1;
        }
        const auto get = [&](std::size_t i) -> std::string { return i < f.size() ? f[i] : std::string{}; };
        if (f[0] == "item") {
            // "(null)": what twRO's table has for an item without a name.
            const auto name = [&](std::size_t i) { return get(i) == "(null)" ? std::string{} : std::string(get(i)); };
            Item item{int(to_u32(get(2))), name(3), get(4), get(5), name(6), get(7), get(8)};
            items_[to_u32(get(1))] = std::move(item);
        } else if (f[0] == "map") {
            maps_[map_stem_lower(get(1))] = {get(2) == "1", get(3), get(4), get(5), get(6)};
        } else if (f[0] == "airship") {
            if (get(1) == "start") airship_start.insert(map_stem_lower(get(2)));
            else if (get(1) == "end") airship_end.insert(map_stem_lower(get(2)));
            else if (const auto id = to_u32(get(2)); id && std::ranges::find(airship_items, id) == airship_items.end()) {
                airship_items.push_back(id);
            }
        } else if (f[0] == "process") {
            process_[to_u32(get(1))] = get(2);
        } else if (f[0] == "option") {
            options_[to_u32(get(1))] = get(2);
        } else {
            continue;
        }
        ++rows;
    }
    loaded_ = rows > 0;
    return rows;
}

const PartialsDb::Item* PartialsDb::item(std::uint32_t id) const {
    const auto found = items_.find(id);
    return found == items_.end() ? nullptr : &found->second;
}

const PartialsDb::MapSign* PartialsDb::map(const std::string& name) const {
    const auto found = maps_.find(map_stem_lower(name));
    return found == maps_.end() ? nullptr : &found->second;
}

std::string PartialsDb::option(int index) const {
    const auto found = options_.find(std::uint32_t(index));
    return found == options_.end() ? std::string{} : found->second;
}

const std::string* PartialsDb::process(std::uint32_t item) const {
    const auto found = process_.find(item);
    return found == process_.end() ? nullptr : &found->second;
}
