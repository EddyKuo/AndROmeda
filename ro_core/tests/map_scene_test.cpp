#include <ro/map_scene.hpp>
#include <ro/rsm.hpp>

#include <algorithm>
#include <bit>
#include <chrono>
#include <cmath>
#include <fstream>
#include <iostream>
#include <stdexcept>

namespace {

using Bytes = std::vector<unsigned char>;

void require(bool passed, const char* message) {
    if (!passed) throw std::runtime_error(message);
}

void append(Bytes& bytes, unsigned value, unsigned size = 4) {
    for (unsigned i = 0; i < size; ++i) bytes.push_back(static_cast<unsigned char>(value >> (i * 8)));
}

void real(Bytes& bytes, float value) { append(bytes, std::bit_cast<unsigned>(value)); }

void field(Bytes& bytes, std::string_view value, unsigned width) {
    require(value.size() <= width, "Fixture text too long");
    bytes.insert(bytes.end(), value.begin(), value.end());
    bytes.resize(bytes.size() + width - value.size());
}

void write(const std::filesystem::path& path, const Bytes& data) {
    std::ofstream out(path, std::ios::binary);
    out.write(reinterpret_cast<const char*>(data.data()), static_cast<std::streamsize>(data.size()));
    if (!out) throw std::runtime_error("Cannot write scene test fixture");
}

struct Fixture {
    std::filesystem::path root;

    Fixture() {
        const auto tick = std::chrono::steady_clock::now().time_since_epoch().count();
        root = std::filesystem::temp_directory_path() / ("ro_scene_test_" + std::to_string(tick));
        require(std::filesystem::create_directory(root), "Cannot create fixture directory");
    }

