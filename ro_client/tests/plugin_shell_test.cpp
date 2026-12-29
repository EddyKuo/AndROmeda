// plugins: the parts around the host core that touch files and processes (262 §2, §3).
//   plugin_shell_test PATH-OF-ro_plugin_child
#include "fake_plugin_host.hpp"
#include "plugins/plugin_consent.hpp"
#include "plugins/plugin_instances.hpp"
#include "plugins/plugin_log.hpp"
#include "plugins/plugin_manifest.hpp"
#include "plugins/plugin_overlay.hpp"
#include "plugins/plugin_permissions.hpp"
#include "plugins/plugin_policy.hpp"
#include "plugins/plugin_process.hpp"
#include "plugins/plugin_settings.hpp"
#include "plugins/private_file.hpp"

#include <algorithm>
#include <chrono>
#include <cmath>
#include <fstream>
#include <functional>
#include <iostream>
#include <iterator>
#include <thread>

#ifdef _WIN32
#define NOMINMAX
#include <windows.h>
#include <aclapi.h>
#endif

namespace fs = std::filesystem;
using namespace client::plugins;
using client::control::Json;

namespace {

int failures = 0;
void require(bool ok, const std::string& what) {
    if (!ok) std::cerr << "FAIL: " << what << '\n', ++failures;
}

std::string read(const fs::path& file) {
    std::ifstream in(file, std::ios::binary);
    return {std::istreambuf_iterator<char>(in), std::istreambuf_iterator<char>()};
}
void write(const fs::path& file, const std::string& text) {
    fs::create_directories(file.parent_path());
    std::ofstream(file, std::ios::binary) << text;
}
bool eventually(const std::function<bool()>& done, int seconds = 20) {
    const auto end = std::chrono::steady_clock::now() + std::chrono::seconds(seconds);
    while (!done()) {
        if (std::chrono::steady_clock::now() > end) return false;
        std::this_thread::sleep_for(std::chrono::milliseconds(10));
    }
    return true;
}
bool has(const std::string& text, const std::string& part) { return text.find(part) != std::string::npos; }

Json good_manifest(const std::string& id) {
    return *Json::parse(R"({"id":")" + id + R"(","name":"測試外掛","version":"1.2.3",
        "client_api":{"major":1,"min_minor":0},"executable":{"windows":"bin/child.exe"},"args":["report"],
        "permissions":["read.self"],"optional_permissions":["act.move"]})");
}

