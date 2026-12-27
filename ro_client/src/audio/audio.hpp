#pragma once

#include <cstddef>
#include <cstdint>
#include <functional>
#include <map>
#include <optional>
#include <string>
#include <vector>

struct SDL_AudioStream;

// Sound effects (roBrowserLegacy src/Audio/SoundManager.js): WAV files from
// data/wav/, decoded once and played on SDL audio streams bound to the
// default playback device. The same sound starts at most once per 100 ms
// and plays at most 10 times at once; volume is the caller's times 0.5.
class Audio {
public:
    using Loader = std::function<std::optional<std::vector<std::byte>>(const std::string& path)>;

    // Opens the default playback device. Without one (or with muted), play()
    // only records what it would have played.
    Audio(Loader loader, bool muted);
    ~Audio();
    Audio(const Audio&) = delete;
    Audio& operator=(const Audio&) = delete;

    // What play() did with a sound (docs/2-dev/21-client/215-mcp-checklist.md MCP-06): each stage it can stop
    // at. no_device: everything up to the device passed (no device, or
    // --mute); played: the stream is bound to the device.
    enum class PlayResult { played, missing, decode_failed, volume_zero, throttled_same, throttled_max, no_device, stream_failed };
    [[nodiscard]] static const char* name(PlayResult result);
    // Plays data/wav/{name} at volume 0..1 and says how far it got.
    PlayResult play_result(const std::string& name, float volume, double now_ms);
    // Plays data/wav/{name} at volume 0..1. Returns false when the file is
    // missing or unreadable, or the sound was skipped by the limits (true
    // without a device, as before: play_result() tells those apart).
    bool play(const std::string& name, float volume, double now_ms) {
        const auto result = play_result(name, volume, now_ms);
        return result == PlayResult::played || result == PlayResult::no_device;
    }
    // The path play() reads for a name.
    [[nodiscard]] static std::string path(const std::string& name) { return "data/wav/" + name; }
    // SoundManager.stop(filename): stops every playing copy of the sound;
    // returns how many were stopped (ZC_SOUND act 2, npc_media.hpp).
    int stop(const std::string& name);
    // Preferences.Sound.volume (0..1, default 0.5): multiplies every play();
    // 0 plays nothing (Sound.play off).
    void set_volume(float volume) { master_ = volume; }
    // The value set_volume gave (WeatherSound follows it, review client#39).
    [[nodiscard]] float volume() const { return master_; }
    // Frees streams that have finished. Call once a frame.
    void update();
    // At a change to another map: sounds not played on this one and the two before it go (world/map_cache.hpp).
    void next_map();
    [[nodiscard]] bool open() const { return device_ != 0; }
    // The SDL playback device (0 without one); bgm.hpp binds its stream to it.
    [[nodiscard]] std::uint32_t device() const { return device_; }
    // Decoded sounds kept in memory (--resource-log).
    [[nodiscard]] std::size_t clip_count() const { return clips_.size(); }
    [[nodiscard]] std::size_t clip_bytes() const {
        std::size_t sum = 0;
        for (const auto& [name, clip] : clips_) sum += clip.pcm.size();
        return sum;
    }

private:
    struct Clip {
        bool ok = false, found = false; // decoded; the loader had the file
        int format = 0, channels = 0, freq = 0;
        std::vector<std::uint8_t> pcm;
        double last_ms = -1e9;
        int playing = 0;
        unsigned map = 0; // the last one it was played on
    };
    struct Playing {
        SDL_AudioStream* stream = nullptr;
        std::string name;
    };
    Loader loader_;
    std::uint32_t device_ = 0;
    std::map<std::string, Clip> clips_;
    unsigned map_ = 0;
    std::vector<Playing> playing_;
    float master_ = 0.5f;
};
