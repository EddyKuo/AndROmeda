#include <ro/grf.hpp>

#include "utf8_args.hpp"

#include <algorithm>
#include <cstdlib>

#include <cmath>
#include <filesystem>
#include <fstream>
#include <iostream>
#include <iterator>
#include <memory>
#include <nlohmann/json.hpp>
#include <stdexcept>
#include <optional>
#include <string>
#include <unordered_set>
#include <vector>

extern "C" {
#include <lua.h>
#include <lauxlib.h>
#include <lualib.h>
}

namespace {

using Json = nlohmann::json;

// Text of a string or number; error(nil) or error({}) leave a value
// lua_tolstring cannot convert (it returns NULL).
std::string string_value(lua_State* lua, int index) {
    std::size_t length = 0;
    const auto* value = lua_tolstring(lua, index, &length);
    if (!value) return std::string("<non-string Lua value: ") + lua_typename(lua, lua_type(lua, index)) + ">";
    return {value, length};
}

std::string hex_bytes(std::string_view value) {
    constexpr std::string_view digits = "0123456789abcdef";
    std::string hex;
    hex.reserve(value.size() * 2);
    for (unsigned char byte : value) {
        hex.push_back(digits[byte >> 4]);
        hex.push_back(digits[byte & 15]);
    }
    return hex;
}

bool is_ascii(std::string_view value) {
    return std::all_of(value.begin(), value.end(), [](char c) { return static_cast<unsigned char>(c) < 0x80; });
}

// LUB strings are CP949 (kRO tables) or CP950 (twRO text), never UTF-8. Many
// CP949/CP950 byte pairs are also valid UTF-8, so any non-ASCII string is
// exported as raw bytes and decoded by the consumer with the right code page.
Json json_string(std::string value) {
    if (is_ascii(value)) return Json(std::move(value));
    return Json{{"bytes_hex", hex_bytes(value)}};
}

// JSON object keys must be valid UTF-8 (nlohmann::json::dump throws
// otherwise), so a non-ASCII global table name is written as
// "bytes_hex:<hex>" with the same meaning as json_string's object.
std::string json_key(const std::string& name) { return is_ascii(name) ? name : "bytes_hex:" + hex_bytes(name); }

Json json_value(lua_State* lua, int index, std::unordered_set<const void*>& active,
                unsigned depth, std::size_t& budget) {
    if (depth > 40 || !budget) throw std::runtime_error("LUB table exceeds the export limit");
    --budget;
    switch (lua_type(lua, index)) {
    case LUA_TNIL: return nullptr;
    case LUA_TBOOLEAN: return lua_toboolean(lua, index) != 0;
    case LUA_TNUMBER: {
        const auto value = lua_tonumber(lua, index);
        if (!std::isfinite(value)) throw std::runtime_error("Non-finite LUB number");
        return value;
    }
    case LUA_TSTRING:
        return json_string(string_value(lua, index));
    case LUA_TTABLE: {
        const auto* table = lua_topointer(lua, index);
        if (!active.insert(table).second) throw std::runtime_error("Cyclic LUB table");
        if (!lua_checkstack(lua, 4)) throw std::runtime_error("LUB stack limit");
        Json entries = Json::array();
        lua_pushnil(lua);
        while (lua_next(lua, index)) {
            const auto key = lua_gettop(lua) - 1;
            const auto value = lua_gettop(lua);
            if (lua_type(lua, key) != LUA_TSTRING && lua_type(lua, key) != LUA_TNUMBER) {
                throw std::runtime_error("Unsupported LUB table key");
            }
            entries.push_back(Json::array({json_value(lua, key, active, depth + 1, budget),
                                          json_value(lua, value, active, depth + 1, budget)}));
            lua_pop(lua, 1);
        }
        active.erase(table);
        return entries;
    }
    // Helper functions some LUBs define (jobinheritlist.lub) carry no data.
    case LUA_TFUNCTION: return nullptr;
    default: throw std::runtime_error("Unsupported LUB value type");
    }
}

// Once the budget is spent the hook fires on every instruction, so a script
// that catches the error with pcall/xpcall fails again on its next
// instruction instead of running on (lua 5.1 ldebug.c luaG_traceexec calls
// the count hook when hookcount reaches 0; lua_sethook resets the count).
void execution_limit(lua_State* lua, lua_Debug*) {
    lua_sethook(lua, execution_limit, LUA_MASKCOUNT, 1);
    luaL_error(lua, "LUB instruction limit reached");
}

// Runs a library opener (luaopen_base, ...) protected: an unprotected
// lua_call would hit the Lua panic handler and exit() past every destructor.
void open_library(lua_State* lua, lua_CFunction open, const char* name) {
    lua_pushcfunction(lua, open);
    lua_pushstring(lua, name);
    if (lua_pcall(lua, 1, 0, 0)) throw std::runtime_error("Cannot open Lua library " + std::string(name) + ": " +
                                                           string_value(lua, -1));
}

// Caps the Lua heap. The instruction hook alone does not bound memory, e.g.
// repeated string doubling stays well inside the instruction budget.
struct HeapLimit {
    std::size_t used = 0;
    std::size_t limit = std::size_t{1} << 30;
};

void* limited_alloc(void* user, void* block, std::size_t old_size, std::size_t new_size) {
    auto& heap = *static_cast<HeapLimit*>(user);
    if (new_size == 0) {
        std::free(block);
        heap.used -= old_size;
        return nullptr;
    }
    if (new_size > old_size && new_size - old_size > heap.limit - heap.used) return nullptr;
    void* result = std::realloc(block, new_size);
    if (result) heap.used = heap.used - old_size + new_size;
    return result;
}

std::string input_bytes(const ro::GrfArchive* archive, const std::string& name) {
    if (archive) {
        const auto bytes = archive->read(name);
        if (!bytes) throw std::runtime_error("LUB path is absent from GRF: " + name);
        return {reinterpret_cast<const char*>(bytes->data()), bytes->size()};
    }
    std::ifstream input(ro_tools::utf8_path(name), std::ios::binary);
    if (!input) throw std::runtime_error("Cannot open LUB: " + name);
    std::string bytes{std::istreambuf_iterator<char>(input), std::istreambuf_iterator<char>()};
    if (input.bad()) throw std::runtime_error("Cannot read LUB: " + name);
    return bytes;
}

// --stub: every field of the table is this function, which does nothing.
int stub_call(lua_State*) { return 0; }
int stub_index(lua_State* lua) {
    lua_pushcfunction(lua, stub_call);
    return 1;
}

// --record NAME: a global function that keeps the arguments of every call
// (numbers and strings), for LUBs that hand their data to a client function
// from main() (twRO System/PetEvolutionCln.lub calls
// InsertEvolutionRecipeLGU and InsertPetAutoFeeding). Returns 1 like the
// client's functions (roBrowserLegacy src/DB/Pets/PetDatabase.js).
struct Recorder {
    std::string name;
    Json calls = Json::array();
};

// Recorded values in all calls of all recorders, like json_value's budget:
// the calls live outside the Lua heap, so HeapLimit does not bound them.
std::size_t record_budget = 4000000;

// Lua is compiled as C and raises errors with longjmp, so no C++ exception
// may leave this function and luaL_error may only run once every C++ object
// of the call has been destroyed. The failure text is a string literal.
int record_call(lua_State* lua) {
    const char* failure = nullptr;
    try {
        auto& recorder = *static_cast<Recorder*>(lua_touserdata(lua, lua_upvalueindex(1)));
        const int count = lua_gettop(lua);
        if (std::size_t(count) + 1 > record_budget) {
            failure = "LUB record limit reached";
        } else {
            record_budget -= std::size_t(count) + 1;
            Json args = Json::array();
            for (int i = 1; i <= count && !failure; ++i) {
                switch (lua_type(lua, i)) {
                case LUA_TNUMBER: {
                    const auto value = lua_tonumber(lua, i);
                    if (!std::isfinite(value)) failure = "Non-finite number passed to a recorded function";
                    else args.push_back(value);
                    break;
                }
                case LUA_TBOOLEAN: args.push_back(lua_toboolean(lua, i) != 0); break;
                case LUA_TSTRING: args.push_back(json_string(string_value(lua, i))); break;
                default: args.push_back(nullptr); break;
                }
            }
            if (!failure) recorder.calls.push_back(std::move(args));
        }
    } catch (const std::bad_alloc&) {
        failure = "Out of memory while recording a call";
    } catch (...) {
        failure = "Cannot record a call";
    }
    if (failure) return luaL_error(lua, "%s", failure);
    lua_pushnumber(lua, 1);
    return 1;
}

// --number VALUE: the whole text must be a finite number (std::stod alone
// accepts "12abc" and "inf").
double number_argument(const std::string& text) {
    std::size_t used = 0;
    double value = 0;
    try {
        value = std::stod(text, &used);
    } catch (const std::exception&) {
        used = 0;
    }
    if (text.empty() || used != text.size() || !std::isfinite(value)) {
        throw std::runtime_error("--number needs a finite number, got '" + text + "'");
    }
    return value;
}

} // namespace

