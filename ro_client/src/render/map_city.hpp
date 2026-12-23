#pragma once

#include "render/map_fog.hpp"
#include "render/map_occluder_fade.hpp"
#include "render/math.hpp"

#include <cstddef>
#include <filesystem>
#include <memory>
#include <optional>
#include <string>

namespace ro {
struct RasterImage;
}
namespace ro_city {
struct Sky;
}

// A map's remade 3D city (ro_city, docs/2-dev/24-city/): when the city folder
// has <map>.glb, its ground, models and water are drawn in place of the map's
// own. The walk cells, heights and placements are the original's, so units,
// effects and the server do not notice. The file is read on another thread
// and the original map is drawn until it is ready.
class MapCity {
public:
    // --city-dir, else assets/city. Empty: none.
    static void set_folder(std::filesystem::path folder);
    // The file for a map ("payon"), when there is one.
    [[nodiscard]] static std::optional<std::filesystem::path> file_of(const std::string& map);

    explicit MapCity(std::filesystem::path file);
    ~MapCity();
    MapCity(const MapCity&) = delete;
    MapCity& operator=(const MapCity&) = delete;

    struct View {
        Mat4 projection, view;
        double time_ms = 0;
        Vec3 light{1, 1, 1}; // the map's light now over its own by day (night.hpp)
        std::optional<MapFog> fog;
        const OccluderFade* fade = nullptr;
        bool models = true; // --no-models leaves only the ground
        const ro_city::Sky* sky = nullptr; // city_sky.hpp; none: always the same morning
    };
    // Starts reading at the first call; false while the file is not ready or
    // cannot be used, and then nothing is drawn. Leaves no program in use.
    bool draw(const View& view);
    // Frames in which any city has been drawn since the program started
    // (--screenshot-city: take the picture once the city is up).
    [[nodiscard]] static int frames_drawn();
    void draw_water(const View& view); // only after draw() gave true
    // What a sprite standing at this place is multiplied by, after draw().
    [[nodiscard]] Vec3 light_on(const Vec3& place) const;
    // The colour of the far distance, after draw().
    [[nodiscard]] Vec3 haze() const;
    [[nodiscard]] bool own_light() const; // the shown map keeps its own light whatever the hour
    // A sprite drawn since draw() throws a shadow in the next one.
    void cast_shadow(const Vec3& feet, const ro::RasterImage& image, float scale);

    struct Stats {
        std::size_t triangles = 0, draw_calls = 0, texture_bytes = 0;
    };
    [[nodiscard]] Stats stats() const;

private:
    struct Impl;
    std::unique_ptr<Impl> impl_;
};
