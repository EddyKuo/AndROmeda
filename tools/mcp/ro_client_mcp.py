#!/usr/bin/env python3
"""MCP stdio adapter for ro_client's test control socket (docs/2-dev/21-client/215-mcp-checklist.md MCP-09).

The client is started separately, with --control FILE (it writes its port
and a per-process token there). This program speaks MCP (JSON-RPC 2.0, one
message per line on stdin/stdout) and offers the first-version tools:

  state       visible state, canvas size, frame number (optional field list)
  input       explicit clicks, mouse moves, wheel, keys, text, chat lines
  wait_event  wait for an event after a cursor (type, where, action_id, timeout)
  screenshot  the frame as a PNG (optional crop and scale)

Every tool's arguments are checked here, field by field, before anything
is sent: a bad call never reaches the game. --mode observe hides `input`
(the client's own --control-mode is checked again on its side). A
notifications/cancelled for a running wait_event sends the client a cancel.
The connection is made on the first call and made again after a failure
(the client restarted and wrote a new port and token).

Usage, as an MCP server entry:
  python tools/mcp/ro_client_mcp.py --control <tmp>/ro_control.json [--mode observe|input]

ControlClient is also used by the scenario scripts (tools/mcp/scenarios/).
rustnarok-client (MIT/Apache-2.0) src/bin/rustnarok-client-mcp.rs does the
same split (a stdio MCP program in front of the client's control socket);
this file is written for ro_client's protocol, not ported.
"""
import argparse
import json
import os
import socket
import sys
import threading
import time

PROTOCOL_VERSION = "2025-06-18"

# --- the control socket -----------------------------------------------------


class ControlError(Exception):
    def __init__(self, code, message):
        super().__init__(f"{code}: {message}")
        self.code = code
        self.message = message


class ControlClient:
    """One connection to ro_client --control FILE (line JSON, token first)."""

    def __init__(self, control_file, connect_timeout=30.0):
        self.control_file = control_file
        self.connect_timeout = connect_timeout
        self.sock = None
        self.reader = None
        self.mode = None
        self.lock = threading.Lock()  # one request on the socket at a time
        self.send_lock = threading.Lock()

    def connect(self):
        deadline = time.time() + self.connect_timeout
        last = None
        while time.time() < deadline:
            try:
                with open(self.control_file, encoding="utf-8") as f:
                    info = json.loads(f.readline())
                sock = socket.create_connection(("127.0.0.1", int(info["port"])), timeout=5)
                sock.settimeout(None)
                reader = sock.makefile("rb")
                sock.sendall((info["token"] + "\n").encode())
                hello = json.loads(reader.readline() or b"{}")
                if not hello.get("ok"):
                    raise ControlError(hello.get("error", {}).get("code", "refused"), str(hello))
                self.sock, self.reader, self.mode = sock, reader, hello.get("mode")
                return
            except (OSError, ValueError, KeyError) as error:
                last = error
                time.sleep(0.5)
        raise ControlError("not_connected", f"no client at {self.control_file}: {last}")

    def close(self):
        if self.sock:
            try:
                self.sock.close()
            except OSError:
                pass
        self.sock = self.reader = None

    def call(self, request):
        """Sends one request, returns its result; ControlError on an error answer."""
        with self.lock:
            for attempt in range(2):
                if not self.sock:
                    self.connect()
                try:
                    with self.send_lock:
                        self.sock.sendall((json.dumps(request, ensure_ascii=False) + "\n").encode("utf-8"))
                    line = self.reader.readline()
                    if not line:
                        raise OSError("connection closed")
                    reply = json.loads(line)
                    break
                except OSError:
                    self.close()
                    if attempt or request.get("cmd") == "input":
                        # Never send an input twice: it may have reached the game.
                        raise ControlError("connection_lost", "the client went away during the request")
        if not reply.get("ok"):
            error = reply.get("error", {})
            raise ControlError(error.get("code", "error"), error.get("message", ""))
        return reply.get("result", {})

    def cancel(self):
        """Ends a running wait_event (sent beside the request in flight)."""
        if self.sock:
            with self.send_lock:
                try:
                    self.sock.sendall(b'{"cmd":"cancel"}\n')
                except OSError:
                    pass

    # Shorthands for scripts.
    def state(self, fields=None):
        return self.call({"cmd": "state", **({"fields": fields} if fields else {})})

    def input(self, actions):
        return self.call({"cmd": "input", "actions": actions})

    def wait_event(self, after_seq, timeout_ms=5000, types=None, where=None):
        request = {"cmd": "wait_event", "after_seq": after_seq, "timeout_ms": timeout_ms}
        if types:
            request["types"] = types
        if where:
            request["where"] = where
        return self.call(request)

    def events(self, after_seq=0, types=None, where=None, limit=200):
        request = {"cmd": "events", "after_seq": after_seq, "limit": limit}
        if types:
            request["types"] = types
        if where:
            request["where"] = where
        return self.call(request)

    def screenshot(self, crop=None, scale=None, native=False):
        request = {"cmd": "screenshot", **({"native": True} if native else {})}
        if crop:
            request["crop"] = crop
        if scale:
            request["scale"] = scale
        return self.call(request)


