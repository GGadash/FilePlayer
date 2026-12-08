using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;
using System.Windows.Threading;
using MFSP.Core;

namespace MFSP.App;

// Native Office remains a separate window. Never reparent an Office window into WPF.
public sealed class PowerPointSession : INativeDocumentSession
{
    private static dynamic? application;
    private static bool ownsApplication;
    private dynamic? presentation, show, view;
    private IntPtr hook;
    private HookProc? hookProc;
    private readonly System.Collections.Generic.HashSet<int> pressed = new();
    public static bool IsInstalled => Type.GetTypeFromProgID("PowerPoint.Application") != null;
    public static string MissingMessage => "Microsoft PowerPoint is needed to present this file.\n\nInstall desktop PowerPoint, or open the presentation in PowerPoint on another computer and save/export it as a PDF. Add that PDF to FilePlayer.\n\nFilePlayer does not convert presentations. PDF playback does not preserve animations or video.";
    public object Frame => this;
    public int PageIndex { get; private set; }
    public int PageCount { get; private set; }
    public IntPtr WindowHandle { get; private set; }
    public bool IsClosed => WindowHandle != IntPtr.Zero && !IsWindow(WindowHandle);
    public static PowerPointSession Open(string path, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!IsInstalled) throw new InvalidOperationException(MissingMessage);
        if (!File.Exists(path)) throw new FileNotFoundException("Presentation not found.", path);
        var session = new PowerPointSession();
        try
        {
            if (application != null)
            {
                try { object probe = application.Presentations; Release(probe); }
                catch (COMException) { Release(application); application = null; }
            }
            if (application == null)
            {
                ownsApplication = Process.GetProcessesByName("POWERPNT").Length == 0;
                application = Activator.CreateInstance(Type.GetTypeFromProgID("PowerPoint.Application")!);
            }
            dynamic presentations = application!.Presentations;
            // Office can reuse an existing application instance. Never take ownership
            // of a deck the user already has open.
            try
            {
                for (var i = 1; i <= (int)presentations.Count; i++)
                {
                    dynamic existing = presentations.Item(i);
                    try { if (string.Equals((string)existing.FullName, Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("This presentation is already open in PowerPoint. Close that deck before playing it in FilePlayer."); }
                    finally { Release(existing); }
                }
            }
            catch { Release(presentations); throw; }
            int security = application.AutomationSecurity;
            try { application.AutomationSecurity = 3; session.presentation = presentations.Open(Path.GetFullPath(path), -1, 0, 0); }
            finally { application.AutomationSecurity = security; Release(presentations); }
            dynamic slides = session.presentation!.Slides;
            try { session.PageCount = slides.Count; } finally { Release(slides); }
            if (session.PageCount == 0) throw new InvalidDataException("Presentation has no slides.");
            dynamic settings = session.presentation.SlideShowSettings;
            var previousWindows = OfficeWindows();
            try
            {
                settings.ShowType = 1; settings.ShowPresenterView = 0; settings.AdvanceMode = 1; settings.LoopUntilStopped = 0;
                session.show = settings.Run();
            }
            finally { Release(settings); }
            session.view = session.show!.View;
            session.view.AcceleratorsEnabled = 0;
            session.view.GotoSlide(1);
            session.presentation.Saved = -1;
            session.WindowHandle = OfficeWindows().Except(previousWindows).FirstOrDefault(IsWindowVisible);
            if (session.WindowHandle == IntPtr.Zero) throw new InvalidOperationException("PowerPoint opened, but its slideshow window could not be located.");
            token.ThrowIfCancellationRequested();
            return session;
        }
        catch { session.Dispose(); throw; }
    }
    public Task<bool> MoveAsync(int direction, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        if (IsClosed || view == null) return Task.FromResult(false);
        // Native mouse clicks can also move the show; reconcile before navigating.
        PageIndex = (int)view!.CurrentShowPosition - 1;
        var target = PageIndex + Math.Sign(direction);
        if (target < 0 || target >= PageCount) return Task.FromResult(false);
        view!.GotoSlide(target + 1); PageIndex = target;
        return Task.FromResult(true);
    }
    public void SetPaused(bool paused) { try { if (view != null && !IsClosed) view!.State = paused ? 2 : 1; } catch (COMException) { } }
    public void Position(System.Drawing.Rectangle bounds, AudienceMode mode)
    {
        if (IsClosed) return;
        var style = GetWindowLongPtr(WindowHandle, -16).ToInt64();
        style = mode == AudienceMode.Borderless ? style & ~0x00CF0000L : style | 0x00CF0000L;
        SetWindowLongPtr(WindowHandle, -16, new IntPtr(style));
        // The audience window determines the normal-size content bounds; use the
        // exact same rectangle for the native show and its DWM presentation mirror.
        var width = bounds.Width;
        var height = bounds.Height;
        ShowWindow(WindowHandle, 9);
        SetWindowPos(WindowHandle, mode == AudienceMode.Borderless ? new IntPtr(-1) : new IntPtr(-2), bounds.X + (bounds.Width - width) / 2, bounds.Y + (bounds.Height - height) / 2, width, height, 0x60);
        SetWindowPos(WindowHandle, mode == AudienceMode.Borderless ? new IntPtr(-1) : IntPtr.Zero, 0, 0, 0, 0, 0x43);
        SetForegroundWindow(WindowHandle);
    }
    public void InstallShortcuts(Func<Key, bool> accepts, Action<Key> action, Dispatcher dispatcher, Action<Key>? fileAction = null)
    {
        if (hook != IntPtr.Zero) return;
        hookProc = (code, message, data) =>
        {
            if (code >= 0)
            {
                int vk = Marshal.ReadInt32(data);
                if (message == (IntPtr)0x101 || message == (IntPtr)0x105) pressed.Remove(vk);
                if (GetForegroundWindow() != WindowHandle) return CallNextHookEx(hook, code, message, data);
                var key = KeyInterop.KeyFromVirtualKey(vk);
                var ctrl = (GetAsyncKeyState(0x11) & 0x8000) != 0;
                var alt = (GetAsyncKeyState(0x12) & 0x8000) != 0;
                var alternative = ctrl && alt && key is Key.PageUp or Key.PageDown;
                var otherModifier = (GetAsyncKeyState(0x10) & 0x8000) != 0 || (GetAsyncKeyState(0x5b) & 0x8000) != 0 || (GetAsyncKeyState(0x5c) & 0x8000) != 0;
                if (!otherModifier && ((alternative && fileAction != null) || (accepts(key) && !alt && (!ctrl || (fileAction != null && key is Key.Left or Key.Right)))))
                {
                    if ((message == (IntPtr)0x100 || message == (IntPtr)0x104) && pressed.Add(vk)) dispatcher.BeginInvoke(() => { if (alternative) fileAction!(key == Key.PageDown ? Key.Right : Key.Left); else if (ctrl) fileAction!(key); else action(key); });
                    return (IntPtr)1;
                }
            }
            return CallNextHookEx(hook, code, message, data);
        };
        hook = SetWindowsHookEx(13, hookProc, GetModuleHandle(null), 0);
        if (hook == IntPtr.Zero) throw new InvalidOperationException("PowerPoint shortcuts could not be connected. Use the FilePlayer control window.");
    }
    public void Dispose()
    {
        if (hook != IntPtr.Zero) { UnhookWindowsHookEx(hook); hook = IntPtr.Zero; }
        // Exit itself may close a hidden read-only deck and prompt if show settings
        // marked it dirty. Mark unchanged BEFORE Exit, without saving to disk.
        try { if (presentation != null) presentation.Saved = -1; } catch (COMException) { }
        try { view?.Exit(); } catch (COMException) { }
        Release(view); view = null; Release(show); show = null;
        try { if (presentation != null) { presentation.Saved = -1; presentation.Close(); } } catch (COMException) { }
        Release(presentation); presentation = null; WindowHandle = IntPtr.Zero;
    }
    public static void ReleaseEngine()
    {
        if (application == null) return;
        try
        {
            dynamic presentations = application.Presentations;
            int count;
            try { count = presentations.Count; } finally { Release(presentations); }
            if (ownsApplication && count == 0) application.Quit();
        }
        catch (COMException) { }
        finally { Release(application); application = null; ownsApplication = false; }
    }
    private static void Release(object? value) { if (value != null && Marshal.IsComObject(value)) Marshal.ReleaseComObject(value); }
    private static HashSet<IntPtr> OfficeWindows()
    {
        var handles = new HashSet<IntPtr>();
        EnumWindows((window, _) =>
        {
            var name = new System.Text.StringBuilder(256); GetClassName(window, name, name.Capacity);
            if (name.ToString().Equals("screenClass", StringComparison.OrdinalIgnoreCase))
            {
                GetWindowThreadProcessId(window, out var pid);
                try { using var process = Process.GetProcessById((int)pid); if (process.ProcessName.Equals("POWERPNT", StringComparison.OrdinalIgnoreCase)) handles.Add(window); } catch (ArgumentException) { }
            }
            return true;
        }, IntPtr.Zero);
        return handles;
    }
    private delegate bool EnumProc(IntPtr window, IntPtr parameter);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc callback, IntPtr parameter);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr window, System.Text.StringBuilder name, int count);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
    private delegate IntPtr HookProc(int code, IntPtr message, IntPtr data);
    [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr window, int command);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern IntPtr SetWindowsHookEx(int id, HookProc callback, IntPtr module, uint thread);
    [DllImport("user32.dll")] private static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")] private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr message, IntPtr data);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr GetModuleHandle(string? name);
    [DllImport("user32.dll")] private static extern IntPtr GetWindowLongPtr(IntPtr window, int index);
    [DllImport("user32.dll")] private static extern IntPtr SetWindowLongPtr(IntPtr window, int index, IntPtr value);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
}
