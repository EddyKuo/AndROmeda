#pragma once
// hd2d (docs/development/ro-client-features/hd2d.md §3.2): does a map model
// stand between two points? The dialog close-up (camera_rig.hpp
// clear_close_up_pitch) asks it for the eye and the hero and NPC before it
// lowers the pitch. Without GL so it can be tested
// (ro_client/tests/line_of_sight_test.cpp).
//
// The models are kept as MapRenderer builds them (map_renderer.cpp init):
// one triangle list per RSM asset in its own space (animated ones posed at
// time 0), placed by the instance matrix. A segment is first tested against
// each placement's world box, and only for a box it crosses moved into the
// model's space and tested against the triangles (Moller-Trumbore).

#include "render/math.hpp"

#include <cstddef>
#include <vector>

namespace line_of_sight {

struct Box {
    Vec3 lo{1e30f, 1e30f, 1e30f}, hi{-1e30f, -1e30f, -1e30f};
    void add(Vec3 p);
    [[nodiscard]] bool empty() const { return lo[0] > hi[0]; }
};

// Whether the segment from a to b crosses the box (slab test).
[[nodiscard]] bool segment_hits_box(Vec3 a, Vec3 b, const Box& box);
// Whether the segment from a to b crosses triangle (p0, p1, p2), either side.
[[nodiscard]] bool segment_hits_triangle(Vec3 a, Vec3 b, Vec3 p0, Vec3 p1, Vec3 p2);
// m times the point (column-major, w = 1).
[[nodiscard]] Vec3 transform_point(const Mat4& m, Vec3 p);

class Scene {
public:
    // A model's triangles, 9 floats each (three corners), in its own space.
    // Returns its index for add_instance.
    std::size_t add_mesh(std::vector<float> triangles);
    // A placement of mesh `mesh` by `model` (model space to world).
    void add_instance(std::size_t mesh, const Mat4& model);
    // Whether any placed triangle crosses the segment from a to b.
    [[nodiscard]] bool blocked(Vec3 a, Vec3 b) const;
    [[nodiscard]] std::size_t instances() const { return instances_.size(); }

private:
    struct Mesh {
        std::vector<float> triangles;
        Box box;
    };
    struct Instance {
        std::size_t mesh;
        Mat4 inverse;
        Box world;
    };
    std::vector<Mesh> meshes_;
    std::vector<Instance> instances_;
};

} // namespace line_of_sight
