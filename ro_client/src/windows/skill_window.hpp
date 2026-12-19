#pragma once

#include "render/text.hpp"
#include "ui/scroll_bar.hpp"
#include "ui/ui.hpp"

#include "ro/appearance.hpp"
#include "ro/protocol.hpp"
#include "ro/texture.hpp"

#include <array>
#include <cstdint>
#include <functional>
#include <map>
#include <optional>
#include <string>
#include <vector>

// Skill list window (Alt+S): one row per skill the server sent, with its
// icon, name, level, SP cost and a "+" while points can go into it, then
// (dimmed) the skills of the hero's tree pages the server has not listed yet,
// as roBrowserLegacy SkillListV2's mini list shows them (SkillListCommon.js
// prepareSkillTree: class "disabled", "Lv : 0"). The look is this project's own.
class SkillWindow {
public:
    struct Entry {
        ro::protocol::SkillEntry skill;
        const ro::SkillInfo* info = nullptr; // from the appearance table, if any
        const ro::TextureImage* icon = nullptr;
        // On a tree page but not in the server's list (not learnable yet):
        // shown dimmed, never used, dragged or raised.
        bool unlisted = false;
    };
    struct Pick {
        enum class Part { none, frame, row, plus, toggle, tab } part = Part::none;
        std::uint16_t skill = 0;
        int tab = 0;
    };
    // A page of the tree view: a job's skills by grid slot (seven wide).
    struct TreePage {
        std::string name;
        std::map<int, std::uint16_t> slots;
        // Icons of skills the server has not listed (drawn dimmed).
        std::map<std::uint16_t, const ro::TextureImage*> icons;
        // Client data (skillinfolist / skilldescript) of the page's skills, for
        // the rows and descriptions of the ones the server has not listed.
        std::map<std::uint16_t, const ro::SkillInfo*> infos;
        // The "other" page: learned skills that sit on no job's page.
        bool extra = false;
    };

    ui::Placement place{false, 260, 140};

    void set_entries(std::vector<Entry> entries);
    void set_points(std::int64_t points);
    // Tree view pages (skilltreeview.lub), oldest job first; the tree view
    // opens on the last page.
    void set_tree(std::vector<TreePage> pages);
    // Switch between the list and the tree view (no-op without pages).
    void toggle_view();
    void show_tab(int tab);
    [[nodiscard]] bool tree_view() const { return tree_ && !pages_.empty(); }
    [[nodiscard]] int shown_tab() const { return tab_; }
    // Screen centres of a tree tab and of the list/tree button (tests).
    [[nodiscard]] std::optional<std::array<float, 2>> tab_centre(int tab) const;
    [[nodiscard]] std::optional<std::array<float, 2>> toggle_centre() const;
    void scroll(int rows);
    // scrollbar-drag (ui/scroll_bar.hpp): the bar of the shown page (list
    // rows or tree grid rows) in window pixels, and a jump to a first row.
    [[nodiscard]] ui::ScrollBar scroll_bar() const;
    void scroll_to(int first_row);
    [[nodiscard]] int width() const;
    [[nodiscard]] int height() const;
    [[nodiscard]] Pick pick(float mx, float my) const;
    // A skill the server listed (nullptr for unlisted ones).
    [[nodiscard]] const Entry* entry(std::uint16_t skill) const;
    // Any skill the window shows: a listed one or an unlisted tree skill
    // (Entry::unlisted), for its name and description.
    [[nodiscard]] const Entry* shown(std::uint16_t skill) const;
    // The list view's rows: the listed skills, then the unlisted ones.
    [[nodiscard]] const std::vector<Entry>& rows() const { return rows_; }
    // Screen centre of a skill's row (or its "+"), when the row is in view.
    [[nodiscard]] std::optional<std::array<float, 2>> row_centre(std::uint16_t skill, bool plus) const;
    // The cooldown fan (cooldowns.hpp): how much of an ID's cooldown has
    // passed (0..1, nullopt: not cooling); the window draws itself again when
    // `key` changes (a fan moved a step).
    void set_cooldowns(std::function<std::optional<float>(std::uint32_t)> share, std::uint64_t key) {
        cooldown_ = std::move(share);
        if (key != cooldown_key_) {
            cooldown_key_ = key;
            dirty_ = true;
        }
    }
    // skill-tree lines: what each skill needs first (skill, level), for the
    // hero's job (ro::SkillInfo::needs_for); lines join them in the tree view.
    using Needs = std::map<std::uint16_t, std::vector<std::pair<std::uint16_t, int>>>;
    void set_needs(Needs needs) {
        needs_ = std::move(needs);
        dirty_ = true;
    }
    // The skill under the mouse in the tree view: its chain of prerequisites
    // shows pink, each with the level it needs (rustnarok-client ui/skills.rs
    // draw: NEEDED_LINE, NEED_AT).
    void set_hover(std::optional<std::uint16_t> skill) {
        if (skill != hover_) {
            hover_ = skill;
            dirty_ = true;
        }
    }
    // Every skill `skill` needs, however far back, with the highest level asked.
    [[nodiscard]] std::map<std::uint16_t, int> chain(std::uint16_t skill) const;
    const ro::RasterImage& image(const TextRenderer& text);

    // The name to show for a skill: the client table's, else rathena's.
    [[nodiscard]] static std::string name_of(const Entry& entry);
    // Description lines with the ^RRGGBB colour codes removed.
    [[nodiscard]] static std::vector<std::string> description(const ro::SkillInfo& info);

private:
    [[nodiscard]] const Entry* entry_or_null(std::uint16_t skill) const;
    void rebuild_rows();
    std::vector<Entry> entries_;
    std::vector<Entry> rows_; // list view: entries_, then the unlisted tree skills
    std::vector<TreePage> pages_;
    bool tree_ = false;
    int tab_ = 0;
    std::int64_t points_ = 0;
    int first_row_ = 0;
    Needs needs_;
    std::optional<std::uint16_t> hover_;
    std::function<std::optional<float>(std::uint32_t)> cooldown_;
    std::uint64_t cooldown_key_ = 0;
    bool dirty_ = true;
    ro::RasterImage image_;
};
