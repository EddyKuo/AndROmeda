// Granny 2 reader tests (ro/gr2.hpp). The built file, the Oodle0 encoder and
// the flat texture follow rustnarok-client src/gr2/tests.rs,
// src/gr2/oodle0.rs tests and src/gr2/bink.rs tests (MIT OR Apache-2.0).
// The twRO files are read from assets/twro when it can be found (argv[1],
// RO_TWRO_ASSETS, or assets/twro / ro-research/assets/twro above the source
// tree); without them those checks are skipped with a message.
#include "../src/gr2_coder.hpp"

#include <ro/gr2.hpp>
#include <ro/grf.hpp>

#include <nlohmann/json.hpp>

#include <algorithm>
#include <cmath>
#include <cstring>
#include <cstdlib>
#include <filesystem>
#include <fstream>
#include <iostream>
#include <optional>
#include <random>
#include <stdexcept>
#include <string>
#include <tuple>
#include <vector>

namespace {

using Bytes = std::vector<std::uint8_t>;

void require(bool condition, const std::string& message) {
    if (!condition) throw std::runtime_error(message);
}

void put32(Bytes& bytes, std::size_t at, std::uint32_t word) {
    for (int i = 0; i < 4; ++i) bytes[at + std::size_t(i)] = std::uint8_t(word >> (8 * i));
}

// --- a file built by hand (gr2/tests.rs struct Section) ---------------------

namespace kind {
constexpr std::uint32_t reference = 2, reference_to_array = 3, array_of_references = 4, variant_array = 7, string = 8,
                        real32 = 10, uint8 = 12, int32 = 19;
}

struct Section {
    Bytes data;
    std::vector<std::pair<std::uint32_t, std::uint32_t>> pointers;

