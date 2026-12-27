// plugins: the loopback NDJSON server plugins connect to (266 §1, §6). It knows lines, sizes, queues and
// which requests must never wait; permissions, tokens and answers belong to the host core. One thread
// serves every connection with select(), so neither a slow reader nor a half-sent line can hold up the game.
//
// control::Server (the MCP socket) stays as it is: one connection, and it blocks in wait_event.
#pragma once

#include "control/control_json.hpp"

#include <cstdint>
#include <memory>
#include <string>
#include <vector>

namespace client::plugins {

using ConnId = std::uint64_t;

class Transport {
public:
    struct Request {
        ConnId conn = 0;
        std::uint64_t id = 0; // rising within a connection
        std::string cmd;
        control::Json body;   // the whole object
        double age_ms = 0;    // since its last byte arrived
    };
    struct Closed {
        ConnId conn = 0;
        std::string why;
    };
    virtual ~Transport() = default;
    virtual bool start(std::string& error) = 0; // again: no effect
    virtual void stop() = 0;
    [[nodiscard]] virtual std::uint16_t port() const = 0;
    virtual std::vector<Request> take() = 0;
    virtual std::vector<Closed> take_closed() = 0;
    virtual void accept(ConnId conn) = 0; // plugin.hello was right; without it the connection ends after 5 s
    // One line without LF. sensitive: game data that must not leave after a permission was taken away.
    virtual void reply(ConnId conn, std::uint64_t id, std::string line, bool sensitive) = 0;
    virtual void notify(ConnId conn, std::string line) = 0; // a line that answers nothing (plugin.shutdown)
    // Sensitive replies not yet begun become this error.
    virtual void withdraw(ConnId conn, const std::string& code, const std::string& message) = 0;
    virtual void close(ConnId conn) = 0; // after what is queued was sent, at most 1 s
};

struct TransportLimits {
    std::size_t request_bytes = 65536;
    std::size_t max_connections = 16, max_strangers = 8; // strangers: no accepted hello yet
    // Requests received and not answered. control.heartbeat, control.release and action.cancel have their
    // own allowance, so a full queue cannot keep a plugin from stopping.
    std::size_t max_open = 16, max_open_priority = 64;
    std::size_t out_pause = 2 * 1048576, out_max = 16 * 1048576; // stop reading, give up
    double hello_ms = 5000, stall_ms = 5000;
};

std::shared_ptr<Transport> make_ipc_server(TransportLimits limits = {});

// {"id":..,"ok":false,"error":{...}} without LF. retry_ms < 0: left out.
std::string error_line(std::uint64_t id, const std::string& code, const std::string& message, int retry_ms = -1);
bool is_priority(const std::string& cmd);
void secure_zero(void* data, std::size_t size);
std::string random_token(); // 32 random bytes as hex

} // namespace client::plugins
