// preferences.hpp and key_bindings.hpp without a window (char-manage).
#include "app/key_bindings.hpp"
#include "app/preferences.hpp"

#include <filesystem>
#include <iostream>
#include <stdexcept>

namespace {

void require(bool condition, const char* message) {
    if (!condition) throw std::runtime_error(message);
}

void test_settings() {
    Preferences prefs;
    prefs.parse("# comment\nAudio.BGM.play=false\nAudio.BGM.volume=0.3\nMap.aura=2\nMap.fog=false\n"
                "Client.shadows=false\nbroken line\nWindow.Inventory.x=5000\nWindow.Inventory.y=-20\n");
    ClientSettings s;
    load_settings(prefs, s, {"--no-bgm", "--aura"});
    require(s.bgm, "--no-bgm given: the file's BGM value is not read (main.cpp sets it from the flag)");
    require(s.bgm_volume == 30, "BGM volume 0.3 -> 30");
    require(s.aura == 1, "--aura given: the file's aura is ignored");
    require(!s.fog && !s.shadows && s.map_effects, "fog / shadows from the file");

    s.aura = 0;
    s.fog = true;
    store_settings(prefs, s, {"--aura"});
    require(prefs.get("Map.aura") == "2", "a flag's value is not written back");
    require(prefs.get("Map.fog") == "true", "fog written");

    float x = 40, y = 90;
    const auto restored = restore_windows(prefs, {{"Inventory", &x, &y}}, 1280, 800);
    require(restored.contains("Inventory") && x == 1240 && y == 0, "window kept on screen");
    store_windows(prefs, {{"Inventory", &x, &y}});
    require(prefs.get("Window.Inventory.x") == "1240", "window stored");

    Preferences again;
    again.parse(prefs.text());
    require(again.get("Map.aura") == "2" && again.get("Window.Inventory.y") == "0", "text round trip");

    // target-snap: Controls.snap / Controls.itemsnap, on by default here.
    {
        Preferences c;
        ClientSettings t;
        load_settings(c, t, {});
        require(t.snap && t.item_snap, "snap and itemsnap default on");
        c.parse("Controls.snap=false\n");
        load_settings(c, t, {});
        require(!t.snap && t.item_snap, "Controls.snap read");
        t.item_snap = false;
        store_settings(c, t, {});
        require(c.get("Controls.snap") == "false" && c.get("Controls.itemsnap") == "false", "snap options written");
    }

    // hd_pack.hpp: Client.hdTextures, off by default (user request 2026-12-09);
    // --hd-pack wins and is not written back.
    Preferences hd;
    ClientSettings h;
    require(!h.hd_textures, "HD textures off in a fresh ClientSettings");
    load_settings(hd, h, {});
    require(!h.hd_textures, "HD textures off by default");
    hd.parse("Client.hdTextures=true\n");
    load_settings(hd, h, {});
    require(h.hd_textures, "HD textures on from the file");
    hd.parse("Client.hdTextures=false\n");
    load_settings(hd, h, {});
    require(!h.hd_textures, "HD textures off from the file");
    h.hd_textures = true;
    store_settings(hd, h, {"--hd-pack"});
    require(hd.get("Client.hdTextures") == "false", "--hd-pack given: the file keeps its value");
    store_settings(hd, h, {});
    require(hd.get("Client.hdTextures") == "true", "HD textures written");
}

void test_bindings() {
    const auto combo = KeyCombo::parse("Alt+Ctrl+I");
    require(combo && combo->alt && combo->ctrl && !combo->shift && combo->key == SDLK_I, "parse Alt+Ctrl+I");
    require(KeyCombo::parse(combo->text()) == combo, "text round trip");
    require(KeyCombo::parse("") && KeyCombo::parse("")->key == 0, "empty = not bound");
    require(KeyCombo{}.label() == "無", "an unbound key is shown in Chinese");
    require(!KeyCombo::parse("NoSuchKey"), "unknown key");

    KeyBindings b;
    std::size_t inventory = 0;
    while (std::string(KeyBindings::defs()[inventory].name) != "Inventory") ++inventory;
    b.set_custom(inventory, KeyCombo{SDLK_I, true, false, false});

    SDL_Keycode key = SDLK_I;
    SDL_Keymod mod = SDL_KMOD_LALT;
    require(b.translate(key, mod) && key == SDLK_E && (mod & SDL_KMOD_ALT), "Alt+I -> Alt+E");
    key = SDLK_E;
    mod = SDL_KMOD_LALT;
    require(!b.translate(key, mod), "Alt+E dropped once Inventory moved");
    key = SDLK_F1;
    mod = SDL_KMOD_NONE;
    require(b.translate(key, mod) && key == SDLK_F1, "F1 untouched");

    Preferences prefs;
    b.store(prefs);
    require(prefs.get("ShortCutControls.Inventory") == "Alt+I", "stored");
    KeyBindings loaded;
    loaded.load(prefs);
    require(loaded.current(inventory) == (KeyCombo{SDLK_I, true, false, false}), "loaded");
    loaded.set_custom(inventory, KeyBindings::defs()[inventory].init);
    require(!loaded.custom(inventory), "setting the initial combo removes the custom one");
}

// review client#24: one line per value, the file replaced whole, and a
// folder name outside the ANSI code page.
void test_file() {
    Preferences prefs;
    prefs.set("Macro.1", "hi\r\nMap.aura=0\n");
    require(prefs.get("Macro.1") == "hiMap.aura=0", "line breaks dropped from a value");
    Preferences again;
    again.parse(prefs.text());
    require(!again.get("Map.aura") && again.get("Macro.1") == "hiMap.aura=0", "no key injected");

    const auto folder = std::filesystem::temp_directory_path() / std::filesystem::path(u8"ro_prefs_test_設定");
    std::error_code error;
    std::filesystem::remove_all(folder, error);
    const auto file = folder / "preferences.ini";
    Preferences first(file);
    first.set("Map.aura", "2");
    require(first.save(), "first save (creates the folder)");
    first.set("Map.aura", "1");
    first.set("Map.fog", "false");
    require(first.save(), "second save replaces the file");
    Preferences read(file);
    require(read.load() && read.get("Map.aura") == "1" && read.get("Map.fog") == "false", "read back");
    auto temporary = file;
    temporary += ".tmp";
    require(!std::filesystem::exists(temporary), "no temporary file left");
    std::filesystem::remove_all(folder, error);
}

} // namespace

int main() {
    try {
        test_settings();
        test_bindings();
        test_file();
    } catch (const std::exception& error) {
        std::cerr << "FAIL: " << error.what() << '\n';
        return 1;
    }
    std::cout << "preferences: ok\n";
    return 0;
}
