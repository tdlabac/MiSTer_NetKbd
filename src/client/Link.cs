using System;
using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace NetKbd
{
    /// <summary>
    /// SSH connection to the MiSTer. The daemon is uploaded to /tmp on every connect and deleted
    /// when it ends, so nothing is installed there. Events are raised on background threads.
    /// </summary>
    sealed class Link
    {
        const int PingMs = 250;
        const int SilenceMs = 1000;      // no answer for this long = connection lost
        const int QuickReadyMs = 3000;   // limit for a whole quick attempt, usual time is under 1 s

        public static string SshPath = FindSsh();

        public event Action Ready;
        public event Action<double> Latency; // round trip in ms
        public event Action<string> Closed;  // error text, or null after Close()

        readonly BlockingCollection<byte[]> queue = new BlockingCollection<byte[]>();
        readonly Stopwatch ping = new Stopwatch();
        Process ssh;
        Thread errorThread;
        Timer pingTimer, readyTimer;
        EventWaitHandle asked; // set by AskPass: waiting for the user, not for the MiSTer
        string error;
        volatile bool closing;

        /// <summary>The MiSTer was reached but refused the login, so trying again makes no sense.</summary>
        public bool Rejected { get; private set; }

        /// <summary>Where the MiSTer was reached, null when not known.</summary>
        public IPEndPoint Address { get; private set; }

        /// <summary>Finds out quickly whether something listens there, without starting ssh.</summary>
        public static async Task<bool> Probe(IPEndPoint address, int timeoutMs)
        {
            using (var client = new TcpClient(address.AddressFamily))
            {
                Task connect = client.ConnectAsync(address.Address, address.Port);
                await Task.WhenAny(connect, Task.Delay(timeoutMs));
                return connect.Status == TaskStatus.RanToCompletion;
            }
        }

        /// <param name="settings">must be valid, see Settings.Validate</param>
        /// <param name="quick">give up soon, because another attempt follows</param>
        public void Open(Settings settings, bool quick)
        {
            byte[] daemon = LoadDaemon();

            // "read" swallows the first line, which may start with a BOM added by .NET.
            string remote = "echo ADDR $SSH_CONNECTION; read -r _; f=$(mktemp /tmp/netkbdd.XXXXXX) && head -c " + daemon.Length
                + " >$f && chmod 700 $f && $f; rm -f $f";

            var psi = new ProcessStartInfo(SshPath,
                "-T -o ConnectTimeout=" + (quick ? 1 : 5) + " -o ServerAliveInterval=5 -o ServerAliveCountMax=2 -o IPQoS=lowdelay "
                + "-p " + settings.Port + " -l " + settings.User + " " + settings.Host + " \"" + remote + "\"");
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardInput = psi.RedirectStandardOutput = psi.RedirectStandardError = true;
            psi.StandardErrorEncoding = Encoding.Default; // localized system messages

            // There is no console to ask in, so ssh starts this program again as its password dialog.
            psi.EnvironmentVariables["SSH_ASKPASS"] = Assembly.GetEntryAssembly().Location;
            psi.EnvironmentVariables["SSH_ASKPASS_REQUIRE"] = "force";
            psi.EnvironmentVariables["DISPLAY"] = "netkbd:0";
            string eventName = "NetKbd-" + Guid.NewGuid();
            asked = new EventWaitHandle(false, EventResetMode.ManualReset, eventName);
            psi.EnvironmentVariables[AskPass.Variable] = eventName;

            ssh = Process.Start(psi);

            queue.Add(new byte[] { (byte)'\n' });
            queue.Add(daemon);

            if (quick) readyTimer = new Timer(CheckReady, null, QuickReadyMs, Timeout.Infinite);

            StartThread(WriteLoop);
            errorThread = StartThread(ErrorLoop);
            StartThread(ReadLoop);
        }

        public void SendKey(ushort code, bool down)
        {
            Send('K', (byte)(down ? 1 : 0), code);
        }

        public void ReleaseAll()
        {
            Send('R', 0, 0);
        }

        /// <summary>Ends the connection; the daemon sees end of input and releases everything.</summary>
        public void Close()
        {
            closing = true;
            queue.CompleteAdding();
        }

        void Send(char type, byte value, ushort code)
        {
            try { queue.Add(new byte[] { (byte)type, value, (byte)code, (byte)(code >> 8) }); }
            catch (InvalidOperationException) { } // already closed
        }

        void WriteLoop()
        {
            try
            {
                Stream stream = ssh.StandardInput.BaseStream;
                foreach (byte[] data in queue.GetConsumingEnumerable())
                {
                    stream.Write(data, 0, data.Length);
                    stream.Flush();
                }
                stream.Close();
            }
            catch (IOException) { } // ssh ended, ReadLoop reports it

            if (closing && !ssh.WaitForExit(2000)) Kill();
        }

        void ReadLoop()
        {
            string line;
            while ((line = ssh.StandardOutput.ReadLine()) != null)
            {
                if (line == "NETKBD READY")
                {
                    if (readyTimer != null) readyTimer.Dispose();
                    pingTimer = new Timer(SendPing, null, 0, PingMs);
                    Raise(Ready);
                }
                else if (line == "PONG")
                {
                    double ms = ping.Elapsed.TotalMilliseconds;
                    ping.Reset();
                    var handler = Latency;
                    if (handler != null) handler(ms);
                }
                else if (line.StartsWith("ADDR ")) Address = ParseAddress(line);
                else if (line.StartsWith("ERROR ")) error = line.Substring(6);
            }

            ssh.WaitForExit();
            errorThread.Join(1000); // the reason of a failure may still be on the way
            if (pingTimer != null) pingTimer.Dispose();
            if (readyTimer != null) readyTimer.Dispose();
            queue.CompleteAdding();

            var closed = Closed;
            if (closed != null) closed(closing ? null : error ?? "Spojení bylo ukončeno (ssh kód " + ssh.ExitCode + ").");
        }

        void ErrorLoop()
        {
            string line;
            while ((line = ssh.StandardError.ReadLine()) != null)
            {
                if (line.Trim().Length > 0) error = DecodeOctal(line.Trim());
                if (line.Contains("Permission denied") || line.Contains("Host key verification failed")) Rejected = true;
            }
        }

        /// <summary>ssh writes accented letters of Windows messages as \355 and so on.</summary>
        static string DecodeOctal(string text)
        {
            return Regex.Replace(text, @"\\([2-3][0-7]{2})",
                m => Encoding.Default.GetString(new[] { Convert.ToByte(m.Groups[1].Value, 8) }));
        }

        /// <summary>SSH_CONNECTION is "client_address client_port server_address server_port".</summary>
        static IPEndPoint ParseAddress(string line)
        {
            string[] parts = line.Split(' ');
            IPAddress address;
            ushort port;
            if (parts.Length != 5 || !IPAddress.TryParse(parts[3], out address) || !ushort.TryParse(parts[4], out port)) return null;
            return address.IsIPv6LinkLocal ? null : new IPEndPoint(address, port); // link-local needs our own zone
        }

        /// <summary>A MiSTer that is just shutting down may accept the connection and then hang.</summary>
        void CheckReady(object state)
        {
            if (pingTimer != null || asked.WaitOne(0)) return;
            error = "MiSTer neodpovídá.";
            Kill();
        }

        void SendPing(object state)
        {
            // A restarted MiSTer does not say goodbye; this is much faster than waiting for TCP.
            if (ping.ElapsedMilliseconds > SilenceMs)
            {
                error = "MiSTer přestal odpovídat.";
                Kill();
                return;
            }
            if (!ping.IsRunning) ping.Restart(); // otherwise the previous answer is still on the way
            Send('P', 0, 0);
        }

        void Kill()
        {
            try { ssh.Kill(); }
            catch (InvalidOperationException) { } // already ended
            catch (Win32Exception) { }            // just ending
        }

        static void Raise(Action handler)
        {
            if (handler != null) handler();
        }

        static Thread StartThread(ThreadStart body)
        {
            var thread = new Thread(body) { IsBackground = true };
            thread.Start();
            return thread;
        }

        static byte[] LoadDaemon()
        {
            using (Stream s = typeof(Link).Assembly.GetManifestResourceStream("netkbdd"))
            using (var m = new MemoryStream())
            {
                s.CopyTo(m);
                return m.ToArray();
            }
        }

        static string FindSsh()
        {
            string path = Path.Combine(Environment.SystemDirectory, @"OpenSSH\ssh.exe");
            return File.Exists(path) ? path : "ssh.exe";
        }
    }
}
