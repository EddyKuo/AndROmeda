#include "weather/weather_sound.hpp"

#include <SDL3/SDL.h>

#include <algorithm>
#include <cmath>
#include <numbers>

// Numbers from roBrowserLegacy src/Renderer/Effects/RainWeather.js. The JS
// runs at the AudioContext's rate; 44100 Hz here. Gains are times
// Preferences.Sound.volume (WeatherSound::set_volume, 0.5 by default, as
// Audio::play).

namespace {

constexpr int rate = 44100;
constexpr double pi = std::numbers::pi;
constexpr double rain_volume = 0.03; // RAIN_VOLUME

// BiquadFilterNode coefficients (Web Audio spec, "Filters characteristics"):
// lowpass Q is in dB there, bandpass and peaking Q is linear.
void lowpass(double& b0, double& b1, double& b2, double& a1, double& a2, double frequency, double q_db) {
    const double w0 = 2 * pi * frequency / rate, c = std::cos(w0);
    const double alpha = std::sin(w0) / (2 * std::pow(10.0, q_db / 20));
    const double a0 = 1 + alpha;
    b0 = (1 - c) / 2 / a0, b1 = (1 - c) / a0, b2 = (1 - c) / 2 / a0, a1 = -2 * c / a0, a2 = (1 - alpha) / a0;
}

void bandpass(double& b0, double& b1, double& b2, double& a1, double& a2, double frequency, double q) {
    const double w0 = 2 * pi * frequency / rate, c = std::cos(w0);
    const double alpha = std::sin(w0) / (2 * q);
    const double a0 = 1 + alpha;
    b0 = alpha / a0, b1 = 0, b2 = -alpha / a0, a1 = -2 * c / a0, a2 = (1 - alpha) / a0;
}

void peaking(double& b0, double& b1, double& b2, double& a1, double& a2, double frequency, double q, double gain_db) {
    const double w0 = 2 * pi * frequency / rate, c = std::cos(w0);
    const double alpha = std::sin(w0) / (2 * q), a = std::pow(10.0, gain_db / 40);
    const double a0 = 1 + alpha / a;
    b0 = (1 + alpha * a) / a0, b1 = -2 * c / a0, b2 = (1 - alpha * a) / a0, a1 = -2 * c / a0, a2 = (1 - alpha / a) / a0;
}

} // namespace

double WeatherSound::Biquad::run(double x) {
    const double y = b0 * x + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2;
    x2 = x1, x1 = x, y2 = y1, y1 = y;
    return y;
}

WeatherSound::WeatherSound(std::uint32_t device) : device_(device) {}

WeatherSound::~WeatherSound() {
    if (stream_) SDL_DestroyAudioStream(stream_);
}

void WeatherSound::rain(bool on) {
    if (on == rain_on_) return;
    rain_on_ = on;
    if (!on) {
        // free(): the AudioContext is closed, so the loop, drops and any
        // thunder still waiting (its setTimeout checks audioCtx) all stop.
        voices_.clear();
        pending_.clear();
        if (stream_) SDL_ClearAudioStream(stream_);
        return;
    }
    // initRainSound: 4 s of pink noise (Paul Kellet's filter), times 0.11,
    // the first 0.1 s crossfaded with the last for the loop.
    if (rain_loop_.empty()) {
        const std::size_t size = 4 * rate;
        rain_loop_.resize(size);
        double b0 = 0, b1 = 0, b2 = 0, b3 = 0, b4 = 0, b5 = 0, b6 = 0;
        for (auto& sample : rain_loop_) {
            const double white = noise();
            b0 = 0.99886 * b0 + white * 0.0555179;
            b1 = 0.99332 * b1 + white * 0.0750759;
            b2 = 0.969 * b2 + white * 0.153852;
            b3 = 0.8665 * b3 + white * 0.3104856;
            b4 = 0.55 * b4 + white * 0.5329522;
            b5 = -0.7616 * b5 - white * 0.016898;
            sample = float((b0 + b1 + b2 + b3 + b4 + b5 + b6 + white * 0.5362) * 0.11);
            b6 = white * 0.115926;
        }
        const std::size_t fade = std::size_t(rate * 0.1);
        for (std::size_t i = 0; i < fade; ++i) {
            const float ratio = float(i) / float(fade);
            rain_loop_[i] = rain_loop_[i] * ratio + rain_loop_[size - fade + i] * (1 - ratio);
        }
    }
    rain_at_ = 0;
    rain_time_ = 0;
    // peaking 2800 Hz, Q 1.2, +6 dB, then lowpass 2200 Hz Q 1 (moved by the LFO).
    metal_ = {};
    peaking(metal_.b0, metal_.b1, metal_.b2, metal_.a1, metal_.a2, 2800, 1.2, 6);
    lowpass_ = {};
}

