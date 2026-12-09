#include "world/unit_model.hpp"

#include <algorithm>
#include <cmath>
#include <numbers>

namespace unit_model {

namespace {

// Every mesh's skinned positions and normals at t seconds into the first
// animation (the bind pose when there is none).
struct Skinned {
    std::vector<std::vector<std::array<float, 3>>> positions, normals;
};

Skinned skin_all(const ro::gr2::Model& model, float t, const ro::gr2::Animation* animation) {
    const auto matrices = ro::gr2::pose(model.bones, animation, t);
    Skinned out;
    out.positions.resize(model.meshes.size());
    out.normals.resize(model.meshes.size());
    for (std::size_t m = 0; m < model.meshes.size(); ++m) {
        if (model.bones.empty()) {
            for (const auto& v : model.meshes[m].vertices) {
                out.positions[m].push_back(v.position);
                out.normals[m].push_back(v.normal);
            }
        } else {
            ro::gr2::skin(model.meshes[m], model.bones, matrices, out.positions[m], out.normals[m]);
        }
    }
    return out;
}

Vec3 normalised(Vec3 v) {
    const float length = std::hypot(v[0], v[1], v[2]);
    if (length > 0)
        for (auto& value : v) value /= length;
    return v;
}

void place(Corner& corner, const Skinned& skinned, float lift) {
    auto position = to_world(skinned.positions[corner.mesh][corner.vertex]);
    for (auto& value : position) value *= scale;
    position[1] -= lift;
    corner.position = position;
    corner.normal = normalised(to_world(skinned.normals[corner.mesh][corner.vertex]));
}

} // namespace

Vec3 turn(const Vec3& v, float rot_degrees) {
    const float r = rot_degrees * std::numbers::pi_v<float> / 180.0f, s = std::sin(r), c = std::cos(r);
    return {v[0] * c - v[2] * s, v[1], v[0] * s + v[2] * c};
}

Prepared prepare(ro::gr2::Model model, std::string path) {
    Prepared out;
    out.path = std::move(path);
    for (const auto& texture : model.textures) {
        ro::TextureImage image;
        image.width = texture.image.width, image.height = texture.image.height;
        image.pixels.resize(std::size_t(image.width) * image.height);
        for (std::size_t i = 0; i < image.pixels.size(); ++i) {
            for (std::size_t c = 0; c < 4; ++c) image.pixels[i][c] = texture.image.rgba[i * 4 + c];
        }
        out.textures.push_back(std::move(image));
    }
    const auto texture_of = [&](const std::string& name) {
        for (std::size_t i = 0; i < model.textures.size(); ++i) {
            if (model.textures[i].file_name == name) return int(i);
        }
        return -1;
    };
    const auto skinned = skin_all(model, 0, model.animations.empty() ? nullptr : &model.animations.front());
    bool first = true;
    for (std::size_t m = 0; m < model.meshes.size(); ++m) {
        const auto& mesh = model.meshes[m];
        for (const auto& group : mesh.groups) {
            const int texture = group.texture.empty() ? -1 : texture_of(group.texture);
            auto part = std::ranges::find(out.parts, texture, &Part::texture);
            if (part == out.parts.end()) part = out.parts.insert(out.parts.end(), Part{texture, {}});
            for (std::size_t t = group.first; t < group.first + group.count && t < mesh.triangles.size(); ++t) {
                for (const auto index : mesh.triangles[t]) {
                    if (index >= mesh.vertices.size()) continue;
                    // v counts down from the top of the picture, as the pictures decode (props.rs parts).
                    Corner corner{{}, {}, mesh.vertices[index].uv, std::uint32_t(m), index};
                    place(corner, skinned, 0);
                    for (std::size_t a = 0; a < 3; ++a) {
                        out.low[a] = first ? corner.position[a] : std::min(out.low[a], corner.position[a]);
                        out.high[a] = first ? corner.position[a] : std::max(out.high[a], corner.position[a]);
                    }
                    first = false;
                    part->corners.push_back(corner);
                }
            }
        }
    }
    std::erase_if(out.parts, [](const Part& part) { return part.corners.empty(); });
    if (out.low[1] > 0) {
        out.lift = out.low[1];
        for (auto& part : out.parts)
            for (auto& corner : part.corners) corner.position[1] -= out.lift;
        out.high[1] -= out.lift, out.low[1] = 0;
    }
    model.textures.clear();
    out.model = std::move(model);
    return out;
}

std::string bank_path(const std::string& model_path, Action action) {
    const char* name = action == Action::move     ? "move"
                       : action == Action::attack ? "attack"
                       : action == Action::damage ? "damage"
                       : action == Action::dead   ? "dead"
                                                  : nullptr;
    const auto base = ro::gr2::base_name(model_path);
    if (!name || base.empty()) return {};
    return "data/model/3dmob_bone/" + std::string(1, base.back()) + "_" + name + ".gr2";
}

std::vector<Part> animate(const Prepared& prepared, float seconds, Action action, bool moving) {
    auto parts = prepared.parts;
    if (prepared.model.bones.empty()) return parts;
    const auto bank = [&](Action a) -> const ro::gr2::Animation* {
        const auto found = prepared.actions.find(a);
        return found == prepared.actions.end() ? nullptr : &found->second;
    };
    const auto* own = prepared.model.animations.empty() ? nullptr : &prepared.model.animations.front();
    const ro::gr2::Animation* animation = bank(action);
    float t = seconds;
    if (animation && (action == Action::attack || action == Action::damage) && t >= animation->duration) {
        animation = nullptr; // played once; what the unit does otherwise takes over
        action = Action::idle;
    }
    if (animation && action == Action::dead) {
        t = std::min(t, animation->duration * 0.999f); // pose() loops; stay on the last pose
    }
    if (!animation) {
        animation = moving && bank(Action::move) ? bank(Action::move) : own;
        t = seconds;
    }
    if (!animation) return parts;
    const auto skinned = skin_all(prepared.model, t, animation);
    for (auto& part : parts)
        for (auto& corner : part.corners) place(corner, skinned, prepared.lift);
    return parts;
}

} // namespace unit_model
