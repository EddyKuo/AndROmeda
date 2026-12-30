// Draw phases 1-5: map, billboards, carts, units, water (docs/9-archive/94-client-features/refactor.md).
// Moved out of main.cpp run() (refactor stages A and D).
#include "app/client_app.hpp"
#include "locale/fallback_names.hpp"
#include "app/offline_hero.hpp"
#include "app/hd_pack.hpp"
#include "world/scene_ticks.hpp"
#include "render/plugin_overlay_draw.hpp"
#include "render/sprite_filter.hpp" // smooth58
#include "world/invisible_units.hpp"
#include "world/unit_labels.hpp"

#include <algorithm>
#include <chrono>
#include <cmath>
#include <ctime>
#include <iostream>
#include <sstream>

namespace client {

void ClientApp::render_map() {
    glViewport(0, 0, pixel_w, pixel_h); // dpi-scale: real pixels
    gpu_timer.mark(0); // hd2d: --gpu-timing
    post_process.begin(pixel_w, pixel_h, game_windows.graphics.options); // entity-fx: scene buffer
    // hd-render x hd2d: Supersample::finish() clears the scene's depth, which the
    // depth of field reads (post_process.cpp uDepth), so no supersampling while it is on.
    // A remade city has far finer detail than the original models: twice as
    // fine at least, unless that is switched off (city_smooth).
    const int scale = game_windows.graphics.options.city_smooth && world.renderer->city_drawn()
                          ? std::max(game_windows.settings.render_scale, 200)
                          : game_windows.settings.render_scale;
    supersample.begin(game_windows.graphics.options.dof ? supersample::off : scale,
                      options.render_scale_msaa); // hd-render: no-op at 1
    {
        // hd_pack.hpp coverage_cutoff: the next map's HD mipmaps follow the
        // samples of the buffer the scene goes to now.
        GLint samples = 0;
        glGetIntegerv(GL_SAMPLES, &samples);
        hd_pack::set_scene_samples(samples);
    }
    weather_extra.enter_map(world.name);
    const auto sky_color = weather_extra.sky.clear_color(); // Sky.js: the map's sky colour, else black
    glClearColor(sky_color[0], sky_color[1], sky_color[2], sky_color[3]);
    glClear(GL_COLOR_BUFFER_BIT | GL_DEPTH_BUFFER_BIT);
    if (frame_count == 0 && options.map_time_ms) world.renderer->set_time(*options.map_time_ms);
    else world.renderer->advance(anim_ms + skipped_ms); // frame_step.hpp: no jump after a stall
    skipped_ms = 0;
    world.renderer->set_fog_enabled(game_windows.settings.fog);
    // hd2d phase 2: the fog where the classic camera (the user's distance at
    // 15 degrees) has it, also with a wider view or the close-up; 0 classic.
    world.renderer->set_fog_shift(camera.view_distance > 0 ? camera.distance - camera.view_distance : 0);
    if (const auto& g = game_windows.graphics.options; true) { // entity-fx: GraphicsOption
        world.renderer->set_occluder_look(g.occluder_opacity, g.occluder_radius);
        world.renderer->set_sprite_smooth(!g.pixel_perfect);
        world.renderer->set_city_enabled(g.remade_city);
        const double now = scene_clock::now_ms();
        weather.set_enabled(game_windows.settings.weather, now);
        weather.enter_map(world.name, now); // as render_overlays; before the city's own rain
        weather_extra.city_sky.update(
            weather, g.city_sky && g.remade_city && world.renderer->has_city(), world.name,
            scene_clock::unix_seconds(), now);
        world.renderer->set_city_sky(weather_extra.city_sky.sky());
    }
    const auto fade_setting = game_windows.graphics.options.occluder == 1   ? OccluderFadeSetting::dither // entity-fx
                              : game_windows.graphics.options.occluder == 2 ? OccluderFadeSetting::alpha
                                                                            : options.occluder_fade;
    if (!close_up_targets.empty()) {
        // hd2d (311-hd2d.md §3.2): during a dialog close-up the models between the
        // eye and the hero or the NPC fade, also when the fade is off
        // otherwise (then the smooth alpha kind).
        world.renderer->set_occluder_targets(
            fade_setting == OccluderFadeSetting::off ? OccluderFadeSetting::alpha : fade_setting, close_up_targets);
    } else {
        world.renderer->set_occluder_fade(
            fade_setting, view_focus());
    }
    {
        // hd2d phase 2: the depth of field focuses on the hero , or between the
        // close-up's targets (the hero and the NPC).
        Vec3 focus = view_focus();
        if (!close_up_targets.empty()) {
            focus = {0, 0, 0};
            for (const auto& t : close_up_targets)
                for (int i = 0; i < 3; ++i) focus[std::size_t(i)] += t[std::size_t(i)] / float(close_up_targets.size());
        }
        const auto eye = transform(camera.view, {focus[0], focus[1], focus[2], 1});
        const auto clip = transform(camera.projection, eye);
        post_process.set_dof_focus(-eye[2], clip[3] > 0 ? clip[1] / clip[3] * 0.5f + 0.5f : 0.5f);
    }
    weather_extra.before_draw(*world.renderer, world.name,
                              online && (online->statuses.contains(149) || online->statuses.contains(160)),
                              scene_clock::now_ms(), options.trace);
    world.renderer->draw(camera.projection, camera.view);
    // mouse-walk: the cell under the cursor (MapRenderer.js onRender, GridSelector.js).
    grid_selector::draw(*world.renderer, files, world.map->altitude, camera.projection, camera.view,
                        pick(world.map->altitude, camera, mouse_x, mouse_y, width, height), cell_size);
    // plugins: the cells, ranges and paths a plugin marks (none without a plugin).
    client::plugins::draw_marks(*world.renderer, world.map->altitude, camera.projection, camera.view,
                                game_windows.plugin_ui.marks(), cell_size);
    weather_extra.sky.draw(camera.projection, camera.view, *world.renderer,
                           {float(hero.x), world.map->altitude.height_at(hero.x, hero.z).value_or(0), float(hero.z)},
                           scene_clock::now_ms());
}

void ClientApp::collect_billboards() {
    billboards = {};
    hero_name =
        online ? ro::protocol::display_name(online->ticket().character.name) : std::string{};
    hero_hp = online ? online->hp() : 0, hero_max_hp = online ? online->max_hp() : 0;
    if (doll) {
        billboards.push_back({depth_of(hero), &hero, &*doll, nullptr, hero.head_direction, true, hero_name, white, hero_hp,
                              hero_max_hp, true, online ? online->self() : 0, false});
    } else if (online) {
        billboards.push_back({depth_of(hero), &hero, nullptr, &other_marker, 0, true, hero_name, white, hero_hp,
                              hero_max_hp, true, online->self(), false});
    }
    // --gr2-preview (318-gr2.md): offline units with a job's Granny model, the marker when it has none.
    if (!online && db) {
        for (auto& [unit, job] : gr2_preview_units) {
            billboards.push_back({depth_of(unit), &unit, nullptr, &monster_marker, 0, false, fallback_names::job(std::uint32_t(job)),
                                  monster_color, 0, 0, false, 0, false, false, false,
                                  unit_models.get(*db, files, job).get()});
        }
    }
    if (online) {
        using ro::protocol::UnitKind;
        for (const auto& [id, actor] : online->actors()) {
            // entity-fx: GraphicsOption performance mode (EntityManager.js getCulling:
            // units past viewArea cells from the player are not drawn).
            if (const auto& g = game_windows.graphics.options; g.performance) {
                const double dx = actor.motion.cell.x - double(hero.cell.x), dy = actor.motion.cell.y - double(hero.cell.y);
                if (dx * dx + dy * dy > double(g.view_area) * g.view_area) continue;
            }
            const auto kind = UnitKind(actor.info.kind);
            const auto* image = kind == UnitKind::monster ? &monster_marker
                                : kind == UnitKind::player ? &other_marker
                                                           : &npc_marker;
            const auto color = kind == UnitKind::monster ? monster_color
                               : kind == UnitKind::player ? white
                                                          : npc_color;
            // 318-gr2.md: a job without a sprite but with a Granny model draws the model.
            const auto job = actor.info.look.job;
            const auto* model = !actor.doll && db ? unit_models.get(*db, files, job).get() : nullptr;
            // invisible_units.hpp: warps and hidden NPCs draw nothing (no
            // pillar) but stay clickable; the pillar is for unknown sprites.
            const auto draw = actor.player_body ? invisible_units::Draw::sprite
                                                : invisible_units::draw_of(job, actor.doll != nullptr, model != nullptr);
            const bool nothing = draw == invisible_units::Draw::nothing;
            if (nothing) model = nullptr;
            // A dead monster fades without its name and HP bar (unit_labels.hpp);
            // a warp shows no name (EntityControl.js onMouseOver).
            const bool labels = unit_labels::shown(kind == UnitKind::player, actor.remove_in_ms >= 0) && !actor.helper &&
                                (actor.player_body || invisible_units::shows_name(job));
            billboards.push_back({depth_of(actor.motion), &actor.motion, nothing ? nullptr : actor.doll.get(),
                                  actor.doll || nothing ? nullptr : image, actor.info.head_direction, actor.player_body,
                                  labels ? ro::protocol::display_name(actor.info.name) : std::string{}, color,
                                  labels ? actor.info.hp : 0, labels ? actor.info.max_hp : 0, false, id,
                                  kind == UnitKind::monster, false,
                                  kind == UnitKind::npc || kind == UnitKind::npc2, // live-verify2: npc2 talks too
                                  model, labels && kind == UnitKind::monster ? std::uint32_t(job) : 0u, &actor.doll});
        }
        // Items: name and amount above them; no sprite draws a marker.
        const ro::Rgba item_color{255, 235, 160, 255};
        for (const auto& [id, item] : online->items()) {
            const auto label =
                item.name + (item.info.amount > 1 ? " x" + std::to_string(item.info.amount) : std::string{});
            billboards.push_back({depth_of(item.spot), &item.spot, item.doll.get(),
                                  item.doll ? nullptr : &npc_marker, 0, false, label, item_color, 0, 0, false, id,
                                  false, true, false, nullptr, 0, &item.doll});
        }
    }
    std::ranges::sort(billboards, {}, &Billboard::depth); // eye space looks down -Z: far first
}

void ClientApp::collect_carts() {
    cart_draws = {}; // far first
    cart_owners = {};
    if (online) {
        const auto option = online->self_state.option;
        const int from_option = cart_follow::cart_from_option(option);
        if (online->has_cart() || from_option) {
            cart_owners.push_back({&hero, online->self(),
                                   cart_follow::picture(online->sheet().job,
                                                        from_option ? from_option : online->own_cart_type),
                                   cart_follow::mounted(option)});
        }
        for (const auto& [id, actor] : online->actors()) {
            if (actor.info.option & hidden_options) continue;
            const auto found = online->carts.find(id);
            const int from_option = cart_follow::cart_from_option(actor.info.option);
            if (found == online->carts.end() && !from_option) continue;
            cart_owners.push_back({&actor.motion, id,
                                   cart_follow::picture(actor.info.look.job,
                                                        from_option ? from_option : found->second),
                                   cart_follow::mounted(actor.info.option)});
        }
    }
    for (const auto& owner_entry : cart_owners) {
        const int type = owner_entry.picture;
        auto art = cart_art.find(type);
        if (art == cart_art.end()) {
            CartArt loaded;
            const std::string path = cart_follow::sprite_path(type);
            const auto spr = files.read(path + ".spr");
            const auto act = files.read(path + ".act");
            if (spr && act) {
                try {
                    loaded.sprite = ro::read_spr(*spr);
                    loaded.animation = ro::read_act(*act);
                } catch (const std::exception& error) {
                    std::cerr << "cart sprite " << path << ": " << error.what() << '\n';
                    loaded = {};
                }
            } else {
                std::cerr << "cart sprite: " << path << ".spr not found\n";
            }
            art = cart_art.emplace(type, std::move(loaded)).first;
        }
        if (!art->second.sprite || !art->second.animation || art->second.animation->actions.empty()) continue;
        {
            const auto& owner = *owner_entry.who;
            // EntityWalk.js entitiesWalkProcess: the cart trails the owner.
            const auto& placed = cart_carts.update(
                owner_entry.id, {owner.x / cell_size, owner.z / cell_size, owner.direction % 8,
                                 owner.walking(), owner_entry.mounted});
            const auto facing = placed.direction % 8;
            const double cx = placed.x * cell_size, cz = placed.y * cell_size;
            const auto& actions = art->second.animation->actions;
            const std::size_t base = placed.walking && actions.size() >= 16 ? 8 : 0;
            const std::size_t action =
                std::min(actions.size() - 1, base + (facing + camera.act_direction()) % 8);
            std::size_t frame = 0;
            if (const auto count = actions[action].frames.size(); count > 1 && placed.walking) {
                const double frame_ms = std::max(1.0, double(actions[action].interval) * 24.0);
                frame = std::size_t(scene_clock::now_ms() / frame_ms) % count;
            }
            const auto key = std::tuple{type, action, frame};
            auto image = cart_frames.find(key);
            if (image == cart_frames.end() && !actions[action].frames.empty()) {
                std::vector<ro::DrawCommand> commands;
                for (const auto& layer : actions[action].frames[frame].layers) commands.push_back({0, layer, 0, 0});
                const auto* sprite = &*art->second.sprite;
                image = cart_frames
                            .emplace(key, ro::rasterize(commands, [&](std::uint32_t) -> const ro::Sprite* {
                                return sprite;
                            }))
                            .first;
            }
            if (image != cart_frames.end()) {
                // review client#12: sorted at the cart's ground height, where draw_cart draws it.
                const float cart_y = world.map->altitude.height_at(float(cx), float(cz)).value_or(0);
                cart_draws.push_back(CartDraw{transform(camera.view, {float(cx), cart_y, float(cz), 1})[2], float(cx),
                                              float(cz), &image->second});
            }
        }
    }
    cart_carts.sweep();
    collect_companions();
    std::ranges::sort(cart_draws, {}, &CartDraw::depth);
    carts_drawn = 0;
}

void ClientApp::collect_companions() {
    using companion_follow::Kind;
    const double now = scene_clock::now_ms();
    const auto ground = [&](double x, double z) { return world.map->altitude.height_at(float(x), float(z)).value_or(0); };
    const auto picture_of = [](const CartArt& art, const auto& frame) {
        std::vector<ro::DrawCommand> commands;
        for (const auto& layer : frame.layers) commands.push_back({0, layer, 0, 0});
        const auto* sprite = &*art.sprite;
        return ro::rasterize(commands, [&](std::uint32_t) -> const ro::Sprite* { return sprite; });
    };
    // The name and health bar of the last frame, over the head of someone whose falcon hangs there too.
    const auto raise = [&](const Character& who, std::uint32_t id, int below) -> double {
        const auto labels = label_stacks.find(id);
        if (labels == label_stacks.end()) return 0;
        const float feet = ground(who.x, who.z);
        const auto screen_y = [&](float up, float eye_up) {
            auto eye = transform(camera.view, {float(who.x), feet + up, float(who.z), 1});
            eye[1] += eye_up;
            const auto clip = transform(camera.projection, eye);
            return clip[3] > 0 ? (1 - double(clip[1]) / clip[3]) * 0.5 * height : 0.0;
        };
        const float hangs = float(companion_follow::falcon_height);
        return companion_follow::raise_above(screen_y(hangs, -float(below) * sprite_scale),
                                             screen_y(0, float(labels->second.head) * sprite_scale) - labels->second.pixels,
                                             screen_y(hangs, 0) - screen_y(hangs + 1, 0));
    };
    const auto art_of = [&](Kind kind, std::uint32_t job) -> const CompanionArt* {
        for (const auto& [spr_path, act_path] : companion_follow::pictures(kind, job)) {
            auto art = companion_art.find(act_path);
            if (art == companion_art.end()) {
                CompanionArt loaded;
                const auto spr = files.read(spr_path), act = files.read(act_path);
                if (spr && act) {
                    try {
                        loaded.sprite = ro::read_spr(*spr);
                        loaded.animation = ro::read_act(*act);
                        const auto& actions = loaded.animation->actions;
                        for (std::size_t i = 0; i < std::min<std::size_t>(8, actions.size()); ++i) {
                            for (const auto& frame : actions[i].frames) {
                                const auto image = picture_of(loaded, frame);
                                loaded.below = std::max(loaded.below, int(image.image.height) - int(image.origin_y));
                            }
                        }
                    } catch (const std::exception& error) {
                        std::cerr << "companion sprite " << act_path << ": " << error.what() << '\n';
                        loaded = {};
                    }
                }
                art = companion_art.emplace(act_path, std::move(loaded)).first;
            }
            if (art->second.sprite && art->second.animation && art->second.animation->actions.size() >= 8) return &art->second;
        }
        return nullptr;
    };
    const auto add = [&](const Character& who, std::uint32_t id, std::uint32_t job, std::uint32_t option) {
        for (const Kind kind : {Kind::falcon, Kind::warg}) {
            if (!companion_follow::out(kind, option)) continue;
            const auto* art = art_of(kind, job);
            if (!art) continue;
            const auto& at = companions.update(id, kind, {who.x, who.z, who.direction % 8, who.dead(),
                                                           kind == Kind::falcon ? raise(who, id, art->below) : 0}, now);
            const auto& actions = art->animation->actions;
            const std::size_t row = at.action * 8 + 7 < actions.size() ? at.action * 8 : 0;
            const std::size_t action = row + (at.direction + camera.act_direction()) % 8;
            const auto count = actions[action].frames.size();
            if (!count) continue;
            // As the pushcart's: an ACT counts in 24 ms.
            const auto step = std::size_t((now - at.since_ms) / std::max(1.0, double(actions[action].interval) * 24.0));
            const std::size_t frame = at.still                              ? 0
                                      : at.action == companion_follow::dead ? std::min(step, count - 1)
                                                                            : step % count;
            const auto key = std::tuple{art, action, frame};
            auto image = companion_frames.find(key);
            if (image == companion_frames.end()) {
                image = companion_frames.emplace(key, picture_of(*art, actions[action].frames[frame])).first;
            }
            const float x = float(at.x), z = float(at.z);
            cart_draws.push_back(CartDraw{transform(camera.view, {x, ground(x, z), z, 1})[2], x, z, &image->second,
                                          float(at.lift), companion_follow::shadow(kind, job),
                                          kind == Kind::warg ? float(art->below) * sprite_scale : 0});
        }
    };
    if (online) {
        // Blitz Beat (online_skills.cpp): from where the falcon is to the feet of whom it hits.
        for (const auto& [from, to] : online->falcon_dives) {
            const Character* target = to == online->self() ? &hero : nullptr;
            if (const auto it = online->actors().find(to); it != online->actors().end()) target = &it->second.motion;
            const Character* owner = from == online->self() ? &hero : nullptr;
            if (const auto it = online->actors().find(from); it != online->actors().end()) owner = &it->second.motion;
            if (!target || !owner) continue;
            companions.dive(from, target->x, target->z, ground(target->x, target->z) - ground(owner->x, owner->z));
        }
        online->falcon_dives.clear();
        add(hero, online->self(), online->sheet().job, online->self_state.option);
        for (const auto& [id, actor] : online->actors()) {
            // The bits mean this for players only (rathena status.hpp).
            if ((actor.info.option & hidden_options) || !online->is_player(id)) continue;
            add(actor.motion, id, actor.info.look.job, actor.info.option);
        }
    }
    companions.sweep();
}

void ClientApp::render_units() {
    heights = {};
    heights.reserve(billboards.size());
    hits.clear();
    own_pet_hit.reset(); // social
    own_companion_hit[0].reset(), own_companion_hit[1].reset(); // companion-menu
    // renderBeforeEntities rows (effect_order.hpp), kept from the last frame.
    effects_before_units.replay(*world.renderer, camera.projection, camera.view);
    // ui-finish: the lock-on arrow starts over when the target changes (lock_on.hpp).
    (void)lock_on.image(lock_on_target(), scene_clock::now_ms());
    if (static std::uint32_t traced = 0; options.trace && lock_on_target() != traced) { // verify-companions
        traced = lock_on_target();
        std::cerr << "lock-on: " << (traced ? "target " + std::to_string(traced) : std::string("none")) << '\n';
    }
    for (const auto& board : billboards) {
        draw_cart(board.depth);
        Tint tint{1, 1, 1, 1};
        std::uint16_t body = 0;
        if (online && board.self) {
            const auto& own = online->self_state;
            tint = tint_of(own.body_state, own.health_state, own.option, true);
            body = own.body_state;
        } else if (online && board.id && !board.item) {
            if (const auto it = online->actors().find(board.id); it != online->actors().end()) {
                const auto& info = it->second.info;
                tint = tint_of(info.body_state, info.health_state, info.option, false);
                body = info.body_state;
                // skill-motion: EntityRender.js renderLayer, a vanishing unit's
                // alpha 1 - (now - remove_tick) / remove_delay.
                if (const auto& gone = it->second; gone.remove_delay_ms > 0 && gone.remove_in_ms >= 0) {
                    tint[3] *= float(std::clamp(gone.remove_in_ms / gone.remove_delay_ms, 0.0, 1.0));
                }
            }
        }
        // CasterStrobe.js / CasterMarks.js / body_effects.cpp: the caster's colour.
        // fx-func: offline, the hero under its stand-in ID (offline_hero.hpp).
        const std::uint32_t body_unit = board.item ? 0
                                        : online   ? (board.self ? online->self() : board.id)
                                        : board.self ? offline_hero_unit
                                                     : board.id;
        if (body_unit) {
            if (const auto color = func_effects.body_color(body_unit, scene_clock::now_ms(),
                                                           unit_casting(body_unit))) {
                for (int c = 0; c < 4; ++c) tint[std::size_t(c)] *= std::clamp((*color)[std::size_t(c)], 0.0f, 1.0f);
            }
        }
        const bool still = body == 1 || body == 2;
        // Ground shadow first (entity_shadow.hpp), not for items.
        if (game_windows.settings.shadows && !board.item && tint[3] > 0) {
            std::uint32_t job = 0;
            if (online && board.self) job = online->sheet().job;
            else if (online && board.id) {
                if (const auto it = online->actors().find(board.id); it != online->actors().end()) {
                    job = it->second.info.look.job;
                }
            }
            if (EntityShadow::shown(job, board.who->sitting, board.who->dead())) {
                if (!entity_shadow) entity_shadow.emplace(files);
                if (const auto* image = entity_shadow->image(job)) {
                    // Altitude.getCellHeight + 0.05 cells (EntityRender.js).
                    const float feet_y = world.map->altitude.height_at(board.who->x, board.who->z).value_or(0) +
                                         0.05f * cell_size;
                    world.renderer->draw_shadow(camera.projection, camera.view,
                                                {float(board.who->x), feet_y, float(board.who->z)}, *image,
                                                sprite_scale);
                }
            }
        }
        world.renderer->light_units_at(
            Vec3{float(board.who->x), world.map->altitude.height_at(board.who->x, board.who->z).value_or(0) + 5, float(board.who->z)},
            game_windows.settings.shadows && !board.item);
        const auto drawn = board.model ? draw_unit_model(*board.model, *board.who, tint) // 318-gr2.md
                           : board.art ? draw_doll(*board.art, *board.who, board.head_direction, board.player_body,
                                                   tint, still, body_unit, board.shared)
                           : board.image ? draw_marker(*board.image, *board.who)
                                         : Drawn{invisible_units::default_pick.origin_x, invisible_units::default_pick.origin_y,
                                                 invisible_units::default_pick.width,
                                                 invisible_units::default_pick.height}; // nothing drawn, default picking
        world.renderer->light_units_at(std::nullopt);
        // ui-finish: EntityControl.js onFocus attachment 'lockon' on the attack target.
        // target-snap: while aiming, on the unit the click would hit (lock_on_target).
        if (online && board.id && !board.item && !board.self && board.id == lock_on_target()) draw_lock_on(*board.who);
        else if (online && board.self && aim_preview && aim_preview == board.id) draw_lock_on(*board.who);
        else if (options.lock_on_test && board.self) draw_lock_on(*board.who); // offline check of the arrow
        // float57: names, HP bars, damage numbers and emotions hang from the
        // frame's top, but a DIE action's frames climb (poring 29 -> 180 px):
        // a dead unit keeps the height it had alive (head_anchor.hpp).
        heights.push_back(held_heights.height(board.item ? 0 : board.id, drawn.origin_y, board.who->dead()));
        // EntitySound.js: a body frame with a sound plays it once per
        // (action, frame); "atk" is the weapon's swing (WeaponSound).
        if (board.art && !board.item && drawn_body && !drawn_body->sound.empty() && online) {
            const auto unit = board.self ? online->self() : board.id;
            // ...and again after a new action starts (EntityAction.js setAction
            // calls sound.free(); Character::plays, skill-polish).
            const std::tuple<std::size_t, std::size_t, std::string, unsigned> key{
                drawn_body->frame.action, drawn_body->frame.frame, drawn_body->sound, board.who->plays};
            if (unit && body_sounds[unit] != key) {
                body_sounds[unit] = key;
                std::string name = drawn_body->sound;
                if (name == "atk") {
                    const auto look = online->look_of(unit);
                    const std::uint32_t weapon = look ? weapon_look::sound_type(*db, look->weapon) : 0; // weapon_look.hpp
                    const auto& names = db->sounds(ro::AppearanceDb::SoundTable::weapon, weapon);
                    name = names.empty() ? "" : names[std::size_t(scene_clock::ticks()) % names.size()];
                }
                if (!name.empty()) pending_sounds.push_back({name, scene_clock::now_ms(), float(board.who->x), float(board.who->z)});
            }
        }
        drawn_body.reset();
        // Clickable monsters (alive) and items: the sprite's screen
        // rectangle, at least 24 pixels so small ones can be hit.
        const bool player = !board.item && !board.monster && board.player_body && board.id;
        const bool own_pet = online && board.id && !board.item && board.id == online->window_data.pet.gid; // social
        // companion-menu: the hero's own homunculus / mercenary.
        int own_companion = -1;
        if (online && board.id && !board.item) {
            const auto& wd = online->window_data;
            if (wd.homun.known && !(wd.homun.flags & 2) && board.id == wd.homun.gid) own_companion = 0;
            else if (wd.merc.known && board.id == wd.merc.gid) own_companion = 1;
        }
        if (!board.item && !player && !board.npc && !own_pet && own_companion < 0 &&
            (!board.monster || board.who->dead())) {
            continue;
        }
        // A hidden or cloaked unit is drawn with alpha 0 (tint_of) and is no
        // click target either: rathena cloakonnpc sends OPTION_CLOAK
        // (npc_enable_target, clif_changeoption_target) for an NPC another
        // one stands in for, as the Novice Academy's Wounded Swordsman.
        if (online && board.id && !board.item && !board.self && (online->option_of(board.id) & hidden_options)) continue;
        const auto& who = *board.who;
        // target-snap: a sprite's box comes from its standing frame, so it
        // does not jump with the walk / attack frames (target_snap.hpp).
        const Drawn box = board.art && !board.model ? idle_frame(*board.art, who, board.player_body, board.id, board.shared) : drawn;
        const float feet_y = world.map->altitude.height_at(who.x, who.z).value_or(0);
        const auto eye = transform(camera.view, {float(who.x), feet_y, float(who.z), 1});
        const auto top_left = to_screen({eye[0] - float(box.origin_x) * sprite_scale,
                                         eye[1] + float(box.origin_y) * sprite_scale, eye[2], 1},
                                        width, height);
        const auto bottom_right =
            to_screen({eye[0] + (float(box.width) - float(box.origin_x)) * sprite_scale,
                       eye[1] - (float(box.height) - float(box.origin_y)) * sprite_scale, eye[2], 1},
                      width, height);
        if (!top_left || !bottom_right) continue;
        Hit hit{board.id, (*top_left)[0], (*top_left)[1], (*bottom_right)[0], (*bottom_right)[1], eye[2],
                board.item, player, board.npc};
        hit = target_snap::widen(hit); // at least 24 x 24 pixels
        hit.cell_x = int(who.x / cell_size), hit.cell_y = int(who.z / cell_size);
        if (own_companion >= 0) { // companion-menu: like the pet below
            own_companion_hit[own_companion] = hit;
            continue;
        }
        if (own_pet) { // social: not a click target, only the right-click menu
            own_pet_hit = hit;
            continue;
        }
        hits.push_back(hit);
    }
    idle_frames.sweep(); // target-snap: forget units no longer drawn
    held_heights.sweep(); // float57
    doll_pictures.trim();
    draw_cart();
}

void ClientApp::render_water() {
    world.renderer->draw_water(camera.projection, camera.view);
    world.renderer->draw_faded(camera.projection, camera.view);
}

auto ClientApp::tint_of(std::uint16_t body, std::uint16_t health, std::uint32_t option, bool self) -> Tint {
    Tint tint{1, 1, 1, 1};
    if (body == 1) tint = {0.1f, 0.1f, 0.1f, 1};
    else if (body == 6) tint = {0.3f, 0.3f, 0.3f, 1};
    else if (body == 2) tint = {0, 0.4f, 0.8f, 1};
    if (health & 0x1) tint[0] *= 0.9f, tint[1] *= 0.4f, tint[2] *= 0.8f;
    if (health & 0x2) tint[0] *= 0.5f, tint[1] *= 0.15f, tint[2] *= 0.1f;
    if (option & hidden_options) tint[3] = self ? 0.4f : 0;
    return tint;
}

void ClientApp::apply_tint(ro::RasterImage& image, const Tint& tint) {
    if (tint == Tint{1, 1, 1, 1}) return;
    for (auto& pixel : image.image.pixels) {
        // Grey stone keeps some of the picture: blend towards the
        // tint instead of multiplying to near black.
        for (int c = 0; c < 3; ++c) {
            pixel[c] = std::uint8_t(std::clamp(float(pixel[c]) * (0.35f + 0.65f * tint[c]), 0.f, 255.f));
        }
        pixel[3] = std::uint8_t(float(pixel[3]) * tint[3]);
    }
}

auto ClientApp::draw_doll(const ro::ResolvedAppearance& art, const Character& who, unsigned head_direction, bool player_body, const Tint& tint, bool still, std::uint32_t unit, const DollPictures::Doll* shared) -> Drawn {
    const double body_now = scene_clock::now_ms();
    ro::DollPose pose;
    pose.base_action = who.walking() ? 1 : who.sitting && player_body ? 2 : 0;
    // Only player stand/sit frames are head directions; NPC and
    // monster idle frames are an animation.
    pose.idle_head_pose = player_body && ro::is_head_pose_action(pose.base_action);
    // Turns some effects put on the body (body_effects.cpp).
    pose.character_direction = (who.direction + func_effects.body().turn(unit, who.direction, body_now)) % 8;
    // fx-rest: an effect drawn in code turning the unit (rustnarok effects.rs
    // turned, Windmill's spin); rot_of degrees grow as the direction shrinks.
    if (const std::uint32_t spun = unit ? unit : !online && &who == &hero ? procedural_hero : 0u) {
        const int steps = int(procedural_fx.turn(spun, body_now) / 45) % 8;
        pose.character_direction = (pose.character_direction + 8 - unsigned(steps)) % 8;
    }
    pose.camera_direction = camera.act_direction();
    // Many NPC ACTs have only a standing action, some only one
    // direction: fall back instead of drawing nothing.
    const auto& clips = art.assets.front().animation.actions;
    const auto actions = clips.size();
    if (actions < 8) pose.character_direction = pose.camera_direction = 0;
    // skill-motion: the action step and frame at this time (actor_motion.hpp,
    // EntityRender.js calcAnimation): each step plays its own body ACT clip
    // at the ACT's delay (or the step's speed), not stretched to a duration.
    const auto group_of = [&](const actor_motion::Step& step) {
        const auto group = player_body ? step.player_action : step.other_action;
        return actions < (group + 1) * 8 ? std::size_t(0) : group;
    };
    const auto clip_of = [&](const actor_motion::Step& step) {
        actor_motion::Clip clip;
        if (!actions) return clip;
        const auto index = group_of(step) * 8 + (pose.character_direction + pose.camera_direction) % 8;
        const auto& action = clips[index % actions];
        clip.frames = std::max<std::size_t>(action.frames.size(), 1);
        // ro_core paperdoll.cpp duration(): interval x 24 ms, 150 without one.
        clip.delay_ms = std::isfinite(action.interval) && action.interval > 0 ? double(action.interval) * 24.0 : 150.0;
        return clip;
    };
    std::optional<actor_motion::Where> shown;
    if (who.act) {
        if (const auto where = actor_motion::locate(who.act->steps, who.act->elapsed, clip_of); !where.idle) {
            shown = where;
            pose.base_action = group_of(who.act->steps[where.step]);
            pose.idle_head_pose = false;
            pose.repeat = false;
            pose.fixed_frame = where.frame;
        }
    }
    if (actions < (pose.base_action + 1) * 8) pose.base_action = 0;
    pose.head_direction = head_direction % 3;
    if (!shown) pose.elapsed_ms = who.idle_ms;
    if (who.walking()) pose.walk_distance_cells = who.walked_cells;
    // Stone and freeze stop the animation on its first frame
    // (roBrowserLegacy EntityState.js: animation.play = false).
    if (still) {
        pose.elapsed_ms = 0;
        pose.walk_distance_cells = 0;
    }
    const auto commands = art.compose(pose);
    drawn_body = still ? std::nullopt : art.body_frame(pose);
    // smooth58: with sprite smoothing the scaled / turned ACT layers (often
    // headgear, weapons, mounts) are sampled bilinearly as they are composed,
    // not only the finished frame on the GPU (sprite_filter.hpp).
    const auto sampling = sprite_filter::smooth() ? ro::RasterSampling::smooth : ro::RasterSampling::nearest;
    ro::RasterImage own; // this unit's alone, or its painted copy of the shared one
    const auto* picture = &own;
    if (shared && *shared) {
        picture = &doll_pictures.get(*shared, commands, sampling);
    } else {
        own = ro::rasterize(
            commands,
            [&](std::uint32_t asset) -> const ro::Sprite* {
                return asset < art.assets.size() ? &art.assets[asset].sprite : nullptr;
            },
            sampling);
    }
    const float feet_y = world.map->altitude.height_at(who.x, who.z).value_or(0);
    // Halo, after-images, glow copy and split images, and the body's
    // size and added light (body_effects.cpp).
    const Vec3 feet{float(who.x), feet_y, float(who.z)};
    float body_scale = sprite_scale * func_effects.body().size(unit, body_now);
    // mechanics: baby jobs at 4/5 size (job_titles.hpp is_baby).
    if (player_body && online && unit) {
        if (const auto look = online->look_of(unit); look && job_titles::is_baby(look->job)) {
            body_scale *= job_titles::baby_size;
        }
    }
    if (tint[3] > 0) {
        // The unit's statuses (ASSUMPTIO halo, status after-images;
        // second_body.hpp); --status-test / --blur-test put them on
        // the hero, offline too (a stand-in unit ID there).
        const std::set<std::uint32_t>* body_statuses = nullptr;
        if (online && unit) {
            if (const auto found = online->unit_statuses.find(unit); found != online->unit_statuses.end()) {
                body_statuses = &found->second;
            }
        }
        const bool body_test = &who == &hero && (options.blur_test || !options.status_test.empty());
        if (body_test && !options.status_test.empty()) body_statuses = &options.status_test;
        // Blur type 5 snapshots on attacks: the attack actions this
        // client plays (players 5, others 2; Character::Act).
        const bool attacking = shown && !who.dead() && pose.base_action == (player_body ? 5u : 2u);
        BodyEffects::Sprite body{*picture, feet, body_scale, tint, who.walking()};
        body.attacking = attacking;
        body.statuses = body_statuses;
        body.direction = who.direction; // status-fx: Kagemusya's copies stand behind it
        if (body_test) body.blur_test = options.blur_test;
        func_effects.body().draw_before(unit ? unit : body_test ? 0xfffffffeu : 0u, body, camera.projection,
                                        camera.view, body_now);
    }
    // fx-proc (render_effects_procedural.cpp): the body copies and colour the
    // effects drawn in code give the unit (the hero offline too).
    const std::uint32_t procedural_unit = unit ? unit : !online && &who == &hero ? procedural_hero : 0u;
    std::optional<ro::RasterImage> plain;
    bool painted = false;
    if (procedural_unit) {
        const auto glow = procedural_fx.glow(procedural_unit, body_now);
        if (glow.flags || glow.squash || glow.shaking) plain = *picture; // fx-rest: the shake
        painted = glow.tint || glow.alpha;
    }
    // A body that fades away has another opacity in every picture. The renderer
    // gets it with the draw: in the pixels it made a new image, and so a new
    // texture, of each dead monster every time (60 of them: 120 ms a picture).
    const bool opacity_drawn = tint[3] < 1 && !plain && !func_effects.body().adds(unit, body_now);
    const Tint paint = opacity_drawn ? Tint{tint[0], tint[1], tint[2], 1} : tint;
    if (painted || paint != Tint{1, 1, 1, 1}) {
        if (picture != &own) own = *picture, picture = &own;
        apply_tint(own, paint);
        procedural_body_tint(procedural_unit, own, body_now);
    }
    const auto& image = *picture;
    if (tint[3] > 0 &&
        !func_effects.body().draw_added(unit, {image, feet, body_scale}, camera.projection, camera.view, body_now) &&
        !(plain && draw_procedural_body(procedural_unit, player_body, image, feet, body_scale, body_now))) {
        world.renderer->draw_billboard(camera.projection, camera.view, feet, image, body_scale,
                                       opacity_drawn ? tint[3] : 1.f);
    }
    if (tint[3] > 0 && plain) draw_procedural_copies(procedural_unit, player_body, *plain, feet, body_scale, body_now);
    return Drawn{image.origin_x, image.origin_y, image.image.width, image.image.height};
}

auto ClientApp::draw_marker(const ro::RasterImage& image, const Character& who) -> Drawn {
    const float feet_y = world.map->altitude.height_at(who.x, who.z).value_or(0);
    world.renderer->draw_billboard(camera.projection, camera.view, {float(who.x), feet_y, float(who.z)}, image,
                                   sprite_scale);
    return Drawn{image.origin_x, image.origin_y, image.image.width, image.image.height};
}

// 318-gr2.md: the model stands on the feet, turned to the unit's direction. The
// click box and label height are the model's box in sprite pixels
// (sprite_scale world units each), the feet at its bottom centre.
auto ClientApp::draw_unit_model(const unit_model::Prepared& model, const Character& who, const Tint& tint) -> Drawn {
    const float feet_y = world.map->altitude.height_at(who.x, who.z).value_or(0);
    // 318-gr2.md: death and the monster one-shots (attack action 2, hurt 3,
    // Character::Act) play their bank from their start; otherwise the unit
    // walks or idles on the client's clock.
    using unit_model::Action;
    auto action = Action::idle;
    float seconds = float(scene_clock::ticks()) / 1000.0f;
    if (who.act && !who.act->steps.empty()) {
        const auto other = who.act->steps.front().other_action;
        action = who.act->dead ? Action::dead : other == 2 ? Action::attack : other == 3 ? Action::damage : Action::idle;
        if (action != Action::idle) seconds = float(who.act->elapsed) / 1000.0f;
    }
    const bool moving = who.walking();
    if (action == Action::idle && moving) action = Action::move;
    const auto parts = unit_model::animate(model, seconds, action, moving);
    world.renderer->draw_unit_model(camera.projection, camera.view, model, parts,
                                    {float(who.x), feet_y, float(who.z)}, unit_model::facing_degrees(who.direction),
                                    tint);
    const float wide = std::max(model.high[0] - model.low[0], model.high[2] - model.low[2]);
    const auto w = unsigned(std::ceil(wide / sprite_scale));
    const auto h = unsigned(std::ceil(std::max(model.high[1], 0.0f) / sprite_scale));
    return Drawn{int(w / 2), int(h), w, h};
}

float ClientApp::depth_of(const Character& who) {
    // review client#12: at the feet's ground height, as the billboards are
    // drawn (EntityRender.js renderGUI takes entity.position[2] too).
    const float feet_y = world.map->altitude.height_at(who.x, who.z).value_or(0);
    return transform(camera.view, {float(who.x), feet_y, float(who.z), 1})[2];
}

// Draw the carts farther than `depth` (all of them by default).
void ClientApp::draw_cart(float depth) {
    for (; carts_drawn < cart_draws.size() && cart_draws[carts_drawn].depth < depth; ++carts_drawn) {
        const auto& cart = cart_draws[carts_drawn];
        const float feet_y = world.map->altitude.height_at(cart.x, cart.z).value_or(0);
        if (cart.shadow > 0 && game_windows.settings.shadows) {
            if (!entity_shadow) entity_shadow.emplace(files);
            if (const auto* image = entity_shadow->image(0)) { // a body's: a novice has the plain one
                world.renderer->draw_shadow(camera.projection, camera.view,
                                            {cart.x, feet_y + 0.05f * cell_size, cart.z}, *image,
                                            sprite_scale * cart.shadow);
            }
        }
        world.renderer->light_units_at(Vec3{cart.x, feet_y + 5, cart.z}, game_windows.settings.shadows);
        world.renderer->set_depth_pull(cart.pull);
        world.renderer->draw_billboard(camera.projection, camera.view, {cart.x, feet_y + cart.lift, cart.z}, *cart.image,
                                       sprite_scale);
        world.renderer->set_depth_pull(0);
        world.renderer->light_units_at(std::nullopt);
    }
}

} // namespace client
