#!/usr/bin/env python3
"""PRD M4-3 side by side, the social windows (2026-12-16): the steps m43_flows_case.py runs with --steps
guild,chat,friends,buystore,search. Same two clients, accounts and trace; this file only holds the steps.

  guild     A gets an Emperium (714) and makes a guild with /guild; /guildinvite B, B presses 加入 in the
            invitation box; both open the guild window (Alt+G, the member list); B leaves (/gleave), A breaks
            the guild (/breakguild)
  chat      A opens a chat room (/chatroom); B clicks its sign over A's head, says a line in it, leaves
            (/roomleave); A closes the room (/roomleave)
  friends   A asks B (/friend), B presses 同意; both open the friend window (Alt+H); A whispers B (/w) and B
            answers; A removes B (/unfriend, 確定 in the question)
  buystore  A uses a 簡易採購商店執照2 (12548, `buyingstore 2;`), wants 3 傑勒比結晶 (909) at 5z each and opens
            the store; B clicks its sign and sells 2
  search    B uses a 露天商店檢索卡(銀) (12580, `searchstores 10, SEARCHSTORE_EFFECT_NORMAL;`), searches 909 in
            buying stores (/search 909 收購), clicks the hit; then B closes the search and A closes its store

Live batch 22 (2026-12-16) adds:

  gstorage     A makes a guild (M43Store), B joins; A raises it 20 levels (@guildlvup 20) and learns GD_GUILD_STORAGE
               and its prerequisites by pressing each skill's "+" in the guild window (the rows ZC_GUILD_SKILLINFO
               lists, worked out here from rathena's db/re/guild_skill_tree.yml) and lets position 19 use the storage
               (/gposright 19 s 0); A opens the guild storage
               (@gstorage), stores 3 Red Potions; B tries @gstorage while A has it open (msg 251); A closes it, B opens
               it and takes the potions; B leaves, A breaks the guild
  friendstate  A and B become friends; B's client is closed and started again: A is told B went offline and came
               back (ZC_FRIENDS_STATE 0x0206); then A removes B
  vendsearch   A opens a vending shop with 2 Red Potions (as the vending step); B searches 501 in shops (/search 501,
               no 收購) and clicks the hit; A closes the shop (/closeshop)

All items are in twRO's iteminfo_new.lub. Whatever the steps leave in the database (a guild left behind when a step
fails) is removed by cleanup(); everything else is put back by m43_flows_case.py's snapshot.
"""
import os
import time

from mount_case import BACKEND, wait_until  # noqa: E402

GUILD = "M43Guild"
STORE_GUILD = "M43Stor2"  # live batch 22 r1 left "M43Store" in rathena's char server cache
POTION = 501
ROOM = "M43Room"
EMPERIUM, JELLOPY, BUY_PERMIT, SEARCH_SCROLL = 714, 909, 12548, 12580


def warp(side, where, cell):
    from two_account_case import in_game
    side.say(f"@warp {where} {cell[0]} {cell[1]}", 1.5)
    wait_until(lambda: in_game(side.c), 30)
    time.sleep(2.5)


def beside(a, b):
    """prontera 150,150 / 151,150: no NPC within min_npc_vendchat_distance (chat rooms and stores refuse that)."""
    warp(a, "prontera", (150, 150))
    warp(b, "prontera", (151, 150))


def notice_accept(side, key):
    """The 加入／同意 button of a NoticeWindow (ui/notice_window.cpp: 280 wide, two buttons, pad 8, button 26 high)."""
    f = side.windows().get("window_frames", {}).get(key)
    if not f:
        return None
    x, y, w, h = f
    return x + w / 4 + 4, y + h - 8 - 13


def box_shown(side, key):
    return wait_until(lambda: key in side.windows().get("window_frames", {}), 8)


