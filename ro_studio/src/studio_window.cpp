#include "studio_window.hpp"

#include "item_model.hpp"
#include "sprite_canvas.hpp"
#include "studio_logic.hpp"

#include "ro/data_files.hpp"
#include "ro/gat.hpp"
#include "ro/rsm.hpp"
#include "ro/sprite_raster.hpp"
#include "ro/texture.hpp"

#include <QAction>
#include <QCheckBox>
#include <QComboBox>
#include <QCompleter>
#include <QCursor>
#include <QDial>
#include <QDir>
#include <QFile>
#include <QFileDialog>
#include <QFileInfo>
#include <QFormLayout>
#include <QHeaderView>
#include <QHBoxLayout>
#include <QLabel>
#include <QLineEdit>
#include <QMenu>
#include <QMenuBar>
#include <QMessageBox>
#include <QPainter>
#include <QPlainTextEdit>
#include <QPushButton>
#include <QSettings>
#include <QSortFilterProxyModel>
#include <QSpinBox>
#include <QSplitter>
#include <QStatusBar>
#include <QStandardItemModel>
#include <QTabWidget>
#include <QTableView>
#include <QTimer>
#include <QTreeView>
#include <QVBoxLayout>

#include <algorithm>
#include <filesystem>
#include <sstream>

namespace {

std::string utf8(const QString& text) { return text.toUtf8().toStdString(); }

std::filesystem::path local_path(const QString& text) {
    return std::filesystem::path(reinterpret_cast<const char8_t*>(text.toUtf8().constData()));
}

QSpinBox* spin(int minimum, int maximum, int value, const QString& none = {}) {
    auto* box = new QSpinBox;
    box->setRange(minimum, maximum);
    box->setValue(value);
    if (!none.isEmpty()) box->setSpecialValueText(none);
    return box;
}

std::optional<std::uint32_t> optional_id(const QSpinBox* box) {
    return box->value() > 0 ? std::optional<std::uint32_t>(box->value()) : std::nullopt;
}

} // namespace

StudioWindow::StudioWindow(QWidget* parent) : QMainWindow(parent) {
    setWindowTitle("ro_studio");
    tabs_ = new QTabWidget;
    tabs_->addTab(build_browser(), "資源瀏覽");
    tabs_->addTab(build_paperdoll(), "紙娃娃");
    tabs_->addTab(build_items(), "物品列表");
    setCentralWidget(tabs_);

    auto* menu = menuBar()->addMenu("檔案");
    menu->addAction("掛載 GRF…", this, [this] {
        mount_all(QFileDialog::getOpenFileNames(this, "掛載 GRF", {}, "GRF (*.grf *.gpf)"));
    });
    menu->addAction("掛載資料夾…", this, [this] {
        const auto directory = QFileDialog::getExistingDirectory(this, "掛載資料夾");
        if (!directory.isEmpty()) mount(directory);
    });
    menu->addAction("載入外觀表（appearance_db.json）…", this, [this] {
        const auto file = QFileDialog::getOpenFileName(this, "外觀表", {}, "JSON (*.json)");
        if (!file.isEmpty()) load_appearance(file);
    });
    menu->addSeparator();
    menu->addAction("下次啟動不自動載入（清除記住的路徑）", this, [this] {
        QSettings settings;
        settings.remove("sources");
        settings.remove("appearance");
        sources_.clear();
        appearance_path_.clear();
        statusBar()->showMessage("已清除；下次啟動會重新搜尋 assets/twro 與 build/appearance_db.json");
    });
    menu->addSeparator();
    menu->addAction("結束", this, &QWidget::close);
    statusBar()->showMessage("用「檔案」選單或命令列參數掛載資源");
}

void StudioWindow::mount(const QString& path) { mount_all({path}); }

void StudioWindow::mount_all(const QStringList& paths) {
    bool mounted = false;
    for (const auto& path : paths) {
        try {
            if (QFileInfo(path).isDir()) {
                files_.mount_directory(local_path(path));
            } else {
                ro::GrfArchive archive(local_path(path));
                statusBar()->showMessage(QString("%1：版本 0x%2，略過 %3 筆，跳脫 %4 個檔名")
                                             .arg(path)
                                             .arg(archive.version(), 0, 16)
                                             .arg(archive.skipped_entries())
                                             .arg(archive.escaped_names()));
                files_.mount(std::move(archive));
            }
            mounted = true;
            const auto absolute = QFileInfo(path).absoluteFilePath();
            sources_.removeAll(absolute);
            sources_ << absolute;
        } catch (const std::exception& error) {
            QMessageBox::warning(this, "掛載失敗", QString("%1\n%2").arg(path, QString::fromUtf8(error.what())));
        }
    }
    if (!mounted) return;
    if (remember_) QSettings().setValue("sources", sources_);
    // One tree rebuild for the whole batch: it sorts about 250k paths.
    refresh_paths();
    // Icons and the doll were read from the old file set; an icon that was
    // missing is cached as an empty pixmap.
    if (items_) items_->clear_icons();
    if (appearance_) resolve_doll();
}

bool StudioWindow::auto_load() {
    QSettings settings;
    QStringList sources = settings.value("sources").toStringList();
    QString appearance = settings.value("appearance").toString();
    const auto exists = [](const QString& path) { return QFileInfo::exists(path); };
    if (!std::ranges::all_of(sources, exists)) sources.clear();
    if (!appearance.isEmpty() && !exists(appearance)) appearance.clear();

    // Search beside the executable (dist/), its parents (the repo root) and
    // the working directory.
    const auto places = ro::data::bases(QCoreApplication::applicationDirPath().toStdU16String());
    // Where the player says the game files are (ro_client.ini), then assets/twro of each base.
    QStringList folders;
    if (const auto told = ro::data::find_places(places); !told.grf.empty()) folders << QString::fromStdU16String(told.grf.u16string());
    for (const auto& base : places) folders << QString::fromStdU16String((base / "assets" / "twro").u16string());
    for (const auto& folder : folders) {
        if (sources.isEmpty()) {
            QDir assets(folder);
            auto grfs = assets.entryList({"*.grf", "*.gpf"}, QDir::Files, QDir::Name | QDir::IgnoreCase);
            if (!grfs.isEmpty()) {
                // The last mount wins: data0.grf first, data.grf (the full
                // client data) last, other archives such as event.grf in
                // between. The local copy has no DATA.INI to say otherwise.
                const auto rank = [](const QString& name) {
                    const auto lower = name.toLower();
                    return lower == "data0.grf" ? 0 : lower == "data.grf" ? 2 : 1;
                };
                std::ranges::stable_sort(grfs, {}, rank);
                for (const auto& name : grfs) sources << assets.absoluteFilePath(name);
            }
        }
    }
    if (appearance.isEmpty()) {
        const auto found = ro::data::find_table(places, "appearance_db.json");
        if (!found.empty()) appearance = QFileInfo(QString::fromStdU16String(found.u16string())).absoluteFilePath();
    }
    mount_all(sources);
    if (!appearance.isEmpty()) load_appearance(appearance);
    if (sources.isEmpty() && appearance.isEmpty()) {
        statusBar()->showMessage("找不到 assets/twro/*.grf 和 appearance_db.json，請用「檔案」選單掛載");
        return false;
    }
    if (appearance_) show_tab(1);
    statusBar()->showMessage(QString("已自動載入 %1 個資源檔%2")
                                 .arg(sources.size())
                                 .arg(appearance.isEmpty() ? QString("；找不到 appearance_db.json，紙娃娃無法使用")
                                                           : "與外觀表 " + appearance));
    return true;
}

