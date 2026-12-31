// app: what a plugin's actions see of the running client and do to it (game_api/action_hands.hpp), with the
// same calls the player's clicks make. Main thread only; made for one Online after another (forget()).
#pragma once

#include "game_api/action_hands.hpp"
#include "game_api/snapshot_reader.hpp"

#include <optional>
#include <string>
#include <vector>

namespace client {

class ClientApp;

class ClientHands final : public game_api::Hands {
public:
    ClientHands(ClientApp& app, game_api::SnapshotReader& reader) : app_(app), reader_(reader) {}

    // A new Online: nothing noted for the old one counts any more.
    void forget();
    // Every NPC dialog packet, as the server sent it.
    void note_dialog(const ro::protocol::NpcDialog& packet);
    [[nodiscard]] const game_api::ServerPage& server_page() const { return page_; }
    // Each frame: goes on closing a conversation, also one a trip of ours left behind.
    void clean_up();
    // The player took part in a dialog: it is not ours to close any more.
    void leave_dialog() { closing_ = 0; }

    [[nodiscard]] double now_ms() const override;
    [[nodiscard]] game_api::HeroNow hero() const override;
    [[nodiscard]] std::optional<game_api::UnitNow> unit(const std::string& key) const override;
    [[nodiscard]] std::optional<game_api::UnitNow> unit_by_id(std::uint32_t id) const override;
    [[nodiscard]] std::optional<game_api::FloorNow> floor_item(const std::string& key) const override;
    [[nodiscard]] std::vector<ro::GridPoint> path(ro::GridPoint from, ro::GridPoint to) const override;
    [[nodiscard]] bool walkable(ro::GridPoint cell) const override;
    [[nodiscard]] std::optional<game_api::SkillNow> skill(std::uint32_t id) const override;
    [[nodiscard]] double item_ready_in_ms(std::uint32_t item_id) const override;
    [[nodiscard]] const game_api::Items& bag() const override;
    [[nodiscard]] const game_api::Items& cart_items() const override;
    [[nodiscard]] const game_api::Items& storage_items() const override;
    [[nodiscard]] game_api::StorageNow storage() const override;
    [[nodiscard]] game_api::CartNow cart() const override;
    [[nodiscard]] game_api::BankNow bank() const override;
    [[nodiscard]] game_api::DialogNow dialog() const override;
    [[nodiscard]] std::optional<game_api::RoomNow> npc_room(std::uint32_t id) const override;
    [[nodiscard]] game_api::PartyNow party() const override;
    [[nodiscard]] game_api::ShopNow shop() const override;
    [[nodiscard]] game_api::RefineNow refine() const override;
    [[nodiscard]] game_api::OrderNow order() const override;
    [[nodiscard]] game_api::TimeNow server_time() const override;
    [[nodiscard]] game_api::NavNow navigation() const override;
    [[nodiscard]] bool route_exists(const std::string& map, int x, int y, std::int64_t max_zeny) const override;
    [[nodiscard]] std::optional<game_api::WarpMenuNow> warp_menu() const override;
    [[nodiscard]] std::optional<game_api::ItemPickNow> item_pick() const override;
    [[nodiscard]] std::optional<game_api::MakeNow> make_list() const override;
    [[nodiscard]] game_api::CompanionNow companion(const std::string& which) const override;
    [[nodiscard]] std::optional<int> item_weight(std::uint32_t item_id) const override;
    [[nodiscard]] std::optional<int> item_slots(std::uint32_t item_id) const override;
    [[nodiscard]] std::string item_name(std::uint32_t item_id) const override;
    [[nodiscard]] bool quest_item(std::uint32_t item_id) const override;
    [[nodiscard]] std::optional<StatNow> stat(std::uint16_t id) const override;
    [[nodiscard]] bool mounted() const override;
    [[nodiscard]] bool falcon() const override;
    [[nodiscard]] bool halter_mounted() const override;
    [[nodiscard]] std::vector<game_api::GameEvent> evidence() override;

    void walk(ro::GridPoint cell) override;
    void set_sitting(bool sit) override;
    void attack(std::uint32_t unit) override;
    void stop_attack() override;
    void cast_unit(std::uint16_t skill, std::uint16_t level, std::uint32_t unit) override;
    void cast_ground(std::uint16_t skill, std::uint16_t level, ro::GridPoint cell) override;
    void drop_approach() override;
    void use_item(std::uint16_t index, std::uint32_t unit, std::optional<ro::GridPoint> cell) override;
    void pick_up(std::uint32_t item) override;
    void equip(std::uint16_t index) override;
    void unequip(std::uint16_t index) override;
    void dismount() override;
    void answer_warp(std::optional<std::size_t> choice) override;
    void answer_pick(std::optional<std::uint16_t> index) override;
    void answer_make(std::optional<std::uint32_t> item) override;
    void respawn() override;
    bool navigate(const std::string& map, int x, int y, std::int64_t max_zeny) override;
    void stop_navigation() override;
    void talk(std::uint32_t npc) override;
    void dialog_next() override;
    void dialog_close() override;
    void dialog_choose(std::size_t option) override;
    void dialog_number(std::int32_t value) override;
    void dialog_text(const std::string& text) override;
    void room_enter(std::uint32_t room) override;
    void room_leave() override;
    void party_create(const std::string& name) override;
    void party_share(bool evenly, std::optional<bool> items) override;
    void party_invite(const std::string& name) override;
    void party_answer(bool join) override;
    void party_leave() override;
    void shop_open(bool sell) override;
    void shop_buy(const std::vector<ro::protocol::BuyOrder>& orders) override;
    void shop_sell(const std::vector<ro::protocol::SellOrder>& orders) override;
    void shop_close() override;
    void barter_buy(const std::vector<std::pair<std::uint32_t, std::uint32_t>>& rows) override;
    void refine_put(std::uint16_t index) override;
    void refine_do(std::uint16_t index, std::uint32_t material, int blessings) override;
    void refine_close() override;
    void insert_card(std::uint16_t card, std::uint16_t gear) override;
    void move_item(Move way, std::uint16_t index, std::uint32_t amount) override;
    void storage_close() override;
    void bank_look() override;
    void bank_deposit(std::int32_t zeny) override;
    void bank_withdraw(std::int32_t zeny) override;
    void raise_stat(std::uint16_t id) override;
    void raise_skill(std::uint16_t id) override;
    void feed(const std::string& which) override;
    void companion_attack(const std::string& which, std::uint32_t unit) override;
    void dismiss_mercenary() override;

private:
    ClientApp& app_;
    game_api::SnapshotReader& reader_;
    std::uint64_t cursor_ = 0; // into the reader's feed

    game_api::ServerPage page_;
    bool page_done_ = false; // the next line begins another page

    bool trip_ = false;           // the running GPS trip was started by navigate()
    std::uint32_t trip_npc_ = 0;  // the service NPC it talks to
    std::uint32_t closing_ = 0;   // the NPC whose dialog is being closed
    double closing_until_ = 0;
};

} // namespace client
