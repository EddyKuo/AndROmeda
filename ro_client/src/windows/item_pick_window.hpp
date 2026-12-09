#pragma once

#include "ui/ui_panel.hpp"
#include "ui/window_context.hpp"

#include <cstdint>
#include <optional>

// The server's "pick one item" dialogs: pet egg to hatch (ZC_PETEGG_LIST),
// item to identify (ZC_ITEMIDENTIFY_LIST), equipment for a card
// (ZC_ITEMCOMPOSITION_LIST), weapon to refine (ZC_NOTIFY_WEAPONITEMLIST) and
// item to repair (ZC_REPAIRITEMLIST). roBrowserLegacy shows them with
// src/UI/Components/ItemSelection and RefineWeaponSelection: a list, one row
// selected, OK sends it, cancel closes. The look is this project's own.
class ItemPickWindow {
public:
    enum Action { row = 1, ok, cancel };
    ui::Panel panel;

    // Opens itself while the server has a list open.
    void refresh(const WindowContext& ctx);
    void on_hot(const ui::Hot& hot, const WindowContext& ctx, int clicks);
    void cancel_pick(const WindowContext& ctx);
    [[nodiscard]] bool open() const { return panel.place.visible; }

private:
    std::optional<std::size_t> selected_;
    unsigned drawn_ = ~0u, state_ = 0, version_ = ~0u;
};
