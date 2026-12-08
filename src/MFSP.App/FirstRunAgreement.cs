using System;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace MFSP.App;

internal static class FirstRunAgreement
{
    public const string Version = "2026-12-07";
    private sealed record Acceptance(string Version, DateTimeOffset AcceptedAt);

    public static bool IsAccepted(string dataFolder)
    {
        try { return JsonSerializer.Deserialize<Acceptance>(File.ReadAllText(Path.Combine(dataFolder,"first-run-agreement.json"))) is { Version: Version }; }
        catch { return false; }
    }
    public static void SaveAcceptance(string dataFolder)
    {
        Directory.CreateDirectory(dataFolder);
        File.WriteAllText(Path.Combine(dataFolder,"first-run-agreement.json"),JsonSerializer.Serialize(new Acceptance(Version,DateTimeOffset.Now)));
    }
    public static bool Withdraw(string dataFolder, Func<bool> firstConfirm, Func<bool> secondConfirm)
    {
        if (!firstConfirm() || !secondConfirm()) return false;
        File.Delete(Path.Combine(dataFolder,"first-run-agreement.json"));
        return true;
    }
    public static bool ConfirmWithdrawal(Window owner)
    {
        try { return Withdraw(Path.Combine(AppContext.BaseDirectory,"data"),
            () => MessageBox.Show(owner,"Withdraw your agreement? FilePlayer cannot be used without acceptance and will close.","Withdraw agreement?",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)==MessageBoxResult.Yes,
            () => MessageBox.Show(owner,"Confirm again: remove the saved acceptance and close FilePlayer? The agreement will appear next time you open it.","Final confirmation",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)==MessageBoxResult.Yes); }
        catch(Exception ex) {MessageBox.Show(owner,"Could not update saved acceptance: "+ex.Message,"FilePlayer");return false;}
    }
    public static bool EnsureAccepted(Window owner, string dataFolder)
    {
        var path = Path.Combine(dataFolder, "first-run-agreement.json");
        try
        {
            if (File.Exists(path) && JsonSerializer.Deserialize<Acceptance>(File.ReadAllText(path)) is { Version: Version }) return true;
        }
        catch (Exception) { /* A malformed local record is safely replaced after re-acceptance. */ }

        var dialog = new FirstRunAgreementWindow { Owner = owner };
        if (dialog.ShowDialog() != true) return false;
        try { SaveAcceptance(dataFolder); }
        catch (Exception) { /* Continue for this run; ask again next time if the portable folder is read-only. */ }
        return true;
    }
}

internal sealed class FirstRunAgreementWindow : Window
{
    public bool Withdrawn { get; private set; }
    private const string GeneralKoFi = "https://ko-fi.com/gadash";
    private const string ProductKoFi = "https://ko-fi.com/s/84409514b4";

    public FirstRunAgreementWindow() : this(false) { }
    public FirstRunAgreementWindow(bool reviewOnly)
    {
        SetResourceReference(BackgroundProperty, "PageBackground");
        SetResourceReference(ForegroundProperty, "Ink");
        Title = "FilePlayer — First-run agreement";
        Width = 760; Height = 580; MinWidth = 620; MinHeight = 470;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ResizeMode = ResizeMode.CanResize;
        ShowInTaskbar = false;

        var root = new Grid { Margin = new Thickness(18) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.Children.Add(new TextBlock
        {
            Text = "Welcome to FilePlayer",
            FontSize = 24,
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, 0, 0, 10)
        });
        var summary = new TextBox
        {
            IsReadOnly = true,
            TextWrapping = TextWrapping.Wrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(10),
            Text = "Before using FilePlayer, please review and accept the Legal Disclaimer, Terms of Use and Privacy Notice.\n\n" +
                   "FilePlayer is presentation software provided without a guarantee that every media file, codec, display, website or PowerPoint feature will work on your computer. You are responsible for testing your material and using only content and components you are authorised to use.\n\n" +
                   "FilePlayer operates locally. Websites and the optional Ko-fi support links open in your default browser and are governed by their own policies."
        };
        summary.SetResourceReference(TextBox.BackgroundProperty, "ControlBackground");
        summary.SetResourceReference(TextBox.ForegroundProperty, "Ink");
        summary.SetResourceReference(TextBox.BorderBrushProperty, "ControlBorder");
        Grid.SetRow(summary, 1); root.Children.Add(summary);

        var links = new WrapPanel { Margin = new Thickness(0, 10, 0, 8) };
        links.Children.Add(OpenButton("Legal Disclaimer", "LEGAL_DISCLAIMER.md"));
        links.Children.Add(OpenButton("Terms of Use", "TERMS_OF_USE.md"));
        links.Children.Add(OpenButton("Privacy Notice", "PRIVACY_NOTICE.md"));
        links.Children.Add(OpenButton("MIT licence", "LICENSE"));
        links.Children.Add(OpenButton("Third-party licences", "THIRD_PARTY_NOTICES.md"));
        links.Children.Add(OpenButton("App information", "INFO.md"));
        links.Children.Add(OpenButton("General Ko-fi", GeneralKoFi));
        links.Children.Add(OpenButton("FilePlayer product on Ko-fi", ProductKoFi));
        Grid.SetRow(links, 2); root.Children.Add(links);

        var agree = new CheckBox { Content = "I have read and agree to the Legal Disclaimer, Terms of Use and Privacy Notice.", Margin = new Thickness(0, 0, 0, 8) };
        Grid.SetRow(agree, 3); root.Children.Add(agree);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom };
        var decline = new Button { Content = "Decline and exit", MinWidth = 120, Margin = new Thickness(4) };
        var accept = new Button { Content = "I agree", MinWidth = 100, IsEnabled = false, Margin = new Thickness(4), IsDefault = true };
        decline.Click += (_, _) => { if (reviewOnly) { if (!FirstRunAgreement.ConfirmWithdrawal(this)) return; Withdrawn = true; } DialogResult = false; Close(); };
        accept.Click += (_, _) => { DialogResult = true; Close(); };
        agree.Checked += (_, _) => accept.IsEnabled = true;
        agree.Unchecked += (_, _) => accept.IsEnabled = false;
        buttons.Children.Add(decline); buttons.Children.Add(accept);
        Grid.SetRow(buttons, 4); root.Children.Add(buttons);
        if (reviewOnly) { agree.IsChecked = FirstRunAgreement.IsAccepted(Path.Combine(AppContext.BaseDirectory,"data")); accept.IsEnabled = agree.IsChecked == true; decline.Content = "Disagree / withdraw"; var close = new Button {Content="Close",Margin=new Thickness(4)}; close.Click += (_,_) => Close(); buttons.Children.Add(close); }
        Content = root;
    }

    private Button OpenButton(string label, string target)
    {
        var button = new Button { Content = label, Margin = new Thickness(0, 0, 6, 0) };
        button.Click += (_, _) =>
        {
            try
            {
                var destination = target.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ? target : Path.Combine(AppContext.BaseDirectory, target);
                if (target.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) Process.Start(new ProcessStartInfo(destination) { UseShellExecute = true });
                else DocumentViewerWindow.Open(this, target);
            }
            catch { MessageBox.Show("FilePlayer could not open that document or link.", "FilePlayer", MessageBoxButton.OK, MessageBoxImage.Information); }
        };
        return button;
    }
}
