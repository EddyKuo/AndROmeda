#!/usr/bin/env python3
"""Self-test of tools/mcp/scenarios/test_backend.py (PRD M0-6).

Offline (always):
  - MariaDbBackend issues exactly the SQL the old manual_shots_case.py
    snapshot / put_back issued (the old code is kept below as the reference).
  - PostgresBackend reads json_agg output and writes the tables back in order.
Live (when the containers are up; --offline skips):
  - rathena MariaDB: the new snapshot of a test character equals the old
    code's snapshot (read only).
  - ro_server PostgreSQL: a scratch database with ro_server's migrations, a
    character with items, cards, options, skills, hotkeys and variables;
    snapshot, change everything, put_back, snapshot again == the first one.
    The scratch database is dropped at the end.

  python tools/testing/test_test_backend.py [--offline]
"""
from __future__ import annotations

import os
import subprocess
import sys
import uuid
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / 'tools' / 'mcp' / 'scenarios'))
import test_backend as tb  # noqa: E402

FAILURES: list[str] = []


def check(title: str, ok: bool, detail: str = '') -> None:
    print(('ok    ' if ok else 'FAIL  ') + title + (f'  ({detail})' if detail and not ok else ''))
    if not ok:
        FAILURES.append(title)


# ---- the code manual_shots_case.py had before M0-6, verbatim apart from the runner ----

def legacy_snapshot_and_put_back(run):
    DB = tb.MARIADB_CMD

    def sql(query):
        return run(DB, query).strip()

    def table(query):
        out = run([a for a in DB if a != "-N"], query)
        lines = out.splitlines()
        if not lines:
            return [], []
        cols = lines[0].split("\t")
        rows = [[None if v == "NULL" else v for v in line.split("\t")] for line in lines[1:]]
        return cols, rows

    def quote(v):
        return "NULL" if v is None else "'" + v.replace("\\", "\\\\").replace("'", "''") + "'"

    def tables(cid, account):
        return {
            "char": f"char_id={cid}", "inventory": f"char_id={cid}", "cart_inventory": f"char_id={cid}",
            "skill": f"char_id={cid}", "hotkey": f"char_id={cid}", "char_reg_num": f"char_id={cid}",
            "char_reg_str": f"char_id={cid}", "sc_data": f"char_id={cid}", "quest": f"char_id={cid}",
            "memo": f"char_id={cid}", "achievement": f"char_id={cid}", "skillcooldown": f"char_id={cid}",
            "friends": f"char_id={cid}", "storage": f"account_id={account}",
            "global_acc_reg_num": f"account_id={account}", "global_acc_reg_str": f"account_id={account}",
            "acc_reg_num": f"account_id={account}", "acc_reg_str": f"account_id={account}",
        }

    def snapshot(cid, account):
        snap = {}
        for name, where in tables(cid, account).items():
            cols, rows = table(f"select * from `{name}` where {where}")
            rows.sort(key=lambda r: [str(v) for v in r])
            snap[name] = {"cols": cols, "rows": rows}
        return snap

    def put_back(cid, account, snap):
        for name, where in tables(cid, account).items():
            cols, rows = snap[name]["cols"], snap[name]["rows"]
            if name == "char":
                values = ",".join(f"`{c}`={quote(v)}" for c, v in zip(cols, rows[0]) if c not in ("char_id", "online"))
                sql(f"update `char` set {values} where {where}")
                continue
            sql(f"delete from `{name}` where {where}")
            for row in rows:
                sql(f"insert into `{name}` ({','.join('`' + c + '`' for c in cols)}) values "
                    f"({','.join(quote(v) for v in row)})")

    return snapshot, put_back


