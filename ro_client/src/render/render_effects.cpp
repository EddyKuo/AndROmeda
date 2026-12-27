// Draw phase 6: skill effects (EffectManager), auras, spirits and their sounds.
// Moved out of main.cpp run() (refactor stages A and D).
#include "app/client_app.hpp"
#include "effects/effect_path_fallback.hpp" // clientfix C
#include "app/offline_hero.hpp"
#include "world/scene_ticks.hpp"
#include "render/str_layout.hpp"

#include <algorithm>
#include <cmath>
#include <ctime>
#include <iostream>
#include <sstream>

namespace client {

namespace {

// "a/b/../c" -> "a/c". EffectTable.js gives some 3D and SPR rows a spriteName
// like '../npc/parasite_bullet' (line 22328), loaded by ThreeDEffect.js as
// data/sprite/이팩트/${spriteName}.spr (line 530). The GRF index has no ".."
// entries (GameFile.js search() looks the name up as is), so the step is
// taken here. 推論: roBrowserLegacy finds these files only when they come
// over HTTP, where the URL resolves the "..", not out of a GRF.
std::string without_parent_steps(const std::string& path) {
    std::vector<std::string> parts;
    std::size_t from = 0;
    while (from <= path.size()) {
        const auto to = std::min(path.find('/', from), path.size());
        auto part = path.substr(from, to - from);
        if (part == ".." && !parts.empty() && parts.back() != "..") parts.pop_back();
        else if (part != ".") parts.push_back(std::move(part));
        from = to + 1;
    }
    std::string out;
    for (std::size_t i = 0; i < parts.size(); ++i) out += (i ? "/" : "") + parts[i];
    return out;
}

} // namespace

void ClientApp::render_effects() {
    // Skill effects, over the units (roBrowserLegacy EffectManager
    // spamSTR / spamSprite; only STR and SPR rows are played).
    if (db) {
        const double now = scene_clock::now_ms();
        world.renderer->trace_missing = options.trace; // skill-fx: effect textures not found
        world.renderer->hide_models = options.no_models;
        auto& effect_events = online ? online->effect_events : offline_effect_events;
        // fx-func: offline, the hero under its stand-in ID (offline_hero.hpp).
        const auto unit_body = [&](std::uint32_t id) -> Character* {
            if (online) return online->unit_body(id, hero);
            return id && id == offline_hero_unit ? &hero : nullptr;
        };
        // EntityAura.js / Entity.js updateWarlockSpheres: the level 99
        // aura and Warlock spheres on the units in sight (body_effects.cpp).
        if (online) {
            std::vector<BodyEffects::Unit> units;
            const auto spheres = [&](std::uint32_t id) {
                int count = 0;
                for (std::uint32_t efst = 363; efst <= 367; ++efst) count += online->has_status(id, efst); // EFST_SUMMON1..5
                return count;
            };
            units.push_back({online->self(), int(online->sheet().get(ro::protocol::sp_base_level)),
                             !(online->self_state.option & hidden_options), false, spheres(online->self())});
            for (const auto& [id, actor] : online->actors()) {
                units.push_back({id, int(actor.info.level), !(actor.info.option & hidden_options),
                                 ro::protocol::UnitKind(actor.info.kind) != ro::protocol::UnitKind::player && actor.motion.dead(), spheres(id)});
            }
            for (const auto& [unit, effect] : func_effects.body().track(units, game_windows.settings.aura)) {
                online->effect_events.push_back({effect, unit, {}, 0, 0, true, unit, BodyEffects::aura_status});
                if (effect == "temporary_warlock_sphere") online->effect_events.back().status = BodyEffects::sphere_status;
                if (options.trace) std::cerr << "body effect " << effect << " on " << unit << '\n';
            }
        }
        // RSW effect objects near the hero (map_effects.cpp).
        if (game_windows.settings.map_effects) {
            const float hero_y = world.map->altitude.height_at(float(hero.x), float(hero.z)).value_or(0);
            const auto changes = map_effects.update(*world.map, world.name, {float(hero.x), hero_y, float(hero.z)},
                                                    cell_size);
            std::erase_if(playing_effects, [&](const PlayingEffect& effect) {
                return effect.map_effect &&
                       (changes.reset || std::ranges::find(changes.stop, effect.map_effect - 1) != changes.stop.end());
            });
            for (const auto& start : changes.start) {
                EffectEvent event{start.id};
                event.spot = std::array<float, 2>{start.anchor[0], start.anchor[2]};
                event.height = start.anchor[1];
                event.endless = true; // EF_Init_Par persistent
                event.map_effect = std::uint32_t(start.index + 1);
                effect_events.push_back(std::move(event));
            }
            if (options.trace && changes.reset) std::cerr << "map effects: " << map_effects.count() << '\n';
            if (options.trace && (!changes.start.empty() || !changes.stop.empty())) {
                std::cerr << "map effects: " << changes.start.size() << " in sight, " << changes.stop.size()
                          << " out of sight\n";
            }
        }
        // --effect-test: replay as soon as the last play has ended
        // (map effects aside); offline on the hero's cell, and on
        // --effect-cell when given.
        if (!options.effect_test.empty() && now >= effect_test_at && track_effects.idle(now) && procedural_fx.idle() &&
            std::ranges::none_of(playing_effects, [](const PlayingEffect& effect) { return effect.map_effect == 0; })) {
            const auto self = online ? std::optional<std::uint32_t>(online->self()) : std::nullopt;
            EffectEvent test{options.effect_test, effect_test_unit(self, options.effect_cell.has_value())};
            if (options.effect_cell) test.cell = *options.effect_cell;
            else if (!online) test.spot = std::array<float, 2>{float(hero.x), float(hero.z)};
            test.duration_ms = options.effect_cast_ms;
            effect_events.push_back(std::move(test));
            effect_test_at = now + 100;
            if (effect_test_started < 0) effect_test_started = now;
        }
        // skill-fx --effect-sweep (effect_sweep.hpp): one effect at a time,
        // on the hero's cell like --effect-test.
        if (!options.effect_sweep.empty() && !online) {
            if (!effect_sweep_opened) {
                effect_sweep_opened = true;
                effect_sweep.open(options.effect_sweep, options.effect_sweep_dir, options.effect_sweep_ms,
                                  options.effect_sweep_settle_ms);
            }
            const bool idle = track_effects.idle(now) && procedural_fx.idle() && std::ranges::none_of(playing_effects, [](const PlayingEffect& effect) {
                return effect.map_effect == 0;
            });
            bool force_clear = false;
            const auto id = effect_sweep.take_start(now, idle, force_clear);
            if (force_clear) {
                std::erase_if(playing_effects, [](const PlayingEffect& effect) { return effect.map_effect == 0; });
                procedural_fx.clear(); // fx-proc
            }
            if (effect_sweep.taking_base()) {
                procedural_fx.clear(); // fx-proc: Soul Link's glow outlasts its effect too
                // Weather and screen tints outlast their effect: start each
                // effect from the map as it is on entering it.
                weather.enter_map(std::string(), now);
                weather.enter_map(world.name, now);
                screen_effects.enter_map(std::string());
                screen_effects.enter_map(world.name);
            }
            if (id) {
                EffectEvent test{*id, effect_test_unit(std::nullopt, options.effect_cell.has_value())};
                test.duration_ms = options.effect_cast_ms; // fx-func: cast-time rows (CastFunnel "cast")
                if (options.effect_cell) test.cell = *options.effect_cell;
                else test.spot = std::array<float, 2>{float(hero.x), float(hero.z)};
                effect_events.push_back(std::move(test));
            }
        }
        for (auto& id : weather_extra.take_effects()) {
            // /weather: EffectManager.spam({effectId, ownerAID: the hero}).
            effect_events.push_back(EffectEvent{id, online ? online->self() : 0u});
            if (!online) effect_events.back().spot = std::array<float, 2>{float(hero.x), float(hero.z)};
        }
        weather.set_enabled(game_windows.settings.weather, now); // weather-switch: before the map's own weather
        weather.enter_map(world.name, now); // before this map's weather events
        screen_effects.enter_map(world.name);
        take_procedural_statuses(effect_events, now); // fx-rest: statuses on and off
        for (const auto& event : effect_events) {
            double began = now;
            const auto* rows = db->effect(event.id);
            if (!rows && online) rows = online->fx.effect_rows(event.id); // entity-fx: hat effects
            const bool in_code = start_procedural_effect(event, began); // fx-proc: effects drawn in code
            // control (MCP-05): what this event picked; "effect_draw" follows when it first draws.
            std::uint64_t control_seq = 0;
            control::Json control_data;
            if (control_wanted()) {
                control_data.set("id", event.id).set("unit", event.unit).set("skill", event.skill)
                    .set("cell", control::Json(control::Json::Array{int(event.cell.x), int(event.cell.y)}))
                    .set("skill_unit", event.skill_unit).set("rows", rows ? int(rows->size()) : -1);
                // An effect drawn in code (fx_procedural.cpp, fx_prims) has no
                // rows: "procedural" when it started (its unit or cell in sight).
                if (!rows && in_code) control_data.set("status", "procedural");
                else if (!rows) control_data.set("status", "no_row");
                else if (rows->empty()) control_data.set("status", "empty");
                else if (event.unit && !unit_body(event.unit)) control_data.set("status", "no_unit");
                else control_data.set("status", "scheduled");
                if (!rows || rows->empty() || (event.unit && !unit_body(event.unit))) control_event("effect", control_data);
            }
            if (!rows) continue;
            if (rows->empty() && options.trace) { // fx-family: defined with nothing to draw (450, 517, white_pulse)
                std::cerr << "effect " << event.id << ": nothing to draw" << '\n';
            }
            const auto first_new = playing_effects.size();
            float x = float((event.cell.x + 0.5) * cell_size), z = float((event.cell.y + 0.5) * cell_size);
            if (event.unit) {
                const auto* body = unit_body(event.unit);
                if (!body) continue;
                x = float(body->x);
                z = float(body->z);
            }
            if (event.spot) {
                x = (*event.spot)[0];
                z = (*event.spot)[1];
            }
            // Where the event's other unit is.
            const auto other_at = [&]() -> std::optional<std::array<float, 2>> {
                const auto* body = event.other ? unit_body(event.other) : nullptr;
                if (!body) return std::nullopt;
                return std::array<float, 2>{float(body->x), float(body->z)};
            };
            for (const auto& row : *rows) {
                if (!row.sound.empty()) {
                    auto name = row.sound;
                    if (const auto at = name.find("%d"); at != std::string::npos) {
                        const int low = row.rand[0], high = std::max(row.rand[0], row.rand[1]);
                        name.replace(at, 2, std::to_string(low + int(Uint64(began) % unsigned(high - low + 1))));
                    }
                    pending_sounds.push_back({name + ".wav", began + row.delay, x, z});
                    continue;
                }
                auto file = row.file;
                if (const auto at = file.find("%d"); at != std::string::npos) {
                    const int low = row.rand[0], high = std::max(row.rand[0], row.rand[1]);
                    file.replace(at, 2, std::to_string(low + int(Uint64(began) % unsigned(high - low + 1))));
                }
                const auto path = without_parent_steps(
                    row.sprite_absolute ? file
                    : row.sprite || row.sprite_3d ? "data/sprite/이팩트/" + file
                    : row.cylinder ? "data/texture/effect/" + file + ".tga"
                    : row.three_d || row.quad_horn ? "data/texture/" + file
                                   : "data/texture/effect/" + file + ".str");
                if (TrackEffects::handles(row.func)) { // fx-family (track_effects.hpp)
                    TrackEffects::Start start{event.unit, is_hero_unit(event.unit, online ? std::optional<std::uint32_t>(online->self()) : std::nullopt),
                                              {x, world.map->altitude.height_at(x, z).value_or(0), z}, {},
                                              event.hits, began};
                    if (const auto distant = other_at()) {
                        const auto [ox, oz] = *distant;
                        start.other = Vec3{ox, world.map->altitude.height_at(ox, oz).value_or(0), oz};
                    } else {
                        // EffectManager.spamEffect: no other unit, 5 cells west and 5 north.
                        start.other = Vec3{x - 5 * cell_size, start.at[1], z + 5 * cell_size};
                    }
                    const auto line = track_effects.start(row, start);
                    if (options.trace) std::cerr << "effect " << event.id << ": " << line << '\n';
                    for (auto& sound : track_effects.take_sounds()) {
                        pending_sounds.push_back({sound.name, sound.at_ms, sound.x, sound.z});
                    }
                    for (auto& said : track_effects.take_lines()) {
                        if (online) online->say(said);
                        else if (options.trace) std::cerr << "say: " << said << '\n'; // fx-func: offline Talk
                    }
                    continue;
                }
                if (Weather::handles(row.func)) {
                    if (weather.start(row.func_arg, std::atoi(event.id.c_str()), began) && options.trace) {
                        std::cerr << "effect " << event.id << ": Weather " << row.func_arg << '\n';
                    }
                    continue;
                }
                if (ScreenEffects::handles(row.func)) {
                    if (options.trace && !(row.func == "Blind" ? screen_effects.blind() : screen_effects.poison())) {
                        std::cerr << "effect " << event.id << ": " << row.func << '\n';
                    }
                    screen_effects.start(row.func);
                    continue;
                }
                if (FuncEffects::handles(row.func)) {
                    auto play = func_effects.spawn(row, {event.unit, event.other, event.skill, event.duration_ms}, began);
                    if (options.trace) std::cerr << "effect " << event.id << ": " << row.func << ' ' << row.func_arg.substr(0, 60) << '\n';
                    if (!play) continue;
                    PlayingEffect playing{&row, path, row.attached ? event.unit : 0u, event.skill_unit, x, z, began,
                                          nullptr, event.endless, event.owner, event.status};
                    playing.lifetime_ms = event.duration_ms;
                    playing.func = std::move(play);
                    playing_effects.push_back(std::move(playing));
                    continue;
                }
                if (row.func == "CastCircle" || row.func == "CastRing" || row.func == "CastCone" ||
                    row.func == "CastFunnel") {
                    PlayingEffect playing{&row, path, event.unit, 0, x, z, began};
                    playing.lifetime_ms = event.duration_ms;
                    playing_effects.push_back(std::move(playing));
                    if (options.trace) std::cerr << "effect " << event.id << ": " << row.func << ' ' << row.func_arg << '\n';
                    continue;
                }
                if (row.func == "LockOnTarget") {
                    if (!event.unit || event.duration_ms <= 0) continue;
                    PlayingEffect playing{&row, path, event.unit, 0, x, z, began};
                    playing.lifetime_ms = event.duration_ms;
                    playing_effects.push_back(std::move(playing));
                    if (options.trace) std::cerr << "effect " << event.id << ": LockOnTarget " << event.duration_ms << " ms\n";
                    continue;
                }
                if (row.func == "IceSpikes") {
                    // planPath (a spike a tick from 5 units out, 2 apart,
                    // up to 2.5 from the target) or planShards (8 at the feet).
                    const auto r = [&](int k) { return std::uniform_int_distribution<int>(0, k - 1)(effect_random); };
                    auto plan = std::make_shared<SpikePlan>();
                    const bool path_line = row.func_arg == "path";
                    const auto make = [&](int spawn, float sx, float sy) {
                        constexpr float deg = std::numbers::pi_v<float> / 180;
                        Spike spike;
                        spike.spawn = spawn;
                        const float turn = float(r(360)) * deg;
                        const float radial = float(path_line ? 5 + r(10) : 1 + r(4)) / 10;
                        spike.x = sx + std::cos(turn) * radial;
                        spike.y = sy + std::sin(turn) * radial;
                        spike.size = float(path_line ? 60 + r(40) : 100 + r(250)) / 100;
                        spike.height = float(path_line ? 150 + r(30) : 200 + r(100)) / 10;
                        const float yaw = float(r(360)) * deg;
                        const float pitch = float(path_line ? 75 + r(30) : 80 + r(20)) * deg;
                        spike.alpha = path_line ? 254 : 200;
                        const std::array<float, 3> axis{std::cos(pitch) * std::cos(yaw), std::cos(pitch) * std::sin(yaw),
                                                        std::sin(pitch)};
                        const std::array<float, 3> side{-std::sin(yaw), std::cos(yaw), 0};
                        spike.axes = {axis, side,
                                      std::array<float, 3>{axis[1] * side[2] - axis[2] * side[1],
                                                           axis[2] * side[0] - axis[0] * side[2],
                                                           axis[0] * side[1] - axis[1] * side[0]}};
                        plan->spikes.push_back(spike);
                    };
                    if (path_line) {
                        const auto distant = other_at();
                        if (!distant) continue;
                        const float dx = (*distant)[0] - x, dy = (*distant)[1] - z;
                        const float distance = std::hypot(dx, dy);
                        const float ux = distance > 0 ? dx / distance : 1, uy = distance > 0 ? dy / distance : 0;
                        for (int tick = 0; tick < 150; ++tick) {
                            const float along = 5.0f + 2.0f * float(tick);
                            make(tick, ux * along, uy * along);
                            if (std::hypot(dx - ux * along, dy - uy * along) <= 2.5f) break;
                        }
                        plan->life = 150;
                    } else {
                        for (int i = 0; i < 8; ++i) make(0, 0, 0);
                        plan->life = 100;
                    }
                    PlayingEffect playing{&row, path, 0u, 0, x, z, began};
                    playing.spikes = std::move(plan);
                    playing_effects.push_back(std::move(playing));
                    if (options.trace) {
                        std::cerr << "effect " << event.id << ": IceSpikes " << row.func_arg << " x"
                                  << playing_effects.back().spikes->spikes.size() << '\n';
                    }
                    continue;
                }
                if (row.func == "BoltRain") {
                    // planBolts: n bolts, the first on tick 12, then one
                    // every 10, from (25 + r10, 15 + r10, 60 up) toward a
                    // point near the feet at 2.75 units a tick.
                    auto plan = std::make_shared<BoltPlan>();
                    const auto r = [&](int k) { return std::uniform_int_distribution<int>(0, k - 1)(effect_random); };
                    for (int i = 0; i < std::clamp(event.hits, 1, 50); ++i) {
                        Bolt bolt;
                        bolt.spawn = 12 + 10 * i;
                        bolt.start = {float(25 + r(10)), float(15 + r(10)), 60};
                        const float aim_x = float(r(4) - 2), aim_y = float(r(4) - 2);
                        const float heading = std::atan2(aim_y - bolt.start[1], aim_x - bolt.start[0]);
                        const float elevation = std::atan2(60.0f, std::hypot(bolt.start[0], bolt.start[1]));
                        const float flat = std::cos(elevation) * 2.75f;
                        bolt.step = {std::cos(heading) * flat, std::sin(heading) * flat, -std::sin(elevation) * 2.75f};
                        bolt.flight = int(std::ceil(60 / -bolt.step[2]));
                        plan->bolts.push_back(bolt);
                    }
                    PlayingEffect playing{&row, path, row.attached ? event.unit : 0u, 0, x, z, began};
                    playing.bolts = std::move(plan);
                    playing_effects.push_back(std::move(playing));
                    if (options.trace) std::cerr << "effect " << event.id << ": BoltRain " << row.func_arg << " x" << event.hits << '\n';
                    continue;
                }
                if (row.trail) {
                    // Trail.js: its spawn rows (QuadHorn) along the path,
                    // planned now (prim_effects.cpp).
                    const auto other = other_at();
                    const auto spawns = prim_effects::plan_trail(row, {x, z}, other, cell_size, effect_random);
                    for (const auto& spawn : spawns) {
                        for (const auto& each : row.spawn) {
                            playing_effects.push_back({&each, "data/texture/" + each.file, 0u, 0, spawn.x, spawn.z,
                                                       began + row.delay + spawn.delay_ms + each.delay, make_horn(each)});
                        }
                    }
                    if (options.trace) std::cerr << "effect " << event.id << ": TRAIL x" << spawns.size() << '\n';
                    continue;
                }
                if (row.rsm) {
                    // RsmEffect.js (rsm_effects.cpp): plays until its owner goes.
                    playing_effects.push_back({&row, RsmEffects::path(row), row.attached ? event.unit : 0u,
                                               event.skill_unit, x, z, began + row.delay, nullptr, event.endless,
                                               event.owner, event.status});
                    if (options.trace) std::cerr << "effect " << event.id << ": RSM " << RsmEffects::path(row) << '\n';
                    continue;
                }
                if (row.prim || row.waterfall || row.area_spawn) {
                    // EffectPrim.js, WaterfallEffect.js, AreaSpawner.js (prim_effects.cpp).
                    PlayingEffect playing{&row, path, row.attached ? event.unit : 0u, event.skill_unit, x, z,
                                          began + row.delay, nullptr, event.endless, event.owner, event.status};
                    int level = 0, range = 0;
                    if (online)
                        if (const auto unit = online->skill_units.find(event.skill_unit); unit != online->skill_units.end()) {
                        level = unit->second.level;
                        range = unit->second.range;
                    }
                    playing.prim_state = prim_effects::start(row, effect_random, level, range);
                    playing_effects.push_back(std::move(playing));
                    if (options.trace) {
                        std::cerr << "effect " << event.id << ": "
                                  << (row.prim ? "PRIM " : row.waterfall ? "WATERFALL " : "AREA_SPAWN ") << row.shape
                                  << ' ' << row.file << '\n';
                    }
                    continue;
                }
                if (row.quad_horn) {
                    playing_effects.push_back({&row, path, row.attached ? event.unit : 0u, event.skill_unit, x,
                                               z, began + row.delay, make_horn(row), event.endless,
                                               event.owner, event.status});
                    if (options.trace) std::cerr << "effect " << event.id << ": " << path << '\n';
                    continue;
                }
                if (row.three_d) {
                    // The other side, in cells from this one (fromSrc/toSrc).
                    std::optional<std::array<float, 3>> other;
                    if (const auto distant = other_at()) {
                        const auto [ox, oz] = *distant;
                        const float here = world.map->altitude.height_at(x, z).value_or(0);
                        const float there = world.map->altitude.height_at(ox, oz).value_or(0);
                        other = std::array<float, 3>{(ox - x) / cell_size, (oz - z) / cell_size, (there - here) / cell_size};
                    }
                    // EffectManager.spamEffect: without the other unit,
                    // otherPosition is 5 cells west and 5 north.
                    if (!other) other = std::array<float, 3>{-5, 5, 0};
                    // EffectManager.spam: "duplicate" copies (-1: 999),
                    // timeBetweenDupli ms apart (default 200).
                    const auto found = row.numbers.find("duplicate");
                    const double asked = found == row.numbers.end() ? 1 : found->second;
                    const int copies = asked < 0 ? 999 : std::clamp(int(asked), 1, 999);
                    const auto gap = row.numbers.find("timeBetweenDupli");
                    const double between = gap == row.numbers.end() ? 200 : gap->second;
                    for (int copy = 0; copy < copies; ++copy) {
                        playing_effects.push_back({&row, path, row.attached ? event.unit : 0u, event.skill_unit, x,
                                                   z, began + row.delay + between * copy,
                                                   make_particle(row, copy, other, began + row.delay + between * copy),
                                                   event.endless, event.owner,
                                                   event.status});
                    }
                    if (options.trace) std::cerr << "effect " << event.id << ": " << path << " x" << copies << '\n';
                    continue;
                }
                playing_effects.push_back(
                    {&row, path, row.attached ? event.unit : 0u, event.skill_unit, x, z, began + row.delay,
                     nullptr, event.endless, event.owner, event.status});
                playing_effects.back().lifetime_ms = event.duration_ms;
                if (options.trace) {
                    std::cerr << "effect " << event.id << ": " << path;
                    if (event.scale != 1) std::cerr << " scale " << event.scale;
                    std::cerr << '\n';
                }
            }
            if (control_wanted()) {
                control::Json paths = control::Json(control::Json::Array{}), sounds = control::Json(control::Json::Array{});
                for (auto i = first_new; i < playing_effects.size() && i < first_new + 16; ++i) {
                    // A row drawn in code has no file: name its FUNC instead.
                    const auto& row = *playing_effects[i].row;
                    paths.push(row.file.empty() && !row.func.empty() ? "func:" + row.func : playing_effects[i].path);
                }
                bool other = false; // rows started elsewhere (TrackEffects lines, ...)
                for (const auto& row : *rows) {
                    if (!row.sound.empty()) sounds.push(row.sound + ".wav");
                    else if (TrackEffects::handles(row.func)) other = true;
                }
                control_data.set("files", paths).set("sounds", sounds).set("instances", int(playing_effects.size() - first_new));
                if (playing_effects.size() == first_new) {
                    control_data.set("status", other ? "track_only" : !sounds.as_array().empty() ? "sound_only" : "nothing_started");
                }
                control_seq = control_event("effect", control_data);
            }
            for (auto i = first_new; i < playing_effects.size(); ++i) {
                playing_effects[i].control_seq = control_seq;
                playing_effects[i].hat = event.id.starts_with("hat:"); // entity_fx.cpp hat rows
                playing_effects[i].height = event.height;
                playing_effects[i].map_effect = event.map_effect;
                playing_effects[i].scale = event.scale;
                // effect_order.hpp: the uid, a cast loop's end (EF_Init_Par
                // castEndTick = start + cast time), and a non-stackable SPR
                // on a unit removing the one before it (EntityAttachments.js add).
                auto& added = playing_effects[i];
                added.order.effect_id = event.id;
                added.order.owner = event.unit; // cast_cancel.hpp
                if (effect_order::cast_loop(*added.row) && event.duration_ms > 0) {
                    added.order.cast_end_ms = began + event.duration_ms;
                }
                if (effect_order::replaces(*added.row) && added.unit) {
                    for (std::size_t j = 0; j < i; ++j) {
                        auto& old = playing_effects[j];
                        if (!old.order.replaced && old.unit == added.unit && old.row->sprite && old.row->attached &&
                            old.order.effect_id == event.id) {
                            old.order.replaced = true;
                            if (options.trace) std::cerr << "effect " << event.id << ": replaces the one on " << added.unit << '\n';
                        }
                    }
                }
            }
        }
        effect_events.clear();
        // cast_cancel.hpp: Entity.js onEntityCastCancel drops the caster's
        // cast effects (EffectManager.remove, removeCastLoops).
        if (online && !online->cast_cancels.empty()) {
            for (const auto caster : std::exchange(online->cast_cancels, {})) {
                const auto before = playing_effects.size();
                std::erase_if(playing_effects, [&](const auto& effect) {
                    return effect.row && cast_cancel::removes(*effect.row, effect.order, caster);
                });
                if (options.trace) {
                    std::cerr << "cast cancel " << caster << ": removed " << before - playing_effects.size()
                              << " effect rows\n";
                }
            }
        }
        // Cell types from ZC_UPDATE_MAPINFO (this map only): walking and
        // paths read them from the GAT.
        if (online) for (const auto& change : online->cell_changes) {
            auto name = change.map;
            if (const auto dot = name.find('.'); dot != std::string::npos) name.resize(dot);
            if (name == world.name) {
                world.map->altitude.set_terrain(ro::GridPoint{change.at.x, change.at.y}, change.type);
            }
        }
        if (online) online->cell_changes.clear();
        // SpiritSphere.js: up to 5 places a cell out, 2 cells up, going
        // round once every 64 * 360 ms; thunder_center.bmp facing the
        // camera, added. Spheres 1-5 are bright (0.25 + a 0.15 core),
        // 6-10 and over 10 bigger and fainter; coins smaller and gold.
        // The alpha grows 0.005 a frame (taken as 1/60 s: 3.3 s).
        if (online) for (auto& [id, balls] : online->spirits) {
            const auto* body = unit_body(id);
            if (!body) continue;
            if (balls.since_ms <= 0) balls.since_ms = now;
            const float fade = float(std::min(1.0, (now - balls.since_ms) / (200 * 1000.0 / 60)));
            const float feet_y = world.map->altitude.height_at(float(body->x), float(body->z)).value_or(0);
            const auto draw = [&](int place, float size, std::array<float, 4> color) {
                const float turn = float(place) * 2 * std::numbers::pi_v<float> / 5 -
                                   float(now / 64 / 180) * std::numbers::pi_v<float>;
                const Vec3 at{float(body->x) + std::cos(turn) * cell_size, feet_y + 2 * cell_size,
                              float(body->z) + std::sin(turn) * cell_size};
                const float h = size * cell_size;
                color[3] *= fade;
                world.renderer->draw_effect(camera.projection, camera.view, at, "data/texture/effect/thunder_center.bmp",
                                            {{{-h, h}, {h, h}, {-h, -h}, {h, -h}}}, color, 5, 2);
            };
            for (int i = balls.count; i > 0; --i) {
                const int place = i % 5;
                if (i > 10) {
                    if (balls.coins) draw(place, 0.3f, {1, 0.9f, 0.4f, 0.2f});
                    else draw(place, 0.55f, {0, 0, 1, 0.2f});
                } else if (i > 5) {
                    if (balls.coins) draw(place, 0.2f, {1, 0.9f, 0.4f, 0.4f});
                    else draw(place, 0.35f, {0, 0, 1, 0.6f});
                } else if (balls.coins) {
                    draw(place, 0.1f, {1, 0.9f, 0.4f, 0.6f});
                    draw(place, 0.05f, {1, 1, 0.7f, 1});
                } else {
                    draw(place, 0.25f, {0, 0, 1, 1});
                    draw(place, 0.15f, {0.8f, 0.8f, 1, 1});
                }
            }
        }
        // Kagerou / Oboro charms (ZC_SPIRITS_ATTRIBUTE), after
        // rustnarok-client src/fx/world_fx/ninja.rs:116-217 (MIT): `count`
        // orbs spread over a ring 8 units out and 12 up (5 units a cell,
        // world.rs:20), turning 0.75 degrees and bobbing a 16 ms tick; each
        // orb is its element's texture twice, alpha-blended at 1.1 times the
        // size and added on top, fading in one alpha step (of 255) a tick for
        // 200 ticks. Water is smaller (half-side 1.3 against 2.3). None while
        // the unit is hidden or cloaked (ninja.rs:74-83).
        if (online) for (auto& [id, charm] : online->charms) {
            const auto* body = unit_body(id);
            if (!body || (online->option_of(id) & hidden_options)) continue;
            static constexpr const char* textures[]{"data/texture/effect/waterorb.bmp", "data/texture/effect/stoneorb.bmp",
                                                    "data/texture/effect/fireorb.bmp",
                                                    "data/texture/effect/lightningorb.bmp"};
            const char* texture = textures[charm.type - 1];
            const float half_side = charm.type == 1 ? 1.3f : 2.3f;
            if (charm.since_ms <= 0) charm.since_ms = now;
            const double ticks = (now - charm.since_ms) / 16.0;
            const float alpha = float(std::min(ticks, 200.0) / 255.0);
            const float unit = float(cell_size) / 5;
            const float feet_y = world.map->altitude.height_at(float(body->x), float(body->z)).value_or(0);
            const int n = charm.count;
            for (int i = 0; i < n; ++i) {
                // ninja.rs:178-189 draws each orb's bob phase (0-359) and step
                // (0-2) at random; a fixed spread per unit and orb here.
                const int phase = int((id * 37u + std::uint32_t(i) * 113u) % 360u);
                const int step = int((id + std::uint32_t(i) * 7u) % 3u);
                const double p = std::fmod(phase + step * ticks, 360.0) * std::numbers::pi / 180;
                const float sin_p = float(std::sin(p));
                const double theta = (double(360 / n * i) + 0.75 * ticks) * std::numbers::pi / 180;
                const float radius = (8 + 0.6f * sin_p) * unit, height = (12 - 0.6f * float(step) * sin_p) * unit;
                const Vec3 at{float(body->x) + float(std::cos(theta)) * radius, feet_y + height,
                              float(body->z) + float(std::sin(theta)) * radius};
                for (int k = 0; k < 2; ++k) {
                    const float h = half_side * ((k == 0 ? 1.1f : 1.0f) + 0.1f * sin_p) * unit;
                    world.renderer->draw_effect(camera.projection, camera.view, at, texture,
                                                {{{-h, h}, {h, h}, {-h, -h}, {h, -h}}}, {1, 1, 1, alpha}, 5,
                                                k == 0 ? 6 : 2);
                }
            }
        }
        // SoundManager.playPosition: volume by distance d (cells) from
        // the hero, max(1 - |(d - 1) * 0.99 / 24 + 0.01|, 0.1).
        if (online) for (const auto& sound : online->sound_events) {
            if (const auto* body = unit_body(sound.unit)) {
                pending_sounds.push_back({sound.name, now, float(body->x), float(body->z)});
            }
        }
        if (online) {
            online->sound_events.clear();
            online->npc_audio.play(bgm.get(), audio, now, options.trace);
        }
        std::erase_if(pending_sounds, [&](const PendingSound& sound) {
            if (sound.at_ms > now) return false;
            const double d = std::floor(std::hypot(sound.x - hero.x, sound.z - hero.z) / cell_size);
            const float volume = float(std::max(1 - std::abs((d - 1) * 0.99 / 24 + 0.01), 0.1));
            const auto result = audio.play_result(sound.name, volume, now);
            const bool played = result == Audio::PlayResult::played || result == Audio::PlayResult::no_device;
            if (control_wanted()) { // control (MCP-06): how far the sound got
                control_event("sound", control::Json(control::Json::Object{
                                           {"name", sound.name}, {"path", Audio::path(sound.name)},
                                           {"result", Audio::name(result)}, {"volume", double(volume)},
                                           {"device", audio.open()}, {"cell", control::Json(control::Json::Array{
                                                                                 int(std::floor(sound.x / cell_size)),
                                                                                 int(std::floor(sound.z / cell_size))})}}));
            }
            if (options.trace) {
                std::cerr << "sound " << sound.name << " volume " << volume << (played ? "" : " (skipped)") << " [" << Audio::name(result) << "]\n";
            }
            return true;
        });
        // ambient-uv: the RSW's sound objects near the hero (ambient_sound.cpp,
        // rustnarok-client src/tick.rs ~59). Audio::play_result applies the
        // settings' sound volume (0 with sound off); a map change stops the
        // old map's sounds.
        {
            const auto& ground = world.map->ground;
            const auto ambient = ambient_sounds.update(world.map->scene, world.name,
                                                       0.5f * float(ground.width) * ground.scale,
                                                       0.5f * float(ground.height) * ground.scale,
                                                       {float(hero.x), float(hero.z)}, now);
            for (const auto& file : ambient.stop) audio.stop(file);
            if (options.trace && ambient.reset) {
                std::cerr << "ambient sounds: " << ambient_sounds.sources().size() << " on " << world.name << '\n';
            }
            for (const auto& play : ambient.plays) {
                // A silent play (past the range) only restarts the cycle:
                // nothing is queued on the device.
                const bool silent = play.volume <= 0;
                const auto result = silent ? Audio::PlayResult::volume_zero
                                           : audio.play_result(play.file, play.volume, now);
                if (options.trace) {
                    std::cerr << "ambient " << play.file << " source " << play.index << " distance "
                              << play.distance / cell_size << " cells volume " << play.volume << " at "
                              << std::int64_t(now) << " ms [" << Audio::name(result) << "]\n";
                }
            }
        }
        audio.update();
        std::vector<PlayingEffect> still_playing;
        for (std::size_t playing_index = 0; playing_index < playing_effects.size(); ++playing_index) {
            auto& effect = playing_effects[playing_index];
            if (effect.order.replaced) continue; // effect_order.hpp: stackable
            const auto ended = [&] {
                // A ground unit's effect loops until the unit is gone.
                if (effect.skill_unit && (!online || !online->skill_units.contains(effect.skill_unit))) return true;
                // An endless effect stops when its owner leaves or the status ends.
                if (!effect.endless || !effect.owner) return false;
                if (!unit_body(effect.owner)) return true;
                if (BodyEffects::tracks(effect.status)) return !func_effects.body().tracked(effect.owner, effect.status);
                return effect.status && !online->has_status(effect.owner, effect.status);
            };
            if (ended()) continue;
            if (effect.unit) {
                const auto* body = unit_body(effect.unit);
                if (!body) continue; // the unit left
                effect.x = float(body->x);
                effect.z = float(body->z);
            }
            const double age = now - effect.start_ms;
            if (age < 0) {
                still_playing.push_back(effect);
                continue;
            }
            if (effect.control_seq) { // control (MCP-05): the first frame it is drawn
                control_event("effect_draw", control::Json(control::Json::Object{
                                                 {"effect_seq", effect.control_seq}, {"file", effect.path},
                                                 {"unit", effect.unit}, {"skill_unit", effect.skill_unit},
                                                 {"delay_ms", effect.row ? double(effect.row->delay) : 0.0}}));
                effect.control_seq = 0;
            }
            const float feet_y =
                effect.height ? *effect.height : world.map->altitude.height_at(effect.x, effect.z).value_or(0);
            const Vec3 anchor{effect.x, feet_y, effect.z};
            {
                std::optional<int> owner_direction;
                if (effect.unit) {
                    if (const auto* body = unit_body(effect.unit)) owner_direction = int(body->direction);
                }
                effect_fields::start(effect.fields, *effect.row, owner_direction, effect_random);
            }
            // effect_order.hpp: zIndex / renderBeforeEntities as a depth pull.
            const float depth_pull = effect_order::depth_pull_cells(*effect.row, camera.distance / cell_size) * cell_size;
            const bool before_units = effect_order::render_before(*effect.row);
            world.renderer->set_depth_pull(depth_pull);
            bool done = true;
            if (effect.func) {
                const FuncEffects::Frame frame{
                    camera.projection, camera.view, *world.renderer,
                    [&](float wx, float wz) { return world.map->altitude.height_at(wx, wz).value_or(feet_y); },
                    [&](std::uint32_t unit) { return unit_casting(unit); }, now};
                done = func_effects.draw(*effect.row, *effect.func, anchor, age, effect.lifetime_ms, effect.loops(), frame);
            } else if (effect.row->func == "CastCircle") {
                // CastCircleSim.js: three leaning bands (foot 4.5/5/5.5,
                // tilt 70/57/45, 315 degrees, spinning 3/4/5 a tick) and an
                // upright pulsing one (foot 4, 250 high, alpha 70), 21
                // points each, growing over 90 ticks; the last 40 fade.
                // Frames: cast time / 16, at least 70; 60 ticks a second.
                struct Band {
                    float foot, tilt, arc, spin, height, turn, alpha;
                    bool pulse;
                };
                static constexpr Band bands[4]{{4.5f, 70, 315, 3, 25, 0, 180, false},
                                               {5.0f, 57, 315, 4, 22, 90, 180, false},
                                               {5.5f, 45, 315, 5, 19, 180, 180, false},
                                               {4.0f, 89, 360, 0, 250, 0, 70, true}};
                constexpr double tick_ms = 1000.0 / 60;
                constexpr float deg = std::numbers::pi_v<float> / 180;
                const auto colon = effect.row->func_arg.find(':');
                const std::string texture = "data/texture/effect/" + effect.row->func_arg.substr(0, colon);
                const int mode = colon == std::string::npos ? -1 : std::stoi(effect.row->func_arg.substr(colon + 1));
                const bool tinted = mode >= 0 && mode <= 2;
                const int frames = std::max(70, int(std::max(0.0, effect.lifetime_ms) / 16));
                done = age > frames * tick_ms;
                const int t = std::min(frames, int(age / tick_ms) + 1);
                const std::array<float, 3> tint = mode == 1   ? std::array<float, 3>{1, 175 / 255.0f, 175 / 255.0f}
                                                  : mode == 2 ? std::array<float, 3>{195 / 255.0f, 195 / 255.0f, 1}
                                                              : std::array<float, 3>{1, 1, 1};
                const int blend = mode == 1 ? 2 : 8;
                const int fade_from = frames - 40;
                for (int b = 0; !done && b < 4; ++b) {
                    const auto& band = bands[b];
                    float alpha = 0;
                    if (!band.pulse) {
                        alpha = std::max(0.0f, band.alpha - 5.0f * float(std::max(0, t - fade_from + 1)));
                    } else {
                        const float up = std::min(tinted ? 60.0f : 100.0f,
                                                  band.alpha + 8.0f * float(std::min({t, fade_from - 1, 19})));
                        alpha = std::max(0.0f, up - (tinted ? 2.0f : 3.0f) * float(std::max(0, t - fade_from + 1)));
                    }
                    if (alpha <= 0) continue;
                    const auto height = [&](int j) {
                        const float full = band.height * std::sin(9.0f * float(j) * deg);
                        if (t < 91) return std::max(0.0f, full * std::sin(float(t) * deg));
                        if (!band.pulse || tinted || t == 91) return std::max(0.0f, full);
                        return full * 0.55f + full * 0.45f * std::sin(float(t % 360) * deg);
                    };
                    const int step = int(band.arc) / 20;
                    const float turn = std::fmod(band.turn + band.spin * float(t), 360.0f);
                    const float lean = std::cos(band.tilt * deg), rise = std::sin(band.tilt * deg);
                    std::vector<std::array<float, 5>> corners;
                    struct Point {
                        float fx, fy, tx, ty, up;
                    };
                    std::optional<Point> previous;
                    for (int i = 0, a = 0; a <= int(band.arc); ++i, a += step) {
                        const int j = std::min(i, 20);
                        const float angle = (band.arc == 360 && j == 20 ? turn : turn + float(a)) * deg;
                        const float c = std::cos(angle), s = std::sin(angle), h = height(j);
                        const Point point{band.foot * c, band.foot * s, (band.foot + h * lean) * c,
                                          (band.foot + h * lean) * s, h * rise};
                        if (previous) {
                            const float u0 = float(j - 1) / 21, u1 = float(j) / 21;
                            const auto put = [&](float px, float py, float up, float u, float v) {
                                corners.push_back({anchor[0] + px, anchor[1] + up, anchor[2] + py, u, v});
                            };
                            put(previous->fx, previous->fy, 0, u0, 1);
                            put(point.fx, point.fy, 0, u1, 1);
                            put(point.tx, point.ty, point.up, u1, 0);
                            put(previous->tx, previous->ty, previous->up, u0, 0);
                            put(point.tx, point.ty, point.up, u1, 0);
                            put(previous->fx, previous->fy, 0, u0, 1);
                        }
                        previous = point;
                    }
                    world.renderer->draw_effect_triangles(camera.projection, camera.view, texture, corners,
                                                          {tint[0], tint[1], tint[2], alpha / 255}, blend);
                }
            } else if (effect.row->func == "CastRing" || effect.row->func == "CastCone" ||
                       effect.row->func == "CastFunnel") {
                constexpr double tick_ms = 1000.0 / 60;
                constexpr float deg = std::numbers::pi_v<float> / 180;
                std::vector<std::string> parts;
                for (std::size_t from = 0;;) {
                    const auto bar = effect.row->func_arg.find('|', from);
                    parts.push_back(effect.row->func_arg.substr(from, bar - from));
                    if (bar == std::string::npos) break;
                    from = bar + 1;
                }
                const auto part = [&](std::size_t i) { return i < parts.size() && !parts[i].empty() ? std::stoi(parts[i]) : 0; };
                const auto put = [&](std::vector<std::array<float, 5>>& out, float px, float py, float up, float u, float v) {
                    out.push_back({anchor[0] + px, anchor[1] + up, anchor[2] + py, u, v});
                };
                // One band: 21 points round from turn (18 degrees apart),
                // each from foot on the ground out and up by length at tilt.
                const auto band = [&](float turn, float foot, float tilt, const std::array<float, 21>& lengths) {
                    std::vector<std::array<float, 5>> out;
                    const float lean = std::cos(tilt * deg), rise = std::sin(tilt * deg);
                    for (int j = 1; j < 21; ++j) {
                        const float a0 = (turn + 18.0f * float(j - 1)) * deg, a1 = (turn + 18.0f * float(j)) * deg;
                        const float u0 = float(j - 1) / 21, u1 = float(j) / 21;
                        const float c0 = std::cos(a0), s0 = std::sin(a0), c1 = std::cos(a1), s1 = std::sin(a1);
                        const float l0 = lengths[std::size_t(j - 1)], l1 = lengths[std::size_t(j)];
                        put(out, foot * c0, foot * s0, 0, u0, 1);
                        put(out, foot * c1, foot * s1, 0, u1, 1);
                        put(out, (foot + l1 * lean) * c1, (foot + l1 * lean) * s1, l1 * rise, u1, 0);
                        put(out, (foot + l0 * lean) * c0, (foot + l0 * lean) * s0, l0 * rise, u0, 0);
                        put(out, (foot + l1 * lean) * c1, (foot + l1 * lean) * s1, l1 * rise, u1, 0);
                        put(out, foot * c0, foot * s0, 0, u0, 1);
                    }
                    return out;
                };
                if (effect.row->func == "CastFunnel") {
                    // CastFunnelSim.js: four bands (start 90 apart, turning
                    // 5 a tick) with feet 1-4 units out, spreading 0.3 a
                    // tick, leaning from 80 down to 40; humps 25 high,
                    // breathing 15%; alpha up 20 a tick for 10 ticks, then
                    // down 5. White, normal alpha.
                    const std::string texture = "data/texture/effect/" + (parts.empty() ? std::string() : parts[0]);
                    const int frames = std::max(1, parts.size() > 1 && parts[1] == "cast"
                                                       ? int(std::max(0.0, effect.lifetime_ms) / 16)
                                                       : part(1));
                    done = age > frames * tick_ms;
                    const int t = std::min(frames, int(age / tick_ms) + 1);
                    const float alpha = t <= 10 ? 20.0f * float(t) : std::max(0.0f, 200.0f - 5.0f * float(t - 10));
                    for (int b = 0; b < 4 && !done && alpha > 0; ++b) {
                        std::array<float, 21> heights{};
                        for (int j = 0; j < 21; ++j) {
                            heights[std::size_t(j)] = 25 * std::sin(9.0f * float(j) * deg) *
                                                      (1 + 0.15f * std::sin(float((t + 90 * b) % 360) * deg));
                        }
                        world.renderer->draw_effect_triangles(
                            camera.projection, camera.view, texture,
                            band(float((90 * b + 5 * t) % 360), 1.0f + float(b) + 0.3f * float(t),
                                 float(std::max(40, 80 - t)), heights),
                            {1, 1, 1, alpha / 255}, 8);
                    }
                } else if (effect.row->func == "CastRing") {
                    // CastRingSim.js: two rings (alpha base 45 and 25), four
                    // bands each (start 180/270/0/90, alpha +135/90/45/0)
                    // stepped a tick at a time: the foot grows 0.07 from
                    // 4.1, the lean drops 1 from 80; brighter while the foot
                    // is under 4, then fading 3 a tick and starting over.
                    const std::string texture = "data/texture/effect/" + (parts.empty() ? std::string() : parts[0]);
                    const bool cycle = part(3) != 0;
                    const int frames = std::max(56, int(std::max(0.0, effect.lifetime_ms) / 16));
                    done = age > frames * tick_ms;
                    const int t = std::min(frames, int(age / tick_ms) + 1);
                    const auto ring_mode = [](int arg) {
                        static const std::map<int, int> modes{{1, 8},   {2, 5},   {3, 10},  {4, 11},  {5, 4},
                                                              {6, 12},  {15, 7},  {20, 24}, {21, 25}, {22, 26},
                                                              {23, 27}, {31, 31}, {42, 42}, {43, 43}, {44, 44},
                                                              {45, 45}, {46, 46}, {47, 47}, {48, 48}, {49, 49},
                                                              {50, 50}};
                        const auto found = modes.find(arg);
                        return found == modes.end() ? 5 : found->second;
                    };
                    struct Tint {
                        float r, g, b;
                        bool additive;
                    };
                    const auto tint_of = [](int mode) -> Tint {
                        static const std::map<int, Tint> tints{
                            {4, {100, 100, 255, true}}, {5, {255, 255, 255, true}},  {6, {255, 100, 100, true}},
                            {7, {100, 255, 100, true}}, {8, {255, 255, 170, true}},  {10, {255, 89, 182, true}},
                            {11, {170, 170, 255, true}}, {12, {50, 50, 50, false}},  {24, {10, 66, 114, true}},
                            {25, {35, 146, 185, true}}, {26, {164, 205, 254, true}}, {27, {84, 169, 205, true}},
                            {31, {244, 187, 124, true}}, {42, {43, 40, 46, false}},  {43, {125, 182, 160, false}},
                            {44, {180, 55, 30, false}}, {45, {65, 141, 231, true}},  {46, {164, 47, 29, true}},
                            {47, {172, 154, 56, true}}, {48, {80, 20, 20, true}},    {49, {200, 130, 84, true}},
                            {50, {255, 198, 91, true}}};
                        const auto found = tints.find(mode);
                        return found == tints.end() ? tints.at(5) : found->second;
                    };
                    constexpr int sizes[2]{45, 25}, starts[4]{180, 270, 0, 90}, extra[4]{135, 90, 45, 0};
                    constexpr int cycle_modes[4]{4, 6, 7, 8};
                    for (int r = 0; r < 2 && !done; ++r) {
                        const int arg = part(std::size_t(1 + r));
                        const bool slow = arg == 22;
                        const int base_length = arg == 2 ? 25 : arg == 22 ? 15 : 20;
                        const bool short_life = frames < 61;
                        int mode = cycle ? cycle_modes[0] : ring_mode(arg);
                        struct State {
                            float alpha, foot;
                            int counter, lean;
                            std::array<float, 21> points{};
                        };
                        std::array<State, 4> bands{};
                        for (int b = 0; b < 4; ++b) {
                            bands[std::size_t(b)] = {short_life ? 0.0f : float(sizes[r] + extra[b]), 4.1f,
                                                     short_life ? -5 * b : 0, 80, {}};
                        }
                        for (int step = 0; step < t; ++step) {
                            for (int b = 0; b < 4; ++b) {
                                auto& s = bands[std::size_t(b)];
                                ++s.counter;
                                if (cycle && s.counter >= 0 && s.counter % 25 == 0) mode = cycle_modes[(s.counter / 25) % 4];
                                if (s.counter <= 0) continue;
                                s.foot += 0.07f;
                                if (--s.lean < 10) {
                                    s.lean = 10;
                                    s.alpha = 0;
                                }
                                if (s.foot < 4) {
                                    s.alpha += slow ? 5.0f : 10.0f;
                                } else {
                                    s.alpha -= 3;
                                    if (s.alpha < 1) {
                                        s.alpha = 0;
                                        if (s.counter < frames - 30) {
                                            s.foot = 3.37f;
                                            s.lean = slow ? 64 : 74;
                                        }
                                    }
                                }
                                const int c = s.counter;
                                const int phase = b == 0 ? c : b == 1 ? c + 90 : b == 2 ? (c + 90) * 2 : (c + 135) * 2;
                                const float wave = std::sin(float(phase % 360) * deg);
                                const float length = float(base_length - b);
                                for (int j = 0; j < 21; ++j) {
                                    s.points[std::size_t(j)] = length + length * 0.3f * std::sin(9.0f * float(j) * deg) * wave;
                                }
                            }
                        }
                        const Tint tint = tint_of(mode);
                        for (int b = 0; b < 4; ++b) {
                            const auto& s = bands[std::size_t(b)];
                            const float alpha = std::min(255.0f, s.alpha);
                            if (alpha <= 0 || s.counter <= 0) continue;
                            world.renderer->draw_effect_triangles(
                                camera.projection, camera.view, texture, band(float(starts[b]), s.foot, float(s.lean), s.points),
                                {tint.r / 255, tint.g / 255, tint.b / 255, alpha / 255}, tint.additive ? 2 : 8);
                        }
                    }
                } else {
                    // CastConeSim.js: w_bubble01-27.tga (a frame a tick) on
                    // four bands (tilt 75/63/52/40, turning 3 a tick, 23
                    // long, swelling); a white pass then the variant's
                    // colour; "ground" adds two cir0002.bmp squares; "pulse"
                    // (830) is two crowns of bands growing like CastRing.
                    const bool pulse = part(0) != 0, ground = part(2) != 0;
                    const int frames = std::max(pulse ? 100 : 120, int(std::max(0.0, effect.lifetime_ms) / 16));
                    done = age > frames * tick_ms;
                    const int t = std::min(frames, int(age / tick_ms) + 1);
                    char bubble[64];
                    std::snprintf(bubble, sizeof bubble, "data/texture/effect/w_bubble%02d.tga", t % 27 + 1);
                    constexpr float tilts[4]{75, 63, 52, 40}, turns[4]{180, 270, 0, 90};
                    const auto lengths_of = [&](int b, float base) {
                        const int phase = b < 2 ? t + b * 90 : (t + b * 45) * 2;
                        const float swell = std::sin(float(phase) * deg);
                        std::array<float, 21> out{};
                        for (int j = 0; j < 21; ++j) out[std::size_t(j)] = base * (1 + 0.3f * std::sin(9.0f * float(j) * deg) * swell);
                        return out;
                    };
                    if (!done && pulse) {
                        struct Crown {
                            int alpha[4];
                            float r, g, b;
                            bool additive;
                        };
                        static constexpr Crown crowns[2]{{{180, 135, 90, 45}, 100, 100, 255, true},
                                                         {{160, 115, 70, 25}, 255, 255, 255, false}};
                        for (const auto& crown : crowns) {
                            for (int b = 0; b < 4; ++b) {
                                float alpha = float(crown.alpha[b]), foot = 4.1f;
                                int tilt = 80;
                                for (int a = 1; a <= t; ++a) {
                                    --tilt;
                                    foot += 0.07f;
                                    float base = alpha;
                                    if (tilt < 10) {
                                        tilt = 10;
                                        base = 0;
                                    }
                                    if (foot < 4) {
                                        alpha = base + 10;
                                    } else {
                                        alpha = base - 3;
                                        if (alpha < 1) {
                                            alpha = 0;
                                            if (a < frames - 30) {
                                                foot = 3.37f;
                                                tilt = 74;
                                            }
                                        }
                                    }
                                }
                                alpha = std::min(255.0f, alpha);
                                if (alpha <= 0) continue;
                                world.renderer->draw_effect_triangles(
                                    camera.projection, camera.view, bubble,
                                    band(turns[b], foot, float(tilt), lengths_of(b, float(30 - b))),
                                    {crown.r / 255, crown.g / 255, crown.b / 255, alpha / 255}, crown.additive ? 2 : 8);
                            }
                        }
                    } else if (!done) {
                        struct Variant {
                            int key;
                            float r, g, b, gain;
                            bool additive;
                        };
                        static constexpr Variant variants[8]{{0, 0, 0, 255, 3, true},     {3, 255, 0, 0, 3, true},
                                                             {4, 0, 255, 0, 2, true},     {5, 255, 255, 0, 2, true},
                                                             {6, 255, 255, 255, 2, true}, {7, 255, 0, 255, 2, true},
                                                             {8, 0, 255, 255, 2, true},   {11, 0, 0, 0, 2, false}};
                        Variant variant = variants[0];
                        for (const auto& v : variants) {
                            if (v.key == part(1)) variant = v;
                        }
                        if (ground) {
                            const float alpha = std::max(0.0f, 200.0f - 8.0f * float(std::max(0, t - (frames - 25))));
                            std::vector<std::array<float, 5>> squares;
                            constexpr float uv[4][2]{{0, 0}, {1, 0}, {1, 1}, {0, 1}};
                            for (const auto& [angle, pulse_start] : {std::pair{0.0f, 0}, std::pair{23.0f, 180}}) {
                                const float reach = 24 * (0.8f + 0.1f * (1 + std::sin(float((pulse_start + 3 * t) % 360) * deg)));
                                for (const int k : {0, 1, 2, 2, 3, 0}) {
                                    const float a = (angle + 90.0f * float(k)) * deg;
                                    put(squares, std::cos(a) * reach, std::sin(a) * reach, 1, uv[k][0], uv[k][1]);
                                }
                            }
                            if (alpha > 0) {
                                world.renderer->draw_effect_triangles(camera.projection, camera.view,
                                                                      "data/texture/effect/cir0002.bmp", squares,
                                                                      {35 / 255.0f, 35 / 255.0f, 1, alpha / 255}, 2);
                            }
                        }
                        const float alpha = std::max(0.0f, std::min(100.0f, 3.0f * float(std::min(t, 29))) -
                                                               2.0f * float(std::max(0, t - (frames - 46))));
                        std::vector<std::array<float, 5>> cone;
                        for (int b = 0; b < 4; ++b) {
                            const float turn = std::fmod(turns[b] + 3.0f * float(t), 360.0f);
                            const auto strip = band(turn, 4.3f + std::sin(turn * deg), tilts[b], lengths_of(b, 23));
                            cone.insert(cone.end(), strip.begin(), strip.end());
                        }
                        if (alpha > 0) {
                            world.renderer->draw_effect_triangles(camera.projection, camera.view, bubble, cone,
                                                                  {1, 1, 1, alpha / 255}, 8);
                            world.renderer->draw_effect_triangles(
                                camera.projection, camera.view, bubble, cone,
                                {variant.r / 255, variant.g / 255, variant.b / 255, std::min(255.0f, alpha * variant.gain) / 255},
                                variant.additive ? 2 : 8);
                        }
                    }
                }
            } else if (effect.row->func == "LockOnTarget") {
                // LockOnTarget.js: lockon128.tga flat on the ground under
                // the target, (6 - t) * 3 cells wide for t = age / 50 ms
                // kept in 1..5 (15 cells shrinking to 3 in 250 ms), turning
                // 1 degree per 4 ms; green and blue pulse down every
                // 20 ms over 400 ms. The texture is turned 45 degrees.
                done = age > effect.lifetime_ms;
                if (!done) {
                    const double t = std::clamp(age / 50, 1.0, 5.0);
                    const float half = float((6 - t) * 3) * cell_size / 2;
                    const float pulse = float(20 - (int(age / 20) % 20)) / 20;
                    const float turn = float(now / 4 + 45) * std::numbers::pi_v<float> / 180;
                    const float c = std::cos(turn), s = std::sin(turn);
                    const auto corner = [&](float px, float pz, float u, float v) {
                        return std::array<float, 5>{anchor[0] + px * c - pz * s, anchor[1] + 0.05f,
                                                    anchor[2] + px * s + pz * c, u, v};
                    };
                    const std::vector<std::array<float, 5>> corners{
                        corner(-half, -half, 0, 0), corner(half, -half, 1, 0), corner(half, half, 1, 1),
                        corner(half, half, 1, 1),   corner(-half, half, 0, 1), corner(-half, -half, 0, 0)};
                    world.renderer->draw_effect_triangles(camera.projection, camera.view,
                                                          "data/texture/effect/lockon128.tga", corners,
                                                          {1, pulse, pulse, 1}, 8);
                }
            } else if (effect.spikes) {
                // IceSpikes.js: each spike rises from 30 under the ground
                // (3 units the first tick, slowing, stopping at age 20),
                // lives 40 ticks and fades from 30; ice.tga, 0.25 U a face.
                constexpr double tick_ms = 1000.0 / 60;
                const int frame = int(age / tick_ms);
                done = frame > effect.spikes->life;
                for (const auto& spike : effect.spikes->spikes) {
                    const int spike_age = frame - spike.spawn;
                    if (done || spike_age < 0 || spike_age >= 40) continue;
                    const float t = float(std::min(spike_age, 20));
                    const float rise = 3 * t - (3.0f / 40 * 2) * t * (t + 1) / 2;
                    const float alpha = spike_age <= 30 ? spike.alpha : spike.alpha * float(40 - spike_age) / 10;
                    const auto& [axis, a, b] = spike.axes;
                    const float base[3]{spike.x + axis[0] * rise, spike.y + axis[1] * rise, -30 + axis[2] * rise};
                    const float tip[3]{base[0] + axis[0] * spike.height, base[1] + axis[1] * spike.height,
                                       base[2] + axis[2] * spike.height};
                    constexpr int corner_p[4]{-1, 1, 1, -1}, corner_q[4]{-1, -1, 1, 1};
                    std::vector<std::array<float, 5>> corners;
                    const auto put = [&](float px, float py, float up, float u, float v) {
                        corners.push_back({anchor[0] + px, anchor[1] + up, anchor[2] + py, u, v});
                    };
                    float u = 0;
                    for (int i = 0; i < 4; ++i) {
                        const int j = (i + 1) % 4;
                        const float p0 = float(corner_p[i]) * spike.size, q0 = float(corner_q[i]) * spike.size;
                        const float p1 = float(corner_p[j]) * spike.size, q1 = float(corner_q[j]) * spike.size;
                        put(base[0] + a[0] * p0 + b[0] * q0, base[1] + a[1] * p0 + b[1] * q0,
                            base[2] + a[2] * p0 + b[2] * q0, u, 1);
                        put(tip[0], tip[1], tip[2], u, 0);
                        put(base[0] + a[0] * p1 + b[0] * q1, base[1] + a[1] * p1 + b[1] * q1,
                            base[2] + a[2] * p1 + b[2] * q1, u + 0.25f, 1);
                        u += 0.25f;
                    }
                    world.renderer->draw_effect_triangles(camera.projection, camera.view, "data/texture/effect/ice.tga",
                                                          corners, {1, 1, 1, alpha / 255}, 8);
                }
            } else if (effect.bolts) {
                // BoltRain.js: 160 ticks; each bolt two crossed quads
                // along its line (alpha 254, fading from age 50 to 70),
                // and a ring opening at the feet when it lands.
                constexpr double tick_ms = 1000.0 / 60;
                const int frame = std::min(160, int(age / tick_ms));
                done = age > 160 * tick_ms;
                const bool fire = effect.row->func_arg == "fire";
                const float half_length = fire ? 14.0f : 11.5f, half_width = fire ? 3.5f : 3.8f;
                const auto bolt_texture = [&](int bolt_age) {
                    if (!fire) return std::string("data/texture/effect/icearrow.tga");
                    return "data/texture/effect/불화살" + std::to_string(1 + std::max(0, bolt_age) % 6) + ".tga";
                };
                const std::string ring = fire ? "data/texture/effect/ring_yellow.tga" : "data/texture/effect/ring_blue.tga";
                // Client units -> world: x along x, y (map) along z, up along y.
                const auto world_at = [&](float x, float y, float up) {
                    return std::array<float, 5>{anchor[0] + x, anchor[1] + up, anchor[2] + y, 0, 0};
                };
                for (const auto& bolt : effect.bolts->bolts) {
                    const int bolt_age = frame - bolt.spawn;
                    if (!done && bolt_age >= 0) {
                        const int moving = std::min(bolt_age, bolt.flight);
                        const int own_age = bolt_age <= bolt.flight ? bolt_age : 45 + (bolt_age - bolt.flight);
                        if (own_age < 70) {
                            const float alpha = own_age <= 50 ? 254.0f : 254.0f * float(70 - own_age) / 20;
                            const std::array<float, 3> point{bolt.start[0] + bolt.step[0] * float(moving),
                                                             bolt.start[1] + bolt.step[1] * float(moving),
                                                             bolt.start[2] + bolt.step[2] * float(moving)};
                            // buildBolt: the line and two axes across it.
                            const float len = std::hypot(bolt.step[0], bolt.step[1], bolt.step[2]);
                            const float dx = bolt.step[0] / len, dy = bolt.step[1] / len, dz = bolt.step[2] / len;
                            const float flat_len = std::hypot(dx, dy) > 0 ? std::hypot(dx, dy) : 1;
                            const float sx = -dy / flat_len, sy = dx / flat_len;
                            const std::array<std::array<float, 3>, 2> across{
                                {{sx, sy, 0}, {sy * dz, -sx * dz, sx * dy - sy * dx}}};
                            std::vector<std::array<float, 5>> corners;
                            for (const auto& axis : across) {
                                const float t[3]{point[0] - dx * half_length, point[1] - dy * half_length,
                                                 point[2] - dz * half_length};
                                const float h[3]{point[0] + dx * half_length, point[1] + dy * half_length,
                                                 point[2] + dz * half_length};
                                const float w[3]{axis[0] * half_width, axis[1] * half_width, axis[2] * half_width};
                                const auto corner = [&](const float* p, float sign, float u, float v) {
                                    auto c = world_at(p[0] + sign * w[0], p[1] + sign * w[1], p[2] + sign * w[2]);
                                    c[3] = u;
                                    c[4] = v;
                                    corners.push_back(c);
                                };
                                corner(t, -1, 0, 1);
                                corner(h, -1, 1, 1);
                                corner(t, 1, 0, 0);
                                corner(h, -1, 1, 1);
                                corner(h, 1, 1, 0);
                                corner(t, 1, 0, 0);
                            }
                            world.renderer->draw_effect_triangles(camera.projection, camera.view, bolt_texture(bolt_age),
                                                                  corners, {1, 1, 1, alpha / 255}, 8);
                        }
                    }
                    // The ring (primitive 12): 30 ticks, radius speed 1.2
                    // slowing by 1.2 / 70 * 2 a tick, band 10 wide, alpha up
                    // 25.4 a tick, fading to 0 from tick 20.
                    const int ring_age = frame - (bolt.spawn + bolt.flight);
                    if (!done && ring_age >= 0 && ring_age < 30) {
                        float radius = 0, speed = 1.2f, alpha = 0, alpha_speed = 25.4f;
                        for (int step = 0; step < ring_age; ++step) {
                            if (step == 20) alpha_speed = -alpha / float(30 - step);
                            alpha = std::clamp(alpha + alpha_speed, 0.0f, 254.0f);
                            speed += 1.2f / 70 * -2;
                            radius += speed;
                        }
                        if (alpha > 0) {
                            const float inner = radius - std::min(10.0f, radius);
                            std::vector<std::array<float, 5>> corners;
                            float u = 0;
                            for (int i = 0; i < 10; ++i) {
                                const float a0 = float(i) * std::numbers::pi_v<float> / 5,
                                            a1 = a0 + std::numbers::pi_v<float> / 5;
                                const float u1 = u + 0.25f;
                                const auto at = [&](float a, float r, float uu, float vv) {
                                    auto c = world_at(std::cos(a) * r, std::sin(a) * r, 0);
                                    c[3] = uu;
                                    c[4] = vv;
                                    corners.push_back(c);
                                };
                                at(a0, radius, u, 0);
                                at(a1, radius, u1, 0);
                                at(a0, inner, u, 1);
                                at(a1, radius, u1, 0);
                                at(a1, inner, u1, 1);
                                at(a0, inner, u, 1);
                                u = u1 >= 1 ? 0 : u1;
                            }
                            world.renderer->draw_effect_triangles(camera.projection, camera.view, ring, corners,
                                                                  {1, 1, 1, alpha / 255}, 8);
                        }
                    }
                }
            } else if (effect.row->quad_horn && effect.particle) {
                // QuadHorn.js: a four-sided spike (apex and base square),
                // in Cylinder.js's y-down frame (y flipped here).
                const auto& p = *effect.particle;
                const auto& numbers = effect.row->numbers;
                const auto value = [&](const char* key, double fallback) {
                    const auto found = numbers.find(key);
                    return found == numbers.end() ? fallback : found->second;
                };
                // Rise, fadeOut and animationOut (quad_horn.cpp). A ground
                // unit's spikes stand until the unit is gone (no end).
                quad_horn::Params horn;
                horn.animation = int(value("animation", 0));
                horn.speed_ms = value("animationSpeed", 100);
                horn.animation_out = value("animationOut", 0) != 0;
                horn.fade_out_ms = value("fadeOut", 0);
                horn.height = p.horn_height;
                horn.offset_z = p.horn_offset[2];
                horn.rise = float(value("riseDistance", 0));
                horn.duration_ms = effect.loops() ? 0 : p.duration;
                const auto horn_pose = quad_horn::pose(horn, age);
                done = horn_pose.done;
                if (!done) {
                    const float height = horn_pose.height, offset_z = horn_pose.offset_z;
                    const auto rad = [](float degrees) { return degrees * std::numbers::pi_v<float> / 180; };
                    using M3 = std::array<float, 9>;
                    const auto mul = [](const M3& a, const M3& b) {
                        M3 out{};
                        for (int i = 0; i < 3; ++i)
                            for (int j = 0; j < 3; ++j)
                                for (int k2 = 0; k2 < 3; ++k2) out[i * 3 + j] += a[i * 3 + k2] * b[k2 * 3 + j];
                        return out;
                    };
                    const auto rx = [](float a) { return M3{1, 0, 0, 0, std::cos(a), -std::sin(a), 0, std::sin(a), std::cos(a)}; };
                    const auto ry = [](float a) { return M3{std::cos(a), 0, std::sin(a), 0, 1, 0, -std::sin(a), 0, std::cos(a)}; };
                    const auto rz = [](float a) { return M3{std::cos(a), -std::sin(a), 0, std::sin(a), std::cos(a), 0, 0, 0, 1}; };
                    // v * Rx * Ry * Rz (GLSL row vector) = (Rx Ry Rz)^T v.
                    const M3 m = mul(mul(rx(rad(p.horn_turn[0])), ry(rad(p.horn_turn[1]))), rz(rad(p.horn_turn[2])));
                    // Corner in the y-down frame -> world offset (cells, y up).
                    const auto corner = [&](float ax, float ay, float az, float u, float v) {
                        const float lx = ax * p.horn_bottom, ly = ay * height, lz = az * p.horn_bottom;
                        const float rxv = m[0] * lx + m[3] * ly + m[6] * lz;
                        const float ryv = m[1] * lx + m[4] * ly + m[7] * lz;
                        const float rzv = m[2] * lx + m[5] * ly + m[8] * lz;
                        // Centre: uPosition + offsets, raised by height * 0.9 + offsetZ.
                        // Mirrored up and down around the centre so the apex
                        // points up (taken straight, QuadHorn.vs in Cylinder.vs's
                        // y-down frame put the apex near the ground; 2026-12-05,
                        // by the user's choice).
                        const float up = height * 0.9f + offset_z + ryv;
                        return std::array<float, 5>{anchor[0] + (p.horn_offset[0] - 0.5f + rxv) * cell_size,
                                                    anchor[1] + up * cell_size,
                                                    anchor[2] + (p.horn_offset[1] - 0.5f + rzv) * cell_size, u, v};
                    };
                    // QuadHorn.js vertices / texCoords: four triangles.
                    static constexpr float shape[12][5]{
                        {0, 1, 0, 0, 0},   {-1, -1, 1, 1, 0},  {1, -1, 1, 1, 1},
                        {0, 1, 0, 0, 0},   {1, -1, 1, 1, 1},   {1, -1, -1, 0, 1},
                        {0, 1, 0, 1, 0},   {1, -1, -1, 1, 1},  {-1, -1, -1, 0, 1},
                        {0, 1, 0, 1, 0},   {-1, -1, -1, 0, 1}, {-1, -1, 1, 0, 0}};
                    std::vector<std::array<float, 5>> corners;
                    for (const auto& c : shape) corners.push_back(corner(c[0], c[1], c[2], c[3], c[4]));
                    const std::array<float, 4> color{float(value("color[0]", 1)), float(value("color[1]", 1)),
                                                     float(value("color[2]", 1)),
                                                     float(value("color[3]", 1)) * horn_pose.alpha};
                    world.renderer->draw_effect_triangles(camera.projection, camera.view, effect.path, corners,
                                                          color, int(value("blendMode", 1)));
                }
            } else if (effect.row->three_d && effect.particle) {
                // ThreeDEffect.js render: progress 0..100 over the
                // duration; linear (or log10 "smooth") moves and sizes.
                const auto& p = *effect.particle;
                const auto& numbers = effect.row->numbers;
                const auto flag = [&](const char* key) {
                    const auto found = numbers.find(key);
                    return found != numbers.end() && found->second != 0;
                };
                const auto value = [&](const char* key, double fallback) {
                    const auto found = numbers.find(key);
                    return found == numbers.end() ? fallback : found->second;
                };
                done = age > p.duration;
                if (!done) {
                    const float steps = float(std::min(100.0, age / p.duration * 100));
                    const auto lerp = [&](float from, float to, bool smooth) {
                        if (from == to) return from;
                        return smooth ? float(std::log10(steps * 0.09 + 1)) * (to - from) + from
                                      : steps * (to - from) / 100 + from;
                    };
                    std::array<float, 3> at{};
                    for (std::size_t i = 0; i < 3; ++i) at[i] = lerp(p.from[i], p.to[i], p.smooth[i]);
                    // rotatePosX/Y: circle around the anchor.
                    const double turns = value("nbOfRotation", 1) > 0 ? value("nbOfRotation", 1) : 1;
                    const double phase = steps * 3.5 * turns * std::numbers::pi / 180 -
                                         p.rotate_late * std::numbers::pi / 2;
                    if (value("rotatePosX", 0) > 0) {
                        at[0] = float(value("rotatePosX", 0) * std::cos(phase)) * (flag("rotationClockwise") ? -1 : 1);
                    }
                    if (value("rotatePosY", 0) > 0) at[1] = float(value("rotatePosY", 0) * std::sin(phase));
                    if (p.retreat != 0) {
                        // Pull back along the path, most at the middle.
                        const float dx = p.to[0] - p.from[0], dy = p.to[1] - p.from[1];
                        const float distance = std::sqrt(dx * dx + dy * dy);
                        if (distance > 0.001f) {
                            const float back = float(std::sin(steps * std::numbers::pi / 100)) * p.retreat;
                            at[0] = steps * dx / 100 + p.from[0] - dx / distance * back;
                            at[1] = steps * dy / 100 + p.from[1] - dy / distance * back;
                        }
                    }
                    at[2] += float(p.arc * std::sin(steps * std::numbers::pi / 100));
                    if (effect.row->two_d) {
                        // TwoDEffect.js: x / y turn with the camera, so the
                        // pattern keeps its shape on screen.
                        const float yaw = camera.yaw * std::numbers::pi_v<float> / 180;
                        const float x = at[0], y = at[1];
                        at[0] = x * std::cos(yaw) - y * std::sin(yaw);
                        at[1] = y * std::cos(yaw) + x * std::sin(yaw);
                    }
                    const double whole = p.duration;
                    float alpha = p.alpha_max;
                    if (flag("fadeIn") && age < whole / 4) alpha = float(age * p.alpha_max / (whole / 4));
                    else if (flag("fadeOut") && age > whole * 0.75) alpha = float((whole - age) * p.alpha_max / (whole / 4));
                    else if (flag("sparkling")) {
                        const double sparks = p.spark_number;
                        alpha = p.alpha_max * float((std::cos(steps * 11 * sparks * std::numbers::pi / 180) + 1) / 2);
                    }
                    alpha = std::clamp(alpha, 0.0f, 1.0f);
                    if (effect.row->two_d) {
                        // TwoDEffect.js twoDAlpha: fadeInMs / fadeOutStartMs.
                        if (const auto timed = effect_fields::two_d_alpha(*effect.row, age, whole, p.alpha_max)) {
                            alpha = *timed;
                        }
                    }
                    const float sx = lerp(p.size_from[0], p.size_to[0], p.size_smooth);
                    const float sy = lerp(p.size_from[1], p.size_to[1], p.size_smooth);
                    // rotateWithCamera (3D rows; TwoDEffect.js has none): plus the
                    // camera's turn (Camera.angle[1], the yaw the 2D rows use above).
                    const float angle = steps * (p.to_angle - p.angle) / 100 + p.angle +
                                        (flag("rotateWithCamera") && !effect.row->two_d ? camera.yaw : 0.0f);
                    // SpriteRenderer: a quad of size / 35 cells (sprite pixels),
                    // centred on the point, turned by -angle on screen.
                    // TwoDEffect.js twoDPulse: sizePulse.
                    const float pulse = effect.row->two_d ? effect_fields::two_d_pulse(*effect.row, effect.fields, age) : 1.0f;
                    const float hx = sx * pulse * sprite_scale / 2, hy = sy * pulse * sprite_scale / 2;
                    const float turn = -angle * std::numbers::pi_v<float> / 180;
                    const float c = std::cos(turn), s = std::sin(turn);
                    std::array<std::array<float, 2>, 4> corners{};
                    const std::array<std::array<float, 2>, 4> square{{{-hx, hy}, {hx, hy}, {-hx, -hy}, {hx, -hy}}};
                    for (std::size_t i = 0; i < 4; ++i) {
                        corners[i] = {square[i][0] * c - square[i][1] * s, square[i][0] * s + square[i][1] * c};
                    }
                    // blendMode uses Cylinder.js numbering; draw_effect takes
                    // D3DBLEND values (5 SRCALPHA, 6 INVSRCALPHA, ...).
                    static constexpr std::uint32_t d3d[16]{6, 1, 2, 3, 4, 9, 10, 5, 6, 7, 8, 6, 6, 6, 6, 11};
                    const int mode = int(value("blendMode", 0));
                    const std::uint32_t dst = d3d[mode > 0 && mode < 16 ? mode : 0];
                    Vec3 point{anchor[0] + at[0] * cell_size, anchor[1] + at[2] * cell_size,
                               anchor[2] + at[1] * cell_size};
                    // shadowTexture: data/sprite/shadow on the ground under the point.
                    if (flag("shadowTexture")) point[1] = world.map->altitude.height_at(point[0], point[2]).value_or(point[1]);
                    std::string texture = effect.path;
                    // fileList: one texture per frameDelay ms, in turn.
                    if (const auto& list = effect.row->file_list; !list.empty()) {
                        const double delay = std::max(1.0, value("frameDelay", 10));
                        texture = "data/texture/" + list[std::size_t(age / delay) % list.size()];
                    }
                    if (effect.row->sprite_3d) {
                        // ThreeDEffect.js with a sprite: action 0, frame 0 or
                        // (playSprite) one per action delay; each frame
                        // width x height pixels times size / 100.
                        texture.clear();
                        if (auto* art = effect_sprite(effect.path); art && !art->animation.actions.empty()) {
                            const auto& action = art->animation.actions[0];
                            const double frame_ms = std::max(1.0, double(action.interval) * 24.0);
                            const std::size_t frame =
                                flag("playSprite") && !action.frames.empty()
                                    ? std::size_t(age / frame_ms) % action.frames.size()
                                    : 0;
                            if (const auto* image = effect_frame(*art, 0, frame); image && image->image.width) {
                                texture = effect.path + "#" + std::to_string(frame);
                                if (!world.renderer->has_texture(texture)) world.renderer->add_texture(texture, image->image);
                                const float kx = sx / 100 * sprite_scale, ky = sy / 100 * sprite_scale;
                                const float left = -float(image->origin_x) * kx,
                                            right = float(int(image->image.width) - image->origin_x) * kx;
                                const float top = float(image->origin_y) * ky,
                                            bottom = -float(int(image->image.height) - image->origin_y) * ky;
                                const std::array<std::array<float, 2>, 4> box{
                                    {{left, top}, {right, top}, {left, bottom}, {right, bottom}}};
                                for (std::size_t i = 0; i < 4; ++i) {
                                    corners[i] = {box[i][0] * c - box[i][1] * s, box[i][0] * s + box[i][1] * c};
                                }
                            }
                        }
                    }
                    const std::array<float, 4> tint{float(value("red", 1) ? value("red", 1) : 1),
                                                    float(value("green", 1) ? value("green", 1) : 1),
                                                    float(value("blue", 1) ? value("blue", 1) : 1), alpha};
                    if (alpha > 0 && !texture.empty() && before_units) {
                        // skill-polish: renderBeforeEntities 3D / 2D rows wait for
                        // the pass before the units too (effect_order.hpp Deferred).
                        effects_before_units.effect(point, texture, corners, tint, 5, dst, depth_pull);
                    } else if (alpha > 0 && !texture.empty()) {
                        world.renderer->draw_effect(camera.projection, camera.view, point, texture, corners, tint, 5, dst);
                    }
                }
            } else if (effect.row->cylinder) {
                // Cylinder.js render: sizes and height in cells, grown or
                // shrunk by the row's animation over its duration.
                const auto& c = effect.row->cylinder_shape;
                const double duration = effect.row->duration > 0 ? effect.row->duration
                                        : effect.lifetime_ms > 0  ? effect.lifetime_ms
                                                                  : 1000.0;
                double t = age;
                // A persistent row plays again as a new copy (effect_order.hpp
                // next_repeat, below), not by wrapping its time.
                done = t >= duration;
                if (!done) {
                    const float k = float(t / duration), first = float(duration > 1000 ? std::min(1.0, t / 1000) : k);
                    float height = c.height, top = c.top, bottom = c.bottom;
                    switch (c.animation) {
                    case 1: height = first * c.height; break;
                    case 2: top = first * c.top; break;
                    case 3:
                        bottom = (1 - k) * c.bottom;
                        top = (1 - k) * c.top;
                        height = (k < 0.5f ? k : 1 - k) * 2 * c.height;
                        break;
                    case 4:
                        bottom = std::max(0.0f, k * c.bottom);
                        top = std::max(0.0f, k * c.top);
                        break;
                    case 5: height = (k < 0.5f ? k : 1 - k) * 2 * c.height; break;
                    default: break;
                    }
                    float alpha = c.alpha_max;
                    if (c.fade) {
                        if (k < 0.25f) alpha = k / 0.25f * c.alpha_max;
                        else if (k > 0.75f) alpha = (1 - k) / 0.25f * c.alpha_max;
                    }
                    // Rotation, as Cylinder.js builds it in its y-down world:
                    // M = Ry(spin) Rx(ax) Ry(ay) Rz(az), applied as v * M; here
                    // y is up, so the matrix is conjugated by flipping y.
                    const auto rad = [](double degrees) { return float(degrees * std::numbers::pi / 180); };
                    using M3 = std::array<float, 9>;
                    const auto mul = [](const M3& a, const M3& b) {
                        M3 out{};
                        for (int i = 0; i < 3; ++i)
                            for (int j = 0; j < 3; ++j)
                                for (int k2 = 0; k2 < 3; ++k2) out[i * 3 + j] += a[i * 3 + k2] * b[k2 * 3 + j];
                        return out;
                    };
                    const auto rx = [](float a) { return M3{1, 0, 0, 0, std::cos(a), -std::sin(a), 0, std::sin(a), std::cos(a)}; };
                    const auto ry = [](float a) { return M3{std::cos(a), 0, std::sin(a), 0, 1, 0, -std::sin(a), 0, std::cos(a)}; };
                    const auto rz = [](float a) { return M3{std::cos(a), -std::sin(a), 0, std::sin(a), std::cos(a), 0, 0, 0, 1}; };
                    M3 m{1, 0, 0, 0, 1, 0, 0, 0, 1};
                    if (c.rotate) m = mul(m, ry(rad(now / 4.0)));
                    // effect_row_fields.hpp: angle*Random, rotateWithSource,
                    // then rotateWithCamera / fixedPerspective.
                    const auto angles = effect_fields::cylinder_angles(*effect.row, effect.fields);
                    m = mul(mul(mul(m, rx(rad(angles[0]))), ry(rad(angles[1]))), rz(rad(angles[2])));
                    const auto turn = effect_fields::cylinder_camera(*effect.row, camera.pitch, camera.yaw);
                    if (turn.pitch) m = mul(m, rx(rad(*turn.pitch)));
                    if (turn.active) m = mul(m, ry(rad(turn.yaw)));
                    MapRenderer::CylinderPose pose;
                    for (int i = 0; i < 3; ++i)
                        for (int j = 0; j < 3; ++j) {
                            const float flip = (i == 1) != (j == 1) ? -1.0f : 1.0f;
                            pose.rotation[std::size_t(i * 3 + j)] = flip * m[std::size_t(j * 3 + i)];
                        }
                    pose.bottom = bottom * cell_size;
                    pose.top = top * cell_size;
                    pose.height = height * cell_size;
                    pose.repeat_x = c.repeat_x;
                    pose.total_sides = c.total_sides;
                    pose.sides = c.sides;
                    pose.blend = c.blend;
                    pose.color = {c.color[0], c.color[1], c.color[2], alpha};
                    const auto& offset = turn.active ? turn.offset : c.pos;
                    const Vec3 base{anchor[0] + offset[0] * cell_size, anchor[1] + offset[2] * cell_size,
                                    anchor[2] + offset[1] * cell_size};
                    if (alpha > 0 && before_units) effects_before_units.cylinder(base, effect.path, pose, depth_pull);
                    else if (alpha > 0) world.renderer->draw_cylinder(camera.projection, camera.view, base, effect.path, pose);
                }
            } else if (effect.row->rsm) {
                rsm_effects.draw(*world.renderer, camera.projection, camera.view, *effect.row, anchor, age,
                                 cell_size);
                done = false;
            } else if (effect.row->prim || effect.row->waterfall || effect.row->area_spawn) {
                std::vector<prim_effects::Batch> batches;
                done = false;
                if (effect.row->prim) {
                    done = !prim_effects::prim(*effect.row, age, anchor, cell_size, batches);
                    // A ground unit's or an endless effect plays again.
                    if (done && effect.loops()) {
                        effect.start_ms = now;
                        done = false;
                    }
                } else if (effect.row->waterfall && effect.prim_state) {
                    prim_effects::waterfall(*effect.row, *effect.prim_state, age, anchor, cell_size, camera.view,
                                            batches);
                } else if (effect.prim_state) {
                    // AreaSpawner.render: spam spawnEffectId (next frame).
                    for (const auto& spot : prim_effects::area_spawns(*effect.prim_state, age, {effect.x, effect.z},
                                                                      cell_size, effect_random)) {
                        EffectEvent drop{effect.row->file};
                        drop.spot = std::array<float, 2>{spot.x, spot.z};
                        drop.scale = spot.scale;
                        effect_events.push_back(std::move(drop));
                    }
                }
                for (const auto& batch : batches) {
                    world.renderer->draw_effect_triangles(camera.projection, camera.view, batch.texture,
                                                          batch.corners, batch.color, batch.blend);
                }
            } else if (!effect.row->sprite) {
                auto found = str_files.find(effect.path);
                if (found == str_files.end()) {
                    std::shared_ptr<const ro::StrFile> loaded;
                    auto bytes = files.read(effect.path);
                    std::string read_from = effect.path;
                    // clientfix C: twRO keeps some STR files elsewhere
                    // (effect_path_fallback.hpp); their textures sit beside them.
                    for (const auto& other : bytes ? std::vector<std::string>{} : effect_path_fallback::candidates(effect.path)) {
                        if ((bytes = files.read(other))) {
                            read_from = other;
                            str_texture_folders[effect.path] = effect_path_fallback::str_texture_folder(other);
                            if (options.trace) std::cerr << "effect " << effect.path << " read from " << other << '\n';
                            break;
                        }
                    }
                    if (bytes) {
                        try {
                            loaded = std::make_shared<const ro::StrFile>(ro::read_str(*bytes));
                        } catch (const std::exception& error) {
                            std::cerr << "effect " << read_from << ": " << error.what() << '\n';
                            control_asset_missing(read_from, error.what());
                        }
                    } else {
                        std::cerr << "effect " << effect.path << " not found\n";
                        control_asset_missing(effect.path, "not found");
                    }
                    found = str_files.emplace(effect.path, std::move(loaded)).first;
                }
                if (const auto& str = found->second; str && str->fps) {
                    double key = age / 1000.0 * double(str->fps);
                    // castLoop (effect_order.hpp): replays until the cast ends.
                    const auto cast = effect_order::cast_loop_state(*effect.row, effect.order, now);
                    if ((effect.loops() || cast == effect_order::CastLoop::looping) && str->max_key) {
                        key = std::fmod(key, double(str->max_key));
                    }
                    done = key >= double(str->max_key) || cast == effect_order::CastLoop::ended;
                    // The texture folder: data/texture/effect/<texturePath>.
                    const auto moved = str_texture_folders.find(effect.path); // clientfix C
                    const std::string& row_folder = moved != str_texture_folders.end() ? moved->second : effect.row->texture_path;
                    // Client batch 11/12: the STR's textures missing from that
                    // folder: its own folder, or where twRO moved them
                    // (effect_path_fallback::texture_folders); the folder with the
                    // most of them wins. Picked once per STR and row folder: two
                    // rows can name one STR with different folders (1061 with
                    // RL_C_MAKER/, ef_c_marker1 with none).
                    const std::string pick_key = effect.path + '\n' + row_folder;
                    auto pick = str_texture_picks.find(pick_key);
                    if (pick == str_texture_picks.end()) {
                        std::vector<std::string> names;
                        for (const auto& layer : str->layers) {
                            for (const auto& name : layer.textures) {
                                auto decoded = ro::decode_legacy_path(name);
                                if (std::ranges::find(names, decoded) == names.end()) names.push_back(std::move(decoded));
                            }
                        }
                        const auto found_in = [&](const std::string& where) {
                            return std::ranges::count_if(names, [&](const std::string& name) {
                                return files.read("data/texture/effect/" + where + name).has_value();
                            });
                        };
                        std::string chosen = row_folder;
                        auto best = found_in(row_folder);
                        if (best < std::ssize(names)) {
                            for (const auto& other : effect_path_fallback::texture_folders(effect.path, row_folder)) {
                                if (const auto n = found_in(other); n > best) {
                                    best = n;
                                    chosen = other;
                                }
                            }
                            if (options.trace && chosen != row_folder) {
                                std::cerr << "effect " << effect.path << " textures from " << chosen << '\n';
                            }
                        }
                        pick = str_texture_picks.emplace(pick_key, std::move(chosen)).first;
                    }
                    const std::string folder = "data/texture/effect/" + pick->second;
                    for (const auto& layer : str->layers) {
                        const auto pose = done ? std::nullopt : ro::str_pose(layer, key);
                        if (!pose) continue;
                        // Corners in STR pixels (y down) -> eye space (y up),
                        // turned by the key's angle, moved by pos - (320, 320);
                        // a loose effect sits half a cell lower (StrEffect.vs).
                        const float scale = sprite_scale;
                        const float turn = -pose->angle * std::numbers::pi_v<float> / 180;
                        const float c = std::cos(turn), s = std::sin(turn);
                        // An ez2 effect (xOffset/yOffset) moves 7 STR pixels per
                        // client unit; a loose one is centred on (320, 240).
                        const bool ez2 = effect.row->x_offset != 0 || effect.row->y_offset != 0;
                        // str_layout.hpp: only a hat STR keeps (320, 320) with PosX/PosY;
                        // a skill's EZ2 row centres (320, 240) even on a unit.
                        const auto layout = str_layout::layout(effect.hat, effect.unit != 0, ez2);
                        const float base = layout.half_cell_lower ? cell_size / 2 : 0.0f;
                        const float pivot_y = layout.pivot_y;
                        // StrEffect.js layout / renderAnimation: this.scale (k)
                        // sizes the corners and the layer's offset from the
                        // anchor, not the ez2 shift.
                        const float k = effect.scale;
                        const float ox = (pose->pos[0] - 320) * scale * k + effect.row->x_offset * 7 * scale;
                        const float oy = -(pose->pos[1] - pivot_y) * scale * k - base + effect.row->y_offset * 7 * scale;
                        std::array<std::array<float, 2>, 4> corners{};
                        constexpr std::size_t order[4]{0, 1, 3, 2}; // uv corner -> xy index
                        for (std::size_t i = 0; i < 4; ++i) {
                            const float px = pose->xy[order[i]] * scale * k, py = -pose->xy[order[i] + 4] * scale * k;
                            corners[i] = {px * c - py * s + ox, px * s + py * c + oy};
                        }
                        const auto texture =
                            folder + ro::decode_legacy_path(layer.textures[pose->texture]);
                        if (before_units) {
                            effects_before_units.effect(anchor, texture, corners, pose->color, pose->src_blend,
                                                        pose->dst_blend, depth_pull);
                        } else {
                            world.renderer->draw_effect(camera.projection, camera.view, anchor, texture, corners,
                                                        pose->color, pose->src_blend, pose->dst_blend);
                        }
                    }
                }
            } else {
                if (auto* art = effect_sprite(effect.path); art && !art->animation.actions.empty()) {
                    // EntityAttachments.js: action "frame", one frame per
                    // action delay; repeat until duration, else once.
                    // effect_row_fields.hpp: frame, delayFrame, stopAtEnd.
                    const auto action = effect_fields::sprite_play(*effect.row, 0).action % art->animation.actions.size();
                    const auto& frames = art->animation.actions[action].frames;
                    const auto play =
                        effect_fields::sprite_play(*effect.row, double(art->animation.actions[action].interval) * 24.0);
                    const double frame_ms = play.frame_ms;
                    const auto index = std::size_t(age / frame_ms);
                    std::size_t frame = frames.empty() ? 0 : std::min(index, frames.size() - 1);
                    if (effect.row->repeat || (effect.loops() && !play.stop_at_end)) {
                        const double life = effect.row->duration > 0 ? effect.row->duration : effect_order::unended_repeat_ms;
                        done = !effect.loops() && age >= life;
                        if (!frames.empty()) frame = index % frames.size();
                    } else {
                        // stopAtEnd: hold the last frame while the effect lasts
                        // (a ground unit's or a status's; 推論, see header).
                        done = index >= frames.size() && !(play.stop_at_end && effect.loops());
                    }
                    const auto* image = done || frames.empty() ? nullptr : effect_frame(*art, action, frame);
                    if (image) {
                        auto placed = *image;
                        const int lift = effect.row->x_offset != 0 || effect.row->y_offset != 0 ? -int(effect.row->y_offset)
                                         : effect.row->head                            ? 100
                                                                                       : 0;
                        placed.origin_x -= int(effect.row->x_offset);
                        placed.origin_y += lift;
                        world.renderer->draw_billboard(camera.projection, camera.view, anchor, placed, sprite_scale);
                    }
                }
            }
            // EffectManager.js repeatEffect for 3D and CYLINDER rows
            // (effect_order.hpp): the next copy, with repeatDelay,
            // delayOffset and delayLate.
            if ((effect.row->three_d && effect.particle) || effect.row->cylinder) {
                effect_order::RepeatInput repeat;
                repeat.persistent = effect.loops();
                repeat.start_ms = effect.start_ms;
                repeat.now_ms = now;
                repeat.duration_ms = effect.row->duration > 0 ? effect.row->duration : effect.lifetime_ms;
                repeat.finished = done;
                if (const auto again = effect_order::next_repeat(*effect.row, effect.order, repeat)) {
                    auto copy = effect;
                    copy.start_ms = *again;
                    copy.order.no_delay = true;
                    copy.order.repeated = false;
                    copy.fields = {};
                    still_playing.push_back(std::move(copy));
                }
            }
            if (!done) still_playing.push_back(effect);
        }
        world.renderer->set_depth_pull(0);
        playing_effects = std::move(still_playing);
        // fx-family: Endure and Soul Strike (track_effects.hpp).
        track_effects.draw(
            now,
            [&](std::uint32_t unit) -> std::optional<Vec3> {
                const auto* body = unit_body(unit);
                if (!body) return std::nullopt;
                const float bx = float(body->x), bz = float(body->z);
                return Vec3{bx, world.map->altitude.height_at(bx, bz).value_or(0), bz};
            },
            [&](const TrackEffects::Quad& quad) {
                std::string texture = quad.texture;
                auto box = TrackEffects::corners(quad, sprite_scale);
                if (!quad.sprite.empty()) {
                    texture.clear();
                    auto* art = effect_sprite(quad.sprite);
                    const auto* image = art && !art->animation.actions.empty() ? effect_frame(*art, 0, 0) : nullptr;
                    if (image && image->image.width) {
                        texture = quad.sprite + "#0";
                        if (!world.renderer->has_texture(texture)) world.renderer->add_texture(texture, image->image);
                        box = TrackEffects::corners(quad, sprite_scale, int(image->image.width),
                                                    int(image->image.height), image->origin_x, image->origin_y);
                    }
                }
                if (!texture.empty() && quad.alpha > 0) {
                    world.renderer->draw_effect(camera.projection, camera.view, quad.point, texture, box,
                                                {1, 1, 1, quad.alpha}, 5, 6);
                }
            });
        draw_procedural_effects(now); // fx-proc (render_effects_procedural.cpp)
    }
}

// ThreeDEffect.js constructor: positions, sizes and angles of one
// particle, with its duplicate index for the *Delta fields.
auto ClientApp::make_particle(const ro::EffectRow& row, int duplicate, std::optional<std::array<float, 3>> other, double start_ms) -> std::shared_ptr<const Particle> {
    const auto has = [&](const char* key) {
        const auto found = row.numbers.find(key);
        return found != row.numbers.end() && found->second != 0;
    };
    const auto get = [&](const char* key, double fallback = 0) {
        const auto found = row.numbers.find(key);
        return found == row.numbers.end() ? fallback : found->second;
    };
    const auto rand = [&](double low, double high) {
        return float(std::uniform_real_distribution<double>(low, std::max(low, high))(effect_random));
    };
    auto p = std::make_shared<Particle>();
    const char* axes[3]{"x", "y", "z"};
    for (int i = 0; i < 3; ++i) {
        const std::string a = std::string("pos") + axes[i];
        float start = float(get((a + "Start").c_str())), end = float(get((a + "End").c_str()));
        if (has(a.c_str())) start = end = float(get(a.c_str()));
        if (has((a + "Rand").c_str())) start = end = rand(-get((a + "Rand").c_str()), get((a + "Rand").c_str()));
        if (has((a + "RandDiff").c_str())) {
            const double r = get((a + "RandDiff").c_str());
            start = rand(-r, r);
            end = rand(-r, r);
        }
        if (has((a + "StartRand").c_str())) {
            const double m = get((a + "StartRandMiddle").c_str()), r = get((a + "StartRand").c_str());
            start = rand(m - r, m + r);
        }
        if (has((a + "EndRand").c_str())) {
            const double m = get((a + "EndRandMiddle").c_str()), r = get((a + "EndRand").c_str());
            end = rand(m - r, m + r);
        }
        p->from[std::size_t(i)] = start;
        p->to[std::size_t(i)] = end;
        p->smooth[std::size_t(i)] = has((a + "Smooth").c_str());
    }
    // fromSrc / toSrc: fly between this unit and the other one, with
    // x/y/zOffset, zOffsetStart/End and symmetric start/end jitter.
    if ((has("fromSrc") || has("toSrc")) && other) {
        const float offset[3]{float(get("xOffset")), float(get("yOffset")), float(get("zOffset"))};
        for (int i = 0; i < 3; ++i) {
            const std::string a = std::string("pos") + axes[i];
            const double rs = get((a + "StartRand").c_str()), re = get((a + "EndRand").c_str());
            const float jitter_start = rs ? rand(-rs, rs) : 0.0f, jitter_end = re ? rand(-re, re) : 0.0f;
            float close = offset[i], distant = (*other)[std::size_t(i)] + offset[i];
            float close_end = close, distant_start = distant;
            if (i == 2) {
                close += float(get("zOffsetStart"));
                distant += float(get("zOffsetEnd"));
                distant_start = (*other)[2] + offset[2] + float(get("zOffsetStart"));
                close_end = offset[2] + float(get("zOffsetEnd"));
            }
            if (has("fromSrc")) {
                p->from[std::size_t(i)] = close + jitter_start;
                p->to[std::size_t(i)] = distant + jitter_end;
            } else {
                p->from[std::size_t(i)] = distant_start + jitter_start;
                p->to[std::size_t(i)] = close_end + jitter_end;
            }
        }
    }
    p->arc = float(get("arc"));
    p->retreat = float(get("retreat"));
    float sx0 = 1, sy0 = 1, sx1 = 1, sy1 = 1;
    if (has("size")) sx0 = sy0 = sx1 = sy1 = float(get("size"));
    if (has("sizeDelta")) {
        const float d = float(get("sizeDelta") * duplicate);
        sx0 += d, sy0 += d, sx1 += d, sy1 += d;
    }
    if (has("sizeStart")) sx0 = sy0 = float(get("sizeStart"));
    if (has("sizeEnd")) sx1 = sy1 = float(get("sizeEnd"));
    if (has("sizeX")) sx0 = sx1 = float(get("sizeX"));
    if (has("sizeY")) sy0 = sy1 = float(get("sizeY"));
    if (has("sizeStartX")) sx0 = float(get("sizeStartX"));
    if (has("sizeStartY")) sy0 = float(get("sizeStartY"));
    if (has("sizeEndX")) sx1 = float(get("sizeEndX"));
    if (has("sizeEndY")) sy1 = float(get("sizeEndY"));
    if (has("sizeRand")) sx0 = sy0 = sx1 = sy1 = float(get("size")) + rand(-get("sizeRand"), get("sizeRand"));
    if (has("sizeRandX")) {
        const double m = get("sizeRandXMiddle", 100), r = get("sizeRandX");
        sx0 = sx1 = rand(m - r, m + r);
    }
    if (has("sizeRandY")) {
        const double m = get("sizeRandYMiddle", 100), r = get("sizeRandY");
        sy0 = sy1 = rand(m - r, m + r);
    }
    p->size_from = {sx0, sy0};
    p->size_to = {sx1, sy1};
    p->size_smooth = has("sizeSmooth");
    p->alpha_max = float(std::clamp(std::clamp(get("alphaMax", 1), 0.0, 1.0) + get("alphaMaxDelta") * duplicate, 0.0, 1.0));
    p->angle = float(get("angle"));
    if (has("rotateToTarget")) {
        p->angle += float(90 - std::atan2(p->to[1] - p->from[1], p->to[0] - p->from[0]) * 180 / std::numbers::pi);
    }
    p->to_angle = has("rotate") ? float(get("toAngle")) : p->angle;
    p->duration = row.duration > 0 ? row.duration : 1000;
    // soulStrikePattern / drainPattern and the arrow's flight time
    // (three_d_motion.hpp).
    if (const auto soul = three_d_motion::soul_shape(has("soulStrikePattern"), has("drainPattern"), duplicate,
                                                     start_ms, row.duration, p->retreat, p->arc, effect_random)) {
        p->from[0] += soul->dx;
        p->from[1] += soul->dy;
        p->retreat = soul->retreat;
        p->arc = soul->arc;
        p->angle += soul->angle;
        if (!has("rotate")) p->to_angle = p->angle;
    }
    p->rotate_late = float(std::max(0.0, get("rotateLate")) + get("rotateLateDelta") * duplicate);
    if (get("sparkNumber") > 0) p->spark_number = float(get("sparkNumber"));
    else if (row.numbers.contains("sparkNumberRand[1]")) p->spark_number = rand(get("sparkNumberRand[0]"), get("sparkNumberRand[1]"));
    if (has("durationArrowFlight")) p->duration = three_d_motion::arrow_flight_between(other.value_or(std::array<float, 3>{-5, 5, 0}));
    // TwoDEffect.js only: angleRand, circlePattern (from an inner to
    // an outer circle along the angle), sizeRandStart/EndX/Y and
    // durationRand, all [low, high].
    const auto range = [&](const char* key) {
        const std::string k = key;
        return rand(get((k + "[0]").c_str()), get((k + "[1]").c_str()));
    };
    if (row.two_d) {
        if (has("angleRand[0]")) p->angle = p->to_angle = std::round(range("angleRand"));
        if (has("circlePattern")) {
            const float turn = p->angle * std::numbers::pi_v<float> / 180;
            const float outer = std::round(range("circleOuterSizeRand")), inner = float(get("circleInnerSize"));
            p->to[0] = std::sin(turn) * outer;
            p->to[1] = std::cos(turn) * outer;
            p->from[0] = std::sin(turn) * inner;
            p->from[1] = std::cos(turn) * inner;
        }
        if (has("sizeRandStartX[0]")) p->size_from[0] = std::round(range("sizeRandStartX"));
        if (has("sizeRandStartY[0]")) p->size_from[1] = std::round(range("sizeRandStartY"));
        if (has("sizeRandEndX[0]")) p->size_to[0] = std::round(range("sizeRandEndX"));
        if (has("sizeRandEndY[0]")) p->size_to[1] = std::round(range("sizeRandEndY"));
        if (has("durationRand[0]")) p->duration = std::round(range("durationRand"));
    }
    // endCellOffset: a fixed [x, y] cell offset of the end point.
    p->to[0] += float(get("endCellOffset[0]"));
    p->to[1] += float(get("endCellOffset[1]"));
    return std::shared_ptr<const Particle>(std::move(p));
}

// QuadHorn.js constructor: each value a number or a [min, max] range.
auto ClientApp::make_horn(const ro::EffectRow& row) -> std::shared_ptr<const Particle> {
    const auto pick = [&](const std::string& key, float fallback) {
        const auto low = row.numbers.find(key + "[0]"), high = row.numbers.find(key + "[1]");
        if (low != row.numbers.end() && high != row.numbers.end()) {
            return float(std::uniform_real_distribution<double>(
                low->second, std::max(low->second, high->second))(effect_random));
        }
        const auto one = row.numbers.find(key);
        return one == row.numbers.end() ? fallback : float(one->second);
    };
    auto p = std::make_shared<Particle>();
    p->horn_height = pick("height", 0);
    p->horn_bottom = pick("bottomSize", 0);
    p->horn_offset = {pick("offsetX", 0.5f), pick("offsetY", 0.5f), pick("offsetZ", 0.5f)};
    p->horn_turn = {pick("rotateX", 0), pick("rotateY", 0), pick("rotateZ", 0)};
    p->duration = row.duration > 0 ? row.duration : 1000;
    return std::shared_ptr<const Particle>(std::move(p));
}

// An effect sprite (path without .spr/.act), loaded once; nullptr if missing.
auto ClientApp::effect_sprite(const std::string& path) -> EffectArt* {
    const auto* found = effect_art.find(path);
    if (!found) {
        std::shared_ptr<EffectArt> loaded;
        auto spr = files.read(path + ".spr");
        auto act = files.read(path + ".act");
        // clientfix C: the same sprite under another twRO folder
        // (effect_path_fallback.hpp; HT_SHOCKWAVE's shockwave.spr in 아이템).
        for (const auto& other : spr && act ? std::vector<std::string>{} : effect_path_fallback::candidates(path)) {
            auto other_spr = files.read(other + ".spr");
            auto other_act = other_spr ? files.read(other + ".act") : std::nullopt;
            if (other_spr && other_act) {
                spr = std::move(other_spr), act = std::move(other_act);
                if (options.trace) std::cerr << "effect " << path << " read from " << other << '\n';
                break;
            }
        }
        if (spr && act) {
            try {
                loaded = std::make_shared<EffectArt>(EffectArt{ro::read_spr(*spr), ro::read_act(*act), {}, {}});
            } catch (const std::exception& error) {
                std::cerr << "effect " << path << ": " << error.what() << '\n';
                control_asset_missing(path + ".spr", error.what());
            }
        } else {
            std::cerr << "effect " << path << ".spr not found\n";
            control_asset_missing(path + (spr ? ".act" : ".spr"), "not found");
        }
        found = &effect_art.add(path, std::move(loaded));
    }
    return found->get();
}

// One frame of an effect sprite, rasterized once.
const ro::RasterImage* ClientApp::effect_frame(EffectArt& art, std::size_t action, std::size_t frame) {
    if (action >= art.animation.actions.size() || frame >= art.animation.actions[action].frames.size()) {
        return nullptr;
    }
    auto image = art.frames.find({action, frame});
    if (image == art.frames.end()) {
        std::vector<ro::DrawCommand> commands;
        // Each layer at its ACT position (ThreeDEffect.js renderer.offset
        // = layer.pos; the torch of effect 47 sits 56-73 pixels up).
        for (const auto& layer : art.animation.actions[action].frames[frame].layers) {
            commands.push_back({0, layer, layer.position.x, layer.position.y});
        }
        const auto* sprite = &art.sprite;
        image = art.frames
                    .emplace(std::pair{action, frame},
                             ro::rasterize(commands, [&](std::uint32_t) -> const ro::Sprite* { return sprite; }))
                    .first;
    }
    return &image->second;
}

} // namespace client
