# Security

## How plonk is built

- plonk.exe listens on port 53318 on your local network and never connects to the internet.
- Every request needs a random 24 character token. Wrong or missing token returns `401`. Tokens are compared in constant time.
- The token lives in `%APPDATA%\plonk\config.json`. Delete that file and restart plonk to get a new token. Then update the setup code in your Shortcuts.

## Known limits

- Traffic is plain HTTP, because iOS Shortcuts do not accept self signed certificates. Someone on the same network who can watch your traffic could read what you send and see the token. Use plonk on networks you trust.
- Anyone who knows your setup code can send to and read your PC clipboard while plonk is running. Do not share the code or a screenshot of it.

## Reporting a problem

Please open a GitHub security advisory on this repository (Security tab, Report a vulnerability) instead of a public issue.