# --- argument checks ----------------------------------------------------------


class BadArguments(Exception):
    pass


def _check(value, schema, where):
    kind = schema.get("type")
    if kind == "object":
        if not isinstance(value, dict):
            raise BadArguments(f"{where}: expected an object")
        props = schema.get("properties", {})
        for key in value:
            if key not in props:
                raise BadArguments(f"{where}: unknown field '{key}'")
        for key in schema.get("required", []):
            if key not in value:
                raise BadArguments(f"{where}: missing '{key}'")
        for key, item in value.items():
            _check(item, props[key], f"{where}.{key}")
        if "oneOf" in schema:  # input actions: the fields each kind needs
            for option in schema["oneOf"]:
                if all(value.get(k) == v["const"] for k, v in option["properties"].items() if "const" in v):
                    for key in option.get("required", []):
                        if key not in value:
                            raise BadArguments(f"{where}: kind '{value.get('kind')}' needs '{key}'")
                    allowed = set(option["properties"])
                    for key in value:
                        if key not in allowed:
                            raise BadArguments(f"{where}: kind '{value.get('kind')}' takes no '{key}'")
                    break
    elif kind == "array":
        if not isinstance(value, list):
            raise BadArguments(f"{where}: expected an array")
        if len(value) < schema.get("minItems", 0) or len(value) > schema.get("maxItems", 1 << 30):
            raise BadArguments(f"{where}: {schema.get('minItems', 0)} to {schema.get('maxItems')} items")
        for i, item in enumerate(value):
            _check(item, schema["items"], f"{where}[{i}]")
    elif kind == "string":
        if not isinstance(value, str):
            raise BadArguments(f"{where}: expected a string")
        if "enum" in schema and value not in schema["enum"]:
            raise BadArguments(f"{where}: one of {schema['enum']}")
        if len(value) > schema.get("maxLength", 1 << 30) or len(value) < schema.get("minLength", 0):
            raise BadArguments(f"{where}: length {schema.get('minLength', 0)} to {schema.get('maxLength')}")
    elif kind in ("number", "integer"):
        if isinstance(value, bool) or not isinstance(value, (int, float)):
            raise BadArguments(f"{where}: expected a number")
        if kind == "integer" and int(value) != value:
            raise BadArguments(f"{where}: expected an integer")
        if value < schema.get("minimum", float("-inf")) or value > schema.get("maximum", float("inf")):
            raise BadArguments(f"{where}: {schema.get('minimum')} to {schema.get('maximum')}")
    elif kind == "boolean":
        if not isinstance(value, bool):
            raise BadArguments(f"{where}: expected true or false")
    elif kind is None:  # where: values are numbers, strings or booleans
        if not isinstance(value, (str, int, float, bool)):
            raise BadArguments(f"{where}: a number, string or boolean")


_XY = {"x": {"type": "number", "minimum": 0}, "y": {"type": "number", "minimum": 0}}
_ACTION = {
    "type": "object",
    "properties": {
        "kind": {"type": "string", "enum": ["click", "down", "up", "move", "wheel", "key", "text", "say"]},
        **_XY,
        "button": {"type": "string", "enum": ["left", "right", "middle"]},
        "clicks": {"type": "integer", "minimum": 1, "maximum": 2},
        "dy": {"type": "number", "minimum": -20, "maximum": 20},
        "key": {"type": "string", "minLength": 1, "maxLength": 32},
        "mods": {"type": "array", "maxItems": 3, "items": {"type": "string", "enum": ["shift", "ctrl", "alt"]}},
        "text": {"type": "string", "minLength": 1, "maxLength": 255},
    },
    "required": ["kind"],
    "oneOf": [
        {"properties": {"kind": {"const": "click"}, "x": {}, "y": {}, "button": {}, "clicks": {}, "mods": {}}, "required": ["x", "y"]},
        {"properties": {"kind": {"const": "move"}, "x": {}, "y": {}, "mods": {}}, "required": ["x", "y"]},
        {"properties": {"kind": {"const": "down"}, "x": {}, "y": {}, "button": {}, "clicks": {}, "mods": {}}, "required": ["x", "y"]},
        {"properties": {"kind": {"const": "up"}, "x": {}, "y": {}, "button": {}, "mods": {}}, "required": ["x", "y"]},
        {"properties": {"kind": {"const": "wheel"}, "x": {}, "y": {}, "dy": {}, "mods": {}}, "required": ["x", "y"]},
        {"properties": {"kind": {"const": "key"}, "key": {}, "mods": {}}, "required": ["key"]},
        {"properties": {"kind": {"const": "text"}, "text": {}}, "required": ["text"]},
        {"properties": {"kind": {"const": "say"}, "text": {}}, "required": ["text"]},
    ],
}
_STATE_FIELDS = ["canvas", "scene", "hero", "windows", "focus", "aim", "units", "chat", "scrollbars"]
_EVENT_TYPES = ["input", "map", "skill_use", "skill_cast", "skill_result", "skill_hit", "skill_cancel", "skill_unit",
                "effect", "effect_draw", "sound", "asset_missing", "sweep_start", "sweep_row"]


