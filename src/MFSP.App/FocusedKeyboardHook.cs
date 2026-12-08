using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Threading;
using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace MFSP.App;

// Consume only commands accepted for a currently focused MFSP-owned window.
// This also covers the browser's native child HWND and its renderer process.
public sealed class FocusedKeyboardHook : IDisposable
{
    private IntPtr hook;
    private uint threadId;
    private readonly Thread listener;
    private readonly HookProc callback;
    private readonly HashSet<int> held = new();
    private readonly HashSet<int> modifiersDown = new();
    private bool Modifier(int generic, int left, int right) => modifiersDown.Contains(generic) || modifiersDown.Contains(left) || modifiersDown.Contains(right);
    public FocusedKeyboardHook(Dispatcher dispatcher, Func<IntPtr, int, bool, bool, bool, Action?> resolve)
    {
        callback = (code, message, data) =>
        {
            if (code >= 0)
            {
                int key = Marshal.ReadInt32(data);
                if (message == (IntPtr)0x101 || message == (IntPtr)0x105)
                {
                    modifiersDown.Remove(key);
                    if (held.Remove(key)) return (IntPtr)1;
                }
                else if (message == (IntPtr)0x100 || message == (IntPtr)0x104)
                {
                    if (key is 0x10 or 0x11 or 0x12 or >= 0xa0 and <= 0xa5) modifiersDown.Add(key);
                    if (held.Contains(key)) return (IntPtr)1;
                    if (!Down(0x5b) && !Down(0x5c))
                    {
                        var foreground = GetForegroundWindow();
                        var ctrl = Modifier(0x11, 0xa2, 0xa3); var shift = Modifier(0x10, 0xa0, 0xa1); var alt = Modifier(0x12, 0xa4, 0xa5);
                        var action = resolve(foreground, key, ctrl, shift, alt);
                        if (action != null)
                        {
                            held.Add(key);
                            dispatcher.BeginInvoke(action);
                            return (IntPtr)1;
                        }
                    }
                }
            }
            return CallNextHookEx(hook, code, message, data);
        };
        using var ready = new ManualResetEventSlim();
        Exception? failure = null;
        listener = new Thread(() =>
        {
            threadId = GetCurrentThreadId();
            hook = SetWindowsHookEx(13, callback, GetModuleHandle(null), 0);
            if (hook == IntPtr.Zero) failure = new Win32Exception(Marshal.GetLastWin32Error(), "Could not connect presentation shortcuts.");
            PeekMessage(out _, IntPtr.Zero, 0, 0, 0);
            ready.Set();
            if (failure != null) return;
            try { while (GetMessage(out var message, IntPtr.Zero, 0, 0) > 0) { TranslateMessage(ref message); DispatchMessage(ref message); } }
            finally { UnhookWindowsHookEx(hook); hook = IntPtr.Zero; }
        }) { IsBackground = true, Name = "FilePlayer focused shortcuts" };
        listener.Start(); ready.Wait();
        if (failure != null) throw failure;
    }
    public void Dispose() { if (threadId != 0) PostThreadMessage(threadId, 0x12, IntPtr.Zero, IntPtr.Zero); listener.Join(1000); }
    [StructLayout(LayoutKind.Sequential)] private struct Message { public IntPtr Window; public uint Id; public UIntPtr WParam; public IntPtr LParam; public uint Time; public int X, Y; public uint Private; }
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")] private static extern int GetMessage(out Message message, IntPtr window, uint min, uint max);
    [DllImport("user32.dll")] private static extern bool PeekMessage(out Message message, IntPtr window, uint min, uint max, uint remove);
    [DllImport("user32.dll")] private static extern bool TranslateMessage(ref Message message);
    [DllImport("user32.dll")] private static extern IntPtr DispatchMessage(ref Message message);
    [DllImport("user32.dll")] private static extern bool PostThreadMessage(uint thread, uint message, IntPtr wParam, IntPtr lParam);
    private static bool Down(int key) => (GetAsyncKeyState(key) & 0x8000) != 0;
    public static IntPtr Foreground => GetForegroundWindow();
    private delegate IntPtr HookProc(int code, IntPtr message, IntPtr data);
    [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr SetWindowsHookEx(int id, HookProc callback, IntPtr module, uint thread);
    [DllImport("user32.dll")] private static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")] private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr message, IntPtr data);
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr GetModuleHandle(string? name);
}
