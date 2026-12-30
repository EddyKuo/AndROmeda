// The map-server side of --online (moved out of main.cpp: refactor stage A).
#pragma once

#include "render/gl.hpp"
#include "locale/fallback_names.hpp"
#include "locale/twro_text.hpp"
#include "effects/option_effects.hpp" // Sight / Ruwach effects
#include "render/entity_shadow.hpp"
#include "render/map_fog.hpp"
#include "render/map_renderer.hpp"
#include "render/math.hpp"
#include "audio/audio.hpp"
#include "audio/bgm.hpp"
#include "ui/npc_media.hpp"
#include "login/login_screen.hpp"
#include "ui/chat_box.hpp"
#include "world/emotions.hpp"
#include "windows/amount_prompt.hpp"
#include "windows/equip_window.hpp"
#include "ui/hotkey_bar.hpp"
#include "skills/homun_ai.hpp"
#include "skills/skill_action.hpp"
#include "skills/cast_cancel.hpp"
#include "skills/skill_reach.hpp" // clientfix A
#include "world/pvp_target.hpp"   // clientfix D
#include "world/unit_counters.hpp" // summon HP bars, Shadow Scars
#include "sweep/combo_window.hpp"
#include "skills/cooldowns.hpp"
#include "ui/ui_polish.hpp"
#include "windows/inventory_window.hpp"
#include "windows/shop_window.hpp"
#include "world/map_alias.hpp"
#include "ui/minimap.hpp"
#include "ui/boss_radar.hpp" // boss55: ro_server's map-wide boss marks
#include "ui/notice_window.hpp"
#include "windows/friend_window.hpp"
#include "ui/game_windows.hpp"
#include "windows/world_info_data.hpp"
#include "windows/partials_data.hpp"
#include "windows/social_data.hpp"
#include "windows/pet_talk.hpp"     // final-polish
#include "net/server_clock.hpp" // final-polish
#include "windows/coverage_extras.hpp"
#include "windows/shops_inv_data.hpp"
#include "effects/entity_fx.hpp"
#include "effects/rank_names.hpp"
#include "render/post_process.hpp"
#include "effects/func_effects.hpp"
#include "effects/track_effects.hpp" // fx-family
#include "windows/family_data.hpp"   // fx-family
#include "windows/memorial_data.hpp" // memorial
#include "windows/bg_queue_data.hpp" // bg_queue
#include "effects/screen_effects.hpp"
#include "weather/weather.hpp"
#include "weather/weather_extra_hooks.hpp"
#include "windows/guild_window.hpp"
#include "windows/party_window.hpp"
#include "windows/trade_window.hpp"
#include "ui/npc_dialog.hpp"
#include "effects/prim_effects.hpp"
#include "effects/rsm_effects.hpp"
#include "effects/map_effects.hpp"
#include "world/quad_horn.hpp"
#include "world/three_d_motion.hpp"
#include "world/weapon_look.hpp"
#include "world/cart_follow.hpp"
#include "world/companion_follow.hpp"
#include "app/grid_selector.hpp" // mouse-walk: cell under the cursor
#include "ui/game_cursor.hpp"   // cursor: the animated game cursor
#include "app/mouse_walk.hpp"    // mouse-walk: hold to walk, camera follow, walk trace
#include "effects/effect_order.hpp"
#include "skills/skill_hit_effects.hpp" // skill-hit-items: skill hit cues, bow timing
#include "effects/effect_row_fields.hpp"  // skill-hit-items: EffectTable row fields
#include "windows/skill_window.hpp"
#include "windows/status_window.hpp"
#include "windows/trait_panel.hpp"
#include "locale/job_titles.hpp"
#include "app/preferences.hpp" // char-manage: settings, window positions and shortcuts kept between runs
#include "app/reconnect.hpp"
#include "app/session_hud.hpp"
#include "render/text.hpp"
#include "ro/appearance.hpp"
#include "ro/map_scene.hpp"
#include "ro/mp3_table.hpp"
#include "ro/net.hpp"
#include "ro/protocol.hpp"
#include "ro/sprite_raster.hpp"
#include "ro/str.hpp"
#include "ui/ui_scale.hpp"
#include "app/client_options.hpp"
#include "world/world.hpp"
#include "world/actor_sprites.hpp"
#include "world/item_sprites.hpp"
#include "net/packet_dispatcher.hpp" // refactor stage B
#include "control/control_events.hpp" // control (docs/2-dev/21-client/215-mcp-checklist.md)
#include "game_api/feed_writer.hpp"    // agent (docs/2-dev/26-agent/261-client-game-api.md)
#include <SDL3/SDL.h>
#include <algorithm>
#include <iomanip>
#include <cmath>
#include <cctype>
#include <cstdio>
#include <filesystem>
#include <fstream>
#include <iostream>
#include <deque>
#include <map>
#include <memory>
#include <numbers>
#include <random>
#include <optional>
#include <sstream>
#include <set>
#include <string>
#include <tuple>
#include <vector>
#include <functional>

namespace client {

// The map-server side of --online: applies packets to the hero and the units
// in sight, and turns clicks into move requests.
class Online {
public:
    // Called with the new map name before the hero is placed on it (was a
    // template parameter; refactor stage A).
    using MapChange = std::function<void(const std::string&)>;
    // refactor stage B: packet ID -> handler (packet_dispatcher.hpp). Built
    // once on first use (online_dispatch.cpp); a duplicate is printed there.
    using Dispatcher = PacketDispatcher<Online&, const ro::protocol::Bytes&, World&, Character&, const MapChange&>;
    static const Dispatcher& dispatcher();

    Online(const Options& options, const ro::protocol::PacketLengths& lengths, const ro::net::Ticket& ticket)
        : Online(options, ticket, ro::net::connect_map(ticket, lengths)) {}
    // With a map connection that already sent CZ_ENTER (reconnect.hpp).
    Online(const Options& options, ro::net::Ticket ticket, std::unique_ptr<ro::net::Connection> link)
        : ticket_(std::move(ticket)), link_(std::move(link)) {
        if (options.trace) link_->trace = [](const std::string& line) { std::cerr << line << '\n'; };
        status_ = "entering " + ticket_.zone.map;
        hp_ = ticket_.character.hp;
        max_hp_ = ticket_.character.max_hp;
        sheet_.name = ro::protocol::display_name(ticket_.character.name);
        sheet_.job = ticket_.character.job;
        sheet_.set(ro::protocol::sp_base_level, ticket_.character.base_level);
        sheet_.set(ro::protocol::sp_hp, hp_);
        sheet_.set(ro::protocol::sp_max_hp, max_hp_);
        using namespace ro::protocol;
        const auto& c = ticket_.character;
        sheet_.set(sp_job_level, c.job_level), sheet_.set(sp_base_exp, c.base_exp), sheet_.set(sp_job_exp, c.job_exp);
        sheet_.set(sp_zeny, c.zeny), sheet_.set(sp_sp, c.sp), sheet_.set(sp_max_sp, c.max_sp);
        sheet_.set(sp_status_point, c.status_point), sheet_.set(sp_skill_point, c.skill_point);
        for (std::uint16_t i = 0; i < 6; ++i) sheet_.set(std::uint16_t(sp_str + i), c.stats[i]);
        // ZC_STATE_CHANGE only comes when something changes: who logs in mounted would stand there on foot.
        self_state = {ticket_.login.account_id, 0, 0, c.option};
        dispatcher(); // refactor stage B: duplicate registrations show at startup
    }