double WeatherSound::loop_gain() const {
    if (!rain_on_) return 0;
    // RAIN_VOLUME times the volume, ramped up linearly over the first 0.5 s
    // (initRainSound linearRampToValueAtTime). User decision (2026-12-08,
    // review client#39): the live volume_, so a change made while it rains
    // is heard at once (within the ~100 ms queued by update()).
    // roBrowserLegacy RainWeather.js initRainSound instead reads
    // Preferences.Sound.volume once, when the rain starts, and keeps it.
    return rain_volume * volume_ * std::min(1.0, rain_time_ / 0.5);
}

std::vector<float> WeatherSound::make_drop() {
    // 20 ms of white noise, bandpass 1200..1800 Hz Q 6, gain from
    // min(0.15, RAIN_VOLUME * 2.5) down to 0.0001 exponentially over 18 ms.
    std::vector<float> out(std::size_t(rate * 0.02));
    Biquad filter;
    const double frequency = 1200 + std::uniform_real_distribution<double>(0, 1)(random_) * 600;
    bandpass(filter.b0, filter.b1, filter.b2, filter.a1, filter.a2, frequency, 6);
    const double peak = std::min(0.15, rain_volume * 2.5) * volume_, end = 0.0001;
    for (std::size_t i = 0; i < out.size(); ++i) {
        const double t = double(i) / rate;
        const double gain = t < 0.018 ? peak * std::pow(end / peak, t / 0.018) : end;
        out[i] = float(filter.run(noise()) * gain);
    }
    return out;
}

void WeatherSound::drop() {
    if (!rain_on_) return;
    ++drops_;
    if (!device_ || volume_ <= 0) return; // a 0 peak cannot ramp down (Audio::play skips at 0 too)
    if (voices_.size() < 32) voices_.push_back({make_drop(), 0});
}

double WeatherSound::thunder(float distance, double now_ms) {
    const double delay = std::min(4000.0, std::max(50.0, double(distance) * 35));
    if (!rain_on_) return delay;
    ++thunders_;
    pending_.push_back({now_ms + delay, distance});
    return delay;
}

std::vector<float> WeatherSound::take_thunders(double now_ms) {
    std::vector<float> due;
    std::erase_if(pending_, [&](const Pending& p) {
        if (p.at_ms > now_ms) return false;
        due.push_back(p.distance);
        return true;
    });
    return due;
}

void WeatherSound::render(float* out, int count) {
    for (int i = 0; i < count; ++i) {
        double sample = 0;
        if (rain_on_ && !rain_loop_.empty()) {
            // The LFO (0.18 Hz, +-350 Hz) moves the lowpass; recomputed every 32 samples.
            if (rain_at_ % 32 == 0) {
                lowpass(lowpass_.b0, lowpass_.b1, lowpass_.b2, lowpass_.a1, lowpass_.a2,
                        2200 + 350 * std::sin(2 * pi * 0.18 * rain_time_), 1);
            }
            const double gain = loop_gain();
            sample += lowpass_.run(metal_.run(rain_loop_[rain_at_ % rain_loop_.size()])) * gain;
            ++rain_at_;
            rain_time_ += 1.0 / rate;
        }
        for (auto& voice : voices_) {
            if (voice.at < voice.samples.size()) sample += voice.samples[voice.at++];
        }
        out[i] = float(std::clamp(sample, -1.0, 1.0));
    }
    std::erase_if(voices_, [](const Voice& voice) { return voice.at >= voice.samples.size(); });
}

void WeatherSound::update(double now_ms) {
    (void)now_ms;
    if (!device_) return;
    if (!rain_on_ && voices_.empty()) return;
    if (!stream_) {
        const SDL_AudioSpec spec{SDL_AUDIO_F32, 1, rate};
        stream_ = SDL_CreateAudioStream(&spec, nullptr);
        if (!stream_) return;
        if (!SDL_BindAudioStream(device_, stream_)) {
            SDL_DestroyAudioStream(stream_);
            stream_ = nullptr;
            device_ = 0;
            return;
        }
    }
    constexpr int ahead = rate / 10; // keep 100 ms queued
    const int queued = SDL_GetAudioStreamQueued(stream_) / int(sizeof(float));
    if (queued >= ahead) return;
    std::vector<float> chunk(std::size_t(ahead - queued));
    render(chunk.data(), int(chunk.size()));
    SDL_PutAudioStreamData(stream_, chunk.data(), int(chunk.size() * sizeof(float)));
}
