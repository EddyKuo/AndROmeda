// hd2d phase 2: Weather::draw_ambient, the dust and sunbeams of ambient.hpp
// as weather batches (additive, depth tested, nothing written to depth).
#include "weather/weather.hpp"

#include <algorithm>
#include <cmath>

void Weather::draw_ambient(const Frame& frame) {
    const double now = frame.now_ms;
    const double dt = ambient_last_ms_ < 0 ? 0 : std::clamp(now - ambient_last_ms_, 0.0, 250.0);
    ambient_last_ms_ = now;
    // Fade in and out over ambient::fade_ms.
    const auto step = [&](float& level, bool on) {
        const float d = float(dt / ambient::fade_ms);
        level = std::clamp(level + (on ? d : -d), 0.0f, 1.0f);
    };
    step(dust_level_, dust_wanted_ || dust_command_);
    step(beams_level_, beams_wanted_ || beams_command_);
    const Vec3 hero = frame.hero;
    const auto eye = [&](Vec3 p) {
        const auto e = transform(frame.view, {p[0], p[1], p[2], 1});
        return Vec3{e[0], e[1], e[2]};
    };

    if (dust_level_ > 0) {
        if (!dust_.started()) dust_.start(std::uint32_t(random() * 1e9f), hero);
        dust_.update(dt, hero, now);
        static const auto dot = ambient::dot_texture();
        Batch batch;
        batch.texture = ensure_texture(frame, "ambient:dot", dot);
        batch.additive = true;
        batch.depth_test = true;
        const auto c = ambient::dust_color(frame.night);
        for (const auto& m : dust_.motes()) {
            const Vec3 world{m.pos[0], frame.ground(m.pos[0], m.pos[2]) + m.pos[1], m.pos[2]};
            Quad quad;
            quad.eye = eye(world);
            if (quad.eye[2] > -12) continue; // behind or right at the eye
            const float s = m.size;
            quad.xy = {{{-s, s}, {s, s}, {-s, -s}, {s, -s}}};
            quad.color = {c[0], c[1], c[2], c[3] * dust_level_ * ambient::Dust::twinkle(m, now)};
            batch.quads.push_back(quad);
        }
        submit(frame, batch);
    } else if (dust_.started()) {
        dust_ = {};
    }

    if (beams_level_ > 0) {
        if (!beams_.started()) beams_.start(std::uint32_t(random() * 1e9f), hero);
        beams_.update(dt, hero);
        static const auto texture = ambient::beam_texture();
        const auto key = ensure_texture(frame, "ambient:beam", texture);
        const auto c = ambient::beam_color(frame.night);
        // The world direction to the camera: the view's third row (eye z
        // grows towards the viewer).
        const Vec3 toward{frame.view[2], frame.view[6], frame.view[10]};
        for (auto b : beams_.beams()) {
            b.foot[1] = frame.ground(b.foot[0], b.foot[2]);
            b.width *= ambient::Sunbeams::sway(b, now);
            const auto k = ambient::beam_corners(b, frame.light, toward);
            const Vec3 mid{(k[0][0] + k[3][0]) / 2, (k[0][1] + k[3][1]) / 2, (k[0][2] + k[3][2]) / 2};
            const float fade = ambient::beam_fade(-eye(mid)[2], std::hypot(b.foot[0] - hero[0], b.foot[2] - hero[2]));
            if (fade <= 0) continue;
            // One batch a beam (its own fade): two triangles, foot v 1, top v 0.
            Batch batch;
            batch.texture = key;
            batch.additive = true;
            batch.depth_test = true;
            const auto put = [&](const Vec3& p, float u, float v) { batch.world.push_back({p[0], p[1], p[2], u, v}); };
            put(k[0], 0, 1), put(k[1], 1, 1), put(k[2], 0, 0);
            put(k[1], 1, 1), put(k[3], 1, 0), put(k[2], 0, 0);
            batch.world_color = {c[0], c[1], c[2], c[3] * beams_level_ * fade * ambient::Sunbeams::shimmer(b, now)};
            submit(frame, batch);
        }
    } else if (beams_.started()) {
        beams_ = {};
    }
}
