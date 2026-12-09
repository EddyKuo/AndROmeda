// Manual check of the background music (not run by CTest: it needs a sound
// device, the GRFs and the installed client's BGM folder).
//   ro_bgm_probe DATA.GRF BGM_DIR MAP[:SECONDS] ...
// Enters each map in turn with ro_client's Bgm, traces what it plays and how
// far playback got, so the map table lookup, the decoding thread, the map
// change and the "same music keeps playing" rule can be seen without a window.

#include "audio/bgm.hpp"

#include "ro/grf.hpp"
#include "ro/mp3_table.hpp"

#include <SDL3/SDL.h>
#include <SDL3/SDL_main.h>

#include <iostream>
#include <string>

int main(int argc, char** argv) {
    if (argc < 4) {
        std::cerr << "usage: ro_bgm_probe DATA.GRF BGM_DIR MAP[:SECONDS] ...\n";
        return 2;
    }
    ro::Vfs files;
    files.mount(ro::GrfArchive(argv[1]));
    const auto bytes = files.read("data/mp3nametable.txt");
    if (!bytes) {
        std::cerr << "no data/mp3nametable.txt in " << argv[1] << '\n';
        return 1;
    }
    if (!SDL_InitSubSystem(SDL_INIT_AUDIO)) {
        std::cerr << "SDL audio: " << SDL_GetError() << '\n';
        return 1;
    }
    const SDL_AudioDeviceID device = SDL_OpenAudioDevice(SDL_AUDIO_DEVICE_DEFAULT_PLAYBACK, nullptr);
    std::cout << "device " << (device ? "open" : "none") << '\n';
    {
        Bgm bgm(device, argv[2], 0.5f, [](const std::string& line) { std::cout << (line + '\n') << std::flush; });
        auto table = ro::parse_mp3_name_table(*bytes);
        std::cout << table.size() << " maps in the table\n";
        bgm.set_table(std::move(table));
        for (int i = 3; i < argc; ++i) {
            std::string map = argv[i];
            double seconds = 2;
            if (const auto colon = map.find(':'); colon != std::string::npos) {
                seconds = std::stod(map.substr(colon + 1));
                map.resize(colon);
            }
            const auto before = SDL_GetTicks();
            bgm.enter_map(map);
            const auto took = SDL_GetTicks() - before;
            std::cout << "enter " << map << " took " << took << " ms\n";
            for (double waited = 0; waited < seconds; waited += 0.1) {
                bgm.update();
                SDL_Delay(100);
            }
            std::cout << "after " << seconds << " s: " << bgm.file() << " at frame " << bgm.frame() << '\n';
        }
    }
    if (device) SDL_CloseAudioDevice(device);
    SDL_QuitSubSystem(SDL_INIT_AUDIO);
    return 0;
}
