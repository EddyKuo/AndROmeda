#pragma once

#include "windows/companion_data.hpp"
#include "ui/ui_panel.hpp"
#include "ui/window_context.hpp"

#include <cstdint>
#include <optional>
#include <string>

// A skill or command of the homunculus / mercenary, or the pet capture,
// that waits for a click on a unit or the ground (roBrowserLegacy
// SkillTargetSelection.js; TYPE.PET for the capture).
struct CompanionAim {
    enum class Kind { skill, attack, move, capture } kind = Kind::skill;
    CompanionData::Who who = CompanionData::homun;
    std::uint16_t skill = 0;
    bool ground = false; // a cell, not a unit
    std::string name;
    std::uint32_t inf = 0; // target-snap: the skill's target flags (support skills snap to players)
};

// Homunculus / mercenary skills and commands, after roBrowserLegacy
// src/UI/Components/SkillListMH/SkillListMH.js (the SkillList window in its
// list-only mode): one row per skill with level, SP and range, a "+" while
// the homunculus has points and the server marks it upgradable, and a use
// button for skills that are not passive. Above the list: follow / standby
// (Alt+T, Ctrl+T in ShortCutControls.js) and attack / move orders. The look
// is this project's own.
class CompanionSkillWindow {
public:
    enum Action { plus = 1, use, follow, standby, attack, move, autofeed };
    ui::Panel panel;
    explicit CompanionSkillWindow(CompanionData::Who who) : who_(who) {
        panel.place = {false, who == CompanionData::homun ? 340.f : 620.f, 120};
    }
    [[nodiscard]] CompanionData::Who who() const { return who_; }

    void refresh(const WindowContext& ctx);
    // Returns an aim to start (skills that need a target, attack, move).
    std::optional<CompanionAim> on_hot(const ui::Hot& hot, const WindowContext& ctx);

private:
    CompanionData::Who who_;
    unsigned drawn_ = ~0u;
};

// Taming a monster: Pet.js onStartCapture puts the cursor in target mode,
// then roBrowserLegacy's SlotMachine sends CZ_TRYCAPTURE_MONSTER on "try"
// and shows the result. Here a small window does the same steps.
class CaptureWindow {
public:
    enum Action { try_capture = 1, cancel, done };
    ui::Panel panel;
    CaptureWindow() { panel.place = {false, 420, 220}; }
    void refresh(const WindowContext& ctx);
    void on_hot(const ui::Hot& hot, const WindowContext& ctx);

private:
    unsigned drawn_ = ~0u;
};

// Pet evolution, after roBrowserLegacy src/UI/Components/PetEvolution:
// the pet now and what it becomes, the materials with what the bag holds,
// and a button that sends CZ_PET_EVOLUTION when they are all there (msg 2574
// otherwise).
class PetEvolutionWindow {
public:
    enum Action { evolve = 1, cancel, next_target };
    ui::Panel panel;
    PetEvolutionWindow() { panel.place = {false, 340, 160}; }
    void refresh(const WindowContext& ctx);
    void on_hot(const ui::Hot& hot, const WindowContext& ctx);
    // The pet's egg from the pet table, if it can evolve.
    [[nodiscard]] static std::optional<std::uint32_t> base_egg(const WindowContext& ctx);

private:
    std::size_t target_ = 0; // which recipe, when a pet has several
    unsigned drawn_ = ~0u, state_ = 0;
};
