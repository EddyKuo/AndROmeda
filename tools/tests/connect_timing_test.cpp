// tools/src/connect_timing.hpp: the receive deadline of ro_connect_test's map
// loop and its strict integer options.

#include "connect_timing.hpp"

#include <chrono>
#include <climits>
#include <iostream>
#include <stdexcept>

namespace {

void require(bool passed, const char* message) {
    if (!passed) throw std::runtime_error(message);
}

using Clock = std::chrono::steady_clock;
using std::chrono::seconds;

void deadline() {
    const auto now = Clock::now();
    ro_tools::MapWaitState<Clock::time_point> state;
    state.accept_deadline = now + seconds(10);
    state.stay_until = now + seconds(15);
    state.next_tick = now - seconds(5); // stale: never moved before ZC_NPCACK_MAPMOVE

    require(ro_tools::map_receive_deadline(state) == now + seconds(10), "waits for the accept until its deadline");
    state.accepted = true;
    // The old loop waited until min(stay_until, next_tick), already past:
    // receive() returned without reading and the loop spun at 100% CPU.
    require(ro_tools::map_receive_deadline(state) == now + seconds(15),
            "accepted but not initialized ignores the stale tick");
    state.initialized = true;
    require(ro_tools::map_receive_deadline(state) == now - seconds(5), "once initialized the tick is due");
    state.next_tick = now + seconds(10);
    require(ro_tools::map_receive_deadline(state) == now + seconds(10), "next tick before the stay ends");
    state.next_tick = now + seconds(20);
    require(ro_tools::map_receive_deadline(state) == now + seconds(15), "stay ends before the next tick");
}

void integers() {
    require(ro_tools::parse_int("6900", 1, 65535) == 6900, "plain number");
    require(ro_tools::parse_int("0", 0, 10) == 0, "zero inside the range");
    require(!ro_tools::parse_int("", 0, 10), "empty");
    require(!ro_tools::parse_int("15s", 0, 100), "trailing text");
    require(!ro_tools::parse_int(" 15", 0, 100), "leading space");
    require(!ro_tools::parse_int("-1", 0, 100), "below the range");
    require(!ro_tools::parse_int("0", 1, 65535), "port 0");
    require(!ro_tools::parse_int("70000", 1, 65535), "port above 65535 (used to wrap in uint16_t)");
    require(!ro_tools::parse_int("99999999999", 0, INT_MAX), "overflow");
}

} // namespace

int main() try {
    deadline();
    integers();
    std::cout << "connect_timing tests passed\n";
    return 0;
} catch (const std::exception& error) {
    std::cerr << "FAILED: " << error.what() << '\n';
    return 1;
}
