"""The one folder that is ro-agent: the program and all that is the player's, wherever the folder lies.

    ro-agent/
      開始.cmd              starts the menu
      設定.yaml             all settings: the game, the account, what may be done and spent, the plans
      範本/                 plans to copy from, renewed with each version
      紀錄/                 what the program and the game it starts write: statistics, recordings
      program/ro-agent/     the program (a plugin folder: the client wants the name of the plugin there)

Plans in a folder 方案/ and accounts in 帳號/, where they were before, are still read.

Every way in here is a relative one, so the folder can be moved and given away. Nothing outside is written.
"""

from __future__ import annotations

import contextlib
import os
import re
import shutil
import subprocess
import sys
from collections.abc import Callable, Mapping, Sequence
from dataclasses import dataclass
from pathlib import Path
from typing import Any

from ro_agent import connect
from ro_agent.config import book, book_edit, builds, careers, exp_quests, job_quests, manual, maps, reference, routes
from ro_agent.config.credentials import Credentials, load_credentials, without_secrets
from ro_agent.config.loader import PLANS
from ro_agent.config.private_file import is_private
from ro_agent.config.tree import to_data
from ro_agent.rules import map_names
from ro_agent.store import lines_of
from ro_agent.whole_file import sweep, write_whole

PROGRAM = "program"
SETTINGS = book.NAME
TEMPLATES = "範本"
# In it: one file for each of the twenty fourth jobs.
CAREERS = "職業"
STYLES = "職業流派.txt"
ROUTES = "練功路線.txt"
EDEN = "伊甸園任務.txt"
STORIES = "劇情任務.txt"
# From here on a quest has no upper level worth telling.
TOP_LEVEL = 250
# What is stored and what is sold, group by group. Made by tools/datagen/build_agent_keep.py.
LOOT = "存賣清單.txt"
LOOT_LIST = "keep_list.txt"
# The cards that go into our gear by themselves. Made by tools/datagen/build_agent_cards.py.
CARDS = "卡片清單.txt"
CARD_LIST = "card_list.txt"
# The rules that each job file brings, as lines of auto_use. Made by python -m ro_agent.config.in_force.
RULES = "自動使用清單.txt"
RULES_LIST = "auto_use_list.txt"
ACCOUNTS = "帳號"
RECORDS = "紀錄"
STARTER = "開始.cmd"
README = "說明.txt"
# The client's own file: keys, sound, picture.
PREFERENCES = "preferences.ini"
# Notepad and cmd.exe both want CRLF in what they are given; we read either.
NEWLINE = "\r\n"


@dataclass(frozen=True, slots=True)
class Home:
    folder: Path

    @property
    def settings(self) -> Path:
        return self.folder / SETTINGS

    @property
    def plans(self) -> Path:
        return self.folder / PLANS

    @property
    def templates(self) -> Path:
        return self.folder / TEMPLATES

    @property
    def accounts(self) -> Path:
        return self.folder / ACCOUNTS

    @property
    def records(self) -> Path:
        """Stands in for the client's own data folder (RO_CLIENT_DATA_DIR), for us and for the client we start."""
        return self.folder / RECORDS

    @property
    def is_new(self) -> bool:
        """Nobody has played from here yet: there is no more than what the zip holds and ``settle`` makes."""
        if not self.settings.exists() or not self.records.is_dir():
            return True
        return all(entry.name == PREFERENCES for entry in self.records.iterdir())

    @property
    def work(self) -> Path:
        return self.records / "runtime" / "launch"

    @property
    def plugins(self) -> Path:
        """What --plugin-dir gets: holds ro-agent/plugin.json."""
        return self.folder / PROGRAM


def home_of(program: Path) -> Home | None:
    """``program``: the program's own folder. None: it does not lie in a folder like the above, as in a checkout."""
    return Home(program.parent.parent) if program.parent.name == PROGRAM else None


def settle(home: Home) -> None:
    """From here on the client's data folder is ours, for this process and for the client it starts. A folder that was
    chosen in the environment stays."""
    if os.environ.get(connect.DATA_DIR):
        return
    usual = connect.settings_root() / PREFERENCES
    os.environ[connect.DATA_DIR] = str(home.records)
    home.records.mkdir(parents=True, exist_ok=True)
    own = home.records / usual.name
    if not own.exists():
        # The player's keys and sound, once. Without any the client begins with its own.
        with contextlib.suppress(OSError):
            shutil.copyfile(usual, own)


