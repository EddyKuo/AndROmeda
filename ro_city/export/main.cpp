// ro_city_export: an original map as one glTF binary, so Blender and
// ro_city_viewer can open it (docs/2-dev/25-programs/255-ro-city-design.md).
//
// Writes into OUT_DIR:
//   <map>_original.glb  ground, water and every placed model; one node per
//                       placement, repeated models share a mesh
//   <map>.walk          the GAT cells (heights and types), see WalkGrid
//   <map>_source.json   every model with its size, count and placements
//   <map>_floor.txt     the coloured light painted on the ground and the colour of
//                       each ground cell, for blender/town_light.py
//
// The output holds the game's own models and pictures: keep it on this
// computer, never publish it.
//
// glTF space: 1 unit = 1 walk cell, X east, Y up, Z south.
#include <ro/map_scene.hpp>
#include <ro/rsm_mesh.hpp>
#include <ro/texture.hpp>

#include <nlohmann/json.hpp>

#define STB_IMAGE_WRITE_IMPLEMENTATION
#define STBI_WRITE_NO_STDIO
#include <stb_image_write.h>

#include <algorithm>
#include <bit>
#include <cmath>
#include <filesystem>
#include <fstream>
#include <iostream>
#include <map>
#include <sstream>
#include <string>
#include <vector>

namespace {

using nlohmann::json;
constexpr float cell = 5; // RO world units in one walk cell

struct Vertex {
    float position[3], normal[3], uv[2];
};

struct Primitive {
    std::string texture;
    std::vector<Vertex> vertices;
};

// Plants by folder and name; everything else is something people built.
const char* layer_of(const std::string& path) {
    const auto has = [&](std::string_view part) { return path.find(part) != path.npos; };
    for (const auto* part : {"나무잡초꽃/", "해초", "페이욘/소나무", "페이욘/나무.rsm", "페이욘/풀"})
        if (has(part) && !has("나무조각")) return "foliage";
    return "building";
}

class Glb {
public:
    Glb() {
        doc["asset"] = {{"version", "2.0"}, {"generator", "ro_city_export"}};
        doc["scene"] = 0;
        doc["scenes"][0]["nodes"] = json::array();
        for (const auto* key : {"nodes", "meshes", "accessors", "bufferViews", "materials", "textures", "images"})
            doc[key] = json::array();
        doc["samplers"][0] = {{"wrapS", 10497}, {"wrapT", 10497}, {"magFilter", 9729}, {"minFilter", 9987}};
    }

    json doc;

    std::size_t add(const char* list, json entry) {
        doc[list].push_back(std::move(entry));
        return doc[list].size() - 1;
    }

    std::size_t view(const void* data, std::size_t size, int target = 0) {
        pad();
        json entry{{"buffer", 0}, {"byteOffset", bin_.size()}, {"byteLength", size}};
        if (target) entry["target"] = target;
        bin_.append(static_cast<const char*>(data), size);
        return add("bufferViews", entry);
    }

    std::size_t mesh(const std::string& name, const std::vector<Primitive>& primitives,
                     const std::map<std::string, std::size_t>& materials) {
        json list = json::array();
        for (const auto& primitive : primitives) {
            std::vector<float> position, normal, uv;
            float low[3]{1e30f, 1e30f, 1e30f}, high[3]{-1e30f, -1e30f, -1e30f};
            for (const auto& v : primitive.vertices) {
                position.insert(position.end(), v.position, v.position + 3);
                normal.insert(normal.end(), v.normal, v.normal + 3);
                uv.insert(uv.end(), v.uv, v.uv + 2);
                for (int i = 0; i < 3; ++i) {
                    low[i] = std::min(low[i], v.position[i]);
                    high[i] = std::max(high[i], v.position[i]);
                }
            }
            const auto accessor = [&](const std::vector<float>& values, const char* type) {
                return add("accessors", {{"bufferView", view(values.data(), values.size() * 4, 34962)},
                                         {"componentType", 5126},
                                         {"count", primitive.vertices.size()},
                                         {"type", type}});
            };
            const auto p = accessor(position, "VEC3");
            doc["accessors"][p]["min"] = {low[0], low[1], low[2]};
            doc["accessors"][p]["max"] = {high[0], high[1], high[2]};
            json entry;
            entry["attributes"]["POSITION"] = p;
            entry["attributes"]["NORMAL"] = accessor(normal, "VEC3");
            entry["attributes"]["TEXCOORD_0"] = accessor(uv, "VEC2");
            entry["material"] = materials.at(primitive.texture);
            list.push_back(entry);
        }
        json entry;
        entry["name"] = name;
        entry["primitives"] = list;
        return add("meshes", entry);
    }

