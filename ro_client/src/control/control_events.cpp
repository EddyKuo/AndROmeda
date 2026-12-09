#include "control/control_events.hpp"

#include <algorithm>
#include <chrono>

namespace client::control {

Json Event::to_json() const {
    Json out;
    out.set("seq", seq).set("ms", ms).set("frame", frame).set("type", type).set("data", data);
    return out;
}

namespace {
bool same(const Json& a, const Json& b) {
    if (a.is_number() && b.is_number()) return a.as_number() == b.as_number();
    if (a.is_string() && b.is_string()) return a.as_string() == b.as_string();
    if (a.is_bool() && b.is_bool()) return a.as_bool() == b.as_bool();
    return a.is_null() && b.is_null();
}
} // namespace

bool Filter::matches(const Event& event) const {
    if (!types.empty() && std::find(types.begin(), types.end(), event.type) == types.end()) return false;
    for (const auto& [key, wanted] : where) {
        if (!event.data.has(key) || !same(event.data[key], wanted)) return false;
    }
    return true;
}

Filter Filter::from_json(const Json& request) {
    Filter filter;
    if (request["type"].is_string()) filter.types.push_back(request["type"].as_string());
    for (const auto& type : request["types"].as_array()) {
        if (type.is_string()) filter.types.push_back(type.as_string());
    }
    filter.where = request["where"].as_object();
    return filter;
}

const char* WaitResult::name(Status status) {
    switch (status) {
    case Status::found: return "found";
    case Status::timeout: return "timeout";
    case Status::evicted: return "evicted";
    case Status::map_changed: return "map_changed";
    case Status::closed: return "closed";
    }
    return "?";
}

std::uint64_t EventLog::add(std::string type, Json data, double ms, std::uint64_t frame) {
    std::uint64_t seq = 0;
    {
        std::lock_guard lock(mutex_);
        seq = next_seq_++;
        events_.push_back({seq, ms, frame, std::move(type), std::move(data)});
        if (sink_.is_open()) sink_ << events_.back().to_json().dump() << '\n' << std::flush;
        while (events_.size() > capacity_) events_.pop_front(), ++dropped_;
    }
    changed_.notify_all();
    return seq;
}

std::uint64_t EventLog::last_seq() const {
    std::lock_guard lock(mutex_);
    return next_seq_ - 1;
}

std::uint64_t EventLog::dropped() const {
    std::lock_guard lock(mutex_);
    return dropped_;
}

std::vector<Event> EventLog::since(std::uint64_t cursor, const Filter& filter, std::size_t limit) const {
    std::lock_guard lock(mutex_);
    std::vector<Event> out;
    for (const auto& event : events_) {
        if (event.seq <= cursor || !filter.matches(event)) continue;
        out.push_back(event);
        if (out.size() >= limit) break;
    }
    return out;
}

WaitResult EventLog::wait(std::uint64_t cursor, const Filter& filter, double timeout_ms) {
    const auto deadline = std::chrono::steady_clock::now() + std::chrono::duration<double, std::milli>(std::max(0.0, timeout_ms));
    const bool wants_map = std::find(filter.types.begin(), filter.types.end(), "map") != filter.types.end();
    std::unique_lock lock(mutex_);
    WaitResult result;
    result.cursor = cursor;
    while (true) {
        // Events after the cursor were dropped before anyone looked at them.
        if (!events_.empty() && events_.front().seq > result.cursor + 1) {
            result.status = WaitResult::Status::evicted;
            result.cursor = events_.front().seq - 1;
            return result;
        }
        for (const auto& event : events_) {
            if (event.seq <= result.cursor) continue;
            result.cursor = event.seq;
            if (filter.matches(event)) {
                result.status = WaitResult::Status::found;
                result.event = event;
                return result;
            }
            if (event.type == "map" && !wants_map) {
                result.status = WaitResult::Status::map_changed;
                result.event = event;
                return result;
            }
        }
        if (closed_) {
            result.status = WaitResult::Status::closed;
            return result;
        }
        if (changed_.wait_until(lock, deadline) == std::cv_status::timeout) {
            // One last look: an event may have come with the timeout.
            for (const auto& event : events_) {
                if (event.seq > result.cursor && filter.matches(event)) {
                    result.status = WaitResult::Status::found;
                    result.event = event;
                    result.cursor = event.seq;
                    return result;
                }
            }
            result.status = WaitResult::Status::timeout;
            return result;
        }
    }
}

void EventLog::close() {
    {
        std::lock_guard lock(mutex_);
        closed_ = true;
    }
    changed_.notify_all();
}

bool EventLog::set_sink(const std::string& path) {
    std::lock_guard lock(mutex_);
    if (sink_.is_open()) sink_.close();
    if (path.empty()) return true;
    sink_.open(path, std::ios::app);
    return sink_.is_open();
}

} // namespace client::control
