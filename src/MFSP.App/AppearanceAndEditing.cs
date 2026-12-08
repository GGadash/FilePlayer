using System;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MFSP.Core;
using Microsoft.Win32;

namespace MFSP.App;

public partial class MainWindow
{
    private const string GeneralKoFiUrl = "https://ko-fi.com/gadash";
    private const string ProductKoFiUrl = "https://ko-fi.com/s/84409514b4";
    private const string GithubUrl = "https://github.com/GGadash";
    private bool appearanceReady;
    private void EntryPathChanged(object sender, RoutedEventArgs e)
    {
        if (sender is not TextBox box || box.DataContext is not PlaylistItem item || box.Text == item.Path) return;
        try
        {
            var path = MediaFiles.NormalizeLocation(box.Text, AppContext.BaseDirectory);
            if (!MediaFiles.Supports(path)) throw new InvalidDataException("This file type is not supported. Use a media/PDF/PowerPoint/HTML file or HTTP/HTTPS address.");
            var index = entries.IndexOf(item);
            if (index >= 0) entries[index] = item with { Path = path };
            Report("Path updated. Timing is unchanged; changes apply on next Play. Save the playlist to keep them.");
        }
        catch (Exception ex) { box.Text = item.Path; Report(ex.Message); }
    }
    private void InitializeAppearanceAndHelp()
    {
        try
        {
            var path = Path.Combine(dataFolder, "theme.txt");
            if (File.Exists(path) && int.TryParse(File.ReadAllText(path), out var theme)) ThemeChoice.SelectedIndex = Math.Clamp(theme, 0, 2);
        }
        catch (IOException) { }
        FormatInfoText.Text = "Current recognised formats (actual playback depends on installed Windows codecs and applications):\n- Docs / Presentations: PDF; PowerPoint PPT/PPTX/PPS/PPSX (installed PowerPoint).\n- Docs / Text: DOCX (installed Word); TXT/TEXT; MD/MARKDOWN; optional INFO/NFO/LOG and LaTeX source TEX/BIB/STY/CLS (source only).\n- Tables / Data: XLSX (installed Excel); CSV/TSV and other selected extensions as plain text.\n- Images: JPG/JPEG/JFIF, PNG, BMP, TIFF, GIF, ICO, WDP/JXR, HEIC/HEIF, WebP and AVIF.\n- Video: MP4/M4V, WMV, AVI, MOV, MKV, WebM, MPEG/MPG, M2TS/MTS/TS, 3GP/3G2, OGV and FLV.\n- Audio: M4A, MP3, WAV, WMA, AAC, FLAC, OGG, Opus, AIF/AIFF and AC3.\n- Web: HTTP/HTTPS websites, HTML/HTM/XHTML and URL shortcuts; WebView2 required.\nWord DOCX and Excel XLSX use installed desktop Word/Excel in read-only mode. An accepted extension does not guarantee every codec, animation or embedded feature works. Test your actual files on the presentation PC. Existing .mfsp.json playlists remain compatible.";
        appearanceReady = true;
        ApplyTheme();
        SystemEvents.UserPreferenceChanged += PreferencesChanged;
        try { HelpText.Text = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "HELP.txt")); }
        catch (IOException) { HelpText.Text = "FilePlayer: Add files in Setup, choose audience displays in View, then Play. Right/Left navigate pages; Ctrl+Right/Left skips files. Ctrl+Alt+PageUp/PageDown works on interactive web pages. A selects Auto; M selects Manual. Space pauses/resumes; F11 toggles fullscreen. Save your playlist to retain changes."; }
    }
    private void OpenKoFiClick(object sender, RoutedEventArgs e)
    {
        OpenExternalLink(GeneralKoFiUrl, "Ko-fi support page");
    }
    private void OpenProductKoFiClick(object sender, RoutedEventArgs e) => OpenExternalLink(ProductKoFiUrl, "FilePlayer product page on Ko-fi");
    private void OpenGithubClick(object sender, RoutedEventArgs e) => OpenExternalLink(GithubUrl, "Gadash GitHub page");
    private void OpenDocumentClick(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: string file }) return;
        try { if (file.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) Process.Start(new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, file)) { UseShellExecute = true }); else DocumentViewerWindow.Open(this, file); }
        catch (Exception ex) { Report("Could not open " + file + ": " + ex.Message); }
    }
    private void ReviewAgreementClick(object sender, RoutedEventArgs e)
    {
        var dialog = new FirstRunAgreementWindow(true) { Owner = this };
        if (dialog.ShowDialog() == true) { try { FirstRunAgreement.SaveAcceptance(dataFolder); } catch(Exception ex) {Report(ex.Message);} }
        AgreementAccepted.IsChecked = FirstRunAgreement.IsAccepted(dataFolder);
        if (dialog.Withdrawn) { player.Stop(); Close(); }
    }
    private void AgreementStatusClick(object sender, RoutedEventArgs e)
    {
        if (AgreementAccepted.IsChecked == false && FirstRunAgreement.IsAccepted(dataFolder))
        {
            if (FirstRunAgreement.ConfirmWithdrawal(this)) { player.Stop(); Close(); return; }
            AgreementAccepted.IsChecked = true;
        }
        else { AgreementAccepted.IsChecked = FirstRunAgreement.IsAccepted(dataFolder); ReviewAgreementClick(sender,e); }
    }
    private void OpenExternalLink(string url, string label)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch (Exception ex) { Report("Could not open the " + label + ": " + ex.Message); }
    }
    private void PreferencesChanged(object sender, UserPreferenceChangedEventArgs e) => Dispatcher.BeginInvoke(() => { if (ThemeChoice.SelectedIndex == 2) ApplyTheme(); });
    private void ThemeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!appearanceReady) return;
        ApplyTheme();
        try { Directory.CreateDirectory(dataFolder); File.WriteAllText(Path.Combine(dataFolder, "theme.txt"), ThemeChoice.SelectedIndex.ToString()); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Report("Theme changed, but could not save preference: " + ex.Message); }
    }
    private void ApplyTheme()
    {
        var light = ThemeChoice.SelectedIndex == 1;
        if (ThemeChoice.SelectedIndex == 2)
        {
            try { light = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 0) is int value && value != 0; }
            catch (Exception) { light = false; }
        }
        void Set(string key, string color) => Application.Current.Resources[key] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
        Set("Ink", light ? "#17243A" : "#E6EDF5");
        Set("MutedInk", light ? "#425670" : "#9CAEC6");
        Set("PageBackground", light ? "#F2F5FA" : "#101827");
        Set("PanelBackground", light ? "#E1E8F2" : "#19253A");
        Set("AccentInk", light ? "#086957" : "#63D9BE");
        Set("ControlBackground", light ? "#FFFFFF" : "#182438");
        Set("ControlBorder", light ? "#8D9DB4" : "#50617B");
        Set("SelectionBackground", light ? "#BBDDEB" : "#245E75");
        playbackMenu?.Close();
    }
}
