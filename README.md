# NetKbd – use your PC keyboard on MiSTer FPGA

*Česká verze: [README_cs.md](README_cs.md)*

NetKbd lets you share one keyboard between a Windows PC and a
[MiSTer FPGA](https://github.com/MiSTer-devel/Main_MiSTer) without moving the
USB cable. While the NetKbd window is active, everything you type goes over the
network to the MiSTer. When you switch to another window, the keyboard belongs
to the PC again.

MiSTer sees an ordinary keyboard, so it works in the OSD menu, in cores and in
the Linux console. No change to MiSTer's software is needed.

## How it works

```
 Windows PC                                MiSTer (Linux)
+-------------------------------+         +------------------------------------+
| keyboard                      |         | netkbdd daemon                     |
|   -> keyboard hook            |   SSH   |   -> /dev/uinput                   |
|   -> scan code to Linux code  | ------> |   -> virtual keyboard /dev/input/* |
|   -> NetKbd.exe               |         |   -> MiSTer -> core                |
+-------------------------------+         +------------------------------------+
```

1. **Capture.** `NetKbd.exe` installs a low-level keyboard hook, but only while
   its window is active and connected. Captured keys are hidden from Windows,
   so Alt+Tab or the Win key go to the MiSTer too.
2. **Conversion.** Keys are sent as physical key positions, not as characters.
   The keyboard layout set in Windows therefore has no effect.
3. **Transport.** The program runs the `ssh.exe` included in Windows and sends
   short 4-byte messages through it. The connection is encrypted and
   authenticated, and no extra port is opened on the MiSTer.
4. **Virtual keyboard.** The daemon receives the messages and feeds them to the
   Linux kernel through `uinput`. MiSTer detects the new keyboard by itself.

**Nothing is installed on the MiSTer.** The daemon is stored inside
`NetKbd.exe`. It is uploaded to `/tmp` on every connection and deleted when the
connection ends.

**Keys do not get stuck.** All keys are released when the window loses focus,
when you disconnect, and after about a second without contact with the PC.

## Usage

Start `NetKbd.exe`. It connects automatically to `mister`, user `root`, port 22.
If that fails, fill in the address (*Adresa*), user (*Uživatel*) and port, and
click *Připojit* (Connect). The user interface is in Czech.

| Window colour | Meaning |
|---|---|
| green | keys go to the MiSTer |
| orange | connected, keys stay in the PC |
| red | connection lost, waiting for the MiSTer |
| grey | not connected |

**Ctrl+Alt+Home** switches the keyboard to the MiSTer and back. You can also
click into the window or outside of it.

### Restarting the MiSTer

If a working connection is lost, for example because the MiSTer restarts after a
firmware update, the program notices within about a second and tries to connect
again: every 300 ms for the first 15 seconds, then every second for one minute.
Meanwhile the keyboard belongs to the PC and the computer is not slowed down.

If the MiSTer does not come back in that time, the program disconnects and shows
the *Připojit* (Connect) button. It also stops when you click *Odpojit*
(Disconnect), when the MiSTer refuses the login, or when its SSH identity has
changed.

### Settings

The values are saved to `NetKbd.ini` next to the program when you click
*Připojit*, or at the first start:

```ini
[connection]
host=mister
user=root
port=22
```

### Login

An SSH key is used if you have one. Otherwise the program asks for the password
on every connection; the password is never stored. On the first connection you
are asked to confirm the identity of the MiSTer.

To log in without a password, create a key with `ssh-keygen` and add the
contents of `%USERPROFILE%\.ssh\id_ed25519.pub` to `/root/.ssh/authorized_keys`
on the MiSTer. If the MiSTer system partition is read-only, run
`mount -o remount,rw /` there first.

## Building

### What you need

- Windows with the OpenSSH client (version 8.4 or newer, check with `ssh -V`).
  The C# compiler is part of Windows (.NET Framework 4), so Visual Studio is
  not needed.
- WSL with `make` and the ARM cross-compiler, the same one that is used to build
  Main_MiSTer.

Preparing WSL (once):

```sh
sudo apt install make wget xz-utils
wget https://developer.arm.com/-/media/Files/downloads/gnu-a/10.2-2020.11/binrel/gcc-arm-10.2-2020.11-x86_64-arm-none-linux-gnueabihf.tar.xz
sudo tar -xJf gcc-arm-10.2-2020.11-x86_64-arm-none-linux-gnueabihf.tar.xz -C /opt
```

The compiler is searched for in `PATH`, in `/opt` and in a `Main_MiSTer` folder
next to this one.

### Build

| From | Command | Result |
|---|---|---|
| Windows | double-click `build.cmd` | `build\NetKbd.exe` |
| WSL | `./build.sh` | the same |
| Linux | `make` | the daemon only, `build/netkbdd` |

`NetKbd.exe` is the only file you need; it can be copied anywhere.

## Limitations

- Ctrl+Alt+Del and Win+L are always handled by Windows.
- Only the keyboard is transferred, not the mouse.
- The state of the Caps Lock, Num Lock and Scroll Lock LEDs is not sent back.
- Security software may report the program, because it captures the keyboard
  and sends the keys over the network.

## Source code

| File | Purpose |
|---|---|
| `src/daemon/netkbdd.c` | daemon and description of the protocol |
| `src/client/KeyMap.cs` | conversion of scan codes to Linux `KEY_*` codes |
| `src/client/KeyCapture.cs` | keyboard capture |
| `src/client/Link.cs` | SSH connection |
| `src/client/AskPass.cs` | password and host key dialogs |
| `src/client/Settings.cs` | `NetKbd.ini` |
| `src/client/MainForm.cs` | main window |
