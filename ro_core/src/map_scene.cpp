#include "ro/map_scene.hpp"

#include <algorithm>
#include <cmath>
#include <limits>
#include <numbers>
#include <numeric>
#include <stdexcept>
#include <unordered_map>
#include <utility>

namespace ro {
namespace {

std::string prefix_path(std::string_view prefix, std::string_view name) {
    if (name.empty()) return {};
    auto path = decode_legacy_path(name);
    if (!path.starts_with("data/")) path.insert(0, prefix);
    return path;
}

std::vector<std::string> texture_paths(const std::vector<std::string>& textures) {
    std::vector<std::string> paths;
    paths.reserve(textures.size());
    for (const auto& texture : textures) paths.push_back(prefix_path("data/texture/", texture));
    return paths;
}

std::string sibling_path(std::string_view scene, std::string_view name, std::string_view extension) {
    if (name.empty()) {
        std::string path(scene);
        path.replace(path.size() - 4, 4, extension);
        return path;
    }
    auto path = decode_legacy_path(name);
    if (!path.starts_with("data/")) {
        const auto slash = scene.find_last_of("/\\");
        if (slash != std::string_view::npos) path.insert(0, scene.substr(0, slash + 1));
    }
    return path;
}

template<class Parse>
auto load_required(const Vfs& assets, std::string_view path, Parse parse) {
    try {
        const auto bytes = assets.read(path);
        if (!bytes) throw std::runtime_error("file is missing");
        return parse(*bytes);
    } catch (const std::exception& error) {
        throw std::runtime_error(std::string(path) + ": " + error.what());
    }
}

SceneVector legacy_pivot(const RsmModel& model) {
    if (model.version >= 22) return {};
    const auto frames = sample_rsm(model, 0, false);
    SceneVector min, max;
    min.fill(std::numeric_limits<float>::infinity());
    max.fill(-std::numeric_limits<float>::infinity());
    bool has_vertices = false;
    for (std::size_t i = 0; i < frames.size(); ++i) {
        const auto& m = frames[i].matrix;
        for (const auto& vertex : model.nodes[i].vertices) {
            has_vertices = true;
            for (unsigned axis = 0; axis < 3; ++axis) {
                const auto v = m[axis] * vertex[0] + m[axis + 4] * vertex[1] +
                               m[axis + 8] * vertex[2] + m[axis + 12];
                if (!std::isfinite(v)) throw std::runtime_error("Invalid model bounds");
                min[axis] = std::min(min[axis], v);
                max[axis] = std::max(max[axis], v);
            }
        }
    }
    if (!has_vertices) return {};
    return {std::midpoint(min[0], max[0]), max[1], std::midpoint(min[2], max[2])};
}

} // namespace

std::optional<MapModelAsset> load_model_asset(const Vfs& assets, std::string_view path) {
    const auto bytes = assets.read(path);
    if (!bytes) return std::nullopt;
    auto model = read_rsm(*bytes);
    auto model_textures = texture_paths(model.textures);
    const auto pivot = legacy_pivot(model);
    return MapModelAsset{std::string(path), std::move(model), std::move(model_textures), pivot};
}

MapScene load_map_scene(const Vfs& assets, std::string_view rsw_path) {
    if (rsw_path.size() < 4) throw std::invalid_argument("Invalid RSW path");
    auto scene = load_required(assets, rsw_path, read_rsw);
    auto ground = load_required(assets, sibling_path(rsw_path, scene.gnd, ".gnd"), read_gnd);
    auto altitude = load_required(assets, sibling_path(rsw_path, scene.gat, ".gat"),
                                  [](std::span<const std::byte> data) { return GatMap(data); });
    if (!ground.water && scene.water) ground.water = scene.water;
    auto terrain = build_terrain(ground);
    auto textures = texture_paths(ground.textures);
    MapScene result{std::move(scene), std::move(ground), std::move(altitude),
                    std::move(terrain), std::move(textures), {}, {}, {}, {}};
    std::unordered_map<std::string, std::optional<std::size_t>> loaded;
    result.placement_assets.reserve(result.scene.models.size());
    for (const auto& placement : result.scene.models) {
        const auto path = prefix_path("data/model/", placement.file);
        const auto [entry, inserted] = loaded.try_emplace(path, std::nullopt);
        if (inserted) {
            try {
                if (auto asset = load_model_asset(assets, path)) {
                    // review ro_core#1: index only after the push succeeded,
                    // so a bad_alloc there leaves no index past the end.
                    result.model_assets.push_back(std::move(*asset));
                    entry->second = result.model_assets.size() - 1;
                } else {
                    result.missing_models.push_back(path);
                }
            } catch (const std::exception& error) {
                // One broken shared prop must not make every map that places it
                // unusable; its placements stay empty and the reason is reported.
                result.failed_models.push_back({path, error.what()});
            }
        }
        result.placement_assets.push_back(entry->second);
    }
    return result;
}

ModelMatrix map_model_transform(const Ground& ground, const SceneModel& placement,
                                const MapModelAsset& asset) {
    constexpr float radians = std::numbers::pi_v<float> / 180;
    const auto x = placement.rotation[0] * radians;
    const auto y = placement.rotation[1] * radians;
    const auto z = placement.rotation[2] * radians;
    const float cx = std::cos(x), cy = std::cos(y), cz = std::cos(z);
    const float sx = std::sin(x), sy = std::sin(y), sz = std::sin(z);
    const auto scale_x = placement.scale[0];
    const auto scale_y = placement.scale[1] * (asset.model.version >= 22 ? -1 : 1);
    const auto scale_z = placement.scale[2];
    // The source rotation is Rz * Rx * Ry. Negating the Y row converts
    // file-space coordinates (Y-down) to the terrain's Y-up convention.
    ModelMatrix matrix{
        (cz * cy - sz * sx * sy) * scale_x, -(sz * cy + cz * sx * sy) * scale_x, -cx * sy * scale_x, 0,
        -sz * cx * scale_y, -cz * cx * scale_y, sx * scale_y, 0,
        (cz * sy + sz * sx * cy) * scale_z, -(sz * sy - cz * sx * cy) * scale_z, cx * cy * scale_z, 0,
        placement.position[0] + 0.5f * ground.width * ground.scale, -placement.position[1],
        placement.position[2] + 0.5f * ground.height * ground.scale, 1
    };
    for (unsigned axis = 0; axis < 3; ++axis) {
        matrix[12 + axis] -= matrix[axis] * asset.pivot[0] + matrix[4 + axis] * asset.pivot[1] +
                             matrix[8 + axis] * asset.pivot[2];
    }
    if (!std::ranges::all_of(matrix, [](float value) { return std::isfinite(value); })) {
        throw std::runtime_error("Invalid map model transform");
    }
    return matrix;
}

} // namespace ro
