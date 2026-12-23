// The city loader, walk cells and camera, on small files made here.
#include "ro_city/city.hpp"
#include "ro_city/lamp_light.hpp"
#include "ro_city/river.hpp"
#include "ro_city/sky.hpp"
#include "ro_city/walk_grid.hpp"
#include "ro_city/water.hpp"
#include "viewer_math.hpp"

#include <array>
#include <cmath>
#include <cstdlib>
#include <filesystem>
#include <fstream>
#include <iostream>
#include <string>

namespace {

int failures = 0;
void check(bool ok, const char* what) {
    if (ok) return;
    ++failures;
    std::cerr << "FAILED: " << what << '\n';
}
bool close_to(float a, float b) { return std::abs(a - b) < 1e-3f; }

void write(const std::filesystem::path& path, const std::string& bytes) {
    std::ofstream(path, std::ios::binary) << bytes;
}
template <class T> void put(std::string& out, T value) {
    out.append(reinterpret_cast<const char*>(&value), sizeof value);
}

// One triangle lying on the ground, facing up: (0,0,0), (1,0,0), (0,0,-1) in
// glTF is the corner, one cell east and one cell north.
std::string triangle_glb(const std::string& nodes, const std::string& material = R"("name":"leaf","alphaMode":"MASK","alphaCutoff":0.4)") {
    std::string bin;
    for (const float v : {0.f, 0.f, 0.f, 1.f, 0.f, 0.f, 0.f, 0.f, -1.f}) put(bin, v);
    std::string json = R"({"asset":{"version":"2.0"},"buffers":[{"byteLength":36}],)"
                       R"("bufferViews":[{"buffer":0,"byteLength":36}],)"
                       R"("accessors":[{"bufferView":0,"componentType":5126,"count":3,"type":"VEC3"}],)"
                       R"("materials":[{)" + material + R"(,"doubleSided":true}],)"
                       R"("meshes":[{"primitives":[{"attributes":{"POSITION":0},"material":0}]}],"nodes":)" +
                       nodes + "}";
    while (json.size() % 4) json += ' ';
    std::string out;
    put(out, 0x46546C67u), put(out, 2u), put(out, std::uint32_t(28 + json.size() + bin.size()));
    put(out, std::uint32_t(json.size())), put(out, 0x4E4F534Au), out += json;
    put(out, std::uint32_t(bin.size())), put(out, 0x004E4942u), out += bin;
    return out;
}

template <class F> bool throws(F f) {
    try {
        f();
    } catch (const std::exception&) {
        return true;
    }
    return false;
}

ro_city::Vec3 moved(const ro_city::Motion& motion, ro_city::Vec3 p, double seconds, float hour = -1) {
    const auto m = ro_city::pose(motion, seconds, hour);
    ro_city::Vec3 r{};
    for (std::size_t row = 0; row < 3; ++row) r[row] = m[row] * p[0] + m[4 + row] * p[1] + m[8 + row] * p[2] + m[12 + row];
    return r;
}
bool near_to(const ro_city::Vec3& a, const ro_city::Vec3& b) { return close_to(a[0], b[0]) && close_to(a[1], b[1]) && close_to(a[2], b[2]); }

// Blender's x, y, z are east, north and up; the mesh's are east, up and north.
void test_motion() {
    const auto mill = ro_city::read_motion("turn 0 0 1 32 0:0 1:360");
    check(near_to(moved(mill, {1, 0, 0}, 8), {0, 0, 1}), "a quarter turn about up takes east to north");
    check(near_to(moved(mill, {1, 0, 0}, 32 * 1000.0 + 8), {0, 0, 1}), "and goes on after many rounds");
    const auto wheel = ro_city::read_motion("turn 1 0 0 8 0:0 1:360");
    check(near_to(moved(wheel, {0, 0, 1}, 2), {0, 1, 0}), "a quarter turn about east takes north to up");
    const auto look = ro_city::read_motion("turn 0 0 1 32 0:0 0.25:-90 0.75:90 1:0");
    check(near_to(moved(look, {1, 0, 0}, 8), {0, 0, -1}) && near_to(moved(look, {1, 0, 0}, 16), {1, 0, 0}), "keys that turn back");
    const auto minute = ro_city::read_motion("minute 0 1 0 1 0:0 1:360"), hour = ro_city::read_motion("hour 0 1 0 1 0:0 1:360");
    check(near_to(moved(minute, {0, 1, 0}, 0, 9.25f), {1, 0, 0}), "quarter past, read from the south: the long hand points east");
    check(near_to(moved(hour, {0, 1, 0}, 0, 15), {1, 0, 0}), "three o'clock: the short hand points east");
    check(near_to(moved(ro_city::read_motion("slide 0 0 1 4 0:0 0.5:2 1:0"), {0, 0, 0}, 1), {0, 5, 0}), "slides by cells");
    // A quarter turn about up in glTF's axes takes east to north, which is glTF's -z.
    const auto own = ro_city::read_motion("frames 4 1 0 0 0 0 1 0 0 0 0 1 0 0 0 1 2 0 1 0 0 -1 0 0 0");
    check(own.frames.size() == 2 && near_to(moved(own, {5, 0, 0}, 2), {10, 0, 5}), "the original's own movement");
    check(near_to(moved(own, {5, 0, 0}, 1), {7.5f, 0, 2.5f}) && near_to(moved(own, {5, 0, 0}, 3), {7.5f, 0, 2.5f}), "between its moments");
    const auto bell = ro_city::read_motion("swing 0 1 0 4 0:90");
    check(near_to(moved(bell, {0, -1, 0}, 1), {-1, 0, 0}) && near_to(moved(bell, {0, -1, 0}, 3), {1, 0, 0}), "swings to both sides");
    const auto flag = ro_city::read_motion("cloth 0 1 0 1 0.1:4.75");
    check(flag.kind == ro_city::Motion::Kind::cloth && close_to(flag.keys[0][1], 23.75f) && near_to(flag.axis, {0, 0, 1}), "cloth");
    for (const auto* text : {"", "dance 0 0 1 1 0:0", "turn 0 0 1", "turn 0 0 1 0 0:0 1:1", "turn 0 0 1 1", "turn 0 0 1 1 5"})
        check(ro_city::read_motion(text).kind == ro_city::Motion::Kind::none, "no motion from broken text");
}

void test_lamps() {
    std::vector<ro_city::Lamp> lamps(40); // a row of forty, ten cells apart
    for (std::size_t i = 0; i < lamps.size(); ++i) lamps[i] = {{float(i) * 50, 30, 0}, 75, true};
    const auto grid = ro_city::spread(lamps);
    const auto in = [&](float x, float z) {
        std::vector<int> found;
        const int cx = int((x - grid.x) / ro_city::LampGrid::step), cz = int((z - grid.z) / ro_city::LampGrid::step);
        for (int s = 0; s < ro_city::LampGrid::slots; ++s)
            if (const int lamp = grid.lamps[std::size_t((s * grid.height + cz) * grid.width + cx)]; lamp >= 0) found.push_back(lamp);
        return found;
    };
    for (int i = 0; i < 40; ++i) check(std::ranges::count(in(float(i) * 50, 0), i) == 1, "every lamp shines at its own foot");
    check(in(0, 0).size() <= 3 && in(1000, 70).size() <= 5, "a square keeps only the lamps that reach it");
    check(ro_city::spread({}).lamps.empty(), "a town without lamps");
}

// The light of the original map that a town keeps (blender/town_light.py).
void test_painted_light(const std::filesystem::path& folder) {
    const auto city_of = [&](const std::string& extras) {
        const auto file = folder / "painted.glb";
        write(file, triangle_glb(R"([{"mesh":0,"extras":{"ro_layer":"building"}}],"scenes":[{"nodes":[0],"extras":{)" + extras + "}}]"));
        return ro_city::load_city(file);
    };
    auto city = city_of(R"("ro_tint":"1.39 0.85 0.74","ro_floor_light":"2 1 0a141eff0080")");
    check(city.tint && close_to((*city.tint)[0], 1.39f) && close_to((*city.tint)[2], 0.74f), "the colour of the light in the open");
    check(city.floor_light.width == 2 && city.floor_light.height == 1 &&
              city.floor_light.values == std::vector<unsigned char>{10, 20, 30, 255, 255, 0, 128, 255},
          "the light painted on the ground");
    check(!city.own_light, "a tint leaves day and night");
    city = city_of(R"("ro_floor_light":"2 2 0a141eff0080")");
    check(city.floor_light.width == 0 && city.floor_light.values.empty(), "painted light of the wrong length is left out");
    check(city_of(R"("ro_tile_color":"1 1 804020")").tile_color.values == std::vector<unsigned char>{128, 64, 32, 255}, "the colours of the tiles");
    check(city_of(R"("ro_floor_light":"1 1 0a14zz")").floor_light.width == 0, "and what is no number");
    check(!city_of(R"("other":"1")").tint, "a town without");
    city = city_of(R"("ro_day_dim":"0.7","ro_day_vivid":"1.3","ro_basin_color":"0.5 1 2.5")");
    check(close_to(city.day_dim, 0.7f) && close_to(city.day_vivid, 1.3f) && !city.tint, "a town that is darker and richer by day");
    check(close_to(city.basin_color[0], 0.5f) && close_to(city.basin_color[2], 2.5f), "the colour of the water in its basins");
    city = city_of(R"("ro_sun":"0 45 1 1 1 0.3 0.3 0.3","ro_own_glow":"0.25","ro_floor_over":"1")");
    check(city.own_light && close_to(city.own_light->glow, 0.25f) && close_to(city.floor_over, 1), "dim lamps, and painted light over the ground");
    city = city_of(R"("ro_day_dim":"0")");
    check(close_to(city.day_dim, 1) && close_to(city.basin_color[1], 1), "no light at all is no number to keep");
}

void test_lamp_light() {
    using ro_city::lamp_falloff;
    check(close_to(lamp_falloff(0, 130, 26), 1), "full light at the lamp");
    float last = 2;
    bool falls = true;
    for (float d = 0; d < 130; d += 1) {
        const float k = lamp_falloff(d * d, 130, 26);
        falls = falls && k < last && k >= 0;
        last = k;
    }
    check(falls, "less light the further away");
    // Far beyond its size, well inside its reach: the inverse square.
    const float ratio = lamp_falloff(40 * 40, 1000, 2) / lamp_falloff(80 * 80, 1000, 2);
    check(std::abs(ratio - 4) < 0.05f, "twice as far, a quarter of the light");
    check(lamp_falloff(130 * 130, 130, 26) == 0 && lamp_falloff(140 * 140, 130, 26) == 0, "nothing at and past its reach");
    check(lamp_falloff(129.f * 129.f, 130, 26) < 0.002f, "and it fades out before, without a step");
    // A street lamp 53 units up lights the ground under it: a pool brighter than the night round it.
    const float pool = ro_city::glass_light[0] * lamp_falloff(53 * 53, ro_city::Lamp::glass_reach, ro_city::glass_size);
    check(pool > 1 && pool < 3, "a pool of light under a street lamp");
    // A street lamp throws its light down: the ground under it gets it all,
    // the ground as far off sideways as the lamp is high gets a small part.
    using ro_city::lamp_cone;
    check(close_to(lamp_cone(1), 1), "all the light straight under a lamp");
    check(lamp_cone(0) < 0.15f && lamp_cone(0) > 0, "little light sideways");
    const float under = pool * lamp_cone(1);
    const float aside = ro_city::glass_light[0] * lamp_falloff(2 * 53 * 53, ro_city::Lamp::glass_reach, ro_city::glass_size) * lamp_cone(0.7071f);
    check(aside < under * 0.2f, "dark between the pools");

    check(ro_city::burns_open("data/model/\xED\x99\x94\xEB\xA1\x9C" "01.rsm") && ro_city::burns_open("data/model/torch.rsm"), "braziers and torches burn open");
    check(!ro_city::burns_open("data/model/\xEA\xB0\x80\xEB\xA1\x9C\xEB\x93\xB1.rsm") && !ro_city::burns_open(""), "a street lamp burns behind glass");
    ro_city::Lamp tinted;
    tinted.tint = ro_city::Vec3{1, 0.5f, 0};
    check(ro_city::kind_of(tinted) == ro_city::LampKind::tinted && close_to(ro_city::light_of(tinted)[0], ro_city::tint_gain), "the map's own light keeps its colour");

    ro_city::ShadowLayers layers(3);
    auto drawn = layers.place({7, 4});
    check(drawn.size() == 2 && layers.lamp(drawn[0]) == 7 && layers.lamp(drawn[1]) == 4, "new lamps get a layer and are drawn");
    drawn = layers.place({7, 4});
    check(drawn.size() == 1, "then only one at a time again, for what moves");
    const int of_four = drawn[0] == 0 || drawn[0] == 1 ? (layers.lamp(0) == 4 ? 0 : 1) : -1;
    drawn = layers.place({4, 9, 2, 5});
    check(layers.lamp(of_four) == 4, "a lamp keeps its layer");
    check(std::ranges::count(drawn, of_four) <= 1 && std::ranges::find_if(drawn, [&](int l) { return layers.lamp(l) == 9; }) != drawn.end() &&
              std::ranges::find_if(drawn, [&](int l) { return layers.lamp(l) == 2; }) != drawn.end(),
          "the new ones take the free layers");
    bool none_of_five = true, none_of_seven = true;
    for (int l = 0; l < layers.layers(); ++l) none_of_five = none_of_five && layers.lamp(l) != 5, none_of_seven = none_of_seven && layers.lamp(l) != 7;
    check(none_of_five && none_of_seven, "past the last layer, and what is no longer wanted, goes without");
}

void test_city(const std::filesystem::path& folder) {
    const auto file = folder / "city_test.glb";
    write(file, triangle_glb(R"([{"mesh":0,"name":"a","translation":[10,2,-20],)"
                             R"("extras":{"ro_layer":"foliage","ro_source":"data/model/x.rsm",)"
                             // Blender's axes: 1 cell east, 2 north, 3 up; the window looks north. The second fire hangs beside the first.
                             R"("ro_lamps":"window 1 2 3 0 1 0;fire 0 0 1;fire 0 0 2;fire 20 0 1"}},)"
                             // Turned 90 degrees to the left seen from above: its east side now points north.
                             R"({"mesh":0,"rotation":[0,0.70710678,0,0.70710678],"extras":{"ro_layer":"water"}}])"));
    const auto city = ro_city::load_city(file);
    check(city.instances.size() == 2 && city.triangles() == 2, "two objects of one triangle");
    {
        std::ifstream in(file, std::ios::binary);
        const auto again = ro_city::load_city(std::string(std::istreambuf_iterator<char>(in), {}), "in_memory.glb");
        check(again.instances.size() == 2 && again.triangles() == 2 && again.lamps.size() == city.lamps.size(),
              "the same city from bytes already read (a GRF)");
    }
    const auto& a = city.instances[0];
    check(a.layer == ro_city::Layer::foliage && a.source == "data/model/x.rsm", "layer and source from the extras");
    check(city.instances[1].layer == ro_city::Layer::water, "water layer");
    check(close_to(a.matrix[12], 50) && close_to(a.matrix[13], 10) && close_to(a.matrix[14], 100),
          "cells to units, north is +Z");
    check(city.lamps.size() == 3 && !city.lamps[0].fire && city.lamps[1].fire && city.lamps[2].fire, "lamps that the file names");
    check(!city.lamps[1].flame && ro_city::kind_of(city.lamps[1]) == ro_city::LampKind::glass && ro_city::kind_of(city.lamps[0]) == ro_city::LampKind::window,
          "a lamp that is no torch burns steady behind its glass");
    const auto& window = city.lamps[0];
    check(close_to(window.position[0], 55) && close_to(window.position[1], 25) && close_to(window.position[2], 115) &&
              close_to(window.facing[2], 1), "a window's light stands a cell in front of it");
    const auto& v = city.meshes[0].vertices;
    check(close_to(v[1].position[0], 5) && close_to(v[2].position[2], 5), "corners east and north");
    const auto& m = city.instances[1].matrix;
    check(close_to(m[0] * 5 + m[12], 0) && close_to(m[2] * 5 + m[14], 5), "a turn keeps its direction through the mirror");
    const auto& i = city.meshes[0].indices;
    const auto &p = v[i[0]].position, &q = v[i[1]].position, &r = v[i[2]].position;
    check((q[2] - p[2]) * (r[0] - p[0]) - (q[0] - p[0]) * (r[2] - p[2]) > 0,
          "the corner order gives a normal that points up");
    check(city.materials[0].two_sided && close_to(city.materials[0].alpha_cut, 0.4f), "material flags");

    write(file, "not a model");
    check(throws([&] { (void)ro_city::load_city(file); }), "a broken file is refused");
    check(throws([&] { (void)ro_city::load_city(folder / "missing.glb"); }), "a missing file is refused");
    write(file, triangle_glb("[]"));
    check(throws([&] { (void)ro_city::load_city(file); }), "an empty city is refused");
    std::filesystem::remove(file);
}

// Payon's paper windows, lanterns, coals and candles (survey.cpp, lamp_light.hpp).
void test_lamp_kinds(const std::filesystem::path& folder) {
    using ro_city::LampKind, ro_city::Lamp, ro_city::fire_source;
    check(fire_source(true, 0.3f, 1) == Lamp::Source::candle && fire_source(true, 30, 1) == Lamp::Source::usual, "a small flame is a candle");
    check(fire_source(false, 23, 0.05f) == Lamp::Source::paper, "embers seen through openings all round: a lantern");
    check(fire_source(false, 12, 1) == Lamp::Source::coals && fire_source(false, 120, 0.98f) == Lamp::Source::usual,
          "a stove's mouth glows; a big bowl of coals burns");
    check(ro_city::paper_lattice("lattice_brown") && ro_city::paper_lattice("lattice_red") && !ro_city::paper_lattice("lattice_glass") &&
              ro_city::paper_lattice("lattice_pay_brown_steps") && ro_city::paper_lattice("lattice_pay_red") &&
              ro_city::paper_lattice("lattice_pay_gold") && ro_city::paper_lattice("lattice_pay_green") && !ro_city::paper_lattice("lattice_green") &&
              !ro_city::paper_lattice("lattice_pay_glass") && !ro_city::paper_lattice("brown") &&
              !ro_city::paper_lattice("lattice_pron_lamp"),
          "Payon's lattice is paper, Prontera's glass");
    Lamp lamp;
    lamp.source = Lamp::Source::paper;
    check(ro_city::kind_of(lamp) == LampKind::paper_window && ro_city::looks_out(LampKind::paper_window), "a paper window looks out");
    lamp.fire = true;
    check(ro_city::kind_of(lamp) == LampKind::lantern && !ro_city::looks_out(LampKind::lantern), "a paper lantern shines all round");
    // Softer than an open flame, warmer than glass; coals and candles give little.
    const auto warmth = [](const std::array<float, 3>& c) { return c[2] / c[0]; };
    check(ro_city::lantern_light[0] < ro_city::flame_light[0] && warmth(ro_city::lantern_light) < warmth(ro_city::glass_light), "a lantern is soft and warm");
    check(warmth(ro_city::coals_light) < warmth(ro_city::flame_light) && ro_city::coals_light[0] < ro_city::flame_light[0], "coals glow deeper and weaker");
    check(ro_city::reach_of(LampKind::candle) < ro_city::reach_of(LampKind::coals) && ro_city::reach_of(LampKind::coals) < ro_city::reach_of(LampKind::flame),
          "small fires light a small ground");
    check(close_to(ro_city::window_below(0), 1) && close_to(ro_city::window_below(12), 0), "a window's light stays off the roof over it");

    const auto city_of = [&](const char* name, const std::string& material, const std::string& nodes) {
        const auto file = folder / name;
        write(file, triangle_glb(nodes, material));
        return ro_city::load_city(file);
    };
    const auto one = [](const char* scale, const char* source) {
        return std::string(R"([{"mesh":0,"scale":[)") + scale + "," + scale + "," + scale + R"(],"extras":{"ro_layer":"building","ro_source":")" + source + R"("}}])";
    };
    // A paper window: a lattice of 12.5 square units, the least that gives a light.
    auto city = city_of("paper.glb", R"("name":"lattice_brown")", one("1", "a.rsm"));
    check(city.lamps.size() == 1 && ro_city::kind_of(city.lamps[0]) == LampKind::paper_window && close_to(city.lamps[0].radius, ro_city::reach_of(LampKind::paper_window)),
          "lattice over paper is a paper window");
    city = city_of("glass.glb", R"("name":"lattice_glass")", one("1", "a.rsm"));
    check(city.lamps.size() == 1 && ro_city::kind_of(city.lamps[0]) == LampKind::window, "other lattice stays glass");
    city = city_of("coals.glb", R"("name":"ember")", one("1", "a.rsm"));
    check(city.lamps.size() == 1 && ro_city::kind_of(city.lamps[0]) == LampKind::coals && !city.lamps[0].flame, "a small bed of embers glows");
    city = city_of("brazier.glb", R"("name":"ember")", one("2", "a.rsm"));
    check(city.lamps.size() == 1 && ro_city::kind_of(city.lamps[0]) == LampKind::flame, "a big one burns");
    // Five candles on a table, each its own model, give one light.
    std::string candles = "[";
    for (int i = 0; i < 5; ++i)
        candles += std::string(i ? "," : "") + R"({"mesh":0,"translation":[)" + std::to_string(0.2 * i) +
                   R"(,0,0],"scale":[0.2,0.2,0.2],"extras":{"ro_layer":"building","ro_source":"c.rsm"}})";
    city = city_of("candles.glb", R"("name":"flame")", candles + "]");
    check(city.lamps.size() == 1 && ro_city::kind_of(city.lamps[0]) == LampKind::candle && city.lamps[0].flame, "candles together give one light");
    check(!ro_city::throws_shadows(city.lamps[0]), "a candle throws no shadow map");
    lamp.source = Lamp::Source::usual;
    lamp.flame = true;
    check(ro_city::throws_shadows(lamp), "a brazier does");
}

void test_walk(const std::filesystem::path& folder) {
    const auto file = folder / "city_test.walk";
    std::string bytes;
    put(bytes, 0x4B4C4157u), put(bytes, 2u), put(bytes, 1u);
    for (const float h : {0.f, 1.f, 2.f, 3.f}) put(bytes, h);
    put(bytes, 1u);
    for (int k = 0; k < 4; ++k) put(bytes, 5.f);
    put(bytes, 0u);
    write(file, bytes);
    const auto grid = ro_city::load_walk_grid(file);
    check(grid.walkable(0, 0) && !grid.walkable(1, 0) && !grid.walkable(2, 0) && !grid.walkable(-1, 0), "walkable");
    check(close_to(grid.height_at(0.5f, 0.5f).value_or(-1), 1.5f), "height in the middle");
    check(close_to(grid.height_at(0.f, 0.999f).value_or(-1), 1.998f), "height to the north");
    check(!grid.height_at(5, 5), "no height outside");
    write(file, bytes.substr(0, 30));
    check(throws([&] { (void)ro_city::load_walk_grid(file); }), "a short file is refused");
    std::filesystem::remove(file);
}

void test_camera() {
    using namespace viewer;
    const auto on_screen = [](const Mat4& view, Vec3 p) {
        Vec3 r{};
        for (std::size_t row = 0; row < 3; ++row)
            r[row] = view[row] * p[0] + view[4 + row] * p[1] + view[8 + row] * p[2] + view[12 + row];
        return r;
    };
    const auto north = look({0, 0, 0}, direction(0, 0));
    check(on_screen(north, {1, 0, 10})[0] > 0, "looking north, east is right");
    check(on_screen(north, {0, 1, 10})[1] > 0, "up is up");
    check(on_screen(north, {0, 0, 10})[2] < 0, "ahead is in front");
    const auto tilted = look({0, 100, 0}, direction(90, 50));
    check(on_screen(tilted, {50, 0, -1})[0] > 0, "looking east, south is right");
    check(on_screen(tilted, {80, 0, 0})[1] > on_screen(tilted, {60, 0, 0})[1], "further is higher");
    const auto down = look({0, 100, 0}, {0, -1, 0});
    check(on_screen(down, {0, 0, 1})[1] > 0 && on_screen(down, {1, 0, 0})[0] > 0, "from above north is up");
}

void test_casters() {
    using namespace ro_city;
    Casters casters;
    std::vector<std::uint8_t> person(40 * 80 * 4, 255), giant(Casters::width * 4, 255);
    for (int i = 0; i < 100; ++i) casters.add({float(i), 0, 0}, person.data(), 40, 80, 20, 70, 0.1f);
    check(casters.all().size() == 100 && casters.sheet().size() == std::size_t(Casters::width) * std::size_t(casters.height()),
          "a hundred people fit");
    const auto& first = casters.all().front();
    check(close_to(first.left, -2) && close_to(first.right, 2) && close_to(first.top, 7) && close_to(first.bottom, -1), "from the feet");
    for (std::size_t i = 0; i < 100; ++i)
        for (std::size_t j = 0; j < i; ++j) {
            const auto &a = casters.all()[i], &b = casters.all()[j];
            if (a.u0 < b.u1 && b.u0 < a.u1 && a.v0 < b.v1 && b.v0 < a.v1) check(false, "nobody on another");
        }
    casters.add({}, giant.data(), Casters::width, 1, 0, 0, 1);
    check(casters.all().size() == 100, "too wide is left out");
    casters.clear();
    check(casters.all().empty() && casters.height() == 0, "empty again");
}

void test_sky() {
    using namespace ro_city;
    check(close_to(hour_at(0), 5) && close_to(hour_at(600), 12) && close_to(hour_at(1200), 19), "a day starts at five");
    check(hour_at(1799.9) > 4.9f && hour_at(1799.9) < 5 && close_to(hour_at(1800 * 1e6), 5), "and goes round");
    int seen[5]{};
    for (int i = 0; i < 1000; ++i) ++seen[int(forecast_at(i * 600.0))];
    check(seen[0] > 450 && seen[1] > 150 && seen[2] > 100 && seen[3] == 0 && seen[4] > 50, "kinds of weather");
    check(forecast_at(100) == forecast_at(400), "weather lasts ten minutes");

    const auto at = [](float hour) {
        Frame frame;
        Sky sky;
        sky.hour = hour;
        light_by(sky, frame);
        return frame;
    };
    check(at(8).sun_direction[0] > 0 && at(16).sun_direction[0] < 0, "the sun goes from east to west");
    check(at(12).sun_direction[1] > at(8).sun_direction[1], "highest at noon");
    check(at(23).sun_color[2] > at(23).sun_color[0] && at(23).sun_color[0] < 0.4f, "the moon is dim and blue");
    check(at(12).zenith[2] > 0.8f && at(12).zenith[2] > at(12).zenith[0] + 0.4f, "a blue sky by day");
    check(at(0).zenith[2] < 0.2f && at(18).horizon[0] > at(18).horizon[2], "dark by night, red at sunset");
    check(at(12).glow == 0 && at(0).glow == 1, "lamps by night");
    float jump = 0, change = 0;
    for (int i = 0; i < 2400; ++i) {
        const auto a = at(float(i) / 100), b = at(float(i + 1) / 100);
        for (std::size_t k = 0; k < 3; ++k) {
            change = std::max(change, std::abs(a.sun_color[k] - b.sun_color[k]) + std::abs(a.sky_color[k] - b.sky_color[k]));
            // A shadow may only jump while nothing casts one.
            if (std::abs(a.sun_direction[k] - b.sun_direction[k]) > 0.02f) jump = std::max(jump, a.sun_color[0] + b.sun_color[0]);
        }
    }
    check(jump == 0 && change < 0.06f, "light changes without a jump");

    SkyClock clock;
    clock.fixed_hour = 12.f, clock.fixed_kind = WeatherKind::clear;
    clock.update(0, 0.1);
    clock.fixed_kind = WeatherKind::rain;
    clock.update(0, 1);
    check(clock.sky().rain > 0 && clock.sky().rain < 0.2f, "rain sets in slowly");
    for (int i = 0; i < 60; ++i) clock.update(0, 1);
    check(clock.sky().rain == 1 && clock.sky().wet == 1, "then it pours");
    clock.fixed_kind = WeatherKind::clear;
    for (int i = 0; i < 30; ++i) clock.update(0, 1);
    check(clock.sky().rain == 0 && clock.sky().wet > 0.5f, "puddles stay after it");
    check(close_to(read_hour("18:30").value_or(-1), 18.5f) && close_to(read_hour("6").value_or(-1), 6), "times of day");
    check(!read_hour("25") && !read_hour("12:75") && !read_hour("x") && !read_hour("") && !read_hour("-3"), "no times of day");
}

// A fountain made here: a wide pool, a bowl over it with a floor and a lip, and a barrel of water apart.
void test_water() {
    using namespace ro_city;
    City city;
    city.materials = {{"pron_water"}, {"stone"}};
    Mesh mesh;
    const auto add_disk = [&](float r, float y, int material, float x = 0) {
        Primitive primitive{std::uint32_t(mesh.indices.size()), 0, material};
        const auto middle = std::uint32_t(mesh.vertices.size());
        mesh.vertices.push_back({{x, y, 0}, {0, 1, 0}, {0, 0}, {255, 255, 255, 255}});
        for (int i = 0; i < 8; ++i) {
            const float a = float(i) * 0.785398f;
            mesh.vertices.push_back({{x + r * std::cos(a), y, r * std::sin(a)}, {0, 1, 0}, {0, 0}, {255, 255, 255, 255}});
        }
        for (std::uint32_t i = 0; i < 8; ++i) mesh.indices.insert(mesh.indices.end(), {middle, middle + 1 + i, middle + 1 + (i + 1) % 8});
        primitive.count = std::uint32_t(mesh.indices.size()) - primitive.first;
        mesh.primitives.push_back(primitive);
    };
    add_disk(20, 5.7f, 0);       // the pool
    add_disk(10, 11.2f, 0);      // the bowl's water
    add_disk(9, 10.5f, 1);       // the bowl's floor
    add_disk(11.6f, 11.3f, 1);   // its lip
    add_disk(3, 4.0f, 0, 200);   // a barrel far away
    city.meshes.push_back(mesh);
    Instance instance;
    instance.matrix = {1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 50, 0, 70, 1};
    city.instances.push_back(instance);
    const auto basins = find_basins(city);
    check(basins.size() == 3, "three basins from five faces");
    const auto find = [&](float y) {
        for (const auto& b : basins)
            if (std::abs(b.center[1] - y) < 0.01f) return b;
        return Basin{};
    };
    const auto pool = find(5.7f), bowl = find(11.2f);
    check(close_to(pool.center[0], 50) && close_to(pool.center[2], 70) && std::abs(pool.radius - 20) < 0.01f, "the pool where it stands");
    check(std::abs(pool.depth - 5.7f) < 0.01f, "nothing under the pool in the model: down to the ground");
    check(std::abs(bowl.depth - 0.7f) < 0.01f && bowl.closed && !pool.closed, "the bowl's floor under its water");
    check(std::abs(bowl.rim - 11.6f) < 0.01f, "the bowl's lip");
    const auto spills = find_spills(basins);
    check(spills.size() == 1, "only the bowl spills; the barrel stands alone");
    if (spills.size() == 1) {
        const auto& s = spills[0];
        check(close_to(s.lip, 11.6f) && std::abs(s.drop - 5.5f) < 0.01f, "it leaves the lip and falls to the pool");
        check(s.lands > s.lip + 0.2f && s.lands < 20, "and lands in the pool, a little out");
        check(std::abs(0.5f * water_gravity * s.seconds() * s.seconds() - s.drop) < 0.01f, "falling time");
    }
    check(is_basin_water("water_still") && is_basin_water("pay:water") && !is_basin_water("water"), "basin materials");

    // Spray and rings loop without a jump: a drop starts and ends on the water, unseen.
    float worst = 0, worst_ring = 0;
    for (int d = 0; d < 40; ++d)
        for (int i = 0; i < 8000; ++i) {
            const double t = 1000 + i * 0.001;
            const auto a = drop_at(d, t), b = drop_at(d, t + 0.001);
            if (std::abs(a.angle - b.angle) > 1e-4f) worst = std::max({worst, a.up, b.up, a.alpha, b.alpha});
            worst = std::max(worst, std::abs(a.up - b.up) * 0.1f);
        }
    for (int k = 0; k < 3; ++k)
        for (int i = 0; i < 4000; ++i) worst_ring = std::max(worst_ring, std::abs(ring_strength(k, i * 0.001) - ring_strength(k, i * 0.001 + 0.001)));
    check(worst < 0.05f, "a drop is thrown again only when it is back on the water");
    check(worst_ring < 0.05f && close_to(ring_distance(1, 0), ring_speed * ring_period / 3), "rings fade in and out");

    // The mirror: a point over the water is seen where its image under the water would be.
    using namespace viewer;
    const auto view = look({0, 80, -100}, direction(0, 30)), projection = perspective(30, 1.5f, 10, 5000);
    const auto mirror = mirrored_view(view, 5);
    const auto apply = [](const Mat4& m, std::array<float, 4> p) {
        std::array<float, 4> r{};
        for (std::size_t row = 0; row < 4; ++row)
            for (std::size_t k = 0; k < 4; ++k) r[row] += m[k * 4 + row] * p[k];
        return r;
    };
    const auto a = apply(mirror, {3, 12, 40, 1}), b = apply(view, {3, -2, 40, 1});
    check(close_to(a[0], b[0]) && close_to(a[1], b[1]) && close_to(a[2], b[2]), "mirrored view");
    const auto clip = multiply(clipped_projection(projection, mirror, 5), mirror);
    const auto on = apply(clip, {10, 5, 60, 1}), over = apply(clip, {10, 9, 60, 1}), under = apply(clip, {10, 1, 60, 1});
    check(std::abs(on[2] / on[3] + 1) < 1e-3f, "the water lies on the near plane");
    check(over[2] / over[3] > -1 && (under[3] < 0 || under[2] / under[3] < -1), "what is under the water is cut away");
    const auto i = inverse(projection), back = multiply(i, projection);
    check(close_to(back[0], 1) && close_to(back[5], 1) && close_to(back[10], 1) && close_to(back[15], 1) && close_to(back[14], 0), "inverse");
}

} // namespace

