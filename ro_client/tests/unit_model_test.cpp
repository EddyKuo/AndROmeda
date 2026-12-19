// world/unit_model.hpp (318-gr2.md): model axes to world axes, turning by the
// facing, and grouping a model's triangles by texture. The axis and turn
// cases follow rustnarok-client src/props.rs tests (MIT OR Apache-2.0).
#include "world/unit_model.hpp"

#include <cmath>
#include <iostream>
#include <stdexcept>
#include <string>

namespace {

void require(bool condition, const std::string& message) {
    if (!condition) throw std::runtime_error(message);
}

void near(const unit_model::Vec3& a, const unit_model::Vec3& b, const std::string& what) {
    for (int i = 0; i < 3; ++i) require(std::abs(a[std::size_t(i)] - b[std::size_t(i)]) < 1e-5f, what);
}

} // namespace

int main() {
    try {
        using namespace unit_model;
        // The models face -y, +x is east, up +z; the world's south is -z and up +y.
        near(to_world({0, -1, 0}), {0, 0, -1}, "front is south");
        near(to_world({1, 0, 0}), {1, 0, 0}, "+x is east");
        near(to_world({0, 0, 1}), {0, 1, 0}, "up is up");
        // Turning takes south to the facing.
        near(turn({0, 0, -1}, 0), {0, 0, -1}, "turn 0");
        near(turn({0, 0, -1}, 90), {1, 0, 0}, "turn 90 is east");
        near(turn({0, 0, -1}, 180), {0, 0, 1}, "turn 180 is north");
        near(turn({0, 2, 0}, 45), {0, 2, 0}, "up stays up");
        // Directions 0 south, 2 west, 4 north, 6 east.
        require(facing_degrees(0) == 0 && facing_degrees(6) == 90 && facing_degrees(4) == 180 &&
                    facing_degrees(2) == 270 && facing_degrees(8) == 0,
                "facing degrees");
        near(turn({0, 0, -1}, facing_degrees(2)), {-1, 0, 0}, "direction 2 faces west");

        // Two meshes, two textures, one group without a texture the file carries.
        ro::gr2::Model model;
        ro::gr2::Mesh mesh;
        mesh.vertices = {{{0, 0, 0}, {0, -1, 0}, {0, 0}}, {{10, 0, 0}, {0, -1, 0}, {1, 0}},
                         {{10, 0, 20}, {0, -1, 0}, {1, 1}}, {{0, 0, 20}, {0, -1, 0}, {0, 1}}};
        mesh.triangles = {{0, 1, 2}, {0, 2, 3}};
        mesh.groups = {{0, 1, "C:\\a.tif"}, {1, 1, "C:\\missing.tif"}};
        model.meshes = {mesh, mesh};
        model.meshes[1].groups = {{0, 2, "C:\\a.tif"}};
        model.textures.push_back({"C:\\a.tif", {2, 1, {1, 2, 3, 4, 5, 6, 7, 8}}});
        const auto prepared = prepare(model, "data/model/3dmob/x.gr2");
        require(prepared.parts.size() == 2, "parts by texture");
        require(prepared.parts[0].texture == 0 && prepared.parts[0].corners.size() == 9, "textured part");
        require(prepared.parts[1].texture == -1 && prepared.parts[1].corners.size() == 3, "untextured part");
        require(prepared.textures.size() == 1 && prepared.textures[0].width == 2 &&
                    prepared.textures[0].pixels[1] == ro::Rgba{5, 6, 7, 8},
                "texture pixels");
        // 20 model units up are 14 world units (scale 0.7); 10 along +x are 7 east.
        near(prepared.high, {10 * scale, 20 * scale, 0}, "box high");
        near(prepared.low, {0, 0, 0}, "box low");
        near(prepared.parts[0].corners[0].normal, {0, 0, -1}, "normal: -y faces south");
        // A model above its feet is set down on them.
        auto floating = model;
        for (auto& m : floating.meshes)
            for (auto& v : m.vertices) v.position[2] += 5;
        const auto set_down = prepare(floating, "f.gr2");
        near(set_down.low, {0, 0, 0}, "set down: low");
        near(set_down.high, {10 * scale, 20 * scale, 0}, "set down: high");

        // Banks by the digit ending the model's name.
        require(bank_path("data/model/3dmob/aguardian90_8.gr2", Action::move) == "data/model/3dmob_bone/8_move.gr2" &&
                    bank_path("data/model/3dmob/guildflag90_1.gr2", Action::attack) ==
                        "data/model/3dmob_bone/1_attack.gr2" &&
                    bank_path("data/model/3dmob/treasurebox_2.gr2", Action::idle).empty(),
                "bank paths");

        // One bone moving the mesh along +x: its own animation 0 -> 10 over
        // a second, the attack bank -10 -> 0 (half a second), dead 0 -> 20,
        // move a constant 5.
        const auto along = [](float from, float to, float length) {
            ro::gr2::Animation a{"a", length, 0, {}};
            a.tracks.push_back({"root", {1, {0, length}, {from, 0, 0, to, 0, 0}}, {}, {}});
            return a;
        };
        ro::gr2::Model rigged;
        rigged.meshes = {mesh};
        rigged.meshes[0].groups = {{0, 2, ""}};
        rigged.meshes[0].bone_bindings = {"root"};
        rigged.bones = {{"root", -1, {}}};
        rigged.animations = {along(0, 10, 1)};
        auto animated = prepare(rigged, "data/model/3dmob/x_8.gr2");
        animated.actions[Action::attack] = along(-10, 0, 0.5f);
        animated.actions[Action::dead] = along(0, 20, 1);
        animated.actions[Action::move] = along(5, 5, 1);
        const auto first_x = [&](float t, Action a, bool moving = false) {
            return animate(animated, t, a, moving)[0].corners[0].position[0];
        };
        const auto is = [](float a, float b) { return std::abs(a - b) < 1e-4f; };
        require(is(first_x(0.5f, Action::idle), 5 * scale) && is(first_x(1.25f, Action::idle), 2.5f * scale),
                "idle loops the model's own animation");
        require(is(first_x(0.25f, Action::attack), -5 * scale), "attack plays its bank");
        require(is(first_x(0.75f, Action::attack), 7.5f * scale), "after the attack, idle");
        require(is(first_x(0.75f, Action::attack, true), 5 * scale), "after the attack, walking");
        require(is(first_x(5, Action::dead), 20 * 0.999f * scale), "dead holds its last pose");
        require(is(first_x(0.3f, Action::damage), 3 * scale), "no damage bank: the model's own");
        require(is(first_x(0.3f, Action::move), 5 * scale), "move bank");
    } catch (const std::exception& error) {
        std::cerr << "FAIL: " << error.what() << '\n';
        return 1;
    }
    std::cout << "unit model checks passed\n";
    return 0;
}
