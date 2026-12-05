// DualArrow - panel de control (diseño A: ancho, en dos columnas).
// Este panel corre en su propio hilo; el mouse y el teclado se leen en otro (InputHost),
// así minimizar, cerrar o mover esta ventana nunca congela los cursores.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

namespace DualArrow
{
    internal sealed class MainForm : Form
    {
        private static readonly Color Lime = Color.FromArgb(118, 255, 3);
        private static readonly Color Amber = Color.FromArgb(255, 176, 32);
        private static readonly Color OkBg = Color.FromArgb(16, 38, 26);
        private static readonly Color WarnBg = Color.FromArgb(48, 36, 10);

        private readonly float s;
        private readonly int W;          // ancho del contenido
        private InputHost host;
        private bool rawInputOk;
        private bool closing;
        private bool updating;
        private bool firstSnapshotShown;
        private Snapshot lastSnapshot;
        private UpdateInfo pendingUpdate;

        private FlowLayoutPanel root;
        private Label statusLabel;
        private Button toggleButton;
        private Button updateButton;
        private Label devicesBanner;
        private CardPanel leftCard;
        private CardPanel rightCard;
        private ToggleRow keyboardToggle;
        private ToggleRow colorsToggle;
        private ToggleRow accelToggle;
        private ToggleRow simultaneousToggle;
        private readonly List<UserRow> rows = new List<UserRow>();

        public MainForm()
        {
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero))
            {
                s = g.DpiX / 96f;
            }
            W = Px(840);

            Text = App.Name + " " + App.Version;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.None;
            Font = new Font("Segoe UI", 10f);
            BackColor = Theme.Bg;
            ForeColor = Theme.TextMain;

            Icon appIcon = LoadIcon();
            if (appIcon != null) Icon = appIcon;

