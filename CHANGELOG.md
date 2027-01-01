# Changelog

All notable changes to plonk. The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and versions follow [Semantic Versioning](https://semver.org/).

## [Unreleased]

### Added
- plonk warns when Windows Firewall blocks it (a dismissed prompt leaves a silent Block rule) and opens the page to fix it.
- A card pops up bottom right when something arrives: the screenshot, Copied, a Copy button, Open, and you can drag the image into any app.
- History window (click the tray icon): everything between the iPhone and the PC as a chat, iPhone on the left, PC on the right. Click to copy, double-click to open. Stored only on this PC.
- The plonk shortcut now carries an iOS 27 screenshot trigger, so every screenshot lands on the PC by itself with nothing extra to set up.
- A small request log in `%APPDATA%\plonk\log.txt` (method, path, sizes, status; never the token), kept under 100 KB.

### Changed
- First run installs plonk to `%LOCALAPPDATA%\Programs\plonk` with a Start menu entry, so the download can go and the firewall rule stays with one path. Run with `--portable` to skip.
- Start with Windows is on by default, like LocalSend and Phone Link, so screenshots still land after a restart.
- Opening plonk again shows the history once you have paired, not the QR code.
- The tray tooltip says if plonk is ready.
- Clearer setup: a start screen that shows what plonk does, three steps (Copy link, Add plonk, try it), every tap spelled out including Get Shortcut.
- Setup tells you to tap Always Allow, so the shortcut stops asking every time.
- Back Tap tip now suggests Triple Tap, since Double Tap is often taken.

### Fixed
- Asking Siri for plonk within two minutes of a screenshot now brings the PC clipboard instead of sending the screenshot again.
- An image sent to the bare link (without `send` at the end) is now saved instead of refused with 404. A bare GET brings the PC clipboard.

## [0.1.2] - 2026-12-31

### Fixed
- The Add plonk shortcut now asks for your link when you add it. In 0.1.1 it skipped the question, so the shortcut had no address.

## [0.1.1] - 2026-12-31

### Changed
- One shortcut instead of two. **plonk** sends your screenshot if it is less than two minutes old, otherwise it brings the PC clipboard to the iPhone. Siri works out of the box, Back Tap is optional.
- The setup page has one **Add plonk** button that copies your link and opens the shortcut. The manual build guide is gone.

### Fixed
- Opening plonk by hand now shows the QR pair window every time, not only on first run.
- Opening plonk while it is already running shows the pair window instead of doing nothing.
- Start with Windows launches quietly to the tray (`--background`).
- The setup page on the iPhone shows the new logo.

## [0.1.0] - 2026-12-31

### Added
- A card pops up bottom right when something arrives: the screenshot, Copied, a Copy button, Open, and you can drag the image into any app.
- History window (click the tray icon): everything between the iPhone and the PC as a chat, iPhone on the left, PC on the right. Click to copy, double-click to open. Stored only on this PC.
- Windows tray app with a local HTTP receiver on port 53318.
- iPhone to PC: screenshots and files land on the PC clipboard, saved to `Pictures\plonk` and `Downloads\plonk`.
- PC to iPhone: `GET /get` returns the PC clipboard (text, image or file).
- Pair window with a QR code and a one line setup code for iOS Shortcuts.
- Token on every request, compared in constant time.
- Recent menu and Start with Windows.

[Unreleased]: https://github.com/dotsystemsdevs/plonk/compare/v0.1.2...HEAD
[0.1.2]: https://github.com/dotsystemsdevs/plonk/compare/v0.1.1...v0.1.2
[0.1.1]: https://github.com/dotsystemsdevs/plonk/compare/v0.1.0...v0.1.1
[0.1.0]: https://github.com/dotsystemsdevs/plonk/releases/tag/v0.1.0