void manifests(const fs::path& root) {
    const auto folder = root / "ro-test";
    write(folder / "bin" / "child.exe", "x");
    write(root / "outside.exe", "x");
    write(folder / "bin" / "script.bat", "x");
    std::string why;
    const auto parse = [&](const Json& json) {
        why.clear();
        return parse_manifest(json.dump(), folder, &why);
    };
    const auto good = parse(good_manifest("ro-test"));
    require(good && good->id == "ro-test" && good->entrypoint == "bin/child.exe" && good->name == "測試外掛" &&
                good->args == std::vector<std::string>{"report"} && good->permissions == std::vector<std::string>{"read.self"} &&
                good->optional_permissions == std::vector<std::string>{"act.move"},
            "a good manifest: " + why);

    {
        // Names that came later stand apart, so that an older client can pass over them; this one does the same with those
        // it does not know.
        auto json = good_manifest("ro-test");
        json.set("newer_permissions", Json(Json::Array{Json("act.refine"), Json("act.of.tomorrow"), Json("act.move")}));
        const auto newer = parse(json);
        require(newer && newer->optional_permissions == std::vector<std::string>{"act.move", "act.refine"}, "newer permissions: " + why);
    }
    const auto refused = [&](const char* key, Json value, const std::string& what) {
        auto json = good_manifest("ro-test");
        json.set(key, std::move(value));
        require(!parse(json) && !why.empty(), "refused with a reason: " + what);
    };
    const auto exe = [](const std::string& path) { return Json(Json::Object{{"windows", Json(path)}}); };
    refused("executable", exe("../outside.exe"), "an entry point above the folder");
    refused("executable", exe("bin/../../outside.exe"), "an entry point above the folder, through bin");
    refused("executable", exe("bin\\..\\..\\outside.exe"), "the same with backslashes");
    refused("executable", exe(path_utf8(root / "outside.exe")), "an absolute path");
    refused("executable", exe("/Windows/System32/cmd.exe"), "a rooted path");
    refused("executable", exe("\\\\server\\share\\a.exe"), "a network path");
    refused("executable", exe("C:child.exe"), "a path relative to a drive");
    refused("executable", exe("bin/child.exe:stream.exe"), "an alternate data stream");
    refused("executable", exe("bin/missing.exe"), "a program that is not there");
    refused("executable", exe("bin/script.bat"), "a script");
    refused("executable", exe("bin/child.exe "), "a trailing space");
    refused("executable", exe(""), "no program");
    refused("executable", Json("bin/child.exe"), "a program that is not an object");
    refused("id", Json("Ro Test"), "an id with a space");
    refused("id", Json("../x"), "an id that is a path");
    refused("id", Json("con"), "a device name as id");
    refused("id", Json("com1"), "another device name as id");
    refused("id", Json(std::string(33, 'a')), "a long id");
    refused("name", Json("a\nb"), "a line break in the name");
    {
        // By hand: Json::dump mends a character that is cut in two.
        auto text = good_manifest("ro-test").dump();
        text.replace(text.find("1.2.3"), 5, "1.2.3\xff");
        why.clear();
        require(!parse_manifest(text, folder, &why) && !why.empty(), "refused with a reason: text that is not UTF-8");
    }
    refused("version", Json("1"), "a short version");
    refused("client_api", Json(Json::Object{{"major", Json(2)}, {"min_minor", Json(0)}}), "a newer client API");
    refused("client_api", Json(Json::Object{{"major", Json(1)}, {"min_minor", Json(9)}}), "a later minor of the client API");
    refused("permissions", Json(Json::Array{Json("act.char.delete")}), "a permission that does not exist");
    refused("permissions", Json("read.self"), "permissions that are not a list");
    refused("optional_permissions", Json(Json::Array{Json(1)}), "a permission that is not text");
    refused("newer_permissions", Json(Json::Array{Json(1)}), "a newer permission that is not text");
    refused("args", Json(Json::Array{Json("a\nb")}), "a line break in an argument");
    refused("args", Json(Json::Array{Json(std::string(2000, 'a'))}), "a long argument");
    {
        Json::Array many;
        for (int i = 0; i < 40; ++i) many.push_back(Json("a"));
        refused("args", Json(many), "too many arguments");
    }
    require(!parse_manifest("{", folder, &why) && !why.empty(), "refused: not JSON");
    require(!parse_manifest(std::string(max_manifest_bytes + 1, ' '), folder, &why) && has(why, "64"), "refused: too large");
    std::error_code link;
    fs::create_directory_symlink(root, folder / "up", link); // needs a right that many accounts lack
    if (!link) refused("executable", exe("up/outside.exe"), "a link that leads out of the folder");

    // A scan: the good ones by id, the bad ones with reasons, other folders ignored.
    const auto plugins = root / path_from("外掛 資料夾");
    for (const char* id : {"zeta", "alpha"}) {
        write(plugins / id / "plugin.json", good_manifest(id).dump());
        write(plugins / id / "bin" / "child.exe", "x");
    }
    write(plugins / "renamed" / "plugin.json", good_manifest("alpha").dump());
    write(plugins / "renamed" / "bin" / "child.exe", "x");
    write(plugins / path_from("壞掉") / "plugin.json", "{}");
    write(plugins / "notes" / "readme.txt", "x");
    const auto scan = scan_plugins(plugins);
    require(scan.manifests.size() == 2 && scan.manifests[0].id == "alpha" && scan.manifests[1].id == "zeta", "the good ones, by id");
    require(scan.bad.size() == 2 && std::ranges::all_of(scan.bad, [](const BadPlugin& b) { return !b.reason.empty(); }),
            "the bad ones with their reasons");
    require(std::ranges::find(scan.bad, "壞掉", &BadPlugin::folder) != scan.bad.end(), "a Chinese folder name is reported whole");
    const auto none = scan_plugins(root / "nowhere");
    require(none.manifests.empty() && none.bad.empty(), "no plugins folder: nothing, no error");

    for (const auto& name : known_permissions()) require(permission_label(name) != name, "a label for " + name);
    require(high_risk("act.shop.buy") && high_risk("act.storage.withdraw") && high_risk("act.char.create") && !high_risk("read.bag"),
            "what is high risk");
}

