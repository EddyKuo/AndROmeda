#include "windows/command_table.hpp"

namespace command_table {

const std::vector<Category>& categories() {
    static const std::vector<Category> out{
        {"視窗",
         {{"navi", "導航"},
          {"worldmap", "世界地圖"},
          {"drops", "掉落物查詢"},
          {"gps", "GPS 自動尋路"},
          {"quest", "任務"},
          {"achievement", "成就"},
          {"bank", "銀行"},
          {"attendance", "簽到"},
          {"reputation", "聲望"},
          {"mail", "郵件"},
          {"cashshop", "商城"},
          {"roulette", "輪盤"},
          {"title", "稱號"},
          {"memorial", "副本"},
          {"battleground", "戰場"},
          {"emotion", "表情"},
          {"option", "設定"},
          {"graphics", "畫面設定"},
          {"plugin", "外掛"},
          {"help", "指令說明"}}},
        {"同伴",
         {{"pet", "寵物"}, {"homun", "生命體"}, {"merc", "傭兵"}, {"homai", "生命體自動戰鬥"}, {"mercai", "傭兵自動戰鬥"}}},
        {"隊伍・好友",
         {{"organize", "建立隊伍", true, "隊名"},
          {"invite", "邀請入隊", true, "名字"},
          {"leave", "離開隊伍"},
          {"partysetting", "隊伍設定"},
          {"friend", "加好友", true, "名字"},
          {"unfriend", "刪好友", true, "名字"},
          {"trade", "交易", true, "名字"},
          {"w", "悄悄話", true, "名字 內容"},
          {"viewequip", "查看裝備", true, "名字"}}},
        {"公會",
         {{"guildinfo", "公會資訊"},
          {"guild", "建立公會", true, "公會名"},
          {"guildinvite", "邀請入會", true, "名字"},
          {"gkick", "開除", true, "名字"},
          {"gleave", "退出公會"},
          {"gnotice", "公告", true, "標題|內容"},
          {"breakguild", "解散公會", true, "公會名"}}},
        {"聊天室・商店",
         {{"chatroom", "開聊天室", true, "標題"},
          {"roomleave", "離開聊天室"},
          {"vend", "開露天商店", true, "店名"},
          {"buystore", "開收購商店", true, "店名"},
          {"closeshop", "關閉商店"},
          {"search", "搜尋物品", true, "物品"}}},
        {"設定",
         {{"bgm", "背景音樂開關"},
          {"sound", "效果音開關"},
          {"aura", "光環簡化"},
          {"aura2", "光環開關"},
          {"fog", "霧開關"},
          {"snap", "攻擊時游標自動鎖定"},
          {"itemsnap", "撿物品時游標自動鎖定"},
          {"weather", "天氣", true, "模式"}}},
    };
    return out;
}

Pick pick(const Entry& entry) {
    if (entry.needs_arg) return {"/" + entry.command + " ", false};
    return {"/" + entry.command, true};
}

} // namespace command_table
