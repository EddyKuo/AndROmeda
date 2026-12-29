// Draw phases 7, 8, 10-12: weather and screen effects, names over heads, HUD, FPS, cursor.
// Moved out of main.cpp run() (refactor stages A and D).
#include "app/client_app.hpp"
#include "locale/server_words.hpp"
#include "world/scene_ticks.hpp"
#include "render/plugin_overlay_draw.hpp"
#include "skills/status_icons.hpp"
#include "ui/room_sign.hpp"
#include "ui/ui_scale.hpp"
#include "world/emotion_anchor.hpp"

#include <algorithm>
#include <cmath>
#include <ctime>
#include <iostream>
#include <numbers>
#include <sstream>

namespace client {

// An emotion's picture at an age (emotion.spr/.act, read on first use).
const ro::RasterImage* ClientApp::emotion_image(int emotion_action, double age_ms) {
    if (!emotion_art_loaded) {
        emotion_art_loaded = true;
        const auto spr = files.read("data/sprite/이팩트/emotion.spr");
        const auto act = files.read("data/sprite/이팩트/emotion.act");
        if (spr && act) {
            try {
                emotion_sprite = ro::read_spr(*spr);
                emotion_animation = ro::read_act(*act);
            } catch (const std::exception& error) {
                std::cerr << "emotion sprite: " << error.what() << '\n';
                emotion_sprite.reset();
            }
        }
    }
    if (!emotion_sprite || !emotion_animation) return nullptr;
    if (emotion_action < 0 || std::size_t(emotion_action) >= emotion_animation->actions.size()) return nullptr;
    const auto& action = emotion_animation->actions[std::size_t(emotion_action)];
    if (action.frames.empty()) return nullptr;
    // review client#7: a NaN or 0 interval falls back to 100 ms as
    // EntityAttachments.js renderAttachment does
    // (Math.max(1, attachment.delay || action.delay || 100)).
    const double interval = double(action.interval);
    const double frame_ms =
        std::isnan(interval) || interval == 0 ? 100.0 : std::max(1.0, interval * 24.0);
    const auto frame = std::size_t(std::max(0.0, age_ms) / frame_ms) % action.frames.size();
    const auto key = std::pair{emotion_action, frame};
    auto image = emotion_frames.find(key);
    if (image == emotion_frames.end()) {
        std::vector<ro::DrawCommand> commands;
        // review client#7: each layer at its ACT position (EntityRender.js
        // renderLayer: offset = layer.pos + pos), not all at (0, 0).
        for (const auto& layer : action.frames[frame].layers) {
            commands.push_back({0, layer, layer.position.x, layer.position.y});
        }
        image = emotion_frames
                    .emplace(key, ro::rasterize(commands, [&](std::uint32_t) -> const ro::Sprite* {
                        return &*emotion_sprite;
                    }))
                    .first;
    }
    return &image->second;
}

void ClientApp::render_weather() {
    {
        // Weather and the hero's screen effects (ScreenEffectManager.js),
        // over the scene and under the names and windows.
        const double now = scene_clock::now_ms();
        const float zoom = camera.distance / 2.5f; // Camera.zoomFinal: distance = zoom / 2 cells (推論)
        weather.enter_map(world.name, now);
        screen_effects.enter_map(world.name);
        {
            // hd2d phase 2: ambient dust and sunbeams from the options.
            const auto& g = game_windows.graphics.options;
            const auto by_map = g.ambient_auto ? ambient::for_map(world.name) : ambient::MapAmbient{};
            weather.set_ambient(g.ambient_dust || by_map.dust, g.ambient_beams || by_map.beams);
        }
        if (weather.active()) {
            const Weather::Frame frame{
                camera.projection, camera.view, *world.renderer,
                [&](float wx, float wz) { return world.map->altitude.height_at(wx, wz).value_or(0); },
                {float(hero.x), world.map->altitude.height_at(hero.x, hero.z).value_or(0), float(hero.z)}, zoom, now,
                options.fog ? world.renderer->fog() : std::optional<MapFog>{}, weather_extra.night(),
                world.renderer->light_direction()};
            weather.draw_ground(frame);
            weather.draw(frame);
        }
        if (online) {
            // EFST_HEALTHSTATE_POISON 883 / _BLIND 887 / EFST_ILLUSION 34, or
            // the health state's poison (0x1) / blind (0x10) bits.
            const auto health = online->self_state.health_state;
            screen_effects.update(online->statuses.contains(883) || (health & 0x1),
                                  online->statuses.contains(887) || (health & 0x10), online->statuses.contains(34));
        }
        supersample.finish(); // hd-render: the big picture averaged into the scene (no-op at 1)
        gpu_timer.mark(1); // hd2d: --gpu-timing
        const auto post_start = SDL_GetTicksNS();
        post_process.finish(); // entity-fx: GraphicsOption effects, then the scene to the window
        gpu_timer.add_post_cpu(double(SDL_GetTicksNS() - post_start) / 1e6);
        gpu_timer.mark(2);
        gpu_timer.end_frame(double(SDL_GetTicksNS()) / 1e6);
        if (options.post_bench > 0 && post_bench_from_ms != -2 && !world.name.empty() && (!online || online->ready())) {
            // hd2d phase 2 (--post-bench): once, 5 s after the first map is in.
            if (post_bench_from_ms < 0) post_bench_from_ms = now;
            else if (now - post_bench_from_ms > 5000) {
                const double ms = gpu_timer.measure(
                    options.post_bench, [](void* p) { static_cast<PostProcess*>(p)->finish_again(); }, &post_process);
                std::cerr << "post-bench: " << options.post_bench << " runs, " << ms << " ms gpu each\n";
                post_bench_from_ms = -2; // done
            }
        }
        screen_effects.draw(pixel_w, pixel_h, zoom, weather.overlay(), [&] { weather.draw_lightning(pixel_w, pixel_h); });
        weather_extra.after_weather(weather, audio, now, options.trace);
        if (options.trace && frame_count % 120 == 0 && (weather.active() || weather_extra.sky.clouds())) {
            std::cerr << "weather:" << weather.describe() << weather_extra.describe() << '\n';
        }
    }
}

void ClientApp::render_labels() {
    // Names and HP bars above the heads, in screen space after every
    // sprite so nothing covers them.
    heads = {}; // unit ID -> head position on screen
    hidden_sign_heads = {};
    emotion_spots = {};
    if (text) {
        client::plugins::draw_mark_labels(*world.renderer, *text, world.map->altitude, camera.projection, camera.view,
                                          game_windows.plugin_ui.marks(), cell_size, width, height); // plugins
        for (std::size_t i = 0; i < billboards.size(); ++i) {
            const auto& board = billboards[i];
            // Hidden players and monsters show no name or HP either; a hidden NPC still shows its waiting room.
            bool hidden = false;
            if (online && board.id && !board.self && !board.item) {
                if (const auto it = online->actors().find(board.id);
                    it != online->actors().end() && (it->second.info.option & hidden_options)) {
                    const auto sign = online->room_signs.find(board.id);
                    if (sign == online->room_signs.end() || !room_sign::shown_while_hidden(sign->second)) continue;
                    hidden = true;
                }
            }
            const auto& who = *board.who;
            const float feet_y = world.map->altitude.height_at(who.x, who.z).value_or(0);
            auto eye = transform(camera.view, {float(who.x), feet_y, float(who.z), 1});
            eye[1] += float(heights[i]) * sprite_scale;
            const auto clip = transform(camera.projection, eye);
            if (clip[3] <= 0) continue;
            const float sx = (clip[0] / clip[3] + 1) * 0.5f * float(width);
            float sy = (1 - clip[1] / clip[3]) * 0.5f * float(height) - 4;
            if (sx < -100 || sx > float(width) + 100 || sy < -50 || sy > float(height) + 50) continue;
            if (hidden) {
                hidden_sign_heads[board.id] = {sx, sy};
                continue;
            }
            if (board.id) {
                heads[board.id] = {sx, sy};
                if (const auto spot = emotion_anchor::screen_over_feet(camera.view, camera.projection,
                                                                       {float(who.x), feet_y, float(who.z)},
                                                                       emotion_anchor::lift_px * sprite_scale, width, height)) {
                    emotion_spots[board.id] = *spot;
                }
            }
            if (online && board.id && board.id == online->target()) {
                world.renderer->draw_overlay(name_image("▼", ro::Rgba{255, 230, 80, 255}, 14), sx, sy - 34, width,
                                             height);
            }
            if (board.max_hp > 0 && board.hp >= 0) {
                // 1-pixel black frame; green for the hero, red for others.
                constexpr unsigned bar_w = 42, bar_h = 6;
                ro::RasterImage bar;
                bar.image.width = bar_w;
                bar.image.height = bar_h;
                bar.image.pixels.assign(bar_w * bar_h, ro::Rgba{20, 20, 20, 230});
                const auto filled = unsigned(std::clamp<double>(double(board.hp) / double(board.max_hp), 0, 1) *
                                             (bar_w - 2) + 0.5);
                const ro::Rgba fill = board.self ? ro::Rgba{60, 200, 60, 255} : ro::Rgba{220, 60, 60, 255};
                for (unsigned y = 1; y + 1 < bar_h; ++y) {
                    for (unsigned x = 1; x + 1 < bar_w; ++x) {
                        bar.image.pixels[y * bar_w + x] = x - 1 < filled ? fill : ro::Rgba{70, 70, 70, 230};
                    }
                }
                bar.origin_x = bar_w / 2;
                bar.origin_y = bar_h;
                world.renderer->draw_overlay(bar, sx, sy, width, height);
                sy -= bar_h + 1;
                if (board.self) {
                    const auto numbers = std::to_string(board.hp) + " / " + std::to_string(board.max_hp);
                    const auto& image = name_image(numbers, white);
                    world.renderer->draw_overlay(image, sx, sy, width, height);
                    sy -= float(image.image.height) - 2;
                }
            }
            // Guild name and position under the player's name (0x0a30).
            if (online && board.id && !board.item && !board.monster && !board.npc) {
                std::string guild_line;
                if (const auto info = online->name_info.find(board.id); info != online->name_info.end()) {
                    if (!info->second.guild.empty()) {
                        guild_line = info->second.guild +
                                     (info->second.position.empty() ? "" : " [" + server_words::guild_position(info->second.position) + "]");
                    }
                } else if (board.self && online->guild.id) {
                    guild_line = online->guild.name;
                }
                if (!guild_line.empty()) {
                    const auto& image = name_image(guild_line, ro::Rgba{170, 220, 255, 255}, 12);
                    world.renderer->draw_overlay(image, sx, sy, width, height);
                    // The emblem left of the guild name.
                    const auto [guild_id, version] = online->unit_guild(board.id);
                    if (const auto* emblem = online->emblem_for(guild_id, version)) {
                        auto placed = *emblem;
                        placed.origin_x = std::int32_t(image.image.width / 2 + placed.image.width + 2);
                        placed.origin_y = std::int32_t(placed.image.height / 2 + image.image.height / 2);
                        world.renderer->draw_overlay(placed, sx, sy, width, height);
                    }
                    sy -= float(image.image.height) - 2;
                }
            }
            // The monster's element left of its name, or alone until the name is known.
            if (board.element_of && game_windows.graphics.options.mob_elements) {
                if (const auto element = mob_element_table.find(board.element_of)) {
                    const float left = board.name.empty()
                                           ? 0.0f
                                           : float(name_image(board.name, board.name_color).image.width) / 2 +
                                                 float(mob_elements::icon_w) / 2 + 1;
                    world.renderer->draw_overlay(element_icon(*element), sx - left, sy + 3, width, height); // 3: level with the text
                }
            }
            if (!board.name.empty()) {
                const auto& image = name_image(board.name, board.name_color);
                world.renderer->draw_overlay(image, sx, sy, width, height);
                sy -= float(image.image.height);
            }
            // This client draws the name and HP bar over the head (the
            // original draws them under the feet): the bubble moves up to
            // clear them when they would overlap (emotion_anchor::above_labels).
            if (const auto spot = emotion_spots.find(board.id); spot != emotion_spots.end()) {
                spot->second[1] = emotion_anchor::above_labels(spot->second[1], sy);
            }
        }
        // Sleep (body state 4) and stun (3): a looping sprite on the head.
        if (online) {
            const auto body_of = [&](std::uint32_t id) -> std::uint16_t {
                if (id == online->self()) return online->self_state.body_state;
                const auto it = online->actors().find(id);
                if (it == online->actors().end() || (it->second.info.option & hidden_options)) return 0;
                return it->second.info.body_state;
            };
            for (const auto& [id, head] : heads) {
                const auto body = body_of(id);
                const char* file = body == 4 ? "status-sleep" : body == 3 ? "status-stun" : nullptr;
                if (!file) continue;
                auto art = head_art.find(file);
                if (art == head_art.end()) {
                    std::optional<HeadArt> loaded;
                    const std::string base = std::string("data/sprite/이팩트/") + file;
                    const auto spr = files.read(base + ".spr");
                    const auto act = files.read(base + ".act");
                    if (spr && act) {
                        try {
                            loaded = HeadArt{ro::read_spr(*spr), ro::read_act(*act), {}};
                        } catch (const std::exception& error) {
                            std::cerr << file << ": " << error.what() << '\n';
                        }
                    }
                    art = head_art.emplace(file, std::move(loaded)).first;
                }
                if (!art->second || art->second->animation.actions.empty()) continue;
                auto& loaded = *art->second;
                const auto& action = loaded.animation.actions.front();
                if (action.frames.empty()) continue;
                const double frame_ms = std::max(1.0, double(action.interval) * 24.0);
                const auto frame = std::size_t(double(SDL_GetTicks()) / frame_ms) % action.frames.size();
                auto image = loaded.frames.find(frame);
                if (image == loaded.frames.end()) {
                    std::vector<ro::DrawCommand> commands;
                    for (const auto& layer : action.frames[frame].layers) commands.push_back({0, layer, 0, 0});
                    image = loaded.frames
                                .emplace(frame, ro::rasterize(commands, [&](std::uint32_t) -> const ro::Sprite* {
                                    return &loaded.sprite;
                                }))
                                .first;
                }
                world.renderer->draw_overlay(image->second, head[0], head[1] + 6, width, height);
            }
        }
        // Emotions: data/sprite/이팩트/emotion.spr/.act, the action for the
        // type, looping for three seconds over the head (emotion_spots).
        if (online && (!online->emotes.empty() || !online->fx.quest_marks().empty())) {
            // entity-fx: quest icons (ZC_QUEST_NOTIFY_EFFECT) loop over their NPC
            // (Entity.js onEntityQuestNotifyEffect: attachment, repeat).
            struct Shown {
                std::uint32_t id;
                int action;
                double age_ms;
            };
            std::vector<Shown> shows;
            for (const auto& [id, shown] : online->emotes) {
                const auto* emotion = std::ranges::find(emotions, shown.type, &Emotion::type);
                if (emotion != std::end(emotions)) shows.push_back({id, emotion->action, shown.age_ms});
            }
            for (const auto& [npc, quest] : online->fx.quest_marks()) {
                if (quest.action >= 0 && !online->emotes.contains(npc)) shows.push_back({npc, quest.action, double(SDL_GetTicks())});
            }
            for (const auto& [id, emotion_action, age_ms] : shows) {
                const auto spot = emotion_spots.find(id);
                if (spot == emotion_spots.end()) continue;
                const auto* image = emotion_image(emotion_action, age_ms);
                if (!image) continue;
                // The ACT's (0, 0) at the anchor 100 sprite px over the feet
                // (emotion_anchor.hpp, EntityAttachments.js head: true);
                // before it was the top of the body sprite less 78 screen
                // px, which put the bubble far too high.
                world.renderer->draw_overlay(*image, spot->second[0], spot->second[1], width, height);
            }
        }
        // The hero's status icons (skill-flow §1, status_icons.hpp): a column
        // of 32x32 pictures from stateiconimginfo.lub at the right edge,
        // 166 px down, as roBrowserLegacy StatusIcons.css / StatusIcons.js
        // place them; the time gone as a pie over the picture; name, time
        // and description on hover, left of the icon. (Before: rows of
        // picture + name across the top centre.)
        if (online && text && db && !online->statuses.empty()) {
            const double now = double(SDL_GetTicks());
            std::vector<std::pair<std::uint64_t, std::uint16_t>> shown;
            for (const auto& [type, active] : online->statuses) shown.emplace_back(active.order, type);
            std::ranges::sort(shown);
            const auto message = [&](std::size_t id, const char* fallback) {
                const auto& rows = online->messages;
                return id < rows.size() && !rows[id].empty() && rows[id].find("\xEF\xBF\xBD") == std::string::npos
                           ? rows[id]
                           : std::string(fallback);
            };
            const auto minute = message(1807, "分"), second = message(1808, "秒"); // DB.getMessage(1807 / 1808)
            std::size_t index = 0;
            // Below the minimap (drawn at y 8 in render_windows.cpp).
            const float column_top = status_icons::column_top(minimap.visible, 8.f + float(minimap.height()));
            std::vector<std::string> hovered;
            float hover_x = 0, hover_y = 0;
            for (const auto& [order, type] : shown) {
                const auto& active = online->statuses.at(type);
                const auto* info = db->status(type);
                // StatusIcons.update: nothing without an icon in the table.
                if (!info || info->icon.empty() || type == ro::protocol::efst_on_push_cart) continue;
                auto picture = status_pictures.find(type);
                if (picture == status_pictures.end()) {
                    ro::RasterImage loaded;
                    if (!info->icon.empty()) {
                        if (const auto bytes = files.read("data/texture/effect/" + info->icon)) {
                            try {
                                loaded.image = ro::read_tga(*bytes);
                            } catch (const std::exception& error) {
                                std::cerr << "status icon " << info->icon << ": " << error.what() << '\n';
                            }
                        }
                    }
                    picture = status_pictures.emplace(type, std::move(loaded)).first;
                }
                // addElement runs once the picture loaded: no picture, no slot.
                if (!picture->second.image.width) continue;
                const auto at = status_icons::slot(index++, float(width), float(height), column_top);
                ro::RasterImage icon;
                icon.image = status_icons::compose(picture->second.image,
                                                   status_icons::pie(active.start_ms, active.ends_ms, now));
                world.renderer->draw_overlay(icon, at.x, at.y, width, height);
                if (mouse_x >= at.x && mouse_x < at.x + float(status_icons::icon_size) && mouse_y >= at.y &&
                    mouse_y < at.y + float(status_icons::icon_size)) {
                    // createElement: the stateiconinfo lines; the "%s" line is
                    // the time left (renderStatus).
                    if (!info->name.empty()) hovered.push_back(info->name);
                    if (const auto left = status_icons::time_left(active.ends_ms, now, minute, second); !left.empty()) {
                        hovered.push_back(left);
                    }
                    hovered.insert(hovered.end(), info->description.begin(), info->description.end());
                    hover_x = at.x + float(status_icons::icon_size);
                    hover_y = at.y;
                }
            }
            if (!hovered.empty()) {
                // .description { right: 33px; top: 0 } of the icon's box.
                const auto tip = ui::tooltip(*text, hovered);
                world.renderer->draw_overlay(tip, hover_x - status_icons::description_gap - float(tip.image.width),
                                             hover_y, width, height);
            }
        }
        // What units said, for five seconds over their heads.
        if (online) {
            for (const auto& [id, said] : online->speech) {
                const auto head = heads.find(id);
                if (head == heads.end()) continue;
                world.renderer->draw_overlay(name_image(said.text, ro::Rgba{255, 255, 255, 255}, 14),
                                             head->second[0], head->second[1] - 62, width, height);
            }
        }
        // Chat room signs over their owners: title and head count.
        sign_hits.clear();
        if (online && text) {
            for (const auto& [owner, sign] : online->room_signs) {
                auto head = heads.find(owner);
                if (head == heads.end()) {
                    head = hidden_sign_heads.find(owner);
                    if (head == hidden_sign_heads.end()) continue;
                }
                const auto box = ui::tooltip(*text, {(sign.type == 0 ? "[\u5bc6] " : "") + sign.title + "  (" +
                                                     std::to_string(sign.users) + "/" + std::to_string(sign.limit) + ")"});
                const float bx = std::round(head->second[0] - float(box.image.width) / 2);
                const float by = std::round(head->second[1] - 92 - float(box.image.height));
                world.renderer->draw_overlay(box, bx, by, width, height);
                if (sign.type != 3 && owner != online->self()) {
                    sign_hits.push_back({bx, by, float(box.image.width), float(box.image.height), sign.id, sign.type == 0});
                }
            }
            for (const auto& [owner, title] : online->buystore_signs) {
                const auto head = heads.find(owner);
                if (head == heads.end()) continue;
                const auto box = ui::tooltip(*text, {"[\u6536\u8cfc] " + title});
                const float bx = std::round(head->second[0] - float(box.image.width) / 2);
                const float by = std::round(head->second[1] - 92 - float(box.image.height));
                world.renderer->draw_overlay(box, bx, by, width, height);
                if (owner != online->self()) {
                    sign_hits.push_back(
                        {bx, by, float(box.image.width), float(box.image.height), owner, false, true, true});
                }
            }
            for (const auto& [owner, title] : online->vend_signs) {
                const auto head = heads.find(owner);
                if (head == heads.end()) continue;
                const auto box = ui::tooltip(*text, {"[\u5546\u5e97] " + title});
                const float bx = std::round(head->second[0] - float(box.image.width) / 2);
                const float by = std::round(head->second[1] - 92 - float(box.image.height));
                world.renderer->draw_overlay(box, bx, by, width, height);
                if (owner != online->self()) {
                    sign_hits.push_back({bx, by, float(box.image.width), float(box.image.height), owner, false, true});
                }
            }
        }
        // Damage numbers rise 40 pixels over their 1.2 seconds.
        if (online) {
            for (const auto& popup : online->popups) {
                const auto head = heads.find(popup.target);
                if (head == heads.end()) continue;
                if (popup.motion == 0) {
                    const float rise = float(popup.age_ms) / 1200.0f * 40.0f;
                    world.renderer->draw_overlay(name_image(popup.text, popup.color, 18), head->second[0],
                                                 head->second[1] - 20 - rise, width, height);
                    continue;
                }
                // skill-flow: Damage.js render, in screen pixels (推論: one
                // cell drawn as about 10 px at the default zoom): damage
                // drifts up-right with a bounce, heal waits then rises,
                // combo totals stay high over the head; all fade out.
                const double perc = std::clamp(popup.age_ms / popup.life_ms, 0.0, 1.0);
                float dx = 0, dy = 0;
                int size = 18;
                if (popup.motion == 1) {
                    const double arc = std::sin(-std::numbers::pi / 2 + std::numbers::pi * (0.5 + perc * 1.5)) * 5;
                    dx = float(perc * 40);
                    dy = -float(arc * 8 + perc * 20);
                    size = 22;
                } else if (popup.motion == 2) {
                    dy = -float(perc < 0.4 ? 0 : (perc - 0.4) * 50);
                    size = 20;
                } else {
                    dy = -float(40 + perc * 10);
                    size = 20;
                }
                world.renderer->draw_overlay(name_image(popup.text, popup.color, size), head->second[0] + dx,
                                             head->second[1] - 20 + dy, width, height, float(1 - perc));
            }
        }
    }
}

void ClientApp::render_hud() {
    game_cursor::probe::ensure(mouse_x, mouse_y); // cursor: also without the window block above
    // Top-left read-out: map, cell and FPS. Offline only (the --map viewer);
    // online the map and cell are under the minimap and FPS is a graphics
    // option (render_fps), so the user asked for this box to go (2026-12-09).
    // While disconnected, the reconnect banner still shows.
    if (hud_text) {
        if (fps_shown == 0 && title_timer > 0) fps_shown = frames * 1000.0 / title_timer;
        if (!online) {
            std::vector<SessionHud::Line> lines;
            char line[160];
            std::snprintf(line, sizeof line, "%s  (%u, %u)", world.name.c_str(), hero.cell.x, hero.cell.y);
            lines.push_back({line, true});
            std::snprintf(line, sizeof line, "%.0f FPS  ·  繪製 %zu 次", fps_shown,
                          world.renderer->stats().draw_calls);
            lines.push_back({line});
            world.renderer->draw_overlay(session_hud.image(*hud_text, lines), 8, 8, width, height);
        }
        if (reconnect && reconnect->active()) {
            const auto banner = session_banner(*hud_text, reconnect->gave_up() ? "連線中斷" : "連線中斷，重新連線中",
                                               {reconnect->reason(), reconnect->progress()},
                                               !reconnect->gave_up());
            world.renderer->draw_overlay(banner, float((width - int(banner.image.width)) / 2),
                                         float(height / 3), width, height);
        }
    }
}

void ClientApp::render_fps() {
    // entity-fx: GraphicsOption "FPS" (UI/Components/FPS: top left, frames a second).
    fps_counter.frame(double(SDL_GetTicks()));
    if (game_windows.graphics.options.fps) {
        // review full A1: name_image() needs the label font (none offline or with --no-labels).
        if (text && world.renderer) world.renderer->draw_overlay(name_image("FPS " + std::to_string(fps_counter.fps()), ro::Rgba{120, 255, 120, 255}, 14),
                                     float(width) / 2, 14, width, height); // top centre
    }
}

void ClientApp::render_cursor() {
    // cursor: what the mouse is over, then the game cursor over everything.
    {
        const auto ui_hit = game_cursor::probe::end();
        game_cursor::Scene scene;
        scene.ui = ui_hit.ui;
        scene.ui_clickable = ui_hit.clickable;
        scene.map = world.name;
        scene.rotating = rotating;
        const auto companion_aim = online && text ? game_windows.aiming(window_context()) : std::nullopt;
        scene.aiming = aiming.has_value() || companion_aim;
        scene.npc_dialog = npc_window.place.visible;
        scene.shift = (SDL_GetModState() & SDL_KMOD_SHIFT) != 0;
        // target-snap: where the cursor is drawn (the snapped unit's centre,
        // CursorManager.js render) and the unit the aim would hit.
        float cursor_x = mouse_x, cursor_y = mouse_y;
        const std::uint32_t had_preview = aim_preview;
        aim_preview = 0;
        if (online) {
            const bool ground_aim = (aiming && aiming->ground) || (companion_aim && companion_aim->ground);
            const auto& s = game_windows.settings;
            std::optional<target_snap::Choice> choice;
            if (!scene.ui && !ground_aim) choice = snap_choice(mouse_x, mouse_y, scene.shift, aim_kind(companion_aim));
            const Hit* best = choice ? &hits[choice->index] : nullptr; // the unit a click takes
            if (best) {
                const bool monster = !best->item && !best->player && !best->npc;
                const bool snaps = scene.aiming ? s.snap : best->item ? s.item_snap : monster && s.snap;
                if (snaps) {
                    const auto at = target_snap::centre(*best);
                    cursor_x = at[0], cursor_y = at[1];
                }
                if (scene.aiming) aim_preview = best->id;
            }
            if (options.trace && aim_preview != had_preview && aim_preview) {
                std::cerr << "snap: aim on unit " << aim_preview << (choice && choice->snapped ? " (magnet)" : "") << '\n';
            }
            using Over = game_cursor::Over;
            if (best) {
                scene.over_id = best->id;
                scene.self = best->id == online->self();
                scene.attackable = best->player && online->click_attacks_player(best->id, false); // clientfix D
                const auto actor = online->actors().find(best->id);
                scene.over = best->item     ? Over::item
                             : best->player ? Over::player
                             : best->npc    ? (actor != online->actors().end() && actor->second.info.look.job == 45
                                                   ? Over::warp // Entity.js: job 45 is TYPE_WARP
                                                   : Over::npc)
                                            : Over::monster;
            } else if (own_pet_hit && mouse_x >= own_pet_hit->left && mouse_x <= own_pet_hit->right &&
                       mouse_y >= own_pet_hit->top && mouse_y <= own_pet_hit->bottom) {
                scene.over = Over::pet;
                scene.over_id = own_pet_hit->id;
            }
        }
        if (world.map) {
            const auto cell = pick(world.map->altitude, camera, mouse_x, mouse_y, width, height);
            if (cell) scene.ground = grid_selector::shown(world.map->altitude, cell);
        }
        const double now_ms = double(SDL_GetTicks());
        cursor_rt.frame(scene, now_ms);
        if (const auto* image = cursor_rt.image(now_ms); image && world.renderer) {
            world.renderer->draw_overlay(*image, cursor_x, cursor_y, width, height);
        }
    }
}

const ro::RasterImage& ClientApp::name_image(const std::string& name, ro::Rgba color, int size) {
    // review client#13: the key holds the alpha too (the image's alpha is scaled by it).
    const auto key = std::tuple{name,
                                std::uint32_t(color[0]) << 24 | std::uint32_t(color[1]) << 16 |
                                    std::uint32_t(color[2]) << 8 | std::uint32_t(color[3]),
                                size};
    if (const auto* known = name_images.find(key)) return *known;
    auto image = text->render(name, float(size), color);
    const auto bytes = (image.image.pixels.size() + image.image.detail.pixels.size()) * sizeof(ro::Rgba);
    return name_images.add(key, std::move(image), bytes);
}

const ro::RasterImage& ClientApp::element_icon(mob_elements::Element element) {
    if (const float scale = ui_scale::current(); scale != element_icon_scale) {
        element_icons.clear();
        element_icon_scale = scale;
    }
    const int key = element.level * mob_elements::element_count + element.element;
    auto found = element_icons.find(key);
    if (found == element_icons.end()) found = element_icons.emplace(key, mob_elements::icon(element, element_icon_scale)).first;
    return found->second;
}

// Eye-space point to window pixels; nothing when behind the camera.
std::optional<std::array<float, 2>> ClientApp::to_screen(const std::array<float, 4>& eye, int width, int height) {
    const auto clip = transform(camera.projection, eye);
    if (clip[3] <= 0) return std::nullopt;
    return std::array<float, 2>{(clip[0] / clip[3] + 1) * 0.5f * float(width),
                                (1 - clip[1] / clip[3]) * 0.5f * float(height)};
}

} // namespace client
