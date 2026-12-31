#pragma once

#include "ui/ui_panel.hpp"
#include "ui/window_context.hpp"
#include "windows/mob_drops.hpp"
#include "windows/world_info_db.hpp"

#include <cstdint>
#include <optional>
#include <string>
#include <vector>

// 掉落物 (/drops, the button and a right click on the world map): what the
// monsters of a map drop and how often, and the other way round, where an item
// or a monster is found, dungeons included
// (docs/3-features/33-ui/336-world-map-monsters.md section 7). The original
// client and roBrowserLegacy have no such window; the look and the rules are
// this project's own.
class DropWindow {
public:
    enum Action { search_field = 1, search, here, back, row, scroll_up, scroll_down, go, show_map };
    static constexpr int row_h = 26, shown_rows = 14;
    static constexpr int width = 460, height = ui::title_h + 62 + shown_rows * row_h + 44;
    ui::Panel panel;
    DropWindow() { panel.place = {false, 380, 70}; }

    // What a click asks of the other windows.
    struct Wish {
        std::string map;  // navigate there
        std::string name; // shown as the destination
        bool world_map = false;
    };
    void refresh(const WindowContext& ctx, const WorldInfoDb& db, const MobDropDb& drops, const std::string& hero_map);
    std::optional<Wish> on_hot(const ui::Hot& hot);
    void open_map(const std::string& map);
    void find(std::string text); // as typed into the search box
    [[nodiscard]] bool empty() const { return views_.empty(); }
    // The item looked at now, for the marks on the world map; 0 none.
    [[nodiscard]] std::uint32_t item() const;

    [[nodiscard]] bool typing() const { return typing_; }
    void type(const std::string& utf8);
    void backspace();
    void submit() { find(query_); }
    void stop_typing();
    void scroll(int rows);

private:
    struct View {
        enum class Kind { matches, map, item, monster } kind = Kind::matches;
        std::string text; // matches: what was typed; map: its name
        std::uint32_t id = 0;
        int first = 0; // the row at the top
        bool operator==(const View& o) const { return kind == o.kind && text == o.text && id == o.id; }
    };
    struct Row {
        enum class Kind { note, monster, drop, place, map } kind = Kind::note;
        std::string left, right;
        std::uint32_t id = 0; // monster or item
        std::string map;
        bool rare = false, bright = false;
    };
    void open(View view);
    void build(const WindowContext& ctx, const WorldInfoDb& db, const MobDropDb& drops, int hero_level);
    void map_rows(const WindowContext& ctx, const WorldInfoDb& db, const MobDropDb& drops, int hero_level, const std::string& map);
    void item_rows(const WorldInfoDb& db, const MobDropDb& drops, int hero_level, std::uint32_t item);
    void monster_rows(const WindowContext& ctx, const WorldInfoDb& db, const MobDropDb& drops, int hero_level, std::uint32_t mob);
    void match_rows(const WindowContext& ctx, const WorldInfoDb& db, const MobDropDb& drops, const std::string& text);
    void drop_rows(const WindowContext& ctx, const MobDropDb& drops, int hero_level, std::uint32_t mob, const std::string& map);

    std::vector<View> views_; // the last one is shown, 返回 takes it away
    std::vector<Row> rows_;
    std::string heading_, query_, hero_map_;
    bool typing_ = false;
    unsigned drawn_ = ~0u, state_ = 0;
    int drawn_level_ = -1;
};
