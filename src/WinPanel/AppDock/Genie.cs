using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using WinPanel.Appearance;
using WinPanel.Docking;
using static WinPanel.Docking.DockingNative;

namespace WinPanel.AppDock;

/// <summary>What windows need to know about a dock to flow into it.</summary>
/// <param name="Display">The display it is on. Everything here is in pixels of the desktop.</param>
/// <param name="IsHidden">Windows then go to the edge of the screen, below where their icon is.</param>
/// <param name="Icons">Where the icon of each window is.</param>
internal sealed record GenieDock(IntPtr Window, RECT Display, bool IsHidden, IReadOnlyDictionary<IntPtr, Rect> Icons);

/// <summary>
/// Lets windows flow into their icon in the dock when they are minimized, and back out of it. It works on a thread of its own, so that
/// nothing else can make it stutter.
/// <para>Windows always plays its own animation when someone minimizes a window, but it first asks where the window goes. The answer is
/// a spot behind the picture that flows, so nobody sees it. Only the panel can restore a window this way. When something else does,
/// such as Windows' own Alt+Tab, Windows plays its own animation, out of the icon.</para>
/// </summary>
internal sealed class Genie : IDisposable
{
    private const double In = 0.42, Out = 0.34; // in seconds, at normal speed
    private const int Most = 3; // at the same time

    private readonly ConcurrentDictionary<string, GenieDock> _docks = [];
    private volatile Worker? _worker;
    private double _speed = 1;

    public bool IsRunning
    {
        set
        {
            if (value == _worker is not null) return;
            if (value) _worker = new Worker(_docks) { Speed = _speed };
            else
            {
                _worker!.Stop();
                _worker = null;
            }
        }
    }

    /// <summary>How fast windows flow: 1 is normal and 2 is twice as fast. Windows that are on their way follow it too.</summary>
    public double Speed
    {
        set
        {
            _speed = Math.Clamp(value, 0.25, 2);
            if (_worker is { } worker) worker.Speed = _speed;
        }
    }

    public void SetDock(string monitor, GenieDock? dock)
    {
        if (dock is null) _docks.TryRemove(monitor, out _);
        else _docks[monitor] = dock;
        _worker?.LookAtWindows();
    }

    /// <summary>Brings a window to the front. It flows out of the dock if it is minimized.</summary>
    public void Activate(IntPtr window)
    {
        if (_worker is { } worker && Motion.IsOn && SystemParameters.MinimizeAnimation && AppWindows.IsMinimized(window)) worker.Restore(window);
        else AppWindows.Activate(window);
    }

    public void Dispose() => IsRunning = false;

    /// <summary>A window on its way.</summary>
    private sealed class Flight(IntPtr window, RECT frame, GenieStage stage)
    {
        public IntPtr Window { get; } = window;
        public RECT Frame { get; } = frame;
        public GenieStage Stage { get; } = stage;

        /// <summary>Takes the place of the window until the flow is ready.</summary>
        public WindowPreview? Preview { get; set; }
        public GenieFlow? Flow { get; set; }
        public double Progress { get; set; }
        public int Frames { get; set; }
        public bool IsRestoring { get; set; }

        /// <summary>The window was asked to come back.</summary>
        public bool HasActivated { get; set; }
        public double Waited { get; set; }
    }

    private sealed class Worker
    {
        private readonly ConcurrentDictionary<string, GenieDock> _docks;
        private readonly Dispatcher _dispatcher;
        private readonly EventCallback _callback; // kept here, because Windows only has a pointer to it

        // Only its own thread uses these.
        private readonly Dictionary<IntPtr, RECT> _frames = []; // where windows were before they were minimized
        private readonly Dictionary<RECT, GenieStage> _stages = [];
        private readonly List<Flight> _flights = [];
        private readonly List<IntPtr> _hooks = [];
        private HwndSource? _listener;
        private WindowPicture? _picture;
        private uint _shellMessage, _taskbarCreated, _followed;
        private IntPtr _moves;
        private TimeSpan _lastFrame;
        private bool _isSupported;
        private double _speed = 1; // the only one that another thread sets

        public double Speed { set => Volatile.Write(ref _speed, value); }

        public Worker(ConcurrentDictionary<string, GenieDock> docks)
        {
            _docks = docks;
            _callback = OnEvent;
            using var isReady = new ManualResetEventSlim();
            Dispatcher? dispatcher = null;
            var thread = new Thread(() =>
            {
                dispatcher = Dispatcher.CurrentDispatcher;
                Start();
                isReady.Set();
                Dispatcher.Run();
            }) { IsBackground = true, Name = "Genie" };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            isReady.Wait();
            _dispatcher = dispatcher!;
        }

