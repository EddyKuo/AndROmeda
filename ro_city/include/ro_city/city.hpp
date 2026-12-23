#pragma once

#include <array>
#include <cstdint>
#include <filesystem>
#include <optional>
#include <string>
#include <vector>

// A city made in Blender, read from one glTF binary
// (docs/2-dev/25-programs/255-ro-city-design.md). No OpenGL here: renderer.hpp
// draws it.
//
// Space is ro_client's world space: 5 units a walk cell, X east, Y up, Z
// north, origin at the map's south-west corner. glTF has 1 unit a cell and Z
// south; load_city() converts.
namespace ro_city {

inline constexpr float units_per_cell = 5;

using Mat4 = std::array<float, 16>; // column-major
using Vec3 = std::array<float, 3>;

// The object's ro_layer property in Blender.
enum class Layer : std::uint8_t { terrain, building, foliage, water };
inline constexpr int layer_count = 4;

struct Vertex {
    float position[3], normal[3], uv[2];
    std::uint8_t color[4];
};

struct Image {
    int width = 0, height = 0;
    std::vector<std::uint8_t> rgba;
    bool srgb = true; // colour pictures; normal and roughness maps are not
};

struct Material {
    std::string name;
    std::array<float, 4> color{1, 1, 1, 1};
    std::array<float, 3> emissive{};
    float roughness = 1, metallic = 0, normal_scale = 1, alpha_cut = 0;
    int color_image = -1, normal_image = -1, roughness_image = -1; // into City::images
    int glow_image = -1; // what shines by night, and in which colour
    bool two_sided = false, blend = false;
    // Ground ("splat_..."): roughness_image holds how much grass, earth and
    // rock (r, g, b) lies here; what is left over shows color_image. Those
    // three are the materials "ground/grass", "ground/earth" and
    // "ground/rock", laid out over the world, not over the tiles.
    bool splat = false;
};

struct Primitive {
    std::uint32_t first = 0, count = 0; // indices
    int material = -1;
};

struct Mesh {
    std::string name;
    std::vector<Vertex> vertices;
    std::vector<std::uint32_t> indices;
    std::vector<Primitive> primitives;
    Vec3 low{}, high{};
};

// What an object does by itself: its ro_motion property, written by
// blender/builder.py moving(), which explains the kinds. Turned into the
// mesh's own space here.
struct Motion {
    enum class Kind : std::uint8_t { none, turn, swing, slide, hour, minute, cloth, tied, frames };
    Kind kind = Kind::none;
    Vec3 axis{0, 1, 0};
    float seconds = 1;
    // Share of the seconds, then degrees or units. Cloth: how far it waves, its length.
    std::vector<std::array<float, 2>> keys;
    std::vector<Mat4> frames; // Kind::frames: where it is at equal steps of the seconds, after the last the first again
};
// "kind x y z seconds share:value ..." in Blender's axes and cells; no motion for text it does not know.
// "frames seconds m0 ... m11, ..." from ro_city_export: the original's own movement, 3x4 matrices row by row in
// glTF's axes and cells.
[[nodiscard]] Motion read_motion(const std::string& text);
// What goes between the object's matrix and its mesh at this moment. hour: the time
// on the clocks, 0 to 24; below 0 they run by `seconds`, a turn of the long hand in 64.
[[nodiscard]] Mat4 pose(const Motion& motion, double seconds, float hour);

struct Instance {
    int mesh = 0;
    Layer layer = Layer::building;
    Mat4 matrix{};
    std::string name;
    std::string source; // ro_source: the original model it stands for
    Motion motion;
};

// A tuft of grass or a stone on the ground, made when the city is read.
struct Tuft {
    Vec3 position;
    float angle, size;
    std::uint8_t color[4]; // the square root of linear light
};
struct TuftChunk {
    bool stone;
    std::uint32_t first, count; // in City::tufts
    Vec3 middle;
    float radius;
};

// Something that shines by night: a fire, or a few lit windows.
struct Lamp {
    // A lamp post holds its light high: its pool on the ground reaches further than a brazier's.
    static constexpr float fire_reach = 95, glass_reach = 115, window_reach = 55;
    Vec3 position{};
    float radius = 48;
    bool fire = false;  // shines all round: a lamp or a fire; else a window
    bool flame = false; // an open flame (brazier, torch, campfire) that flickers; a lamp behind glass burns steady
    // What the light comes through or from, where it is not glass or a fire's flames (lamp_light.hpp
    // kind_of): a window or a lantern of paper, a bed of coals, a candle.
    enum class Source : std::uint8_t { usual, paper, coals, candle } source = Source::usual;
    Vec3 facing{}; // the way a window looks; a fire shines all round
    std::optional<Vec3> tint; // a light the map itself places, in its own colour; it shines all round
};

// The light a room or dungeon keeps whatever the hour: from the map's .rsw
// (docs/2-dev/25-programs/255-ro-city-design.md). Directions in the client's world.
struct OwnLight {
    Vec3 toward_light{0, 1, 0};
    Vec3 diffuse{1, 1, 1}, ambient{0.3f, 0.3f, 0.3f};
    float glow = 1; // how strongly the lamps burn
};
// One colour a ground cell (r, g, b, 255) of the original map, row by row to the north.
struct CellColors {
    int width = 0, height = 0;
    std::vector<unsigned char> values;
};
// Which lamps reach each square of the town, so that all of them can shine and
// a pixel still asks only a few. Slot s of square (x, z) is at
// (s * height + z) * width + x; -1 after the last.
struct LampGrid {
    static constexpr int slots = 16;
    static constexpr float step = 20;
    int width = 0, height = 0;
    float x = 0, z = 0; // its corner
    std::vector<int> lamps;
};
[[nodiscard]] LampGrid spread(const std::vector<Lamp>& lamps);
// The water's bed on a grid over the world: how deep it lies (negative on
// land) and how far the bank is, a pair a cell, row by row to the north.
struct Shore {
    int width = 0, height = 0;
    float x = 0, z = 0, size_x = 1, size_z = 1;
    std::vector<float> values;
    // The current over the same ground at half the cells (river.hpp current()):
    // velocity x, z in units a second, white water 0..1, and 0; four a cell.
    // Empty where the water lies still.
    int flow_width = 0, flow_height = 0;
    std::vector<float> flow;
};
// Water that springs on high ground and runs down the ground's lowest way into
// the water layer (river.hpp fall_from()).
struct Fall {
    std::vector<Vec3> path; // its middle from the spring to the water, world units
    float width = 10;
};

struct City {
    std::vector<Image> images;
    std::vector<Material> materials;
    std::vector<Mesh> meshes;
    std::vector<Instance> instances;
    std::vector<Tuft> tufts;
    std::vector<TuftChunk> tuft_chunks;
    std::vector<Lamp> lamps;
    std::optional<OwnLight> own_light; // set: no sun, no sky and no weather
    std::optional<Vec3> tint;          // the colour of the light in the open: a town under smog
    float day_dim = 1;                 // what its light by day is multiplied with; the night stays
    float day_vivid = 1;               // how rich its colours are by day: 1 as the hour's tone leaves them, 0 grey
    Vec3 basin_color{1, 1, 1};         // what the water in basins is multiplied with
    CellColors floor_light;            // the coloured light painted on the ground (.gnd lightmaps); empty for most
    float floor_over = 0;              // 1: laid over the finished ground as the original does, so that it shows by day
    CellColors tile_color;             // what the ground tops are multiplied with, linear over 1.5, as sRGB
    Shore shore;
    // Where water springs: the water layer's ro_springs, "x y width;..." in cells (x east, y north).
    std::vector<Vec3> springs; // x, z, width in world units
    std::vector<Fall> falls;
    Vec3 low{}, high{};

    [[nodiscard]] std::size_t triangles() const; // with repeats
};

// Throws std::runtime_error with the reason when the file cannot be used.
[[nodiscard]] City load_city(const std::filesystem::path& path);
// The same for a .glb already in memory, for example read out of a GRF. name is
// only used in messages and to find files the .glb points to (a .glb we write has none).
[[nodiscard]] City load_city(std::string bytes, const std::filesystem::path& name);

} // namespace ro_city
