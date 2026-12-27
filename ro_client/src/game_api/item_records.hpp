// game_api: one record of the bag, cart and storage sections (266 §13). Pure logic.
#pragma once

#include "game_api/agent_catalog.hpp"
#include "game_api/game_port.hpp"

#include "ro/protocol.hpp"

#include <cstdint>
#include <map>
#include <string>

namespace client::game_api {

// name: as the client shows it, or empty. ready_at: when it can be used again, 0 now, null not known.
[[nodiscard]] Json item_record(const ro::protocol::InventoryItem& item, const std::string& name, const ItemFacts* facts,
                               Json ready_at);

// The records of one list as they were last built, ready_at 0: between two polls hardly any item changes, and
// building a thousand records costs more than looking whether they are still right.
class ItemRecordCache {
public:
    // Before and after going through the whole list: records of slots not asked for are dropped.
    void begin() { next_.clear(); }
    void end() { records_ = std::move(next_), next_ = {}; }
    [[nodiscard]] Json record(const ro::protocol::InventoryItem& item, const std::string& name, const ItemFacts* facts);

private:
    struct Entry {
        std::string fingerprint;
        std::uint32_t wear_state = 0, location = 0;
        std::uint16_t amount = 0;
        bool favorite = false;
        Json record;
    };
    std::map<std::uint16_t, Entry> records_, next_;
};

} // namespace client::game_api
