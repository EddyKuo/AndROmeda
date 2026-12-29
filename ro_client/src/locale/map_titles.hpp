#pragma once

// What a map is called on the screen: "prontera.gat" -> twRO's name. The names
// come from twRO's own tables, carried in two files beside appearance_db.json:
//  1. the `map` rows of ui_partials.tsv (System/mapInfo.lub, 1136 maps);
//  2. the `map` rows of world_info.tsv (the navigation's Navi_Map);
//  3. for the maps in neither, families() below: rathena's copies and rooms
//     ("2009rwc_03", "new_zone02") by the start of their code.
// A map nobody has a name for is unknown(): the player never sees the code.
// docs/3-features/34-text/344-client-text.md §5.

#include <cstddef>
#include <filesystem>
#include <functional>
#include <span>
#include <string>
#include <string_view>

namespace map_titles {

struct Family {
    std::string_view start, title;
};
[[nodiscard]] std::span<const Family> families();
[[nodiscard]] std::string_view unknown();

// Reads the `map` rows of one of the two files. A map that has a name keeps
// it, so the better table goes first. Returns how many names were new.
std::size_t load(const std::filesystem::path& file);
// One row ("map<TAB>..."); others are passed over. True when the name is new.
bool add_row(std::string_view row);
void clear();

// `map` as the server or a table writes it: any case, with or without ".gat".
[[nodiscard]] std::string of(std::string_view map);
// The entry of a warp list, which may also be the server's word "Random".
[[nodiscard]] std::string of_warp(std::string_view entry);

// The title for a place where not all of it fits: without the country before a
// capital ("首都普隆德拉"), else its front is cut, as the end tells maps apart
// ("…地下監獄2樓"). `fits` measures a text as it will be drawn.
[[nodiscard]] std::string end_of(const std::string& title, const std::function<bool(const std::string&)>& fits);

} // namespace map_titles
