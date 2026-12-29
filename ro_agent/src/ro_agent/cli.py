"""The command line. Checks what was asked for, then hands over to app.py."""

from __future__ import annotations

import contextlib
import io
import sys
from collections.abc import Sequence
from pathlib import Path
from typing import TYPE_CHECKING, Annotated

import typer
from rich.cells import cell_len

from ro_agent import PLUGIN_ID
from ro_agent import app as program
from ro_agent.config.profile import ConfigError
from ro_agent.rules.error_words import error_text
from ro_agent.ui.text import clean

if TYPE_CHECKING:
    from ro_agent.connect import Instance
    from ro_agent.home import Home
    from ro_agent.launch import LaunchPlan
    from ro_agent.live import LiveOptions
    from ro_agent.starter import StartOptions

HEADLESS_STEPS = 600

EPILOG = "退出碼：0 正常，1 設定有誤或重播結果不同，2 用法錯誤，3 執行失敗，77 連接遊戲時設定有誤，130 使用者中斷。"

LIVE = ("--launch", "--attach", "--connect", "--host-stdin")
DEFAULT_INSTANCE = "agent"

cli = typer.Typer(add_completion=False, pretty_exceptions_enable=False)
# The help and the complaints of typer are English and cannot be changed, so both are ours: _help and _misused.
HELP_COLUMN = 24


def say(text: str) -> None:
    print(text, flush=True)


def complain(text: str) -> None:
    # Line by line: a message can quote a file or a name from the game.
    for row in text.splitlines():
        print(clean(row), file=sys.stderr, flush=True)


def has_terminal() -> bool:
    return all(stream is not None and stream.isatty() for stream in (sys.stdin, sys.stdout))


def _help(context: typer.Context, asked: bool) -> None:
    if not asked:
        return
    command = context.command
    rows = [f"用法：{context.command_path} [選項] [方案 | PID | -- 遊戲參數…]", "", command.help or "", "", "選項："]
    for param in command.params:
        if param.param_type_name == "option":
            value = "" if getattr(param, "is_flag", False) else f" {param.metavar}"
            name = f"  {param.opts[0]}{value}"
        else:
            name = "  方案、PID…"
        gap = " " * max(2, HELP_COLUMN - cell_len(name))
        rows.append(f"{name}{gap}{getattr(param, 'help', '')}")
    for row in (*rows, "", EPILOG):
        say(row)
    raise typer.Exit


def _misused(error: Exception) -> str | None:
    """What typer has against the words behind ``ro-agent``; None: it is not that. Told by what the error holds, since
    its classes are private."""
    if not hasattr(error, "format_message"):
        return None
    option, param = getattr(error, "option_name", None), getattr(error, "param", None)
    if option is None and param is not None:
        said = f"{param.opts[0]} 後面的值不對"
    elif option is None:
        said = "看不懂這個指令"
    elif hasattr(error, "possibilities"):
        near = "、".join(sorted(error.possibilities or ()))
        said = f"沒有 {option} 這個選項{f'，要的是 {near} 嗎？' if near else ''}"
    else:
        said = f"{option} 後面少了或多了東西"
    return f"{said}{'' if said.endswith('？') else '。'}全部的用法看 ro-agent --help"


