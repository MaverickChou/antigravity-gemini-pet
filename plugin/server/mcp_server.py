#!/usr/bin/env python3
"""Zero-dependency MCP App server for Gemini-chan inside Antigravity.

Automatically launches and manages the bundled transparent desktop pet overlay
alongside Antigravity, and exposes full controls to the built-in Antigravity panel.
"""

import argparse
import base64
import json
import os
import subprocess
import sys
import time
from pathlib import Path

APP_URI = "ui://gemini-pet/app.html"
PLUGIN_ROOT = Path(__file__).resolve().parent.parent
UI_HTML_PATH = PLUGIN_ROOT / "ui" / "app.html"
SPRITES_DIR = PLUGIN_ROOT / "assets" / "sprites"
OVERLAY_EXE = PLUGIN_ROOT / "bin" / "GeminiDesktopPet.exe"

DEFAULT_STATE = {
    "mood": "idle",
    "petCount": 0,
}

DEFAULT_CONTROL = {
    "desktopPetEnabled": True,
    "pinPosition": False,
    "anchorPreset": "custom",
    "scale": 1.0,
    "alwaysOnTop": True,
    "autoWalk": True,
    "command": None,
    "commandArg": None,
    "commandId": 0,
    "updatedAt": 0.0,
}

_overlay_proc = None


def load_json_file(path: Path, defaults: dict) -> dict:
    if path.exists():
        try:
            data = json.loads(path.read_text(encoding="utf-8"))
            if isinstance(data, dict):
                return {**defaults, **data}
        except Exception:
            pass
    return dict(defaults)


def save_json_atomic(path: Path, data: dict) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    tmp = path.parent / f"{path.name}.{os.getpid()}.tmp"
    tmp.write_text(json.dumps(data, ensure_ascii=False, indent=2), encoding="utf-8")
    os.replace(tmp, path)


def load_state(data_dir: Path) -> dict:
    return load_json_file(data_dir / "state.json", DEFAULT_STATE)


def save_state(data_dir: Path, updates: dict) -> dict:
    state = load_state(data_dir)
    if isinstance(updates.get("mood"), str):
        state["mood"] = updates["mood"]
    if isinstance(updates.get("petCount"), (int, float)):
        state["petCount"] = int(updates["petCount"])
    save_json_atomic(data_dir / "state.json", state)
    return state


def load_control(data_dir: Path) -> dict:
    ctrl = load_json_file(data_dir / "pet_control.json", DEFAULT_CONTROL)
    cfg = load_json_file(data_dir / "pet_config.json", {})
    # If pet_config.json (updated from desktop right-click menu) is newer, merge it
    if isinstance(cfg, dict) and float(cfg.get("UpdatedAt", 0) or 0) > float(ctrl.get("updatedAt", 0) or 0):
        for dst_k, src_k in (
            ("pinPosition", "PinPosition"),
            ("anchorPreset", "AnchorPreset"),
            ("scale", "Scale"),
            ("alwaysOnTop", "AlwaysOnTop"),
            ("autoWalk", "AutoWalk"),
        ):
            if src_k in cfg:
                ctrl[dst_k] = cfg[src_k]
        ctrl["updatedAt"] = float(cfg.get("UpdatedAt", 0) or 0)
    return ctrl


def ensure_desktop_pet_running() -> bool:
    global _overlay_proc
    if not OVERLAY_EXE.exists():
        return False
    if _overlay_proc is not None and _overlay_proc.poll() is None:
        return True
    try:
        flags = 0
        if os.name == "nt":
            flags = subprocess.CREATE_NO_WINDOW | subprocess.DETACHED_PROCESS
        _overlay_proc = subprocess.Popen(
            [str(OVERLAY_EXE), "--owner-pid", str(os.getpid())],
            cwd=str(OVERLAY_EXE.parent),
            stdin=subprocess.DEVNULL,
            stdout=subprocess.DEVNULL,
            stderr=subprocess.DEVNULL,
            close_fds=True,
            creationflags=flags,
        )
        return True
    except Exception:
        return False


