// The cells of a map on which the server has other ground than the client's .gat.
//
// The server walks by rathena's db/map_cache.dat, the client by the .gat of its own game files, and a few dozen maps
// differ (prontera in over a thousand cells: the steps beside the fountains are walls on the server). A walk the client
// plans over such a cell is longer on the server's way round, and over 14 cells it is refused without an answer
// (unit_walktoxy, OFFICIAL_WALKPATH): the hero stands still for a second and more. The table server_cells.tsv beside
// appearance_db.json (tools/datagen/build_server_cells.py) names them; enter() and GoalGats put them into the map.
#pragma once

#include <cstdint>
#include <filesystem>
#include <string>
#include <unordered_map>
#include <vector>

#include "ro/gat.hpp"

class ServerCells {
public:
    // Reads "map <name> <width> <height>" and "row <name> <y> <first x> <last x> <type>" lines (tabs). Returns how many
    // maps it knows; 0 when there is no such file, and then every map stays as it is.
    std::size_t load(const std::filesystem::path& file);
    // Gives gat the server's ground where it differs; returns the number of cells. A map of another size is left alone:
    // it is not the one the table was made for.
    std::size_t apply(const std::string& map, ro::GatMap& gat) const;

private:
    struct Run {
        std::uint32_t y = 0, first = 0, last = 0, type = 0;
    };
    struct Map {
        std::uint32_t width = 0, height = 0;
        std::vector<Run> runs;
    };
    std::unordered_map<std::string, Map> maps_;
};
