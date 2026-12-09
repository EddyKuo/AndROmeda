#pragma once

#include "ui/ui_panel.hpp"
#include "ui/window_context.hpp"

#include <cstdint>
#include <optional>
#include <string>
#include <utility>
#include <vector>

// Laphine synthesis (ZC_RANDOM_COMBINE_ITEM_UI_OPEN; rathena
// laphine_synthesis() from a box item), after roBrowserLegacy
// src/UI/Components/LaphineSys/LaphineSys.js: the bag items the box takes
// (SourceItems of lapineddukddakbox.lub; equipment within the refine range,
// one each; other items in stacks of the listed count), NeedCount of them
// submitted, then CZ_REQ_RANDOM_COMBINE_ITEM.
class LaphineSysWindow {
public:
    enum Action { offer_row = 1, submitted_row, make };
    ui::Panel panel;
    LaphineSysWindow() { panel.place = {false, 240, 110}; }
    void refresh(const WindowContext& ctx);
    void on_hot(const ui::Hot& hot, const WindowContext& ctx);
    bool offer(std::uint16_t index, const WindowContext& ctx);
    void close(const WindowContext& ctx);

private:
    struct Candidate {
        std::uint16_t index = 0, count = 0;
    };
    [[nodiscard]] std::vector<Candidate> candidates(const WindowContext& ctx) const;
    void submit(std::uint16_t index, const WindowContext& ctx);
    unsigned seen_ = ~0u, state_ = 0;
    std::uint64_t drawn_ = ~0ull;
    std::vector<Candidate> submitted_;
    bool waiting_ = false;
    std::string message_;
    ro::Rgba message_color_{};
};

// Laphine upgrade (ZC_RANDOM_UPGRADE_ITEM_UI_OPEN; rathena
// laphine_upgrade() from a box item), after
// src/UI/Components/LaphineUpg/LaphineUpg.js: one bag item from the box's
// TargetItems (lapineupgradebox.lub), then CZ_REQ_RANDOM_UPGRADE_ITEM.
class LaphineUpgWindow {
public:
    enum Action { pick = 1, make };
    ui::Panel panel;
    LaphineUpgWindow() { panel.place = {false, 260, 130}; }
    void refresh(const WindowContext& ctx);
    void on_hot(const ui::Hot& hot, const WindowContext& ctx);
    bool offer(std::uint16_t index, const WindowContext& ctx);
    void close(const WindowContext& ctx);

private:
    [[nodiscard]] std::vector<std::uint16_t> candidates(const WindowContext& ctx) const;
    unsigned seen_ = ~0u, state_ = 0;
    std::uint64_t drawn_ = ~0ull;
    std::optional<std::uint16_t> chosen_;
    bool waiting_ = false;
    std::string message_;
    ro::Rgba message_color_{};
};
