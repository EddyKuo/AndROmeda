// Checks of the weather-extra parts that need no window: the /weather chat
// command (weather_command.hpp, after roBrowserLegacy ProcessCommand.js)
// and the lightning bolt raster (rain_lightning.hpp, after RainWeather.js
// ensureLightningTexture).
//   ro_weather_extra_test [BOLT.ppm]   (writes one bolt over black when given)

#include "weather/rain_lightning.hpp"
#include "weather/weather_command.hpp"
#include "weather/weather_sound.hpp"

#include <cmath>
#include <cstdio>
#include <fstream>
#include <iostream>
#include <random>

namespace {

int failures = 0;

void check(bool ok, const char* what) {
    if (!ok) {
        ++failures;
        std::cerr << "FAIL: " << what << '\n';
    }
}

} // namespace

int main(int argc, char** argv) {
    using Action = WeatherCommand::Action;
    check(!parse_weather_command("/w someone hi"), "other commands are not /weather");
    check(!parse_weather_command("/weatherx rain"), "the word must be /weather");
    check(!parse_weather_command("hello"), "plain chat is not /weather");
    {
        const auto c = parse_weather_command("/weather");
        check(c && c->action == Action::usage && c->reply.starts_with("Usage: /weather"), "no mode prints the usage");
    }
    {
        const auto c = parse_weather_command("  /weather   RAIN  ");
        check(c && c->action == Action::start && c->kind == "Rain" && c->effect == 161 && c->reply == "Rain started.",
              "rain (any case, extra spaces)");
    }
    {
        const auto c = parse_weather_command("/weather on");
        check(c && c->kind == "Snow" && c->effect == 162, "on is snow");
    }
    {
        const auto c = parse_weather_command("/weather leaves");
        check(c && c->kind == "Sakura" && c->effect == 333, "leaves is EF_MAPLE");
    }
    {
        const auto c = parse_weather_command("/weather cloud2");
        check(c && c->kind == "Cloud" && c->effect == 230, "cloud2 is EF_CLOUD2");
    }
    {
        const auto c = parse_weather_command("/weather fireworks");
        check(c && c->kind == "PokJuk" && c->effect == 297, "fireworks is EF_POKJUK");
    }
    {
        // hd2d phase 2: ambient weather, no EffectTable row (effect 0).
        const auto d = parse_weather_command("/weather dust");
        check(d && d->action == Action::start && d->kind == "Dust" && d->effect == 0, "dust is ambient Dust");
        for (const char* beam : {"/weather sunbeam", "/weather SunBeams"}) {
            const auto b = parse_weather_command(beam);
            check(b && b->action == Action::start && b->kind == "Sunbeams" && b->effect == 0, "sunbeam(s) is ambient Sunbeams");
        }
        const auto u = parse_weather_command("/weather");
        check(u && u->reply.find("dust|sunbeam") != std::string::npos, "the usage lists dust and sunbeam");
    }
    for (const char* off : {"/weather off", "/weather stop", "/weather clear"}) {
        const auto c = parse_weather_command(off);
        check(c && c->action == Action::stop && c->reply == "Weather stopping.", "off / stop / clear");
    }
    {
        const auto c = parse_weather_command("/weather hail");
        check(c && c->action == Action::unknown && c->reply.starts_with("Unknown weather."), "unknown mode");
    }

    std::mt19937 random(12345);
    for (int round = 0; round < 20; ++round) {
        std::size_t segments = 0;
        const auto image = RainLightning::rasterize(random, &segments);
        check(image.width == 1024 && image.height == 512, "canvas is 1024x512");
        check(segments >= 2 * 3, "at least 2 branches of 3 steps");
        int lit = 0, full = 0, low = 0;
        for (int y = 0; y < image.height; ++y) {
            for (int x = 0; x < image.width; ++x) {
                const auto& p = image.pixels[std::size_t(y) * std::size_t(image.width) + std::size_t(x)];
                if (p[3] > 0) ++lit;
                if (p[3] == 255 && p[0] == 255) ++full;
                if (p[3] > 8 && y > 470) ++low;
                if (p[0] > p[3] || p[2] > p[3]) check(false, "colour is premultiplied");
            }
        }
        check(lit > 2000, "the bolt and its glow cover pixels");
        check(full > 200, "the white core is opaque");
        check(low == 0, "nothing near the bottom (steps stop at half height)");
        if (round == 0 && argc > 1) {
            std::ofstream out(argv[1], std::ios::binary);
            out << "P6\n" << image.width << ' ' << image.height << "\n255\n";
            for (const auto& p : image.pixels) out.write(reinterpret_cast<const char*>(p.data()), 3);
        }
    }

    // The rain loop follows the live volume (review client#39, user decision
    // 2026-12-08). No device, so render_for_test only advances the clock.
    {
        const auto close_to = [](double a, double b) { return std::abs(a - b) < 1e-9; };
        WeatherSound sound(0);
        check(sound.loop_gain() == 0, "no loop gain before the rain");
        sound.set_volume(0.5f);
        sound.rain(true);
        check(sound.loop_gain() == 0, "loop gain starts at 0 (0.5 s ramp)");
        sound.render_for_test(44100 / 4);
        check(close_to(sound.loop_gain(), 0.03 * 0.5 * 0.5), "half way up the ramp after 0.25 s");
        sound.render_for_test(44100);
        check(close_to(sound.loop_gain(), 0.03 * 0.5), "RAIN_VOLUME x volume after the ramp");
        sound.set_volume(0.2f);
        check(close_to(sound.loop_gain(), 0.03 * double(0.2f)), "a volume change during the rain applies at once");
        sound.set_volume(0);
        check(sound.loop_gain() == 0, "volume 0 (sound off) silences the loop at once");
        sound.set_volume(1);
        check(close_to(sound.loop_gain(), 0.03), "turning it back up applies at once");
        sound.rain(false);
        check(sound.loop_gain() == 0, "no loop gain after the rain");
    }

    if (failures) {
        std::cerr << failures << " failure(s)\n";
        return 1;
    }
    std::cout << "weather extra: ok\n";
    return 0;
}