TOOLS = [
    {
        "name": "state",
        "description": "Visible state of the test client: scene, map, hero cell/HP/cast, open windows, text focus, "
                       "skill aim, units on screen with boxes (logical pixels), last chat lines, canvas size, "
                       "list scroll bars (track/thumb/hit rects, first/total rows), frame_seq and event_seq.",
        "inputSchema": {"type": "object", "properties": {
            "fields": {"type": "array", "maxItems": 9, "items": {"type": "string", "enum": _STATE_FIELDS},
                       "description": "Only these parts (default: all)."}}},
    },
    {
        "name": "input",
        "description": "Send explicit input through the client's normal event path, in order, in one frame. "
                       "Coordinates are logical pixels (state.canvas.width/height). Returns whether it was "
                       "accepted and an event cursor; confirm the game result with wait_event(after_seq=cursor). "
                       "'say' sends a chat line (Enter in the chat box, GM commands too). click/down/up take "
                       "button left|right|middle (default left); click/down take clicks 1|2; mouse kinds take "
                       "mods [shift, ctrl, alt] held around that action. Camera: right down, move, right up turns "
                       "(0.4 degrees a pixel); with mods shift the up/down drag tilts; right click clicks 2 resets the turn.",
        "inputSchema": {"type": "object", "properties": {
            "actions": {"type": "array", "minItems": 1, "maxItems": 32, "items": _ACTION}}, "required": ["actions"]},
    },
    {
        "name": "wait_event",
        "description": "Wait for the first event after after_seq that matches. Types: " + ", ".join(_EVENT_TYPES) +
                       ". where: event fields that must be equal (skill, source, self, id, result...). "
                       "action_id narrows to one skill request. Returns status found / timeout / evicted "
                       "(the record overflowed past after_seq) / map_changed / cancelled, and the event.",
        "inputSchema": {"type": "object", "properties": {
            "after_seq": {"type": "integer", "minimum": 0},
            "types": {"type": "array", "maxItems": 16, "items": {"type": "string", "enum": _EVENT_TYPES}},
            "where": {"type": "object", "properties": {k: {} for k in [
                "skill", "source", "self", "target", "id", "name", "result", "ok", "status", "unit", "attribution", "map"]}},
            "action_id": {"type": "integer", "minimum": 1},
            "timeout_ms": {"type": "integer", "minimum": 0, "maximum": 60000}},
            "required": ["after_seq"]},
    },
    {
        "name": "screenshot",
        "description": "The next drawn frame as a PNG, with frame_seq and event_seq. The image is in logical "
                       "pixels (the input coordinates) times scale; crop is in logical pixels; native: true "
                       "keeps the window's real pixels (high-DPI).",
        "inputSchema": {"type": "object", "properties": {
            "crop": {"type": "object", "properties": {k: {"type": "number", "minimum": 0} for k in "xywh"},
                     "required": ["x", "y", "w", "h"]},
            "scale": {"type": "number", "minimum": 0.1, "maximum": 1},
            "native": {"type": "boolean", "description": "Real window pixels instead of logical ones."}}},
    },
]


