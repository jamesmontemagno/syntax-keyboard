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

Keyboard, Profiles, Gallery, Lighting, App switching and Settings (a gear tab holding the tray/menu bar and startup preferences) are separate top-level tabs. Local profiles have no app-imposed count limit and can be created offline. Gallery starters can create a new local profile or update a selected saved profile while retaining its identity and unspecified mappings. Profiles and Gallery show the chosen profile on the pad with each key labelled by its purpose; Gallery is read-only, while Profiles edits one control's purpose and assignment at a time with the Keyboard editor's action types. Saved profiles can be deleted after an inline confirmation; factory and first-seen originals are read-only and can't be deleted. Local library changes never implicitly write to the pad; the two hardware locations are labelled onboard slots.

Factory mappings remain available in Profiles and Gallery. Each real onboard slot is preserved on first read, with a full version-1 backup; no slot is switched just to capture it. First-seen originals are distinguished from factory defaults and protected against gallery replacement.

Optional focused-app rules select either onboard slot and can each name a saved profile to load into it, with multiple apps per slot and a General fallback. Rules are added from a picker of running and suggested apps, with manual entry as a fallback; the running-app list is read only while the picker is open and never stored. A rule's profile is loaded only when the slot holds something else, after three seconds of stable focus, writing only what differs after a recovery backup; slot-only switches wait one second. The Keyboard tab shows which saved profile the active slot holds (matched by content, Edited when changed after this app loaded it, Custom mappings otherwise) and can load another one into it after an inline confirmation. Automation is off by default, waits for stable focus and safe editor/device state, waits through unplugs, and pauses on switch or detection errors until explicitly resumed. Slot changes made with the pad's own profile keys are followed and pause automation, and never discard an unsaved edit. While automation is on, closing the window can keep the app in the Windows tray or Mac menu bar (a setting, on by default), with status, pause/resume, slot picks, open and quit. An off-by-default setting always hides the app there instead (on Windows, minimizing too), even with switching off. Launch at login is opt-in. Cable connections can be made automatically (on by default); the read-only receiver never is. Windows uses process names; Mac uses bundle IDs. Mac menu bar close/reopen and the app-picker UI were exercised; login-item behavior, automatic foreground switching and menu-driven slot writes remain unverified.

Lighting has an offline gallery of built-in effects and locally saved editable RGB presets, using the corrected record layout (speed, direction, inverted brightness). A saved profile may optionally attach one lighting preset; profile loads preserve lighting when no attachment exists. Applying lighting is an explicit, confirmed, backed-up and verified hardware operation. A confirmed temporary preview restores the prior setting after 30 seconds or on close, but refuses restoration if external changes are detected. Demo mode never writes to the physical device.

Each of the 15 keys can have a custom legend and keycap color, matching the browser configurator. Keycaps are display-only and global, stored locally and included in recovery backups; they are never written to the pad.

Encoder turns cannot use macros. The receiver is read-only; configuration requires the cable. Advanced macro recording, power editing, full-profile restore/reset, automatic loading of saved layouts and 3D are deferred. Preserve existing unsupported data.

Windows and Mac Catalyst share the feature scope. A signed Apple Silicon Mac build has been exercised with USB reads, input callbacks, reconnect and reversible direct-key and text-macro writes; broader Mac hardware and distribution acceptance remain outstanding.

## Brand Commitments

Keep the dark/yellow identity on both platforms. Windows retains the Syntax name and wordmark with permission; macOS is W909 Keyboard Configurator and does not show the Syntax wordmark. Branding permission does not by itself establish the Store publisher or imply endorsement. Use a flat clickable pad with an adjacent editor, explicit Apply and native desktop window/file interactions.

## Product Principles

- Local and driverless.
- Reads first; no live configuration writes from editing fields.
- Back up before changing configuration and verify saved bytes.
- Report hardware failures and uncertain writes honestly.
- Preserve unfamiliar settings rather than replacing them with defaults.
