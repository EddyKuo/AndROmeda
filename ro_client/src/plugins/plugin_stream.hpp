// plugins: snapshots, deltas, pages and event numbering for one connection (266 §5). Pure logic; everything
// is text ready to be put into a reply, so sizes are exact and records are compared once.
#pragma once

#include "game_api/game_port.hpp"

#include <cstdint>
#include <algorithm>
#include <deque>
#include <functional>
#include <map>
#include <memory>
#include <optional>
#include <string>
#include <vector>

namespace client::plugins {

using control::Json;

struct SectionText { // one section of 266 §13 as JSON text
    bool present = false, keyed = false;
    std::string value;                          // !keyed
    std::map<std::string, std::string> records; // keyed
    bool operator==(const SectionText&) const = default;
};
using SectionPtr = std::shared_ptr<const SectionText>;
SectionPtr section_text(const std::optional<game_api::Section>& section);

// One section of a reply.
struct Part {
    enum class Form { unchanged, value, records, delta } form = Form::unchanged;
    std::string name;
    std::uint64_t revision = 0, base_revision = 0;
    SectionPtr data;
    std::vector<std::string> keys; // records / delta: which records of data
    std::vector<std::string> removed;
};

// What the other side is known to have.
class Stream {
public:
    Stream(std::string id, std::vector<std::string> sections) : id_(std::move(id)), sections_(std::move(sections)) {}
    [[nodiscard]] const std::string& id() const { return id_; }
    [[nodiscard]] const std::vector<std::string>& sections() const { return sections_; }
    // The change from what it said it has (known, null: nothing) to now; now becomes the new base.
    Part update(const std::string& name, const SectionPtr& now, std::optional<std::uint64_t> known);

private:
    struct Base {
        std::uint64_t revision = 0;
        SectionPtr data;
    };
    std::string id_;
    std::vector<std::string> sections_;
    std::map<std::string, Base> bases_;
};

// "sections" objects of one or more replies, each at most budget bytes, the first at most first_budget.
// Nothing when a single record does not fit; too_large names it.
std::optional<std::vector<std::string>> paginate(const std::vector<Part>& parts, std::size_t first_budget, std::size_t budget, std::string& too_large);

// The events of one connection, numbered without holes after filtering (266 §5, §14).
class EventQueue {
public:
    struct Event {
        std::uint64_t seq = 0;
        std::string permission; // empty: none needed
        std::string text;       // the members after "seq"
        bool wake = false;      // answers a waiting poll at once
    };
    void push(std::string permission, std::string text, bool wake);
    [[nodiscard]] std::uint64_t last() const { return last_; }
    [[nodiscard]] std::uint64_t delivered() const { return delivered_; }
    [[nodiscard]] bool gap() const { return gap_; }
    // The plugin has everything up to seq. False: seq is outside of what is kept.
    bool acknowledge(std::uint64_t seq);
    void set_delivered(std::uint64_t seq) { delivered_ = std::max(delivered_, seq); }
    // A new stream: what was not delivered stays, without the ones no longer allowed, numbered on from the
    // last delivered one. Returns that number.
    std::uint64_t restart(const std::function<bool(const std::string&)>& allowed);
    [[nodiscard]] bool wake_after(std::uint64_t seq) const;
    // The events after seq as a JSON array of at most max_bytes (at least one event), and the last number in it.
    std::string text_after(std::uint64_t seq, std::size_t max_bytes, std::uint64_t& up_to) const;
    static constexpr std::size_t max_events = 2048;

private:
    std::deque<Event> events_;
    std::uint64_t last_ = 0, delivered_ = 0;
    bool gap_ = false;
};

std::string event_text(const std::string& type, const std::string& key, const Json& data, double at_ms);

} // namespace client::plugins