    ~Fixture() {
        std::error_code ignored;
        std::filesystem::remove_all(root, ignored);
    }
};

Bytes ground() {
    Bytes data{'G','R','G','N',1,7};
    append(data, 1); append(data, 1); real(data, 10);
    append(data, 1); append(data, 80); field(data, "Fixture.BMP", 80);
    append(data, 1); append(data, 8); append(data, 8); append(data, 1);
    data.resize(data.size() + 8 * 8 * 4, 255);
    append(data, 1);
    for (float value : {0,1,0,1,0,0,1,1}) real(data, value);
    append(data, 0, 2); append(data, 0, 2); append(data, 0xffffffff);
    for (unsigned i = 0; i < 4; ++i) real(data, -2);
    append(data, 0); append(data, 0xffffffff); append(data, 0xffffffff);
    return data;
}

Bytes altitude() {
    Bytes data{'G','R','A','T',1,2};
    append(data, 2); append(data, 2);
    for (unsigned tile = 0; tile < 4; ++tile) {
        for (unsigned corner = 0; corner < 4; ++corner) real(data, -2);
        append(data, tile == 1 ? 1 : 0);
    }
    return data;
}

Bytes world() {
    Bytes data{'G','R','S','W',2,1};
    field(data, "", 40); field(data, "Terrain.GND", 40);
    field(data, "Walk.GAT", 40); field(data, "", 40);
    real(data, -4); append(data, 0);
    real(data, 1); real(data, 2); real(data, 3); append(data, 4);
    append(data, 45); append(data, 45);
    for (unsigned i = 0; i < 7; ++i) real(data, 1);
    for (unsigned i = 0; i < 4; ++i) append(data, 0);
    append(data, 2);
    for (unsigned i = 0; i < 2; ++i) {
        append(data, 1);
        field(data, "Missing prop", 40);
        append(data, 0); real(data, 1); append(data, 0);
        field(data, "Missing.RSM", 80); field(data, "", 80);
        for (unsigned axis = 0; axis < 6; ++axis) real(data, 0);
        for (unsigned axis = 0; axis < 3; ++axis) real(data, 1);
    }
    return data;
}

// Width x height GAT, all walkable and flat unless `blocked` says otherwise.
Bytes open_altitude(unsigned width, unsigned height, std::vector<unsigned> blocked = {}, bool nan_corner = false) {
    Bytes data{'G','R','A','T',1,2};
    append(data, width); append(data, height);
    for (unsigned tile = 0; tile < width * height; ++tile) {
        for (unsigned corner = 0; corner < 4; ++corner) {
            real(data, nan_corner && tile == 0 && corner == 0 ? std::nanf("") : 0.0f);
        }
        append(data, std::find(blocked.begin(), blocked.end(), tile) != blocked.end() ? 1 : 0);
    }
    return data;
}

std::vector<std::byte> bytes_of(const Bytes& data) {
    std::vector<std::byte> out(data.size());
    for (std::size_t i = 0; i < data.size(); ++i) out[i] = std::byte(data[i]);
    return out;
}

void altitude_checks() {
    // A NaN corner is tolerated (rAthena mapcache keeps such maps) but gives no height.
    const ro::GatMap nan_map(bytes_of(open_altitude(2, 1, {}, true)));
    require(nan_map.non_finite_heights() == 1, "Non-finite GAT height not counted");
    require(!nan_map.height_at(2.5, 2.5) && nan_map.height_at(7.5, 2.5) == 0.0f,
            "Non-finite GAT cell sampled");

    // rAthena path_search gives up beyond MAX_WALKPATH (32) steps; octile does not.
    const ro::GatMap line(bytes_of(open_altitude(40, 1)));
    require(line.find_path({0, 0}, {32, 0}, ro::PathRules::rathena).size() == 33, "32-step path rejected");
    require(line.find_path({0, 0}, {33, 0}, ro::PathRules::rathena).empty(), "33-step path accepted");
    require(line.find_path({0, 0}, {39, 0}).size() == 40, "Octile path limited in length");

    // Diagonals cost 14 and cannot cut a blocked corner in either mode.
    const ro::GatMap open_room(bytes_of(open_altitude(3, 3)));
    const ro::GatMap room(bytes_of(open_altitude(3, 3, {1}))); // (1,0) blocked
    for (auto rules : {ro::PathRules::octile, ro::PathRules::rathena}) {
        const auto path = open_room.find_path({0, 0}, {2, 2}, rules);
        require(path.size() == 3 && path[1] == ro::GridPoint{1, 1}, "Diagonal path incorrect");
        // (0,0)->(1,1) and (1,1)->(2,0) would both cut the blocked (1,0).
        const auto around = room.find_path({0, 0}, {2, 0}, rules);
        require(around.size() == 5 && around[1] == ro::GridPoint{0, 1} && around[3] == ro::GridPoint{2, 1},
                "Blocked corner cut");
    }
}

// RSM 1.4 with one empty node, then `declared` volume boxes of which only
// `stored` are present, then `tail` extra bytes.
Bytes model(unsigned declared, unsigned stored, unsigned tail) {
    Bytes data{'G','R','S','M',1,4};
    append(data, 0); append(data, 0); data.push_back(255); data.resize(data.size() + 16);
    append(data, 0); field(data, "root", 40);
    append(data, 1); field(data, "root", 40); field(data, "", 40); append(data, 0);
    for (float value : {1,0,0, 0,1,0, 0,0,1}) real(data, value);
    for (unsigned i = 0; i < 3 + 3 + 1 + 3; ++i) real(data, 0);
    for (unsigned i = 0; i < 3; ++i) real(data, 1);
    append(data, 0); append(data, 0); append(data, 0); append(data, 0); // verts, uvs, faces, rotations
    append(data, 0); // legacy translations
    append(data, declared);
    data.resize(data.size() + stored * 40 + tail);
    return data;
}

void model_checks() {
    auto rsm = ro::read_rsm(bytes_of(model(1, 1, 0)));
    require(rsm.volume_count == 1 && rsm.volume_data.size() == 40 && rsm.unparsed_bytes == 0,
            "RSM volume box not read");
    // Declared boxes that do not fit are dropped, like roBrowserLegacy Model.js.
    rsm = ro::read_rsm(bytes_of(model(2, 1, 4)));
    require(rsm.volume_count == 1 && rsm.unparsed_bytes == 4, "Short RSM volume list rejected");
    rsm = ro::read_rsm(bytes_of(model(0, 0, 4)));
    require(rsm.volume_count == 0 && rsm.unparsed_bytes == 4, "RSM trailing bytes not reported");
}

} // namespace

