using System.Reflection;

namespace Appium_Wizard
{
    /// <summary>
    /// Draws a small picture before the text of two columns in a details view list: the Apple or Android logo
    /// for the OS, and a dot for the status (green for Online, grey otherwise).
    /// The cell text is left as it is, and every other column is drawn by Windows as usual.
    /// </summary>
    public static class DeviceListColumns
    {
        public static void Attach(ListView listView, int osColumn, int statusColumn, Image appleLogo, Image androidLogo)
        {
            listView.OwnerDraw = true;
            // Owner drawn list views flicker without this, and the property is not public.
            typeof(Control).GetProperty("DoubleBuffered", BindingFlags.Instance | BindingFlags.NonPublic)?.SetValue(listView, true);
            listView.DrawColumnHeader += (s, e) => e.DrawDefault = true;
            listView.DrawSubItem += (s, e) =>
            {
                if ((e.ColumnIndex != osColumn && e.ColumnIndex != statusColumn) || e.Item == null || e.SubItem == null)
                {
                    e.DrawDefault = true;
                    return;
                }
                float scale = listView.DeviceDpi / 96f;
                Color textColor = DrawBackground(listView, e);
                int textLeft = e.ColumnIndex == statusColumn
                    ? DrawStatusDot(e, scale)
                    : DrawLogo(e, scale, e.SubItem.Text == "Android" ? androidLogo : appleLogo);
                var textBounds = Rectangle.FromLTRB(textLeft + (int)(3 * scale), e.Bounds.Top, e.Bounds.Right, e.Bounds.Bottom);
                TextRenderer.DrawText(e.Graphics, e.SubItem.Text, listView.Font, textBounds, textColor,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            };
        }

        // Fills the cell the way Windows would, and returns the text colour to use on it.
        private static Color DrawBackground(ListView listView, DrawListViewSubItemEventArgs e)
        {
            Color background = listView.BackColor;
            Color foreground = listView.ForeColor;
            if (e.Item!.Selected)
            {
                background = listView.Focused ? SystemColors.Highlight : SystemColors.Control;
                foreground = listView.Focused ? SystemColors.HighlightText : SystemColors.ControlText;
            }
            using var brush = new SolidBrush(background);
            e.Graphics.FillRectangle(brush, e.Bounds);
            return foreground;
        }

        // Returns the right edge of what was drawn.
        private static int DrawStatusDot(DrawListViewSubItemEventArgs e, float scale)
        {
            int size = (int)(8 * scale);
            var dot = new Rectangle(e.Bounds.Left + (int)(6 * scale), e.Bounds.Top + (e.Bounds.Height - size) / 2, size, size);
            var smoothing = e.Graphics.SmoothingMode;
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using (var brush = new SolidBrush(e.SubItem!.Text == "Online" ? Color.LimeGreen : Color.DarkGray))
            {
                e.Graphics.FillEllipse(brush, dot);
            }
            e.Graphics.SmoothingMode = smoothing;
            return dot.Right;
        }

        // Returns the right edge of what was drawn.
        private static int DrawLogo(DrawListViewSubItemEventArgs e, float scale, Image logo)
        {
            int size = Math.Min((int)(14 * scale), e.Bounds.Height - 2);
            var bounds = new Rectangle(e.Bounds.Left + (int)(4 * scale), e.Bounds.Top + (e.Bounds.Height - size) / 2, size, size);
            var interpolation = e.Graphics.InterpolationMode;
            e.Graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            e.Graphics.DrawImage(logo, bounds);
            e.Graphics.InterpolationMode = interpolation;
            return bounds.Right;
        }
    }
}