def prompt_yes(side):
    """確定 of the question box (PromptWindow, partials_ui.hpp: yes = 1, no = 2). The whisper boxes are partials
    panels too, with an action 1 of their own, so the panel must have both buttons."""
    for panel in side.windows()["window_panels"].get("partials", []):
        actions = {h[4]: h for h in panel["hots"]}
        if 1 in actions and 2 in actions:
            h = actions[1]
            return h[0] + h[2] / 2, h[1] + h[3] / 2
    return None


def use_item(side, item_id):
    if not side.windows()["bag"]["visible"]:
        side.key("e", ["alt"], 1)
    wait_until(lambda: "inventory" in side.windows().get("window_frames", {}), 5)
    side.bag_tab(0)
    s = wait_until(lambda: side.slot("bag", item_id), 5)
    if not s:
        return False
    side.click(s["x"], s["y"], clicks=2, pause=1.5)
    return True


def close_bag(side):
    if side.windows()["bag"]["visible"]:
        side.key("e", ["alt"], 0.8)


def guild(a, b, checks, b_name):
    beside(a, b)
    a.say(f"@item {EMPERIUM} 1", 1)
    sa = a.mark()
    a.say(f"/guild {GUILD}", 2)
    checks["guild: made (0x0165 -> 0x0167 result 0)"] = a.seen(sa, "-> 0x0165") and bool(
        wait_until(lambda: a.seen(sa, "make guild result 0"), 6))
    a.key("g", ["alt"], 1.5)
    a.shot("guild_1_made")
    a.key("g", ["alt"], 0.6)
    sa, sb = a.mark(), b.mark()
    a.say(f"/guildinvite {b_name}", 1.5)
    shown = box_shown(b, "guild_box")
    checks["guild: invitation box on B (0x016a)"] = bool(shown) and b.seen(sb, "guild invitation from")
    b.shot("guild_2_invite")
    if not shown:
        return
    b.click(*notice_accept(b, "guild_box"), pause=2.5)
    checks["guild: B joined (0x016b -> 0x0169 result 2)"] = b.seen(sb, "-> 0x016b") and bool(
        wait_until(lambda: a.seen(sa, "guild invite result 2"), 6))
    time.sleep(1)
    for s in (a, b):
        s.key("g", ["alt"], 2)
    checks["guild: both see 2 members (ZC_MEMBERMGR_INFO)"] = bool(wait_until(
        lambda: a.seen(sa, "<- 0x0b7d") and b.seen(sb, "<- 0x0b7d"), 6))
    a.shot("guild_3_members")
    b.shot("guild_3_members")
    for s in (a, b):
        s.key("g", ["alt"], 0.6)
    sa, sb = a.mark(), b.mark()
    b.say("/gleave", 2)
    checks["guild: B left (0x0159 -> 0x0a83)"] = b.seen(sb, "-> 0x0159") and bool(
        wait_until(lambda: a.seen(sa, "<- 0x0a83") and b.seen(sb, "<- 0x0a83"), 6))
    a.key("g", ["alt"], 1.5)
    a.shot("guild_4_b_left")
    a.key("g", ["alt"], 0.6)
    sa = a.mark()
    a.say("/breakguild", 2)
    checks["guild: broken (0x015d -> 0x015e result 0)"] = a.seen(sa, "-> 0x015d") and bool(
        wait_until(lambda: a.seen(sa, "break guild result 0"), 6))
    a.shot("guild_5_broken")


