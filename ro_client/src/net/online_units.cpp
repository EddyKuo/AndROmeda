// Online packet handlers: 移動、單位出現與消失、攻擊、外觀、單位效果 (refactor stage B). The cases were moved
// unchanged out of the switch in Online::handle(); a `break` that left the
// switch is now `return`. Registered in register_units_handlers().
#include "net/online.hpp"
#include "skills/skill_flow.hpp"
#include "net/online_localize.hpp"
#include "world/camera_rig.hpp" // hd2d: hit_trauma
#include "world/hit_timing.hpp" // float57: number and death timing
#include "world/mount_body.hpp"
#include "skills/skill_reach.hpp"
#include "skills/status_icons.hpp"
#include "ro/packets_gen.hpp"
#include "world/invisible_units.hpp"

namespace client {

void Online::register_units_handlers(Dispatcher& table) {
    using namespace ro::protocol;
    constexpr const char* here = "online_units.cpp";
    RO_ONLINE_PACKET(table, zc_notify_playermove, on_zc_notify_playermove, here);
    RO_ONLINE_PACKET(table, zc_stopmove, on_zc_stopmove, here);
    RO_ONLINE_PACKET(table, zc_unit_idle, on_zc_unit_idle, here);
    RO_ONLINE_PACKET(table, zc_unit_spawn, on_zc_unit_idle, here);
    RO_ONLINE_PACKET(table, zc_unit_walking, on_zc_unit_idle, here);
    RO_ONLINE_PACKET(table, 0x0229, on_0x0229, here);
    RO_ONLINE_PACKET(table, zc_msg_state_change, on_zc_msg_state_change, here);
    RO_ONLINE_PACKET(table, zc_msg_state_change2, on_zc_msg_state_change, here);
    RO_ONLINE_PACKET(table, zc_efst_set_enter, on_zc_msg_state_change, here);
    RO_ONLINE_PACKET(table, zc_ack_reqnameall2, on_zc_ack_reqnameall2, here);
    RO_ONLINE_PACKET(table, zc_notify_vanish, on_zc_notify_vanish, here);
    RO_ONLINE_PACKET(table, zc_notify_act, on_zc_notify_act, here);
    RO_ONLINE_PACKET(table, zc_attack_failure_for_distance, on_zc_attack_failure_for_distance, here);
    RO_ONLINE_PACKET(table, zc_attack_range, on_zc_attack_range, here);
    RO_ONLINE_PACKET(table, zc_change_direction, on_zc_change_direction, here);
    RO_ONLINE_PACKET(table, zc_notify_effect, on_zc_notify_effect, here);
    RO_ONLINE_PACKET(table, zc_spirits, on_zc_spirits, here);
    RO_ONLINE_PACKET(table, zc_spirits2, on_zc_spirits, here);
    RO_ONLINE_PACKET(table, zc_spirits_attribute, on_zc_spirits_attribute, here);
    constexpr auto zc_soulenergy = gen::ZcSoulenergy::id;
    RO_ONLINE_PACKET(table, zc_soulenergy, on_zc_soulenergy, here);
    RO_ONLINE_PACKET(table, zc_notify_effect2, on_zc_notify_effect2, here);
    RO_ONLINE_PACKET(table, zc_notify_effect3, on_zc_notify_effect2, here);
    RO_ONLINE_PACKET(table, zc_emotion, on_zc_emotion, here);
    RO_ONLINE_PACKET(table, zc_resurrection, on_zc_resurrection, here);
    RO_ONLINE_PACKET(table, zc_sprite_change, on_zc_sprite_change, here);
    RO_ONLINE_PACKET(table, zc_hp_info, on_zc_hp_info, here);
    // Generated from protocol/packets.yaml (ro/packets_gen.hpp).
    constexpr auto zc_summon_hp_init = gen::ZcSummonHpInit::id;
    constexpr auto zc_summon_hp_update = gen::ZcSummonHpUpdate::id;
    constexpr auto zc_target_spirits = gen::ZcTargetSpirits::id;
    RO_ONLINE_PACKET(table, zc_summon_hp_init, on_zc_summon_hp_init, here);
    RO_ONLINE_PACKET(table, zc_summon_hp_update, on_zc_summon_hp_update, here);
    RO_ONLINE_PACKET(table, zc_target_spirits, on_zc_target_spirits, here);
    constexpr auto zc_roserver_boss_marks = gen::ZcRoserverBossMarks::id; // boss55: ro_server only
    RO_ONLINE_PACKET(table, zc_roserver_boss_marks, on_zc_roserver_boss_marks, here);
}

RO_ONLINE_HANDLER(Online::on_zc_notify_playermove) {
    using namespace ro::protocol;
    const auto move = decode_player_move(packet);
    if (link_->trace) {
        link_->trace("move (" + std::to_string(move.from.x) + ", " + std::to_string(move.from.y) + ") -> (" +
                     std::to_string(move.to.x) + ", " + std::to_string(move.to.y) + ")");
    }
    // mouse-walk: rathena sends this as the walk starts, so it is
    // about half a round trip old (mouse_walk::RoundTrip).
    if (awaiting_move_) {
        round_trip_.observe(std::chrono::duration<double, std::milli>(ro::net::Clock::now() - move_sent_).count());
    }
    if (feed) tap().moved({move.from.x, move.from.y}, {move.to.x, move.to.y});
    const double skip_cap = round_trip_.skip_cap();
    awaiting_move_ = false;
    const double before_x = hero.x, before_z = hero.z; // mouse-walk: --walk-trace
    walk(world, hero, move.from, move.to);
    const double walk_x = hero.x, walk_z = hero.z;
    skip_walk(hero, move.start_time, true, skip_cap); // final-polish: EntityWalk.js computeWalkStartTick
    if (mouse_walk::trace().active()) {
        std::ostringstream line;
        line << "recv move " << move.from.x << ',' << move.from.y << " -> " << move.to.x << ',' << move.to.y
             << " start " << move.start_time << " server_now " << std::fixed << std::setprecision(1)
             << server_clock.now(double(SDL_GetTicks())) << " hero " << before_x << ',' << before_z
             << " after_walk " << walk_x << ',' << walk_z << " after_skip " << hero.x << ',' << hero.z;
        mouse_walk::trace().note(double(SDL_GetTicksNS()) / 1e6, line.str());
    }
}

RO_ONLINE_HANDLER(Online::on_zc_stopmove) {
    using namespace ro::protocol;
    const auto self = ticket_.login.account_id;
    const auto stop = decode_stop_move(packet);
    if (feed && stop.id == self) tap().stopped({stop.at.x, stop.at.y});
    if (stop.id == self) hero.stop(grid(stop.at));
    else if (const auto it = actors_.find(stop.id); it != actors_.end()) it->second.motion.stop(grid(stop.at));
}

// zc_unit_idle, zc_unit_spawn, zc_unit_walking
RO_ONLINE_HANDLER(Online::on_zc_unit_idle) {
    using namespace ro::protocol;
    const auto self = ticket_.login.account_id;
    auto unit = decode_unit_entry(packet);
    if (unit.id == self) return;
    // Entity.js: a player entering by warp or login (NEWENTRY, not
    // hidden) gets EF_ENTRY2; a warp portal (job 45) its endless
    // EF_WARPZONE2.
    constexpr std::uint32_t hidden = 0x2 | 0x4 | 0x40; // hide, cloak, invisible
    const bool appeared = !actors_.contains(unit.id);
    if (packet_id(packet) == zc_unit_spawn && UnitKind(unit.kind) == UnitKind::player && !(unit.option & hidden)) {
        effect_events.push_back({"344", unit.id});
    }
    if (appeared && unit.look.job == 45) effect_events.push_back({"321", unit.id, {}, 0, 0, true, unit.id});
    if (feed) tap().unit_seen(unit.id);
    auto& actor = actors_[unit.id];
    const bool new_look = !actor.doll || !(actor.info.look == unit.look);
    actor.remove_in_ms = -1;
    actor.remove_delay_ms = 0; // skill-motion: a fade (re-entry) stops
    actor.dying = false;
    actor.motion.act.reset();
    actor.motion.sitting = unit.state == unit_sitting;
    if (unit.state == unit_dead) actor.motion.die(8, 4);
    actor.info = std::move(unit);
    // A summon's HP bar (ZC_SUMMON_HP_INIT) outlives a unit packet that has no HP.
    if (const auto bar = summon_hp.find(actor.info.id); bar != summon_hp.end()) {
        actor.info.hp = bar->second.hp;
        actor.info.max_hp = bar->second.max_hp;
    }
    localize_name(world, actor);
    actor.motion.speed = actor.info.speed ? actor.info.speed : walk_ms;
    actor.motion.direction = sprite_direction(actor.info.direction);
    if (actor.info.walking_to) {
        walk(world, actor.motion, actor.info.at, *actor.info.walking_to);
        // final-polish: computeWalkStartTick; players, pets, homunculi and
        // mercenaries up to the whole walk, others one step (推論: unit
        // types 7, 8, 9 are rathena BL_PET, BL_HOM, BL_MER).
        const auto kind = actor.info.kind;
        skip_walk(actor.motion, actor.info.move_start_time, kind == 0 || kind == 7 || kind == 8 || kind == 9);
    } else {
        actor.motion.stop(grid(actor.info.at));
    }
    if (new_look) {
        actor.doll.reset();
        resolve_pending_.push_back(actor.info.id);
    }
    // Players: ask once for their party and guild names.
    if (UnitKind(actor.info.kind) == UnitKind::player && names_asked_.insert(actor.info.id).second) {
        send(ro::protocol::encode_name_request(actor.info.id));
    }
}

RO_ONLINE_HANDLER(Online::on_0x0229) {
    using namespace ro::protocol;
    const auto self = ticket_.login.account_id;
    const auto state = decode_unit_state(packet);
    // mount_body.hpp: a mount or outfit bit changes the drawn body.
    const auto body_changed = [](std::uint32_t was, std::uint32_t now) {
        return ((was ^ now) & mount_body::body_options) != 0;
    };
    // option_effects.hpp: Sight and Ruwach show an effect while their bit is on.
    const auto option_effects_from = [&](std::uint32_t was) {
        for (const auto& entry : option_effects::started(was, state.option)) {
            effect_events.push_back({std::to_string(entry.effect), state.id, {}, 0, 0, true, state.id,
                                     option_effects::token(entry.bit)});
        }
    };
    if (state.id == self) {
        option_effects_from(self_state.option);
        if (body_changed(self_state.option, state.option)) ++hero_look_version_;
        self_state = state;
    } else if (const auto it = actors_.find(state.id); it != actors_.end()) {
        option_effects_from(it->second.info.option);
        if (body_changed(it->second.info.option, state.option)) resolve_pending_.push_back(state.id);
        it->second.info.body_state = state.body_state;
        it->second.info.health_state = state.health_state;
        it->second.info.option = state.option;
        // Stone, freeze, stun and sleep: the hit before it stopped the unit on the server, which says nothing
        // (unit_set_walkdelay, USW_MOVE_FULL_CELL). Drawn walking on, it would be cells away from where it is hit.
        auto& motion = it->second.motion;
        if (state.body_state >= 1 && state.body_state <= 4 && motion.walking()) {
            motion.stop(mouse_walk::cell_at(motion.x, motion.z, cell_size));
        }
    }
    if (link_->trace) {
        link_->trace("state " + std::to_string(state.id) + " body " + std::to_string(state.body_state) +
                     " health " + std::to_string(state.health_state) + " option " + std::to_string(state.option));
    }
}

// zc_msg_state_change, zc_msg_state_change2, zc_efst_set_enter
RO_ONLINE_HANDLER(Online::on_zc_msg_state_change) {
    using namespace ro::protocol;
    const auto self = ticket_.login.account_id;
    const auto icon = decode_status_icon(packet);
    if (feed && unit_statuses[icon.id].contains(icon.type) != icon.on) tap().status(icon.id, icon.type, icon.on);
    {
        // StatusEffects.js: start effects each time the status starts;
        // loop effects once, until the status ends.
        auto& on = unit_statuses[icon.id];
        const bool was_on = on.contains(icon.type);
        if (icon.on) on.insert(icon.type);
        else on.erase(icon.type);
        // The all-jobs mount swaps the body (mount_body.hpp; rustnarok-client
        // events.rs ALL_RIDING, roBrowserLegacy Entity.js allRidingState).
        if (icon.type == mount_body::efst_all_riding && was_on != icon.on) {
            if (icon.id == self) ++hero_look_version_;
            else if (actors_.contains(icon.id)) resolve_pending_.push_back(icon.id);
        }
        // The cooldown fan (cooldowns.hpp): the after-cast delay blocks every
        // skill; a reuse status started by an item carries its ID in val1.
        if (icon.id == self && icon.on && icon.remaining_ms) {
            const double now = double(SDL_GetTicks());
            if (icon.type == Cooldowns::efst_postdelay) cooldowns.global(double(icon.remaining_ms), now);
            else if (icon.val1 > 0) cooldowns.item_status(std::uint32_t(icon.val1), double(icon.remaining_ms), now);
        }
        // NV_TRICKDEAD: roBrowserLegacy src/Engine/MapEngine/Entity.js (case
        // StatusConst.TRICKDEAD) plays DIE once and keeps its last frame while
        // EFST_TRICKDEAD (29) is on, and IDLE when it goes off. Not the death
        // itself (die() marks the body dead): walking or any action ends it.
        constexpr std::uint32_t efst_trickdead = 29;
        if (icon.type == efst_trickdead && was_on != icon.on) {
            if (auto* body = body_of(icon.id, hero); body && !body->dead()) {
                if (icon.on) body->play_once(8, 4); // EntityAction.js DIE: players 8, others 4
                else body->stand_still();
            }
        }
        if (icon.type == shadow_scars::efst_shadow_scar && !icon.on) shadow_scars.erase(icon.id);
        status_changes.push_back({icon.id, icon.type, icon.on}); // fx-rest
        if (icon.on && db) {
            if (const auto* effects = db->status_effects(icon.type)) {
                for (const auto& id : effects->start) effect_events.push_back({id, icon.id});
                if (!was_on) {
                    for (const auto& id : effects->loop) {
                        effect_events.push_back({id, icon.id, {}, 0, 0, true, icon.id, icon.type});
                    }
                }
            }
        }
    }
    if (icon.id == self) {
        if (icon.on) {
            // skill-flow: StatusIcons.js update keeps the icon's slot when the
            // status comes again and restarts its time; 9999 ms (rathena
            // clif_status_change_sub, no time) or none means no end.
            const double now = double(SDL_GetTicks());
            const auto old = statuses.find(icon.type);
            const auto order = old != statuses.end() ? old->second.order : ++status_order_;
            statuses[icon.type] = {icon.remaining_ms ? status_icons::end_of(now, icon.remaining_ms) : status_icons::no_end,
                                   icon.val1, now, order};
        } else {
            statuses.erase(icon.type);
        }
        ++statuses_version;
        if (link_->trace) {
            link_->trace("status " + std::to_string(icon.type) + (icon.on ? " on " : " off ") +
                         std::to_string(icon.remaining_ms) + " ms");
        }
    }
    if (icon.type == efst_on_push_cart && icon.id == self) {
        if (icon.on && icon.val1 > 0) own_cart_type = icon.val1;
    } else if (icon.type == efst_on_push_cart) {
        if (icon.on) carts[icon.id] = icon.val1 > 0 ? icon.val1 : 1;
        else carts.erase(icon.id);
        if (link_->trace) {
            link_->trace("cart " + std::string(icon.on ? "on " : "off ") + std::to_string(icon.id) + " type " +
                         std::to_string(icon.val1));
        }
    }
}

void Online::localize_name(const World& world, Actor& actor) const {
    using ro::protocol::UnitKind;
    const auto kind = UnitKind(actor.info.kind);
    // "Mansion Manager α": a script in EUC-KR; the table has the name as it reads.
    if (kind == UnitKind::npc || kind == UnitKind::npc2) actor.info.name = ro::protocol::readable_text(actor.info.name);
    actor.server_name = actor.info.name;
    if (!twro_text) return;
    const std::string* chinese = nullptr;
    if (kind == UnitKind::monster) chinese = twro_text->monster(actor.info.look.job, actor.info.name);
    else if (kind == UnitKind::npc || kind == UnitKind::npc2) {
        chinese = twro_text->npc(world.name, int(actor.info.at.x), int(actor.info.at.y), actor.info.name);
    }
    else if (kind != UnitKind::player) {
        chinese = twro_text->mate(actor.info.look.job, actor.info.name);
        // Mercenaries with the shape of a monster; nobody can name a mercenary.
        if (!chinese && kind == UnitKind::mercenary) chinese = twro_text->monster(actor.info.look.job);
    }
    const bool npc = kind == UnitKind::npc || kind == UnitKind::npc2;
    actor.helper = !chinese && npc && invisible_units::helper_name(actor.info.look.job, actor.info.name);
    if (chinese) {
        actor.info.name = *chinese;
    } else if (kind == UnitKind::monster) {
        twro_text->note_missing("mob", std::to_string(actor.info.look.job) + " " + actor.info.name, world.name);
    } else if (npc && !actor.helper) {
        // The name of a script's helper is not written.
        twro_text->note_missing("name", actor.info.name, world.name);
    }
}

void Online::set_twro_text(const TwroText& table, const World& world) {
    twro_text = &table;
    // The units already in sight at login came before the table.
    for (auto& [id, actor] : actors_) {
        if (actor.server_name != actor.info.name) continue;
        localize_name(world, actor);
    }
    localize_server_words(*this);
}

RO_ONLINE_HANDLER(Online::on_zc_ack_reqnameall2) {
    using namespace ro::protocol;
    auto info = decode_name_all(packet);
    if (link_->trace) link_->trace("name " + info.name + " guild '" + info.guild + "' position '" + info.position + "'");
    name_info[info.id] = std::move(info);
}

RO_ONLINE_HANDLER(Online::on_zc_notify_vanish) {
    using namespace ro::protocol;
    const auto self = ticket_.login.account_id;
    const auto gone = decode_vanish(packet);
    constexpr std::uint8_t died = 1; // rathena CLR_DEAD
    if (feed) {
        const auto body = actors_.find(gone.id); // character ID 0: a monster that looks like a player
        tap().unit_vanished(gone.id, gone.type, body != actors_.end() && is_player(gone.id) && body->second.info.char_id);
    }
    if (gone.id == target_) target_ = 0;
    if (gone.id == self) {
        if (gone.type == died) {
            dead_ = true;
            target_ = 0;
            hero.path.clear();
            hero.die(8, 4);
            // rathena pc_dead -> pc_close_npc forgets the shop, but state.trading stays until the close packet,
            // and who is raised where they fell gets no map move.
            window_data.drop_pick();
            equip_misc.drop_make();
            shops_inv.close_store();
            if (mail_refine.refine_state.open) mail_refine.refine_close(); // the same with state.refineui_open
            status_ = "dead - press R to respawn";
        }
        return;
    }
    const auto it = actors_.find(gone.id);
    if (it == actors_.end()) return;
    unit_statuses.erase(gone.id);
    spirits.erase(gone.id);
    charms.erase(gone.id);
    summon_hp.erase(gone.id);
    shadow_scars.erase(gone.id);
    // Entity.js: leaving by logout or teleport (EXIT 2, TELEPORT 3)
    // leaves EF_TELEPORTATION2 where the unit stood.
    constexpr std::uint8_t logged_out = 2, teleported = 3;
    if ((gone.type == logged_out || gone.type == teleported) && !(it->second.info.option & 0x46)) {
        const auto& body = it->second.motion;
        effect_events.push_back(
            {"304", 0, ro::GridPoint{std::uint32_t(body.x / cell_size), std::uint32_t(body.z / cell_size)}});
    }
    if (gone.type == died) {
        // skill-motion: Entity.js onEntityVanish, a non-PC killed by a hit
        // still on its way falls with it: _deathSyncTick (the last hit,
        // online_motion.cpp schedule_hurts) + C_DEATH_SYNC_OFFSET 200 ms;
        // else at once. Then remove(VT.DEAD) (start_death).
        it->second.dying = true;
        it->second.motion.path.clear();
        const double now = double(SDL_GetTicks());
        const auto sync = death_sync_.find(gone.id);
        const double wait = sync == death_sync_.end() ? 0 : hit_timing::death_delay_ms(now, sync->second, is_player(gone.id));
        if (wait > 0) {
            later.at(now + wait, [this, id = gone.id](Character&) { start_death(id); });
        } else {
            start_death(gone.id);
        }
        if (sync != death_sync_.end()) death_sync_.erase(sync);
    } else {
        actors_.erase(it);
    }
}

RO_ONLINE_HANDLER(Online::on_zc_notify_act) {
    using namespace ro::protocol;
    const auto self = ticket_.login.account_id;
    const auto hit = decode_damage(packet);
    if (hit.type == dmg_sit_down || hit.type == dmg_stand_up) {
        if (link_->trace) {
            link_->trace(std::string(hit.type == dmg_sit_down ? "sit " : "stand ") + std::to_string(hit.source) +
                         (hit.source == self ? " (self)" : ""));
        }
        if (auto* who = body_of(hit.source, hero)) {
            who->sitting = hit.type == dmg_sit_down;
            if (who->sitting) who->path.clear();
            who->stand_still(); // skill-motion: Entity.js onEntityAction setAction(SIT / IDLE)
        }
        if (hit.source == self) {
            status_ = hit.type == dmg_sit_down ? "sitting" : "online";
            if (hit.type == dmg_stand_up) stand_pending_ = false;
        }
        return;
    }
    if (hit.type == dmg_pickup_item) {
        // Player action 3 is PICKUP (roBrowserLegacy EntityAction.js).
        if (auto* who = body_of(hit.source, hero); who && !who->dead()) {
            if (const auto it = items_.find(hit.target); it != items_.end()) who->face(grid(it->second.info.at));
            // skill-motion: Entity.js onEntityAction case 1: PICKUP at the
            // ACT's speed, then IDLE as it ends (was: 300 ms).
            actor_motion::Step pickup, stand;
            pickup.player_action = 3;
            stand.idle = true;
            who->play({pickup, stand});
        }
        return;
    }
    if (feed) {
        const auto amount = std::int64_t(std::max(hit.damage, 0)) + std::max(hit.left_damage, 0);
        tap().hit(hit.source, hit.target, amount, amount == 0,
                  hit.type == dmg_critical || hit.type == dmg_multi_hit_critical, 0,
                  hit.type == dmg_splash || hit.type == dmg_splash_endure);
    }
    auto* source = body_of(hit.source, hero);
    auto* target = body_of(hit.target, hero);
    if (source && target) source->face(target->cell);
    // skill-motion: Entity.js onEntityAction: attackMT is the packet's (else
    // the unit's last, else 432), at most MAX_ATTACKMT 864.
    const int attack_mt = hit_timing::attack_mt(hit.attack_motion_ms);
    homun_ai.on_hit(hit.source, hit.target, double(SDL_GetTicks())); // homun_ai.hpp
    merc_ai.on_hit(hit.source, hit.target, double(SDL_GetTicks()));
    const bool endure = hit.type == dmg_endure || hit.type == dmg_multi_hit_endure ||
                        hit.type == dmg_splash_endure;
    // Entity.js onEntityAction: a player's bow attack sends
    // ef_arrow_projectile from the attacker to the target at the
    // attack motion's hit frame, and the hit lands 8 arrow frames
    // later (skill_hit_effects.hpp bow_attack_for). Only the damage
    // kinds Entity.js handles there (0, 4, 8, 9, 10, 11, 13).
    double land_ms = 0;
    if (const auto look = look_of(hit.source);
        look && db && target && source != target && is_player(hit.source) &&
        skill_hit::is_bow(skill_hit::weapon_type_of(*db, look->weapon)) &&
        (hit.type == 0 || hit.type == 4 || (hit.type >= 8 && hit.type <= 11) || hit.type == 13)) {
        const auto bow = skill_hit::bow_attack_for(look->job, look->sex, hit.attack_motion_ms);
        const double now = double(SDL_GetTicks());
        later.at(now + bow.release_ms, [this, from = hit.source, to = hit.target](Character&) {
            queue_effects({"ef_arrow_projectile"}, to, {}, from);
        });
        land_ms = bow.hit_ms;
        if (link_->trace) {
            link_->trace("bow attack: arrow +" + std::to_string(int(bow.release_ms)) + " ms, hit +" +
                         std::to_string(int(bow.hit_ms)) + " ms (attackMT " +
                         std::to_string(hit.attack_motion_ms) + ")");
        }
    }
    // skill-motion: the swing (ATTACK at attackMT / m_attackMotion ms a frame
    // for a player, the ACT's speed otherwise) held until tick + attackMT
    // (the bow's hit time for a bow: pkt.attackMT = bow.hitMs), then
    // READYFIGHT (players) or IDLE (online_motion.cpp attack_steps).
    const double hit_ms = hit_timing::number_delay_ms(hit.attack_motion_ms, land_ms);
    if (source && !source->dead()) source->play(attack_steps(hit.source, attack_mt, hit_ms));
    if (land_ms > 0) {
        const bool hurt = hit.damage > 0 && !endure;
        later.at(double(SDL_GetTicks()) + land_ms, [this, to = hit.target, hurt, from = hit.source](Character&) {
            if (hurt) queue_hit_sound(from, to);
            // review client#20: runs from the main loop, also after drop_link() reset link_.
            if (link_ && link_->trace) link_->trace("bow hit lands on " + std::to_string(to));
        });
    }
    // skill-motion: Entity.js onEntityWillBeHitSub: with damage, not endure
    // (4, 9) or lucky (11), a HURT per hit at attackMT + 200 i (was: at once,
    // stretched over attackedMT), then READYFIGHT / IDLE attackedMT after it.
    // attackedMT defaults to AVG_ATTACKED_SPEED 288.
    if (target && (hit.damage > 0 || hit.left_damage > 0) && !endure && hit.type != dmg_lucky_dodge) {
        schedule_hurts(hit.target, hit_ms, hit.damage_motion_ms > 0 ? hit.damage_motion_ms : 288,
                       hit.hits, hit.left_damage > 0);
    }
    if (hit.source == self && hit.target == target_) chase_tries_ = 0;
    const bool to_hero = hit.target == self;
    const bool critical = hit.type == dmg_critical || hit.type == dmg_multi_hit_critical;
    // hd2d (camera_rig.hpp hit_trauma, critical_trauma): used only with the
    // shake option on.
    const float trauma = hit.damage > 0 && to_hero                              ? camera_rig::hit_trauma
                         : hit.damage > 0 && critical && hit.source == self ? camera_rig::critical_trauma
                                                                            : 0.0f;
    // float57 (hit_timing.hpp number_delay_ms): every number shows as the
    // hit lands, Entity.js onEntityAction Damage.add(..., Renderer.tick +
    // pkt.attackMT) - the swing's hit frame, or the bow's arrow landing
    // (attackMT = bow.hitMs) - not as the packet arrives (was: at once for
    // anything but a bow). The hit sound goes with it (Damage.js render
    // plays obj.soundFile as the number starts); the bow's sound is queued
    // above with the arrow.
    const double lands = double(SDL_GetTicks()) + hit_ms;
    const bool sound = hit.damage > 0 && land_ms <= 0;
    // rustnarok-client game.rs show_hit: nothing over a unit nobody knows.
    if (!target) return;
    later.at(lands, [this, to = hit.target, trauma, sound, critical, landed = hit.damage > 0, from = hit.source](Character&) {
        camera_trauma += trauma;
        if (sound) queue_hit_sound(from, to);
        // The second spark of a critical, EF_HIT2 (Damage.js add; rustnarok-client main.rs attack_sparks).
        if (critical && landed) queue_effects({"1"}, to);
    });
    const auto look = look_of(hit.source);
    const damage_number::Swing swing{hit.type, hit.damage, std::max(hit.left_damage, 0), hit.hits, look ? look->job : 0u,
                                     takes_red(hit.target)};
    for (const auto& shown : damage_number::of_swing(swing)) {
        using damage_number::Kind;
        // MISS shows over who missed, red when that is one of us (rustnarok-client
        // game.rs show_hit; open-midgard sends it to the attacker too).
        const bool missed = shown.kind == Kind::miss;
        const auto over = missed ? hit.source : hit.target;
        const ro::Rgba color = shown.kind == Kind::critical ? ro::Rgba{255, 255, 0, 255}
                               : shown.kind == Kind::total  ? skill_flow::color(skill_flow::Kind::combo, false)
                               : shown.kind != Kind::lucky && takes_red(over) ? ro::Rgba{255, 0, 0, 255}
                                                                              : ro::Rgba{255, 255, 255, 255};
        later.at(lands + shown.delay_ms, [this, over, shown, color](Character& hero_now) {
            popups.push_back(number_over(over, shown.kind, shown.amount, color, hero_now));
        });
    }
}

Popup Online::number_over(std::uint32_t unit, damage_number::Kind kind, std::int64_t amount, ro::Rgba color,
                          const Character& hero_now) {
    Popup popup{unit,
                kind == damage_number::Kind::miss    ? "MISS"
                : kind == damage_number::Kind::lucky ? "幸運閃避"
                                                     : std::to_string(amount),
                color, 0, damage_number::life_ms(kind), kind, amount};
    const auto it = actors_.find(unit);
    const Character* who = unit == ticket_.login.account_id ? &hero_now : it != actors_.end() ? &it->second.motion : nullptr;
    if (who) popup.drift = damage_number::drift(who->direction);
    return popup;
}

RO_ONLINE_HANDLER(Online::on_zc_attack_failure_for_distance) {
    using namespace ro::protocol;
    const auto away = decode_attack_out_of_range(packet);
    if (away.target != target_) return;
    if (chase_tries_ >= 5) {
        orders_.chase_given_up = true;
        return;
    }
    ++chase_tries_;
    // Walk until the weapon reaches the target, then ask again.
    const auto& altitude = world.map->altitude;
    const auto target_at = grid(away.target_at);
    // A cell of type 1 stops arrows too, one of type 5 only feet (rathena map.cpp map_gat2cell).
    const auto wall = [&](ro::GridPoint cell) { return (altitude.tile(cell).terrain & 0x7fffffffU) == 1; };
    if (const auto goal = skill_reach::attack_goal(altitude.find_path(hero.cell, target_at), target_at, away.range, wall)) {
        move_to(*goal);
    } else {
        awaiting_move_ = false;
    }
    chase_pending_ = true;
}

RO_ONLINE_HANDLER(Online::on_zc_attack_range) {
    using namespace ro::protocol;
    attack_range_ = decode_attack_range(packet);
}

RO_ONLINE_HANDLER(Online::on_zc_change_direction) {
    using namespace ro::protocol;
    const auto self = ticket_.login.account_id;
    const auto turn = decode_change_direction(packet);
    if (turn.id == self) {
        hero.direction = sprite_direction(turn.direction);
        hero.head_direction = turn.head_direction; // sit-turn
    }
    else if (const auto it = actors_.find(turn.id); it != actors_.end()) {
        it->second.motion.direction = sprite_direction(turn.direction);
        it->second.info.head_direction = turn.head_direction;
    }
}

RO_ONLINE_HANDLER(Online::on_zc_notify_effect) {
    using namespace ro::protocol;
    const auto self = ticket_.login.account_id;
    // rathena e_notify_effect: 0 base level up, 1 job level up.
    const auto effect = decode_notify_effect(packet);
    // ui-polish: Skill.js onSpecialEffect plays EnumEffect[effectID]
    // (EF_ANGEL 371, EF_JOBLVUP 158, EF_REFINEFAIL 155, EF_REFINEOK 154,
    // none, EF_PHARMACY_OK 305, EF_PHARMACY_FAIL 306, EF_ANGEL2 338,
    // EF_JOBLVUP2 (undefined in EffectConst.js), EF_ANGEL3 582) on the unit;
    // the refine sounds come with 154 / 155 (EffectTable.js wav).
    static constexpr int special_effects[]{371, 158, 155, 154, -1, 305, 306, 338, -1, 582};
    if (effect.effect < std::size(special_effects) && special_effects[effect.effect] >= 0) {
        effect_events.push_back({std::to_string(special_effects[effect.effect]), effect.id, {}});
    }
    if (effect.effect == 0 || effect.effect == 1) {
        const bool base = effect.effect == 0;
        popups.push_back({effect.id, base ? "Base 等級提升！" : "Job 等級提升！",
                          base ? ro::Rgba{255, 230, 90, 255} : ro::Rgba{140, 220, 255, 255}, 0});
        if (effect.id == self) {
            status_ = base ? "base level up" : "job level up";
            if (link_->trace) link_->trace(status_);
        }
    }
}

// zc_spirits, zc_spirits2
RO_ONLINE_HANDLER(Online::on_zc_spirits) {
    using namespace ro::protocol;
    // Skill.js onSpiritSphere: EF_CHOOKGI (228), ..2 (504, Monks),
    // ..3 (629, Gunslingers: coins), .._N (833, Royal Guards); all
    // draw SpiritSphere, only the coins look different.
    const auto balls = decode_spirits(packet);
    if (balls.count == 0) {
        spirits.erase(balls.id);
    } else {
        std::uint32_t job = 0;
        if (balls.id == ticket_.login.account_id) job = sheet_.job;
        else if (const auto actor = actors_.find(balls.id); actor != actors_.end()) job = actor->second.info.look.job;
        static constexpr std::uint32_t gunslingers[]{24, 4215, 4306, 4228, 4229, 4115, 4216, 4313, 4236, 4237};
        spirits[balls.id] = {balls.count, std::ranges::find(gunslingers, job) != std::end(gunslingers),
                             spirits.contains(balls.id) ? spirits[balls.id].since_ms : 0.0};
    }
    if (link_->trace) link_->trace("spirits " + std::to_string(balls.count) + " on " + std::to_string(balls.id));
}

// ZC_SOULENERGY (rathena clif_soulball)
RO_ONLINE_HANDLER(Online::on_zc_soulenergy) {
    using namespace ro::protocol;
    const auto souls = gen::decode_as<gen::ZcSoulenergy>(packet);
    if (souls.aid == ticket_.login.account_id) soul_energy = souls.num;
    if (link_->trace) link_->trace("souls " + std::to_string(souls.num) + " on " + std::to_string(souls.aid));
}

// zc_spirits_attribute
RO_ONLINE_HANDLER(Online::on_zc_spirits_attribute) {
    using namespace ro::protocol;
    // rathena clif_spiritcharm (clif.cpp:19875-19886) sends it to the area
    // when KO_KAHU_ENTEN / KO_HYOUHU_HUBUKI / KO_KAZEHU_SEIRAN /
    // KO_DOHU_KOUKAI add a charm or pc_delspiritcharm takes them (count 0),
    // and clif_spiritcharm_single (1544-1566) when a unit comes into sight.
    // rustnarok-client events.rs:1366-1371 (MIT): a type outside 1-4 or a
    // count of 0 leaves none.
    const auto got = decode_spirit_charms(packet);
    if (got.count <= 0 || got.type < 1 || got.type > 4) {
        charms.erase(got.id);
    } else {
        const auto old = charms.find(got.id);
        // A new element starts the ring over (ninja.rs:76-83 removes the old one).
        const double since = old != charms.end() && old->second.type == got.type ? old->second.since_ms : 0.0;
        charms[got.id] = {got.type, got.count, since};
    }
    if (link_->trace) {
        link_->trace("charms " + std::to_string(got.count) + " type " + std::to_string(got.type) + " on " +
                     std::to_string(got.id));
    }
}

// zc_notify_effect2, zc_notify_effect3
RO_ONLINE_HANDLER(Online::on_zc_notify_effect2) {
    using namespace ro::protocol;
    const auto shown = decode_unit_effect(packet);
    effect_events.push_back({std::to_string(shown.effect), shown.id, {}});
    if (link_->trace) link_->trace("effect " + std::to_string(shown.effect) + " on " + std::to_string(shown.id));
}

RO_ONLINE_HANDLER(Online::on_zc_emotion) {
    using namespace ro::protocol;
    const auto shown = decode_emotion(packet);
    emotes[shown.id] = {shown.type, 0};
    if (link_->trace) link_->trace("emotion " + std::to_string(shown.type) + " by " + std::to_string(shown.id));
}

RO_ONLINE_HANDLER(Online::on_zc_resurrection) {
    using namespace ro::protocol;
    const auto self = ticket_.login.account_id;
    // Revived where they lie (a priest's Resurrection, a Yggdrasil
    // Leaf): stand up again.
    const auto id = decode_resurrection(packet);
    if (feed) tap().resurrected(id);
    if (id == self) {
        dead_ = false;
        hero.act.reset();
        status_ = "online";
    } else if (const auto it = actors_.find(id); it != actors_.end()) {
        it->second.motion.act.reset();
        it->second.remove_in_ms = -1;
    }
    if (link_->trace) link_->trace("resurrected " + std::to_string(id));
}

RO_ONLINE_HANDLER(Online::on_zc_sprite_change) {
    using namespace ro::protocol;
    const auto self = ticket_.login.account_id;
    const auto change = decode_sprite_change(packet);
    if (change.id == self) {
        if (!hero_look_set_) {
            hero_look_ = ticket_.character.look;
            hero_look_set_ = true;
        }
        if (apply_sprite_change(hero_look_, change)) ++hero_look_version_;
        // live-verify: Entity.js onUpdateEntityLook type 0 on Session.Entity
        // also does BasicInfo.update('job') (job change by NPC or @job).
        if (change.type == 0 && sheet_.job != change.value) {
            sheet_.job = std::uint16_t(change.value);
            ++sheet_.version;
        }
    } else if (const auto it = actors_.find(change.id); it != actors_.end()) {
        if (apply_sprite_change(it->second.info.look, change)) resolve_pending_.push_back(change.id);
    }
    if (link_->trace) {
        link_->trace("look " + std::to_string(change.id) + " type " + std::to_string(change.type) + " = " +
                     std::to_string(change.value) + "/" + std::to_string(change.value2));
    }
}

RO_ONLINE_HANDLER(Online::on_zc_hp_info) {
    using namespace ro::protocol;
    const auto info = decode_hp_info(packet);
    if (const auto it = actors_.find(info.id); it != actors_.end()) {
        it->second.info.hp = info.hp;
        it->second.info.max_hp = info.max_hp;
    }
}

// ZC_SUMMON_HP_INIT (rathena clif_summon_init, clif.cpp:23520-23537): only to
// the master. roBrowserLegacy, korangar and open-midgard do not handle it
// (rustnarok-client src/net/undecoded.txt:949-950 lists it as todo).
// 推論: the official client draws the summon's HP bar under it, as the
// monster HP bar this client already draws from ZC_HP_INFO.
RO_ONLINE_HANDLER(Online::on_zc_summon_hp_init) {
    using namespace ro::protocol;
    const auto in = gen::decode_as<gen::ZcSummonHpInit>(packet);
    summon_bars::init(summon_hp, in.summon_aid, in.current_hp, in.max_hp);
    if (const auto it = actors_.find(in.summon_aid); it != actors_.end()) {
        it->second.info.hp = std::int32_t(in.current_hp);
        it->second.info.max_hp = std::int32_t(in.max_hp);
    }
    if (link_->trace) {
        link_->trace("summon hp " + std::to_string(in.current_hp) + "/" + std::to_string(in.max_hp) + " on " +
                     std::to_string(in.summon_aid));
    }
}

// ZC_SUMMON_HP_UPDATE (clif_summon_hp_bar, clif.cpp:23539-23556): VarId SP_HP.
RO_ONLINE_HANDLER(Online::on_zc_summon_hp_update) {
    using namespace ro::protocol;
    const auto in = gen::decode_as<gen::ZcSummonHpUpdate>(packet);
    if (!summon_bars::update(summon_hp, in.summon_aid, in.var_id, in.value)) return;
    if (const auto it = actors_.find(in.summon_aid); it != actors_.end()) {
        it->second.info.hp = summon_hp[in.summon_aid].hp;
    }
    if (link_->trace) link_->trace("summon hp " + std::to_string(in.value) + " on " + std::to_string(in.summon_aid));
}

// ZC_TARGET_SPIRITS (clif_enchantingshadow_spirit, clif.cpp:1568-1580): the
// Shadow Scars on a unit, to the area. rustnarok-client (MIT OR Apache-2.0)
// src/net/decode.rs:467 and src/events.rs:1380-1386: keep the count and play
// EF_CRITICALWOUND when it rises; roBrowserLegacy and korangar only know its
// length. No sphere is drawn (推論: the scars have no sphere sprite).
RO_ONLINE_HANDLER(Online::on_zc_target_spirits) {
    using namespace ro::protocol;
    const auto in = gen::decode_as<gen::ZcTargetSpirits>(packet);
    if (shadow_scars::set(shadow_scars, in.gid, in.amount)) {
        effect_events.push_back({std::to_string(shadow_scars::effect_rise), in.gid, {}});
    }
    if (link_->trace) link_->trace("shadow scars " + std::to_string(in.amount) + " on " + std::to_string(in.gid));
}

// boss55: ro_server's map-wide boss marks (ui/boss_radar.hpp; the server
// sends them only with its MinimapBossMarks option, rathena never).
RO_ONLINE_HANDLER(Online::on_zc_roserver_boss_marks) {
    using namespace ro::protocol;
    const auto in = gen::decode_as<gen::ZcRoserverBossMarks>(packet);
    boss_radar.apply(in);
    if (link_->trace) {
        link_->trace("boss marks " + std::string(in.full ? "full " : "") + std::to_string(in.marks.size()));
    }
}

} // namespace client