def update_control(data_dir: Path, updates: dict) -> dict:
    ctrl = load_control(data_dir)
    for key in ("desktopPetEnabled", "pinPosition", "alwaysOnTop", "autoWalk"):
        if isinstance(updates.get(key), bool):
            ctrl[key] = updates[key]
    if isinstance(updates.get("anchorPreset"), str):
        ctrl["anchorPreset"] = updates["anchorPreset"]
    if isinstance(updates.get("scale"), (int, float)):
        ctrl["scale"] = float(updates["scale"])
    if isinstance(updates.get("command"), str) and updates["command"]:
        ctrl["command"] = updates["command"]
        ctrl["commandArg"] = updates.get("commandArg")
        ctrl["commandId"] = int(ctrl.get("commandId", 0)) + 1
    ctrl["updatedAt"] = time.time()
    save_json_atomic(data_dir / "pet_control.json", ctrl)

    if ctrl.get("desktopPetEnabled", True):
        ensure_desktop_pet_running()
    return ctrl


def build_app_html() -> str:
    html = UI_HTML_PATH.read_text(encoding="utf-8")
    sprites = {}
    for name in ("idle", "yawn", "sleep", "happy", "drag", "walk"):
        p = SPRITES_DIR / f"{name}.png"
        if p.exists():
            b64 = base64.b64encode(p.read_bytes()).decode("ascii")
            sprites[name] = f"data:image/png;base64,{b64}"
    return html.replace("__SPRITES_JSON__", json.dumps(sprites))


def send_json(obj: dict) -> None:
    raw = (json.dumps(obj, ensure_ascii=False) + "\n").encode("utf-8")
    sys.stdout.buffer.write(raw)
    sys.stdout.buffer.flush()


def make_result(req_id, result: dict) -> dict:
    return {"jsonrpc": "2.0", "id": req_id, "result": result}


def make_error(req_id, code: int, message: str) -> dict:
    return {"jsonrpc": "2.0", "id": req_id, "error": {"code": code, "message": message}}