            BuildUi();
            FitToScreen();
        }

        private int Px(float value)
        {
            return (int)Math.Round(value * s);
        }

        // ------------------------------------------------------------------
        // Recursos (ícono y logo van dentro del .exe)
        // ------------------------------------------------------------------

        private static Stream Resource(string name)
        {
            return Assembly.GetExecutingAssembly().GetManifestResourceStream(name);
        }

        private static Icon LoadIcon()
        {
            try
            {
                using (Stream st = Resource("DualArrow.icon.ico"))
                {
                    if (st != null) return new Icon(st);
                }
            }
            catch { }
            return null;
        }

        private static Image LoadLogo()
        {
            try
            {
                using (Stream st = Resource("DualArrow.logo.png"))
                {
                    if (st == null) return null;
                    using (Image img = Image.FromStream(st))
                    {
                        return new Bitmap(img);
                    }
                }
            }
            catch { }
            return null;
        }

        // ------------------------------------------------------------------
        // Armado del panel
        // ------------------------------------------------------------------

        private void BuildUi()
        {
            AutoScroll = true;
            root = new FlowLayoutPanel();
            root.FlowDirection = FlowDirection.TopDown;
            root.WrapContents = false;
            root.AutoSize = true;
            root.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            root.Padding = new Padding(Px(20), Px(16), Px(20), Px(14));
            root.BackColor = Theme.Bg;
            root.Location = new Point(0, 0);
            Controls.Add(root);

            root.Controls.Add(BuildHeader());

            updateButton = new Button();
            updateButton.Visible = false;
            updateButton.FlatStyle = FlatStyle.Flat;
            updateButton.BackColor = Color.FromArgb(10, 42, 51);
            updateButton.ForeColor = Theme.Cyan;
            updateButton.FlatAppearance.BorderColor = Theme.Cyan;
            updateButton.FlatAppearance.BorderSize = Math.Max(1, Px(1.5f));
            updateButton.Font = new Font("Segoe UI", 10f, FontStyle.Bold);
            updateButton.Size = new Size(W, Px(38));
            updateButton.Margin = new Padding(0, Px(10), 0, 0);
            updateButton.Cursor = Cursors.Hand;
            updateButton.Click += delegate { StartUpdate(); };
            root.Controls.Add(updateButton);

            devicesBanner = new Label();
            devicesBanner.AutoSize = true;
            devicesBanner.MinimumSize = new Size(W, 0);
            devicesBanner.MaximumSize = new Size(W, 0);
            devicesBanner.Padding = new Padding(Px(12), Px(9), Px(12), Px(9));
            devicesBanner.Margin = new Padding(0, Px(12), 0, Px(12));
            devicesBanner.Font = new Font("Segoe UI", 10f, FontStyle.Bold);
            devicesBanner.Text = "Buscando mouse y teclados...";
            devicesBanner.BackColor = Theme.Card;
            root.Controls.Add(devicesBanner);

            FlowLayoutPanel columns = new FlowLayoutPanel();
            columns.FlowDirection = FlowDirection.LeftToRight;
            columns.WrapContents = false;
            columns.AutoSize = true;
            columns.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            columns.Margin = new Padding(0);
            int cardW = (W - Px(16)) / 2;
            int innerW = cardW - Px(28);

            // ---- Columna izquierda: controles
            leftCard = new CardPanel(s, cardW);
            leftCard.Margin = new Padding(0, 0, Px(16), 0);
            leftCard.Content.Controls.Add(SectionTitle("CONTROLES"));
            keyboardToggle = new ToggleRow("Teclado doble", "Un teclado para cada usuario", false, s, innerW);
            keyboardToggle.CheckedChanged += delegate
            {
                if (updating) return;
                bool on = keyboardToggle.Checked;
                OnInput(delegate { host.Engine.SetKeyboardMode(on); });
            };
            colorsToggle = new ToggleRow("Colores fijos", "Oculta la flecha blanca de Windows", true, s, innerW);
            colorsToggle.CheckedChanged += delegate
            {
                bool on = colorsToggle.Checked;
                OnInput(delegate { host.Engine.OwnColors = on; });
            };
            accelToggle = new ToggleRow("Aceleración", "Más rápido al mover fuerte", true, s, innerW);
            accelToggle.CheckedChanged += delegate
            {
                bool on = accelToggle.Checked;
                OnInput(delegate { host.Engine.Acceleration = on; });
            };
            simultaneousToggle = new ToggleRow("Modo Simultáneo  (experimental)",
                "Clics y arrastres a la vez, en ventanas distintas", false, s, innerW);
            simultaneousToggle.CheckedChanged += delegate
            {
                bool on = simultaneousToggle.Checked;
                OnInput(delegate { host.Engine.SimultaneousMode = on; });
            };
            leftCard.Content.Controls.Add(keyboardToggle);
            leftCard.Content.Controls.Add(colorsToggle);
            leftCard.Content.Controls.Add(accelToggle);
            leftCard.Content.Controls.Add(simultaneousToggle);

            Label simultaneousHelp = new Label();
            simultaneousHelp.AutoSize = true;
            simultaneousHelp.MaximumSize = new Size(innerW, 0);
            simultaneousHelp.Margin = new Padding(Px(68), 0, 0, Px(6));
            simultaneousHelp.ForeColor = Theme.TextMuted;
            simultaneousHelp.Font = new Font("Segoe UI", 8.5f);
            simultaneousHelp.Text = "Funciona con muchos programas (Paint, Bloc de notas, Excel...). " +
                                    "Algunos, como los navegadores, pueden ignorarlo.";
            leftCard.Content.Controls.Add(simultaneousHelp);

            Button devicesButton = MakeButton("Ver dispositivos detectados", Theme.Cyan);
            devicesButton.Margin = new Padding(0, Px(6), 0, 0);
            devicesButton.Click += delegate { ShowDevices(); };
            leftCard.Content.Controls.Add(devicesButton);
            columns.Controls.Add(leftCard);

            // ---- Columna derecha: usuarios
            rightCard = new CardPanel(s, cardW);
            rightCard.Margin = new Padding(0);
            rightCard.Content.Controls.Add(SectionTitle("USUARIOS"));
            for (int i = 0; i < Engine.MaxUsers; i++)
            {
                UserRow row = new UserRow(s, innerW);
                row.SetFree(i + 1);
                row.ColorClicked += delegate(object sender, EventArgs e) { ChooseColor((UserRow)sender); };
                row.SpeedStep += delegate(object sender, StepEventArgs e) { StepSpeed((UserRow)sender, e.Direction); };
                row.SizeStep += delegate(object sender, StepEventArgs e) { StepSize((UserRow)sender, e.Direction); };
                rows.Add(row);
                rightCard.Content.Controls.Add(row);
            }
            Button resetButton = MakeButton("Volver a asignar mouse y teclados", Theme.Pink);
            resetButton.Margin = new Padding(0, Px(6), 0, 0);
            resetButton.Click += delegate { OnInput(delegate { host.Engine.ResetAssignments(); }); };
            rightCard.Content.Controls.Add(resetButton);
            columns.Controls.Add(rightCard);
            root.Controls.Add(columns);

            // ---- Pie: emergencia
            Label footer = new Label();
            footer.AutoSize = true;
            footer.Margin = new Padding(0, Px(12), 0, 0);
            footer.ForeColor = Theme.TextMuted;
            footer.Font = new Font("Segoe UI", 9f);
            footer.Text = "EMERGENCIA:  Ctrl + Alt + Esc  cierra DualArrow y todo vuelve a la normalidad.";
            root.Controls.Add(footer);
        }

        private Control BuildHeader()
        {
            Panel header = new Panel();
            header.Size = new Size(W, Px(62));
            header.Margin = new Padding(0);
            header.BackColor = Theme.Bg;

            Image logo = LoadLogo();
            int textX = 0;
            if (logo != null)
            {
                PictureBox pic = new PictureBox();
                pic.Image = logo;
                pic.SizeMode = PictureBoxSizeMode.Zoom;
                pic.Size = new Size(Px(58), Px(58));
                pic.Location = new Point(0, Px(2));
                header.Controls.Add(pic);
                textX = Px(72);
            }

            Label title = new Label();
            title.AutoSize = true;
            title.Text = "DUALARROW";
            title.Font = new Font("Segoe UI", 19f, FontStyle.Bold);
            title.ForeColor = Theme.Cyan;
            title.Location = new Point(textX - Px(3), 0);
            header.Controls.Add(title);

            Label subtitle = new Label();
            subtitle.AutoSize = true;
            subtitle.Text = "MULTI-CURSOR  ·  v" + App.Version;
            subtitle.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
            subtitle.ForeColor = Theme.Pink;
            subtitle.Location = new Point(title.Left + title.PreferredWidth + Px(6), Px(12));
            header.Controls.Add(subtitle);

            Label tagline = new Label();
            tagline.AutoSize = true;
            tagline.Text = "Jugá o trabajá en equipo: hasta 4 mouse y 4 teclados en una misma PC.";
            tagline.Font = new Font("Segoe UI", 9.5f);
            tagline.ForeColor = Theme.TextMuted;
            tagline.Location = new Point(textX, Px(38));
            header.Controls.Add(tagline);

            toggleButton = MakeButton("PAUSAR", Theme.Cyan);
            toggleButton.AutoSize = false;
            toggleButton.Size = new Size(Px(120), Px(38));
            toggleButton.Font = new Font("Segoe UI", 10f, FontStyle.Bold);
            toggleButton.Location = new Point(W - Px(120), Px(10));
            toggleButton.Click += delegate
            {
                bool ok = rawInputOk;
                OnInput(delegate
                {
                    if (host.Engine.Enabled) host.Engine.Disable();
                    else if (ok) host.Engine.Enable();
                });
            };
            header.Controls.Add(toggleButton);

            statusLabel = new Label();
            statusLabel.AutoSize = false;
            statusLabel.Size = new Size(Px(120), Px(38));
            statusLabel.TextAlign = ContentAlignment.MiddleRight;
            statusLabel.Font = new Font("Segoe UI", 11f, FontStyle.Bold);
            statusLabel.Location = new Point(W - Px(120) - Px(130), Px(10));
            header.Controls.Add(statusLabel);
            return header;
        }

        private Label SectionTitle(string text)
        {
            Label l = new Label();
            l.AutoSize = true;
            l.Text = text;
            l.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
            l.ForeColor = Theme.Cyan;
            l.BackColor = Theme.Card;
            l.Margin = new Padding(0, 0, 0, Px(6));
            return l;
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
            b.FlatAppearance.MouseDownBackColor = Theme.CardHover;
            b.Padding = new Padding(Px(8), Px(3), Px(8), Px(3));
            b.Cursor = Cursors.Hand;
            return b;
        }

        // Ajusta la ventana al contenido; si la pantalla es chica, aparece una barra para desplazar.
        private void FitToScreen()
        {
            Size want = root.PreferredSize;
            Rectangle area = IsHandleCreated ? Screen.FromControl(this).WorkingArea : Screen.PrimaryScreen.WorkingArea;
            int chrome = Height - ClientSize.Height;
            int maxClientH = area.Height - chrome - Px(10);
            if (want.Height > maxClientH)
                ClientSize = new Size(want.Width + SystemInformation.VerticalScrollBarWidth, maxClientH);
            else
                ClientSize = want;
        }

        // ------------------------------------------------------------------
        // Comunicación con el hilo de entrada
        // ------------------------------------------------------------------

        private void OnInput(MethodInvoker action)
        {
            if (host == null) return;
            try
            {
                host.BeginInvoke(action);
            }
            catch { }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Theme.DarkTitleBar(Handle);
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);

            host = InputHost.StartThread(s);
            if (host == null)
            {
                MessageBox.Show(this, "No se pudo iniciar la lectura de los mouse.", App.Name,
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            rawInputOk = host.RawInputOk;

            bool accel = accelToggle.Checked;
            bool own = colorsToggle.Checked;
            host.Invoke(new MethodInvoker(delegate
            {
                host.Engine.Acceleration = accel;
                host.Engine.OwnColors = own;
                host.Engine.Changed += delegate { RequestRefresh(); };
                host.Engine.Warning += ShowWarningLater;
            }));

            Hooks.EmergencyExit = delegate
            {
                try
                {
                    BeginInvoke(new MethodInvoker(Close));
                }
                catch { }
            };
            Hooks.Start();

            if (!rawInputOk)
            {
                MessageBox.Show(this, "Windows no permitió leer los mouse por separado (Raw Input). " +
                    "La app queda en pausa.", App.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            else if (!Hooks.Installed)
            {
                MessageBox.Show(this, "Windows no permitió instalar el control del mouse (hook). " +
                    "Puede ser el antivirus. La app queda en pausa.", App.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            else
            {
                host.Invoke(new MethodInvoker(host.Engine.Enable));
            }
            RefreshUi();

            // ¿Hay una versión nueva en GitHub?
            Updater.CheckAsync(delegate(UpdateInfo info)
            {
                try
                {
                    BeginInvoke(new MethodInvoker(delegate { ShowUpdate(info); }));
                }
                catch { }
            });
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            closing = true;
            Hooks.BlockMouse = false;
            Hooks.BlockKeyboard = false;
            if (host != null) host.StopThread();
            Hooks.Stop();
            SystemCursor.Restore();
            base.OnFormClosing(e);
        }

        private void RequestRefresh()
        {
            if (closing || !IsHandleCreated) return;
            try
            {
                BeginInvoke(new MethodInvoker(RefreshUi));
            }
            catch { }
        }

        // ------------------------------------------------------------------
        // Actualizar el panel con el estado actual
        // ------------------------------------------------------------------

        private void RefreshUi()
        {
            if (closing || IsDisposed || host == null) return;
            Snapshot snap;
            try
            {
                snap = (Snapshot)host.Invoke(new Func<Snapshot>(host.Engine.TakeSnapshot));
            }
            catch
            {
                return;
            }
            lastSnapshot = snap;

            updating = true;
            if (snap.Enabled)
            {
                statusLabel.Text = "● ACTIVO";
                statusLabel.ForeColor = Lime;
                toggleButton.Text = "PAUSAR";
            }
            else
            {
                statusLabel.Text = "● EN PAUSA";
                statusLabel.ForeColor = Theme.TextMuted;
                toggleButton.Text = "ACTIVAR";
            }
            toggleButton.Enabled = rawInputOk && Hooks.Installed;
            keyboardToggle.Checked = snap.KeyboardMode;
            simultaneousToggle.Checked = snap.Simultaneous;
            updating = false;

            UpdateDevicesBanner(snap);

            string hint = snap.KeyboardMode ? "Mové tu mouse y tocá una tecla de tu teclado" : "";
            for (int i = 0; i < rows.Count; i++)
            {
                if (i < snap.Players.Count) rows[i].SetPlayer(snap.Players[i], hint);
                else rows[i].SetFree(i + 1);
            }
            FitToScreen();

            // Apenas abre: si hay menos de 2 mouse, se lo decimos con un cartel.
            if (!firstSnapshotShown)
            {
                firstSnapshotShown = true;
                if (snap.ExternalMice < 2)
                {
                    string msg = MiceMessage(snap);
                    BeginInvoke(new MethodInvoker(delegate
                    {
                        if (!closing) MessageBox.Show(this, msg, App.Name, MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }));
                }
            }
        }

        private static string MiceMessage(Snapshot snap)
        {
            string pad = snap.IntegratedPointers > 0
                ? "\n(El touchpad de la notebook no cuenta como cursor aparte)."
                : "";
            if (snap.ExternalMice == 0)
                return "No hay ningún mouse conectado.\nConectá 2 mouse (USB o inalámbricos) para disfrutar de DualArrow." + pad;
            if (snap.ExternalMice == 1)
                return "Hay 1 mouse conectado.\nConectá otro mouse para disfrutar de las funciones de DualArrow." + pad;
            return "";
        }

        private void UpdateDevicesBanner(Snapshot snap)
        {
            int max = Engine.MaxUsers;
            string counts = "Mouse: " + snap.ExternalMice + " de " + max + "   ·   Teclados: " + snap.Keyboards + " de " + max +
                            (snap.IntegratedPointers > 0 ? "   ·   Touchpad: " + snap.IntegratedPointers : "");
            if (snap.ExternalMice > max || snap.Keyboards > max)
            {
                devicesBanner.Text = "⚠  " + counts + "\nDualArrow admite hasta " + max + " mouse y " + max +
                                     " teclados. Los que sobran se suman al usuario " + max + ".";
                devicesBanner.ForeColor = Amber;
                devicesBanner.BackColor = WarnBg;
            }
            else if (snap.ExternalMice >= 2)
            {
                devicesBanner.Text = "✔  Listo.   " + counts + "\nMové cada mouse para asignarlo.";
                devicesBanner.ForeColor = Lime;
                devicesBanner.BackColor = OkBg;
            }
            else
            {
                devicesBanner.Text = "⚠  " + counts + "\n" + MiceMessage(snap).Replace("\n(", " (").Replace("\n", " ");
                devicesBanner.ForeColor = Amber;
                devicesBanner.BackColor = WarnBg;
            }
        }

        // ------------------------------------------------------------------
        // Acciones de cada usuario
        // ------------------------------------------------------------------

        private void ChooseColor(UserRow row)
        {
            PlayerInfo p = row.Player;
            if (p == null) return;
            using (PaletteForm palette = new PaletteForm(p.Number, p.Color, s, Icon))
            {
                if (palette.ShowDialog(this) == DialogResult.OK)
                {
                    User target = p.Ref;
                    Color chosen = palette.SelectedColor;
                    OnInput(delegate { host.Engine.SetUserColor(target, chosen); });
                }
            }
        }

        private void StepSpeed(UserRow row, int direction)
        {
            PlayerInfo p = row.Player;
            if (p == null) return;
            User target = p.Ref;
            double value = p.Speed + 0.1 * direction;
            OnInput(delegate { host.Engine.SetUserSpeed(target, value); });
        }

        private void StepSize(UserRow row, int direction)
        {
            PlayerInfo p = row.Player;
            if (p == null) return;
            User target = p.Ref;
            double value = p.Size + 0.25 * direction;
            OnInput(delegate { host.Engine.SetUserSize(target, value); });
        }

        private void ShowDevices()
        {
            List<string> report = lastSnapshot != null ? lastSnapshot.DeviceReport : new List<string>();
            using (DevicesForm form = new DevicesForm(report, s, Icon))
            {
                form.ShowDialog(this);
            }
        }

        // ------------------------------------------------------------------
        // Actualizaciones
        // ------------------------------------------------------------------

        private void ShowUpdate(UpdateInfo info)
        {
            if (closing) return;
            pendingUpdate = info;
            updateButton.Text = "⬆  Nueva versión " + info.Tag + " disponible  —  tocá para actualizar";
            updateButton.Visible = true;
            FitToScreen();
        }

        private void StartUpdate()
        {
            UpdateInfo info = pendingUpdate;
            if (info == null) return;
            DialogResult answer = MessageBox.Show(this,
                "Se va a descargar e instalar DualArrow " + info.Tag + ".\n" +
                "La app se cierra y se vuelve a abrir sola en unos segundos.\n\n¿Actualizar ahora?",
                App.Name, MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (answer != DialogResult.Yes) return;

            updateButton.Enabled = false;
            updateButton.Text = "Descargando " + info.Tag + "...";
            Thread t = new Thread(delegate()
            {
                string error = Updater.DownloadAndInstall(info);
                try
                {
                    BeginInvoke(new MethodInvoker(delegate
                    {
                        if (error == null)
                        {
                            Close();
                        }
                        else
                        {
                            updateButton.Enabled = true;
                            updateButton.Text = "⬆  Nueva versión " + info.Tag + " disponible  —  tocá para actualizar";
                            MessageBox.Show(this, "No se pudo actualizar:\n\n" + error, App.Name,
                                MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        }
                    }));
                }
                catch { }
            });
            t.IsBackground = true;
            t.Start();
        }

        private void ShowWarningLater(string text)
        {
            if (closing) return;
            try
            {
                BeginInvoke(new MethodInvoker(delegate
                {
                    if (!closing) MessageBox.Show(this, text, App.Name, MessageBoxButtons.OK, MessageBoxIcon.Information);
                }));
            }
            catch { }
        }
    }
}