void StudioWindow::load_appearance(const QString& path) {
    QFile file(path);
    if (!file.open(QIODevice::ReadOnly)) {
        QMessageBox::warning(this, "外觀表", "無法開啟 " + path);
        return;
    }
    try {
        const auto bytes = file.readAll();
        appearance_ = ro::AppearanceDb::from_json(std::string_view(bytes.constData(), std::size_t(bytes.size())));
        statusBar()->showMessage(QString("已載入外觀表 %1：%2 個職業、%3 件物品")
                                     .arg(path)
                                     .arg(appearance_->jobs().size())
                                     .arg(appearance_->items().size()));
        appearance_path_ = QFileInfo(path).absoluteFilePath();
        if (remember_) QSettings().setValue("appearance", appearance_path_);
        items_->set_items(*appearance_);
        for (auto* picker : pickers_) picker->clear();
        owners_ = {};
        fill_pickers();
        refresh_jobs();
        resolve_doll();
    } catch (const std::exception& error) {
        QMessageBox::warning(this, "外觀表", QString::fromUtf8(error.what()));
    }
}

QWidget* StudioWindow::build_browser() {
    auto* left = new QWidget;
    auto* left_layout = new QVBoxLayout(left);
    filter_ = new QLineEdit;
    filter_->setPlaceholderText("過濾路徑（韓文、英文皆可，例如 몸통 或 .rsm）");
    paths_ = new QStandardItemModel(this);
    proxy_ = new QSortFilterProxyModel(this);
    proxy_->setSourceModel(paths_);
    proxy_->setFilterCaseSensitivity(Qt::CaseInsensitive);
    proxy_->setFilterRole(Qt::UserRole);
    // A folder stays visible when any file below it matches.
    proxy_->setRecursiveFilteringEnabled(true);
    tree_ = new QTreeView;
    tree_->setModel(proxy_);
    tree_->setHeaderHidden(true);
    tree_->setUniformRowHeights(true);
    tree_->setEditTriggers(QAbstractItemView::NoEditTriggers);
    tree_->setContextMenuPolicy(Qt::CustomContextMenu);
    left_layout->addWidget(filter_);
    left_layout->addWidget(tree_);
    // Filtering 250k paths on every keystroke stalls the UI; wait for a pause.
    filter_timer_ = new QTimer(this);
    filter_timer_->setSingleShot(true);
    filter_timer_->setInterval(300);
    connect(filter_, &QLineEdit::textChanged, filter_timer_, qOverload<>(&QTimer::start));
    connect(filter_timer_, &QTimer::timeout, this, [this] {
        const auto text = filter_->text();
        proxy_->setFilterFixedString(text);
        if (text.isEmpty()) return;
        // Expanding every folder is only worth it for a short result.
        qsizetype matches = 0;
        for (const auto& path : all_paths_) {
            if (path.contains(text, Qt::CaseInsensitive) && ++matches > 3000) break;
        }
        if (matches <= 3000) tree_->expandAll();
    });
    connect(tree_->selectionModel(), &QItemSelectionModel::currentChanged, this, [this](const QModelIndex& index) {
        if (index.data(Qt::UserRole + 1).toBool()) preview(index.data(Qt::UserRole).toString());
    });
    connect(tree_, &QWidget::customContextMenuRequested, this, [this](const QPoint& at) {
        QMenu menu;
        menu.addAction("匯出原始檔…", this, &StudioWindow::export_selected);
        menu.exec(tree_->viewport()->mapToGlobal(at));
    });

    auto* right = new QWidget;
    auto* right_layout = new QVBoxLayout(right);
    preview_canvas_ = new SpriteCanvas;
    preview_index_ = spin(0, 0, 0);
    auto* index_row = new QHBoxLayout;
    index_row->addWidget(new QLabel("影像／動作編號"));
    index_row->addWidget(preview_index_);
    index_row->addStretch();
    info_ = new QPlainTextEdit;
    info_->setReadOnly(true);
    info_->setMaximumHeight(160);
    right_layout->addWidget(preview_canvas_, 1);
    right_layout->addLayout(index_row);
    right_layout->addWidget(info_);
    // preview_action catches its own exceptions: one escaping a Qt slot
    // ends the program (std::terminate).
    connect(preview_index_, &QSpinBox::valueChanged, this, [this] { preview_action(); });

    auto* splitter = new QSplitter;
    splitter->addWidget(left);
    splitter->addWidget(right);
    splitter->setStretchFactor(1, 1);
    return splitter;
}

void StudioWindow::refresh_paths() {
    all_paths_.clear();
    for (const auto& path : files_.paths()) all_paths_ << QString::fromStdString(path);
    all_paths_.sort(Qt::CaseInsensitive);
    paths_->clear();
    path_items_.clear();
    auto* root = paths_->invisibleRootItem();
    for (const auto& path : all_paths_) {
        auto* parent = root;
        qsizetype start = 0;
        for (;;) {
            const auto slash = path.indexOf('/', start);
            const auto prefix = slash < 0 ? path : path.left(slash);
            auto*& item = path_items_[prefix];
            if (!item) {
                item = new QStandardItem(path.mid(start, slash < 0 ? -1 : slash - start));
                item->setData(prefix, Qt::UserRole);
                item->setData(slash < 0, Qt::UserRole + 1);
                parent->appendRow(item);
            }
            if (slash < 0) break;
            parent = item;
            start = slash + 1;
        }
    }
}