class SettingsFile:
    """設定.yaml for the start menu: read once, and changed in place, with the player's comments kept."""

    def __init__(self, home: Home) -> None:
        self._home = home
        self._read()

    def _read(self) -> None:
        self._tree = book.read_whole(self._home.settings)

    @property
    def home(self) -> Home:
        return self._home

    @property
    def config_dir(self) -> None:
        return None

    def get(self, name: str, plan: str | None = None) -> Any:
        """The plan's own value, or else the one for all."""
        return getattr(book.home_keys(self._tree, plan)[0], name)

    @property
    def start(self) -> str:
        """The plan that a double click begins with. Empty: the menu."""
        entry = self._tree.entries.get("start")
        return str(to_data(entry.value)) if entry else ""

    def put(self, name: str, value: Any, plan: str | None = None) -> None:
        self._change(lambda text: book_edit.put(text, self._way(name, plan), value))

    def goes_by_itself(self, plan: str) -> bool:
        return not self.get("ask_in_game", plan)

    def credentials(self, plan: str | None) -> Credentials:
        return load_credentials(None, plan, accounts=self._home.accounts, book_file=self._home.settings)

    def account_place(self, plan: str | None) -> Path | None:
        if self.has_account(plan):
            return self._home.settings
        return self._home.accounts if self.credentials(plan).user else None

    def put_account(self, values: Mapping[str, str], plan: str | None = None) -> Path:
        """From then on only this user of the computer can read the file."""

        def change(text: str) -> str:
            for name, value in values.items():
                text = book_edit.put(text, (*self._way(book.ACCOUNT, plan), name), value)
            return text

        self._change(change, private=True)
        return self._home.settings

    def has_account(self, plan: str | None = None) -> bool:
        """Whether one is written in the file itself."""
        return load_credentials(None, plan, {}, book_file=self._home.settings).user is not None

    def look_after_account(self, plan: str) -> str:
        file = self._home.settings
        with contextlib.suppress(OSError):
            if self.has_account(plan) and not is_private(file):
                self._change(lambda text: text, private=True)
                return f"{file.name} 裡有帳號密碼，已改成只有你的 Windows 帳號讀得到。"
        return ""

    def add_plan(self, name: str, text: str, presets: Path) -> str:
        # The one file names its own schema.
        body = whole(text, presets).partition("\n")[2]
        self._change(lambda now: book_edit.add_plan(now, name, body))
        return f"，寫在 {self._home.settings} 的 plans 下面。"

    def rows_of(self, plan: str) -> list[tuple[int, str]]:
        """The lines of the plan's chapter with their numbers."""
        text = self._text()
        lines = text.splitlines()
        return [(number, lines[number - 1]) for number in book_edit.plan_lines(text, plan)]

    def head_of(self, plan: str) -> list[str]:
        with contextlib.suppress(OSError, UnicodeDecodeError):
            # The first line is the name.
            if rows := [row.strip() for _, row in self.rows_of(plan)[1:]]:
                return rows
            return lines_of(self._home.plans / f"{plan}.yaml")
        return []

    def to_open(self) -> tuple[str, Path]:
        return "設定", self._home.settings

    @staticmethod
    def _way(name: str, plan: str | None) -> tuple[str, ...]:
        return (name,) if plan is None else (book.PLANS, plan, name)

    def _text(self) -> str:
        if not self._home.settings.exists():
            return default_settings()
        try:
            return self._home.settings.read_text(encoding="utf-8-sig")
        except UnicodeDecodeError:
            # An editor has saved it in another code since. This tells the line.
            self._read()
            raise

    def _change(self, change: Callable[[str], str], *, private: bool | None = None) -> None:
        # As it is now: the player may have it open in an editor beside us.
        write_whole(self._home.settings, change(self._text()), private=private, newline=NEWLINE)
        self._read()

    def client(self, plan: str | None = None) -> Path | None:
        """Where the game is; a relative way begins at ro-agent's folder."""
        kept = self.get("client", plan)
        return Path(os.path.abspath(self._home.folder / kept)) if kept else None

    def way_to(self, client: Path) -> str:
        """As it is best written down: relative for a game that lies near, so that both can move together."""
        folder = self._home.folder.resolve()
        near = folder.parent.parent
        if near != near.parent and client.is_relative_to(near):
            return os.path.relpath(client, folder)
        return str(client)