def chat(a, b, checks):
    beside(a, b)
    a.say("@allskill", 1)  # chat_createpcchat wants NV_BASIC 4 (chat.cpp), the skill fail (0x0110) otherwise
    sa, sb = a.mark(), b.mark()
    a.say(f"/chatroom {ROOM}", 2)
    checks["chat: room made (0x00d5 -> 0x00d6)"] = a.seen(sa, "-> 0x00d5") and bool(
        wait_until(lambda: a.seen(sa, "<- 0x00d6"), 6))
    sign = wait_until(lambda: next((g for g in b.windows().get("shop", {}).get("signs", []) if not g["vend"]), None), 8)
    checks["chat: B sees the room sign (0x00d7)"] = bool(sign) and b.seen(sb, "<- 0x00d7")
    a.shot("chat_1_room")
    b.shot("chat_1_sign")
    if not sign:
        return
    sb = b.mark()
    b.click(sign["x"], sign["y"], pause=2)
    checks["chat: B entered (0x00d9 -> 0x00db), A told (0x00dc)"] = b.seen(sb, "-> 0x00d9") and bool(
        wait_until(lambda: b.seen(sb, "<- 0x00db") and a.seen(sa, "<- 0x00dc"), 6))
    sa = a.mark()
    b.say("M43 hello room", 1.5)
    checks["chat: A hears B in the room"] = bool(wait_until(lambda: a.seen(sa, "M43 hello room"), 6))
    a.shot("chat_2_talk")
    b.shot("chat_2_talk")
    sa, sb = a.mark(), b.mark()
    b.say("/roomleave", 2)
    checks["chat: B left (0x00e3), A told (0x00dd)"] = b.seen(sb, "-> 0x00e3") and bool(
        wait_until(lambda: a.seen(sa, "<- 0x00dd"), 6))
    b.shot("chat_3_left")
    sa, sb = a.mark(), b.mark()
    a.say("/roomleave", 2)
    checks["chat: A closed it, B sees it go (0x00d8)"] = a.seen(sa, "-> 0x00e3") and bool(
        wait_until(lambda: b.seen(sb, "<- 0x00d8"), 6))
    a.shot("chat_4_closed")


def friends(a, b, checks, a_name, b_name):
    beside(a, b)
    sa, sb = a.mark(), b.mark()
    a.say(f"/friend {b_name}", 1.5)
    shown = box_shown(b, "friend_box")
    checks["friends: request box on B (0x0202 -> 0x0207)"] = a.seen(sa, "-> 0x0202") and bool(shown) and b.seen(
        sb, "<- 0x0207")
    b.shot("friends_1_request")
    if not shown:
        return
    b.click(*notice_accept(b, "friend_box"), pause=2)
    checks["friends: added on both (0x0208 -> 0x0209)"] = b.seen(sb, "-> 0x0208") and bool(wait_until(
        lambda: a.seen(sa, f"friend add {b_name} result 0") and b.seen(sb, f"friend add {a_name} result 0"), 6))
    for s in (a, b):
        s.key("h", ["alt"], 1.2)
    a.shot("friends_2_list")
    b.shot("friends_2_list")
    sa, sb = a.mark(), b.mark()
    a.say(f"/w {b_name} M43 whisper one", 1.5)
    checks["friends: whisper A -> B (0x0096 -> 0x09de, 0x09df result 0)"] = a.seen(sa, "-> 0x0096") and bool(
        wait_until(lambda: b.seen(sb, f"whisper from {a_name}: M43 whisper one") and a.seen(sa, "whisper result 0"), 6))
    b.say(f"/w {a_name} M43 whisper two", 1.5)
    checks["friends: whisper B -> A"] = bool(wait_until(lambda: a.seen(sa, f"whisper from {b_name}: M43 whisper two"), 6))
    a.shot("friends_3_whisper")
    b.shot("friends_3_whisper")
    sa, sb = a.mark(), b.mark()
    a.say(f"/unfriend {b_name}", 1.2)
    a.shot("friends_4_question")
    yes = prompt_yes(a)
    if yes:
        a.click(*yes, pause=2)
    else:
        a.key("Return", pause=2)
    checks["friends: removed on both (0x0203 -> 0x020a)"] = a.seen(sa, "-> 0x0203") and bool(
        wait_until(lambda: a.seen(sa, "<- 0x020a") and b.seen(sb, "<- 0x020a"), 6))
    a.shot("friends_5_removed")
    b.shot("friends_5_removed")
    for s in (a, b):
        s.key("h", ["alt"], 0.6)


def shop_state(side):
    return side.windows().get("shop", {})


def type_amount(side, purpose, value):
    box = wait_until(lambda: (lambda w: w if w.get("visible") and w.get("purpose") == purpose else None)(
        side.windows()["amount"]), 5)
    if not box:
        return False
    for _ in range(12):
        side.key("BackSpace", pause=0.05)
    side.amount_ok(value)
    return True


