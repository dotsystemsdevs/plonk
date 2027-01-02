# Changelog

All notable changes to plonk. The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and versions follow [Semantic Versioning](https://semver.org/).

## [Unreleased]

### Removed
- Search in the history. It was one more button for a list of at most 100 items.

## [0.1.4] - 2027-01-02

### Added
- plonk has its own icon in the exe, so Start, the taskbar and Explorer show the plonk mark. Pin it to the taskbar: a click opens the history.
- Send from the PC like a chat: type or paste in the message box at the bottom of the history (Enter sends, a pasted picture goes straight away), + for a file, or drop files anywhere on it. They wait on the PC until the iPhone asks (Hey Siri, plonk) and then show as Delivered.
- The history shows when the iPhone was last seen and how many items are waiting for it.
- Links from the iPhone get their own card with Open in browser, and open with a double-click in the history.
- Search in the history with the search button or Ctrl+F. The history opens at the newest, with a dark scroll bar.
- Quiet mode: no arrival card while Windows is in Do not disturb, a game or a presentation. It still lands on the clipboard and in the history.
- Live setup inside the history: with no iPhone yet the history opens as the QR code and a checklist that ticks off firewall, setup page opened and first screenshot as they happen (the QR button brings it back). The setup page on the iPhone shows It works the moment the PC gets the first screenshot.
- Screenshots taken one after another become one album card. Click a picture to copy it, double-click to open, +N shows the rest.
- Drag a picture or file from the history straight into any app.
- Send again and Remove from history on the right-click menu.
- One time stamp for a run of messages in the same minute, like a chat.
- The message box grows up to five lines (Shift+Enter for a new line), and Ctrl+V works anywhere in the history.
- Ctrl+Alt+P opens the history from anywhere.
- The tray tip shows how many items wait for the iPhone.

### Changed
- New look on the PC, in line with Windows 11: Segoe UI Variable and the system icons, smooth corners drawn by Windows, dark menus, and the plonk blue as the only accent.
- History: icon buttons for Pair, Clear and Close, Today and Yesterday between the days, chat bubbles with a tail corner, and a short slide-in when it opens.
- The arrival card looks like a Windows notification, slides in from the right, and a thin line along the bottom shows how long it stays (it waits while the mouse is on it).

## [0.1.3] - 2027-01-01

### Added
- plonk warns when Windows Firewall blocks it (a dismissed prompt leaves a silent Block rule) and opens the page to fix it. It reads the firewall through its own API, so it works on any Windows language and only for the network you are on.
- A card pops up bottom right when something arrives: the screenshot, Copied, a Copy button, Open, and you can drag the image into any app.
- History window (click the tray icon): everything between the iPhone and the PC as a chat, iPhone on the left, PC on the right. Click to copy, double-click to open. Stored only on this PC.
- The plonk shortcut now carries an iOS 27 screenshot trigger. iPhone keeps imported triggers off, so setup has a Turn on automatic step with a button that opens plonk in Shortcuts.
- A small request log in `%APPDATA%\plonk\log.txt` (method, path, sizes, status; never the token), kept under 100 KB.

### Changed
- iPhone setup is one page that fits one screen: Add plonk, Copy your link, Paste and turn on (the link goes in the Text box on the same screen as Automation), Take a screenshot. iOS drops import questions on shortcuts with a trigger, so there is no paste prompt any more.
- Drag the history header to move it. Once moved it stays open like a normal window, has a close button and remembers where you put it.
- The request log shows which device sent each request (its local IP).
- The history opens like the Wi-Fi flyout: above the clock, no taskbar button, closes when you click elsewhere or press Esc. Click the tray icon again to close it.
- The Start menu entry has the plonk icon, so Windows search finds plonk.
- Everything received lands in one folder, `Downloads\plonk` (screenshots used to go to `Pictures\plonk`). Clearing the history can delete those files too.
- First run installs plonk to `%LOCALAPPDATA%\Programs\plonk` with a Start menu entry, so the download can go and the firewall rule stays with one path. Run with `--portable` to skip.
- Start with Windows is on by default, like LocalSend and Phone Link, so screenshots still land after a restart.
- Opening plonk again shows the history once you have paired, not the QR code.
- The tray tooltip says if plonk is ready.
- Clearer setup: a start screen that shows what plonk does, four steps (Copy link, Add plonk, Turn on automatic, Try it), and it tells you to tap Replace if you had plonk before, every tap spelled out including Get Shortcut.
- Setup tells you to tap Always Allow, so the shortcut stops asking every time.
- Back Tap tip now suggests Triple Tap, since Double Tap is often taken.

### Fixed
- History window no longer leaks memory or freezes on each arrival, and a very long copied text no longer wipes the history.
- Dragging the image out of the arrival card no longer fails if the card closes mid-drag.
- Setup no longer shows Step 4 of 3 on the last page.
- Installing a new plonk while an old one runs replaces it instead of giving up.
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

[Unreleased]: https://github.com/dotsystemsdevs/plonk/compare/v0.1.4...HEAD
[0.1.4]: https://github.com/dotsystemsdevs/plonk/compare/v0.1.3...v0.1.4
[0.1.3]: https://github.com/dotsystemsdevs/plonk/compare/v0.1.2...v0.1.3
[0.1.2]: https://github.com/dotsystemsdevs/plonk/compare/v0.1.1...v0.1.2
[0.1.1]: https://github.com/dotsystemsdevs/plonk/compare/v0.1.0...v0.1.1
[0.1.0]: https://github.com/dotsystemsdevs/plonk/releases/tag/v0.1.0
