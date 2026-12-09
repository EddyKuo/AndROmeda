#include "weather/weather_command.hpp"

#include <algorithm>
#include <cctype>
#include <sstream>

namespace {

constexpr const char* usage = "Usage: /weather snow|rain|leaves|sakura|fireworks|cloud|cloud2|dust|sunbeam|off";

} // namespace

std::optional<WeatherCommand> parse_weather_command(std::string_view line) {
    // text.trim().split(/\s+/): the first word is the command, the second the mode.
    std::istringstream words{std::string(line)};
    std::string command, mode;
    words >> command >> mode;
    if (command != "/weather") return std::nullopt;
    std::ranges::transform(mode, mode.begin(), [](unsigned char c) { return char(std::tolower(c)); });

    WeatherCommand out;
    if (mode.empty() || mode == "help") {
        out.reply = usage;
        return out;
    }
    struct Entry {
        const char* mode;
        const char* kind;
        int effect;
        const char* reply;
    };
    static constexpr Entry entries[]{
        {"snow", "Snow", 162, "Snow started."},
        {"on", "Snow", 162, "Snow started."},
        {"rain", "Rain", 161, "Rain started."},
        {"sakura", "Sakura", 163, "Cherry tree leaves have begun to fall."},
        {"leaves", "Sakura", 333, "Fallen leaves fall."},
        {"fireworks", "PokJuk", 297, "Fireworks are launched."},
        {"cloud", "Cloud", 229, "Clouds appear."},
        {"cloud2", "Cloud", 230, "Alternative clouds appear."},
        // hd2d phase 2: this client's own (weather/ambient.hpp); no
        // EffectTable row, effect 0 starts them straight on Weather.
        {"dust", "Dust", 0, "Dust drifts in the air."},
        {"sunbeam", "Sunbeams", 0, "Sunbeams fall."},
        {"sunbeams", "Sunbeams", 0, "Sunbeams fall."},
    };
    for (const auto& entry : entries) {
        if (mode == entry.mode) {
            out.action = WeatherCommand::Action::start;
            out.kind = entry.kind;
            out.effect = entry.effect;
            out.reply = entry.reply;
            return out;
        }
    }
    if (mode == "off" || mode == "stop" || mode == "clear") {
        out.action = WeatherCommand::Action::stop;
        out.reply = "Weather stopping.";
        return out;
    }
    out.action = WeatherCommand::Action::unknown;
    out.reply = std::string("Unknown weather. ") + usage;
    return out;
}
