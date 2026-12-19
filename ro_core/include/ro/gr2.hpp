// Granny 2 model files (.gr2, file format version 6, 32-bit little endian):
// the container with its compressed sections and relocations, the
// self-describing type tree, the meshes of a model in their bind pose, the
// embedded textures, the skeleton, the animations' curves, and posing and
// skinning a model with them.
// Ported from rustnarok-client src/gr2.rs, src/gr2/oodle0.rs and
// src/gr2/bink.rs (MIT OR Apache-2.0). Every parse error throws
// std::runtime_error; nothing here touches the GPU.
#pragma once

#include <array>
#include <cstddef>
#include <cstdint>
#include <span>
#include <string>
#include <string_view>
#include <vector>

namespace ro::gr2 {

// A corrupt header must not ask for more than this per section (inference:
// the largest twRO model section is far below 1 MiB).
inline constexpr std::size_t max_section_bytes = std::size_t(64) << 20;

// A place in the file's data: a section and an offset in it.
struct Ptr {
    std::uint32_t section = 0, offset = 0;
    friend bool operator==(const Ptr&, const Ptr&) = default;
    friend auto operator<=>(const Ptr&, const Ptr&) = default;
};

// One section header (44 bytes, gr2.rs SECTION_HEADER): compression 0 plain
// or 1 Oodle0, where its packed bytes are, how big it unpacks to, the two
// Oodle0 run stops, and its relocation table.
struct SectionHeader {
    std::uint32_t compression = 0, offset = 0, size = 0, expanded = 0;
    std::uint32_t first_16 = 0, first_8 = 0, relocations_at = 0, relocation_count = 0;
};

// The file header and file info as read before unpacking (gr2.rs
// Gr2::parse, lines 133-150).
struct Header {
    std::uint32_t version = 0;
    std::vector<SectionHeader> sections;
    Ptr root_type, root;
};

[[nodiscard]] Header read_header(std::span<const std::uint8_t> bytes);

// Oodle0 (compression 1): unpacks to stops[2] bytes, the three runs ending at
// the stops (gr2/oodle0.rs decompress).
[[nodiscard]] std::vector<std::uint8_t> decompress_oodle0(std::span<const std::uint8_t> data,
                                                          std::array<std::size_t, 3> stops);

// A decoded picture, 8-bit straight RGBA, top row first.
struct Image {
    unsigned width = 0, height = 0;
    std::vector<std::uint8_t> rgba;
};
// Texture encoding 3 (gr2/bink.rs decode).
[[nodiscard]] Image decode_texture(std::span<const std::uint8_t> pixels, std::size_t width, std::size_t height);

// A parsed container: its sections unpacked, its pointers resolved.
class File {
public:
    [[nodiscard]] static File parse(std::span<const std::uint8_t> bytes);
    [[nodiscard]] const Header& header() const { return header_; }
    [[nodiscard]] const std::vector<std::vector<std::uint8_t>>& sections() const { return sections_; }
    [[nodiscard]] std::size_t pointer_count() const { return pointers_.size(); }

    // Internal access for the object reader in gr2.cpp.
    struct Access;

private:
    Header header_;
    std::vector<std::vector<std::uint8_t>> sections_;
    std::vector<std::pair<Ptr, Ptr>> pointers_; // sorted by the first
};

struct Vertex {
    std::array<float, 3> position{}, normal{0, 1, 0};
    std::array<float, 2> uv{};
    // Skinning: up to four indices into Mesh::bone_bindings and their
    // weights (0..1). A layout with BoneIndices but no BoneWeights binds each
    // vertex wholly to its first index; with neither, to binding 0.
    std::array<std::uint8_t, 4> bones{};
    std::array<float, 4> weights{1, 0, 0, 0};
};

struct Group {
    std::size_t first = 0, count = 0; // triangles
    std::string texture;              // the exporter's file name, or empty
    friend bool operator==(const Group&, const Group&) = default;
};

// A mesh in its bind pose: triangles are index triples, each group using one texture.
struct Mesh {
    std::string name;
    std::vector<Vertex> vertices;
    std::vector<std::array<std::uint32_t, 3>> triangles;
    std::vector<Group> groups;
    // The skeleton bones the vertices' bone indices name (BoneBindings BoneName).
    std::vector<std::string> bone_bindings;
};

// granny_transform (68 bytes): flags, position, orientation (x, y, z, w),
// a 3x3 scale/shear.
struct Transform {
    std::uint32_t flags = 0;
    std::array<float, 3> position{};
    std::array<float, 4> orientation{0, 0, 0, 1};
    std::array<float, 9> scale_shear{1, 0, 0, 0, 1, 0, 0, 0, 1};
};

struct Bone {
    std::string name;
    std::int32_t parent = -1;
    Transform local;
    std::array<float, 16> inverse_world{1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1}; // column-major
};

// A curve as the twRO files store it (the old granny_curve layout: Degree,
// Knots, Controls; ro_gr2_test): knots.size() keys of dimension
// controls.size() / knots.size() each. No knots: the bone keeps its rest value.
struct Curve {
    std::int32_t degree = 0;
    std::vector<float> knots, controls;
};

struct Track {
    std::string name; // the bone it moves
    Curve position, orientation, scale_shear;
};

struct Animation {
    std::string name; // the exporter's .max file
    float duration = 0, time_step = 0;
    std::vector<Track> tracks;
};

struct Texture {
    std::string file_name; // as the exporter wrote it (what Group::texture names)
    Image image;
};

struct Model {
    std::vector<Mesh> meshes;
    std::vector<Texture> textures;
    std::vector<Bone> bones; // the first skeleton's
    std::vector<Animation> animations;
    // The meter in model units, and the exporter's right, up and back axes.
    float units_per_meter = 1;
    std::array<std::array<float, 3>, 3> axes{{{1, 0, 0}, {0, 1, 0}, {0, 0, 1}}};

    // The smallest and largest corner of all vertices ({} when there are none).
    [[nodiscard]] std::array<std::array<float, 3>, 2> bounds() const;
};

// The model in a .gr2 file; throws when it has no mesh (allow_empty: an
// animation-only file such as data/model/3dmob_bone/*.gr2 is accepted).
[[nodiscard]] Model read_model(std::span<const std::uint8_t> bytes, bool allow_empty = false);

// The value of curve at time t (seconds), dimension values per key, or empty
// when the curve has no keys (gr2_pose.cpp).
[[nodiscard]] std::vector<float> evaluate(const Curve& curve, float t, std::size_t dimension);

// The skinning matrix of every bone (world pose times inverse_world,
// column-major) for animation at t seconds, looped; a bone without a track
// (or a null animation) keeps its rest transform (gr2_pose.cpp).
[[nodiscard]] std::vector<std::array<float, 16>> pose(const std::vector<Bone>& bones, const Animation* animation,
                                                      float t);

// The mesh's vertex positions and normals under the skinning matrices; a
// binding that names no bone of the skeleton leaves its share in place.
void skin(const Mesh& mesh, const std::vector<Bone>& bones, const std::vector<std::array<float, 16>>& matrices,
          std::vector<std::array<float, 3>>& positions, std::vector<std::array<float, 3>>& normals);

// The base name (no folders, no extension) of an exporter's file name,
// whichever slash it used (gr2.rs base_name).
[[nodiscard]] std::string_view base_name(std::string_view path);

} // namespace ro::gr2
