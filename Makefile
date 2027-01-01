# Builds the MiSTer side (run from WSL/Linux: make).
# The Windows client is built by build.cmd, which also calls this file.

# Toolchain: PATH first, then /opt, then the Main_MiSTer folder.
TRIPLET := arm-none-linux-gnueabihf
CC_ARM  := $(firstword $(shell command -v $(TRIPLET)-gcc 2>/dev/null) \
             $(wildcard /opt/gcc-arm-*-$(TRIPLET)/bin/$(TRIPLET)-gcc) \
             $(wildcard ../Main_MiSTer/gcc-arm-*-$(TRIPLET)/bin/$(TRIPLET)-gcc))

CFLAGS  := -std=gnu11 -O2 -Wall -Wextra -s

build/netkbdd: src/daemon/netkbdd.c Makefile
	$(if $(CC_ARM),,$(error $(TRIPLET)-gcc not found in PATH, /opt or ../Main_MiSTer))
	@mkdir -p build
	$(CC_ARM) $(CFLAGS) -o $@ $<

clean:
	rm -f build/netkbdd build/NetKbd.exe

.PHONY: clean
