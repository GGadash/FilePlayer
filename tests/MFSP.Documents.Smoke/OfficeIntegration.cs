using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MFSP.App;

internal static class OfficeIntegration
{
    public static async Task RunKeys(string folder)
    {
        var owner = new MainWindow();
        var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var player = (MFSP.Core.PlaybackController)typeof(MainWindow).GetField("player", flags)!.GetValue(owner)!;
        try
        {
            ((System.Windows.Controls.CheckBox)owner.FindName("WebInteraction")).IsChecked = false;
            owner.Show();
            typeof(MainWindow).GetMethod("ShowAudienceClick", flags)!.Invoke(owner, new object[] { owner, new System.Windows.RoutedEventArgs() });
            player.SetAutomatic(false);
            var files = new[] { "two-pages.docx", "two-sheets.xlsx" }.Select(n => Path.GetFullPath(Path.Combine(folder,n))).ToArray();
            var originals = files.Select(File.ReadAllBytes).ToArray();
            await player.PlayAsync(files.Select(p => new MFSP.Core.PlaylistItem { Path = p, Seconds = 5 }).ToArray());
            player.SetAutomatic(false);
            for (int index = 0; index < 2; index++)
            {
                if (player.Index != index || player.Document is not OfficeDocumentSession session) throw new Exception("Office playlist load failed.");
                await Task.Delay(600);
                await Program.SendFocusedKey(session.WindowHandle, 0x27);
                await Wait(() => session.PageIndex == 1, "Right arrow page/sheet");
                await Program.SendFocusedKey(session.WindowHandle, 0x25);
                await Wait(() => session.PageIndex == 0, "Left arrow page/sheet");
                await Program.SendFocusedKey(session.WindowHandle, 0x22);
                await Wait(() => session.PageIndex == 1, "PageDown");
                await Program.SendFocusedKey(session.WindowHandle, 0x21);
                await Wait(() => session.PageIndex == 0, "PageUp");
                await Program.SendFocusedKey(session.WindowHandle, 0x20);
                await Wait(() => player.State == MFSP.Core.PlaybackState.Paused, "Pause");
                await Program.SendFocusedKey(session.WindowHandle, 0x20);
                await Wait(() => player.State == MFSP.Core.PlaybackState.Playing, "Resume");
                if (player.Automatic) throw new Exception("Navigation changed manual mode.");
                await Program.SendFocusedKey(session.WindowHandle, 0x49, true, true, true);
                var interaction = (System.Windows.Controls.CheckBox)owner.FindName("WebInteraction");
                await Wait(() => interaction.IsChecked == true, "Unlock interaction");
                var audience = (AudienceWindow)typeof(MainWindow).GetField("audience", flags)!.GetValue(owner)!;
                if (audience.Topmost) throw new Exception("Native interaction remained covered by topmost mirror.");
                await Program.SendFocusedKey(session.WindowHandle, 0x49, true, true, true);
                await Wait(() => interaction.IsChecked == false && audience.Topmost && audience.IsActive, "Relock audience mirror");
                Console.WriteLine("PASS OFFICE INTERACTION: unlock exposes native window; relock restores active audience mirror.");
                Console.WriteLine("PASS OFFICE KEYS: " + Path.GetExtension(files[index]) + " foreground arrows, PageUp/Down and pause/resume.");
                await Program.SendFocusedKey(session.WindowHandle, 0x27, true);
                await Wait(() => player.Index == (index + 1) % 2 && player.State == MFSP.Core.PlaybackState.Playing, "Ctrl+Right file skip");
            }
            player.Stop();
            for (int i=0;i<files.Length;i++) if (!originals[i].SequenceEqual(File.ReadAllBytes(files[i]))) throw new Exception("Office source changed.");
            Console.WriteLine("PASS OFFICE PLAYLIST: Ctrl+Right skips whole documents, loops, and sources unchanged.");
        }
        finally { player.Stop(); owner.Close(); }
    }
    private static async Task Wait(Func<bool> ready, string action)
    {
        var end = DateTime.UtcNow.AddSeconds(8);
        while (!ready() && DateTime.UtcNow < end) await Task.Delay(100);
        if (!ready()) throw new Exception("Office shortcut failed: " + action);
    }
    public static async Task Run(string folder)
    {
        foreach (var name in new[] { "two-pages.docx", "two-sheets.xlsx" })
        {
            var path = Path.Combine(folder, name);
            var original = File.ReadAllBytes(path);
            using (var session = OfficeDocumentSession.Open(path, CancellationToken.None))
            {
                if (session.PageCount != 2 || session.IsClosed) throw new Exception("Office page/sheet count or window failed: " + name);
                session.Position(new System.Drawing.Rectangle(100, 100, 800, 550), AudienceMode.ActualSize);
                if (!await session.MoveAsync(1, CancellationToken.None) || session.PageIndex != 1) throw new Exception("Office forward navigation failed.");
                if (await session.MoveAsync(1, CancellationToken.None)) throw new Exception("Office end boundary failed.");
                if (!await session.MoveAsync(-1, CancellationToken.None) || session.PageIndex != 0) throw new Exception("Office backward navigation failed.");
                session.SetPaused(true); session.SetPaused(false);
            }
            if (!original.SequenceEqual(File.ReadAllBytes(path))) throw new Exception("Office source bytes changed.");
            Console.WriteLine("PASS OFFICE: " + name + " read-only native open, two pages/sheets, forward/back/end boundary, cleanup and unchanged source.");
        }
    }
}
