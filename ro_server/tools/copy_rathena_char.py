#!/usr/bin/env python3
"""Copy a player's characters from the local rathena (MariaDB in server/docker-compose.yml) into ro_server's
PostgreSQL (ro_server/docker/compose.yml, container ro-server-pg-1).

Reads rathena only (SELECT). The ro_server account must exist first (ro_server.exe --add-account ...), so the
password is never handled here. Copies, per character: the char row, inventory (with cards and random options),
skills, hotkeys, quests, achievements and char variables; for the account: storage and account variables
(#CASHPOINTS, #BANKVAULT, ...). Party, guild, pet, homunculus, mercenary, mail and friends are not copied.

ro_server keeps strings as Latin-1 of the client's bytes (MapServer: Encoding.Latin1), rathena stores the same
bytes in utf8mb4 columns, so a name is converted with .encode('utf-8').decode('latin-1').

Usage: python ro_server/tools/copy_rathena_char.py <rathena userid> <ro_server userid> [--database ro] [--replace]
Run it while ro_server is stopped (or the account is offline) and the rathena characters are offline.

--replace deletes, on the ro_server account only, the characters that have a copied name or sit in a copied slot,
with their items and plugin values (plugin_kv scope 2, as CharStore.DeleteAsync); it stops without a change when a
copied name belongs to a character of another ro_server account (R6-8).
"""
import argparse
import subprocess
import sys

RATHENA = ["docker", "compose", "-f", "server/docker-compose.yml", "exec", "-T", "db", "mariadb", "-uragnarok",
           "-pragnarok", "ragnarok", "--default-character-set=utf8mb4", "-B", "-N", "-e"]

CHAR_COLS = ("char_num,name,class,base_level,job_level,base_exp,job_exp,zeny,str,agi,vit,int,dex,luk,pow,sta,wis,spl,"
             "con,crt,max_hp,hp,max_sp,sp,max_ap,ap,status_point,skill_point,trait_point,option,karma,manner,hair,"
             "hair_color,clothes_color,body,weapon,shield,head_top,head_mid,head_bottom,robe,last_map,last_x,last_y,"
             "save_map,save_x,save_y,fame,rename,moves,font,uniqueitem_counter,sex,hotkey_rowshift,hotkey_rowshift2,"
             "title_id,show_equip,inventory_slots,body_direction,disable_call,disable_partyinvite,"
             "disable_showcostumes").split(",")
BOOL_COLS = {"show_equip", "disable_call", "disable_partyinvite", "disable_showcostumes", "identify", "favorite"}
TEXT_COLS = {"name", "last_map", "save_map", "sex"}

ITEM_COLS = ("nameid,amount,equip,identify,refine,attribute,card0,card1,card2,card3," +
             ",".join(f"option_id{i},option_val{i},option_parm{i}" for i in range(5)) +
             ",expire_time,bound,unique_id,enchantgrade").split(",")


def rathena(query):
    out = subprocess.run(RATHENA + [query], capture_output=True, check=True).stdout.decode("utf-8")
    return [line.split("\t") for line in out.splitlines() if line]


def psql(database, sql):
    cmd = ["docker", "exec", "-i", "ro-server-pg-1", "psql", "-U", "ro", "-d", database, "-v", "ON_ERROR_STOP=1",
           "-q", "-At"]
    return subprocess.run(cmd, input=sql.encode("utf-8"), capture_output=True, check=True).stdout.decode().strip()


def lit(value, col=None):
    if value == "NULL":
        return "NULL"
    if col in BOOL_COLS:
        return "true" if value not in ("0", "") else "false"
    if col in TEXT_COLS:
        text = value.encode("utf-8").decode("latin-1") if col == "name" else value
        return "'" + text.replace("'", "''") + "'"
    return str(int(value))


