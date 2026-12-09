// Runs ro_lub_dump (path in argv[1]) on Lua 5.1 chunks compiled here with the
// same ro_lua51 library: the sandbox limits and error paths of
// tools/src/lub_dump.cpp.

#include <chrono>
#include <cstdio>
#include <cstdlib>
#include <filesystem>
#include <fstream>
#include <iostream>
#include <iterator>
#include <stdexcept>
#include <string>
#ifndef _WIN32
#include <sys/wait.h>
#endif

extern "C" {
#include <lauxlib.h>
#include <lua.h>
}

namespace {

void require(bool passed, const std::string& message) {
    if (!passed) throw std::runtime_error(message);
}

int write_chunk(lua_State*, const void* data, std::size_t size, void* user) {
    static_cast<std::string*>(user)->append(static_cast<const char*>(data), size);
    return 0;
}

// Source -> binary chunk file, as the game's LUBs are.
std::filesystem::path compile(const std::filesystem::path& dir, const std::string& name, const std::string& source) {
    lua_State* lua = luaL_newstate();
    if (luaL_loadstring(lua, source.c_str())) {
        const std::string error = lua_tostring(lua, -1);
        lua_close(lua);
        throw std::runtime_error("compile " + name + ": " + error);
    }
    std::string bytes;
    lua_dump(lua, write_chunk, &bytes);
    lua_close(lua);
    const auto path = dir / (name + ".lub");
    std::ofstream(path, std::ios::binary).write(bytes.data(), std::streamsize(bytes.size()));
    return path;
}

struct Run {
    int status = 0;
    std::string output;
    double seconds = 0;
};

Run run(const std::filesystem::path& tool, const std::filesystem::path& dir, const std::string& args) {
    const auto out = dir / "out.json";
    std::string command = "\"" + tool.string() + "\" " + args + " > \"" + out.string() + "\" 2> \"" +
                          (dir / "err.txt").string() + "\"";
#ifdef _WIN32
    command = "\"" + command + "\""; // cmd /c strips one pair of outer quotes
#endif
    const auto start = std::chrono::steady_clock::now();
    Run result;
    result.status = std::system(command.c_str());
#ifndef _WIN32
    result.status = WIFEXITED(result.status) ? WEXITSTATUS(result.status) : -1;
#endif
    result.seconds = std::chrono::duration<double>(std::chrono::steady_clock::now() - start).count();
    std::ifstream input(out, std::ios::binary);
    result.output.assign(std::istreambuf_iterator<char>(input), std::istreambuf_iterator<char>());
    return result;
}

std::string quoted(const std::filesystem::path& path) { return "\"" + path.string() + "\""; }

} // namespace

int main(int argc, char** argv) try {
    require(argc == 2, "usage: ro_lub_dump_test PATH/TO/ro_lub_dump");
    const std::filesystem::path tool = argv[1];
    const auto dir = std::filesystem::temp_directory_path() / "ro_lub_dump_test";
    std::filesystem::create_directories(dir);

    // A plain table still exports.
    auto plain = run(tool, dir, quoted(compile(dir, "plain", "Data = { 1, 'a' }")));
    require(plain.status == 0, "plain table: exit " + std::to_string(plain.status));
    require(plain.output.find("\"Data\"") != std::string::npos, "plain table: Data missing");

    // pcall used to swallow the instruction-limit error and loop forever.
    auto spin = run(tool, dir,
                    quoted(compile(dir, "spin", "while true do pcall(function() while true do end end) end")));
    require(spin.status != 0, "pcall loop must fail");
    require(spin.seconds < 60, "pcall loop must stop at the instruction limit");
    auto spin_x = run(tool, dir,
                      quoted(compile(dir, "spin_x",
                                     "while true do xpcall(function() while true do end end, "
                                     "function(e) return e end) end")));
    require(spin_x.status != 0 && spin_x.seconds < 60, "xpcall loop must stop at the instruction limit");

    // error(nil) / error({}) leave a value lua_tolstring cannot convert
    // (was std::string(nullptr, 0)).
    require(run(tool, dir, quoted(compile(dir, "err_nil", "error(nil)"))).status == 1, "error(nil) exits 1");
    require(run(tool, dir, quoted(compile(dir, "err_table", "error({})"))).status == 1, "error({}) exits 1");

    // A non-ASCII global table name used to make json::dump throw (Lua \ddd
    // escapes are decimal: 200 201 = c8 c9).
    auto named = run(tool, dir, quoted(compile(dir, "named", "_G['\\200\\201'] = { 1 }")));
    require(named.status == 0, "non-ASCII global: exit " + std::to_string(named.status));
    require(named.output.find("\"bytes_hex:c8c9\"") != std::string::npos, "non-ASCII global key");

    // --record keeps booleans and rejects non-finite numbers.
    auto recorded = run(tool, dir,
                        "--record Put " + quoted(compile(dir, "record", "function main() Put(true, 2, 'x') end")));
    require(recorded.status == 0, "record: exit " + std::to_string(recorded.status));
    require(recorded.output.find("[[true,2.0,\"x\"]]") != std::string::npos, "record keeps booleans: " +
                                                                                 recorded.output);
    require(run(tool, dir, "--record Put " + quoted(compile(dir, "record_inf", "function main() Put(1/0) end")))
                    .status == 1,
            "record rejects inf");

    // --number takes only a whole finite number.
    const auto uses_number = quoted(compile(dir, "number", "Data = { MAX }"));
    require(run(tool, dir, "--number MAX 3 " + uses_number).status == 0, "--number 3");
    require(run(tool, dir, "--number MAX 3abc " + uses_number).status == 1, "--number 3abc");
    require(run(tool, dir, "--number MAX inf " + uses_number).status == 1, "--number inf");

    std::filesystem::remove_all(dir);
    std::cout << "lub_dump tests passed\n";
    return 0;
} catch (const std::exception& error) {
    std::cerr << "FAILED: " << error.what() << '\n';
    return 1;
}
