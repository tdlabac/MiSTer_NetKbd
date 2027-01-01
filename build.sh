#!/bin/sh
# Same as build.cmd, but started from a WSL shell.
cd "$(dirname "$0")" && exec cmd.exe /c ".\build.cmd nopause"
