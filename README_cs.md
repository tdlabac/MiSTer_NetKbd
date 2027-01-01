# NetKbd – klávesnice z PC pro MiSTer FPGA

*English version: [README.md](README.md)*

NetKbd umožňuje používat jednu klávesnici pro počítač s Windows i pro
[MiSTer FPGA](https://github.com/MiSTer-devel/Main_MiSTer) bez přepojování USB
kabelu. Dokud je okno NetKbd aktivní, všechno, co píšete, jde po síti do
MiSTeru. Jakmile přepnete do jiného okna, patří klávesnice zase počítači.

MiSTer vidí běžnou klávesnici, takže funguje v menu OSD, v corech i v linuxové
konzoli. Software MiSTeru není potřeba nijak upravovat.

## Jak to funguje

```
 PC s Windows                              MiSTer (Linux)
+-------------------------------+         +--------------------------------------+
| klávesnice                    |         | démon netkbdd                        |
|   -> zachycení kláves         |   SSH   |   -> /dev/uinput                     |
|   -> převod na linuxový kód   | ------> |   -> virtuální kláv. /dev/input/*    |
|   -> NetKbd.exe               |         |   -> MiSTer -> core                  |
+-------------------------------+         +--------------------------------------+
```

1. **Zachycení.** `NetKbd.exe` zachytává klávesy na nízké úrovni, ale jen když je
   jeho okno aktivní a připojené. Windows zachycené klávesy nevidí, takže do
   MiSTeru jde i Alt+Tab nebo klávesa Win.
2. **Převod.** Posílá se fyzická poloha klávesy, ne znak. Rozložení klávesnice
   nastavené ve Windows proto nemá vliv.
3. **Přenos.** Program spustí `ssh.exe`, které je součástí Windows, a posílá přes
   něj krátké čtyřbajtové zprávy. Spojení je šifrované a ověřené a na MiSTeru se
   neotevírá žádný další port.
4. **Virtuální klávesnice.** Démon zprávy přijímá a předává je linuxovému jádru
   přes `uinput`. MiSTer novou klávesnici sám rozpozná.

**Na MiSTer se nic neinstaluje.** Démon je uložený uvnitř `NetKbd.exe`. Při každém
připojení se nahraje do `/tmp` a po skončení spojení se smaže.

**Klávesy se nezaseknou.** Všechny se uvolní, když okno přestane být aktivní, při
odpojení a asi po sekundě bez spojení s počítačem.

## Použití

Spusťte `NetKbd.exe`. Sám se připojí na adresu `mister`, uživatel `root`, port 22.
Pokud se to nepovede, vyplňte adresu, uživatele a port a klikněte na **Připojit**.

| Barva okna | Význam |
|---|---|
| zelená | klávesy jdou do MiSTeru |
| oranžová | připojeno, klávesy zůstávají v PC |
| červená | spojení ztraceno, čeká se na MiSTer |
| šedá | nepřipojeno |

**Ctrl+Alt+Home** přepíná klávesnici do MiSTeru a zpět. Lze také kliknout do okna
nebo mimo něj.

### Restart MiSTeru

Když se přeruší fungující spojení, například při restartu MiSTeru po nahrání
nového firmwaru, program to pozná asi do sekundy a zkouší se připojit znovu:
prvních 15 sekund každých 300 ms, potom minutu každou sekundu. Klávesnice zatím
patří počítači a počítač to nezpomaluje.

Pokud se MiSTer do té doby neobjeví, program se odpojí a zobrazí tlačítko
**Připojit**. Pokusy skončí také po kliknutí na **Odpojit**, když MiSTer odmítne
přihlášení nebo když se změní jeho SSH klíč.

### Nastavení

Hodnoty se ukládají do souboru `NetKbd.ini` vedle programu, a to po kliknutí na
**Připojit** nebo při prvním spuštění:

```ini
[connection]
host=mister
user=root
port=22
```

### Přihlášení

Pokud máte SSH klíč, použije se ten. Jinak se program při každém připojení zeptá na
heslo a nikam ho neukládá. Při prvním připojení je potřeba potvrdit totožnost
MiSTeru.

Pro přihlášení bez hesla vytvořte klíč příkazem `ssh-keygen` a obsah souboru
`%USERPROFILE%\.ssh\id_ed25519.pub` přidejte na MiSTeru do
`/root/.ssh/authorized_keys`. Pokud je systémový oddíl MiSTeru jen pro čtení,
spusťte tam nejdřív `mount -o remount,rw /`.

## Sestavení

### Co je potřeba

- Windows s klientem OpenSSH (verze 8.4 nebo novější, zjistíte příkazem `ssh -V`).
  Kompilátor C# je součástí Windows (.NET Framework 4), Visual Studio tedy není
  potřeba.
- WSL s programem `make` a překladačem pro ARM, stejným, jakým se překládá
  Main_MiSTer.

Příprava WSL (jednorázově):

```sh
sudo apt install make wget xz-utils
wget https://developer.arm.com/-/media/Files/downloads/gnu-a/10.2-2020.11/binrel/gcc-arm-10.2-2020.11-x86_64-arm-none-linux-gnueabihf.tar.xz
sudo tar -xJf gcc-arm-10.2-2020.11-x86_64-arm-none-linux-gnueabihf.tar.xz -C /opt
```

Překladač se hledá v `PATH`, v `/opt` a ve složce `Main_MiSTer` vedle této složky.

### Překlad

| Odkud | Příkaz | Výsledek |
|---|---|---|
| Windows | dvojklik na `build.cmd` | `build\NetKbd.exe` |
| WSL | `./build.sh` | totéž |
| Linux | `make` | jen démon `build/netkbdd` |

K používání stačí samotný soubor `NetKbd.exe`, můžete ho zkopírovat kamkoli.

## Omezení

- Ctrl+Alt+Del a Win+L si vždy zpracují Windows.
- Přenáší se jen klávesnice, ne myš.
- Stav kontrolek Caps Lock, Num Lock a Scroll Lock se zpět nepřenáší.
- Bezpečnostní software může program nahlásit, protože zachytává klávesnici
  a posílá klávesy po síti.

## Zdrojové kódy

| Soubor | Účel |
|---|---|
| `src/daemon/netkbdd.c` | démon a popis protokolu |
| `src/client/KeyMap.cs` | převod scan kódů na linuxové kódy `KEY_*` |
| `src/client/KeyCapture.cs` | zachytávání klávesnice |
| `src/client/Link.cs` | SSH spojení |
| `src/client/AskPass.cs` | dialogy pro heslo a klíč MiSTeru |
| `src/client/Settings.cs` | soubor `NetKbd.ini` |
| `src/client/MainForm.cs` | hlavní okno |
