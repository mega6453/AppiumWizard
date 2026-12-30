using System.Drawing.Imaging;
using System.Reflection;

namespace Appium_Wizard
{
    /// <summary>
    /// Draws pictures in three columns of a details view list: the Apple or Android logo before the OS,
    /// a dot before the status (green for Online, grey otherwise), and a USB or Wi-Fi symbol in place of the
    /// connection text. The cell text itself is left as it is, and every other column is drawn by Windows as usual.
    /// </summary>
    public static class DeviceListColumns
    {
        public static void Attach(ListView listView, int osColumn, int statusColumn, int connectionColumn,
            Image appleLogo, Image androidLogo, Image usbSymbol, Image wifiSymbol)
        {
            listView.OwnerDraw = true;
            // Owner drawn list views flicker without this, and the property is not public.
            typeof(Control).GetProperty("DoubleBuffered", BindingFlags.Instance | BindingFlags.NonPublic)?.SetValue(listView, true);
            listView.DrawColumnHeader += (s, e) => e.DrawDefault = true;
            listView.DrawSubItem += (s, e) =>
            {
                if ((e.ColumnIndex != osColumn && e.ColumnIndex != statusColumn && e.ColumnIndex != connectionColumn) || e.Item == null || e.SubItem == null)
                {
                    e.DrawDefault = true;
                    return;
                }
                float scale = listView.DeviceDpi / 96f;
                Color textColor = DrawBackground(listView, e);
                if (e.ColumnIndex == connectionColumn)
                {
                    // An offline device has no connection, so its cell stays empty.
                    Image? symbol = e.SubItem.Text == "USB" ? usbSymbol : e.SubItem.Text == "Wi-Fi" ? wifiSymbol : null;
                    if (symbol != null)
                    {
                        DrawPicture(e, scale, symbol, (e.Bounds.Width - PictureSize(e, scale)) / 2);
                    }
                    return;
                }
                bool offline = e.Item.SubItems[statusColumn].Text == "Offline";
                int textLeft = e.ColumnIndex == statusColumn
                    ? DrawStatusDot(e, scale)
                    : DrawPicture(e, scale, e.SubItem.Text == "Android" ? androidLogo : appleLogo, (int)(4 * scale), offline);
                var textBounds = Rectangle.FromLTRB(textLeft + (int)(3 * scale), e.Bounds.Top, e.Bounds.Right, e.Bounds.Bottom);
                TextRenderer.DrawText(e.Graphics, e.SubItem.Text, listView.Font, textBounds, textColor,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            };
        }

        // Fills the cell the way Windows would, and returns the text colour to use on it.
        private static Color DrawBackground(ListView listView, DrawListViewSubItemEventArgs e)
        {
            Color background = listView.BackColor;
            Color foreground = e.SubItem!.ForeColor;
            if (e.Item!.Selected)
            {
                background = listView.Focused ? SystemColors.Highlight : SystemColors.Control;
                foreground = listView.Focused ? SystemColors.HighlightText : SystemColors.ControlText;
            }
            using var brush = new SolidBrush(background);
            e.Graphics.FillRectangle(brush, e.Bounds);
            return foreground;
        }

        // Turns a picture grey and half transparent, for the logo of an offline device.
        private static readonly ColorMatrix FadedGrey = new ColorMatrix(new[]
        {
            new[] { 0.3f, 0.3f, 0.3f, 0f, 0f },
            new[] { 0.59f, 0.59f, 0.59f, 0f, 0f },
            new[] { 0.11f, 0.11f, 0.11f, 0f, 0f },
            new[] { 0f, 0f, 0f, 0.5f, 0f },
            new[] { 0f, 0f, 0f, 0f, 1f }
        });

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

        private static int PictureSize(DrawListViewSubItemEventArgs e, float scale) => Math.Min((int)(14 * scale), e.Bounds.Height - 2);

        // Returns the right edge of what was drawn.
        private static int DrawPicture(DrawListViewSubItemEventArgs e, float scale, Image picture, int offset, bool faded = false)
        {
            int size = PictureSize(e, scale);
            var bounds = new Rectangle(e.Bounds.Left + offset, e.Bounds.Top + (e.Bounds.Height - size) / 2, size, size);
            var interpolation = e.Graphics.InterpolationMode;
            e.Graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            using (var attributes = new ImageAttributes())
            {
                if (faded)
                {
                    attributes.SetColorMatrix(FadedGrey);
                }
                e.Graphics.DrawImage(picture, bounds, 0, 0, picture.Width, picture.Height, GraphicsUnit.Pixel, attributes);
            }
            e.Graphics.InterpolationMode = interpolation;
            return bounds.Right;
        }
    }
}
