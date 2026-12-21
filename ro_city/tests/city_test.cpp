// The city loader, walk cells and camera, on small files made here.
#include "ro_city/city.hpp"
#include "ro_city/sky.hpp"
#include "ro_city/walk_grid.hpp"
#include "viewer_math.hpp"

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
std::string triangle_glb(const std::string& nodes) {
    std::string bin;
    for (const float v : {0.f, 0.f, 0.f, 1.f, 0.f, 0.f, 0.f, 0.f, -1.f}) put(bin, v);
    std::string json = R"({"asset":{"version":"2.0"},"buffers":[{"byteLength":36}],)"
                       R"("bufferViews":[{"buffer":0,"byteLength":36}],)"
                       R"("accessors":[{"bufferView":0,"componentType":5126,"count":3,"type":"VEC3"}],)"
                       R"("materials":[{"name":"leaf","alphaMode":"MASK","alphaCutoff":0.4,"doubleSided":true}],)"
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

} // namespace

int main(int argc, char** argv) {
    const std::filesystem::path folder = argc > 1 ? argv[1] : ".";
    test_city(folder);
    test_motion();
    test_lamps();
    test_walk(folder);
    test_camera();
    test_sky();
    test_casters();
    if (!failures) std::cout << "city: all checks passed\n";
    return failures ? EXIT_FAILURE : EXIT_SUCCESS;
}