void logs(const fs::path& root) {
    Redactor redact({"secret-token", ""});
    std::string out = redact.feed("a secret-token b sec");
    out += redact.feed("ret-tok");
    out += redact.feed("en c secret-tomato secret");
    out += redact.finish();
    require(out == "a <hidden> b <hidden> c secret-tomato secret", "a secret cut across pieces is blanked: " + out);

    const auto file = root / "logs" / path_from("外掛.log");
    {
        RotatingLog log(file, 100, 3);
        for (int i = 0; i < 12; ++i) log.write(std::string(49, char('a' + i)) + "\n");
    }
    const auto numbered = [&](const char* n) { return path_from(path_utf8(file) + n); };
    require(read(file) == std::string(49, 'k') + "\n" + std::string(49, 'l') + "\n", "the newest file holds the newest text");
    require(fs::file_size(numbered(".1")) == 100 && fs::file_size(numbered(".2")) == 100 && !fs::exists(numbered(".3")),
            "two older files, none beyond");
    RotatingLog nowhere({}, 100, 3);
    nowhere.write("x"); // --no-prefs: no file, no crash
}

#ifdef _WIN32
bool running(DWORD pid) {
    const HANDLE process = OpenProcess(SYNCHRONIZE, FALSE, pid);
    if (!process) return false;
    const bool out = WaitForSingleObject(process, 0) == WAIT_TIMEOUT;
    CloseHandle(process);
    return out;
}

void processes(const fs::path& root, const fs::path& child) {
    const auto folder = root / path_from("外掛 程式") / "ro-test";
    fs::create_directories(folder / "bin");
    fs::copy_file(child, folder / "bin" / "child.exe");
    SECURITY_ATTRIBUTES inherit{sizeof inherit, nullptr, TRUE};
    const HANDLE foreign = CreateEventW(&inherit, TRUE, FALSE, nullptr);

    Manifest manifest;
    manifest.id = "ro-test", manifest.version = "1.0.0", manifest.entrypoint = "bin/child.exe", manifest.folder = folder;
    ConnectInfo info{4321, "secret-0123456789", "instance", "ro-test", "0.1.0", "assets"};
    const auto log_folder = root / "logs";
    const auto launcher = make_launcher(log_folder);
    std::string error;

    manifest.args = {"report", "空 格", "quo\"te", "back\\slash\\", "", "& echo %PATH%", std::to_string(reinterpret_cast<std::uintptr_t>(foreign))};
    {
        // The child reports its own folder, bin/, not the plugin's: the working folder is the plugin's.
        auto process = launcher->launch(manifest, info, error);
        require(process != nullptr, "started: " + error);
        if (!process) return;
        require(eventually([&] { return !process->alive(); }), "the child ends by itself");
        require(process->exit_code() == 7, "its exit code");
        require(eventually([&] { return has(read(log_folder / "ro-test.log"), "err line"); }), "its output reaches the log");
    }
    const auto report = read(folder / "bin" / "report.txt");
    require(has(report, "stdin=" + connect_line(info)), "the connection details on stdin, then its end: " + report);
    require(has(report, "arg=空 格\narg=quo\"te\narg=back\\slash\\\narg=\narg=& echo %PATH%\n"), "arguments arrive unchanged: " + report);
    require(has(report, "command line has stdin's token=0"), "the token is not on the command line");
    // The child signalled that handle number. An inherited one would be this event; the number may also belong
    // to an event of the child's own, so what its SetEvent returned says nothing.
    require(has(report, "foreign handle=tried") && WaitForSingleObject(foreign, 0) == WAIT_TIMEOUT, "other handles stay here");
    CloseHandle(foreign);
    const auto log = read(log_folder / "ro-test.log");
    require(!has(log, "secret-") && has(log, "<hidden>") && has(log, "out:"), "the log without the token: " + log);
    const auto told = Json::parse(connect_line(info));
    require(told && (*told)["port"].as_number() == 4321 && (*told)["token"].as_string() == info.token &&
                (*told)["instanceId"].as_string() == "instance" && (*told)["pluginId"].as_string() == "ro-test",
            "the line on stdin is JSON");

    const auto grandchild = [&]() -> DWORD {
        const auto file = folder / "bin" / "grandchild.txt";
        fs::remove(file);
        std::string text;
        return eventually([&] { return !(text = read(file)).empty(); }) ? DWORD(std::stoul(text)) : 0;
    };
    manifest.args = {"nest"};
    {
        auto process = launcher->launch(manifest, info, error);
        const auto pid = grandchild();
        require(pid && running(pid) && process->alive() && process->exit_code() == -1, "a child with a child of its own");
        process->kill();
        require(eventually([&] { return !running(pid) && !process->alive(); }, 5), "kill() ends both");
    }
    {
        auto process = launcher->launch(manifest, info, error);
        const auto pid = grandchild();
        require(pid && running(pid), "again");
        process.reset();
        require(eventually([&] { return !running(pid); }, 5), "both end with the Process object");
    }
    manifest.args = {"spam"};
    {
        auto process = launcher->launch(manifest, info, error);
        std::this_thread::sleep_for(std::chrono::milliseconds(300));
        const auto begin = std::chrono::steady_clock::now();
        process.reset();
        require(std::chrono::steady_clock::now() - begin < std::chrono::seconds(5), "ending one that never stops printing");
    }
    std::uintmax_t bytes = 0;
    for (const auto& entry : fs::directory_iterator(log_folder)) bytes += entry.file_size();
    require(bytes <= 3 * 1024 * 1024 + 1000, "the log stays limited");
    manifest.entrypoint = "bin/none.exe";
    error.clear();
    require(!launcher->launch(manifest, info, error) && !error.empty(), "a program that is not there: an error, no crash");
}

