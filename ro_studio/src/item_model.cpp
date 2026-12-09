#include "item_model.hpp"

#include <QBrush>
#include <QColor>

#include <algorithm>

const char* slot_label(ro::DollSlot slot) {
    switch (slot) {
    case ro::DollSlot::body: return "身體";
    case ro::DollSlot::head: return "頭";
    case ro::DollSlot::hat_top: return "上頭飾";
    case ro::DollSlot::hat_middle: return "中頭飾";
    case ro::DollSlot::hat_bottom: return "下頭飾";
    case ro::DollSlot::robe: return "披風";
    case ro::DollSlot::shield: return "盾";
    case ro::DollSlot::weapon: return "武器";
    case ro::DollSlot::weapon_effect: return "武器光效";
    case ro::DollSlot::weapon_trail: return "武器殘影";
    default: return "?";
    }
}

namespace {

constexpr ro::DollSlot hat_slots[]{ro::DollSlot::hat_top, ro::DollSlot::hat_middle, ro::DollSlot::hat_bottom};

} // namespace

void ItemTableModel::set_icon_loader(IconLoader loader) {
    beginResetModel();
    icon_loader_ = std::move(loader);
    icons_.clear();
    endResetModel();
}

void ItemTableModel::clear_icons() {
    icons_.clear();
    if (!rows_.empty()) {
        emit dataChanged(index(0, name_column), index(rowCount() - 1, name_column), {Qt::DecorationRole});
    }
}

void ItemTableModel::set_items(const ro::AppearanceDb& db) {
    beginResetModel();
    icons_.clear();
    rows_.clear();
    for (auto& [id, item] : db.items()) rows_.push_back({id, std::move(item), std::nullopt, 0, State::no_view});
    max_robe_ = db.highest_id(ro::DollSlot::robe);
    endResetModel();
}

void ItemTableModel::set_body(const ro::AppearanceDb& db, std::uint32_t body, ro::BodyVariant variant) {
    for (auto& row : rows_) {
        row.slot.reset();
        row.equip_id = 0;
        row.state = row.item.view_id == 0 ? State::no_view : State::no_sprite;
        const auto try_slot = [&](ro::DollSlot slot) {
            if (const auto id = db.equip_id(slot, row.id, variant, body)) {
                row.slot = slot;
                row.equip_id = *id;
                return true;
            }
            return false;
        };
        const auto drawn = ro::drawn_slot(row.item);
        if (!drawn) {
            // No server location. The three headgear slots share one sprite
            // table, so the ClassNum alone cannot tell them apart.
            if (row.item.view_id != 0) row.state = State::unknown_slot;
        } else {
            // Only the slot the item is drawn in; a top+middle hat is never
            // drawn as a middle one.
            try_slot(*drawn);
            // Inference: a garment ClassNum past the end of the robe table
            // that names a headgear sprite (twRO 420234 = 2412).
            const bool garment = std::ranges::find(row.item.equip_slots, ro::DollSlot::robe) != row.item.equip_slots.end();
            if (!row.slot && garment && row.item.view_id > max_robe_) {
                for (const auto slot : hat_slots) {
                    if (try_slot(slot)) {
                        row.state = State::inferred;
                        break;
                    }
                }
            }
        }
        if (row.slot && row.state != State::inferred) row.state = State::drawable;
    }
    if (!rows_.empty()) emit dataChanged(index(0, 0), index(rowCount() - 1, column_count - 1));
}

int ItemTableModel::find(std::uint32_t item_id) const {
    const auto found = std::ranges::lower_bound(rows_, item_id, {}, &Row::id);
    return found != rows_.end() && found->id == item_id ? int(found - rows_.begin()) : -1;
}

int ItemTableModel::rowCount(const QModelIndex& parent) const { return parent.isValid() ? 0 : int(rows_.size()); }

int ItemTableModel::columnCount(const QModelIndex& parent) const { return parent.isValid() ? 0 : column_count; }

