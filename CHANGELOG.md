# Changelog

## [Unreleased]

### Added

- Immutable artifact names containing runtime version, platform, source commit, and GitHub Actions run ID.
- Full commit/tree build manifests, complete package SHA-256 coverage, post-upload evidence, and a fail-closed handoff verification script.
- Positive, wrong-commit, and legacy-artifact provenance regression checks.
- Exact platform/repository/runtime handoff checks plus wrong-tree, wrong-platform, byte-tamper, schema-v1 legacy, and manifest-inventory inconsistency regression cases.
- Opt-in local Smart Caps settings and personal exceptions through verified direct text adapters.
- Mahou-only session counters for performed and reverted Smart Caps corrections.
- Smart Caps strings in the common English and Russian localization dictionaries.

### Changed

- Smart Caps now corrects accidental uppercase letters anywhere after the first letter of each word segment, including a third initial capital and capitals in the middle; all-caps words remain unchanged.
- AutoSwitch dictionary startup now parses once with forward-only bounded indexes and derives the displayed count from that same result.
- AutoSwitch now removes the typed word together with the Space that triggered it and types a Space after the replacement exactly when AutoSwitch `SpaceAfter` is enabled. With the default `AddOneSpaceToLastWord=true` and `SpaceAfter=true` the previous candidate dropped that Space (`ghbdtn мир` became `приветмир`).
- AutoSwitch rule matching uses a case-insensitive first-match index published with the parsed dictionary instead of lowercasing every rule on each Space; empty aliases never match.
- Tray icons are rendered at the real notification-area size for the current display scale instead of a fixed 16×16 bitmap stretched by Windows. The text icon is a centered, bold two-letter label (`RU`, `EN`) fitted inside a rounded badge in the configured layout colors (or directly on the taskbar with an automatically readable color when the background is transparent); flags keep pixel-sharp edges; the default and symbol-ignore butterflies use the matching frame of the application icon.
- The tray tooltip is now just `Mahou`, so Windows 11 no longer clips it.
- Windows startup and restart from the tray menu keep the custom profile folder (`/C "folder"`) Mahou was started with; before, both silently fell back to the default `%APPDATA%\MIXANIZM Mahou` profile.

### Security

- Generic artifact names are forbidden; build artifacts are uploaded only after deterministic rebuild, security, manifest, checksum, and provenance checks pass.
- Build workflows use read-only permissions, disable persisted checkout credentials, and never commit or push generated evidence.
- Third-party workflow actions are pinned to full commit SHAs, with readable release-version comments.
- Artifact verification cross-checks `build-manifest.json.files` against the payload, actual file hashes, and `SHA256SUMS.txt`.
- Smart Caps is prohibited from using synthetic selection, keyboard rewriting, clipboard mutation, or unsupported text controls.
- The status counter stores only numeric session totals and never exposes typed word content.

### Fixed

- The Smart Caps tab no longer stays in English when Mahou uses the `Русский` interface language.
- The long Smart Caps description is laid out dynamically instead of being clipped.
- Collapsed-caret `Insert` no longer uses generated blue selection.
- Modern Windows Notepad/RichEdit is contained as a safe no-op until a dedicated direct adapter exists.
- Fixed the high-CPU startup hang caused by repeatedly copying and rescanning the remaining multi-megabyte AutoSwitch dictionary.