class FakeMaria:
    """Answers selects with a fixed table per name and records every statement."""

    def __init__(self):
        self.calls: list[tuple[tuple[str, ...], str]] = []

    def __call__(self, cmd, query):
        self.calls.append((tuple(cmd), query))
        if query.startswith('select * from `char`'):
            return "char_id\tname\tzeny\tonline\n150008\tSkill'Test\t100\t0\n"
        if query.startswith('select * from `inventory`'):
            return "id\tnameid\tamount\tcard0\n2\t501\t5\tNULL\n1\t1201\t1\t0\n"
        if query.startswith('select * from `char_reg_str`'):
            return "char_id\tkey\tindex\tvalue\n150008\ta\\\\b\t0\tit's\n"
        return ''


def offline_mariadb() -> None:
    old_run, new_run = FakeMaria(), FakeMaria()
    old_snapshot, old_put_back = legacy_snapshot_and_put_back(old_run)
    new = tb.MariaDbBackend(runner=new_run)
    old_snap, new_snap = old_snapshot(150008, 2000005), new.snapshot(150008, 2000005)
    check('mariadb snapshot equals the old code', old_snap == new_snap)
    check('mariadb snapshot reads 18 tables', len(new_snap) == 18 and len(new_run.calls) == 18, str(len(new_snap)))
    old_run.calls.clear()
    new_run.calls.clear()
    old_put_back(150008, 2000005, old_snap)
    new.put_back(150008, 2000005, new_snap)
    check('mariadb put_back issues the same statements', old_run.calls == new_run.calls,
          f'{len(old_run.calls)} vs {len(new_run.calls)}')
    check('mariadb put_back keeps online out of the update',
          any(q.startswith('update `char` set `name`=\'Skill\'\'Test\',`zeny`=\'100\' where') for _, q in new_run.calls))


class FakePostgres:
    def __init__(self, answers: dict[str, str]):
        self.answers, self.calls = answers, []

    def __call__(self, cmd, query):
        self.calls.append(query)
        for key, answer in self.answers.items():
            if key in query:
                return answer
        return '[]' if query.startswith('select coalesce(json_agg') else ''


def offline_postgres() -> None:
    fake = FakePostgres({
        'from "char" where': '[{"char_id": 150000, "name": "A\'b", "zeny": 5, "last_map": "prontera"}]',
        'from item i where': '[{"id": 9, "container": 0, "char_id": 150000, "nameid": 501, "amount": 2},'
                             ' {"id": 3, "container": 2, "char_id": null, "nameid": 1201, "amount": 1}]',
        'from item_card c': '[{"item_id": 3, "slot": 0, "card_id": 4001}]',
        'from char_var': '[{"char_id": 150000, "key": "q", "index": 0, "num_value": null, "str_value": "x\'y"}]',
        'information_schema.tables': 'account char item quest',
        'from "quest" where': '[{"char_id": 150000, "quest_id": 1000, "state": 1}]',
    })
    pg = tb.PostgresBackend(runner=fake)
    snap = pg.snapshot(150000, 2000000)
    check('postgres snapshot has its 8 tables plus quest (friends is not in this database)', sorted(snap) == sorted(
        ['char', 'item', 'item_card', 'item_option', 'skill', 'hotkey', 'char_var', 'account_var', 'quest']), str(sorted(snap)))
    check('postgres rows are sorted and typed', snap['item']['rows'][0][0] == 3 and snap['item']['rows'][0][2] is None)
    check('postgres gaps name the rathena tables without a counterpart',
          set(pg.gaps()) == {'sc_data', 'memo', 'achievement', 'skillcooldown', 'friends'}, str(set(pg.gaps())))
    fake.calls.clear()
    pg.put_back(150000, 2000000, snap)
    fake.calls = [q for q in fake.calls if 'information_schema' not in q]
    order = [q.split()[0] + ' ' + q.split()[2] for q in fake.calls]
    check('postgres put_back: char, items, cards, then the rest', order[:3] == ['update set', 'delete item', 'insert "item"']
          and order[3] == 'insert "item_card"', str(order))
    check('postgres keeps item ids (overriding system value)', 'overriding system value' in fake.calls[2])
    check('postgres quotes text inside the json', "x''y" in ' '.join(fake.calls) and "A''b" in fake.calls[0])
    check('postgres skips empty tables', not any('"item_option"' in q and q.startswith('insert') for q in fake.calls))
    check('postgres puts back quest rows', any(q.startswith('insert into "quest"') for q in fake.calls))


