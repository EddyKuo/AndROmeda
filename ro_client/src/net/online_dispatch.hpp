// Packet dispatch checks (refactor stage B): the module length table additions
// in one place, their cross-module overlaps, and `ro_client --list-handlers`.
#pragma once

#include "ro/protocol.hpp"

#include <cstdint>
#include <iosfwd>
#include <string>
#include <utility>
#include <vector>

namespace client {

// The feature modules' add_lengths(), in the order client_run.cpp applied them
// before stage B (WindowData first, SocialData last: a later one wins).
void add_module_lengths(ro::protocol::PacketLengths& lengths);

// An ID that more than one source sets (ro_core add_known_lengths() or a
// module's add_lengths()); `setters` in application order.
struct LengthOverlap {
    std::uint16_t id = 0;
    std::vector<std::pair<std::string, int>> setters;
    bool differs = false; // not all the same length: the last one wins
};
[[nodiscard]] std::vector<LengthOverlap> length_overlaps();

// Lines for overlaps whose lengths differ (empty when there are none).
void report_length_conflicts(std::ostream& out);

// ro_client --list-handlers [--check FILE]: prints the packet ID -> handler
// table and the length overlaps; with --check, returns 1 when a handler listed
// in FILE is missing, an ID is registered twice, or lengths differ for an ID
// FILE does not allow. --table LENGTHS also compares every built-in length with
// that table file and fails on a difference FILE does not allow ("table ID").
int list_handlers(int argc, char** argv);

} // namespace client
