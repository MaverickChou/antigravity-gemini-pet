using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using GeminiDesktopPet.Models;
using GeminiDesktopPet.Services;
using WinForms = System.Windows.Forms;

namespace GeminiDesktopPet;

public enum PetState
{
    Idle,
    Walk,
    Yawn,
    Sleep,
    Happy,
    Drag
}

public partial class MainWindow : Window
{
    [DllImport("user32.dll")]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    private const int HOTKEY_ID = 0x5101;
    private const uint MOD_ALT = 0x0001;
    private const uint VK_G = 0x47;
    private const int WM_HOTKEY = 0x0312;

    private readonly PetConfig _config;
    private readonly Dictionary<PetState, BitmapImage> _sprites = new();
    private readonly Random _rng = new();

    private PetState _state = PetState.Idle;
    private double _animTime;
    private double _stateElapsed;
    private double _idleSinceInteraction;
    private int _walkDir = 1;
    private double _walkDuration;
    private double _nextAutoBehaviorIn = 18.0;

    private bool _isMouseDown;
    private bool _isDragging;
    private System.Windows.Point _dragStartScreen;
    private System.Windows.Point _windowStartPos;
    private double _lastDragScreenX;
    private double _dragSwingAngle;
    private DateTime _lastClickTime = DateTime.MinValue;

    private readonly DispatcherTimer _frameTimer;
    private readonly DispatcherTimer _bubbleHideTimer;
    private readonly DispatcherTimer _liveTimer;

    private readonly AntigravityLiveMonitor _liveMonitor;
    private readonly PetControlSync _controlSync;
    private string _agLiveState = "idle";
    private string _agLiveBadge = string.Empty;
    private DateTime _agLastEventAt = DateTime.MinValue;
    private bool _pendingClickToFocusAntigravity;

    private bool _pomodoroActive;
    private DateTime _pomodoroEndTime;
    private MenuItem? _miPomodoro;
    private MenuItem? _miPinPosition;
    private MenuItem? _miAutoWalk;
    private MenuItem? _miTopmost;

    private WinForms.NotifyIcon? _trayIcon;
    private AssistantPopupWindow? _assistantPopup;
    private HwndSource? _hwndSource;

    private static readonly string[] HappyLines =
    [
        "诶嘿~ 摸头充能成功！✦",
        "反重力助手 Gemini 娘随时待命！",
        "在 Antigravity 右侧面板「Gemini 娘」里可以一键控制我哦~",
        "按 Alt + G 也可以随时在任何界面唤出快捷提问框✦",
        "喵呜~ 能量满满，有什么需要帮忙的吗？"
    ];

    private static readonly string[] IdleChatterLines =
    [
        "我正帮你盯着 Antigravity 的任务进度呢✦",
        "随时按 Alt + G 就可以呼出快捷提问框哦~",
        "喝口水休息一下眼睛吧，有任务完成我会立刻叫你！",
        "在 Antigravity 面板里可以随时把我固定在角落哦✦"
    ];

    private static readonly string[] YawnLines =
    [
        "好困……我先睡一会儿。",
        "哈啊——算力有点低，小憩一下下……",
        "困困的……有事再戳醒我哦……"
    ];

    private static readonly string[] WakeLines =
    [
        "唔……醒来啦！需要帮忙吗？",
        "被叫醒啦！反重力助手立刻上线✦"
    ];

    private static readonly string[] DragLines =
    [
        "呜哇！被拎起来啦——！",
        "等等等、放我下来啦，晕乎乎的~",
        "要带我去桌面的哪个角落呀？"
    ];

    public MainWindow()
    {
        InitializeComponent();
        _config = PetConfig.Load();

        LoadSprites();
        ApplyScaleAndWindowConfig();
        SetupTrayIcon();
        SetupContextMenu();

        _liveMonitor = new AntigravityLiveMonitor(OnAntigravityLiveStatus);
        _controlSync = new PetControlSync(OnControlPayload);

        _frameTimer = new DispatcherTimer(DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromMilliseconds(16)
        };
        _frameTimer.Tick += OnAnimationTick;
        _frameTimer.Start();

        _bubbleHideTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(5.2)
        };
        _bubbleHideTimer.Tick += (_, _) => HideBubble();