    [[nodiscard]] bool connected() const { return link_ != nullptr; }
    // After the link dropped: whether logging in again makes sense (not when
    // another login took the account, SC_NOTIFY_BAN 2).
    [[nodiscard]] bool may_retry() const { return ban_code_ != 2; }
    // @kick (rathena clif_GM_kick, SC_NOTIFY_BAN 15): a few tries are fine, one a minute for ever is not.
    [[nodiscard]] bool kicked_by_gm() const { return ban_code_ == 15; }
    // --disconnect-test: close the map socket as a lost connection would.
    void drop_link(const std::string& why) {
        status_ = "disconnected: " + why;
        std::cerr << status_ << '\n';
        link_.reset();
    }
    // In the map and accepting move requests. rathena defers
    // CZ_NOTIFY_ACTORINIT until the character data has loaded
    // (rathena/src/map/clif.cpp clif_parse_LoadEndAck, state.pc_loaded) and
    // drops moves before that; a second's wait is an inference that covered
    // it in the local tests.
    // Once the character is in, a warp or a door does not wait that long (at every door the hero stood still for that
    // second, 2026-12-26): rathena handles the
    // packets in order and the load in one go, with no move delay after it
    // (clif_parse, clif_parse_LoadEndAck, unit_remove_map_ canmove_tick), and
    // ro_server queues a walk behind the load (MapServer.Session.LoadEndPending),
    // so none is dropped. Ready once the answer shows that the units in sight
    // are told: ZC_MAPPROPERTY_R2, the units, then the stats
    // (ZC_COUPLESTATUS). Without that answer, after the second as elsewhere.
    [[nodiscard]] bool ready() const { return link_ && initialized_ && ro::net::Clock::now() >= ready_at_; }
    [[nodiscard]] const std::string& status() const { return status_; }
    [[nodiscard]] const ro::net::Ticket& ticket() const { return ticket_; }
    [[nodiscard]] std::map<std::uint32_t, Actor>& actors() { return actors_; }
    [[nodiscard]] std::int64_t hp() const { return hp_; }
    [[nodiscard]] std::int64_t max_hp() const { return max_hp_; }
    [[nodiscard]] std::uint32_t self() const { return ticket_.login.account_id; }
    [[nodiscard]] std::uint32_t target() const { return target_; }
    [[nodiscard]] bool dead() const { return dead_; }
    std::vector<Popup> popups;
    // hd2d: camera shake earned by hits since the app last took it
    // (ClientApp::aim_camera, camera_rig.hpp).
    float camera_trauma = 0;
    // Ground skill units in sight (ZC_SKILL_ENTRY5), by unit ID.
    std::map<std::uint32_t, ro::protocol::SkillUnit> skill_units;
    // Statuses on each unit in sight (ZC_MSG_STATE_CHANGE), for their effects.
    std::map<std::uint32_t, std::set<std::uint32_t>> unit_statuses;
    // Sounds the packets asked for (hits): played at the unit's position.
    struct SoundEvent {
        std::string name; // under data/wav/
        std::uint32_t unit = 0;
    };
    std::vector<SoundEvent> sound_events;
    // NPC music and sounds (ZC_PLAY_NPC_BGM, ZC_SOUND; npc_media.hpp).
    NpcMedia npc_audio;
    // Quests, pet, homunculus, mercenary and item dialogs (window_data.hpp).
    WindowData window_data;
    // RODEX mail and the refine UI (mail_refine_data.hpp).
    MailRefineData mail_refine;
    // Escape menu, equipment view / switch, making lists (equip_misc_data.hpp).
    EquipMiscData equip_misc;
    // Cash shop, roulette, enchant, Laphine, carts, vending report, guild
    // dialog (shop_enchant_data.hpp).
    ShopEnchantData shop_enchant;
    // Homunculus / mercenary skills and orders, pet capture, auto-feed and
    // evolution (companion_data.hpp).
    CompanionData companions;
    // The client-side homunculus AI (homun_ai.hpp; skill-polish).
    HomunAi homun_ai;
    // verify-companions: the same AI driving the mercenary (Ctrl+T).
    HomunAi merc_ai;
    // ZC_DISPEL casters waiting for the main loop (cast_cancel.hpp).
    std::vector<std::uint32_t> cast_cancels;
    // mechanics: Entity.js onEntityCastSkill / onEntityCastCancel: the hero is
    // in Auto Counter (KN_AUTOCOUNTER 61) until its cast ends or is cancelled.
    bool under_auto_counter = false;
    // Achievements, bank, clan, reputation, navigation requests, ...
    // (world_info_data.hpp; world_info).
    WorldInfoData world_info;
    // Announcements, pickups, whisper boxes, Private Airship (partials_data.hpp; partials).
    PartialsData partials;
    // Chat commands, warp list, progress bar, ping and messages found by the
    // coverage inventory (coverage_extras.hpp; coverage).
    CoverageExtras extras;
    // Market / barter / point shops, inventory expansion and tabs, material list (shops_inv_data.hpp; shops_inv).
    ShopsInvData shops_inv;
    // Party / guild options, titles, pet acts and other social packets
    // (social_data.hpp; social).
    SocialData social;
    // fx-family: marriage and adoption packets (family_data.hpp).
    FamilyData family;
    // memorial: Memorial Dungeon reservation, timers and Destroy (memorial_data.hpp).
    MemorialData memorial;
    // bg_queue: the battleground queue (bg_queue_data.hpp).
    BgQueueData bg_queue;
    // final-polish: pet talk (pet_talk.hpp) and the server clock (server_clock.hpp).
    PetTalk pet_talk;
    ServerClock server_clock;
    // Unit effects, item skills, quest icons, hat effects, ... (entity_fx.hpp; entity-fx).
    EntityFx fx;
    Cooldowns cooldowns; // the cooldown fan (cooldowns.hpp)
    // Ranking names by character ID (rank_names.hpp; entity-fx).
    RankNames ranks;
    // A unit's look (the hero's own look for self), if known.
    [[nodiscard]] std::optional<ro::protocol::Look> look_of(std::uint32_t id) const {
        if (id == ticket_.login.account_id) return hero_look_set_ ? hero_look_ : ticket_.character.look;
        if (const auto actor = actors_.find(id); actor != actors_.end()) return actor->second.info.look;
        return std::nullopt;
    }
    // A player character (the hero or a PC in sight); Entity.TYPE_PC.
    [[nodiscard]] bool is_player(std::uint32_t id) const {
        if (id == ticket_.login.account_id) return true;
        const auto actor = actors_.find(id);
        return actor != actors_.end() &&
               ro::protocol::UnitKind(actor->second.info.kind) == ro::protocol::UnitKind::player;
    }
    // skill-flow: a unit's clif_bl_type (0 for the hero), -1 when not in sight.
    [[nodiscard]] int unit_kind(std::uint32_t id) const {
        if (id == ticket_.login.account_id) return 0;
        const auto actor = actors_.find(id);
        return actor == actors_.end() ? -1 : int(actor->second.info.kind);
    }
    // skill-flow: Entity.js srcEntity.dialog.set(SkillName + " !!") on a
    // cast / skill use by a player, pet, homunculus, mercenary or elemental.
    void shout_skill(std::uint32_t source, std::uint16_t skill);
    // EntityAction.js setAction(ATTACK): a player's attack motion by its
    // weapon (weapon_look.hpp attack_action: 5, 10 or 11); 5 otherwise.
    [[nodiscard]] std::size_t player_attack_action(std::uint32_t unit) const {
        if (!db || !is_player(unit)) return 5;
        const auto look = look_of(unit);
        return look ? weapon_look::attack_action(look->job, look->sex, weapon_look::sound_type(*db, look->weapon)) : 5;
    }
    // skill-motion (online_motion.cpp): the action chains Entity.js starts.
    [[nodiscard]] skill_action::Caster caster_of(std::uint32_t unit) const;
    [[nodiscard]] actor_motion::Step ready_step(std::uint32_t unit) const;
    [[nodiscard]] std::vector<actor_motion::Step> attack_steps(std::uint32_t unit, int attack_mt, double hold_ms) const;
    [[nodiscard]] std::vector<actor_motion::Step> hurt_steps(std::uint32_t unit, int attacked_mt) const;
    void schedule_hurts(std::uint32_t target, double attack_ms, int attacked_mt, int count, bool left);
    void start_death(std::uint32_t unit);
    // A number over a unit (damage_number.hpp), drifting away from where it faces.
    [[nodiscard]] Popup number_over(std::uint32_t unit, damage_number::Kind kind, std::int64_t amount, ro::Rgba color,
                                    const Character& hero_now);
    // rustnarok-client game.rs red_number: red on all but monsters, NPCs and skill units.
    [[nodiscard]] bool takes_red(std::uint32_t unit) const {
        if (is_player(unit)) return true;
        const auto it = actors_.find(unit);
        if (it == actors_.end()) return false;
        const auto kind = ro::protocol::UnitKind(it->second.info.kind);
        return kind == ro::protocol::UnitKind::homunculus || kind == ro::protocol::UnitKind::mercenary;
    }
    // Damage.js: a player hit sounds by job (JobHitSoundTable, 0 when not
    // listed); anything else by the attacker's weapon type (WeaponHitSound).
    void queue_hit_sound(std::uint32_t source, std::uint32_t target) {
        if (!db) return;
        using Table = ro::AppearanceDb::SoundTable;
        const bool player = target == ticket_.login.account_id ||
                            (actors_.contains(target) &&
                             ro::protocol::UnitKind(actors_.at(target).info.kind) == ro::protocol::UnitKind::player);
        const std::vector<std::string>* names = nullptr;
        if (player) {
            const auto look = look_of(target);
            names = &db->sounds(Table::job_hit, look ? look->job : 0);
            if (names->empty()) names = &db->sounds(Table::job_hit, 0);
        } else {
            const auto look = look_of(source);
            const std::uint32_t weapon = look ? weapon_look::sound_type(*db, look->weapon) : 0; // weapon_look.hpp
            names = &db->sounds(Table::weapon_hit, weapon);
        }
        if (!names->empty()) sound_events.push_back({(*names)[std::size_t(SDL_GetTicks()) % names->size()], target});
    }
    // ZC_SPIRITS: spirit spheres (coins for Gunslingers) and when they were
    // first drawn (0 until then).
    struct SpiritBalls {
        std::uint16_t count = 0;
        bool coins = false;
        double since_ms = 0;
    };
    std::map<std::uint32_t, SpiritBalls> spirits;
    // The hero's souls (ZC_SOULENERGY, Soul Reaper and Soul Ascetic); others' are not kept.
    int soul_energy = 0;
    // Kagerou / Oboro charms (ZC_SPIRITS_ATTRIBUTE 0x08cf): element 1 water,
    // 2 earth, 3 fire, 4 wind (rathena map.hpp:429-433) and how many.
    struct SpiritCharms {
        std::int16_t type = 0;
        std::int16_t count = 0;
        double since_ms = 0;
    };
    std::map<std::uint32_t, SpiritCharms> charms;
    // ZC_SUMMON_HP_INIT / ZC_SUMMON_HP_UPDATE: the hero's ABR / bionic
    // summons' HP, by unit ID; copied into the actor's hp / max_hp so the
    // monster HP bar draws (unit_counters.hpp).
    std::map<std::uint32_t, summon_bars::Bar> summon_hp;
    // ZC_TARGET_SPIRITS: Shadow Scars on a unit, by unit ID (unit_counters.hpp).
    std::map<std::uint32_t, std::uint16_t> shadow_scars;
    // The unit's option bits (ZC_STATE_CHANGE); 0 for a unit not in sight.
    [[nodiscard]] std::uint32_t option_of(std::uint32_t unit) const {
        if (unit == ticket_.login.account_id) return self_state.option;
        const auto found = actors_.find(unit);
        return found == actors_.end() ? 0 : found->second.info.option;
    }
    [[nodiscard]] bool has_status(std::uint32_t unit, std::uint32_t status) const {
        if (EntityFx::owns_token(status)) return fx.holds(unit, status); // entity-fx: hat effects, Sacrifice links
        if (option_effects::owns_token(status)) return (option_of(unit) & option_effects::bit_of(status)) != 0;
        const auto found = unit_statuses.find(unit);
        return found != unit_statuses.end() && found->second.contains(status);
    }
    // Skill effects waiting to be drawn (taken by the draw loop).
    std::vector<EffectEvent> effect_events;
    // fx-rest: statuses that came on or went off (unit, EFST, on), taken by
    // the draw loop for the effects drawn in code (fx_procedural.hpp).
    struct StatusChange {
        std::uint32_t unit = 0, status = 0;
        bool on = false;
    };
    std::vector<StatusChange> status_changes;
    // Map cells changed by the server (ice walls), applied by the main loop.
    std::vector<ro::protocol::MapCellChange> cell_changes;
    // other: the unit on the far side (the target for an effect on the
    // caster, and back), for effects that fly between the two.
    void queue_effects(const std::vector<std::string>& ids, std::uint32_t unit, ro::GridPoint cell = {},
                       std::uint32_t other = 0, int hits = 1) {
        for (const auto& id : ids) effect_events.push_back({id, unit, cell, 0, other, false, 0, 0, hits});
    }
    // skill-hit-items: work the client does at a later startTick (hit cues,
    // the bow's arrow and hit), run by the main loop with the hero.
    skill_hit::Deferred<Character&> later;
    // skill-motion: Entity.js _deathSyncTick, the last pending hit on a unit (SDL ticks).
    std::map<std::uint32_t, double> death_sync_;
    // Effect cues (skill_hit_effects.hpp): now, or later when delayed.
    void queue_cues(const std::vector<skill_hit::Cue>& cues, std::uint32_t caster, std::uint32_t target) {
        for (const auto& cue : cues) {
            const auto unit = cue.on_caster ? caster : target, other = cue.on_caster ? target : caster;
            if (link_->trace) {
                std::string ids;
                for (const auto& id : *cue.ids) ids += (ids.empty() ? "" : ",") + id;
                link_->trace("skill cue " + ids + (cue.on_caster ? " on caster" : " on target") + " +" +
                             std::to_string(int(cue.delay_ms)) + " ms");
            }
            if (cue.delay_ms <= 0) {
                queue_effects(*cue.ids, unit, {}, other, cue.hits);
                continue;
            }
            later.at(double(SDL_GetTicks()) + cue.delay_ms, [this, ids = cue.ids, unit, other, hits = cue.hits](Character&) {
                queue_effects(*ids, unit, {}, other, hits);
            });
        }
    }
    // The hero or another unit's motion, for effects that follow a unit.
    Character* unit_body(std::uint32_t id, Character& hero) { return body_of(id, hero); }
    [[nodiscard]] const ro::SkillEffects* effects_of(std::uint16_t skill) const {
        return db ? db->skill_effects(skill) : nullptr;
    }

    // Insert: sit down or stand up. The server answers with ZC_NOTIFY_ACT3
    // types 2 / 3; until then nothing changes on screen.
    void toggle_sit(const Character& hero) { set_sitting(!hero.sitting, hero); }
    void set_sitting(bool sit, const Character& hero) {
        if (!link_ || !initialized_ || dead_ || sit == hero.sitting) return;
        new_order();
        if (target_) {
            send(ro::protocol::encode_stop_attack());
            target_ = 0;
        }
        if (sit) send(ro::protocol::encode_sit(true));
        else stand_up();
    }

    // A ground click: walking also ends an attack. rathena refuses to move
    // a sitting character (unit_can_move, rathena/src/map/unit.cpp), so
    // stand up first; the server handles the two requests in order.
    void request_move(ro::GridPoint goal, const Character& hero) {
        if (!link_ || !initialized_ || dead_) return;
        new_order();
        pickup_ = 0;
        pending_ground_.reset(); // clientfix A: MapControl.js onMouseDown clears moveAction
        if (hero.sitting) stand_up();
        if (target_) {
            send(ro::protocol::encode_stop_attack());
            target_ = 0;
        }
        move_to(goal);
    }

