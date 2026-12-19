#pragma once

// Pure helpers of ro_connect_test, kept apart so tools/tests can check them
// without a server.

#include <algorithm>
#include <charconv>
#include <optional>
#include <string_view>

namespace ro_tools {

// Where the map loop of ro_connect_test is.
template <class TimePoint> struct MapWaitState {
    bool accepted = false;     // ZC_ACCEPT_ENTER seen
    bool initialized = false;  // ZC_NPCACK_MAPMOVE seen, CZ_NOTIFY_ACTORINIT sent
    TimePoint accept_deadline; // fixed when CZ_ENTER is sent; other packets do not extend it
    TimePoint stay_until;      // set when the map server accepts
    TimePoint next_tick;       // next CZ_REQUEST_TIME; only used once initialized
};

// Deadline for the next Connection::receive. The time ping only bounds the
// wait once it is being sent: before ZC_NPCACK_MAPMOVE a stale next_tick
// would make receive() return at once without reading and spin the loop.
template <class TimePoint> TimePoint map_receive_deadline(const MapWaitState<TimePoint>& state) {
    if (!state.accepted) return state.accept_deadline;
    if (!state.initialized) return state.stay_until;
    return std::min(state.stay_until, state.next_tick);
}

// Whole-string decimal integer in [min, max]; std::stoi would accept "15s"
// and overflow silently when cast to a narrower type.
inline std::optional<int> parse_int(std::string_view text, int min, int max) {
    int value = 0;
    const auto* end = text.data() + text.size();
    const auto [ptr, error] = std::from_chars(text.data(), end, value);
    if (text.empty() || error != std::errc{} || ptr != end || value < min || value > max) return std::nullopt;
    return value;
}

} // namespace ro_tools