        private void Start()
        {
            _isSupported = GenieFlow.IsSupported;
            if (!_isSupported) return;
            _picture = new WindowPicture();
            _listener = new HwndSource(new HwndSourceParameters("WinPanel genie listener") { WindowStyle = 0, Width = 0, Height = 0 });
            _listener.AddHook(OnMessage);
            _shellMessage = (uint)RegisterWindowMessage("SHELLHOOK");
            _taskbarCreated = (uint)RegisterWindowMessage("TaskbarCreated");
            RegisterShellHookWindow(_listener.Handle);
            const uint foreground = 0x3, moved = 0xB, restored = 0x17;
            foreach (uint kind in new[] { foreground, moved, restored }) _hooks.Add(SetWinEventHook(kind, kind, IntPtr.Zero, _callback, 0, 0, 0));
            FollowMoves(GetForegroundWindow());
            CreateStages();
        }

        /// <summary>Ends everything, and waits for that. Windows on their way out of the dock appear right away.</summary>
        public void Stop()
        {
            _dispatcher.Invoke(() =>
            {
                foreach (var flight in _flights.ToList()) End(flight);
                foreach (IntPtr hook in _hooks.Append(_moves)) UnhookWinEvent(hook);
                if (_listener is not null) DeregisterShellHookWindow(_listener.Handle);
                _listener?.Dispose();
                _picture?.Dispose();
                foreach (var stage in _stages.Values) stage.Dispose();
            });
            _dispatcher.InvokeShutdown();
        }

        /// <summary>Remembers where the windows in the dock are.</summary>
        public void LookAtWindows() => _dispatcher.BeginInvoke(() =>
        {
            foreach (IntPtr gone in _frames.Keys.Where(window => !IsWindow(window)).ToList()) _frames.Remove(gone);
            foreach (IntPtr window in _docks.Values.SelectMany(dock => dock.Icons.Keys).Distinct()) Remember(window);
            CreateStages();
        });

        public void Restore(IntPtr window) => _dispatcher.BeginInvoke(DispatcherPriority.Send, () =>
        {
            if (!TryRestore(window)) AppWindows.Activate(window);
        });

        // ---- Where windows are and where they go

        private void OnEvent(IntPtr hook, uint kind, IntPtr window, int part, int child, uint thread, uint time)
        {
            const uint foreground = 0x3, rootWindow = 2;
            if (part != 0 || child != 0 || window == IntPtr.Zero || GetAncestor(window, rootWindow) != window) return;
            if (kind == foreground) FollowMoves(window);
            Remember(window);
        }

        // Windows reports every move of every window, so only listen to the app in front.
        private void FollowMoves(IntPtr window)
        {
            const uint moved = 0x800B;
            GetWindowThreadProcessId(window, out uint process);
            if (process == _followed || process == 0) return;
            if (_moves != IntPtr.Zero) UnhookWinEvent(_moves);
            _followed = process;
            _moves = SetWinEventHook(moved, moved, IntPtr.Zero, _callback, process, 0, 0);
        }

        // Windows no longer tells once the window is minimized.
        private void Remember(IntPtr window)
        {
            const int frameBounds = 9;
            if (!IsWindowVisible(window) || AppWindows.IsMinimized(window)) return;
            if (DwmGetWindowAttribute(window, frameBounds, out RECT frame, Marshal.SizeOf<RECT>()) == 0 && !AppWindows.IsMinimized(window))
                _frames[window] = frame;
        }

        /// <summary>Where a window goes, and the display where that happens. Null if it isn't in the dock.</summary>
        private (Rect Goal, RECT Display, IntPtr Dock)? FindGoal(IntPtr window, RECT frame)
        {
            var docks = _docks.Values.Where(dock => dock.Icons.ContainsKey(window)).ToList();
            if (docks.Count == 0) return null;
            int x = (frame.Left + frame.Right) / 2, y = (frame.Top + frame.Bottom) / 2;
            if (docks.Find(dock => Contains(dock.Display)) is { } here)
            {
                var icon = here.Icons[window];
                return (here.IsHidden ? new Rect(icon.X, here.Display.Bottom, icon.Width, 0) : icon, here.Display, here.Window);
            }
            // The dock is on another display, so the window leaves through the edge of its own.
            if (Monitors.List().FirstOrDefault(monitor => Contains(monitor.Area)) is not { } other) return null;
            double width = docks[0].Icons[window].Width;
            return (new Rect((other.Area.Left + other.Area.Right - width) / 2, other.Area.Bottom, width, 0), other.Area, docks[0].Window);

            bool Contains(RECT area) => x >= area.Left && x < area.Right && y >= area.Top && y < area.Bottom;
        }