    // sit-turn: a ground click while sitting or with Shift turns the hero
    // (look_to.hpp) and sends CZ_CHANGE_DIRECTION2 with its head and body
    // direction (roBrowserLegacy MapEngine.js onRequestWalk). No stand, no
    // move: rathena clif_parse_ChangeDir only calls pc_setdir and tells the
    // others (clif_changed_dir AREA_WOS), so the hero is turned here.
    void change_direction(unsigned head, unsigned sprite_dir) {
        if (!link_ || !initialized_ || dead_) return;
        // ro::protocol::sprite_direction's table maps both ways.
        send(ro::protocol::encode_change_direction(std::uint8_t(head), ro::protocol::sprite_direction(sprite_dir)));
    }

    // A click on a monster: attack it until it dies or another click.
    // rathena answers ZC_ATTACK_FAILURE_FOR_DISTANCE when it is out of reach;
    // the client then walks closer and asks again (clif_movetoattack).
    void attack(std::uint32_t id, const Character& hero) {
        if (!link_ || !initialized_ || dead_ || !actors_.contains(id)) return;
        new_order();
        ++orders_.sent;
        if (hero.sitting) stand_up();
        pickup_ = 0;
        pending_ground_.reset(); // clientfix A
        target_ = id;
        chase_tries_ = 0;
        chase_pending_ = false;
        send(ro::protocol::encode_attack(id));
    }
    // clientfix D: a click (with Shift or not) on player id attacks it
    // (pvp_target.hpp, roBrowserLegacy EntityControl.js canAttackEntity).
    [[nodiscard]] bool click_attacks_player(std::uint32_t id, bool shift) const {
        pvp_target::Player other;
        other.self = id == self();
        if (const auto actor = actors_.find(id); actor != actors_.end()) other.guild_id = actor->second.info.guild_id;
        other.party_member = party.joined() && party.members.contains(id);
        return pvp_target::click_attacks(world_info.map_flags, other, guild.id, shift);
    }
    // Stop attacking (CZ_CANCEL_LOCKON), as a skill or a walk does.
    void stop_attack() {
        if (!link_ || !initialized_ || !target_) return;
        send(ro::protocol::encode_stop_attack());
        target_ = 0;
    }

    // A click on an item: pick it up, walking to it first when it is out of
    // reach. rathena takes it within 2 cells, counted as max(|dx|, |dy|)
    // (pc_takeitem and check_distance, rathena/src/map/pc.cpp, path.cpp).
    void pick_up(std::uint32_t id, const Character& hero, const World& world) {
        if (!link_ || !initialized_ || dead_) return;
        const auto found = items_.find(id);
        // Already asked for: the item stays until ZC_ITEM_DISAPPEAR, and a
        // second request would only be refused.
        if (found == items_.end() || requested_.contains(id)) return;
        new_order();
        pending_ground_.reset(); // clientfix A
        if (hero.sitting) stand_up();
        if (target_) {
            send(ro::protocol::encode_stop_attack());
            target_ = 0;
        }
        pickup_ = id;
        const auto at = found->second.info.at;
        if (in_reach(hero.cell, at)) {
            send_pickup(id);
            pickup_ = 0;
            return;
        }
        const auto path = world.map->altitude.find_path(hero.cell, grid(at));
        if (path.size() < 2) {
            pickup_ = 0;
            status_ = "no path to the item";
            return;
        }
        move_to(path[std::min<std::size_t>(path.size() - 1, 30)]);
    }
    [[nodiscard]] std::map<std::uint32_t, FloorItem>& items() { return items_; }
    // Item IDs whose sprite or name the caller still has to look up.
    std::vector<std::uint32_t> item_pending_;
    // Item names by item ID, kept by the caller for pickup messages.
    std::map<std::uint32_t, std::string> item_names;
    // Ground items a pickup was refused for (tests skip them).
    std::set<std::uint32_t> refused;
    [[nodiscard]] bool picking_up() const { return pickup_ != 0; }
    // agent (game_api/action_runner.hpp): what is left of the hero's last order, whoever gave it.
    struct Orders {
        std::uint64_t given = 0; // orders to walk, sit, attack, cast or pick up
        std::uint64_t sent = 0;  // attack, skill and pick-up requests that went out
        std::uint64_t casts = 0; // of given, the skills
        bool chase_given_up = false;
    };
    [[nodiscard]] const Orders& orders() const { return orders_; }
    [[nodiscard]] std::uint32_t pickup_target() const { return pickup_; }
    // Drops the pick-up or ground skill still walking into reach; its request never goes out.
    void drop_approach() {
        pickup_ = 0;
        pending_ground_.reset();
    }
    [[nodiscard]] bool requested(std::uint32_t id) const { return requested_.contains(id); }

    // The bag by inventory index; version changes whenever it does.
    [[nodiscard]] const std::map<std::uint16_t, ro::protocol::InventoryItem>& inventory() const { return inventory_; }
    [[nodiscard]] unsigned inventory_version() const { return inventory_version_; }
    [[nodiscard]] std::int64_t weight() const { return weight_; }
    [[nodiscard]] std::int64_t max_weight() const { return max_weight_; }
    // Double-click on a usable item: CZ_USE_ITEM2 on the character itself.
    // entity-fx: the equipment window's off button (EquipmentCommon.js onRemoveOption).
    void remove_option() {
        if (link_ && initialized_ && !dead_) send(EntityFx::encode_cartoff());
    }
    void use_item(std::uint16_t index) {
        if (!link_ || !initialized_ || dead_ || !inventory_.contains(index)) return;
        // Item.js onUseCard: a card asks for the equipment it fits instead.
        if (inventory_.at(index).type == ro::protocol::it_card) {
            window_data.request_card_list(index);
            return;
        }
        send(ro::protocol::encode_use_item(index, self()));
    }

    // Storage: open while the server keeps it open (ZC_INVENTORY_START type 2
    // until ZC_CLOSE_STORE), its items by storage index.
    [[nodiscard]] bool storage_open() const { return storage_open_; }
    [[nodiscard]] const std::map<std::uint16_t, ro::protocol::InventoryItem>& storage() const { return storage_; }
    [[nodiscard]] unsigned storage_version() const { return storage_version_; }
    [[nodiscard]] const std::string& storage_name() const { return storage_name_; }
    [[nodiscard]] ro::protocol::StorageCount storage_count() const { return storage_count_; }
    void storage_put(std::uint16_t index, std::uint32_t amount) {
        if (link_ && storage_open_ && amount) send(ro::protocol::encode_storage_put(index, amount));
    }
    void storage_take(std::uint16_t index, std::uint32_t amount) {
        if (link_ && storage_open_ && amount) send(ro::protocol::encode_storage_take(index, amount));
    }
    void storage_close() {
        if (link_ && storage_open_) send(ro::protocol::encode_storage_close());
    }

    // Cart: there while the server says so (its list or counts arrive,
    // until ZC_CARTOFF); its items by cart index.
    [[nodiscard]] bool has_cart() const { return has_cart_; }
    [[nodiscard]] const std::map<std::uint16_t, ro::protocol::InventoryItem>& cart() const { return cart_; }
    [[nodiscard]] unsigned cart_version() const { return cart_version_; }
    [[nodiscard]] ro::protocol::CartCount cart_count() const { return cart_count_; }
    void cart_put(std::uint16_t index, std::uint32_t amount) {
        if (link_ && has_cart_ && amount) send(ro::protocol::encode_cart_put(index, amount));
    }
    void storage_to_cart(std::uint16_t index, std::uint32_t amount) {
        if (link_ && storage_open_ && has_cart_ && amount) send(ro::protocol::encode_storage_to_cart(index, amount));
    }
    void cart_to_storage(std::uint16_t index, std::uint32_t amount) {
        if (link_ && storage_open_ && has_cart_ && amount) send(ro::protocol::encode_cart_to_storage(index, amount));
    }
    void cart_take(std::uint16_t index, std::uint32_t amount) {
        if (link_ && has_cart_ && amount) send(ro::protocol::encode_cart_take(index, amount));
    }

    // Vending: the setup the server allowed (ZC_OPENSTORE: how many kinds),
    // other players' shop signs, a shop being browsed, the hero's own shop.
    // Buying stores: the setup slots (ZC_OPEN_BUYING_STORE), signs by owner,
    // a store being browsed and the hero's own.
    // Store search: open after a catalog (ZC_OPEN_SEARCH_STORE_INFO), the
    // results so far and whether the server has another page.
    bool store_search_open = false;
    std::uint16_t store_search_effect = 0;
    std::uint8_t store_search_uses = 0;
    std::optional<ro::protocol::StoreSearchResult> store_search_result;
    void store_search(bool buying, const std::vector<std::uint32_t>& items, std::uint32_t min_price = 0,
                      std::uint32_t max_price = 0, const std::vector<std::uint32_t>& cards = {}) {
        if (link_ && store_search_open && !items.empty()) {
            send(ro::protocol::encode_store_search(buying, min_price, max_price, items, cards));
            if (link_ && link_->trace) {
                link_->trace("store search for " + std::to_string(items.size()) + " items, " +
                             std::to_string(cards.size()) + " cards, price " +
                             std::to_string(min_price) + "-" + std::to_string(max_price));
            }
        }
    }
    void store_search_next() {
        if (link_ && store_search_open) send(ro::protocol::encode_store_search_next());
    }
    void store_search_close() {
        if (link_ && store_search_open) send(ro::protocol::encode_store_search_close());
        store_search_open = false;
    }
    void store_search_click(const ro::protocol::StoreSearchHit& hit) {
        if (link_ && store_search_open) {
            send(ro::protocol::encode_store_search_click(hit.account_id, hit.store_id, hit.item_id));
        }
    }
    // Where the last clicked search result's store stands (ZC_SSILIST_ITEM_CLICK_ACK).
    std::optional<std::array<int, 2>> store_search_mark;
    std::optional<std::uint8_t> buystore_slots;
    std::map<std::uint32_t, std::string> buystore_signs;
    std::optional<ro::protocol::BuyStoreList> buystore_list, my_buystore;
    unsigned my_buystore_version = 0;
    std::string buystore_title;
    void buystore_open(std::uint32_t zeny_limit, const std::string& title,
                       const std::vector<ro::protocol::BuyStoreItem>& items) {
        if (!link_ || items.empty()) return;
        buystore_title = title;
        send(ro::protocol::encode_buystore_open(zeny_limit, title, items));
    }
    void buystore_close() {
        if (!link_ || !my_buystore) return;
        send(ro::protocol::encode_buystore_close());
        // live-verify: clif_buyingstore_disappear_entry goes to AREA_WOS
        // (rathena/src/map/clif.cpp), so close it here like VendingShop.js onSubmit.
        my_buystore.reset();
        buystore_signs.erase(self());
        ++my_buystore_version;
    }
    void buystore_browse(std::uint32_t account_id) {
        if (link_ && initialized_) send(ro::protocol::encode_buystore_browse(account_id));
    }
    void buystore_sell(std::uint32_t account_id, std::uint32_t store_id,
                       const std::vector<ro::protocol::BuyStoreSale>& items) {
        if (link_ && !items.empty()) send(ro::protocol::encode_buystore_sell(account_id, store_id, items));
    }
    std::optional<std::uint16_t> vend_slots;
    std::map<std::uint32_t, std::string> vend_signs;
    std::optional<ro::protocol::VendList> vend_list;
    std::optional<ro::protocol::VendList> my_vend;
    unsigned my_vend_version = 0;
    std::optional<std::uint8_t> vend_buy_result;
    std::string vend_title;
    // The vending setup closed without a shop (encode_vend_cancel).
    void vend_cancel_setup() {
        if (!link_ || !initialized_) return;
        send(ro::protocol::encode_vend_cancel());
    }
    void vend_open(const std::string& title, const std::vector<ro::protocol::VendItem>& items) {
        if (!link_ || items.empty()) return;
        vend_title = title;
        send(ro::protocol::encode_vend_open(title, items));
    }
    void vend_close() {
        if (!link_ || !my_vend) return;
        send(ro::protocol::encode_vend_close());
        // live-verify: rathena vending_closevending answers with ZC_DISAPPEAR_ENTRY
        // to AREA_WOS only (rathena/src/map/vending.cpp), so the owner gets
        // nothing back; VendingShop.js onSubmit removes the shop right after
        // sending (and opens VendingReport).
        my_vend.reset();
        vend_signs.erase(self());
        ++my_vend_version;
    }
    void vend_browse(std::uint32_t account_id) {
        if (link_ && initialized_) send(ro::protocol::encode_vend_browse(account_id));
    }
    void vend_buy(std::uint32_t account_id, std::uint32_t vend_id, const std::vector<ro::protocol::VendItem>& items) {
        if (link_ && !items.empty()) send(ro::protocol::encode_vend_buy(account_id, vend_id, items));
    }