void StudioWindow::preview(const QString& path) {
    previewed_ = path;
    preview_art_.reset();
    preview_canvas_->set_texture({});
    // A damaged GRF entry throws from read(); this runs from a Qt slot.
    std::optional<std::vector<std::byte>> bytes;
    try {
        bytes = files_.read(utf8(path));
    } catch (const std::exception& error) {
        info_->setPlainText("讀取失敗：" + path + "\n" + QString::fromUtf8(error.what()));
        return;
    }
    if (!bytes) {
        info_->setPlainText("讀取失敗：" + path);
        return;
    }
    std::ostringstream text;
    text << utf8(path) << "\n" << bytes->size() << " bytes\n";
    const auto lower = path.toLower();
    QSignalBlocker block(preview_index_);
    preview_index_->setRange(0, 0);
    try {
        if (lower.endsWith(".spr") || lower.endsWith(".act")) {
            const auto stem = utf8(path.left(path.size() - 4));
            const auto spr = files_.read(stem + ".spr");
            const auto act = files_.read(stem + ".act");
            if (!spr) throw std::runtime_error("找不到同名 SPR");
            ro::AppearanceArt art{ro::read_spr(*spr), {}};
            if (act) art.animation = ro::read_act(*act);
            text << "SPR：索引色 " << art.sprite.indexed.size() << " 張，全彩 " << art.sprite.true_color.size()
                 << " 張\n";
            if (act) text << "ACT：" << art.animation.actions.size() << " 個動作（索引 = 動作 × 8 + 方向）\n";
            // Without ACT: every image, true-colour ones after the indexed.
            const auto count = act ? art.animation.actions.size() : studio::sprite_image_count(art.sprite);
            preview_index_->setRange(0, int(std::max<std::size_t>(count, 1) - 1));
            preview_art_ = std::move(art);
            preview_action();
        } else if (lower.endsWith(".bmp") || lower.endsWith(".tga")) {
            const auto image = ro::read_map_texture(utf8(path), *bytes);
            text << image.width << " × " << image.height << "\n";
            preview_canvas_->set_texture(image);
        } else if (lower.endsWith(".pal")) {
            const auto palette = ro::read_pal(*bytes);
            ro::TextureImage image{16, 16, {}};
            for (const auto& color : palette) image.pixels.push_back({color[0], color[1], color[2], 255});
            preview_canvas_->set_texture(image);
        } else if (lower.endsWith(".gat")) {
            const ro::GatMap map(*bytes);
            ro::TextureImage image{map.width(), map.height(), {}};
            image.pixels.resize(std::size_t(map.width()) * map.height());
            for (std::uint32_t y = 0; y < map.height(); ++y) {
                for (std::uint32_t x = 0; x < map.width(); ++x) {
                    // Row 0 of GAT is the southern edge; draw north at the top.
                    auto& pixel = image.pixels[std::size_t(map.height() - 1 - y) * map.width() + x];
                    pixel = map.tile({x, y}).walkable() ? ro::Rgba{90, 170, 90, 255} : ro::Rgba{60, 60, 60, 255};
                }
            }
            text << map.width() << " × " << map.height() << " 格；綠色可走\n";
            preview_canvas_->set_texture(image);
        } else if (lower.endsWith(".rsm") || lower.endsWith(".rsm2")) {
            const auto model = ro::read_rsm(*bytes);
            text << "版本 " << model.version / 10 << "." << model.version % 10 << "，節點 " << model.nodes.size()
                 << "，貼圖 " << model.textures.size() << "，動畫長度 " << model.duration
                 << "，未解析 " << model.unparsed_bytes << " bytes\n";
            for (const auto& node : model.nodes) {
                text << "  " << ro::decode_legacy_path(node.name) << " ← "
                     << ro::decode_legacy_path(node.parent) << "：頂點 " << node.vertices.size() << "，面 "
                     << node.faces.size() << "\n";
            }
        }
    } catch (const std::exception& error) {
        text << "解析失敗：" << error.what() << "\n";
    }
    info_->setPlainText(QString::fromStdString(text.str()));
}

void StudioWindow::preview_action() {
    if (!preview_art_) return;
    const auto index = std::size_t(std::max(0, preview_index_->value()));
    const auto& art = *preview_art_;
    try {
        if (art.animation.actions.empty()) {
            if (const auto image = studio::sprite_image_at(art.sprite, index)) {
                preview_canvas_->set_texture(ro::sprite_texture(art.sprite, image->true_color, image->index));
            }
            return;
        }
        if (index >= art.animation.actions.size()) return;
        const auto& action = art.animation.actions[index];
        if (action.frames.empty()) return;
        // Show the first frame of the action; the paper doll tab animates.
        std::vector<ro::DrawCommand> commands;
        for (const auto& layer : action.frames.front().layers) {
            commands.push_back({0, layer, layer.position.x, layer.position.y});
        }
        preview_canvas_->set_image(ro::rasterize(commands, [&](std::uint32_t) { return &art.sprite; }));
    } catch (const std::exception& error) {
        preview_canvas_->set_texture({});
        info_->appendPlainText(QString("影像 %1 無法繪製：%2").arg(index).arg(QString::fromUtf8(error.what())));
    }
}

void StudioWindow::export_selected() {
    if (previewed_.isEmpty()) return;
    std::optional<std::vector<std::byte>> bytes;
    try {
        bytes = files_.read(utf8(previewed_));
    } catch (const std::exception& error) {
        QMessageBox::warning(this, "匯出", QString::fromUtf8(error.what()));
        return;
    }
    if (!bytes) return;
    const auto name = previewed_.section('/', -1);
    const auto target = QFileDialog::getSaveFileName(this, "匯出原始檔", name);
    if (target.isEmpty()) return;
    QFile file(target);
    if (!file.open(QIODevice::WriteOnly) ||
        file.write(reinterpret_cast<const char*>(bytes->data()), qint64(bytes->size())) != qint64(bytes->size())) {
        QMessageBox::warning(this, "匯出", "寫入失敗：" + target);
    }
}