def items(rows, owner_sql):
    """INSERTs for item rows (ITEM_COLS order, plus favorite and equip_switch when given)."""
    sql = []
    for r in rows:
        v = dict(zip(ITEM_COLS + ["favorite", "equip_switch"], r))
        expire = int(v["expire_time"])
        cols = {"nameid": v["nameid"], "amount": v["amount"], "equip": v["equip"], "identify": lit(v["identify"], "identify"),
                "refine": v["refine"], "attribute": v["attribute"], "bound": v["bound"], "unique_id": v["unique_id"],
                "enchantgrade": v["enchantgrade"], "favorite": lit(v.get("favorite", "0"), "favorite"),
                "equip_switch": v.get("equip_switch", "0"),
                "expire_time": f"to_timestamp({expire})" if expire else "NULL"}
        names = ",".join(cols)
        cards = [(s, int(v[f"card{s}"])) for s in range(4) if int(v[f"card{s}"]) != 0]
        opts = [(s, int(v[f"option_id{s}"]), int(v[f"option_val{s}"]), int(v[f"option_parm{s}"]))
                for s in range(5) if int(v[f"option_id{s}"]) != 0]
        q = f"with i as (insert into item ({owner_sql[0]},{names}) values ({owner_sql[1]},{','.join(cols.values())}) returning id)"
        parts = [f"select id from i"]
        if cards:
            parts = [f"c as (insert into item_card (item_id, slot, card_id) select id, s, c from i, (values "
                     + ",".join(f"({s},{c})" for s, c in cards) + ") t(s, c))"] + parts
        if opts:
            parts = [f"o as (insert into item_option (item_id, slot, option_id, value, param) select id, s, oid, val, par "
                     f"from i, (values " + ",".join(f"({s},{o},{val},{par})" for s, o, val, par in opts)
                     + ") t(s, oid, val, par))"] + parts
        if len(parts) > 1:
            q += ", " + ", ".join(parts[:-1]) + " " + parts[-1]
        else:
            q += " " + parts[0]
        sql.append(q + ";")
    return sql