// The file's only entry is this user, and nothing is inherited.
bool only_mine(const fs::path& file) {
    PACL acl = nullptr;
    PSECURITY_DESCRIPTOR descriptor = nullptr;
    PSID owner = nullptr;
    if (GetNamedSecurityInfoW(file.c_str(), SE_FILE_OBJECT, DACL_SECURITY_INFORMATION | OWNER_SECURITY_INFORMATION, &owner, nullptr, &acl,
                              nullptr, &descriptor)) {
        return false;
    }
    SECURITY_DESCRIPTOR_CONTROL control = 0;
    DWORD revision = 0;
    GetSecurityDescriptorControl(descriptor, &control, &revision);
    HANDLE token = nullptr;
    OpenProcessToken(GetCurrentProcess(), TOKEN_QUERY, &token);
    alignas(TOKEN_USER) unsigned char buffer[sizeof(TOKEN_USER) + SECURITY_MAX_SID_SIZE];
    DWORD size = 0;
    GetTokenInformation(token, TokenUser, buffer, sizeof buffer, &size);
    CloseHandle(token);
    void* ace = nullptr;
    const bool ok = (control & SE_DACL_PROTECTED) && acl && acl->AceCount == 1 && GetAce(acl, 0, &ace) &&
                    static_cast<ACE_HEADER*>(ace)->AceType == ACCESS_ALLOWED_ACE_TYPE &&
                    EqualSid(&static_cast<ACCESS_ALLOWED_ACE*>(ace)->SidStart, reinterpret_cast<TOKEN_USER*>(buffer)->User.Sid);
    LocalFree(descriptor);
    return ok;
}
#endif

