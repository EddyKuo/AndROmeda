#pragma once

#include "ro/appearance.hpp"

#include <QAbstractTableModel>
#include <QHash>
#include <QPixmap>
#include <QSortFilterProxyModel>

#include <functional>
#include <optional>
#include <vector>

// Every item of the appearance table, with where it would be drawn on the
// current job and sex.
class ItemTableModel : public QAbstractTableModel {
public:
    enum Column { id_column, name_column, view_column, slot_column, state_column, column_count };
    // unknown_slot: has a ClassNum but no server database lists its
    // location, so which headgear slot it belongs to is unknown.
    enum class State { drawable, inferred, no_sprite, no_view, unknown_slot };

    struct Row {
        std::uint32_t id = 0;
        ro::ItemAppearance item;
        std::optional<ro::DollSlot> slot; // where it is drawn
        std::uint32_t equip_id = 0;       // Appearance ID for that slot
        State state = State::no_view;
    };

    using QAbstractTableModel::QAbstractTableModel;

    // Loads an item icon from its iteminfo resource name; a null pixmap when
    // there is none. Icons are loaded when first shown and cached.
    using IconLoader = std::function<QPixmap(const std::string& resource_name)>;
    void set_icon_loader(IconLoader loader);
    // Forgets loaded icons (also the empty ones cached for missing files),
    // e.g. after another GRF is mounted.
    void clear_icons();

    void set_items(const ro::AppearanceDb& db);
    // Recomputes slot and state for this body; keeps the rows.
    void set_body(const ro::AppearanceDb& db, std::uint32_t body, ro::BodyVariant variant);
    [[nodiscard]] const Row& row(int index) const { return rows_.at(std::size_t(index)); }
    [[nodiscard]] int find(std::uint32_t item_id) const;

    int rowCount(const QModelIndex& parent = {}) const override;
    int columnCount(const QModelIndex& parent = {}) const override;
    QVariant data(const QModelIndex& index, int role = Qt::DisplayRole) const override;
    QVariant headerData(int section, Qt::Orientation orientation, int role = Qt::DisplayRole) const override;

private:
    std::vector<Row> rows_;
    IconLoader icon_loader_;
    mutable QHash<std::uint32_t, QPixmap> icons_;
    std::uint32_t max_robe_ = 0;
};

// Text (ID or part of the name), slot and "drawable only" filters.
class ItemFilterProxy : public QSortFilterProxyModel {
public:
    using QSortFilterProxyModel::QSortFilterProxyModel;
    void set_text(const QString& text);
    // -1: any; otherwise a ro::DollSlot value; -2: items without a slot.
    void set_slot(int slot);
    void set_drawable_only(bool on);

protected:
    bool filterAcceptsRow(int source_row, const QModelIndex& source_parent) const override;
    bool lessThan(const QModelIndex& left, const QModelIndex& right) const override;

private:
    QString text_;
    int slot_ = -1;
    bool drawable_only_ = false;
};

[[nodiscard]] const char* slot_label(ro::DollSlot slot);
