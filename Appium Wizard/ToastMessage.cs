using System.Drawing.Drawing2D;

namespace Appium_Wizard
{
    /// <summary>
    /// Android-style toast: a short message at the bottom centre of a window, which fades out by itself.
    /// Usage: ToastMessage.Display(this, "Copied to clipboard");
    /// </summary>
    public sealed class ToastMessage : Form
    {
        private const int WS_EX_TRANSPARENT = 0x20;     // mouse clicks pass through
        private const int WS_EX_TOOLWINDOW = 0x80;      // hidden from Alt+Tab
        private const int WS_EX_NOACTIVATE = 0x08000000; // never takes focus

        private const double MaxOpacity = 0.92;
        private const double FadeStep = 0.1;

        private static ToastMessage? current;

        /// <summary>Controlled by Settings > Toast Messages.</summary>
        public static bool IsEnabled { get; set; } = true;

        private readonly System.Windows.Forms.Timer timer = new() { Interval = 25 };
        private readonly int durationMs;
        private long hideAt;

        private ToastMessage(string message, int durationMs)
        {
            this.durationMs = durationMs;

            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Color.FromArgb(45, 45, 45);
            Opacity = 0;

            float scale = DeviceDpi / 96f;
            int padX = (int)(20 * scale);
            int padY = (int)(10 * scale);

            var label = new Label
            {
                Text = message,
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 10f),
                TextAlign = ContentAlignment.MiddleCenter,
                UseMnemonic = false,
                Dock = DockStyle.Fill
            };
            Size text = TextRenderer.MeasureText(message, label.Font,
                new Size((int)(400 * scale), int.MaxValue), TextFormatFlags.WordBreak);
            ClientSize = new Size(text.Width + padX * 2, text.Height + padY * 2);
            Controls.Add(label);

            using var path = RoundedRectangle(new Rectangle(Point.Empty, ClientSize), (int)(18 * scale));
            Region = new Region(path);

            timer.Tick += OnTick;
        }

        protected override bool ShowWithoutActivation => true;

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
                return cp;
            }
        }

        /// <summary>Safe to call from any thread. A new toast replaces the one already showing.</summary>
        public static void Display(Form? owner, string message, int durationMs = 2500)
        {
            if (!IsEnabled)
            {
                return;
            }
            Form? invoker = owner ?? (Application.OpenForms.Count > 0 ? Application.OpenForms[0] : null);
            if (invoker != null && (invoker.IsDisposed || !invoker.IsHandleCreated))
            {
                return;
            }
            if (invoker != null && invoker.InvokeRequired)
            {
                invoker.BeginInvoke(() => Display(owner, message, durationMs));
                return;
            }

            current?.Close();
            var toast = new ToastMessage(message, durationMs);
            current = toast;

            bool useOwner = owner != null && owner.Visible && owner.WindowState != FormWindowState.Minimized;
            Rectangle area = useOwner ? owner!.Bounds : Screen.PrimaryScreen!.WorkingArea;
            int margin = (int)(40 * toast.DeviceDpi / 96f);
            toast.Location = new Point(area.Left + (area.Width - toast.Width) / 2, area.Bottom - toast.Height - margin);

            if (useOwner)
            {
                toast.Show(owner);
            }
            else
            {
                toast.TopMost = true;
                toast.Show();
            }
            toast.timer.Start();
        }

        // Fade in, stay for durationMs, fade out, close.
        private void OnTick(object? sender, EventArgs e)
        {
            if (hideAt == 0)
            {
                Opacity = Math.Min(MaxOpacity, Opacity + FadeStep);
                if (Opacity >= MaxOpacity - 0.01)
                {
                    hideAt = Environment.TickCount64 + durationMs;
                }
            }
            else if (Environment.TickCount64 >= hideAt)
            {
                if (Opacity <= FadeStep)
                {
                    Close();
                }
                else
                {
                    Opacity -= FadeStep;
                }
            }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            timer.Dispose();
            if (current == this)
            {
                current = null;
            }
            base.OnFormClosed(e);
        }

        private static GraphicsPath RoundedRectangle(Rectangle r, int diameter)
        {
            var path = new GraphicsPath();
            path.AddArc(r.Left, r.Top, diameter, diameter, 180, 90);
            path.AddArc(r.Right - diameter, r.Top, diameter, diameter, 270, 90);
            path.AddArc(r.Right - diameter, r.Bottom - diameter, diameter, diameter, 0, 90);
            path.AddArc(r.Left, r.Bottom - diameter, diameter, diameter, 90, 90);
            path.CloseFigure();
            return path;
        }
    }
}
