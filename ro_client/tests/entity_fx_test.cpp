// entity-fx: unit packets of 421-client-coverage.md §8 item 4 (layouts at PACKETVER
// 20260219 from rathena src/map/packets.hpp / packets_struct.hpp / clif.cpp)
// and the ranking names (CZ_REQNAME_BYGID / ZC_ACK_REQNAME_BYGID2).
#include "effects/entity_fx.hpp"
#include "effects/rank_names.hpp"
#include "render/graphics_option.hpp"
#include "app/preferences.hpp"
#include "app/key_bindings.hpp"
#include "render/sprite_filter.hpp"

#include <cmath>
#include <optional>

#include <cstdio>
#include <cstring>
#include <string>
#include <vector>

namespace {
int failures = 0;
void check(bool ok, const char* what) {
    if (!ok) {
        std::fprintf(stderr, "FAIL: %s\n", what);
        ++failures;
    }
}

struct Packet {
    std::vector<std::uint8_t> b;
    explicit Packet(std::size_t size) : b(size, 0) {}
    Packet& u8(std::size_t at, std::uint8_t v) { b[at] = v; return *this; }
    Packet& u16(std::size_t at, std::uint16_t v) { b[at] = std::uint8_t(v); b[at + 1] = std::uint8_t(v >> 8); return *this; }
    Packet& u32(std::size_t at, std::uint32_t v) { u16(at, std::uint16_t(v)); return u16(at + 2, std::uint16_t(v >> 16)); }
    Packet& text(std::size_t at, const char* s) { std::memcpy(&b[at], s, std::strlen(s)); return *this; }
};
std::uint16_t r16(const std::vector<std::uint8_t>& b, std::size_t at) { return std::uint16_t(b[at] | b[at + 1] << 8); }
std::uint32_t r32(const std::vector<std::uint8_t>& b, std::size_t at) { return r16(b, at) | std::uint32_t(r16(b, at + 2)) << 16; }
} // namespace

