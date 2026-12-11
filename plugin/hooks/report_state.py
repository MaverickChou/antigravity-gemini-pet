#!/usr/bin/env python3
"""Antigravity lifecycle hook reporter -> writes live status for GeminiDesktopPet."""

import json
import os
import sys
import time
from pathlib import Path

STATUS_DIR = Path.home() / ".gemini" / "antigravity" / "plugin_data" / "gemini-pet"
STATUS_FILE = STATUS_DIR / "live_status.json"

TOOL_LABELS = {
    "run_command": "运行终端命令",
    "read_file": "阅读文件",
    "write_file": "编写文件",
    "edit_file": "修改代码",
    "search_web": "搜索网页资料",
    "invoke_subagent": "调度子助手",
    "call_mcp_tool": "调用扩展工具",
}


def write_status(state: str, badge: str, message: str, event: str) -> None:
    try:
        STATUS_DIR.mkdir(parents=True, exist_ok=True)
        payload = {
            "state": state,          # thinking | working | done | error | idle
            "badge": badge,
            "message": message,
            "event": event,
            "timestamp": time.time(),
        }
        tmp = STATUS_DIR / f"live_status.{os.getpid()}.tmp"
        tmp.write_text(json.dumps(payload, ensure_ascii=False), encoding="utf-8")
        os.replace(tmp, STATUS_FILE)
    except Exception:
        pass


def main() -> None:
    raw = sys.stdin.read()
    try:
        data = json.loads(raw) if raw.strip() else {}
    except Exception:
        data = {}

    event = data.get("hookEventName", "")

    if event == "SessionStart":
        write_status("thinking", "会话启动", "新对话开始啦，反重力引擎点火✦", event)
    elif event == "PreInvocation":
        inv = data.get("invocationNum", 0)
        if inv == 0:
            user_input = (data.get("lastUserInput") or "").strip().replace("\n", " ")
            if len(user_input) > 22:
                user_input = user_input[:22] + "…"
            msg = f"收到！正在思考：{user_input}" if user_input else "反重力正在努力思考中……✦"
            write_status("thinking", "思考中", msg, event)
        else:
            write_status("working", "执行中", "反重力正在整理结果并继续推进✦", event)
    elif event == "PostToolUse":
        err = data.get("error") or ""
        tool_name = (data.get("toolCall") or {}).get("name", "")
        label = TOOL_LABELS.get(tool_name, tool_name or "操作")
        if err:
            write_status("error", "遇到报错", f"刚刚{label}遇到点小状况，正在排查…", event)
        else:
            write_status("working", f"运行中 · {label}", f"已完成「{label}」，继续冲刺中✦", event)
    elif event == "Stop":
        reason = data.get("terminationReason", "")
        fully_idle = data.get("fullyIdle", True)
        if reason == "ERROR":
            write_status("error", "任务出错", "反重力遇到错误停下来了，点我切回去看看吧！", event)
        elif reason == "USER_CANCELED":
            write_status("idle", "已取消", "任务暂停啦，休息一下眼睛吧~", event)
        elif fully_idle:
            write_status("done", "任务完成", "反重力任务完成啦！点我切回去看成果吧✦", event)

    # Always emit a valid empty JSON object so we never interfere with agent execution
    sys.stdout.write("{}\n")
    sys.stdout.flush()


if __name__ == "__main__":
    main()
