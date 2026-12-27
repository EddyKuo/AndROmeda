// The program plugin_shell_test starts as a plugin. Writes what it saw into files in its own folder:
//   report MODE...   its arguments, stdin up to the end, the working folder; then prints stdin and exits 7
//   nest             starts itself as "sleep" outside of the launcher's sight and then sleeps
//   sleep            holds its own file open and sleeps
//   spam             prints until it is killed
//   speak            connects as stdin says, says plugin.hello, and writes what it hears to heard.txt until the end
#define NOMINMAX
#ifdef _WIN32
#include <winsock2.h>
#include <windows.h>
#include <shellapi.h>
#endif

#include <chrono>
#include <filesystem>
#include <fstream>
#include <iostream>
#include <iterator>
#include <string>
#include <thread>
#include <vector>

#ifdef _WIN32
int wmain(int argc, wchar_t** argv) {
    const std::filesystem::path self(argv[0]);
    const auto here = self.parent_path();
    const std::wstring mode = argc > 1 ? argv[1] : L"";
    const auto sleep_long = [] { std::this_thread::sleep_for(std::chrono::seconds(60)); };
    if (mode == L"report") {
        const std::string in((std::istreambuf_iterator<char>(std::cin)), std::istreambuf_iterator<char>());
        std::ofstream out(here / "report.txt", std::ios::binary);
        out << "cwd=" << (std::filesystem::equivalent(std::filesystem::current_path(), here) ? "plugin folder" : "other") << '\n';
        for (int i = 2; i < argc; ++i) {
            const auto text = std::filesystem::path(argv[i]).u8string();
            out << "arg=" << std::string(text.begin(), text.end()) << '\n';
        }
        out << "stdin=" << in;
        out << "command line has stdin's token=" << (std::wstring(GetCommandLineW()).find(L"secret") != std::wstring::npos) << '\n';
        DWORD handles = 0;
        GetProcessHandleCount(GetCurrentProcess(), &handles);
        // The number of the test's inheritable event, given as the last argument: must not reach that event.
        const auto foreign = reinterpret_cast<HANDLE>(std::stoull(argv[argc - 1]));
        SetEvent(foreign);
        out << "foreign handle=tried\n";
        out.close();
        std::cout << "out:" << in << std::flush;
        std::cerr << "err line\n" << std::flush;
        return 7;
    }
    if (mode == L"nest") {
        STARTUPINFOW startup{};
        startup.cb = sizeof startup;
        PROCESS_INFORMATION started{};
        std::wstring command = L"\"" + self.wstring() + L"\" sleep";
        if (!CreateProcessW(self.c_str(), command.data(), nullptr, nullptr, FALSE, DETACHED_PROCESS, nullptr, nullptr, &startup, &started)) return 3;
        CloseHandle(started.hThread);
        CloseHandle(started.hProcess);
        std::ofstream(here / "grandchild.txt") << started.dwProcessId;
        sleep_long();
    }
    if (mode == L"sleep") sleep_long();
    if (mode == L"speak") {
        std::string in;
        std::getline(std::cin, in);
        const auto value = [&](const std::string& key) { // of one flat JSON line without escapes
            auto at = in.find("\"" + key + "\":") + key.size() + 3;
            if (in[at] == '"') ++at;
            return in.substr(at, in.find_first_of("\",}", at) - at);
        };
        WSADATA wsa;
        WSAStartup(MAKEWORD(2, 2), &wsa);
        const SOCKET s = socket(AF_INET, SOCK_STREAM, 0);
        sockaddr_in to{};
        to.sin_family = AF_INET, to.sin_addr.s_addr = htonl(INADDR_LOOPBACK), to.sin_port = htons(u_short(std::stoi(value("port"))));
        if (connect(s, reinterpret_cast<sockaddr*>(&to), sizeof to) != 0) return 2;
        const auto hello = "{\"id\":1,\"cmd\":\"plugin.hello\",\"protocolVersion\":1,\"pluginId\":\"" + value("pluginId") + "\",\"token\":\"" + value("token") + "\"}\n";
        send(s, hello.data(), int(hello.size()), 0);
        std::ofstream heard(here / "heard.txt", std::ios::binary);
        char chunk[4096];
        for (int n; (n = recv(s, chunk, sizeof chunk, 0)) > 0;) {
            heard << std::string(chunk, std::size_t(n)) << std::flush;
            if (std::string(chunk, std::size_t(n)).find("plugin.shutdown") != std::string::npos) return 0;
        }
        return 3;
    }
    if (mode == L"spam") {
        for (;;) std::cout << std::string(1000, 'x') << '\n';
    }
    return 0;
}
#else
int main() { return 0; }
#endif