    // The hero's status icons by EFST type: when they run out (ms since start
    // of the client, 0 = no time), and when they were set.
    // skill-flow: StatusIcons.js keeps start / end (end infinite for 9999 ms
    // or no time) and lists the icons in the order they came (order).
    struct ActiveStatus {
        double ends_ms = 0;
        std::int32_t val1 = 0;
        double start_ms = 0;
        std::uint64_t order = 0;
    };
    std::uint64_t status_order_ = 0;
    std::map<std::uint16_t, ActiveStatus> statuses;
    unsigned statuses_version = 0;
    // The hero's own body / health / effect state (ZC_STATE_CHANGE).
    ro::protocol::UnitState self_state;
    // Other players pushing a cart (EFST_ON_PUSH_CART), by account ID.
    std::map<std::uint32_t, int> carts; // account ID -> cart type (val1)
    // Blitz Beats since the last frame: hunter, target (companion_follow.hpp).
    std::vector<std::pair<std::uint32_t, std::uint32_t>> falcon_dives;
    int own_cart_type = 1;
    // Party, guild and guild position of players, by account ID (0x0a30).
    std::map<std::uint32_t, ro::protocol::NameAll> name_info;
    // Guild, and an invitation waiting for an answer.
    GuildState guild;
    std::optional<ro::protocol::GuildInvite> guild_invite;
    void guild_create(const std::string& name) {
        if (!link_ || !initialized_ || name.empty() || name.size() > 23) return;
        send(ro::protocol::encode_guild_create(ticket_.character.char_id, name));
    }
    void guild_invite_player(const std::string& name) {
        if (link_ && initialized_ && guild.id && !name.empty()) send(ro::protocol::encode_guild_invite(name));
    }
    // Alliances: a request to another master in sight, the answer to one,
    // an enemy mark, and ending either.
    std::optional<ro::protocol::AllyInvite> ally_invite;
    [[nodiscard]] std::optional<std::uint32_t> player_named(const std::string& name) const {
        for (const auto& [id, actor] : actors_) {
            if (ro::protocol::display_name(actor.info.name) == name || actor.info.name == name) return id;
        }
        return std::nullopt;
    }
    void guild_relate(const std::string& name, bool enemy) {
        if (!link_ || !initialized_ || !guild.id) return;
        if (!guild.is_master) {
            chat_lines.push_back({"只有會長能結盟或設敵對", ro::Rgba{255, 120, 120, 255}});
            return;
        }
        const auto target = player_named(name);
        if (!target) {
            chat_lines.push_back({"附近沒有「" + name + "」", ro::Rgba{255, 120, 120, 255}});
            return;
        }
        send(enemy ? ro::protocol::encode_guild_hostile(*target)
                   : ro::protocol::encode_guild_ally_request(*target, self(), ticket_.character.char_id));
    }
    void ally_answer(bool accept) {
        if (link_ && ally_invite) send(ro::protocol::encode_guild_ally_answer(ally_invite->account_id, accept));
        ally_invite.reset();
    }
    void guild_unrelate(const std::string& name) {
        if (!link_ || !guild.id) return;
        const auto found = std::ranges::find(guild.relations, name, &GuildState::Relation::name);
        if (found == guild.relations.end()) {
            chat_lines.push_back({"沒有和「" + name + "」結盟或敵對", ro::Rgba{255, 120, 120, 255}});
            return;
        }
        send(ro::protocol::encode_guild_delete_relation(found->guild_id, found->relation));
    }
    // Guild emblems by guild ID: the version shown and its picture. One
    // request per guild and version; a missing reply leaves the slot empty.
    struct Emblem {
        std::uint32_t version = 0;
        bool asked = false;
        ro::RasterImage image;
    };
    std::map<std::uint32_t, Emblem> emblems;
    unsigned emblems_version = 0;
    const ro::RasterImage* emblem_for(std::uint32_t guild_id, std::uint32_t version) {
        if (!guild_id) return nullptr;
        auto& known = emblems[guild_id];
        if (!known.asked || known.version != version) {
            known.asked = true;
            known.version = version;
            if (link_ && initialized_) send(ro::protocol::encode_guild_emblem_request(guild_id));
        }
        return known.image.image.width ? &known.image : nullptr;
    }
    // The guild and emblem version over a unit: the hero's from the guild
    // state, others' from their unit entry.
    [[nodiscard]] std::pair<std::uint32_t, std::uint32_t> unit_guild(std::uint32_t id) const {
        if (id == self()) return {guild.id, guild.emblem};
        if (const auto actor = actors_.find(id); actor != actors_.end()) return {actor->second.info.guild_id, actor->second.info.emblem};
        return {0, 0};
    }
    // "/emblem FILE": a 24x24 BMP from disk, compressed and sent (master only).
    void guild_upload_emblem(const std::string& path) {
        if (!link_ || !guild.id) return;
        const auto fail = [&](const std::string& why) { chat_lines.push_back({why, ro::Rgba{255, 120, 120, 255}}); };
        if (!guild.is_master) return fail("只有會長能換徽章");
        std::ifstream file(std::filesystem::u8path(path), std::ios::binary);
        if (!file) return fail("讀不到「" + path + "」");
        std::vector<std::uint8_t> bytes((std::istreambuf_iterator<char>(file)), {});
        try {
            const auto image = ro::read_bmp(std::as_bytes(std::span(bytes)));
            if (image.width != 24 || image.height != 24) return fail("徽章要 24x24 的 BMP");
        } catch (const std::exception&) {
            return fail("「" + path + "」不是 BMP");
        }
        if (bytes.size() > 1800) return fail("BMP 太大（伺服器只收解壓後 1800 個位元組以內）");
        send(ro::protocol::encode_guild_emblem_upload(ro::protocol::deflate_bytes(bytes)));
    }
    void guild_answer(bool accept) {
        if (link_ && guild_invite) send(ro::protocol::encode_guild_reply(guild_invite->guild_id, accept));
        guild_invite.reset();
    }
    void guild_leave() {
        if (link_ && guild.id) {
            send(ro::protocol::encode_guild_leave(guild.id, self(), ticket_.character.char_id, "bye"));
        }
    }
    // Out of the guild: forget it, and its name over everyone's heads.
    void drop_guild() {
        for (auto& [id, info] : name_info) {
            if (!guild.name.empty() && info.guild == guild.name) info.guild.clear(), info.position.clear();
        }
        const auto version = guild.version + 1;
        guild = GuildState{};
        guild.version = version;
    }
    void guild_expel(const std::string& name) {
        if (!link_ || !guild.id) return;
        for (const auto& [char_id, member] : guild.members) {
            if (member.name != name) continue;
            send(ro::protocol::encode_guild_expel(guild.id, member.account_id, char_id, "expelled"));
            return;
        }
        chat_lines.push_back({"公會裡沒有 " + name, ro::Rgba{255, 120, 120, 255}});
    }
    void guild_set_notice(const std::string& subject, const std::string& body) {
        if (link_ && guild.id) send(ro::protocol::encode_guild_set_notice(guild.id, subject, body));
    }
    void guild_break() {
        if (link_ && guild.id && guild.is_master) send(ro::protocol::encode_guild_break(guild.name));
    }
    void guild_say(const std::string& text) {
        if (!link_ || !initialized_ || text.empty()) return;
        if (!guild.id) {
            chat_lines.push_back({"沒有公會", ro::Rgba{255, 120, 120, 255}});
            return;
        }
        send(ro::protocol::encode_guild_chat(ticket_.character.name, text));
    }
    void guild_refresh() {
        if (!link_ || !initialized_ || !guild.id) return;
        send(ro::protocol::encode_guild_info_request(0));
        send(ro::protocol::encode_guild_info_request(1));
        send(ro::protocol::encode_guild_info_request(2));
        send(ro::protocol::encode_guild_info_request(3));
    }
    // Positions: the master renames one or sets its rights and tax, or moves
    // a member to another position (rathena only takes these from the master).
    void guild_change_position(std::uint32_t id, const GuildState::Position& position) {
        if (!link_ || !guild.id) return;
        if (!guild.is_master) {
            chat_lines.push_back({"只有會長能改職位", ro::Rgba{255, 120, 120, 255}});
            return;
        }
        send(ro::protocol::encode_guild_change_positions(
            {{id, position.mode, id, position.pay_rate, position.name}}));
    }
    void guild_move_member(const std::string& name, std::uint32_t position) {
        if (!link_ || !guild.id) return;
        if (!guild.is_master) {
            chat_lines.push_back({"只有會長能改成員的職位", ro::Rgba{255, 120, 120, 255}});
            return;
        }
        const auto member = std::ranges::find_if(guild.members, [&](const auto& entry) { return entry.second.name == name; });
        if (member == guild.members.end()) {
            chat_lines.push_back({"公會裡沒有「" + name + "」", ro::Rgba{255, 120, 120, 255}});
            return;
        }
        send(ro::protocol::encode_guild_change_member_positions(
            {{member->second.account_id, member->second.char_id, position}}));
    }

    // Friends, and a friend request waiting for an answer.
    FriendsState friends;
    std::optional<ro::protocol::Friend> friend_request;
    void friend_add(const std::string& name) {
        if (link_ && initialized_ && !name.empty() && name.size() <= 23) send(ro::protocol::encode_friend_add(name));
    }
    void friend_answer(bool accept) {
        if (link_ && friend_request) {
            send(ro::protocol::encode_friend_reply(friend_request->account_id, friend_request->char_id, accept));
        }
        friend_request.reset();
    }
    void friend_remove(const std::string& name) {
        if (!link_ || !initialized_) return;
        for (const auto& [id, entry] : friends.friends) {
            if (entry.name == name) {
                send(ro::protocol::encode_friend_remove(entry.account_id, entry.char_id));
                return;
            }
        }
        chat_lines.push_back({"好友名單裡沒有 " + name, ro::Rgba{255, 120, 120, 255}});
    }

    // Party: the state the window draws, and an invitation waiting for an
    // answer.
    PartyState party;
    std::optional<ro::protocol::PartyInvite> party_invite;
    void party_create(const std::string& name) {
        if (!link_ || !initialized_) return;
        if (name.empty() || name.size() > 23) {
            chat_lines.push_back({"隊名要 1 到 23 個位元組（中文字一個算 2 或 3 個）", ro::Rgba{255, 120, 120, 255}});
            return;
        }
        send(ro::protocol::encode_party_create(name));
    }
    void party_invite_player(const std::string& name) {
        if (!link_ || !initialized_ || name.empty() || name.size() > 23) return;
        send(ro::protocol::encode_party_invite(name));
    }
    void party_answer(bool accept) {
        if (link_ && party_invite) send(ro::protocol::encode_party_reply(party_invite->party_id, accept));
        party_invite.reset();
    }
    void party_leave() {
        if (link_ && party.joined()) send(ro::protocol::encode_party_leave());
    }
    void party_say(const std::string& text) {
        if (!link_ || !initialized_ || text.empty()) return;
        if (!party.joined()) {
            chat_lines.push_back({"沒有隊伍", ro::Rgba{255, 120, 120, 255}});
            return;
        }
        send(ro::protocol::encode_party_chat(ticket_.character.name, text));
    }

