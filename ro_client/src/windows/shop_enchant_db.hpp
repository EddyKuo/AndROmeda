#pragma once

#include <cstdint>
#include <filesystem>
#include <map>
#include <string>
#include <utility>
#include <vector>

// The client tables the enchant, item reform and Laphine windows need, read
// from shop_enchant_db.tsv (tools/datagen/build_shop_enchant_db.py, made from twRO's
// enchant/enchantlist.lub, itemreform/itemreformsystem.lub and
// datainfo/lapine*.lub). roBrowserLegacy reads the same tables in
// src/DB/Items/ItemDatabase.js. Items are rathena item IDs.
struct ItemCount {
    std::uint32_t item = 0;
    std::uint32_t count = 0;
};

// tblLapineDdukddakBox.sources / tblLapineUpgradeBox.targets entry.
struct LaphineBox {
    std::uint32_t box = 0;
    int need_count = 0, refine_min = 0, refine_max = 0;
    int option_min = 0;     // upgrade only (NeedOptionNumMin)
    bool no_cards = false;  // upgrade only (NotSocketEnchantItem)
    std::string text;       // NeedSource_String
    std::vector<ItemCount> items; // synthesis: SourceItems (item, count); upgrade: TargetItems (count 0)
};

// ReformInfo entry.
struct ReformInfo {
    int key = 0;
    std::uint32_t base = 0, result = 0;
    int refine_min = 0, refine_max = 0, option_min = 0, change_refine = 0;
    bool empty_socket = false, keep_cards = false, keep_grade = false;
    std::vector<ItemCount> materials;
    std::vector<std::string> info; // InformationString lines (may hold ^RRGGBB colour codes)
};

struct EnchantSlot {
    int slot = 0;
    std::int64_t zeny = 0;
    int success_rate = 0; // of 100000
    std::vector<ItemCount> materials;
    std::map<int, int> grade_bonus;                                   // grade -> extra rate (of 100000)
    std::map<int, std::vector<std::pair<std::uint32_t, int>>> rates;  // grade -> (enchant, weight)
    struct Perfect {
        std::uint32_t item = 0;
        std::int64_t zeny = 0;
        std::vector<ItemCount> materials;
    };
    std::vector<Perfect> perfect;
    struct Upgrade {
        std::uint32_t item = 0, result = 0;
        std::int64_t zeny = 0;
        std::vector<ItemCount> materials;
    };
    std::vector<Upgrade> upgrade;
};

// Table[enchant id] of enchantlist.lub.
struct EnchantGroup {
    int id = 0;
    int min_refine = 0, min_grade = 0;
    bool random_options = true; // bApproveRandomOpt
    bool reset = false;
    int reset_rate = 0;
    std::int64_t reset_zeny = 0;
    std::string caution;
    std::vector<int> order;           // SlotOrder
    std::vector<std::uint32_t> targets;
    std::vector<ItemCount> reset_materials;
    std::map<int, EnchantSlot> slots;
};

class ShopEnchantDb {
public:
    // Missing file: everything stays empty (the windows then say so).
    void load(const std::filesystem::path& file);
    [[nodiscard]] bool loaded() const { return loaded_; }

    [[nodiscard]] const LaphineBox* synthesis(std::uint32_t box) const;
    [[nodiscard]] const LaphineBox* upgrade(std::uint32_t box) const;
    [[nodiscard]] const EnchantGroup* enchant(int id) const;
    // The ReformInfos an opener item offers (ReformItemList).
    [[nodiscard]] std::vector<const ReformInfo*> reforms(std::uint32_t opener) const;

private:
    bool loaded_ = false;
    std::map<std::uint32_t, LaphineBox> synthesis_, upgrade_;
    std::map<int, ReformInfo> reform_;
    std::multimap<std::uint32_t, int> reform_list_;
    std::map<int, EnchantGroup> enchant_;
};
