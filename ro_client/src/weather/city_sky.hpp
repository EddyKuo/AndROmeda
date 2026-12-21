#pragma once

#include "ro_city/sky.hpp"

#include <optional>
#include <string>

class Weather;

// The time of day and the weather over a remade 3D city (map_city.hpp,
// docs/2-dev/24-city/243-sky-and-weather.md). The hour and the forecast come
// from the clock, so every client shows the same; the server is not asked.
// Rain and snow are this client's own (weather.hpp) with their sounds and
// lightning: this starts and ends them, and the city gets wet or white when
// they fall for another reason too (/weather).
class CitySky {
public:
    // "/sky", "/sky on|off|auto|fast|real", "/sky 18:30",
    // "/sky clear|cloudy|rain|snow|fog". False for other lines. `shown` is the
    // graphics switch, which on and off set.
    bool command(const std::string& line, bool& shown, std::string& reply);

    // Every frame. `here`: the switch is on and the map has a city.
    void update(Weather& weather, bool here, const std::string& map, double unix_seconds, double now_ms);

    // Null while it is off.
    [[nodiscard]] const ro_city::Sky* sky() const { return here_ ? &clock_.sky() : nullptr; }

private:
    enum class Clock { game, fast, real, fixed };
    [[nodiscard]] std::string describe(bool shown) const;

    Clock mode_ = Clock::game;
    float hour_ = 12;                               // of Clock::fixed
    std::optional<ro_city::WeatherKind> asked_;     // else the forecast
    std::optional<ro_city::WeatherKind> started_;   // rain or snow this class began
    std::optional<ro_city::WeatherKind> declined_;  // and the player ended with /weather off
    ro_city::SkyClock clock_;
    std::string map_;
    bool here_ = false;
    double last_ms_ = 0;
};