def buystore(a, b, checks, a_aid):
    beside(a, b)
    a.say("@zeny 1000", 1)
    a.say(f"@item {JELLOPY} 1", 1)
    a.say(f"@item {BUY_PERMIT} 1", 1)
    b.say(f"@item {JELLOPY} 5", 1)
    sa = a.mark()
    used = use_item(a, BUY_PERMIT)
    s = wait_until(lambda: (lambda s: s if s.get("visible") and s.get("rows") else None)(shop_state(a)), 8)
    checks["buystore: permit opens the setup (0x0810)"] = used and bool(s) and a.seen(sa, "<- 0x0810")
    a.shot("buystore_1_setup")
    close_bag(a)
    if not s:
        return
    row = next((r for r in s["rows"] if r["item_id"] == JELLOPY and "x" in r), None)
    if not row:
        checks["buystore: jellopy listed"] = False
        a.key("Escape", pause=1)
        return
    a.click(row["x"], row["y"], pause=1)
    type_amount(a, 8, 3)
    type_amount(a, 9, 5)
    sa = a.mark()
    a.click(*shop_state(a)["ok"], pause=2)
    checks["buystore: opened (0x0811 -> 0x0813)"] = a.seen(sa, "-> 0x0811") and bool(
        wait_until(lambda: a.seen(sa, "<- 0x0813"), 6))
    a.shot("buystore_2_open")
    sign = wait_until(lambda: next((g for g in shop_state(b).get("signs", []) if g.get("buying") and g["id"] == a_aid),
                                   None), 8)
    checks["buystore: B sees the sign (0x0814)"] = bool(sign)
    b.shot("buystore_3_sign")
    if not sign:
        return
    sb = b.mark()
    b.click(sign["x"], sign["y"], pause=2)
    s = wait_until(lambda: (lambda s: s if s.get("visible") and s.get("rows") else None)(shop_state(b)), 6)
    checks["buystore: B browses (0x0817 -> 0x0818)"] = bool(s) and b.seen(sb, "-> 0x0817") and b.seen(sb, "<- 0x0818")
    b.shot("buystore_4_list")
    if not s:
        return
    row = s["rows"][0]
    b.click(row["x"], row["y"], pause=1)
    type_amount(b, 1, 2)
    sa, sb = a.mark(), b.mark()
    b.click(*shop_state(b)["ok"], pause=2.5)
    checks["buystore: B sold 2 (0x0819), A got them (0x09e6), B told (0x081c)"] = b.seen(sb, "-> 0x0819") and bool(
        wait_until(lambda: a.seen(sa, "<- 0x09e6") and b.seen(sb, "<- 0x081c"), 6))
    a.shot("buystore_5_bought")
    b.shot("buystore_5_sold")


def search(a, b, checks):
    b.say(f"@item {SEARCH_SCROLL} 1", 1)
    sb = b.mark()
    used = use_item(b, SEARCH_SCROLL)
    close_bag(b)
    checks["search: scroll opens the search (0x083a)"] = used and bool(wait_until(lambda: b.seen(sb, "<- 0x083a"), 6))
    sb = b.mark()
    b.say(f"/search {JELLOPY} 收購", 2)
    s = wait_until(lambda: (lambda s: s if s.get("visible") and s.get("rows") else None)(shop_state(b)), 6)
    checks["search: finds A's buying store (0x0835 -> 0x0b64)"] = b.seen(sb, "-> 0x0835") and b.seen(
        sb, "<- 0x0b64") and bool(s)
    b.shot("search_1_hits")
    if s:
        row = s["rows"][0]
        sb = b.mark()
        b.click(row["x"], row["y"], pause=1.5)
        checks["search: clicking the hit marks the store (0x083c -> 0x083d)"] = b.seen(sb, "-> 0x083c") and bool(
            wait_until(lambda: b.seen(sb, "<- 0x083d"), 6))
        b.shot("search_2_marked")
        sb = b.mark()
        b.click(*shop_state(b)["cancel"], pause=1.5)
        checks["search: closed (0x083b)"] = b.seen(sb, "-> 0x083b")
    close_store(a, checks)


