// skill-sweep: ClientApp's side of --skill-sweep (skill_sweep.hpp): the
// driver gets the session each frame, and its screenshots are half-size PNGs
// of the drawn frame (read back like ClientApp::take_screenshot, written by
// hotkeys::write_screenshot without the date stamp and logo).
#include "app/client_app.hpp"
#include "render/gl.hpp"
#include "ui/hotkeys.hpp"
#include "sweep/skill_sweep.hpp"

#include "render/math.hpp"

#include <algorithm>
#include <filesystem>
#include <fstream>
#include <iostream>

namespace client {

namespace {

// The frame as a half-size PNG; with a focus (frame buffer pixels, y down)
// also a full-size crop around it.
bool save_half_png(const std::string& path, int width, int height, std::optional<std::array<float, 2>> focus) {
    if (width < 2 || height < 2) return false;
    const auto w = std::size_t(width), h = std::size_t(height);
    std::vector<std::uint8_t> bottom_up(w * h * 4);
    glPixelStorei(GL_PACK_ALIGNMENT, 1);
    glReadPixels(0, 0, width, height, GL_RGBA, GL_UNSIGNED_BYTE, bottom_up.data());
    const std::size_t hw = w / 2, hh = h / 2;
    std::vector<std::uint8_t> half(hw * hh * 4);
    for (std::size_t y = 0; y < hh; ++y) {
        // Rows come bottom up; the PNG goes top down.
        const std::uint8_t* row0 = bottom_up.data() + (h - 1 - 2 * y) * w * 4;
        const std::uint8_t* row1 = bottom_up.data() + (h - 2 - 2 * y) * w * 4;
        for (std::size_t x = 0; x < hw; ++x) {
            for (std::size_t c = 0; c < 3; ++c) {
                const unsigned sum = row0[(2 * x) * 4 + c] + row0[(2 * x + 1) * 4 + c] + row1[(2 * x) * 4 + c] +
                                     row1[(2 * x + 1) * 4 + c];
                half[(y * hw + x) * 4 + c] = std::uint8_t(sum / 4);
            }
            half[(y * hw + x) * 4 + 3] = 255; // the frame buffer's alpha is not the picture's
        }
    }
    if (!hotkeys::write_screenshot(std::filesystem::path(reinterpret_cast<const char8_t*>(path.c_str())), std::move(half),
                                   int(hw), int(hh), {}, {})) {
        return false;
    }
    if (!focus) return true;
    // The crop: crop_size pixels square, full size, centred on the focus
    // (kept inside the frame), saved next to the shot as NAME_on.png.
    constexpr int crop_size = 400;
    const int cw = std::min(crop_size, width), ch = std::min(crop_size, height);
    const int left = std::clamp(int((*focus)[0]) - cw / 2, 0, width - cw);
    const int top = std::clamp(int((*focus)[1]) - ch / 2, 0, height - ch);
    std::vector<std::uint8_t> crop(std::size_t(cw) * std::size_t(ch) * 4);
    for (int y = 0; y < ch; ++y) {
        const std::uint8_t* row = bottom_up.data() + std::size_t(height - 1 - (top + y)) * w * 4;
        for (int x = 0; x < cw; ++x) {
            for (int c = 0; c < 3; ++c) crop[(std::size_t(y) * std::size_t(cw) + std::size_t(x)) * 4 + std::size_t(c)] = row[std::size_t(left + x) * 4 + std::size_t(c)];
            crop[(std::size_t(y) * std::size_t(cw) + std::size_t(x)) * 4 + 3] = 255;
        }
    }
    auto crop_path = path;
    if (const auto dot = crop_path.rfind(".png"); dot != std::string::npos) crop_path.insert(dot, "_on");
    return hotkeys::write_screenshot(std::filesystem::path(reinterpret_cast<const char8_t*>(crop_path.c_str())),
                                     std::move(crop), cw, ch, {}, {});
}

} // namespace

void ClientApp::run_skill_sweep(bool observe) {
    if (!online) return;
    if (options.skill_sweep.empty()) {
        // --sweep-partner: the idle ally of another client's sweep.
        if (observe) return;
        if (!sweep_partner) {
            const auto config = skill_sweep::partner_config(options.sweep_args);
            if (!config) return;
            sweep_partner = std::make_shared<skill_sweep::Partner>(*config);
        }
        skill_sweep::Frame frame{*online, hero, world, world.name, double(SDL_GetTicks()),
                                 [this](const std::string& line) { send_typed(line); }, {}};
        frame.chat = &sweep_chat; // party chat: "#stay_dead on" / "off"
        sweep_partner->step(frame);
        sweep_chat.clear();
        return;
    }
    if (!sweep) {
        sweep = std::make_shared<skill_sweep::Driver>(skill_sweep::make_config(options.skill_sweep, options.sweep_args));
        if (!sweep->ok()) {
            std::cerr << "skill-sweep: nothing to do\n";
            running = false;
            result = 1;
            return;
        }
        // control (docs/2-dev/21-client/215-mcp-checklist.md MCP-07): the sweep's events go to OUT/events.jsonl
        // (appended: earlier attempts stay), with one "sweep_row" per raw.tsv row.
        if (options.event_log.empty()) {
            const auto path = (std::filesystem::path(reinterpret_cast<const char8_t*>(sweep->out_dir().c_str())) / "events.jsonl").u8string();
            control_sink = control_log.set_sink(std::string(path.begin(), path.end()));
        }
        sweep->on_row = [this](const std::vector<std::string>& names, const std::vector<std::string>& values) {
            control::Json row;
            for (std::size_t i = 0; i < names.size() && i < values.size(); ++i) row.set(names[i], values[i]);
            control_event("sweep_row", std::move(row));
        };
        control_event("sweep_start", control::Json(control::Json::Object{{"plan", options.skill_sweep}, {"out", sweep->out_dir()}}));
    }
    skill_sweep::Frame frame{*online, hero, world, world.name, double(SDL_GetTicks()),
                             [this](const std::string& line) { send_typed(line); },
                             [this] {
                                 bool closed = false;
                                 // Item lists a skill opened (MC_IDENTIFY's identify list and the like):
                                 // rathena keeps menuskill_id set and drops every later skill request
                                 // until the list is answered (clif_parse_UseSkillToId), and a warp does
                                 // not clear it; cancel sends index -1 (clif_parse_ItemIdentify).
                                 if (online->window_data.pick_list.kind != ItemPick::Kind::none) {
                                     online->window_data.pick(std::nullopt);
                                     closed = true;
                                 }
                                 // Making lists (AC_MAKINGARROW, AM_PHARMACY, cooking, GC_POISONINGWEAPON,
                                 // ...): an unknown item ID is rathena's cancel (clif_parse_ProduceMix,
                                 // clif_parse_SelectArrow clear the menu), as the window's Cancel button.
                                 if (online->equip_misc.make.kind != MakeList::Kind::none) {
                                     online->equip_misc.answer_make(0xffffffffu);
                                     closed = true;
                                 }
                                 // SO_EL_ANALYSIS / GN_CHANGEMATERIAL material list: action 0 cancels
                                 // (clif_parse_ItemListWindowSelected "Canceled by player").
                                 if (online->shops_inv.materials_type) {
                                     online->shops_inv.send_materials(false, {});
                                     closed = true;
                                 }
                                 // MC_VENDING's setup window: close it, which cancels the setup
                                 // (ClientApp::update_online sends encode_vend_cancel).
                                 if (shop.place.visible && vend_role == 1) {
                                     shop.close();
                                     closed = true;
                                 }
                                 // The warp list / skill menus shown in the dialog window: choice 0xff
                                 // cancels (CoverageExtras::choose, Skill.js 'cancel').
                                 if (npc_window.place.visible && CoverageExtras::owns_dialog(npc_window.npc())) {
                                     online->dialog_choose(npc_window.npc(), 0xff);
                                     npc_window.reset();
                                     closed = true;
                                 }
                                 return closed;
                             }};
    // "#pick_list <item>" (skill_sweep.hpp Frame::pick_item): the making list
    // (GC_POISONINGWEAPON, GN_MIX_COOKING ...) or an item list
    // (ZC_ITEMIDENTIFY_LIST and the like) answered with that item.
    frame.pick_item = [this](std::uint32_t item) {
        auto& make = online->equip_misc.make;
        if (make.kind != MakeList::Kind::none && std::ranges::find(make.items, item) != make.items.end()) {
            online->equip_misc.answer_make(item);
            return true;
        }
        const auto& rows = online->window_data.pick_list.rows;
        if (online->window_data.pick_list.kind == ItemPick::Kind::none) return false;
        for (std::size_t i = 0; i < rows.size(); ++i) {
            std::uint32_t id = rows[i].item_id;
            if (!id) {
                const auto found = online->inventory().find(rows[i].index);
                if (found != online->inventory().end()) id = found->second.item_id;
            }
            if (id == item) {
                online->window_data.pick(i);
                return true;
            }
        }
        return false;
    };
    frame.screen_of = [this](std::uint32_t unit) -> std::optional<std::array<float, 2>> {
        const auto* body = online->unit_body(unit, hero);
        if (!body || !world.map) return std::nullopt;
        const float x = float(body->x), z = float(body->z);
        const float y = world.map->altitude.height_at(x, z).value_or(0);
        return to_screen(transform(camera.view, {x, y, z, 1}), pixel_w, pixel_h);
    };
    if (observe) {
        frame.chat = &sweep_chat;
        sweep->observe(frame);
        sweep_chat.clear();
        return;
    }
    const auto shoot = [this](const std::string& path, std::optional<std::array<float, 2>> focus) {
        const bool ok = save_half_png(path, pixel_w, pixel_h, focus);
        if (!ok) std::cerr << "skill-sweep: screenshot failed: " << path << '\n';
        return ok;
    };
    if (!sweep->step(frame, shoot)) running = false;
}

} // namespace client
