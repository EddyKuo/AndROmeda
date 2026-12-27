// game_api: the read side of GamePort (266 §5, §8, §13, §14, §16): sections, queries and events made from
// what the client already knows. It sends nothing and changes no game state; the only thing it touches is
// the tap in Online (feed and the two key tables), which is null without a plugin host. Main thread only.
//
// What the client cannot know is null or left out, never 0.
#pragma once

#include "game_api/agent_catalog.hpp"
#include "game_api/attack_evidence.hpp"
#include "game_api/drop_owners.hpp"
#include "game_api/change_tracker.hpp"
#include "game_api/event_feed.hpp"
#include "game_api/game_port.hpp"
#include "game_api/item_records.hpp"
#include "game_api/login_view.hpp"
#include "game_api/unit_keys.hpp"

#include "ro/gat.hpp"

#include <cstdint>
#include <filesystem>
#include <map>
#include <optional>
#include <set>
#include <string>
#include <unordered_map>
#include <vector>

class Gps;
class MapNpcs;
class Navigator;
class NpcWindow;
class QuestDb;
class ShopWindow;
class TwroText;
class WorldInfoDb;
namespace mob_elements {
class Table;
}
namespace ro {
class AppearanceDb;
}

namespace client {
class Online;
struct Character;
struct World;
} // namespace client

namespace client::game_api {

// Where the reader looks. Every pointer may be null: what depends on it is then unknown. All of them must
// stay valid until the next set_context(); online is null on the login screens.
// The page an NPC is on as the server sent it; NpcWindow has twRO's words for it.
struct ServerPage {
    std::uint32_t npc = 0;
    std::string text; // the lines, '\n' between
    std::vector<std::string> options;
};

struct ReaderContext {
    Online* online = nullptr; // not const for the tap only
    const World* world = nullptr;
    const Character* hero = nullptr;
    const Gps* gps = nullptr;
    const Navigator* navigator = nullptr;
    const WorldInfoDb* world_info = nullptr;
    const ro::AppearanceDb* db = nullptr;
    const TwroText* twro_text = nullptr;
    const MapNpcs* map_npcs = nullptr;
    const mob_elements::Table* mob_elements = nullptr;
    const QuestDb* quests = nullptr;
    const NpcWindow* dialog = nullptr;
    const ServerPage* server_page = nullptr;
    const ShopWindow* shop = nullptr;
    bool npc_shop = true;             // false while the shop window is used for vending (ClientApp::vend_role)
    bool other_window = false;        // a window outside the game's own dialogs that takes the player's input
    const LoginView* login = nullptr; // set on the login screens
};

class SnapshotReader {
public:
    SnapshotReader() = default;
    explicit SnapshotReader(ReaderContext context) : ctx_(context) {}
    ~SnapshotReader();
    SnapshotReader(const SnapshotReader&) = delete;
    SnapshotReader& operator=(const SnapshotReader&) = delete;

    // agent_catalog.tsv beside appearance_db.json (tools/datagen/build_agent_catalog.py). Without it the
    // facts only that table has are null. Returns the number of rows.
    std::size_t load_catalog(const std::filesystem::path& file) { return facts_.load(file); }

    // Before update() each frame, or whenever a pointer changed.
    void set_context(const ReaderContext& context);
    // Once a frame, after the packets: puts the tap into a new Online, follows the attack evidence, the
    // dialog and the shop, and makes the events that come from comparing (experience, zeny, bag, dialog,
    // link). Not calling it (no plugin) costs nothing.
    void update(double now_ms);
    // Takes the tap out of Online and forgets the session: the last plugin stopped.
    void detach();
    // Forgets keys, evidence and pending events, and starts again from what is in sight now.
    void reset();
    // For MapChanged.expected: what the caller knows about the next map change (a navigation or a teleport
    // of its own). Stays until changed.
    void set_expected_map_change(bool expected) { expected_map_change_ = expected; }

    [[nodiscard]] static std::vector<std::string> sections();
    [[nodiscard]] static std::vector<std::string> queries();
    [[nodiscard]] std::optional<Section> section(const std::string& name);
    // Everything since the last call, without the '_' evidence.
    [[nodiscard]] std::vector<GameEvent> take_events();
    [[nodiscard]] Json query(const std::string& method, const Json& params, std::string& error);

    // The keys of units and floor items. "self" is not in them.
    [[nodiscard]] UnitKeys& units() { return units_; }
    [[nodiscard]] UnitKeys& floor_items() { return floor_; }
    [[nodiscard]] std::optional<std::uint32_t> unit_id(const std::string& key) const; // also "self"
    [[nodiscard]] std::optional<std::uint32_t> item_id(const std::string& key) const { return floor_.id_of(key); }
    [[nodiscard]] const std::string* unit_key(std::uint32_t id) const { return units_.key_of(id); }
    // Weights, prices and names, for the checks of an action. Empty without agent_catalog.tsv.
    [[nodiscard]] const AgentCatalog& catalog() const { return facts_; }
    // The raw feed, '_' evidence included: read it with a cursor of your own (event_feed.hpp lists the types).
    [[nodiscard]] const EventFeed& feed() const { return feed_; }

    // The numbers the dialog and shop sections show, up to date with the windows.
    [[nodiscard]] std::uint64_t dialog_step();
    [[nodiscard]] std::string shop_key();
    [[nodiscard]] std::uint64_t shop_revision();
    // Unit price of a shop row, for quotes; nothing when the list does not have it.
    [[nodiscard]] std::optional<std::int64_t> shop_price(std::uint32_t item_id) const;

private:
    struct Impl; // snapshot_*.cpp: the parts that need Online and the windows
    friend struct Impl;

    void attach();
    void follow(const GameEvent& event); // evidence, last hits, casts, deaths
    void observe_windows();
    void emit(std::string type, std::string key, Json data);
    void emit(std::vector<GameEvent> events);

    ReaderContext ctx_;
    EventFeed feed_;
    std::uint64_t cursor_ = 0;
    std::vector<GameEvent> out_;
    UnitKeys units_, floor_;
    AgentCatalog facts_;
    AttackEvidence evidence_;
    DropOwners drops_;
    std::unordered_map<std::string, double> fought_; // monster key -> when the character itself last hit it
    std::set<std::string> judged_;                   // whose kill it was is settled already: its Death adds nothing
    void judge_kills();
    ChangeTracker changes_;
    DialogTracker dialog_;
    std::uint32_t last_npc_ = 0; // who talked last
    ShopTracker shop_;
    bool expected_map_change_ = false;
    double now_ms_ = 0;

    struct Aim { // where a cast in progress goes: the client itself only keeps the skill and the time
        std::uint32_t target = 0;
        int x = 0, y = 0;
    };
    std::map<std::uint32_t, Aim> aims_;            // by caster
    std::unordered_map<std::string, Json> last_hit_; // target key -> who hit it last
    std::set<std::uint32_t> dead_;                 // player bodies in sight
    std::map<std::uint32_t, std::int64_t> cast_ms_; // the character's own casts, as the server last timed them
    std::unordered_map<std::uint32_t, std::string> item_names_;
    // The length of the way GPS is on (Impl::cells_on_foot), and for which leg and from which cell it was measured.
    struct NavCells {
        bool known = false;
        int leg_cells = 0, all_cells = 0;
        unsigned version = 0;
        int leg = -1;
        std::string map;
        ro::GridPoint at;
    } nav_cells_;
    ItemRecordCache bag_records_, cart_records_, storage_records_;
    unsigned bag_version_ = 0;
    bool bag_known_ = false, was_connected_ = false;
};

} // namespace client::game_api