// A river made here: a channel along x through high ground, off the map at both ends, the west end
// among higher hills; narrower in the middle; and a spring on a slope beside it.
void test_river() {
    using namespace ro_city;
    Bed bed;
    bed.width = 120, bed.height = 60, bed.step = 2.5f, bed.level = 0;
    bed.map = {0, 0, float(bed.width) * bed.step, float(bed.height) * bed.step};
    bed.ground.assign(std::size_t(bed.width) * std::size_t(bed.height), 0);
    bed.solid.assign(bed.ground.size(), 0);
    bed.bank.assign(bed.ground.size(), 0);
    for (int z = 0; z < bed.height; ++z)
        for (int x = 0; x < bed.width; ++x) {
            const float half = x > 50 && x < 70 ? 4.f : 8.f; // narrower in the middle
            const bool water = std::abs(z - 30) < half;
            // Hills rise to the west; the spring's slope south of the channel falls to it.
            float land = 10 + (float(bed.width - x) * 0.3f);
            if (x >= 90 && x < 100 && z < 30) land = 2 + float(30 - z) * 2.f;
            bed.ground[bed.at(x, z)] = water ? -3.f : land;
            bed.bank[bed.at(x, z)] = water ? std::min(float(half - std::abs(z - 30)), 10.f) * bed.step : 0.f;
        }
    const auto flow = current(bed, {});
    check(!flow.empty(), "a river that runs off the map runs");
    if (!flow.empty()) {
        const int w = bed.width / 2;
        const auto& wide = flow[std::size_t(15) * std::size_t(w) + 10];
        const auto& narrow = flow[std::size_t(15) * std::size_t(w) + 30];
        check(wide[0] > 0.5f && std::abs(wide[1]) < wide[0] * 0.2f, "it runs down from the hills, along its bed");
        check(narrow[0] > wide[0] * 1.5f, "faster where it is narrow");
        check(narrow[0] < max_speed + 0.01f, "never faster than max_speed");
    }
    // Shut both ends: a pond lies still.
    auto pond = bed;
    pond.map = {-100, -100, 1000, 1000};
    check(current(pond, {}).empty(), "a pond lies still");

    const auto fall = fall_from(bed, 95 * bed.step, 2 * bed.step, 6);
    check(fall.path.size() > 10, "a spring on a slope makes a fall");
    if (fall.path.size() > 10) {
        bool down = true;
        for (std::size_t i = 1; i < fall.path.size(); ++i) down = down && fall.path[i][1] <= fall.path[i - 1][1] + 1e-4f;
        check(down, "the fall never runs uphill");
        check(std::abs(fall.path.back()[1] - bed.level) < 1e-3f && fall.path.back()[2] > 21 * bed.step, "it ends in the river");
        const auto run = run_down(fall);
        bool later = true;
        for (std::size_t i = 1; i < run.seconds.size(); ++i) later = later && run.seconds[i] > run.seconds[i - 1];
        check(later && run.speed.back() > run.speed.front(), "it gathers speed going down");
        // Its water, landing, makes the pond run out from where it lands.
        const auto fed = current(pond, {Vec3{fall.path.back()[0], fall.path.back()[2], 6}});
        check(fed.empty(), "a fall into a pond without a way out leaves it still");
    }
    check(fall_from(bed, -50, -50, 6).path.empty(), "no fall from off the bed");
}

int main(int argc, char** argv) {
    const std::filesystem::path folder = argc > 1 ? argv[1] : ".";
    test_city(folder);
    test_motion();
    test_lamps();
    test_lamp_light();
    test_lamp_kinds(folder);
    test_painted_light(folder);
    test_walk(folder);
    test_camera();
    test_sky();
    test_casters();
    test_water();
    test_river();
    if (!failures) std::cout << "city: all checks passed\n";
    return failures ? EXIT_FAILURE : EXIT_SUCCESS;
}
