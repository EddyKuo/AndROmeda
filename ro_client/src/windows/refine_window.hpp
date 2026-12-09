#pragma once

#include "ui/ui_panel.hpp"
#include "ui/window_context.hpp"

#include <cstdint>
#include <optional>
#include <string>

// The refine UI the server opens with ZC_OPEN_REFINING_UI (rathena
// @refineui, the script command refineui, NPCs that call it), after
// roBrowserLegacy src/UI/Components/Refine/Refine.js:
//   - a double-click on a weapon or armour in the bag puts it in
//     (CZ_REFINING_SELECT_ITEM); the server answers with its materials;
//   - pick a material (its chance and fee show), optionally Blacksmith's
//     Blessing, then refine (CZ_REQ_REFINING);
//   - after the result the same material can be used again ("hammer"
//     mode) or go back to the material list.
// The official window plays bitmap animations (refining_renewal/*.bmp);
// this client draws its own hammer bar with the same phase timing
// (ui-polish, ui_polish::refine_progress). The look is this project's own.
class RefineWindow {
public:
    enum Action { material = 1, blessing, do_refine, again, back, take_out };
    ui::Panel panel;
    RefineWindow() { panel.place = {false, 300, 200}; }

    void refresh(const WindowContext& ctx, std::uint32_t now_s);
    void on_hot(const ui::Hot& hot, const WindowContext& ctx, std::uint32_t now_s);
    // Bag double-click while open (InventoryCommon.js: weapons, armour and
    // shadow gear go to Refine.onRequestItemRefine).
    bool offer(const ro::protocol::InventoryItem& item, const WindowContext& ctx);
    void close(const WindowContext& ctx);

private:
    void show(int msg_id, const std::string& text, ro::Rgba color, std::uint32_t now_s, int seconds);
    void reset();
    [[nodiscard]] std::uint32_t bag_count(const WindowContext& ctx, std::uint32_t item_id) const;
    [[nodiscard]] const RefineMaterial* chosen(const WindowContext& ctx) const;

    std::optional<std::uint32_t> material_; // refine_item_mat
    bool use_blessing_ = false;             // refine_bsb
    int hammer_ = 0;                        // Refine.hammer: refines in a row on this item
    bool waiting_ = false;                  // request sent, no result yet (refine_ongoing)
    // ui-polish: onAnimateResult after ZC_ACK_REFINING (ui_polish::refine_progress).
    double anim_start_ms_ = -1;
    bool anim_success_ = false;
    std::string message_;
    ro::Rgba message_color_{};
    std::uint32_t message_until_ = 0; // 0 = stays
    std::uint64_t drawn_ = ~0ull;
    unsigned state_ = 0, seen_ = ~0u, lists_seen_ = 0;
    bool was_open_ = false;
};
