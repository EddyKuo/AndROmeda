#pragma once

#include "render/text.hpp"
#include "ui/ui.hpp"

#include "ro/sprite_raster.hpp"

#include <array>
#include <cstdint>
#include <optional>
#include <string>

// The on-screen PIN keypad shown while the char server asks for a PIN
// (HC_SECOND_PASSWD_LOGIN, ro/pincode.hpp). Behaviour follows
// roBrowserLegacy/src/UI/Components/PincodeWindow/PincodeWindow.js:
// - the ten digit keys sit in ten fixed slots (1-9 in a 3x3 grid, 0 under
//   the 1, the reset key next to the 0: PincodeWindow.css .btn.num0..9 and
//   .numReset), and slot n shows digit keypad[n] where keypad is
//   generateKeypad(seed) (ro::protocol::pincode_keypad) for the server's seed
//   (setUserSeed / shuffleUsingKeypad);
// - a key adds its plain digit; the digits are scrambled for the wire later
//   (encryptPincode, done by ro::protocol::encode_pincode_*);
// - reset clears the active field and reshuffles the keys with the next LCG
//   step of the visual seed (advanceVisualSeed: seed = 0x881234 + seed *
//   0x3498), as does moving on to the next field.
// The look (colours, sizes, the dots) is this project's own.
class PincodePad {
public:
    // enter: one field (state 1 or 8). create: the new PIN, then the same
    // again to confirm (state 2, 4, 5).
    enum class Mode { enter, create };
    enum class Result { none, ok, cancel };

    static constexpr int width = 300, height = 378;
    static constexpr int pin_length = 4; // rathena PINCODE_LENGTH

    void open(Mode mode, std::uint32_t seed, std::string prompt);
    // review client#39: the typed PIN does not stay behind (pin() is read before close()).
    void close() {
        visible_ = false;
        fields_ = {};
    }
    [[nodiscard]] bool visible() const { return visible_; }
    [[nodiscard]] Mode mode() const { return mode_; }

    // Clicks and keys; (px, py) relative to the pad's top-left.
    Result click(int px, int py);
    // ui-finish: (px, py) is on a key or button (PincodeWindow.html
    // ui-button: the game cursor's CLICK).
    [[nodiscard]] bool on_button(int px, int py) const;
    Result confirm(); // Enter
    Result cancel() { return Result::cancel; }
    // The plain PIN once click()/confirm() returned ok.
    [[nodiscard]] const std::string& pin() const { return fields_[0]; }

    // Slot n (0-9) shows digit layout()[n].
    [[nodiscard]] const std::array<std::uint8_t, 10>& layout() const { return layout_; }
    [[nodiscard]] std::uint32_t visual_seed() const { return seed_; }
    [[nodiscard]] int active_field() const { return active_; }
    // Where a digit's key is now, and the other buttons (tests click these).
    [[nodiscard]] ui::Rect digit_rect(int digit) const;
    [[nodiscard]] static ui::Rect slot_rect(int slot);
    [[nodiscard]] static ui::Rect reset_rect();
    [[nodiscard]] static ui::Rect ok_rect();
    [[nodiscard]] static ui::Rect cancel_rect();

    // The pad image; hover (relative) lights the key under the mouse.
    [[nodiscard]] ro::RasterImage image(const TextRenderer& text, std::optional<ui::Rect> hover = std::nullopt) const;

private:
    void reshuffle(); // advanceVisualSeed

    bool visible_ = false;
    Mode mode_ = Mode::enter;
    std::uint32_t seed_ = 0;
    std::array<std::uint8_t, 10> layout_{};
    std::array<std::string, 2> fields_; // [0] PIN / new PIN, [1] confirmation
    int active_ = 0;
    std::string prompt_, message_;
};
