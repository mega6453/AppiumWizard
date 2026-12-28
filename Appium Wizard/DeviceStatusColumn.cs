using System.Reflection;

namespace Appium_Wizard
{
    /// <summary>
    /// Draws a coloured dot before the status text in a details view list: green for Online, grey otherwise.
    /// The cell text is left as it is, and every other column is drawn by Windows as usual.
    /// </summary>
    public static class DeviceStatusColumn
    {
        public static void Attach(ListView listView, int statusColumn)
        {
            listView.OwnerDraw = true;
            // Owner drawn list views flicker without this, and the property is not public.
            typeof(Control).GetProperty("DoubleBuffered", BindingFlags.Instance | BindingFlags.NonPublic)?.SetValue(listView, true);
            listView.DrawColumnHeader += (s, e) => e.DrawDefault = true;
            listView.DrawSubItem += (s, e) =>
            {
                if (e.ColumnIndex != statusColumn || e.Item == null || e.SubItem == null)
                {
                    e.DrawDefault = true;
                    return;
                }
                Draw(listView, e);
            };
        }

        private static void Draw(ListView listView, DrawListViewSubItemEventArgs e)
        {
            Color background = listView.BackColor;
            Color foreground = listView.ForeColor;
            if (e.Item!.Selected)
            {
                background = listView.Focused ? SystemColors.Highlight : SystemColors.Control;
                foreground = listView.Focused ? SystemColors.HighlightText : SystemColors.ControlText;
            }
            using (var brush = new SolidBrush(background))
            {
                e.Graphics.FillRectangle(brush, e.Bounds);
            }

            float scale = listView.DeviceDpi / 96f;
            int size = (int)(8 * scale);
            var dot = new Rectangle(e.Bounds.Left + (int)(6 * scale), e.Bounds.Top + (e.Bounds.Height - size) / 2, size, size);
            var smoothing = e.Graphics.SmoothingMode;
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using (var brush = new SolidBrush(e.SubItem!.Text == "Online" ? Color.LimeGreen : Color.DarkGray))
            {
                e.Graphics.FillEllipse(brush, dot);
            }
            e.Graphics.SmoothingMode = smoothing;

            var textBounds = Rectangle.FromLTRB(dot.Right + (int)(3 * scale), e.Bounds.Top, e.Bounds.Right, e.Bounds.Bottom);
            TextRenderer.DrawText(e.Graphics, e.SubItem.Text, listView.Font, textBounds, foreground,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }
}
