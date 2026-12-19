#!/usr/bin/env python3
"""The battleground queue window (docs/9-archive/93-logs/935-client-fixes-2026-12-12.md section Y), checked
live against an ro_server of its own: a copy of build/ro_server in --server-dir, ports 7960-7962, the
database ro_clientfix (made here), the account cfbg1 / tester (GM 99) and bot accounts bgbot1..N
(RoServer.Bot --bg-queue fills the queue so one real client can start a round).

  python tools/mcp/scenarios/bgqueue_case.py --client build/ro_client/Release/ro_client.exe --cwd . \
      --out <work>/clientfix/bg/live1

Phases:
  apply   /battleground, pick Tierra Gorge, 個人申請, 確定 -> ZC_ACK_ENTRY_QUEUE_APPLY 1 and the place in the
          queue; 取消申請, 確定 -> ZC_ACK_ENTRY_QUEUE_CANCEL 1.
  lobby   apply again, the bots apply too; ZC_NOTIFY_LOBBY_ADMISSION opens the question; 確定 ->
          ZC_ENTRY_QUEUE_INIT and the warp into the battleground.
Everything this script starts it stops at the end (server, bots, client).
"""
import argparse
import json
import os
import shutil
import subprocess
import sys
import time

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(os.path.dirname(HERE)))
sys.path.insert(0, HERE)
sys.path.insert(0, os.path.join(ROOT, "ro_server", "tools", "RoServer.Diff"))
from clientfix_case import Session, wait_until  # noqa: E402
import diff_run as dr  # noqa: E402
import test_backend  # noqa: E402

PORTS = {"login": 7960, "char": 7961, "map": 7962}
DB_NAME = "ro_clientfix"
USER, PASSWORD, CHAR = "cfbg1", "tester", "CfBg1"
BG = "Tierra Gorge"
SETUP = ("@jobchange 1", "@baselevelup 79")  # battleground_db: no novices, MinLevel 80


def psql(query, database=DB_NAME):
    return test_backend._run_stdin(test_backend.postgres_cmd(database), query).strip()


