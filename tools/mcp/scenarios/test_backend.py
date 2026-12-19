#!/usr/bin/env python3
"""Test backends for the client MCP scenarios (docs/2-dev/22-server/227-csharp-server-prd.md
M0-6; R6 §1.1, §1.4; R4 §5.3).

The scenarios used to read and write rathena's MariaDB directly to save a test
character before a run and put it back afterwards (snapshot / put_back over 18
tables, manual_shots_case.py). That SQL now sits behind TestBackend:

  MariaDbBackend   rathena in docker (server/docker-compose.yml), the 18 tables
                   exactly as before, so results against rathena do not change.
  PostgresBackend  ro_server's PostgreSQL (ro_server/docker/compose.yml,
                   db/migrations/*.sql). Same idea, its own tables; the
                   rathena tables it has no counterpart for are listed in GAPS.

  backend = get_backend()                 # RO_TEST_BACKEND=mariadb (default) | postgres
  snap = backend.snapshot(cid, account)
  ...                                     # the run
  backend.put_back(cid, account, snap)
  assert backend.snapshot(cid, account) == snap

Both shell out to the database client inside its container (docker compose
exec), as the scenarios always did, so no Python database driver is needed.
"""
import json
import os
import subprocess
import sys

REPO_ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__)))))

MARIADB_CMD = ["docker", "compose", "-f", os.path.join(REPO_ROOT, "server", "docker-compose.yml"), "exec", "-T", "db",
               "mariadb", "-uragnarok", "-pragnarok", "ragnarok", "-N", "-e"]


def postgres_cmd(database=None):
    """psql in ro_server's container; RO_PG_DATABASE picks another database (tests use a scratch one)."""
    database = database or os.environ.get("RO_PG_DATABASE", "ro")
    return ["docker", "compose", "-f", os.path.join(REPO_ROOT, "ro_server", "docker", "compose.yml"), "exec", "-T", "pg",
            "psql", "-U", "ro", "-d", database, "-v", "ON_ERROR_STOP=1", "-X", "-q", "-A", "-t"]


def _run(cmd, query):
    """The query as the last argument (mariadb -e)."""
    env = dict(os.environ, MSYS_NO_PATHCONV="1")
    return subprocess.run(cmd + [query], capture_output=True, text=True, env=env, check=True, encoding="utf-8").stdout


def _run_stdin(cmd, query):
    """The query on stdin (psql), so long inserts do not hit the command line limit."""
    env = dict(os.environ, MSYS_NO_PATHCONV="1")
    done = subprocess.run(cmd, input=query, capture_output=True, text=True, env=env, encoding="utf-8")
    if done.returncode != 0:
        raise RuntimeError(f"psql failed ({done.returncode}): {done.stderr.strip()}\n{query[:500]}")
    return done.stdout


class TestBackend:
    """What a scenario needs from the server's database to leave a character as it found it."""

    name = "abstract"
    #: rathena tables a snapshot cannot cover on this backend (no counterpart).
    GAPS = {}

    def snapshot(self, cid, account):
        """Every row this run can change, as {table: {"cols": [...], "rows": [[...], ...]}} (rows sorted)."""
        raise NotImplementedError

    def put_back(self, cid, account, snap):
        """Writes the snapshot back; the character must be offline."""
        raise NotImplementedError

    # What the scenarios read and set around a run (mount_case, skill_case, two_account_case used to send this SQL
    # to MariaDB themselves). Positions and the job are only written while the character is offline.

    def online_count(self, cids):
        """How many of these characters are logged in."""
        raise NotImplementedError

    def char_name(self, cid):
        raise NotImplementedError

    def account_of(self, cid):
        raise NotImplementedError

    def position(self, cid):
        """(map, x, y) the character is saved at."""
        raise NotImplementedError

    def set_position(self, cid, map_name, x, y, only_offline=False):
        raise NotImplementedError

    def set_job(self, cid, job, only_offline=False):
        raise NotImplementedError

    def party_exists(self, name):
        raise NotImplementedError

    def delete_party(self, name):
        raise NotImplementedError

    def hotkey(self, cid, slot):
        """(type, itemskill_id, skill_lvl) of a hotkey slot, or None when it is empty."""
        raise NotImplementedError

    def set_hotkey(self, cid, slot, kind, item_or_skill, level):
        raise NotImplementedError

    def clear_hotkey(self, cid, slot):
        raise NotImplementedError

    def put_back_all(self, saved):
        """put_back for several characters: [(cid, account, snap), ...]. Items that changed hands between them (a
        trade) are covered because every character is cleared before any is written back."""
        for cid, account, snap in saved:
            self.put_back(cid, account, snap)

    def is_online(self, cid):
        return self.online_count([cid]) > 0

    def wait_offline(self, cids, timeout=30, step=0.3):
        """True once none of these characters is logged in (the server saved them), False after timeout seconds."""
        import time
        deadline = time.time() + timeout
        while time.time() < deadline:
            if not self.online_count(cids):
                return True
            time.sleep(step)
        return False

    # The rest of the scenario API; both backends implement every name in SCENARIO_API (test_test_backend.py checks).
    SCENARIO_API = (
        "online_count", "is_online", "char_name", "account_of", "position", "set_position", "job", "set_job",
        "set_zeny", "char_fields", "set_char_fields", "party_of", "party_exists", "delete_party", "create_party",
        "party_row", "hotkey", "set_hotkey", "clear_hotkey", "hotkeys", "clear_hotkeys_below", "delete_hotkeys",
        "insert_hotkeys", "item_count", "item_amounts", "delete_items", "add_items", "add_cart_items",
        "inventory_digest", "skills", "restore_skills", "char_num_vars", "char_num_vars_like",
        "delete_char_num_vars", "quests", "delete_quests", "homunculus_count", "delete_homunculi",
        "completed_achievements", "bonus_script_count", "owned_counts", "clear_owned", "left_counts",
    )


