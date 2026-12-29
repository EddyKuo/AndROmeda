#pragma once

#include <cstdint>
#include <filesystem>
#include <map>
#include <set>
#include <string>
#include <vector>

// ui_partials.tsv (tools/datagen/build_ui_partials.py): item descriptions and slot
// counts (System/iteminfo_new.lub), map sign names (System/mapInfo.lub), the
// Private Airship tables (System/PrivateAirplane_True.lub), the forging
// material notes (data/metalprocessitemlist.txt) and the texts of the random
// options (datainfo/addrandomoptionnametable.lub).
class PartialsDb {
public:
    struct Item {
        int slots = 0;
        std::string name, resource, description;            // identified
        std::string unid_name, unid_resource, unid_description;
    };
    struct MapSign {
        bool notify = false;      // notifyEnter
        std::string background;   // backgroundBmp (display_mapname/<name>.png)
        std::string main_title, sub_title, display;
    };

    // Returns the number of rows read (0 when the file is missing).
    std::size_t load(const std::filesystem::path& file);
    [[nodiscard]] bool loaded() const { return loaded_; }

    [[nodiscard]] const Item* item(std::uint32_t id) const;
    // By map name with or without ".gat" / ".rsw".
    [[nodiscard]] const MapSign* map(const std::string& name) const;
    [[nodiscard]] const std::string* process(std::uint32_t item) const;
    // The text of a random option with %d for its value ("ATK + %d%%"); empty when unknown.
    [[nodiscard]] std::string option(int index) const;

    // PrivateAirship.js / DB/Map/PrivateAirship.js: empty tables let every map pass.
    std::set<std::string> airship_start, airship_end;
    std::vector<std::uint32_t> airship_items;

private:
    bool loaded_ = false;
    std::map<std::uint32_t, Item> items_;
    std::map<std::string, MapSign> maps_;
    std::map<std::uint32_t, std::string> process_, options_;
};

// A map name as the tables hold it: lower case, no extension
// (DB/Map/PrivateAirship.js normalize).
[[nodiscard]] std::string map_stem_lower(const std::string& name);