    // Minimap marks by (NPC, mark id): position, colour and when a
    // 15-second mark ends (0 = stays until the map changes). Party member
    // positions come from ZC_NOTIFY_POSITION_TO_GROUPM and the member lists.
    struct Mark {
        std::uint32_t x = 0, y = 0;
        ro::Rgba colour;
        double until_ms = 0;
    };
    std::map<std::pair<std::uint32_t, std::uint8_t>, Mark> marks;
    std::map<std::uint32_t, std::pair<std::uint16_t, std::uint16_t>> party_spots;
    // boss55: every MVP and boss of the map from ro_server's
    // ZC_ROSERVER_BOSS_MARKS (rathena never sends it: stays empty).
    boss_radar::Radar boss_radar;

    // The NPC illustration to show (ZC_SHOW_IMAGE); type 255 or an empty
    // name clears it. version changes with every packet.
    ro::protocol::CutIn cutin;
    unsigned cutin_version = 0;
    // clientfix E: counts ZC_NPCACK_MAPMOVE; the caller closes the NPC
    // windows when it changes (MapRenderer.js setMap -> UIManager.removeComponents).
    unsigned map_moves = 0;

    // Chat rooms: the signs over owners' heads by owner ID, and the room the
    // hero is in (id 0 = none) with its members.
    std::map<std::uint32_t, ro::protocol::ChatRoom> room_signs;
    struct Room {
        std::uint32_t id = 0;
        std::string title;
        std::uint16_t limit = 0;
        std::vector<ro::protocol::ChatRoomMember> members;
        unsigned version = 0;
        std::string password; // set by the owner
    };
    // A password room the hero clicked, waiting for /roompass.
    std::uint32_t room_locked = 0;
    [[nodiscard]] bool room_owner() const {
        return room.id && std::ranges::any_of(room.members, [&](const auto& member) {
            return member.owner && member.name == ticket_.character.name;
        });
    }
    void room_settings() {
        if (link_ && room_owner()) send(ro::protocol::encode_chatroom_settings(room.title, room.limit, room.password));
    }
    void room_give(const std::string& name) {
        if (link_ && room_owner()) send(ro::protocol::encode_chatroom_give(name));
    }
    void room_kick(const std::string& name) {
        if (link_ && room_owner()) send(ro::protocol::encode_chatroom_kick(name));
    }
    Room room;
    // The owner never learns its room's ID: ZC_ROOM_NEWENTRY goes to the
    // others only (AREA_WOSC in rathena clif_dispchat).
    static constexpr std::uint32_t own_room = 0xffffffff;
    void leave_room() {
        room_signs.erase(self());
        room = {0, {}, 0, {}, room.version + 1};
    }
    void room_create(const std::string& title) {
        if (!link_ || !initialized_ || title.empty() || room.id) return;
        send(ro::protocol::encode_chatroom_create(title.substr(0, 36), 20));
        room.title = title.substr(0, 36);
        room.limit = 20;
    }
    // social: ChatRoomCreate (limit, public / password).
    void room_create_with(const std::string& title, std::uint16_t limit, bool open, const std::string& password) {
        if (!link_ || !initialized_ || title.empty() || room.id) return;
        send(ro::protocol::encode_chatroom_create(title.substr(0, 36), limit, open, password));
        room.title = title.substr(0, 36);
        room.limit = limit;
    }
    void room_enter(std::uint32_t id, const std::string& password = {}) {
        if (link_ && initialized_ && !room.id) send(ro::protocol::encode_chatroom_enter(id, password));
    }
    void room_exit() {
        if (link_ && room.id) send(ro::protocol::encode_chatroom_exit());
    }

    // Trading. offered holds what the hero put on the table (a copy of the
    // bag item with the amount offered); pending holds adds the server has
    // not answered yet. Like rathena expects, an item leaves the bag when the
    // server accepts it onto the table: trade_tradecancel gives it back with
    // ZC_ITEM_PICKUP_ACK and trade_tradecommit removes it without a packet.
    struct Trade {
        bool open = false;
        std::string partner;
        std::vector<ro::protocol::InventoryItem> theirs;
        std::uint32_t their_zeny = 0, my_zeny = 0;
        std::map<std::uint16_t, ro::protocol::InventoryItem> offered;
        std::map<std::uint16_t, std::uint32_t> pending;
        bool their_lock = false, my_lock = false, committed = false;
        unsigned version = 0;
    };
    Trade trade;
    std::optional<ro::protocol::TradeRequest> trade_request;
    std::string trade_asked_; // the name we asked to trade with
    void trade_with(const std::string& name) {
        if (!link_ || !initialized_ || trade.open) return;
        for (const auto& [id, actor] : actors_) {
            if (id == self() || !actor.player_body || ro::protocol::display_name(actor.info.name) != name) continue;
            trade_asked_ = name;
            send(ro::protocol::encode_trade_request(id));
            return;
        }
        chat_lines.push_back({"附近沒有叫 " + name + " 的玩家", ro::Rgba{255, 120, 120, 255}});
    }
    void trade_answer(bool accept) {
        if (link_ && trade_request) {
            send(ro::protocol::encode_trade_answer(accept));
            if (accept) trade_asked_ = trade_request->name;
        }
        trade_request.reset();
    }
    void trade_add(std::uint16_t index, std::uint32_t amount) {
        if (!link_ || !trade.open || trade.my_lock || !amount) return;
        trade.pending[index] = amount;
        send(ro::protocol::encode_trade_add(index, amount));
    }
    void trade_zeny(std::uint32_t amount) {
        if (!link_ || !trade.open || trade.my_lock) return;
        send(ro::protocol::encode_trade_add(0, amount));
        trade.my_zeny = amount; // rathena trade_tradeaddzeny sends no answer to the giver
        ++trade.version;
    }
    void trade_lock() {
        if (link_ && trade.open && !trade.my_lock) send(ro::protocol::encode_trade_lock());
    }
    void trade_commit() {
        if (link_ && trade.open && trade.my_lock && trade.their_lock && !trade.committed) {
            send(ro::protocol::encode_trade_commit());
            trade.committed = true;
            ++trade.version;
        }
    }
    void trade_cancel() {
        if (link_ && trade.open) send(ro::protocol::encode_trade_cancel());
    }

    // Emotions over heads: unit ID -> emotion type and how long it has shown.
    struct Emote {
        std::uint8_t type = 0;
        double age_ms = 0;
    };
    std::map<std::uint32_t, Emote> emotes;
    void emote(std::uint8_t type) {
        if (link_ && initialized_) send(ro::protocol::encode_emotion(type));
    }

    // NPC shops: what the server sent last, drained by the caller.
    std::optional<std::uint32_t> deal_npc;
    std::optional<std::vector<ro::protocol::ShopItem>> buy_list;
    std::optional<std::vector<ro::protocol::SellItem>> sell_list;
    std::optional<std::uint8_t> buy_result, sell_result;
    void shop_choose(std::uint32_t npc, bool sell) {
        if (link_ && initialized_) send(ro::protocol::encode_deal_type(npc, sell));
    }
    void shop_buy(const std::vector<ro::protocol::BuyOrder>& orders) {
        if (link_ && initialized_ && !orders.empty()) send(ro::protocol::encode_buy(orders));
    }
    void shop_sell(const std::vector<ro::protocol::SellOrder>& orders) {
        if (link_ && initialized_ && !orders.empty()) send(ro::protocol::encode_sell(orders));
    }

    // Hotkeys of tab 0 (the bar), the row shown, and a version for redraws.
    [[nodiscard]] const std::vector<ro::protocol::Hotkey>& hotkeys() const { return hotkeys_; }
    [[nodiscard]] int hotkey_row() const { return hotkey_row_; }
    void set_hotkey(std::size_t index, const ro::protocol::Hotkey& key) {
        if (!link_ || !initialized_ || index >= hotkeys_.size()) return;
        hotkeys_[index] = key;
        send(ro::protocol::encode_hotkey_change(0, std::uint16_t(index), key));
        if (link_ && link_->trace) {
            link_->trace("hotkey " + std::to_string(index) + " = " + (key.skill ? "skill " : "item ") +
                         std::to_string(key.id));
        }
    }
    void set_hotkey_row(int row) {
        if (!link_ || !initialized_) return;
        hotkey_row_ = row;
        send(ro::protocol::encode_hotkey_row(0, std::uint8_t(row)));
    }

    // Where an item is worn: its location, or the ammo slot for arrows,
    // bullets and the like. Ammo comes in the stackable item list, whose
    // WearState ro_core reads as the location (rathena clif_item_normal
    // writes id->equip there; cr-1205 P2); the fallback covers an entry
    // without one. rathena wears IT_AMMO in
    // EQP_AMMO whatever location the request names (clif_parse_EquipItem);
    // InventoryCommon.js also sends ammo through onEquipItem.
    [[nodiscard]] static std::uint32_t wear_location(const ro::protocol::InventoryItem& item) {
        if (item.location) return item.location;
        return item.type == ro::protocol::ItemType::it_ammo ? std::uint32_t(ro::protocol::equip::ammo) : 0;
    }
    // A pet accessory has no location (item_db gives IT_PETARMOR none), yet it is worn with the same request:
    // rathena clif_parse_EquipItem hands it to pet_equipitem, InventoryCommon.js sends it through onEquipItem.
    [[nodiscard]] static bool can_wear(const ro::protocol::InventoryItem& item) {
        return wear_location(item) || item.type == ro::protocol::ItemType::it_petarmor;
    }
    // Equipment: wear or take off by inventory index, drop part of a stack.
    void equip(std::uint16_t index) {
        const auto it = inventory_.find(index);
        if (!link_ || !initialized_ || dead_ || it == inventory_.end()) return;
        if (!can_wear(it->second)) return;
        send(ro::protocol::encode_wear_equip(index, wear_location(it->second)));
    }
    void unequip(std::uint16_t index) {
        if (!link_ || !initialized_ || !inventory_.contains(index)) return;
        send(ro::protocol::encode_takeoff_equip(index));
    }
    void drop(std::uint16_t index, std::uint16_t amount) {
        if (!link_ || !initialized_ || dead_ || !inventory_.contains(index) || !amount) return;
        send(ro::protocol::encode_drop_item(index, amount));
        if (link_ && link_->trace) link_->trace("drop " + std::to_string(index) + " x" + std::to_string(amount));
    }
    // The hero's look as the server last described it (ZC_SPRITE_CHANGE);
    // the version changes when the doll has to be rebuilt.
    [[nodiscard]] const ro::protocol::Look& hero_look() const {
        return hero_look_set_ ? hero_look_ : ticket_.character.look;
    }
    [[nodiscard]] unsigned hero_look_version() const { return hero_look_version_; }
    // On the all-jobs mount (status 613, mount_body.hpp).
    [[nodiscard]] bool all_riding(std::uint32_t unit) const {
        const auto found = unit_statuses.find(unit);
        return found != unit_statuses.end() && found->second.contains(613);
    }

