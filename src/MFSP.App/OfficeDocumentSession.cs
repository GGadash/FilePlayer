using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace MFSP.App;

// Native Office windows are mirrored, never embedded/reparented. Only the owned
// read-only document is closed; source files are never saved or converted.
public sealed class OfficeDocumentSession : INativeDocumentSession
{
    private dynamic? app, document, window;
    private bool excel, ownsApp;
    private readonly List<int> sheets = new();
    public object Frame => this;
    public int PageCount { get; private set; }
    public int PageIndex { get; private set; }
    public IntPtr WindowHandle { get; private set; }
    public bool IsClosed => WindowHandle == IntPtr.Zero || !IsWindow(WindowHandle);
    public static OfficeDocumentSession Open(string path, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        path = Path.GetFullPath(path);
        if (!File.Exists(path)) throw new FileNotFoundException("Office file not found.", path);
        var session = new OfficeDocumentSession { excel = Path.GetExtension(path).Equals(".xlsx", StringComparison.OrdinalIgnoreCase) };
        var name = session.excel ? "Excel" : "Word";
        var type = Type.GetTypeFromProgID(name + ".Application");
        if (type == null) throw new InvalidOperationException($"Desktop Microsoft {name} is needed. Install it, or export this file to PDF in another application and add the PDF to FilePlayer.");
        var existing = Process.GetProcessesByName(session.excel ? "EXCEL" : "WINWORD").Select(p => { using (p) return p.Id; }).ToHashSet();
        try
        {
            session.app = Activator.CreateInstance(type)!;
            session.ownsApp = existing.Count == 0;
            dynamic collection = session.excel ? session.app.Workbooks : session.app.Documents;
            try
            {
                for (int i = 1; i <= (int)collection.Count; i++)
                {
                    dynamic other = collection.Item(i);
                    try { if (string.Equals((string)other.FullName, path, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("This file is already open in Office. Close it before presenting it in FilePlayer."); }
                    finally { Release(other); }
                }
                int security = session.app.AutomationSecurity;
                try
                {
                    session.app.AutomationSecurity = 3;
                    if (session.excel) session.document = collection.Open(Filename: path, UpdateLinks: 0, ReadOnly: true, IgnoreReadOnlyRecommended: true, Notify: false, AddToMru: false);
                    else session.document = collection.Open(FileName: path, ConfirmConversions: false, ReadOnly: true, AddToRecentFiles: false, Visible: true);
                }
                finally { session.app.AutomationSecurity = security; }
            }
            finally { Release(collection); }
            session.app.Visible = true;
            session.document.Activate();
            session.window = session.app.ActiveWindow;
            // Office can return a document child window; focus and mirroring need its top-level window.
            var documentHandle = new IntPtr((int)session.window.Hwnd);
            session.WindowHandle = GetAncestor(documentHandle, 2);
            if (session.WindowHandle == IntPtr.Zero) session.WindowHandle = documentHandle;
            GetWindowThreadProcessId(session.WindowHandle, out var pid);
            session.ownsApp = !existing.Contains((int)pid);
            if (session.excel)
            {
                dynamic worksheets = session.document.Worksheets;
                try
                {
                    for (int i = 1; i <= (int)worksheets.Count; i++)
                    {
                        dynamic sheet = worksheets.Item(i);
                        try { if ((int)sheet.Visible == -1) session.sheets.Add(i); }
                        finally { Release(sheet); }
                    }
                }
                finally { Release(worksheets); }
                session.PageCount = session.sheets.Count;
            }
            else session.PageCount = session.document.ComputeStatistics(2);
            if (session.PageCount < 1) throw new InvalidDataException("This Office document has no visible pages or worksheets.");
            session.Navigate(0);
            token.ThrowIfCancellationRequested();
            return session;
        }
        catch { session.Dispose(); throw; }
    }
    private void Navigate(int index)
    {
        if (excel)
        {
            dynamic worksheets = document!.Worksheets;
            try { dynamic sheet = worksheets.Item(sheets[index]); try { sheet.Activate(); } finally { Release(sheet); } }
            finally { Release(worksheets); }
        }
        else
        {
            dynamic range = document!.GoTo(What: 1, Which: 1, Count: index + 1);
            try { window!.ScrollIntoView(range, true); }
            finally { Release(range); }
        }
        PageIndex = index;
    }
    public Task<bool> MoveAsync(int direction, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        int next = PageIndex + Math.Sign(direction);
        if (IsClosed || next < 0 || next >= PageCount) return Task.FromResult(false);
        Navigate(next); return Task.FromResult(true);
    }
    public void SetPaused(bool paused) { /* The FilePlayer timer owns page/sheet progression. */ }
    public void Position(Rectangle bounds, AudienceMode mode)
    {
        if (IsClosed) return;
        ShowWindow(WindowHandle, 9);
        SetWindowPos(WindowHandle, IntPtr.Zero, bounds.X, bounds.Y, bounds.Width, bounds.Height, 0x40);
    }
    public void Dispose()
    {
        try { if (document != null) { if (excel) document.Close(false); else document.Close(0); } }
        catch (COMException) { }
        finally { Release(window); window = null; Release(document); document = null; WindowHandle = IntPtr.Zero; }
        try
        {
            if (app != null && ownsApp)
            {
                dynamic collection = excel ? app!.Workbooks : app!.Documents;
                int count; try { count = collection.Count; } finally { Release(collection); }
                if (count == 0) { if (excel) app!.Quit(); else app!.Quit(0); }
            }
        }
        catch (COMException) { }
        finally { Release(app); app = null; }
    }
    private static void Release(object? value) { if (value != null && Marshal.IsComObject(value)) Marshal.ReleaseComObject(value); }
    [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr window, uint flags);
    [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr window, int command);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
}