void instances(const fs::path& root) {
    const auto folder = root / path_from("執行 中") / "instances";
    const auto pid = std::to_string(own_pid());
    ConnectInfo info{55, "tok", "abc", "ro-test", "0.1.0", "a"};
    std::string error;
    {
        InstanceFiles files(folder, {}, "main", "abc");
        InstanceInfo seen;
        files.update(seen, 0);
        const auto file = folder / (pid + ".json");
        auto json = Json::parse(read(file));
        require(json && (*json)["hostPid"].as_number() == own_pid() && (*json)["instanceTag"].as_string() == "main" &&
                    (*json)["characterName"].is_null() && (*json)["level"].is_null() && (*json)["connectFile"].is_null(),
                "before the login the character is null, not empty: " + read(file));
        require(files.offer(info, error), "offered: " + error);
        const auto connection = folder / (pid + ".connect");
        require(read(connection) == connect_line(info), "the connection file");
#ifdef _WIN32
        require(only_mine(connection) && only_mine(file), "readable by this user only");
#endif
        seen.character = "測試", seen.level = 99;
        files.update(seen, 100);
        require((*Json::parse(read(file)))["characterName"].is_null(), "not written again within half a second");
        files.update(seen, 600);
        json = Json::parse(read(file));
        require((*json)["characterName"].as_string() == "測試" && (*json)["level"].as_number() == 99 &&
                    (*json)["connectFile"].as_string() == path_utf8(fs::absolute(connection)),
                "then with the character and where to connect");
        require(!has(read(file), "tok\""), "without the token");
        files.withdraw();
        files.set_attached(true);
        files.update(seen, 1200);
        json = Json::parse(read(file));
        require(!fs::exists(connection) && (*json)["attached"].as_bool() && (*json)["connectFile"].is_null(), "attached: no more connection file");
        require(files.offer(info, error) && fs::exists(connection), "offered again after the connection ended");
        require((*json)["ownPlugins"].is_array() && (*json)["ownPlugins"].as_array().empty(), "nothing was started by this client itself");
        files.set_own({"ro-test"});
        files.update(seen, 1800);
        require((*Json::parse(read(file)))["ownPlugins"].as_array().at(0).as_string() == "ro-test", "a program outside sees that a copy runs already");
        const auto request = folder / (pid + ".attach");
        require(!files.take_request(), "nobody asks");
        write(request, R"({"plugin":"ro-test"})");
        require(files.take_request() == "ro-test" && !fs::exists(request) && !files.take_request(), "a request is given once");
        write(request, "{");
        require(!files.take_request() && !fs::exists(request), "a damaged one is dropped");
        write(request, R"({"plugin":"ro-test"})"); // left when the client ends
    }
    std::string left;
    for (const auto& entry : fs::directory_iterator(folder)) {
        const auto name = path_utf8(entry.path().filename());
        // A virus scanner renames a file that is being deleted to "123.JSON.tmp" for a moment (seen here); the
        // client's own names are in lower case.
        if (name != pid + ".JSON.tmp" && name != pid + ".CONNECT.tmp") left += " " + name;
    }
    require(left.empty(), "nothing left when the client ends:" + left);
#ifdef _WIN32
    { // Somebody reads the file at the very moment the client removes it.
        const auto held = folder / "held.txt";
        write(held, "x");
        const HANDLE reader = CreateFileW(held.c_str(), GENERIC_READ, FILE_SHARE_READ, nullptr, OPEN_EXISTING, 0, nullptr);
        std::thread later([&] {
            std::this_thread::sleep_for(std::chrono::milliseconds(15));
            CloseHandle(reader);
        });
        require(remove_file(held) && !fs::exists(held), "removed once the reader lets go");
        later.join();
    }
#endif
    {
        const auto wanted = root / path_from("接 頭") / "ipc.json";
        InstanceFiles files({}, wanted, {}, "abc"); // --no-prefs --plugin-attach FILE
        files.update({}, 0);
        files.refuse("ro-test");
        const auto json = Json::parse(read(wanted));
        require(json && (*json)["refused"].as_bool() && !json->has("token") && !json->has("port"), "a refusal in the connection file");
        require(files.offer(info, error) && read(wanted) == connect_line(info), "overwritten once the player allows it after all");
    }
    require(!fs::exists(root / path_from("接 頭") / "ipc.json"), "and removed at the end");
    for (const bool other_file : {false, true}) { // --plugin-ipc-file: the launcher's folder goes too, unless it is still used
        const auto own = root / "own folder";
        {
            InstanceFiles files({}, own / "connect.json", {}, "abc");
            files.remove_folder_at_end();
            std::string error;
            require(files.offer(info, error), "offered in the launcher's folder");
            if (other_file) std::ofstream(own / "client.log") << "x";
        }
        require(fs::exists(own) == other_file && !fs::exists(own / "connect.json"), "an empty folder of the launcher is removed");
    }
    InstanceFiles none({}, {}, {}, "abc");
    none.update({}, 0);
    require(!none.offer(info, error) && !error.empty(), "no place for a connection file: refused");

    for (const char* name : {"11.json", "11.connect", "11.json.11.tmp", "12.json", "notes.json", "11.txt", "99999999999.json"}) write(folder / name, "{}");
    require(remove_stale_instances(folder, [](std::uint32_t p) { return p == 12; }) == 3, "three files of the dead client");
    require(fs::exists(folder / "12.json") && fs::exists(folder / "notes.json") && fs::exists(folder / "11.txt"), "the others stay");
    require(client_alive(own_pid()), "this process is alive");
    require(remove_stale_instances(root / "nowhere") == 0, "no folder: nothing to do");
}

