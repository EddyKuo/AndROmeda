#pragma once

#include "windows/partials_db.hpp"
#include "render/text.hpp"

#include "ro/protocol.hpp"
#include "ro/sprite.hpp"
#include "ro/sprite_raster.hpp"
#include "ro/texture.hpp"

#include <cstdint>
#include <functional>
#include <map>
#include <memory>
#include <optional>
#include <string>
#include <vector>

// Screen notices without windows (ui-partials): the announce bar, the item
// obtain box, the map name banner and the pet capture slot machine. The
// mouse passes through the first three (GUIComponent.MouseMode.CROSS).

// UI/Components/Announce/Announce.js: a half-transparent black box at top
// 40 px, centred, 12 px text in the announcement's colour, lines wrapped at
// 500 px, removed after 20 s (_life).
class AnnounceBar {
public:
    void set(const TextRenderer& text, const std::string& message, ro::Rgba color, double now_ms);
    [[nodiscard]] bool visible(double now_ms) const { return until_ms_ > now_ms; }
    void hide() { until_ms_ = -1; }
    [[nodiscard]] const ro::RasterImage& image() const { return image_; }
    [[nodiscard]] float x(int screen_w) const { return float((screen_w - int(image_.image.width)) / 2); }
    static constexpr float y = 40;

private:
    ro::RasterImage image_;
    double until_ms_ = -1;
};

// UI/Components/ItemObtain/ItemObtain.js: icon and "<name> <count>" (msg
// 696) in a box at top 50 px, centred, for 5 s (_life).
class ObtainBox {
public:
    void set(const TextRenderer& text, const ro::TextureImage* icon, const std::string& name, int amount,
             double now_ms);
    [[nodiscard]] bool visible(double now_ms) const { return until_ms_ > now_ms; }
    [[nodiscard]] const ro::RasterImage& image() const { return image_; }
    [[nodiscard]] float x(int screen_w) const { return float((screen_w - int(image_.image.width)) / 2); }
    static constexpr float y = 50;

private:
    ro::RasterImage image_;
    double until_ms_ = -1;
};

// UI/Components/MapName/MapName.js: on entering a map whose mapInfo entry
// has notifyEnter (and only when the map changed), a 500 x 190 banner at top
// 90 px, centred, with signName.subTitle (16 px) over mainTitle (36 px);
// visible for 5 s, then fades out over 1 s (CSS transition) and is removed at 6 s.
class MapNameBanner {
public:
    // Every frame with the current map; shows the banner on a change.
    void set_map(const std::string& map, const PartialsDb& db, double now_ms);
    // The banner at now_ms (null when hidden); faded copies are cached.
    const ro::RasterImage* image(const TextRenderer& text, double now_ms);
    void reset() { current_.clear(); }
    static constexpr int width = 500, height = 190;
    static constexpr float y = 90;

private:
    std::string current_, main_, sub_, background_;
    double shown_ms_ = -1;
    ro::RasterImage full_, faded_;
    int faded_step_ = -1;
    bool dirty_ = false;
};

// UI/Components/SlotMachine/SlotMachine.js: data/sprite/slotmachine.spr /
// .act on a 270 x 260 canvas (origin at 140, 165) in the middle of the
// screen (top = height / 2 - 130, left = width / 2 - 135). Action 0 loops at
// double speed while waiting for the click that sends CZ_TRYCAPTURE_MONSTER;
// the result plays action 1 for its frames + 7 (success) or + 3 (failure),
// then action 2 (success) or 3 (failure) once, and the machine is removed
// 500 ms later. Frame time = ACT delay x 25 ms (Loaders/Action.js).
class SlotMachine {
public:
    enum class Stage { hidden, waiting, spinning, result, closing };
    // Loads the sprite once; false when it is missing (the capture window
    // keeps its buttons then).
    bool load(const std::function<std::optional<std::vector<std::byte>>(const std::string&)>& read_file);
    void show(double now_ms);
    void set_result(bool success, double now_ms);
    void hide() { stage_ = Stage::hidden; }
    [[nodiscard]] Stage stage() const { return stage_; }
    [[nodiscard]] bool success() const { return success_; }
    // Advances the animation; true once the machine should be removed.
    bool update(double now_ms);
    // The current frame and where its canvas origin goes on screen.
    const ro::RasterImage* frame(double now_ms);
    [[nodiscard]] bool contains(float mx, float my, int screen_w, int screen_h) const;
    [[nodiscard]] static float left(int screen_w) { return float(screen_w / 2 - 135); }
    [[nodiscard]] static float top(int screen_h) { return float(screen_h / 2 - 130); }

private:
    [[nodiscard]] double delay(std::size_t action) const;
    [[nodiscard]] std::size_t frame_index(double now_ms) const;
    std::optional<ro::Sprite> sprite_;
    std::optional<ro::Animation> act_;
    bool tried_ = false;
    Stage stage_ = Stage::hidden;
    bool success_ = false;
    double start_ms_ = 0, close_ms_ = 0;
    std::map<std::pair<std::size_t, std::size_t>, ro::RasterImage> cache_;
    ro::RasterImage canvas_;
};
