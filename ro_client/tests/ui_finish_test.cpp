// ui-finish (docs/9-archive/94-client-features/ui-finish.md): the one window stack
// (window_stack.hpp), the tags in render_windows.cpp (argv[1]) and the
// lock-on arrow (lock_on.hpp).
#include "app/lock_on.hpp"
#include "ui/window_layers.hpp"
#include "ui/window_stack.hpp"

#include <cstdlib>
#include <fstream>
#include <iostream>
#include <map>
#include <sstream>
#include <set>
#include <string>

namespace {

int failures = 0;

void check(bool ok, const std::string& what) {
    if (!ok) {
        std::cerr << "FAIL " << what << '\n';
        ++failures;
    }
}

struct Rect {
    float x, y, w, h;
    [[nodiscard]] bool contains(float px, float py) const { return px >= x && py >= y && px < x + w && py < y + h; }
};

std::string join(const std::vector<std::string>& keys) {
    std::string out;
    for (const auto& key : keys) out += (out.empty() ? "" : " ") + key;
    return out;
}

ro::RasterImage image_of(unsigned w, unsigned h) {
    ro::RasterImage image;
    image.image.width = w;
    image.image.height = h;
    image.image.pixels.assign(std::size_t(w) * h, ro::Rgba{1, 2, 3, 255});
    return image;
}

void stack_tests() {
    ui_stack::WindowStack stack;
    stack.reset({"basic_info", "inventory", "equip", "game_windows", "mail_refine", "social"});
    // GUIComponent.focus(): the clicked one on top, the others keep their order.
    check(stack.raise("inventory"), "raise inventory");
    check(join(stack.order()) == "basic_info equip game_windows mail_refine social inventory",
          "order after raising inventory: " + join(stack.order()));
    check(!stack.raise("inventory"), "raising the top one changes nothing");
    check(!stack.raise("nothing"), "unknown key");
    {
        ui_stack::WindowStack s;
        s.reset({"shop", "amount", "npc", "social"});
        s.keep_on_top("amount");
        check(join(s.order()) == "shop npc social amount", "kept on top: " + join(s.order()));
        check(s.raise("shop") && join(s.order()) == "npc social shop amount", "raised below it: " + join(s.order()));
        check(!s.raise("shop") && !s.raise("amount"), "both already as high as they go");
        s.reset({"amount", "shop"});
        check(s.raise("amount") && s.raise("shop"), "reset lets go of it");
    }
    check(stack.rank("inventory") == 5 && stack.rank("basic_info") == 0 && stack.rank("x") == -1, "rank");

    // The inventory overlapping the mail window: before, the mail window
    // (GameWindows, drawn after every ClientApp window) always won; now the
    // last clicked one does.
    const std::map<std::string, Rect> open{{"inventory", {0, 172, 280, 300}}, {"mail_refine", {200, 200, 300, 300}}};
    const auto top_at = [&](float x, float y) {
        const auto top = stack.top_at([&](std::string_view key) {
            const auto found = open.find(std::string(key));
            return found != open.end() && found->second.contains(x, y);
        });
        return top.value_or("none");
    };
    check(top_at(250, 250) == "inventory", "inventory raised over the mail window: " + top_at(250, 250));
    stack.raise("mail_refine");
    check(top_at(250, 250) == "mail_refine", "mail window clicked: on top again");
    check(top_at(100, 200) == "inventory", "inventory alone");
    check(top_at(900, 900) == "none", "nothing there");
}

void recorder_tests() {
    ui_stack::WindowStack stack;
    stack.reset({"chat", "inventory", "equip", "game_windows", "social"});
    ui_stack::LayerRecorder rec;
    check(!rec.capture(image_of(1, 1), 0, 0, false), "nothing kept before begin()");

    std::vector<std::string> drawn;
    std::vector<bool> clickable;
    const auto draw = [&](const ui_stack::LayerRecorder::Draw& d) {
        drawn.push_back(d.key + ":" + std::to_string(int(d.x)));
        clickable.push_back(d.clickable);
    };
    // First frame: everything appears, in the drawing order (no change).
    rec.begin();
    rec.tag("chat");
    check(rec.capture(image_of(2, 2), 1, 0, false), "kept while recording");
    rec.tag(ui_stack::under);
    rec.capture(image_of(2, 2), 2, 0, false); // cash shop button
    rec.tag("inventory", true);
    rec.capture(image_of(2, 2), 3, 0, false);
    rec.tag(ui_stack::over);
    rec.capture(image_of(2, 2), 4, 0, false); // tooltip
    rec.tag("equip");
    rec.capture(image_of(2, 2), 5, 0, true); // a ui::Panel button under the mouse
    rec.tag("social");
    rec.capture(image_of(2, 2), 6, 0, false);
    rec.flush(stack, draw);
    check(join(drawn) == "#under:2 chat:1 inventory:3 equip:5 social:6 #over:4", "first frame: " + join(drawn));
    check(clickable == std::vector<bool>{false, false, true, true, false, false}, "clickable from tag() or the panel");
    // Each key raised as it first draws, in drawing order: the drawn ones
    // keep their order, game_windows (nothing drawn) ends below them.
    check(join(stack.order()) == "game_windows chat inventory equip social", "first frame: " + join(stack.order()));
    check(!rec.recording(), "flush ends the recording");

    // The memory of the last frame's images is used again; the pictures are the new ones.
    {
        ui_stack::LayerRecorder again;
        std::vector<const ro::Rgba*> where;
        std::vector<ro::RasterImage> got;
        const auto frame = [&](const std::vector<ro::RasterImage>& images) {
            where.clear(), got.clear();
            again.begin();
            for (const auto& image : images) again.capture(image, 0, 0, false);
            again.flush(stack, [&](const ui_stack::LayerRecorder::Draw& d) {
                where.push_back(d.image.image.pixels.data());
                got.push_back(d.image);
            });
        };
        auto big = image_of(40, 40), small = image_of(3, 5);
        big.image.pixels[7] = {1, 2, 3, 4};
        big.image.detail = {2, 80, 80, std::vector<ro::Rgba>(6400, ro::Rgba{9, 8, 7, 6}), 90};
        frame({big, small});
        const std::set<const ro::Rgba*> first(where.begin(), where.end());
        small.origin_x = 4;
        frame({small, big});
        check(std::set<const ro::Rgba*>(where.begin(), where.end()) == first, "a frame like the last one uses its memory");
        check(got.size() == 2 && got[0].image.width == 3 && got[0].image.pixels.size() == 15 && got[0].origin_x == 4 &&
                  got[0].image.detail.scale == 0 && got[0].image.detail.pixels.empty(),
              "nothing of the image before is left");
        check(got.size() == 2 && got[1].image.pixels == big.image.pixels && got[1].image.detail.pixels == big.image.detail.pixels &&
                  got[1].image.detail.scale == 2 && got[1].image.detail.opacity == 90,
              "the sharp copy comes along");
    }

    // The inventory is clicked: drawn after equip and social.
    stack.raise("inventory");
    drawn.clear();
    clickable.clear();
    rec.begin();
    for (const auto* key : {"chat", "inventory", "equip", "social"}) {
        rec.tag(key);
        rec.capture(image_of(2, 2), 0, 0, false);
    }
    rec.flush(stack, draw);
    check(join(drawn) == "chat:0 equip:0 social:0 inventory:0", "raised inventory drawn last: " + join(drawn));

    // A window that opens comes up on top (GUIComponent.js append -> focus):
    // game_windows draws for the first time.
    drawn.clear();
    rec.begin();
    for (const auto* key : {"chat", "inventory", "equip", "game_windows", "social"}) {
        rec.tag(key);
        rec.capture(image_of(2, 2), 0, 0, false);
    }
    rec.flush(stack, draw);
    check(join(stack.order()) == "chat equip social inventory game_windows", "opened group raised: " + join(stack.order()));
    check(drawn.back() == "game_windows:0", "opened group drawn on top");
    // Still open next frame: stays where it is when the inventory is clicked.
    stack.raise("inventory");
    rec.begin();
    for (const auto* key : {"chat", "inventory", "equip", "game_windows", "social"}) {
        rec.tag(key);
        rec.capture(image_of(2, 2), 0, 0, false);
    }
    rec.flush(stack, draw);
    check(stack.order().back() == "inventory", "a group still open is not raised again");
    // A key the stack does not know is still drawn (above the windows).
    drawn.clear();
    rec.begin();
    rec.tag("stray");
    rec.capture(image_of(2, 2), 9, 0, false);
    rec.tag(ui_stack::over);
    rec.capture(image_of(2, 2), 8, 0, false);
    rec.flush(stack, draw);
    check(join(drawn) == "stray:9 #over:8", "unknown key drawn before #over: " + join(drawn));

    // review full A8: reset() (a new ClientApp after "char select") stops a
    // recording left open and forgets the windows shown last time, so they
    // come up again as they first draw.
    rec.begin();
    rec.tag("chat");
    rec.capture(image_of(2, 2), 0, 0, false);
    rec.reset();
    check(!rec.recording() && rec.shown().empty(), "reset: not recording, nothing shown");
    check(!rec.capture(image_of(1, 1), 0, 0, false), "reset: nothing kept until begin()");
    stack.reset({"chat", "inventory"});
    stack.raise("chat"); // inventory, chat
    drawn.clear();
    rec.begin();
    for (const auto* key : {"chat", "inventory"}) {
        rec.tag(key);
        rec.capture(image_of(2, 2), 0, 0, false);
    }
    rec.flush(stack, draw);
    check(join(stack.order()) == "chat inventory", "after reset both raised in drawing order: " + join(stack.order()));
}

void source_tests(const char* path) {
    // Every window image in render_windows.cpp is drawn under its own tag:
    // the nearest tag_layer( before each "xxx.image(" names that window.
    std::ifstream in(path, std::ios::binary);
    std::stringstream buffer;
    buffer << in.rdbuf();
    const auto source = buffer.str();
    check(!source.empty(), std::string("cannot read ") + path);
    const std::map<client::MainLayer, std::string> drawn{
        {client::MainLayer::basic_info, "basic_info.image("},   {client::MainLayer::chat, "chat.image("},
        {client::MainLayer::hotbar, "hotbar.image("},           {client::MainLayer::status, "status_window.image("},
        {client::MainLayer::skill, "skill_window.image("},      {client::MainLayer::cart, "cart_window.image("},
        {client::MainLayer::storage, "storage_window.image("},  {client::MainLayer::inventory, "inventory.image("},
        {client::MainLayer::equip, "equip_window.image("},      {client::MainLayer::shop, "shop.image("},
        {client::MainLayer::amount, "amount_prompt.image("},    {client::MainLayer::room, "room_window.image("},
        {client::MainLayer::vend_box, "vend_box.image("},       {client::MainLayer::buystore_box, "buystore_box.image("},
        {client::MainLayer::trade_box, "trade_box.image("},     {client::MainLayer::trade, "trade_window.image("},
        {client::MainLayer::party, "party_window.image("},      {client::MainLayer::guild, "guild_window.image("},
        {client::MainLayer::ally_box, "ally_box.image("},       {client::MainLayer::guild_box, "guild_box.image("},
        {client::MainLayer::friends, "friend_window.image("},   {client::MainLayer::friend_box, "friend_box.image("},
        {client::MainLayer::family_box, "family_box.image("},   {client::MainLayer::invite_box, "invite_box.image("},
        {client::MainLayer::death, "death_notice.image("},      {client::MainLayer::npc, "npc_window.image("},
    };
    const std::string begin = "ui_stack::recorder().begin()", flush = "ui_stack::recorder().flush(";
    const auto begin_at = source.find(begin), flush_at = source.find(flush);
    check(begin_at != std::string::npos && flush_at != std::string::npos && begin_at < flush_at,
          "render_windows.cpp records between begin() and flush()");
    for (const auto& [layer, call] : drawn) {
        const auto at = source.find(call);
        if (at == std::string::npos) {
            check(false, call + " not found");
            continue;
        }
        check(at > begin_at && at < flush_at, call + " is not recorded");
        const auto tag = source.rfind("tag_layer(MainLayer::", at);
        const auto other = source.rfind("ui_stack::recorder().tag(", at);
        check(tag != std::string::npos && (other == std::string::npos || other < tag), call + " has no tag_layer before it");
        if (tag == std::string::npos) continue;
        const auto name_at = tag + std::string("tag_layer(MainLayer::").size();
        const auto name = source.substr(name_at, source.find(')', name_at) - name_at);
        check(name == client::layer_name(layer), call + " is tagged " + name);
    }
}

void lock_on_tests() {
    // EntityAttachments.js repeat: floor(elapsed / delay) % frames.
    check(LockOnArrow::frame_at(0, 100, 21) == 0, "first frame");
    check(LockOnArrow::frame_at(250, 100, 21) == 2, "250 ms -> frame 2");
    check(LockOnArrow::frame_at(2100, 100, 21) == 0, "loops after 21 frames");
    check(LockOnArrow::frame_at(50, 0, 3) == 2, "delay at least 1 ms");
    check(LockOnArrow::frame_at(10, 100, 0) == 0, "no frames");

    // cursors.act: the arrow is action 3 (Cursor.ACTION.LOCK) at the feet.
    ro::Sprite sprite;
    sprite.indexed.push_back({3, 3, std::vector<std::uint8_t>(9, 1)});
    sprite.palette[1] = {200, 10, 10, 255};
    ro::Animation animation;
    for (int a = 0; a < 5; ++a) {
        ro::Action action;
        ro::Frame frame;
        frame.layers.push_back({{0, -80}, 0, false, {255, 255, 255, 255}, 1, 1, 0, false});
        action.frames.assign(std::size_t(a + 1), frame);
        action.interval = float(a + 1);
        animation.actions.push_back(action);
    }
    LockOnArrow arrow;
    check(arrow.build(sprite, animation), "built");
    check(arrow.frames() == 4 && arrow.delay_ms() == 100, "action 3: 4 frames, interval 4 * 25 ms");
    const auto* image = arrow.image(7, 1000);
    check(image && image->origin_y > 70, "the layer 80 px above the feet (origin below the image)");
    check(arrow.image(0, 1000) == nullptr, "no target, no arrow");
    // The animation starts over for a new target (attachments.add startTick).
    const auto* a1 = arrow.image(7, 2000);
    const auto* a2 = arrow.image(7, 2150);
    const auto* restart = arrow.image(9, 2150);
    check(a1 && a2 && restart && a1 != a2 && restart == a1, "frames advance and restart for a new target");
    ro::Animation short_act;
    short_act.actions.resize(2);
    short_act.actions[1].frames.resize(1);
    LockOnArrow wrapped;
    check(wrapped.build(sprite, short_act) && wrapped.frames() == 1, "frame %= actions.length");
}

} // namespace

int main(int argc, char** argv) {
    stack_tests();
    recorder_tests();
    if (argc > 1) source_tests(argv[1]);
    lock_on_tests();
    if (failures) return EXIT_FAILURE;
    std::cout << "ui-finish: OK\n";
    return EXIT_SUCCESS;
}
