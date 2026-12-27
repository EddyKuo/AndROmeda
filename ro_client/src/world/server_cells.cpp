#include "world/server_cells.hpp"

#include <fstream>
#include <sstream>

std::size_t ServerCells::load(const std::filesystem::path& file) {
    maps_.clear();
    std::ifstream in(file);
    for (std::string line; std::getline(in, line);) {
        std::istringstream cells(line);
        std::string kind, name;
        if (!(cells >> kind >> name)) continue;
        if (kind == "map") {
            Map map;
            if (cells >> map.width >> map.height) maps_[name] = std::move(map);
        } else if (kind == "row") {
            Run run;
            const auto it = maps_.find(name);
            if (it != maps_.end() && cells >> run.y >> run.first >> run.last >> run.type) it->second.runs.push_back(run);
        }
    }
    return maps_.size();
}

std::size_t ServerCells::apply(const std::string& map, ro::GatMap& gat) const {
    const auto it = maps_.find(map);
    if (it == maps_.end() || it->second.width != gat.width() || it->second.height != gat.height()) return 0;
    std::size_t changed = 0;
    for (const auto& run : it->second.runs) {
        if (run.y >= gat.height()) continue;
        for (auto x = run.first; x <= run.last && x < gat.width(); ++x, ++changed) gat.set_terrain({x, run.y}, run.type);
    }
    return changed;
}