    // Chat: lines for the chat box (drained by the caller), what units said
    // over their heads, and the client's message table for ZC_MSG.
    struct Said {
        std::string text;
        ro::Rgba color;
        int filter = 0; // chat_filter::* (chat_tabs.hpp)
    };
    std::vector<Said> chat_lines;
    struct Speech {
        std::string text;
        double age_ms = 0;
    };
    std::map<std::uint32_t, Speech> speech;
    std::vector<std::string> messages;
    // NPC conversations: packets for the dialog window (drained by the caller).
    std::vector<ro::protocol::NpcDialog> dialogs;
    void talk(std::uint32_t npc) {
        if (!link_ || !initialized_ || dead_) return;
        send(ro::protocol::encode_contact_npc(npc));
        if (link_ && link_->trace) link_->trace("talk to " + std::to_string(npc));
    }
    void dialog_next(std::uint32_t npc) { if (link_) send(ro::protocol::encode_next_dialog(npc)); }
    // Closing the dialog or cancelling a menu also takes the NPC
    // illustration away (roBrowserLegacy NpcBox.js does the same).
    void dialog_close(std::uint32_t npc) {
        if (CoverageExtras::owns_dialog(npc)) return extras.choose(npc, 0xff); // coverage
        if (link_) send(ro::protocol::encode_close_dialog(npc));
        clear_cutin();
    }
    void dialog_choose(std::uint32_t npc, std::uint8_t choice) {
        if (CoverageExtras::owns_dialog(npc)) return extras.choose(npc, choice); // coverage
        if (link_) send(ro::protocol::encode_choose_menu(npc, choice));
        if (choice == 0xff) clear_cutin();
    }
    void clear_cutin() {
        if (cutin.image.empty()) return;
        cutin = {};
        ++cutin_version;
    }
    void dialog_number(std::uint32_t npc, std::int32_t value) {
        if (link_) send(ro::protocol::encode_input_number(npc, value));
    }
    void dialog_text(std::uint32_t npc, const std::string& value) {
        if (link_) send(ro::protocol::encode_input_text(npc, twro_text ? twro_text->answer(value) : value));
    }

    void say(const std::string& text) {
        if (!link_ || !initialized_ || text.empty()) return;
        send(ro::protocol::encode_chat(ticket_.character.name, text));
    }
    void whisper(const std::string& to, const std::string& text) {
        if (!link_ || !initialized_ || to.empty() || text.empty()) return;
        try {
            send(ro::protocol::encode_whisper(to, text));
            partials.sent_whisper(to, text); // partials: shown in the whisper box on ZC_ACK_WHISPER
            if (!partials.takes_whisper_from(to)) { // ui-polish: open1to1Stranger / Friend
                chat_lines.push_back({"（傳給 " + to + "）：" + text, ro::Rgba{255, 220, 120, 255}, chat_filter::whisper});
            }
        } catch (const ro::protocol::ProtocolError&) {
            chat_lines.push_back({"名字太長：" + to, ro::Rgba{255, 120, 120, 255}});
        }
    }

    // Skills the server listed (ZC_SKILLINFO_LIST and updates), by skill ID.
    [[nodiscard]] const std::map<std::uint16_t, ro::protocol::SkillEntry>& skills() const { return skills_; }
    [[nodiscard]] unsigned skills_version() const { return skills_version_; }
    // Skill names for status lines and traces.
    const ro::AppearanceDb* db = nullptr;
    // twRO Chinese monster and NPC names in place of rathena's English
    // (twro_text.hpp); null: names as sent.
    const TwroText* twro_text = nullptr;
    void set_twro_text(const TwroText& table, const World& world);
    [[nodiscard]] std::string skill_name(std::uint16_t id) const {
        if (const auto* info = db ? db->skill(id) : nullptr; info && !info->name.empty()) return info->name;
        if (const auto it = skills_.find(id); it != skills_.end() && !it->second.name.empty()) return it->second.name;
        return fallback_names::skill(id);
    }
    // A "+" in the skill window: CZ_UPGRADE_SKLVL.
    void upgrade_skill(std::uint16_t id) {
        if (link_ && initialized_) send(ro::protocol::encode_upgrade_skill(id));
    }
    // Uses a learned skill at its current level on a unit (CZ_USE_SKILL) or
    // a cell (CZ_USE_SKILL_TOGROUND).
    // Out of range, rathena drops the request (unit_skilluse_id2), unless
    // the character is walking: then it keeps it as a "step action" and
    // casts once in range (rathena/src/map/unit.cpp unit_walktoxy_timer). So
    // walk towards the target first and send the request right after.
    // level, range: an item skill's (ZC_AUTORUN_SKILL; entity-fx) instead of the learned one's.
    void use_skill(std::uint16_t id, std::uint32_t target, const Character& hero, const World& world,
                   std::uint16_t level = 0, int item_range = 0) {
        const auto it = skills_.find(id);
        const std::uint16_t use_level = level ? level : it == skills_.end() ? 0 : it->second.level;
        if (!link_ || !initialized_ || dead_ || !use_level) { // control (MCP-04): why it was not sent
            control_skill_attempt(id, target, std::nullopt, use_level, !link_ || !initialized_ ? "not_connected" : dead_ ? "dead" : "not_learned");
            return;
        }
        pending_ground_.reset(); // clientfix A: the latest request is what counts
        new_order();
        ++orders_.casts;
        if (hero.sitting) stand_up();
        // combo-window: a combo skill keeps the attack going and takes the
        // attacked unit as its target (rathena unit.cpp unit_skilluse_id2:
        // ud->target, "Stop attack on non-combo skills"); stopping it here
        // (CZ_CANCEL_LOCKON clears ud->target, unit_stop_attack) left
        // MO_COMBOFINISH and the kicks without a target.
        if (target_ && !combo_window::is_combo_skill(id)) {
            send(ro::protocol::encode_stop_attack());
            target_ = 0;
        }
        if (const auto actor = actors_.find(target); target != self() && actor != actors_.end()) {
            const auto there = actor->second.motion.cell;
            // The range as rathena's battle_check_range counts it for a
            // player (distance_client; skill_reach.hpp). The walk stops on
            // the first path cell in range, as roBrowserLegacy Skill.js
            // onUseSkill searches the path with the skill's range.
            const int range = item_range > 0 ? item_range : it == skills_.end() ? 1 : it->second.range;
            if (world.map && !skill_reach::in_range(hero.cell, there, range)) {
                const auto path = world.map->altitude.find_path(hero.cell, there);
                if (const auto goal = skill_reach::walk_goal(path, there, range)) move_to(*goal);
            }
        }
        // ChangeCart.onChangeCartSkill (Skill.js onUseSkill): the cart list.
        if (id == shop_enchant::mc_changecart && has_cart_) shop_enchant.change_cart_skill();
        send(ro::protocol::encode_use_skill(use_level, id, target));
        ++orders_.sent;
        control_skill_attempt(id, target, std::nullopt, use_level, nullptr); // control (MCP-04)
    }
    // clientfix A: out of range, rathena drops CZ_USE_SKILL_TOGROUND from a
    // character standing still (unit_skilluse_pos2, rathena/src/map/unit.cpp
    // "Check range and obstacle"); roBrowserLegacy Skill.js
    // onUseSkillToPos walks into range first and sends the skill when the
    // walk ends (MapEngine.js onWalkEnd). skill_reach.hpp picks the cell;
    // Online::update sends the skill (pending_ground_).
    void use_skill_ground(std::uint16_t id, ro::GridPoint cell, const Character& hero, const World& world,
                          std::uint16_t level = 0, int item_range = 0) {
        const auto it = skills_.find(id);
        const std::uint16_t use_level = level ? level : it == skills_.end() ? 0 : it->second.level;
        pending_ground_.reset(); // the latest request is what counts (MapControl.js clears moveAction)
        if (!link_ || !initialized_ || dead_ || !use_level) { // control (MCP-04): why it was not sent
            control_skill_attempt(id, 0, cell, use_level, !link_ || !initialized_ ? "not_connected" : dead_ ? "dead" : "not_learned");
            return;
        }
        new_order();
        ++orders_.casts;
        if (hero.sitting) stand_up();
        const int range = item_range > 0 ? item_range : it == skills_.end() ? 1 : it->second.range;
        if (world.map && !skill_reach::in_range(hero.cell, cell, range)) {
            if (const auto goal = ground_walk_goal(hero.cell, cell, range, world)) {
                pickup_ = 0;
                if (target_) stop_attack(); // a walk ends the attack (request_move)
                move_to(*goal);
                pending_ground_ = PendingGround{id, use_level, cell, 0, {}};
                return;
            }
            // Skill.js onUseSkillToPos: "Can't attack to this point" (no
            // path) sends nothing.
            status_ = "no path into range";
            control_skill_attempt(id, 0, cell, use_level, "no_path");
            return;
        }
        send_skill_ground(id, use_level, cell);
    }
    // clientfix A: a ground skill waiting for the walk into range.
    [[nodiscard]] bool ground_skill_pending() const { return pending_ground_.has_value(); }
    // Units casting a skill (ZC_USESKILL_ACK) until it lands or is cancelled.
    struct Cast {
        std::uint16_t skill = 0;
        double elapsed_ms = 0, total_ms = 0;
    };
    std::map<std::uint32_t, Cast> casts;
    // combo-window: the hero's last combo window (ZC_COMBODELAY, or a
    // Taekwon kick made ready; combo_window.hpp).
    combo_window::Window hero_combo;

    // Everything the server reported about the character (status window, HUD).
    [[nodiscard]] const CharacterSheet& sheet() const { return sheet_; }
    // A "+" in the status window: CZ_STATUS_CHANGE for one point.
    void status_up(std::uint16_t id) {
        if (!link_ || !initialized_) return;
        // mechanics: POW..CRT go as CZ_ADVANCED_STATUS_CHANGE (trait_panel.hpp).
        send(trait_panel::is_trait(id) ? trait_panel::encode_trait_up(id, 1) : ro::protocol::encode_status_up(id, 1));
    }

    // After death: back to the save point (CZ_RESTART 0).
    void respawn() {
        if (link_ && dead_) send(ro::protocol::encode_restart(0));
    }

