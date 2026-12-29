#include "plugins/plugin_permissions.hpp"

#include <array>
#include <utility>

namespace client::plugins {

std::string permission_label(std::string_view name) {
    static constexpr std::pair<std::string_view, std::string_view> labels[]{
        {"read.self", "讀取自己的狀態"},
        {"read.world", "讀取周圍的角色與怪物"},
        {"read.bag", "讀取背包與手推車"},
        {"read.skills", "讀取技能"},
        {"read.party", "讀取隊伍"},
        {"query.catalog", "查詢物品、怪物資料"},
        {"query.path", "查詢地形與路徑"},
        {"ui.panel", "顯示自己的面板"},
        {"ui.map_overlay", "在地圖上畫標記"},
        {"command.local", "增加本機指令"},
        {"input.binding", "增加快捷鍵"},
        {"store.own", "存自己的設定檔"},
        {"control.acquire", "接手操作角色"},
        {"act.session.login", "登入與選伺服器"},
        {"act.char.select", "選擇角色"},
        {"act.char.create", "建立角色"},
        {"act.move", "移動、坐下、復活"},
        {"act.attack", "攻擊"},
        {"act.skill", "施放技能"},
        {"act.item", "使用物品"},
        {"act.pickup", "撿物品"},
        {"act.equip", "更換裝備"},
        {"act.companion", "指揮寵物、生命體、傭兵"},
        {"act.party", "組隊、邀請與答覆邀請"},
        {"act.navigate", "跨地圖導航"},
        {"act.dialog", "與 NPC 對話"},
        {"act.shop.buy", "向 NPC 買東西"},
        {"act.shop.sell", "賣東西給 NPC"},
        {"act.shop.repair", "修理裝備"},
        {"act.refine", "精煉、插卡"},
        {"act.storage.deposit", "存入倉庫"},
        {"act.storage.withdraw", "從倉庫取出"},
        {"act.allocate.stat", "分配素質點數"},
        {"act.allocate.skill", "分配技能點數"},
    };
    for (const auto& [known, label] : labels) {
        if (known == name) return std::string(label);
    }
    return std::string(name);
}

bool high_risk(std::string_view name) {
    return name.starts_with("act.shop.") || name.starts_with("act.storage.") || name.starts_with("act.allocate.") ||
           name == "act.char.create" || name == "act.dialog" || name == "act.refine";
}

} // namespace client::plugins
