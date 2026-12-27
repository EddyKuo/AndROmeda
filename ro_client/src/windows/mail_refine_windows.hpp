#pragma once

#include "windows/mail_window.hpp"
#include "windows/refine_window.hpp"
#include "ui/window_context.hpp"

#include <SDL3/SDL_keycode.h>

#include <array>
#include <cstdint>
#include <functional>
#include <optional>
#include <string>
#include <vector>

// The RODEX mail windows and the refine UI, kept apart from GameWindows so
// that class only forwards to this one (game_windows.cpp, lines marked
// "mail_refine"). These windows draw above the other GameWindows windows.
class MailRefineWindows {
public:
    // "/mail" (this client's own command; roBrowserLegacy opens the box from
    // the BasicInfo "mail" button and the RodexIcon, with no shortcut).
    bool command(const std::string& line);
    bool key(SDL_Keycode key, SDL_Keymod mod, const WindowContext& ctx);
    [[nodiscard]] bool typing() const { return box_.typing() || write_.typing(); }
    void text_input(const std::string& utf8);
    bool mouse_down(float x, float y, int clicks, const WindowContext& ctx, std::uint32_t now_s);
    void mouse_up();
    void mouse_move(float x, float y, int screen_w, int screen_h);
    // bugfix 3: the window width in logical pixels, every frame (render_windows.cpp).
    void set_screen_width(int screen_w) { screen_w_ = screen_w; }
    [[nodiscard]] bool contains(float x, float y) const;
    // The item of the top window under a point (attachments, the item to refine, materials).
    [[nodiscard]] std::optional<item_tooltip::Source> item_at(float x, float y) const;
    void draw(const WindowContext& ctx, std::uint32_t now_s,
              const std::function<void(const ro::RasterImage&, float, float)>& put);
    // A double-click on a bag item: attaches it to the mail being written or
    // puts it into the refine window. Returns true when one of them took it.
    bool bag_double_click(std::uint16_t index, const WindowContext& ctx);
    // ui-polish: a bag item dropped at (x, y): WriteRodex onDrop attaches it,
    // Refine onItemDrop puts it in. True when the point is on these windows.
    bool bag_drop(std::uint16_t index, float x, float y, const WindowContext& ctx);

    // --ui-test helpers (game_windows.cpp): window names "mail", "mailread",
    // "mailwrite", "refine", "mailicon".
    [[nodiscard]] bool knows(const std::string& name) const;
    [[nodiscard]] std::optional<std::array<float, 2>> centre_of(const std::string& name, int action, int arg) const;
    void open(const std::string& name);
    void enter();
    void backspace();
    // Double-clicks the first bag slot holding item_id on the next frame.
    void bag_item(std::uint32_t item_id) { bag_test_ = item_id; }

private:
    enum Id { box_id, read_id, write_id, refine_id, icon_id, count };
    ui::Panel& panel(int id);
    [[nodiscard]] const ui::Panel& panel(int id) const { return const_cast<MailRefineWindows*>(this)->panel(id); }
    void raise(int id);
    void toggle_box();
    void stop_typing();

    MailBoxWindow box_;
    MailReadWindow read_;
    MailWriteWindow write_;
    RefineWindow refine_;
    MailIcon icon_;
    std::vector<int> order_{icon_id, box_id, read_id, write_id, refine_id};
    std::array<bool, count> was_visible_{};
    MailRefineData* data_ = nullptr; // from the last draw (commands have no context)
    std::optional<WindowContext> last_ctx_;
    int screen_w_ = 1024;
    std::uint32_t bag_test_ = 0;
};