class MariaDbBackend(TestBackend):
    """rathena's MariaDB: the code that was in manual_shots_case.py, unchanged."""

    name = "mariadb"

    def __init__(self, cmd=None, runner=_run):
        self.cmd = cmd or MARIADB_CMD
        self.runner = runner

    def sql(self, query):
        return self.runner(self.cmd, query).strip()

    def table(self, query):
        """Rows of a select with its column names (NULL kept as None)."""
        out = self.runner([a for a in self.cmd if a != "-N"], query)
        lines = out.splitlines()
        if not lines:
            return [], []
        cols = lines[0].split("\t")
        rows = [[None if v == "NULL" else v for v in line.split("\t")] for line in lines[1:]]
        return cols, rows

    @staticmethod
    def quote(v):
        return "NULL" if v is None else "'" + v.replace("\\", "\\\\").replace("'", "''") + "'"

    @staticmethod
    def tables(cid, account):
        """The rows this run can change: the character, its items, skills,
        hotkeys, variables, statuses, and the account's storage and variables."""
        return {
            "char": f"char_id={cid}",
            "inventory": f"char_id={cid}",
            "cart_inventory": f"char_id={cid}",
            "skill": f"char_id={cid}",
            "hotkey": f"char_id={cid}",
            "char_reg_num": f"char_id={cid}",
            "char_reg_str": f"char_id={cid}",
            "sc_data": f"char_id={cid}",
            "quest": f"char_id={cid}",
            "memo": f"char_id={cid}",
            "achievement": f"char_id={cid}",
            "skillcooldown": f"char_id={cid}",
            "friends": f"char_id={cid}",
            "storage": f"account_id={account}",
            "global_acc_reg_num": f"account_id={account}",
            "global_acc_reg_str": f"account_id={account}",
            "acc_reg_num": f"account_id={account}",
            "acc_reg_str": f"account_id={account}",
        }

    def snapshot(self, cid, account):
        snap = {}
        for name, where in self.tables(cid, account).items():
            cols, rows = self.table(f"select * from `{name}` where {where}")
            rows.sort(key=lambda r: [str(v) for v in r])
            snap[name] = {"cols": cols, "rows": rows}
        return snap

    def put_back(self, cid, account, snap):
        quote = self.quote
        for name, where in self.tables(cid, account).items():
            cols, rows = snap[name]["cols"], snap[name]["rows"]
            if name == "char":
                # Update in place (the row stays; `online` is the server's).
                values = ",".join(f"`{c}`={quote(v)}" for c, v in zip(cols, rows[0]) if c not in ("char_id", "online"))
                self.sql(f"update `char` set {values} where {where}")
                continue
            self.sql(f"delete from `{name}` where {where}")
            for row in rows:
                self.sql(f"insert into `{name}` ({','.join('`' + c + '`' for c in cols)}) values "
                         f"({','.join(quote(v) for v in row)})")

    def online_count(self, cids):
        return int(self.sql(f"select count(*) from `char` where online=1 and char_id in ({','.join(str(c) for c in cids)})"))

    def char_name(self, cid):
        return self.sql(f"select name from `char` where char_id={cid}")

    def account_of(self, cid):
        return int(self.sql(f"select account_id from `char` where char_id={cid}"))

    def position(self, cid):
        m, x, y = self.sql(f"select last_map,last_x,last_y from `char` where char_id={cid}").split("\t")
        return m, int(x), int(y)

    def set_job(self, cid, job, only_offline=False):
        self.sql(f"update `char` set class={int(job)} where char_id={cid}" + (" and online=0" if only_offline else ""))

    def party_exists(self, name):
        return self.sql(f"select count(*) from party where name={self.quote(name)}") != "0"

    def delete_party(self, name):
        self.sql(f"delete from party where name={self.quote(name)}")

    def hotkey(self, cid, slot):
        row = self.sql(f"select type,itemskill_id,skill_lvl from hotkey where char_id={cid} and hotkey={int(slot)}")
        return tuple(int(v) for v in row.split("\t")) if row else None

    def set_hotkey(self, cid, slot, kind, item_or_skill, level):
        self.sql(f"replace into hotkey (char_id,hotkey,type,itemskill_id,skill_lvl) values "
                 f"({cid},{int(slot)},{int(kind)},{int(item_or_skill)},{int(level)})")

    def clear_hotkey(self, cid, slot):
        self.sql(f"delete from hotkey where char_id={cid} and hotkey={int(slot)}")

    # The SQL below is the text the scenarios sent themselves before they used this class (mount_case.py `sql`),
    # character for character; test_test_backend.py holds each string.

    def is_online(self, cid):
        return self.sql(f"select online from `char` where char_id={cid}") != "0"

    def job(self, cid):
        return int(self.sql(f"select class from `char` where char_id={cid}"))

    def set_zeny(self, cid, zeny):
        self.sql(f"update `char` set zeny={int(zeny)} where char_id={cid}")

    def char_fields(self, cid, cols, backticks=True):
        """Values of these char columns as text, in order."""
        names = ",".join(f"`{c}`" for c in cols) if backticks else ",".join(cols)
        return self.sql(f"select {names} from `char` where char_id={cid}").split("\t")

    def set_char_fields(self, cid, values):
        """{column: text} written as rathena text (`col`='value'), as two_account / scrollbar / ui_live did."""
        sets = ",".join(f"`{c}`='{v}'" for c, v in values.items())
        self.sql(f"update `char` set {sets} where char_id={cid}")

    def set_position(self, cid, map_name, x, y, only_offline=False, party_id=None):
        party = "" if party_id is None else f",party_id={party_id}"
        self.sql(f"update `char` set last_map={self.quote(map_name)},last_x={int(x)},last_y={int(y)}{party} where char_id={cid}"
                 + (" and online=0" if only_offline else ""))

    def party_of(self, cid):
        """The party id as text; "0" (rathena) or "" when there is none."""
        return self.sql(f"select party_id from `char` where char_id={cid}")

    def create_party(self, name, leader_account, leader_char):
        self.sql(f"insert into party (name,exp,item,leader_id,leader_char) values ('{name}',0,0,{leader_account},{leader_char})")
        return self.sql(f"select party_id from party where name='{name}'")

    def party_row(self, name):
        """[party_id, name, leader_char] of a party, [] when there is none."""
        row = self.sql(f"select party_id,name,leader_char from party where name='{name}'")
        return row.split("\t") if row else []

    def hotkeys(self, cid):
        """Every hotkey of the character: [(hotkey, type, itemskill_id, skill_lvl)]."""
        rows = self.sql(f"select hotkey,type,itemskill_id,skill_lvl from hotkey where char_id={cid}")
        return [tuple(int(v) for v in r.split("\t")) for r in rows.splitlines() if r]

    def clear_hotkeys_below(self, cid, slot):
        self.sql(f"delete from hotkey where char_id={cid} and hotkey<{int(slot)}")

    def delete_hotkeys(self, cid, slots):
        self.sql(f"delete from hotkey where char_id={cid} and hotkey in ({','.join(str(int(s)) for s in slots)})")

    def insert_hotkeys(self, cid, rows):
        """rows: (hotkey, type, itemskill_id, skill_lvl), one insert for all of them."""
        self.sql("insert into hotkey (char_id,hotkey,type,itemskill_id,skill_lvl) values " +
                 ",".join(f"({cid},{k},{t},{i},{l})" for k, t, i, l in rows))

    def item_count(self, cid, nameid):
        """Bag rows of an item (not the amount)."""
        return int(self.sql(f"select count(*) from inventory where char_id={cid} and nameid={nameid}"))

    def item_amounts(self, cid, nameids):
        """[(nameid, amount)] of the bag rows of these items; nameids is a tuple (written as its repr, as before)."""
        rows = self.sql(f"select nameid,amount from inventory where char_id={cid} and nameid in {tuple(nameids)}")
        return [tuple(int(v) for v in r.split("\t")) for r in rows.splitlines() if r]

    def delete_items(self, cid, nameids):
        self.sql(f"delete from inventory where char_id={cid} and nameid in ({','.join(map(str, nameids))})")

    def add_items(self, cid, cols, rows):
        """Bag rows: cols like ("nameid", "amount", "equip", "identify"), rows of values in that order."""
        self.sql(f"insert into inventory (char_id,{','.join(cols)}) values " +
                 ",".join(f"({cid},{','.join(str(v) for v in r)})" for r in rows))

    def add_cart_items(self, cid, cols, rows):
        self.sql(f"insert into cart_inventory (char_id,{','.join(cols)}) values " +
                 ",".join(f"({cid},{','.join(str(v) for v in r)})" for r in rows))

    def inventory_digest(self, cid):
        """The bag as text (gps_case compares it before and after)."""
        return self.sql(f"select nameid,amount,equip,identify,refine,attribute,card0,card1,card2,card3,unique_id "
                        f"from inventory where char_id={cid} order by id")

    def skills(self, cid):
        """[(id, lv, flag)]."""
        rows = self.sql(f"select id,lv,flag from skill where char_id={cid}")
        return [tuple(int(v) for v in r.split("\t")) for r in rows.splitlines() if r]

    def restore_skills(self, cid, skills):
        self.sql(f"delete from skill where char_id={cid}")
        for row in skills:
            self.sql(f"insert into skill (char_id,id,lv,flag) values ({cid},{','.join(str(v) for v in row)})")

    def char_num_vars(self, cid, keys):
        """[(key, value)] of these permanent character variables; keys is a tuple."""
        rows = self.sql(f"select `key`,value from char_reg_num where char_id={cid} and `key` in {tuple(keys)}")
        return [tuple(r.split("\t")) for r in rows.splitlines() if r]

    def char_num_vars_like(self, cid, prefix):
        rows = self.sql(f"select `key`,`value` from char_reg_num where char_id={cid} and `key` like '{prefix}%'")
        return [tuple(r.split("\t")) for r in rows.splitlines() if r]

    def delete_char_num_vars(self, cid, keys):
        self.sql(f"delete from char_reg_num where char_id={cid} and `key` in {tuple(keys)}")

    def quests(self, cid, ids):
        rows = self.sql(f"select quest_id,state from quest where char_id={cid} and quest_id in {tuple(ids)}")
        return [tuple(int(v) for v in r.split("\t")) for r in rows.splitlines() if r]

    def delete_quests(self, cid, ids):
        self.sql(f"delete from quest where char_id={cid} and quest_id in {tuple(ids)}")

    def homunculus_count(self, cid):
        return int(self.sql(f"select count(*) from homunculus where char_id={cid}"))

    def delete_homunculi(self, cid):
        for hid in self.sql(f"select homun_id from homunculus where char_id={cid}").split():
            self.sql(f"delete from skill_homunculus where homun_id={hid}")
            self.sql(f"delete from homunculus where homun_id={hid}")

    def completed_achievements(self, cid):
        """{achievement id: completion time in unix seconds}."""
        rows = self.sql(f"select id, UNIX_TIMESTAMP(completed) from achievement where char_id={cid} and completed is not null")
        return {int(r.split("\t")[0]): int(r.split("\t")[1]) for r in rows.splitlines() if r.strip()}

    def bonus_script_count(self, cid):
        return int(self.sql(f"select count(*) from bonus_script where char_id={cid}"))

    def owned_counts(self, cid, account):
        """Rows the character owns in the bag, cart, storage, mail and pets (ui_live_checks_case needs all 0)."""
        return {t: int(self.sql(q)) for t, q in {
            "inventory": f"select count(*) from inventory where char_id={cid}",
            "cart": f"select count(*) from cart_inventory where char_id={cid}",
            "storage": f"select count(*) from storage where account_id={account}",
            "mail": f"select count(*) from mail where send_id={cid} or dest_id={cid}",
            "pet": f"select count(*) from pet where account_id={account}"}.items()}

    def clear_owned(self, cid, account):
        """Empties the bag, cart, storage and pets again (they started empty)."""
        self.sql(f"delete from inventory where char_id={cid}")
        self.sql(f"delete from cart_inventory where char_id={cid}")
        self.sql(f"delete from storage where account_id={account}")
        self.sql(f"delete from pet where account_id={account}")

    def left_counts(self, cid, account, party_name):
        """[bag, cart, storage, pets, mail, parties named party_name] after a run."""
        return [int(v) for v in self.sql(f"select (select count(*) from inventory where char_id={cid}),"
                                         f"(select count(*) from cart_inventory where char_id={cid}),"
                                         f"(select count(*) from storage where account_id={account}),"
                                         f"(select count(*) from pet where account_id={account}),"
                                         f"(select count(*) from mail where send_id={cid} or dest_id={cid}),"
                                         f"(select count(*) from party where name='{party_name}')").split("\t")]


