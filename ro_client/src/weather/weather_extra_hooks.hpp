#pragma once

#include "weather/city_sky.hpp"
#include "weather/night.hpp"
#include "weather/sky.hpp"
#include "weather/weather_sound.hpp"

#include <cstdint>
#include <optional>
#include <string>
#include <utility>
#include <vector>

class Audio;
class MapRenderer;
class Weather;

// What main.cpp calls for the weather-extra parts, so it only needs a few
// lines: the sky (sky.hpp), the night tint (night.hpp), the rain, thunder
// and fireworks sounds (weather_sound.hpp, Audio::play) and the /weather
// chat command (weather_command.hpp).
class WeatherExtra {
public:
    // device: Audio::device() (0 with --mute).
    explicit WeatherExtra(std::uint32_t device) : sound_(device) {}

    Sky sky;
    CitySky city_sky; // day, night and weather over a remade 3D city

    // A typed chat line: when it is /weather, acts on it and returns the
    // reply for the chat; nullopt for other lines.
    std::optional<std::string> command(const std::string& line, Weather& weather, double now_ms, bool trace);
    // Effect IDs /weather asked for (play them on the hero, as
    // EffectManager.spam does in ProcessCommand.js).
    std::vector<std::string> take_effects() { return std::exchange(effects_, {}); }

    // Before the frame is cleared: the map shown (Sky.init).
    void enter_map(const std::string& map) { sky.enter_map(map); }
    // Before the terrain is drawn: the night tint (night: the hero has
    // EFST_SOULLINK 149 or EFST_SKE 160).
    void before_draw(MapRenderer& renderer, const std::string& map, bool night, double now_ms, bool trace);
    // After the weather is drawn: plays the sounds it asked for.
    void after_weather(Weather& weather, Audio& audio, double now_ms, bool trace);
    // hd2d phase 2 (weather/ambient.hpp): night.hpp's night, for the dust colour.
    [[nodiscard]] bool night() const { return night_.night(); }
    // For the periodic --trace weather line.
    [[nodiscard]] std::string describe() const;

private:
    Night night_;
    bool night_moving_ = false;
    WeatherSound sound_;
    std::vector<std::string> effects_;
};
