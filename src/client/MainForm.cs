using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Net;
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

        // After a lost connection: every 300 ms for 15 s, then every second for a minute.
        const int FastSeconds = 15, FastPeriod = 300;
        const int SlowSeconds = 60, SlowPeriod = 1000;
        readonly Timer reconnectTimer = new Timer();
        readonly Stopwatch lost = new Stopwatch();    // runs from the loss until the next success
        readonly Stopwatch attempt = new Stopwatch(); // runs from the start of the last attempt

        Link link;
        Settings target;     // what the last click on Connect asked for
        string note;
        bool established;    // target has already worked, so its loss is probably temporary
        bool waiting;        // between two attempts
        IPEndPoint address;  // where the MiSTer was last reached
        string reason;       // why the connection was lost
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

            Settings settings = Settings.Load();
            hostBox.Text = settings.Host;
            userBox.Text = settings.User;
            portBox.Text = settings.Port;
            button.Click += delegate { if (Busy) Disconnect(); else Connect(); };
            reconnectTimer.Tick += delegate { TryAgain(); };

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

        /// <summary>Connected, connecting, or waiting for the next attempt.</summary>
        bool Busy { get { return link != null || waiting; } }

        void Connect()
        {
            var settings = new Settings { Host = hostBox.Text.Trim(), User = userBox.Text.Trim(), Port = portBox.Text.Trim() };
            string problem = settings.Validate();
            if (problem != null)
            {
                info.Text = problem;
                return;
            }
            note = settings.Save() ? "" : "Nastavení nelze uložit, soubor ini je jen pro čtení.";
            info.Text = note;

            target = settings;
            established = false;
            address = null;
            lost.Reset();
            OpenLink(false);
        }

        void OpenLink(bool quick)
        {
            var l = new Link();
            l.Ready += delegate { OnUi(l, delegate { ready = established = true; lost.Reset(); attempt.Reset(); UpdateCapture(); }); };
            l.Latency += delegate(double ms) { OnUi(l, delegate { info.Text = "Odezva sítě: " + ms.ToString("0.0") + " ms\n" + note; }); };
            l.Closed += delegate(string error) { OnUi(l, delegate { Drop(error); }); };

            AllowSetForegroundWindow(-1); // lets the password dialog come to the front
            try { l.Open(target, quick); }
            catch (Win32Exception e)
            {
                info.Text = "Nelze spustit ssh.exe: " + e.Message;
                ShowState();
                return;
            }
            link = l;
            ShowState();
        }

        void Disconnect()
        {
            capture.Stop();
            reconnectTimer.Stop();
            if (link != null) link.Close();
            Drop(null);
        }

        void Drop(string error)
        {
            capture.Stop();
            bool retry = error != null && established && !link.Rejected;
            if (link != null && link.Address != null) address = link.Address;
            link = null;
            ready = waiting = false;

            if (retry && !lost.IsRunning)
            {
                lost.Restart();
                reason = error;
            }
            if (retry && lost.Elapsed.TotalSeconds >= FastSeconds + SlowSeconds)
            {
                retry = false;
                error = "MiSTer se neozval ani po " + (FastSeconds + SlowSeconds) + " s. " + error;
            }

            if (retry)
            {
                info.Text = reason + "\nZkouším se připojit znovu…";
                WaitForAttempt();
            }
            else
            {
                lost.Reset();
                info.Text = error ?? "";
            }

            ShowState();
            if (error != null && !retry)
            {
                hostBox.Focus();
                hostBox.SelectAll();
            }
        }

        bool FastPhase { get { return lost.Elapsed.TotalSeconds < FastSeconds; } }

        void WaitForAttempt()
        {
            long rest = (FastPhase ? FastPeriod : SlowPeriod) - attempt.ElapsedMilliseconds;
            waiting = true;
            reconnectTimer.Interval = (int)Math.Max(1, rest);
            reconnectTimer.Start();
        }

        async void TryAgain()
        {
            reconnectTimer.Stop();
            attempt.Restart();

            // Starting ssh is slow, so at first only ask the last known address. The later
            // attempts use ssh directly, which also finds a MiSTer with a new address.
            if (FastPhase && address != null)
            {
                bool up = await Link.Probe(address, FastPeriod);
                if (!waiting) return; // cancelled meanwhile
                if (!up)
                {
                    WaitForAttempt();
                    return;
                }
            }

            waiting = false;
            OpenLink(true);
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
            bool busy = Busy;
            hostBox.Enabled = userBox.Enabled = portBox.Enabled = !busy;
            button.Text = !busy ? "Připojit" : established ? "Odpojit" : "Zrušit";

            // When the connection drops while typing, Enter or Space must not press the button.
            AcceptButton = busy ? null : button;
            if (busy) ActiveControl = null;

            if (!busy) SetStatus("Nepřipojeno", Color.DimGray);
            else if (!ready && established) SetStatus("Spojení ztraceno\n\nčekám na MiSTer…", Color.Firebrick);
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
            if (Busy) Disconnect();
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
