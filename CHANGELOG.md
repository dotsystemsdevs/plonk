# Changelog

All notable changes to plonk. The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and versions follow [Semantic Versioning](https://semver.org/).

## [Unreleased]

### Fixed
- Opening plonk by hand now shows the QR pair window every time, not only on first run.
- Opening plonk while it is already running shows the pair window instead of doing nothing.
- Start with Windows launches quietly to the tray (`--background`).
- The setup page on the iPhone shows the new logo and step by step instructions after the code.

## [0.1.0] - 2026-12-31

### Added
- Windows tray app with a local HTTP receiver on port 53318.
- iPhone to PC: screenshots and files land on the PC clipboard, saved to `Pictures\plonk` and `Downloads\plonk`.
- PC to iPhone: `GET /get` returns the PC clipboard (text, image or file).
- Pair window with a QR code and a one line setup code for iOS Shortcuts.
- Token on every request, compared in constant time.
- Recent menu and Start with Windows.

[Unreleased]: https://github.com/dotsystemsdevs/plonk/compare/v0.1.0...HEAD
[0.1.0]: https://github.com/dotsystemsdevs/plonk/releases/tag/v0.1.0
