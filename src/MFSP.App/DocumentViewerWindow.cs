using System;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace MFSP.App;

internal sealed class DocumentViewerWindow : Window
{
    public DocumentViewerWindow(string path)
    {
        path = Path.GetFullPath(path);
        Title = "FilePlayer — " + Path.GetFileName(path);
        Width = 850; Height = 650; MinWidth = 500; MinHeight = 350;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        SetResourceReference(BackgroundProperty, "PageBackground");
        SetResourceReference(ForegroundProperty, "Ink");
        var root = new DockPanel { Margin = new Thickness(16) };
        var footer = new StackPanel(); DockPanel.SetDock(footer,Dock.Bottom);
        var location = new TextBox { Text = path, IsReadOnly = true, Margin = new Thickness(0,8,0,8) };
        footer.Children.Add(location);
        var buttons = new WrapPanel(); footer.Children.Add(buttons);
        void Add(string label, Action action) { var button = new Button {Content=label}; button.Click += (_,_) => { try {action();} catch(Exception ex) {MessageBox.Show(this,ex.Message,"FilePlayer");} }; buttons.Children.Add(button); }
        Add("Open file externally", () => Process.Start(new ProcessStartInfo(path) {UseShellExecute=true}));
        Add("Show in folder", () => { var start=new ProcessStartInfo("explorer.exe");start.ArgumentList.Add("/select,"+path);Process.Start(start); });
        Add("Close",Close); root.Children.Add(footer);
        var content = new TextBox { Text=File.ReadAllText(path), IsReadOnly=true, TextWrapping=TextWrapping.Wrap, VerticalScrollBarVisibility=ScrollBarVisibility.Auto, Padding=new Thickness(12), FontSize=14 };
        content.SetResourceReference(BackgroundProperty,"ControlBackground"); content.SetResourceReference(ForegroundProperty,"Ink");
        root.Children.Add(content);Content=root;
    }
    public static void Open(Window owner,string file) => new DocumentViewerWindow(Path.Combine(AppContext.BaseDirectory,file)) {Owner=owner}.ShowDialog();
}
