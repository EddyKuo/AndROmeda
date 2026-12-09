#pragma once

#include <optional>
#include <string>
#include <string_view>

// The client-side "/weather" chat command of roBrowserLegacy
// src/Controls/ProcessCommand.js (CommandStore.weather, registered when
// Configs 'development' is set there; always on here). It starts a weather
// effect on the hero's own screen only, nothing is sent to the server:
//   /weather snow|on     EF_SNOW (162)      /weather rain       EF_RAIN (161)
//   /weather sakura      EF_SAKURA (163)    /weather leaves     EF_MAPLE (333)
//   /weather fireworks   EF_POKJUK (297)    /weather cloud      EF_CLOUD (229)
//   /weather cloud2      EF_CLOUD2 (230)    /weather off|stop|clear  all fade out
//   hd2d phase 2, this client's own (weather/ambient.hpp, effect 0):
//   /weather dust        drifting dust      /weather sunbeam(s)  slanted sunbeams
// "/weather" or "/weather help" prints the usage; anything else "Unknown weather".
struct WeatherCommand {
    enum class Action { usage, start, stop, unknown } action = Action::usage;
    std::string kind; // Weather::start kind (Snow, Rain, Sakura, PokJuk, Cloud)
    int effect = 0;   // EffectTable ID
    std::string reply; // the text ProcessCommand.js adds to the chat
};

// nullopt when line is not a /weather command.
[[nodiscard]] std::optional<WeatherCommand> parse_weather_command(std::string_view line);