QVariant ItemTableModel::data(const QModelIndex& index, int role) const {
    if (!index.isValid()) return {};
    const auto& entry = rows_[std::size_t(index.row())];
    if (role == Qt::DisplayRole) {
        switch (index.column()) {
        case id_column: return entry.id;
        case name_column: return QString::fromStdString(entry.item.display_name);
        case view_column: return entry.item.view_id;
        case slot_column: {
            const auto drawn = ro::drawn_slot(entry.item);
            if (!drawn) return QString("（未標部位）");
            QStringList others;
            for (const auto slot : hat_slots) {
                if (slot != *drawn && ro::occupies(entry.item, slot)) others << slot_label(slot);
            }
            return others.isEmpty() ? QString(slot_label(*drawn))
                                    : QString("%1（同時佔%2）").arg(slot_label(*drawn), others.join("、"));
        }
        case state_column:
            switch (entry.state) {
            case State::drawable: return QString("%1 #%2").arg(slot_label(*entry.slot)).arg(entry.equip_id);
            case State::inferred:
                return QString("%1 #%2（推論）").arg(slot_label(*entry.slot)).arg(entry.equip_id);
            case State::no_sprite: return QString("此職業／性別沒有 sprite");
            case State::no_view: return QString("無外觀（ClassNum 0）");
            case State::unknown_slot: return QString("部位未知；雙擊選擇部位");
            }
        }
    }
    if (role == Qt::DecorationRole && index.column() == name_column) {
        if (!icon_loader_ || entry.item.resource_name.empty()) return {};
        auto found = icons_.find(entry.id);
        if (found == icons_.end()) found = icons_.insert(entry.id, icon_loader_(entry.item.resource_name));
        return found->isNull() ? QVariant() : QVariant(*found);
    }
    if (role == Qt::ForegroundRole && index.column() == state_column) {
        switch (entry.state) {
        case State::drawable: return QBrush(QColor(30, 130, 50));
        case State::inferred:
        case State::unknown_slot: return QBrush(QColor(180, 120, 0));
        default: return QBrush(QColor(150, 150, 150));
        }
    }
    if (role == Qt::ToolTipRole && index.column() == state_column && entry.state == State::inferred) {
        return QString("ClassNum 超出披風表，頭飾表有同編號 sprite；官方 client 實際畫法未驗證");
    }
    if (role == Qt::ToolTipRole && index.column() == state_column && entry.state == State::unknown_slot) {
        return QString("rathena 與 Hercules 的物品資料庫都沒有這件，無法判斷是上、中還是下頭飾");
    }
    if (role == Qt::ToolTipRole && index.column() == slot_column && entry.item.equip_slots.size() > 1) {
        return QString("佔多格的頭飾只畫在最高的一格，其他格空著（rathena pc.cpp）");
    }
    return {};
}

QVariant ItemTableModel::headerData(int section, Qt::Orientation orientation, int role) const {
    if (orientation != Qt::Horizontal || role != Qt::DisplayRole) return {};
    switch (section) {
    case id_column: return QString("物品 ID");
    case name_column: return QString("名稱");
    case view_column: return QString("ClassNum");
    case slot_column: return QString("部位（伺服器資料庫）");
    case state_column: return QString("目前角色可顯示");
    default: return {};
    }
}

void ItemFilterProxy::set_text(const QString& text) {
    text_ = text.trimmed();
    invalidateFilter();
}

void ItemFilterProxy::set_slot(int slot) {
    slot_ = slot;
    invalidateFilter();
}

void ItemFilterProxy::set_drawable_only(bool on) {
    drawable_only_ = on;
    invalidateFilter();
}

bool ItemFilterProxy::filterAcceptsRow(int source_row, const QModelIndex&) const {
    const auto* model = static_cast<const ItemTableModel*>(sourceModel());
    const auto& row = model->row(source_row);
    using State = ItemTableModel::State;
    if (drawable_only_ && row.state != State::drawable && row.state != State::inferred) return false;
    if (slot_ == -2 && !row.item.equip_slots.empty()) return false;
    if (slot_ >= 0 && ro::drawn_slot(row.item) != ro::DollSlot(slot_)) return false;
    if (text_.isEmpty()) return true;
    bool numeric = false;
    const auto number = text_.toUInt(&numeric);
    if (numeric && (row.id == number || row.item.view_id == number)) return true;
    return QString::fromStdString(row.item.display_name).contains(text_, Qt::CaseInsensitive) ||
           (numeric && QString::number(row.id).startsWith(text_));
}

bool ItemFilterProxy::lessThan(const QModelIndex& left, const QModelIndex& right) const {
    const auto a = left.data(), b = right.data();
    if (left.column() == ItemTableModel::id_column || left.column() == ItemTableModel::view_column) {
        return a.toUInt() < b.toUInt();
    }
    return QString::localeAwareCompare(a.toString(), b.toString()) < 0;
}