# ---- the scenario API (PRD M0-6): the SQL the scenarios sent themselves before ----

class Recorder:
    """A runner that records every query and answers from a table of (prefix, answer)."""

    def __init__(self, answers=()):
        self.answers, self.queries = list(answers), []

    def __call__(self, cmd, query):
        self.queries.append(query)
        for prefix, answer in self.answers:
            if query.startswith(prefix):
                return answer
        return ''


C, A = 150008, 2000005

# (call on the backend, the exact text the scenario sent before, scenario:line it came from)
MARIA_SQL = [
    (lambda b: b.is_online(C), "select online from `char` where char_id=150008", "manual_shots_case.py:544 and 20 others"),
    (lambda b: b.account_of(C), "select account_id from `char` where char_id=150008", "manual_shots_case.py:543"),
    (lambda b: b.char_name(C), "select name from `char` where char_id=150008", "two_account_case.py:260"),
    (lambda b: b.job(C), "select class from `char` where char_id=150008", "chrome_case.py:48"),
    (lambda b: b.set_job(C, 4215), "update `char` set class=4215 where char_id=150008", "clientfix3_case.py:162"),
    (lambda b: b.set_job(C, 4046, only_offline=True), "update `char` set class=4046 where char_id=150008 and online=0",
     "mount_case.py:173"),
    (lambda b: b.position(C), "select last_map,last_x,last_y from `char` where char_id=150008", "npc_links_case.py:67"),
    (lambda b: b.set_position(C, "prontera", 156, 191), "update `char` set last_map='prontera',last_x=156,last_y=191 where char_id=150008",
     "two_account_case.py:265"),
    (lambda b: b.set_position(C, "prontera", 156, 191, only_offline=True),
     "update `char` set last_map='prontera',last_x=156,last_y=191 where char_id=150008 and online=0", "mount_case.py:172"),
    (lambda b: b.set_position(C, "e_tower", 75, 108, party_id=7),
     "update `char` set last_map='e_tower',last_x=75,last_y=108,party_id=7 where char_id=150008", "memorial_case.py:177"),
    (lambda b: b.set_zeny(C, 0), "update `char` set zeny=0 where char_id=150008", "gps_case.py:301"),
    (lambda b: b.char_fields(C, ["class", "zeny"]), "select `class`,`zeny` from `char` where char_id=150008",
     "two_account_case.py:230 (CHAR_COLUMNS)"),
    (lambda b: b.char_fields(C, ("last_map", "last_x", "last_y", "zeny"), backticks=False),
     "select last_map,last_x,last_y,zeny from `char` where char_id=150008", "gps_case.py:86"),
    (lambda b: b.set_char_fields(C, {"class": "4046", "zeny": "5"}), "update `char` set `class`='4046',`zeny`='5' where char_id=150008",
     "two_account_case.py:315"),
    (lambda b: b.party_of(C), "select party_id from `char` where char_id=150008", "net_layer_case.py:136"),
    (lambda b: b.party_exists("TwoAcctCheck"), "select count(*) from party where name='TwoAcctCheck'", "two_account_case.py:258"),
    (lambda b: b.delete_party("TwoAcctCheck"), "delete from party where name='TwoAcctCheck'", "two_account_case.py:323"),
    (lambda b: b.party_row("MemorialCase"), "select party_id,name,leader_char from party where name='MemorialCase'",
     "memorial_case.py:141"),
    (lambda b: b.hotkey(C, 0), "select type,itemskill_id,skill_lvl from hotkey where char_id=150008 and hotkey=0", "skill_case.py:97"),
    (lambda b: b.set_hotkey(C, 0, 1, 14, 10),
     "replace into hotkey (char_id,hotkey,type,itemskill_id,skill_lvl) values (150008,0,1,14,10)", "skill_case.py:98"),
    (lambda b: b.clear_hotkey(C, 0), "delete from hotkey where char_id=150008 and hotkey=0", "skill_case.py:183"),
    (lambda b: b.hotkeys(C), "select hotkey,type,itemskill_id,skill_lvl from hotkey where char_id=150008", "cooldown_case.py:49"),
    (lambda b: b.clear_hotkeys_below(C, 4), "delete from hotkey where char_id=150008 and hotkey<4", "cooldown_case.py:53"),
    (lambda b: b.delete_hotkeys(C, [0, 1]), "delete from hotkey where char_id=150008 and hotkey in (0,1)", "clientfix_case.py:178"),
    (lambda b: b.insert_hotkeys(C, [(0, 1, 33, 1), (2, 0, 607, 0)]),
     "insert into hotkey (char_id,hotkey,type,itemskill_id,skill_lvl) values (150008,0,1,33,1),(150008,2,0,607,0)",
     "cooldown_case.py:54"),
    (lambda b: b.item_count(C, 607), "select count(*) from inventory where char_id=150008 and nameid=607", "cooldown_case.py:50"),
    (lambda b: b.item_amounts(C, (715, 716, 717)),
     "select nameid,amount from inventory where char_id=150008 and nameid in (715, 716, 717)", "no_gemstone_case.py:167"),
    (lambda b: b.delete_items(C, (607, 11624)), "delete from inventory where char_id=150008 and nameid in (607,11624)",
     "cooldown_case.py:97"),
    (lambda b: b.add_items(C, ("nameid", "amount", "equip", "identify"), [(13150, 1, 34, 1), (13200, 200, 32768, 1)]),
     "insert into inventory (char_id,nameid,amount,equip,identify) values (150008,13150,1,34,1),(150008,13200,200,32768,1)",
     "clientfix3_case.py:163"),
    (lambda b: b.add_cart_items(C, ("nameid", "amount", "identify"), [(501, 5, 1)]),
     "insert into cart_inventory (char_id,nameid,amount,identify) values (150008,501,5,1)", "clientfix4_case.py:63"),
    (lambda b: b.inventory_digest(C),
     "select nameid,amount,equip,identify,refine,attribute,card0,card1,card2,card3,unique_id from inventory where char_id=150008 order by id",
     "gps_case.py:87"),
    (lambda b: b.skills(C), "select id,lv,flag from skill where char_id=150008", "ui_live_checks_case.py:454"),
    (lambda b: b.char_num_vars(C, ("etower_timer", "etower_partyid")),
     "select `key`,value from char_reg_num where char_id=150008 and `key` in ('etower_timer', 'etower_partyid')",
     "memorial_case.py:139"),
    (lambda b: b.char_num_vars_like(C, "PC_FEEL"),
     "select `key`,`value` from char_reg_num where char_id=150008 and `key` like 'PC_FEEL%'", "clientfix3_case.py:103"),
    (lambda b: b.delete_char_num_vars(C, ("etower_timer", "etower_partyid")),
     "delete from char_reg_num where char_id=150008 and `key` in ('etower_timer', 'etower_partyid')", "memorial_case.py:278"),
    (lambda b: b.quests(C, (60200, 60201)), "select quest_id,state from quest where char_id=150008 and quest_id in (60200, 60201)",
     "memorial_case.py:138"),
    (lambda b: b.delete_quests(C, (60200, 60201)), "delete from quest where char_id=150008 and quest_id in (60200, 60201)",
     "memorial_case.py:277"),
    (lambda b: b.homunculus_count(C), "select count(*) from homunculus where char_id=150008", "login_control_case.py:68"),
    (lambda b: b.completed_achievements(C),
     "select id, UNIX_TIMESTAMP(completed) from achievement where char_id=150008 and completed is not null", "login_control_case.py:108"),
    (lambda b: b.bonus_script_count(C), "select count(*) from bonus_script where char_id=150008", "no_gemstone_case.py:140"),
    (lambda b: b.online_count([C, 150012]), "select count(*) from `char` where online=1 and char_id in (150008,150012)",
     "two_account_case.py:255"),
]