    std::uint32_t put(const Bytes& bytes) {
        while (data.size() % 4) data.push_back(0);
        data.insert(data.end(), bytes.begin(), bytes.end());
        return std::uint32_t(data.size() - bytes.size());
    }
    std::uint32_t words(const std::vector<std::uint32_t>& values) {
        Bytes bytes(values.size() * 4);
        for (std::size_t i = 0; i < values.size(); ++i) put32(bytes, i * 4, values[i]);
        return put(bytes);
    }
    std::uint32_t string(const std::string& text) {
        Bytes bytes(text.begin(), text.end());
        bytes.push_back(0);
        return put(bytes);
    }
    void point(std::uint32_t at, std::uint32_t target) { pointers.emplace_back(at, target); }
    // A struct type: (kind, name, referenced type, width) per member.
    std::uint32_t type_of(const std::vector<std::tuple<std::uint32_t, std::string, std::optional<std::uint32_t>,
                                                       std::uint32_t>>& members) {
        const auto start = put(Bytes((members.size() + 1) * 32, 0));
        for (std::size_t i = 0; i < members.size(); ++i) {
            const auto& [k, name, reference, width] = members[i];
            const auto at = start + std::uint32_t(i * 32);
            put32(data, at, k);
            put32(data, at + 12, width);
            const auto text = string(name);
            point(at + 4, text);
            if (reference) point(at + 8, *reference);
        }
        return start;
    }
    Bytes file(std::uint32_t root_type, std::uint32_t root) const {
        const std::size_t header = 0x80, relocations = header + 44;
        const std::size_t data_at = relocations + pointers.size() * 12;
        Bytes out(data_at, 0);
        const std::uint8_t magic[16]{0xb8, 0x67, 0xb0, 0xca, 0xf8, 0x6d, 0xb1, 0x0f,
                                     0x84, 0x72, 0x8c, 0x7e, 0x5e, 0x19, 0x00, 0x1e};
        std::copy(std::begin(magic), std::end(magic), out.begin());
        put32(out, 16, std::uint32_t(header));
        put32(out, 32, 6);
        put32(out, 44, std::uint32_t(header - 32));
        put32(out, 48, 1);
        put32(out, 56, root_type);
        put32(out, 64, root);
        put32(out, header + 4, std::uint32_t(data_at));
        put32(out, header + 8, std::uint32_t(data.size()));
        put32(out, header + 12, std::uint32_t(data.size()));
        put32(out, header + 28, std::uint32_t(relocations));
        put32(out, header + 32, std::uint32_t(pointers.size()));
        for (std::size_t i = 0; i < pointers.size(); ++i) {
            put32(out, relocations + i * 12, pointers[i].first);
            put32(out, relocations + i * 12 + 8, pointers[i].second);
        }
        out.insert(out.end(), data.begin(), data.end());
        return out;
    }
};

Bytes floats(const std::vector<float>& values) {
    Bytes out(values.size() * 4);
    for (std::size_t i = 0; i < values.size(); ++i) {
        std::uint32_t bits;
        std::memcpy(&bits, &values[i], 4);
        put32(out, i * 4, bits);
    }
    return out;
}

// A mesh "m" of a square (4 vertices, 2 triangles) in the x/z plane, 3 high
// in z, textured by "C:\art\wall.tif" (gr2/tests.rs square_file).
Bytes square_file() {
    Section s;
    const auto texture_type = s.type_of({{kind::string, "FromFileName", std::nullopt, 0}});
    const auto material_type = s.type_of({{kind::reference, "Texture", texture_type, 0}});
    const auto binding_type = s.type_of({{kind::reference, "Material", material_type, 0}});
    const auto group_type = s.type_of({{kind::int32, "MaterialIndex", std::nullopt, 0},
                                       {kind::int32, "TriFirst", std::nullopt, 0},
                                       {kind::int32, "TriCount", std::nullopt, 0}});
    const auto index_type = s.type_of({{kind::int32, "Int32", std::nullopt, 0}});
    const auto vertex_type = s.type_of({{kind::real32, "Position", std::nullopt, 3},
                                        {kind::uint8, "BoneIndices", std::nullopt, 4},
                                        {kind::real32, "Normal", std::nullopt, 3},
                                        {kind::real32, "TextureCoordinates0", std::nullopt, 2}});
    const auto data_type = s.type_of({{kind::variant_array, "Vertices", 0u, 0}});
    const auto topology_type = s.type_of({{kind::reference_to_array, "Groups", group_type, 0},
                                          {kind::reference_to_array, "Indices", index_type, 0}});
    const auto mesh_type = s.type_of({{kind::string, "Name", std::nullopt, 0},
                                      {kind::reference, "PrimaryVertexData", data_type, 0},
                                      {kind::reference, "PrimaryTopology", topology_type, 0},
                                      {kind::reference_to_array, "MaterialBindings", binding_type, 0}});
    const auto root_type = s.type_of({{kind::array_of_references, "Meshes", mesh_type, 0}});
    const auto texture = s.words({0});
    s.point(texture, s.string("C:\\art\\wall.tif"));
    const auto material = s.words({0});
    s.point(material, texture);
    const auto binding = s.words({0});
    s.point(binding, material);
    Bytes vertices;
    const float corners[4][5]{{0, 0, 0, 0, 0}, {2, 0, 0, 1, 0}, {2, 0, 3, 1, 1}, {0, 0, 3, 0, 1}};
    for (const auto& c : corners) {
        const auto position = floats({c[0], c[1], c[2]});
        vertices.insert(vertices.end(), position.begin(), position.end());
        vertices.insert(vertices.end(), 4, 0);
        const auto rest = floats({0, -1, 0, c[3], c[4]});
        vertices.insert(vertices.end(), rest.begin(), rest.end());
    }
    const auto vertex_data = s.put(vertices);
    const auto data = s.words({0, 4, 0});
    s.point(data, vertex_type);
    s.point(data + 8, vertex_data);
    const auto indices = s.words({0, 1, 2, 0, 2, 3});
    const auto groups = s.words({0, 0, 2});
    const auto topology = s.words({2, 0, 6, 0});
    s.point(topology + 4, groups);
    s.point(topology + 12, indices);
    const auto mesh_name = s.string("m");
    const auto mesh = s.words({0, 0, 0, 1, 0});
    s.point(mesh, mesh_name);
    s.point(mesh + 4, data);
    s.point(mesh + 8, topology);
    s.point(mesh + 16, binding);
    const auto list = s.words({0});
    s.point(list, mesh);
    const auto root = s.words({1, 0});
    s.point(root + 4, list);
    return s.file(root_type, root);
}

void test_built_file() {
    const auto bytes = square_file();
    const auto header = ro::gr2::read_header(bytes);
    require(header.version == 6 && header.sections.size() == 1 && header.sections[0].compression == 0,
            "built header");
    const auto model = ro::gr2::read_model(bytes);
    require(model.meshes.size() == 1, "built: one mesh");
    const auto& mesh = model.meshes[0];
    require(mesh.name == "m" && mesh.vertices.size() == 4, "built: mesh name and vertices");
    const auto& v = mesh.vertices[2];
    require(v.position == std::array<float, 3>{2, 0, 3} && v.normal == std::array<float, 3>{0, -1, 0} &&
                v.uv == std::array<float, 2>{1, 1},
            "built: vertex 2");
    require(mesh.triangles.size() == 2 && mesh.triangles[1] == std::array<std::uint32_t, 3>{0, 2, 3},
            "built: triangles");
    require(mesh.groups.size() == 1 && mesh.groups[0] == ro::gr2::Group{0, 2, "C:\\art\\wall.tif"}, "built: group");
    const auto box = model.bounds();
    require(box[0] == std::array<float, 3>{0, 0, 0} && box[1] == std::array<float, 3>{2, 0, 3}, "built: bounds");
    require(ro::gr2::base_name("D:\\ChalesWORK_2003\\0124HG\\guardian copy.tif") == "guardian copy" &&
                ro::gr2::base_name("a/b/c.d.png") == "c.d" && ro::gr2::base_name("plain") == "plain",
            "base_name");
}

// --- Oodle0 round trip (oodle0.rs tests: struct Encoder) ---------------------

using ro::gr2::detail::Model;

struct Encoder {
    std::uint32_t low = 0, high = 0x7fffffff, pending = 0;
    std::vector<bool> bits;

