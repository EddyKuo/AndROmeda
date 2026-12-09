#include <ro/grf.hpp>
#include <ro/rsm_mesh.hpp>
#include <cmath>
#include <numbers>
#include <iostream>
#include <stdexcept>

void require(bool pass) {
    if (!pass) throw std::runtime_error("RSM pose regression");
}

bool near(float a, float b) { return std::abs(a - b) < 1e-4f; }

void modern_hierarchy() {
    ro::RsmModel model{};
    model.version = 23;
    model.frames_per_second = 30;
    model.duration = 30;
    model.nodes.resize(2);
    model.nodes[0].name = "root";
    model.nodes[0].basis = {0,1,0, -1,0,0, 0,0,1}; // 90 degrees about Z
    model.nodes[0].offset = {5, 0, 0};
    model.nodes[1].name = "child";
    model.nodes[1].parent = "root";
    model.nodes[1].basis = {0,1,0, -1,0,0, 0,0,1};
    model.nodes[1].offset = {5, 2, 0};
    // Static: every node ends at its stored absolute transform T(offset) * basis.
    auto poses = ro::sample_rsm(model, 0, false);
    require(near(poses[1].matrix[12], 5) && near(poses[1].matrix[13], 2) && near(poses[1].matrix[1], 1));
    // A rotation key on the parent replaces its basis and carries the child
    // along. The child's arm is stored in the parent's frame as (2, 0, 0)
    // (world +Y under the 90 degree basis); a 180 degree key turns it to -X.
    model.nodes[0].rotations = {{0, {0, 0, 1, 0}}};
    poses = ro::sample_rsm(model, 0, false);
    require(near(poses[0].matrix[12], 5) && near(poses[0].matrix[0], -1));
    require(near(poses[1].matrix[12], 3) && near(poses[1].matrix[13], 0));
    // Frames convert at frames_per_second; legacy models use milliseconds.
    require(ro::rsm_time_from_ms(model, 1000) == 30);
    model.version = 14;
    require(ro::rsm_time_from_ms(model, 1000) == 1000);
}

// RSM 2.3 UV tracks only (no transform keys): material 0 scrolls v from 0 to
// 1 over frames 0..10, material 1 has no track. Two times give different UVs
// on material 0, material 1 keeps its stored UVs at both, and each triangle
// keeps its own node-local material.
void uv_only() {
    ro::RsmModel model{};
    model.version = 23;
    model.frames_per_second = 10;
    model.duration = 10;
    model.textures = {"water.bmp", "rock.bmp"};
    model.nodes.resize(1);
    auto& node = model.nodes[0];
    node.name = "root";
    node.basis = {1,0,0, 0,1,0, 0,0,1};
    node.materials = {0, 1};
    node.vertices = {{0,0,0}, {1,0,0}, {0,1,0}, {1,1,0}};
    node.texcoords = {{0xffffffff,0,0}, {0xffffffff,1,0}, {0xffffffff,0,1}, {0xffffffff,1,1}};
    node.faces = {{{0,1,2}, {0,1,2}, 0,0,0,{}}, {{1,3,2}, {1,3,2}, 1,0,0,{}}};
    node.uv_tracks.push_back({0, 1, {{0,{0}},{10,{1}}}});
    const auto at = [&](double ms) {
        const auto poses = ro::sample_rsm(model, ro::rsm_time_from_ms(model, ms), true);
        return ro::build_rsm_mesh(model, poses).at(0);
    };
    const auto early = at(0), later = at(250); // frame 0 and frame 2.5
    require(early.triangles.size() == 2 && later.triangles.size() == 2);
    require(early.triangles[0].material == 0 && early.triangles[1].material == 1);
    require(early.triangles[0].texture == 0 && early.triangles[1].texture == 1);
    // The mesh keeps the stored UVs; the track is applied on top.
    require(later.triangles[0].vertices[2].texcoord.v == 1);
    const auto moved = [](const ro::ModelNodeMesh& mesh, unsigned triangle, unsigned corner) {
        const auto& t = mesh.triangles[triangle];
        return ro::apply_uv_tracks(t.vertices[corner].texcoord, t.material, mesh.uv);
    };
    require(near(moved(early, 0, 2).v, 1) && near(moved(later, 0, 2).v, 1.25f));
    require(near(moved(early, 0, 1).u, 1) && near(moved(later, 0, 1).u, 1)); // v only
    require(moved(early, 0, 2).v != moved(later, 0, 2).v);
    // Material 1 (the other texture) is untouched at both times.
    for (unsigned corner = 0; corner < 3; ++corner) {
        const auto& stored = later.triangles[1].vertices[corner].texcoord;
        require(moved(early, 1, corner).u == stored.u && moved(later, 1, corner).v == stored.v);
    }
    // Every type (rustnarok-client src/model.rs test): shifts, scales and a
    // quarter turn about the centre; an unknown type and the colour stay.
    const ro::RsmTexcoord base{0x80ffffff, 0.5f, 0.25f};
    const float expect[4][2] = {{2.5f, 0.25f}, {0.5f, 2.25f}, {1.0f, 0.25f}, {0.5f, 0.5f}};
    for (int type = 0; type < 4; ++type) {
        const ro::ModelUvSample sample{0, type, 2.0f};
        const auto out = ro::apply_uv_tracks(base, 0, std::span(&sample, 1));
        require(near(out.u, expect[type][0]) && near(out.v, expect[type][1]) && out.color == base.color);
    }
    const ro::ModelUvSample turn{0, 4, std::numbers::pi_v<float> / 2};
    const auto turned = ro::apply_uv_tracks({0xffffffff, 1.0f, 0.5f}, 0, std::span(&turn, 1));
    require(near(turned.u, 0.5f) && near(turned.v, 1.0f));
    const ro::ModelUvSample unknown{0, 9, 2.0f};
    const auto kept = ro::apply_uv_tracks(base, 0, std::span(&unknown, 1));
    require(kept.u == base.u && kept.v == base.v);
}

