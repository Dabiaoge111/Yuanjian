using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace Yuanjian
{
    // All native shell integration lives here. Windows receives no journal content.
    public sealed partial class Desktop : IDisposable
    {
        private readonly Window window;
        private readonly Action<bool> sessionLock;
        private readonly IntPtr handle;
        private readonly HwndSource source;
        private readonly Forms.NotifyIcon icon;
        private readonly Forms.ContextMenuStrip menu;
        private readonly Icon image;
        private readonly bool registeredSession;
        private IntPtr previous;
        private int hotkey, fullKey;
        private uint fullModifiers, fullVk;
        private readonly Action openFull;
        private uint modifiers, vk;
        private bool locked, closed, hasBalloon;
        private bool activating, mini, restoreMaximized;
        // Design sizes are client DIPs. window.txt stays in outer pixels for compatibility.
        private const double MiniWidth=480, MiniHeight=242, MiniMinWidth=400;
        private double normalWidth, normalHeight, miniHeight=MiniHeight;
        private readonly double fullWidth, fullHeight;
        private bool pendingPlacement=true;
        private readonly double normalMinWidth, normalMinHeight;
        private readonly ResizeMode normalResize;
        public int ActivationId { get; private set; }
        // Reports DWM request status only. Individual Windows surfaces require visual verification.
        private uint requestedAt;
        public bool Activating
        {
            get
            {
                if (!activating || requestedAt != LastInput()) return false;
                var foreground = GetForegroundWindow();
                return foreground == previous || foreground == IntPtr.Zero || foreground == handle;
            }
        }
        private static EventWaitHandle activation;
        private static MemoryMappedFile owner;
        private static RegisteredWaitHandle listener;
        private string placement;
        private string preferredScreen;
        private Placement preferred;
        private uint preferredDpi;
        private const int WM_HOTKEY = 0x312, WM_WTSSESSION_CHANGE = 0x2B1;
        private const int SESSION_LOCK = 7, SESSION_UNLOCK = 8;

        public static bool FirstInstance(Action activate,bool silent=false)
        {
            bool first;
            Guid test;
            string suffix = Guid.TryParseExact(Environment.GetEnvironmentVariable("YUANJIAN_TEST_ID"), "N", out test)
                ? test.ToString("N") : "";
            string name = @"Local\Yuanjian.P03.Show." + suffix;
            var signal = new EventWaitHandle(false, EventResetMode.AutoReset, name, out first);
            if (!first)
            {
                if(silent) { signal.Dispose(); return false; }
                string running="版本暂不可读";
                using(signal)
                {
                    // The event precedes the PID map by a few instructions on cold startup.
                    for(int attempt=0;attempt<20;attempt++)
                    {
                        try {
                            using(var pid=MemoryMappedFile.OpenExisting(name+".pid",MemoryMappedFileRights.Read))
                            using(var view=pid.CreateViewAccessor(0,4,MemoryMappedFileAccess.Read))
                            using(var other=Process.GetProcessById(view.ReadInt32(0)))
                            using(var current=Process.GetCurrentProcess()) {
                                if(other.SessionId!=current.SessionId || other.ProcessName!=current.ProcessName)break;
                                running=other.MainModule.FileVersionInfo.FileVersion;
                                if(running!=current.MainModule.FileVersionInfo.FileVersion)break;
                                AllowSetForegroundWindow(other.Id);
                                signal.Set();
                                return false;
                            }
                        } catch(IOException) { }
                          catch(ArgumentException) { }
                          catch(InvalidOperationException) { }
                          catch(System.ComponentModel.Win32Exception) { break; }
                          catch(UnauthorizedAccessException) { break; }
                        Thread.Sleep(25);
                    }
                }
                MessageBox.Show("已有原笺正在运行（"+running+"）。\n请先确认草稿已保存，从任务栏托盘选择「退出原笺」，再重新打开 P0.4.8。\n本次未切换或关闭已有窗口。",
                    "原笺 P0.4.8 · Indigo",MessageBoxButton.OK,MessageBoxImage.Information);
                return false;
            }
            owner = MemoryMappedFile.CreateOrOpen(name + ".pid", 4);
            using (var view = owner.CreateViewAccessor()) view.Write(0, Process.GetCurrentProcess().Id);
            activation = signal;
            var ui = Dispatcher.CurrentDispatcher;
            listener = ThreadPool.RegisterWaitForSingleObject(signal,
                delegate { if (!ui.HasShutdownStarted) ui.BeginInvoke(activate); }, null, Timeout.Infinite, false);
            return true;
        }

        public Desktop(Window shell, Action capture, Action library, Action quit, Action<bool> sessionLock, string folder = null, Action full = null)
        {
            window = shell;
            this.sessionLock = sessionLock;
            this.capture = capture;
            fullWidth=shell.Width;
            fullHeight=shell.Height;
            normalMinWidth=shell.MinWidth;
            normalMinHeight=shell.MinHeight;
            normalResize=shell.ResizeMode;
            handle = new WindowInteropHelper(shell).EnsureHandle();
            // Windows 11 blends the native caption with the paper. Older builds keep the system caption.
            if(!SystemParameters.HighContrast) {
                DwmOption(handle,35,0x00FFFFFF);
                DwmOption(handle,34,0x00D4CBC8); // DWMWA_BORDER_COLOR, COLORREF #C8CBD4
            }
            DwmOption(handle,33,2); // DWMWCP_ROUND, managed by DWM on maximize/snap
            if (!String.IsNullOrEmpty(folder)) {
                placement=Path.Combine(folder,"window.txt");
                ReadPlacement();
            }
            source = HwndSource.FromHwnd(handle);
            source.AddHook(Messages);
            registeredSession = WTSRegisterSessionNotification(handle, 0);
            if (!registeredSession) Microsoft.Win32.SystemEvents.SessionSwitch += SessionSwitch;
            // Leave normal taskbar and switcher thumbnails to Windows. Lock handling is independent.

            image = Icon.ExtractAssociatedIcon(Process.GetCurrentProcess().MainModule.FileName);
            openFull=full ?? capture;
            menu = new TrayMenu(openFull,capture,library,quit);
            icon = new Forms.NotifyIcon {
                Icon = image ?? SystemIcons.Application, Text = "原笺 · 单击随手记，右键更多",
                ContextMenuStrip = menu, Visible = true
            };
            icon.MouseClick += delegate(object sender, Forms.MouseEventArgs args)
            {
                if (args.Button == Forms.MouseButtons.Left) openFull();
            };
        }
        private readonly Action capture;

        private static bool DwmOption(IntPtr target,int attribute,int value)
        {
            int result=DwmSetWindowAttribute(target,attribute,ref value,sizeof(int));
            Diagnostics.Trace("DWM_"+attribute+"_"+result);
            return result==0;
        }

        private void SessionSwitch(object sender, Microsoft.Win32.SessionSwitchEventArgs e)
        {
            if (e.Reason == Microsoft.Win32.SessionSwitchReason.SessionLock ||
                e.Reason == Microsoft.Win32.SessionSwitchReason.SessionUnlock)
                window.Dispatcher.BeginInvoke(new Action(delegate {
                    SetLocked(e.Reason == Microsoft.Win32.SessionSwitchReason.SessionLock);
                }));
        }

        private void SetLocked(bool value)
        {
            if (closed || value == locked) return;
            locked = value;
            ActivationId++;
            activating=false;
            Diagnostics.Trace(value?"SESSION_LOCK":"SESSION_UNLOCK");
            if(locked) { ClearSaved(); ClearNotification(); }
            if (locked && window.IsVisible) window.Hide();
            sessionLock(locked);
        }

        private IntPtr Messages(IntPtr hwnd, int message, IntPtr w, IntPtr l, ref bool handled)
        {
            // Isolated desktop check uses the same live NotifyIcon menu, with no Explorer clicks.
            if(message==0x8000+843 && Diagnostics.TestId!=null && menu!=null && !locked &&
                Environment.GetEnvironmentVariable("YUANJIAN_MENU_PROBE")==Diagnostics.TestId) {
                menu.Show(Forms.Cursor.Position);menu.Items["exit"].Select();handled=true;return IntPtr.Zero;
            }
            if (message == WM_HOTKEY && w != IntPtr.Zero && (w.ToInt32() == hotkey || w.ToInt32() == fullKey))
            {
                handled = true;
                Diagnostics.Trace("GLOBAL_REQUEST");
                // Use the foreground permission from the actual hotkey message, before unrelated input arrives.
                if (!locked && window.IsEnabled) (w.ToInt32()==fullKey ? openFull : capture)();
                else Diagnostics.Trace(locked?"BLOCK_LOCK":"BLOCK_MODAL");
            }
            else if(message==0x0006) { // WM_ACTIVATE, lParam is the other top-level window
                bool inactive=(w.ToInt64()&0xffff)==0;
                Diagnostics.Trace(inactive?"INACTIVE":"ACTIVE");
            }
            else if (message == 0x0232) RememberPlacement(); // WM_EXITSIZEMOVE, user drag/resize only
            else if (message == WM_WTSSESSION_CHANGE)
            {
                if (w.ToInt32() == SESSION_LOCK) SetLocked(true);
                if (w.ToInt32() == SESSION_UNLOCK) SetLocked(false);
            }
            return IntPtr.Zero;
        }

        public bool Register(string gesture)
        {
            return Bind(gesture,6791,ref hotkey,ref modifiers,ref vk);
        }
        public bool RegisterFull(string gesture)
        {
            return Bind(gesture,6793,ref fullKey,ref fullModifiers,ref fullVk);
        }
        private bool Bind(string gesture,int first,ref int hotkey,ref uint modifiers,ref uint vk)
        {
            if (closed) return false;
            if (String.IsNullOrWhiteSpace(gesture))
            {
                if (hotkey != 0) UnregisterHotKey(handle, hotkey);
                hotkey = 0;
                return true;
            }
            string[] parts = gesture.ToUpperInvariant().Replace(" ", "").Split('+');
            if (parts.Length < 2) return false;
            uint mod = 0x4000; // MOD_NOREPEAT
            for (int i = 0; i < parts.Length - 1; ++i)
            {
                switch (parts[i])
                {
                    case "CTRL": case "CONTROL": mod |= 2; break;
                    case "SHIFT": mod |= 4; break;
                    case "WIN": mod |= 8; break;
                    case "ALT": mod |= 1; break;
                    default: return false;
                }
            }
            string last = parts[parts.Length - 1];
            int fn;
            uint code;
            if (last.Length == 1 && ((last[0] >= 'A' && last[0] <= 'Z') ||
                                     (last[0] >= '0' && last[0] <= '9'))) code = last[0];
            else if (last.StartsWith("F") && Int32.TryParse(last.Substring(1), out fn) && fn >= 1 && fn <= 24)
                code = (uint)(111 + fn);
            else return false;
            if (hotkey != 0 && modifiers == mod && vk == code) return true;
            int candidate = hotkey == first ? first+1 : first;
            if (!RegisterHotKey(handle, candidate, mod, code)) return false;
            if (hotkey != 0) UnregisterHotKey(handle, hotkey);
            hotkey = candidate;
            vk = code;
            modifiers = mod;
            return true;
        }

        private struct Placement { public int X,Y,Width,Height; }

        public void ChangeFolder(string folder)
        {
            RegisterFull(null);
            if(hotkey!=0)UnregisterHotKey(handle,hotkey);
            hotkey=0;
            modifiers=vk=0;
            ClearSaved();
            ClearNotification();
            previous=IntPtr.Zero;
            ActivationId++;
            activating=false;
            placement=Path.Combine(folder,"window.txt");
            preferredScreen=null;
            preferredDpi=0;
            preferred=new Placement();
            pendingPlacement=true;
            ReadPlacement();
        }

        private void ReadPlacement()
        {
            try {
                if (!File.Exists(placement)) return;
                var parts = File.ReadAllLines(placement);
                if (parts.Length!=6 || !UInt32.TryParse(parts[1],out preferredDpi)
                    || preferredDpi<48 || preferredDpi>960
                    || !Int32.TryParse(parts[2],out preferred.X) || !Int32.TryParse(parts[3],out preferred.Y)
                    || !Int32.TryParse(parts[4],out preferred.Width) || !Int32.TryParse(parts[5],out preferred.Height)
                    || preferred.Width<160 || preferred.Height<120 || preferred.Width>32768 || preferred.Height>32768) return;
                preferredScreen=parts[0];
            } catch (IOException) {} catch (UnauthorizedAccessException) {}
        }

        private void RememberPlacement()
        {
            Bounds r;
            if(mini || window.WindowState!=WindowState.Normal || !GetWindowRect(handle,out r)) return;
            var display=Forms.Screen.FromHandle(handle);
            preferredScreen=display.DeviceName;
            preferredDpi=GetDpiForWindow(handle);
            preferred=new Placement { X=r.left-display.WorkingArea.Left, Y=r.top-display.WorkingArea.Top,
                Width=r.right-r.left, Height=r.bottom-r.top };
            if(placement==null) return;
            try {
                File.WriteAllLines(placement,new[]{preferredScreen,preferredDpi.ToString(),preferred.X.ToString(),
                    preferred.Y.ToString(),preferred.Width.ToString(),preferred.Height.ToString()});
            } catch (IOException) {} catch (UnauthorizedAccessException) {}
        }

        public void SetMini(bool value)
        {
            if(mini==value || locked || closed) return;
            if(value) {
                restoreMaximized=window.WindowState==WindowState.Maximized;
                if(window.WindowState!=WindowState.Normal) window.WindowState=WindowState.Normal;
                normalWidth=window.Width;
                normalHeight=window.Height;
                mini=true;
                miniHeight=MiniHeight;
                window.MinWidth=MiniMinWidth;
                window.MinHeight=MiniHeight;
                window.ResizeMode=ResizeMode.CanMinimize;
                window.Width=MiniWidth;
                window.Height=miniHeight;
            } else {
                mini=false;
                window.ResizeMode=normalResize;
                window.MinWidth=normalMinWidth;
                window.MinHeight=normalMinHeight;
                window.Width=normalWidth;
                window.Height=normalHeight;
            }
            if(window.IsVisible) Position(Forms.Screen.FromHandle(handle),false);
            if(!mini && restoreMaximized) window.WindowState=WindowState.Maximized;
        }

        public void ResizeMini(double height)
        {
            if(!mini || closed || locked || !window.IsVisible || double.IsNaN(height) || double.IsInfinity(height)) return;
            miniHeight=Math.Max(MiniHeight,Math.Min(32768,height));
            Position(Forms.Screen.FromHandle(handle),true);
        }

        private void Position(Forms.Screen target,bool keepOrigin)
        {
            if(window.WindowState!=WindowState.Normal) return;
            var area=target.WorkingArea;
            // The first move can change the effective DPI. Recompute only if it actually changed.
            for (int i=0;i<2;i++) {
                Bounds r,client;
                if(!GetWindowRect(handle,out r) || !GetClientRect(handle,out client)) return;
                uint dpi=GetDpiForWindow(handle);
                if(dpi==0) return;
                double pixels=dpi/96d;
                // Measure the actual non-client area after ResizeMode changes. It differs
                // between the fixed mini window and the resizable full window, even at one DPI.
                int frameWidth=r.right-r.left-client.right, frameHeight=r.bottom-r.top-client.bottom;
                int minWidth=(int)Math.Round((mini?MiniMinWidth:normalMinWidth)*pixels)+frameWidth;
                int minHeight=(int)Math.Round((mini?MiniHeight:normalMinHeight)*pixels)+frameHeight;
                window.MinWidth=Math.Min(area.Width,minWidth)/pixels;
                window.MinHeight=Math.Min(area.Height,minHeight)/pixels;
                double scale=preferredDpi==0 ? 1 : (double)dpi/preferredDpi;
                int width=(int)Math.Round((mini?MiniWidth:fullWidth)*pixels)+frameWidth;
                int height=(int)Math.Round((mini?miniHeight:fullHeight)*pixels)+frameHeight;
                if(mini && keepOrigin) width=r.right-r.left;
                if(!mini && preferredScreen!=null) {
                    width=(int)Math.Round(preferred.Width*scale);
                    height=(int)Math.Round(preferred.Height*scale);
                }
                width=Math.Min(area.Width,Math.Max(minWidth,width));
                height=Math.Min(area.Height,Math.Max(minHeight,height));
                pendingPlacement=false;
                bool usePreferred=!mini && preferredScreen==target.DeviceName;
                int x=keepOrigin ? r.left-area.Left : usePreferred ? (int)(preferred.X*scale) : (area.Width-width)/2;
                int y=keepOrigin ? r.top-area.Top : usePreferred ? (int)(preferred.Y*scale) : (area.Height-height)/2;
                int left=area.Left+Math.Max(0,Math.Min(x,area.Width-width));
                int top=area.Top+Math.Max(0,Math.Min(y,area.Height-height));
                if(left==r.left && top==r.top && width==r.right-r.left && height==r.bottom-r.top) break;
                SetWindowPos(handle,IntPtr.Zero,left,top,width,height,0x14);
                if(GetDpiForWindow(handle)==dpi) break;
            }
        }

        public void Reveal()
        {
            if (closed || locked || !window.IsEnabled) return;
            ClearSaved();
            int current=++ActivationId;
            activating=false;
            IntPtr active = GetForegroundWindow();
            if (active != handle)
            {
                previous = active;
                requestedAt = LastInput();
                activating=true;
            }
            Diagnostics.Trace("REVEAL_BEGIN");
            if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
            if (!window.IsVisible) window.Show();
            Diagnostics.Trace(window.IsVisible?"VISIBLE":"NOT_VISIBLE");
            if(GetForegroundWindow()!=handle) SetForegroundWindow(handle);
            if(!window.IsActive) window.Activate();
            if(active!=handle || pendingPlacement) Position(Forms.Screen.FromPoint(Forms.Cursor.Position),false);
            // Activation across input queues is asynchronous. Settle once when WPF has
            // processed focus messages. A new command or any subsequent input cancels it.
            window.Dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(delegate {
                if(current!=ActivationId || closed || locked) return;
                bool pending=Activating;
                activating=false;
                if(pending && window.IsVisible && window.IsEnabled && GetForegroundWindow()!=handle)
                    Diagnostics.Trace(window.Activate()?"ACTIVATION_SETTLED":"ACTIVATION_DENIED");
                Diagnostics.Trace(GetForegroundWindow()==handle?"FOREGROUND":"NOT_FOREGROUND");
            }));
        }

        private static uint LastInput()
        {
            var data = new LastInputInfo { size = 8 };
            return GetLastInputInfo(ref data) ? data.time : 0;
        }

        public void Hide()
        {
            ActivationId++;
            activating=false;
            bool restore = GetForegroundWindow() == handle;
            window.Hide();
            Diagnostics.Trace("HIDDEN");
            if (restore && previous != IntPtr.Zero && IsWindow(previous) && !locked)
                Diagnostics.Trace(SetForegroundWindow(previous)?"RETURN_ACCEPTED":"RETURN_DENIED");
            previous = IntPtr.Zero;
            miniHeight=MiniHeight;
        }

        public void Notify(string text)
        {
            if (!closed && !locked && text == "有一封给自己的信")
            {
                hasBalloon = true;
                icon.ShowBalloonTip(4000, "原笺", text, Forms.ToolTipIcon.None);
            }
        }

        public void ClearNotification()
        {
            if (!closed && hasBalloon)
            {
                hasBalloon = false;
                icon.Visible = false;
                icon.Visible = true;
            }
        }

        public void Dispose()
        {
            if (closed) return;
            ClearSaved();
            if(savedToast!=null) {savedToast.Close();savedToast=null;}
            closed = true;
            activating=false;
            if (hotkey != 0) UnregisterHotKey(handle, hotkey);
            if (fullKey != 0) UnregisterHotKey(handle, fullKey);
            if (registeredSession) WTSUnRegisterSessionNotification(handle);
            else Microsoft.Win32.SystemEvents.SessionSwitch -= SessionSwitch;
            if (!source.IsDisposed) source.RemoveHook(Messages);
            icon.Visible = false;
            icon.Dispose();
            menu.Dispose();
            if (image != null) image.Dispose();
            if (listener != null) listener.Unregister(null);
            if (owner != null) owner.Dispose();
            if (activation != null) activation.Dispose();
            owner = null;
            listener = null;
            activation = null;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Bounds { public int left, top, right, bottom; }
        [StructLayout(LayoutKind.Sequential)]
        private struct LastInputInfo { public uint size, time; }

        [DllImport("user32.dll")] private static extern bool GetLastInputInfo(ref LastInputInfo data);
        [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr handle);
        [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint modifiers, uint key);
        [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool AllowSetForegroundWindow(int pid);
        [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out Bounds bounds);
        [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr hwnd, out Bounds bounds);
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int width, int height, uint flags);
        [DllImport("wtsapi32.dll")] private static extern bool WTSRegisterSessionNotification(IntPtr hwnd, int flags);
        [DllImport("wtsapi32.dll")] private static extern bool WTSUnRegisterSessionNotification(IntPtr hwnd);
        [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
    }
}
