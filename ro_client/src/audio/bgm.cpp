#include "audio/bgm.hpp"

#include "ro/mp3_table.hpp"

#include <SDL3/SDL.h>

#define DR_MP3_IMPLEMENTATION
#include <dr_mp3.h>

#include <algorithm>
#include <atomic>
#include <fstream>
#include <iterator>
#include <system_error>
#include <thread>

// One file being played: its worker thread owns the decoder and the stream.
struct Bgm::Track {
    std::string file;
    std::thread thread;
    std::atomic<bool> stop{false}, done{false};
    // PCM frame the listener is at (decoded minus still queued).
    std::atomic<std::uint64_t> frame{0};
    // Set by Bgm::set_volume; the worker applies it to its stream.
    std::atomic<float> gain{0.5f};
};

namespace {

void run(Bgm::Track& track, std::filesystem::path path, std::uint32_t device, float volume, std::uint64_t start,
         const Bgm::Trace& trace) {
    const auto fail = [&](const std::string& why) {
        if (trace) trace("bgm " + track.file + ": " + why);
        track.done = true;
    };
    std::vector<char> bytes;
    {
        std::ifstream in(path, std::ios::binary);
        if (!in) return fail("cannot open " + path.generic_string());
        bytes.assign(std::istreambuf_iterator<char>(in), {});
    }
    drmp3 mp3;
    if (!drmp3_init_memory(&mp3, bytes.data(), bytes.size(), nullptr)) return fail("not an MP3");
    const int channels = int(mp3.channels), rate = int(mp3.sampleRate);
    if (start && !drmp3_seek_to_pcm_frame(&mp3, start)) start = 0;
    std::uint64_t cursor = start;
    if (trace) {
        trace("bgm " + track.file + ": " + std::to_string(rate) + " Hz, " + std::to_string(channels) + " channels, " +
              std::to_string(bytes.size()) + " bytes");
    }
    const SDL_AudioSpec spec{SDL_AUDIO_F32, channels, rate};
    SDL_AudioStream* stream = SDL_CreateAudioStream(&spec, nullptr);
    if (!stream) {
        drmp3_uninit(&mp3);
        return fail(std::string("no audio stream: ") + SDL_GetError());
    }
    // BGM.audio.volume = Preferences.BGM.volume (0.5 by default).
    SDL_SetAudioStreamGain(stream, std::clamp(volume, 0.0f, 1.0f));
    if (!SDL_BindAudioStream(device, stream)) {
        SDL_DestroyAudioStream(stream);
        drmp3_uninit(&mp3);
        return fail(std::string("cannot bind stream: ") + SDL_GetError());
    }
    constexpr std::uint64_t chunk = 4096;
    std::vector<float> pcm(chunk * std::size_t(channels));
    const int frame_bytes = int(sizeof(float)) * channels;
    const int ahead = rate * frame_bytes; // keep about one second queued
    bool looped_empty = false;
    float gain = volume;
    while (!track.stop) {
        if (const float wanted = track.gain; wanted != gain) {
            gain = wanted;
            SDL_SetAudioStreamGain(stream, std::clamp(gain, 0.0f, 1.0f));
        }
        const int queued = SDL_GetAudioStreamQueued(stream);
        const std::uint64_t waiting = std::uint64_t(std::max(queued, 0) / frame_bytes);
        track.frame = cursor > waiting ? cursor - waiting : 0;
        if (queued >= ahead) {
            SDL_Delay(20);
            continue;
        }
        const auto read = drmp3_read_pcm_frames_f32(&mp3, chunk, pcm.data());
        if (read == 0) {
            // BGM.audio.loop = true: back to the start.
            if (looped_empty || !drmp3_seek_to_pcm_frame(&mp3, 0)) break; // nothing decodable
            looped_empty = true;
            cursor = 0;
            continue;
        }
        looped_empty = false;
        cursor += read;
        SDL_PutAudioStreamData(stream, pcm.data(), int(read) * frame_bytes);
    }
    SDL_DestroyAudioStream(stream);
    drmp3_uninit(&mp3);
    track.done = true;
}

} // namespace

Bgm::Bgm(std::uint32_t device, std::filesystem::path dir, float volume, Trace trace)
    : device_(device), dir_(std::move(dir)), volume_(volume), trace_(std::move(trace)) {}

Bgm::~Bgm() {
    // Every worker sees its stop flag within one SDL_Delay(20), destroys its
    // stream (which unbinds it from the device, so the music stops) and
    // returns; nothing is detached, so the process can exit right after.
    stop();
    for (auto& track : retiring_) {
        if (track->thread.joinable()) track->thread.join();
    }
    if (trace_ && !file_.empty()) trace_("bgm stopped, " + std::to_string(retiring_.size()) + " decoder threads joined");
}

void Bgm::enter_map(const std::string& map) {
    if (map == map_) return;
    map_ = map;
    // MapRenderer.js onMapComplete: BGM.play((mapInfo && mapInfo.mp3) || '01.mp3').
    const auto file = ro::map_bgm_file(table_, map);
    if (trace_) trace_("bgm map " + map + " -> " + (file.empty() ? "(none)" : file));
    play(file);
}

void Bgm::play(const std::string& file) {
    if (file.empty()) return;
    // Same file still playing: keep it (BGM.play).
    if (file == file_ && playing_) return;
    stop(); // keeps BGM.cache
    file_ = file;
    playing_ = true;
    if (dir_.empty()) {
        if (trace_) trace_("bgm " + file + " (no BGM folder)");
        return;
    }
    const auto path = dir_ / file;
    std::error_code error;
    if (!std::filesystem::is_regular_file(path, error)) {
        if (trace_) trace_("bgm " + file + " missing: " + path.generic_string());
        return;
    }
    // Load: resume where the cached file was when it is the same music.
    const std::uint64_t start = cache_file_ == file ? cache_frame_ : 0;
    if (trace_) {
        trace_("bgm play " + path.generic_string() + (start ? " from frame " + std::to_string(start) : "") +
               (device_ ? "" : " (no device)"));
    }
    if (!device_) return;
    track_ = std::make_unique<Track>();
    track_->file = file;
    track_->gain = volume_;
    track_->frame = start;
    track_->thread = std::thread(run, std::ref(*track_), path, device_, volume_, start, trace_);
}

void Bgm::stop() {
    if (playing_) {
        cache_file_ = file_;
        cache_frame_ = track_ ? std::uint64_t(track_->frame) : 0;
    }
    playing_ = false;
    if (!track_) return;
    track_->stop = true;
    retiring_.push_back(std::move(track_));
}

void Bgm::set_volume(float volume) {
    volume_ = volume;
    if (track_) track_->gain = volume;
}

void Bgm::update() {
    std::erase_if(retiring_, [](std::unique_ptr<Track>& track) {
        if (!track->done) return false;
        if (track->thread.joinable()) track->thread.join();
        return true;
    });
}

std::uint64_t Bgm::frame() const { return track_ ? std::uint64_t(track_->frame) : 0; }