    void node(json entry) { doc["scenes"][0]["nodes"].push_back(add("nodes", std::move(entry))); }

    void save(const std::filesystem::path& path) {
        pad();
        doc["buffers"][0]["byteLength"] = bin_.size();
        auto text = doc.dump();
        while (text.size() % 4) text.push_back(' ');
        std::ofstream out(path, std::ios::binary);
        const auto word = [&](std::size_t value) {
            const auto narrow = std::uint32_t(value);
            out.write(reinterpret_cast<const char*>(&narrow), 4);
        };
        word(0x46546C67), word(2), word(12 + 8 + text.size() + 8 + bin_.size());
        word(text.size()), word(0x4E4F534A), out << text;
        word(bin_.size()), word(0x004E4942), out.write(bin_.data(), std::streamsize(bin_.size()));
        if (!out) throw std::runtime_error("Cannot write " + path.string());
    }

private:
    void pad() {
        while (bin_.size() % 4) bin_.push_back('\0');
    }
    std::string bin_;
};

Primitive& primitive_for(std::vector<Primitive>& list, const std::string& texture) {
    for (auto& p : list)
        if (p.texture == texture) return p;
    return list.emplace_back(Primitive{texture, {}});
}

// The parts of a model that move, so that the new one can move them too:
// where each lies (cells, as the model's mesh) and its turns and shifts.
// Times are milliseconds for RSM 1 and frames for RSM 2.
json moving_parts(const ro::MapModelAsset& asset, float flip) {
    json parts = json::array();
    const auto meshes = ro::build_rsm_mesh(asset.model, ro::sample_rsm(asset.model, 0, true));
    for (std::size_t i = 0; i < asset.model.nodes.size(); ++i) {
        const auto& node = asset.model.nodes[i];
        if (node.rotations.empty() && node.translations.empty() && node.scales.empty() && node.uv_tracks.empty()) continue;
        json part{{"name", std::to_string(i)}, {"turns", json::array()}, {"shifts", json::array()},
                  {"scales", node.scales.size()}, {"uv_tracks", node.uv_tracks.size()}, {"at", json::array()}};
        for (const auto& key : node.rotations) part["turns"].push_back({key.frame, key.value[0], key.value[1], key.value[2], key.value[3]});
        for (const auto& key : node.translations) part["shifts"].push_back({key.frame, key.value[0], key.value[1], key.value[2]});
        // The pose at eight moments shows the axis and the direction without
        // working through the format's own spaces: one corner's way round.
        for (int step = 0; step < 8; ++step) {
            const auto posed = ro::build_rsm_mesh(asset.model, ro::sample_rsm(asset.model, asset.model.duration * step / 8.0, true));
            json corners = json::array();
            std::size_t left = 4;
            for (const auto& triangle : posed[i].triangles) {
                if (!left--) break;
                const auto& v = triangle.vertices[0].position;
                corners.push_back({(v[0] - asset.pivot[0]) / cell, flip * (v[1] - asset.pivot[1]) / cell, -(v[2] - asset.pivot[2]) / cell});
            }
            part["at"].push_back(corners);
        }
        float low[3]{1e30f, 1e30f, 1e30f}, high[3]{-1e30f, -1e30f, -1e30f};
        for (const auto& triangle : meshes[i].triangles)
            for (const auto& v : triangle.vertices) {
                const float p[3]{(v.position[0] - asset.pivot[0]) / cell, flip * (v.position[1] - asset.pivot[1]) / cell,
                                 -(v.position[2] - asset.pivot[2]) / cell};
                for (int k = 0; k < 3; ++k) low[k] = std::min(low[k], p[k]), high[k] = std::max(high[k], p[k]);
            }
        part["triangles"] = meshes[i].triangles.size();
        part["min"] = {low[0], low[1], low[2]};
        part["max"] = {high[0], high[1], high[2]};
        parts.push_back(part);
    }
    return parts;
}

// How this node of the model moves, for the ro_motion property ("frames" in ro_city/city.hpp): its place at equal
// steps of time against the moment the mesh is taken at. Empty when it stands still.
std::string movement(const ro::MapModelAsset& asset, std::size_t node, float flip) {
    const auto& model = asset.model;
    if (!(model.duration > 0)) return {};
    const double seconds = double(model.duration) / ro::rsm_time_from_ms(model, 1000);
    const int steps = std::clamp(int(seconds * 4), 24, 96);
    const float side[3]{1 / cell, flip / cell, -1 / cell};
    const auto inverse = [](const ro::ModelMatrix& m, double (&out)[12]) { // of an affine matrix, rows
        const double a = m[0], b = m[4], c = m[8], d = m[1], e = m[5], f = m[9], g = m[2], h = m[6], i = m[10];
        const double det = a * (e * i - f * h) - b * (d * i - f * g) + c * (d * h - e * g);
        if (std::abs(det) < 1e-9) return false;
        const double r[9]{e * i - f * h, c * h - b * i, b * f - c * e, f * g - d * i, a * i - c * g, c * d - a * f, d * h - e * g, b * g - a * h, a * e - b * d};
        for (int row = 0; row < 3; ++row) {
            for (int k = 0; k < 3; ++k) out[row * 4 + k] = r[row * 3 + k] / det;
            out[row * 4 + 3] = -(out[row * 4] * m[12] + out[row * 4 + 1] * m[13] + out[row * 4 + 2] * m[14]);
        }
        return true;
    };
    double back[12];
    if (!inverse(ro::sample_rsm(model, 0, true)[node].matrix, back)) return {};
    std::ostringstream text;
    text.precision(5);
    text << "frames " << seconds;
    bool moves = false;
    for (int step = 0; step < steps; ++step) {
        const auto now = ro::sample_rsm(model, double(model.duration) * step / steps, true)[node].matrix;
        for (std::size_t row = 0; row < 3; ++row)
            for (std::size_t column = 0; column < 4; ++column) {
                double v = column == 3 ? now[12 + row] : 0;
                for (std::size_t k = 0; k < 3; ++k) v += now[k * 4 + row] * back[k * 4 + column];
                if (column < 3) v *= side[row] / side[column];
                else {
                    // The mesh lies round the model's pivot: move it there, turn, move it back.
                    for (std::size_t k = 0; k < 3; ++k) {
                        double linear = 0;
                        for (std::size_t q = 0; q < 3; ++q) linear += now[q * 4 + row] * back[q * 4 + k];
                        v += linear * asset.pivot[k];
                    }
                    v = (v - asset.pivot[row]) * side[row];
                }
                if (std::abs(v) < 1e-6) v = 0;
                moves |= std::abs(v - (row == column ? 1 : 0)) > 1e-3;
                text << ' ' << v;
            }
    }
    return moves ? text.str() : std::string{};
}

int run(int argc, char** argv) {
    if (argc < 4) {
        std::cerr << "Usage: ro_city_export TWRO_DIR MAP OUT_DIR [HD_PACK.grf]\n";
        return 2;
    }
    const std::filesystem::path root = argv[1], out = argv[3];
    const std::string map = argv[2];
    ro::Vfs files, hd;
    // The client's mount order (client_options.cpp): data0 first, data last.
    for (const auto* name : {"data0.grf", "event.grf", "data.grf"})
        if (std::filesystem::exists(root / name)) files.mount(ro::GrfArchive(root / name));
    if (argc > 4) hd.mount(ro::GrfArchive(argv[4]));
    const auto scene = ro::load_map_scene(files, "data/" + map + ".rsw");
    std::filesystem::create_directories(out);

    Glb glb;
    std::map<std::string, std::size_t> materials;
    std::size_t missing = 0;
    const auto use_texture = [&](const std::string& path) {
        if (materials.contains(path)) return;
        ro::TextureImage image;
        for (const auto* source : {&hd, &files}) {
            try {
                if (const auto bytes = source->read(path)) {
                    image = ro::read_map_texture(path, *bytes);
                    break;
                }
            } catch (const std::exception& error) {
                std::cerr << path << ": " << error.what() << '\n';
            }
        }
        json material;
        material["name"] = path;
        material["doubleSided"] = true;
        material["pbrMetallicRoughness"] = {{"metallicFactor", 0}, {"roughnessFactor", 1}};
        if (image.pixels.empty()) {
            ++missing;
        } else {
            std::string png;
            stbi_write_png_to_func(
                [](void* to, void* data, int size) {
                    static_cast<std::string*>(to)->append(static_cast<const char*>(data), std::size_t(size));
                },
                &png, int(image.width), int(image.height), 4, image.pixels.data(), int(image.width * 4));
            const auto view = glb.view(png.data(), png.size());
            const auto picture = glb.add("images", {{"name", path}, {"mimeType", "image/png"}, {"bufferView", view}});
            const auto texture = glb.add("textures", {{"source", picture}, {"sampler", 0}});
            material["pbrMetallicRoughness"]["baseColorTexture"]["index"] = texture;
            if (std::ranges::any_of(image.pixels, [](const ro::Rgba& p) { return p[3] < 128; })) {
                material["alphaMode"] = "MASK";
                material["alphaCutoff"] = 0.5;
            }
        }
        materials[path] = glb.add("materials", material);
    };

    // Ground: client space (5 units a cell, Z north) to glTF (Z south). The
    // mirror turns the triangles round, so two corners change places.
    std::vector<Primitive> ground;
    for (const auto& triangle : scene.terrain) {
        const auto& texture = scene.ground_textures.at(triangle.texture);
        use_texture(texture);
        auto& to = primitive_for(ground, texture);
        for (const int corner : {0, 2, 1}) {
            const auto& v = triangle.vertices[std::size_t(corner)];
            to.vertices.push_back({{v.position[0] / cell, v.position[1] / cell, -v.position[2] / cell},
                                   {v.normal[0], v.normal[1], -v.normal[2]},
                                   {v.texture_uv[0], v.texture_uv[1]}});
        }
    }
    if (!ground.empty()) // a few maps are all models, with no ground of their own; an empty mesh is no glTF
        glb.node({{"name", "ground"},
                  {"mesh", glb.mesh("ground", ground, materials)},
                  {"extras", {{"ro_layer", "terrain"}}}});

    json water;
    water["name"] = "water";
    water["alphaMode"] = "BLEND";
    water["pbrMetallicRoughness"] = {
        {"baseColorFactor", {0.08, 0.25, 0.32, 0.7}}, {"metallicFactor", 0}, {"roughnessFactor", 0.1}};
    materials["water"] = glb.add("materials", water);
    int water_count = 0;
    for (const auto& region : ro::build_water(scene.ground)) {
        Primitive surface{"water", {}};
        for (const auto& triangle : region.triangles)
            for (const int corner : {0, 2, 1}) {
                const auto& v = triangle[std::size_t(corner)];
                surface.vertices.push_back({{v.position[0] / cell, v.position[1] / cell, -v.position[2] / cell},
                                            {0, 1, 0},
                                            {v.uv[0], v.uv[1]}});
            }
        if (surface.vertices.empty()) continue;
        const auto name = "water" + std::to_string(water_count++);
        glb.node({{"name", name},
                  {"mesh", glb.mesh(name, {surface}, materials)},
                  {"extras", {{"ro_layer", "water"}}}});
    }

    // Models. A vertex v of the client's model space becomes S * F * (v -
    // pivot), with S the axis change above and F the flip of RSM 1's
    // downward Y, so every model stands upright with its origin on the spot
    // the map places it at. The node keeps the rest of the client's matrix.
    json source = json::array();
    struct Part {
        std::size_t mesh;
        std::string motion;
    };
    std::vector<std::vector<Part>> parts(scene.model_assets.size());
    std::vector<std::optional<std::size_t>> meshes(scene.model_assets.size()), entries(scene.model_assets.size());
    for (std::size_t i = 0; i < scene.model_assets.size(); ++i) {
        const auto& asset = scene.model_assets[i];
        const float flip = asset.model.version >= 22 ? 1.f : -1.f;
        // S mirrors; F mirrors once more for RSM 1.
        const std::array<std::size_t, 3> order =
            flip < 0 ? std::array<std::size_t, 3>{0, 1, 2} : std::array<std::size_t, 3>{0, 2, 1};
        std::vector<Primitive> list;
        float low[3]{1e30f, 1e30f, 1e30f}, high[3]{-1e30f, -1e30f, -1e30f};
        std::size_t triangles = 0;
        std::size_t node_index = 0;
        for (const auto& node : ro::build_rsm_mesh(asset.model, ro::sample_rsm(asset.model, 0, true))) {
            const auto motion = movement(asset, node_index++, flip);
            std::vector<Primitive> own;
            auto& target = motion.empty() ? list : own;
            for (const auto& triangle : node.triangles) {
                const auto texture =
                    triangle.texture < asset.textures.size() ? asset.textures[triangle.texture] : std::string("none");
                use_texture(texture);
                auto& to = primitive_for(target, texture);
                ++triangles;
                for (const auto corner : order) {
                    const auto& v = triangle.vertices[corner];
                    const Vertex made{{(v.position[0] - asset.pivot[0]) / cell,
                                       flip * (v.position[1] - asset.pivot[1]) / cell,
                                       -(v.position[2] - asset.pivot[2]) / cell},
                                      {v.normal[0], flip * v.normal[1], -v.normal[2]},
                                      {v.texcoord.u, v.texcoord.v}};
                    for (int k = 0; k < 3; ++k) {
                        low[k] = std::min(low[k], made.position[k]);
                        high[k] = std::max(high[k], made.position[k]);
                    }
                    to.vertices.push_back(made);
                }
            }
            if (!own.empty()) parts[i].push_back({glb.mesh(asset.path, own, materials), motion});
        }
        if (list.empty() && !parts[i].empty()) { // nothing of it stands still
            auto nothing = primitive_for(list, "none");
            use_texture("none");
            for (int k = 0; k < 3; ++k) nothing.vertices.push_back({{0, float(k) * 1e-3f, 0}, {0, 0, 1}, {0, 0}});
            list = {nothing};
        }
        if (list.empty()) continue;
        meshes[i] = glb.mesh(asset.path, list, materials);
        entries[i] = source.size();
        source.push_back({{"model", asset.path},
                          {"layer", layer_of(asset.path)},
                          {"triangles", triangles},
                          {"textures", asset.textures},
                          {"duration", asset.model.duration},
                          {"moving", moving_parts(asset, flip)},
                          {"min", {low[0], low[1], low[2]}},
                          {"max", {high[0], high[1], high[2]}},
                          {"placements", json::array()}});
    }
    std::size_t placed = 0;
    for (std::size_t i = 0; i < scene.scene.models.size(); ++i) {
        const auto asset = scene.placement_assets[i];
        if (!asset || !meshes[*asset]) continue;
        const auto& model = scene.model_assets[*asset];
        const auto& at = scene.scene.models[i];
        const auto bad = [](const auto& values) { return !std::ranges::all_of(values, [](float v) { return std::isfinite(v); }); };
        if (bad(at.position) || bad(at.rotation) || bad(at.scale)) { // four ponds of t_garden are like that
            std::cerr << "left out " << model.path << ": its place is not a number\n";
            continue;
        }
        const auto m = ro::map_model_transform(scene.ground, at, model);
        const float flip[3]{1, model.model.version >= 22 ? 1.f : -1.f, 1}, axis[3]{1, 1, -1};
        json matrix = json::array();
        for (std::size_t column = 0; column < 3; ++column) {
            for (std::size_t row = 0; row < 3; ++row)
                matrix.push_back(axis[row] * m[column * 4 + row] * flip[column] * axis[column]);
            matrix.push_back(0);
        }
        for (std::size_t row = 0; row < 3; ++row) {
            float at = m[12 + row];
            for (std::size_t column = 0; column < 3; ++column) at += m[column * 4 + row] * model.pivot[column];
            matrix.push_back(axis[row] * at / cell);
        }
        matrix.push_back(1);
        source[*entries[*asset]]["placements"].push_back({{"index", i}, {"matrix", matrix}});
        glb.node({{"name", std::to_string(i) + " " + model.path.substr(model.path.rfind('/') + 1)},
                  {"mesh", *meshes[*asset]},
                  {"matrix", matrix},
                  {"extras", {{"ro_layer", layer_of(model.path)}, {"ro_source", model.path}, {"ro_index", i}}}});
        for (const auto& part : parts[*asset])
            glb.node({{"name", std::to_string(i) + " part"},
                      {"mesh", part.mesh},
                      {"matrix", matrix},
                      {"extras", {{"ro_layer", layer_of(model.path)}, {"ro_source", model.path}, {"ro_index", i}, {"ro_motion", part.motion}}}});
        ++placed;
    }
    // The map's own light, for rooms and dungeons that keep it (docs/2-dev/25-programs/255-ro-city-design.md):
    // the sun's angles and colours, and the lights placed in it, in glTF space like the nodes.
    const auto& sky = scene.scene.lighting;
    std::ostringstream lights;
    lights.precision(4);
    for (const auto& light : scene.scene.lights) {
        const float x = (light.position[0] + 0.5f * scene.ground.width * scene.ground.scale) / cell, y = -light.position[1] / cell,
                    z = -(light.position[2] + 0.5f * scene.ground.height * scene.ground.scale) / cell;
        float c[3];
        for (std::size_t k = 0; k < 3; ++k) c[k] = std::bit_cast<float>(light.color[k]);
        if (!std::isfinite(x + y + z + c[0] + c[1] + c[2] + light.range)) continue;
        lights << x << ' ' << y << ' ' << z << ' ' << c[0] << ' ' << c[1] << ' ' << c[2] << ' ' << light.range / cell << ';';
    }
    std::ostringstream sun;
    sun << sky.longitude << ' ' << sky.latitude;
    for (const auto& part : {sky.diffuse, sky.ambient})
        for (const float v : part) sun << ' ' << v;
    // Strings, as the city reader takes them: "longitude latitude diffuse(3) ambient(3)" and "x y z r g b reach;...".
    glb.doc["scenes"][0]["extras"] = {{"ro_sun", sun.str()}, {"ro_lights", lights.str()}};
    glb.save(out / (map + "_original.glb"));
    // The coloured light painted on the ground and the colour of its tiles, for blender/town_light.py: a line
    // with the size in cells, then "r g b  r g b" a cell, row by row to the north.
    if (const auto& ground = scene.ground; ground.lightmap_count && ground.lightmap_width && ground.lightmap_height) {
        const std::size_t texels = std::size_t(ground.lightmap_width) * ground.lightmap_height;
        std::ofstream painted(out / (map + "_floor.txt"), std::ios::binary);
        painted << ground.width << ' ' << ground.height << '\n';
        for (const auto& tile : ground.cells) {
            std::size_t sum[3]{};
            int own[3]{255, 255, 255};
            if (tile.top >= 0 && std::size_t(tile.top) < ground.surfaces.size()) {
                for (std::size_t k = 0; k < 3; ++k) own[k] = ground.surfaces[std::size_t(tile.top)].bgra[2 - k];
                if (const std::size_t id = ground.surfaces[std::size_t(tile.top)].lightmap;
                    id < ground.lightmap_count && (id + 1) * texels * 4 <= ground.lightmaps.size()) {
                    const auto* colors = ground.lightmaps.data() + id * texels * 4 + texels; // after the shade
                    for (std::size_t i = 0; i < texels * 3; ++i) sum[i % 3] += std::to_integer<std::size_t>(colors[i]);
                }
            }
            painted << sum[0] / texels << ' ' << sum[1] / texels << ' ' << sum[2] / texels << "  " << own[0] << ' ' << own[1] << ' ' << own[2] << '\n';
        }
    }
    std::ofstream(out / (map + "_source.json"), std::ios::binary) << source.dump(1);

    // WalkGrid (include/ro_city/walk_grid.hpp): heights in cells, Y up.
    std::ofstream walk(out / (map + ".walk"), std::ios::binary);
    const std::uint32_t head[3]{0x4B4C4157, scene.altitude.width(), scene.altitude.height()};
    walk.write(reinterpret_cast<const char*>(head), sizeof head);
    for (std::uint32_t y = 0; y < head[2]; ++y)
        for (std::uint32_t x = 0; x < head[1]; ++x) {
            const auto& tile = scene.altitude.tile({x, y});
            float heights[4];
            for (std::size_t i = 0; i < 4; ++i) heights[i] = -tile.heights[i] / cell;
            const std::uint32_t walkable = tile.walkable() ? 1 : 0;
            walk.write(reinterpret_cast<const char*>(heights), sizeof heights);
            walk.write(reinterpret_cast<const char*>(&walkable), 4);
        }
    std::cout << placed << " placements of " << source.size() << " models, " << scene.terrain.size()
              << " ground triangles, " << materials.size() << " materials, " << missing << " textures missing\n";
    return 0;
}

} // namespace

int main(int argc, char** argv) {
    try {
        return run(argc, argv);
    } catch (const std::exception& error) {
        std::cerr << error.what() << '\n';
        return 1;
    }
}
