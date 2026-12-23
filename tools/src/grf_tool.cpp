#include <ro/grf.hpp>
#include <ro/grf_writer.hpp>
#include <ro/map_scene.hpp>

#include "utf8_args.hpp"

#include <algorithm>
#include <atomic>
#include <cctype>
#include <chrono>
#include <cstdio>
#include <cstring>
#include <filesystem>
#include <fstream>
#include <iostream>
#include <mutex>
#include <optional>
#include <set>
#include <stdexcept>
#include <string>
#include <string_view>
#include <thread>
#include <unordered_map>
#include <utility>
#include <vector>

namespace {

using ro_tools::utf8_path;

void usage(std::ostream& out) {
    out << "Usage:\n"
           "  ro_grf_tool info ARCHIVE.grf\n"
           "  ro_grf_tool list ARCHIVE.grf\n"
           "  ro_grf_tool verify ARCHIVE.grf [VIRTUAL_PATH]\n"
           "  ro_grf_tool extract ARCHIVE.grf VIRTUAL_PATH OUTPUT\n"
           "  ro_grf_tool pack OUTPUT.grf DIRECTORY [--prefix PREFIX] [--version 0x300|0x200] [--level 0-9]\n"
           "  ro_grf_tool pack OUTPUT.grf --list FILE [--version 0x300|0x200] [--level 0-9]\n"
           "    FILE: one \"disk path<TAB>archive path\" per line (UTF-8)\n"
           "  ro_grf_tool replace ARCHIVE.grf DIRECTORY|--list FILE [--prefix PREFIX] [--level 0-9] [--add]\n"
           "    writes only these files into the archive and checks them; --add allows new archive paths\n"
           "  ro_grf_tool undo ARCHIVE.grf\n"
           "    takes the last replace back\n"
           "  ro_grf_tool map-textures --grf ARCHIVE.grf [--grf ...] (--map NAME [--map ...] | --all-maps)\n"
           "                           [--extract DIRECTORY] [--per-map FILE]\n"
           "    prints \"kind<TAB>archive path<TAB>ok|missing\" for every texture the maps use;\n"
           "    --per-map writes \"map<TAB>kind<TAB>archive path\" for each map's own textures\n";
}

std::vector<std::byte> read(const ro::GrfArchive& archive, std::string_view path) {
    auto value = archive.read(path);
    if (!value) throw std::runtime_error("GRF entry not found: " + std::string(path));
    return std::move(*value);
}

int verify(const ro::GrfArchive& archive, const std::string* path) {
    if (path) {
        std::cout << read(archive, *path).size() << " bytes verified\n";
        return 0;
    }

    const auto names = archive.paths();
    std::atomic<std::size_t> next = 0, failed = 0;
    std::mutex output;
    {
        // Inflating is most of the time. Each thread holds one entry (up to 256 MiB).
        std::vector<std::jthread> threads;
        for (unsigned i = 0; i < std::clamp(std::thread::hardware_concurrency(), 1u, 8u); ++i) {
            threads.emplace_back([&] {
                for (std::size_t n; (n = next++) < names.size();) {
                    try {
                        static_cast<void>(read(archive, names[n]));
                    } catch (const std::exception& error) {
                        const std::scoped_lock lock(output);
                        std::cerr << names[n] << ": " << error.what() << '\n';
                        ++failed;
                    }
                }
            });
        }
    }
    std::cout << names.size() - failed << " verified, " << failed << " failed";
    // Entries the directory parser dropped were never read above.
    if (archive.skipped_entries()) std::cout << ", " << archive.skipped_entries() << " malformed entries skipped";
    std::cout << '\n';
    return failed != 0 || archive.skipped_entries() != 0 || !std::cout;
}

void extract(const ro::GrfArchive& archive, const std::string& source, const std::string& destination) {
    const auto bytes = read(archive, source);
    const auto path = utf8_path(destination);
    // "x": create exclusively (C11 fopen; O_CREAT|O_EXCL on POSIX, which also
    // refuses an existing symlink, CREATE_NEW on Windows), so nothing can be
    // placed at the path between a check and the open.
#ifdef _WIN32
    std::FILE* file = _wfopen(path.c_str(), L"wbx");
#else
    std::FILE* file = std::fopen(path.c_str(), "wbx");
#endif
    if (!file) {
        std::error_code error;
        if (std::filesystem::exists(std::filesystem::symlink_status(path, error))) {
            throw std::runtime_error("Output already exists");
        }
        throw std::runtime_error("Cannot create output: " + destination);
    }
    const bool written = bytes.empty() || std::fwrite(bytes.data(), 1, bytes.size(), file) == bytes.size();
    const bool closed = std::fclose(file) == 0;
    if (!written || !closed) {
        // No half-written file is left behind (disk full, I/O error).
        std::error_code error;
        std::filesystem::remove(path, error);
        throw std::runtime_error("Cannot write output: " + destination);
    }
}

// pack: see docs/1-guide/103-tools-usage.md. Archive paths are UTF-8 on the
// command line and in list files, as list/extract print them, and are stored
// as CP949 bytes, the encoding GrfArchive decodes them from.
// A bad pack argument: exit code 2 like the other commands' usage errors.
struct UsageError : std::runtime_error {
    using std::runtime_error::runtime_error;
};

struct PackItem {
    std::filesystem::path disk;
    std::string name; // UTF-8, '\\' separators
};

std::string display(const std::filesystem::path& path) {
    const auto text = path.u8string();
    return std::string(text.begin(), text.end());
}

std::string archive_separators(std::string name) {
    for (char& c : name) {
        if (c == '/') c = '\\';
    }
    return name;
}

std::vector<PackItem> directory_items(const std::filesystem::path& root, std::string prefix) {
    if (!std::filesystem::is_directory(root)) throw std::runtime_error("Not a directory: " + display(root));
    prefix = archive_separators(std::move(prefix));
    if (!prefix.empty() && prefix.back() != '\\') prefix.push_back('\\');
    std::vector<PackItem> items;
    for (const auto& file : std::filesystem::recursive_directory_iterator(root)) {
        if (!std::filesystem::is_regular_file(file.symlink_status())) continue;
        const auto relative = file.path().lexically_relative(root).generic_u8string();
        items.push_back({file.path(), prefix + archive_separators(std::string(relative.begin(), relative.end()))});
    }
    // Directory order is unspecified; sorting makes the archive reproducible.
    std::ranges::sort(items, {}, &PackItem::name);
    return items;
}

std::vector<PackItem> list_items(const std::filesystem::path& list) {
    std::ifstream input(list, std::ios::binary);
    if (!input) throw std::runtime_error("Cannot open list " + display(list));
    std::vector<PackItem> items;
    std::string line;
    for (std::size_t number = 1; std::getline(input, line); ++number) {
        if (number == 1 && line.starts_with("\xEF\xBB\xBF")) line.erase(0, 3);
        if (!line.empty() && line.back() == '\r') line.pop_back();
        if (line.empty()) continue;
        const auto tab = line.find('\t');
        if (tab == std::string::npos || tab == 0 || tab + 1 == line.size()) {
            throw std::runtime_error("List line " + std::to_string(number) + ": expected DISK<TAB>ARCHIVE");
        }
        items.push_back({utf8_path(line.substr(0, tab)), archive_separators(line.substr(tab + 1))});
    }
    return items;
}

// Checks what replace wrote: every entry is read back and compared with its file.
void compare(const ro::GrfArchive& archive, const std::vector<PackItem>& items) {
    for (const auto& item : items) {
        const auto stored = read(archive, item.name);
        std::ifstream input(item.disk, std::ios::binary);
        std::vector<char> bytes(stored.size() + 1); // one more: a longer file differs too
        input.read(bytes.data(), static_cast<std::streamsize>(bytes.size()));
        if (static_cast<std::size_t>(input.gcount()) != stored.size() ||
            (!stored.empty() && std::memcmp(bytes.data(), stored.data(), stored.size()) != 0)) {
            throw std::runtime_error(item.name + " differs from " + display(item.disk) + "; take it back with: undo");
        }
    }
}

// pack writes a new archive, replace changes one that exists.
int pack(const std::vector<std::string>& argv, bool replace) {
    std::string output, source, prefix;
    bool from_list = false, allow_new = false;
    ro::GrfWriteOptions options;
    for (std::size_t i = 2; i < argv.size(); ++i) {
        const auto& arg = argv[i];
        const bool has_value = i + 1 < argv.size();
        if (arg == "--prefix" && has_value) {
            prefix = argv[++i];
        } else if (arg == "--list" && has_value && source.empty()) {
            source = argv[++i];
            from_list = true;
        } else if (arg == "--add" && replace) {
            allow_new = true;
        } else if (arg == "--version" && has_value && !replace) {
            const auto& value = argv[++i];
            if (value != "0x300" && value != "0x200") throw UsageError("--version must be 0x300 or 0x200");
            options.version = value == "0x300" ? 0x300 : 0x200;
        } else if (arg == "--level" && has_value) {
            const auto& value = argv[++i];
            if (value.size() != 1 || value[0] < '0' || value[0] > '9') throw UsageError("--level must be 0..9");
            options.level = value[0] - '0';
        } else if (arg.starts_with("--")) {
            throw UsageError("Unknown or incomplete option: " + arg);
        } else if (output.empty()) {
            output = arg;
        } else if (source.empty()) {
            source = arg;
        } else {
            throw UsageError("Unexpected argument: " + arg);
        }
    }
    if (output.empty() || source.empty()) throw UsageError(argv[1] + " needs a GRF and DIRECTORY or --list FILE");
    if (from_list && !prefix.empty()) throw UsageError("--prefix applies to DIRECTORY, not --list");

    const auto started = std::chrono::steady_clock::now();
    auto items = from_list ? list_items(utf8_path(source)) : directory_items(utf8_path(source), prefix);

    // Encode every name first so a bad one fails before anything is written.
    std::vector<std::string> raw(items.size());
    std::size_t bad = 0;
    for (std::size_t i = 0; i < items.size(); ++i) {
        auto encoded = ro::encode_cp949_path(items[i].name);
        if (!encoded) {
            std::cerr << items[i].name << ": no CP949 form for this archive path\n";
            ++bad;
            continue;
        }
        raw[i] = std::move(*encoded);
    }
    if (bad) throw std::runtime_error(std::to_string(bad) + " archive paths cannot be stored as CP949");

    // Duplicate archive paths (same GrfArchive lookup key): the last one wins.
    std::unordered_map<std::string, std::size_t> last;
    for (std::size_t i = 0; i < items.size(); ++i) {
        const auto [it, inserted] = last.try_emplace(ro::grf_name_key(raw[i]), i);
        if (!inserted) {
            std::cerr << "warning: " << items[i].name << " (" << display(items[i].disk)
                      << ") replaces " << items[it->second].name << " (" << display(items[it->second].disk) << ")\n";
            it->second = i;
        }
    }

    if (replace && items.empty()) throw std::runtime_error("No files to replace");
    std::vector<PackItem> written;
    const auto summary = [&] {
        auto writer = replace ? ro::GrfWriter::append(utf8_path(output), options.level)
                              : ro::GrfWriter(utf8_path(output), options);
        if (replace && !allow_new) {
            // A mistyped path would add an entry nothing reads and leave the old one.
            std::size_t unknown = 0;
            for (std::size_t i = 0; i < items.size(); ++i) {
                if (writer.contains(raw[i])) continue;
                std::cerr << items[i].name << ": not in the archive\n";
                ++unknown;
            }
            if (unknown) throw std::runtime_error(std::to_string(unknown) + " paths are not in the archive (--add allows them)");
        }
        for (std::size_t i = 0; i < items.size(); ++i) {
            if (last.at(ro::grf_name_key(raw[i])) != i) continue;
            writer.add_file(raw[i], items[i].disk);
            written.push_back(items[i]);
        }
        return writer.finish();
    }();
    if (replace) {
        compare(ro::GrfArchive(utf8_path(output)), written);
        const auto seconds = std::chrono::duration<double>(std::chrono::steady_clock::now() - started).count();
        std::cout << summary.replaced << " replaced, " << written.size() - summary.replaced << " added, all read back; "
                  << summary.files << " files, " << summary.archive_bytes << " bytes archive, " << seconds << " s\n";
        return !std::cout;
    }
    const auto seconds = std::chrono::duration<double>(std::chrono::steady_clock::now() - started).count();
    std::cout << summary.files << " files, " << summary.input_bytes << " bytes in, "
              << summary.archive_bytes << " bytes archive (version 0x" << std::hex << options.version << std::dec
              << ", level " << options.level << "), " << seconds << " s";
    if (items.size() != summary.files) std::cout << ", " << items.size() - summary.files << " duplicates dropped";
    std::cout << '\n';
    return !std::cout;
}

// map-textures: the texture files the client reads for a map, resolved the way
// it resolves them (ro::load_map_scene: GND ground textures, every placed
// RSM's textures under data/texture/; MapWater::texture: water{type}{NN}.jpg
// under data/texture/워터/, 32 frames). Used by tools/hd/build_hd_pack.py.
bool rsw_in_data_root(const std::string& path) {
    if (path.size() < 10 || !path.starts_with("data/") || path.find('/', 5) != std::string::npos) return false;
    auto extension = path.substr(path.size() - 4);
    for (char& c : extension) c = char(std::tolower(static_cast<unsigned char>(c)));
    return extension == ".rsw";
}

void write_new_file(const std::filesystem::path& path, const std::vector<std::byte>& bytes) {
    std::filesystem::create_directories(path.parent_path());
    auto partial = path;
    partial += ".part";
    {
        std::ofstream out(partial, std::ios::binary | std::ios::trunc);
        out.write(reinterpret_cast<const char*>(bytes.data()), std::streamsize(bytes.size()));
        if (!out) throw std::runtime_error("Cannot write " + display(partial));
    }
    std::filesystem::rename(partial, path);
}

int map_textures(const std::vector<std::string>& argv) {
    std::vector<std::string> grfs, maps;
    std::string extract_dir, per_map_file;
    bool all_maps = false;
    for (std::size_t i = 2; i < argv.size(); ++i) {
        const auto& arg = argv[i];
        const bool has_value = i + 1 < argv.size();
        if (arg == "--grf" && has_value) {
            grfs.push_back(argv[++i]);
        } else if (arg == "--map" && has_value) {
            maps.push_back(argv[++i]);
        } else if (arg == "--extract" && has_value) {
            extract_dir = argv[++i];
        } else if (arg == "--per-map" && has_value) {
            per_map_file = argv[++i];
        } else if (arg == "--all-maps") {
            all_maps = true;
        } else {
            throw UsageError("Unknown or incomplete option: " + arg);
        }
    }
    if (grfs.empty()) throw UsageError("map-textures needs at least one --grf");
    if (maps.empty() == !all_maps) throw UsageError("map-textures needs --map NAME or --all-maps");

    ro::Vfs files;
    for (const auto& grf : grfs) files.mount(ro::GrfArchive(utf8_path(grf))); // later ones win, like the client
    if (all_maps) {
        for (const auto& path : files.paths()) {
            if (rsw_in_data_root(path)) maps.push_back(path.substr(5, path.size() - 9));
        }
        std::ranges::sort(maps);
    }

    // kind per texture path; std::set keeps the output sorted and unique.
    std::set<std::pair<std::string, std::string>> textures;
    std::set<std::string> seen;
    std::size_t failed_maps = 0;
    // --per-map: every map's own list (a texture is listed under each map that
    // uses it), for per-map estimates such as the HD pack's video memory.
    std::ofstream per_map;
    if (!per_map_file.empty()) {
        per_map.open(utf8_path(per_map_file), std::ios::binary | std::ios::trunc);
        if (!per_map) throw std::runtime_error("Cannot write " + per_map_file);
    }
    for (const auto& map : maps) {
        try {
            const auto scene = ro::load_map_scene(files, "data/" + map + ".rsw");
            std::set<std::string> in_map;
            auto add = [&](const char* kind, const std::string& path) {
                if (path.empty()) return;
                if (seen.insert(path).second) textures.emplace(path, kind);
                if (per_map.is_open() && in_map.insert(path).second) per_map << map << '\t' << kind << '\t' << path << '\n';
            };
            for (const auto& path : scene.ground_textures) add("ground", path);
            for (const auto& model : scene.model_assets) {
                for (const auto& path : model.textures) add("model", path);
            }
            std::set<int> water_types;
            if (scene.ground.water) water_types.insert(scene.ground.water->texture);
            for (const auto& zone : scene.ground.water_zones) water_types.insert(zone.texture);
            for (const int type : water_types) {
                for (int frame = 0; frame < 32; ++frame) {
                    char name[64];
                    std::snprintf(name, sizeof name, "water%d%02d.jpg", type, frame);
                    add("water", std::string("data/texture/워터/") + name);
                }
            }
        } catch (const std::exception& error) {
            std::cerr << map << ": " << error.what() << '\n';
            ++failed_maps;
        }
    }

    if (per_map.is_open() && !per_map.flush()) throw std::runtime_error("Cannot write " + per_map_file);

    std::size_t missing = 0, written = 0;
    for (const auto& [path, kind] : textures) {
        std::optional<std::vector<std::byte>> bytes;
        if (extract_dir.empty()) {
            bytes = files.read(path); // only to tell ok from missing
        } else {
            // Names come from map files: never write outside DIRECTORY.
            const auto relative = utf8_path(path).lexically_normal();
            if (relative.is_absolute() || relative.has_root_name() || *relative.begin() == "..") {
                throw std::runtime_error("Unsafe texture path: " + path);
            }
            const auto target = utf8_path(extract_dir) / relative;
            if (std::filesystem::exists(target)) {
                std::cout << kind << '\t' << path << "\tok\n"; // resumable: kept from an earlier run
                continue;
            }
            bytes = files.read(path);
            if (bytes) {
                write_new_file(target, *bytes);
                ++written;
            }
        }
        if (!bytes) ++missing;
        std::cout << kind << '\t' << path << '\t' << (bytes ? "ok" : "missing") << '\n';
    }
    std::cerr << maps.size() - failed_maps << " maps, " << textures.size() << " textures, " << missing
              << " missing, " << written << " extracted";
    if (failed_maps) std::cerr << ", " << failed_maps << " maps failed to load";
    std::cerr << '\n';
    // A map named with --map that cannot load is an error; with --all-maps a
    // few broken maps in the client data (4 of 1081 in twRO) are only reported.
    return !std::cout || (!all_maps && failed_maps != 0);
}

} // namespace