def close_store(a, checks):
    """A's buying store box (buystore_box, 收攤): CZ_REQ_CLOSE_BUYING_STORE."""
    f = a.windows().get("window_frames", {}).get("buystore_box")
    if not f:
        return
    x, y, w, h = f
    sa = a.mark()
    a.click(x + w / 2, y + h - 8 - 13, pause=2)
    checks["buystore: A closed it (0x0815)"] = a.seen(sa, "-> 0x0815")
    a.shot("buystore_6_closed")


# ---- live batch 22 -----------------------------------------------------------------------------------------------

GD = {"GD_APPROVAL": 10000, "GD_KAFRACONTRACT": 10001, "GD_GUARDRESEARCH": 10002, "GD_GUARDUP": 10003,
      "GD_EXTENSION": 10004, "GD_GLORYGUILD": 10005, "GD_LEADERSHIP": 10006, "GD_GLORYWOUNDS": 10007,
      "GD_SOULCOLD": 10008, "GD_HAWKEYES": 10009, "GD_BATTLEORDER": 10010, "GD_REGENERATION": 10011,
      "GD_RESTORE": 10012, "GD_EMERGENCYCALL": 10013, "GD_DEVELOPMENT": 10014, "GD_ITEMEMERGENCYCALL": 10015,
      "GD_GUILD_STORAGE": 10016, "GD_CHARGESHOUT_FLAG": 10017, "GD_CHARGESHOUT_BEATING": 10018,
      "GD_EMERGENCY_MOVE": 10019}
# GD_GUILD_STORAGE 1 and what it needs (db/re/guild_skill_tree.yml), in an order that meets every requirement: 20 points
STORAGE_PATH = (["GD_APPROVAL", "GD_GUARDRESEARCH"] + ["GD_EXTENSION"] * 10 +
                ["GD_BATTLEORDER", "GD_REGENERATION", "GD_EMERGENCYCALL", "GD_LEADERSHIP", "GD_GLORYWOUNDS",
                 "GD_SOULCOLD", "GD_HAWKEYES", "GD_GUILD_STORAGE"])


def guild_tree():
    import yaml
    root = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..", ".."))
    path = os.path.join(root, "upstream", "rathena", "db", "re", "guild_skill_tree.yml")
    body = yaml.safe_load(open(path, encoding="utf-8"))["Body"]
    return {GD[e["Id"]]: {GD[r["Id"]]: r["Level"] for r in e.get("Required", [])} for e in body}


def listed(tree, learned):
    """clif_guild_skillinfo (clif.cpp:9083-9110): skill ids in order, only those whose requirements are met."""
    return [i for i in range(10000, 10020) if i in tree and all(learned.get(k, 0) >= v for k, v in tree[i].items())]


def plus_centre(side, row, members):
    """GuildWindow::skill_plus_centre (ro_client/src/windows/guild_window.cpp): title 24, head 74, rows 22, pad 8."""
    f = side.windows().get("window_frames", {}).get("guild")
    if not f:
        return None
    top = 24 + 74 + max(1, members) * 22
    return f[0] + 300 - 8 - 9, f[1] + top + (row + 1) * 22 + 11


def make_guild(a, b, checks, b_name, name, tag):
    a.say(f"@item {EMPERIUM} 1", 1)
    sa = a.mark()
    a.say(f"/guild {name}", 2)
    checks[f"{tag}: guild made"] = a.seen(sa, "-> 0x0165") and bool(wait_until(lambda: a.seen(sa, "make guild result 0"), 6))
    sa, sb = a.mark(), b.mark()
    a.say(f"/guildinvite {b_name}", 1.5)
    if not box_shown(b, "guild_box"):
        checks[f"{tag}: B joined"] = False
        return False
    b.click(*notice_accept(b, "guild_box"), pause=2.5)
    checks[f"{tag}: B joined"] = bool(wait_until(lambda: a.seen(sa, "guild invite result 2"), 6))
    return checks[f"{tag}: B joined"]