        // In advance, because the first one takes a moment.
        private void CreateStages()
        {
            if (!_isSupported) return;
            var displays = Monitors.List().Select(monitor => monitor.Area).ToHashSet();
            foreach (var area in _stages.Keys.Where(area => !displays.Contains(area) && !_flights.Any(flight => flight.Stage == _stages[area])).ToList())
            {
                _stages[area].Dispose();
                _stages.Remove(area);
            }
            foreach (var area in displays.Except(_stages.Keys).ToList()) _stages.Add(area, new GenieStage(area));
        }

        // ---- Starting

        private IntPtr OnMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            // Explorer answers too. The one who answers last decides, so this has to come after it.
            if ((uint)message == _taskbarCreated) RegisterShellHookWindow(hwnd);
            const int whereDoesItGo = 5;
            if ((uint)message != _shellMessage || wParam.ToInt32() != whereDoesItGo || lParam == IntPtr.Zero || !InSendMessage()) return IntPtr.Zero;
            // Windows waits for the answer. The window comes first, and then room for the answer: left, top, right and bottom, each in 16 bits.
            IntPtr window = Marshal.ReadIntPtr(lParam);
            if (!_frames.TryGetValue(window, out var frame) || FindGoal(window, frame) is not var (goal, display, dock)) return IntPtr.Zero;

            if (AppWindows.IsMinimized(window) && Motion.IsOn && Minimize(window, frame, goal, display, dock))
            {
                // Windows shrinks the window towards this spot, and the flow covers it until then.
                double width = frame.Right - frame.Left, middle = goal.X + goal.Width / 2;
                goal = new Rect(Math.Clamp(middle, frame.Left + width * 0.1, frame.Right - width * 0.1), frame.Top + (frame.Bottom - frame.Top) * 0.08, 1, 1);
            }
            short[] answer = [(short)goal.Left, (short)goal.Top, (short)goal.Right, (short)Math.Max(goal.Bottom, goal.Top + 1)];
            Marshal.Copy(answer, 0, lParam + IntPtr.Size, answer.Length);
            handled = true;
            return 1;
        }

        private bool Minimize(IntPtr window, RECT frame, Rect goal, RECT display, IntPtr dock)
        {
            if (_flights.Find(flight => flight.Window == window) is { } old) End(old);
            if (_flights.Count >= Most || !_stages.TryGetValue(display, out var stage)) return false;
            var flight = new Flight(window, frame, stage);
            _flights.Add(flight);
            stage.Open(dock);
            // The app waits for this message, and previews of its window have to wait for the app.
            _dispatcher.BeginInvoke(DispatcherPriority.Send, () =>
            {
                if (_flights.Contains(flight) && !Show(flight, goal, display, dock)) End(flight);
            });
            return true;
        }

        private bool Show(Flight flight, Rect goal, RECT display, IntPtr dock)
        {
            // Apps that go to the tray hide their window.
            if (!IsWindowVisible(flight.Window) || WindowPreview.Create(flight.Stage.Handle, flight.Window) is not { } preview) return false;
            flight.Preview = preview;
            preview.Show(flight.Stage.ToStage(flight.Frame));
            flight.Stage.Raise(dock); // minimizing changed the order of the windows
            return Prepare(flight, goal, display);
        }

        private bool TryRestore(IntPtr window)
        {
            if (_flights.Find(flight => flight.Window == window) is { } current)
            {
                if (!current.IsRestoring && !SetTransitions(window, false)) return false;
                current.IsRestoring = true; // turns around
                return true;
            }
            if (_flights.Count >= Most || !_frames.TryGetValue(window, out var frame) || FindGoal(window, frame) is not var (goal, display, dock)
                || !_stages.TryGetValue(display, out var stage)) return false;
            // Also fails for apps that run as administrator, which the panel can't restore.
            if (!SetTransitions(window, false)) return false;
            var flight = new Flight(window, frame, stage) { IsRestoring = true, Progress = 1 };
            _flights.Add(flight);
            stage.Open(dock);
            if (!Prepare(flight, goal, display)) End(flight); // which brings the window back without the flow
            return true;
        }