@cli.command(epilog=EPILOG, context_settings={"help_option_names": []})
def run(
    context: typer.Context,
    mock: Annotated[bool, typer.Option("--mock", help="模擬：假的遊戲世界，不連線。")] = False,
    replay: Annotated[Path | None, typer.Option("--replay", metavar="檔案", help="重播錄製檔並比較決策。")] = None,
    validate: Annotated[bool, typer.Option("--validate", help="只檢查設定檔，不執行。")] = False,
    scenario: Annotated[str | None, typer.Option("--scenario", metavar="名稱", help="模擬的情境。")] = None,
    profile: Annotated[str | None, typer.Option("--profile", metavar="名稱", help="要用的方案。")] = None,
    config_dir: Annotated[
        Path | None, typer.Option("--config-dir", metavar="資料夾", help="自己的設定資料夾。")
    ] = None,
    observe: Annotated[bool, typer.Option("--observe", help="只看不操作，比設定檔和按鍵優先。")] = False,
    execute: Annotated[bool, typer.Option("--execute", help="模擬一開始就執行操作，和按 F7 相同。")] = False,
    headless: Annotated[bool, typer.Option("--headless", help="不開畫面，把過程印成文字。")] = False,
    max_frames: Annotated[
        int | None,
        typer.Option("--max-frames", metavar="數字", min=1, help=f"無畫面模擬最多跑幾步，預設 {HEADLESS_STEPS}。"),
    ] = None,
    record: Annotated[Path | None, typer.Option("--record", metavar="檔案", help="把模擬過程錄成重播檔。")] = None,
    no_prefs: Annotated[bool, typer.Option("--no-prefs", help="只讀隨附範本，不寫任何檔案。")] = False,
    start: Annotated[
        bool, typer.Option("--start", help="啟動選單。後面加方案名稱就直接開始。「開始.cmd」就是用這個。")
    ] = False,
    launch: Annotated[bool, typer.Option("--launch", help="開啟遊戲、登入並開始。")] = False,
    attach: Annotated[bool, typer.Option("--attach", help="連接已經開著的遊戲，後面可以加 PID。")] = False,
    connect: Annotated[Path | None, typer.Option("--connect", metavar="檔案", help="用連線檔連接遊戲。")] = None,
    host_stdin: Annotated[bool, typer.Option("--host-stdin", help="由遊戲啟動外掛時使用。")] = False,
    character: Annotated[str | None, typer.Option("--character", metavar="名稱", help="要連接或登入的角色。")] = None,
    instance: Annotated[
        str | None,
        typer.Option("--instance", metavar="名稱", help=f"遊戲視窗的名稱。--launch 預設 {DEFAULT_INSTANCE}。"),
    ] = None,
    client: Annotated[
        Path | None,
        typer.Option("--client", metavar="檔案", help="--launch 要開的遊戲程式，預設用安裝位置。"),
    ] = None,
    plugin_dir: Annotated[
        Path | None, typer.Option("--plugin-dir", metavar="資料夾", help="--launch 用的外掛資料夾，預設用安裝位置。")
    ] = None,
    allow_active: Annotated[
        bool, typer.Option("--allow-active", help="這次由 --launch 開的遊戲不再詢問是否允許自動操作。")
    ] = False,
    record_live: Annotated[
        bool, typer.Option("--record-live", help="連接遊戲時錄製，存在 RO Agent 自己的資料夾。")
    ] = False,
    rest: Annotated[
        list[str] | None,
        typer.Argument(
            metavar="[方案 | PID | -- 遊戲參數…]",
            help="--start 的方案、--attach 的 PID，或 --launch 交給遊戲的參數。",
        ),
    ] = None,
    show_help: Annotated[bool, typer.Option("--help", is_eager=True, callback=_help, help="列出這份說明。")] = False,
) -> None:
    """RO Client 的自動遊玩外掛。沒有連接遊戲也可以模擬、重播和檢查設定。"""
    asked = {
        "--mock": mock,
        "--replay": replay is not None,
        "--validate": validate,
        "--start": start,
        "--launch": launch,
        "--attach": attach,
        "--connect": connect is not None,
        "--host-stdin": host_stdin,
    }
    modes = [name for name, on in asked.items() if on]
    if len(modes) != 1:
        problem = f"{'、'.join(modes)} 不能同時使用" if modes else "沒有指定模式"
        raise program.Refused(
            f"{problem}，請從 --start、--mock、--replay 檔案、--validate、--launch、--attach、--connect 檔案 選一個。"
        )
    mode = modes[0]

    def only(name: str, given: bool, *allowed: str) -> None:
        if given and mode not in allowed:
            raise program.Refused(f"{name} 不能和 {mode} 一起用。")

    only("--scenario", scenario is not None, "--mock")
    only("--execute", execute, "--mock")
    only("--record", record is not None, "--mock")
    only("--max-frames", max_frames is not None, "--mock")
    only("--profile", profile is not None, "--mock", "--validate", *LIVE)
    only("--config-dir", config_dir is not None, "--mock", "--validate", "--start", *LIVE)
    only("--character", character is not None, "--start", "--attach", "--launch")
    only("--instance", instance is not None, "--attach", "--launch")
    only("--client", client is not None, "--start", "--launch")
    only("--plugin-dir", plugin_dir is not None, "--start", "--launch")
    only("--allow-active", allow_active, "--start", "--launch")
    only("--no-prefs", no_prefs and start)
    only("--record-live", record_live, "--start", *LIVE)
    only(f"「{' '.join(rest or [])}」", bool(rest), "--start", "--attach", "--launch")
    if max_frames is not None and not headless:
        raise program.Refused("--max-frames 要和 --headless 一起用。")
    if execute and observe:
        raise program.Refused("--execute 和 --observe 不能同時使用。")
    if allow_active and observe:
        raise program.Refused("--allow-active 和 --observe 不能同時使用。")
    if no_prefs and (record is not None or record_live):
        raise program.Refused("--no-prefs 不寫檔案，不能和錄製一起用。")
    if no_prefs and config_dir is not None:
        raise program.Refused("--no-prefs 只讀隨附範本，不能和 --config-dir 一起用。")
    if config_dir is not None and not config_dir.is_dir():
        raise program.Refused(f"找不到設定資料夾：{config_dir}")
    if replay is not None and not replay.is_file():
        raise program.Refused(f"找不到重播檔：{replay}")
    if record is not None and record.exists():
        raise program.Refused(f"檔案已經存在，不會覆寫：{record}")

    from ro_agent.home import SettingsFile, home_of, settle

    lies_in = home_of(program.program_folder())
    # Who names a folder wants that one alone.
    home = None if config_dir is not None or no_prefs else lies_in
    if lies_in and not no_prefs and (start or launch or attach):
        settle(lies_in)

    if start:
        from ro_agent.starter import StartOptions

        if rest and len(rest) != 1:
            raise program.Refused("--start 後面只能放一個方案名稱。名稱有空白時，前後加上引號。")
        if not rest and (observe or allow_active or character):
            raise program.Refused("--observe、--allow-active 和 --character 要和方案名稱一起用。")
        asked_for = StartOptions(
            plan=rest[0] if rest else None,
            character=character,
            observe=observe,
            allow_active=allow_active,
            record=record_live,
            config_dir=config_dir,
            home=home,
            client=client,
            plugin_dir=plugin_dir,
        )
        raise typer.Exit(_start(asked_for, headless=headless))

    if mode in LIVE:
        from ro_agent.live import AGAIN, LiveOptions, run_live

        plan = None
        if launch:
            if client is None and lies_in:
                client = SettingsFile(lies_in).client(profile)
            plan = _plan(
                client,
                plugin_dir,
                instance or DEFAULT_INSTANCE,
                rest or [],
                profile=profile,
                home=home,
                own_prefs=not no_prefs,
                allow_active=allow_active,
                work=lies_in.work if lies_in and not no_prefs else None,
            )
        live = LiveOptions(
            host_stdin=host_stdin,
            connect=connect,
            attach=attach,
            launch=plan,
            pid=_pid(rest) if attach else None,
            character=character,
            instance=instance,
            profile=profile,
            config_dir=config_dir,
            home=home,
            observe=observe,
            record=record_live,
            read_only=no_prefs,
        )
        # Started by the client there is nobody at a terminal, and stdin is not a keyboard.
        screen = has_terminal() and not headless and not host_stdin
        code = program.execute(run_live(live, screen=screen, write=say, ask=_ask if has_terminal() else None))
        # Whoever wants the game started again uses --start.
        raise typer.Exit(program.FAILED if code == AGAIN else code)

    if validate and config_dir is None and home is None and not no_prefs:
        from ro_agent.connect import own_config_folder

        # The profiles a connected game would use: a player checks one by the name they gave it.
        own = own_config_folder(PLUGIN_ID)
        config_dir = own if own.is_dir() else None
    options = program.Options(
        replay=replay,
        scenario=scenario,
        profile=profile,
        observe=observe,
        execute=execute,
        config_dir=config_dir,
        # A simulation shows the player's own files only when they are asked for.
        plans_dir=home.plans if home and (validate or profile is not None) else None,
        book_file=home.settings if home and (validate or profile is not None) else None,
        client=client or (SettingsFile(home).client(profile) if home and validate else None),
        record=record,
        read_only=no_prefs,
    )
    if validate:
        raise typer.Exit(_print(program.validate(options, complain if has_terminal() else None)))
    if not headless and not has_terminal():
        raise program.Refused("這裡沒有終端機，不能開畫面。請加上 --headless。")
    if replay is not None:
        if headless:
            raise typer.Exit(program.execute(_replay(options)))
        raise typer.Exit(program.execute(program.run_screen(program.make_replay(options), options, say)))
    made = program.make_mock(options)
    if headless:
        raise typer.Exit(program.execute(program.run_headless(made, max_frames or HEADLESS_STEPS, say)))
    raise typer.Exit(program.execute(program.run_screen(made, options, say)))


