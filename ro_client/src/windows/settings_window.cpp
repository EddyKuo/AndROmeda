#include "windows/settings_window.hpp"

#include "app/hd_pack.hpp"
#include "world/emotions.hpp"
#include "render/supersample_plan.hpp"
#include "ui/ui_scale.hpp"
#include "ui/window_chrome.hpp"

#include <algorithm>
#include <iterator>

using namespace ui;

void SettingsWindow::refresh(const TextRenderer& text, const ClientSettings& s) {
    if (drawn_ == s.version && panel.width()) return;
    drawn_ = s.version;
    constexpr int w = 300;
    // companion-menu: +2 rows (傭兵); window-alpha: +1; hd_pack: +1; hd-render: +1; weather-switch: +1;
    // target-snap: +3; glow-styles: +1, the rows 25 px apart (buttons are 20 px).
    constexpr int row = 25;
    const int h = title_h + 8 + 26 * row + 10;
    panel.begin(text, w, h, "設定", "Alt+O");
    int y = title_h + 8;
    const auto heading = [&](const std::string& value) {
        panel.label(text, pad, y + 3, value, gold);
        y += row;
    };
    const auto volume_row = [&](const std::string& name, bool on, int volume, Action toggle, Action down, Action up) {
        panel.label(text, pad + 8, y + 3, name, white);
        panel.button(text, 90, y, 44, 20, on ? "開" : "關", toggle, 0, true, on);
        panel.button(text, 144, y, 24, 20, "-", down, 0, volume > 0);
        bar(panel.canvas(), 172, y + 4, 80, 12, volume / 100.0, on ? exp_fill : slot_edge);
        panel.button(text, 256, y, 24, 20, "+", up, 0, volume < 100);
        y += row;
    };
    const auto switch_row = [&](const std::string& name, const std::string& value, bool on, Action action) {
        panel.label(text, pad + 8, y + 3, name, white);
        panel.button(text, 172, y, 108, 20, value, action, 0, true, on);
        y += row;
    };
    heading("音效（SoundOption）");
    volume_row("背景音樂", s.bgm, s.bgm_volume, bgm_toggle, bgm_down, bgm_up);
    volume_row("效果音", s.sound, s.sound_volume, sound_toggle, sound_down, sound_up);
    heading("畫面");
    static const char* aura_names[]{"關閉（/aura2）", "簡化（/aura）", "完整"};
    switch_row("99 級光環", aura_names[std::clamp(s.aura, 0, 2)], s.aura > 0, aura);
    switch_row("霧（/fog）", s.fog ? "開" : "關", s.fog, fog);
    switch_row("地面陰影", s.shadows ? "開" : "關", s.shadows, shadows);
    switch_row("地圖特效", s.map_effects ? "開" : "關", s.map_effects, map_effects);
    // weather-switch: Weather::set_enabled (render_effects.cpp).
    switch_row("天氣（雨、雪、櫻花等）", s.weather ? "開" : "關", s.weather, weather);
    // dpi-scale: automatic (Windows display scale) or 100% .. 200%.
    switch_row("介面縮放", ui_scale::label(s.ui_scale, ui_scale::current()), s.ui_scale != ui_scale::automatic,
               interface_scale);
    // window-alpha: 100% (opaque) .. 50%; text and icons stay opaque.
    switch_row("視窗不透明度", std::to_string(s.window_opacity) + "%", s.window_opacity < 100, window_alpha);
    // glow-styles: the neon outline (window_chrome.hpp): on/off, then the style.
    panel.label(text, pad + 8, y + 3, "視窗光框", white);
    panel.button(text, 120, y, 44, 20, s.window_glow ? "開" : "關", glow_toggle, 0, true, s.window_glow);
    panel.button(text, 172, y, 108, 20, window_chrome::style_name(s.glow_style), glow_style, 0, s.window_glow,
                 s.window_glow);
    y += row;
    // hd_pack.hpp: the shown map switches at once (MapRenderer::switch_hd_layer).
    // Greyed out without a pack (nothing in assets/hd, or none opened).
    if (hd_pack::packs().empty()) {
        panel.label(text, pad + 8, y + 3, "HD 材質", white);
        panel.button(text, 172, y, 108, 20, "沒有材質包", hd_textures, 0, false);
        y += row;
    } else {
        switch_row("HD 材質", s.hd_textures ? "開" : "關", s.hd_textures, hd_textures);
    }
    // hd-render: supersampling (supersample.hpp), off / 1.5x / 2x / 3x per axis.
    switch_row("超取樣（SSAA）", supersample::label(s.render_scale), s.render_scale > supersample::off, render_scale);
    // target-snap (world/target_snap.hpp): the same switches as /snap and
    // /itemsnap, saved as Controls.snap / Controls.itemsnap.
    heading("操作");
    switch_row("攻擊自動鎖定（/snap）", s.snap ? "開" : "關", s.snap, snap);
    switch_row("撿拾自動鎖定（/itemsnap）", s.item_snap ? "開" : "關", s.item_snap, item_snap);
    // skill-polish: the client-side homunculus AI (homun_ai.hpp, /homai).
    heading("生命體");
    static const char* homun_ai_names[]{"關閉", "協助主人", "協助＋主動"};
    switch_row("自動戰鬥（/homai）", homun_ai_names[std::clamp(s.homun_ai, 0, 2)], s.homun_ai > 0, homun_ai);
    // companion-menu: the mercenary's AI (verify-companions.md, /mercai, Ctrl+T).
    heading("傭兵");
    switch_row("自動戰鬥（/mercai）", homun_ai_names[std::clamp(s.merc_ai, 0, 2)], s.merc_ai > 0, merc_ai);
    // ui-polish: PartyHelper.js setting rows of WhisperBox.preferences.
    heading("密語視窗（WhisperBox）");
    switch_row("陌生人密語開視窗", s.open1to1_stranger ? "開" : "關", s.open1to1_stranger, whisper_stranger);
    switch_row("好友密語開視窗", s.open1to1_friend ? "開" : "關", s.open1to1_friend, whisper_friend);
    switch_row("新密語提示音", s.alarm1to1 ? "開" : "關", s.alarm1to1, whisper_alarm);
    // char-manage: the shortcut settings (shortcut_window.hpp; roBrowserLegacy
    // opens ShortCutOption from the Escape menu).
    panel.button(text, pad + 8, y, w - 2 * pad - 16, 20, "快捷鍵設定…", shortcuts);
}

