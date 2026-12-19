#include "studio_window.hpp"

#include <QApplication>
#include <QCommandLineParser>
#include <QTimer>

int main(int argc, char** argv) {
    QApplication application(argc, argv);
    QApplication::setApplicationName("ro_studio");
    QApplication::setOrganizationName("ro-research");
    QCommandLineParser parser;
    parser.setApplicationDescription("RO resource browser and paper doll viewer");
    parser.addHelpOption();
    const QCommandLineOption appearance("appearance", "Appearance DB JSON from tools/datagen/build_appearance.py", "file");
    parser.addOption(appearance);
    const QCommandLineOption doll("doll",
        "Paper doll preset: job,hair,hat_top,hat_middle,hat_bottom,weapon,shield,robe,action,direction[,female]",
        "list");
    const QCommandLineOption preview_path("preview", "Select and preview this resource path", "path");
    const QCommandLineOption screenshot("screenshot", "Save a PNG of the window and exit", "file");
    const QCommandLineOption tab("tab", "Tab to show: 0 browser, 1 paper doll, 2 items", "index");
    const QCommandLineOption item_filter("item-filter", "Text for the item list filter", "text");
    const QCommandLineOption equip("equip", "Comma-separated item IDs to put on the paper doll", "ids");
    const QCommandLineOption sequence("export-sequence",
        "Write every frame of the paper doll action in all 8 directions to this folder and exit", "folder");
    const QCommandLineOption no_auto("no-auto-load", "Do not reopen or search for resources at start-up");
    parser.addOption(sequence);
    parser.addOption(no_auto);
    const QCommandLineOption head("head-direction", "Head turn for --doll: 0, 1 or 2 (the head frame index)", "n");
    parser.addOption(head);
    parser.addOption(tab);
    parser.addOption(item_filter);
    parser.addOption(equip);
    parser.addOption(doll);
    parser.addOption(preview_path);
    parser.addOption(screenshot);
    parser.addPositionalArgument("sources", "GRF archives or directories, lowest priority first");
    parser.process(application);

    StudioWindow window;
    window.resize(1280, 800);
    window.show();
    // Command-line sources replace the automatic search.
    const auto sources = parser.positionalArguments();
    window.set_remember(false);
    window.mount_all(sources);
    if (parser.isSet(appearance)) window.load_appearance(parser.value(appearance));
    window.set_remember(true);
    if (sources.isEmpty() && !parser.isSet(appearance) && !parser.isSet(no_auto)) window.auto_load();
    if (parser.isSet(preview_path)) window.select_preview(parser.value(preview_path));
    if (parser.isSet(doll)) {
        const auto fields = parser.value(doll).split(',');
        const auto at = [&](int i) { return i < fields.size() ? fields[i].toInt() : 0; };
        StudioWindow::DollPreset preset;
        preset.job = at(0);
        preset.hair = at(1);
        preset.hat_top = at(2);
        preset.hat_middle = at(3);
        preset.hat_bottom = at(4);
        preset.weapon = at(5);
        preset.shield = at(6);
        preset.robe = at(7);
        preset.action = at(8);
        preset.direction = at(9);
        preset.male = fields.size() <= 10 || fields[10] != "female";
        preset.head_direction = parser.value(head).toInt();
        window.apply_preset(preset);
        window.show_tab(1);
    }
    if (parser.isSet(equip)) {
        for (const auto& id : parser.value(equip).split(',', Qt::SkipEmptyParts)) window.equip_item(id.toUInt());
        window.show_tab(1);
    }
    if (parser.isSet(item_filter)) window.set_item_filter(parser.value(item_filter));
    if (parser.isSet(tab)) window.show_tab(parser.value(tab).toInt());
    if (parser.isSet(sequence)) {
        const int written = window.export_sequence(true, parser.value(sequence));
        return written > 0 ? 0 : 1;
    }
    if (parser.isSet(screenshot)) {
        const auto target = parser.value(screenshot);
        QTimer::singleShot(500, &window, [&window, target] {
            // A failed save is exit code 1, not a silent success.
            QApplication::exit(window.grab().save(target, "PNG") ? 0 : 1);
        });
    }
    return QApplication::exec();
}