QWidget* StudioWindow::build_paperdoll() {
    auto* controls = new QWidget;
    auto* form = new QFormLayout(controls);
    variant_ = new QComboBox;
    variant_->addItems({"女", "男"});
    variant_->setCurrentIndex(1);
    job_ = spin(0, 10000, 0);
    hair_ = spin(0, 2000, 1, "無");
    hair_palette_ = spin(-1, 999, -1, "預設");
    body_palette_ = spin(-1, 999, -1, "預設");
    hat_top_ = spin(0, 100000, 0, "無");
    hat_middle_ = spin(0, 100000, 0, "無");
    hat_bottom_ = spin(0, 100000, 0, "無");
    weapon_ = spin(0, 100000, 0, "無");
    shield_ = spin(0, 100000, 0, "無");
    robe_ = spin(0, 100000, 0, "無");
    action_ = spin(0, 255, 0);
    camera_ = spin(0, 7, 0);
    direction_ = new QDial;
    // With wrapping, QDial spreads minimum..maximum over the full circle, so
    // 0..7 would give 51.4 degree steps and point 7 next to 0. Use 0..8 (8
    // and 0 share the bottom) for 45 degree steps; value 8 is folded to 0.
    // The dial increases clockwise from the bottom, like RO directions seen
    // from above with north up: 0 south, 2 west, 4 north, 6 east.
    direction_->setRange(0, 8);
    direction_->setWrapping(true);
    direction_->setPageStep(1);
    direction_->setNotchesVisible(true);
    direction_->setMaximumSize(90, 90);
    head_direction_ = new QComboBox;
    head_direction_->addItems({"正面", "右轉", "左轉"});
    markers_ = new QCheckBox("顯示原點與脖子錨點");
    markers_->setChecked(true);
    form->addRow("性別", variant_);
    job_list_ = new QComboBox;
    job_list_->setMaxVisibleItems(30);
    job_list_->setSizeAdjustPolicy(QComboBox::AdjustToContents);
    form->addRow("職業", job_list_);
    form->addRow("職業 ID", job_);
    form->addRow("髮型", hair_);
    form->addRow("髮色調色盤", hair_palette_);
    form->addRow("衣服調色盤", body_palette_);
    // Equipment is chosen by item, from the items whose server location puts
    // them in that slot; the read-only box shows the resulting appearance ID.
    constexpr ro::DollSlot equip_slots[]{ro::DollSlot::hat_top, ro::DollSlot::hat_middle,
                                         ro::DollSlot::hat_bottom, ro::DollSlot::weapon,
                                         ro::DollSlot::shield, ro::DollSlot::robe};
    for (std::size_t i = 0; i < pickers_.size(); ++i) {
        const auto slot = equip_slots[i];
        auto* picker = new QComboBox;
        picker->setEditable(true);
        picker->setInsertPolicy(QComboBox::NoInsert);
        picker->setMaxVisibleItems(25);
        picker->setMinimumContentsLength(18);
        picker->setSizeAdjustPolicy(QComboBox::AdjustToMinimumContentsLengthWithIcon);
        picker->completer()->setFilterMode(Qt::MatchContains);
        picker->completer()->setCompletionMode(QCompleter::PopupCompletion);
        pickers_[i] = picker;
        auto* box = slot_box(slot);
        box->setReadOnly(true);
        box->setButtonSymbols(QAbstractSpinBox::NoButtons);
        box->setToolTip("外觀 ID（ClassNum 換算後的值），由左邊選的物品決定");
        box->setMaximumWidth(70);
        auto* row = new QHBoxLayout;
        row->addWidget(picker, 1);
        row->addWidget(box);
        form->addRow(slot_label(slot), row);
        connect(picker, &QComboBox::activated, this, [this, i, slot](int index) {
            const auto item = pickers_[i]->itemData(index).toUInt();
            if (item == 0) {
                // take_off already zeroed the boxes with signals blocked, so
                // setValue(0) emits nothing: redraw and refill here.
                if (owners_[i]) take_off(*owners_[i]);
                {
                    const QSignalBlocker block(slot_box(slot));
                    slot_box(slot)->setValue(0);
                }
                resolve_doll();
                fill_pickers();
            } else if (!equip_item(item)) {
                fill_pickers(); // restore the shown selection
            }
        });
    }
    form->addRow("基礎動作", action_);
    direction_label_ = new QLabel;
    auto* direction_row = new QHBoxLayout;
    direction_row->addWidget(direction_);
    direction_row->addWidget(direction_label_, 1);
    form->addRow("角色方向", direction_row);
    form->addRow("鏡頭方向", camera_);
    form->addRow("頭部轉向", head_direction_);
    form->addRow(markers_);
    skipped_ = new QLabel;
    skipped_->setWordWrap(true);
    form->addRow(skipped_);

    auto* canvas_side = new QWidget;
    auto* canvas_layout = new QVBoxLayout(canvas_side);
    doll_canvas_ = new SpriteCanvas;
    auto* bar = new QHBoxLayout;
    auto* previous = new QPushButton("上一格");
    play_ = new QPushButton("播放");
    play_->setCheckable(true);
    auto* next = new QPushButton("下一格");
    auto* export_png = new QPushButton("匯出 PNG");
    auto* export_sequence_button = new QPushButton("匯出動作序列…");
    auto* sequence_menu = new QMenu(export_sequence_button);
    sequence_menu->addAction("目前方向的每一格", this, [this] { export_sequence(false); });
    sequence_menu->addAction("8 個方向的每一格", this, [this] { export_sequence(true); });
    export_sequence_button->setMenu(sequence_menu);
    frame_label_ = new QLabel;
    bar->addWidget(previous);
    bar->addWidget(play_);
    bar->addWidget(next);
    bar->addWidget(frame_label_, 1);
    bar->addWidget(export_png);
    bar->addWidget(export_sequence_button);
    canvas_layout->addWidget(doll_canvas_, 1);
    canvas_layout->addLayout(bar);

    timer_ = new QTimer(this);
    timer_->setTimerType(Qt::PreciseTimer);
    connect(timer_, &QTimer::timeout, this, [this] { step_frame(1); });
    connect(play_, &QPushButton::toggled, this, [this](bool on) {
        play_->setText(on ? "暫停" : "播放");
        if (on) render_doll(); else timer_->stop();
    });
    connect(previous, &QPushButton::clicked, this, [this] { step_frame(-1); });
    connect(next, &QPushButton::clicked, this, [this] { step_frame(1); });
    connect(markers_, &QCheckBox::toggled, doll_canvas_, &SpriteCanvas::set_markers_visible);
    connect(export_png, &QPushButton::clicked, this, [this] {
        const auto target = QFileDialog::getSaveFileName(this, "匯出目前影格", "paperdoll.png", "PNG (*.png)");
        if (!target.isEmpty() && !doll_canvas_->image().save(target, "PNG")) {
            QMessageBox::warning(this, "匯出", "寫入失敗：" + target);
        }
    });
    for (auto* box : {hair_, hair_palette_, body_palette_, hat_top_, hat_middle_, hat_bottom_, weapon_, shield_,
                      robe_}) {
        connect(box, &QSpinBox::valueChanged, this, [this] { resolve_doll(); });
    }
    // Another job or sex changes the appearance IDs of what is worn (and
    // whether it has a sprite at all): recompute them before drawing.
    connect(variant_, &QComboBox::currentIndexChanged, this, [this] {
        refresh_items();
        reapply_outfit();
        resolve_doll();
    });
    connect(job_, &QSpinBox::valueChanged, this, [this](int value) {
        {
            const QSignalBlocker block(job_list_);
            job_list_->setCurrentIndex(job_list_->findData(value));
        }
        refresh_items();
        reapply_outfit();
        resolve_doll();
    });
    connect(job_list_, &QComboBox::activated, this, [this](int index) {
        job_->setValue(job_list_->itemData(index).toInt());
    });
    for (auto* box : {action_, camera_}) {
        connect(box, &QSpinBox::valueChanged, this, [this] { frame_ = 0; render_doll(); });
    }
    connect(direction_, &QDial::valueChanged, this, [this](int value) {
        if (value == 8) {
            direction_->setValue(0); // re-enters with 0
            return;
        }
        render_doll();
    });
    connect(head_direction_, &QComboBox::currentIndexChanged, this, [this] { render_doll(); });

    auto* splitter = new QSplitter;
    splitter->addWidget(controls);
    splitter->addWidget(canvas_side);
    splitter->setStretchFactor(1, 1);
    return splitter;
}

