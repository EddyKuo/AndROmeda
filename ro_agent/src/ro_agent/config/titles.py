"""A short Chinese name for every key of the settings, for the console: 「回城的負重（return_weight_pct）」.

The key stays beside it, since that is what the player writes in the file. A key that means different things in two
places has the name of the place before it. ``tests/unit/shown/test_titles.py`` asks for one for each key.
"""

from __future__ import annotations

import re
from collections.abc import Sequence
from functools import cache
from typing import Any, Final

from ro_agent.config.walk import child_hint, model_of
from ro_agent.rules import map_names

_ROWS: Final = """
# What stands at the top of a file
config 主要設定
mode 執行方式
Loot.mode 撿不撿
Identify.carry 放大鏡帶幾個
home 補給的城
character 角色
goal 何時停止
break_schedule 休息時段
kill_steal 搶怪
lock_map 練功地圖
fallback_areas 備用練功區
auto_use 自動使用
auto_use_defaults 內建的自動使用
recovery_items 補血與解狀態的道具
sit_auto 坐下休息
teleport_auto 緊急瞬移
teleport_search 瞬移找怪
leave_map 何時換地圖
loot 撿東西
when_poor 錢不夠時
town_service 回城整補
companions 寵物與夥伴
party_follow 跟隨隊長
party 組隊練功
quest_goals 追蹤的任務
job_change 轉職
build 流派
route 練功路線
aim 要經驗還是錢
exp_quests 討伐任務
eden_quests 伊甸園任務
story_quests 劇情任務
job_quests 轉職任務
growth_plan 配點順序
styles 各流派的內容
server_features 伺服器功能
safety 意外處理
timeouts 等待時間
includes 引入的打法檔
encounter 打王設定
danger_casts 王的危險技能
summon_rules 小怪處理
combat 戰鬥方式
buffs 輔助技能
status_cure_skills 解除狀態的技能
party_skills 對隊友的技能
combo_skills 連段技能
attack_skills 攻擊技能
equip_rules 換裝規則
mount_and_mech 坐騎與魔導機甲
monsters 怪物
items 物品
quest 任務

# Switches and names that many parts have
enabled 開關
name 名稱
skill 技能
level 技能等級
GearRow.level 幾級起要
GearRow.until 用到幾級
GearRow.item 哪一件
item 道具
map 地圖
npc NPC 位置
rules 規則
status 有這個狀態
missing 沒有這個狀態
off 暫停這一條
min 少於幾個就補
keep 帶幾個出門
buy_to 買到幾個
max_price 最高單價
zeny_pct 花費上限
weight_pct 占負重上限
enchant 防具附魔
levels 等級範圍
start 開始時間
end 結束時間
days 星期幾
use 用道具
cast 放技能
do 做什麼

# When to use what
hp_below HP 低於
hp_above HP 高於
sp_below SP 低於
sp_above SP 高於
ap_above AP 高於
ap_below AP 低於
spirits_at_least 氣球至少
spirits_below 氣球少於
forbid_mount 騎著這些時不用
require_mount 騎著這些才用
only_when_safe 沒有怪貼身才用
only_when_fighting 戰鬥中才用
min_aggressives 幾隻怪在打你
never_use 不用的道具
never_cast 不放的技能
never_do 不做的事
until 做到什麼程度
friend_hp_below 隊友 HP 低於
friend_dead 隊友倒下
friend_missing 隊友沒有的狀態
friend_roles 隊友的職責
cooldown_sec 間隔秒數
keep_at_least 至少留幾個
min_hp_after 用完 HP 至少剩
min_sp_after 用完 SP 至少剩
min_ap_after 用完 AP 至少剩
max_cast_sec 詠唱上限
or_else 接在上一條之後
mine 玩家自己寫的
after_skills 先試補血技能

# Potions and what one drinks in a fight
potions 補血藥水
first_trip_pct 第一趟的份量
keep_after_death 復活後留幾瓶
eat_found 吃撿到的食物
never_eat 不吃的食物
boosts 加速與補 SP 藥水
speed 加速藥水種類
carry 帶幾瓶
syrups 藍色糖漿瓶數
syrups_by_hand 會普攻的帶幾瓶糖漿
foe_sp_below 打任務怪喝糖漿的 SP
foe_syrups 留給任務怪的糖漿

# The cart
cart 手推車
refill_to_bag 從手推車補貨
put_loot_when_bag_weight_above 戰利品放手推車的負重
potions_hp_times 從手推車拿藥水的時機
bag_min 身上少於幾個就拿
bag_keep 拿到幾個

# The character
fallback_names 備用名稱
create_if_missing 自動建立角色
preferred_slot 角色格
race 種族
sex 性別
hair_style 髮型
hair_color 髮色

# How it fights
preferred_distance 理想距離
max_distance 開打距離
kite_when_closer_than 太近就後退
sit_for_skills 坐著等 SP 放技能
auto_ammo 彈藥順序
ammo_optional 沒彈藥也打
basic_attack_fallback 改用普攻
kite_pause_sec 後退後先打幾秒
cornered_sec 沒路退時打幾秒
when_status_active 有這些狀態才用
when_status_missing 沒有這些狀態才用
min_safe_hits 至少打中幾隻
not_monsters 不對這些怪用
target_elements 目標屬性
target_races 目標種族
target_sizes 目標體型
target_hp_above 目標 HP 高於
target_hp_below 目標 HP 低於
target_dead 對倒地隊友
target_status_missing 目標沒有的狀態
target_roles 對象的職責
dist_range 距離範圍
center 中心座標
radius 範圍格數
use_learned_max 用最高等級
learned_at_least 學到幾級才用
base_level_at_least Base 幾級以後才用
after_skill 接在哪一招之後
fight_along 夥伴一起打
pet 寵物
homunculus 生命體
mercenary 傭兵

# Bosses
boss 王
skills 技能清單
response 反應方式
defend_skills 防禦技能
allow_maps 適用地圖
rally_point 集合點
retreat_on_healer_dead 補師倒地就撤退
when_weapon_broken 武器損壞時
for_skills 用這些技能前
right_hand 右手裝備
left_hand 左手裝備
when_threatening_support 威脅補師時才用
override_priority 小怪優先度

# Quests
gear 裝備
EdenQuests.gear 訓練課程
learn_skills 自己去學任務技能
lessons 教學任務
boards 看板任務
from_zeny 有多少錢才出發
max_min 最多做幾分鐘
max_deaths 倒下幾次就停
try_again_hours 幾小時後再試
never 不做的任務
chapters 做哪幾章
errands 每日跑腿
done 自己做過的
better_by_pct 要多賺幾 %
levels_above 怪物等級上限
max_hit_pct 一下的傷害上限
potion_zeny_pct 藥水花費上限
outgrown_levels 超過幾級就不打
auto_turn_in 自動回報
to 轉成
at_job_level Job 幾級去轉
at_base_level Base 幾級去轉
from_job 原本的職業
options 對話選項
max_fails 失敗幾次就停
rest_until_pct 試煉前休息到
rest_min 試煉前休息上限
trial_potions 試煉的藥水量
boss_potions 打任務王的藥水量
boss_wings 找任務王的翅膀
boss_drink_below 打任務王時補血的 HP
wait_for_wing_min 存回程翅膀的時間
next_place_min 沒收穫就換地方

# Where it hunts
search_timeout_sec 找不到怪的秒數
min_stay_sec 至少待幾秒
waypoints 巡邏點
avoid_zones 禁區
retreat_point 撤退點
polygon 多邊形範圍
attack_mode 接戰方式
check_line_of_sight 檢查障礙物
respect_other_parties 不搶怪
allow_target_switch 可以換目標
max_chase_cells 追怪上限
give_up_after_misses 幾次沒中就放棄
max_hostiles 圍攻上限
detour_times 繞路上限
close_cells 近處的格數
switch_points 換目標的門檻
fight_on_the_way_sec 路上打幾秒
search_sec 找怪幾秒後提示
deaths 死幾次就換地圖
deaths_on_my_map 指定地圖死幾次就停
most_deaths_an_hour 一小時最多死幾次
potions_last_min 藥水撐不到幾分鐘
money_lasts_min 錢撐不到幾分鐘
levels_before_return 升幾級再回去
try_again_min 幾分鐘後再試
stay_min 至少再待幾分鐘

# Gear that is bought
per_trip 一趟換幾件
better_weapon_pct 武器要好幾 %
better_armour_pct 防具要好幾 %
save_for_better_pct 為更好的存錢
other_towns_from_level 幾級起去別的城買
fetch_weapon_times 專程買武器的門檻
card_slot_points 卡片洞的分數
sell_eden_gear 賣掉伊甸園裝備
effect_points 特殊效果的分數

# When it stops
then 接著的方案
base_level Base 等級
job_level Job 等級
max_minutes 最多幾分鐘
max_zeny_spent 花費上限
kill_counts 擊殺目標
collect_items 撿取目標
zeny Zeny 目標
stock 存量目標

# Points
stat_targets 素質順序
skill_targets 技能順序
stat 素質
like 照哪個流派打
maps 每個等級的地圖
points 素質和技能點法
OwnStyle.gear 裝備目標
avoid 不主動打的怪
arrows 帶哪些箭
stats 素質點法
slot 裝備部位
GearRow.refine 精煉到多少

# Pets and the like
auto_feed 自動餵食
feed_hunger_below 飢餓度低於
sync_ignore_monsters 不打禁打怪
rest_hp_below 收回的 HP

# What is carried, bought and sold
each 每樣東西
pickup 撿取規則
max_price_pct 價格上限
ammo_zeny_pct 彈藥花費上限
wings_zeny_pct 翅膀花費上限
default_excess 其他戰利品
equipment 沒穿的裝備
supplies 隨身補給
refine 精煉
craft 製作裝備
forge 自己打造
Craft.npc 請 NPC 做
brew 自己做藥水
old_pharmacist 藍草換成藥水
max_zeny 做一件最多花費
goals 照裝備清單準備
goal_max_hours 一件最多打幾小時
goal_max_hours_third 三轉以後一件最多打幾小時
RefineCare.weapon 武器精煉到幾
armour 防具精煉到幾
beyond_safe 衝過安全值
tries_per_trip 一趟最多幾次
pays_back_hours 幾小時內回本
cards 插卡片
prefer 最想插的卡片
CardCare.never 不要插的卡片
CardCare.points 一張算幾點
skill_items 技能的消耗品
identify 鑑定
craft_arrows 製作箭矢
sell_whitelist 可以賣的
sell_others 其他都賣
sell_others_below_zeny 錢少就全賣
groups 分類
clear_storage 清倉庫
light_bag 少帶一點補給
own_arrows 專用箭最少幾支
own_arrows_first 第一趟專用箭幾支
other_arrows 別種箭帶幾支
fly_wings_pct 蒼蠅翅膀占負重
fly_wings_least 蒼蠅翅膀至少可帶
more_supplies_weight_pct 多帶補給的負重
casts 帶幾次的份量
excess 多出來的
default 沒列出的
priority_categories 最先撿的種類
priority_items 最先撿的物品
skip_items 不撿的物品
zeny_per_weight 每重量至少值多少
take_all_below_pct 背包空時全撿
leave_below_zeny 有錢後不撿便宜的
last_slot_zeny 最後幾格留給值錢的
by_worth 看價值撿
min_free_slots 背包留幾格

# Each monster
policy 對待方式
teleport 遇到就瞬移
threat_weight 威脅權重
min_base_level Base 幾級才打
min_hp HP 多少才打
min_sp SP 多少才打
interrupt_cast 打斷詠唱
default_policy 沒列出的怪
default_threat_weight 沒列出的威脅權重
attack_looters 先打會撿東西的怪
priority_order 攻擊順序
ignore_list 禁打名單
ignore_remove 從禁打名單移除

# Mounts
dismount_cash_halter_in_combat 戰鬥時下商城坐騎
warg_policy 騎狼的做法
min_fuel 燃料不足
pause_heat_skills_when_overheated 過熱時停用武器
auto_repair_below 機甲修復的 HP

# The party
leader 隊長
members 隊員
place 集合地點
wait_min 集合等幾分鐘
share_items 分配撿到的東西
home_together 一起回城
wait_for_member_sec 等隊員幾秒
hurt_pct 隊員受傷就等
behind_cells 隊員落後就等
alone_min 自己先練幾分鐘
wait_for_healer_sec 等補師幾秒
no_kill_sec 沒打倒怪就移動
leader_name 隊長名稱
distance_range 跟隨距離
lost_leader_wait_sec 隊長不見等幾秒
assist_leader 幫隊長打
protect_members 優先保護
boss_cells 離王幾格

# When something goes wrong
keep_going 自動繼續
resume_after_sec 你操作後幾秒接手
login_again 自動重新登入
retry_times 重試次數
on_death 死亡時
wait_for_raise_sec 等復活幾秒
max_deaths_in_30_min 半小時死亡上限
heal_wait_min 城裡回血幾分鐘
on_storage_full 倉庫滿時
longest_retry_sec 最久隔幾秒重試

# What the server has
auto_loot 自動撿取
tw_warper 免費傳送師
drop_rate 掉寶倍率
novice_academy 新手學院

# Sitting down
hp_enter HP 低於就坐
hp_exit HP 到這裡就起來
sp_enter SP 低於就坐
sp_exit SP 到這裡就起來
only_when_needed 沒藥水才坐
always 一低就坐
instead_of_items 用坐下代替藥水

# Wings
prefer_skill 先用瞬間移動
min_threat_weight 威脅到多少
single_hit_damage 一下的傷害
on_deadly_blow 下一擊會死
critical_below 快死的 HP
heal_anyway_below 不留 SP 也要補血
scratch_pct 傷害太小不管
scratch_pct_on_the_way 路上傷害太小不管
after_sec 幾秒找不到怪
longest_walk_sec 最多走幾秒
no_saving_above 錢多就不省翅膀
trip_from 專程買翅膀的門檻
keep_sp 留多少 SP
use_wings 用蒼蠅翅膀
free_wings 用新手送的翅膀
keep_wings 留幾個翅膀

# Pace
tick_interval_sec 判斷間隔
move_unstuck_sec 卡住幾秒換路
wait_loot_after_kill_sec 等掉落物幾秒
pickup_giveup_sec 撿不到就放棄

# The town
save_map 存檔點地圖
return_weight_pct 回城的負重
resume_weight_pct 出城的負重
min_zeny_reserve 保留的錢
max_fare 傳送費上限
storage_npc 倉庫 NPC
shop_npc 商店 NPC
more_shops 其他商店
goods 商店的貨
gear_shops 裝備店
far_armouries 別城的武器店
repair_npc 修裝 NPC
auto_storage 自動存領倉
auto_sell_whitelist 自動賣東西
auto_repair 自動修裝
hunt_min 打算打幾分鐘
potions_left_times 藥水剩多少回城
potions_left_pct 藥水剩幾 % 回城
room_for_loot_pct 留給戰利品的負重
rent_mount 租坐騎
potions_worth_min 藥水值不值得回城
wing_if_walk_sec 用蝴蝶翅膀的路程
repair_zeny 修裝費

# How much, how far, how often: what the program went by before it could be written
things_worth_a_trip 幾樣東西才去賣
least_loot_pct 空位最少留多少
light_below_pct 多輕就不必存倉
go_home_for_zeny 撿不下多少就回城
go_home_for_min 撿不下幾分鐘收入
nearly_full_pct 多滿算快滿
roomy_slots 幾樣以內不挑
purse_part 錢的幾分之一不撿
first_trip_hp_times 第一趟帶幾倍血量
carry_hp_times 最少和最多帶幾倍
spare_hp_times 多帶幾倍備用
room_pct 空位留給藥水的份
saving_zeny 存錢時當自己多窮
cheap_first_above_pct 多少血以上喝便宜的
eat_below_pct 血少於多少就吃
eat_sp_below_pct 魔力少於多少就吃
sp_zeny 補魔力值多少錢
food_weight_pct 食物占負重幾 %
food_counts_pct 食物抵多少藥水
small_change_zeny 小錢不限比例
worth_hp_pct 買多少才值得去
buff_casts 輔助技能帶幾次
below 剩幾支就做
keep_ahead 先存多少支的材料
levels_ahead 看到後面幾級
least_gain_zeny 多賺多少才做
brew_per_trip 一趟最多做幾瓶
brew_least_gain_zeny 多賺多少才配藥
brew_tools 一次買幾組瓶子
shop_hp_times 買藥時身上留幾倍
clear_storage_zeny 整疊值多少才領
clear_storage_kinds 一次領幾種來賣
leftover_pct 賣不掉的多重才存
ammo_from_storage 從倉庫領幾支箭
quiver_below 剩幾支就開箭筒
boss_ready_pct 帶多少藥水就出發
boss_zeny_pct 打王藥水花多少錢
boss_syrups 打王帶幾瓶糖漿
boss_keep_wings 打王留幾個翅膀
boss_hostiles 打王時圍攻上限
boss_crowd 王旁邊幾隻就飛走
boss_lost_hp_times 掉幾倍血就飛走
boss_wings_zeny 錢少就省著用翅膀
search_wings 找一隻怪的翅膀
way_wings 任務路上的翅膀
wild_wings 危險地圖的翅膀
search_threat 找怪時多危險才飛
skill_max_min 學技能最多幾分鐘
skill_max_deaths 學技能倒下幾次
skill_until_level 快轉生就不學了
unsold_wings 找怪翅膀留幾個
least_attack 武器至少多幾點
least_defence 防具至少多幾點
other_town_pct 別城武器要多好
other_town_attack 別城武器多幾點
rich_times 錢是價錢幾倍算多
rich_pct 錢多時要多好
rich_attack 錢多時多幾點
fetch_weapon_attack 專程買要多幾點
strong_weapon_times 好幾倍就先買
saving_pays_back_times 存錢時武器要回本
saving_listed_pct 存錢時買清單裝備
saving_bare_pct 存錢時補空的部位
trial_pct 試煉前武器要多好
trial_points 試煉前多幾點才買
stopgap_pct 先頂著用的花多少
keep_stronger_pct 手上強多少就不換
novice_weapon_pct 初心者武器花多少
goal_max_deaths 打裝備倒下幾次
goal_again_levels 升幾級再去打裝備
goal_again_min 幾分鐘後再去打
goal_long_hours 幾小時算太久
goal_quicker_times 快幾倍才先做
least_points 防具多幾點才去煉
spare_ore 一次買幾個金屬
wait_trips 等幾趟就不煉舊的
wait_hours 幾小時內會換就等
wait_levels 再幾級就會換掉
deaths_an_hour 賺錢時最多死幾次
good_map_from_level 幾級起去好賺的
novice_until_level 幾級前回新手區
as_good_pct 差多少算一樣好
watch_min 幾分鐘看一次殺多少
few_kills_pct 殺太少就換圖
empty_rest_min 被打光的隔多久再去
money_map_min 賺錢地圖看幾分鐘
early_loss_zeny 一開始虧多少就看
early_loss_min 一開始撐不到幾分鐘
in_use_times 正在打的寬鬆幾倍
hard_blow_pct 一下多痛就放棄
ExpQuests.again_after_levels 太難的升幾級再接
EdenQuests.again_after_levels 太難的升幾級再試
StoryQuests.again_after_levels 太難的升幾級再試
worth_pct 經驗要有幾 %
ammo_least 幾支以上才換上去
steal_tries 一隻怪偷幾次
sp_saving_times 省魔力要省幾倍
sp_wait_sec 等幾秒魔力
sp_drink_at_most_pct 喝魔力藥水的上限
most_falls_in_5_min 五分鐘倒下幾次
share_levels 差幾級內平分經驗
near_levels 差幾級內再一起練
raise_cells 補師在幾格內就等
errand_sec 集合先等幾秒
fight_cells 等人時幾格內還手
tag_hp_pct 多少血才去摸怪
route_supplies 路線帶多少補給
RouteSupplies.arrows 一種彈藥帶幾個
arrows_of_two 兩種彈藥各帶幾個
arrows_left 彈藥剩幾個就回城
fly_wings 飛著找怪帶幾個
fly_wings_on_foot 走路找怪帶幾個
healer_gemstones 補師帶幾個礦石
far_arrows 去別城買專用箭
FarArrows.below 剩幾支就去買
buy 最少和最多買幾支
money_part 最多花幾分之一

# When there is no money
below_zeny 錢少於多少
until_zeny 賺到多少
sit_until 坐到 HP 多少
from_level 幾級起
"""


