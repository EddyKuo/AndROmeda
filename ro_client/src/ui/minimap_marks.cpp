#include "ui/minimap_marks.hpp"

#include <algorithm>
#include <cctype>
#include <cstdlib>

namespace minimap_marks {

std::optional<Kind> classify(const ro::protocol::UnitEntry& unit) {
    using ro::protocol::UnitKind;
    // hide, cloak, invisible (rathena OPTION_HIDE / OPTION_CLOAK /
    // OPTION_INVISIBLE; the same mask as online_units.cpp's EF_ENTRY2 check).
    constexpr std::uint32_t hidden = 0x2 | 0x4 | 0x40;
    if (unit.option & hidden) return std::nullopt;
    switch (UnitKind(unit.kind)) {
    case UnitKind::monster:
        if (unit.is_boss == bosstype_mvp) return Kind::mvp;
        if (unit.is_boss == bosstype_miniboss) return Kind::mini_boss;
        return std::nullopt;
    case UnitKind::npc:
    case UnitKind::npc2: {
        const auto job = unit.look.job;
        if (job == job_hidden || job == job_hidden_warp || job == job_invisible || job == job_not_visible) {
            return std::nullopt;
        }
        if (job == job_warp) return Kind::warp;
        return Kind::npc;
    }
    default: return std::nullopt;
    }
}

Look look(Kind kind) {
    // This project's own colours and sizes, except the server marks: red
    // crosses for the boss (Entity.js onMarkMvp 0xff0000) and the NPC's own
    // colour for ZC_COMPASS (the caller fills it in), drawn as a cross like
    // MiniMapCommon.js _render "Render NPC mark".
    switch (kind) {
    case Kind::npc: return {{90, 220, 110, 255}, 3};
    case Kind::navi_npc: return {{60, 170, 80, 255}, 3};
    case Kind::warp: return {{200, 120, 255, 255}, 4};
    case Kind::mini_boss: return {{255, 165, 40, 255}, 5};
    case Kind::mvp: return {{255, 40, 40, 255}, 6};
    case Kind::boss_info: return {{255, 0, 0, 255}, 7, true};
    case Kind::compass: return {{255, 255, 255, 255}, 7, true};
    case Kind::quest: return {{255, 225, 0, 255}, 5};
    case Kind::party: return {{255, 140, 200, 255}, 4};
    case Kind::guild: return {{120, 200, 255, 255}, 4};
    case Kind::store: return {{255, 230, 60, 255}, 6};
    case Kind::route: return {{120, 230, 140, 255}, 2};
    case Kind::goal: return {{255, 90, 90, 255}, 6};
    }
    return {};
}

std::vector<Spot> navi_spots(const WorldInfoDb& db, const std::string& map) {
    auto name = map;
    if (name.ends_with(".gat") || name.ends_with(".rsw")) name.resize(name.size() - 4);
    std::vector<Spot> out;
    for (const auto& npc : db.npcs) {
        if (npc.map != name || npc.x <= 0 || npc.y <= 0) continue;
        out.push_back({std::uint32_t(npc.x), std::uint32_t(npc.y), Kind::navi_npc, npc.name});
    }
    // Navi_Link type 200 is a portal; 201..205 are service NPCs, which
    // Navi_Npc lists again (roBrowserLegacy DB/Map/NavigationEra.js).
    const auto [from, to] = db.links_by_map.equal_range(name);
    for (auto it = from; it != to; ++it) {
        const auto& link = db.links[it->second];
        if (link.type != 200 || link.x <= 0 || link.y <= 0) continue;
        out.push_back({std::uint32_t(link.x), std::uint32_t(link.y), Kind::warp, "→ " + db.map_name(link.to_map)});
    }
    return out;
}

void drop_seen(std::vector<Spot>& navi, std::vector<Spot>& seen) {
    const auto same = [](Kind navi_kind, Kind seen_kind) {
        return navi_kind == Kind::navi_npc ? seen_kind == Kind::npc : navi_kind == seen_kind;
    };
    std::erase_if(navi, [&](const Spot& spot) {
        bool found = false;
        for (auto& unit : seen) {
            if (!same(spot.kind, unit.kind) || std::abs(int(spot.x) - int(unit.x)) > 2 ||
                std::abs(int(spot.y) - int(unit.y)) > 2) {
                continue;
            }
            if (unit.kind == Kind::warp) unit.name = spot.name;
            found = true;
        }
        return found;
    });
}

std::string boss_name(const WorldInfoDb& db, const std::string& map, const std::string& sent) {
    auto name = map;
    if (name.ends_with(".gat") || name.ends_with(".rsw")) name.resize(name.size() - 4);
    const auto fold = [](std::string text) {
        for (auto& c : text) c = c == ' ' ? '_' : char(std::toupper(static_cast<unsigned char>(c)));
        return text;
    };
    const auto wanted = fold(sent);
    std::vector<const WorldInfoDb::Mob*> mvps;
    for (const auto& mob : db.mobs) {
        if (mob.map != name || mob.type != 301 || mob.name.empty()) continue;
        if (fold(mob.sprite) == wanted) return mob.name;
        if (std::none_of(mvps.begin(), mvps.end(), [&](const auto* m) { return m->mob_class() == mob.mob_class(); })) {
            mvps.push_back(&mob);
        }
    }
    return mvps.size() == 1 ? mvps.front()->name : sent;
}

std::pair<int, int> place(std::uint32_t x, std::uint32_t y, std::uint32_t map_w, std::uint32_t map_h, int side) {
    map_w = std::max<std::uint32_t>(1, map_w);
    map_h = std::max<std::uint32_t>(1, map_h);
    const double scale = double(side) / double(std::max(map_w, map_h));
    const double left = (side - map_w * scale) / 2, top = (side - map_h * scale) / 2;
    const int px = 1 + int(left + (double(x) + 0.5) * scale);
    const int py = 1 + int(top + (double(map_h - 1 - std::min(y, map_h - 1)) + 0.5) * scale);
    return {px, py};
}

std::optional<std::size_t> hit(const std::vector<std::pair<int, int>>& places, const std::vector<int>& sizes, int px,
                               int py) {
    for (std::size_t i = places.size(); i-- > 0;) {
        const int half = std::max(i < sizes.size() ? sizes[i] / 2 + 1 : 2, 3);
        if (std::abs(px - places[i].first) <= half && std::abs(py - places[i].second) <= half) return i;
    }
    return std::nullopt;
}

} // namespace minimap_marks
