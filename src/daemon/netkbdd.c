// netkbdd - virtual keyboard for MiSTer, fed through stdin (normally over SSH).
//
// stdin: fixed 4-byte messages  { type, value, code_lo, code_hi }
//   'K'  key event, value 1 = press, 0 = release, code = Linux KEY_*
//   'R'  release all keys
//   'P'  ping, answered with "PONG"
// stdout: text lines "NETKBD READY", "PONG", "ERROR <text>"

#include <errno.h>
#include <fcntl.h>
#include <poll.h>
#include <signal.h>
#include <stdint.h>
#include <stdio.h>
#include <string.h>
#include <sys/ioctl.h>
#include <unistd.h>
#include <linux/input.h>
#include <linux/uinput.h>

// Must differ from "MiSTer virtual input", which Main_MiSTer skips on purpose.
#define DEVICE_NAME "NetKbd network keyboard"
#define DEVICE_PHYS "netkbd/input0"

#define MAX_KEY     256   // codes >= 256 are buttons, not keyboard keys
#define RELEASE_MS  3000  // client pings every second; silence = connection problem
#define EXIT_MS     15000

static int ui = -1;
static uint8_t pressed[MAX_KEY];

static int emit(uint16_t type, uint16_t code, int32_t value)
{
	struct input_event ev;
	memset(&ev, 0, sizeof(ev)); // the kernel fills in the timestamp
	ev.type = type;
	ev.code = code;
	ev.value = value;
	return write(ui, &ev, sizeof(ev)) == (ssize_t)sizeof(ev) ? 0 : -1;
}

static void key(uint16_t code, uint8_t down)
{
	down = !!down;
	if (!code || code >= MAX_KEY || pressed[code] == down) return;
	pressed[code] = down;
	emit(EV_KEY, code, down);
	emit(EV_SYN, SYN_REPORT, 0);
}

static void release_all(void)
{
	for (int i = 1; i < MAX_KEY; i++) key(i, 0);
}

static int create_device(void)
{
	struct uinput_user_dev dev;

	ui = open("/dev/uinput", O_WRONLY | O_CLOEXEC);
	if (ui < 0) return -1;

	if (ioctl(ui, UI_SET_EVBIT, EV_KEY) < 0) return -1;
	if (ioctl(ui, UI_SET_EVBIT, EV_REP) < 0) return -1; // let the kernel do autorepeat
	for (int i = 1; i < MAX_KEY; i++)
	{
		if (ioctl(ui, UI_SET_KEYBIT, i) < 0) return -1;
	}
	ioctl(ui, UI_SET_PHYS, DEVICE_PHYS);

	memset(&dev, 0, sizeof(dev));
	strncpy(dev.name, DEVICE_NAME, sizeof(dev.name) - 1);
	dev.id.bustype = BUS_VIRTUAL;
	dev.id.vendor  = 0x4E4B;
	dev.id.product = 0x4244;
	dev.id.version = 1;

	if (write(ui, &dev, sizeof(dev)) != (ssize_t)sizeof(dev)) return -1;
	return ioctl(ui, UI_DEV_CREATE) < 0 ? -1 : 0;
}

int main(void)
{
	uint8_t buf[256];
	size_t have = 0;
	int silent = 0;

	signal(SIGPIPE, SIG_IGN);
	setvbuf(stdout, NULL, _IOLBF, 0);

	if (create_device() < 0)
	{
		printf("ERROR uinput: %s\n", strerror(errno));
		return 1;
	}
	printf("NETKBD READY\n");

	for (;;)
	{
		struct pollfd p = { .fd = STDIN_FILENO, .events = POLLIN };
		int r = poll(&p, 1, RELEASE_MS);

		if (r < 0)
		{
			if (errno == EINTR) continue;
			break;
		}
		if (!r)
		{
			release_all();
			silent += RELEASE_MS;
			if (silent >= EXIT_MS) break;
			continue;
		}

		ssize_t n = read(STDIN_FILENO, buf + have, sizeof(buf) - have);
		if (n < 0 && errno == EINTR) continue;
		if (n <= 0) break; // client is gone

		silent = 0;
		have += n;

		size_t pos = 0;
		for (; have - pos >= 4; pos += 4)
		{
			const uint8_t *m = buf + pos;
			if (m[0] == 'K') key(m[2] | (m[3] << 8), m[1]);
			else if (m[0] == 'R') release_all();
			else if (m[0] == 'P') printf("PONG\n");
		}
		have -= pos;
		memmove(buf, buf + pos, have);
	}

	release_all();
	ioctl(ui, UI_DEV_DESTROY);
	close(ui);
	return 0;
}