void SettingsWindow::on_hot(const Hot& hot, ClientSettings& s) {
    switch (hot.action) {
    case bgm_toggle: s.bgm = !s.bgm; break;
    // SoundOption.html sliders run 0..100; ten steps here.
    case bgm_down: s.bgm_volume = std::max(0, s.bgm_volume - 10); break;
    case bgm_up: s.bgm_volume = std::min(100, s.bgm_volume + 10); break;
    case sound_toggle: s.sound = !s.sound; break;
    case sound_down: s.sound_volume = std::max(0, s.sound_volume - 10); break;
    case sound_up: s.sound_volume = std::min(100, s.sound_volume + 10); break;
    case aura: s.aura = (s.aura + 1) % 3; break;
    case fog: s.fog = !s.fog; break;
    case shadows: s.shadows = !s.shadows; break;
    case map_effects: s.map_effects = !s.map_effects; break;
    case weather: s.weather = !s.weather; break; // weather-switch
    case homun_ai: s.homun_ai = (std::clamp(s.homun_ai, 0, 2) + 1) % 3; break;
    case merc_ai: s.merc_ai = (std::clamp(s.merc_ai, 0, 2) + 1) % 3; break;
    case whisper_stranger: s.open1to1_stranger = !s.open1to1_stranger; break; // ui-polish
    case whisper_friend: s.open1to1_friend = !s.open1to1_friend; break;
    case whisper_alarm: s.alarm1to1 = !s.alarm1to1; break;
    case interface_scale: s.ui_scale = ui_scale::next(s.ui_scale); break; // dpi-scale
    case window_alpha: s.window_opacity = ui::next_opacity(s.window_opacity); break;
    case glow_toggle: s.window_glow = !s.window_glow; break; // glow-styles
    case glow_style: s.glow_style = (int(window_chrome::style_from(s.glow_style)) + 1) % window_chrome::style_count; break;
    case hd_textures: s.hd_textures = !s.hd_textures; break; // hd_pack.hpp
    case render_scale: s.render_scale = supersample::next(s.render_scale); break; // hd-render
    case snap: s.snap = !s.snap; break;           // target-snap
    case item_snap: s.item_snap = !s.item_snap; break;
    default: return;
    }
    ++s.version;
}

void EmotionMenu::refresh(const TextRenderer& text) {
    const bool icons = icon && icon(emotions[0].action) != nullptr;
    if (drawn_ && with_icons_ == icons && panel.width()) return;
    drawn_ = true;
    with_icons_ = icons;
    // Emoticons.js: 30 to a page (EMOTICONS_PER_PAGE), prev / next buttons.
    constexpr int columns = 10, per_page = 30, bw = 46, bh = 58;
    std::vector<const Emotion*> shown;
    for (const auto& e : emotions) {
        if (!e.commands[0].empty()) shown.push_back(&e);
    }
    const int pages = (int(shown.size()) + per_page - 1) / per_page;
    page_ = std::clamp(page_, 0, std::max(0, pages - 1));
    const int w = 2 * pad + columns * (bw + 4) - 4;
    const int rows = per_page / columns;
    panel.begin(text, w, title_h + 8 + rows * (bh + 4) + 30, "表情", "Alt+L");
    auto& out = panel.canvas();
    for (int i = 0; i < per_page && page_ * per_page + i < int(shown.size()); ++i) {
        const auto& e = *shown[std::size_t(page_ * per_page + i)];
        const int x = pad + (i % columns) * (bw + 4), y = title_h + 8 + (i / columns) * (bh + 4);
        fill(out, x, y, bw, bh, button_off);
        frame(out, x, y, bw, bh, slot_edge);
        if (const auto* image = icon ? icon(e.action) : nullptr) blit(out, *image, x + (bw - 40) / 2, y + 2);
        const auto label = text.render("/" + std::string(e.commands[0]), 11, white);
        text_at(out, label, x + bw / 2, y + bh - 2);
        panel.area(x, y, bw, bh, emote, e.type);
    }
    const int y = title_h + 8 + rows * (bh + 4);
    panel.button(text, pad, y, 30, 22, "<", page, -1, page_ > 0);
    panel.button(text, pad + 34, y, 30, 22, ">", page, 1, page_ + 1 < pages);
    panel.label(text, pad + 72, y + 4, std::to_string(page_ + 1) + " / " + std::to_string(std::max(1, pages)), dim, 12);
}