def guild_gone(a, b, checks, name, tag):
    sa, sb = a.mark(), b.mark()
    b.say("/gleave", 2)
    wait_until(lambda: a.seen(sa, "<- 0x0a83"), 6)
    sa = a.mark()
    a.say("/breakguild", 2)
    checks[f"{tag}: guild broken"] = bool(wait_until(lambda: a.seen(sa, "break guild result 0"), 6))


def gstorage(a, b, checks, b_name, report):
    """The guild is always broken in game at the end: deleting its rows is not enough on rathena, whose char server
    keeps the guild in memory and writes it back (live batch 22, first run)."""
    beside(a, b)
    made = make_guild(a, b, checks, b_name, STORE_GUILD, "gstorage")
    try:
        if made:
            gstorage_steps(a, b, checks, report)
    finally:
        if made:
            for side in (a, b):
                if side.windows()["storage"]["visible"]:
                    side.key("Escape", pause=1.2)
                close_bag(side)
            guild_gone(a, b, checks, STORE_GUILD, "gstorage")
            a.shot("gstorage_6_broken")


def gstorage_steps(a, b, checks, report):
    sa = a.mark()
    a.say("@guildlvup 20", 2)
    checks["gstorage: @guildlvup 20 gives 20 points (ZC_GUILD_SKILLINFO)"] = bool(
        wait_until(lambda: a.seen(sa, "guild skills, 20 points"), 6))
    a.key("g", ["alt"], 1.5)
    # the window grows a row per skill that comes into the list (up to 18 here): move it to the top first
    f = wait_until(lambda: a.windows().get("window_frames", {}).get("guild"), 5)
    if f and f[1] > 20:
        a.drag(f[0] + 100, f[1] + 10, f[0] + 100, 14)
        time.sleep(0.8)
    report["gstorage_frame"] = a.windows().get("window_frames", {}).get("guild")
    tree, learned, points, rows_seen = guild_tree(), {}, 20, []
    for name in STORAGE_PATH:
        sid = GD[name]
        rows = listed(tree, learned)
        if sid not in rows:
            checks[f"gstorage: {name} listed"] = False
            break
        at = plus_centre(a, rows.index(sid), 2)
        if not at or at[1] > 795:
            report["gstorage_bad_point"] = [name, at, a.windows().get("window_frames", {}).get("guild")]
            checks[f"gstorage: {name} + in view"] = False
            break
        sa = a.mark()
        a.click(*at, pause=0.8)
        ok = wait_until(lambda: a.seen(sa, f"{len(listed(tree, {**learned, sid: learned.get(sid, 0) + 1}))} guild skills, "
                                           f"{points - 1} points"), 5)
        rows_seen.append([name, len(rows), bool(ok)])
        if not ok:
            checks[f"gstorage: learned {name}"] = False
            break
        learned[sid] = learned.get(sid, 0) + 1
        points -= 1
    report["gstorage_rows"] = rows_seen
    checks["gstorage: learned GD_GUILD_STORAGE and its 19 prerequisite levels"] = learned.get(10016) == 1 and points == 0
    a.shot("gstorage_1_skills")
    a.key("g", ["alt"], 0.6)

    # B joined as the last position (19, guild.cpp guild_reply_invite); it needs GUILD_PERM_STORAGE (0x100), or
    # @gstorage answers msg 787 (live batch 22 run a2)
    sa = a.mark()
    a.say("/gposright 19 s 0", 1.5)
    checks["gstorage: position 19 may use the storage (0x0161 -> 0x0174)"] = a.seen(sa, "-> 0x0161") and bool(
        wait_until(lambda: a.seen(sa, "<- 0x0174"), 5))
    a.say(f"@item {POTION} 3", 1)
    sa = a.mark()
    a.say("@gstorage", 1.5)
    opened = wait_until(lambda: a.windows()["storage"]["visible"], 6)
    checks["gstorage: A opens it (@gstorage, 0x0b6f..)"] = bool(opened)
    a.shot("gstorage_2_open")
    if not opened:
        return
    if not a.windows()["bag"]["visible"]:
        a.key("e", ["alt"], 1)
    a.bag_tab(0)
    s = wait_until(lambda: a.slot("bag", POTION), 5)
    f = a.windows().get("window_frames", {}).get("storage")
    if s and f:
        sa = a.mark()
        a.drag(s["x"], s["y"], f[0] + f[2] / 2, f[1] + f[3] / 2)
        if wait_until(lambda: (lambda w: w if w.get("visible") else None)(a.windows()["amount"]), 4):
            type_amount(a, a.windows()["amount"]["purpose"], 3)
        got = wait_until(lambda: a.slot("storage", POTION), 5)
        checks["gstorage: A stores 3 (0x0364 -> 0x0b44)"] = bool(got) and got["amount"] == 3 and a.seen(sa, "-> 0x0364")
        a.shot("gstorage_3_stored")
    sb = b.mark()
    b.say("@gstorage", 1.5)
    time.sleep(1)
    report["gstorage_b_while_open"] = [l.strip() for l in b.lines(sb) if l.startswith("chat:")]
    checks["gstorage: B cannot open it while A has it (no storage window)"] = not b.windows()["storage"]["visible"]
    b.shot("gstorage_4_b_refused")
    sa = a.mark()
    a.key("Escape", pause=1.2)
    checks["gstorage: A closes it (0x0193 -> 0x00f8)"] = a.seen(sa, "-> 0x0193") and bool(
        wait_until(lambda: a.seen(sa, "<- 0x00f8"), 5))
    close_bag(a)
    sb = b.mark()
    b.say("@gstorage", 1.5)
    opened = wait_until(lambda: b.windows()["storage"]["visible"], 6)
    report["gstorage_b_after"] = [l.strip() for l in b.lines(sb) if l.startswith("chat:")]
    checks["gstorage: B opens it after A closed it"] = bool(opened)
    if opened:
        if not b.windows()["bag"]["visible"]:
            b.key("e", ["alt"], 1)
        got = wait_until(lambda: b.slot("storage", POTION), 5)
        bag = b.windows().get("window_frames", {}).get("inventory") or b.windows().get("window_frames", {}).get("bag")
        if got and bag:
            sb = b.mark()
            b.drag(got["x"], got["y"], bag[0] + bag[2] / 2, bag[1] + bag[3] / 2)
            if wait_until(lambda: (lambda w: w if w.get("visible") else None)(b.windows()["amount"]), 4):
                type_amount(b, b.windows()["amount"]["purpose"], 3)
            b.bag_tab(0)
            back = wait_until(lambda: b.slot("bag", POTION), 5)
            checks["gstorage: B takes 3 (0x0365 -> 0x00f6)"] = bool(back) and back["amount"] == 3 and b.seen(sb, "-> 0x0365")
            b.shot("gstorage_5_taken")
        sb = b.mark()
        b.key("Escape", pause=1.2)
        wait_until(lambda: b.seen(sb, "<- 0x00f8"), 5)
        close_bag(b)


