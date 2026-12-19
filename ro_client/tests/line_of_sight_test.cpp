// hd2d: line_of_sight.hpp without GL: segment against box and triangle, and
// a placed model in the way or not (the dialog close-up's occlusion test).

#include "world/line_of_sight.hpp"

#include <cstdio>

namespace {

int failures = 0;

void check(bool ok, const char* what) {
    if (!ok) {
        ++failures;
        std::fprintf(stderr, "FAIL: %s\n", what);
    }
}

using namespace line_of_sight;

// A unit square in x/y at z = 0, two triangles.
std::vector<float> square() {
    return {0, 0, 0, 1, 0, 0, 1, 1, 0, 0, 0, 0, 1, 1, 0, 0, 1, 0};
}

Mat4 translate_scale(float tx, float ty, float tz, float s) {
    return {s, 0, 0, 0, 0, s, 0, 0, 0, 0, s, 0, tx, ty, tz, 1};
}

} // namespace

int main() {
    Box box;
    box.add({0, 0, 0});
    box.add({1, 1, 1});
    check(segment_hits_box({-1, 0.5f, 0.5f}, {2, 0.5f, 0.5f}, box), "a segment through the box");
    check(!segment_hits_box({-1, 2, 0.5f}, {2, 2, 0.5f}, box), "a segment above the box");
    check(!segment_hits_box({-3, 0.5f, 0.5f}, {-2, 0.5f, 0.5f}, box), "a segment that stops before the box");
    check(segment_hits_box({0.5f, 0.5f, -1}, {0.5f, 0.5f, 0.5f}, box), "a segment ending inside");
    check(!segment_hits_box({0, 0, 0}, {1, 1, 1}, Box{}), "an empty box is never hit");

    check(segment_hits_triangle({0.2f, 0.2f, -1}, {0.2f, 0.2f, 1}, {0, 0, 0}, {1, 0, 0}, {0, 1, 0}), "through the triangle");
    check(segment_hits_triangle({0.2f, 0.2f, 1}, {0.2f, 0.2f, -1}, {0, 0, 0}, {1, 0, 0}, {0, 1, 0}), "from the back too");
    check(!segment_hits_triangle({0.8f, 0.8f, -1}, {0.8f, 0.8f, 1}, {0, 0, 0}, {1, 0, 0}, {0, 1, 0}), "beside the triangle");
    check(!segment_hits_triangle({0.2f, 0.2f, -2}, {0.2f, 0.2f, -1}, {0, 0, 0}, {1, 0, 0}, {0, 1, 0}),
          "a segment that stops short");
    check(!segment_hits_triangle({0, 0.5f, 0}, {1, 0.5f, 0}, {0, 0, 1}, {1, 0, 1}, {0, 1, 1}), "parallel, apart");

    Scene scene;
    const auto mesh = scene.add_mesh(square());
    // A 10x10 wall at z = 20, x 0..10, y 0..10.
    scene.add_instance(mesh, translate_scale(0, 0, 20, 10));
    check(scene.instances() == 1, "one placement");
    check(scene.blocked({5, 5, 0}, {5, 5, 40}), "the wall is between");
    check(!scene.blocked({5, 15, 0}, {5, 15, 40}), "over the wall");
    check(!scene.blocked({5, 5, 0}, {5, 5, 19}), "the segment ends in front of the wall");
    check(!scene.blocked({-5, 5, 0}, {-5, 5, 40}), "beside the wall");
    // Inside the world box but not through a triangle: the corner the two
    // triangles do not cover is not there (the square is full), so use a
    // single triangle.
    Scene one;
    const auto tri = one.add_mesh({0, 0, 0, 1, 0, 0, 0, 1, 0});
    one.add_instance(tri, translate_scale(0, 0, 20, 10));
    check(!one.blocked({8, 8, 0}, {8, 8, 40}), "in the box, outside the triangle: clear");
    check(one.blocked({2, 2, 0}, {2, 2, 40}), "through the triangle: blocked");
    Scene empty;
    check(!empty.blocked({0, 0, 0}, {1, 1, 1}), "no models, nothing in the way");

    if (failures) {
        std::fprintf(stderr, "%d failure(s)\n", failures);
        return 1;
    }
    std::puts("line_of_sight ok");
    return 0;
}