int main(int argc, char** argv) {
    if (argc > 2) return 2;
    uv_only();
    ro::RsmModel model{};
    model.version = 14;
    model.duration = 10;
    model.nodes.resize(2);
    for (auto& node : model.nodes) node.basis = {1,0,0,0,1,0,0,0,1};
    model.nodes[0].name = "root";
    model.nodes[0].position = {4, 0, 0};
    model.nodes[0].offset = {9, 0, 0};
    model.nodes[1].parent = "root";
    model.nodes[1].translations = {{0,{0,0,0,0}},{10,{10,0,0,0}}};
    model.nodes[1].rotations = {{0,{0,0,0,1}},{10,{0,0,1,0}}};
    model.nodes[1].uv_tracks.push_back({0,1,{{0,{0}},{10,{1}}}});
    const auto legacy = ro::sample_rsm(model, 15, true);
    require(legacy[0].matrix[12] == 13 && legacy[1].matrix[12] == 9);
    require(std::abs(legacy[1].matrix[0]) < 1e-5 && legacy[1].matrix[1] > 0.99f);
    require(legacy[1].uv.at(0).value == 0.5f);
    model.version = 23;
    const auto modern = ro::sample_rsm(model, 15, false);
    // RSM2 children follow the parent: root offset 9 plus the child's
    // translation key 10, rotated 180 degrees about Z by the rotation key.
    require(modern[1].matrix[12] == 19 && std::abs(modern[1].matrix[0] + 1) < 1e-5f &&
            modern[1].uv.at(0).value == 1);
    modern_hierarchy();
    model.textures = {"fixture.png"};
    model.shading = 2;
    auto& node = model.nodes[1];
    node.materials = {0};
    node.vertices = {{0,0,0}, {1,0,0}, {0,1,0}, {0,0,1}};
    node.texcoords = {{0xffffffff,0,0}, {0xffffffff,1,0}, {0xffffffff,0,1}};
    node.faces = {{{0,1,2}, {0,1,2}, 0,0,0,{1}}, {{0,3,1}, {0,1,2}, 0,0,1,{1}}};
    const auto triangles = ro::build_rsm_mesh(model, modern).at(1).triangles;
    require(triangles.size() == 2 && triangles[1].two_sided);
    require(triangles[0].vertices[0].position[0] == 19);
    require(triangles[0].vertices[0].normal == triangles[1].vertices[0].normal);
    require(triangles[0].vertices[2].texcoord.v == 1);
    if (argc == 1) return 0;

    ro::GrfArchive archive(argv[1]);
    unsigned models = 0;
    std::size_t faces = 0;
    for (const auto& path : archive.paths()) {
        if (!path.ends_with(".rsm") && !path.ends_with(".rsm2")) continue;
        const auto parsed = ro::read_rsm(*archive.read(path));
        for (double fraction : {0.0, 0.25, 0.5, 0.75, 1.0}) {
            for (const auto& pose : ro::sample_rsm(parsed, fraction * parsed.duration, false)) {
                for (auto value : pose.matrix) require(std::isfinite(value));
                for (const auto& value : pose.uv) require(std::isfinite(value.value));
            }
        }
        for (const auto& mesh : ro::build_rsm_mesh(parsed, ro::sample_rsm(parsed, 0, false))) {
            faces += mesh.triangles.size();
        }
        ++models;
    }
    std::cout << models << " models sampled at five times, " << faces << " nondegenerate triangles\n";
    require(models >= 308);
}