def friendstate(a, b, checks, a_name, b_name, relaunch, report):
    """B's client is closed and started again; relaunch() returns the new B side (and logs it in)."""
    beside(a, b)
    sa = a.mark()
    a.say(f"/friend {b_name}", 1.5)
    if not box_shown(b, "friend_box"):
        checks["friendstate: request box on B"] = False
        return b
    b.click(*notice_accept(b, "friend_box"), pause=2)
    checks["friendstate: friends"] = bool(wait_until(lambda: a.seen(sa, f"friend add {b_name} result 0"), 6))
    a.key("h", ["alt"], 1.2)
    sa = a.mark()
    b = relaunch(lambda: time.sleep(3))  # closed, 3 s, started again and in game
    time.sleep(2)
    lines = [l.strip() for l in a.lines(sa) if "0x0206" in l or "friend" in l.lower()]
    report["friendstate_a_lines"] = lines
    checks["friendstate: A told twice (ZC_FRIENDS_STATE 0x0206: offline, online)"] = sum(
        1 for l in a.lines(sa) if "<- 0x0206" in l) == 2
    a.shot("friendstate_1_back_online")
    sa = a.mark()
    a.say(f"/unfriend {b_name}", 1.2)
    yes = prompt_yes(a)
    if yes:
        a.click(*yes, pause=2)
    else:
        a.key("Return", pause=2)
    checks["friendstate: removed (0x0203 -> 0x020a)"] = a.seen(sa, "-> 0x0203") and bool(
        wait_until(lambda: a.seen(sa, "<- 0x020a"), 6))
    a.key("h", ["alt"], 0.6)
    return b