void run() {
    altitude_checks();
    model_checks();
    Fixture fixture;
    std::filesystem::create_directory(fixture.root / "data");
    write(fixture.root / "data" / "fixture.rsw", world());
    write(fixture.root / "data" / "terrain.gnd", ground());
    write(fixture.root / "data" / "walk.gat", altitude());

    ro::Vfs vfs;
    vfs.mount_directory(fixture.root);
    const auto map = ro::load_map_scene(vfs, "DATA/fixture.rsw");
    require(map.ground.width == 1 && map.altitude.width() == 2, "Incorrect RSW sibling paths");
    require(map.ground.water && map.ground.water->level == -4, "Missing RSW water fallback");
    require(map.ground_textures == std::vector<std::string>{"data/texture/fixture.bmp"},
            "Incorrect texture virtual path");
    require(map.terrain.size() == 2 && map.terrain[0].vertices[0].position[1] == 2,
            "Incorrect ground mesh or height");
    require(map.altitude.height_at(2.5, 2.5) == 2 && !map.altitude.height_at(10, 0),
            "Incorrect world-space GAT height or bounds");
    auto lightmap_ground = map.ground;
    lightmap_ground.lightmaps[0] = std::byte{16};
    lightmap_ground.lightmaps[64] = std::byte{32};
    lightmap_ground.lightmaps[65] = std::byte{64};
    const auto atlas = ro::build_ground_lightmap(lightmap_ground);
    require(atlas.image.width == 10 && atlas.image.height == 10 && atlas.slices.size() == 1,
            "Incorrect lightmap packing");
    require(atlas.image.pixels[0] == ro::Rgba{32,64,255,16} &&
            atlas.image.pixels[0] == atlas.image.pixels[11], "Incorrect RGB planes or padding");
    // Inner 6x6 of the 8x8 slice: texel edges 1 and 7, plus the 1-texel atlas border.
    require(atlas.slices[0][0] == 0.2f && atlas.slices[0][2] == 0.8f,
            "Incorrect lightmap UV bounds");
    const auto colors = ro::build_tile_colors(map.ground);
    const auto& top = map.ground.surfaces[map.ground.cells[0].top].bgra;
    require(colors.width == 1 && colors.height == 1 &&
                colors.pixels[0] == ro::Rgba{top[2], top[1], top[0], top[3]},
            "Incorrect tile colour texel");
    const auto& corner = map.terrain[0].vertices;
    require(corner[0].tile_uv == std::array<float, 2>{0.5f, 0.5f} ||
                corner[0].tile_uv == std::array<float, 2>{1.5f, 0.5f} ||
                corner[0].tile_uv == std::array<float, 2>{0.5f, 1.5f} ||
                corner[0].tile_uv == std::array<float, 2>{1.5f, 1.5f},
            "Top faces sample the tile colour from tile centre to tile centre");
    auto wet_ground = map.ground;
    wet_ground.width = 2;
    wet_ground.cells.push_back(wet_ground.cells.front());
    wet_ground.water_columns = 2;
    wet_ground.water_rows = 1;
    wet_ground.water_zones = {*wet_ground.water, *wet_ground.water};
    wet_ground.water_zones[1].level = 2;
    const auto water = ro::build_water(wet_ground);
    require(water.size() == 2 && water[0].triangles.size() == 2 && water[1].triangles.empty(),
            "Incorrect water coverage by zone");
    require(water[0].triangles[0][0].position[1] == 4 && water[0].triangles[0][1].uv[1] == 0.2f,
            "Incorrect water elevation or texture coordinates");
    require(map.altitude.find_path({0, 0}, {1, 1}) ==
            std::vector<ro::GridPoint>{{0,0}, {0,1}, {1,1}}, "Path cut through an obstacle");
    require(map.placement_assets.size() == 2 && !map.placement_assets[0] && !map.placement_assets[1],
            "Absent model affected placement indexes");
    require(map.missing_models == std::vector<std::string>{"data/model/missing.rsm"},
            "Repeated missing model was reported more than once");

    ro::MapModelAsset asset{};
    asset.model.version = 14;
    asset.pivot = {1, 2, 3};
    ro::SceneModel placement;
    placement.position = {2, -4, 3};
    placement.scale = {2, 3, 4};
    const auto legacy = ro::map_model_transform(map.ground, placement, asset);
    require(legacy[0] == 2 && legacy[5] == -3 && legacy[10] == 4, "Incorrect legacy scale");
    require(legacy[12] == 5 && legacy[13] == 10 && legacy[14] == -4, "Incorrect pivot or origin");
    placement.rotation[1] = 90;
    asset.model.version = 23;
    asset.pivot = {};
    const auto modern = ro::map_model_transform(map.ground, placement, asset);
    require(std::abs(modern[0]) < 0.001f && std::abs(modern[2] + 2) < 0.001f && modern[5] == 3,
            "Incorrect modern rotation or Y axis");
    require(modern[12] == 7 && modern[13] == 4 && modern[14] == 8, "Incorrect modern placement");
}

int main() try {
    run();
} catch (const std::exception& error) {
    std::cerr << error.what() << '\n';
    return 1;
}
