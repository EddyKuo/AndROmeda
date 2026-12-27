// The map-server side of --online: update(), handle() and apply_fx() (moved
// out of main.cpp unchanged: refactor stage A). Stage B moved the switch's
// cases into the handler files online_*.cpp (packet_dispatcher.hpp).
#include "net/online.hpp"

#include "app/client_module.hpp"

namespace client {

void Online::update(World& world, Character& hero, const MapChange& map_change) {
    if (!link_) return;
    try {
        while (auto packet = link_->poll()) handle(*packet, world, hero, map_change);
        // Walked closer after an out-of-range answer: ask again once the
        // hero stands still (or the move request got no answer).
        const auto now = ro::net::Clock::now();
        if (target_ && chase_pending_ && !hero.walking() &&
            (!awaiting_move_ || now - move_sent_ > std::chrono::milliseconds(800))) {
            chase_pending_ = false;
            awaiting_move_ = false;
            send(ro::protocol::encode_attack(target_));
        }
        // Walked to an item: pick it up once the hero stands still.
        if (pickup_ && !hero.walking() &&
            (!awaiting_move_ || now - move_sent_ > std::chrono::milliseconds(800))) {
            awaiting_move_ = false;
            const auto found = items_.find(pickup_);
            if (found != items_.end() && in_reach(hero.cell, found->second.info.at)) {
                send_pickup(pickup_);
            }
            pickup_ = 0;
        }
        // clientfix A: walked towards a ground skill's cell: cast once the
        // hero stands still. MapEngine.js onWalkEnd waits 50 ms more for the
        // server's position to catch up; out of range still (a walk cut at
        // 30 cells, a blocked step), walk again, at most 3 times (inference).
        if (pending_ground_ && !hero.walking() &&
            (!awaiting_move_ || now - move_sent_ > std::chrono::milliseconds(800))) {
            awaiting_move_ = false;
            auto& pending = *pending_ground_;
            if (!pending.idle_since) pending.idle_since = now;
            if (now - *pending.idle_since >= std::chrono::milliseconds(50)) {
                const auto it = skills_.find(pending.skill);
                const int range = it == skills_.end() ? 1 : it->second.range;
                if (skill_reach::in_range(hero.cell, pending.cell, range)) {
                    const auto done = pending;
                    pending_ground_.reset();
                    send_skill_ground(done.skill, done.level, done.cell);
                } else if (const auto goal = world.map && pending.walks < 2
                                                 ? ground_walk_goal(hero.cell, pending.cell, range, world)
                                                 : std::nullopt) {
                    ++pending.walks;
                    pending.idle_since.reset();
                    move_to(*goal);
                } else {
                    control_skill_attempt(pending.skill, 0, pending.cell, pending.level, "out_of_range");
                    pending_ground_.reset();
                    status_ = "skill target out of range";
                }
            }
        } else if (pending_ground_ && hero.walking()) {
            pending_ground_->idle_since.reset();
        }
        if (initialized_ && ro::net::Clock::now() >= next_time_sync_) {
            send(ro::protocol::encode_request_time(ro::net::tick()));
            server_clock.sent(double(SDL_GetTicks())); // final-polish
            next_time_sync_ = ro::net::Clock::now() + std::chrono::seconds(10);
        }
    } catch (const std::exception& error) {
        drop_link(error.what());
    }
    // refactor stage C: each module ticks, then sends its requests and moves
    // its notices into the chat (module_order().drain, client_modules.cpp).
    for (const auto* module : module_order().drain) {
        module->update(*this, double(SDL_GetTicks()));
        module->drain_outbox(*this);
    }
    if (link_ && !send_error_.empty()) drop_link(send_error_);
}

void Online::handle(const ro::protocol::Bytes& packet, World& world, Character& hero, const MapChange& map_change) {
    // refactor stage C: the modules that see every packet (module_order().observe).
    for (const auto* module : module_order().observe) module->observe(*this, packet);
    // refactor stage B: the handler registered for this ID (online_*.cpp),
    // else the modules in order.
    if (!dispatcher().dispatch(ro::protocol::packet_id(packet), *this, packet, world, hero, map_change)) {
        handle_unclaimed(packet, world, hero, map_change);
    }
}

void Online::handle_unclaimed(const ro::protocol::Bytes& packet, World& world, Character& hero,
                              const MapChange& map_change) {
    // The old switch's default: the first module that takes the packet ends
    // it. refactor stage C: the order is module_order().claim (shops_inv,
    // ranks, fx (apply_fx may call handle() again), extras, partials, social,
    // family, world_info, mail_refine, equip_misc, shop_enchant, window_data,
    // companions); what followed a take is in each adapter (client_modules.cpp).
    if (feed && packet.size() >= 7) { // agent: answers no module keeps: result.B itemId.L
        const auto id = ro::protocol::packet_id(packet);
        const auto food = std::uint32_t(packet[3] | packet[4] << 8 | packet[5] << 16) | std::uint32_t(packet[6]) << 24;
        if (id == window_data::zc_feed_pet) tap().pet_fed(packet[2] != 0, food);
        if (id == window_data::zc_feed_mer) tap().homunculus_fed(packet[2] != 0, food);
        // exp.L pickup.B division.B
        if (id == ro::protocol::zc_party_option) {
            tap().party_options(std::uint32_t(packet[2] | packet[3] << 8 | packet[4] << 16) | std::uint32_t(packet[5]) << 24);
        }
    }
    for (const auto* module : module_order().claim) {
        if (module->handle(*this, packet, world, hero, map_change)) return;
    }
}

void Online::apply_fx(World& world, Character& hero, const MapChange& map_change) {
    using namespace ro::protocol;
    for (const auto& packet : fx.take_rewrites()) {
        // ZC_SKILL_SCALE (as ZC_NOTIFY_GROUNDSKILL) comes with the cast
        // start (rathena clif_skillcasting): keep the cast bar.
        std::optional<std::pair<std::uint32_t, Cast>> cast;
        if (packet_id(packet) == zc_notify_groundskill) {
            if (const auto it = casts.find(decode_ground_skill(packet).source); it != casts.end()) {
                cast.emplace(it->first, it->second);
            }
        }
        handle(packet, world, hero, map_change);
        if (cast) casts.insert(*cast);
    }
    for (const auto& effect : fx.take_effects()) {
        EffectEvent event{effect.id, effect.unit};
        event.other = effect.other;
        event.endless = effect.endless;
        event.owner = effect.endless ? effect.unit : 0;
        event.status = effect.token;
        effect_events.push_back(std::move(event));
    }
    // Entity.js onBladeStopVisual: lookTo the other one, READYFIGHT (players
    // action 4) while on, IDLE after.
    for (const auto& stop : fx.take_blade_stops()) {
        auto* source = body_of(stop.source, hero);
        auto* target = body_of(stop.target, hero);
        if (!source || !target) continue;
        for (auto [one, other] : {std::pair{source, target}, std::pair{target, source}}) {
            one->face(other->cell);
            if (one->dead()) continue;
            // skill-motion: setAction({READYFIGHT, repeat: false, next: false}):
            // once, its last frame held (was: 1000 ms); IDLE for non-players.
            if (stop.on && is_player(one == source ? stop.source : stop.target)) one->play_once(4, 4);
            else one->stand_still();
        }
    }
    // Entity.js onEntityFastMove: fastMoveTo at 15 ms a cell, facing the
    // way it goes (here: placed at once; 15 ms a cell is under a frame or two).
    // Snap (MO_BODYRELOCATION) sends only this, no skill packet (rathena
    // skills/acolyte/snap.cpp castendPos2 -> clif_snap). A player is blurred
    // after it: rustnarok-client (MIT OR Apache-2.0) events.rs
    // MapEvent::Slide (line 1488) calls actor.snap(), SNAP_TICKS 100 ticks of
    // 16 ms (actor.rs line 2607); roBrowserLegacy sets _fastMoveTrail. Here
    // EF_MAKEBLUR 166's trail (body_effects.cpp) for 1600 ms.
    for (const auto& move : fx.take_fast_moves()) {
        if (auto* body = body_of(move.id, hero)) {
            body->face({move.x, move.y});
            body->stop({move.x, move.y});
            if (is_player(move.id)) {
                EffectEvent blur{"166", move.id};
                blur.duration_ms = 100 * 16;
                effect_events.push_back(std::move(blur));
            }
        }
    }
    // Entity.js onEntityIdentity: the name shown over the unit.
    for (auto& [id, name] : fx.take_names()) {
        if (const auto it = actors_.find(id); it != actors_.end()) {
            it->second.info.name = std::move(name);
            localize_name(world, it->second);
        }
    }
}

} // namespace client