class Server:
    def __init__(self, server_dir, bg=BG):
        self.dir = server_dir
        self.bg = bg
        src = os.path.join(ROOT, "build", "ro_server", "bin")
        for project in ("RoServer.Host", "RoServer.Bot"):
            shutil.copytree(os.path.join(src, project, "Debug", "net10.0"), os.path.join(server_dir, "bin", project),
                            dirs_exist_ok=True)
        self.exe = os.path.join(server_dir, "bin", "RoServer.Host", "ro_server.exe")
        self.bot = os.path.join(server_dir, "bin", "RoServer.Bot", "ro_bot.exe")
        self.config = os.path.join(server_dir, "ro_server_clientfix.json")
        conn = dr.test_database().replace(f"Database={dr.RoServerFixture.DB}", f"Database={DB_NAME}")
        with open(self.config, "w", encoding="utf-8") as f:
            json.dump({"LoginPort": PORTS["login"], "CharPort": PORTS["char"], "MapPort": PORTS["map"], "Database": conn,
                       "McpEnabled": True, "McpInfoFile": os.path.join(server_dir, "ro_server_mcp.json"),
                       "AutosaveSeconds": 60}, f)
        self.proc = None
        self.log_path = os.path.join(server_dir, "ro_server.log")

    def tool(self, *args, check=True):
        done = subprocess.run([self.exe, "--config", self.config, *args], cwd=dr.SERVER_CWD, capture_output=True,
                              text=True, encoding="utf-8", errors="replace", timeout=300)
        if check and done.returncode != 0:
            raise RuntimeError(f"ro_server {' '.join(args)}: exit {done.returncode}: {(done.stdout + done.stderr)[-400:]}")
        return done

    def prepare(self, bots):
        if not psql(f"select 1 from pg_database where datname='{DB_NAME}'", "ro"):
            psql(f"create database {DB_NAME}", "ro")
        self.tool("--migrate")
        if not psql(f"select 1 from account where userid='{USER}'"):
            self.tool("--add-account", USER, PASSWORD, "M", "99")
            self.tool("--add-char", USER, CHAR, "prontera", "156", "191")
        if not psql(f"select 1 from account where userid='bgbot{bots}'"):
            self.tool("--add-accounts", "bgbot", str(bots), "secret", "99", "10000")
        # Start where the last run did not leave it: in town, as a novice.
        psql(f"update \"char\" set last_map='prontera', last_x=156, last_y=191 where name='{CHAR}' or account_id in "
             f"(select account_id from account where userid like 'bgbot%')")

    def start(self):
        self.log = open(self.log_path, "w", encoding="utf-8")
        self.proc = subprocess.Popen([self.exe, "--config", self.config], cwd=dr.SERVER_CWD, stdout=self.log,
                                     stderr=subprocess.STDOUT)
        if not dr.wait_port(PORTS["map"], 240, self.proc):
            raise RuntimeError(f"ro_server did not open {PORTS['map']}; see {self.log_path}")

    def bots(self, count, out):
        log = open(os.path.join(out, "bots.log"), "w", encoding="utf-8")
        return subprocess.Popen([self.bot, "--port", str(PORTS["login"]), "--bots", str(count), "--prefix", "bgbot",
                                 "--password", "secret", "--no-warp", "--duration", "600", "--ramp-ms", "300",
                                 "--bg-queue", self.bg, "--bg-setup", ";".join(SETUP),
                                 "--lengths", os.path.join(ROOT, "protocol", "packet_lengths_20260219.txt")],
                                cwd=dr.SERVER_CWD, stdout=log, stderr=subprocess.STDOUT)

    def stop(self):
        if self.proc and self.proc.poll() is None:
            self.proc.terminate()
            try:
                self.proc.wait(20)
            except subprocess.TimeoutExpired:
                self.proc.kill()


class Client(Session):
    """clientfix_case.Session against this server and account."""

    def __init__(self, args, name):
        args.extra = ["--host", "127.0.0.1", "--port", str(PORTS["login"])]
        super().__init__(args, USER, name)


def bg_state(s):
    return s.state(["bg_queue"]).get("bg_queue") or {}


def press(s, name, gap=0.8):
    at = bg_state(s).get("buttons", {}).get(name)
    if not at:
        raise RuntimeError(f"no {name} button: {json.dumps(bg_state(s), ensure_ascii=False)[:400]}")
    s.click(int(at[0]), int(at[1]))
    time.sleep(gap)


