using System.Collections.Generic;

namespace NetKbd
{
    /// <summary>Converts PC scan codes (set 1, as reported by Windows) to Linux KEY_* codes.</summary>
    static class KeyMap
    {
        // Scan codes 0x01-0x53 and 0x56-0x58 have the same value as the Linux code.
        static readonly Dictionary<int, ushort> Plain = new Dictionary<int, ushort>
        {
            { 0x45, 119 }, // Pause (NumLock is reported as extended)
            { 0x54, 99 },  // Alt+PrintScreen
            { 0x59, 117 }, // Keypad =
            { 0x64, 183 }, { 0x65, 184 }, { 0x66, 185 }, { 0x67, 186 }, { 0x68, 187 }, { 0x69, 188 }, // F13-F18
            { 0x6A, 189 }, { 0x6B, 190 }, { 0x6C, 191 }, { 0x6D, 192 }, { 0x6E, 193 }, { 0x76, 194 }, // F19-F24
            { 0x70, 93 },  // Katakana/Hiragana
            { 0x73, 89 },  // Ro
            { 0x79, 92 },  // Henkan
            { 0x7B, 94 },  // Muhenkan
            { 0x7D, 124 }, // Yen
            { 0x7E, 121 }, // Keypad comma
        };

        static readonly Dictionary<int, ushort> Extended = new Dictionary<int, ushort>
        {
            { 0x1C, 96 },  // Keypad Enter
            { 0x1D, 97 },  // Right Ctrl
            { 0x20, 113 }, // Mute
            { 0x2E, 114 }, // Volume down
            { 0x30, 115 }, // Volume up
            { 0x35, 98 },  // Keypad /
            { 0x36, 54 },  // Right Shift (the hook reports it as extended, although the keyboard does not)
            { 0x37, 99 },  // PrintScreen
            { 0x38, 100 }, // Right Alt
            { 0x45, 69 },  // NumLock
            { 0x46, 119 }, // Ctrl+Pause
            { 0x47, 102 }, // Home
            { 0x48, 103 }, // Up
            { 0x49, 104 }, // Page Up
            { 0x4B, 105 }, // Left
            { 0x4D, 106 }, // Right
            { 0x4F, 107 }, // End
            { 0x50, 108 }, // Down
            { 0x51, 109 }, // Page Down
            { 0x52, 110 }, // Insert
            { 0x53, 111 }, // Delete
            { 0x5B, 125 }, // Left Win
            { 0x5C, 126 }, // Right Win
            { 0x5D, 127 }, // Menu
        };

        /// <summary>Returns 0 for a key that has no Linux counterpart.</summary>
        public static ushort ToLinux(int scan, bool extended)
        {
            ushort code;
            if ((extended ? Extended : Plain).TryGetValue(scan, out code)) return code;
            if (!extended && ((scan >= 0x01 && scan <= 0x53) || (scan >= 0x56 && scan <= 0x58))) return (ushort)scan;
            return 0;
        }
    }
}