void StudioWindow::resolve_doll() {
    doll_.reset();
    if (!appearance_) {
        skipped_->setText("尚未載入外觀表（檔案 → 載入外觀表）");
        doll_canvas_->set_image({});
        return;
    }
    ro::Appearance appearance{variant_->currentIndex() == 1 ? ro::BodyVariant::male : ro::BodyVariant::female, {}, {},
                              {}};
    const auto set = [&](ro::DollSlot slot, std::optional<std::uint32_t> id) {
        appearance.ids[static_cast<std::size_t>(slot)] = id;
    };
    set(ro::DollSlot::body, std::uint32_t(job_->value()));
    set(ro::DollSlot::head, optional_id(hair_));
    set(ro::DollSlot::hat_top, optional_id(hat_top_));
    set(ro::DollSlot::hat_middle, optional_id(hat_middle_));
    set(ro::DollSlot::hat_bottom, optional_id(hat_bottom_));
    set(ro::DollSlot::weapon, optional_id(weapon_));
    set(ro::DollSlot::shield, optional_id(shield_));
    set(ro::DollSlot::robe, optional_id(robe_));
    if (hair_palette_->value() >= 0) appearance.hair_palette = std::uint32_t(hair_palette_->value());
    if (body_palette_->value() >= 0) appearance.body_palette = std::uint32_t(body_palette_->value());
    try {
        doll_ = appearance_->resolve(files_, appearance);
        QStringList notes;
        for (const auto& part : doll_->skipped) {
            notes << QString("%1 %2：%3").arg(slot_label(part.slot)).arg(part.id).arg(QString::fromStdString(part.reason));
        }
        skipped_->setText(notes.isEmpty() ? QString() : "略過：\n" + notes.join('\n'));
    } catch (const std::exception& error) {
        skipped_->setText("無法組合：" + QString::fromUtf8(error.what()));
    }
    render_doll();
}

std::size_t StudioWindow::body_frame_count() const {
    if (!doll_ || doll_->assets.empty()) return 0;
    // The body slot is resolved first and is mandatory, so it is asset 0
    // (ro_core/src/appearance.cpp AppearanceDb::resolve).
    const auto& actions = doll_->assets.front().animation.actions;
    if (actions.empty()) return 0;
    const auto direction = (unsigned(camera_->value()) + character_direction()) % 8;
    const auto index = (std::size_t(action_->value()) * 8 + direction) % actions.size();
    // Stand and sit hold one pose per head direction, chosen by 頭部轉向.
    if (ro::is_head_pose_action(std::size_t(action_->value()))) return actions[index].frames.empty() ? 0 : 1;
    return actions[index].frames.size();
}

unsigned StudioWindow::character_direction() const { return unsigned(direction_->value()) % 8; }

void StudioWindow::render_doll() {
    {
        // roBrowserLegacy src/Renderer/Entity/Entity.js lookTo: 0 south, then
        // clockwise seen from above with north up.
        static const char* const names[]{"南（面向畫面）", "西南", "西", "西北", "北（背對畫面）", "東北", "東", "東南"};
        direction_label_->setText(QString("%1 %2").arg(character_direction()).arg(names[character_direction()]));
    }
    if (!doll_ || doll_->assets.empty()) {
        timer_->stop();
        doll_canvas_->set_image({});
        frame_label_->clear();
        return;
    }
    ro::DollPose pose;
    pose.base_action = std::size_t(action_->value());
    pose.character_direction = character_direction();
    pose.camera_direction = unsigned(camera_->value());
    pose.head_direction = unsigned(head_direction_->currentIndex());
    pose.idle_head_pose = ro::is_head_pose_action(pose.base_action);
    pose.fixed_frame = frame_;
    bool playing = false;
    try {
        const auto commands = doll_->compose(pose);
        const auto image = ro::rasterize(commands, [&](std::uint32_t asset) -> const ro::Sprite* {
            return asset < doll_->assets.size() ? &doll_->assets[asset].sprite : nullptr;
        });
        doll_canvas_->set_image(image);
        // Neck anchor of the body frame (anchors[0]); the blue cross is the
        // origin. body_frame picks the frame compose drew, so stand and sit
        // take the head-direction frame (paperdoll.cpp frame_index).
        std::vector<SpriteCanvas::Marker> markers;
        const auto& actions = doll_->assets.front().animation.actions;
        const auto drawn = doll_->body_frame(pose);
        if (drawn && drawn->frame.action < actions.size()) {
            const auto& action = actions[drawn->frame.action];
            if (drawn->frame.frame < action.frames.size()) {
                const auto& frame = action.frames[drawn->frame.frame];
                if (!frame.anchors.empty()) {
                    markers.push_back({QPoint(frame.anchors.front().x, frame.anchors.front().y), Qt::red});
                }
            }
            // A one-frame pose (stand, sit) has nothing to animate.
            if (play_->isChecked() && studio::animates(body_frame_count())) {
                timer_->start(studio::frame_interval_ms(action.interval));
                playing = true;
            }
        }
        doll_canvas_->set_markers(std::move(markers));
        const auto count = body_frame_count();
        frame_label_->setText(QString("影格 %1 / %2").arg(count ? frame_ % count : 0).arg(count));
    } catch (const std::exception& error) {
        skipped_->setText("繪製失敗：" + QString::fromUtf8(error.what()));
    }
    if (!playing) timer_->stop();
}

void StudioWindow::step_frame(int delta) {
    const auto count = body_frame_count();
    if (!count) return;
    const auto n = std::int64_t(count);
    frame_ = std::size_t(((std::int64_t(frame_ % count) + delta) % n + n) % n);
    render_doll();
}

void StudioWindow::apply_preset(const DollPreset& preset) {
    {
        const QSignalBlocker blockers[]{QSignalBlocker(variant_), QSignalBlocker(job_), QSignalBlocker(hair_),
                                        QSignalBlocker(hair_palette_), QSignalBlocker(body_palette_),
                                        QSignalBlocker(hat_top_), QSignalBlocker(hat_middle_),
                                        QSignalBlocker(hat_bottom_), QSignalBlocker(weapon_),
                                        QSignalBlocker(shield_), QSignalBlocker(robe_), QSignalBlocker(action_),
                                        QSignalBlocker(direction_), QSignalBlocker(head_direction_)};
        variant_->setCurrentIndex(preset.male ? 1 : 0);
        job_->setValue(preset.job);
        hair_->setValue(preset.hair);
        hair_palette_->setValue(preset.hair_palette);
        body_palette_->setValue(preset.body_palette);
        hat_top_->setValue(preset.hat_top);
        hat_middle_->setValue(preset.hat_middle);
        hat_bottom_->setValue(preset.hat_bottom);
        weapon_->setValue(preset.weapon);
        shield_->setValue(preset.shield);
        robe_->setValue(preset.robe);
        action_->setValue(preset.action);
        direction_->setValue(preset.direction % 8);
        head_direction_->setCurrentIndex(std::clamp(preset.head_direction, 0, 2));
    }
    frame_ = 0;
    owners_ = {};
    fill_pickers();
    {
        const QSignalBlocker block(job_list_);
        job_list_->setCurrentIndex(job_list_->findData(preset.job));
    }
    refresh_items();
    resolve_doll();
}

