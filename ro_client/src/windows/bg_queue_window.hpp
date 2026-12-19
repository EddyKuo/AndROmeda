#pragma once

#include "ui/ui_panel.hpp"

#include "ro/texture.hpp"

#include <array>
#include <cstddef>
#include <cstdint>
#include <functional>
#include <map>
#include <optional>
#include <string>
#include <vector>

class BgQueueData; // bg_queue_data.hpp

// bg_queue: the battleground queue window ("/battleground", rustnarok-client
// src/game.rs Command::BattleQueue; the official client's battle button).
// Three faces, as rustnarok-client src/ui/battle_queue.rs and draw.rs:
// - the list (entryqueuelist.lub) with the picked one's details and an apply
//   button for each way it takes (alone / party / guild), each asking first
//   (MSI_BATTLEFIELD_DOYOU_*);
// - while queued, the battleground, the number waiting and a cancel button
//   that asks first (MSI_REQ_CANCEL_JOINTO_BATTLEFIELD);
// - when the round is ready, the "enter the battle?" question with the time
//   left (20 s), opened by itself.
// The frame and buttons are this client's own (ui.hpp). The pictures are the
// official ones from twRO's data.grf, folder
// data/texture/유저인터페이스/battle_field/ (rustnarok-client
// src/ui/battle_queue.rs:106-121 Assets::load): the battleground's
// MiniMapFile (bat_a01.bmp, bat_b01.bmp, bat_c01.bmp, 180x128) above its
// details and while queued (battle_queue.rs:241-263), no_battle.bmp
// (230x120) before one is picked. A missing file leaves the space empty.
class BgQueueWindow {
public:
    enum Action { row = 1, apply, cancel, yes, no, accept, decline };
    ui::Panel panel;
    BgQueueWindow() { panel.place = {false, 420, 130}; }

    // "/battleground" opens or closes it; while queued, opening asks for the
    // number waiting again (game.rs Command::BattleQueue).
    bool command(const std::string& line, BgQueueData* data, std::string& reply);
    [[nodiscard]] bool contains(float x, float y) const { return panel.contains(x, y); }
    bool mouse_down(float x, float y, BgQueueData* data);
    // Esc closes it like its close box (the lobby question: no), as
    // rustnarok-client game.rs:879-880 lists QueueAsked and BattleQueue for
    // Esc; false when it is closed, so Esc goes on to the other windows.
    bool escape(BgQueueData* data);
    void mouse_up() { panel.place.dragging = false; }
    void mouse_move(float x, float y, int screen_w, int screen_h) {
        panel.place.drag_to(x, y, panel.width(), panel.height(), screen_w, screen_h);
    }
    // read_file: a file from the GRFs (WindowContext::read_file); empty draws no pictures.
    using ReadFile = std::function<std::optional<std::vector<std::byte>>(const std::string&)>;
    static constexpr const char* picture_folder = "data/texture/유저인터페이스/battle_field/";
    void draw(const TextRenderer& text, BgQueueData* data, double now_ms,
              const std::function<void(const ro::RasterImage&, float, float)>& put, const ReadFile& read_file = {});

    // Control state and tests.
    [[nodiscard]] std::optional<std::array<float, 2>> centre_of(int action, int arg = -1) const {
        if (!panel.place.visible) return std::nullopt;
        return panel.centre_of(action, arg);
    }
    [[nodiscard]] std::optional<std::size_t> picked() const { return picked_; }
    // What the yes / no buttons answer: 0 none, else the apply kind, or -1 for cancel.
    [[nodiscard]] int asking() const { return asking_; }
    // The picture file drawn last ("" when none was found), for the control state and tests.
    [[nodiscard]] const std::string& picture_shown() const { return picture_shown_; }
    // The window's answers (also its buttons).
    void pick(std::size_t index) { picked_ = index; asking_ = 0; }
    void act(int action, int arg, BgQueueData* data);

private:
    void refresh(const TextRenderer& text, const BgQueueData& data, double now_ms, const ReadFile& read_file);
    // battle_field\<file>, decoded once (magenta is clear, as the other interface pictures).
    const ro::TextureImage* picture(const std::string& file, const ReadFile& read_file);
    std::map<std::string, ro::TextureImage> pictures_;
    std::string picture_shown_;
    std::optional<std::size_t> picked_;
    int asking_ = 0;
    unsigned seen_ = ~0u;
    // The lobby question opened the window by itself: when the question ends
    // (answered, expired, or ZC_ENTRY_QUEUE_INIT as the round starts) the
    // window goes again. rustnarok asks it in a message box of its own that
    // goes with the question (events.rs:2846-2858 QueueReady / QueueReset).
    bool opened_by_lobby_ = false;
    unsigned inits_seen_ = 0; // BgQueueData::inits last looked at: a new one closes the window
    std::string drawn_key_;
};
