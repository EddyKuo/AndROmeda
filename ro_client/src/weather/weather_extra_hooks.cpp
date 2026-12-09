#include "weather/weather_extra_hooks.hpp"

#include "audio/audio.hpp"
#include "render/map_renderer.hpp"
#include "weather/weather.hpp"
#include "weather/weather_command.hpp"

#include <algorithm>
#include <iostream>
#include <sstream>

std::optional<std::string> WeatherExtra::command(const std::string& line, Weather& weather, double now, bool trace) {
    const auto parsed = parse_weather_command(line);
    if (!parsed) return std::nullopt;
    switch (parsed->action) {
    case WeatherCommand::Action::start:
        // hd2d phase 2: dust and sunbeams have no EffectTable row (effect 0).
        if (parsed->effect == 0) weather.start(parsed->kind, 0, now);
        else effects_.push_back(std::to_string(parsed->effect));
        break;
    case WeatherCommand::Action::stop: weather.stop(now); break; // each class's stop(): fade out
    default: break;
    }
    // weather-switch: Weather::start keeps it until the switch is on again.
    auto reply = parsed->reply;
    if (parsed->action == WeatherCommand::Action::start && parsed->effect != 0 && !weather.enabled()) {
        reply += "（天氣在設定視窗 Alt+O 裡關著，打開後才會出現）";
    }
    if (trace) std::cerr << "/weather: " << reply << '\n';
    return reply;
}

void WeatherExtra::before_draw(MapRenderer& renderer, const std::string& map, bool night, double now, bool trace) {
    const bool was = night_.night();
    const bool moving = night_.update(renderer, map, night, now);
    if (trace && was != night_.night()) std::cerr << "night " << (night ? "on" : "off") << '\n';
    if (trace && night_moving_ && !moving) {
        const auto d = night_.diffuse(), l = renderer.light_diffuse();
        std::cerr << "night tint done: diffuse " << d[0] << "," << d[1] << "," << d[2] << " (map " << l[0] << "," << l[1]
                  << "," << l[2] << ")\n";
    }
    night_moving_ = moving;
}

void WeatherExtra::after_weather(Weather& weather, Audio& audio, double now, bool trace) {
    sound_.set_volume(audio.volume()); // review client#39: Sound.volume / Sound.play, as Audio::play
    for (const auto& cue : weather.take_sounds()) {
        switch (cue.kind) {
        case Weather::Sound::Kind::wav: {
            // SoundManager.play(file) without a volume: 1.
            const bool played = audio.play(cue.file, 1.0f, now);
            if (trace) std::cerr << "weather sound " << cue.file << (played ? "" : " (skipped)") << '\n';
            break;
        }
        case Weather::Sound::Kind::rain_on:
        case Weather::Sound::Kind::rain_off:
            sound_.rain(cue.kind == Weather::Sound::Kind::rain_on);
            if (trace) {
                std::cerr << "weather sound rain loop " << (cue.kind == Weather::Sound::Kind::rain_on ? "on" : "off")
                          << " (synthesized: RainWeather.js initRainSound, no WAV)\n";
            }
            break;
        case Weather::Sound::Kind::drop: sound_.drop(); break;
        case Weather::Sound::Kind::thunder: {
            const double delay = sound_.thunder(cue.distance, now);
            if (trace) {
                std::cerr << "weather sound thunder distance " << int(cue.distance) << " cells, in " << int(delay)
                          << " ms (RainWeather.js triggerThunderSound timing)\n";
            }
            break;
        }
        }
    }
    for (const float distance : sound_.take_thunders(now)) {
        // The game's thunder WAV instead of the synthesized rumble (chosen by
        // ear, 2026-12-06), at triggerThunderSound's distance factor
        // max(0.15, 1 - d / 70); Audio::play applies Sound.volume.
        const float volume = std::max(0.15f, 1.0f - distance / 70.0f);
        const bool played = audio.play("effect/ef_thunderstorm.wav", volume, now);
        if (trace) {
            std::cerr << "weather sound effect/ef_thunderstorm.wav volume " << volume << (played ? "" : " (skipped)")
                      << '\n';
        }
    }
    sound_.update(now);
}

std::string WeatherExtra::describe() const {
    std::ostringstream out;
    if (sky.clouds()) out << " sky clouds " << sky.drawn();
    if (night_.night()) {
        const auto d = night_.diffuse();
        out << " night diffuse " << d[0] << "," << d[1] << "," << d[2];
    }
    if (sound_.raining() || sound_.drops() || sound_.thunders()) {
        out << " sounds drops " << sound_.drops() << " thunders " << sound_.thunders() << " loop_gain "
            << sound_.loop_gain();
    }
    return out.str();
}