# English only: cmd.exe breaks Chinese lines apart. The program's own starter does all the telling.
_START = """@echo off
rem Double-click: the start menu of ro-agent. With a plan's name: starts that plan at once.
if exist "%~dp0program\\ro-agent\\start-agent.cmd" goto found
echo The folder "program" is not beside this file. Do not move this file; make a shortcut to it instead.
pause
exit /b 1
:found
"%~dp0program\\ro-agent\\start-agent.cmd" %*
"""

_SETTINGS = f"""# yaml-language-server: $schema={PROGRAM}/ro-agent/schemas/settings.schema.json
# ============================================================================
# ro-agent 的設定，全部都在這一個檔案。用記事本改，存檔後一兩秒就生效，不用重開。
# 寫錯了會在遊戲的 RO Agent 面板說是第幾行，改好之前繼續用舊的設定。
#
# 怎麼寫、可以照抄的例子在「{TEMPLATES}\\{manual.NAME}」，用記事本就能看。
# 這裡只放常改的。沒寫的都有預設值；全部可以寫的在「{TEMPLATES}\\{reference.NAME}」。
# 寫在最外層的，每個方案都照用。只有某個方案要不同，就在那個方案裡再寫一次。
# ============================================================================

# ---------- 1. 遊戲 ----------

start: ""                       # 按兩下「{STARTER}」直接開始的方案。空白＝先出現選單
client: ..\\ro_client.exe        # 遊戲程式在哪裡。從這個資料夾算起，..\\ 是上一層。也可以寫完整路徑
server: ""                      # 伺服器「位址:連接埠」，例如 "127.0.0.1:7900"。空白＝第一次開始時問你
game_args: []                   # 開遊戲時加上的參數，例如 ["--mute"] 是靜音
auto_reload: true               # 存檔後自動生效。false＝要在面板按「重載設定」

# ---------- 2. 帳號 ----------
# 沒有加密。把這個資料夾給別人之前，先把這三個值清成 ""。每個值都要加引號。

account:
  user: ""
  password: ""
  pin: ""                       # 伺服器沒有要求 PIN 碼就留空白

# ---------- 3. 可以做什麼、花多少 ----------

ask_in_game: false              # true＝開始前遊戲會先跳出來問你。false＝進地圖就自己開始
deny: []                        # 不准它做的事，例如 [建立角色, 分配素質點數]。沒寫的都准
kill_steal: false               # true＝搶怪：別人正在打的、已經受傷的怪都打。false＝不搶，這兩種都不打

spending:                       # 花錢的上限只寫在這裡。買東西、修理和倉庫手續費都算
  max_per_purchase: 0           # 一次最多花多少 Zeny。0＝不限制
  max_total: 0                  # 從開遊戲算起總共最多花多少。0＝不限制。用完就不再買，繼續練功
  min_zeny_left: 0              # 身上至少留多少

# ---------- 4. 回城和買賣 ----------
# 拿掉前面的「#」就生效，寫在這裡是每個方案共用。也可以只寫在某個方案裡。
#
# home: 斐揚                    # 補給的城，也可以寫地圖代號 payon。寫了就會自動回城存倉、賣東西、補貨，
#                               # 倉庫、商店和修裝 NPC 的位置都會填好。存檔點在別的城時會改存在這裡
# items:
#   each:                       # 一樣東西一行
#     箭矢: {{ min: 150, buy_to: 1500 }}    # 少於 150 就回城，買到 1500。比定價貴兩成以上不買
#     紅色藥水: {{ min: 3, buy_to: 30 }}
#     熊掌: {{ do: sell, keep: 1 }}         # 留 1 個，多的賣掉
#     樹根: sell                          # sell＝賣掉，store＝存倉，keep＝留在身上，skip＝不撿
#     "@食物": sell                       # 一整類一起寫。有哪些分類、裡面有什麼，看「{TEMPLATES}\\存賣清單.txt」
#     "@equipment": sell                  # 沒穿的裝備賣掉。有精煉、插卡、附加能力的不賣，會存倉
#     "@others": store                    # 不在上面、也不在任何分類裡的東西。寫 sell 也不會賣卡片
#   sell_others_below_zeny: 30000         # 身上的錢少於這個數，普通材料和寶石也賣掉。礦石存倉

# ---------- 5. 血少了、狀態沒了要用什麼 ----------
# 一條一行，由上往下看，拿掉「#」就生效。你寫的排在內建的前面，沒寫到的照內建。
# 內建有哪些、各種打法多了哪些，看「{TEMPLATES}\\{RULES}」，每一行都可以抄過來改。
#
# auto_use:
#   - {{ hp_below: 80%, use: [肉, 蘋果, 紅色藥草] }}      # HP 低於 80%，用背包裡有的第一種
#   - {{ hp_below: 20%, do: 瞬移 }}                      # HP 低於 20% 就飛走
#   - {{ status: 中毒, use: 綠色藥水 }}                  # 有這個狀態
#   - {{ missing: 加速藥水, use: 加速藥水, only_when_fighting: true }}   # 沒有加速，打怪時才喝
#   - {{ never_use: 白色藥水 }}                          # 不要用這個

# ---------- 6. 配點 ----------

build: 自動                     # 照職業自動點素質和技能，轉職後自動換。"" 是不要自動點
                                # 想換流派就寫名字，例如 獵鷹。有哪些看「{TEMPLATES}\\{STYLES}」

# ---------- 7. 練功方案 ----------
# 用「{STARTER}」的選單建立第一個方案，它會寫在下面的 plans，一個方案一段。
# 選單的「照職業建立」有二十種四轉職業寫好的腳本，內容在「{TEMPLATES}\\{CAREERS}」，也可以自己照抄。
#
# 不想自己選地圖，方案寫成這樣就好：
#
# plans:
#   全自動:
#     route: 自動               # 照職業和等級選地圖、要打的怪、打法和補給，升級後自己換地圖
#                               # 也可以寫 組隊，或要打的王，例如 獸人英雄。全部看「{TEMPLATES}\\{ROUTES}」
#     exp_quests: false         # true＝70 級起順路接每天能重做的討伐任務，多拿經驗但花藥水錢。裝備夠好再開
#
# 只想待在一張地圖，或自己排幾張地圖慢慢往上換：
#
#   練等:
#     route: 單地圖練功         # 自己挑一張經驗多又打得過的，等級過了才換。想賺錢就寫 單地圖打寶
#   青蛇:
#     route: {{ map: pay_fild02, aim: 打寶 }}    # 就是這一張，幾級都不換。aim 寫 練功 或 打寶
#   自己排:
#     route: [pay_fild02, mjolnir_08, yuno_fild07]    # 由低到高，等級到了就換下一張
"""