# Several statements in a row (setup / restore blocks the scenarios had).
MARIA_SEQ = [
    (lambda b: b.create_party("MemorialCase", 2000008, 150011),
     ["insert into party (name,exp,item,leader_id,leader_char) values ('MemorialCase',0,0,2000008,150011)",
      "select party_id from party where name='MemorialCase'"], "memorial_case.py:173-174"),
    (lambda b: b.restore_skills(C, [(1, 9, 0), (142, 1, 0)]),
     ["delete from skill where char_id=150008", "insert into skill (char_id,id,lv,flag) values (150008,1,9,0)",
      "insert into skill (char_id,id,lv,flag) values (150008,142,1,0)"], "ui_live_checks_case.py:497-499"),
    (lambda b: b.delete_homunculi(C),
     ["select homun_id from homunculus where char_id=150008", "delete from skill_homunculus where homun_id=12",
      "delete from homunculus where homun_id=12"], "login_control_case.py:129-132"),
    (lambda b: b.owned_counts(C, A),
     ["select count(*) from inventory where char_id=150008", "select count(*) from cart_inventory where char_id=150008",
      "select count(*) from storage where account_id=2000005", "select count(*) from mail where send_id=150008 or dest_id=150008",
      "select count(*) from pet where account_id=2000005"], "ui_live_checks_case.py:455-460"),
    (lambda b: b.clear_owned(C, A),
     ["delete from inventory where char_id=150008", "delete from cart_inventory where char_id=150008",
      "delete from storage where account_id=2000005", "delete from pet where account_id=2000005"], "ui_live_checks_case.py:500-503"),
    (lambda b: b.left_counts(C, A, "UiLiveCheck"),
     ["select (select count(*) from inventory where char_id=150008),(select count(*) from cart_inventory where char_id=150008),"
      "(select count(*) from storage where account_id=2000005),(select count(*) from pet where account_id=2000005),"
      "(select count(*) from mail where send_id=150008 or dest_id=150008),(select count(*) from party where name='UiLiveCheck')"],
     "ui_live_checks_case.py:508-513"),
]