    void emit(bool bit) {
        bits.push_back(bit);
        for (std::uint32_t i = 0; i < pending; ++i) bits.push_back(!bit);
        pending = 0;
    }
    void encode(std::uint32_t start, std::uint32_t freq, std::uint32_t total) {
        const std::uint64_t range = std::uint64_t(high - low) + 1;
        const auto h = std::uint32_t(std::uint64_t(low) + range * (start + freq) / total - 1);
        const auto l = std::uint32_t(std::uint64_t(low) + range * start / total);
        low = l, high = h;
        for (;;) {
            if (((low ^ high) & 0x40000000) == 0) {
                emit((low & 0x40000000) != 0);
                low = (low << 1) & 0x7fffffff;
                high = ((high << 1) | 1) & 0x7fffffff;
            } else if ((low & 0x20000000) != 0 && (high & 0x20000000) == 0) {
                ++pending;
                low = (low & 0x1fffffff) << 1;
                high = ((high << 1) | 0x40000001) & 0x7fffffff;
            } else {
                break;
            }
        }
    }
    Bytes finish() {
        ++pending;
        emit((low & 0x20000000) != 0);
        bits.insert(bits.end(), 96, false);
        Bytes out;
        for (std::size_t i = 0; i < bits.size(); i += 32) {
            std::uint32_t word = 0;
            for (std::size_t b = 0; b < 32 && i + b < bits.size(); ++b) word |= std::uint32_t(bits[i + b]) << b;
            for (int k = 0; k < 4; ++k) out.push_back(std::uint8_t(word >> (8 * k)));
        }
        return out;
    }
    void symbol(Model& model, std::uint16_t value, std::uint32_t n) {
        if (model.total() >= 0x4000) model.rescale();
        std::size_t slot = 0;
        for (std::size_t s = 1; s <= model.count; ++s) {
            if (model.symbols[s] == value && model.f[s] != 0) {
                slot = s;
                break;
            }
        }
        std::uint32_t start = 0;
        for (std::size_t s = 0; s < slot; ++s) start += model.f[s];
        const auto found = model.find(std::uint16_t(start));
        require(found && found->first == slot && found->second == start, "encoder: find");
        encode(start, model.f[slot], std::uint32_t(model.total()) - 1);
        ++model.f[slot];
        if (slot == 0) {
            ++model.count;
            model.add(model.count, 0x20002);
            if (model.count == model.max_count) {
                const auto minus = std::uint32_t(std::uint16_t(-model.f[0]));
                model.add(0, minus << 16 | minus);
            }
            model.symbols[model.count] = value;
            encode(value, 1, n);
        }
    }
};

// Codes literals only: every length class is 0 (oodle0.rs literal_stream).
Bytes literal_stream(const Bytes& bytes, std::uint16_t literal_slots) {
    Model classes(8), literals(literal_slots);
    Encoder encoder;
    for (const auto byte : bytes) {
        encoder.symbol(classes, 0, 65);
        encoder.symbol(literals, byte, 256);
    }
    Bytes stream(36, 0);
    for (std::size_t set = 0; set < 3; ++set) {
        put32(stream, set * 12, 256);
        put32(stream, set * 12 + 4, literal_slots);
        put32(stream, set * 12 + 8, 0x08080808);
    }
    const auto coded = encoder.finish();
    stream.insert(stream.end(), coded.begin(), coded.end());
    return stream;
}

void test_oodle0() {
    // 20 distinct bytes in 3000 literals: the models escape, grow and rescale.
    Bytes text;
    for (std::uint32_t n = 0; n < 3000; ++n) text.push_back(std::uint8_t(((n * n + n / 7) % 20) * 11));
    auto packed = literal_stream(text, 32);
    require(ro::gr2::decompress_oodle0(packed, {text.size(), text.size(), text.size()}) == text, "oodle0 round trip");
    // A full alphabet drops its escape.
    Bytes small;
    for (std::uint32_t n = 0; n < 200; ++n) small.push_back(std::uint8_t(n % 5));
    packed = literal_stream(small, 5);
    require(ro::gr2::decompress_oodle0(packed, {small.size(), small.size(), small.size()}) == small,
            "oodle0 full alphabet");
    bool refused = false;
    try {
        (void)ro::gr2::decompress_oodle0(Bytes(20, 0), {4, 4, 4});
    } catch (const std::runtime_error&) {
        refused = true;
    }
    require(refused, "oodle0 short stream accepted");
}

// --- texture encoding 3 (bink.rs tests) -------------------------------------

struct BitWriter {
    std::vector<bool> bits;
    void put(std::uint32_t value, std::uint32_t count) {
        for (std::uint32_t b = 0; b < count; ++b) bits.push_back((value >> b) & 1);
    }
    Bytes bytes() const {
        Bytes out;
        for (std::size_t i = 0; i < bits.size(); i += 32) {
            std::uint32_t word = 0;
            for (std::size_t b = 0; b < 32 && i + b < bits.size(); ++b) word |= std::uint32_t(bits[i + b]) << b;
            for (int k = 0; k < 4; ++k) out.push_back(std::uint8_t(word >> (8 * k)));
        }
        return out;
    }
};

// A plane whose lowest band is low and whose 12 detail bands are 0.
Bytes flat_plane(std::uint32_t low) {
    BitWriter bits;
    bits.put(1, 1);
    bits.put(low, 16);
    for (int i = 0; i < 12; ++i) bits.put(1, 16), bits.put(1, 1), bits.put(0, 16);
    const auto raw = bits.bytes();
    Bytes out(8, 0);
    put32(out, 0, 4);
    put32(out, 4, std::uint32_t(raw.size()));
    out.insert(out.end(), 4, 0);
    out.insert(out.end(), raw.begin(), raw.end());
    return out;
}

// de Boor on the shifted knot array (gr2_pose.cpp).
void test_curves() {
    const auto at = [](const ro::gr2::Curve& curve, float t) { return ro::gr2::evaluate(curve, t, 1).at(0); };
    const auto close = [](float a, float b) { return std::abs(a - b) < 1e-5f; };
    const ro::gr2::Curve linear{1, {0, 1, 2}, {0, 10, 20}};
    require(close(at(linear, 0.5f), 5) && close(at(linear, 1.5f), 15) && close(at(linear, 2), 20) &&
                close(at(linear, 9), 20) && close(at(linear, -1), 0),
            "degree 1 curve");
    const ro::gr2::Curve step{0, {0, 1, 2}, {5, 6, 7}};
    require(close(at(step, 0.5f), 6) && close(at(step, 2), 7), "degree 0 curve");
    const ro::gr2::Curve constant{0, {0}, {3}};
    require(close(at(constant, 4), 3), "constant curve");
    const ro::gr2::Curve flat{2, {0, 1, 2, 3}, {4, 4, 4, 4}};
    require(close(at(flat, 1.3f), 4), "flat quadratic");
    // t = 1.5: k = 2, l0 = 0.5, l12 = (1.5 - 1) / 2 = 0.25; key 2 weighs l0 * l12 = 0.125.
    const ro::gr2::Curve quad{2, {0, 1, 2, 3}, {0, 0, 1, 0}};
    require(close(at(quad, 1.5f), 0.125f), "quadratic weights");
    require(ro::gr2::evaluate(ro::gr2::Curve{}, 1, 3).empty() &&
                ro::gr2::evaluate(ro::gr2::Curve{1, {0, 1}, {1}}, 0.5f, 3).empty(),
            "a curve without keys has no value");
    const ro::gr2::Curve turn{1, {0, 1}, {0, 0, 0, 1, 0, 0, 1, 0}};
    const auto q = ro::gr2::evaluate(turn, 0.5f, 4);
    require(close(q[2] * q[2] + q[3] * q[3], 1), "a blended quaternion is normalised");
}

void test_texture() {
    Bytes stream(4, 0);
    for (const std::uint32_t low : {2560u, 512u, 0xfff0u, 4080u}) {
        const auto plane = flat_plane(low);
        stream.insert(stream.end(), plane.begin(), plane.end());
    }
    const auto image = ro::gr2::decode_texture(stream, 256, 256);
    require(image.width == 256 && image.height == 256 && image.rgba.size() == 256 * 256 * 4, "flat texture size");
    // Luma 160, differences 32 and -1: green 153, red 185, blue 152 (bink.rs a_flat_picture_is_a_flat_picture).
    const auto near = [](std::uint8_t v, int expected) { return std::abs(int(v) - expected) <= 1; };
    require(near(image.rgba[0], 185) && near(image.rgba[1], 153) && near(image.rgba[2], 152) && image.rgba[3] == 255,
            "flat texture colour");
    Bytes pixels(16 * 16 * 4);
    for (std::size_t i = 0; i < pixels.size(); ++i) pixels[i] = std::uint8_t(i);
    require(ro::gr2::decode_texture(pixels, 16, 16).rgba == pixels, "small textures are plain RGBA");
    for (const auto& [data, w, h] : {std::tuple{Bytes(100, 0), 16, 16}, std::tuple{Bytes(12, 0), 32, 32},
                                     std::tuple{Bytes(4, 0), 32, 32}, std::tuple{Bytes(4, 0), 0, 32}}) {
        bool refused = false;
        try {
            (void)ro::gr2::decode_texture(data, std::size_t(w), std::size_t(h));
        } catch (const std::runtime_error&) {
            refused = true;
        }
        require(refused, "short texture accepted");
    }
}

// --- robustness --------------------------------------------------------------

// Truncated and corrupted copies must parse or throw std::runtime_error,
// never crash, hang or throw something else.
void fuzz(const Bytes& original, const std::string& what, int corruptions, bool allow_empty) {
    std::size_t parsed = 0, refused = 0;
    const auto attempt = [&](const Bytes& bytes) {
        try {
            const auto model = ro::gr2::read_model(bytes, allow_empty);
            // Whatever parsed also poses and skins without crashing.
            const auto matrices =
                ro::gr2::pose(model.bones, model.animations.empty() ? nullptr : &model.animations[0], 0.5f);
            std::vector<std::array<float, 3>> positions, normals;
            for (const auto& mesh : model.meshes) ro::gr2::skin(mesh, model.bones, matrices, positions, normals);
            ++parsed;
        } catch (const std::runtime_error&) {
            ++refused;
        }
    };
    const std::size_t step = std::max<std::size_t>(1, original.size() / 97);
    for (std::size_t length = 0; length < original.size(); length += step) {
        attempt(Bytes(original.begin(), original.begin() + std::ptrdiff_t(length)));
    }
    std::mt19937 random(20261208);
    for (int i = 0; i < corruptions; ++i) {
        auto bytes = original;
        const int flips = 1 + int(random() % 8);
        for (int f = 0; f < flips; ++f) {
            const auto at = random() % bytes.size();
            // Mostly the header and section table, where one byte moves everything.
            const auto where = i % 2 ? at : at % std::min<std::size_t>(bytes.size(), 0x200);
            bytes[where] = std::uint8_t(random());
        }
        attempt(bytes);
    }
    std::cout << "fuzz " << what << ": " << parsed << " parsed, " << refused << " refused\n";
}

Bytes to_bytes(const std::vector<std::byte>& bytes) {
    return {reinterpret_cast<const std::uint8_t*>(bytes.data()),
            reinterpret_cast<const std::uint8_t*>(bytes.data()) + bytes.size()};
}

// Skinning matrices the Granny SDK computed for the twRO guardians and guild
// flag, recorded as test data in open-midgard
// tools/tests/gr2_pose_reference.json (read from upstream/ when it is there,
// not copied; its key is "<model>.gr2.<action>"). Layout, from its comment in
// tools/tests/check_gr2_monsters.py lines 66-73 and the indices themselves:
// at 0, 25, 50 and 90 % of the animation, every bone's 16 floats
// (column-major world x inverse world), of which the root, middle (count / 2)
// and last bones are listed (the flag's are all listed). "idle" is the
// model's own animation; another action is data/model/3dmob_bone/
// <digit>_<action>.gr2, the digit ending the model's name.
void test_reference_poses(const ro::Vfs& files) {
    std::optional<std::filesystem::path> path;
    std::error_code error;
    for (auto dir = std::filesystem::path(RO_SOURCE_DIR); !dir.empty(); dir = dir.parent_path()) {
        for (const auto& candidate : {dir / "upstream" / "open-midgard", dir / "ro-research" / "upstream" / "open-midgard"}) {
            const auto file = candidate / "tools" / "tests" / "gr2_pose_reference.json";
            if (!path && std::filesystem::is_regular_file(file, error)) path = file;
        }
        if (path || dir == dir.parent_path()) break;
    }
    if (!path) {
        std::cout << "skipped: upstream/open-midgard gr2_pose_reference.json not found\n";
        return;
    }
    std::ifstream in(*path);
    const auto reference = nlohmann::json::parse(in);
    float worst_all = 0;
    for (const auto& [key, golden] : reference.items()) {
        const auto dot = key.rfind('.');
        const auto file = key.substr(0, dot), action = key.substr(dot + 1);
        const auto raw = files.read("data/model/3dmob/" + file);
        require(raw.has_value(), key + ": model not in data0.grf");
        const auto model = ro::gr2::read_model(to_bytes(*raw));
        ro::gr2::Model bank;
        const ro::gr2::Animation* animation = model.animations.empty() ? nullptr : &model.animations[0];
        if (action != "idle") {
            const auto digit = std::string(ro::gr2::base_name(file)).back();
            const auto bytes = files.read(std::string("data/model/3dmob_bone/") + digit + "_" + action + ".gr2");
            require(bytes.has_value(), key + ": no animation bank");
            bank = ro::gr2::read_model(to_bytes(*bytes), true);
            require(!bank.animations.empty(), key + ": empty bank");
            animation = &bank.animations[0];
        }
        require(animation != nullptr, key + ": no animation");
        const std::size_t per_sample = model.bones.size() * 16;
        std::vector<float> values;
        for (const float fraction : {0.0f, 0.25f, 0.5f, 0.9f}) {
            const auto matrices = ro::gr2::pose(model.bones, animation, fraction * animation->duration);
            for (const auto& m : matrices) values.insert(values.end(), m.begin(), m.end());
        }
        const auto& indices = golden.at("indices");
        const auto& expected = golden.at("values");
        require(indices.size() == expected.size(), key + ": reference sizes");
        float worst = 0;
        std::size_t worst_at = 0;
        for (std::size_t i = 0; i < indices.size(); ++i) {
            const auto at = indices[i].get<std::size_t>();
            require(at < values.size() && values.size() == 4 * per_sample, key + ": reference index out of range");
            const float e = std::abs(values[at] - expected[i].get<float>());
            if (e > worst) worst = e, worst_at = at;
        }
        std::cout << "reference pose " << key << ": worst " << worst << " (float " << worst_at << ")\n";
        worst_all = std::max(worst_all, worst);
    }
    // check_gr2_monsters.py line 72 allows 0.001.
    require(worst_all < 1e-3f, "poses differ from the SDK reference by " + std::to_string(worst_all));
}

std::optional<std::filesystem::path> find_assets(int argc, char** argv) {
    if (argc > 1) return std::filesystem::path(argv[1]);
    if (const char* env = std::getenv("RO_TWRO_ASSETS"); env && *env) return std::filesystem::path(env);
    std::error_code error;
    for (auto dir = std::filesystem::path(RO_SOURCE_DIR); !dir.empty(); dir = dir.parent_path()) {
        for (const auto& candidate : {dir / "assets" / "twro", dir / "ro-research" / "assets" / "twro"}) {
            if (std::filesystem::is_regular_file(candidate / "data0.grf", error)) return candidate;
        }
        if (dir == dir.parent_path()) break;
    }
    return std::nullopt;
}

// The bind pose: every bone's skinning matrix (world times
// InverseWorldTransform) is one and the same rigid placement, so the rest
// pose moves the mesh as a whole and does not bend it. That placement is the
// identity for four models; kguardian90_7's shifts it 7.25 units along +y
// (its mesh lies at y -16.4 .. -0.3) and treasurebox_2's turns it 90 degrees
// about x. The model's own animation keeps the vertices finite.
void check_pose(const ro::gr2::Model& model, const std::string& name) {
    const auto rest = ro::gr2::pose(model.bones, nullptr, 0);
    require(!rest.empty(), name + ": no bones");
    float worst = 0;
    for (const auto& m : rest) {
        for (std::size_t i = 0; i < 16; ++i) worst = std::max(worst, std::abs(m[i] - rest[0][i]));
    }
    require(worst < 1e-3f, name + ": bind pose bends the mesh (" + std::to_string(worst) + ")");
    float off_identity = 0;
    for (std::size_t i = 0; i < 16; ++i) off_identity = std::max(off_identity, std::abs(rest[0][i] - (i % 5 == 0 ? 1.0f : 0.0f)));
    const bool expected = name == "kguardian90_7"   ? std::abs(rest[0][13] - 7.25317f) < 1e-3f
                          : name == "treasurebox_2" ? std::abs(rest[0][6] + 1) < 1e-3f && std::abs(rest[0][9] - 1) < 1e-3f
                                                    : off_identity < 1e-3f;
    require(expected, name + ": bind placement");
    std::vector<std::array<float, 3>> positions, normals;
    for (const auto& mesh : model.meshes) {
        require(!mesh.bone_bindings.empty(), name + ": mesh without bone bindings");
        ro::gr2::skin(mesh, model.bones, rest, positions, normals);
        const auto& m = rest[0];
        for (std::size_t v = 0; v < positions.size(); ++v) {
            const auto& p = mesh.vertices[v].position;
            for (std::size_t a = 0; a < 3; ++a)
                require(std::abs(positions[v][a] - (m[a] * p[0] + m[4 + a] * p[1] + m[8 + a] * p[2] + m[12 + a])) < 1e-2f,
                        name + ": bind skin");
        }
    }
    require(!model.animations.empty(), name + ": no animation");
    const auto& animation = model.animations.front();
    float moved = 0;
    for (const float t : {0.0f, animation.duration * 0.5f}) {
        const auto matrices = ro::gr2::pose(model.bones, &animation, t);
        for (const auto& mesh : model.meshes) {
            ro::gr2::skin(mesh, model.bones, matrices, positions, normals);
            for (std::size_t v = 0; v < positions.size(); ++v)
                for (std::size_t a = 0; a < 3; ++a) {
                    require(std::isfinite(positions[v][a]), name + ": posed vertex not finite");
                    moved = std::max(moved, std::abs(positions[v][a] - mesh.vertices[v].position[a]));
                }
        }
    }
    std::cout << "  pose: bind placement off identity by " << off_identity << ", animation moves vertices up to " << moved << " units\n";
}

void test_twro(const std::filesystem::path& assets) {
    ro::Vfs files;
    files.mount(ro::GrfArchive(assets / "data0.grf"));
    // Mesh counts as rustnarok-client src/gr2/tests.rs reads_the_castle_models_of_the_data.
    // The texture hash is FNV-1a 64 over every texture's RGBA in file order.
    // On 2026-12-08 the same pixels, stored as BGRA, matched all six SHA-256
    // values in open-midgard tools/tests/check_gr2_monsters.py (lines 55-62),
    // which come from an independent decoder (test data only, no code taken).
    const std::vector<std::tuple<std::string, std::size_t, std::uint64_t>> models{
        {"empelium90_0", 1, 0xf0c4fe5814793cfbull},  {"aguardian90_8", 6, 0xeb64ec51f1b43c34ull},
        {"kguardian90_7", 5, 0x6e4b12117c2bac8eull}, {"sguardian90_9", 4, 0xf663c3580e413a97ull},
        {"guildflag90_1", 2, 0x9be7f7cad6555b5dull}, {"treasurebox_2", 0, 0x620764e454d16026ull}};
    Bytes smallest;
    for (const auto& [name, meshes, texture_hash] : models) {
        const auto raw = files.read("data/model/3dmob/" + name + ".gr2");
        require(raw.has_value(), name + ": not in data0.grf");
        const auto bytes = to_bytes(*raw);
        if (smallest.empty() || bytes.size() < smallest.size()) smallest = bytes;
        const auto header = ro::gr2::read_header(bytes);
        std::size_t compressed = 0;
        for (const auto& s : header.sections) compressed += s.compression == 1;
        require(header.version == 6, name + ": version");
        const auto model = ro::gr2::read_model(bytes);
        if (meshes) require(model.meshes.size() == meshes, name + ": mesh count " + std::to_string(model.meshes.size()));
        std::size_t triangles = 0;
        for (const auto& mesh : model.meshes) {
            require(!mesh.triangles.empty(), name + ": empty mesh " + mesh.name);
            triangles += mesh.triangles.size();
            // Every picture a mesh names comes with the file.
            for (const auto& group : mesh.groups) {
                if (group.texture.empty()) continue;
                bool found = false;
                for (const auto& texture : model.textures) {
                    found |= texture.file_name == group.texture &&
                             texture.image.rgba.size() == std::size_t(texture.image.width) * texture.image.height * 4;
                }
                require(found, name + ": texture " + group.texture);
            }
        }
        require(!model.bones.empty(), name + ": no skeleton");
        std::uint64_t hash = 0xcbf29ce484222325ull;
        for (const auto& t : model.textures)
            for (const auto byte : t.image.rgba) hash = (hash ^ byte) * 0x100000001b3ull;
        require(hash == texture_hash, name + ": texture pixels changed");
        std::cout << name << ": " << bytes.size() << " bytes, " << header.sections.size() << " sections ("
                  << compressed << " Oodle0), " << model.meshes.size() << " meshes, " << triangles << " triangles, "
                  << model.textures.size() << " textures";
        for (const auto& t : model.textures) std::cout << " " << t.image.width << "x" << t.image.height;
        std::cout << ", " << model.bones.size() << " bones, " << model.animations.size() << " animations, "
                  << model.units_per_meter << " units/m, axes";
        for (const auto& axis : model.axes) std::cout << " (" << axis[0] << " " << axis[1] << " " << axis[2] << ")";
        const auto box = model.bounds();
        std::cout << ", box (" << box[0][0] << " " << box[0][1] << " " << box[0][2] << ")-(" << box[1][0] << " "
                  << box[1][1] << " " << box[1][2] << ")";
        for (const auto& animation : model.animations) {
            std::cout << ", \"" << animation.name << "\" " << animation.duration << " s " << animation.tracks.size()
                      << " tracks";
        }
        std::cout << '\n';
        check_pose(model, name);
    }
    // The animation banks (open-midgard reads <type>_<action>.gr2 from here;
    // only the file layout is checked).
    for (const auto* name : {"7_move", "8_attack", "9_dead", "1_attack", "2_damage"}) {
        const auto raw = files.read(std::string("data/model/3dmob_bone/") + name + ".gr2");
        require(raw.has_value(), std::string(name) + ": not in data0.grf");
        const auto model = ro::gr2::read_model(to_bytes(*raw), true);
        require(!model.animations.empty(), std::string(name) + ": no animation");
        std::cout << name << ": " << model.animations.size() << " animation \"" << model.animations[0].name
                  << "\" " << model.animations[0].duration << " s, " << model.animations[0].tracks.size() << " tracks\n";
    }
    fuzz(smallest, "smallest twRO model", 400, false);
    test_reference_poses(files);
}

} // namespace

int main(int argc, char** argv) {
    try {
        test_built_file();
        test_oodle0();
        test_texture();
        test_curves();
        fuzz(square_file(), "built file", 2000, false);
        if (const auto assets = find_assets(argc, argv)) {
            test_twro(*assets);
        } else {
            std::cout << "skipped: assets/twro not found (pass its path or set RO_TWRO_ASSETS)\n";
        }
    } catch (const std::exception& error) {
        std::cerr << "FAIL: " << error.what() << '\n';
        return 1;
    }
    std::cout << "gr2 checks passed\n";
    return 0;
}