int main() {
    using namespace entity_fx;
    EntityFx fx;
    // ZC_SHOWSCRIPT -> ZC_NOTIFY_CHAT with the same body.
    {
        Packet p(8 + 6);
        p.u16(0, zc_showscript).u16(2, 14).u32(4, 1234).text(8, "hello");
        check(fx.handle(p.b), "showscript handled");
        const auto out = fx.take_rewrites();
        check(out.size() == 1 && r16(out[0], 0) == 0x008d && r32(out[0], 4) == 1234 && out[0].size() == 14,
              "showscript -> ZC_NOTIFY_CHAT");
    }
    // ZC_SKILL_ENTRY2 (graffiti) -> ZC_SKILL_ENTRY5.
    {
        Packet p(97);
        p.u16(0, zc_skill_entry2).u32(2, 77).u32(6, 2000002).u16(10, 150).u16(12, 180).u8(14, 0xb0).u8(15, 1).u8(16, 1);
        p.text(17, "hi");
        check(fx.handle(p.b), "skill entry2 handled");
        const auto out = fx.take_rewrites();
        check(out.size() == 1 && r16(out[0], 0) == 0x09ca && r16(out[0], 2) == 23 && r32(out[0], 4) == 77 &&
                  r32(out[0], 8) == 2000002 && r16(out[0], 12) == 150 && r16(out[0], 14) == 180 &&
                  r32(out[0], 16) == 0xb0 && out[0][21] == 1,
              "skill entry2 -> ZC_SKILL_ENTRY5");
    }
    // ZC_SKILL_SCALE -> ZC_NOTIFY_GROUNDSKILL (SKID 2, AID 4, level 8, x 10, y 12, time 14).
    {
        Packet p(18);
        p.u16(0, zc_skill_scale).u32(2, 99).u16(6, 661).u16(8, 3).u16(10, 40).u16(12, 50).u32(14, 1500);
        fx.handle(p.b);
        const auto out = fx.take_rewrites();
        check(out.size() == 1 && r16(out[0], 0) == 0x0117 && r16(out[0], 2) == 661 && r32(out[0], 4) == 99 &&
                  r16(out[0], 8) == 3 && r16(out[0], 10) == 40 && r16(out[0], 12) == 50,
              "skill scale -> ground skill");
    }
    // ZC_HIGHJUMP -> ZC_STOPMOVE; ZC_NPCSPRITE_CHANGE -> ZC_SPRITE_CHANGE2 type 0.
    {
        Packet jump(10);
        jump.u16(0, zc_highjump).u32(2, 5).u16(6, 10).u16(8, 11);
        fx.handle(jump.b);
        Packet look(11);
        look.u16(0, zc_npcsprite_change).u32(2, 6).u8(6, 0).u32(7, 1002);
        fx.handle(look.b);
        const auto out = fx.take_rewrites();
        check(out.size() == 2 && r16(out[0], 0) == 0x0088 && r32(out[0], 2) == 5 && r16(out[0], 6) == 10 &&
                  r16(out[0], 8) == 11,
              "highjump -> stopmove");
        check(out.size() == 2 && r16(out[1], 0) == 0x01d7 && out[1].size() == 15 && r32(out[1], 2) == 6 &&
                  out[1][6] == 0 && r32(out[1], 7) == 1002,
              "npc sprite -> sprite change type 0");
    }
    // Blade stop, fast move, MVP, Millennium Shield.
    {
        fx.handle(Packet(14).u16(0, zc_bladestop).u32(2, 1).u32(6, 2).u32(10, 1).b);
        const auto stops = fx.take_blade_stops();
        check(stops.size() == 1 && stops[0].source == 1 && stops[0].target == 2 && stops[0].on, "bladestop");
        fx.handle(Packet(10).u16(0, zc_fastmove).u32(2, 3).u16(6, 7).u16(8, 8).b);
        const auto moves = fx.take_fast_moves();
        check(moves.size() == 1 && moves[0].id == 3 && moves[0].x == 7 && moves[0].y == 8, "fastmove");
        fx.handle(Packet(6).u16(0, zc_mvp).u32(2, 9).b);
        fx.handle(Packet(10).u16(0, zc_millenniumshield).u32(2, 9).u16(6, 2).u16(8, 1).b);
        fx.handle(Packet(10).u16(0, zc_millenniumshield).u32(2, 9).u16(6, 0).u16(8, 0).b);
        const auto effects = fx.take_effects();
        check(effects.size() == 2 && effects[0].id == "68" && effects[0].unit == 9 && effects[1].id == "749",
              "MVP and Millennium Shield effects (none when num is 0)");
    }
    // Sacrifice links: one endless EF_LINELINK a target; a new list ends the old ones.
    {
        Packet p(28);
        p.u16(0, zc_devotionlist).u32(2, 10).u32(6, 11).u32(10, 0).u32(14, 12).u16(26, 7);
        fx.handle(p.b);
        auto effects = fx.take_effects();
        check(effects.size() == 2 && effects[0].id == "232" && effects[0].unit == 10 && effects[0].other == 11 &&
                  effects[0].endless && effects[1].other == 12,
              "devotion links");
        const auto first = effects[0].token;
        check(EntityFx::owns_token(first) && fx.holds(10, first), "link token holds");
        Packet clear(28);
        clear.u16(0, zc_devotionlist).u32(2, 10);
        fx.handle(clear.b);
        check(fx.take_effects().empty() && !fx.holds(10, first), "empty list ends the links");
    }
    // Hat effects: STR rows from hat_effect_db.tsv; disabling ends the token.
    {
        check(fx.load_hats_text("hat\t12\tefst_Flutter_Butterfly/Flutter_Butterfly.str\t0\t-8\t0\t0\t0\n"
                                "hat\t94\t\t0\t0\t0\t0\t1292\n"),
              "hat table");
        Packet on(13);
        on.u16(0, zc_hat_effect).u16(2, 13).u32(4, 2000002).u8(8, 1).u16(9, 12).u16(11, 94);
        fx.handle(on.b);
        auto effects = fx.take_effects();
        check(effects.size() == 2 && effects[0].id == "hat:12" && effects[1].id == "1292" && effects[0].endless,
              "hat effects spawn");
        const auto* rows = fx.effect_rows("hat:12");
        check(rows && rows->size() == 1 && (*rows)[0].file == "efst_Flutter_Butterfly/Flutter_Butterfly" &&
                  (*rows)[0].texture_path == "efst_Flutter_Butterfly/" && (*rows)[0].y_offset == -8 && (*rows)[0].attached,
              "hat STR row");
        check(fx.holds(2000002, effects[0].token), "hat token holds");
        Packet off(11);
        off.u16(0, zc_hat_effect).u16(2, 11).u32(4, 2000002).u8(8, 0).u16(9, 12);
        fx.handle(off.b);
        const auto again = fx.take_effects();
        check(!fx.holds(2000002, effects[0].token) && again.size() == 1 && again[0].id == "1292",
              "removing a hat effect restarts the others");
        // review full R4: a hat ID read as negative (0xffff) or 0 is ignored, so
        // its token cannot overflow into the next generation / out of the range.
        EntityFx neg;
        check(neg.load_hats_text("hat\t-1\t\t0\t0\t0\t0\t1292\nhat\t0\t\t0\t0\t0\t0\t1293\n"), "hat table with -1 and 0");
        Packet bad(13);
        bad.u16(0, zc_hat_effect).u16(2, 13).u32(4, 2000003).u8(8, 1).u16(9, 0xffff).u16(11, 0);
        neg.handle(bad.b);
        check(neg.take_effects().empty(), "hat IDs <= 0 start nothing");
    }
    // Quest icons and minimap colours (Entity.js onEntityQuestNotifyEffect).
    {
        fx.handle(Packet(14).u16(0, zc_quest_notify_effect).u32(2, 50).u16(6, 100).u16(8, 120).u16(10, 0).u16(12, 2).b);
        const auto& marks = fx.quest_marks();
        check(marks.contains(50) && marks.at(50).action == 80 && marks.at(50).colour &&
                  (*marks.at(50).colour)[1] == 0xe1,
              "quest icon and green mark");
        fx.handle(Packet(14).u16(0, zc_quest_notify_effect).u32(2, 50).u16(6, 100).u16(8, 120).u16(10, 9999).u16(12, 0).b);
        check(!fx.quest_marks().contains(50), "QTYPE_NONE + 0 clears");
    }
    // Item skill, NPC names, boss mark, overweight percentage, cart off.
    {
        Packet p(39);
        p.u16(0, zc_autorun_skill).u16(2, 26).u32(4, 4).u16(8, 1).u16(10, 0).u16(12, 1).text(14, "AL_TELEPORT");
        fx.handle(p.b);
        const auto skill = fx.take_autorun();
        check(skill && skill->skill == 26 && skill->level == 1 && skill->type == 4 && skill->name == "AL_TELEPORT",
              "autorun skill");
        fx.handle(Packet(58).u16(0, zc_ack_reqnameall_npc).u32(2, 600).u32(6, 0).text(10, "Poring").b);
        const auto names = fx.take_names();
        check(names.size() == 1 && names[0].first == 600 && names[0].second == "Poring", "npc name");
        Packet boss(70);
        boss.u16(0, zc_boss_info).u8(2, 1).u32(3, 120).u32(7, 130);
        fx.observe(boss.b);
        check(fx.boss_mark() && fx.boss_mark()->first == 120 && fx.boss_mark()->second == 130, "boss mark");
        fx.observe(Packet(70).u16(0, zc_boss_info).u8(2, 0).b);
        check(!fx.boss_mark(), "boss not found clears");
        // minimap-markers: rathena clif_bossmapinfo fills x / y for
        // BOSS_INFO_ALIVE (1) and BOSS_INFO_ALIVE_WITHMSG (2, the first
        // answer after the Convex Mirror), and the name (51 bytes at 19) for
        // every type but BOSS_INFO_NOT; BOSS_INFO_DEAD (3) carries the hours
        // and minutes to the respawn.
        fx.observe(Packet(70).u16(0, zc_boss_info).u8(2, 2).u32(3, 33).u32(7, 44).text(19, "Baphomet").b);
        check(fx.boss_mark() && fx.boss_mark()->first == 33 && fx.boss_mark()->second == 44,
              "BOSS_INFO_ALIVE_WITHMSG marks the boss too");
        check(fx.boss_name() == "Baphomet", "boss name for the minimap tooltip");
        fx.observe(Packet(70).u16(0, zc_boss_info).u8(2, 3).u16(11, 1).u16(13, 5).text(19, "Baphomet").b);
        check(!fx.boss_mark(), "BOSS_INFO_DEAD removes the mark");
        fx.observe(Packet(6).u16(0, zc_overweight_percent).u32(2, 70).b);
        check(fx.overweight_percent() == 70, "overweight percent");
        const auto off = EntityFx::encode_cartoff();
        check(off.size() == 2 && r16(off, 0) == 0x012a, "CZ_REQ_CARTOFF");
        check(EntityFx::shows_off_button(true, 0) && EntityFx::shows_off_button(false, 0x20) &&
                  !EntityFx::shows_off_button(false, 0x2),
              "off button for cart / riding only");
        check(!fx.handle(Packet(6).u16(0, 0x0080).b), "other packets pass");
    }
    // Ranking names: requests for each char ID, printed when all are back.
    {
        RankNames ranks;
        Packet board(88);
        board.u16(0, rank_names::zc_ack_ranking2).u16(2, 0).u32(4, 150002).u32(8, 150003).u32(44, 30).u32(48, 20);
        check(ranks.handle(board.b, 0), "ranking consumed");
        const auto asked = ranks.take_outbox();
        check(asked.size() == 2 && asked[0].size() == 6 && r16(asked[0], 0) == 0x0369 && r32(asked[0], 2) == 150002,
              "CZ_REQNAME_BYGID per character");
        check(ranks.take_notices().empty(), "waits for the names");
        Packet name(32);
        name.u16(0, rank_names::zc_ack_reqname_bygid).u16(2, 3).u32(4, 150002).text(8, "Tester3");
        check(ranks.handle(name.b, 100), "our name answer consumed");
        check(ranks.take_notices().empty(), "still one name out");
        ranks.tick(5100);
        const auto lines = ranks.take_notices();
        check(lines.size() == 11 && lines[1].text.find("Tester3 : 30") != std::string::npos &&
                  lines[2].text.find("None : 20") != std::string::npos,
              "printed after the 5 s wait, missing name as None");
        Packet other(32);
        other.u16(0, rank_names::zc_ack_reqname_bygid).u16(2, 3).u32(4, 999).text(8, "Maker");
        check(!ranks.handle(other.b, 200) && ranks.names.find(999), "answers we did not ask for pass on (cached)");
    }
    // GraphicsOption values: /graphics commands, slider steps, preferences.
    {
        GraphicsOptions g;
        std::string reply;
        check(!g.any_post() && g.scene_scale() == 1.0f, "defaults draw straight to the screen");
        check(graphics_option::apply_command("/graphics fxaaEnabled on", g, reply) && g.fxaa && g.any_post(), "fxaa on");
        check(graphics_option::apply_command("/graphics quality 52", g, reply) && g.quality == 50, "quality in steps of 5");
        check(graphics_option::apply_command("/graphics performanceMode on", g, reply) && g.scene_scale() == 0.375f,
              "performance mode is 75 % of Details");
        check(graphics_option::apply_command("/graphics vibrance 5", g, reply) && g.vibrance_amount > 0.89f &&
                  g.vibrance_amount < 0.91f,
              "sliders clamp to GraphicsOption.html max");
        check(graphics_option::apply_command("/graphics occluderFade alpha", g, reply) && g.occluder == 2, "occluder alpha");
        check(!graphics_option::apply_command("/graphics nothing 1", g, reply), "unknown keys pass");
        // review full R2: a slider value that is not a number is refused (it threw before), NaN too.
        {
            GraphicsOptions bad;
            const float before = bad.bloom_intensity;
            const auto version = bad.version;
            bool threw = false, applied = true;
            try {
                applied = graphics_option::apply_command("/graphics bloomIntensity abc", bad, reply);
            } catch (...) {
                threw = true;
            }
            check(!threw && !applied && bad.bloom_intensity == before && bad.version == version,
                  "slider text that is not a number is refused");
            check(!graphics_option::apply_command("/graphics bloomIntensity nan", bad, reply) &&
                      bad.bloom_intensity == before,
                  "slider NaN is refused");
            check(graphics_option::apply_command("/graphics bloomIntensity 2", bad, reply) && bad.bloom_intensity > 1.99f &&
                      bad.bloom_intensity < 2.01f,
                  "slider numbers still apply");
            // review full R5: fpslimit only takes the window's values.
            check(!graphics_option::apply_command("/graphics fpslimit 7", bad, reply) && bad.fps_limit == -1,
                  "fpslimit outside the list is refused");
            check(graphics_option::apply_command("/graphics fpslimit 60", bad, reply) && bad.fps_limit == 60,
                  "fpslimit 60 applies");
        }
        Preferences prefs;
        graphics_option::store(prefs, g);
        GraphicsOptions back;
        graphics_option::load(prefs, back);
        check(back.fxaa && back.quality == 50 && back.performance && back.occluder == 2, "preferences round trip");
    }
    // Element icons over monsters: on by default, /element, saved, Alt+F9.
    {
        GraphicsOptions g;
        std::string reply;
        check(g.mob_elements, "element icons are on by default");
        check(graphics_option::apply_command("/element", g, reply) && !g.mob_elements && reply == "魔物屬性圖示：關", "/element toggles");
        check(graphics_option::apply_command("/element off", g, reply) && !g.mob_elements, "/element off stays off");
        Preferences prefs;
        graphics_option::store(prefs, g);
        GraphicsOptions back;
        graphics_option::load(prefs, back);
        check(!back.mob_elements, "the switch survives a restart");
        check(graphics_option::apply_command("/element on", g, reply) && g.mob_elements && reply == "魔物屬性圖示：開", "/element on");
        check(!graphics_option::apply_command("/element maybe", g, reply) && g.mob_elements, "other words pass");
        const auto matched = KeyBindings{}.match({SDLK_F9, true, false, false});
        check(matched && matched == KeyBindings::find("MobElements"), "Alt+F9");
    }
    // Remade 3D cities: on by default, /city, saved.
    {
        GraphicsOptions g;
        std::string reply;
        check(g.remade_city, "remade cities are on by default");
        check(graphics_option::apply_command("/city", g, reply) && !g.remade_city && reply == "3D 重製城市：關", "/city toggles");
        check(graphics_option::apply_command("/city off", g, reply) && !g.remade_city, "/city off stays off");
        Preferences prefs;
        graphics_option::store(prefs, g);
        GraphicsOptions back;
        graphics_option::load(prefs, back);
        check(!back.remade_city, "the city switch survives a restart");
        check(!graphics_option::apply_command("/city maybe", g, reply), "/city with another word passes");
    }
    // smooth58: the unit sprite smoothing switch (pixel_perfect off = smooth).
    {
        GraphicsOptions g;
        check(g.pixel_perfect, "sprites stay NEAREST by default (this client's classic look)");
        std::string reply;
        auto version = g.version;
        check(graphics_option::toggle_smooth_sprites(g, reply) && !g.pixel_perfect && g.version != version &&
                  reply == "人物平滑：開",
              "toggle turns smoothing on with a chat line");
        version = g.version;
        check(graphics_option::toggle_smooth_sprites(g, reply) && g.pixel_perfect && g.version != version &&
                  reply == "人物平滑：關",
              "toggle again turns it off");
        check(graphics_option::apply_command("/smooth", g, reply) && !g.pixel_perfect && reply == "人物平滑：開",
              "/smooth toggles");
        check(graphics_option::apply_command("/smooth off", g, reply) && g.pixel_perfect && reply == "人物平滑：關",
              "/smooth off");
        check(graphics_option::apply_command("/smooth on", g, reply) && !g.pixel_perfect, "/smooth on");
        check(!graphics_option::apply_command("/smoothx", g, reply) && !graphics_option::apply_command("/smooth maybe", g, reply),
              "other words pass");
        Preferences prefs;
        graphics_option::store(prefs, g);
        check(prefs.get("Graphics.pixelPerfectSprites") == std::optional<std::string>("false"),
              "saved under the same key as before");
        GraphicsOptions back;
        graphics_option::load(prefs, back);
        check(!back.pixel_perfect, "smoothing survives a restart");
        // The filter each draw picks (sprite_filter.hpp).
        const auto off = sprite_filter::choose(false, 2.0f);
        check(!off.linear && off.mip_levels == 0 && off.bleed_rings == 0, "off: NEAREST, no bleed");
        const auto big = sprite_filter::choose(true, 2.5f);
        check(big.linear && big.mip_levels == 0 && big.bleed_rings == 1, "on, enlarged: LINEAR + one ring");
        const auto half = sprite_filter::choose(true, 0.6f);
        check(half.linear && half.mip_levels == 1 && half.bleed_rings == 2, "on, zoomed out: one mip level");
        const auto tiny = sprite_filter::choose(true, 0.01f);
        check(tiny.mip_levels == sprite_filter::max_mip_levels && tiny.bleed_rings == 8, "mip levels capped");
        check(sprite_filter::choose(true, std::nanf("")).mip_levels == 0, "a NaN scale gets no mipmaps");
        // 1/7 world unit per texel (world.hpp sprite_scale), 15 degree fov,
        // 720 px high, the default camera distance 400 (camera_rig.hpp):
        // 0.98 px per texel, already a little smaller than the sprite.
        const float p11 = 1 / std::tan(7.5f * 3.14159265f / 180);
        const float ppt = sprite_filter::pixels_per_texel(5.0f / 35, p11, -400, 720);
        check(ppt > 0.95f && ppt < 1.0f, "pixels per texel from the projection");
        check(sprite_filter::pixels_per_texel(5.0f / 35, p11, -100, 1080) > 5.8f, "zoomed in (100) at 1080p: enlarged");
        sprite_filter::set_smooth(true);
        check(sprite_filter::smooth(), "frame switch on");
        sprite_filter::set_smooth(false);
        check(!sprite_filter::smooth(), "frame switch off");
        // The hotkey (key_bindings.cpp): Alt+F10, free in ShortCutControls.js.
        const auto index = KeyBindings::find("SmoothSprites");
        check(index.has_value(), "SmoothSprites hotkey listed");
        if (index) {
            const auto combo = KeyBindings{}.current(*index);
            check(combo.key == SDLK_F10 && combo.alt && !combo.ctrl && !combo.shift, "Alt+F10");
            KeyBindings bindings;
            const auto matched = bindings.match({SDLK_F10, true, false, false});
            check(matched == index, "Alt+F10 matches nothing else");
        }
    }
    if (failures) {
        std::fprintf(stderr, "%d failures\n", failures);
        return 1;
    }
    std::puts("entity_fx_test ok");
    return 0;
}