void StudioWindow::select_preview(const QString& path) {
    {
        const QSignalBlocker block(filter_);
        filter_->setText(path);
    }
    proxy_->setFilterFixedString(path);
    if (auto* item = path_items_.value(path.toLower(), path_items_.value(path))) {
        const auto index = proxy_->mapFromSource(paths_->indexFromItem(item));
        tree_->expandAll();
        tree_->setCurrentIndex(index);
        tree_->scrollTo(index);
    }
    preview(path);
}

void StudioWindow::show_tab(int index) { tabs_->setCurrentIndex(index); }

void StudioWindow::refresh_jobs() {
    const QSignalBlocker block(job_list_);
    job_list_->clear();
    for (const auto& job : appearance_->jobs()) {
        job_list_->addItem(QString("%1  %2（%3）")
                               .arg(job.id)
                               .arg(QString::fromStdString(job.name), QString::fromStdString(job.sprite)),
                           job.id);
    }
    job_list_->setCurrentIndex(job_list_->findData(job_->value()));
    refresh_items();
}

int StudioWindow::export_sequence(bool all_directions, QString directory) {
    if (!doll_) return 0;
    if (directory.isEmpty()) directory = QFileDialog::getExistingDirectory(this, "匯出動作序列到資料夾");
    if (directory.isEmpty()) return 0;
    // The folder dialog runs its own event loop; check the doll again.
    if (!doll_ || doll_->assets.empty()) return 0;
    if (!QDir().mkpath(directory)) {
        statusBar()->showMessage("無法建立資料夾 " + directory);
        return 0;
    }
    // Called from a menu action (a Qt slot): no exception may escape.
    try {
        return write_sequence(all_directions, directory);
    } catch (const std::exception& error) {
        QMessageBox::warning(this, "匯出動作序列", QString::fromUtf8(error.what()));
        return 0;
    }
}

int StudioWindow::write_sequence(bool all_directions, const QString& directory) {
    const auto& actions = doll_->assets.front().animation.actions;
    if (actions.empty()) return 0;
    std::vector<unsigned> directions;
    if (all_directions) {
        for (unsigned d = 0; d < 8; ++d) directions.push_back(d);
    } else {
        directions.push_back(character_direction());
    }
    // Rasterize everything first so every PNG shares one canvas size with the
    // feet at the same pixel; the files then line up as a sprite sheet.
    struct Frame {
        unsigned direction;
        std::size_t index;
        ro::RasterImage image;
    };
    std::vector<Frame> frames;
    int left = 0, top = 0, right = 0, bottom = 0;
    for (const auto direction : directions) {
        ro::DollPose pose;
        pose.base_action = std::size_t(action_->value());
        pose.character_direction = direction;
        pose.camera_direction = unsigned(camera_->value());
        pose.head_direction = unsigned(head_direction_->currentIndex());
        pose.idle_head_pose = ro::is_head_pose_action(pose.base_action);
        const auto view = (pose.camera_direction + direction) % 8;
        const auto count = pose.idle_head_pose
                               ? std::min<std::size_t>(1, actions[(pose.base_action * 8 + view) % actions.size()].frames.size())
                               : actions[(pose.base_action * 8 + view) % actions.size()].frames.size();
        for (std::size_t index = 0; index < count; ++index) {
            pose.fixed_frame = index;
            const auto commands = doll_->compose(pose);
            auto image = ro::rasterize(commands, [&](std::uint32_t asset) -> const ro::Sprite* {
                return asset < doll_->assets.size() ? &doll_->assets[asset].sprite : nullptr;
            });
            left = std::max(left, image.origin_x);
            top = std::max(top, image.origin_y);
            right = std::max(right, int(image.image.width) - image.origin_x);
            bottom = std::max(bottom, int(image.image.height) - image.origin_y);
            frames.push_back({direction, index, std::move(image)});
        }
    }
    int written = 0;
    for (const auto& frame : frames) {
        QImage canvas(std::max(1, left + right), std::max(1, top + bottom), QImage::Format_RGBA8888);
        canvas.fill(Qt::transparent);
        {
            // One blit instead of pixelColor/setPixelColor per pixel; Source
            // copies alpha as is, like the old per-pixel copy.
            QPainter painter(&canvas);
            painter.setCompositionMode(QPainter::CompositionMode_Source);
            painter.drawImage(QPoint(left - frame.image.origin_x, top - frame.image.origin_y),
                              to_qimage(frame.image.image));
        }
        const auto name = QString("job%1_action%2_dir%3_frame%4.png")
                              .arg(job_->value())
                              .arg(action_->value())
                              .arg(frame.direction)
                              .arg(frame.index, 2, 10, QChar('0'));
        if (canvas.save(directory + '/' + name, "PNG")) ++written;
    }
    statusBar()->showMessage(QString("已匯出 %1 張 PNG（%2 × %3，腳底在 %4, %5）到 %6")
                                 .arg(written)
                                 .arg(left + right)
                                 .arg(top + bottom)
                                 .arg(left)
                                 .arg(top)
                                 .arg(directory));
    return written;
}

