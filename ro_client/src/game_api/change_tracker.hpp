// game_api: events that no single packet tells, made by comparing two moments (266 §14), and the running
// numbers of the dialog and shop sections (266 §13). Pure logic.
#pragma once

#include "game_api/game_port.hpp"

#include <cstdint>
#include <map>
#include <optional>
#include <string>
#include <vector>

namespace client::game_api {

class ChangeTracker {
public:
    struct Character { // nothing: not known yet
        std::optional<std::int64_t> base_level, base_exp, base_next, job_level, job_exp, job_next, zeny;
    };
    // ExpGained {base, job}, LevelUp {kind, level}, ZenyChanged {delta}. The first call only remembers.
    [[nodiscard]] std::vector<GameEvent> character(const Character& now);
    // BagChanged {itemId, delta}. bag: item ID -> amount, all slots together. Do not call it while the
    // server is still sending the list.
    [[nodiscard]] std::vector<GameEvent> bag(std::map<std::uint32_t, std::int64_t> now);
    // Disconnected / Reconnected {reason}, null when there is none.
    [[nodiscard]] std::vector<GameEvent> link(bool connected, const std::string& reason);
    [[nodiscard]] bool has_bag() const { return bag_.has_value(); }
    void forget(); // another character: the next values are a new start

private:
    std::optional<Character> last_;
    std::optional<std::map<std::uint32_t, std::int64_t>> bag_;
    std::optional<bool> connected_;
};

// The step goes up by one each time what the dialog shows changes, so an answer for an older page is
// refused (StaleStep). It never goes back, also not for another NPC.
class DialogTracker {
public:
    struct View {
        bool open = false;
        std::uint32_t npc = 0;
        std::uint32_t prompts = 0; // NpcWindow::prompts(): tells two equal pages apart
        std::string kind, text;
        std::vector<std::string> options;
        bool operator==(const View&) const = default;
    };
    enum class Change { none, content, opened, closed };
    Change observe(View now);
    [[nodiscard]] std::uint64_t step() const { return step_; }
    [[nodiscard]] const View& view() const { return view_; }

private:
    View view_;
    std::uint64_t step_ = 0;
};

// The key names one opening of a shop; the revision goes up when its lists or prices change.
class ShopTracker {
public:
    struct Row {
        std::uint32_t item_id = 0;
        std::uint16_t index = 0;
        std::int64_t price = 0;
        int amount = 0; // selling: how many we have; buying: the stock, where it is told
        // Only of a market or a barter shop.
        std::uint32_t weight = 0;
        bool stocked = false;
        // Only of a barter shop.
        struct Cost {
            std::uint32_t item_id = 0;
            std::int64_t amount = 0;
            int refine = 0;
            bool operator==(const Cost&) const = default;
        };
        std::uint32_t number = 0; // the server's for this row
        int refine = 0;
        std::vector<Cost> cost;
        bool operator==(const Row&) const = default;
    };
    struct View {
        bool open = false;
        std::uint32_t npc = 0;
        std::string mode; // choose, buy, sell, barter
        std::vector<Row> rows;
        bool operator==(const View&) const = default;
    };
    void observe(View now);
    [[nodiscard]] std::string key() const; // empty when closed
    [[nodiscard]] std::uint64_t revision() const { return revision_; }
    [[nodiscard]] const View& view() const { return view_; }

private:
    View view_;
    std::uint64_t opened_ = 0, revision_ = 0;
};

} // namespace client::game_api
