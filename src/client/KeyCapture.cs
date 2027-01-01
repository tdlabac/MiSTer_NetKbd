using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;

namespace NetKbd
{
    /// <summary>
    /// Takes over the keyboard with a low-level hook. The hook is installed only between
    /// Start() and Stop(), so nothing is captured while the window has no focus.
    /// </summary>
    sealed class KeyCapture
    {
        const ushort KEY_LEFTCTRL = 29, KEY_LEFTALT = 56, KEY_RIGHTCTRL = 97, KEY_RIGHTALT = 100, KEY_HOME = 102;

        readonly Action<ushort, bool> sendKey;
        readonly Action releaseAll;
        readonly Action leave;
        readonly HashSet<ushort> held = new HashSet<ushort>();
        readonly HookProc proc; // the field keeps the delegate alive while Windows uses it
        IntPtr hook;

        /// <param name="sendKey">Linux key code, true = press</param>
        /// <param name="releaseAll">all keys must be released on the other side</param>
        /// <param name="leave">the user pressed Ctrl+Alt+Home</param>
        public KeyCapture(Action<ushort, bool> sendKey, Action releaseAll, Action leave)
        {
            this.sendKey = sendKey;
            this.releaseAll = releaseAll;
            this.leave = leave;
            proc = OnHook;
        }

        public bool Active { get { return hook != IntPtr.Zero; } }

        public void Start()
        {
            if (Active) return;
            hook = SetWindowsHookEx(WH_KEYBOARD_LL, proc, GetModuleHandle(null), 0);
            if (hook == IntPtr.Zero) throw new Win32Exception();
        }

        public void Stop()
        {
            if (!Active) return;
            UnhookWindowsHookEx(hook);
            hook = IntPtr.Zero;
            held.Clear();
            releaseAll();
        }

        /// <summary>Returns true when Windows must not see the key.</summary>
        /// <param name="wasDown">Windows considered the key pressed before this event</param>
        public bool Handle(int scan, bool extended, bool up, bool wasDown)
        {
            // Codes above 0xFF are made up by Windows: left Ctrl sent together with AltGr,
            // Shift sent around keypad keys. The real keyboard did not send them.
            if (scan > 0xFF) return true;

            ushort code = KeyMap.ToLinux(scan, extended);
            if (code == 0) return false;

            if (up)
            {
                if (!held.Remove(code)) return false; // pressed before the capture started
                sendKey(code, false);
                return true;
            }

            if (held.Contains(code)) return true; // autorepeat is generated on the MiSTer side
            if (wasDown) return false;            // autorepeat of a key pressed before the capture started

            if (code == KEY_HOME
                && (held.Contains(KEY_LEFTCTRL) || held.Contains(KEY_RIGHTCTRL))
                && (held.Contains(KEY_LEFTALT) || held.Contains(KEY_RIGHTALT)))
            {
                leave();
                return true;
            }

            held.Add(code);
            sendKey(code, true);
            return true;
        }

        IntPtr OnHook(int nCode, IntPtr wParam, ref KBDLLHOOKSTRUCT k)
        {
            if (nCode >= 0)
            {
                bool wasDown = (GetAsyncKeyState((int)k.vkCode) & 0x8000) != 0;
                if (Handle((int)k.scanCode, (k.flags & LLKHF_EXTENDED) != 0, (k.flags & LLKHF_UP) != 0, wasDown))
                    return new IntPtr(1);
            }
            return CallNextHookEx(hook, nCode, wParam, ref k);
        }

        const int WH_KEYBOARD_LL = 13;
        const uint LLKHF_EXTENDED = 0x01, LLKHF_UP = 0x80;

        [StructLayout(LayoutKind.Sequential)]
        struct KBDLLHOOKSTRUCT { public uint vkCode, scanCode, flags, time; public IntPtr dwExtraInfo; }

        delegate IntPtr HookProc(int nCode, IntPtr wParam, ref KBDLLHOOKSTRUCT lParam);

        [DllImport("user32.dll", SetLastError = true)]
        static extern IntPtr SetWindowsHookEx(int idHook, HookProc lpfn, IntPtr hMod, uint threadId);
        [DllImport("user32.dll")]
        static extern bool UnhookWindowsHookEx(IntPtr hook);
        [DllImport("user32.dll")]
        static extern IntPtr CallNextHookEx(IntPtr hook, int nCode, IntPtr wParam, ref KBDLLHOOKSTRUCT lParam);
        [DllImport("user32.dll")]
        static extern short GetAsyncKeyState(int vk);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr GetModuleHandle(string name);
    }
}
