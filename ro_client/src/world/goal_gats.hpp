// The .gat of maps the hero is not on, for the route planner (Navigator::gat_of): which room of the goal's map the goal
// is in. Only the walkable cells are asked for, so the rest of the map is not read.
#pragma once

#include <exception>
#include <map>
#include <memory>
#include <string>

#include "map_alias.hpp"
#include "ro/gat.hpp"
#include "world/server_cells.hpp"

class GoalGats {
public:
    // Null when the map has no readable .gat. Valid until the next call.
    const ro::GatMap* find(const ro::Vfs& files, const std::string& map, const ServerCells& cells = {}) {
        if (const auto it = gats_.find(map); it != gats_.end()) return it->second.get();
        if (gats_.size() >= most) gats_.clear();
        auto& gat = gats_[map];
        try {
            if (const auto bytes = files.read("data/" + map_files_of(files, map) + ".gat")) {
                gat = std::make_unique<ro::GatMap>(*bytes);
                cells.apply(map, *gat);
            }
        } catch (const std::exception&) { // damaged: as if there were none
        }
        return gat.get();
    }

private:
    static constexpr std::size_t most = 4; // a plugin may ask for routes to several maps in turn
    std::map<std::string, std::unique_ptr<ro::GatMap>> gats_;
};
