# Syntax Keyboard Desktop

<!-- impeccable:product-schema 1 -->

## Platform

adaptive

## Stack

.NET MAUI Blazor Hybrid for Windows and Mac Catalyst. Bundled Razor UI uses native C# HID services, without WebHID or a local web server.

## Users

Syntax W909 owners configuring their own pad locally.

## Product Purpose

Select a physical control, inspect its current action and deliberately save a verified onboard mapping that persists without the application running.

## Capabilities and Constraints

The first release covers direct key/action mappings, shortcuts and US-layout typed text (with repeat), the joystick, encoder and two onboard profiles, matching the browser configurator's action types. An additional named-profile library is stored locally, with offline Windows/macOS starter presets for VS Code, the standalone GitHub Copilot app, Teams, Slack, Zoom, Chrome, Microsoft Edge, Figma and Discord, plus OBS Studio and Media & music for either platform. Users choose either onboard slot when loading a layout; the selected slot becomes active and only its mappings are replaced, preserving lighting and power settings. The standalone Copilot and OBS starters require custom app bindings rather than assuming defaults.

Keyboard, Profiles, Gallery, Lighting and App switching are separate top-level tabs. Local profiles have no app-imposed count limit and can be created offline. Gallery starters can create a new local profile or update a selected saved profile while retaining its identity and unspecified mappings. Profiles and Gallery show the chosen profile on the pad with each key labelled by its purpose; Gallery is read-only, while Profiles edits one control's purpose and assignment at a time with the Keyboard editor's action types. Saved profiles can be deleted after an inline confirmation; factory and first-seen originals are read-only and can't be deleted. Local library changes never implicitly write to the pad; the two hardware locations are labelled onboard slots.

Factory mappings remain available in Profiles and Gallery. Each real onboard slot is preserved on first read, with a full version-1 backup; no slot is switched just to capture it. First-seen originals are distinguished from factory defaults and protected against gallery replacement.

Optional focused-app rules select either onboard slot, with multiple apps per slot and a General fallback. Rules never load saved layouts. Automation is off by default, waits for stable focus and safe editor/device state, and pauses on switch errors or detected disconnect until explicitly resumed. The app must remain open; no tray or login service is included. Windows uses process names; Mac uses bundle IDs when its native foreground API is available, pending real-Mac validation.

Lighting has an offline gallery of built-in effects and locally saved editable RGB presets. A saved profile may optionally attach one lighting preset; profile loads preserve lighting when no attachment exists. Applying lighting is an explicit, confirmed, backed-up and verified hardware operation. A confirmed temporary preview restores the prior setting after 30 seconds or on close, but refuses restoration if external changes are detected. Demo mode never writes to the physical device.

Encoder turns cannot use macros. The receiver is read-only; configuration requires the cable. Advanced macro recording, power editing, full-profile restore/reset, automatic loading of saved layouts and 3D are deferred. Preserve existing unsupported data.

Windows and Mac Catalyst share the feature scope. Actual Mac signing, permissions and hardware acceptance remain unverified until tested on a real Mac.

## Brand Commitments

Inherit the existing Syntax wordmark and dark/yellow identity. The Syntax team has granted permission to use its official branding, as confirmed by the project owner. Branding permission does not by itself establish the Store publisher or imply endorsement. Use a flat clickable pad with an adjacent editor, explicit Apply and native desktop window/file interactions.

## Product Principles

- Local and driverless.
- Reads first; no live configuration writes from editing fields.
- Back up before changing configuration and verify saved bytes.
- Report hardware failures and uncertain writes honestly.
- Preserve unfamiliar settings rather than replacing them with defaults.
