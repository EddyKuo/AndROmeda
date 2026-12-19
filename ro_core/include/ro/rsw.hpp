#pragma once

#include "ro/gnd.hpp"

namespace ro {

using SceneVector = std::array<float, 3>;

struct SceneModel {
    std::string name, file, node;
    std::int32_t animation = 0, collision = 0;
    float animation_speed = 1;
    std::optional<std::uint8_t> editor_flag;
    std::optional<std::int32_t> editor_value;
    SceneVector position{}, rotation{}, scale{};
};

struct SceneLight {
    std::string name;
    SceneVector position;
    // Preserve channel bits because their interpretation varies by exporter.
    std::array<std::uint32_t, 3> color;
    float range;
};

struct SceneSound {
    std::string name, file;
    SceneVector position;
    float gain;
    std::int32_t width, height;
    float range;
    std::optional<float> cycle;
};

struct SceneEffect {
    std::string name;
    SceneVector position;
    std::int32_t id;
    float delay;
    std::array<float, 4> parameters;
};

struct SceneLighting {
    std::int32_t longitude = 45, latitude = 45;
    SceneVector diffuse{1, 1, 1}, ambient{1, 1, 1};
    float opacity = 1;
};

struct SceneBoundsNode {
    SceneVector bottom, top, diameter, center;
};

struct Scene {
    unsigned version = 0;
    std::uint32_t build = 0;
    std::uint8_t header_flag = 0;
    // Names and transforms are preserved as stored. The caller resolves
    // legacy path encoding and maps file-space transforms into its scene.
    std::string ini, gnd, gat, source;
    std::optional<GroundWater> water;
    SceneLighting lighting;
    std::optional<std::array<std::int32_t, 4>> bounds;
    std::vector<std::uint32_t> editor_data;
    std::vector<SceneModel> models;
    std::vector<SceneLight> lights;
    std::vector<SceneSound> sounds;
    std::vector<SceneEffect> effects;
    // Preorder traversal. A full tree has six levels including the root.
    std::vector<SceneBoundsNode> spatial_index;
};

[[nodiscard]] Scene read_rsw(std::span<const std::byte> bytes);

} // namespace ro
