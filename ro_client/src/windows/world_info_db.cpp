#include "windows/world_info_db.hpp"

#include "locale/map_titles.hpp"

#include "locale/message_texts.hpp"

#include <fstream>
#include <sstream>

namespace {

std::string unescape(const std::string& text) {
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

int to_int(const std::string& s) {
    try {
        return std::stoi(s);
    } catch (...) {
        return 0;
    }
}

std::uint32_t to_u32(const std::string& s) {
    try {
        return std::uint32_t(std::stoul(s));
    } catch (...) {
        return 0;
    }
}

double to_double(const std::string& s) {
    try {
        return std::stod(s);
    } catch (...) {
        return 0;
    }
}

} // namespace

std::size_t WorldInfoDb::load(const std::filesystem::path& file) {
    std::ifstream in(file, std::ios::binary);
    if (!in) return 0;
    std::string line;
    while (std::getline(in, line)) {
        if (!line.empty() && line.back() == '\r') line.pop_back();
        std::vector<std::string> f;
        std::size_t start = 0;
        for (;;) {
            const auto tab = line.find('\t', start);
            f.push_back(unescape(line.substr(start, tab == std::string::npos ? std::string::npos : tab - start)));
            if (tab == std::string::npos) break;
            start = tab + 1;
        }
        const auto get = [&](std::size_t i) -> const std::string& {
            static const std::string empty;
            return i < f.size() ? f[i] : empty;
        };
        const auto& kind = f[0];
        if (kind == "world") {
            world_maps.push_back({get(1), message_texts::in_chinese(get(2)), to_double(get(3)), to_double(get(4)), {}});
        } else if (kind == "sect" && !world_maps.empty()) {
            Section s{get(2),          get(3),          to_int(get(4)),     to_int(get(5)), to_int(get(6)),
                      to_int(get(7)), to_double(get(8)), to_double(get(9)), to_int(get(10)), to_int(get(11))};
            for (auto& world : world_maps) {
                // review client#39: a copy; a second world with this picture
                // would get a moved-from section.
                if (world.picture == get(1)) world.sections.push_back(s);
            }
        } else if (kind == "map") {
            maps[get(1)] = {get(2), to_int(get(3)), to_int(get(4)), to_int(get(5))};
        } else if (kind == "link") {
            Link l;
            l.map = get(1), l.id = to_u32(get(2)), l.type = to_int(get(3)), l.sprite = to_int(get(4));
            l.label = get(5), l.display = get(6), l.x = to_int(get(7)), l.y = to_int(get(8));
            l.to_map = get(9), l.to_x = to_int(get(10)), l.to_y = to_int(get(11));
            // gps-regions: two fields more since 2026-12-21; older files lack them.
            if (!get(12).empty()) l.from_region = to_int(get(12));
            if (!get(13).empty()) l.to_region = to_int(get(13));
            links_by_map.emplace(l.map, links.size());
            links.push_back(std::move(l));
        } else if (kind == "npc") {
            Npc n;
            n.map = get(1), n.id = to_u32(get(2)), n.type = to_int(get(3)), n.sprite = to_int(get(4));
            n.name = get(5), n.label = get(6), n.x = to_int(get(7)), n.y = to_int(get(8));
            npcs.push_back(std::move(n));
        } else if (kind == "mob") {
            Mob m;
            m.map = get(1), m.id = to_u32(get(2)), m.type = to_int(get(3)), m.amount_class = to_u32(get(4));
            m.name = get(5), m.sprite = get(6), m.level = to_int(get(7)), m.info = to_u32(get(8));
            // Navi_Mob names end with a space in twRO's table.
            while (!m.name.empty() && m.name.back() == ' ') m.name.pop_back();
            mobs.push_back(std::move(m));
        } else if (kind == "ach") {
            Achievement a;
            a.id = to_u32(get(1)), a.major = to_int(get(2)), a.minor = to_int(get(3)), a.score = to_int(get(4));
            a.title = message_texts::in_chinese(get(5)), a.summary = get(6), a.details = get(7);
            a.reward_item = to_u32(get(8)), a.reward_buff = to_u32(get(9)), a.reward_title = to_u32(get(10));
            std::stringstream objectives(get(11));
            std::string part;
            while (std::getline(objectives, part, '\x1f')) {
                const auto colon = part.find(':');
                if (colon == std::string::npos) continue;
                a.objectives.push_back({to_int(part.substr(0, colon)), part.substr(colon + 1)});
            }
            achievements[a.id] = std::move(a);
        } else if (kind == "attcfg") {
            attendance_start = to_int(get(1)), attendance_end = to_int(get(2));
        } else if (kind == "att") {
            attendance.push_back({to_int(get(1)), to_u32(get(2)), to_int(get(3))});
        } else if (kind == "repg") {
            ReputeGroup g{to_int(get(1)), get(2), get(3), {}};
            std::stringstream ids(get(4));
            std::string id;
            while (std::getline(ids, id, ',')) g.repute_ids.push_back(to_int(id));
            repute_groups.push_back(std::move(g));
        } else if (kind == "town") { // minimap-markers: town <map> <type> <x> <y> <name>
            towns.push_back({get(1), get(5), to_int(get(2)), to_int(get(3)), to_int(get(4))});
        } else if (kind == "repi") {
            repute_info[to_int(get(1))] = {get(2), get(3), to_int(get(4)), to_int(get(5))};
        } else {
            continue;
        }
        ++lines_;
    }
    return lines_;
}

std::string WorldInfoDb::map_name(const std::string& map) const {
    const auto found = maps.find(map);
    if (found != maps.end() && !found->second.display.empty()) return found->second.display;
    return map_titles::of(map);
}
