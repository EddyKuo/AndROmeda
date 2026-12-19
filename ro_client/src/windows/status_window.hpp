#pragma once

#include "render/text.hpp"
#include "ui/ui.hpp"

#include "ro/protocol.hpp"
#include "ro/texture.hpp"

#include <array>
#include <cstdint>
#include <map>
#include <optional>
#include <string>

// Everything the server tells the client about its own character: every
// parameter (rathena enum _sp) by ID, and the bonus part of STR..LUK from
// ZC_COUPLESTATUS. version changes whenever a value does.
struct CharacterSheet {
    std::string name;
    std::uint16_t job = 0;
    std::map<std::uint16_t, std::int64_t> params;
    std::map<std::uint16_t, std::int32_t> bonus;
    unsigned version = 0;

    [[nodiscard]] std::int64_t get(std::uint16_t id) const {
        const auto found = params.find(id);
        return found == params.end() ? 0 : found->second;
    }
    void set(std::uint16_t id, std::int64_t value);
    void set_bonus(std::uint16_t id, std::int32_t value);
    // ZC_STATUS (0x00bd) spread over the same parameter IDs.
    void apply(const ro::protocol::StatusSummary& summary);
};

// A job's name for display (this project's own Chinese wording), or "Job N".
[[nodiscard]] std::string job_name(std::uint16_t job);

// Basic information box: name, job, levels with experience bars, HP, SP,
// zeny and weight. Always shown while online.
class BasicInfo {
public:
    float x = 8, y = 8;
    // hotkeys: Alt+V (ShortCutControls.js BasicInfo EXTEND ->
    // BasicInfoCommon.js toggleMode) and a double click switch between the
    // full box and the reduced one (BasicInfoV5.html .small: name, levels and
    // job, HP and base experience, SP). Kept as BasicInfoV5.reduce.
    bool small = false;
    void toggle_mode() { small = !small; }
    [[nodiscard]] int width() const;
    [[nodiscard]] int height() const;
    const ro::RasterImage& image(const TextRenderer& text, const CharacterSheet& sheet);

private:
    ro::RasterImage image_;
    unsigned drawn_ = ~0u;
    bool drawn_small_ = false;
};

// Status window (Alt+A): STR..LUK with their bonus, the cost of the next
// point and a "+" button, the derived values, and unspent points.
class StatusWindow {
public:
    ui::Placement place{false, 8, 140};
    [[nodiscard]] int width() const;
    [[nodiscard]] int height() const;
    // The stat (sp_str..sp_luk) whose "+" button is at screen (mx, my), if
    // it is enabled.
    [[nodiscard]] std::optional<std::uint16_t> plus_at(float mx, float my, const CharacterSheet& sheet) const;
    [[nodiscard]] bool contains(float mx, float my) const;
    // Screen centre of a stat's "+" button (for tests).
    [[nodiscard]] std::array<float, 2> plus_centre(std::uint16_t id) const;
    const ro::RasterImage& image(const TextRenderer& text, const CharacterSheet& sheet);

private:
    ro::RasterImage image_;
    unsigned drawn_ = ~0u;
    int traits_h_ = 0; // mechanics: trait_panel.hpp under the stats (0: none)
};