QWidget* StudioWindow::build_items() {
    auto* page = new QWidget;
    auto* layout = new QVBoxLayout(page);
    auto* bar = new QHBoxLayout;
    item_filter_ = new QLineEdit;
    item_filter_->setPlaceholderText("物品 ID、ClassNum 或名稱（例如 1101、天使）");
    item_slot_ = new QComboBox;
    item_slot_->addItem("全部部位", -1);
    for (const auto slot : {ro::DollSlot::hat_top, ro::DollSlot::hat_middle, ro::DollSlot::hat_bottom,
                            ro::DollSlot::weapon, ro::DollSlot::shield, ro::DollSlot::robe}) {
        item_slot_->addItem(slot_label(slot), int(slot));
    }
    item_slot_->addItem("未標部位", -2);
    item_drawable_ = new QCheckBox("只列目前角色可顯示的");
    bar->addWidget(item_filter_, 1);
    bar->addWidget(item_slot_);
    bar->addWidget(item_drawable_);
    items_ = new ItemTableModel(this);
    items_->set_icon_loader([this](const std::string& resource) {
        // Same folder as roBrowserLegacy's inventory (유저인터페이스 = "user
        // interface"); BMP magenta becomes transparent.
        const auto path = "data/texture/유저인터페이스/item/" + resource + ".bmp";
        try {
            // read() inside the try too: this runs from the model's data().
            const auto bytes = files_.read(path);
            if (!bytes) return QPixmap();
            return QPixmap::fromImage(to_qimage(ro::read_map_texture(path, *bytes)));
        } catch (const std::exception&) {
            return QPixmap();
        }
    });
    item_proxy_ = new ItemFilterProxy(this);
    item_proxy_->setSourceModel(items_);
    item_table_ = new QTableView;
    item_table_->setModel(item_proxy_);
    item_table_->setSortingEnabled(true);
    item_table_->sortByColumn(ItemTableModel::id_column, Qt::AscendingOrder);
    item_table_->setSelectionBehavior(QAbstractItemView::SelectRows);
    item_table_->setEditTriggers(QAbstractItemView::NoEditTriggers);
    item_table_->verticalHeader()->setVisible(false);
    // twRO item icons are 24 x 24 BMPs.
    item_table_->verticalHeader()->setDefaultSectionSize(28);
    item_table_->setIconSize(QSize(24, 24));
    item_table_->horizontalHeader()->setSectionResizeMode(ItemTableModel::name_column, QHeaderView::Stretch);
    item_table_->setColumnWidth(ItemTableModel::slot_column, 160);
    item_table_->setColumnWidth(ItemTableModel::state_column, 220);
    item_summary_ = new QLabel("雙擊一列，把物品穿到紙娃娃上");
    layout->addLayout(bar);
    layout->addWidget(item_table_, 1);
    layout->addWidget(item_summary_);
    connect(item_filter_, &QLineEdit::textChanged, item_proxy_, &ItemFilterProxy::set_text);
    connect(item_slot_, &QComboBox::currentIndexChanged, this,
            [this](int index) { item_proxy_->set_slot(item_slot_->itemData(index).toInt()); });
    connect(item_drawable_, &QCheckBox::toggled, item_proxy_, &ItemFilterProxy::set_drawable_only);
    for (auto signal : {&QAbstractItemModel::rowsInserted, &QAbstractItemModel::rowsRemoved}) {
        connect(item_proxy_, signal, this, [this] {
            item_summary_->setText(QString("顯示 %1 / %2 件；雙擊一列，把物品穿到紙娃娃上")
                                       .arg(item_proxy_->rowCount())
                                       .arg(items_->rowCount()));
        });
    }
    connect(item_proxy_, &QAbstractItemModel::modelReset, this, [this] {
        item_summary_->setText(QString("顯示 %1 / %2 件；雙擊一列，把物品穿到紙娃娃上")
                                   .arg(item_proxy_->rowCount())
                                   .arg(items_->rowCount()));
    });
    connect(item_proxy_, &QAbstractItemModel::layoutChanged, this, [this] {
        item_summary_->setText(QString("顯示 %1 / %2 件；雙擊一列，把物品穿到紙娃娃上")
                                   .arg(item_proxy_->rowCount())
                                   .arg(items_->rowCount()));
    });
    connect(item_table_, &QAbstractItemView::doubleClicked, this, [this](const QModelIndex& index) {
        const auto source = item_proxy_->mapToSource(index);
        const auto row_index = studio::checked_row(source.isValid() ? source.row() : -1, std::size_t(items_->rowCount()));
        if (!row_index) return;
        // Copies: menu.exec below runs a nested event loop in which the rows
        // can be rebuilt (load_appearance), leaving a reference dangling.
        const auto item_id = items_->row(int(*row_index)).id;
        const auto state = items_->row(int(*row_index)).state;
        std::optional<ro::DollSlot> slot;
        if (state == ItemTableModel::State::unknown_slot) {
            // No database says which slot; the headgear slots share one
            // sprite table, so let the user choose.
            QMenu menu;
            menu.addSection("部位未知，要穿在哪一格？");
            for (const auto choice : {ro::DollSlot::hat_top, ro::DollSlot::hat_middle, ro::DollSlot::hat_bottom,
                                      ro::DollSlot::weapon, ro::DollSlot::shield, ro::DollSlot::robe}) {
                menu.addAction(slot_label(choice))->setData(int(choice));
            }
            const auto* picked = menu.exec(QCursor::pos());
            if (!picked) return;
            slot = ro::DollSlot(picked->data().toInt());
        }
        if (equip_item(item_id, slot)) show_tab(1);
    });
    return page;
}

void StudioWindow::refresh_items() {
    if (!appearance_ || !items_) return;
    const auto variant = variant_->currentIndex() == 1 ? ro::BodyVariant::male : ro::BodyVariant::female;
    // set_body emits dataChanged, which re-filters the proxy (dynamic
    // filtering) with the new states; a second invalidateFilter() here ran
    // the whole filter again.
    items_->set_body(*appearance_, std::uint32_t(job_->value()), variant);
}

void StudioWindow::set_item_filter(const QString& text) { item_filter_->setText(text); }

namespace {

constexpr ro::DollSlot wear_order[]{ro::DollSlot::hat_top, ro::DollSlot::hat_middle, ro::DollSlot::hat_bottom,
                                    ro::DollSlot::weapon, ro::DollSlot::shield, ro::DollSlot::robe};

std::optional<std::size_t> wear_index(ro::DollSlot slot) {
    for (std::size_t i = 0; i < std::size(wear_order); ++i) {
        if (wear_order[i] == slot) return i;
    }
    return std::nullopt;
}

} // namespace

QSpinBox* StudioWindow::slot_box(ro::DollSlot slot) const {
    switch (slot) {
    case ro::DollSlot::hat_top: return hat_top_;
    case ro::DollSlot::hat_middle: return hat_middle_;
    case ro::DollSlot::hat_bottom: return hat_bottom_;
    case ro::DollSlot::weapon: return weapon_;
    case ro::DollSlot::shield: return shield_;
    case ro::DollSlot::robe: return robe_;
    default: return nullptr;
    }
}

QComboBox* StudioWindow::slot_picker(ro::DollSlot slot) const {
    const auto index = wear_index(slot);
    return index ? pickers_[*index] : nullptr;
}

void StudioWindow::fill_pickers() {
    for (std::size_t i = 0; i < pickers_.size(); ++i) {
        auto* picker = pickers_[i];
        const QSignalBlocker block(picker);
        if (picker->count() == 0 && items_) {
            picker->addItem("（無）", 0u);
            for (int row = 0; row < items_->rowCount(); ++row) {
                const auto& entry = items_->row(row);
                if (entry.item.view_id == 0 || ro::drawn_slot(entry.item) != wear_order[i]) continue;
                picker->addItem(QString("%1  %2").arg(entry.id).arg(QString::fromStdString(entry.item.display_name)),
                                entry.id);
            }
        }
        // Show the item drawn in this slot; a slot blanked by a taller
        // headgear shows that item in grey text.
        int shown = 0;
        QString tip;
        if (const auto owner = owners_[i]) {
            const auto index = picker->findData(*owner);
            if (index >= 0) {
                shown = index;
            } else if (const auto row = items_->find(*owner); row >= 0) {
                tip = QString("被 %1 %2 佔用").arg(*owner).arg(QString::fromStdString(items_->row(row).item.display_name));
            }
        }
        picker->setCurrentIndex(shown);
        if (!tip.isEmpty()) picker->setEditText("（" + tip + "）");
        picker->setToolTip(tip);
    }
}

