#include "weather/night.hpp"

#include <algorithm>
#include <cmath>

bool Night::update(MapRenderer& renderer, const std::string& map, bool night, double now) {
    const Vec3 light = renderer.light_diffuse(), ambient = renderer.light_ambient();
    if (map != map_) {
        // onWorldComplete: MapRenderer.diffuse is a fresh copy of the map's
        // light, and nothing calls setNight until the status changes again.
        // The setInterval still running from an earlier setNight would go on
        // stepping the new copy; that is left out here (推論: rare). rathena's
        // day/night EFST_SKE is not sent again after a warp while it stays
        // night (clif.cpp clif_parse_LoadEndAck: only when !sd->state.night),
        // so the new map shows in day light, as in roBrowserLegacy.
        map_ = map;
        diffuse_ = light;
        night_ = night;
        running_ = false;
        last_ms_ = now;
    }
    if (night != night_) {
        // setNight clears the running interval and starts a new one.
        night_ = night;
        running_ = true;
        last_ms_ = now;
    }
    if (!running_) return false;
    const auto steps = std::min<long long>((long long)std::floor((now - last_ms_) / 8), 1000);
    last_ms_ += double(steps) * 8;
    constexpr float step = 0.005f;
    for (long long i = 0; i < steps && running_; ++i) {
        if (night) {
            if (diffuse_[0] > 0.5f) diffuse_[0] -= step;
            if (diffuse_[1] > 0.5f) diffuse_[1] -= step;
        } else {
            if (diffuse_[0] < light[0]) diffuse_[0] += step;
            if (diffuse_[1] < light[1]) diffuse_[1] += step;
        }
        const bool done = night ? diffuse_[0] <= 0.5f && diffuse_[1] <= 0.5f
                                : diffuse_[0] >= light[0] && diffuse_[1] >= light[1];
        if (done) running_ = false;
    }
    Vec3 env{};
    for (int i = 0; i < 3; ++i) env[i] = 1 - (1 - diffuse_[i]) * (1 - ambient[i]);
    renderer.set_light_env(env);
    return running_;
}
