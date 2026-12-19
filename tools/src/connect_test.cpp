// Headless M1B connection test: logs in to rathena, lists the characters,
// selects one, enters the map server and stays connected for a while,
// optionally reconnecting from scratch. Packet layouts:
// docs/5-research/53-server/535-m1b-packets-20260219.md.

#include "connect_timing.hpp"
#include "utf8_args.hpp"
#include "ro/net.hpp"
#include "ro/protocol.hpp"

#include <algorithm>
#include <chrono>
#include <filesystem>
#include <iostream>
#include <map>
#include <stdexcept>
#include <string>
#include <thread>
#include <vector>

namespace {

using namespace ro::protocol;
using ro::net::Clock;
using ro::net::NetError;

struct Options {
    ro::net::Account account;
    std::string lengths_file;
    int stay_seconds = 15;
    int reconnects = 0;
    int reconnect_wait_seconds = 15;
    bool verbose = false;
};

void usage() {
    std::cerr << "usage: ro_connect_test [--host 127.0.0.1] [--port 6900] [--user tester] [--password tester]\n"
                 "                       [--char NAME] [--stay SECONDS] [--reconnect N] [--reconnect-wait SECONDS]\n"
                 "                       [--packet-lengths FILE] [--verbose]\n"
                 "Logs in to a rathena built with PACKETVER 20260219, selects a character, enters the map\n"
                 "server and stays connected. The packet lengths come from packet_lengths_20260219.txt\n"
                 "(beside the program or under protocol/); --packet-lengths takes another file in that\n"
                 "format, roBrowserLegacy's packets*_len_*.js or a Hercules packets*_len_*.h.\n"
                 "Exit code 0 when every session reached the map.\n";
}

std::string hex(std::uint16_t id) {
    char text[8];
    std::snprintf(text, sizeof text, "0x%04x", id);
    return text;
}

Clock::time_point in(int seconds) { return Clock::now() + std::chrono::seconds(seconds); }

struct SessionResult {
    std::string map;
    std::uint16_t x = 0, y = 0;
    std::map<std::uint16_t, int> map_packets;
};

SessionResult run_session(const Options& options, const PacketLengths& lengths) {
    const ro::net::Log print = [](const std::string& line) { std::cout << line << "\n"; };
    const ro::net::Log trace = options.verbose ? print : ro::net::Log{};
    const auto ticket = ro::net::select_character(options.account, lengths, print, trace);

    // 3. Map server.
    const auto map = ro::net::connect_map(ticket, lengths);
    auto& connection = *map;
    connection.trace = trace;
    SessionResult result;
    // 10 s for ZC_ACCEPT_ENTER, then --stay seconds counted from the accept.
    ro_tools::MapWaitState<Clock::time_point> state;
    state.accept_deadline = in(10);
    state.stay_until = state.accept_deadline;
    bool& accepted = state.accepted;
    bool& initialized = state.initialized;
    while (!accepted || Clock::now() < state.stay_until) {
        if (initialized && Clock::now() >= state.next_tick) {
            connection.send(encode_request_time(ro::net::tick()));
            state.next_tick = Clock::now() + std::chrono::seconds(10);
        }
        const auto packet = connection.receive(ro_tools::map_receive_deadline(state));
        if (!packet) {
            if (!accepted) throw NetError("map: no answer to CZ_ENTER");
            continue;
        }
        const auto id = packet_id(*packet);
        ++result.map_packets[id];
        switch (id) {
        case zc_aid: std::cout << "map: server knows account " << decode_account_id(*packet) << "\n"; break;
        case zc_accept_enter: {
            const auto entered = decode_map_accepted(*packet);
            result.x = entered.x;
            result.y = entered.y;
            if (!accepted) state.stay_until = in(options.stay_seconds);
            accepted = true;
            std::cout << "map: accepted at (" << entered.x << ", " << entered.y << ") facing " << int(entered.direction)
                      << "\n";
            break;
        }
        case zc_npcack_mapmove: {
            const auto moved = decode_map_move(*packet);
            result.map = moved.map;
            result.x = moved.x;
            result.y = moved.y;
            std::cout << "map: on " << moved.map << " (" << moved.x << ", " << moved.y << ")\n";
            if (!initialized) {
                // The client has "loaded the map": rathena now places the
                // character and sends the full state.
                connection.send(encode_actor_init());
                initialized = true;
                state.next_tick = Clock::now(); // first CZ_REQUEST_TIME right away
            }
            break;
        }
        case zc_notify_time:
            if (options.verbose) std::cout << "map: server time " << decode_server_time(*packet) << "\n";
            break;
        case zc_refuse_enter:
            throw NetError("map: refused, error " + std::to_string(decode_result_byte(*packet)));
        case sc_notify_ban: throw NetError("map: " + ro::net::ban_text(decode_result_byte(*packet)));
        default: break;
        }
    }
    if (!accepted) throw NetError("map: never accepted");
    if (!initialized) {
        // ZC_NPCACK_MAPMOVE is skipped when changing map servers; the map
        // name from the char server still applies.
        result.map = ticket.zone.map;
    }
    int total = 0;
    for (const auto& [id, count] : result.map_packets) total += count;
    std::cout << "map: stayed " << options.stay_seconds << " s, received " << total << " packets of "
              << result.map_packets.size() << " kinds:";
    for (const auto& [id, count] : result.map_packets) std::cout << ' ' << hex(id) << "x" << count;
    std::cout << "\n";
    return result;
}

int to_int(const std::string& option, const std::string& text, int min, int max) {
    if (const auto value = ro_tools::parse_int(text, min, max)) return *value;
    throw std::invalid_argument(option + " needs a whole number from " + std::to_string(min) + " to " +
                                std::to_string(max) + ", got '" + text + "'");
}

// Upper bounds keep in(seconds) and the session count far from overflow
// (inference: a day is longer than any test run).
constexpr int max_seconds = 86400;
constexpr int max_reconnects = 10000;

} // namespace