def lines(s, mark, keys=("bg_queue", "0x08d", "0x08e", "0x090", "0x02de")):
    return [l.strip() for l in s.log_since(mark).splitlines() if any(k in l for k in keys)][:20]


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--client", required=True)
    ap.add_argument("--cwd", default=".")
    ap.add_argument("--out", required=True)
    ap.add_argument("--server-dir", default=os.path.join(ROOT, "build", "bgqueue-server"))
    ap.add_argument("--bots", type=int, default=11)
    # The battleground by its twRO entryqueuelist name; "KVM (Above Lv80)" needs ro_server's
    # data/import/db/battleground_db.yml rename (docs/2-dev/23-story/232-content-npc-howto.md).
    ap.add_argument("--bg", default=BG)
    ap.add_argument("--no-models", action="store_true")
    args = ap.parse_args()
    args.client = os.path.abspath(args.client)
    os.makedirs(args.out, exist_ok=True)
    for p in PORTS.values():
        if dr.port_open(p):
            print(f"FAIL port {p} is already in use")
            return 1
    server = Server(args.server_dir, args.bg)
    server.prepare(args.bots)
    server.start()
    report, bots, s = {}, None, None
    try:
        s = Client(args, "bg")
        for line in SETUP:
            s.say(line)
        # apply / cancel
        mark = s.log_mark()
        s.say("/battleground")
        wait_until(lambda: bg_state(s).get("visible"), 5)
        report["list"] = [b["name"] for b in bg_state(s).get("list", [])]
        row = f"row{report['list'].index(args.bg)}"
        report["picture_before_pick"] = bg_state(s).get("picture")
        press(s, row)
        report["picture"] = bg_state(s).get("picture")
        report["shots"] = [s.shot("Y1_list.png")]
        press(s, "individual")
        report["shots"].append(s.shot("Y2_ask.png"))
        press(s, "yes")
        wait_until(lambda: bg_state(s).get("queued"), 10)
        s.say("/battleground")  # closed and opened again: asks the number waiting (CZ_REQ_ENTRY_QUEUE_RANKING)
        s.say("/battleground")
        wait_until(lambda: bg_state(s).get("waiting") is not None, 5)
        st = bg_state(s)
        report["queued"] = {"queued": st.get("queued"), "waiting": st.get("waiting"), "picture": st.get("picture")}
        report["shots"].append(s.shot("Y3_queued.png"))
        press(s, "cancel")
        press(s, "yes")
        wait_until(lambda: not bg_state(s).get("queued"), 10)
        report["cancelled"] = not bg_state(s).get("queued")
        report["apply_log"] = lines(s, mark)
        print("apply", json.dumps({k: report[k] for k in ("list", "picture_before_pick", "picture", "queued", "cancelled")}, ensure_ascii=False), flush=True)
        # lobby: leaving starts ENTRY_QUEUE_APPLY_DELAY (60 s; rathena bg_queue_leave, battle_config
        # bgqueue_apply_delay), during which applying answers BG_APPLY_NONE: wait it out.
        bots = server.bots(args.bots, args.out)  # they apply while the delay runs
        time.sleep(62)
        mark = s.log_mark()
        s.say("/battleground")
        if not bg_state(s).get("visible"):
            s.say("/battleground")
        press(s, row)
        press(s, "individual")
        press(s, "yes")
        wait_until(lambda: bg_state(s).get("queued"), 10)
        got = wait_until(lambda: bg_state(s).get("lobby"), 180, 1.0)
        report["lobby"] = bool(got)
        if got:
            report["shots"].append(s.shot("Y4_lobby.png"))
            press(s, "accept", gap=1.0)
            moved = wait_until(lambda: (s.map() or "").startswith("bat_"), 30, 1.0)
            time.sleep(3)
            report["entered"] = s.map()
            report["shots"].append(s.shot("Y5_entered.png"))
            report["after"] = bg_state(s)
            report["moved"] = bool(moved)
            # client batch 10: ZC_ENTRY_QUEUE_INIT closed the window; the score (0x02de) shows
            # under the minimap; Esc closes the window opened again with /battleground.
            report["closed_on_entry"] = not report["after"].get("visible")
            wait_until(lambda: bg_state(s).get("score") is not None, 10)
            report["score"] = bg_state(s).get("score")
            s.say("/battleground")
            wait_until(lambda: bg_state(s).get("visible"), 5)
            reopened = bool(bg_state(s).get("visible"))
            s.key("Escape")
            time.sleep(0.8)
            report["esc"] = {"reopened": reopened, "closed_by_esc": not bg_state(s).get("visible")}
            report["shots"].append(s.shot("Y6_after_esc.png"))
        report["lobby_log"] = lines(s, mark)
        print("lobby", json.dumps({k: report.get(k) for k in ("lobby", "entered", "moved", "closed_on_entry", "score", "esc")}, ensure_ascii=False), flush=True)
    finally:
        with open(os.path.join(args.out, "report.json"), "w", encoding="utf-8") as f:
            json.dump(report, f, ensure_ascii=False, indent=1)
        if s:
            s.close()
        if bots and bots.poll() is None:
            bots.terminate()
            try:
                bots.wait(20)
            except subprocess.TimeoutExpired:
                bots.kill()
        server.stop()
    return 0


if __name__ == "__main__":
    sys.exit(main())
