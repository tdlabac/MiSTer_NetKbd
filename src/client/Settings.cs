using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace NetKbd
{
    /// <summary>Connection settings, kept in an .ini file next to the program.</summary>
    sealed class Settings
    {
        const string Section = "connection";

        static readonly string FileName = Path.ChangeExtension(Application.ExecutablePath, ".ini");

        public string Host = "mister";
        public string User = "root";
        public string Port = "22";

        /// <summary>Returns a message for the user, or null when everything is valid.</summary>
        public string Validate()
        {
            // No spaces or quotes and no leading dash: the values become ssh arguments.
            if (!Regex.IsMatch(Host, @"\A[A-Za-z0-9_:][A-Za-z0-9_.:-]*\z")) return "Zadejte adresu, například mister nebo 192.168.1.50";
            if (!Regex.IsMatch(User, @"\A[A-Za-z0-9_][A-Za-z0-9_.-]*\z")) return "Zadejte uživatele, na MiSTeru je to root";

            ushort port;
            if (!Regex.IsMatch(Port, @"\A[0-9]{1,5}\z") || !ushort.TryParse(Port, out port) || port == 0) return "Zadejte port 1 až 65535, obvykle 22";
            return null;
        }

        /// <summary>Missing values keep their defaults.</summary>
        public static Settings Load()
        {
            var s = new Settings();
            s.Host = Read("host", s.Host);
            s.User = Read("user", s.User);
            s.Port = Read("port", s.Port);
            return s;
        }

        /// <summary>Returns false when the file cannot be written.</summary>
        public bool Save()
        {
            Settings old = Load();
            if (File.Exists(FileName) && old.Host == Host && old.User == User && old.Port == Port) return true;
            return Write("host", Host) && Write("user", User) && Write("port", Port);
        }

        static string Read(string key, string defaultValue)
        {
            var value = new StringBuilder(256);
            GetPrivateProfileString(Section, key, defaultValue, value, value.Capacity, FileName);
            return value.ToString();
        }

        static bool Write(string key, string value)
        {
            return WritePrivateProfileString(Section, key, value, FileName);
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        static extern int GetPrivateProfileString(string section, string key, string defaultValue, StringBuilder value, int size, string file);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        static extern bool WritePrivateProfileString(string section, string key, string value, string file);
    }
}