class PostgresBackend(TestBackend):
    """ro_server's PostgreSQL (ro_server/db/migrations/0001_accounts_and_characters.sql).

    rathena table               ro_server
    char                        "char" (updated in place)
    inventory                   item, container 0, by char_id
    cart_inventory              item, container 1, by char_id
    storage                     item, container 2, by account_id
      (card0..3, option_*)      item_card, item_option (rows of those items)
    skill                       skill
    hotkey                      hotkey
    char_reg_num / _str         char_var (num_value / str_value; str_value is bytea since 0002)
    global_acc_reg_num / _str   account_var, global = true
    acc_reg_num / _str          account_var, global = false
    quest                       quest     (when the database has it: 0005_quests.sql)
    friends                     friends   (when the database has it: 0007_parties_and_friends.sql)

    Values travel as JSON (json_agg / json_populate_recordset), so types,
    NULLs, bytea and timestamps come back exactly.
    """

    name = "postgres"
    #: rathena tables without a ro_server counterpart in any migration. Empty since 2026-12-12: sc_data (0013),
    #: memo and skillcooldown (0011) and achievement (0008) were added; they are in OPTIONAL like quest and friends.
    GAPS = {}
    #: Per-character tables that newer migrations add; used when the database has them.
    OPTIONAL = {"quest": "char_id", "friends": "char_id", "achievement": "char_id", "memo": "char_id",
                "skillcooldown": "char_id", "sc_data": "char_id"}

    def __init__(self, cmd=None, runner=_run_stdin):
        self.cmd = cmd or postgres_cmd()
        self.runner = runner

    def sql(self, query):
        return self.runner(self.cmd, query).strip()

    def rows(self, query):
        """A select as (cols, rows) through json_agg, so types, NULLs and text survive the shell."""
        out = self.sql(f"select coalesce(json_agg(t), '[]'::json) from ({query}) t")
        data = json.loads(out or "[]")
        if not data:
            return [], []
        cols = list(data[0].keys())
        return cols, [[r[c] for c in cols] for r in data]

    @staticmethod
    def quote(v):
        return "NULL" if v is None else "'" + str(v).replace("'", "''") + "'"

    @staticmethod
    def items_where(cid, account, alias="item"):
        """The character's inventory and cart and the account's storage."""
        return (f"(({alias}.container in (0, 1) and {alias}.char_id = {cid})"
                f" or ({alias}.container = 2 and {alias}.account_id = {account}))")

    def existing_tables(self):
        return set(self.sql("select string_agg(table_name, ' ') from information_schema.tables "
                            "where table_schema = 'public'").split())

    def gaps(self):
        """GAPS plus the optional tables this database does not have yet."""
        have = self.existing_tables()
        return {**self.GAPS, **{t: "table not in this database (migration not applied)" for t in self.OPTIONAL if t not in have}}

    def selects(self, cid, account):
        """Snapshot name -> select of its rows."""
        items = self.items_where(cid, account, "i")
        have = self.existing_tables()
        selects = {
            "char": f'select * from "char" where char_id = {cid}',
            "item": f"select i.* from item i where {items}",
            "item_card": f"select c.* from item_card c join item i on i.id = c.item_id where {items}",
            "item_option": f"select o.* from item_option o join item i on i.id = o.item_id where {items}",
            "skill": f"select * from skill where char_id = {cid}",
            "hotkey": f"select * from hotkey where char_id = {cid}",
            "char_var": f"select * from char_var where char_id = {cid}",
            "account_var": f"select * from account_var where account_id = {account}",
        }
        selects.update({t: f'select * from "{t}" where {key} = {cid}' for t, key in self.OPTIONAL.items() if t in have})
        return selects

    def snapshot(self, cid, account):
        snap = {}
        for name, query in self.selects(cid, account).items():
            cols, rows = self.rows(query)
            rows.sort(key=lambda r: [json.dumps(v, sort_keys=True) for v in r])
            snap[name] = {"cols": cols, "rows": rows}
        return snap

    def _insert(self, table, cols, rows, overriding=False):
        if not rows:
            return
        records = json.dumps([dict(zip(cols, r)) for r in rows]).replace("'", "''")
        column_list = ",".join(f'"{c}"' for c in cols)
        self.sql(f'insert into "{table}" ({column_list}) {"overriding system value " if overriding else ""}'
                 f"select {column_list} from json_populate_recordset(null::public.\"{table}\", '{records}')")

    def put_back(self, cid, account, snap):
        char = snap["char"]
        if char["rows"]:
            # Update in place from the saved row (json_populate_record keeps the column types).
            record = json.dumps(dict(zip(char["cols"], char["rows"][0]))).replace("'", "''")
            sets = ",".join(f'"{c}" = r."{c}"' for c in char["cols"] if c != "char_id")
            self.sql(f'update "char" set {sets} from (select * from json_populate_record(null::public."char", \'{record}\')) r '
                     f'where "char".char_id = {cid}')
        # item_card / item_option rows go with their items (ON DELETE CASCADE). Rows with a saved id are cleared too:
        # ro_server keeps an item's id when it changes owner (a trade), so it may sit with another character now.
        saved_ids = [str(r[snap["item"]["cols"].index("id")]) for r in snap["item"]["rows"]] if snap["item"]["rows"] else []
        moved = f" or id in ({','.join(saved_ids)})" if saved_ids else ""
        self.sql(f"delete from item where {self.items_where(cid, account)}{moved}")
        self._insert("item", snap["item"]["cols"], snap["item"]["rows"], overriding=True)
        self._insert("item_card", snap["item_card"]["cols"], snap["item_card"]["rows"])
        self._insert("item_option", snap["item_option"]["cols"], snap["item_option"]["rows"])
        rest = [("skill", f"char_id = {cid}"), ("hotkey", f"char_id = {cid}"),
                ("char_var", f"char_id = {cid}"), ("account_var", f"account_id = {account}")]
        rest += [(t, f"{key} = {cid}") for t, key in self.OPTIONAL.items() if t in snap]
        for name, where in rest:
            self.sql(f'delete from "{name}" where {where}')
            self._insert(name, snap[name]["cols"], snap[name]["rows"])

    def put_back_all(self, saved):
        # Clear every character's items first: an item that moved between them keeps its id on ro_server.
        for cid, account, snap in saved:
            self.sql(f"delete from item where {self.items_where(cid, account)}")
        for cid, account, snap in saved:
            self.put_back(cid, account, snap)

    def online_count(self, cids):
        """ro_server has no online column: asks its MCP list_sessions (RO_SERVER_MCP_INFO, the server's McpInfoFile).
        Without it the characters are taken to be offline."""
        info = os.environ.get("RO_SERVER_MCP_INFO")
        if not info:
            return 0
        sys.path.insert(0, os.path.join(REPO_ROOT, "ro_server", "tools", "gate"))
        from g4_mcp import Mcp  # noqa: E402
        sessions = Mcp(info).call("list_sessions", level="observe").get("value") or []
        return sum(1 for s in sessions if s.get("charId") in set(cids) or s.get("char_id") in set(cids))

    def char_name(self, cid):
        return self.sql(f'select name from "char" where char_id = {cid}')

    def account_of(self, cid):
        return int(self.sql(f'select account_id from "char" where char_id = {cid}'))

    def position(self, cid):
        m, x, y = self.sql(f'select last_map, last_x, last_y from "char" where char_id = {cid}').split("|")
        return m, int(x), int(y)

    def set_job(self, cid, job, only_offline=False):
        if only_offline and self.online_count([cid]):
            return
        self.sql(f'update "char" set class = {int(job)} where char_id = {cid}')

    def party_exists(self, name):
        return self.sql(f"select count(*) from party where name = {self.quote(name)}") != "0"

    def delete_party(self, name):
        self.sql(f'update "char" set party_id = null where party_id in (select party_id from party where name = {self.quote(name)})')
        self.sql(f"delete from party where name = {self.quote(name)}")

    def hotkey(self, cid, slot):
        row = self.sql(f"select type, itemskill_id, skill_lvl from hotkey where char_id = {cid} and hotkey = {int(slot)}")
        return tuple(int(v) for v in row.split("|")) if row else None

    def set_hotkey(self, cid, slot, kind, item_or_skill, level):
        self.sql(f"insert into hotkey (char_id, hotkey, type, itemskill_id, skill_lvl) values "
                 f"({cid}, {int(slot)}, {int(kind)}, {int(item_or_skill)}, {int(level)}) on conflict (char_id, hotkey) do update "
                 f"set type = excluded.type, itemskill_id = excluded.itemskill_id, skill_lvl = excluded.skill_lvl")

    def clear_hotkey(self, cid, slot):
        self.sql(f"delete from hotkey where char_id = {cid} and hotkey = {int(slot)}")

    REFS = {"party_id", "guild_id", "pet_id", "homun_id", "elemental_id"}

    def _row(self, query):
        """One row as a list of text (psql -A -t: | between columns, NULL as empty)."""
        out = self.sql(query)
        return out.split("|") if out else []

    def _rows(self, query):
        return [r.split("|") for r in self.sql(query).splitlines() if r]

    def job(self, cid):
        return int(self.sql(f'select class from "char" where char_id = {cid}'))

    def set_zeny(self, cid, zeny):
        self.sql(f'update "char" set zeny = {int(zeny)} where char_id = {cid}')

    def char_fields(self, cid, cols, backticks=True):
        # No party/guild/... is NULL on ro_server and 0 on rathena: read as 0 so scenarios see the same text.
        names = ",".join(f'coalesce("{c}", 0)' if c in self.REFS else f'"{c}"' for c in cols)
        return self._row(f'select {names} from "char" where char_id = {cid}')

    def set_char_fields(self, cid, values):
        sets = ",".join(f'"{c}" = ' + ("NULL" if c in self.REFS and str(v) in ("0", "") else self.quote(v))
                        for c, v in values.items())
        self.sql(f'update "char" set {sets} where char_id = {cid}')

    def set_position(self, cid, map_name, x, y, only_offline=False, party_id=None):
        if only_offline and self.online_count([cid]):
            return
        party = "" if party_id is None else (", party_id = NULL" if str(party_id) in ("0", "") else f", party_id = {int(party_id)}")
        self.sql(f'update "char" set last_map = {self.quote(map_name)}, last_x = {int(x)}, last_y = {int(y)}{party} '
                 f"where char_id = {cid}")

    def party_of(self, cid):
        return self.sql(f'select coalesce(party_id, 0) from "char" where char_id = {cid}')

    def create_party(self, name, leader_account, leader_char):
        return self.sql(f"insert into party (name, exp, item, leader_id, leader_char) values "
                        f"({self.quote(name)}, 0, 0, {leader_account}, {leader_char}) returning party_id")

    def party_row(self, name):
        return self._row(f"select party_id, name, leader_char from party where name = {self.quote(name)}")

    def hotkeys(self, cid):
        return [tuple(int(v) for v in r) for r in
                self._rows(f"select hotkey, type, itemskill_id, skill_lvl from hotkey where char_id = {cid}")]

    def clear_hotkeys_below(self, cid, slot):
        self.sql(f"delete from hotkey where char_id = {cid} and hotkey < {int(slot)}")

    def delete_hotkeys(self, cid, slots):
        self.sql(f"delete from hotkey where char_id = {cid} and hotkey in ({','.join(str(int(s)) for s in slots)})")

    def insert_hotkeys(self, cid, rows):
        self.sql("insert into hotkey (char_id, hotkey, type, itemskill_id, skill_lvl) values " +
                 ",".join(f"({cid},{k},{t},{i},{l})" for k, t, i, l in rows))

    def item_count(self, cid, nameid):
        return int(self.sql(f"select count(*) from item where container = 0 and char_id = {cid} and nameid = {nameid}"))

    def item_amounts(self, cid, nameids):
        ids = ",".join(str(int(n)) for n in nameids)
        return [tuple(int(v) for v in r) for r in
                self._rows(f"select nameid, amount from item where container = 0 and char_id = {cid} and nameid in ({ids})")]

    def delete_items(self, cid, nameids):
        self.sql(f"delete from item where container = 0 and char_id = {cid} and nameid in ({','.join(map(str, nameids))})")

    @staticmethod
    def _item_value(col, v):
        return ("true" if int(v) else "false") if col == "identify" else str(v)

    def _add(self, container, cid, cols, rows):
        values = ",".join(f"({container},{cid}," + ",".join(self._item_value(c, v) for c, v in zip(cols, r)) + ")" for r in rows)
        self.sql(f"insert into item (container, char_id, {', '.join(cols)}) values {values}")

    def add_items(self, cid, cols, rows):
        self._add(0, cid, cols, rows)

    def add_cart_items(self, cid, cols, rows):
        self._add(1, cid, cols, rows)

    def inventory_digest(self, cid):
        """The bag as text: rathena's columns, the cards from item_card (slot 0-3, 0 when empty)."""
        cards = ",".join(f"coalesce((select card_id from item_card c where c.item_id = i.id and c.slot = {s}), 0)" for s in range(4))
        return self.sql(f"select nameid, amount, equip, identify, refine, attribute, {cards}, unique_id "
                        f"from item i where container = 0 and char_id = {cid} order by id")

    def skills(self, cid):
        return [tuple(int(v) for v in r) for r in self._rows(f"select id, lv, flag from skill where char_id = {cid}")]

    def restore_skills(self, cid, skills):
        self.sql(f"delete from skill where char_id = {cid}")
        if skills:
            self.sql("insert into skill (char_id, id, lv, flag) values " +
                     ",".join(f"({cid},{','.join(str(v) for v in r)})" for r in skills))

    @staticmethod
    def _in(values):
        return "(" + ",".join(PostgresBackend.quote(str(v)) if isinstance(v, str) else str(int(v)) for v in values) + ")"

    def char_num_vars(self, cid, keys):
        return [tuple(r) for r in self._rows(f"select key, num_value from char_var where char_id = {cid} "
                                             f"and num_value is not null and key in {self._in(keys)}")]

    def char_num_vars_like(self, cid, prefix):
        return [tuple(r) for r in self._rows(f"select key, num_value from char_var where char_id = {cid} "
                                             f"and num_value is not null and key like {self.quote(prefix + '%')}")]

    def delete_char_num_vars(self, cid, keys):
        self.sql(f"delete from char_var where char_id = {cid} and num_value is not null and key in {self._in(keys)}")

    def quests(self, cid, ids):
        return [tuple(int(v) for v in r) for r in
                self._rows(f"select quest_id, state from quest where char_id = {cid} and quest_id in {self._in(ids)}")]

    def delete_quests(self, cid, ids):
        self.sql(f"delete from quest where char_id = {cid} and quest_id in {self._in(ids)}")

    def homunculus_count(self, cid):
        return int(self.sql(f"select count(*) from homunculus where char_id = {cid}"))

    def delete_homunculi(self, cid):
        # skill_homunculus goes with it (ON DELETE CASCADE).
        self.sql(f"delete from homunculus where char_id = {cid}")

    def completed_achievements(self, cid):
        return {int(a): int(b) for a, b in self._rows(
            f"select id, extract(epoch from completed)::bigint from achievement where char_id = {cid} and completed is not null")}

    def bonus_script_count(self, cid):
        return int(self.sql(f"select count(*) from bonus_script where char_id = {cid}"))

    def owned_counts(self, cid, account):
        return {t: int(self.sql(q)) for t, q in {
            "inventory": f"select count(*) from item where container = 0 and char_id = {cid}",
            "cart": f"select count(*) from item where container = 1 and char_id = {cid}",
            "storage": f"select count(*) from item where container = 2 and account_id = {account}",
            "mail": f"select count(*) from mail where send_id = {cid} or dest_id = {cid}",
            "pet": f"select count(*) from pet where account_id = {account}"}.items()}

    def clear_owned(self, cid, account):
        self.sql(f"delete from item where (container in (0, 1) and char_id = {cid}) or (container = 2 and account_id = {account})")
        self.sql(f"delete from pet where account_id = {account}")

    def left_counts(self, cid, account, party_name):
        return [int(v) for v in self._row(
            f"select (select count(*) from item where container = 0 and char_id = {cid}),"
            f"(select count(*) from item where container = 1 and char_id = {cid}),"
            f"(select count(*) from item where container = 2 and account_id = {account}),"
            f"(select count(*) from pet where account_id = {account}),"
            f"(select count(*) from mail where send_id = {cid} or dest_id = {cid}),"
            f"(select count(*) from party where name = {self.quote(party_name)})")]


BACKENDS = {"mariadb": MariaDbBackend, "postgres": PostgresBackend}


def get_backend(name=None):
    """The backend named by name or RO_TEST_BACKEND; MariaDB (rathena) when neither is set."""
    name = (name or os.environ.get("RO_TEST_BACKEND") or "mariadb").lower()
    if name not in BACKENDS:
        raise ValueError(f"unknown test backend {name!r}; known: {', '.join(BACKENDS)}")
    return BACKENDS[name]()
