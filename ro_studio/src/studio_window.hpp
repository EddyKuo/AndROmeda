#pragma once

#include "ro/appearance.hpp"
#include "ro/grf.hpp"

#include <QHash>
#include <QMainWindow>
#include <QStringList>

#include <array>
#include <memory>
#include <optional>

class QCheckBox;
class QComboBox;
class QDial;
class QLabel;
class QLineEdit;
class QStandardItem;
class QStandardItemModel;
class QTableView;
class QTreeView;
class QPlainTextEdit;
class QPushButton;
class QSortFilterProxyModel;
class QSpinBox;
class QTabWidget;
class QTimer;
class SpriteCanvas;
class ItemTableModel;
class ItemFilterProxy;

class StudioWindow : public QMainWindow {
    Q_OBJECT
public:
    explicit StudioWindow(QWidget* parent = nullptr);

    // Sources are mounted in increasing priority (the last one wins).
    void mount(const QString& path);
    // Mounts several sources and rebuilds the path tree once.
    void mount_all(const QStringList& paths);
    void load_appearance(const QString& path);
    // Whether loaded paths are saved for the next start. Off for paths given
    // on the command line, so a scripted run does not replace them.
    void set_remember(bool on) { remember_ = on; }
    // Without command-line sources: reopen the GRFs and appearance table of the
    // last session, or else look for assets/twro/*.grf and
    // build/appearance_db.json beside the executable, its parent folders and
    // the working directory. Returns false when nothing was found.
    bool auto_load();

    // Presets for command-line use and screenshots.
    struct DollPreset {
        int job = 0, hair = 1, hair_palette = -1, body_palette = -1;
        int hat_top = 0, hat_middle = 0, hat_bottom = 0, weapon = 0, shield = 0, robe = 0;
        int action = 0, direction = 0, head_direction = 0;
        bool male = true;
    };
    void apply_preset(const DollPreset& preset);
    void select_preview(const QString& path);
    void show_tab(int index);
    void set_item_filter(const QString& text);
    // Equips an item on the paper doll; returns false if this job and sex
    // have no sprite for it. Items whose location is unknown need a slot.
    bool equip_item(std::uint32_t item_id, std::optional<ro::DollSlot> slot = std::nullopt);
    // Writes every frame of the current action as aligned PNGs; asks for the
    // folder when directory is empty. Returns the number of files written.
    int export_sequence(bool all_directions, QString directory = {});

private:
    QWidget* build_browser();
    QWidget* build_paperdoll();
    QWidget* build_items();
    void refresh_items();
    void refresh_jobs();
    void fill_pickers();
    void take_off(std::uint32_t item_id);
    // Recomputes the appearance IDs of the worn items for the current job and
    // sex; takes off what has no sprite there.
    void reapply_outfit();
    int write_sequence(bool all_directions, const QString& directory);
    [[nodiscard]] QSpinBox* slot_box(ro::DollSlot slot) const;
    [[nodiscard]] QComboBox* slot_picker(ro::DollSlot slot) const;

    void refresh_paths();
    void preview(const QString& path);
    void preview_action();
    void export_selected();
    void resolve_doll();
    void render_doll();
    void step_frame(int delta);
    [[nodiscard]] std::size_t body_frame_count() const;

    QTabWidget* tabs_ = nullptr;
    QStringList sources_;
    QString appearance_path_;
    ro::Vfs files_;
    std::optional<ro::AppearanceDb> appearance_;

    // Browser
    QLineEdit* filter_ = nullptr;
    QTreeView* tree_ = nullptr;
    QStandardItemModel* paths_ = nullptr;
    QTimer* filter_timer_ = nullptr;
    QStringList all_paths_;
    QHash<QString, QStandardItem*> path_items_;
    QSortFilterProxyModel* proxy_ = nullptr;
    SpriteCanvas* preview_canvas_ = nullptr;
    QPlainTextEdit* info_ = nullptr;
    QSpinBox* preview_index_ = nullptr;
    QString previewed_;
    std::optional<ro::AppearanceArt> preview_art_;

    // Paper doll
    QComboBox* variant_ = nullptr;
    QComboBox* job_list_ = nullptr;
    QSpinBox *job_ = nullptr, *hair_ = nullptr, *hair_palette_ = nullptr, *body_palette_ = nullptr;
    QSpinBox *hat_top_ = nullptr, *hat_middle_ = nullptr, *hat_bottom_ = nullptr;
    QSpinBox *weapon_ = nullptr, *shield_ = nullptr, *robe_ = nullptr, *action_ = nullptr;
    QSpinBox* camera_ = nullptr;
    QDial* direction_ = nullptr;
    QComboBox* head_direction_ = nullptr;
    QLabel* direction_label_ = nullptr;
    bool remember_ = true;
    [[nodiscard]] unsigned character_direction() const;
    QCheckBox* markers_ = nullptr;
    QPushButton* play_ = nullptr;
    QLabel *frame_label_ = nullptr, *skipped_ = nullptr;
    SpriteCanvas* doll_canvas_ = nullptr;
    QTimer* timer_ = nullptr;
    // Item pickers and the item taking up each equipment slot, in the order
    // hat_top, hat_middle, hat_bottom, weapon, shield, robe.
    std::array<QComboBox*, 6> pickers_{};
    std::array<std::optional<std::uint32_t>, 6> owners_{};
    std::optional<ro::ResolvedAppearance> doll_;
    std::size_t frame_ = 0;

    // Items
    ItemTableModel* items_ = nullptr;
    ItemFilterProxy* item_proxy_ = nullptr;
    QTableView* item_table_ = nullptr;
    QLineEdit* item_filter_ = nullptr;
    QComboBox* item_slot_ = nullptr;
    QCheckBox* item_drawable_ = nullptr;
    QLabel* item_summary_ = nullptr;
};
