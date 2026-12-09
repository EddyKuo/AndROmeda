#pragma once

#include "ui/ui_panel.hpp"
#include "ui/window_context.hpp"

#include <cstdint>
#include <optional>
#include <string>
#include <vector>

// The enchant window the server opens with ZC_UI_OPEN_V3 type 10 (rathena
// item_enchant(<id>)), after roBrowserLegacy
// src/UI/Components/Enchant/Enchant.js: the bag items the enchant group
// accepts (validateItem), the item's four slots, and the four actions the
// group offers (random, perfect, upgrade, reset) with their cost and rate
// from enchantlist.lub (shop_enchant_db.hpp). rathena answers one request
// per opening (ZC_RESPONSE_ENCHANT clears its state), so after the result
// the window only shows it. The look is this project's own.
class EnchantWindow {
public:
    enum Action { item = 1, mode, option, go, finish };
    enum Mode { random_mode, perfect_mode, upgrade_mode, reset_mode };
    ui::Panel panel;
    EnchantWindow() { panel.place = {false, 200, 90}; }
    void refresh(const WindowContext& ctx);
    void on_hot(const ui::Hot& hot, const WindowContext& ctx);
    bool offer(std::uint16_t index, const WindowContext& ctx); // bag double-click
    void close(const WindowContext& ctx);

private:
    [[nodiscard]] std::vector<std::uint16_t> eligible(const WindowContext& ctx) const;
    [[nodiscard]] int next_slot(const WindowContext& ctx) const;
    unsigned seen_ = ~0u, state_ = 0;
    std::uint64_t drawn_ = ~0ull;
    std::optional<std::uint16_t> index_;
    int mode_ = random_mode;
    int option_ = -1;
    int sent_slot_ = -1; // the slot the request changes (to show the result)
    bool waiting_ = false, done_ = false;
    std::string message_;
    ro::Rgba message_color_{};
};

// The enchant grade window (ZC_UI_OPEN type 8; rathena @enchantgradeui,
// enchantgradeui), after src/UI/Components/EnchantGrade/EnchantGrade.js: a
// bag double-click on a weapon or armour asks for its materials
// (CZ_GRADE_ENCHANT_SELECT_EQUIPMENT); pick one, optionally add blessings
// (catalysts), and start (CZ_GRADE_ENCHANT_REQUEST).
class EnchantGradeWindow {
public:
    enum Action { material = 1, bless_minus, bless_plus, start, take_out };
    ui::Panel panel;
    EnchantGradeWindow() { panel.place = {false, 240, 120}; }
    void refresh(const WindowContext& ctx);
    void on_hot(const ui::Hot& hot, const WindowContext& ctx);
    bool offer(std::uint16_t index, const WindowContext& ctx);
    void close(const WindowContext& ctx);

private:
    unsigned seen_ = ~0u, state_ = 0;
    std::uint64_t drawn_ = ~0ull;
    std::optional<std::uint16_t> index_;
    int material_ = -1, blessings_ = 0;
    bool waiting_ = false, was_open_ = false;
    std::string message_;
    ro::Rgba message_color_{};
};

// The item reform window (ZC_OPEN_REFORM_UI; rathena item_reform()), after
// src/UI/Components/ItemReform/ItemReform.js: the bag items one of the
// opener's ReformInfos accepts (checkReformCriteria), the result preview,
// the information lines and materials, then CZ_ITEM_REFORM.
class ItemReformWindow {
public:
    enum Action { pick = 1, go };
    ui::Panel panel;
    ItemReformWindow() { panel.place = {false, 220, 100}; }
    void refresh(const WindowContext& ctx);
    void on_hot(const ui::Hot& hot, const WindowContext& ctx);
    bool offer(std::uint16_t index, const WindowContext& ctx);
    void close(const WindowContext& ctx);

private:
    struct Choice {
        std::uint16_t index = 0;
        int reform = 0; // ReformInfo key
    };
    [[nodiscard]] std::vector<Choice> eligible(const WindowContext& ctx) const;
    unsigned seen_ = ~0u, state_ = 0;
    std::uint64_t drawn_ = ~0ull;
    std::optional<Choice> chosen_;
    bool waiting_ = false;
    std::string message_;
    ro::Rgba message_color_{};
};