_STYLES_HEAD = """各職業的素質和技能流派

在「設定.yaml」的方案裡寫一行，練功時就會自動點：
  build: 自動        照目前職業的第一個流派點，轉職後自動換成新職業的
  build: 流派名稱    指定流派。那個職業沒有這個流派時，用第一個

「growth_plan」裡自己寫的順序優先。已經點掉的點數不會洗掉，會從現在的樣子接著點。"""

_ROUTES_HEAD = """各職業的練功路線

在「設定.yaml」的方案裡寫一行，進遊戲後就會照職業、流派和 Base 等級選地圖，升級後自己換：
  route: 自動        單人練功
  route: 組隊        組隊練功，由隊長選地圖。其他人在方案裡加寫 party_follow 跟著隊長
  route: 路線名稱    指定路線，或指定要打的王。等級還不夠打王時先照單人路線練
  route: 單地圖練功  只待在一張地圖練等，自己挑經驗多又打得過的，等級過了才換
  route: 單地圖打寶  只待在一張地圖賺錢，自己挑好賣的。不轉職、不接任務
  route: { map: 地圖代號, aim: 打寶 }  指定一張，幾級都不換。aim 寫 練功 或 打寶
  route: [地圖, 地圖]  由低到高寫幾張，等級到了就換下一張。有哪些看最下面的「單張地圖」

會一起選好打法、要打的怪、藥水、彈藥和補給的城。方案裡自己寫的優先。
死一次就先退回前一段，升 1 級再回來；同一段每多死一次多升 1 級，最多 3 級。
地圖是用伺服器的怪物資料估算經驗後挑的，沒有逐張實際測試過。"""

