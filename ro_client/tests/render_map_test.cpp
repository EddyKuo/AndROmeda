// Map drawing helpers without a window (review client#6, client#34,
// refactor-review P2): the fog table parser, the map alias table per VFS and
// the text rasterizer's checks on bad fonts and sizes.
#include "world/map_alias.hpp"
#include "render/map_fog.hpp"
#include "render/math.hpp"
#include "render/text.hpp"
#include "ui/ui.hpp"

#include <cmath>
#include <filesystem>
#include <fstream>
#include <iostream>
#include <limits>
#include <stdexcept>
#include <string>

namespace {

void require(bool condition, const char* message) {
    if (!condition) throw std::runtime_error(message);
}

void test_fog() {
    const auto fog = parse_map_fog("// comment\nprontera.rsw#0.2#0.9#0xff336699#0.5#\n", "prontera");
    require(fog && fog->start == 0.2f && fog->end == 0.9f && fog->factor == 0.5f, "a fog row");
    require(std::abs(fog->color[0] - 0x33 / 255.0f) < 1e-6f && std::abs(fog->color[2] - 0x99 / 255.0f) < 1e-6f,
            "fog colour, low 24 bits");
    require(!parse_map_fog("prontera.rsw#0.2#0.9#ff0000#0.5#", "izlude"), "another map");
    // parseFloat reads the leading number.
    const auto prefix = parse_map_fog("a.rsw#0.1x#0.8#0#0#", "a");
    require(prefix && prefix->start == 0.1f, "a leading number");
    // client#34: not numbers, not finite, or near >= far: the row is skipped.
    require(!parse_map_fog("a.rsw#abc#0.8#0#0#", "a"), "near not a number");
    require(!parse_map_fog("a.rsw#0.1##0#0#", "a"), "far empty");
    require(!parse_map_fog("a.rsw#0.1#inf#0#0#", "a"), "far infinite");
    require(!parse_map_fog("a.rsw#nan#0.8#0#0#", "a"), "near NaN");
    require(!parse_map_fog("a.rsw#0.8#0.8#0#0#", "a"), "near == far");
    require(!parse_map_fog("a.rsw#0.9#0.1#0#0#", "a"), "near > far");
    // A later row replaces an earlier one; a skipped later row does not.
    const auto later = parse_map_fog("a.rsw#0.1#0.5#0#0#a.rsw#0.2#0.6#0#0#", "a");
    require(later && later->start == 0.2f, "the last row wins");
    const auto kept = parse_map_fog("a.rsw#0.1#0.5#0#0#a.rsw#0.7#0.6#0#0#", "a");
    require(kept && kept->start == 0.1f, "a bad later row is skipped");
    // A remade town keeps the haze of its map only where that has a colour of its own.
    const auto sand = parse_map_fog("a.rsw#0.1#0.5#0xaa7755#1#", "a"), white = parse_map_fog("a.rsw#0.1#0.5#0xffffff#1#", "a");
    require(sand && has_color(*sand) && white && !has_color(*white), "a coloured haze and a white one");
    const auto noon = by_daylight(sand->color, {0.58f, 0.80f, 0.95f}), night = by_daylight(sand->color, {0.01f, 0.02f, 0.04f});
    require(noon == sand->color, "the haze of noon as the table has it");
    require(night[0] < noon[0] * 0.5f && night[0] > 0.1f, "darker by night, never black");
}

void write(const std::filesystem::path& file, const std::string& text) {
    std::filesystem::create_directories(file.parent_path());
    std::ofstream out(file, std::ios::binary);
    out << text;
}

void test_alias(const std::filesystem::path& scratch) {
    const auto table = parse_map_aliases("// comment\r\nPVP_Y_1-1.rsw#Prontera.rsw#\r\nbad\r\n#x.rsw#\r\nnone.rsw##\r\n");
    require(table.size() == 1 && table.at("pvp_y_1-1.rsw") == "prontera.rsw", "rows, lower case, comments skipped");

    // refactor-review P2: two VFSs in one process, the first without a
    // table: each lookup follows its own VFS.
    const auto none = scratch / "none", with = scratch / "with", other = scratch / "other";
    std::filesystem::create_directories(none / "data");
    write(with / "data" / "resnametable.txt", "pvp_y_1-1.rsw#prontera.rsw#\n");
    write(other / "data" / "resnametable.txt", "pvp_y_1-1.rsw#izlude.rsw#\n");
    ro::Vfs first, second, third;
    first.mount_directory(none);
    second.mount_directory(with);
    third.mount_directory(other);
    require(map_files_of(first, "pvp_y_1-1") == "pvp_y_1-1", "no table: the name itself");
    require(map_files_of(second, "pvp_y_1-1") == "prontera", "the second VFS's table");
    require(map_files_of(third, "pvp_y_1-1") == "izlude", "the third VFS's own table");
    require(map_files_of(first, "pvp_y_1-1") == "pvp_y_1-1", "the first VFS again");
    require(map_files_of(second, "prontera") == "prontera", "no row");
}

void test_text(const std::filesystem::path& scratch) {
    // client#6: empty and cut-off files are refused, not read past their end.
    const auto empty = scratch / "empty.ttf";
    write(empty, "");
    bool threw = false;
    try {
        TextRenderer bad(empty);
    } catch (const std::runtime_error&) {
        threw = true;
    }
    require(threw, "an empty font file");

    const auto font = TextRenderer::find_system_font();
    if (!font) {
        std::cout << "no system font: font checks skipped\n";
        return;
    }
    std::ifstream in(*font, std::ios::binary);
    const std::string bytes((std::istreambuf_iterator<char>(in)), {});
    for (const std::size_t size : {std::size_t(4), std::size_t(12), std::size_t(20), std::size_t(300), bytes.size() / 2}) {
        const auto cut = scratch / ("cut" + std::to_string(size) + ".ttf");
        write(cut, bytes.substr(0, size));
        threw = false;
        try {
            TextRenderer bad(cut);
        } catch (const std::runtime_error&) {
            threw = true;
        }
        if (!threw) std::cerr << "cut at " << size << " bytes was accepted\n";
        require(threw, "a cut-off font file");
    }

    const TextRenderer text(*font);
    const auto label = text.render("Prontera", 13, ui::white);
    require(label.image.width > 0 && label.image.height > 0, "a label");
    require(label.image.pixels.size() == std::size_t(label.image.width) * label.image.height, "label pixels");
    // client#6: no size gives an empty image instead of a huge allocation.
    for (const float size : {0.0f, -20.0f, std::numeric_limits<float>::quiet_NaN()}) {
        const auto nothing = text.render("Prontera", size, ui::white);
        require(nothing.image.width == 0 && nothing.image.pixels.empty(), "no size, no image");
    }
    require(text.render("", 13, ui::white).image.width > 0, "empty text keeps its padding");
}

// review client#9 (1): normals use the inverse transpose of the model 3x3.
Vec3 apply3(const std::array<float, 9>& n, Vec3 v) {
    return {n[0] * v[0] + n[3] * v[1] + n[6] * v[2], n[1] * v[0] + n[4] * v[1] + n[7] * v[2],
            n[2] * v[0] + n[5] * v[1] + n[8] * v[2]};
}
bool same_direction(Vec3 a, Vec3 b) {
    const auto x = normalize(a), y = normalize(b);
    return std::abs(x[0] - y[0]) < 1e-5f && std::abs(x[1] - y[1]) < 1e-5f && std::abs(x[2] - y[2]) < 1e-5f;
}
Mat4 scaled_rotation(float angle, float sx, float sy, float sz) {
    const float c = std::cos(angle), s = std::sin(angle);
    // Rotation about Y, then scale (column-major: columns are R * S).
    return {c * sx, 0, -s * sx, 0, 0, sy, 0, 0, s * sz, 0, c * sz, 0, 3, 4, 5, 1};
}

void test_normal_matrix() {
    const Vec3 probes[] = {{1, 0, 0}, {0, 1, 0}, {0, 0, 1}, {0.3f, 0.8f, -0.5f}};
    // Uniform scale: the same direction as the plain 3x3 (old behaviour).
    for (const float scale : {1.0f, 0.5f, 3.0f}) {
        const auto m = scaled_rotation(0.7f, scale, scale, scale);
        const auto n = normal_matrix(m);
        for (const auto& v : probes) {
            const Vec3 plain{m[0] * v[0] + m[4] * v[1] + m[8] * v[2], m[1] * v[0] + m[5] * v[1] + m[9] * v[2],
                             m[2] * v[0] + m[6] * v[1] + m[10] * v[2]};
            require(same_direction(apply3(n, v), plain), "uniform scale keeps the normal direction");
        }
    }
    // Non-uniform scale: the transformed normal stays perpendicular to the
    // transformed surface. A 45-degree slope y = x (normal (1,-1,0)/sqrt2)
    // squashed 4x along x.
    {
        const Mat4 m{4, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1};
        const auto n = normal_matrix(m);
        const Vec3 tangent = {4, 1, 0}; // M * (1, 1, 0)
        const auto normal = apply3(n, {1, -1, 0});
        require(std::abs(dot(normal, tangent)) < 1e-5f, "inverse transpose stays perpendicular");
        const Vec3 plain{4, -1, 0}; // the old mat3(u_model) * normal
        require(std::abs(dot(normalize(plain), normalize(tangent))) > 0.8f, "the plain 3x3 was not");
    }
    // Mirroring (scale -1 on x): the normal of a +x face points to -x.
    {
        const auto n = normal_matrix(scaled_rotation(0, -1, 1, 1));
        require(same_direction(apply3(n, {1, 0, 0}), {-1, 0, 0}), "mirrored face normal");
        require(same_direction(apply3(n, {0, 1, 0}), {0, 1, 0}), "mirroring leaves up alone");
    }
    // Singular (zero scale): the plain 3x3, no NaN.
    {
        const auto n = normal_matrix(scaled_rotation(0, 0, 1, 1));
        for (const float f : n) require(std::isfinite(f), "zero scale gives finite numbers");
        require(n[4] == 1 && n[0] == 0, "zero scale keeps the plain 3x3");
    }
}

} // namespace

int main() {
    const auto scratch = std::filesystem::temp_directory_path() / "ro_render_map_test";
    try {
        std::filesystem::remove_all(scratch);
        test_fog();
        test_normal_matrix();
        test_alias(scratch);
        test_text(scratch);
    } catch (const std::exception& error) {
        std::cerr << "FAIL: " << error.what() << '\n';
        std::filesystem::remove_all(scratch);
        return 1;
    }
    std::filesystem::remove_all(scratch);
    std::cout << "render_map_test: ok\n";
    return 0;
}