def _start(options: StartOptions, *, headless: bool) -> int:
    """A window that was opened for this one start stays until the player has read how it ended."""
    from ro_agent import starter
    from ro_agent.connect import ConnectError
    from ro_agent.live import run_live
    from ro_agent.starter_help import advice_for

    there = has_terminal()

    def run(live: LiveOptions) -> int:
        return program.execute(run_live(live, screen=there and not headless, write=say))

    failed = False
    try:
        code = starter.start(options, run, program.program_folder(), terminal=there)
    except (program.Refused, program.RunFailed, ConfigError, ConnectError, OSError) as error:
        failed = True
        text = f"設定有誤：\n{error}" if isinstance(error, ConfigError) else error_text(error)
        code = (
            error.code
            if isinstance(error, program.Refused)
            else program.DIFFERENT
            if isinstance(error, ConfigError)
            else program.FAILED
        )
        complain(text)
        for advice in advice_for(text):
            complain(f"→ {advice}")
    except KeyboardInterrupt:
        return program.INTERRUPTED
    if code == program.DIFFERENT:
        # start-agent.cmd takes 1 for a program that was killed: that is the code Task Manager leaves.
        code = program.USAGE
    # Left from the menu, the player has read it all. An error may have come before there was a menu.
    if there and (failed or options.plan is not None):
        with contextlib.suppress(EOFError, KeyboardInterrupt):
            input("\n按 Enter 關閉")
    return code


