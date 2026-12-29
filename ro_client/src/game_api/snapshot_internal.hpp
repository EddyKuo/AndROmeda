// game_api: what the snapshot_*.cpp files share (snapshot_reader.hpp). Not for other files: it needs the
// whole client.
#pragma once

#include "game_api/snapshot_reader.hpp"

#include "net/online.hpp"
#include "ui/npc_dialog.hpp"
#include "windows/gps.hpp"
#include "windows/navigation.hpp"
#include "windows/shop_window.hpp"

#include <string>

namespace client::game_api {

struct SnapshotReader::Impl {
    SnapshotReader& r;

    [[nodiscard]] Section session() const;
    [[nodiscard]] Section self() const;
    [[nodiscard]] Section status() const;
    [[nodiscard]] Section units() const;
    [[nodiscard]] Section ground_items() const;
    [[nodiscard]] Section hazards() const;
    [[nodiscard]] Section items(const std::map<std::uint16_t, ro::protocol::InventoryItem>& list, ItemRecordCache& cache) const;
    [[nodiscard]] Section skills() const;
    [[nodiscard]] Section party() const;
    [[nodiscard]] Section party_info() const;
    [[nodiscard]] Section companions() const;
    [[nodiscard]] Section quests() const;
    [[nodiscard]] Section nav() const;
    [[nodiscard]] std::optional<Navigator::Walk> cells_on_foot(const Navigator& navi) const;
    [[nodiscard]] Section dialog() const;
    [[nodiscard]] Section shop() const;
    [[nodiscard]] Section refine() const;

    [[nodiscard]] Json resolve_name(const Json& params, std::string& error) const;
    [[nodiscard]] Json catalog(const Json& params, std::string& error) const;
    [[nodiscard]] Json path(const Json& params, std::string& error) const;
    [[nodiscard]] Json los(const Json& params, std::string& error) const;
    [[nodiscard]] Json route(const Json& params, std::string& error) const;
    [[nodiscard]] Json shop_quote(const Json& params, std::string& error) const;

    [[nodiscard]] Online& online() const { return *r.ctx_.online; }
    [[nodiscard]] bool in_map() const { return r.ctx_.online && online().entered_map(); }
    [[nodiscard]] Json key(std::uint32_t id) const; // "self", a unit key or null
    [[nodiscard]] AttackEvidence::Side side(std::uint32_t id) const;
    [[nodiscard]] bool own_companion(std::uint32_t id) const;
    [[nodiscard]] bool party_member(std::uint32_t id) const;
    [[nodiscard]] bool monster(std::uint32_t id) const;
    [[nodiscard]] const std::string& item_name(std::uint32_t item) const; // or empty
    [[nodiscard]] std::string map_name() const;
    [[nodiscard]] const ro::GatMap* gat() const;
};

// "prontera" from "prontera.gat" and the like.
[[nodiscard]] std::string plain_map(std::string name);

} // namespace client::game_api
