#include "ro_city/sky.hpp"

#include <algorithm>
#include <array>
#include <charconv>
#include <cmath>
#include <cstdint>

namespace ro_city {
namespace {

constexpr float pi = 3.14159265f;
constexpr double day_seconds = 30 * 60, light_seconds = 20 * 60, spell_seconds = 10 * 60;
constexpr std::array<std::string_view, 5> names{"clear", "cloudy", "rain", "snow", "fog"};

float smooth(float from, float to, float v) {
    const float t = std::clamp((v - from) / (to - from), 0.f, 1.f);
    return t * t * (3 - 2 * t);
}
float mix(float a, float b, float t) { return a + (b - a) * t; }
Vec3 mix(const Vec3& a, const Vec3& b, float t) { return {mix(a[0], b[0], t), mix(a[1], b[1], t), mix(a[2], b[2], t)}; }
Vec3 times(const Vec3& a, float k) { return {a[0] * k, a[1] * k, a[2] * k}; }

// What the light is like with the sun so high (the sine of its height).
struct Light {
    float height;
    Vec3 direct, sky, ground;
};
constexpr std::array<Light, 6> lights{{
    // By night the moon and the sky give about a third of what they gave before the lamps
    // lit their own pools: dark, but the streets can still be read, and the lamps are the brightest.
    {-0.30f, {0.17f, 0.23f, 0.38f}, {0.100f, 0.135f, 0.230f}, {0.045f, 0.050f, 0.068f}}, // the moon's
    // Twilight: a violet sky above, the last warm light of the west reflected from below.
    {-0.06f, {0, 0, 0}, {0.300f, 0.270f, 0.370f}, {0.200f, 0.150f, 0.130f}},
    {0.04f, {0, 0, 0}, {0.620f, 0.520f, 0.560f}, {0.400f, 0.290f, 0.210f}},
    {0.22f, {2.35f, 1.40f, 0.68f}, {0.920f, 0.860f, 0.900f}, {0.500f, 0.420f, 0.310f}},
    {0.55f, {2.45f, 2.18f, 1.72f}, {0.800f, 0.860f, 0.920f}, {0.440f, 0.410f, 0.320f}},
    // Around noon nearly white, so that white paving is white, as on the original maps.
    {0.85f, {2.30f, 2.21f, 2.08f}, {0.840f, 0.860f, 0.900f}, {0.420f, 0.410f, 0.380f}},
}};

// Up in the east at 0, highest in the south at 0.5, down in the west at 1.
// Never lower than about 24 degrees, or the houses' shadows cover every
// street, and never so high that a person hides their own shadow.
Vec3 on_its_way(float t) {
    const float a = pi * std::clamp(t, 0.f, 1.f), up = std::max(0.74f * std::sin(a), 0.44f);
    const Vec3 d{std::cos(a), up, -0.58f * std::sin(a) - 0.12f};
    const float l = std::sqrt(d[0] * d[0] + d[1] * d[1] + d[2] * d[2]);
    return {d[0] / l, d[1] / l, d[2] / l};
}

} // namespace

std::string_view name_of(WeatherKind kind) { return names[std::size_t(kind)]; }

std::optional<WeatherKind> weather_named(std::string_view name) {
    const auto at = std::ranges::find(names, name);
    if (at == names.end()) return std::nullopt;
    return WeatherKind(at - names.begin());
}

void light_by(const Sky& sky, Frame& frame) {
    const float hour = sky.hour - 24 * std::floor(sky.hour / 24);
    const float height = std::sin(pi * (hour - 6) / 12); // of the sun; under 0 by night
    frame.hour = hour;
    std::size_t i = 1;
    while (i + 1 < lights.size() && height > lights[i].height) ++i;
    const auto &a = lights[i - 1], &b = lights[i];
    const float t = std::clamp((height - a.height) / (b.height - a.height), 0.f, 1.f);
    const float night = 1 - smooth(-0.22f, 0.12f, height);
    const float dull = std::max({smooth(0.35f, 1.f, sky.cover), sky.rain, sky.snow, sky.fog * 0.8f});

    frame.sun_direction = height > -0.01f ? on_its_way((hour - 6) / 12) : on_its_way((hour < 12 ? hour + 6 : hour - 18) / 12);
    // Under mere clouds the shadows still show where the sun or moon is.
    const float hidden = std::max({0.28f * smooth(0.35f, 1.f, sky.cover), 0.72f * sky.rain, 0.72f * sky.snow, 0.6f * sky.fog});
    frame.sun_color = times(mix(a.direct, b.direct, t), 1 - hidden);
    auto above = mix(a.sky, b.sky, t);
    // Clouds spread the light they take, and take its colour.
    const float grey = above[0] * 0.3f + above[1] * 0.59f + above[2] * 0.11f;
    above = mix(above, times({0.98f, 1.0f, 1.06f}, grey), dull * 0.7f);
    frame.sky_color = times(above, 1 + 0.22f * dull);
    frame.ground_color = times(mix(a.ground, b.ground, t), 1 - 0.15f * dull);
    const float noon = smooth(0.50f, 0.85f, height);
    frame.tone = {mix(mix(1.05f, 1.01f, noon), 0.80f, night), mix(1.00f, 0.96f, night), mix(mix(0.90f, 0.99f, noon), 1.24f, night),
                  mix(0.16f, 0.34f, night) + 0.10f * dull};
    frame.glow = std::clamp(1 - smooth(0.02f, 0.26f, height) + 0.35f * dull * smooth(0.5f, 0.2f, height), 0.f, 1.f);
    // The sky itself: night, dusk, day.
    const float day = smooth(0.05f, 0.35f, height), dark = 1 - smooth(-0.30f, -0.02f, height);
    auto high = mix(mix(Vec3{0.24f, 0.33f, 0.58f}, Vec3{0.25f, 0.53f, 0.86f}, day), Vec3{0.030f, 0.055f, 0.130f}, dark);
    auto low = mix(mix(Vec3{0.95f, 0.62f, 0.40f}, Vec3{0.58f, 0.80f, 0.95f}, day), Vec3{0.075f, 0.115f, 0.220f}, dark);
    const auto covered = times({0.56f, 0.61f, 0.66f}, mix(1.f, 0.22f, dark) * mix(0.75f, 1.f, std::max(day, dark)));
    frame.zenith = mix(high, covered, dull * 0.8f);
    frame.horizon = mix(low, covered, dull * 0.7f);
    frame.cover = sky.cover;
    frame.rain = sky.rain;
    frame.snowfall = sky.snow;
    frame.wet = sky.wet;
    frame.lying_snow = sky.lying;
    frame.mist = sky.fog * 0.46f + sky.rain * 0.04f + sky.snow * 0.08f;
    frame.mist_color = mix(Vec3{0.74f, 0.77f, 0.79f}, Vec3{0.15f, 0.19f, 0.28f}, night);
}

void light_inside(const OwnLight& own, Frame& frame) {
    frame.hour = 12;
    frame.sun_direction = own.toward_light;
    // The original adds the ambient light to the sun's; ours splits it between above and below.
    frame.sun_color = times(own.diffuse, 1.7f);
    frame.sky_color = times(own.ambient, 1.25f);
    frame.ground_color = times(own.ambient, 0.75f);
    frame.tone = {1.0f, 0.98f, 1.02f, 0.14f};
    frame.glow = own.glow;
    frame.zenith = frame.horizon = {0, 0, 0};
    frame.cover = 0;
    frame.clouds = false;
    frame.rain = frame.snowfall = frame.wet = frame.lying_snow = frame.mist = 0;
}

float hour_at(double unix_seconds) {
    const double s = unix_seconds - day_seconds * std::floor(unix_seconds / day_seconds);
    // From 5 to 19 in the light part, the short rest for the night.
    if (s < light_seconds) return float(5 + 14 * s / light_seconds);
    const double hour = 19 + 10 * (s - light_seconds) / (day_seconds - light_seconds);
    return float(hour >= 24 ? hour - 24 : hour);
}

WeatherKind forecast_at(double unix_seconds) {
    auto x = std::uint64_t(std::int64_t(std::floor(unix_seconds / spell_seconds))) * 0x9E3779B97F4A7C15ull;
    x = (x ^ (x >> 30)) * 0xBF58476D1CE4E5B9ull;
    x = (x ^ (x >> 27)) * 0x94D049BB133111EBull;
    const auto roll = (x ^ (x >> 31)) % 100;
    // Snow does not fall by itself: Payon lies in the south.
    return roll < 52 ? WeatherKind::clear : roll < 74 ? WeatherKind::cloudy : roll < 90 ? WeatherKind::rain : WeatherKind::fog;
}

void SkyClock::update(double unix_seconds, double passed) {
    sky_.hour = fixed_hour.value_or(hour_at(unix_seconds));
    kind_ = fixed_kind.value_or(forecast_at(unix_seconds));
    const auto towards = [&](float& value, float wanted, double up, double down) {
        const float step = float(passed / (wanted > value ? up : down));
        value = settled_ ? value + std::clamp(wanted - value, -step, step) : wanted;
    };
    const bool rain = kind_ == WeatherKind::rain, snow = kind_ == WeatherKind::snow, fog = kind_ == WeatherKind::fog;
    // Seconds to come and to go: clouds gather before the ground is wet, and
    // puddles and snow stay a while.
    towards(sky_.cover, rain || snow ? 1.f : kind_ == WeatherKind::cloudy ? 0.75f : fog ? 0.6f : 0.15f, 12, 20);
    towards(sky_.rain, rain ? 1.f : 0.f, 10, 12);
    towards(sky_.snow, snow ? 1.f : 0.f, 10, 12);
    towards(sky_.fog, fog ? 1.f : 0.f, 25, 30);
    towards(sky_.wet, rain ? 1.f : 0.f, 25, 120);
    towards(sky_.lying, snow ? 1.f : 0.f, 60, 90);
    settled_ = true;
}

std::optional<float> read_hour(std::string_view text) {
    const auto number = [](std::string_view part) -> std::optional<float> {
        float value = 0;
        const auto [end, error] = std::from_chars(part.data(), part.data() + part.size(), value);
        if (part.empty() || error != std::errc{} || end != part.data() + part.size() || !std::isfinite(value) || value < 0)
            return std::nullopt;
        return value;
    };
    const auto colon = text.find(':');
    const auto hour = number(text.substr(0, colon));
    if (!hour || *hour > 24) return std::nullopt;
    if (colon == text.npos) return *hour == 24 ? 0.f : *hour;
    const auto minute = number(text.substr(colon + 1));
    if (!minute || *minute >= 60 || *hour >= 24) return std::nullopt;
    return *hour + *minute / 60;
}

} // namespace ro_city
