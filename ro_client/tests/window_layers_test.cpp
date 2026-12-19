// bugfix 2 (docs/9-archive/94-client-features/bugfix.md §2): ClientApp's windows take
// clicks in the reverse of their drawing order. Checks top_layer() on
// overlapping rectangles and that main_layer_draw_order is the order
// render_windows.cpp draws them (argv[1]: that file).
#include "ui/window_layers.hpp"

#include <cstdlib>
#include <fstream>
#include <iostream>
#include <map>
#include <set>
#include <sstream>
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

std::optional<client::MainLayer> top_at(const std::map<client::MainLayer, Rect>& open, float x, float y) {
    return client::top_layer([&](client::MainLayer layer) {
        const auto found = open.find(layer);
        return found != open.end() && found->second.contains(x, y);
    });
}

std::string name(std::optional<client::MainLayer> layer) {
    return layer ? std::string(client::layer_name(*layer)) : std::string("none");
}

} // namespace

int main(int argc, char** argv) {
    using client::MainLayer;

    // Every layer once.
    std::set<MainLayer> seen;
    for (const auto layer : client::main_layer_draw_order) {
        check(seen.insert(layer).second, "layer listed twice: " + std::string(client::layer_name(layer)));
        check(client::layer_name(layer) != "?", "layer without a name");
    }
    check(seen.size() == std::size_t(MainLayer::npc) + 1, "every MainLayer is in the drawing order");

    // The inventory is drawn over the cart and the storage (render_windows.cpp:
    // cart, storage, inventory). Before bugfix 2 the click went to the cart
    // (client_events.cpp asked cart, storage, inventory in that order).
    {
        const std::map<MainLayer, Rect> open{{MainLayer::cart, {330, 420, 280, 300}},
                                             {MainLayer::storage, {330, 140, 280, 300}},
                                             {MainLayer::inventory, {300, 300, 280, 300}}};
        check(name(top_at(open, 400, 450)) == "inventory", "inventory over cart and storage: " + name(top_at(open, 400, 450)));
        check(name(top_at(open, 400, 200)) == "storage", "storage alone");
        check(name(top_at(open, 400, 700)) == "cart", "cart alone");
        check(name(top_at(open, 100, 100)) == "none", "nothing there");
    }
    // The equipment window is drawn over the inventory; before, the inventory
    // took the click. The skill window over the status window.
    {
        const std::map<MainLayer, Rect> open{{MainLayer::inventory, {0, 172, 280, 300}},
                                             {MainLayer::equip, {200, 200, 280, 250}},
                                             {MainLayer::status, {500, 100, 280, 200}},
                                             {MainLayer::skill, {600, 150, 280, 300}}};
        check(name(top_at(open, 250, 250)) == "equip", "equip over inventory");
        check(name(top_at(open, 100, 250)) == "inventory", "inventory alone");
        check(name(top_at(open, 650, 200)) == "skill", "skill over status");
    }
    // Dialogs drawn late stay on top: the NPC dialog over the shop, the
    // amount prompt over the shop, the death notice over the party window.
    {
        const std::map<MainLayer, Rect> open{{MainLayer::shop, {300, 100, 300, 400}},
                                             {MainLayer::amount, {360, 180, 200, 80}},
                                             {MainLayer::npc, {320, 300, 300, 150}},
                                             {MainLayer::party, {0, 0, 300, 300}},
                                             {MainLayer::death, {100, 100, 200, 80}},
                                             {MainLayer::chat, {0, 0, 1000, 1000}}};
        check(name(top_at(open, 400, 200)) == "amount", "amount prompt over the shop");
        check(name(top_at(open, 400, 350)) == "npc", "npc dialog over the shop");
        check(name(top_at(open, 150, 150)) == "death", "death notice over the party window");
        check(name(top_at(open, 900, 900)) == "chat", "chat at the bottom");
    }

    // main_layer_draw_order is the order of the draw_overlay calls in
    // render_windows.cpp (the first call that draws each window's image).
    if (argc > 1) {
        std::ifstream in(argv[1], std::ios::binary);
        std::stringstream buffer;
        buffer << in.rdbuf();
        const auto source = buffer.str();
        check(!source.empty(), std::string("cannot read ") + argv[1]);
        const std::map<MainLayer, std::string> drawn{
            {MainLayer::basic_info, "basic_info.image("},   {MainLayer::chat, "chat.image("},
            {MainLayer::hotbar, "hotbar.image("},           {MainLayer::status, "status_window.image("},
            {MainLayer::skill, "skill_window.image("},      {MainLayer::cart, "cart_window.image("},
            {MainLayer::storage, "storage_window.image("},  {MainLayer::inventory, "inventory.image("},
            {MainLayer::equip, "equip_window.image("},      {MainLayer::shop, "shop.image("},
            {MainLayer::amount, "amount_prompt.image("},    {MainLayer::room, "room_window.image("},
            {MainLayer::vend_box, "vend_box.image("},       {MainLayer::buystore_box, "buystore_box.image("},
            {MainLayer::trade_box, "trade_box.image("},     {MainLayer::trade, "trade_window.image("},
            {MainLayer::party, "party_window.image("},      {MainLayer::guild, "guild_window.image("},
            {MainLayer::ally_box, "ally_box.image("},       {MainLayer::guild_box, "guild_box.image("},
            {MainLayer::friends, "friend_window.image("},   {MainLayer::friend_box, "friend_box.image("},
            {MainLayer::family_box, "family_box.image("},   {MainLayer::invite_box, "invite_box.image("},
            {MainLayer::death, "death_notice.image("},      {MainLayer::npc, "npc_window.image("},
        };
        std::size_t last = 0;
        std::string last_name = "start";
        for (const auto layer : client::main_layer_draw_order) {
            const auto found = drawn.find(layer);
            if (found == drawn.end()) {
                check(false, "no draw call known for " + std::string(client::layer_name(layer)));
                continue;
            }
            const auto at = source.find(found->second);
            check(at != std::string::npos, found->second + " is not drawn in render_windows.cpp");
            if (at == std::string::npos) continue;
            check(at > last, std::string(client::layer_name(layer)) + " is drawn before " + last_name +
                                 " in render_windows.cpp, main_layer_draw_order says after");
            last = at;
            last_name = std::string(client::layer_name(layer));
        }
    }

    if (failures) return EXIT_FAILURE;
    std::cout << "window layers: OK\n";
    return EXIT_SUCCESS;
}
