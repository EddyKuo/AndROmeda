#include "render/map_city.hpp"

#include "ro/grf.hpp"
#include "ro/sprite_raster.hpp"
#include "ro_city/casters.hpp"
#include "ro_city/city.hpp"
#include "ro_city/renderer.hpp"
#include "ro_city/sky.hpp"

#include <SDL3/SDL.h>

#include <chrono>
#include <future>
#include <algorithm>
#include <cctype>
#include <iostream>
#include <memory>
#include <stdexcept>
#include <unordered_set>
#include <utility>

namespace {

using Loading = std::future<ro_city::City>;

std::filesystem::path& folder() {
    static std::filesystem::path instance;
    return instance;
}

// --city-dir may name a .grf holding the <map>.glb files at its root instead
// of a folder (ro_grf_tool pack city.grf FOLDER). Opened once, then only read.
struct Archive {
    std::unique_ptr<ro::GrfArchive> grf;
    std::unordered_set<std::string> names; // lower case
};
Archive& archive() {
    static Archive instance;
    return instance;
}

std::string lower(std::string text) {
    std::ranges::transform(text, text.begin(), [](unsigned char c) { return char(std::tolower(c)); });
    return text;
}

// A city still being read when its map is left: waiting for it would hold up
// the next map, so it is kept here and taken back when the map is entered again.
struct Left {
    std::filesystem::path file;
    Loading city;
};
Left& left() {
    static Left instance;
    return instance;
}

bool ready(const Loading& city) { return city.wait_for(std::chrono::seconds(0)) == std::future_status::ready; }

std::string utf8(const std::filesystem::path& path) {
    const auto text = path.u8string();
    return {text.begin(), text.end()};
}

ro_city::City load(const std::filesystem::path& file) {
    const auto& pack = archive();
    if (!pack.grf) return ro_city::load_city(file);
    auto bytes = pack.grf->read(utf8(file.filename()));
    if (!bytes) throw std::runtime_error("not in the archive");
    return ro_city::load_city(std::string(reinterpret_cast<const char*>(bytes->data()), bytes->size()), file);
}

void* get_proc(const char* name) { return reinterpret_cast<void*>(SDL_GL_GetProcAddress(name)); }

} // namespace

void MapCity::set_folder(std::filesystem::path path) {
    folder() = std::move(path);
    auto& pack = archive();
    pack = {};
    std::error_code error;
    if (folder().empty() || !std::filesystem::is_regular_file(folder(), error)) return;
    try {
        pack.grf = std::make_unique<ro::GrfArchive>(folder());
        for (const auto& name : pack.grf->paths())
            if (name.ends_with(".glb")) pack.names.insert(lower(name));
        std::cerr << "City: " << utf8(folder()) << ", " << pack.names.size() << " maps\n";
    } catch (const std::exception& failure) {
        pack = {};
        std::cerr << "City: " << utf8(folder()) << ": " << failure.what() << " (original maps only)\n";
    }
}

std::optional<std::filesystem::path> MapCity::file_of(const std::string& map) {
    if (folder().empty()) return std::nullopt;
    auto file = folder() / (map + ".glb");
    if (const auto& pack = archive(); pack.grf) {
        if (!pack.names.contains(lower(map + ".glb"))) return std::nullopt;
        return file; // read out of the archive by load()
    }
    std::error_code error;
    if (!std::filesystem::is_regular_file(file, error)) return std::nullopt;
    return file;
}

struct MapCity::Impl {
    std::filesystem::path file;
    Loading loading;
    std::unique_ptr<ro_city::Renderer> renderer;
    bool failed = false;
    ro_city::Frame last; // of draw()
    ro_city::Casters casters;
    std::chrono::steady_clock::time_point started;

    void start() {
        started = std::chrono::steady_clock::now();
        if (auto& old = left(); old.city.valid() && old.file == file) loading = std::move(old.city);
        else loading = std::async(std::launch::async, [path = file] { return load(path); });
    }

    [[nodiscard]] double seconds() const {
        return std::chrono::duration<double>(std::chrono::steady_clock::now() - started).count();
    }