@cache
def _titles() -> dict[str, str]:
    lines = (line.partition(" ") for line in _ROWS.splitlines() if line and not line.startswith("#"))
    return {key: title for key, _, title in lines}


def title(key: str, owner: str = "") -> str | None:
    """``owner``: the class of the settings that has the key. None: it has no name, it is something of the player's."""
    known = _titles()
    return known.get(f"{owner}.{key}") or known.get(key)


def told(key: str, owner: str = "") -> str:
    """「回城的負重（return_weight_pct）」."""
    name = title(key, owner)
    return key if name is None else f"{name}（{key}）"


def path_text(root: Any, path: Sequence[str | int]) -> str:
    """The way to a value for people: 「物品（items） › 補血藥水（potions） › 開關（enabled）」.

    ``root``: the model at the top.
    """
    found, hint = [], root
    for part in path:
        owner = model_of(hint)
        found.append(f"第 {part + 1} 條" if isinstance(part, int) else told(part, owner.__name__ if owner else ""))
        hint = child_hint(hint, part)
    # What nearly all of them stand in needs no name of its own.
    return " › ".join(found[1:] if len(found) > 1 and path[0] == "config" else found)


def meaning(value: str, about: str) -> str:
    """What a value stands for, from the description of its key: 「true（開）」, 「active（正式操作）」."""
    if value in _SWITCH:
        return f"{value}（{_SWITCH[value]}）"
    if (place := map_names.name(value)) is not None:
        return f"{value}（{place}）"
    if not _WORD.fullmatch(value):
        return value
    said = re.search(rf"(?<![A-Za-z_]){value}＝([^，。；、（]+)", about)
    known = "" if said is None else _LONG.sub("", said[1])
    return f"{value}（{known}）" if known else value


_SWITCH = {"true": "開", "false": "關"}
_WORD, _LONG = re.compile(r"[a-z][a-z_]+"), re.compile(r"^.{17,}$")
