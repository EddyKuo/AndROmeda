// Map aliases from data/resnametable.txt: some maps (pvp_y_1-1 and the other
// PvP copies) have no files of their own and borrow another map's
// rsw / gnd / gat and minimap picture. roBrowserLegacy reads the table into
// DB.mapalias (src/DB/Map/MapDatabase.js setMapAlias) and swaps the name in
// src/Loaders/MapLoader.js getFilePath and MiniMapCommon.js.
#pragma once

#include <map>
#include <string>
#include <string_view>

#include "ro/grf.hpp"

// The map whose files back NAME ("pvp_y_1-1" -> "prontera"); NAME itself
// when the table has no row for "<name>.rsw". Reads FILES' table on each call
// (refactor-review P2: no table shared between VFSs).
std::string map_files_of(const ro::Vfs& files, const std::string& name);
// resnametable.txt's rows, keys and values lower case.
std::map<std::string, std::string> parse_map_aliases(std::string_view text);