_MAPS_HEAD = """
════ 單張地圖 ════

route 寫下面的地圖代號或名字，就一直待在那裡：
  route: { map: pay_dun00, aim: 打寶 }    打寶＝挑值錢的打，撿到的能賣就賣。練功＝挑經驗多的打
寫好幾張（由低到高），等級到了就換下一張：
  route: [pay_fild02, mjolnir_08, yuno_fild07]
  route: [斐揚青蛇, { map: 朱諾魔羌, levels: [70, 95] }]    自己決定幾級開始

下面是寫好腳本的地圖。其他免費傳送師會去的地圖，也可以直接寫代號：王和小王以外的怪都打，
補給的城、巡邏的位置和要賣的東西會自動選好。去不了的地圖，程式會說原因。
卡片、精煉材料和寶石會存倉庫，腳本有寫要賣的除外。沒穿的裝備會賣掉。
等級、收入和經驗都是用伺服器的資料算的，沒有實際打過。"""

_EDEN_HEAD = """伊甸園的任務

在「設定.yaml」的方案裡寫一行，就會自己加入伊甸園、接任務、做完、回去交：
  eden_quests: true                          課程和教學都做，看板的任務划算才接
  eden_quests: { enabled: true, boards: all }  看板的任務等級符合就做，不管划不划算
  eden_quests: { enabled: true, never: [運送蜂蜜, 高階訓練 異界] }  這幾個不做

never 寫的就是下面【】裡的名稱，要一字不差。其他選項看「全部選項.yaml」的 eden_quests。
等級是可以開始做的 Base 等級。經驗是伺服器資料上的數字，沒有乘伺服器的倍率。"""

_EDEN_KINDS = {
    "gear": ("訓練課程，領裝備", "一階只做一次。做到一半升級了也會做完。gear: false 就不做"),
    "lesson": ("教學", "只做一次。lessons: false 就不做"),
    "story": ("開啟搜索任務的劇情", "只做一次。boards: off 就不做"),
    "daily": ("每日的運送、兌換和搜索", "用 boards 決定做不做"),
    "craft": ("防具附魔", "要寫 enchant: true 才做。附到什麼是隨機的，沒有經驗"),
    "token": ("王宮宴會，換貴族裝備", "裝備清單要換貴族裝備時才做，和上面的開關無關。不要做就寫進 never"),
}

_STORY_HEAD = """劇情任務

在「設定.yaml」的方案裡寫一行，就會照等級一章一章做，從第一句話走到最後一段：
  story_quests: true                                    全部的章
  story_quests: { chapters: [EP14.3 夢羅克] }             只做這幾章
  story_quests: { chapters: [EP14.3 夢羅克], never: [某一段的名稱] }
  story_quests: { enabled: true, done: [EP14.3 夢羅克] }   這一章自己做過了，從別章接下去

章的名稱是下面 ════ 中間的字，一段的名稱是【】裡的字，要一字不差。一章裡的每一段照順序做，前一段做完才有下一段。
標「每日」的是做完那一段才接得到的討伐任務，要另外寫 exp_quests: true 才會去做。
其他選項看「全部選項.yaml」的 story_quests。等級是可以開始做的 Base 等級，經驗沒有乘伺服器的倍率。"""

