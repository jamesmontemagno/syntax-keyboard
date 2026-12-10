# Syntax Keyboard Configurator

Remap the 15 keys, knob and joystick on your **Syntax W909** macro pad (sold as the "W909 Pro" / "W909 Wireless macro"). Use the browser configurator without installing anything, or get the desktop app for Windows and macOS.

## Get the desktop app

Prefer a local app? **Syntax Keyboard Configurator** lets you save layouts on your computer, start with profiles for apps like VS Code and Teams, and switch layouts automatically as you change apps.

- **Windows:** [Get it from the Microsoft Store](https://apps.microsoft.com/detail/9p9w88kvvztx?hl=en-US&gl=US&ocid=pdpshare)
- **macOS:** [Join the beta on TestFlight](https://testflight.apple.com/join/FyUX6DCG)

Use **Try demo** to explore without a pad, or connect the W909 with a USB cable to save changes. See the [desktop app guide](app/README.md) for setup and features.

## Browser configurator

**Try it without a keyboard:** open the page with `?demo` at the end of the address.

![screenshot](./screenshot.png)

### Features

- **Remap any key, the knob press, the joystick press and its four directions,** and the knob's left/right turns.
- **Actions:**
  - normal keys
  - shortcuts like Ctrl+C (stored as macros)
  - typed text
  - media keys and app/browser launchers
  - mouse wheel
  - lighting controls
  - profile switching
  - Win/Mac mode and key locks
- **Two profiles,** each with its own keys, macros and lighting.
- **Lighting:** 8 effects plus off, with brightness, speed, direction and up to 7 colors.
- **Light shows:** animations played from the page (pulse, heartbeat, candle, police, strobe…) for 30 seconds,
  then your lighting comes back.
- **Press a key on the pad to select it** in the editor.
- **3D model of the pad** you can turn around. Click a keycap to edit it; held keys sink, the joystick tilts, and the
  switches glow with the current lighting. Untick **3D view** for the flat board; the choice is remembered.
- **Power saving:** a sleep timer.
- **Backup, restore and factory reset** of a profile, using JSON files.
- Changes are written straight to the keyboard and survive unplugging.
- Shows the factory layout, greyed out, until a keyboard is connected. Shows setup tips automatically on Windows and Linux.

## Using it

1. Open the page in **Chrome, Edge, Brave or Opera** on a desktop computer. Safari, Firefox and phones don't support WebHID.
2. Plug the W909 in **with its USB cable**.
3. Click **Connect keyboard** and pick **"W909 Pro USB"**.

The page has to be served over **HTTPS** (or `localhost`), because browsers only allow USB access from secure pages.

### Wireless (2.4G receiver)
Over the receiver the keyboard reports its settings but ignores changes. The page detects this and switches to read-only.
Use the cable to make changes.

### Linux
Chrome needs permission to open the device. Run this once, then replug the keyboard:

```sh
sudo tee /etc/udev/rules.d/70-w909.rules <<'EOF'
SUBSYSTEM=="hidraw", ATTRS{idVendor}=="b6a4", ATTRS{idProduct}=="4100", MODE="0660", TAG+="uaccess"
SUBSYSTEM=="hidraw", ATTRS{idVendor}=="b6a4", ATTRS{idProduct}=="4101", MODE="0660", TAG+="uaccess"
EOF
sudo udevadm control --reload-rules && sudo udevadm trigger
```

Snap/Flatpak builds of Chromium may still be blocked by their sandbox; use a `.deb`/`.rpm` browser build.

### Windows
No driver is needed. If it won't connect, quit the vendor's SXS-W909 app (it can hold the device open) and plug the cable directly into the computer.

## Limitations

- The knob turns can't run macros (shortcuts or typed text).
- Macros play once or a set number of times. "Repeat while held" and "toggle" modes aren't supported.
- Typed text assumes a US keyboard layout.
- 16 macro slots per profile.
- Tested on firmware **2.3.0400**. The page shows a warning on other versions.

## How it works

The keyboard is configured through HID feature report 6 (40-byte command packets) on its vendor interface (USB `b6a4:4100`).
The protocol was worked out from the vendor's Windows app and verified against real hardware. It's documented in
[`device-info/PROTOCOL.md`](device-info/PROTOCOL.md), with sources and findings in [`device-info/README.md`](device-info/README.md).

```
web/                 the configurator (plain HTML/CSS/JS, no build step)
  index.html, style.css, app.js   UI
  w909-protocol.js                WebHID transport + commands
  w909-keys.js                    key/action tables, macro encoding, factory defaults
  w909-mock.js                    in-memory keyboard for ?demo
  w909-effects.js                 light show animations
  w909-board3d.js                 3D board (three.js, in vendor/)
device-info/         everything we learned: sources, findings, protocol reference, raw dumps
tools/               macOS command-line probe (Swift) and a protocol test harness
```

## Development

### Native desktop companion

The .NET MAUI Blazor Hybrid application lives in [`app/`](app/README.md), with native HID transports for Windows and Mac Catalyst. Start there for desktop build instructions, supported features, recovery safeguards and the current Mac validation status.

### Browser configurator and desktop download page

Serve the `web/` folder locally:

```sh
cd web && python3 -m http.server 8909
# open http://localhost:8909  (or http://localhost:8909/?demo)
# desktop app downloads: http://localhost:8909/desktop.html
```

To test the protocol code against a real keyboard (macOS):

```sh
swiftc -O tools/w909-bridge.swift -o tools/w909-bridge
node tools/test-protocol.mjs               # read-only checks
node tools/test-protocol.mjs --write-test  # also writes, then restores what it changed
```

## Deploying

`web/` is a static site with no build step. Serve that folder from any HTTPS static host.

## License

[MIT](LICENSE). The vendor's software isn't part of this repository.

## Disclaimer

This is an unofficial project, not affiliated with or endorsed by the keyboard's manufacturer. It writes settings
directly to your device. Use it at your own risk, and back up your profiles before experimenting.
