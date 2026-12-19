#pragma once

#include <cstdint>

// final-polish: the server's clock (docs/9-archive/94-client-features/final-polish.md
// §4). roBrowserLegacy MapEngine.js onPong (ZC_NOTIFY_TIME) sets
// Session.serverTick = time + ping / 2; Renderer.js then moves it on with the
// frame time, and EntityWalk.js computeWalkStartTick uses it to start a walk
// that began on the server a little earlier (moveStartTime) part way along.
class ServerClock {
public:
    // CZ_REQUEST_TIME sent at this local time.
    void sent(double local_ms) { sent_ms_ = local_ms; }
    // ZC_NOTIFY_TIME received. The ping is the round trip since the last
    // request (roBrowser keeps the same idea, but its pongTime is always 0,
    // so its value is not a round trip; 推論: this is what it means to do).
    void pong(std::uint32_t server_time, double local_ms);
    [[nodiscard]] bool known() const { return known_; }
    // Session.serverTick at this local time (0 while unknown).
    [[nodiscard]] double now(double local_ms) const;
    [[nodiscard]] double ping() const { return ping_ms_; }

private:
    bool known_ = false;
    double sent_ms_ = -1, base_local_ = 0, base_server_ = 0, ping_ms_ = 0;
};

// EntityWalk.js computeWalkStartTick: how far into its walk a unit already
// is (milliseconds to skip). 0 when the clock is unknown, the start is not in
// the past, or the gap is more than four times the walk (clocks not lined
// up); otherwise the gap, at most max_ms.
[[nodiscard]] double walk_skip_ms(double server_now, std::uint32_t move_start_time, double path_ms, double max_ms);
