#include "ro/data_files.hpp"

#include <exception>
#include <fstream>
#include <string_view>
#include <utility>

namespace ro::data {
namespace fs = std::filesystem;
namespace {

bool is_file(const fs::path& path) {
    std::error_code error;
    return fs::is_regular_file(path, error);
}

fs::path utf8_path(std::string_view text) { return fs::path(std::u8string(text.begin(), text.end())); }

std::string_view trim(std::string_view text) {
    const auto first = text.find_first_not_of(" \t\r");
    if (first == std::string_view::npos) return {};
    return text.substr(first, text.find_last_not_of(" \t\r") - first + 1);
}

// The folder above data/tables, or nothing when the table is somewhere else.
fs::path installed_root(const fs::path& table) {
    const auto tables = table.parent_path();
    if (tables.filename() != "tables" || tables.parent_path().filename() != "data") return {};
    const auto root = tables.parent_path().parent_path();
    return root.empty() ? fs::path(".") : root;
}

} // namespace

std::vector<fs::path> bases(fs::path program_folder) {
    std::vector<fs::path> out;
    if (!program_folder.empty() && !program_folder.has_filename()) program_folder = program_folder.parent_path();
    for (int i = 0; i < 4 && !program_folder.empty(); ++i) {
        out.push_back(program_folder);
        if (program_folder.parent_path() == program_folder) break;
        program_folder = program_folder.parent_path();
    }
    std::error_code error;
    if (auto here = fs::current_path(error); !error) out.push_back(std::move(here));
    return out;
}

fs::path find_table(const std::vector<fs::path>& bases, const std::string& name) {
    const auto file = utf8_path(name);
    for (const auto& base : bases) {
        for (const auto& candidate : {base / "data" / "tables" / file, base / file, base / "build" / file, base / "protocol" / file}) {
            if (is_file(candidate)) return candidate;
        }
    }
    return {};
}

fs::path moved(const fs::path& table) {
    if (table.empty() || is_file(table)) return table;
    if (const auto now = table.parent_path() / "data" / "tables" / table.filename(); is_file(now)) return now;
    if (const auto root = installed_root(table); !root.empty() && is_file(root / table.filename())) return root / table.filename();
    return table;
}

fs::path log_file(const fs::path& table, const std::string& name) {
    const auto root = installed_root(table);
    return (root.empty() ? table.parent_path() : root / "logs") / utf8_path(name);
}

Places read_places(const fs::path& file) {
    Places out;
    std::ifstream in(file, std::ios::binary);
    if (!in) return out;
    out.file = file;
    bool first = true;
    for (std::string row; std::getline(in, row); first = false) {
        std::string_view line = row;
        if (first && line.starts_with("\xEF\xBB\xBF")) line.remove_prefix(3); // Notepad's byte order mark
        line = trim(line);
        if (line.empty() || line.front() == '#' || line.front() == ';' || line.front() == '[') continue;
        const auto equals = line.find('=');
        const auto key = trim(line.substr(0, equals));
        auto value = equals == std::string_view::npos ? std::string_view{} : trim(line.substr(equals + 1));
        if (value.size() >= 2 && value.front() == '"' && value.back() == '"') value = value.substr(1, value.size() - 2);
        fs::path* place = key == "grf" ? &out.grf : key == "hd" ? &out.hd : key == "city" ? &out.city : nullptr;
        if (!place || equals == std::string_view::npos) {
            out.mistakes.emplace_back(line);
        } else if (!value.empty()) {
            try {
                const auto path = utf8_path(value);
                *place = path.is_absolute() ? path : (file.parent_path() / path).lexically_normal();
            } catch (const std::exception&) { // Windows: these bytes are no UTF-8, as from an editor that saves in Big5
                out.mistakes.push_back(std::string(line) + "  (the file must be saved as UTF-8)");
            }
        }
    }
    return out;
}

Places find_places(const std::vector<fs::path>& bases) {
    for (const auto& base : bases) {
        if (is_file(base / places_file)) return read_places(base / places_file);
    }
    return {};
}

} // namespace ro::data