def _pid(rest: Sequence[str] | None) -> int | None:
    if not rest:
        return None
    if len(rest) != 1 or not rest[0].isdecimal():
        raise program.Refused("--attach 後面只能放一個 PID。")
    return int(rest[0])


def _plan(
    client: Path | None,
    plugin_dir: Path | None,
    instance: str,
    typed: Sequence[str],
    *,
    profile: str | None,
    home: Home | None,
    own_prefs: bool,
    allow_active: bool,
    work: Path | None,
) -> LaunchPlan:
    from ro_agent.connect import ConnectError
    from ro_agent.home import SettingsFile
    from ro_agent.launch import find_client, make_plan, plugin_folder

    installed = program.program_folder()
    try:
        plugins, game = plugin_folder(plugin_dir, installed), find_client(client, installed)
        book = SettingsFile(home) if home else None
        return make_plan(
            game,
            plugins,
            instance,
            plan=profile,
            home=home,
            server=book.get("server", profile) if book else "",
            game_args=book.get("game_args", profile) if book else (),
            again=_logs_in_again(home, game, profile),
            typed=typed,
            allow_active=allow_active,
            own_prefs=own_prefs,
            work=work,
        )
    except ConnectError as error:
        raise program.Refused(str(error)) from None


def _logs_in_again(home: Home | None, game: Path, profile: str | None) -> bool:
    if home is None:
        return True
    loader = program.make_loader(program.Options(plans_dir=home.plans, book_file=home.settings, client=game))
    try:
        return loader.load(profile).settings.config.safety.login_again
    except ConfigError:
        # Told with all that is wrong once the game is there and knows its names.
        return True


def _ask(found: Sequence[Instance]) -> Instance | None:
    say("有好幾個遊戲視窗：")
    for number, instance in enumerate(found, 1):
        say(clean(f"  {number}. {instance.label}"))
    try:
        answer = input(f"要連接哪一個？（1 到 {len(found)}，直接按 Enter 取消）").strip()
    except EOFError:
        return None
    return found[int(answer) - 1] if answer.isdecimal() and 1 <= int(answer) <= len(found) else None


async def _replay(options: program.Options) -> int:
    return _print(await program.replay_report(options))


def _print(report: program.Report) -> int:
    for row in report.lines:
        say(clean(row))
    return program.OK if report.ok else program.DIFFERENT


def main(args: list[str] | None = None) -> None:
    given = sys.argv[1:] if args is None else args
    for stream in (sys.stdout, sys.stderr):
        # A pipe or an old console may be cp950, which cannot write every character: "?" is better than a crash.
        if isinstance(stream, io.TextIOWrapper):
            # What the client reads goes into its log, which is UTF-8.
            stream.reconfigure(encoding="utf-8" if "--host-stdin" in given else None, errors="replace")
    try:
        code = cli(given or ["--help"], prog_name="ro-agent", standalone_mode=False)
    except program.Refused as refused:
        complain(str(refused))
        sys.exit(refused.code)
    except ConfigError as error:
        complain(f"設定有誤：\n{error}")
        sys.exit(program.DIFFERENT)
    except program.RunFailed as failed:
        complain(str(failed))
        sys.exit(program.FAILED)
    except typer.Abort:
        sys.exit(program.FAILED)
    except Exception as error:
        if (misused := _misused(error)) is not None:
            complain(misused)
            sys.exit(program.USAGE)
        # Not left to Python: its exit code would be 1, which means "settings refused" here.
        complain(f"執行失敗：{error_text(error)}")
        sys.exit(program.FAILED)
    sys.exit(code or program.OK)
