<p align="center">
  <img src="docs/icon.svg" width="72" height="72" alt="plonk logo">
</p>

<h1 align="center">plonk</h1>

<p align="center">
  <b>Your iPhone and PC, one tap apart.</b><br>
  Screenshots, links and anything you copy. Both ways. No account, no cloud, no App Store app.
</p>

<p align="center">
  <a href="../../releases/latest"><img src="https://img.shields.io/github/v/release/dotsystemsdevs/plonk?color=2f6fe6&label=release" alt="Latest release"></a>
  <a href="../../actions/workflows/build.yml"><img src="https://img.shields.io/github/actions/workflow/status/dotsystemsdevs/plonk/build.yml?branch=main" alt="Build"></a>
  <a href="LICENSE"><img src="https://img.shields.io/github/license/dotsystemsdevs/plonk?color=2f6fe6" alt="MIT license"></a>
  <img src="https://img.shields.io/badge/platform-Windows%20%2B%20iPhone-2f6fe6" alt="Windows and iPhone">
</p>

<p align="center">
  <a href="https://github.com/dotsystemsdevs/plonk/releases/latest/download/plonk.exe"><b>Download for Windows</b></a> ·
  <a href="https://dotsystemsdevs.github.io/plonk/">Website</a> ·
  <a href="#set-up-your-iphone">Set up your iPhone</a>
</p>

<p align="center">
  <img src=".github/assets/demo.gif" width="760" alt="A screenshot taken on an iPhone lands on a Windows PC, ready to paste">
</p>

## Why

You take a screenshot on your phone and need it on your PC. Today that means messaging it to yourself, emailing it, or waiting for a cloud to sync. AirDrop does not work with Windows.

plonk is the missing AirDrop for iPhone and Windows. One shortcut does both ways. Just took a screenshot? It goes to your PC clipboard. Otherwise plonk brings what you copied on the PC to your phone.

## What it does

| | |
| --- | --- |
| **iPhone to PC** | Take a screenshot and run plonk (Siri, Back Tap or the Shortcuts app). It is copied on the PC. Press Ctrl+V anywhere. |
| **PC to iPhone** | Copy anything on the PC (text, a link, an image), or type it or drop a file in the plonk window. Run plonk. It is on your phone. |
| **Private** | Everything goes straight over your own wifi. Nothing is uploaded, there is no account and no telemetry. |
| **Tiny** | One small exe (about 130 KB) that sits next to the clock. Built with the C# compiler that already ships with Windows. |

## Inside

<p align="center">
  <img src="docs/inside/pair.png" width="250" alt="Pairing: a QR code and a checklist that ticks itself off">
  <img src="docs/inside/history.png" width="250" alt="The history: screenshots, links and messages as a chat">
  <img src="docs/inside/link.png" width="250" alt="A card for a link from the iPhone, with Open in browser">
</p>

Click the plonk icon by the clock (or press Ctrl+Alt+P) to open the history. With no iPhone yet it shows the QR code and a checklist that follows along while you pair. After that it is a chat: screenshots and links from the iPhone on the left, what you send from the PC on the right. Type, paste or drop a file to send; it waits on the PC until the iPhone asks.

## Install

