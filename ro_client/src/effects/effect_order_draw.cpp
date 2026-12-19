// effect_order.hpp Deferred: the renderBeforeEntities draws (kept apart so
// the unit test does not need the renderer).
#include "effects/effect_order.hpp"

#include <utility>

namespace effect_order {

void Deferred::effect(Vec3 anchor, std::string texture, const std::array<std::array<float, 2>, 4>& corners,
                      std::array<float, 4> color, std::uint32_t src_blend, std::uint32_t dst_blend, float pull) {
    Draw draw;
    draw.at = anchor;
    draw.texture = std::move(texture);
    draw.corners = corners;
    draw.color = color;
    draw.src = src_blend;
    draw.dst = dst_blend;
    draw.pull = pull;
    draws_.push_back(std::move(draw));
}

void Deferred::cylinder(Vec3 base, std::string texture, const MapRenderer::CylinderPose& pose, float pull) {
    Draw draw;
    draw.cylinder = true;
    draw.at = base;
    draw.texture = std::move(texture);
    draw.pose = pose;
    draw.pull = pull;
    draws_.push_back(std::move(draw));
}

void Deferred::replay(MapRenderer& renderer, const Mat4& projection, const Mat4& view) {
    for (const auto& draw : draws_) {
        renderer.set_depth_pull(draw.pull);
        if (draw.cylinder) renderer.draw_cylinder(projection, view, draw.at, draw.texture, draw.pose);
        else renderer.draw_effect(projection, view, draw.at, draw.texture, draw.corners, draw.color, draw.src, draw.dst);
    }
    renderer.set_depth_pull(0);
    draws_.clear();
}

} // namespace effect_order
