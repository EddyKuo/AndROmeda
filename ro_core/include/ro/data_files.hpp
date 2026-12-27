#pragma once
// Where the programs find the files they need: the one place that knows the folders of an installed dist/
// (docs/1-guide/110-dist-layout.md). Everything is relative to the program; nothing holds an absolute path.
//
//   <root>/data/tables/   the tables the client and the studio read (appearance_db.json, *.tsv, packet lengths)
//   <root>/logs/          what the programs write down for the developers
//   <root>/ro_client.ini  optional: where the player's own game files are, when not in <root>/assets
#include <filesystem>
#include <string>
#include <vector>

namespace ro::data {

inline constexpr const char* tables_folder = "data/tables";
inline constexpr const char* places_file = "ro_client.ini";

// The program's folder, up to three parents (dist/, the repo root) and the working directory. In this order.
[[nodiscard]] std::vector<std::filesystem::path> bases(std::filesystem::path program_folder);

// The table called name: for each base <base>/data/tables, <base> itself (a dist/ from before 2026-12-25; to be
// dropped with the next layout), <base>/build and <base>/protocol (a source tree). Empty when there is none.
[[nodiscard]] std::filesystem::path find_table(const std::vector<std::filesystem::path>& bases, const std::string& name);

// A table given by its path, from a script written for the other layout: X/name also means X/data/tables/name, and
// the other way round. The path as given when neither is there, so that the error names what was asked for.
[[nodiscard]] std::filesystem::path moved(const std::filesystem::path& table);

// The file for notes to the developers that belongs to a table: <root>/logs/name when the table is in an installed
// <root>/data/tables, else beside the table (a source tree's build/).
[[nodiscard]] std::filesystem::path log_file(const std::filesystem::path& table, const std::string& name);

// ro_client.ini, UTF-8, one "key = path" a line; '#' and ';' begin a comment line. Relative paths start at the
// file's own folder. A key left out or empty: looked up as without the file.
struct Places {
    std::filesystem::path file; // what was read; empty: there is no such file
    std::filesystem::path grf;  // folder with data.grf and the others
    std::filesystem::path hd;   // folder with HD texture packs
    std::filesystem::path city; // folder or .grf with remade 3D maps
    std::vector<std::string> mistakes; // lines nobody understands, for the log
};
[[nodiscard]] Places read_places(const std::filesystem::path& file);
// The first ro_client.ini in the bases.
[[nodiscard]] Places find_places(const std::vector<std::filesystem::path>& bases);

} // namespace ro::data
