// DualArrow - paleta de colores para que cada jugador elija el color de su flecha.
using System;
using System.Drawing;
using System.Windows.Forms;

namespace DualArrow
{
    internal static class Theme
    {
        public static readonly Color Bg = Color.FromArgb(11, 14, 23);
        public static readonly Color Card = Color.FromArgb(20, 26, 43);
        public static readonly Color CardHover = Color.FromArgb(32, 41, 66);
        public static readonly Color TextMain = Color.FromArgb(230, 234, 242);
        public static readonly Color TextMuted = Color.FromArgb(139, 147, 167);
        public static readonly Color Cyan = Color.FromArgb(0, 229, 255);
        public static readonly Color Pink = Color.FromArgb(255, 45, 149);

        // Barra de título oscura con borde neón (Windows 11; en otras versiones se ignora).
        public static void DarkTitleBar(IntPtr hwnd)
        {
            try
            {
                int on = 1;
                Native.DwmSetWindowAttribute(hwnd, 20, ref on, 4);          // modo oscuro
                int caption = ToColorRef(Bg);
                Native.DwmSetWindowAttribute(hwnd, 35, ref caption, 4);     // color de la barra
                int border = ToColorRef(Cyan);
                Native.DwmSetWindowAttribute(hwnd, 34, ref border, 4);      // borde neón
                int text = ToColorRef(TextMain);
                Native.DwmSetWindowAttribute(hwnd, 36, ref text, 4);        // texto del título
            }
            catch { }
        }

        private static int ToColorRef(Color c)
        {
            return c.R | (c.G << 8) | (c.B << 16);
        }
    }

    internal sealed class PaletteForm : Form
    {
        private static readonly Color[] Swatches =
        {
            Color.FromArgb(0, 229, 255),   Color.FromArgb(255, 45, 149),  Color.FromArgb(118, 255, 3),   Color.FromArgb(255, 214, 0),
            Color.FromArgb(255, 109, 0),   Color.FromArgb(255, 23, 68),   Color.FromArgb(213, 0, 249),   Color.FromArgb(124, 77, 255),
            Color.FromArgb(41, 121, 255),  Color.FromArgb(29, 233, 182),  Color.FromArgb(0, 230, 118),   Color.FromArgb(245, 245, 245),
            Color.FromArgb(255, 196, 0),   Color.FromArgb(255, 82, 82),   Color.FromArgb(128, 216, 255), Color.FromArgb(224, 64, 251)
        };

        public Color SelectedColor;
        private readonly float s;

        public PaletteForm(int player, Color current, float scale, Icon icon)
        {
            s = scale;
            SelectedColor = current;
            Text = "Jugador " + player + "  ·  elegí tu color";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.None;
            Font = new Font("Segoe UI", 10f);
            BackColor = Theme.Bg;
            ForeColor = Theme.TextMain;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            if (icon != null) Icon = icon;

            FlowLayoutPanel root = new FlowLayoutPanel();
            root.FlowDirection = FlowDirection.TopDown;
            root.WrapContents = false;
            root.AutoSize = true;
            root.Padding = new Padding(Px(16), Px(12), Px(16), Px(14));
            Controls.Add(root);

            Label title = new Label();
            title.AutoSize = true;
            title.Text = "PALETA NEÓN";
            title.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            title.ForeColor = Theme.Cyan;
            title.Margin = new Padding(0, 0, 0, Px(8));
            root.Controls.Add(title);

            int swatch = Px(42);
            int gap = Px(4);
            FlowLayoutPanel grid = new FlowLayoutPanel();
            grid.FlowDirection = FlowDirection.LeftToRight;
            grid.WrapContents = true;
            grid.AutoSize = true;
            grid.MaximumSize = new Size(4 * (swatch + 2 * gap), 0);
            root.Controls.Add(grid);

            foreach (Color c in Swatches)
            {
                Color pick = c;
                bool isCurrent = c.R == current.R && c.G == current.G && c.B == current.B;
                Button b = new Button();
                b.FlatStyle = FlatStyle.Flat;
                b.BackColor = c;
                b.FlatAppearance.MouseOverBackColor = c;
                b.FlatAppearance.MouseDownBackColor = c;
                b.FlatAppearance.BorderColor = isCurrent ? Color.White : Theme.Card;
                b.FlatAppearance.BorderSize = isCurrent ? Math.Max(2, Px(3)) : Math.Max(1, Px(2));
                b.Size = new Size(swatch, swatch);
                b.Margin = new Padding(gap);
                b.Cursor = Cursors.Hand;
                b.Click += delegate
                {
                    SelectedColor = pick;
                    DialogResult = DialogResult.OK;
                };
                grid.Controls.Add(b);
            }

            FlowLayoutPanel buttons = new FlowLayoutPanel();
            buttons.FlowDirection = FlowDirection.LeftToRight;
            buttons.AutoSize = true;
            buttons.Margin = new Padding(0, Px(10), 0, 0);
            root.Controls.Add(buttons);

            Button more = MakeButton("Más colores...", Theme.Cyan);
            more.Click += delegate
            {
                using (ColorDialog dialog = new ColorDialog())
                {
                    dialog.Color = SelectedColor;
                    dialog.FullOpen = true;
                    dialog.AnyColor = true;
                    if (dialog.ShowDialog(this) == DialogResult.OK)
                    {
                        SelectedColor = dialog.Color;
                        DialogResult = DialogResult.OK;
                    }
                }
            };
            buttons.Controls.Add(more);

            Button cancel = MakeButton("Cancelar", Theme.Pink);
            cancel.Click += delegate { DialogResult = DialogResult.Cancel; };
            buttons.Controls.Add(cancel);
            CancelButton = cancel;
        }

        private int Px(float value)
        {
            return (int)Math.Round(value * s);
        }

        private Button MakeButton(string text, Color accent)
        {
            Button b = new Button();
            b.AutoSize = true;
            b.Text = text;
            b.FlatStyle = FlatStyle.Flat;
            b.BackColor = Theme.Card;
            b.ForeColor = Theme.TextMain;
            b.FlatAppearance.BorderColor = accent;
            b.FlatAppearance.BorderSize = Math.Max(1, Px(1.5f));
            b.FlatAppearance.MouseOverBackColor = Theme.CardHover;
            b.Padding = new Padding(Px(6), Px(2), Px(6), Px(2));
            b.Margin = new Padding(0, 0, Px(8), 0);
            b.Cursor = Cursors.Hand;
            return b;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Theme.DarkTitleBar(Handle);
        }
    }
}
