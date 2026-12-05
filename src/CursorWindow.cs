// DualArrow - la flechita de color de cada usuario.
// Es una ventanita transparente, siempre encima y "atravesable" por los clics.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace DualArrow
{
    internal sealed class CursorWindow : Form
    {
        private static readonly Color KeyColor = Color.FromArgb(255, 0, 255); // color que Windows vuelve transparente

        private Color color;
        private readonly int number;
        private readonly float baseScale;
        private float s;
        private Font font;
        public bool Compact; // true = solo el circulito con el numero (para el usuario que tiene la flecha real)

        public CursorWindow(Color color, int number, float scale, double sizeFactor)
        {
            this.color = SafeColor(color);
            this.number = number;
            baseScale = scale;
            s = scale * (float)sizeFactor;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = KeyColor;
            TransparencyKey = KeyColor;
            TopMost = true;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            ApplySize();
        }

        // Tamaño propio del cursor: 1.0 = normal, 2.0 = el doble, etc.
        public void SetSizeFactor(double sizeFactor)
        {
            s = baseScale * (float)sizeFactor;
            ApplySize();
            Invalidate();
        }

        private void ApplySize()
        {
            int size = (int)Math.Ceiling(32 * s);
            Size = new Size(size, size);
            Font old = font;
            font = new Font("Segoe UI", 9f * s, FontStyle.Bold, GraphicsUnit.Pixel);
            if (old != null) old.Dispose();
        }

        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= Native.WS_EX_LAYERED | Native.WS_EX_TRANSPARENT | Native.WS_EX_TOOLWINDOW |
                              Native.WS_EX_NOACTIVATE | Native.WS_EX_TOPMOST;
                return cp;
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_NCHITTEST)
            {
                m.Result = new IntPtr(Native.HTTRANSPARENT);
                return;
            }
            base.WndProc(ref m);
        }

        public void SetColor(Color c)
        {
            color = SafeColor(c);
            Invalidate();
        }

        // El rosa exacto (255,0,255) es el color "invisible" de la ventana: lo corremos un poquito.
        public static Color SafeColor(Color c)
        {
            if (c.R == KeyColor.R && c.G == KeyColor.G && c.B == KeyColor.B) return Color.FromArgb(254, 0, 254);
            return Color.FromArgb(255, c.R, c.G, c.B);
        }

        // Borde blanco para colores oscuros, borde negro para colores claros (para que siempre se vea).
        private Color BorderColor()
        {
            return color.GetBrightness() > 0.75f ? Color.Black : Color.White;
        }

        // (x, y) = punta de la flecha
        public void MoveTo(int x, int y)
        {
            int offset = (int)Math.Round(s);
            Native.SetWindowPos(Handle, Native.HWND_TOPMOST, x - offset, y - offset, 0, 0,
                Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | Native.SWP_NOOWNERZORDER);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            // Sin suavizado: con transparencia por color, los bordes suavizados se verían rosados.
            g.SmoothingMode = SmoothingMode.None;
            g.TextRenderingHint = TextRenderingHint.SingleBitPerPixelGridFit;
            g.Clear(KeyColor);

            if (!Compact)
            {
                PointF[] arrow =
                {
                    P(1, 1), P(1, 19), P(5.5f, 15), P(8.5f, 22), P(11.5f, 20.8f), P(8.6f, 14), P(14, 14)
                };
                using (SolidBrush fill = new SolidBrush(color))
                {
                    g.FillPolygon(fill, arrow);
                }
                using (Pen border = new Pen(BorderColor(), Math.Max(1f, 1.5f * s)))
                {
                    g.DrawPolygon(border, arrow);
                }
            }

            // Circulito con el número del usuario
            RectangleF badge = new RectangleF(16 * s, 17 * s, 13 * s, 13 * s);
            using (SolidBrush fill = new SolidBrush(color))
            {
                g.FillEllipse(fill, badge);
            }
            using (Pen border = new Pen(BorderColor(), Math.Max(1f, 1.2f * s)))
            {
                g.DrawEllipse(border, badge);
            }
            using (StringFormat center = new StringFormat())
            {
                center.Alignment = StringAlignment.Center;
                center.LineAlignment = StringAlignment.Center;
                g.DrawString(number.ToString(), font, BorderColor() == Color.Black ? Brushes.Black : Brushes.White, badge, center);
            }
        }

        private PointF P(float x, float y)
        {
            return new PointF(x * s, y * s);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) font.Dispose();
            base.Dispose(disposing);
        }
    }
}