_README = f"""ro-agent 自動遊玩

{STARTER}　　按兩下就開始玩。
{SETTINGS}　　全部的設定：遊戲、帳號、花費上限、買賣和練功方案。用記事本改，存檔後自動生效。
{TEMPLATES}　　　　可以照抄的方案，和下面的說明。更新時會換成新的。
　　{CAREERS}　　二十種四轉職業各一份完整的腳本：一路練到四轉、單地圖練功、單地圖打寶。
　　{manual.NAME}　　從頭教怎麼寫「{SETTINGS}」，有例子和範本。第一次改設定先看這份。
　　{reference.NAME}　　每個選項是什麼、沒寫時的值，拿來查的。
　　{RULES}　　每種打法內建會喝什麼、放什麼技能，可以抄到 auto_use 再改。
　　{EDEN}　　eden_quests 會做的伊甸園任務，等級和獎勵。
　　{STORIES}　　story_quests 會做的各章劇情，和做完會打開什麼。
{RECORDS}　　　　統計和錄製檔，由程式寫入。
{PROGRAM}　　　程式本身，不用打開。

登入的帳號密碼：直接寫在「{SETTINGS}」的 account，或在選單選「伺服器、帳號密碼和遊戲位置」輸入。
按兩下就直接開始：在「{SETTINGS}」的 start 寫上方案的名稱。

開始之後，ro-agent 的視窗分成五頁，用滑鼠點或按 1 到 5 切換：
  總覽    循環走到哪一步、現在做什麼、每小時經驗、補給夠不夠
  紀錄    發生過的事。先列重要的，「全部」有每一個步驟
  物品    背包裡的東西會賣掉、存倉還是留著，和原因
  設定    目前生效的設定寫在哪個檔案第幾行。只能看，要改請改檔案
  詳情    找問題用
F1 開始，F2 暫停，F3 立刻停止，F9 換深色或淺色。

要給別人：先複製一份，把「{SETTINGS}」的 account 清成空白，刪掉「{RECORDS}」。角色名稱和伺服器要不要改掉自己決定。
更新 ro-agent 只會換掉「{PROGRAM}」和「{TEMPLATES}」。

以前放在「{PLANS}」和「{ACCOUNTS}」資料夾的檔案還是能用。「{SETTINGS}」裡有同名的方案時，用「{SETTINGS}」的。
"""

# A job file holds only how the job fights. What a plan needs besides, for the player to fill in.
_JOB_HEAD = """# yaml-language-server: $schema=../../schemas/plan.schema.json
# ============================================================================
# {title}
#
# 照抄到「設定.yaml」：在 plans 下面寫上方案名稱，再把這裡的內容貼在下面，全部往右縮排。
# 用「開始.cmd」的選單建立方案時會自動做好。要改的先看標著「←」的那幾行。
# ============================================================================

mode: active                    # active＝正式操作，observe＝只看建議

character:
  name: ""                      # ← 你的角色名稱，空白＝開始時問你

goal:                           # 任何一項達到就停，0＝不限制
  max_minutes: 0
  max_deaths: 0                 # 死了就回存檔點再出發。0＝不因為死掉而停，短時間連死會先休息

lock_map:
  map: prt_fild08               # ← 練功地圖的代號，遊戲裡打 /where 看得到

home: prontera                  # 補給的城。東西太重或藥水、箭不夠就回去存倉、賣東西、補貨，再回來打
                                # 不想自己選打法和城，就拿掉 lock_map、home 和下面的打法，改寫 route: 地圖代號

"""


def show(folder: Path) -> None:
    """A folder in the file manager, a file in Notepad. Elsewhere than on Windows its path has to do."""
    if sys.platform != "win32":
        return
    if folder.is_file():
        subprocess.Popen(["notepad.exe", str(folder)], env=without_secrets(os.environ))
    else:
        os.startfile(folder)


def templates(presets: Path) -> dict[str, str]:
    """File name to text: the shipped plans, and one with all rules written out for each job."""
    found = {
        path.name: whole(path.read_text(encoding="utf-8"), presets)
        for path in sorted((presets / "profiles").glob("*.yaml"))
    }
    for path in sorted((presets / "jobs").glob("*.yaml")):
        rows = path.read_text(encoding="utf-8").splitlines()
        title = rows[2].lstrip("# ")
        name = re.sub(r'[/\\:*?"<>|]', "-", title.replace(" → ", "-"))
        found[f"{name}.yaml"] = _JOB_HEAD.format(title=title) + "\n".join(rows[1:]) + "\n"
    for career in careers.read(presets):
        found[f"{CAREERS}/{career.name}.yaml"] = career.file.read_text(encoding="utf-8")
    return found


def styles(jobs: tuple[builds.Job, ...]) -> str:
    """Every job with the ways to spend its points, for the player to choose from."""
    rows = [_STYLES_HEAD]
    for job in jobs:
        rows.append(f"\n【{job.name}】")
        for at, style in enumerate(job.styles):
            first = "　（自動會選這個）" if at == 0 else ""
            stats = "、".join(f"{stat.upper()} {until}" for stat, until in style.build.stats)
            skills = "、".join(f"{name} {level}" for _, level, name in style.build.skills)
            rows += [f"  {style.name}：{style.use}{first}", f"    素質：{stats}", f"    技能：{skills}"]
    return "\n".join(rows) + "\n"


