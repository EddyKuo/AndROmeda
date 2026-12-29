#include "windows/shop_enchant_db.hpp"

#include "locale/message_texts.hpp"

#include <fstream>
#include <sstream>

namespace {

std::vector<std::string> split(const std::string& line) {
    std::vector<std::string> out;
    std::size_t at = 0;
    while (true) {
        const auto tab = line.find('\t', at);
        out.push_back(line.substr(at, tab == std::string::npos ? std::string::npos : tab - at));
        if (tab == std::string::npos) break;
        at = tab + 1;
    }
    return out;
}

// build_shop_enchant_db.py escapes tabs, newlines and backslashes.
std::string unescape(const std::string& s) {
    std::string out;
    for (std::size_t i = 0; i < s.size(); ++i) {
        if (s[i] == '\\' && i + 1 < s.size()) {
            const char c = s[++i];
            out += c == 'n' ? '\n' : c == 't' ? '\t' : c;
        } else {
            out += s[i];
        }
    }
    return out;
}

long long number(const std::vector<std::string>& f, std::size_t i) {
    if (i >= f.size()) return 0;
    try {
        return std::stoll(f[i]);
    } catch (...) {
        return 0;
    }
}

} // namespace

void ShopEnchantDb::load(const std::filesystem::path& file) {
    std::ifstream in(file, std::ios::binary);
    if (!in) return;
    std::string line;
    while (std::getline(in, line)) {
        if (!line.empty() && line.back() == '\r') line.pop_back();
        const auto f = split(line);
        if (f.size() < 2) continue;
        const auto& kind = f[0];
        const auto n = [&](std::size_t i) { return number(f, i); };
        if (kind == "lapsys" || kind == "lapupg") {
            auto& box = (kind == "lapsys" ? synthesis_ : upgrade_)[std::uint32_t(n(1))];
            box.box = std::uint32_t(n(1));
            box.need_count = int(n(2));
            box.refine_min = int(n(3));
            box.refine_max = int(n(4));
            if (kind == "lapupg") {
                box.option_min = int(n(5));
                box.no_cards = n(6) != 0;
                box.text = f.size() > 7 ? unescape(f[7]) : std::string{};
            } else {
                box.text = f.size() > 5 ? message_texts::in_chinese(unescape(f[5])) : std::string{};
            }
        } else if (kind == "lapsys_src") {
            synthesis_[std::uint32_t(n(1))].items.push_back({std::uint32_t(n(2)), std::uint32_t(n(3))});
        } else if (kind == "lapupg_tgt") {
            upgrade_[std::uint32_t(n(1))].items.push_back({std::uint32_t(n(2)), 0});
        } else if (kind == "reform") {
            auto& r = reform_[int(n(1))];
            r.key = int(n(1));
            r.base = std::uint32_t(n(2));
            r.result = std::uint32_t(n(3));
            r.refine_min = int(n(4));
            r.refine_max = int(n(5));
            r.option_min = int(n(6));
            r.empty_socket = n(7) != 0;
            r.change_refine = int(n(8));
            r.keep_cards = n(9) != 0;
            r.keep_grade = n(10) != 0;
        } else if (kind == "reform_mat") {
            reform_[int(n(1))].materials.push_back({std::uint32_t(n(2)), std::uint32_t(n(3))});
        } else if (kind == "reform_info") {
            reform_[int(n(1))].info.push_back(f.size() > 2 ? unescape(f[2]) : std::string{});
        } else if (kind == "reform_list") {
            reform_list_.emplace(std::uint32_t(n(1)), int(n(2)));
        } else if (kind.starts_with("enchant")) {
            auto& g = enchant_[int(n(1))];
            g.id = int(n(1));
            if (kind == "enchant") {
                g.min_refine = int(n(2));
                g.min_grade = int(n(3));
                g.random_options = n(4) != 0;
                g.reset = n(5) != 0;
                g.reset_rate = int(n(6));
                g.reset_zeny = n(7);
                g.caution = f.size() > 8 ? unescape(f[8]) : std::string{};
            } else if (kind == "enchant_order") {
                g.order.push_back(int(n(2)));
            } else if (kind == "enchant_target") {
                g.targets.push_back(std::uint32_t(n(2)));
            } else if (kind == "enchant_reset_mat") {
                g.reset_materials.push_back({std::uint32_t(n(2)), std::uint32_t(n(3))});
            } else {
                auto& s = g.slots[int(n(2))];
                s.slot = int(n(2));
                if (kind == "enchant_slot") {
                    s.zeny = n(3);
                    s.success_rate = int(n(4));
                } else if (kind == "enchant_slot_mat") {
                    s.materials.push_back({std::uint32_t(n(3)), std::uint32_t(n(4))});
                } else if (kind == "enchant_bonus") {
                    s.grade_bonus[int(n(3))] = int(n(4));
                } else if (kind == "enchant_rate") {
                    s.rates[int(n(3))].push_back({std::uint32_t(n(4)), int(n(5))});
                } else if (kind == "enchant_perfect") {
                    s.perfect.push_back({std::uint32_t(n(3)), n(4), {}});
                } else if (kind == "enchant_perfect_mat") {
                    for (auto& p : s.perfect) {
                        if (p.item == std::uint32_t(n(3))) p.materials.push_back({std::uint32_t(n(4)), std::uint32_t(n(5))});
                    }
                } else if (kind == "enchant_upgrade") {
                    s.upgrade.push_back({std::uint32_t(n(3)), std::uint32_t(n(4)), n(5), {}});
                } else if (kind == "enchant_upgrade_mat") {
                    for (auto& u : s.upgrade) {
                        if (u.item == std::uint32_t(n(3))) u.materials.push_back({std::uint32_t(n(4)), std::uint32_t(n(5))});
                    }
                }
            }
        }
    }
    loaded_ = true;
}

const LaphineBox* ShopEnchantDb::synthesis(std::uint32_t box) const {
    const auto found = synthesis_.find(box);
    return found == synthesis_.end() ? nullptr : &found->second;
}

const LaphineBox* ShopEnchantDb::upgrade(std::uint32_t box) const {
    const auto found = upgrade_.find(box);
    return found == upgrade_.end() ? nullptr : &found->second;
}

const EnchantGroup* ShopEnchantDb::enchant(int id) const {
    const auto found = enchant_.find(id);
    return found == enchant_.end() ? nullptr : &found->second;
}

std::vector<const ReformInfo*> ShopEnchantDb::reforms(std::uint32_t opener) const {
    std::vector<const ReformInfo*> out;
    const auto [first, last] = reform_list_.equal_range(opener);
    for (auto it = first; it != last; ++it) {
        if (const auto found = reform_.find(it->second); found != reform_.end()) out.push_back(&found->second);
    }
    return out;
}
