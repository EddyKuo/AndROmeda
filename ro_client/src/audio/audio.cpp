#include "audio/audio.hpp"

#include "world/map_cache.hpp" // maps_kept

#include <SDL3/SDL.h>

#include <algorithm>

Audio::Audio(Loader loader, bool muted) : loader_(std::move(loader)) {
    if (muted) return;
    if (!SDL_InitSubSystem(SDL_INIT_AUDIO)) return;
    device_ = SDL_OpenAudioDevice(SDL_AUDIO_DEVICE_DEFAULT_PLAYBACK, nullptr);
    // review client#39: the destructor only quits the subsystem with a
    // device; without one, undo the SDL_InitSubSystem above here.
    if (!device_) SDL_QuitSubSystem(SDL_INIT_AUDIO);
}

Audio::~Audio() {
    for (auto& playing : playing_) SDL_DestroyAudioStream(playing.stream);
    if (device_) {
        SDL_CloseAudioDevice(device_);
        SDL_QuitSubSystem(SDL_INIT_AUDIO);
    }
}

const char* Audio::name(PlayResult result) {
    switch (result) {
    case PlayResult::played: return "played";
    case PlayResult::missing: return "missing";
    case PlayResult::decode_failed: return "decode_failed";
    case PlayResult::volume_zero: return "volume_zero";
    case PlayResult::throttled_same: return "throttled_same";
    case PlayResult::throttled_max: return "throttled_max";
    case PlayResult::no_device: return "no_device";
    case PlayResult::stream_failed: return "stream_failed";
    }
    return "?";
}

Audio::PlayResult Audio::play_result(const std::string& name, float volume, double now_ms) {
    auto [found, added] = clips_.try_emplace(name);
    Clip& clip = found->second;
    clip.map = map_;
    if (added) {
        // SoundManager.js loads data/wav/{name}; SDL decodes PCM and ADPCM WAVs.
        if (const auto bytes = loader_(path(name))) {
            clip.found = true;
            SDL_AudioSpec spec{};
            Uint8* data = nullptr;
            Uint32 length = 0;
            if (SDL_LoadWAV_IO(SDL_IOFromConstMem(bytes->data(), bytes->size()), true, &spec, &data, &length)) {
                clip.ok = true;
                clip.format = int(spec.format);
                clip.channels = spec.channels;
                clip.freq = spec.freq;
                clip.pcm.assign(data, data + length);
                SDL_free(data);
            }
        }
    }
    if (!clip.ok) return clip.found ? PlayResult::decode_failed : PlayResult::missing;
    if (master_ <= 0) return PlayResult::volume_zero;
    // C_SAME_SOUND_DELAY (100 ms) and C_MAX_SOUND_INSTANCES (10).
    if (clip.last_ms > now_ms - 100) return PlayResult::throttled_same;
    if (clip.playing >= 10) return PlayResult::throttled_max;
    clip.last_ms = now_ms;
    if (!device_) return PlayResult::no_device;
    const SDL_AudioSpec spec{SDL_AudioFormat(clip.format), clip.channels, clip.freq};
    SDL_AudioStream* stream = SDL_CreateAudioStream(&spec, nullptr);
    if (!stream) return PlayResult::stream_failed;
    // Preferences.Sound.volume (0.5 unless set_volume changed it).
    SDL_SetAudioStreamGain(stream, std::clamp(volume, 0.0f, 1.0f) * std::clamp(master_, 0.0f, 1.0f));
    // Bind before putting the data: a stream made with no output format
    // refuses data until it is bound ("Stream has no destination format"),
    // and update() would then drop it at once as finished.
    if (!SDL_BindAudioStream(device_, stream)) {
        SDL_DestroyAudioStream(stream);
        return PlayResult::stream_failed;
    }
    if (!SDL_PutAudioStreamData(stream, clip.pcm.data(), int(clip.pcm.size())) || !SDL_FlushAudioStream(stream)) {
        SDL_DestroyAudioStream(stream);
        return PlayResult::stream_failed;
    }
    ++clip.playing;
    playing_.push_back({stream, name});
    return PlayResult::played;
}

int Audio::stop(const std::string& name) {
    int stopped = 0;
    std::erase_if(playing_, [&](Playing& playing) {
        if (playing.name != name) return false;
        SDL_DestroyAudioStream(playing.stream);
        if (auto clip = clips_.find(playing.name); clip != clips_.end()) --clip->second.playing;
        ++stopped;
        return true;
    });
    return stopped;
}

void Audio::next_map() {
    ++map_;
    std::erase_if(clips_, [&](const auto& entry) { return !entry.second.playing && map_ - entry.second.map >= maps_kept; });
}

void Audio::update() {
    std::erase_if(playing_, [&](Playing& playing) {
        if (SDL_GetAudioStreamQueued(playing.stream) > 0 || SDL_GetAudioStreamAvailable(playing.stream) > 0) return false;
        SDL_DestroyAudioStream(playing.stream);
        if (auto clip = clips_.find(playing.name); clip != clips_.end()) --clip->second.playing;
        return true;
    });
}