def replace_sql(aid, existing, names, slots):
    """The DELETEs of --replace on ro_server account aid.

    existing: (char_id, account_id, name, char_num) of the ro_server characters that have one of the names (stored
    form) or belong to aid; names: the stored names to be copied; slots: their char_num. Raises SystemExit when a name
    belongs to another account: deleting it there would take someone else's character.
    """
    others = sorted({n for _, acc, n, _ in existing if acc != aid and n in names})
    if others:
        shown = ", ".join(n.encode("latin-1").decode("utf-8", "replace") for n in others)
        sys.exit(f"ro_server: {shown} belong to another account; rename or delete them there first (nothing changed)")
    gone = sorted({cid for cid, acc, n, num in existing if acc == aid and (n in names or num in slots)})
    sql = []
    if gone:
        ids = ",".join(str(c) for c in gone)
        sql.append(f"delete from item where char_id in ({ids});")
        sql.append(f'delete from "char" where account_id={aid} and char_id in ({ids});')
        sql.append(f"delete from plugin_kv where scope=2 and owner_id in ({ids});")
    sql.append(f"delete from item where account_id={aid} and container=2;")
    sql.append(f"delete from account_var where account_id={aid};")
    return sql


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("rathena_user")
    ap.add_argument("ro_user")
    ap.add_argument("--database", default="ro")
    ap.add_argument("--replace", action="store_true", help="delete characters of the same names on the ro account first")
    a = ap.parse_args()

    acc = rathena(f"select account_id, sex, group_id from login where userid='{a.rathena_user}'")
    if not acc:
        sys.exit(f"rathena: no account {a.rathena_user}")
    r_aid = int(acc[0][0])
    chars = rathena(f"select char_id, online, {','.join('`' + c + '`' for c in CHAR_COLS)} from `char` "
                    f"where account_id={r_aid} order by char_num")
    if any(c[1] != "0" for c in chars):
        sys.exit("rathena: a character is online; log out first")
    aid = psql(a.database, f"select account_id from account where userid='{a.ro_user}'")
    if not aid:
        sys.exit(f"ro_server: no account {a.ro_user}; create it with ro_server.exe --add-account first")
    aid = int(aid)

    sql = ["begin;"]
    if a.replace and chars:
        names = {c[3].encode("utf-8").decode("latin-1") for c in chars}
        slots = {int(c[2]) for c in chars}
        found = psql(a.database, f'select char_id, account_id, encode(convert_to(name, \'LATIN1\'), \'hex\'), char_num from "char" '
                                 f'where account_id={aid} or name in ({",".join(lit(c[3], "name") for c in chars)})')
        existing = [(int(cid), int(acc), bytes.fromhex(name).decode("latin-1"), int(num))
                    for cid, acc, name, num in (line.split("|") for line in found.splitlines() if line)]
        sql += replace_sql(aid, existing, names, slots)
    elif a.replace:
        sql += replace_sql(aid, [], set(), set())
    sql.append(f"update account set sex='{acc[0][1]}' where account_id={aid};")

    for c in chars:
        r_cid = int(c[0])
        vals = dict(zip(CHAR_COLS, c[2:]))
        cols = ",".join(f'"{k}"' for k in CHAR_COLS)
        values = ",".join(lit(vals[k], k) for k in CHAR_COLS)
        sql.append(f'insert into "char" (account_id,{cols}) values ({aid},{values});')
        cid = f"(select char_id from \"char\" where account_id={aid} and char_num={int(vals['char_num'])})"
        inv = rathena(f"select {','.join(ITEM_COLS)}, favorite, equip_switch from inventory where char_id={r_cid}")
        sql += items(inv, ("container, char_id", f"0, {cid}"))
        cart = rathena(f"select {','.join(ITEM_COLS)} from cart_inventory where char_id={r_cid}")
        sql += items(cart, ("container, char_id", f"1, {cid}"))
        for s in rathena(f"select id, lv, flag from skill where char_id={r_cid}"):
            sql.append(f"insert into skill (char_id,id,lv,flag) values ({cid},{s[0]},{s[1]},{s[2]});")
        for h in rathena(f"select hotkey, type, itemskill_id, skill_lvl from hotkey where char_id={r_cid}"):
            sql.append(f"insert into hotkey (char_id,hotkey,type,itemskill_id,skill_lvl) values ({cid},{','.join(h)});")
        for q in rathena(f"select quest_id, state, time, count1, count2, count3 from quest where char_id={r_cid}"):
            sql.append(f"insert into quest (char_id,quest_id,state,time,count1,count2,count3) values ({cid},{','.join(q)});")
        for r in rathena(f"select id,count1,count2,count3,count4,count5,count6,count7,count8,count9,count10,"
                         f"ifnull(unix_timestamp(completed),'NULL'),ifnull(unix_timestamp(rewarded),'NULL') "
                         f"from achievement where char_id={r_cid}"):
            ts = ["NULL" if t == "NULL" else f"to_timestamp({t})" for t in r[11:13]]
            sql.append(f"insert into achievement values ({cid},{','.join(r[:11])},{ts[0]},{ts[1]});")
        for r in rathena(f"select `key`, `index`, value from char_reg_num where char_id={r_cid}"):
            sql.append(f"insert into char_var (char_id,key,index,num_value) values ({cid},'{r[0]}',{r[1]},{r[2]});")
        for r in rathena(f"select `key`, `index`, hex(value) from char_reg_str where char_id={r_cid}"):
            sql.append(f"insert into char_var (char_id,key,index,str_value) values ({cid},'{r[0]}',{r[1]},'\\x{r[2]}');")

    sql += items(rathena(f"select {','.join(ITEM_COLS)} from storage where account_id={r_aid}"),
                 ("container, account_id", f"2, {aid}"))
    for table, glob in (("acc_reg_num", "false"), ("global_acc_reg_num", "true")):
        for r in rathena(f"select `key`, `index`, value from {table} where account_id={r_aid}"):
            sql.append(f"insert into account_var (account_id,global,key,index,num_value) values ({aid},{glob},'{r[0]}',{r[1]},{r[2]});")
    for table, glob in (("acc_reg_str", "false"), ("global_acc_reg_str", "true")):
        for r in rathena(f"select `key`, `index`, hex(value) from {table} where account_id={r_aid}"):
            sql.append(f"insert into account_var (account_id,global,key,index,str_value) values ({aid},{glob},'{r[0]}',{r[1]},'\\x{r[2]}');")
    sql.append("commit;")
    psql(a.database, "\n".join(sql))

    summary = psql(a.database, f"""select c.name, c.class, c.base_level, c.job_level,
        (select count(*) from item i where i.char_id=c.char_id and container=0),
        (select count(*) from skill s where s.char_id=c.char_id)
        from "char" c where c.account_id={aid} order by char_num""")
    storage = psql(a.database, f"select count(*) from item where account_id={aid} and container=2")
    for line in summary.split("\n"):
        n, cls, bl, jl, inv, sk = line.split("|")
        print(f"{n.encode('latin-1').decode('utf-8', 'replace')}: class {cls} Lv {bl}/{jl}, inventory {inv}, skills {sk}")
    print(f"storage {storage}")


if __name__ == "__main__":
    main()