void StudioWindow::take_off(std::uint32_t item_id) {
    for (const auto i : studio::take_off(owners_, item_id)) {
        const QSignalBlocker block(slot_box(wear_order[i]));
        slot_box(wear_order[i])->setValue(0);
    }
}

void StudioWindow::reapply_outfit() {
    if (!appearance_ || !items_) return;
    const auto variant = variant_->currentIndex() == 1 ? ro::BodyVariant::male : ro::BodyVariant::female;
    const auto body = std::uint32_t(job_->value());
    std::vector<std::uint32_t> done;
    for (std::size_t i = 0; i < owners_.size(); ++i) {
        const auto owner = owners_[i];
        if (!owner || std::ranges::find(done, *owner) != done.end()) continue;
        done.push_back(*owner);
        // The slot it is drawn in is the one of its slots with an ID; the
        // others are blanked by it.
        std::optional<std::size_t> drawn;
        for (std::size_t j = 0; j < owners_.size(); ++j) {
            if (owners_[j] == owner && slot_box(wear_order[j])->value() != 0) drawn = j;
        }
        if (!drawn) continue;
        auto* box = slot_box(wear_order[*drawn]);
        std::optional<std::uint32_t> id;
        try {
            id = appearance_->equip_id(wear_order[*drawn], *owner, variant, body);
        } catch (const std::exception&) {
        }
        if (id) {
            const QSignalBlocker block(box);
            box->setValue(int(*id));
        } else {
            take_off(*owner); // no sprite for this job and sex
        }
    }
    fill_pickers();
}

bool StudioWindow::equip_item(std::uint32_t item_id, std::optional<ro::DollSlot> chosen) {
    const auto index = items_->find(item_id);
    if (index < 0) {
        statusBar()->showMessage(QString("外觀表裡沒有物品 %1").arg(item_id));
        return false;
    }
    const auto& row = items_->row(index);
    auto slot = row.slot;
    auto equip_id = row.equip_id;
    std::vector<ro::DollSlot> taken;
    if (row.state == ItemTableModel::State::unknown_slot && chosen) {
        // The user picked the slot for an item no server database lists.
        const auto variant = variant_->currentIndex() == 1 ? ro::BodyVariant::male : ro::BodyVariant::female;
        if (const auto id = appearance_->equip_id(*chosen, item_id, variant, std::uint32_t(job_->value()))) {
            slot = chosen;
            equip_id = *id;
        }
        taken = {*chosen};
    } else if (slot) {
        for (const auto other : wear_order) {
            if (other == *slot || (ro::occupies(row.item, other) && wear_index(other) < std::size_t(3))) {
                taken.push_back(other);
            }
        }
    }
    if (!slot) {
        statusBar()->showMessage(QString("%1 %2：%3")
                                     .arg(row.id)
                                     .arg(QString::fromStdString(row.item.display_name))
                                     .arg(row.item.view_id == 0 ? "沒有外觀（ClassNum 0）"
                                          : row.state == ItemTableModel::State::unknown_slot
                                              ? "部位未知，請在物品列表雙擊後選擇部位"
                                              : "這個職業／性別沒有對應的 sprite"));
        return false;
    }
    // Wearing it removes whatever uses the same slots, including a taller
    // headgear that blanks one of them (as equipping does in game).
    for (const auto other : taken) {
        if (const auto owner = owners_[*wear_index(other)]) take_off(*owner);
    }
    QStringList blanked;
    for (const auto other : taken) {
        owners_[*wear_index(other)] = item_id;
        if (other != *slot) {
            const QSignalBlocker block(slot_box(other));
            slot_box(other)->setValue(0);
            blanked << slot_label(other);
        }
    }
    {
        // Blocked: valueChanged would resolve the doll, then again below.
        const QSignalBlocker block(slot_box(*slot));
        slot_box(*slot)->setValue(int(equip_id));
    }
    resolve_doll();
    fill_pickers();
    QString note = blanked.isEmpty() ? QString() : QString("；同時佔用%1").arg(blanked.join("、"));
    // Many parts draw only in some actions: weapons and shields leave standing
    // and sitting empty (ACT layer image -1), the twRO festival stall costume
    // (420234) appears only when sitting, knuckles never. If the current
    // action shows nothing of the item, switch to the first one that does.
    try {
        ro::Appearance probe{variant_->currentIndex() == 1 ? ro::BodyVariant::male : ro::BodyVariant::female, {}, {},
                             {}};
        probe.ids[std::size_t(ro::DollSlot::body)] = std::uint32_t(job_->value());
        probe.ids[std::size_t(*slot)] = equip_id;
        const auto part = appearance_->resolve(files_, probe);
        if (part.assets.size() == 2) {
            const auto& art = part.assets[1];
            std::vector<int> shown;
            for (std::size_t i = 0; i < art.animation.actions.size(); ++i) {
                const auto base = int(i / 8);
                if (!shown.empty() && shown.back() == base) continue;
                for (const auto& frame : art.animation.actions[i].frames) {
                    const bool visible = std::ranges::any_of(frame.layers, [&](const ro::Layer& layer) {
                        const auto count = layer.true_color ? art.sprite.true_color.size() : art.sprite.indexed.size();
                        return layer.image >= 0 && std::size_t(layer.image) < count;
                    });
                    if (visible) {
                        shown.push_back(base);
                        break;
                    }
                }
            }
            if (shown.empty()) {
                note += "；官方資料這件沒有任何可見圖層";
            } else if (std::ranges::find(shown, action_->value()) == shown.end()) {
                const auto previous = action_->value();
                action_->setValue(shown.front());
                note += QString("；動作 %1 不畫這件，已切到動作 %2").arg(previous).arg(shown.front());
            }
        }
    } catch (const std::exception&) {
        // resolve_doll() already reports missing files.
    }
    if (row.state == ItemTableModel::State::inferred) note += "；披風 ClassNum 改用頭飾表顯示（推論）";
    if (chosen && row.state == ItemTableModel::State::unknown_slot) note += "；部位由你指定";
    statusBar()->showMessage(QString("已穿上 %1 %2 → %3 #%4%5")
                                 .arg(row.id)
                                 .arg(QString::fromStdString(row.item.display_name))
                                 .arg(slot_label(*slot))
                                 .arg(equip_id)
                                 .arg(note));
    return true;
}