        _liveTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(1)
        };
        _liveTimer.Tick += OnSecondTick;
        _liveTimer.Start();

        Loaded += (_, _) =>
        {
            PositionWindowInitially();
            RegisterGlobalHotkey();
            SetState(PetState.Happy);
            ShowBubble("反重力已启动！Gemini 娘已就位陪你工作✦", 5.5);
        };

        Closing += (_, _) =>
        {
            UnregisterGlobalHotkey();
            _liveMonitor.Dispose();
            _controlSync.Dispose();
            _config.Left = Left;
            _config.Top = Top;
            _config.Save();
            if (_trayIcon != null)
            {
                _trayIcon.Visible = false;
                _trayIcon.Dispose();
            }
            _assistantPopup?.Close();
        };
    }

    private void RegisterGlobalHotkey()
    {
        try
        {
            var helper = new WindowInteropHelper(this);
            _hwndSource = HwndSource.FromHwnd(helper.Handle);
            _hwndSource?.AddHook(WndProc);
            RegisterHotKey(helper.Handle, HOTKEY_ID, MOD_ALT, VK_G);
        }
        catch { }
    }

    private void UnregisterGlobalHotkey()
    {
        try
        {
            var helper = new WindowInteropHelper(this);
            UnregisterHotKey(helper.Handle, HOTKEY_ID);
            _hwndSource?.RemoveHook(WndProc);
        }
        catch { }
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_HOTKEY && wParam.ToInt32() == HOTKEY_ID)
        {
            handled = true;
            Dispatcher.Invoke(() =>
            {
                if (_assistantPopup != null && _assistantPopup.IsVisible)
                    _assistantPopup.Close();
                else
                    OpenAssistantPopup(openSettings: false);
            });
        }
        return IntPtr.Zero;
    }

    private void OnControlPayload(PetControlPayload ctrl)
    {
        Dispatcher.Invoke(() =>
        {
            if (ctrl.DesktopPetEnabled == false)
            {
                Close();
                return;
            }

            bool configChanged = false;
            if (ctrl.Scale.HasValue && Math.Abs(ctrl.Scale.Value - _config.Scale) > 0.005)
            {
                SetScaleKeepBottomCenter(ctrl.Scale.Value);
                configChanged = true;
            }
            if (ctrl.AlwaysOnTop.HasValue && ctrl.AlwaysOnTop.Value != _config.AlwaysOnTop)
            {
                _config.AlwaysOnTop = ctrl.AlwaysOnTop.Value;
                Topmost = _config.AlwaysOnTop;
                if (_miTopmost != null) _miTopmost.IsChecked = _config.AlwaysOnTop;
                configChanged = true;
            }
            if (ctrl.AutoWalk.HasValue && ctrl.AutoWalk.Value != _config.AutoWalk)
            {
                _config.AutoWalk = ctrl.AutoWalk.Value;
                if (_miAutoWalk != null) _miAutoWalk.IsChecked = _config.AutoWalk;
                configChanged = true;
            }
            if (ctrl.PinPosition.HasValue && ctrl.PinPosition.Value != _config.PinPosition)
            {
                _config.PinPosition = ctrl.PinPosition.Value;
                if (_miPinPosition != null) _miPinPosition.IsChecked = _config.PinPosition;
                if (_config.PinPosition && _state == PetState.Walk)
                    SetState(PetState.Idle);
                configChanged = true;
            }

            if (configChanged)
            {
                _config.Left = Left;
                _config.Top = Top;
                _config.Save(syncToControlFile: false);
            }

            if (!string.IsNullOrWhiteSpace(ctrl.Command))
            {
                _idleSinceInteraction = 0;
                switch (ctrl.Command)
                {
                    case "mood":
                        if (Enum.TryParse<PetState>(ctrl.CommandArg, true, out var st))
                        {
                            if (st == PetState.Walk && _config.PinPosition)
                            {
                                ShowBubble("当前位置已固定，解锁后才能出门散步哦~", 4.0);
                            }
                            else
                            {
                                if (st == PetState.Walk)
                                {
                                    _walkDir = _rng.Next(2) == 0 ? -1 : 1;
                                    _walkDuration = 5.5;
                                }
                                SetState(st);
                                if (st == PetState.Yawn) ShowBubble("好困……我先睡一会儿。", 5.0);
                                else if (st == PetState.Happy) ShowBubble("收到来自 Antigravity 的召唤✦", 4.5);
                            }
                        }
                        break;

                    case "snap":
                        if (!string.IsNullOrWhiteSpace(ctrl.CommandArg))
                        {
                            _config.AnchorPreset = ctrl.CommandArg;
                            SnapToCorner(ctrl.CommandArg);
                            _config.Left = Left;
                            _config.Top = Top;
                            _config.Save();
                            ShowBubble("已稳稳停靠到指定位置啦✦", 3.5);
                        }
                        break;

                    case "pin":
                        ShowBubble(_config.PinPosition ? "🔒 位置已固定！我会乖乖待在这里不乱跑✦" : "🔓 位置已解锁，可以自由拖动我啦~", 4.0);
                        break;

                    case "pomodoro":
                        TogglePomodoro();
                        break;

                    case "say":
                        if (!string.IsNullOrWhiteSpace(ctrl.CommandArg))
                        {
                            SetState(PetState.Happy);
                            ShowBubble(ctrl.CommandArg, 5.5);
                        }
                        break;
                }
            }
        });
    }

    private void SnapToCorner(string preset)
    {
        var work = SystemParameters.WorkArea;
        const double padX = 24;
        const double padY = 8;
        switch (preset)
        {
            case "bottom-left":
                Left = work.Left + padX;
                Top = work.Bottom - Height - padY;
                break;
            case "top-left":
                Left = work.Left + padX;
                Top = work.Top + padY;
                break;
            case "top-right":
                Left = work.Right - Width - padX;
                Top = work.Top + padY;
                break;
            case "bottom-right":
            default:
                Left = work.Right - Width - padX;
                Top = work.Bottom - Height - padY;
                break;
        }
    }

    private void OnAntigravityLiveStatus(AntigravityLiveStatus status)
    {
        Dispatcher.Invoke(() =>
        {
            _agLiveState = status.State;
            _agLiveBadge = status.Badge;
            _agLastEventAt = DateTime.Now;
            _idleSinceInteraction = 0;

            switch (status.State)
            {
                case "thinking":
                case "working":
                    _pendingClickToFocusAntigravity = false;
                    if (_state == PetState.Sleep || _state == PetState.Yawn)
                        SetState(PetState.Idle);
                    ShowBubble(status.Message, 4.5);
                    break;

                case "done":
                    _pendingClickToFocusAntigravity = true;
                    SetState(PetState.Happy);
                    ShowBubble(status.Message, 8.5);
                    break;

                case "error":
                    _pendingClickToFocusAntigravity = true;
                    SetState(PetState.Drag);
                    ShowBubble(status.Message, 8.5);
                    break;

                default:
                    _pendingClickToFocusAntigravity = false;
                    SetState(PetState.Idle);
                    if (!string.IsNullOrWhiteSpace(status.Message))
                        ShowBubble(status.Message, 4.5);
                    break;
            }

            RefreshStatusPill();
        });
    }

    private void OnSecondTick(object? sender, EventArgs e)
    {
        // Auto-exit when owning Antigravity MCP server process stops
        if (App.OwnerPid > 0)
        {
            try
            {
                using var owner = Process.GetProcessById(App.OwnerPid);
                if (owner.HasExited)
                {
                    Close();
                    return;
                }
            }
            catch
            {
                Close();
                return;
            }
        }

        _liveMonitor.Poll();
        _controlSync.Poll();

        if (_agLiveState != "idle")
        {
            double elapsed = (DateTime.Now - _agLastEventAt).TotalSeconds;
            if ((_agLiveState == "done" && elapsed > 45) ||
                ((_agLiveState == "thinking" || _agLiveState == "working") && elapsed > 120) ||
                (_agLiveState == "error" && elapsed > 60))
            {
                _agLiveState = "idle";
                _agLiveBadge = string.Empty;
                _pendingClickToFocusAntigravity = false;
                if (_state == PetState.Drag && !_isDragging)
                    SetState(PetState.Idle);
            }
        }

        if (_pomodoroActive)
        {
            var rem = _pomodoroEndTime - DateTime.Now;
            if (rem <= TimeSpan.Zero)
            {
                _pomodoroActive = false;
                if (_miPomodoro != null) _miPomodoro.Header = "🍅 开启 25 分钟番茄钟";
                SetState(PetState.Happy);
                ShowBubble("🍅 25 分钟专注达成！站起来喝口水休息 5 分钟吧✦", 9.0);
            }
        }

        RefreshStatusPill();
    }

    private void RefreshStatusPill()
    {
        if (_agLiveState == "thinking" || _agLiveState == "working")
        {
            StatusPill.Visibility = Visibility.Visible;
            StatusDot.Fill = new SolidColorBrush(System.Windows.Media.Color.FromRgb(167, 139, 250));
            StatusLabel.Text = string.IsNullOrWhiteSpace(_agLiveBadge) ? "Antigravity 运行中" : _agLiveBadge;
            return;
        }
        if (_agLiveState == "done")
        {
            StatusPill.Visibility = Visibility.Visible;
            StatusDot.Fill = new SolidColorBrush(System.Windows.Media.Color.FromRgb(74, 222, 128));
            StatusLabel.Text = "任务完成 · 点击查看";
            return;
        }
        if (_agLiveState == "error")
        {
            StatusPill.Visibility = Visibility.Visible;
            StatusDot.Fill = new SolidColorBrush(System.Windows.Media.Color.FromRgb(251, 113, 133));
            StatusLabel.Text = "遇到状况 · 点击查看";
            return;
        }
        if (_pomodoroActive)
        {
            var rem = _pomodoroEndTime - DateTime.Now;
            if (rem < TimeSpan.Zero) rem = TimeSpan.Zero;
            StatusPill.Visibility = Visibility.Visible;
            StatusDot.Fill = new SolidColorBrush(System.Windows.Media.Color.FromRgb(251, 146, 60));
            StatusLabel.Text = $"🍅 专注中 {(int)rem.TotalMinutes:D2}:{rem.Seconds:D2}";
            return;
        }

        StatusPill.Visibility = Visibility.Collapsed;
    }

    private void StatusPill_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_agLiveState != "idle")
        {
            _agLiveState = "idle";
            _pendingClickToFocusAntigravity = false;
            RefreshStatusPill();
            var (_, msg) = AppBridgeService.FocusOrLaunchAntigravity(_config);
            SetState(PetState.Happy);
            ShowBubble(msg, 4.0);
        }
        else if (_pomodoroActive)
        {
            ShowBubble("正在专注中哦，可以在 Antigravity 面板里控制番茄钟~", 4.0);
        }
    }

    private void LoadSprites()
    {
        string spriteDir = Path.Combine(AppContext.BaseDirectory, "Assets", "Sprites");
        if (!Directory.Exists(spriteDir))
        {
            // When bundled inside plugin/bin, sprites live at ../assets/sprites
            string pluginSprites = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "assets", "sprites"));
            if (Directory.Exists(pluginSprites))
                spriteDir = pluginSprites;
        }

        void LoadOne(PetState state, string file)
        {
            string full = Path.Combine(spriteDir, file);
            if (!File.Exists(full)) return;
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.UriSource = new Uri(full, UriKind.Absolute);
            bmp.EndInit();
            bmp.Freeze();
            _sprites[state] = bmp;
        }

        LoadOne(PetState.Idle, "idle.png");
        LoadOne(PetState.Yawn, "yawn.png");
        LoadOne(PetState.Sleep, "sleep.png");
        LoadOne(PetState.Happy, "happy.png");
        LoadOne(PetState.Drag, "drag.png");
        LoadOne(PetState.Walk, "walk.png");

        if (_sprites.TryGetValue(PetState.Idle, out var idleImg))
            PetImage.Source = idleImg;
    }

    private void ApplyScaleAndWindowConfig()
    {
        double s = Math.Clamp(_config.Scale, 0.4, 2.0);
        _config.Scale = s;
        Topmost = _config.AlwaysOnTop;

        double petSize = Math.Round(190 * s);
        PetImage.Width = petSize;
        PetImage.Height = petSize;
        Width = Math.Max(260, petSize + 84);
        Height = petSize + 134;
    }

    private void SetScaleKeepBottomCenter(double newScale)
    {
        double bottomCenterX = Left + Width / 2.0;
        double bottomY = Top + Height;
        _config.Scale = Math.Clamp(newScale, 0.4, 2.0);
        ApplyScaleAndWindowConfig();
        if (IsLoaded)
        {
            var work = SystemParameters.WorkArea;
            Left = Math.Clamp(bottomCenterX - Width / 2.0, work.Left - 40, work.Right - Width + 40);
            Top = Math.Clamp(bottomY - Height, work.Top - 40, work.Bottom - Height + 20);
        }
    }

    private void PositionWindowInitially()
    {
        var work = SystemParameters.WorkArea;
        // Always restore exact last saved position first if valid
        if (!double.IsNaN(_config.Left) && !double.IsNaN(_config.Top) &&
            _config.Left > -9000 && _config.Top > -9000 &&
            (_config.Left != -1 || _config.Top != -1))
        {
            Left = Math.Clamp(_config.Left, work.Left - 40, work.Right - Width + 40);
            Top = Math.Clamp(_config.Top, work.Top - 40, work.Bottom - Height + 20);
        }
        else if (!string.IsNullOrWhiteSpace(_config.AnchorPreset) && _config.AnchorPreset != "custom")
        {
            SnapToCorner(_config.AnchorPreset);
        }
        else
        {
            SnapToCorner("bottom-right");
        }
    }

    private void SetState(PetState newState)
    {
        _state = newState;
        _stateElapsed = 0;

        if (_sprites.TryGetValue(newState, out var img))
            PetImage.Source = img;
        else if (_sprites.TryGetValue(PetState.Idle, out var fallback))
            PetImage.Source = fallback;

        if (newState != PetState.Sleep)
            SleepZzzText.Opacity = 0;
        if (newState != PetState.Walk)
            PetScale.ScaleX = Math.Abs(PetScale.ScaleX);
    }

    private void OnAnimationTick(object? sender, EventArgs e)
    {
        const double dt = 0.016;
        _animTime += dt;
        _stateElapsed += dt;
        if (!_isDragging && _agLiveState == "idle")
            _idleSinceInteraction += dt;

        if (_agLiveState == "thinking" || _agLiveState == "working")
            StatusDot.Opacity = 0.45 + 0.55 * (0.5 + 0.5 * Math.Sin(_animTime * 6.0));
        else
            StatusDot.Opacity = 1.0;

        switch (_state)
        {
            case PetState.Idle:
            {
                bool agBusy = _agLiveState == "thinking" || _agLiveState == "working";
                double freq = agBusy ? 5.2 : 2.4;
                double amp = agBusy ? 0.024 : 0.015;
                double breath = Math.Sin(_animTime * freq);
                PetScale.ScaleY = 1.0 + amp * breath;
                PetScale.ScaleX = 1.0 - (amp * 0.5) * breath;
                PetRotate.Angle = agBusy ? Math.Sin(_animTime * 3.8) * 2.2 : 0;
                PetTranslate.Y = agBusy ? -Math.Abs(Math.Sin(_animTime * 4.2)) * 4.0 : 0;

                if (!agBusy && _idleSinceInteraction > 95.0)
                {
                    SetState(PetState.Yawn);
                    ShowBubble(YawnLines[_rng.Next(YawnLines.Length)], 5.0);
                    _idleSinceInteraction = 0;
                }
                else if (!agBusy && _stateElapsed >= _nextAutoBehaviorIn)
                {
                    TriggerRandomIdleBehavior();
                }
                break;
            }

            case PetState.Walk:
            {
                if (_config.PinPosition)
                {
                    SetState(PetState.Idle);
                    break;
                }
                double step = Math.Sin(_animTime * 7.8);
                PetScale.ScaleX = _walkDir >= 0 ? 1.0 : -1.0;
                PetScale.ScaleY = 1.0 + 0.018 * Math.Abs(step);
                PetRotate.Angle = step * 3.2 * _walkDir;
                PetTranslate.Y = -Math.Abs(step) * 6.5;

                double speed = 52.0 * dt;
                double nextLeft = Left + _walkDir * speed;
                var work = SystemParameters.WorkArea;
                if (nextLeft < work.Left + 10)
                {
                    nextLeft = work.Left + 10;
                    _walkDir = 1;
                }
                else if (nextLeft + Width > work.Right - 10)
                {
                    nextLeft = work.Right - Width - 10;
                    _walkDir = -1;
                }
                Left = nextLeft;

                if (_stateElapsed >= _walkDuration)
                {
                    SetState(PetState.Idle);
                    _nextAutoBehaviorIn = _rng.Next(18, 34);
                }
                break;
            }

            case PetState.Yawn:
            {
                double stretch = Math.Sin(Math.Min(1.0, _stateElapsed / 1.4) * Math.PI);
                PetScale.ScaleY = 1.0 + 0.032 * stretch;
                PetScale.ScaleX = 1.0 - 0.012 * stretch;
                PetRotate.Angle = Math.Sin(_animTime * 2.0) * 1.2;
                PetTranslate.Y = 0;

                if (_stateElapsed >= 4.4)
                    SetState(PetState.Sleep);
                break;
            }

            case PetState.Sleep:
            {
                double slowBreath = Math.Sin(_animTime * 1.45);
                PetScale.ScaleY = 1.0 + 0.018 * slowBreath;
                PetScale.ScaleX = 1.0 - 0.01 * slowBreath;
                PetRotate.Angle = 0;
                PetTranslate.Y = 4;

                double cycle = (_animTime * 0.45) % 1.0;
                SleepZzzText.Opacity = Math.Sin(cycle * Math.PI) * 0.92;
                ZzzTranslate.Y = -cycle * 22.0;
                ZzzTranslate.X = Math.Sin(cycle * Math.PI * 2) * 5.0;
                break;
            }

            case PetState.Happy:
            {
                double bounce = Math.Abs(Math.Sin(_stateElapsed * 7.2)) * Math.Exp(-_stateElapsed * 1.15);
                PetTranslate.Y = -bounce * 15.0;
                PetScale.ScaleY = 1.0 + bounce * 0.04;
                PetScale.ScaleX = 1.0 - bounce * 0.025;
                PetRotate.Angle = Math.Sin(_stateElapsed * 6.5) * 2.2 * Math.Exp(-_stateElapsed * 1.2);

                if (_stateElapsed >= 3.2)
                {
                    SetState(PetState.Idle);
                    _nextAutoBehaviorIn = _rng.Next(20, 36);
                }
                break;
            }

            case PetState.Drag:
            {
                _dragSwingAngle *= 0.88;
                PetRotate.Angle = _isDragging
                    ? Math.Clamp(_dragSwingAngle, -14.0, 14.0)
                    : Math.Sin(_animTime * 9.0) * 3.0;
                PetScale.ScaleX = 1.0;
                PetScale.ScaleY = 1.02;
                PetTranslate.Y = 0;
                break;
            }
        }
    }

    private void TriggerRandomIdleBehavior()
    {
        double roll = _rng.NextDouble();
        if (_config.AutoWalk && !_config.PinPosition && roll < 0.42)
        {
            _walkDir = _rng.Next(2) == 0 ? -1 : 1;
            _walkDuration = _rng.Next(3, 7);
            SetState(PetState.Walk);
        }
        else if (roll < 0.65)
        {
            ShowBubble(IdleChatterLines[_rng.Next(IdleChatterLines.Length)], 5.0);
            _stateElapsed = 0;
            _nextAutoBehaviorIn = _rng.Next(24, 42);
        }
        else if (roll < 0.80)
        {
            SetState(PetState.Yawn);
            ShowBubble(YawnLines[_rng.Next(YawnLines.Length)], 5.0);
        }
        else
        {
            _stateElapsed = 0;
            _nextAutoBehaviorIn = _rng.Next(18, 30);
        }
    }

    public void ShowBubble(string text, double durationSeconds = 5.2)
    {
        Dispatcher.Invoke(() =>
        {
            BubbleText.Text = text;
            BubbleContainer.Visibility = Visibility.Visible;

            var fadeIn = new DoubleAnimation(BubbleContainer.Opacity, 1.0, TimeSpan.FromMilliseconds(180));
            var slideUp = new DoubleAnimation(6, 0, TimeSpan.FromMilliseconds(200))
            {
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
            };
            BubbleContainer.BeginAnimation(OpacityProperty, fadeIn);
            BubbleTranslate.BeginAnimation(System.Windows.Media.TranslateTransform.YProperty, slideUp);

            _bubbleHideTimer.Stop();
            _bubbleHideTimer.Interval = TimeSpan.FromSeconds(Math.Clamp(durationSeconds, 2.5, 14.0));
            _bubbleHideTimer.Start();
        });
    }

    private void HideBubble()
    {
        _bubbleHideTimer.Stop();
        var fadeOut = new DoubleAnimation(BubbleContainer.Opacity, 0.0, TimeSpan.FromMilliseconds(260));
        fadeOut.Completed += (_, _) =>
        {
            if (BubbleContainer.Opacity <= 0.01)
                BubbleContainer.Visibility = Visibility.Collapsed;
        };
        BubbleContainer.BeginAnimation(OpacityProperty, fadeOut);
    }

    private void PetImage_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _idleSinceInteraction = 0;
        var now = DateTime.Now;
        if ((now - _lastClickTime).TotalMilliseconds <= 320)
        {
            _lastClickTime = DateTime.MinValue;
            _isMouseDown = false;
            OpenAssistantPopup(openSettings: false);
            return;
        }
        _lastClickTime = now;

        _isMouseDown = true;
        _isDragging = false;
        _dragStartScreen = PointToScreen(e.GetPosition(this));
        _lastDragScreenX = _dragStartScreen.X;
        _windowStartPos = new System.Windows.Point(Left, Top);
        PetImage.CaptureMouse();
    }

    private void PetImage_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (!_isMouseDown) return;

        var curScreen = PointToScreen(e.GetPosition(this));
        double dx = curScreen.X - _dragStartScreen.X;
        double dy = curScreen.Y - _dragStartScreen.Y;

        if (!_isDragging && (Math.Abs(dx) > 5 || Math.Abs(dy) > 5))
        {
            if (_config.PinPosition)
            {
                _isMouseDown = false;
                PetImage.ReleaseMouseCapture();
                ShowBubble("🔒 我现在被固定在这里啦！可以在 Antigravity 面板或右键解锁哦~", 4.0);
                return;
            }
            _isDragging = true;
            SetState(PetState.Drag);
            ShowBubble(DragLines[_rng.Next(DragLines.Length)], 3.0);
        }

        if (_isDragging)
        {
            double vx = curScreen.X - _lastDragScreenX;
            _dragSwingAngle = Math.Clamp(_dragSwingAngle * 0.65 + vx * 0.45, -14.0, 14.0);
            _lastDragScreenX = curScreen.X;

            Left = _windowStartPos.X + dx;
            Top = _windowStartPos.Y + dy;
        }
    }

    private void PetImage_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isMouseDown) return;
        _isMouseDown = false;
        PetImage.ReleaseMouseCapture();

        if (_isDragging)
        {
            _isDragging = false;
            _config.AnchorPreset = "custom";
            _config.Left = Left;
            _config.Top = Top;
            _config.Save();
            SetState(PetState.Idle);
            _nextAutoBehaviorIn = _rng.Next(16, 30);
        }
        else if (_pendingClickToFocusAntigravity)
        {
            _pendingClickToFocusAntigravity = false;
            _agLiveState = "idle";
            RefreshStatusPill();
            var (_, msg) = AppBridgeService.FocusOrLaunchAntigravity(_config);
            SetState(PetState.Happy);
            ShowBubble(msg, 4.2);
        }
        else
        {
            if (_state == PetState.Sleep || _state == PetState.Yawn)
            {
                SetState(PetState.Happy);
                ShowBubble(WakeLines[_rng.Next(WakeLines.Length)], 4.8);
            }
            else
            {
                SetState(PetState.Happy);
                ShowBubble(HappyLines[_rng.Next(HappyLines.Length)], 4.8);
            }
        }
    }

    private void PetImage_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        _idleSinceInteraction = 0;
        if (ContextMenu != null)
        {
            ContextMenu.PlacementTarget = PetImage;
            ContextMenu.IsOpen = true;
        }
    }

    private void OpenAssistantPopup(bool openSettings)
    {
        if (_assistantPopup != null && _assistantPopup.IsVisible)
        {
            _assistantPopup.Activate();
            return;
        }

        _assistantPopup = new AssistantPopupWindow(_config, (reply, isHappy) =>
        {
            if (isHappy) SetState(PetState.Happy);
            ShowBubble(reply, Math.Clamp(reply.Length * 0.14 + 4.0, 5.0, 13.0));
        }, openSettings);

        var work = SystemParameters.WorkArea;
        double popupW = 330;
        double popupX = Left - popupW + 20;
        if (popupX < work.Left + 10) popupX = Left + Width - 20;
        if (popupX + popupW > work.Right - 10) popupX = work.Right - popupW - 10;

        double popupY = Math.Clamp(Top + 20, work.Top + 10, work.Bottom - 260);
        _assistantPopup.Left = popupX;
        _assistantPopup.Top = popupY;
        _assistantPopup.Show();
    }

    private void TogglePomodoro()
    {
        if (_pomodoroActive)
        {
            _pomodoroActive = false;
            if (_miPomodoro != null) _miPomodoro.Header = "🍅 开启 25 分钟番茄钟";
            RefreshStatusPill();
            ShowBubble("已结束本轮番茄钟，劳逸结合哦~", 4.0);
        }
        else
        {
            _pomodoroActive = true;
            _pomodoroEndTime = DateTime.Now.AddMinutes(25);
            if (_miPomodoro != null) _miPomodoro.Header = "⏹ 停止番茄钟";
            RefreshStatusPill();
            SetState(PetState.Happy);
            ShowBubble("🍅 25 分钟专注开始！我会乖乖陪你一起冲刺✦", 5.0);
        }
    }

    private void SetupContextMenu()
    {
        var menu = new ContextMenu();

        var miAntigravity = new MenuItem { Header = "🚀 切回 Antigravity" };
        miAntigravity.Click += (_, _) =>
        {
            var (ok, msg) = AppBridgeService.FocusOrLaunchAntigravity(_config);
            if (ok) SetState(PetState.Happy);
            ShowBubble(msg, 4.5);
        };
        menu.Items.Add(miAntigravity);

        var miGemini = new MenuItem { Header = "✨ 打开 Gemini" };
        miGemini.Click += (_, _) =>
        {
            var (ok, msg) = AppBridgeService.OpenGemini(_config);
            if (ok) SetState(PetState.Happy);
            ShowBubble(msg, 4.5);
        };
        menu.Items.Add(miGemini);

        var miAsk = new MenuItem { Header = "💬 快捷提问 (Alt + G)" };
        miAsk.Click += (_, _) => OpenAssistantPopup(openSettings: false);
        menu.Items.Add(miAsk);

        _miPomodoro = new MenuItem { Header = "🍅 开启 25 分钟番茄钟" };
        _miPomodoro.Click += (_, _) => TogglePomodoro();
        menu.Items.Add(_miPomodoro);

        menu.Items.Add(new Separator());

        _miPinPosition = new MenuItem { Header = "🔒 固定当前位置（防误拖）", IsCheckable = true, IsChecked = _config.PinPosition };
        _miPinPosition.Click += (_, _) =>
        {
            _config.PinPosition = _miPinPosition.IsChecked;
            if (_config.PinPosition && _state == PetState.Walk) SetState(PetState.Idle);
            _config.Left = Left;
            _config.Top = Top;
            _config.Save();
            _controlSync.SuppressTimestamp(_config.UpdatedAt);
            ShowBubble(_config.PinPosition ? "🔒 已固定在当前位置！" : "🔓 已解锁，可以自由拖动我啦~", 3.8);
        };
        menu.Items.Add(_miPinPosition);

        var miCorner = new MenuItem { Header = "📍 停靠到屏幕角落" };
        foreach (var (label, preset) in new[] {
            ("右下角", "bottom-right"),
            ("左下角", "bottom-left"),
            ("右上角", "top-right"),
            ("左上角", "top-left") })
        {
            var item = new MenuItem { Header = label };
            item.Click += (_, _) =>
            {
                _config.AnchorPreset = preset;
                SnapToCorner(preset);
                _config.Left = Left;
                _config.Top = Top;
                _config.Save();
                ShowBubble($"已停靠到{label}啦✦", 3.5);
            };
            miCorner.Items.Add(item);
        }
        menu.Items.Add(miCorner);

        var miActions = new MenuItem { Header = "🎭 切换动作" };
        void AddActionItem(string title, PetState st, string? line = null)
        {
            var item = new MenuItem { Header = title };
            item.Click += (_, _) =>
            {
                _idleSinceInteraction = 0;
                if (st == PetState.Walk && _config.PinPosition)
                {
                    ShowBubble("位置已固定，先解锁再散步哦~", 3.5);
                    return;
                }
                if (st == PetState.Walk)
                {
                    _walkDir = _rng.Next(2) == 0 ? -1 : 1;
                    _walkDuration = 5.0;
                }
                SetState(st);
                if (!string.IsNullOrEmpty(line)) ShowBubble(line, 4.5);
            };
            miActions.Items.Add(item);
        }
        AddActionItem("待机站立", PetState.Idle, "乖巧待命中~");
        AddActionItem("开心举手", PetState.Happy, "耶！今天也要开心呀✦");
        AddActionItem("打哈欠伸懒腰", PetState.Yawn, "好困……我先睡一会儿。");
        AddActionItem("打瞌睡", PetState.Sleep, "晚安……小睡一下下……");
        AddActionItem("桌面散步", PetState.Walk, "出去巡逻一下桌面~");
        menu.Items.Add(miActions);

        var miScale = new MenuItem { Header = "📏 快速调整大小" };
        foreach (var (label, val) in new[] { ("迷你 (60%)", 0.6), ("小号 (80%)", 0.8), ("标准 (100%)", 1.0), ("大号 (130%)", 1.3), ("超大 (160%)", 1.6) })
        {
            var item = new MenuItem { Header = label };
            item.Click += (_, _) =>
            {
                SetScaleKeepBottomCenter(val);
                _config.Left = Left;
                _config.Top = Top;
                _config.Save();
            };
            miScale.Items.Add(item);
        }
        menu.Items.Add(miScale);

        _miAutoWalk = new MenuItem { Header = "🚶 允许自动散步", IsCheckable = true, IsChecked = _config.AutoWalk };
        _miAutoWalk.Click += (_, _) =>
        {
            _config.AutoWalk = _miAutoWalk.IsChecked;
            _config.Save();
            _controlSync.SuppressTimestamp(_config.UpdatedAt);
        };
        menu.Items.Add(_miAutoWalk);

        _miTopmost = new MenuItem { Header = "📌 始终置顶", IsCheckable = true, IsChecked = _config.AlwaysOnTop };
        _miTopmost.Click += (_, _) =>
        {
            _config.AlwaysOnTop = _miTopmost.IsChecked;
            Topmost = _config.AlwaysOnTop;
            _config.Save();
            _controlSync.SuppressTimestamp(_config.UpdatedAt);
        };
        menu.Items.Add(_miTopmost);

        menu.Items.Add(new Separator());

        var miSettings = new MenuItem { Header = "⚙ 助手设置 (API Key)" };
        miSettings.Click += (_, _) => OpenAssistantPopup(openSettings: true);
        menu.Items.Add(miSettings);

        var miHide = new MenuItem { Header = "🌙 暂时隐藏桌面宠物" };
        miHide.Click += (_, _) => Close();
        menu.Items.Add(miHide);

        ContextMenu = menu;
    }

    private void SetupTrayIcon()
    {
        Icon trayIco = SystemIcons.Application;
        try
        {
            string iconSrc = Path.Combine(AppContext.BaseDirectory, "Assets", "Sprites", "idle.png");
            if (!File.Exists(iconSrc))
                iconSrc = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "assets", "sprites", "idle.png"));
            if (File.Exists(iconSrc))
            {
                using var bmp = new Bitmap(iconSrc);
                using var small = new Bitmap(bmp, new System.Drawing.Size(32, 32));
                trayIco = System.Drawing.Icon.FromHandle(small.GetHicon());
            }
        }
        catch { }

        _trayIcon = new WinForms.NotifyIcon
        {
            Icon = trayIco,
            Visible = true,
            Text = "Gemini 娘 · Antigravity 内置桌宠 (Alt+G)"
        };

        var trayMenu = new WinForms.ContextMenuStrip();
        trayMenu.Items.Add("🚀 切回 Antigravity", null, (_, _) => Dispatcher.Invoke(() =>
        {
            var (_, msg) = AppBridgeService.FocusOrLaunchAntigravity(_config);
            ShowBubble(msg, 4.5);
        }));
        trayMenu.Items.Add("💬 快捷提问 (Alt+G)", null, (_, _) => Dispatcher.Invoke(() => OpenAssistantPopup(false)));
        trayMenu.Items.Add("🔒 切换固定位置", null, (_, _) => Dispatcher.Invoke(() =>
        {
            _config.PinPosition = !_config.PinPosition;
            if (_miPinPosition != null) _miPinPosition.IsChecked = _config.PinPosition;
            _config.Save();
            ShowBubble(_config.PinPosition ? "🔒 已固定位置！" : "🔓 已解锁位置~", 3.5);
        }));
        trayMenu.Items.Add("🍅 切换 25 分钟番茄钟", null, (_, _) => Dispatcher.Invoke(TogglePomodoro));
        trayMenu.Items.Add(new WinForms.ToolStripSeparator());
        trayMenu.Items.Add("🌙 暂时隐藏", null, (_, _) => Dispatcher.Invoke(Close));

        _trayIcon.ContextMenuStrip = trayMenu;
        _trayIcon.DoubleClick += (_, _) => Dispatcher.Invoke(() => OpenAssistantPopup(false));
    }
}
