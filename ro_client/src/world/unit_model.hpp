// Units drawn as Granny models instead of sprites (318-gr2.md): the Emperium, the
// guardians, the guild flag and the treasure boxes. Each is the model's mesh
// skinned to its skeleton, playing the file's own (idle) animation, standing
// on its cell, turned by its facing.
// Follows rustnarok-client src/props.rs (MIT OR Apache-2.0); no GL here, so
// ro_unit_model_test can check the geometry.
#pragma once

#include "ro/gr2.hpp"
#include "ro/texture.hpp"

#include <array>
#include <cstdint>
#include <map>
#include <string>
#include <vector>

namespace unit_model {

using Vec3 = std::array<float, 3>;

// World units per model unit. rustnarok props.rs SCALE = 0.7, marked there as
// a guess (the models are in inches, UnitsPerMeter 39.37, and nothing in the
// data says how big a cell is to them); the same cell size (5 units) as here.
inline constexpr float scale = 0.7f;

// A model axis as the world has it. The twRO models are 3ds Max exports
// (ArtToolInfo right +x, up +z; ro_gr2_test prints them): up +z is up (+y).
// Their faces look along -y, which goes south (-z) so a unit of direction 0
// faces the camera, and +x goes east: Max is right-handed and this world
// (X east, Y up, Z north) left-handed, so one axis flips. rustnarok props.rs
// to_world takes +y as the front ([-x, z, -y]); with that the guardians'
// faces and the guild flag's emblem plate showed at direction 4 (north)
// instead of 0 in the --gr2-preview screenshots, so this is that turned half
// way round (inference from those screenshots, 318-gr2.md).
[[nodiscard]] inline Vec3 to_world(const Vec3& v) { return {v[0], v[2], v[1]}; }

// Turns about the vertical so what faced south faces rot degrees (0 south,
// 90 east) (props.rs turn).
[[nodiscard]] Vec3 turn(const Vec3& v, float rot_degrees);

// The facing in degrees of a unit direction (0 south, 1 south-west, 2 west,
// ... 6 east, counter-clockwise seen from above as in the ACT directions):
// 0 south, 90 east (inference from props.rs's "0 south, 90 east").
[[nodiscard]] inline float facing_degrees(unsigned direction) { return float((8 - direction % 8) % 8) * 45.0f; }

struct Corner {
    Vec3 position, normal; // world units, standing on the origin facing south
    std::array<float, 2> uv;
    std::uint32_t mesh = 0, vertex = 0; // where it comes from in the model
};

struct Part {
    int texture = -1; // index into Prepared::textures, or -1 (drawn untextured)
    std::vector<Corner> corners; // three per triangle
};

// The corners are placed as the file's first animation has them at its
// start (the bind pose when it has none). A model whose lowest corner is
// then above its feet is set down on them, by `lift` world units (the
// treasure box floats over its feet in its bind pose; inference that it
// should stand on the ground).
// What a unit is doing, for the animation banks.
enum class Action { idle, move, attack, damage, dead };

struct Prepared {
    std::string path;
    std::vector<ro::TextureImage> textures;
    std::vector<Part> parts;
    Vec3 low{}, high{}; // the box the corners fit in
    float lift = 0;
    ro::gr2::Model model; // meshes, skeleton and animations (textures moved out)
    // The other actions' animations (bank_path), for the bones of model.
    std::map<Action, ro::gr2::Animation> actions;
};

// The bank holding a model's animation for action:
// data/model/3dmob_bone/<digit>_<action>.gr2, the digit being the last
// character of the model's base name (aguardian90_8 -> 8_move). The twRO
// data0.grf has 7, 8 and 9 for move, attack, damage and dead, 1_attack,
// 2_damage and 2_dead (318-gr2.md); open-midgard's SDK reference poses in
// tools/tests/gr2_pose_reference.json pair the guardians and the flag with
// these files the same way, and ro_gr2_test matches them. Empty for idle,
// which is the model's own animation.
[[nodiscard]] std::string bank_path(const std::string& model_path, Action action);

// The triangles of model grouped by texture, in world units (props.rs parts
// and Prop::load); a group whose texture the file does not carry is drawn
// untextured (props.rs falls back to a bitmap in data/texture/, then grey;
// every twRO model carries all of its textures, ro_gr2_test).
[[nodiscard]] Prepared prepare(ro::gr2::Model model, std::string path);

// The parts at `seconds` into action (the model's own animation for idle or
// an action it has no bank for), set down by the same lift. Idle and move
// loop; attack and damage play once and then idle (or move) takes over;
// dead holds its last pose. The parts as prepared when nothing animates.
[[nodiscard]] std::vector<Part> animate(const Prepared& prepared, float seconds, Action action = Action::idle,
                                        bool moving = false);

} // namespace unit_model
