using System.Drawing;
using System.Windows;
using System.Windows.Forms;
using System.Windows.Media;

namespace MFSP.App;

internal sealed class PlaybackMenuColors : ProfessionalColorTable
{
    internal static System.Drawing.Color Resource(string key)
    {
        var color = ((SolidColorBrush)System.Windows.Application.Current.Resources[key]).Color;
        return System.Drawing.Color.FromArgb(color.R, color.G, color.B);
    }
    public PlaybackMenuColors() { UseSystemColors = false; }
    public override System.Drawing.Color ToolStripDropDownBackground => Resource("PanelBackground");
    public override System.Drawing.Color MenuItemSelected => Resource("SelectionBackground");
    public override System.Drawing.Color MenuItemBorder => Resource("ControlBorder");
    public override System.Drawing.Color MenuBorder => Resource("ControlBorder");
    public override System.Drawing.Color SeparatorDark => Resource("ControlBorder");
    public override System.Drawing.Color SeparatorLight => Resource("PanelBackground");
    public override System.Drawing.Color ImageMarginGradientBegin => Resource("PanelBackground");
    public override System.Drawing.Color ImageMarginGradientMiddle => Resource("PanelBackground");
    public override System.Drawing.Color ImageMarginGradientEnd => Resource("PanelBackground");
}
