// Manual scan over local twRO archives (not part of CTest; needs assets/twro):
// which maps have RSW ambient sounds (type-3 objects) and which place RSM2
// models with UV tracks (RSM 2.3 texture animation). Used to pick maps for
// the offline checks in docs/development/ro-client-features/ambient-uv.md.
// Usage: ro_map_media_scan [ASSET_DIRECTORY [MAP]]   (default: assets/twro)
// With MAP (e.g. ba_bath): its sound sources and UV-track model placements
// with their GAT cells (world = RSW x / z + half the map, 5 units a cell).
#include <ro/gnd.hpp>
#include <ro/grf.hpp>
#include <ro/rsm.hpp>
#include <ro/rsw.hpp>

#include <filesystem>
#include <iostream>
#include <map>
#include <optional>
#include <set>

int main(int argc, char** argv) try {
    const std::filesystem::path root = argc > 1 ? argv[1] : "assets/twro";
    ro::Vfs vfs;
    // The client's mount order (client_options.cpp): data0 first, data last.
    for (const auto* name : {"data0.grf", "event.grf", "data.grf"}) {
        if (std::filesystem::exists(root / name)) vfs.mount(ro::GrfArchive(root / name));
    }
    std::map<std::string, std::optional<std::size_t>> uv_models; // model path -> UV track count
    const auto uv_tracks = [&](const std::string& file) -> std::size_t {
        // As map_scene.cpp prefix_path: names are stored CP949 with backslashes.
        auto path = ro::decode_legacy_path(file);
        if (!path.starts_with("data/")) path.insert(0, "data/model/");
        auto [at, added] = uv_models.try_emplace(path);
        if (added) {
            try {
                if (const auto bytes = vfs.read(path)) {
                    const auto model = ro::read_rsm(*bytes);
                    std::size_t tracks = 0;
                    for (const auto& node : model.nodes) tracks += node.uv_tracks.size();
                    at->second = tracks;
                }
            } catch (const std::exception&) {
            }
        }
        return at->second.value_or(0);
    };
    if (argc > 2) {
        const std::string map = argv[2];
        const auto scene = ro::read_rsw(*vfs.read("data/" + map + ".rsw"));
        const auto ground = ro::read_gnd(*vfs.read("data/" + map + ".gnd"));
        const float half_x = 0.5f * float(ground.width) * ground.scale;
        const float half_z = 0.5f * float(ground.height) * ground.scale;
        constexpr float cell = 5; // ro_client world.hpp cell_size
        const auto cell_of = [&](const ro::SceneVector& p) {
            return std::to_string(int((p[0] + half_x) / cell)) + ',' + std::to_string(int((p[2] + half_z) / cell));
        };
        for (const auto& sound : scene.sounds) {
            std::cout << "sound " << ro::decode_legacy_path(sound.file) << " cell " << cell_of(sound.position)
                      << " box " << sound.width << 'x' << sound.height << " range " << sound.range << " gain "
                      << sound.gain << '\n';
        }
        for (const auto& model : scene.models) {
            if (uv_tracks(model.file)) {
                std::cout << "uv " << ro::decode_legacy_path(model.file) << " cell " << cell_of(model.position) << '\n';
            }
        }
        return 0;
    }
    std::size_t sound_maps = 0, uv_maps = 0;
    for (const auto& path : vfs.paths()) {
        if (!path.ends_with(".rsw")) continue;
        const auto bytes = vfs.read(path);
        if (!bytes) continue;
        ro::Scene scene;
        try {
            scene = ro::read_rsw(*bytes);
        } catch (const std::exception&) {
            continue;
        }
        if (!scene.sounds.empty()) {
            ++sound_maps;
            std::set<std::string> files;
            for (const auto& sound : scene.sounds) files.insert(ro::decode_legacy_path(sound.file));
            const auto& first = scene.sounds.front();
            std::cout << "sounds " << path << " v" << scene.version << ' ' << scene.sounds.size() << " sources, "
                      << files.size() << " files; first " << ro::decode_legacy_path(first.file) << " at " << first.position[0] << ','
                      << first.position[2] << " box " << first.width << 'x' << first.height << " range "
                      << first.range << " gain " << first.gain << " cycle "
                      << (first.cycle ? std::to_string(*first.cycle) : std::string("none")) << '\n';
        }
        std::set<std::string> animated;
        for (const auto& model : scene.models) {
            if (uv_tracks(model.file)) animated.insert(model.file);
        }
        if (!animated.empty()) {
            ++uv_maps;
            std::cout << "uv " << path << ':';
            for (const auto& file : animated) std::cout << ' ' << ro::decode_legacy_path(file) << " (" << uv_tracks(file) << " tracks)";
            std::cout << '\n';
        }
    }
    std::cout << sound_maps << " maps with ambient sounds, " << uv_maps << " maps with UV-track models\n";
} catch (const std::exception& error) {
    std::cerr << error.what() << '\n';
    return 1;
}
