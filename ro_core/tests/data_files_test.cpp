// The folders of an installed dist/ and of a source tree (ro/data_files.hpp).
#include "ro/data_files.hpp"
#include "ro/net.hpp"

#include <chrono>
#include <filesystem>
#include <fstream>
#include <iostream>
#include <stdexcept>
#include <string>

namespace fs = std::filesystem;
using namespace ro::data;

namespace {

void require(bool good, const std::string& what) {
    if (!good) throw std::runtime_error(what);
}

void put(const fs::path& file, const std::string& text = "x") {
    fs::create_directories(file.parent_path());
    std::ofstream(file, std::ios::binary) << text;
}

struct Folder {
    fs::path path = fs::temp_directory_path() /
                    ("ro_data_files_" + std::to_string(std::chrono::steady_clock::now().time_since_epoch().count()));
    ~Folder() {
        std::error_code error;
        fs::remove_all(path, error);
    }
};

} // namespace

int main() try {
    const Folder folder;
    // A folder with a space and Chinese: players have those.
    const auto root = folder.path / fs::path(u8"遊戲 資料夾") / "dist";

    // Beside the program, its parents, the working directory last.
    const auto program = bases(root / "studio" / "");
    require(program.size() == 5 && program[0] == root / "studio" && program[1] == root, "bases");
    require(program.back() == fs::current_path(), "the working directory comes last");
    require(bases({}).size() == 1, "without a program folder only the working directory");

    // Each older place is found, and the new one wins over it.
    const std::vector<fs::path> here{root};
    require(find_table(here, "pet_db.tsv").empty(), "nothing there");
    for (const char* place : {"protocol", "build", ".", "data/tables"}) {
        const auto file = (root / place / "pet_db.tsv").lexically_normal();
        put(file);
        require(find_table(here, "pet_db.tsv").lexically_normal() == file, std::string("found in ") + place);
    }
    require(find_table(program, "pet_db.tsv") == root / "data" / "tables" / "pet_db.tsv", "found from studio/");
    put(root / "data" / "tables" / ro::net::packet_length_file);
    require(ro::net::find_packet_lengths(here) == root / "data" / "tables" / ro::net::packet_length_file, "packet lengths");

    // A path of the other layout.
    const auto now = root / "data" / "tables" / "appearance_db.json", old = root / "appearance_db.json";
    require(moved(old) == old && moved({}).empty(), "neither there: as given");
    put(now);
    require(moved(old) == now && moved(now) == now, "the old path leads to the new place");
    fs::remove(now);
    put(old);
    require(moved(now) == old, "the new path leads to a flat folder");
    put(now);
    require(moved(old) == old, "what is there is taken as given");

    // Notes go to logs/, not among the tables; in a source tree they stay beside them.
    require(log_file(now, "a.tsv") == root / "logs" / "a.tsv", "installed");
    require(log_file("data/tables/x.tsv", "a.tsv") == fs::path(".") / "logs" / "a.tsv", "installed, relative");
    require(log_file(root / "build" / "x.tsv", "a.tsv") == root / "build" / "a.tsv", "source tree");

    // ro_client.ini.
    require(find_places(here).file.empty(), "no file");
    put(root / places_file, "\xEF\xBB\xBF# comment\r\ngrf = ..\\twro\r\n\r\ncity=\"E:/maps/a b.grf\"\r\nhd =\r\nmusic = x\r\nnonsense\r\n");
    const auto places = find_places(program);
    require(places.file == root / places_file, "found from studio/");
#ifdef _WIN32
    require(places.grf == root.parent_path() / "twro", "relative to the file");
    require(places.city == fs::path("E:/maps/a b.grf"), "absolute, in quotes");
#endif
    require(places.hd.empty() && places.mistakes == std::vector<std::string>{"music = x", "nonsense"}, "empty and unknown");
#ifdef _WIN32
    put(root / places_file, "grf = D:\\\xB9\x43\xC0\xB8\\twRO\r\nhd = E:/hd\r\n"); // saved in Big5
    const auto big5 = find_places(program);
    require(big5.grf.empty() && big5.hd == fs::path("E:/hd") && big5.mistakes.size() == 1 && big5.mistakes[0].ends_with("saved as UTF-8)"), "not UTF-8");
#endif
    std::cout << "data_files: ok\n";
    return 0;
} catch (const std::exception& error) {
    std::cerr << "data_files: " << error.what() << '\n';
    return 1;
}
