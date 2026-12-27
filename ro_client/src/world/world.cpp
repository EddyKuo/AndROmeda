// The hero, units, camera and map of ro_client and small helpers around them
// (moved out of main.cpp: refactor stage A).
#include "world/world.hpp"

#include "render/gl.hpp"
#include "world/map_alias.hpp"
#include "world/renderer_swap.hpp"
#include "app/hd_pack.hpp"
#include "render/map_fog.hpp"
#include "world/mount_body.hpp"
#include "world/doll_look.hpp"
#include "world/weapon_look.hpp"

#include "ro/mp3_table.hpp"

#include <SDL3/SDL.h>

#include <algorithm>
#include <chrono>
#include <cmath>
#include <filesystem>
#include <iostream>

namespace client {

// roBrowserLegacy src/Renderer/Entity/Entity.js lookTo: 0 south, then clockwise
// seen from above (1 south-west ... 7 south-east). dy is northward.
unsigned direction_of(int dx, int dy) {
    if (dx > 0) return dy > 0 ? 5 : dy == 0 ? 6 : 7;
    if (dx == 0) return dy > 0 ? 4 : 0;
    return dy > 0 ? 3 : dy == 0 ? 2 : 1;
}

ro::GridPoint nearest_walkable(const ro::GatMap& map, ro::GridPoint centre) {
    for (std::uint32_t radius = 0; radius < std::max(map.width(), map.height()); ++radius) {
        for (std::int64_t y = std::int64_t(centre.y) - radius; y <= std::int64_t(centre.y) + radius; ++y) {
            for (std::int64_t x = std::int64_t(centre.x) - radius; x <= std::int64_t(centre.x) + radius; ++x) {
                if (x < 0 || y < 0 || x >= map.width() || y >= map.height()) continue;
                const ro::GridPoint candidate{std::uint32_t(x), std::uint32_t(y)};
                if (map.tile(candidate).walkable()) return candidate;
            }
        }
    }
    return centre;
}

std::optional<ro::GridPoint> pick(const ro::GatMap& map, const Camera& camera, float mx, float my, int width, int height) {
    // review client#5: a minimized (0 x 0) window or a degenerate matrix gives
    // no ray; an infinite or NaN length would never end the march below.
    if (width <= 0 || height <= 0) return std::nullopt;
    const float nx = 2 * mx / float(width) - 1, ny = 1 - 2 * my / float(height);
    const auto inverse_vp = inverse(camera.projection * camera.view);
    bool finite = true;
    auto unproject = [&](float z) {
        const auto p = transform(inverse_vp, {nx, ny, z, 1});
        if (p[3] == 0) finite = false;
        return Vec3{p[0] / p[3], p[1] / p[3], p[2] / p[3]};
    };
    const auto near_point = unproject(-1), far_point = unproject(1);
    const auto direction = normalize(sub(far_point, near_point));
    const float length = std::sqrt(dot(sub(far_point, near_point), sub(far_point, near_point)));
    // 0.5-unit steps stop advancing t past 2^23; the far plane is 5000 units.
    if (!finite || !std::isfinite(length) || length > 1e6f) return std::nullopt;
    for (float t = 0; t < length; t += 0.5f) {
        const Vec3 p{near_point[0] + direction[0] * t, near_point[1] + direction[1] * t, near_point[2] + direction[2] * t};
        const auto ground = map.height_at(p[0], p[2]);
        if (ground && p[1] <= *ground) {
            return ro::GridPoint{std::uint32_t(p[0] / cell_size), std::uint32_t(p[2] / cell_size)};
        }
    }
    return std::nullopt;
}

bool save_screenshot(const std::string& file, int width, int height) {
    if (width <= 0 || height <= 0) return false; // review client#5: minimized window
    std::vector<std::uint8_t> pixels(std::size_t(width) * height * 4);
    glPixelStorei(GL_PACK_ALIGNMENT, 1);
    glReadPixels(0, 0, width, height, GL_RGBA, GL_UNSIGNED_BYTE, pixels.data());
    auto* surface = SDL_CreateSurface(width, height, SDL_PIXELFORMAT_ABGR8888);
    if (!surface) return false;
    for (int y = 0; y < height; ++y) {
        std::copy_n(pixels.data() + std::size_t(height - 1 - y) * width * 4, std::size_t(width) * 4,
                    static_cast<std::uint8_t*>(surface->pixels) + std::size_t(y) * surface->pitch);
    }
    const bool ok = SDL_SaveBMP(surface, file.c_str());
    SDL_DestroySurface(surface);
    return ok;
}

// A plain coloured pillar for units whose sprite is missing from the
// appearance table (or with no table at all).
ro::RasterImage marker(ro::Rgba color) {
    ro::RasterImage image;
    image.image.width = 12;
    image.image.height = 48;
    image.image.pixels.assign(std::size_t(12) * 48, ro::Rgba{0, 0, 0, 0});
    for (unsigned y = 0; y < 48; ++y) {
        const unsigned half = y < 12 ? y / 2 : 6; // pointed top
        for (unsigned x = 6 - half; x < 6 + half; ++x) image.image.pixels[std::size_t(y) * 12 + x] = color;
    }
    image.origin_x = 6;
    image.origin_y = 48;
    return image;
}

std::string map_stem(std::string name) {
    if (const auto dot = name.rfind('.'); dot != std::string::npos) name.resize(dot);
    return name;
}

ro::GridPoint grid(ro::protocol::Cell cell) { return {cell.x, cell.y}; }

ro::MapScene load_scene(const ro::Vfs& files, const std::string& name) {
    // PvP copies and other aliases borrow another map's files (map_alias.hpp).
    const auto source = map_files_of(files, name);
    std::cerr << "Loading data/" << source << ".rsw\n";
    auto map = ro::load_map_scene(files, "data/" + source + ".rsw");
    std::cerr << map.scene.models.size() << " placements, " << map.model_assets.size() << " models, "
              << map.missing_models.size() << " missing, " << map.failed_models.size() << " failed\n";
    return map;
}

// Needs the GL context.
void enter(World& world, const ro::Vfs& files, const std::string& name) {
    // review client#1: build the new map and renderer first and swap them in
    // only when both are ready, so a map that fails to load (an exception
    // caught by Online::update) leaves the old map drawn instead of a null
    // renderer. The renderer keeps a reference to *map; moving the unique_ptr
    // keeps that address.
    const auto started = std::chrono::steady_clock::now();
    const auto seconds = [&] { return std::chrono::duration<double>(std::chrono::steady_clock::now() - started).count(); };
    auto map = std::make_unique<ro::MapScene>(load_scene(files, name));
    if (const auto cells = world.cells.apply(name, map->altitude)) std::cerr << cells << " cells as the server has them\n";
    const double read = seconds();
    // hd_pack.hpp: a map loaded with the HD pack holds up to about 1 GB of
    // textures (and the GL driver as much private memory). Built first, the
    // new renderer would put two maps' worth on top of each other, so that
    // one goes before the new one is built; if the new one fails, the old
    // map's renderer is built again, which keeps the review client#1 promise.
    // Without the pack the order above stays as it was.
    // renderer_swap.hpp: the rebuild is tried with the HD layer, then
    // without it, so a failed rebuild cannot leave a null renderer.
    const bool release_first = world.renderer && world.renderer->uses_hd_pack() && world.map;
    auto renderer = renderer_swap::build(
        world.renderer, release_first,
        [&] {
            auto built = std::make_unique<MapRenderer>(files, *map);
            built->set_map_fog(load_map_fog(files, name));
            if (const auto city = MapCity::file_of(map_files_of(files, name))) built->set_city(*city); // map_city.hpp
            return built;
        },
        [&](bool with_hd) {
            // MapRenderer takes hd_pack::active() when it is built.
            const bool setting = hd_pack::enabled();
            if (!with_hd) hd_pack::set_enabled(false);
            struct Restore {
                bool setting;
                ~Restore() { hd_pack::set_enabled(setting); }
            } restore{setting};
            auto built = std::make_unique<MapRenderer>(files, *world.map);
            built->set_map_fog(load_map_fog(files, world.name));
            if (const auto city = MapCity::file_of(map_files_of(files, world.name))) built->set_city(*city);
            if (!with_hd) std::cerr << "HD pack: " << world.name << " drawn again without the pack\n";
            return built;
        });
    world.renderer.reset(); // refers to the old map: goes first
    world.map = std::move(map);
    world.renderer = std::move(renderer);
    world.name = name;
    const auto& stats = world.renderer->stats();
    std::cerr << stats.animated_models << " animated models, " << stats.water_regions << " water regions"
              << (world.renderer->fog() ? ", fog" : "") << '\n';
    std::cerr << stats.terrain_triangles << " terrain and " << stats.model_triangles << " model triangles, "
              << stats.missing_textures << " textures missing";
    if (world.renderer->uses_hd_pack()) std::cerr << ", " << stats.hd_textures << " from the HD pack"; // hd_pack.hpp
    std::cerr << ", read in " << read << " s, textures and buffers in " << seconds() - read << " s\n";
    if (world.renderer->uses_hd_pack()) {
        std::cerr << "HD pack: " << stats.texture_bytes / (1024 * 1024) << " MiB of map textures (RGBA8 with mipmaps)\n";
    }
}

// Background music (bgm.hpp): the map table from the GRFs, the music from
// --bgm-dir or the installed client's BGM folder; Preferences/Audio.js
// BGM.volume defaults to 0.5.
std::unique_ptr<Bgm> make_bgm(std::string dir, const ro::Vfs& files, std::uint32_t device, bool trace) {
    constexpr const char* installed = "C:/Program Files (x86)/Gravity/RagnarokOnline/BGM";
    std::error_code error;
    if (dir.empty() && std::filesystem::is_directory(installed, error)) dir = installed;
    Bgm::Trace log;
    if (trace) log = [](const std::string& line) { std::cerr << (line + '\n'); };
    auto bgm = std::make_unique<Bgm>(device, std::filesystem::path(reinterpret_cast<const char8_t*>(dir.c_str())),
                                     0.5f, log);
    std::optional<std::vector<std::byte>> bytes;
    try {
        bytes = files.read("data/mp3nametable.txt");
    } catch (const std::exception& e) {
        std::cerr << "bgm: " << e.what() << '\n';
    }
    if (bytes) {
        auto table = ro::parse_mp3_name_table(*bytes);
        if (trace) std::cerr << "bgm table: " << table.size() << " maps, folder " << (dir.empty() ? "(none)" : dir) << '\n';
        bgm->set_table(std::move(table));
    } else {
        std::cerr << "bgm: no data/mp3nametable.txt, every map plays 01.mp3\n";
    }
    return bgm;
}

bool is_player_body(const ro::AppearanceDb& db, std::uint32_t job) {
    const auto& jobs = db.jobs();
    return std::ranges::find(jobs, job, &ro::JobInfo::id) != jobs.end();
}

// A synthetic left button release, to finish a drag in the --*-test options.
void push_release(std::array<float, 2> at) {
    SDL_Event up{};
    up.type = SDL_EVENT_MOUSE_BUTTON_UP;
    up.button.button = SDL_BUTTON_LEFT;
    up.button.down = false;
    up.button.clicks = 1;
    up.button.x = at[0];
    up.button.y = at[1];
    SDL_PushEvent(&up);
}

// A synthetic left click at a screen point, for the --*-test options.
void push_click(std::array<float, 2> at, int clicks) {
    SDL_Event click{};
    click.type = SDL_EVENT_MOUSE_BUTTON_DOWN;
    click.button.button = SDL_BUTTON_LEFT;
    click.button.down = true;
    click.button.clicks = std::uint8_t(clicks);
    click.button.x = at[0];
    click.button.y = at[1];
    SDL_PushEvent(&click);
}

std::optional<ro::ResolvedAppearance> resolve_look(const ro::AppearanceDb& db, const ro::Vfs& files,
                                                   const ro::protocol::Look& look, const std::string& who,
                                                   std::uint32_t option, bool all_riding) {
    if (!is_player_body(db, look.job)) return std::nullopt;
    // rathena SEX_FEMALE 0, SEX_MALE 1.
    ro::Appearance appearance{look.sex == 0 ? ro::BodyVariant::female : ro::BodyVariant::male, {}, {}, {}};
    const auto set = [&](ro::DollSlot slot, std::uint32_t id, bool always = false) {
        if (always || id > 0) appearance.ids[std::size_t(slot)] = id;
    };
    const auto body = mount_body::drawn_job(look.job, option, all_riding);
    set(ro::DollSlot::body, body, true);
    set(ro::DollSlot::head, look.hair, true);
    set(ro::DollSlot::hat_top, look.head_top);
    set(ro::DollSlot::hat_middle, look.head_mid);
    set(ro::DollSlot::hat_bottom, look.head_bottom);
    if (mount_body::shows_weapon(body, all_riding)) {
        set(ro::DollSlot::weapon, weapon_look::doll_id(db, look.weapon, appearance.variant, body)); // weapon_look.hpp
    }
    // A modern shield comes as its item ID (doll_look.hpp, rathena pc.cpp update_look).
    set(ro::DollSlot::shield, doll_look::shield_id(db, look.shield, appearance.variant, body));
    set(ro::DollSlot::robe, look.robe);
    if (look.body_palette) appearance.body_palette = look.body_palette;
    if (look.hair_palette) appearance.hair_palette = look.hair_palette;
    try {
        auto doll = db.resolve(files, appearance);
        // Once per slot and ID for the whole run (doll_look::SkipLog): a look
        // refresh would otherwise repeat the same line for every unit.
        static doll_look::SkipLog skip_log;
        for (const auto& part : doll.skipped) {
            if (!skip_log.first(part.slot, part.id)) continue;
            std::cerr << who << ": skipped part " << part.id << ": " << part.reason << " (logged once)\n";
        }
        for (const auto& palette : doll.skipped_palettes) { // review ro_core#5: own colours kept
            if (!skip_log.first(palette.slot, palette.id, true)) continue;
            std::cerr << who << ": palette " << palette.id << " not loaded: " << palette.reason << " (logged once)\n";
        }
        return doll;
    } catch (const std::exception& error) {
        std::cerr << who << ": " << error.what() << '\n';
        // A dyed rider whose mount body has no palette of that number: draw
        // the mount in its own colours rather than not at all (the official
        // client keeps the embedded colours when the .pal is missing,
        // roBrowserLegacy docs/reference/renderer/body-palette.md "Rules").
        if (body != look.job && appearance.body_palette) {
            appearance.body_palette.reset();
            try {
                return db.resolve(files, appearance);
            } catch (const std::exception& retry) {
                std::cerr << who << ": " << retry.what() << '\n';
            }
        }
        return std::nullopt;
    }
}

} // namespace client
