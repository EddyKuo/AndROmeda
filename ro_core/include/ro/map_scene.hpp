#pragma once

#include "ro/gat.hpp"
#include "ro/grf.hpp"
#include "ro/rsw.hpp"
#include "ro/rsm_pose.hpp"
#include "ro/terrain.hpp"

namespace ro {

struct MapModelAsset {
    std::string path;
    RsmModel model;
    std::vector<std::string> textures;
    // Legacy RSM pivot, evaluated in the model's initial pose.
    SceneVector pivot{};
};

struct FailedModel {
    std::string path;
    std::string reason;
};

struct MapScene {
    Scene scene;
    Ground ground;
    GatMap altitude;
    std::vector<TerrainTriangle> terrain;
    std::vector<std::string> ground_textures;
    std::vector<MapModelAsset> model_assets;
    // Matches Scene::models exactly. Repeated placements share a model asset.
    std::vector<std::optional<std::size_t>> placement_assets;
    std::vector<std::string> missing_models;
    std::vector<FailedModel> failed_models;
};

// RSW, GND and GAT are required and raise an exception with their path when
// absent or malformed. Models that are absent or fail to parse are reported in
// missing_models / failed_models and leave their placements empty.
[[nodiscard]] MapScene load_map_scene(const Vfs& assets, std::string_view rsw_path);

// One RSM under data/model/ with its texture paths and pivot, as a map
// placement would use it (RSM effects reuse it). nullopt when the file is
// absent; a malformed file raises an exception.
[[nodiscard]] std::optional<MapModelAsset> load_model_asset(const Vfs& assets, std::string_view path);

// Column-major matrix from sampled RSM model space to the terrain coordinate
// system (Y-up, southwest origin, RO world units).
[[nodiscard]] ModelMatrix map_model_transform(const Ground& ground, const SceneModel& placement,
                                              const MapModelAsset& asset);

} // namespace ro
