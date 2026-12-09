#pragma once

#include <algorithm>
#include <cstdint>
#include <random>
#include <string>
#include <vector>

struct SDL_AudioStream;

// The rain and thunder sounds of roBrowserLegacy src/Renderer/Effects/
// RainWeather.js. They are not WAV files: the JS builds them with the Web
// Audio API (initRainSound, triggerRainDropSound, triggerThunderSound), so
// they are synthesized here the same way (noise through the same biquad
// filters and gains) into one SDL audio stream bound to the Audio device
// (audio.hpp). Without a device (--mute) nothing is played, but every cue is
// still counted for --trace. The fireworks' WAV (PokJukWeatherEffect.js
// effect/폭죽.wav) goes through Audio::play instead.
class WeatherSound {
public:
    // device: Audio::device() (0: no device, sounds only counted).
    explicit WeatherSound(std::uint32_t device);
    ~WeatherSound();
    WeatherSound(const WeatherSound&) = delete;
    WeatherSound& operator=(const WeatherSound&) = delete;

    // Preferences.Sound.volume, 0 with Sound.play off: Audio::volume()
    // (review client#39; it was fixed at 0.5). Each drop takes the volume of
    // its moment, like Audio::play; at 0 no drop is played. The rain loop
    // follows the live volume too (loop_gain; user decision 2026-12-08,
    // where RainWeather.js keeps the volume the rain started with).
    void set_volume(float volume) { volume_ = std::clamp(double(volume), 0.0, 1.0); }
    // initRainSound: the looping rain (on) / the rain instance freed (off).
    void rain(bool on);
    // triggerRainDropSound: one 20 ms drop.
    void drop();
    // triggerThunderSound's timing: the rumble is due distance_cells * 35 ms
    // (50..4000) after the flash. Returns that delay. The rumble itself is
    // not synthesized: RainWeather.js's lowpassed noise (185..305 Hz, about
    // -36..-48 dBFS) could not be heard on ordinary speakers, so the user
    // chose to play the game's effect/ef_thunderstorm.wav instead
    // (WeatherExtra::after_weather).
    double thunder(float distance_cells, double now_ms);
    // The distances of the rumbles now due (dropped when the rain stops,
    // as the JS setTimeout checks audioCtx).
    std::vector<float> take_thunders(double now_ms);
    // Keeps about 100 ms queued on the stream. Call once a frame.
    void update(double now_ms);

    [[nodiscard]] bool raining() const { return rain_on_; }
    // The rain loop's gain for the next sample: RAIN_VOLUME x the current
    // volume x the 0.5 s start ramp; 0 when not raining.
    [[nodiscard]] double loop_gain() const;
    // Advances the rain clock without a device (tests; update() does it
    // while playing). Fills and drops count samples.
    void render_for_test(int count) {
        std::vector<float> out(std::size_t(count > 0 ? count : 0));
        render(out.data(), count);
    }
    // Cues so far (for --trace).
    [[nodiscard]] int drops() const { return drops_; }
    [[nodiscard]] int thunders() const { return thunders_; }

private:
    struct Voice {
        std::vector<float> samples;
        std::size_t at = 0;
    };
    struct Biquad {
        double b0 = 1, b1 = 0, b2 = 0, a1 = 0, a2 = 0, x1 = 0, x2 = 0, y1 = 0, y2 = 0;
        double run(double x);
    };
    struct Pending {
        double at_ms;
        float distance;
    };
    void render(float* out, int count);
    std::vector<float> make_drop();
    float noise() { return std::uniform_real_distribution<float>(-1, 1)(random_); }

    std::uint32_t device_ = 0;
    SDL_AudioStream* stream_ = nullptr;
    std::mt19937 random_{std::random_device{}()};

    double volume_ = 0.5; // set_volume
    bool rain_on_ = false;
    std::vector<float> rain_loop_; // 4 s of pink noise (crossfaded ends)
    std::size_t rain_at_ = 0;
    double rain_time_ = 0;  // seconds since the rain started (gain ramp, LFO)
    Biquad metal_, lowpass_;
    std::vector<Voice> voices_;
    std::vector<Pending> pending_;
    int drops_ = 0, thunders_ = 0;
};
