// control: the bounded event record the control socket waits on (docs/2-dev/21-client/215-mcp-checklist.md
// MCP-03). Every event has a sequence number, the time and frame it was
// recorded and a type; wait() looks after a cursor taken before the input
// was sent, so a fast answer is not missed (the same order as rustnarok-client
// src/control.rs wait: set the mark, then act).
//
// Thread safety: add() runs on the game thread, wait() / since() on the
// control socket's thread; one mutex guards the ring.
#pragma once

#include "control/control_json.hpp"

#include <condition_variable>
#include <cstdint>
#include <deque>
#include <fstream>
#include <functional>
#include <mutex>
#include <optional>
#include <string>
#include <vector>

namespace client::control {

struct Event {
    std::uint64_t seq = 0;
    double ms = 0;      // SDL_GetTicks() when recorded
    std::uint64_t frame = 0;
    std::string type;   // "skill_use", "skill_result", "effect", "sound", "map", ...
    Json data;          // fields of the type (an object)
    [[nodiscard]] Json to_json() const;
};

// What wait() matches: a type (empty: any) and members of data that must be
// equal (numbers compare as numbers, strings as strings).
struct Filter {
    std::vector<std::string> types;
    Json::Object where;
    [[nodiscard]] bool matches(const Event& event) const;
    static Filter from_json(const Json& request); // {"types": [...] | "type": "...", "where": {...}}
};

struct WaitResult {
    enum class Status { found, timeout, evicted, map_changed, closed } status = Status::timeout;
    std::optional<Event> event;
    std::uint64_t cursor = 0; // the last sequence number looked at
    [[nodiscard]] static const char* name(Status status);
};

class EventLog {
public:
    explicit EventLog(std::size_t capacity = 4096) : capacity_(capacity ? capacity : 1) {}

    // Records an event; returns its sequence number. `frame` is the game frame.
    std::uint64_t add(std::string type, Json data, double ms, std::uint64_t frame);
    // The last sequence number given (0 before the first event): a cursor.
    [[nodiscard]] std::uint64_t last_seq() const;
    // Events after `cursor` that match, oldest first, at most `limit`.
    [[nodiscard]] std::vector<Event> since(std::uint64_t cursor, const Filter& filter, std::size_t limit = 200) const;
    // Blocks until an event after `cursor` matches, the time runs out, the
    // events after the cursor were dropped (the ring overflowed), the map
    // changed (a "map" event, unless the filter asks for "map") or close().
    WaitResult wait(std::uint64_t cursor, const Filter& filter, double timeout_ms);
    // Wakes every wait() with closed (the client is quitting).
    void close();
    // Also append every event as one JSON line to this file (--event-log,
    // the skill sweep's events.jsonl; docs/2-dev/21-client/215-mcp-checklist.md MCP-07). Empty: none.
    bool set_sink(const std::string& path);
    [[nodiscard]] std::size_t capacity() const { return capacity_; }
    [[nodiscard]] std::uint64_t dropped() const;

private:
    mutable std::mutex mutex_;
    std::condition_variable changed_;
    std::deque<Event> events_;
    std::size_t capacity_;
    std::uint64_t next_seq_ = 1, dropped_ = 0;
    bool closed_ = false;
    std::ofstream sink_;
};

} // namespace client::control
