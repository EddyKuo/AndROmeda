#include "ro_city/city.hpp"
#include "ro_city/lamp_light.hpp"
#include "scatter.hpp"
#include "survey.hpp"

#define CGLTF_IMPLEMENTATION
#include <cgltf.h>

// Static: ro_client has its own copy of the implementation.
#define STB_IMAGE_STATIC
#define STB_IMAGE_IMPLEMENTATION
#define STBI_ONLY_PNG
#define STBI_ONLY_JPEG
#define STBI_NO_STDIO
#include <stb_image.h>

#include <algorithm>
#include <atomic>
#include <charconv>
#include <cmath>
#include <fstream>
#include <iterator>
#include <memory>
#include <numbers>
#include <sstream>
#include <stdexcept>
#include <string_view>
#include <thread>

namespace ro_city {
namespace {

std::string read_file(const std::filesystem::path& path) {
    std::ifstream in(path, std::ios::binary);
    if (!in) throw std::runtime_error("Cannot open " + path.string());
    return {std::istreambuf_iterator<char>(in), {}};
}

// The string value of `key` in a node's extras, which this project writes as
// a flat object of plain strings and numbers.
std::string extra(const cgltf_extras& extras, std::string_view key) {
    if (!extras.data) return {};
    const std::string_view text = extras.data;
    const auto name = text.find('"' + std::string(key) + '"');
    if (name == text.npos) return {};
    const auto colon = text.find(':', name);
    const auto open = colon == text.npos ? text.npos : text.find_first_not_of(" \t\r\n", colon + 1);
    if (open == text.npos || text[open] != '"') return {};
    const auto close = text.find('"', open + 1);
    return close == text.npos ? std::string{} : std::string(text.substr(open + 1, close - open - 1));
}
std::string extra(const cgltf_node& node, std::string_view key) { return extra(node.extras, key); }

// "longitude latitude diffuse(3) ambient(3)" of the .rsw, and "x y z r g b reach;..." of its lights in
// glTF space (cells, Y up, Z south), as ro_city_export writes them.
void read_own_light(const cgltf_extras& extras, City& city) {
    std::istringstream sun(extra(extras, "ro_sun"));
    float longitude = 0, latitude = 0;
    OwnLight own;
    if (!(sun >> longitude >> latitude >> own.diffuse[0] >> own.diffuse[1] >> own.diffuse[2] >> own.ambient[0] >> own.ambient[1] >> own.ambient[2]))
        return;
    // As the original: turned about Y by the longitude after X by the latitude, from straight up. Its Z runs south.
    constexpr float degree = 3.14159265f / 180;
    own.toward_light = {std::sin(latitude * degree) * std::sin(longitude * degree), std::cos(latitude * degree),
                        -std::sin(latitude * degree) * std::cos(longitude * degree)};
    std::istringstream glow(extra(extras, "ro_own_glow"));
    if (float k = 0; glow >> k) own.glow = std::clamp(k, 0.f, 1.f);
    city.own_light = own;
    std::istringstream in(extra(extras, "ro_lights"));
    for (std::string one; std::getline(in, one, ';');) {
        std::istringstream words(one);
        Vec3 p{}, c{};
        float reach = 0;
        if (!(words >> p[0] >> p[1] >> p[2] >> c[0] >> c[1] >> c[2] >> reach) || reach <= 0 || c[0] + c[1] + c[2] <= 0.02f) continue;
        Lamp lamp;
        lamp.position = {p[0] * units_per_cell, p[1] * units_per_cell, -p[2] * units_per_cell};
        lamp.radius = std::clamp(reach * units_per_cell, 15.f, 2.f * Lamp::fire_reach);
        lamp.tint = c;
        city.lamps.push_back(lamp);
    }
}

// "width height" with 6 hex digits a cell, as blender/town_light.py writes them.
CellColors read_cells(const std::string& text) {
    std::istringstream in(text);
    CellColors cells;
    std::string hex;
    if (!(in >> cells.width >> cells.height >> hex)) return {};
    if (cells.width < 1 || cells.height < 1 || cells.width > 2048 || cells.height > 2048 ||
        hex.size() != std::size_t(cells.width) * std::size_t(cells.height) * 6)
        return {};
    cells.values.assign(hex.size() / 6 * 4, 255);
    for (std::size_t i = 0; i < hex.size() / 2; ++i)
        if (std::from_chars(hex.data() + i * 2, hex.data() + i * 2 + 2, cells.values[i / 3 * 4 + i % 3], 16).ptr != hex.data() + i * 2 + 2) return {};
    return cells;
}

void read_painted_light(const cgltf_extras& extras, City& city) {
    std::istringstream tint(extra(extras, "ro_tint")), dim(extra(extras, "ro_day_dim")), basin(extra(extras, "ro_basin_color")); // "r g b"
    if (Vec3 c{}; tint >> c[0] >> c[1] >> c[2]) city.tint = c;
    if (float k = 0; dim >> k && k > 0) city.day_dim = k;
    if (Vec3 c{}; basin >> c[0] >> c[1] >> c[2]) city.basin_color = c;
    std::istringstream over(extra(extras, "ro_floor_over")), vivid(extra(extras, "ro_day_vivid"));
    if (float k = 0; vivid >> k) city.day_vivid = std::clamp(k, 0.f, 2.f);
    if (float k = 0; over >> k) city.floor_over = std::clamp(k, 0.f, 2.f);
    city.floor_light = read_cells(extra(extras, "ro_floor_light"));
    city.tile_color = read_cells(extra(extras, "ro_tile_color"));
}

Layer layer_named(const std::string& name) {
    if (name == "terrain") return Layer::terrain;
    if (name == "foliage") return Layer::foliage;
    if (name == "water") return Layer::water;
    return Layer::building;
}

Image decode_image(const cgltf_image& image, const std::filesystem::path& folder) {
    std::string file;
    const unsigned char* bytes = nullptr;
    std::size_t size = 0;
    if (image.buffer_view) {
        bytes = cgltf_buffer_view_data(image.buffer_view);
        size = image.buffer_view->size;
    } else if (image.uri && !std::string_view(image.uri).starts_with("data:")) {
        std::string uri = image.uri;
        uri.resize(cgltf_decode_uri(uri.data()));
        file = read_file(folder / std::filesystem::path(std::u8string(uri.begin(), uri.end())));
        bytes = reinterpret_cast<const unsigned char*>(file.data());
        size = file.size();
    }
    Image made;
    int channels = 0;
    auto* pixels = bytes ? stbi_load_from_memory(bytes, int(size), &made.width, &made.height, &channels, 4) : nullptr;
    if (!pixels) throw std::runtime_error(std::string("Cannot decode image ") + (image.name ? image.name : "?"));
    made.rgba.assign(pixels, pixels + std::size_t(made.width) * std::size_t(made.height) * 4);
    stbi_image_free(pixels);
    return made;
}

void decode_images(const cgltf_data& data, const std::filesystem::path& folder, City& city) {
    city.images.resize(data.images_count);
    std::vector<std::string> errors(data.images_count);
    std::atomic<std::size_t> next = 0;
    {
        std::vector<std::jthread> workers;
        const auto count = std::clamp<std::size_t>(std::thread::hardware_concurrency(), 1, 8);
        for (std::size_t n = 0; n < std::min<std::size_t>(count, data.images_count); ++n)
            workers.emplace_back([&] {
                for (std::size_t i = next++; i < data.images_count; i = next++) {
                    try {
                        city.images[i] = decode_image(data.images[i], folder);
                    } catch (const std::exception& error) {
                        errors[i] = error.what();
                    }
                }
            });
    }
    for (const auto& error : errors)
        if (!error.empty()) throw std::runtime_error(error);
}

int image_of(const cgltf_data& data, const cgltf_texture_view& view) {
    return view.texture && view.texture->image ? int(view.texture->image - data.images) : -1;
}

Mesh read_mesh(const cgltf_data& data, const cgltf_mesh& source) {
    Mesh mesh;
    mesh.name = source.name ? source.name : "";
    mesh.low = {1e30f, 1e30f, 1e30f};
    mesh.high = {-1e30f, -1e30f, -1e30f};
    for (std::size_t p = 0; p < source.primitives_count; ++p) {
        const auto& primitive = source.primitives[p];
        if (primitive.type != cgltf_primitive_type_triangles) continue;
        const auto* position = cgltf_find_accessor(&primitive, cgltf_attribute_type_position, 0);
        const auto* normal = cgltf_find_accessor(&primitive, cgltf_attribute_type_normal, 0);
        const auto* uv = cgltf_find_accessor(&primitive, cgltf_attribute_type_texcoord, 0);
        const auto* color = cgltf_find_accessor(&primitive, cgltf_attribute_type_color, 0);
        if (!position) continue;
        const auto base = std::uint32_t(mesh.vertices.size());
        for (std::size_t i = 0; i < position->count; ++i) {
            Vertex v{{0, 0, 0}, {0, 1, 0}, {0, 0}, {255, 255, 255, 255}};
            cgltf_accessor_read_float(position, i, v.position, 3);
            if (normal) cgltf_accessor_read_float(normal, i, v.normal, 3);
            if (uv) cgltf_accessor_read_float(uv, i, v.uv, 2);
            if (color) {
                float c[4]{1, 1, 1, 1};
                cgltf_accessor_read_float(color, i, c, 4);
                for (int k = 0; k < 4; ++k) v.color[k] = std::uint8_t(std::clamp(c[k], 0.f, 1.f) * 255 + 0.5f);
            }
            for (auto& value : v.position) value *= units_per_cell;
            v.position[2] = -v.position[2];
            v.normal[2] = -v.normal[2];
            for (std::size_t k = 0; k < 3; ++k) {
                mesh.low[k] = std::min(mesh.low[k], v.position[k]);
                mesh.high[k] = std::max(mesh.high[k], v.position[k]);
            }
            mesh.vertices.push_back(v);
        }
        Primitive made{std::uint32_t(mesh.indices.size()), 0,
                       primitive.material ? int(primitive.material - data.materials) : -1};
        const auto count = (primitive.indices ? primitive.indices->count : position->count) / 3 * 3;
        // The Z mirror turns triangles round: swap two corners back.
        for (std::size_t i = 0; i < count; i += 3)
            for (const std::size_t corner : {i, i + 2, i + 1})
                mesh.indices.push_back(base + std::uint32_t(primitive.indices
                                                                ? cgltf_accessor_read_index(primitive.indices, corner)
                                                                : corner));
        made.count = std::uint32_t(mesh.indices.size()) - made.first;
        mesh.primitives.push_back(made);
    }
    if (mesh.vertices.empty()) mesh.low = mesh.high = {};
    return mesh;
}

// "window x y z nx ny nz;fire x y z;..." in the mesh's space, Blender's axes and cells.
void read_lamps(const std::string& text, const std::string& source, const Mat4& m, City& city) {
    std::istringstream in(text);
    for (std::string one; std::getline(in, one, ';');) {
        std::istringstream words(one);
        std::string kind;
        Vec3 p{}, n{};
        if (!(words >> kind >> p[0] >> p[2] >> p[1])) continue;
        Lamp lamp;
        lamp.fire = kind == "fire";
        lamp.flame = lamp.fire && burns_open(source); // a street lamp or lantern burns behind glass or paper
        lamp.radius = !lamp.fire ? Lamp::window_reach : lamp.flame ? Lamp::fire_reach : Lamp::glass_reach;
        for (auto& value : p) value *= units_per_cell;
        for (std::size_t row = 0; row < 3; ++row) lamp.position[row] = m[row] * p[0] + m[4 + row] * p[1] + m[8 + row] * p[2] + m[12 + row];
        if (!lamp.fire && words >> n[0] >> n[2] >> n[1]) {
            for (std::size_t row = 0; row < 3; ++row) lamp.facing[row] = m[row] * n[0] + m[4 + row] * n[1] + m[8 + row] * n[2];
            const float length = std::max(std::hypot(lamp.facing[0], lamp.facing[1], lamp.facing[2]), 1e-6f);
            for (std::size_t k = 0; k < 3; ++k) lamp.facing[k] /= length, lamp.position[k] += 5 * lamp.facing[k];
        }
        // Strings of small lights hang close together: what is near another fire shines as one with it.
        if (lamp.fire && std::ranges::any_of(city.lamps, [&](const Lamp& o) {
                return o.fire && std::hypot(o.position[0] - lamp.position[0], o.position[1] - lamp.position[1], o.position[2] - lamp.position[2]) < 30;
            }))
            continue;
        city.lamps.push_back(lamp);
    }
}

// Lights add up: a square of lamp posts a few cells apart lit at full reach turns a night plaza
// orange. Where a fire has many others within its reach, it lights a smaller pool, so that the
// light of a crowd of them comes to about half that beside one: a point of the ground
// gets about a quarter of the full light of each fire within reach.
void spread_crowded_fires(City& city) {
    std::vector<float> reach;
    for (const auto& lamp : city.lamps) {
        int near = 0;
        const bool shines_round = lamp.fire || lamp.tint;
        if (shines_round)
            for (const auto& o : city.lamps)
                near += (o.fire || o.tint) && std::hypot(o.position[0] - lamp.position[0], o.position[1] - lamp.position[1],
                                             o.position[2] - lamp.position[2]) < Lamp::fire_reach;
        reach.push_back(shines_round ? lamp.radius * std::min(1.f, std::sqrt(2.f / float(std::max(near, 1)))) : lamp.radius);
    }
    for (std::size_t i = 0; i < reach.size(); ++i) city.lamps[i].radius = reach[i];
}

} // namespace

std::size_t City::triangles() const {
    std::size_t total = 0;
    for (const auto& instance : instances) total += meshes[std::size_t(instance.mesh)].indices.size() / 3;
    return total;
}

Motion read_motion(const std::string& text) {
    using Kind = Motion::Kind;
    static constexpr std::pair<std::string_view, Kind> kinds[]{
        {"turn", Kind::turn}, {"swing", Kind::swing},   {"slide", Kind::slide}, {"hour", Kind::hour},
        {"minute", Kind::minute}, {"cloth", Kind::cloth}, {"tied", Kind::tied}};
    std::istringstream in(text);
    std::string kind, key;
    Vec3 axis{};
    Motion made;
    if (text.starts_with("frames ")) {
        if (!(in >> kind >> made.seconds) || !(made.seconds > 0)) return {};
        // S * M * S^-1 with S = diag(5, 5, -5), as for an object's matrix.
        constexpr float side[3]{1, 1, -1};
        for (float first = 0; in >> first;) {
            Mat4 m{0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1};
            for (std::size_t i = 0; i < 12; ++i) {
                float value = first;
                if (i && !(in >> value)) return {};
                const std::size_t row = i / 4, column = i % 4;
                m[column * 4 + row] = value * side[row] * (column < 3 ? side[column] : units_per_cell);
            }
            made.frames.push_back(m);
        }
        if (made.frames.size() < 2) return {};
        made.kind = Kind::frames;
        return made;
    }
    if (!(in >> kind >> axis[0] >> axis[1] >> axis[2] >> made.seconds) || !(made.seconds > 0)) return {};
    const auto* known = std::ranges::find(kinds, kind, &std::pair<std::string_view, Kind>::first);
    if (known == std::end(kinds)) return {};
    made.kind = known->second;
    made.axis = {axis[0], axis[2], axis[1]}; // up and north change places
    const bool length = made.kind == Kind::slide || made.kind == Kind::cloth || made.kind == Kind::tied;
    while (in >> key) {
        std::array<float, 2> pair{};
        char colon = 0;
        std::istringstream one(key);
        if (!(one >> pair[0] >> colon >> pair[1]) || colon != ':') return {};
        // Changing two axes mirrors, which turns the other way.
        pair[1] *= length ? units_per_cell : -1;
        made.keys.push_back(pair);
    }
    if (made.keys.empty()) return {};
    return made;
}

Mat4 pose(const Motion& motion, double seconds, float hour) {
    using Kind = Motion::Kind;
    Mat4 m{1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1};
    if (motion.kind == Kind::frames) {
        const double at = std::fmod(seconds / motion.seconds, 1.0) * double(motion.frames.size());
        const auto i = std::min(std::size_t(at), motion.frames.size() - 1);
        const auto &a = motion.frames[i], &b = motion.frames[(i + 1) % motion.frames.size()];
        for (std::size_t k = 0; k < 16; ++k) m[k] = std::lerp(a[k], b[k], float(at - double(i)));
        return m;
    }
    if (motion.kind == Kind::none || motion.kind == Kind::cloth || motion.kind == Kind::tied || motion.keys.empty()) return m;
    const float share = float(std::fmod(seconds / motion.seconds, 1.0));
    float value = motion.keys.back()[1];
    if (motion.kind == Kind::swing) {
        value = motion.keys[0][1] * std::sin(2 * std::numbers::pi_v<float> * share);
    } else if (motion.kind == Kind::hour || motion.kind == Kind::minute) {
        const double now = hour >= 0 ? double(hour) : seconds / 64;
        value = -360 * float(std::fmod(motion.kind == Kind::hour ? now / 12 : now, 1.0));
    } else {
        for (std::size_t i = 1; i < motion.keys.size(); ++i) {
            const auto &a = motion.keys[i - 1], &b = motion.keys[i];
            if (share > b[0] || b[0] <= a[0]) continue;
            value = a[1] + (b[1] - a[1]) * std::clamp((share - a[0]) / (b[0] - a[0]), 0.f, 1.f);
            break;
        }
    }
    const auto& a = motion.axis;
    if (motion.kind == Kind::slide) {
        for (std::size_t k = 0; k < 3; ++k) m[12 + k] = a[k] * value;
        return m;
    }
    const float angle = value * std::numbers::pi_v<float> / 180, c = std::cos(angle), s = std::sin(angle);
    for (std::size_t column = 0; column < 3; ++column)
        for (std::size_t row = 0; row < 3; ++row)
            m[column * 4 + row] = a[row] * a[column] * (1 - c) + (row == column ? c : 0);
    m[1] += s * a[2], m[2] -= s * a[1], m[4] -= s * a[2], m[6] += s * a[0], m[8] += s * a[1], m[9] -= s * a[0];
    return m;
}

City load_city(const std::filesystem::path& path) { return load_city(read_file(path), path); }

City load_city(std::string bytes, const std::filesystem::path& path) { // cgltf points into bytes
    cgltf_options options{};
    cgltf_data* raw = nullptr;
    if (cgltf_parse(&options, bytes.data(), bytes.size(), &raw) != cgltf_result_success)
        throw std::runtime_error("Not a glTF file: " + path.string());
    const std::unique_ptr<cgltf_data, decltype(&cgltf_free)> data(raw, cgltf_free);
    if (cgltf_load_buffers(&options, data.get(), path.string().c_str()) != cgltf_result_success ||
        cgltf_validate(data.get()) != cgltf_result_success)
        throw std::runtime_error("Broken glTF file: " + path.string());

    City city;
    decode_images(*data, path.parent_path(), city);
    for (std::size_t i = 0; i < data->materials_count; ++i) {
        const auto& source = data->materials[i];
        const auto& pbr = source.pbr_metallic_roughness;
        Material material;
        material.name = source.name ? source.name : "";
        std::copy_n(pbr.base_color_factor, 4, material.color.begin());
        std::copy_n(source.emissive_factor, 3, material.emissive.begin());
        if (source.has_emissive_strength)
            for (auto& value : material.emissive) value *= source.emissive_strength.emissive_strength;
        material.roughness = pbr.roughness_factor;
        material.metallic = pbr.metallic_factor;
        material.color_image = image_of(*data, pbr.base_color_texture);
        material.roughness_image = image_of(*data, pbr.metallic_roughness_texture);
        material.normal_image = image_of(*data, source.normal_texture);
        material.normal_scale = source.normal_texture.texture ? source.normal_texture.scale : 1;
        material.glow_image = image_of(*data, source.emissive_texture);
        if (material.glow_image >= 0) material.emissive = {}; // by night only
        material.alpha_cut = source.alpha_mode == cgltf_alpha_mode_mask ? source.alpha_cutoff : 0;
        material.blend = source.alpha_mode == cgltf_alpha_mode_blend;
        material.two_sided = source.double_sided;
        material.splat = material.name.starts_with("splat_");
        for (const int image : {material.roughness_image, material.normal_image})
            if (image >= 0) city.images[std::size_t(image)].srgb = false;
        city.materials.push_back(std::move(material));
    }
    for (std::size_t i = 0; i < data->meshes_count; ++i) city.meshes.push_back(read_mesh(*data, data->meshes[i]));

    city.low = {1e30f, 1e30f, 1e30f};
    city.high = {-1e30f, -1e30f, -1e30f};
    for (std::size_t i = 0; i < data->nodes_count; ++i) {
        const auto& node = data->nodes[i];
        if (!node.mesh) continue;
        Instance instance;
        instance.mesh = int(node.mesh - data->meshes);
        instance.name = node.name ? node.name : "";
        instance.source = extra(node, "ro_source");
        instance.layer = layer_named(extra(node, "ro_layer"));
        instance.motion = read_motion(extra(node, "ro_motion"));
        auto& m = instance.matrix;
        cgltf_node_transform_world(&node, m.data());
        // S * M * S^-1 with S = diag(5, 5, -5): the scale cancels in the
        // 3x3 part, the mirror negates the Z column and the Z row.
        for (std::size_t k = 0; k < 4; ++k) m[8 + k] = -m[8 + k];
        for (std::size_t k = 0; k < 4; ++k) m[k * 4 + 2] = -m[k * 4 + 2];
        for (std::size_t k = 12; k < 15; ++k) m[k] *= units_per_cell;
        read_lamps(extra(node, "ro_lamps"), instance.source, m, city);
        if (instance.layer == Layer::water) {
            std::istringstream in(extra(node, "ro_springs"));
            for (std::string one; std::getline(in, one, ';');) {
                std::istringstream words(one);
                float x = 0, y = 0, width = 0;
                if (words >> x >> y >> width && width > 0)
                    city.springs.push_back({x * units_per_cell, y * units_per_cell, width * units_per_cell});
            }
        }
        const auto& mesh = city.meshes[std::size_t(instance.mesh)];
        for (int corner = 0; corner < 8; ++corner) {
            const float p[3]{corner & 1 ? mesh.high[0] : mesh.low[0], corner & 2 ? mesh.high[1] : mesh.low[1],
                             corner & 4 ? mesh.high[2] : mesh.low[2]};
            for (std::size_t row = 0; row < 3; ++row) {
                const float at = m[row] * p[0] + m[4 + row] * p[1] + m[8 + row] * p[2] + m[12 + row];
                city.low[row] = std::min(city.low[row], at);
                city.high[row] = std::max(city.high[row], at);
            }
        }
        city.instances.push_back(std::move(instance));
    }
    if (city.instances.empty()) throw std::runtime_error("Nothing to draw in " + path.string());
    if (data->scenes_count) {
        const auto& extras = data->scene ? data->scene->extras : data->scenes[0].extras;
        read_own_light(extras, city);
        read_painted_light(extras, city);
    }
    scatter(city);
    survey(city);
    spread_crowded_fires(city);
    return city;
}

} // namespace ro_city
