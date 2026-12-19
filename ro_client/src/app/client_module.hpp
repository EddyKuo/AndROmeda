// Feature modules behind one interface (refactor stage C,
// docs/9-archive/94-client-features/refactor.md §11).
//
// A feature is a *_data object kept by Online (packets in, requests out) and,
// for most features, a *_windows object kept by GameWindows (input, drawing).
// Each feature has one ClientModule adapter (client_modules.cpp) that forwards
// the calls below to those objects. Online and GameWindows no longer call the
// features one by one: they walk the phase lists of module_order(), which
// keep the order each phase had before stage C (the phases did not share one
// order then, and they still do not: changing an order changes behaviour).
//
// The adapters keep no state (one static instance each) and get the owner
// (Online or GameWindows) as an argument, so the session can be rebuilt
// (reconnect) without touching them.
#pragma once

#include "net/packet_dispatcher.hpp"

#include "ro/protocol.hpp"
#include "ro/sprite_raster.hpp"

#include <SDL3/SDL_keycode.h>

#include <cstdint>
#include <functional>
#include <iosfwd>
#include <string>
#include <string_view>
#include <vector>

class GameWindows;      // game_windows.hpp
struct WindowContext;   // window_context.hpp

namespace client {

class Online; // online.hpp
struct World; // world.hpp
struct Character;

// The packet IDs a module's handle() may take, for the duplicate check
// (`ro_client --list-modules`): the same table class as Online's handlers,
// without handlers.
using ModuleClaims = PacketDispatcher<>;

class ClientModule {
public:
    using Put = std::function<void(const ro::RasterImage&, float, float)>;
    using MapChange = std::function<void(const std::string&)>; // Online::MapChange

    virtual ~ClientModule() = default;
    // The name in module_order() and in the listing (the member name in Online / GameWindows).
    [[nodiscard]] virtual std::string_view name() const = 0;

    // --- session side (Online, online.cpp) ---
    // Adds every ID handle() may take: add(id, nullptr, constant name, name()).
    virtual void register_packets(ModuleClaims&) const {}
    // Every packet, before the handler table (order: observe).
    virtual void observe(Online&, const ro::protocol::Bytes&) const {}
    // A packet without a handler in Online::dispatcher(); true when taken,
    // which ends Online::handle_unclaimed() (order: claim). Includes what
    // the old code did right after the module took it.
    virtual bool handle(Online&, const ro::protocol::Bytes&, World&, Character&, const MapChange&) const {
        return false;
    }
    // After the packets of the frame, right before drain_outbox (order: drain).
    virtual void update(Online&, double /*now_ms*/) const {}
    // Sends the module's requests and moves its notices, traces and other
    // queued results into Online (order: drain).
    virtual void drain_outbox(Online&) const {}

    // --- windows side (GameWindows, game_windows.cpp) ---
    // A typed chat line; true when used (reply: a line for the chat box).
    virtual bool command(GameWindows&, const std::string& /*line*/, std::string& /*reply*/) const { return false; }
    // A key press; true when used.
    virtual bool key(GameWindows&, SDL_Keycode, SDL_Keymod, const WindowContext&) const { return false; }
    // Whether one of its boxes takes typed text.
    [[nodiscard]] virtual bool typing(const GameWindows&) const { return false; }
    // Typed text; true when one of its boxes took it.
    virtual bool text_input(GameWindows&, const std::string&) const { return false; }
    // Whether a screen point is on one of its windows.
    [[nodiscard]] virtual bool contains(const GameWindows&, float, float) const { return false; }
    // Left button; true when the click was on one of its windows.
    virtual bool mouse_down(GameWindows&, float, float, int /*clicks*/, const WindowContext&) const { return false; }
    virtual void mouse_up(GameWindows&) const {}
    virtual void mouse_move(GameWindows&, float, float, int /*screen_w*/, int /*screen_h*/) const {}
    // Mouse wheel; true when used (or swallowed over its windows).
    virtual bool wheel(GameWindows&, float, float, float /*dy*/) const { return false; }
    // A bag item released at a screen point; true when one of its windows took it.
    virtual bool bag_drop(GameWindows&, std::uint16_t /*index*/, float, float, const WindowContext&) const {
        return false;
    }
    // Drawn before ClientApp's own windows (order: draw_under).
    virtual void draw_under(GameWindows&, const WindowContext&, const Put&) const {}
    // Drawn after GameWindows' own panels, later ones on top (order: draw).
    virtual void draw(GameWindows&, const WindowContext&, std::uint32_t /*now_s*/, const Put&) const {}
};

// One list per phase, in calling order.
struct ModuleOrder {
    // Online (online.cpp).
    std::vector<const ClientModule*> observe, claim, drain;
    // GameWindows (game_windows.cpp, ui_polish_windows.cpp).
    std::vector<const ClientModule*> command, key, typing, text_input, contains, mouse_down, mouse_up, mouse_move,
        wheel, bag_drop, draw_under, draw;
};

// Every module once (registration order: the listing only).
[[nodiscard]] const std::vector<const ClientModule*>& client_modules();
// The phase lists, built once from the name lists in client_modules.cpp.
[[nodiscard]] const ModuleOrder& module_order();
// The phase names with their module names, in the order of ModuleOrder.
[[nodiscard]] std::vector<std::pair<std::string, std::vector<std::string>>> module_order_names();

// ro_client --list-modules [--check FILE] (module_check.cpp).
int list_modules(int argc, char** argv);

// The adapters reach a few private members through this (friend of Online
// and GameWindows); defined in client_modules.cpp.
struct ModuleAccess;

} // namespace client