1. **[Download plonk.exe](https://github.com/dotsystemsdevs/plonk/releases/latest/download/plonk.exe)** and run it. No installer: it copies itself to `%LOCALAPPDATA%\Programs\plonk`, adds plonk to the Start menu and starts with Windows. A blue icon appears next to the clock. If Windows Firewall asks, tick **Private networks** and click **Allow**.
2. When Windows asks, **allow plonk on private networks**. That lets your iPhone reach it.
3. Start with Windows is on from the first run. Turn it off from the tray icon menu.

Windows may show a SmartScreen warning the first time, because the exe is not code signed yet. Click **More info**, then **Run anyway**. Or build it yourself, see [Build from source](#build-from-source).

Requirements: Windows 10 or 11, and an iPhone on iOS 14 or newer. Both on the same wifi.

## Set up your iPhone

1. Right click the plonk icon and choose **Pair iPhone...**. Scan the QR code with the iPhone camera.
2. On the page that opens, tap **Add plonk**. It copies your link to this PC and opens the shortcut.
3. Tap **Set Up Shortcut**, paste the link, then **Add Shortcut**.

That is it. Run it with **Hey Siri, plonk**, from the Shortcuts app, or put it on Back Tap (Settings, Accessibility, Touch, **Back Tap**, **Triple Tap**: plonk). The first run asks if the shortcut may connect to your PC. Choose **Always Allow**, not Allow Once.

**Automatic on iOS 27:** the shortcut carries a screenshot trigger. iPhone keeps it off after you add it, so the setup page has a step with an Open plonk button: tap the arrow next to Screenshot and turn on Automation.

The shortcut is [plonk on iCloud](https://www.icloud.com/shortcuts/94b6e7254f3a42268e1f73e01c4d29ca). It holds no address or token until you paste yours.

## How it works

```
iPhone                                    Windows PC
plonk shortcut  ── HTTP on your wifi ──>  plonk.exe puts it on the clipboard
```

plonk.exe is a small HTTP server on port 53318 inside your local network. The iPhone side is one standard iOS Shortcut, so there is nothing to install from the App Store. If your latest screenshot is less than two minutes old, the shortcut sends it (`POST /send`). Otherwise it fetches the PC clipboard (`GET /get`). Every request carries a random token that only your paired phone knows.

## Privacy and security

- No cloud, no account, no analytics. plonk never talks to the internet.
- Requests without the right token get `401`. The token is generated on first run and stored in `%APPDATA%\plonk\config.json`.
- Traffic is plain HTTP inside your network, because iOS Shortcuts refuse self signed certificates. Use plonk on networks you trust, like your home wifi. See [SECURITY.md](SECURITY.md).
- Everything received is saved in one folder, `Downloads\plonk`, like AirDrop. Clear the history and plonk offers to delete those files too.

## HTTP API

Use it from your own Shortcuts, scripts or curl. Pass the token in the path (`/t/<token>/...`), as header `X-Plonk-Token`, or as query `?t=`.

| Request | What it does |
| --- | --- |
| `POST /send` with `Content-Type: image/*` | Saves to `Downloads\plonk` and copies the image to the PC clipboard |
| `POST /send` with `Content-Type: text/plain` | Copies the text to the PC clipboard |
| `POST /send` with anything else | Saves to `Downloads\plonk` (name from header `X-Plonk-Name`) and copies the file |
| `GET /get` | Returns the PC clipboard: text, PNG image, or a single file (name in `X-Plonk-Name`). `204` if empty |
| `GET /setup` | Mobile page with the setup code |
| `GET /ping` | `{"ok":true,"name":"<pc name>"}` |

```sh
curl -X POST -H "Content-Type: text/plain" --data "hello" http://PC-IP:53318/t/TOKEN/send
```

Change the port with `port` in `config.json`.

## Build from source

No SDK or installs needed. On Windows:

```bat
app\build.cmd
```

It compiles with `csc.exe` from .NET Framework 4.8, which ships with Windows, and writes `app\bin\plonk.exe`.

## Roadmap

- [x] Windows tray app, iPhone to PC and PC to iPhone
- [x] One shortcut, installed from the setup page
- [x] History as a chat, send from the PC, pairing that follows along
- [ ] Send copied text and links from the iPhone, not only screenshots
- [ ] LocalSend protocol support
- [ ] Signed release

## FAQ

**Does it work without wifi, or across networks?**
No. The iPhone and the PC need to be on the same network. That is also why nothing ever touches the internet.

**How is this different from LocalSend or KDE Connect?**
Those are great, but you open an app and pick a device every time. plonk has no app on the phone: one Siri phrase or a tap on the back of the iPhone does it, and the result is already on your clipboard.

**Is the exe safe?**
The [build workflow](../../actions/workflows/build.yml) compiles it from this repository on every change, and each release lists the file's SHA256. You can also build it yourself in a few seconds with `app\build.cmd`.

**My PC got a new IP address and it stopped working.**
Open **Pair iPhone...** again, copy the new link and paste it into the Text action of the plonk shortcut. Giving the PC a fixed IP in your router avoids this.

**Mac or Android?**
Not yet. Windows and iPhone is the gap plonk fills.

## Uninstall

Quit plonk from the tray icon, delete `%LOCALAPPDATA%\Programs\plonk` and the plonk entry in the Start menu. Settings live in `%APPDATA%\plonk`, received files in `Downloads\plonk`. Delete the plonk shortcut on the iPhone and, if you used it, set Back Tap to None.

## Contributing

Issues and pull requests are welcome. Keep it small and simple, that is the whole point. See [CONTRIBUTING.md](CONTRIBUTING.md).

## License

[MIT](LICENSE)