void settings(const fs::path& root) {
    const auto file = root / path_from("設定") / "preferences.plugins.json";
    SettingsFile store(file);
    require(store.load().granted.empty() && store.load().limits.max_total == 0, "no file: nothing allowed, nothing to spend");
    HostSettings some;
    some.granted["ro-test"] = {"read.self", "act.shop.buy"};
    some.limits = {5000, 123456789012, 100};
    some.spent["k1"] = 4200;
    store.save(some);
    const auto back = store.load();
    require(back.granted == some.granted && back.spent == some.spent && back.limits.max_per_purchase == 5000 &&
                back.limits.max_total == 123456789012 && back.limits.min_zeny_left == 100,
            "kept");
    require(std::distance(fs::directory_iterator(file.parent_path()), fs::directory_iterator()) == 1, "no temporary file left");
    const auto text = read(file);
    for (const std::string& bad : {std::string(), std::string("{"), text.substr(0, text.size() / 2), std::string(R"({"version":2})"),
                                   std::string(R"({"version":1,"granted":[],"limits":{},"spent":{}})"),
                                   std::string(R"({"version":1,"granted":{},"limits":{"maxPerPurchase":-1,"maxTotal":0,"minZenyLeft":0},"spent":{}})"),
                                   std::string(R"({"version":1,"granted":{"a":["read.self"]},"limits":{"maxPerPurchase":1,"maxTotal":1,"minZenyLeft":0}})")}) {
        write(file, bad);
        const auto loaded = store.load();
        require(loaded.granted.empty() && loaded.limits.max_total == 0 && loaded.spent.empty(), "a damaged file allows nothing: " + bad);
    }
    write(file, R"({"version":1,"granted":{"ro-test":["read.self","act.from.the.future"]},"limits":{"maxPerPurchase":0,"maxTotal":0,"minZenyLeft":0},"spent":{}})");
    require(store.load().granted.at("ro-test") == std::set<std::string>{"read.self"}, "an unknown permission is dropped");
    SettingsFile memory({});
    memory.save(some);
    require(memory.load().granted.empty(), "--no-prefs keeps nothing");
}

void policy() {
    const std::string good = R"({"version":1,"plugin":"ro-agent","source":"設定.yaml","permissions":["read.self","act.shop.buy","act.from.the.future"],)"
                             R"("limits":{"maxPerPurchase":20000,"maxTotal":null,"minZenyLeft":5},"allowActive":true})";
    const auto told = parse_policy(good);
    require(told && told->plugin == "ro-agent" && told->source == "設定.yaml" && told->permissions == std::set<std::string>{"read.self", "act.shop.buy"} &&
                told->limits == client::game_api::Limits{20000, client::game_api::unlimited_zeny, 5} && told->allow_active,
            "what the player wrote; no limit is a number of its own; an unknown permission is dropped");
    const auto with = [&](const std::string& from, const std::string& to) {
        auto text = good;
        const auto at = text.find(from);
        require(at != std::string::npos, "in the text: " + from);
        return parse_policy(at == std::string::npos ? text : text.replace(at, from.size(), to));
    };
    const auto quiet = with(R"(,"allowActive":true)", "");
    require(quiet && !quiet->allow_active, "asked in the game unless it says otherwise");
    for (const auto& [from, to] : std::vector<std::pair<std::string, std::string>>{
             {"{", ""}, {R"("version":1)", R"("version":2)"}, {R"("ro-agent")", R"("../x")"}, {R"("設定.yaml")", R"("")"}, {R"(["read.self")", R"([7,"read.self")"},
             {R"("maxPerPurchase":20000,)", ""}, {R"("maxTotal":null,)", ""}, {R"(,"minZenyLeft":5)", ""}, {R"("minZenyLeft":5)", R"("minZenyLeft":null)"},
             {"20000", "-1"}, {"20000", "1.5"}, {"20000", R"("20000")"}, {"20000", "2e15"}, {R"("allowActive":true)", R"("allowActive":1)"}}) {
        require(!with(from, to), "a mistake allows nothing: " + from + " -> " + to);
    }
    require(!parse_policy(""), "an empty file");
}

