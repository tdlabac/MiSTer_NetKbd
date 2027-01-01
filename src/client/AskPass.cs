using System;
using System.Drawing;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace NetKbd
{
    /// <summary>Dialog started by ssh.exe (SSH_ASKPASS). The answer goes to stdout and is not stored.</summary>
    static class AskPass
    {
        /// <summary>Holds the name of the event that tells the main program a dialog is open.</summary>
        public const string Variable = "NETKBD_ASKPASS";

        public static int Run(string prompt)
        {
            EventWaitHandle asked;
            if (EventWaitHandle.TryOpenExisting(Environment.GetEnvironmentVariable(Variable), out asked)) asked.Set();

            string answer = prompt.Contains("(yes/no") ? AskHostKey(prompt) : AskPassword(prompt);
            if (answer == null) return 1;

            byte[] data = new UTF8Encoding(false).GetBytes(answer + "\n");
            using (Stream o = Console.OpenStandardOutput()) o.Write(data, 0, data.Length);
            return 0;
        }

        static string AskHostKey(string prompt)
        {
            using (var owner = new Form { TopMost = true })
            {
                return MessageBox.Show(owner, prompt, "NetKbd – ověření MiSTeru", MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes ? "yes" : "no";
            }
        }

        static string AskPassword(string prompt)
        {
            using (var form = new Form())
            {
                form.Text = "NetKbd – přihlášení";
                form.Font = new Font("Segoe UI", 9f);
                form.ClientSize = new Size(380, 110);
                form.FormBorderStyle = FormBorderStyle.FixedDialog;
                form.MaximizeBox = form.MinimizeBox = false;
                form.StartPosition = FormStartPosition.CenterScreen;
                form.TopMost = true;

                var label = new Label { Text = prompt, Location = new Point(12, 12), Size = new Size(356, 20), AutoEllipsis = true };
                var box = new TextBox { UseSystemPasswordChar = true, Location = new Point(12, 36), Width = 356 };
                var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, Location = new Point(212, 72), Size = new Size(75, 27) };
                var cancel = new Button { Text = "Zrušit", DialogResult = DialogResult.Cancel, Location = new Point(293, 72), Size = new Size(75, 27) };
                form.Controls.AddRange(new Control[] { label, box, ok, cancel });
                form.AcceptButton = ok;
                form.CancelButton = cancel;
                form.Shown += delegate { form.Activate(); box.Focus(); };

                return form.ShowDialog() == DialogResult.OK ? box.Text : null;
            }
        }
    }
}