MARIA_ANSWERS = [("select online", "0"), ("select account_id", "2000005"), ("select class", "4046"),
                 ("select last_map,last_x,last_y from", "prontera\t156\t191"), ("select count(*)", "0"),
                 ("select homun_id", "12"), ("select (select", "0\t0\t0\t0\t0\t0"),
                 ("select type,itemskill_id", "1\t14\t10"), ("select hotkey,type", "0\t1\t33\t1\n2\t0\t607\t0"),
                 ("select nameid,amount", "715\t2"), ("select id,lv,flag", "1\t9\t0"), ("select quest_id", "60200\t1"),
                 ("select id, UNIX_TIMESTAMP", "220005\t1765500000")]


def offline_scenario_api() -> None:
    for name in tb.TestBackend.SCENARIO_API:
        for cls in (tb.MariaDbBackend, tb.PostgresBackend):
            check(f'{cls.__name__} has {name}', getattr(cls, name) is not getattr(tb.TestBackend, name, None) or name == 'is_online'
                  and cls is tb.PostgresBackend)
    for call, query, where in MARIA_SQL:
        rec = Recorder(MARIA_ANSWERS)
        call(tb.MariaDbBackend(runner=rec))
        check(f'mariadb sends what {where} sent', rec.queries == [query], f'{rec.queries} != {[query]}')
    for call, queries, where in MARIA_SEQ:
        rec = Recorder(MARIA_ANSWERS)
        call(tb.MariaDbBackend(runner=rec))
        check(f'mariadb sends what {where} sent', rec.queries == queries, f'{rec.queries} != {queries}')
    m = tb.MariaDbBackend(runner=Recorder(MARIA_ANSWERS))
    check('mariadb typed reads', m.position(C) == ('prontera', 156, 191) and m.job(C) == 4046 and not m.is_online(C)
          and m.hotkey(C, 0) == (1, 14, 10) and m.hotkeys(C) == [(0, 1, 33, 1), (2, 0, 607, 0)]
          and m.item_amounts(C, (715, 716)) == [(715, 2)] and m.completed_achievements(C) == {220005: 1765500000}
          and m.left_counts(C, A, 'x') == [0] * 6)

    # Postgres: ro_server's tables (item containers, char_var, NULL for no party) and psql's | separated rows.
    pg_answers = [('select class', '4046'), ('select last_map, last_x', 'prontera|156|191'), ('select coalesce(party_id', '0'),
                  ('select type, itemskill_id', '1|14|10'), ('select hotkey, type', '0|1|33|1'), ('select count(*)', '3'),
                  ('select nameid, amount', '715|2'), ('select id, extract', '220005|1765500000'),
                  ('insert into party', '42'), ('select (select', '0|0|0|0|0|0')]
    rec = Recorder(pg_answers)
    pg = tb.PostgresBackend(runner=rec)
    check('postgres typed reads', pg.position(C) == ('prontera', 156, 191) and pg.job(C) == 4046 and pg.party_of(C) == '0'
          and pg.hotkey(C, 0) == (1, 14, 10) and pg.hotkeys(C) == [(0, 1, 33, 1)] and pg.item_count(C, 607) == 3
          and pg.item_amounts(C, (715,)) == [(715, 2)] and pg.completed_achievements(C) == {220005: 1765500000}
          and pg.create_party('P', 1, 2) == '42' and pg.left_counts(C, A, 'x') == [0] * 6)
    rec.queries.clear()
    pg.set_position(C, 'prontera', 1, 2, party_id=0)
    pg.set_char_fields(C, {'party_id': '0', 'zeny': '5'})
    pg.add_items(C, ('nameid', 'amount', 'equip', 'identify'), [(13150, 1, 34, 1)])
    pg.add_cart_items(C, ('nameid', 'amount', 'identify'), [(501, 5, 0)])
    pg.set_hotkey(C, 0, 1, 14, 10)
    pg.delete_char_num_vars(C, ('a', 'b'))
    q = rec.queries
    check('postgres: no party is NULL', 'party_id = NULL' in q[0] and '"party_id" = NULL' in q[1] and '"zeny" = \'5\'' in q[1], str(q[:2]))
    check('postgres: bag and cart are item containers 0 and 1, identify a boolean',
          q[2] == 'insert into item (container, char_id, nameid, amount, equip, identify) values (0,150008,13150,1,34,true)'
          and q[3] == 'insert into item (container, char_id, nameid, amount, identify) values (1,150008,501,5,false)', str(q[2:4]))
    check('postgres: hotkey upsert', q[4].startswith('insert into hotkey') and 'on conflict (char_id, hotkey) do update' in q[4])
    check('postgres: permanent number variables are char_var rows with num_value',
          q[5] == "delete from char_var where char_id = 150008 and num_value is not null and key in ('a','b')", q[5])
    rec.queries.clear()
    pg.put_back_all([(C, A, {'char': {'cols': [], 'rows': []}, 'item': {'cols': ['id'], 'rows': [[9]]},
                             'item_card': {'cols': [], 'rows': []}, 'item_option': {'cols': [], 'rows': []},
                             'skill': {'cols': [], 'rows': []}, 'hotkey': {'cols': [], 'rows': []},
                             'char_var': {'cols': [], 'rows': []}, 'account_var': {'cols': [], 'rows': []}})])
    deletes = [x for x in rec.queries if x.startswith('delete from item')]
    check('postgres put_back_all clears every bag first, then frees the saved item ids (a trade keeps the id)',
          len(deletes) == 2 and deletes[1].endswith(' or id in (9)'), str(deletes))