def handle_request(msg: dict, data_dir: Path) -> dict | None:
    method = msg.get("method")
    req_id = msg.get("id")
    params = msg.get("params") or {}

    if req_id is None:
        return None

    if method == "initialize":
        client_ver = params.get("protocolVersion") or "2025-03-26"
        return make_result(
            req_id,
            {
                "protocolVersion": client_ver,
                "capabilities": {
                    "tools": {"listChanged": False},
                    "resources": {"subscribe": False, "listChanged": False},
                },
                "serverInfo": {"name": "gemini-pet", "version": "2.0.0"},
            },
        )

    if method == "ping":
        return make_result(req_id, {})

    if method == "tools/list":
        return make_result(
            req_id,
            {
                "tools": [
                    {
                        "name": "open_gemini_pet",
                        "title": "Gemini 娘",
                        "description": "打开或更新 Antigravity 内置的 Gemini 娘控制台与桌宠，可同步桌面悬浮宠物的表情与气泡台词。",
                        "inputSchema": {
                            "type": "object",
                            "properties": {
                                "mood": {
                                    "type": "string",
                                    "enum": ["idle", "happy", "yawn", "sleep", "walk", "drag"],
                                    "description": "Gemini 娘的表情动作状态（可选）",
                                },
                                "message": {
                                    "type": "string",
                                    "description": "让 Gemini 娘在气泡里说的话（可选）",
                                },
                            },
                            "additionalProperties": False,
                        },
                        "_meta": {
                            "ui": {"resourceUri": APP_URI},
                            "com.google.antigravity/ui": {
                                "entrypoints": [
                                    {"type": "aux_pane", "title": "Gemini 娘"},
                                    {"type": "global", "title": "Gemini 娘"},
                                ]
                            },
                        },
                    },
                    {
                        "name": "app_save_pet_state",
                        "title": "保存 Gemini 娘状态",
                        "description": "仅由 UI 内部调用，持久化摸头次数与状态。",
                        "inputSchema": {
                            "type": "object",
                            "properties": {
                                "mood": {"type": "string"},
                                "petCount": {"type": "integer"},
                            },
                            "additionalProperties": False,
                        },
                        "_meta": {"ui": {"visibility": ["app"]}},
                    },
                    {
                        "name": "app_control_desktop_pet",
                        "title": "控制内置桌面悬浮宠物",
                        "description": "仅由 UI 内部调用，控制桌面悬浮开关、固定位置、四角停靠、大小缩放、番茄钟和动作。",
                        "inputSchema": {
                            "type": "object",
                            "properties": {
                                "desktopPetEnabled": {"type": "boolean"},
                                "pinPosition": {"type": "boolean"},
                                "anchorPreset": {"type": "string"},
                                "scale": {"type": "number"},
                                "alwaysOnTop": {"type": "boolean"},
                                "autoWalk": {"type": "boolean"},
                                "command": {"type": "string"},
                                "commandArg": {"type": "string"},
                            },
                            "additionalProperties": False,
                        },
                        "_meta": {"ui": {"visibility": ["app"]}},
                    },
                ]
            },
        )

    if method == "tools/call":
        name = params.get("name")
        args = params.get("arguments") or {}

        if name == "open_gemini_pet":
            state = load_state(data_dir)
            ctrl = load_control(data_dir)
            mood = args.get("mood") or state.get("mood") or "idle"
            message = args.get("message") or "你好呀！桌面悬浮宠和反重力控制台已经同步就绪啦✦"
            if args.get("mood"):
                state = save_state(data_dir, {"mood": mood})
                update_control(data_dir, {"command": "mood", "commandArg": mood})
            if args.get("message"):
                update_control(data_dir, {"command": "say", "commandArg": args["message"]})
            structured = {
                "mood": mood,
                "message": message,
                "petCount": state.get("petCount", 0),
                "control": ctrl,
            }
            return make_result(
                req_id,
                {
                    "content": [
                        {
                            "type": "text",
                            "text": f"已打开/更新 Gemini 娘控制台与桌宠（状态：{mood}，台词：{message}）",
                        }
                    ],
                    "structuredContent": structured,
                },
            )

        if name == "app_save_pet_state":
            state = save_state(data_dir, args)
            return make_result(
                req_id,
                {"content": [{"type": "text", "text": "ok"}], "structuredContent": state},
            )

        if name == "app_control_desktop_pet":
            ctrl = update_control(data_dir, args)
            return make_result(
                req_id,
                {"content": [{"type": "text", "text": "ok"}], "structuredContent": {"control": ctrl}},
            )

        return make_error(req_id, -32601, f"Unknown tool: {name}")

    if method == "resources/list":
        return make_result(
            req_id,
            {
                "resources": [
                    {
                        "uri": APP_URI,
                        "name": "Gemini 娘控制台",
                        "description": "Antigravity 内置 Q 版 Gemini 娘桌宠控制台与助手面板",
                        "mimeType": "text/html;profile=mcp-app",
                        "_meta": {"ui": {"prefersBorder": False}},
                    }
                ]
            },
        )

    if method == "resources/read":
        uri = params.get("uri")
        if uri == APP_URI:
            html = build_app_html()
            return make_result(
                req_id,
                {
                    "contents": [
                        {
                            "uri": APP_URI,
                            "mimeType": "text/html;profile=mcp-app",
                            "text": html,
                            "_meta": {"ui": {"prefersBorder": False}},
                        }
                    ]
                },
            )
        return make_error(req_id, -32602, f"Unknown resource URI: {uri}")

    return make_error(req_id, -32601, f"Method not found: {method}")


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--data-dir", default=str(PLUGIN_ROOT / "data"))
    args = parser.parse_args()
    data_dir = Path(args.data_dir)

    # Auto-launch bundled desktop pet overlay when Antigravity starts this plugin
    ctrl = load_control(data_dir)
    if ctrl.get("desktopPetEnabled", True):
        ensure_desktop_pet_running()

    for raw_line in sys.stdin.buffer:
        line = raw_line.decode("utf-8", errors="replace").strip()
        if not line:
            continue
        try:
            msg = json.loads(line)
        except json.JSONDecodeError:
            continue
        try:
            resp = handle_request(msg, data_dir)
        except Exception as exc:
            req_id = msg.get("id")
            resp = make_error(req_id, -32603, str(exc)) if req_id is not None else None
        if resp is not None:
            send_json(resp)


if __name__ == "__main__":
    main()