// Two clients use one file. Each writes only what changed in it, or the last one to save would bring a
// revoked permission back and hand spent zeny out again.
void shared_settings(const fs::path& root) {
    const auto file = root / "shared.plugins.json";
    HostSettings begin;
    begin.granted["bot"] = {"read.self", "act.shop.buy"};
    begin.limits = {100, 1000, 0};
    begin.spent["a"] = 10;
    SettingsFile(file).save(begin);
    SettingsFile one(file), two(file);
    auto first = one.load(), second = two.load();
    first.granted["bot"].erase("act.shop.buy"); // revoked here
    first.spent["a"] += 200;
    one.save(first);
    second.granted["bot"].insert("act.move");
    second.spent["b"] = 50;
    two.save(second);
    auto now = SettingsFile(file).load();
    require(now.granted["bot"] == std::set<std::string>{"read.self", "act.move"}, "what one client revoked stays revoked, what the other allowed is kept");
    require(now.spent["a"] == 210 && now.spent["b"] == 50, "each one's spending counts");
    second.spent["a"] += 5; // it still thinks 10
    second.limits = {7, 8, 9};
    two.save(second);
    first.spent["a"] += 1;
    one.save(first);
    now = SettingsFile(file).load();
    require(now.spent["a"] == 216 && now.limits.max_per_purchase == 7 && now.limits.max_total == 8 && now.limits.min_zeny_left == 9, "added up; the limits last set count");
    first.spent.clear(); // a new budget
    one.save(first);
    now = SettingsFile(file).load();
    require(!now.spent.contains("a") || now.spent["a"] == 5, "started again");
    require(now.spent["b"] == 50, "the other client's own is not lost");
    write(file, "{");
    first.granted["bot"].insert("act.item");
    one.save(first);
    require(SettingsFile(file).load().granted["bot"] == std::set<std::string>{"read.self", "act.item"}, "a damaged file is replaced by what this client knows");
    // A newer client wrote the file: this one cannot read it, and what it knew is still there for the newer one.
    const std::string newer = R"({"version":2,"granted":{"bot":["read.self"]},"spent":{"bot:1":900}})";
    write(file, newer);
    SettingsFile older(file);
    auto kept = older.load();
    require(kept.granted.empty(), "a newer file allows nothing");
    kept.granted["bot"] = {"read.self"};
    older.save(kept);
    auto aside = file;
    aside += ".unreadable";
    require(read_small_file(aside, 4096) == newer, "the file that could not be read is kept beside the new one");
    require(SettingsFile(file).load().granted["bot"] == std::set<std::string>{"read.self"}, "and the new one is used");
}

void consent() {
    Manifest manifest;
    manifest.id = "a", manifest.name = "A", manifest.version = "1.0.0", manifest.folder = path_from("外掛/a");
    manifest.permissions = {"read.self", "act.move"}, manifest.optional_permissions = {"act.shop.buy", "act.item"};
    auto other = manifest;
    other.id = "b";
    const std::vector<Manifest> manifests{manifest, other};
    FakePluginHost host;
    host.rows.resize(2);
    host.rows[0].id = "a", host.rows[1].id = "b";

    const auto asks = consent_asks(manifests, host.plugins(), {"a", "nothing", "a"});
    require(asks.size() == 1 && asks[0].folder == path_utf8(manifest.folder) && asks[0].required.size() == 2 && asks[0].optional.size() == 2 &&
                !asks[0].optional[0].on && asks[0].optional[1].on,
            "asked once, only for what was requested; a high-risk optional one is off, an ordinary one on");
    std::string refused;
    {
        Consent question(asks, host, [&](const std::string& id) { refused = id; });
        require(question.visible() && question.ask().id == "a", "asked");
        question.toggle(0);
        question.refuse();
        require(!question.visible() && host.calls.empty() && refused == "a", "refused: nothing granted, nothing started");
        question.allow();
        require(host.calls.empty(), "an answer without a question does nothing");
    }
    {
        Consent question(consent_asks(manifests, host.plugins(), {"a", "b"}), host);
        question.toggle(1), question.toggle(1);
        question.toggle(0), question.toggle(0);
        question.toggle(7);
        question.allow();
        require(host.calls == std::vector<std::string>{"a act.shop.buy off", "a act.item on", "a read.self on", "a act.move on", "start a"},
                "allowed with one of two optional ones, then started; no limit touched");
        require(question.visible() && question.ask().id == "b", "the next plugin has its own question");
    }
    require(consent_asks(manifests, host.plugins(), {"a"}).empty(), "a saved grant is not asked again");
    auto newer = manifests;
    newer[0].permissions.push_back("act.dialog");
    const auto again = consent_asks(newer, host.plugins(), {"a"});
    require(again.size() == 1 && again[0].required.size() == 3 && again[0].optional[1].on && !again[0].optional[0].on,
            "a manifest that requires more asks again, with the ticks as saved");
}