// Trusted input only: Lua 5.1 does not verify bytecode, so a crafted LUB can
// corrupt memory regardless of the library and resource limits set below.
int main(int raw_argc, char** raw_argv) try {
    const auto argv = ro_tools::utf8_arguments(raw_argc, raw_argv);
    const auto argc = static_cast<int>(argv.size());
    const bool grf = argc > 1 && argv[1] == "--grf";
    const int first = grf ? 3 : 1;
    if (argc <= first) {
        std::cerr << "Usage: ro_lub_dump [--stub NAME | --record NAME | --number NAME VALUE]... INPUT.lub... | ro_lub_dump --grf ARCHIVE.grf [...] "
                     "PATH.lub...\n";
        return 2;
    }
    std::optional<ro::GrfArchive> archive;
    if (grf) {
        archive.emplace(ro_tools::utf8_path(argv[2]));
    }
    HeapLimit heap;
    std::unique_ptr<lua_State, decltype(&lua_close)> state(lua_newstate(limited_alloc, &heap), &lua_close);
    if (!state) throw std::runtime_error("Cannot create Lua state");
    auto* lua = state.get();
    // Data scripts run with an instruction limit and only the table helpers
    // of the base library (setmetatable, pairs, type, ...): twRO's
    // skillinfoz/jobinheritlist.lub calls setmetatable. Everything that
    // loads code, touches environments or prints is removed again.
    open_library(lua, luaopen_base, "");
    for (const char* name : {"dofile", "loadfile", "load", "loadstring", "getfenv", "setfenv", "collectgarbage",
                             "print", "newproxy", "gcinfo", "coroutine", "_VERSION"}) {
        lua_pushnil(lua);
        lua_setglobal(lua, name);
    }
    // The table, string and math libraries do no I/O and load no code;
    // twRO's enchant/enchantlist_f.lub calls table functions. Not exported.
    // Explicit types: libc++ (macOS) rejects pair{"x", luaopen_x}, which
    // deduces a function type instead of a function pointer.
    using Library = std::pair<const char*, lua_CFunction>;
    for (const auto& [name, open] : {Library{"table", luaopen_table}, Library{"string", luaopen_string},
                                     Library{"math", luaopen_math}}) {
        open_library(lua, open, name);
    }
    lua_sethook(lua, execution_limit, LUA_MASKCOUNT, 10000000);
    // --stub NAME: a global table whose fields are functions that do nothing,
    // for tables the game client provides (twRO skilltreeview.lub calls
    // JobSkillTab.ChangeSkillTabName). Not exported.
    std::unordered_set<std::string> stubs{"table", "string", "math"};
    std::vector<std::unique_ptr<Recorder>> recorders;
    for (int i = first; i < argc; ++i) {
        if (argv[i] == "--record") {
            if (i + 1 >= argc) throw std::runtime_error("--record needs a name");
            recorders.push_back(std::make_unique<Recorder>(Recorder{argv[i + 1]}));
            lua_settop(lua, 0);
            lua_pushlightuserdata(lua, recorders.back().get());
            lua_pushcclosure(lua, record_call, 1);
            lua_setglobal(lua, argv[i + 1].c_str());
            stubs.insert(argv[i + 1]);
            ++i;
            continue;
        }
        if (argv[i] == "--number") {
            // --number NAME VALUE: a global number the game client defines
            // (twRO enchantlist_f.lub reads MAX_SLOT_NUM and others).
            if (i + 2 >= argc) throw std::runtime_error("--number needs a name and a value");
            lua_pushnumber(lua, number_argument(argv[i + 2]));
            lua_setglobal(lua, argv[i + 1].c_str());
            i += 2;
            continue;
        }
        if (argv[i] == "--stub") {
            if (i + 1 >= argc) throw std::runtime_error("--stub needs a name");
            lua_settop(lua, 0);
            lua_newtable(lua);
            lua_newtable(lua);
            lua_pushcfunction(lua, stub_index);
            lua_setfield(lua, -2, "__index");
            lua_setmetatable(lua, -2);
            lua_setglobal(lua, argv[i + 1].c_str());
            stubs.insert(argv[i + 1]);
            ++i;
            continue;
        }
        lua_settop(lua, 0);
        const auto input = input_bytes(archive ? &*archive : nullptr, argv[i]);
        if (!std::string_view(input).starts_with("\x1bLua\x51")) {
            throw std::runtime_error("Expected Lua 5.1 binary chunk");
        }
        // One result: only a returned table is exported (below), and
        // LUA_MULTRET could fill the C stack the global walk then uses.
        if (luaL_loadbuffer(lua, input.data(), input.size(), "=LUB") || lua_pcall(lua, 0, 1, 0)) {
            throw std::runtime_error(string_value(lua, -1));
        }
    }

    if (!recorders.empty()) {
        lua_settop(lua, 0);
        lua_getglobal(lua, "main");
        if (lua_isfunction(lua, -1) && lua_pcall(lua, 0, 0, 0)) throw std::runtime_error(string_value(lua, -1));
        lua_settop(lua, 0);
    }

    Json output = Json::object();
    for (const auto& recorder : recorders) output[recorder->name] = recorder->calls;
    std::unordered_set<const void*> active;
    std::size_t budget = 4000000;
    if (!lua_checkstack(lua, 4)) throw std::runtime_error("LUB stack limit");
    lua_pushnil(lua);
    bool exported = !recorders.empty();
    while (lua_next(lua, LUA_GLOBALSINDEX)) {
        if (lua_type(lua, -2) == LUA_TSTRING && lua_istable(lua, -1) && string_value(lua, -2) != "_G" &&
            !stubs.contains(string_value(lua, -2))) {
            const auto name = string_value(lua, -2);
            output[json_key(name)] = json_value(lua, lua_gettop(lua), active, 0, budget);
            exported = true;
        }
        lua_pop(lua, 1);
    }
    if (!exported && lua_gettop(lua) > 0 && lua_istable(lua, 1)) {
        output["return"] = json_value(lua, 1, active, 0, budget);
        exported = true;
    }
    if (!exported) throw std::runtime_error("No LUB table exported");
    std::cout << output.dump() << '\n';
    return !std::cout;
} catch (const std::exception& error) {
    std::cerr << "ro_lub_dump: " << error.what() << '\n';
    return 1;
}
