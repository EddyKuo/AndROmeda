// cursor: the game cursor's action table, hot spot, frame timing and the
// Cursor.setType calls (docs/9-archive/94-client-features/cursor.md). No window needed.
#include "ui/game_cursor.hpp"

#include <cmath>
#include <iostream>

namespace {

int failures = 0;
void require(bool ok, const char* what) {
    if (!ok) {
        std::cerr << "FAIL: " << what << '\n';
        ++failures;
    }
}

using namespace game_cursor;

void action_table() {
    // CursorManager.js Cursor.ACTION.
    require(DEFAULT == 0 && TALK == 1 && CLICK == 2 && LOCK == 3 && ROTATE == 4 && ATTACK == 5 && WARP == 7 &&
                PICK == 9 && TARGET == 10 && NOWALK == 13,
            "Cursor.ACTION numbers");
    // ActionInformations rows.
    const auto same = [](Info a, Info b) {
        return a.draw_x == b.draw_x && a.draw_y == b.draw_y && a.start_x == b.start_x && a.start_y == b.start_y &&
               a.delay_mult == b.delay_mult;
    };
    require(same(info(DEFAULT), {1, 19, 0, 0, 2.0}), "DEFAULT row");
    require(same(info(TALK), {20, 40, 20, 20, 1.0}), "TALK row");
    require(same(info(WARP), {10, 32, 0, 0, 1.0}), "WARP row");
    require(same(info(ROTATE), {18, 26, 10, 0, 1.0}), "ROTATE row");
    require(same(info(PICK), {20, 40, 15, 15, 1.0}), "PICK row");
    require(same(info(TARGET), {20, 50, 20, 28, 0.5}), "TARGET row");
    require(same(info(NOWALK), {13, 25, 14, 6, 1.0}), "NOWALK row");
    // CLICK, LOCK, ATTACK (and the unnamed 6, 8, 11, 12) use DEFAULT's row.
    for (int type : {int(CLICK), int(LOCK), int(ATTACK), 6, 8, 11, 12}) {
        require(!has_info(type) && same(info(type), info(DEFAULT)), "fallback to the DEFAULT row");
    }
}

void hot_spot() {
    // RenderCanvas2D: (drawX + x) | 0, (drawY + y - 17.5) | 0.
    const auto a = layer_centre(DEFAULT, {11, 15});
    require(a[0] == 12 && a[1] == 16, "DEFAULT layer centre (11, 15) -> (12, 16)");
    const auto b = layer_centre(NOWALK, {11, -80});
    require(b[0] == 24 && b[1] == -72, "JS | 0 truncates towards zero (-72.5 -> -72)");
    const auto t = layer_centre(TARGET, {0, -26});
    require(t[0] == 20 && t[1] == 6, "TARGET second layer (0, -26) -> (20, 6)");
    // translate(-startX, -startY) from the mouse.
    const auto c = canvas_origin(TARGET, 100, 200);
    require(c[0] == 80 && c[1] == 172, "TARGET canvas corner");
    const auto d = canvas_origin(DEFAULT, 100, 200);
    require(d[0] == 100 && d[1] == 200, "DEFAULT hot spot is the canvas corner");
    // dpi-scale: the logical corner times the interface scale, rounded.
    const auto e = canvas_origin_pixels(NOWALK, 100, 200, 1.25f);
    require(e[0] == 108 && e[1] == 243, "NOWALK corner at 125 % ((86, 194) * 1.25 -> 107.5, 242.5)");
    const auto f = canvas_origin_pixels(TARGET, 100, 200, 1.5f);
    require(f[0] == 120 && f[1] == 258, "TARGET corner at 150 %");
}

void timing() {
    State s;
    s.set_type(DEFAULT, 0);
    // DEFAULT: ACT delay 50 ms (interval 2 * 25) times delayMult 2 = 100 ms, 11 frames, looping.
    require(s.frame(250, 11, 50) == 2, "DEFAULT frame at 250 ms");
    require(s.frame(1150, 11, 50) == 0, "DEFAULT loops after 11 frames");
    s.set_type(TALK, 1000, true);
    require(s.frame(1000 + 450, 9, 100) == 4, "TALK frame at 450 ms");
    require(s.frame(1000 + 5000, 9, 100) == 8, "norepeat stops on the last frame");
    s.set_type(TARGET, 0);
    require(s.frame(120, 20, 100) == 2, "TARGET delayMult 0.5: 50 ms frames");
    s.set_type(PICK, 0, true, 2);
    require(!s.playing() && s.frame(99999, 3, 100) == 2, "PICK held on frame 2");
    s.freeze = true;
    s.set_type(DEFAULT, 0);
    require(s.type() == PICK, "freeze ignores setType");
}

ro::Animation animation(std::size_t actions) {
    ro::Animation a;
    for (std::size_t i = 0; i < actions; ++i) {
        ro::Action action;
        ro::Frame frame;
        frame.layers.push_back({{0, 0}, 0, false, {255, 255, 255, 255}, 1, 1, 0, false});
        action.frames.assign(i + 1, frame);
        action.interval = 4;
        a.actions.push_back(action);
    }
    return a;
}

void frames() {
    ro::Sprite sprite;
    sprite.indexed.push_back({3, 3, std::vector<std::uint8_t>(9, 1)});
    sprite.palette[1] = {200, 10, 10, 255};
    Frames f;
    f.build(sprite, animation(14));
    require(f.actions() == 14 && f.frames(NOWALK) == 14, "all actions built");
    require(f.delay_ms(DEFAULT) == 100, "delay is the ACT interval * 25");
    const auto* image = f.image_at(DEFAULT, 0);
    require(image && image->image.width == 50 && image->image.height == 50, "50 x 50 canvas");
    // DEFAULT: centre (1, 19 - 17.5 = 1.5 -> 1); a 3 x 3 image covers 0..2.
    require(image && image->image.pixels[0][3] == 255 && image->image.pixels[2 * 50 + 2][0] == 200 &&
                image->image.pixels[3 * 50 + 3][3] == 0,
            "DEFAULT frame placed at drawX, drawY");
    require(image && image->origin_x == 0 && image->origin_y == 0, "DEFAULT origin");
    const auto* target = f.image_at(TARGET, 0);
    require(target && target->origin_x == 20 && target->origin_y == 28, "TARGET origin is (startX, startY)");
    // TARGET: centre (20, 50 - 17.5 = 32.5 -> 32): pixels 19..21, 31..33.
    require(target && target->image.pixels[31 * 50 + 19][3] == 255 && target->image.pixels[30 * 50 + 19][3] == 0,
            "TARGET frame placed at drawX, drawY");
    // A file with fewer actions: types beyond it show DEFAULT.
    Frames small;
    small.build(sprite, animation(6));
    State s;
    s.set_type(NOWALK, 0);
    require(small.image(s, 0) == small.image_at(DEFAULT, 0), "missing action falls back to DEFAULT");
}

void controller() {
    State s;
    Controller c;
    Scene scene;
    scene.map = "prontera";
    scene.ground = true;
    c.update(s, scene, 0);
    require(s.type() == DEFAULT, "walkable ground: DEFAULT");
    scene.ground = false;
    c.update(s, scene, 10);
    require(s.type() == NOWALK, "blocked cell: NOWALK");
    scene.ground = true;
    c.update(s, scene, 20);
    require(s.type() == DEFAULT, "back on walkable ground: DEFAULT");

    scene.over = Over::monster, scene.over_id = 7, scene.ground = false;
    c.update(s, scene, 30);
    require(s.type() == ATTACK, "monster: ATTACK (blocked cell does not turn it to NOWALK)");
    scene.over = Over::none, scene.over_id = 0, scene.ground = true;
    c.update(s, scene, 40);
    require(s.type() == DEFAULT, "off the monster: DEFAULT");

    scene.over = Over::npc, scene.over_id = 8;
    c.update(s, scene, 50);
    require(s.type() == TALK, "NPC: TALK");
    require(s.frame(50 + 99999, 9, 100) == 8, "TALK plays once");
    c.left_down(s, scene, 60);
    require(s.type() == DEFAULT, "clicking the NPC: DEFAULT");
    scene.over = Over::none, scene.over_id = 0;
    c.update(s, scene, 70);
    scene.over = Over::npc, scene.over_id = 8, scene.npc_dialog = true;
    c.update(s, scene, 80);
    require(s.type() == DEFAULT, "NPC while its dialog is open: no TALK");
    scene.npc_dialog = false;

    scene.over = Over::item, scene.over_id = 9;
    c.update(s, scene, 90);
    require(s.type() == PICK && !s.playing() && s.frame(9999, 3, 100) == 0, "item: PICK frame 0");
    c.left_down(s, scene, 100);
    require(s.type() == PICK && s.frame(9999, 3, 100) == 2, "clicking an item: PICK frame 2");

    scene.over = Over::warp, scene.over_id = 10;
    c.update(s, scene, 110);
    require(s.type() == WARP, "warp portal: WARP");

    scene.over = Over::player, scene.over_id = 11;
    c.update(s, scene, 120);
    require(s.type() == DEFAULT, "player: DEFAULT");
    scene.shift = true;
    c.update(s, scene, 130);
    require(s.type() == ATTACK, "player with Shift: ATTACK");
    scene.over_id = 12, scene.self = true;
    c.update(s, scene, 140);
    require(s.type() == DEFAULT, "the hero with Shift: DEFAULT");
    // clientfix D: canAttackEntity() true (a PvP map) without Shift: ATTACK.
    scene.shift = false, scene.self = false, scene.over_id = 13, scene.attackable = true;
    c.update(s, scene, 142);
    require(s.type() == ATTACK, "attackable player (PvP): ATTACK");
    scene.attackable = false; // the map flag went away while over the same player
    c.update(s, scene, 144);
    require(s.type() == DEFAULT, "same player, no longer attackable: DEFAULT");
    scene.shift = false, scene.self = false, scene.over = Over::none, scene.over_id = 0;
    c.update(s, scene, 150);

    scene.rotating = true;
    c.update(s, scene, 160);
    require(s.type() == ROTATE, "right drag: ROTATE");
    scene.rotating = false;
    c.update(s, scene, 170);
    require(s.type() == DEFAULT, "release: DEFAULT");

    scene.aiming = true;
    c.update(s, scene, 180);
    require(s.type() == TARGET && s.freeze, "skill target: TARGET, frozen");
    scene.over = Over::monster, scene.over_id = 7;
    c.update(s, scene, 190);
    require(s.type() == TARGET, "frozen over a monster");
    scene.aiming = false, scene.over = Over::none, scene.over_id = 0;
    c.update(s, scene, 200);
    require(s.type() == DEFAULT && !s.freeze, "target chosen: DEFAULT");

    // Windows: entering one sets DEFAULT; a button sets CLICK and restores.
    scene.ground = false;
    c.update(s, scene, 210);
    require(s.type() == NOWALK, "NOWALK before the window");
    scene.ui = true;
    c.update(s, scene, 220);
    require(s.type() == DEFAULT, "over a window: DEFAULT, no NOWALK");
    scene.ui_clickable = true;
    c.update(s, scene, 230);
    require(s.type() == CLICK && s.playing(), "over a button: CLICK");
    c.left_down(s, scene, 240);
    require(s.type() == CLICK && !s.playing() && s.frame(9999, 3, 100) == 1, "pressed: CLICK frame 1");
    c.left_up(s, scene, 250);
    require(s.type() == CLICK, "released on the button: still CLICK");
    scene.ui_clickable = false;
    c.update(s, scene, 260);
    require(s.type() == DEFAULT, "off the button: the saved type");
    scene.ui = false;
    c.update(s, scene, 270);
    require(s.type() == NOWALK, "back over a blocked cell: NOWALK");

    scene.map = "prt_fild08";
    scene.ground.reset();
    c.update(s, scene, 280);
    require(s.type() == DEFAULT, "new map: DEFAULT");
}

void probe_hits() {
    ro::RasterImage window;
    window.image.width = window.image.height = 20;
    window.image.pixels.assign(400, ro::Rgba{10, 10, 10, 255});
    window.image.pixels[0] = {0, 0, 0, 0};
    probe::begin(15, 15);
    probe::note(window, 10, 10);
    auto hit = probe::end();
    require(hit.ui && !hit.clickable, "mouse over a window");
    probe::begin(10, 10);
    probe::note(window, 10, 10);
    require(!probe::end().ui, "a transparent pixel is not the window");
    probe::begin(40, 40);
    probe::note(window, 10, 10, true);
    require(!probe::end().ui, "outside");
    probe::begin(15, 15);
    probe::note(window, 10, 10, true);
    hit = probe::end();
    require(hit.ui && hit.clickable, "over a button");
    probe::note(window, 10, 10);
    probe::begin(0, 0);
    require(!probe::end().ui, "nothing is collected between end and begin");
}

} // namespace

int main() {
    action_table();
    hot_spot();
    timing();
    frames();
    controller();
    probe_hits();
    if (failures) {
        std::cerr << failures << " failure(s)\n";
        return 1;
    }
    std::cout << "game cursor: all checks passed\n";
    return 0;
}
