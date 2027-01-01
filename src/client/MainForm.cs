using System;
using System.ComponentModel;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace NetKbd
{
    sealed class MainForm : Form
    {
        readonly TextBox hostBox = new TextBox { Location = new Point(12, 30), Width = 180 };
        readonly TextBox userBox = new TextBox { Location = new Point(200, 30), Width = 80 };
        readonly TextBox portBox = new TextBox { Location = new Point(288, 30), Width = 50, MaxLength = 5 };
        readonly Button button = new Button { Location = new Point(350, 28), Size = new Size(98, 27) };
        readonly Label status = new Label
        {
            Location = new Point(12, 68), Size = new Size(436, 110),
            TextAlign = ContentAlignment.MiddleCenter, ForeColor = Color.White,
            Font = new Font("Segoe UI", 13f, FontStyle.Bold)
        };
        readonly Label info = new Label { Location = new Point(12, 186), Size = new Size(436, 36) };
        readonly Timer focusTimer = new Timer { Interval = 200 };
        readonly KeyCapture capture;

        Link link;
        bool ready;
        bool hotkey;

        public MainForm()
        {
            Text = "NetKbd – klávesnice pro MiSTer";
            Font = new Font("Segoe UI", 9f);
            ClientSize = new Size(460, 230);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            Controls.AddRange(new Control[]
            {
                Caption("Adresa", hostBox), Caption("Uživatel", userBox), Caption("Port", portBox),
                hostBox, userBox, portBox, button, status, info
            });
            AcceptButton = button;

            Settings settings = Settings.Load();
            hostBox.Text = settings.Host;
            userBox.Text = settings.User;
            portBox.Text = settings.Port;
            button.Click += delegate { if (link == null) Connect(); else Disconnect(); };

            capture = new KeyCapture(
                delegate(ushort code, bool down) { if (link != null) link.SendKey(code, down); },
                delegate { if (link != null) link.ReleaseAll(); },
                delegate { BeginInvoke(new Action(delegate { WindowState = FormWindowState.Minimized; })); });

            Shown += delegate { Connect(); };
            Activated += delegate { UpdateCapture(); };
            Deactivate += delegate { capture.Stop(); ShowState(); };

            // Locking the PC or Ctrl+Alt+Del switches the desktop without a Deactivate event.
            focusTimer.Tick += delegate { UpdateCapture(); };
            focusTimer.Start();

            ShowState();
        }

        void Connect()
        {
            var settings = new Settings { Host = hostBox.Text.Trim(), User = userBox.Text.Trim(), Port = portBox.Text.Trim() };
            string problem = settings.Validate();
            if (problem != null)
            {
                info.Text = problem;
                return;
            }
            string note = settings.Save() ? "" : "Nastavení nelze uložit, soubor ini je jen pro čtení.";

            var l = new Link();
            l.Ready += delegate { OnUi(l, delegate { ready = true; UpdateCapture(); }); };
            l.Latency += delegate(double ms) { OnUi(l, delegate { info.Text = "Odezva sítě: " + ms.ToString("0.0") + " ms\n" + note; }); };
            l.Closed += delegate(string error) { OnUi(l, delegate { Drop(error); }); };

            info.Text = note;
            AllowSetForegroundWindow(-1); // lets the password dialog come to the front
            try { l.Open(settings); }
            catch (Win32Exception e)
            {
                info.Text = "Nelze spustit ssh.exe: " + e.Message;
                return;
            }
            link = l;
            ShowState();
        }

        void Disconnect()
        {
            capture.Stop();
            link.Close();
            Drop(null);
        }

        void Drop(string error)
        {
            capture.Stop();
            link = null;
            ready = false;
            info.Text = error ?? "";
            ShowState();
            if (error != null)
            {
                hostBox.Focus();
                hostBox.SelectAll();
            }
        }

        /// <summary>Runs the action on the UI thread unless the connection has been replaced meanwhile.</summary>
        void OnUi(Link source, Action action)
        {
            try { BeginInvoke(new Action(delegate { if (link == source) action(); })); }
            catch (InvalidOperationException) { } // the window is already closed
        }

        void UpdateCapture()
        {
            // A minimized window can still be the foreground one.
            bool want = ready && WindowState != FormWindowState.Minimized && GetForegroundWindow() == Handle;
            if (want == capture.Active) { ShowState(); return; }
            if (want) capture.Start(); else capture.Stop();
            ShowState();
        }

        void ShowState()
        {
            hostBox.Enabled = userBox.Enabled = portBox.Enabled = link == null;
            button.Text = link == null ? "Připojit" : "Odpojit";

            if (link == null) SetStatus("Nepřipojeno", Color.DimGray);
            else if (!ready) SetStatus("Připojuji…", Color.DimGray);
            else if (capture.Active) SetStatus("Klávesnice ovládá MiSTer\n\nzpět: " + (hotkey ? "Ctrl+Alt+Home" : "Ctrl+Alt+Home nebo myš"), Color.ForestGreen);
            else SetStatus("Klávesnice ovládá PC\n\n" + (hotkey ? "přepnout: Ctrl+Alt+Home" : "přepnout: klikněte do okna"), Color.DarkOrange);
        }

        static Label Caption(string text, Control box)
        {
            return new Label { Text = text, Location = new Point(box.Left - 3, 11), AutoSize = true };
        }

        void SetStatus(string text, Color color)
        {
            if (status.Text != text) status.Text = text;
            status.BackColor = color;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            hotkey = RegisterHotKey(Handle, 1, MOD_ALT | MOD_CONTROL | MOD_NOREPEAT, (uint)Keys.Home);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_HOTKEY)
            {
                if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
                Activate();
            }
            base.WndProc(ref m);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            focusTimer.Stop();
            if (link != null) Disconnect();
            base.OnFormClosed(e);
        }

        const int WM_HOTKEY = 0x0312;
        const uint MOD_ALT = 1, MOD_CONTROL = 2, MOD_NOREPEAT = 0x4000;

        [DllImport("user32.dll")]
        static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")]
        static extern bool AllowSetForegroundWindow(int processId);
        [DllImport("user32.dll")]
        static extern bool RegisterHotKey(IntPtr hWnd, int id, uint modifiers, uint vk);
    }
}
