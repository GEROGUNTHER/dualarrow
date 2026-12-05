// DualArrow - ventana "Ver dispositivos": lista lo que Windows informa y cómo lo cuenta DualArrow.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Text;
using System.Windows.Forms;

namespace DualArrow
{
    internal sealed class DevicesForm : Form
    {
        public DevicesForm(List<string> report, float s, Icon icon)
        {
            Text = "Dispositivos detectados";
            FormBorderStyle = FormBorderStyle.Sizable;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Theme.Bg;
            ForeColor = Theme.TextMain;
            Font = new Font("Segoe UI", 10f);
            ClientSize = new Size((int)(640 * s), (int)(420 * s));
            if (icon != null) Icon = icon;

            Label intro = new Label();
            intro.Dock = DockStyle.Top;
            intro.Height = (int)(52 * s);
            intro.Padding = new Padding((int)(12 * s), (int)(8 * s), (int)(12 * s), 0);
            intro.ForeColor = Theme.TextMuted;
            intro.Text = "Esto es lo que Windows informa. Si el conteo no coincide con lo que tenés conectado, " +
                         "sacá una captura de esta ventana y mandásela a Claude.";

            TextBox box = new TextBox();
            box.Multiline = true;
            box.ReadOnly = true;
            box.ScrollBars = ScrollBars.Both;
            box.WordWrap = false;
            box.Dock = DockStyle.Fill;
            box.BackColor = Theme.Card;
            box.ForeColor = Theme.TextMain;
            box.BorderStyle = BorderStyle.None;
            box.Font = new Font("Consolas", 9.5f);
            StringBuilder sb = new StringBuilder();
            if (report.Count == 0) sb.Append("(Windows no informó ningún mouse ni teclado)");
            foreach (string line in report) sb.Append(line.Replace("\n", "\r\n")).Append("\r\n\r\n");
            box.Text = sb.ToString();

            Button close = new Button();
            close.Text = "Cerrar";
            close.Dock = DockStyle.Bottom;
            close.Height = (int)(38 * s);
            close.FlatStyle = FlatStyle.Flat;
            close.BackColor = Theme.Card;
            close.FlatAppearance.BorderColor = Theme.Cyan;
            close.Click += delegate { Close(); };
            CancelButton = close;

            Controls.Add(box);
            Controls.Add(close);
            Controls.Add(intro);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Theme.DarkTitleBar(Handle);
        }
    }
}
