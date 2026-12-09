// Manual survey over local twRO archives (not part of CTest; needs assets/twro).
// Usage: ro_map_survey [ASSET_DIRECTORY]   (default: assets/twro)
#include <ro/map_scene.hpp>

#include <filesystem>
#include <iostream>
#include <map>
#include <set>

int main(int argc, char** argv) try {
    const std::filesystem::path root = argc > 1 ? argv[1] : "assets/twro";
    ro::Vfs vfs;
    for (const auto* name : {"data0.grf", "data.grf"}) {
        const ro::GrfArchive archive(root / name);
        std::cout << name << ": " << archive.skipped_entries() << " skipped entries, "
                  << archive.escaped_names() << " escaped names\n";
        vfs.mount(archive);
    }
    unsigned ok = 0, incomplete = 0, partial = 0, non_finite_maps = 0;
    std::map<std::string, unsigned> errors;
    std::map<std::string, std::string> failed_models;   // path -> reason
    std::set<std::string> unparsed_models;
    for (const auto& path : vfs.paths()) {
        if (!path.ends_with(".rsw")) continue;
        try {
            const auto map = ro::load_map_scene(vfs, path);
            ++ok;
            if (!map.missing_models.empty() && ++incomplete <= 5) {
                std::cerr << path << ": " << map.missing_models.size() << " missing models, first "
                          << map.missing_models[0] << '\n';
            }
            if (!map.failed_models.empty()) ++partial;
            for (const auto& failure : map.failed_models) failed_models.emplace(failure.path, failure.reason);
            for (const auto& asset : map.model_assets) {
                if (asset.model.unparsed_bytes) unparsed_models.insert(asset.path);
            }
            if (map.altitude.non_finite_heights()) ++non_finite_maps;
        } catch (const std::exception& error) {
            const std::string message = error.what();
            const auto start = message.rfind(": ");
            const auto type = message.substr(start == message.npos ? 0 : start + 2);
            if (++errors[type] <= 3) std::cerr << path << ": " << message << '\n';
        }
    }
    std::cout << ok << " scenes loaded, " << incomplete << " with missing models, " << partial
              << " with unparsable models, " << non_finite_maps << " with non-finite GAT heights\n";
    std::cout << failed_models.size() << " distinct unparsable models, " << unparsed_models.size()
              << " models with unparsed trailing bytes\n";
    for (const auto& [model, reason] : failed_models) std::cout << "  " << model << ": " << reason << '\n';
    for (const auto& [message, count] : errors) std::cout << count << ' ' << message << '\n';
} catch (const std::exception& error) {
    std::cerr << error.what() << '\n';
    return 1;
}
