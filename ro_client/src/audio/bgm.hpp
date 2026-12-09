#pragma once

#include <cstdint>
#include <filesystem>
#include <functional>
#include <map>
#include <memory>
#include <string>
#include <vector>

// Background music (roBrowserLegacy src/Audio/BGM.js): BGM/NN.mp3 from the
// installed client's folder, picked per map from data/mp3nametable.txt
// (src/Renderer/MapRenderer.js onMapComplete) and looped. MP3 is decoded by
// dr_mp3 on a worker thread that keeps about a second queued on an SDL audio
// stream bound to the sound effects' device (audio.hpp), so switching maps
// does not wait for decoding.
class Bgm {
public:
    using Trace = std::function<void(const std::string& line)>;

    // device: an open SDL playback device, or 0 to only trace what would play.
    // dir: the folder holding NN.mp3 (empty: no music). volume 0..1.
    Bgm(std::uint32_t device, std::filesystem::path dir, float volume, Trace trace);
    ~Bgm();
    Bgm(const Bgm&) = delete;
    Bgm& operator=(const Bgm&) = delete;

    // The map table (ro::parse_mp3_name_table).
    void set_table(std::map<std::string, std::string> table) { table_ = std::move(table); }
    // Plays the map's music when the map name changed since the last call.
    void enter_map(const std::string& map);
    // BGM.play: starts file (a name like "08.mp3") unless it is already playing.
    void play(const std::string& file);
    // BGM.stop.
    void stop();
    // BGM.volume 0..1: applies to the music playing now and the next ones.
    void set_volume(float volume);
    // Joins worker threads that have finished. Call once a frame.
    void update();

    [[nodiscard]] const std::string& file() const { return file_; }
    // PCM frame of the current file being heard (0 when nothing plays).
    [[nodiscard]] std::uint64_t frame() const;

    struct Track; // one file on its worker thread (bgm.cpp)

private:
    std::uint32_t device_;
    std::filesystem::path dir_;
    float volume_;
    Trace trace_;
    std::map<std::string, std::string> table_;
    std::string map_, file_;
    bool playing_ = false; // BGM.audio not paused (also without a device)
    // BGM.cache: the file that was playing and where it was, in PCM frames,
    // so going back to the same music resumes it.
    std::string cache_file_;
    std::uint64_t cache_frame_ = 0;
    std::unique_ptr<Track> track_;
    std::vector<std::unique_ptr<Track>> retiring_;
};