int main(int raw_argc, char** raw_argv) try {
    const auto argv = ro_tools::utf8_arguments(raw_argc, raw_argv);
    const auto argc = static_cast<int>(argv.size());
    if (argc == 2 && argv[1] == "--help") {
        usage(std::cout);
        return 0;
    }
    if (argc < 3) {
        usage(std::cerr);
        return 2;
    }
    const std::string_view command(argv[1]);
    if (command == "pack" || command == "replace") return pack(argv, command == "replace");
    if (command == "undo" && argc == 3) {
        ro::undo_grf_append(utf8_path(argv[2]));
        std::cout << "undone\n";
        return 0;
    }
    if (command == "map-textures") return map_textures(argv);
    const bool list = command == "list";
    const bool info = command == "info";
    if (!((list && argc == 3) || (info && argc == 3) ||
          (command == "verify" && (argc == 3 || argc == 4)) ||
          (command == "extract" && argc == 5))) {
        usage(std::cerr);
        return 2;
    }

    const ro::GrfArchive archive(utf8_path(argv[2]));
    if (info) {
        std::cout << "version 0x" << std::hex << archive.version() << std::dec
                  << '\n' << archive.paths().size() << " files\n";
        if (archive.skipped_entries()) std::cout << archive.skipped_entries() << " malformed entries skipped\n";
        if (archive.escaped_names()) std::cout << archive.escaped_names() << " names are not CP949 (kept %XX-escaped)\n";
    } else if (list) {
        for (const auto& name : archive.paths()) std::cout << name << '\n';
    } else if (command == "verify") {
        return verify(archive, argc == 4 ? &argv[3] : nullptr);
    } else {
        extract(archive, argv[3], argv[4]);
    }
    return !std::cout;
} catch (const UsageError& error) {
    std::cerr << "ro_grf_tool: " << error.what() << '\n';
    usage(std::cerr);
    return 2;
} catch (const std::exception& error) {
    std::cerr << "ro_grf_tool: " << error.what() << '\n';
    return 1;
}
