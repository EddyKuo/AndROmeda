#include "weather/weather_command.hpp"

#include <algorithm>
#include <cctype>
#include <sstream>

namespace {

constexpr const char* usage = "用法：/weather snow 雪｜rain 雨｜leaves 落葉｜sakura 櫻花｜fireworks 煙火｜cloud 雲｜cloud2 另一種雲｜dust 光塵｜sunbeam 陽光｜off 停止";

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
        {"snow", "Snow", 162, "開始下雪了。"},
        {"on", "Snow", 162, "開始下雪了。"},
        {"rain", "Rain", 161, "開始下雨了。"},
        {"sakura", "Sakura", 163, "櫻花開始飄落。"},
        {"leaves", "Sakura", 333, "落葉開始飄落。"},
        {"fireworks", "PokJuk", 297, "煙火升空了。"},
        {"cloud", "Cloud", 229, "雲層出現了。"},
        {"cloud2", "Cloud", 230, "另一種雲層出現了。"},
        // hd2d phase 2: this client's own (weather/ambient.hpp); no
        // EffectTable row, effect 0 starts them straight on Weather.
        {"dust", "Dust", 0, "空中飄起光塵。"},
        {"sunbeam", "Sunbeams", 0, "陽光斜斜照下來。"},
        {"sunbeams", "Sunbeams", 0, "陽光斜斜照下來。"},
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
        out.reply = "天氣特效停止。";
        return out;
    }
    out.action = WeatherCommand::Action::unknown;
    out.reply = std::string("沒有這種天氣。") + usage;
    return out;
}