def route_list(
    known: tuple[routes.Route, ...], jobs: tuple[builds.Job, ...], scripts: Sequence[maps.Ground] = ()
) -> str:
    """Every route with its steps, for the player to choose from."""
    names = {id_: job.name for job in jobs for id_ in job.ids}
    titles = {"solo": "單人練功", "party": "組隊練功", routes.BOSS: "打王"}
    rows = [_ROUTES_HEAD]
    for mode, title in titles.items():
        if some := [route for route in known if route.mode == mode]:
            rows.append(f"\n════ {title} ════")
        for route in some:
            who = (
                "所有職業"
                if mode == routes.BOSS
                else "、".join(dict.fromkeys(names.get(j, str(j)) for j in route.jobs))
            )
            styles = f"（流派：{'、'.join(route.styles)}）" if route.styles else ""
            rows += [f"\n【{route.name}】", f"  職業：{who}{styles}"]
            for step in route.steps:
                prey = "、".join(name for _, name in step.hunt)
                rows.append(f"  {step.low}–{step.high - 1} 級　{map_names.told(step.map)}　打：{prey}")
                rows += [f"    隊伍 {n}　{who}" for n, who in enumerate(step.party, 1)]
                rows += [f"    {step.note}"] if step.note else []
    rows += [_MAPS_HEAD] if scripts else []
    for ground in scripts:
        rows += [
            f"\n【{ground.title}】　寫法：route: {ground.map}",
            f"  {ground.low}–{ground.high} 級　{map_names.told(ground.map)}　{ground.purpose}",
            f"  適合：{'、'.join(ground.who)}",
            f"  打：{'、'.join(name for _, name in ground.hunt)}　攻擊用的屬性：{ground.element}",
            f"  賣：{'、'.join(name for _, name in ground.sell)}",
            f"  {ground.note}",
        ]
    return "\n".join(rows) + "\n"


def _levels(low: int, high: int) -> str:
    return f"{low} 級起" if high >= TOP_LEVEL else f"{low}–{high} 級"


def _hunt_row(quest: job_quests.JobQuest, reward: job_quests.Reward) -> str:
    job = f"　Job 經驗 {reward.job:,}" if reward.job else ""
    return f"【{quest.name}】　{_levels(*reward.levels)}　Base 經驗 {reward.base:,}{job}"


def story_list(stories: Mapping[str, job_quests.JobQuest], hunts: Mapping[str, job_quests.JobQuest]) -> str:
    """Every piece of every chapter, with the names that the options of ``story_quests`` take, and what it opens."""
    rows, title = [_STORY_HEAD], ""
    for name, quest in stories.items():
        if (chain := quest.chain) is None:
            continue
        if chain.chapter != title:
            title = chain.chapter
            rows.append(f"\n════ {title} ════")
        pay = f"　Base 經驗 {chain.base:,}" if chain.base else ""
        fee = f"　要花 {quest.zeny:,} Zeny" if quest.zeny else ""
        rows.append(f"【{name}】　{_levels(*chain.levels)}{pay}{fee}")
        others = [(before, stories[before].chain) for before in chain.after if before in stories]
        first = [f"{there.chapter}的「{before}」" for before, there in others if there and there.chapter != title]
        rows += [f"  要先做完：{'、'.join(first)}"] if first else []
        rows += [f"  做完打開：{'、'.join(chain.opens)}"] if chain.opens else []
        rows += [f"  每日　{_hunt_row(q, q.reward)}" for q in hunts.values() if q.reward and name in q.reward.after]
    return "\n".join(rows) + "\n"


