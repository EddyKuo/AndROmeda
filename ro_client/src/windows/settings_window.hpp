#pragma once

#include "ui/ui_panel.hpp"

#include <functional>
#include <string>

// Client settings the main loop applies each frame. Defaults follow
// roBrowserLegacy src/Preferences/Audio.js (BGM and sound on, volume 0.5) and
// this client's command-line options.
struct ClientSettings {
    bool bgm = true;
    int bgm_volume = 50; // 0..100
    bool sound = true;
    int sound_volume = 50;
    int aura = 1; // 0 off, 1 EF_LEVEL99_3 only, 2 all three (main.cpp --aura)
    bool fog = true, shadows = true, map_effects = true;
    // homun_ai.hpp: 0 off (default), 1 assist the owner, 2 also attack nearby monsters.
    int homun_ai = 0;
    // verify-companions: the same AI for the mercenary (Ctrl+T, MercState).
    int merc_ai = 0;
    // ui-polish: WhisperBox.preferences (WhisperBox.js; all true by default).
    bool open1to1_stranger = true, open1to1_friend = true, alarm1to1 = true;
    // dpi-scale: interface scale, 0 automatic (the display's DPI) or a
    // percentage (ui_scale.hpp choices).
    int ui_scale = 0;
    // window-alpha: window background opacity, percent (ui::opacity_choices).
    int window_opacity = ui::default_opacity;
    // glow-styles: the neon outline round the windows, on/off and its style
    // (window_chrome::Style; 0 the original turning rainbow).
    bool window_glow = true;
    int glow_style = 0;
    // hd_pack.hpp: read the HD texture packs (the shown map switches at once).
    // Off by default: only when the user turns it on (user request 2026-12-09).
    bool hd_textures = false;
    // hd-render: supersampling, percent per axis (supersample_plan.hpp; 100 off).
    int render_scale = 100;
    // weather-switch: snow, rain, sakura, leaves, fireworks and clouds
    // (Weather::set_enabled); off keeps what the map asks for until it is on.
    bool weather = true;
    // target-snap (world/target_snap.hpp): /snap and /itemsnap,
    // Preferences.Controls snap / itemsnap; on by default here (user request
    // 2026-12-18; roBrowserLegacy Preferences/Controls.js has them off).
    bool snap = true, item_snap = true;
    // minimap-markers: NPC and warp marks on the minimap (the "NPC" button
    // left of it; roBrowserLegacy MiniMapCommon.js has a ".object" button
    // for its town-info icons, preference townInfoShow, on by default).
    bool minimap_npcs = true;
    unsigned version = 0; // bumped on every change
};

// Settings (Alt+O): sound after roBrowserLegacy src/UI/Components/SoundOption
// (BGM and effect volume sliders with an "on" box each), plus the graphics
// switches this client has (/aura, fog, shadows, map effects; GraphicsOption
// has others this client does not draw). The look is this project's own.
class SettingsWindow {
public:
    enum Action { bgm_toggle = 1, bgm_down, bgm_up, sound_toggle, sound_down, sound_up, aura, fog, shadows,
                  map_effects, shortcuts, homun_ai, merc_ai, whisper_stranger, whisper_friend, whisper_alarm, interface_scale,
                  window_alpha, hd_textures, render_scale, weather, snap, item_snap, glow_toggle, glow_style };
    ui::Panel panel;
    // 26 rows of 25 px (692 px) fit a 1280x720 window only from y 20 (sitturn check, 2026-12-18;
    // glow-styles: one row more, 1 px less per row, the same height).
    SettingsWindow() { panel.place = {false, 420, 20}; }

    void refresh(const TextRenderer& text, const ClientSettings& settings);
    void on_hot(const ui::Hot& hot, ClientSettings& settings);

private:
    unsigned drawn_ = ~0u;
};

// Emotion menu (Alt+L), after roBrowserLegacy src/UI/Components/Emoticons:
// every emotion with a chat command; a click sends CZ_REQ_EMOTION. Each
// button shows one frame of the emotion sprite (Emoticons.js refreshList,
// from icon; ui-equip-misc) above its command, 30 to a page with < > (EMOTICONS_PER_PAGE).
class EmotionMenu {
public:
    enum Action { emote = 1, page };
    ui::Panel panel;
    EmotionMenu() { panel.place = {false, 200, 200}; }
    // The picture of a sprite action (emotions.hpp Emotion::action), or null
    // while it is not loaded (the buttons then show only the command).
    std::function<const ro::TextureImage*(int action)> icon;
    void refresh(const TextRenderer& text);
    void on_hot(const ui::Hot& hot);

private:
    bool drawn_ = false, with_icons_ = false;
    int page_ = 0;
};

// Command list (/help, /h, /cmd, /commands; Alt+/): roBrowserLegacy
// src/Controls/ProcessCommand.js "commands" prints every command with its
// description. This window lists the commands and shortcuts this client
// handles.
class CommandHelp {
public:
    enum Action { scroll_up = 1, scroll_down };
    ui::Panel panel;
    CommandHelp() { panel.place = {false, 240, 80}; }
    void refresh(const TextRenderer& text);
    void on_hot(const ui::Hot& hot);
    void scroll(int rows);

private:
    int scroll_ = 0;
    int drawn_ = -1;
};
