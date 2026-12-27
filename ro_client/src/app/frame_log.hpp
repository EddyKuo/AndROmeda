#pragma once

#include "game_api/host_api.hpp"

#include <SDL3/SDL_stdinc.h>

#include <cstddef>
#include <fstream>
#include <string>

namespace client {

// --frame-log FILE: one CSV row per frame, for the numbers of 266 §12 (ro_agent/tests/manual/measure.py makes the
// percentiles). frame_ms runs from the start of the frame before to the start of this one, so it holds the wait for
// the screen; work_ms ends before the buffer swap and does not. plugins_ms is the plugin host's part of work_ms.
class FrameLog {
public:
    bool open(const std::string& file);
    [[nodiscard]] bool on() const { return out_.is_open(); }

    void begin();
    void plugins_begin();
    void plugins_end();
    void end(std::size_t monsters, const game_api::SnapshotCost& total); // total: since the start of the program

private:
    std::ofstream out_;
    Uint64 first_ = 0, before_ = 0, begun_ = 0, plugins_from_ = 0, plugins_ns_ = 0;
    game_api::SnapshotCost told_;
};

} // namespace client
