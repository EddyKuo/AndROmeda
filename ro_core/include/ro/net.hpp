#pragma once

// TCP side of the M1B flow: a packet connection plus the login and char
// server steps shared by ro_connect_test and ro_client. Packet layouts are in
// ro/protocol.hpp and docs/5-research/53-server/535-m1b-packets-20260219.md.

#include "ro/protocol.hpp"

#include <atomic>
#include <chrono>
#include <cstdint>
#include <filesystem>
#include <functional>
#include <memory>
#include <optional>
#include <stdexcept>
#include <string>
#include <vector>

namespace ro::net {

using Clock = std::chrono::steady_clock;

class NetError : public std::runtime_error {
public:
    using std::runtime_error::runtime_error;
};

// Starts Winsock for its lifetime (nothing elsewhere). Create one before any
// Connection.
class SocketLibrary {
public:
    SocketLibrary();
    ~SocketLibrary();
    SocketLibrary(const SocketLibrary&) = delete;
    SocketLibrary& operator=(const SocketLibrary&) = delete;
};

// Milliseconds of a steady clock, used as the client tick.
[[nodiscard]] std::uint32_t tick();

// Set from another thread to stop the connects, waits and sends of a
// connection (and of login / character selection running on a worker
// thread): they then throw NetError "...: cancelled" within about 100 ms
// (Connection::cancel_slice). review ro_core#9 / refactor-review P2: closing
// the window during a reconnect must not wait for the network.
using CancelFlag = std::shared_ptr<const std::atomic<bool>>;

class Connection {
public:
    // How long connect() may take, and how long a full send buffer may hold
    // one send(). Both are this project's choice (推論: rathena's own
    // receive deadlines in this file are 10 s too).
    static constexpr std::chrono::milliseconds connect_timeout{10000}, send_timeout{10000};
    // Waits are cut into slices this long so a set CancelFlag is seen.
    static constexpr int cancel_slice_ms = 100;

    // Connects without blocking past timeout or a set cancel; throws NetError.
    // The socket stays non-blocking afterwards (review ro_core#9).
    Connection(const std::string& host, std::uint16_t port, const protocol::PacketLengths& lengths, std::string name,
               CancelFlag cancel = {}, std::chrono::milliseconds timeout = connect_timeout);
    ~Connection();
    Connection(const Connection&) = delete;
    Connection& operator=(const Connection&) = delete;

    // Sends one packet in one call: CZ_ENTER must not share a segment with
    // another packet (rathena compares the whole receive buffer). Waits at
    // most send_timeout for room in the send buffer; never raises SIGPIPE.
    void send(const protocol::Bytes& packet);
    // The next packet, or nothing when the deadline passes.
    [[nodiscard]] std::optional<protocol::Bytes> receive(Clock::time_point deadline);
    // The next n raw bytes, or nothing when the deadline passes.
    [[nodiscard]] std::optional<protocol::Bytes> receive_raw(std::size_t n, Clock::time_point deadline);
    // The next packet already buffered or readable now; never blocks.
    [[nodiscard]] std::optional<protocol::Bytes> poll();

    [[nodiscard]] const std::string& name() const { return name_; }
    // Called with "-> 0x0064 (55)" / "<- 0x0ac4 (224)" for every packet when set.
    std::function<void(const std::string&)> trace;

private:
    // One address of getaddrinfo (an addrinfo*); false with why set on failure.
    bool connect_to(const void* address, Clock::time_point deadline, std::string& why);
    // Waits for events (read/write) until deadline; 0 when it passed.
    int wait(int events, Clock::time_point deadline);
    // Reads what has arrived; false when nothing came before the deadline.
    bool fill(Clock::time_point deadline);
    void check_cancel() const;
    void close();

    std::intptr_t socket_ = -1;
    protocol::PacketReader reader_;
    std::string name_;
    CancelFlag cancel_;
};

struct Account {
    std::string host = "127.0.0.1";
    std::uint16_t port = 6900;
    std::string user = "tester", password = "tester";
    std::string character; // name; empty selects the first one
    // Char-server PIN (4 digits) when rathena's pincode_enabled is on
    // (ro/pincode.hpp). new_pincode is used when the server wants a first PIN
    // (falls back to pincode) or a changed one (expired).
    std::string pincode, new_pincode;
    // Asked for a PIN the server wants and none was given (or the given one
    // was wrong); the argument says which. Return "" to give up.
    std::function<std::string(const std::string& what)> ask_pincode;
    // Same, with the HC_SECOND_PASSWD_LOGIN state and seed that asked, for an
    // on-screen keypad laid out from the seed (roBrowserLegacy
    // PincodeWindow.js setUserSeed). Used instead of ask_pincode when set.
    // When the PIN expired (state 3) and --pincode / --new-pincode are
    // missing, it is asked for the old PIN with state 1 and the new one with
    // state 4.
    std::function<std::string(const std::string& what, std::uint16_t state, std::uint32_t seed)> ask_pincode_keypad;
    // Every connection login(), CharSession::enter() and select_character()
    // make for this account uses it (see CancelFlag).
    CancelFlag cancel;
};

// Everything the map server needs, from the login and char servers.
struct Ticket {
    protocol::LoginAccepted login;
    protocol::CharServer char_server;
    std::vector<protocol::CharacterInfo> characters;
    protocol::CharacterInfo character; // the selected one
    protocol::ZoneServer zone;
    std::string pincode; // the PIN the char server accepted, if it asked for one
};

using Log = std::function<void(const std::string&)>;

// Logs in, lists the characters and selects one (packet document §2–3).
// Throws NetError with a readable reason. trace, when set, receives every packet.
[[nodiscard]] Ticket select_character(const Account& account, const protocol::PacketLengths& lengths,
                                      const Log& log = {}, const Log& trace = {});

// Connects to the zone server and sends CZ_ENTER. The caller waits for
// ZC_ACCEPT_ENTER and ZC_NPCACK_MAPMOVE, then sends CZ_NOTIFY_ACTORINIT.
[[nodiscard]] std::unique_ptr<Connection> connect_map(const Ticket& ticket, const protocol::PacketLengths& lengths,
                                                      CancelFlag cancel = {});

// rathena's SC_NOTIFY_BAN / refuse codes as text.
[[nodiscard]] std::string ban_text(std::uint8_t code);

// The packet length table generated from rathena for PACKETVER 20260219
// (protocol/packet_lengths_20260219.txt, tools/datagen/gen_packet_lengths.py;
// docs/2-dev/21-client/213-packet-table.md section 7). cmake --install puts it beside
// ro_client.exe.
inline constexpr const char* packet_length_file = "packet_lengths_20260219.txt";
// That file directly under, or under protocol/ of, the first base directory
// that has it, or an empty path.
[[nodiscard]] std::filesystem::path find_packet_lengths(const std::vector<std::filesystem::path>& bases);
// Reads a length table file and adds the built-in lengths on top. Throws.
[[nodiscard]] protocol::PacketLengths load_packet_lengths(const std::filesystem::path& table,
                                                          std::size_t* loaded = nullptr);

} // namespace ro::net