    bool prepare() {
        if (renderer) return true;
        if (failed) return false;
        if (!loading.valid()) start();
        if (!ready(loading)) return false;
        try {
            const auto city = loading.get();
            const double read = seconds();
            renderer = std::make_unique<ro_city::Renderer>(city, get_proc);
            std::cerr << "City: " << utf8(file) << ", " << city.instances.size() << " objects, " << city.triangles()
                      << " triangles, " << renderer->stats().texture_bytes / (1024 * 1024) << " MiB of textures, read in "
                      << read << " s, sent to the graphics card in " << seconds() - read << " s\n";
        } catch (const std::exception& error) {
            failed = true;
            std::cerr << "City: " << utf8(file) << ": " << error.what() << " (the original map stays)\n";
        }
        return renderer != nullptr;
    }

    static ro_city::Frame frame(const View& view) {
        ro_city::Frame frame;
        frame.projection = view.projection;
        frame.view = view.view;
        frame.time = view.time_ms / 1000;
        if (view.sky) ro_city::light_by(*view.sky, frame);
        for (std::size_t i = 0; i < 3; ++i) {
            frame.sun_color[i] *= view.light[i];
            frame.sky_color[i] *= view.light[i];
            frame.ground_color[i] *= view.light[i];
        }
        if (view.fog) {
            // map_fog.cpp fog_amount compares near and far with depth / 5 - 1.
            frame.fog = true;
            frame.fog_near = (view.fog->start * 240 + 1) * 5;
            frame.fog_far = (view.fog->end * 240 + 1) * 5;
            frame.fog_color = {view.fog->color[0], view.fog->color[1], view.fog->color[2]};
        }
        if (view.fade) {
            frame.shadow_center = view.fade->focus;
            // As strong as the original models' fade (its line of sight query
            // still runs on them: they stand in the same places).
            frame.fade = view.fade->fading();
            frame.fade_count = view.fade->target_count;
            frame.fade_targets = view.fade->targets;
            if (frame.fade_count == 1) frame.fade_targets[0][1] += 6; // the middle of a person, not the feet
            frame.fade_radius = view.fade->radius;
            frame.fade_opacity = 1 + (view.fade->opacity - 1) * view.fade->strength();
        }
        frame.layers = {true, view.models, view.models, true};
        return frame;
    }
};

MapCity::MapCity(std::filesystem::path file) : impl_(std::make_unique<Impl>()) { impl_->file = std::move(file); }

MapCity::~MapCity() {
    auto& my = *impl_;
    // Replacing an unfinished one would wait for it: then this one waits instead.
    if (my.loading.valid() && !ready(my.loading) && (!left().city.valid() || ready(left().city)))
        left() = {my.file, std::move(my.loading)};
}

namespace {
int drawn_frames = 0; // main thread only (draw())
} // namespace

int MapCity::frames_drawn() { return drawn_frames; }

bool MapCity::draw(const View& view) {
    if (!impl_->prepare()) return false;
    ++drawn_frames;
    impl_->last = Impl::frame(view);
    impl_->renderer->set_casters(impl_->casters);
    impl_->casters.clear();
    impl_->renderer->draw(impl_->last);
    return true;
}

void MapCity::draw_water(const View& view) {
    if (!impl_->renderer) return;
    auto frame = Impl::frame(view);
    impl_->renderer->draw_water(frame);
    // The client's own rain is a few big drops round the player; these are the
    // thin ones between. Its snow is thick enough.
    frame.snowfall = 0;
    impl_->renderer->draw_weather(frame);
}

Vec3 MapCity::light_on(const Vec3& place) const {
    if (!impl_->renderer) return {1, 1, 1};
    return impl_->renderer->light_on(impl_->last, place);
}

Vec3 MapCity::haze() const { return impl_->last.horizon; }
bool MapCity::own_light() const { return impl_->renderer && impl_->renderer->own_light(); }

void MapCity::cast_shadow(const Vec3& feet, const ro::RasterImage& image, float scale) {
    static_assert(sizeof(ro::Rgba) == 4);
    impl_->casters.add(feet, reinterpret_cast<const std::uint8_t*>(image.image.pixels.data()), int(image.image.width),
                       int(image.image.height), image.origin_x, image.origin_y, scale);
}

MapCity::Stats MapCity::stats() const {
    if (!impl_->renderer) return {};
    const auto& s = impl_->renderer->stats();
    return {s.triangles, s.draw_calls, s.texture_bytes};
}
