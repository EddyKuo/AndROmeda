// Packet ID -> handler table (refactor stage B, docs/9-archive/94-client-features/refactor.md §10).
//
// Each feature group registers its handlers once (Online::dispatcher() in
// online_dispatch.cpp). An ID registered twice keeps the first handler and the
// second registration is recorded in conflicts(), so a duplicate shows up at
// startup and in the ro_packet_dispatch ctest instead of silently replacing a
// handler. Handlers are plain function pointers (captureless lambdas), so the
// table can be built without a connection.
#pragma once

#include <cstdint>
#include <cstdio>
#include <string>
#include <string_view>
#include <unordered_map>
#include <vector>

namespace client {

template <typename... Args>
class PacketDispatcher {
public:
    using Handler = void (*)(Args...);

    struct Entry {
        std::uint16_t id = 0;
        Handler handler = nullptr;
        std::string name;  // the constant used in the source (zc_notify_act, 0x0229, ...)
        std::string where; // file that registered it
    };

    // false (and a line in conflicts()) when the ID already has a handler.
    bool add(std::uint16_t id, Handler handler, std::string_view name, std::string_view where) {
        if (const auto found = index_.find(id); found != index_.end()) {
            const auto& first = entries_[found->second];
            conflicts_.push_back(hex(id) + " " + std::string(name) + " (" + std::string(where) +
                                 ") is already handled by " + first.name + " (" + first.where + ")");
            return false;
        }
        index_.emplace(id, entries_.size());
        entries_.push_back({id, handler, std::string(name), std::string(where)});
        return true;
    }

    [[nodiscard]] const Entry* find(std::uint16_t id) const {
        const auto found = index_.find(id);
        return found == index_.end() ? nullptr : &entries_[found->second];
    }

    // Calls the handler of `id`; false when there is none.
    bool dispatch(std::uint16_t id, Args... args) const {
        const auto* entry = find(id);
        if (!entry) return false;
        entry->handler(args...);
        return true;
    }

    [[nodiscard]] const std::vector<Entry>& entries() const { return entries_; } // registration order
    [[nodiscard]] const std::vector<std::string>& conflicts() const { return conflicts_; }

    static std::string hex(std::uint16_t id) {
        char text[8];
        std::snprintf(text, sizeof text, "0x%04x", unsigned(id));
        return text;
    }

private:
    std::vector<Entry> entries_;
    std::unordered_map<std::uint16_t, std::size_t> index_;
    std::vector<std::string> conflicts_;
};

} // namespace client
