#include "world/line_of_sight.hpp"

#include <algorithm>
#include <cmath>

namespace line_of_sight {

void Box::add(Vec3 p) {
    for (int i = 0; i < 3; ++i) lo[i] = std::min(lo[i], p[i]), hi[i] = std::max(hi[i], p[i]);
}

bool segment_hits_box(Vec3 a, Vec3 b, const Box& box) {
    if (box.empty()) return false;
    float t0 = 0, t1 = 1;
    for (int i = 0; i < 3; ++i) {
        const float d = b[i] - a[i];
        if (std::abs(d) < 1e-9f) {
            if (a[i] < box.lo[i] || a[i] > box.hi[i]) return false;
            continue;
        }
        float near_t = (box.lo[i] - a[i]) / d, far_t = (box.hi[i] - a[i]) / d;
        if (near_t > far_t) std::swap(near_t, far_t);
        t0 = std::max(t0, near_t), t1 = std::min(t1, far_t);
        if (t0 > t1) return false;
    }
    return true;
}

bool segment_hits_triangle(Vec3 a, Vec3 b, Vec3 p0, Vec3 p1, Vec3 p2) {
    // Moller & Trumbore 1997, "Fast, minimum storage ray-triangle
    // intersection", without back-face culling, t limited to the segment.
    const Vec3 dir = sub(b, a), e1 = sub(p1, p0), e2 = sub(p2, p0);
    const Vec3 p = cross(dir, e2);
    const float det = dot(e1, p);
    if (std::abs(det) < 1e-12f) return false;
    const float inv = 1 / det;
    const Vec3 s = sub(a, p0);
    const float u = dot(s, p) * inv;
    if (u < 0 || u > 1) return false;
    const Vec3 q = cross(s, e1);
    const float v = dot(dir, q) * inv;
    if (v < 0 || u + v > 1) return false;
    const float t = dot(e2, q) * inv;
    return t >= 0 && t <= 1;
}

Vec3 transform_point(const Mat4& m, Vec3 p) {
    const auto r = transform(m, {p[0], p[1], p[2], 1});
    return {r[0], r[1], r[2]};
}

std::size_t Scene::add_mesh(std::vector<float> triangles) {
    Mesh mesh;
    for (std::size_t i = 0; i + 2 < triangles.size(); i += 3) mesh.box.add({triangles[i], triangles[i + 1], triangles[i + 2]});
    mesh.triangles = std::move(triangles);
    meshes_.push_back(std::move(mesh));
    return meshes_.size() - 1;
}

void Scene::add_instance(std::size_t mesh, const Mat4& model) {
    if (mesh >= meshes_.size() || meshes_[mesh].box.empty()) return;
    const auto& box = meshes_[mesh].box;
    Instance instance{mesh, inverse(model), {}};
    for (int corner = 0; corner < 8; ++corner) {
        const Vec3 p{corner & 1 ? box.hi[0] : box.lo[0], corner & 2 ? box.hi[1] : box.lo[1],
                     corner & 4 ? box.hi[2] : box.lo[2]};
        instance.world.add(transform_point(model, p));
    }
    instances_.push_back(instance);
}

bool Scene::blocked(Vec3 a, Vec3 b) const {
    for (const auto& instance : instances_) {
        if (!segment_hits_box(a, b, instance.world)) continue;
        const Vec3 la = transform_point(instance.inverse, a), lb = transform_point(instance.inverse, b);
        const auto& mesh = meshes_[instance.mesh];
        if (!segment_hits_box(la, lb, mesh.box)) continue;
        const auto& t = mesh.triangles;
        for (std::size_t i = 0; i + 8 < t.size(); i += 9) {
            if (segment_hits_triangle(la, lb, {t[i], t[i + 1], t[i + 2]}, {t[i + 3], t[i + 4], t[i + 5]},
                                      {t[i + 6], t[i + 7], t[i + 8]}))
                return true;
        }
    }
    return false;
}

} // namespace line_of_sight