def eden_list(chains: Mapping[str, job_quests.JobQuest], hunts: Mapping[str, job_quests.JobQuest]) -> str:
    """Every quest of the Eden Group that is done, with the names that ``never`` takes."""
    rows = [_EDEN_HEAD]
    for kind, (title, note) in _EDEN_KINDS.items():
        rows += [f"\n════ {title} ════", f"{note}。"]
        for name, quest in chains.items():
            if (chain := quest.chain) is not None and chain.kind == kind:
                pay = f"　Base 經驗 {chain.base:,}" if chain.base else ""
                fee = f"　要花 {quest.zeny:,} Zeny" if quest.zeny else ""
                rows.append(f"【{name}】　{_levels(*chain.levels)}{pay}{fee}")
    rows += ["\n════ 看板的討伐和收集 ════", "可以重做的隔一段時間再接。用 boards 決定做不做。"]
    of_eden = [quest for quest in hunts.values() if quest.family == job_quests.EDEN and quest.reward is not None]
    of_eden.sort(key=lambda one: one.reward.levels if one.reward else (0, 0))
    rows += [_hunt_row(quest, quest.reward) for quest in of_eden if quest.reward is not None]
    return "\n".join(rows) + "\n"


def whole(text: str, presets: Path) -> str:
    """A shipped plan with the rules of its job written out in it: nothing is left in a file of its own."""

    def written_out(line: re.Match[str]) -> str:
        rows = (presets / line[1]).read_text(encoding="utf-8").splitlines()
        first = next(at for at, row in enumerate(rows) if row and not row.startswith("#"))
        # The comment right above the first setting belongs to it.
        while rows[first - 1].startswith("# ") and not rows[first - 1].startswith("# =="):
            first -= 1
        return "\n".join([f"# 打法：{rows[2].lstrip('# ')}", "includes: []", "", *rows[first:]]) + "\n"

    return re.sub(r"^includes: \[(jobs/\w+\.yaml)\].*\n", written_out, text, count=1, flags=re.MULTILINE)


def prepare(home: Home, presets: Path, *, renew: bool) -> None:
    """Makes what is missing around the program. ``renew``: bring the templates and the starter up to date too. The
    settings, plans, accounts and records that are there stay as they are."""
    home.templates.mkdir(parents=True, exist_ok=True)
    sweep(home.settings)
    files = {f"{TEMPLATES}/{name}": beside(text, name.count("/")) for name, text in templates(presets).items()}
    if (presets / "control").is_dir():
        files[f"{TEMPLATES}/{reference.NAME}"] = beside(reference.render(presets))
    if (told := presets / manual.NAME).is_file():
        files[f"{TEMPLATES}/{manual.NAME}"] = told.read_text(encoding="utf-8")
    if jobs := builds.read(presets):
        files[f"{TEMPLATES}/{STYLES}"] = styles(jobs)
    if known := routes.read(presets):
        files[f"{TEMPLATES}/{ROUTES}"] = route_list(known, jobs, maps.read(presets).scripts)
    if chains := job_quests.read_chains(presets):
        files[f"{TEMPLATES}/{EDEN}"] = eden_list(chains, exp_quests.read(presets).known)
    if stories := job_quests.read_stories(presets):
        files[f"{TEMPLATES}/{STORIES}"] = story_list(stories, exp_quests.read(presets).known)
    if (loot := presets / LOOT_LIST).is_file():
        files[f"{TEMPLATES}/{LOOT}"] = loot.read_text(encoding="utf-8")
    if (cards := presets / CARD_LIST).is_file():
        files[f"{TEMPLATES}/{CARDS}"] = cards.read_text(encoding="utf-8")
    if (rules := presets / RULES_LIST).is_file():
        files[f"{TEMPLATES}/{RULES}"] = rules.read_text(encoding="utf-8")
    files[README] = _README
    if sys.platform == "win32":
        files[STARTER] = _START
    for name, text in files.items():
        if renew or not (home.folder / name).exists():
            (home.folder / name).parent.mkdir(exist_ok=True)
            (home.folder / name).write_text(text, encoding="utf-8", newline=NEWLINE)
    if not home.settings.exists():
        write_whole(home.settings, default_settings(), newline=NEWLINE)


def default_settings() -> str:
    return _SETTINGS if sys.platform == "win32" else _SETTINGS.replace("..\\", "../").replace(".exe", "")


def beside(text: str, deeper: int = 0) -> str:
    """The editor's way from 範本/ to the hints for the fields. ``deeper``: from a folder in it."""
    up = "../" * (deeper + 1)
    return re.sub(r"\$schema=\S*/schemas/", lambda _: f"$schema={up}{PROGRAM}/ro-agent/schemas/", text, count=1)
