#pragma once

#include <cstddef>
#include <map>
#include <span>
#include <string>
#include <string_view>

namespace ro {

// data/mp3nametable.txt: "map.rsw#bgm\NN.mp3#" pairs, "//" comment lines.
// Parsed like roBrowserLegacy src/DB/Loaders/TableLoader.js loadTable(file,
// '#', 2): drop every "\n//..." comment line, split the whole text at '#',
// take the pieces two at a time, trim each; a later pair for the same map
// replaces an earlier one (src/DB/Map/MapDatabase.js setLegacyMapMusic).
// Keys and values keep their bytes (keys are ASCII map names).
[[nodiscard]] std::map<std::string, std::string> parse_mp3_name_table(std::span<const std::byte> bytes);
[[nodiscard]] std::map<std::string, std::string> parse_mp3_name_table(std::string_view text);

// The file name BGM.play loads for a table value (src/Audio/BGM.js): a value
// containing "bgm" (any case) becomes its first \w+\.mp3 match ("bgm\08.mp3"
// -> "08.mp3"); other values are kept. Empty when nothing matches.
[[nodiscard]] std::string bgm_file_name(std::string_view value);

// The file a map plays (src/Renderer/MapRenderer.js onMapComplete):
// table["{map}.rsw"] through bgm_file_name, or "01.mp3" without an entry.
[[nodiscard]] std::string map_bgm_file(const std::map<std::string, std::string>& table, std::string_view map);

} // namespace ro
