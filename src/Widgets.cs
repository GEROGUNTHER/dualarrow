// DualArrow - controles dibujados a mano para el panel (interruptores ON/OFF, tarjetas, filas de usuario).
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace DualArrow
{
    internal static class Draw
    {
        public static GraphicsPath Rounded(RectangleF r, float radius)
        {
            GraphicsPath path = new GraphicsPath();
            float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
            if (d <= 0)
            {
                path.AddRectangle(r);
                return path;
            }
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }

    // ------------------------------------------------------------------
    // Interruptor ON/OFF con título y explicación (toda la fila se puede tocar)
    // ------------------------------------------------------------------
    internal sealed class ToggleRow : Control
    {
        private readonly string title;
        private readonly string subtitle;
        private readonly float s;
        private readonly Font titleFont;
        private readonly Font subFont;
        private readonly Font pillFont;
        private bool isChecked;

        public event EventHandler CheckedChanged;

        public ToggleRow(string title, string subtitle, bool on, float scale, int width)
        {
            this.title = title;
            this.subtitle = subtitle;
            s = scale;
            isChecked = on;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            BackColor = Theme.Card;
            Size = new Size(width, Px(48));
            Margin = new Padding(0, Px(2), 0, Px(2));
            Cursor = Cursors.Hand;
            TabStop = true;
            AccessibleRole = AccessibleRole.CheckButton;
            AccessibleName = title;
            titleFont = new Font("Segoe UI Semibold", 10.5f);
            subFont = new Font("Segoe UI", 8.5f);
            pillFont = new Font("Segoe UI", 7.5f, FontStyle.Bold);
        }

        private int Px(float v)
        {
            return (int)Math.Round(v * s);
        }

        public bool Checked
        {
            get { return isChecked; }
            set
            {
                if (isChecked == value) return;
                isChecked = value;
                Invalidate();
                EventHandler h = CheckedChanged;
                if (h != null) h(this, EventArgs.Empty);
            }
        }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            Checked = !Checked;
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter)
            {
                Checked = !Checked;
                e.Handled = true;
            }
        }

        protected override void OnGotFocus(EventArgs e)
        {
            base.OnGotFocus(e);
            Invalidate();
        }

        protected override void OnLostFocus(EventArgs e)
        {
            base.OnLostFocus(e);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            RectangleF pill = new RectangleF(1, (Height - Px(26)) / 2f, Px(54), Px(26));
            using (GraphicsPath path = Draw.Rounded(pill, pill.Height / 2))
            {
                if (isChecked)
                {
                    using (SolidBrush b = new SolidBrush(Theme.Cyan)) g.FillPath(b, path);
                }
                else
                {
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(34, 42, 66))) g.FillPath(b, path);
                    using (Pen p = new Pen(Color.FromArgb(59, 69, 102), Math.Max(1f, 1.5f * s))) g.DrawPath(p, path);
                }
            }
            float knob = Px(18);
            float knobY = pill.Y + (pill.Height - knob) / 2;
            float knobX = isChecked ? pill.Right - knob - Px(4) : pill.X + Px(4);
            using (SolidBrush b = new SolidBrush(isChecked ? Theme.Bg : Theme.TextMuted))
            {
                g.FillEllipse(b, knobX, knobY, knob, knob);
            }
            Rectangle pillText = isChecked
                ? new Rectangle((int)pill.X + Px(6), (int)pill.Y, Px(24), (int)pill.Height)
                : new Rectangle((int)pill.X + Px(24), (int)pill.Y, Px(26), (int)pill.Height);
            TextRenderer.DrawText(g, isChecked ? "ON" : "OFF", pillFont, pillText,
                isChecked ? Theme.Bg : Theme.TextMuted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

            int textX = Px(68);
            Color titleColor = isChecked ? Theme.TextMain : Theme.TextMuted;
            TextRenderer.DrawText(g, title, titleFont, new Point(textX, Px(5)), titleColor, TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, subtitle, subFont, new Point(textX, Px(27)), Theme.TextMuted, TextFormatFlags.NoPadding);

            if (Focused)
            {
                using (Pen p = new Pen(Color.FromArgb(90, Theme.Cyan.R, Theme.Cyan.G, Theme.Cyan.B), 1f))
                {
                    p.DashStyle = DashStyle.Dot;
                    g.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
                }
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                titleFont.Dispose();
                subFont.Dispose();
                pillFont.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    // ------------------------------------------------------------------
    // Tarjeta con esquinas redondeadas
    // ------------------------------------------------------------------
    internal sealed class CardPanel : Panel
    {
        private readonly float s;
        public readonly FlowLayoutPanel Content;

        public CardPanel(float scale, int width)
        {
            s = scale;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Bg;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            MinimumSize = new Size(width, 0);
            MaximumSize = new Size(width, 0);
            int pad = (int)Math.Round(14 * s);
            Padding = new Padding(pad);
            Content = new FlowLayoutPanel();
            Content.FlowDirection = FlowDirection.TopDown;
            Content.WrapContents = false;
            Content.AutoSize = true;
            Content.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Content.BackColor = Theme.Card;
            Content.Margin = new Padding(0);
            Content.Location = new Point(pad, pad);
            Controls.Add(Content);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.Bg);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath path = Draw.Rounded(new RectangleF(0, 0, Width - 1, Height - 1), 10 * s))
            using (SolidBrush b = new SolidBrush(Theme.Card))
            {
                g.FillPath(b, path);
            }
        }
    }

    // ------------------------------------------------------------------
    // Fila de un usuario: color, nombre, dispositivos, botón Color, velocidad y tamaño
    // ------------------------------------------------------------------
    internal sealed class UserRow : Panel
    {
        private static readonly Color RowBg = Color.FromArgb(15, 20, 34);
        private readonly float s;
        private readonly Label title;
        private readonly Label devices;
        private readonly Button colorButton;
        private readonly Label speedCaption;
        private readonly Label sizeCaption;
        private readonly Label speedValue;
        private readonly Label sizeValue;
        private readonly Button speedMinus;
        private readonly Button speedPlus;
        private readonly Button sizeMinus;
        private readonly Button sizePlus;
        private Color accent = Theme.Cyan;
        private bool free = true;

        public PlayerInfo Player;
        public event EventHandler ColorClicked;
        public event EventHandler<StepEventArgs> SpeedStep;
        public event EventHandler<StepEventArgs> SizeStep;

        public UserRow(float scale, int width)
        {
            s = scale;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Card;
            Width = width;
            Margin = new Padding(0, Px(3), 0, Px(3));

            title = MakeLabel(new Font("Segoe UI", 10.5f, FontStyle.Bold), Theme.TextMain);
            title.Location = new Point(Px(34), Px(7));
            devices = MakeLabel(new Font("Segoe UI", 8.5f), Theme.TextMuted);
            devices.Location = new Point(Px(34), Px(28));
            devices.AutoSize = false;
            devices.AutoEllipsis = true;
            devices.Size = new Size(width - Px(34) - Px(92), Px(18));

            colorButton = MakeButton("Color", Px(72), Px(28));
            colorButton.Location = new Point(width - Px(84), Px(10));
            colorButton.Click += delegate { Raise(ColorClicked); };

            int y = Px(52);
            speedCaption = MakeLabel(new Font("Segoe UI", 8.5f), Theme.TextMuted);
            speedCaption.Text = "Velocidad";
            speedCaption.Location = new Point(Px(12), y + Px(4));
            speedMinus = MakeButton("−", Px(26), Px(24));
            speedMinus.Location = new Point(Px(78), y);
            speedValue = MakeValue(Px(104), y, Px(44));
            speedPlus = MakeButton("+", Px(26), Px(24));
            speedPlus.Location = new Point(Px(148), y);

            sizeCaption = MakeLabel(new Font("Segoe UI", 8.5f), Theme.TextMuted);
            sizeCaption.Text = "Tamaño";
            sizeCaption.Location = new Point(Px(192), y + Px(4));
            sizeMinus = MakeButton("−", Px(26), Px(24));
            sizeMinus.Location = new Point(Px(248), y);
            sizeValue = MakeValue(Px(274), y, Px(50));
            sizePlus = MakeButton("+", Px(26), Px(24));
            sizePlus.Location = new Point(Px(324), y);

            speedMinus.Click += delegate { RaiseStep(SpeedStep, -1); };
            speedPlus.Click += delegate { RaiseStep(SpeedStep, +1); };
            sizeMinus.Click += delegate { RaiseStep(SizeStep, -1); };
            sizePlus.Click += delegate { RaiseStep(SizeStep, +1); };

            Controls.AddRange(new Control[]
            {
                title, devices, colorButton, speedCaption, speedMinus, speedValue, speedPlus,
                sizeCaption, sizeMinus, sizeValue, sizePlus
            });
            SetFree(1);
        }

        private int Px(float v)
        {
            return (int)Math.Round(v * s);
        }

        private Label MakeLabel(Font font, Color color)
        {
            Label l = new Label();
            l.AutoSize = true;
            l.Font = font;
            l.ForeColor = color;
            l.BackColor = RowBg;
            return l;
        }

        private Label MakeValue(int x, int y, int w)
        {
            Label l = new Label();
            l.AutoSize = false;
            l.Size = new Size(w, Px(24));
            l.Location = new Point(x, y);
            l.TextAlign = ContentAlignment.MiddleCenter;
            l.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            l.ForeColor = Theme.TextMain;
            l.BackColor = RowBg;
            return l;
        }

        private Button MakeButton(string text, int w, int h)
        {
            Button b = new Button();
            b.Text = text;
            b.Size = new Size(w, h);
            b.FlatStyle = FlatStyle.Flat;
            b.BackColor = RowBg;
            b.ForeColor = Theme.TextMain;
            b.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            b.FlatAppearance.BorderColor = Color.FromArgb(59, 69, 102);
            b.FlatAppearance.BorderSize = 1;
            b.FlatAppearance.MouseOverBackColor = Theme.CardHover;
            b.Cursor = Cursors.Hand;
            b.Padding = new Padding(0);
            return b;
        }

        private void Raise(EventHandler h)
        {
            if (h != null) h(this, EventArgs.Empty);
        }

        private void RaiseStep(EventHandler<StepEventArgs> h, int direction)
        {
            if (h != null) h(this, new StepEventArgs(direction));
        }

        public void SetFree(int number)
        {
            free = true;
            Player = null;
            accent = Color.FromArgb(59, 69, 102);
            Height = Px(40);
            title.Text = "Usuario " + number + " — libre  ·  conectá un mouse y movelo";
            title.ForeColor = Theme.TextMuted;
            title.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            title.Location = new Point(Px(34), Px(10));
            devices.Visible = false;
            colorButton.Visible = false;
            SetSteppersVisible(false);
            Invalidate();
        }

        // Con "Velocidad general" activada, la velocidad de cada usuario queda fija en la general.
        public void SetPlayer(PlayerInfo p, string hint, bool generalSpeed, double general)
        {
            SetPlayer(p, hint);
            speedMinus.Enabled = !generalSpeed;
            speedPlus.Enabled = !generalSpeed;
            if (generalSpeed)
            {
                speedValue.Text = general.ToString("0.0") + "x";
                speedValue.ForeColor = Theme.TextMuted;
                speedCaption.Text = "General";
            }
            else
            {
                speedValue.ForeColor = Theme.TextMain;
                speedCaption.Text = "Velocidad";
            }
        }

        public void SetPlayer(PlayerInfo p, string hint)
        {
            Player = p;
            if (free)
            {
                free = false;
                Height = Px(84);
                title.Font = new Font("Segoe UI", 10.5f, FontStyle.Bold);
                title.Location = new Point(Px(34), Px(7));
                title.ForeColor = Theme.TextMain;
                devices.Visible = true;
                colorButton.Visible = true;
                SetSteppersVisible(true);
            }
            accent = p.Color;
            title.Text = "Usuario " + p.Number;
            devices.Text = string.IsNullOrEmpty(p.Devices) ? hint : p.Devices;
            colorButton.ForeColor = p.Color;
            colorButton.FlatAppearance.BorderColor = p.Color;
            speedValue.Text = p.Speed.ToString("0.0") + "x";
            sizeValue.Text = Math.Round(p.Size * 100) + "%";
            Invalidate();
        }

        private void SetSteppersVisible(bool on)
        {
            speedCaption.Visible = on;
            speedMinus.Visible = on;
            speedValue.Visible = on;
            speedPlus.Visible = on;
            sizeCaption.Visible = on;
            sizeMinus.Visible = on;
            sizeValue.Visible = on;
            sizePlus.Visible = on;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.Card);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (GraphicsPath path = Draw.Rounded(r, 8 * s))
            {
                if (!free)
                {
                    using (SolidBrush b = new SolidBrush(RowBg)) g.FillPath(b, path);
                }
                else
                {
                    using (SolidBrush b = new SolidBrush(RowBg)) g.FillPath(b, path);
                }
                using (Pen p = new Pen(accent, Math.Max(1f, 1.2f * s)))
                {
                    if (free) p.DashStyle = DashStyle.Dash;
                    g.DrawPath(p, path);
                }
            }
            float dot = 14 * s;
            RectangleF dotRect = new RectangleF(12 * s, free ? (Height - dot) / 2 : 11 * s, dot, dot);
            if (free)
            {
                using (Pen p = new Pen(accent, 1.5f * s))
                {
                    p.DashStyle = DashStyle.Dash;
                    g.DrawEllipse(p, dotRect);
                }
            }
            else
            {
                using (SolidBrush b = new SolidBrush(accent)) g.FillEllipse(b, dotRect);
            }
        }
    }

    internal sealed class StepEventArgs : EventArgs
    {
        public readonly int Direction;

        public StepEventArgs(int direction)
        {
            Direction = direction;
        }
    }
}