        private bool Prepare(Flight flight, Rect goal, RECT display)
        {
            if (_picture!.Take(flight.Window) is not { } picture) return false;
            var frame = flight.Frame;
            double scale = flight.Stage.Scale;
            // Windows doesn't round windows that touch the edges of the screen.
            bool isSquare = frame.Left <= display.Left || frame.Right >= display.Right;
            flight.Flow = new GenieFlow(picture, new Rect(frame.Left, frame.Top, frame.Right - frame.Left, frame.Bottom - frame.Top), goal,
                isSquare ? 0 : 8 * scale, scale) { Progress = flight.Progress };
            flight.Stage.Add(flight.Flow);
            if (_flights.Count(other => other.Flow is not null) == 1)
            {
                _lastFrame = TimeSpan.Zero;
                CompositionTarget.Rendering += OnFrame;
            }
            return true;
        }

        // ---- Moving

        private void OnFrame(object? sender, EventArgs e)
        {
            var now = ((RenderingEventArgs)e).RenderingTime;
            if (now == _lastFrame) return; // WPF can raise it twice for a frame
            double seconds = _lastFrame == TimeSpan.Zero ? 0 : Math.Min((now - _lastFrame).TotalSeconds, 1 / 30.0);
            _lastFrame = now;
            foreach (var flight in _flights.Where(flight => flight.Flow is not null).ToList())
                if (!Step(flight, seconds)) End(flight);
        }

        /// <returns>False when it is done.</returns>
        private bool Step(Flight flight, double seconds)
        {
            const int framesToAppear = 3;
            const double longestWait = 0.6, settle = 0.08;
            if (!IsWindow(flight.Window)) return false;
            if (++flight.Frames < framesToAppear) return true;
            flight.Preview?.Dispose(); // the flow is in its place now
            flight.Preview = null;

            bool isMinimized = AppWindows.IsMinimized(flight.Window);
            double step = seconds * Volatile.Read(ref _speed);
            if (!flight.IsRestoring)
            {
                flight.Progress += step / In;
                flight.Flow!.Progress = Math.Min(flight.Progress, 1);
                return isMinimized && flight.Progress < 1;
            }
            if (flight.Progress > 0)
            {
                flight.Progress = Math.Max(flight.Progress - step / Out, 0);
                flight.Flow!.Progress = flight.Progress;
                if (flight.Progress > 0) return isMinimized; // something else can restore it too
            }
            // Not only after the flow: a window can turn around before it moved at all.
            if (!flight.HasActivated)
            {
                flight.HasActivated = true;
                AppWindows.Activate(flight.Window);
                return true;
            }
            // Apps need a moment to draw their window again.
            flight.Waited += seconds;
            if (isMinimized) return flight.Waited < longestWait;
            if (flight.Waited < longestWait) flight.Waited = longestWait;
            return flight.Waited < longestWait + settle;
        }

        private void End(Flight flight)
        {
            _flights.Remove(flight);
            // Whatever ended it, a window that someone wants back must not stay in the dock.
            if (flight is { IsRestoring: true, HasActivated: false } && AppWindows.IsMinimized(flight.Window)) AppWindows.Activate(flight.Window);
            flight.Stage.Close();
            flight.Preview?.Dispose();
            if (flight.Flow is not null)
            {
                flight.Stage.Remove(flight.Flow);
                if (_flights.All(other => other.Flow is null)) CompositionTarget.Rendering -= OnFrame;
            }
            if (flight.IsRestoring) SetTransitions(flight.Window, true);
        }

        private static bool SetTransitions(IntPtr window, bool isOn)
        {
            const int transitionsDisabled = 3;
            int value = isOn ? 0 : 1;
            return DwmSetWindowAttribute(window, transitionsDisabled, ref value, sizeof(int)) == 0;
        }
    }

    private delegate void EventCallback(IntPtr hook, uint kind, IntPtr window, int part, int child, uint thread, uint time);

    [DllImport("user32.dll")]
    private static extern IntPtr SetWinEventHook(uint first, uint last, IntPtr module, EventCallback callback, uint process, uint thread, uint flags);
    [DllImport("user32.dll")] private static extern bool UnhookWinEvent(IntPtr hook);
    [DllImport("user32.dll")] private static extern bool RegisterShellHookWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern bool DeregisterShellHookWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr window, uint kind);
    [DllImport("user32.dll")] private static extern bool InSendMessage();
    [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out RECT value, int size);
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
}