    // Handles every packet that has arrived. map_change is called with the
    // new map name before the hero is placed on it.
    void update(World& world, Character& hero, const MapChange& map_change);

private:
    // A failed send is noted and the link dropped at the end of update()
    // (handle() keeps using link_), instead of throwing out of an input
    // handler; the reconnect takes over from there.
    void send(const ro::protocol::Bytes& packet) {
        if (!link_ || !send_error_.empty()) return;
        if (sent_ids && packet.size() >= 2) {
            sent_ids->push_back(std::uint16_t(packet[0] | packet[1] << 8));
        }
        try {
            link_->send(packet);
        } catch (const std::exception& error) {
            send_error_ = error.what();
        }
    }
    void new_order() {
        ++orders_.given;
        orders_.chase_given_up = false;
    }
    // Every sit or stand request stops a walk on the server
    // (clif_parse_ActionRequest_sub calls unit_stop_walking), so a second
    // stand sent before the first is answered would cancel the move that
    // follows it. Send one until the answer arrives (or 2 seconds pass,
    // in case the server refused it without a reply).
    void stand_up() {
        const auto now = ro::net::Clock::now();
        if (stand_pending_ && now - stand_sent_ < std::chrono::seconds(2)) return;
        send(ro::protocol::encode_sit(false));
        stand_pending_ = true;
        stand_sent_ = now;
    }
    void move_to(ro::GridPoint goal) {
        send(ro::protocol::encode_request_move({std::uint16_t(goal.x), std::uint16_t(goal.y)}));
        mouse_walk::trace().note(double(SDL_GetTicksNS()) / 1e6,
                                 "send move " + std::to_string(goal.x) + "," + std::to_string(goal.y)); // mouse-walk
        awaiting_move_ = true;
        move_sent_ = ro::net::Clock::now();
    }
    // clientfix A: CZ_USE_SKILL_TOGROUND and its control event.
    void send_skill_ground(std::uint16_t id, std::uint16_t level, ro::GridPoint cell) {
        send(ro::protocol::encode_use_skill_ground(level, id, {std::uint16_t(cell.x), std::uint16_t(cell.y)}));
        ++orders_.sent;
        control_skill_attempt(id, 0, cell, level, nullptr); // control (MCP-04)
    }
    // clientfix A: the cell to walk to so cell is within range, on a path
    // to the cell itself or, when that cell cannot be walked to, to the
    // nearest cell within range that can (skill_reach.hpp).
    static std::optional<ro::GridPoint> ground_walk_goal(ro::GridPoint from, ro::GridPoint cell, int range,
                                                         const World& world) {
        const auto& gat = world.map->altitude;
        auto path = gat.find_path(from, cell);
        if (path.empty()) {
            int tries = 0;
            for (const auto spot : skill_reach::cells_in_range(cell, range, from)) {
                if (spot.x >= gat.width() || spot.y >= gat.height()) continue;
                if (++tries > 25) break; // A* per try; inference: enough for a wall's edge
                path = gat.find_path(from, spot);
                if (!path.empty()) break;
            }
        }
        return skill_reach::walk_goal(path, cell, range);
    }
    struct PendingGround {
        std::uint16_t skill = 0, level = 0;
        ro::GridPoint cell{};
        int walks = 0; // more walks when the target was over 30 cells away
        std::optional<ro::net::Clock::time_point> idle_since;
    };
    std::optional<PendingGround> pending_ground_;
    void send_pickup(std::uint32_t id) {
        if (!requested_.insert(id).second) return;
        send(ro::protocol::encode_pickup(id));
        ++orders_.sent;
        last_pickup_ = id;
    }
    static bool in_reach(ro::GridPoint from, ro::protocol::Cell to) {
        return std::max(std::abs(int(from.x) - int(to.x)), std::abs(int(from.y) - int(to.y))) <= 2;
    }
    Character* body_of(std::uint32_t id, Character& hero) {
        if (id == self()) return &hero;
        const auto it = actors_.find(id);
        return it == actors_.end() ? nullptr : &it->second.motion;
    }

    void handle(const ro::protocol::Bytes& packet, World& world, Character& hero, const MapChange& map_change);
    // The packets no handler file registers: offered to the modules in order
    // (the old switch's default:).
    void handle_unclaimed(const ro::protocol::Bytes& packet, World& world, Character& hero, const MapChange& map_change);

    // refactor stage B: the handler files (online_*.cpp), each with its
    // register_*_handlers() called from dispatcher(). RO_ONLINE_HANDLER is the
    // handler signature, RO_ONLINE_PACKET adds one to the table.
#define RO_ONLINE_HANDLER(name)     void name(const ro::protocol::Bytes& packet, World& world, Character& hero, const MapChange& map_change)
#define RO_ONLINE_PACKET(table, id, method, file)                                                                (table).add(                                                                                                     id,                                                                                                          [](Online& online, const ro::protocol::Bytes& packet, World& world, Character& hero,                            const MapChange& map_change) { online.method(packet, world, hero, map_change); },                        #id, file)
    // online_session.cpp: 連線、進圖、換圖
    static void register_session_handlers(Dispatcher& table);
    RO_ONLINE_HANDLER(on_zc_aid);
    RO_ONLINE_HANDLER(on_zc_notify_time);
    RO_ONLINE_HANDLER(on_zc_accept_enter);
    RO_ONLINE_HANDLER(on_zc_npcack_mapmove);
    RO_ONLINE_HANDLER(on_zc_refuse_enter);
    RO_ONLINE_HANDLER(on_sc_notify_ban);
    // online_units.cpp: 移動、單位出現與消失、攻擊、外觀、單位效果
    static void register_units_handlers(Dispatcher& table);
    RO_ONLINE_HANDLER(on_zc_notify_playermove);
    RO_ONLINE_HANDLER(on_zc_stopmove);
    RO_ONLINE_HANDLER(on_zc_unit_idle);
    RO_ONLINE_HANDLER(on_0x0229);
    RO_ONLINE_HANDLER(on_zc_msg_state_change);
    RO_ONLINE_HANDLER(on_zc_ack_reqnameall2);
    RO_ONLINE_HANDLER(on_zc_notify_vanish);
    RO_ONLINE_HANDLER(on_zc_notify_act);
    RO_ONLINE_HANDLER(on_zc_attack_failure_for_distance);
    RO_ONLINE_HANDLER(on_zc_attack_range);
    RO_ONLINE_HANDLER(on_zc_change_direction);
    RO_ONLINE_HANDLER(on_zc_notify_effect);
    RO_ONLINE_HANDLER(on_zc_spirits);
    RO_ONLINE_HANDLER(on_zc_spirits_attribute);
    RO_ONLINE_HANDLER(on_zc_soulenergy);
    RO_ONLINE_HANDLER(on_zc_notify_effect2);
    RO_ONLINE_HANDLER(on_zc_emotion);
    RO_ONLINE_HANDLER(on_zc_resurrection);
    RO_ONLINE_HANDLER(on_zc_sprite_change);
    RO_ONLINE_HANDLER(on_zc_hp_info);
    RO_ONLINE_HANDLER(on_zc_summon_hp_init);
    RO_ONLINE_HANDLER(on_zc_summon_hp_update);
    RO_ONLINE_HANDLER(on_zc_target_spirits);
    RO_ONLINE_HANDLER(on_zc_roserver_boss_marks); // boss55
    // online_character.cpp: 角色數值、熱鍵、回復
    static void register_character_handlers(Dispatcher& table);
    RO_ONLINE_HANDLER(on_zc_par_change);
    RO_ONLINE_HANDLER(on_zc_status);
    RO_ONLINE_HANDLER(on_zc_couplestatus);
    RO_ONLINE_HANDLER(on_zc_status_change_ack);
    RO_ONLINE_HANDLER(on_zc_shortcut_key_list);
    RO_ONLINE_HANDLER(on_zc_recovery);
    // online_items.cpp: 地上物品、背包、裝備
    static void register_items_handlers(Dispatcher& table);
    RO_ONLINE_HANDLER(on_zc_item_entry);
    RO_ONLINE_HANDLER(on_zc_item_disappear);
    RO_ONLINE_HANDLER(on_zc_item_pickup_ack);
    RO_ONLINE_HANDLER(on_zc_inventory_start);
    RO_ONLINE_HANDLER(on_zc_inventory_itemlist_normal);
    RO_ONLINE_HANDLER(on_zc_inventory_end);
    RO_ONLINE_HANDLER(on_zc_item_throw_ack);
    RO_ONLINE_HANDLER(on_zc_use_item_ack);
    RO_ONLINE_HANDLER(on_zc_req_wear_equip_ack);
    RO_ONLINE_HANDLER(on_zc_req_takeoff_equip_ack);
    RO_ONLINE_HANDLER(on_zc_equip_arrow);
    // online_storage.cpp: 手推車、倉庫
    static void register_storage_handlers(Dispatcher& table);
    RO_ONLINE_HANDLER(on_zc_add_item_to_cart);
    RO_ONLINE_HANDLER(on_zc_delete_item_from_cart);
    RO_ONLINE_HANDLER(on_zc_notify_cartitem_countinfo);
    RO_ONLINE_HANDLER(on_zc_cartoff);
    RO_ONLINE_HANDLER(on_zc_ack_additem_to_cart);
    RO_ONLINE_HANDLER(on_zc_add_item_to_store);
    RO_ONLINE_HANDLER(on_zc_delete_item_from_store);
    RO_ONLINE_HANDLER(on_zc_notify_storeitem_countinfo);
    RO_ONLINE_HANDLER(on_zc_close_store);
    // online_vending.cpp: 擺攤、收購攤、攤販搜尋
    static void register_vending_handlers(Dispatcher& table);
    RO_ONLINE_HANDLER(on_zc_open_search_store_info);
    RO_ONLINE_HANDLER(on_zc_search_store_info_ack);
    RO_ONLINE_HANDLER(on_zc_search_store_info_failed);
    RO_ONLINE_HANDLER(on_zc_ssilist_item_click_ack);
    RO_ONLINE_HANDLER(on_zc_open_buying_store);
    RO_ONLINE_HANDLER(on_zc_failed_open_buying_store);
    RO_ONLINE_HANDLER(on_zc_myitemlist_buying_store);
    RO_ONLINE_HANDLER(on_zc_buying_store_entry);
    RO_ONLINE_HANDLER(on_zc_disappear_buying_store_entry);
    RO_ONLINE_HANDLER(on_zc_ack_itemlist_buying_store);
    RO_ONLINE_HANDLER(on_zc_update_item_from_buying_store2);
    RO_ONLINE_HANDLER(on_zc_item_delete_buying_store);
    RO_ONLINE_HANDLER(on_zc_failed_trade_buying_store_to_buyer);
    RO_ONLINE_HANDLER(on_zc_failed_trade_buying_store_to_seller);
    RO_ONLINE_HANDLER(on_zc_openstore);
    RO_ONLINE_HANDLER(on_zc_store_entry);
    RO_ONLINE_HANDLER(on_zc_disappear_entry);
    RO_ONLINE_HANDLER(on_zc_ack_openstore2);
    RO_ONLINE_HANDLER(on_zc_pc_purchase_myitemlist);
    RO_ONLINE_HANDLER(on_zc_pc_purchase_itemlist_frommc);
    RO_ONLINE_HANDLER(on_zc_deleteitem_from_mcstore2);
    RO_ONLINE_HANDLER(on_zc_pc_purchase_result_frommc);
    // online_party.cpp: 隊伍
    static void register_party_handlers(Dispatcher& table);
    RO_ONLINE_HANDLER(on_zc_ack_make_group);
    RO_ONLINE_HANDLER(on_zc_group_list);
    RO_ONLINE_HANDLER(on_zc_add_member_to_group);
    RO_ONLINE_HANDLER(on_zc_delete_member_from_group);
    RO_ONLINE_HANDLER(on_zc_notify_hp_to_groupm);
    RO_ONLINE_HANDLER(on_zc_notify_memberinfo_to_groupm);
    RO_ONLINE_HANDLER(on_zc_party_join_req);
    RO_ONLINE_HANDLER(on_zc_party_join_req_ack);
    RO_ONLINE_HANDLER(on_zc_notify_chat_party);
    RO_ONLINE_HANDLER(on_zc_notify_position_to_groupm);
    // online_guild.cpp: 公會
    static void register_guild_handlers(Dispatcher& table);
    RO_ONLINE_HANDLER(on_zc_result_make_guild);
    RO_ONLINE_HANDLER(on_zc_ack_ban_guild);
    RO_ONLINE_HANDLER(on_zc_ack_disorganize_guild_result);
    RO_ONLINE_HANDLER(on_zc_update_gdid);
    RO_ONLINE_HANDLER(on_zc_guild_info);
    RO_ONLINE_HANDLER(on_zc_membermgr_info);
    RO_ONLINE_HANDLER(on_zc_guild_emblem_img);
    RO_ONLINE_HANDLER(on_zc_change_guild);
    RO_ONLINE_HANDLER(on_zc_myguild_basic_info);
    RO_ONLINE_HANDLER(on_zc_req_ally_guild);
    RO_ONLINE_HANDLER(on_zc_ack_req_ally_guild);
    RO_ONLINE_HANDLER(on_zc_ack_req_hostile_guild);
    RO_ONLINE_HANDLER(on_zc_delete_related_guild);
    RO_ONLINE_HANDLER(on_zc_guild_skillinfo);
    RO_ONLINE_HANDLER(on_zc_position_id_name_info);
    RO_ONLINE_HANDLER(on_zc_position_info);
    RO_ONLINE_HANDLER(on_zc_ack_req_change_members);
    RO_ONLINE_HANDLER(on_zc_update_charstat);
    RO_ONLINE_HANDLER(on_zc_guild_notice);
    RO_ONLINE_HANDLER(on_zc_req_join_guild);
    RO_ONLINE_HANDLER(on_zc_ack_req_join_guild);
    RO_ONLINE_HANDLER(on_zc_ack_leave_guild);
    RO_ONLINE_HANDLER(on_zc_guild_chat);
    // online_friends.cpp: 好友
    static void register_friends_handlers(Dispatcher& table);
    RO_ONLINE_HANDLER(on_zc_friends_list);
    RO_ONLINE_HANDLER(on_zc_friends_state);
    RO_ONLINE_HANDLER(on_zc_req_add_friends);
    RO_ONLINE_HANDLER(on_zc_add_friends_list);
    RO_ONLINE_HANDLER(on_zc_delete_friends);
    // online_chat.cpp: 聊天、密語、系統訊息、聊天室
    static void register_chat_handlers(Dispatcher& table);
    RO_ONLINE_HANDLER(on_zc_room_newentry);
    RO_ONLINE_HANDLER(on_zc_destroy_room);
    RO_ONLINE_HANDLER(on_zc_ack_create_chatroom);
    RO_ONLINE_HANDLER(on_zc_refuse_enter_room);
    RO_ONLINE_HANDLER(on_zc_enter_room);
    RO_ONLINE_HANDLER(on_zc_member_newentry);
    RO_ONLINE_HANDLER(on_zc_notify_chat);
    RO_ONLINE_HANDLER(on_zc_whisper);
    RO_ONLINE_HANDLER(on_zc_ack_whisper);
    RO_ONLINE_HANDLER(on_zc_msg);
    // online_trade.cpp: 交易
    static void register_trade_handlers(Dispatcher& table);
    RO_ONLINE_HANDLER(on_zc_req_exchange_item);
    RO_ONLINE_HANDLER(on_zc_ack_exchange_item);
    RO_ONLINE_HANDLER(on_zc_add_exchange_item);
    RO_ONLINE_HANDLER(on_zc_ack_add_exchange_item);
    RO_ONLINE_HANDLER(on_zc_conclude_exchange_item);
    RO_ONLINE_HANDLER(on_zc_cancel_exchange_item);
    RO_ONLINE_HANDLER(on_zc_exec_exchange_item);
    // online_skills.cpp: 技能、地面技能單位
    static void register_skills_handlers(Dispatcher& table);
    RO_ONLINE_HANDLER(on_zc_ack_touseskill);
    RO_ONLINE_HANDLER(on_zc_skill_entry5);
    RO_ONLINE_HANDLER(on_zc_update_mapinfo);
    RO_ONLINE_HANDLER(on_zc_skill_disappear);
    RO_ONLINE_HANDLER(on_zc_skillinfo_list);
    RO_ONLINE_HANDLER(on_zc_add_skill);
    RO_ONLINE_HANDLER(on_zc_skillinfo_delete);
    RO_ONLINE_HANDLER(on_zc_useskill_ack);
    RO_ONLINE_HANDLER(on_zc_notify_skill);
    RO_ONLINE_HANDLER(on_zc_use_skill);
    RO_ONLINE_HANDLER(on_zc_notify_groundskill);
    RO_ONLINE_HANDLER(on_zc_dispel);
    RO_ONLINE_HANDLER(on_zc_skill_postdelay);
    RO_ONLINE_HANDLER(on_zc_combodelay);
    // online_npc.cpp: NPC 對話、NPC 商店、NPC 音樂與圖片、小地圖標記
    static void register_npc_handlers(Dispatcher& table);
    RO_ONLINE_HANDLER(on_zc_compass);
    RO_ONLINE_HANDLER(on_zc_show_image);
    RO_ONLINE_HANDLER(on_zc_select_dealtype);
    RO_ONLINE_HANDLER(on_zc_pc_purchase_itemlist);
    RO_ONLINE_HANDLER(on_zc_pc_sell_itemlist);
    RO_ONLINE_HANDLER(on_zc_pc_purchase_result);
    RO_ONLINE_HANDLER(on_zc_pc_sell_result);
    RO_ONLINE_HANDLER(on_zc_say_dialog);
    RO_ONLINE_HANDLER(on_npc_media_zc_play_npc_bgm);
    // refactor stage B: end of handler declarations