void EmotionMenu::on_hot(const Hot& hot) {
    if (hot.action != page) return;
    page_ += hot.arg;
    drawn_ = false;
}

namespace {
// Commands handled in main.cpp send_typed and game_windows.cpp, and the
// keyboard shortcuts of main.cpp and game_windows.cpp.
constexpr const char* help_lines[]{
    "【視窗快捷鍵】",
    "Alt+E 背包　Alt+A 能力值　Alt+S 技能　Alt+Q 裝備",
    "Alt+Z 隊伍　Alt+H 好友　Alt+G 公會　Alt+W 手推車",
    "Alt+U 任務　Alt+J 寵物　Alt+R 生命體　Ctrl+R 傭兵",
    "Alt+L 表情　Alt+O 設定　Alt+/ 指令說明　Ctrl+Tab 小地圖",
    "F1~F9 快捷列　Insert 坐下／站起　Enter 聊天",
    "",
    "【聊天】",
    "/w 名字 內容：密語　%內容：隊伍頻道　$內容：公會頻道",
    "/ho /! /? 等：表情（見 Alt+L）",
    "",
    "【隊伍・好友・交易】",
    "/organize 隊名：建立隊伍　/invite 名字：邀請　/leave：離隊",
    "/friend 名字：加好友　/unfriend 名字：刪好友",
    "/trade 名字：交易",
    "",
    "【公會】",
    "/guild 公會名：建立　/guildinvite 名字：邀請",
    "/gkick 名字：開除　/gleave：退出　/breakguild：解散",
    "/gnotice 標題|內容：公告　/emblem 檔案：上傳徽章",
    "/gpos 名字 職位　/gposname 編號 名稱　/gposright 編號 權限 稅率",
    "/gally 公會名　/genemy 公會名　/gunally 公會名",
    "",
    "【聊天室】",
    "/chatroom 標題：開聊天室　/roomlimit 人數　/roompass 密碼",
    "/roomkick 名字　/roomowner 名字　/roomleave",
    "",
    "【商店】",
    "/vend 店名　/buystore 店名　/closeshop　/search 物品",
    "",
    "【設定（同 Alt+O）】",
    "/bgm 背景音樂開關　/sound 效果音開關",
    "/aura 光環簡化切換　/aura2 光環開關　/fog 霧開關",
    "/snap 攻擊自動鎖定開關　/itemsnap 撿拾自動鎖定開關",
    "/smooth 人物平滑開關（同 Alt+F10）",
    "/element 魔物頭上的屬性圖示開關（同 Alt+F9）",
    "",
    "【視窗指令】",
    "/quest 任務　/pet 寵物　/homun 生命體　/merc 傭兵",
    "/emotion 表情　/option 設定　/help 這個說明",
    "@ 開頭的文字會送給伺服器（GM 指令）",
};
constexpr int visible_lines = 22, line_h = 17;
} // namespace

void CommandHelp::refresh(const TextRenderer& text) {
    if (drawn_ == scroll_ && panel.width()) return;
    drawn_ = scroll_;
    constexpr int w = 470;
    const int h = title_h + 8 + visible_lines * line_h + 8;
    panel.begin(text, w, h, "指令說明", "Alt+/");
    const int total = int(std::size(help_lines));
    for (int i = 0; i < visible_lines && scroll_ + i < total; ++i) {
        const std::string line = help_lines[scroll_ + i];
        panel.label(text, pad, title_h + 6 + i * line_h, line, line.starts_with("【") ? gold : white);
    }
    panel.button(text, w - pad - 22, title_h + 6, 20, 20, "▲", scroll_up, 0, scroll_ > 0);
    panel.button(text, w - pad - 22, h - 28, 20, 20, "▼", scroll_down, 0, scroll_ + visible_lines < total);
}

void CommandHelp::on_hot(const Hot& hot) {
    if (hot.action == scroll_up) scroll(3);
    if (hot.action == scroll_down) scroll(-3);
}

void CommandHelp::scroll(int rows) {
    scroll_ = std::clamp(scroll_ - rows, 0, std::max(0, int(std::size(help_lines)) - visible_lines));
}
