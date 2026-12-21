#pragma once

#include "ro_city/renderer.hpp"

#include <optional>
#include <string_view>

// The time of day and the weather over a city, and the light they make
// (docs/2-dev/24-city/243-sky-and-weather.md). No OpenGL here.
namespace ro_city {

enum class WeatherKind { clear, cloudy, rain, snow, fog };

[[nodiscard]] std::string_view name_of(WeatherKind kind); // "clear", ...
[[nodiscard]] std::optional<WeatherKind> weather_named(std::string_view name);

struct Sky {
    float hour = 9.7f; // 0..24; the default is the light the city was made in
    // All 0..1.
    float cover = 0.15f;         // clouds before the sun
    float rain = 0, snow = 0;    // falling now
    float fog = 0;
    float wet = 0, lying = 0;    // water and snow on the ground
};

// Sets the sun or moon, the ambient light, the lamps and the weather of a
// frame. The moon takes over while the sun gives no light, so the shadows
// never jump.
void light_by(const Sky& sky, Frame& frame);

// A room or dungeon instead: the light of its .rsw, always the same, the lamps
// lit, no sky behind it, no clouds and no weather.
void light_inside(const OwnLight& own, Frame& frame);

// The hour of a day that lasts half an hour, 20 minutes of it light, and the weather
// of its ten-minute spells. Both depend only on the clock (seconds since
// 1970), so every client shows the same sky without asking the server.
[[nodiscard]] float hour_at(double unix_seconds);
[[nodiscard]] WeatherKind forecast_at(double unix_seconds);

// Follows the clock, or what was asked for, with slow changes of weather.
class SkyClock {
public:
    std::optional<float> fixed_hour;        // else hour_at()
    std::optional<WeatherKind> fixed_kind;  // else forecast_at()
    void update(double unix_seconds, double passed_seconds);
    // No slow change on the next update: a new map, or a picture.
    void settle() { settled_ = false; }
    [[nodiscard]] const Sky& sky() const { return sky_; }
    [[nodiscard]] WeatherKind kind() const { return kind_; }

private:
    Sky sky_;
    WeatherKind kind_ = WeatherKind::clear;
    bool settled_ = false;
};

// "18:30", "18.5" or "18"; nullopt when it is no time of day.
[[nodiscard]] std::optional<float> read_hour(std::string_view text);

} // namespace ro_city