# ---- live ----

def docker_up(compose: Path, service: str) -> bool:
    try:
        out = subprocess.run(['docker', 'compose', '-f', str(compose), 'ps', '--status', 'running', '--services'],
                             capture_output=True, text=True, timeout=30).stdout
        return service in out.split()
    except (OSError, subprocess.TimeoutExpired):
        return False


def live_mariadb() -> None:
    if not docker_up(ROOT / 'server' / 'docker-compose.yml', 'db'):
        print('skip  live mariadb (rathena db container not running)')
        return
    old_snapshot, _ = legacy_snapshot_and_put_back(tb._run)
    cid, account = 150008, 2000005  # skilltest1 (.claude/skills/ro-live-test), read only
    new = tb.MariaDbBackend().snapshot(cid, account)
    check('live mariadb: new snapshot equals the old code', new == old_snapshot(cid, account))
    check('live mariadb: the character row is there', len(new['char']['rows']) == 1)


def live_postgres() -> None:
    compose = ROOT / 'ro_server' / 'docker' / 'compose.yml'
    if not docker_up(compose, 'pg'):
        print('skip  live postgres (ro_server pg container not running)')
        return
    scratch = 'backend_test_' + uuid.uuid4().hex[:8]
    admin = tb.PostgresBackend(cmd=tb.postgres_cmd('ro'))
    admin.sql(f'create database {scratch}')
    try:
        pg = tb.PostgresBackend(cmd=tb.postgres_cmd(scratch))
        for migration in sorted((ROOT / 'ro_server' / 'db' / 'migrations').glob('*.sql')):
            pg.sql(migration.read_text(encoding='utf-8'))
        account = int(pg.sql("insert into account (userid, password_hash, password_salt, password_iter, sex) "
                             "values ('bt', '\\x00', '\\x00', 1, 'M') returning account_id"))
        cid = int(pg.sql(f"insert into \"char\" (account_id, char_num, name, zeny, last_map, last_x, last_y, save_map, save_x, save_y, sex) "
                         f"values ({account}, 0, 'Back''end', 1234, 'prontera', 156, 191, 'prontera', 156, 191, 'M') returning char_id"))
        other = int(pg.sql(f"insert into \"char\" (account_id, char_num, name, last_map, last_x, last_y, save_map, save_x, save_y, sex) "
                           f"values ({account}, 1, 'Other', 'prontera', 1, 1, 'prontera', 1, 1, 'F') returning char_id"))
        pg.sql(f"""
            insert into item (container, char_id, nameid, amount, equip, refine) values (0, {cid}, 1201, 1, 2, 4), (0, {cid}, 501, 7, 0, 0),
                                                                                (1, {cid}, 909, 3, 0, 0), (0, {other}, 512, 1, 0, 0);
            insert into item (container, account_id, nameid, amount, expire_time) values (2, {account}, 2301, 1, '2027-01-02 03:04:05.678+00');
            insert into item_card select id, 0, 4001 from item where nameid = 1201;
            insert into item_option select id, 0, 1, 10, 0 from item where nameid = 1201;
            insert into skill values ({cid}, 1, 9, 0), ({cid}, 142, 1, 0);
            insert into hotkey values ({cid}, 0, 1, 501, 0);
            insert into char_var values ({cid}, 'quest_x', 0, 3, null), ({cid}, 'name$', 0, null, convert_to('a ''quoted'' "text" \\ here 中文', 'UTF8'));
            insert into account_var values ({account}, true, '#cash', 0, 100, null), ({account}, false, 'bank', 0, 5, null);
        """)
        have = pg.existing_tables()
        if 'quest' in have:
            pg.sql(f"insert into quest (char_id, quest_id, state, time, count1) values ({cid}, 1000, 1, 4294967295, 2)")
        if 'friends' in have:
            pg.sql(f"insert into friends values ({cid}, {other})")
        before = pg.snapshot(cid, account)
        print(f'      postgres tables in the snapshot: {", ".join(sorted(before))}; gaps: {", ".join(sorted(pg.gaps()))}')
        check('live postgres: snapshot sees items, cards, options, skills, vars',
              len(before['item']['rows']) == 4 and len(before['item_card']['rows']) == 1 and len(before['item_option']['rows']) == 1
              and len(before['skill']['rows']) == 2 and len(before['char_var']['rows']) == 2 and len(before['account_var']['rows']) == 2,
              str({k: len(v['rows']) for k, v in before.items()}))
        pg.sql(f"""
            update "char" set zeny = 0, last_map = 'prt_fild08', last_x = 10 where char_id = {cid};
            delete from item where nameid = 1201;
            update item set amount = 1 where nameid = 501;
            insert into item (container, char_id, nameid, amount) values (0, {cid}, 607, 1);
            insert into item (container, account_id, nameid, amount) values (2, {account}, 608, 1);
            delete from skill where char_id = {cid} and id = 142;
            update hotkey set itemskill_id = 1 where char_id = {cid};
            delete from char_var where char_id = {cid};
            insert into account_var values ({account}, false, 'new', 0, 1, null);
        """)
        if 'quest' in have:
            pg.sql(f"update quest set state = 2 where char_id = {cid}; insert into quest (char_id, quest_id) values ({cid}, 1001)")
        if 'friends' in have:
            pg.sql(f"delete from friends where char_id = {cid}")
        check('live postgres: the change is visible', pg.snapshot(cid, account) != before)
        untouched = pg.snapshot(other, 0)['item']['rows']
        pg.put_back(cid, account, before)
        after = pg.snapshot(cid, account)
        check('live postgres: restored_equal after put_back', after == before)
        check('live postgres: another character of the account is untouched', pg.snapshot(other, 0)['item']['rows'] == untouched)
        next_id = int(pg.sql("insert into item (container, char_id, nameid, amount) values (0, %d, 1, 1) returning id" % cid))
        check('live postgres: the id sequence still hands out new ids', next_id not in [r[0] for r in before['item']['rows']])
        pg.sql(f"delete from item where id = {next_id}")
        # A trade as ro_server writes it: the item row keeps its id and changes owner. put_back_all restores both.
        both = [(cid, account, pg.snapshot(cid, account)), (other, account, pg.snapshot(other, account))]
        moved = pg.sql(f"select id from item where char_id = {cid} and nameid = 501")
        pg.sql(f"update item set char_id = {other} where id = {moved}")
        pg.set_position(cid, 'izlude', 128, 98)
        party = pg.create_party('BackendTest', account, cid)
        pg.set_position(other, 'prontera', 1, 1, party_id=party)
        pg.set_hotkey(cid, 5, 1, 28, 10)
        check('live postgres: typed reads see the changes', pg.position(cid) == ('izlude', 128, 98) and pg.party_of(other) == party
              and pg.hotkey(cid, 5) == (1, 28, 10) and pg.item_amounts(other, (501,)) == [(501, 7)] and not pg.online_count([cid]))
        pg.delete_party('BackendTest')
        pg.put_back_all(both)
        check('live postgres: put_back_all after a trade restores both characters',
              [pg.snapshot(c, a) for c, a, _ in both] == [s for _, _, s in both] and not pg.party_exists('BackendTest'))
    finally:
        admin.sql(f'drop database if exists {scratch} with (force)')


def main() -> int:
    offline_mariadb()
    offline_postgres()
    offline_scenario_api()
    if '--offline' not in sys.argv:
        live_mariadb()
        live_postgres()
    print(f'{len(FAILURES)} failed' if FAILURES else 'all passed')
    return 1 if FAILURES else 0


if __name__ == '__main__':
    sys.exit(main())
