#pragma once

#include "ui/ui_panel.hpp"

#include <array>
#include <cstdint>
#include <functional>
#include <optional>
#include <string>

class MemorialData; // memorial_data.hpp

// memorial: the Memorial Dungeon window. It opens by itself when an instance
// is reserved (ZC_MEMORIALDUNGEON_SUBSCRIPTION_INFO) and when it is made
// (the first ZC_MEMORIALDUNGEON_INFO), as rustnarok-client events.rs:4582-4594
// InstanceCreate / InstanceStatus show_memorial. Later updates of the same
// instance (the standby place, the idle limit, ZC_MEMORIALDUNGEON_INFO again
// on every map load, rathena clif.cpp:20009 clif_instance_info) only redraw
// it when it is open: a closed window stays closed, so it no longer comes
// back over another window between two clicks. It
// shows the name, the standby position or the two countdowns, and a Destroy
// button ("副本關閉") that asks first, then sends CZ_MEMORIALDUNGEON_COMMAND 3
// (rustnarok-client src/ui/memorial.rs: Destroy only once the instance is
// made, only after the message box's yes). The look is this client's own
// (ui.hpp).
class MemorialWindow {
public:
    enum Action { destroy = 1, confirm_yes, confirm_no };
    ui::Panel panel;
    MemorialWindow() { panel.place = {false, 470, 150}; }

    // "/memorial" shows it again after its close box.
    bool command(const std::string& line, MemorialData* data, std::string& reply);
    [[nodiscard]] bool contains(float x, float y) const { return panel.contains(x, y); }
    bool mouse_down(float x, float y, MemorialData* data);
    // Esc: the Destroy question says no, else the window closes (rustnarok
    // game.rs close_esc Memorial / MemorialAsked); false when it is closed.
    bool escape();
    void mouse_up() { panel.place.dragging = false; }
    void mouse_move(float x, float y, int screen_w, int screen_h) {
        panel.place.drag_to(x, y, panel.width(), panel.height(), screen_w, screen_h);
    }
    // now: Unix seconds (the deadlines are Unix times).
    void draw(const TextRenderer& text, MemorialData* data, std::uint64_t now,
              const std::function<void(const ro::RasterImage&, float, float)>& put);
    [[nodiscard]] bool asking() const { return asking_; }
    // Screen centre of a button (control state, tests).
    [[nodiscard]] std::optional<std::array<float, 2>> centre_of(int action) const {
        if (!panel.place.visible) return std::nullopt;
        return panel.centre_of(action);
    }

private:
    void on_hot(const ui::Hot& hot, MemorialData* data);
    void refresh(const TextRenderer& text, const MemorialData& data, std::uint64_t now);
    unsigned seen_ = ~0u;     // the data version last looked at
    std::string opened_for_;  // the instance (phase and name) it last opened by itself for
    unsigned drawn_ = ~0u;    // the data version last drawn
    std::uint64_t drawn_now_ = 0;
    bool drawn_asking_ = false;
    bool asking_ = false;     // the Destroy question is up
};
