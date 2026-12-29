#include "ui/minimap_npcs.hpp"

#include "locale/twro_text.hpp"
#include "windows/world_info_db.hpp"

#include "ro/protocol.hpp"

#include <algorithm>
#include <cctype>
#include <cstdlib>
#include <fstream>
#include <iterator>

namespace {

std::vector<std::string_view> split_tabs(std::string_view line) {
    std::vector<std::string_view> out;
    std::size_t start = 0;
    for (;;) {
        const auto tab = line.find('\t', start);
        out.push_back(line.substr(start, tab == std::string_view::npos ? std::string_view::npos : tab - start));
        if (tab == std::string_view::npos) break;
        start = tab + 1;
    }
    return out;
}

int to_int(std::string_view s) {
    int value = 0;
    bool negative = false;
    std::size_t i = 0;
    if (i < s.size() && s[i] == '-') negative = true, ++i;
    if (i == s.size()) return 0;
    for (; i < s.size(); ++i) {
        if (s[i] < '0' || s[i] > '9') return 0;
        value = value * 10 + (s[i] - '0');
    }
    return negative ? -value : value;
}

std::string bare_map(std::string map) {
    if (map.ends_with(".gat") || map.ends_with(".rsw")) map.resize(map.size() - 4);
    return map;
}

// What the client shows of an NPC name: the part before '#' (rathena
// npc_parsename; the client hides the rest).
std::string visible(const std::string& name) { return name.substr(0, name.find('#')); }

bool same_text(const std::string& a, const std::string& b) {
    return a.size() == b.size() && std::equal(a.begin(), a.end(), b.begin(), [](char x, char y) {
               return std::tolower(static_cast<unsigned char>(x)) == std::tolower(static_cast<unsigned char>(y));
           });
}

} // namespace

std::size_t MapNpcs::load(const std::filesystem::path& file) {
    std::ifstream in(file, std::ios::binary);
    if (!in) return 0;
    std::size_t read = 0;
    std::string line;
    while (std::getline(in, line)) {
        if (!line.empty() && line.back() == '\r') line.pop_back();
        read += add_row(line) ? 1 : 0;
    }
    return read;
}

bool MapNpcs::add_row(std::string_view line) {
    const auto f = split_tabs(line);
    const auto u = [](std::string_view s) { return std::uint32_t(std::max(0, to_int(s))); };
    if (f[0] == "npc" && f.size() >= 6) {
        maps_[std::string(f[1])].npcs.push_back({u(f[2]), u(f[3]), to_int(f[4]), ro::protocol::readable_text(std::string(f[5]))});
    } else if (f[0] == "warp" && f.size() >= 8) {
        auto& warps = maps_[std::string(f[1])].warps;
        warps.push_back({u(f[2]), u(f[3]), std::string(f[4]), to_int(f[5]), to_int(f[6]), std::string(f[7])});
        if (f.size() >= 10) {
            warps.back().rx = to_int(f[8]);
            warps.back().ry = to_int(f[9]);
        }
    } else if (f[0] == "boss" && f.size() >= 4) {
        maps_[std::string(f[1])].bosses.push_back({u(f[2]), std::string(f[3])});
    } else {
        return false;
    }
    ++rows_;
    return true;
}

const MapNpcs::Map* MapNpcs::map(const std::string& name) const {
    const auto found = maps_.find(bare_map(name));
    return found == maps_.end() ? nullptr : &found->second;
}

namespace minimap_npcs {

std::vector<minimap_marks::Spot> list_spots(const MapNpcs& npcs, const WorldInfoDb& db, const TwroText* twro,
                                            const std::string& map) {
    using minimap_marks::Kind;
    std::vector<minimap_marks::Spot> out;
    const auto name = bare_map(map);
    const auto* rows = npcs.map(name);
    if (!rows) return out;
    for (const auto& npc : rows->npcs) {
        // online_units.cpp Online::localize_name: the same lookup as the NPC in sight.
        const auto* chinese = twro ? twro->npc(name, int(npc.x), int(npc.y), npc.name) : nullptr;
        out.push_back({npc.x, npc.y, Kind::navi_npc, chinese ? *chinese : visible(npc.name)});
    }
    for (const auto& warp : rows->warps) {
        auto to = warp.to_map;
        if (to.empty()) {
            // twRO fallback: a Navi_Link portal (type 200) within 2 cells.
            const auto [from, end] = db.links_by_map.equal_range(name);
            for (auto it = from; it != end && to.empty(); ++it) {
                const auto& link = db.links[it->second];
                if (link.type == 200 && std::abs(link.x - int(warp.x)) <= 2 && std::abs(link.y - int(warp.y)) <= 2) {
                    to = link.to_map;
                }
            }
        }
        out.push_back({warp.x, warp.y, Kind::warp, to.empty() ? std::string("傳送點") : "→ " + db.map_name(to)});
    }
    return out;
}

std::string boss_display(const MapNpcs& npcs, const TwroText* twro, const std::string& map, const std::string& sent) {
    const auto* rows = npcs.map(map);
    if (!twro || !rows || rows->bosses.empty()) return sent;
    // rathena map_getmob_boss (map.cpp) finds the map's boss_monster spawn.
    std::uint32_t job = 0;
    for (const auto& boss : rows->bosses) {
        if (same_text(boss.name, sent)) {
            job = boss.job;
            break;
        }
    }
    if (!job && std::all_of(rows->bosses.begin(), rows->bosses.end(),
                            [&](const auto& b) { return b.job == rows->bosses.front().job; })) {
        job = rows->bosses.front().job;
    }
    const auto* chinese = job ? twro->monster(job) : nullptr;
    return chinese ? *chinese : sent;
}

std::vector<TownIcon> town_icons(const WorldInfoDb& db, const std::string& map) {
    std::vector<TownIcon> out;
    const auto name = bare_map(map);
    for (const auto& town : db.towns) {
        if (town.map != name || town.x < 0 || town.y < 0 || !town_icon_file(town.type)) continue;
        out.push_back({std::uint32_t(town.x), std::uint32_t(town.y), town.type, town.name});
    }
    return out;
}

const char* town_icon_file(int type) {
    static constexpr const char* files[] = {"store", "weaponshop", "armorshops", "smithy",
                                            "guide", "inn",        "kafra",      "style"};
    return type >= 0 && type < int(std::size(files)) ? files[type] : nullptr;
}

} // namespace minimap_npcs