def vendsearch(a, b, checks, a_aid, vending):
    """vending() from m43_flows_case.py opens A's shop (and B buys 1); then B searches it."""
    vending(a, b, checks, a_aid)
    for side in (a, b):
        if shop_state(side).get("visible"):
            side.key("Escape", pause=1)
    close_bag(b)
    b.say(f"@item {SEARCH_SCROLL} 1", 1)
    sb = b.mark()
    used = use_item(b, SEARCH_SCROLL)
    close_bag(b)
    checks["vendsearch: scroll opens the search (0x083a)"] = used and bool(wait_until(lambda: b.seen(sb, "<- 0x083a"), 6))
    sb = b.mark()
    b.say(f"/search {POTION}", 2)
    s = wait_until(lambda: (lambda s: s if s.get("visible") and s.get("rows") else None)(shop_state(b)), 6)
    checks["vendsearch: finds A's shop (0x0835 -> 0x0b64)"] = b.seen(sb, "-> 0x0835") and b.seen(sb, "<- 0x0b64") and bool(s)
    b.shot("vendsearch_1_hits")
    if s:
        row = s["rows"][0]
        sb = b.mark()
        b.click(row["x"], row["y"], pause=1.5)
        checks["vendsearch: clicking the hit marks the shop (0x083c -> 0x083d)"] = b.seen(sb, "-> 0x083c") and bool(
            wait_until(lambda: b.seen(sb, "<- 0x083d"), 6))
        b.shot("vendsearch_2_marked")
        sb = b.mark()
        b.click(*shop_state(b)["cancel"], pause=1.5)
        checks["vendsearch: closed (0x083b)"] = b.seen(sb, "-> 0x083b")
    sa = a.mark()
    a.say("/closeshop", 2)
    checks["vendsearch: A closes the shop (0x012e)"] = a.seen(sa, "-> 0x012e")
    a.shot("vendsearch_3_closed")


def cleanup():
    """A guild the guild step left behind (a step that failed half way). The characters' own rows come back from
    the snapshot; this only removes the guild itself, and on rathena the guild storage log rows of the two test
    characters whose guild is gone (guild_break leaves guild_storage_log, live batch 22)."""
    if BACKEND.name == "mariadb":
        BACKEND.sql("delete from guild_storage_log where name in ('M43Alpha','M43Beta') "
                    "and guild_id not in (select guild_id from guild)")
    for name in (GUILD, STORE_GUILD):
        q = BACKEND.quote(name)
        if BACKEND.name == "mariadb":
            for table in ("guild_member", "guild_position", "guild_skill", "guild_alliance", "guild_expulsion",
                          "guild_storage", "guild_storage_log"):
                BACKEND.sql(f"delete from {table} where guild_id in (select guild_id from guild where name={q})")
            BACKEND.sql(f"delete from guild where name={q}")
        else:
            BACKEND.sql(f'update "char" set guild_id = null where guild_id in (select guild_id from guild where name = {q})')
            BACKEND.sql(f"delete from guild where name = {q}")  # the rest goes with it (ON DELETE CASCADE)
