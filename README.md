<div align="center">

# ✦ Antigravity Gemini-chan Desktop Pet (`antigravity-gemini-pet`)

**Built-in Antigravity plugin & transparent Windows desktop pet featuring chibi Gemini-chan — live AI task status, quick chat (`Alt+G`), position pinning, smooth scaling & Pomodoro.**

**内置在 Antigravity 中的 Q 版 Gemini 娘桌面宠物：随反重力自动启停、实时同步 AI 思考/运行/完成状态、支持固定位置记忆、无级缩放进度条与番茄钟。**

<p>
  <img src="docs/sprites-preview.png" alt="Gemini-chan 6 Chibi States Preview" width="760" />
</p>

</div>

---

## ✨ Features / 核心特性

- **🚀 Auto-Launch with Antigravity / 随反重力自动启停**
  - Packaged as a native Antigravity plugin (`~/.gemini/config/plugins/gemini-pet`). Launches automatically when Antigravity starts and exits cleanly when Antigravity closes — no standalone `.exe` juggling needed.
- **🟢 Real-Time AI Task Status / GPT-Pet 同款实时任务状态灯**
  - Powered by Antigravity Lifecycle Hooks (`SessionStart`, `PreInvocation`, `PostToolUse`, `Stop`):
    - **Purple pulse (`思考中 / 运行中`)**: Gemini-chan bounces actively and narrates what Antigravity is doing.
    - **Green badge (`任务完成 · 点击查看`)**: Jumps happily when a task finishes — click her to jump straight back into Antigravity.
    - **Coral alert (`遇到状况`)**: Switches to a flustered pose if a tool or run errors out.
    - **Sleepy idle**: Yawns (*"好困……我先睡一会儿。"*) and curls up to nap with floating `Zzz` when idle.
- **🎛️ Full In-App Control Panel / 反重力内置控制台一站式管理**
  - Built as an **MCP App** (`aux_pane` side panel & `global` sidebar view inside Antigravity):
    - **🔒 Pin Position**: Lock current position to prevent accidental dragging or wandering.
    - **📍 Corner Snapping & Exact Position Memory**: Snap to any of the 4 screen corners or drag anywhere — remembers your exact last coordinates across restarts.
    - **📏 Smooth Scale Slider (`40% – 200%`)**: Continuous real-time scaling anchored at her feet.
    - **🍅 25-Min Pomodoro Timer**: Focused work countdown pill right below her feet.
    - **⚡ Quick Commands**: Send prompts directly to the active Antigravity conversation or open Gemini in one click.
- **💬 Global Quick Chat (`Alt + G`) / 全局快捷提问**
  - Press `Alt + G` from any Windows app to pop up a lightweight assistant card next to Gemini-chan (supports optional Gemini API Key for direct bubble replies, or instant copy-and-open Gemini web).

---

## 📦 Requirements / 环境要求

- **Windows 10 / 11**
- **Antigravity**
- **Python 3.10+** (zero third-party pip packages required — standard library only)
- **.NET 9 Windows Desktop SDK** (for building the lightweight transparent WPF overlay)

---

## ⚡ Quick Install / 一键安装

Clone the repository and run the installer script:

```powershell
git clone https://github.com/MaverickChou/antigravity-gemini-pet.git
cd antigravity-gemini-pet
.\install.ps1
```

Or simply double-click **`install.bat`**.

The installer automatically:
1. Detects your local `python.exe` (skipping the Microsoft Store `WindowsApps` stub).
2. Builds the lightweight `.NET 9 WPF` transparent desktop overlay.
3. Installs the complete plugin bundle into `~/.gemini/config/plugins/gemini-pet/`.

Open (or restart) **Antigravity** — Gemini-chan will appear on your desktop automatically!  
Open **`+` → `Gemini 娘`** in Antigravity's side pane (or left sidebar) to access all controls.

---

## 🖱️ Interactions / 交互方式

| Action | Behavior |
| :--- | :--- |
| **Left Click** | Pet Gemini-chan (or jump back to Antigravity when a task just finished) |
| **Left Drag** | Pick her up and move anywhere on screen (remembers exact position; disabled when 🔒 pinned) |
| **Double Click** / **`Alt + G`** | Toggle the Quick Chat & Antigravity/Gemini launcher popup |
| **Right Click** | Quick context menu (pin position, corners, actions, Pomodoro, settings) |
| **Antigravity Side Pane (`+` → `Gemini 娘`)** | Full control panel: desktop overlay toggle, pin lock, 4-corner snap, `40%–200%` scale slider, actions, Pomodoro, and direct Antigravity prompts |

---

## 🏗️ Architecture / 项目结构

```text
antigravity-gemini-pet/
├── plugin/                         # Antigravity native plugin bundle
│   ├── plugin.json                 # Plugin manifest
│   ├── mcp_config.json             # MCP App server entry
│   ├── hooks.json                  # Antigravity lifecycle hooks
│   ├── hooks/report_state.py       # Zero-dependency live status reporter
│   ├── server/mcp_server.py        # Zero-dependency stdio MCP server & overlay supervisor
│   ├── ui/app.html                 # Self-contained SEP-1865 MCP App control panel
│   ├── skills/gemini-pet/SKILL.md  # Agent skill for summoning/updating Gemini-chan
│   └── assets/sprites/             # 6 aligned transparent chibi PNG sprites
├── desktop-overlay/                # Lightweight .NET 9 WPF transparent desktop overlay
│   ├── MainWindow.xaml(.cs)        # 60fps animation engine, bubble UI, global hotkey, status pill
│   ├── AssistantPopupWindow.xaml   # Quick Chat & API Key settings popup
│   ├── Models/PetConfig.cs         # Persistent position, pin, and scale config
│   └── Services/                   # Antigravity live monitor, control bus, Gemini API & app bridge
├── install.ps1 / install.bat       # One-click build & install script
└── docs/                           # Preview images
```

---

## 🎨 Customizing Sprites / 自定义角色素材

Replace the 6 transparent `512×512` PNG files under `plugin/assets/sprites/` (`idle.png`, `happy.png`, `yawn.png`, `sleep.png`, `drag.png`, `walk.png`) and re-run `.\install.ps1` to turn any character into your own Antigravity desktop pet!

---

## 📄 License

Released under the [MIT License](LICENSE).