int main(int argc, char** argv) try {
    Options options;
    // UTF-8 on Windows too: --char names and table paths are Chinese/Korean.
    const auto args = ro_tools::utf8_arguments(argc, argv);
    const int count = int(args.size());
    for (int i = 1; i < count; ++i) {
        const std::string arg = args[std::size_t(i)];
        const auto value = [&]() -> std::string {
            if (i + 1 >= count) throw std::invalid_argument("missing value for " + arg);
            return args[std::size_t(++i)];
        };
        if (arg == "--host") options.account.host = value();
        else if (arg == "--port") options.account.port = std::uint16_t(to_int(arg, value(), 1, 65535));
        else if (arg == "--user") options.account.user = value();
        else if (arg == "--password") options.account.password = value();
        else if (arg == "--char") options.account.character = value();
        else if (arg == "--stay") options.stay_seconds = to_int(arg, value(), 0, max_seconds);
        else if (arg == "--reconnect") options.reconnects = to_int(arg, value(), 0, max_reconnects);
        else if (arg == "--reconnect-wait") options.reconnect_wait_seconds = to_int(arg, value(), 0, max_seconds);
        else if (arg == "--packet-lengths") options.lengths_file = value();
        else if (arg == "--verbose") options.verbose = true;
        else if (arg == "--help" || arg == "-h") {
            usage();
            return 0;
        } else {
            usage();
            return 2;
        }
    }
    // Beside the program, up to three parents and the working directory.
    std::vector<std::filesystem::path> bases;
    std::error_code error;
    auto dir = std::filesystem::absolute(ro_tools::utf8_path(args.empty() ? std::string{} : args[0]), error)
                   .parent_path();
    for (int i = 0; i < 4 && !dir.empty(); ++i) {
        bases.push_back(dir);
        if (dir.parent_path() == dir) break;
        dir = dir.parent_path();
    }
    bases.push_back(std::filesystem::current_path());
    const auto table = options.lengths_file.empty() ? ro::net::find_packet_lengths(bases)
                                                    : ro_tools::utf8_path(options.lengths_file);
    if (table.empty()) {
        std::cerr << "No packet length table: put " << ro::net::packet_length_file
                  << " beside the program or pass --packet-lengths FILE\n";
        return 2;
    }
    std::size_t loaded = 0;
    const auto lengths = ro::net::load_packet_lengths(table, &loaded);
    std::cout << "packet lengths: " << loaded << " from " << table.string() << "\n";

    ro::net::SocketLibrary sockets;
    int failures = 0;
    for (int round = 0; round <= options.reconnects; ++round) {
        if (round > 0) {
            // A fresh login each time: rathena's login and char auth nodes
            // are single use. Waiting avoids prevent_logout (10 s) and the
            // DDoS limit (packet document §5).
            std::cout << "\nwaiting " << options.reconnect_wait_seconds << " s before reconnecting\n";
            std::this_thread::sleep_for(std::chrono::seconds(options.reconnect_wait_seconds));
        }
        std::cout << "=== session " << round + 1 << " ===\n";
        try {
            const auto result = run_session(options, lengths);
            std::cout << "OK: in " << result.map << " at (" << result.x << ", " << result.y << ")\n";
        } catch (const std::exception& error) {
            std::cout << "FAILED: " << error.what() << "\n";
            ++failures;
        }
    }
    std::cout << "\n" << options.reconnects + 1 - failures << " of " << options.reconnects + 1 << " session(s) reached the map\n";
    return failures == 0 ? 0 : 1;
} catch (const std::exception& error) {
    std::cerr << "ro_connect_test: " << error.what() << '\n';
    return 1;
}