ro::GatMap flat_map(std::uint32_t w, std::uint32_t h) {
    std::vector<std::byte> bytes(14 + std::size_t(w) * h * 20); // "GRAT" 1.2, sizes, then four heights and a type per cell
    const char magic[]{'G', 'R', 'A', 'T', 1, 2};
    for (std::size_t i = 0; i < 6; ++i) bytes[i] = std::byte(magic[i]);
    bytes[6] = std::byte(w), bytes[10] = std::byte(h);
    return ro::GatMap(bytes);
}

void overlay() {
    const auto marks = read_marks(*Json::parse(R"([
        {"shape":"cell","x":3,"y":4,"tone":"good","label":"目標"},
        {"shape":"circle","x":5,"y":5,"radius":2.5},
        {"shape":"path","cells":[[1,1],[2,1],["x",1],[3],[3,2]],"tone":"warn"},
        {"shape":"cell","x":-1,"y":4}, {"shape":"cell","x":1.5,"y":4}, {"shape":"star","x":1,"y":1},
        {"shape":"circle","x":1,"y":1,"radius":-1}, {"shape":"path","cells":[]}, 7, null])"));
    require(marks.size() == 3, "three understood marks, the rest left out: " + std::to_string(marks.size()));
    if (marks.size() != 3) return;
    require(marks[0].label == "目標" && marks[2].cells.size() == 3 && marks[2].x == 3 && marks[2].y == 2, "their contents");
    require(read_marks(Json()).empty() && read_marks(Json("x")).empty(), "null: no marks");
    Json::Array many(1000, (*Json::parse(R"([{"shape":"cell","x":1,"y":1}])")).as_array()[0]);
    require(read_marks(Json(many)).size() == max_marks, "a limit on marks");
    auto big = *Json::parse(R"([{"shape":"circle","x":1,"y":1,"radius":1e30}])");
    require(read_marks(big)[0].radius == max_radius, "a limit on the radius");
    std::string label;
    for (int i = 0; i < 60; ++i) label += "字";
    Json one;
    one.set("shape", "cell").set("x", 1).set("y", 1).set("label", label);
    const auto cut = read_marks(Json(Json::Array{one}))[0].label;
    require(cut.size() == 96 && cut == label.substr(0, 96), "a long label is cut between characters");

    const auto map = flat_map(10, 10);
    const auto square = mark_triangles(map, marks[0], 5);
    require(square.size() == 6, "a cell is one quad");
    for (const auto& v : square) require(v[0] > 15 && v[0] < 20 && v[2] > 20 && v[2] < 25, "inside its cell");
    for (const auto& v : mark_triangles(map, marks[1], 5)) {
        const float r = std::hypot(v[0] - 27.5f, v[2] - 27.5f) / 5;
        require(r > 2.2f && r < 2.6f, "a ring at its radius");
    }
    require(!mark_triangles(map, marks[2], 5).empty(), "a path is drawn");
    Mark outside;
    outside.x = 500, outside.y = 500;
    require(mark_triangles(map, outside, 5).empty() && !label_place(map, outside, 5), "nothing outside the map");
    const auto place = label_place(map, marks[0], 5);
    require(place && (*place)[0] == 17.5f && (*place)[2] == 22.5f, "the label over the cell's middle");
}

} // namespace

int main(int argc, char** argv) {
    const auto root = fs::absolute("plugin_shell_test_files");
    fs::remove_all(root);
    fs::create_directories(root);
    try {
        manifests(root / "m");
        logs(root / "l");
        instances(root / "i");
        settings(root / "s");
        shared_settings(root / "s");
        policy();
        consent();
        overlay();
#ifdef _WIN32
        require(argc > 1, "the child program's path is given");
        if (argc > 1) processes(root / "p", argv[1]);
#else
        (void)argc, (void)argv;
#endif
    } catch (const std::exception& error) {
        require(false, std::string("exception: ") + error.what());
    }
    std::error_code ignored;
    fs::remove_all(root, ignored);
    if (failures) return 1;
    std::cout << "plugin_shell_test: all passed\n";
    return 0;
}