def tool_request(name, args):
    """Checks a tool call and makes the control request (BadArguments when wrong)."""
    tool = next((t for t in TOOLS if t["name"] == name), None)
    if tool is None:
        raise BadArguments(f"unknown tool '{name}'")
    _check(args, tool["inputSchema"], name)
    if name == "state":
        return {"cmd": "state", **({"fields": args["fields"]} if "fields" in args else {})}
    if name == "input":
        return {"cmd": "input", "actions": args["actions"]}
    if name == "wait_event":
        request = {"cmd": "wait_event", "after_seq": args["after_seq"], "timeout_ms": args.get("timeout_ms", 5000)}
        if "types" in args:
            request["types"] = args["types"]
        where = dict(args.get("where", {}))
        if "action_id" in args:
            where["action_id"] = args["action_id"]
        if where:
            request["where"] = where
        return request
    request = {"cmd": "screenshot"}
    if "crop" in args:
        request["crop"] = args["crop"]
    if "scale" in args:
        request["scale"] = args["scale"]
    if "native" in args:
        request["native"] = args["native"]
    return request


# --- the MCP side -------------------------------------------------------------


class Server:
    def __init__(self, control_file, mode):
        self.client = ControlClient(control_file)
        self.mode = mode
        self.out_lock = threading.Lock()
        self.running = {}  # request id -> tool name, for cancellation

    def send(self, message):
        with self.out_lock:
            sys.stdout.write(json.dumps(message, ensure_ascii=False) + "\n")
            sys.stdout.flush()

    def tools(self):
        return [t for t in TOOLS if self.mode == "input" or t["name"] != "input"]

    def call_tool(self, rid, params):
        name = params.get("name")
        args = params.get("arguments") or {}
        try:
            if self.mode != "input" and name == "input":
                raise BadArguments("input is not available in observe mode")
            request = tool_request(name, args)
        except BadArguments as error:
            self.send({"jsonrpc": "2.0", "id": rid, "result": {
                "content": [{"type": "text", "text": f"bad arguments: {error}"}], "isError": True}})
            return
        self.running[rid] = name
        try:
            result = self.client.call(request)
            if name == "screenshot":
                image = result.pop("png_base64", "")
                content = [{"type": "image", "data": image, "mimeType": "image/png"},
                           {"type": "text", "text": json.dumps(result, ensure_ascii=False)}]
            else:
                content = [{"type": "text", "text": json.dumps(result, ensure_ascii=False)}]
            reply = {"content": content, "structuredContent": result, "isError": False}
        except ControlError as error:
            reply = {"content": [{"type": "text", "text": f"client error {error.code}: {error.message}"}], "isError": True}
        finally:
            cancelled = self.running.pop(rid, None) is None
        if not cancelled:  # no answer to a cancelled request (MCP cancellation)
            self.send({"jsonrpc": "2.0", "id": rid, "result": reply})

    def handle(self, message):
        method = message.get("method")
        rid = message.get("id")
        params = message.get("params") or {}
        if method == "initialize":
            self.send({"jsonrpc": "2.0", "id": rid, "result": {
                "protocolVersion": params.get("protocolVersion", PROTOCOL_VERSION),
                "capabilities": {"tools": {"listChanged": False}},
                "serverInfo": {"name": "ro-client-control", "version": "0.1.0"},
                "instructions": "Test-only control of a running ro_client (--control FILE). Mode: " + self.mode}})
        elif method == "tools/list":
            self.send({"jsonrpc": "2.0", "id": rid, "result": {"tools": self.tools()}})
        elif method == "tools/call":
            threading.Thread(target=self.call_tool, args=(rid, params), daemon=True).start()
        elif method == "ping":
            self.send({"jsonrpc": "2.0", "id": rid, "result": {}})
        elif method == "notifications/cancelled":
            name = self.running.pop(params.get("requestId"), None)
            if name == "wait_event":
                self.client.cancel()
        elif method and method.startswith("notifications/"):
            pass
        elif rid is not None:
            self.send({"jsonrpc": "2.0", "id": rid, "error": {"code": -32601, "message": f"no method {method}"}})

    def serve(self):
        for line in sys.stdin:
            line = line.strip()
            if not line:
                continue
            try:
                message = json.loads(line)
            except ValueError:
                self.send({"jsonrpc": "2.0", "id": None, "error": {"code": -32700, "message": "parse error"}})
                continue
            self.handle(message)
        self.client.close()


def main():
    parser = argparse.ArgumentParser(description=__doc__.split("\n\n")[0])
    parser.add_argument("--control", default=os.environ.get("RO_CONTROL_FILE", ""),
                        help="the connection file ro_client --control wrote (or RO_CONTROL_FILE)")
    parser.add_argument("--mode", choices=["observe", "input"], default="input")
    args = parser.parse_args()
    if not args.control:
        parser.error("--control FILE is needed")
    Server(args.control, args.mode).serve()


if __name__ == "__main__":
    main()