    // entity-fx: what EntityFx made of a packet (entity_fx.hpp).
    void apply_fx(World& world, Character& hero, const MapChange& map_change);
    // Keeps the server's name in server_name and shows twRO's Chinese name
    // for monsters (by class) and NPCs (by map, cell and name) when known.
    void localize_name(const World& world, Actor& actor) const;

    // Bag changes after identify, card and refine answers (window_data.hpp).
    void apply_window_edits() {
        for (const auto& edit : window_data.take_inventory_edits()) {
            if (apply_edit(inventory_, edit)) ++inventory_version_;
        }
    }

    // final-polish: start a walk the server began earlier part way along
    // (EntityWalk.js computeWalkStartTick, estimatePathDuration).
    void skip_walk(Character& who, std::uint32_t move_start_time, bool player_like, double cap_ms = -1) const {
        if (!who.walking() || !server_clock.known()) return;
        double path_ms = 0;
        for (std::size_t i = who.step; i + 1 < who.path.size(); ++i) {
            const bool diagonal = who.path[i].x != who.path[i + 1].x && who.path[i].y != who.path[i + 1].y;
            path_ms += diagonal ? who.speed * 14 / 10 : who.speed;
        }
        const double max_ms = player_like ? path_ms : std::min(path_ms, who.speed);
        double skip = walk_skip_ms(server_clock.now(double(SDL_GetTicks())), move_start_time, path_ms, max_ms);
        if (cap_ms >= 0) skip = std::min(skip, cap_ms); // mouse-walk
        if (skip > 0) who.update(skip);
    }

    // rathena walks the path its own search found; repeat that search so the
    // doll follows the same cells, falling back to a straight teleport.
    static void walk(const World& world, Character& who, ro::protocol::Cell from, ro::protocol::Cell to) {
        // mouse-walk: from the cell the unit stands on when it is within 16
        // cells of the server's start (EntityWalk.js walkTo), so a walk taken
        // over mid-step goes on from where it is drawn.
        std::vector<ro::GridPoint> path;
        if (who.x > 0 || who.z > 0) {
            const auto here = mouse_walk::cell_at(who.x, who.z, cell_size);
            if (std::hypot(double(here.x) - from.x, double(here.y) - from.y) <= 16) {
                path = world.map->altitude.find_path(here, grid(to), ro::PathRules::rathena);
            }
        }
        if (path.empty()) path = world.map->altitude.find_path(grid(from), grid(to), ro::PathRules::rathena);
        if (path.empty()) path = world.map->altitude.find_path(grid(from), grid(to));
        if (path.size() < 2) {
            who.stop(grid(to));
            return;
        }
        who.walk(std::move(path));
    }

public:
    // Units whose look changed since the last call; the caller resolves them
    // (it owns the appearance table and the file system).
    std::vector<std::uint32_t> resolve_pending_;
    std::vector<ro::protocol::Hotkey> hotkeys_ = std::vector<ro::protocol::Hotkey>(ro::protocol::hotkeys_per_tab);
    bool storage_open_ = false;
    bool has_cart_ = false;
    std::map<std::uint16_t, ro::protocol::InventoryItem> cart_;
    unsigned cart_version_ = 0;
    ro::protocol::CartCount cart_count_;
    std::map<std::uint16_t, ro::protocol::InventoryItem> storage_;
    unsigned storage_version_ = 0;
    std::string storage_name_;
    ro::protocol::StorageCount storage_count_;
    int hotkey_row_ = 0;
    ro::protocol::Look hero_look_;
    unsigned hero_look_version_ = 0;
    bool hero_look_set_ = false;

private:
    std::map<std::uint32_t, FloorItem> items_;
    std::map<std::uint16_t, ro::protocol::InventoryItem> inventory_;
    unsigned inventory_version_ = 0;
    CharacterSheet sheet_;
    std::map<std::uint16_t, ro::protocol::SkillEntry> skills_;
    unsigned skills_version_ = 0;
    std::int64_t weight_ = 0, max_weight_ = 0;
    bool inventory_loading_ = false;
    std::uint32_t pickup_ = 0, last_pickup_ = 0;
    Orders orders_;
    std::set<std::uint32_t> requested_; // pickups sent and not yet answered by the item vanishing
    ro::net::Ticket ticket_;
    std::int64_t hp_ = 0, max_hp_ = 0;
    std::uint32_t target_ = 0;
    int chase_tries_ = 0;
    bool chase_pending_ = false, awaiting_move_ = false, dead_ = false, stand_pending_ = false;
    mouse_walk::RoundTrip round_trip_; // mouse-walk: caps the hero's walk fast-forward
    std::int16_t attack_range_ = 1;
    ro::net::Clock::time_point move_sent_{}, stand_sent_{};
    std::unique_ptr<ro::net::Connection> link_;
    std::map<std::uint32_t, Actor> actors_;
    std::set<std::uint32_t> names_asked_;
    bool initialized_ = false;
    ro::net::Clock::time_point next_time_sync_{}, ready_at_{};
    std::optional<unsigned> load_property_; // loading again, on this map or the next: world_info.pvp_version before the answer
    std::string status_;
public:
    // control (docs/2-dev/21-client/215-mcp-checklist.md MCP-04): skill events go here when set (ClientApp::init_control).
    control::EventLog* control_log = nullptr;
    std::uint64_t control_frame = 0; // the game frame, for the events (ClientApp::run_control)
    // agent: what the packets said, for the plugin host (game_api/event_feed.hpp). SnapshotReader sets the
    // three together while a host runs; all null otherwise, and every handler hook is `if (feed) tap()...`.
    game_api::EventFeed* feed = nullptr;
    game_api::UnitKeys *unit_keys = nullptr, *floor_keys = nullptr;
    [[nodiscard]] game_api::FeedWriter tap() const {
        return {*feed, *unit_keys, *floor_keys, self(), double(SDL_GetTicks())};
    }
    // agent: the IDs of the packets sent while this is set (app/player_input.hpp: what the player's own
    // clicks and keys asked for); null otherwise.
    std::vector<std::uint16_t>* sent_ids = nullptr;
    [[nodiscard]] int attack_range() const { return attack_range_; }
    [[nodiscard]] bool entered_map() const { return initialized_; }
    [[nodiscard]] bool bag_loading() const { return inventory_loading_; }
    // online_control.cpp: a record entry; a skill the hero asked for
    // (refused: why the client did not send it); a server answer about a
    // skill (final: the request's last answer).
    void control_note(const char* type, control::Json data);
    void control_skill_attempt(std::uint16_t skill, std::uint32_t target, std::optional<ro::GridPoint> cell,
                               std::uint16_t level, const char* refused);
    void control_skill_event(const char* type, std::uint16_t skill, std::uint32_t source, bool final, control::Json data);
private:
    struct ControlAction {
        std::uint64_t id = 0;
        std::uint16_t skill = 0;
        double sent_ms = 0;
        bool done = false;
        double done_ms = 0;
    };
    std::vector<ControlAction> control_actions_;
    std::uint64_t control_next_action_ = 0;
    std::uint16_t control_casting_ = 0; // the hero's skill being cast (ZC_DISPEL names no skill)
    std::uint8_t ban_code_ = 0;
    std::string send_error_;
    // refactor stage C: the module adapters (client_modules.cpp).
    friend struct ModuleAccess;
};

} // namespace client
