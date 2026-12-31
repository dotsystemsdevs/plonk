# plonk

Your iPhone, straight to your PC. Screenshots, links and files between iPhone and Windows in one tap.

- No account, no cloud, nothing leaves your wifi.
- Windows app next to the clock. The iPhone side uses Shortcuts and Back Tap, nothing from the App Store.
- LocalSend protocol support is planned.

Status: early. The website lives in `docs/` (GitHub Pages).

## Build

Windows only, no installs needed. Run `app\build.cmd`. It uses the C# compiler that ships with Windows and writes `app\bin\plonk.exe`.

## HTTP API (for iOS Shortcuts)

The app listens on port 53318 (set `port` in `%APPDATA%\plonk\config.json` to change it). Every request needs the token from the same file, as header `X-Plonk-Token` or query `?t=`. Wrong or missing token returns 401.

| Request | What it does |
| --- | --- |
| `POST /send` with `Content-Type: image/*` | Saves to `Pictures\plonk` and copies the image to the PC clipboard |
| `POST /send` with `Content-Type: text/plain` | Copies the text to the PC clipboard |
| `POST /send` with anything else | Saves to `Downloads\plonk` (name from header `X-Plonk-Name`) and copies the file |
| `GET /get` | Returns the PC clipboard: text, PNG image, or a single file (name in `X-Plonk-Name`). 204 if empty |
| `GET /setup?t=TOKEN` | Mobile page with the setup code for the Shortcuts |
| `GET /ping` | `{"ok":true,"name":"<pc name>"}` |

Example: `curl -X POST -H "X-Plonk-Token: TOKEN" -H "Content-Type: text/plain" --data "hello" http://PC-IP:53318/send`

License: MIT
