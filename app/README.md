# Syntax Keyboard Desktop

A local .NET MAUI Blazor Hybrid companion for the Syntax W909. The Razor editor is bundled with the native application; it needs neither a browser nor a web server. Device communication is C# calling the operating system's HID APIs.

## Get the app

- **Windows:** [Syntax Keyboard Configurator on the Microsoft Store](https://apps.microsoft.com/detail/9p9w88kvvztx?hl=en-US&gl=US&ocid=pdpshare)
- **macOS:** [W909 Keyboard Configurator beta on TestFlight](https://testflight.apple.com/join/FyUX6DCG)

## Status

Windows builds and native cable reads have been verified with firmware `2.3.0400`. On one Apple Silicon Mac, a signed Mac Catalyst development build was tested with the same firmware over USB: connection, Input Monitoring, live key selection, unplug/reconnect, backup, and reversible direct-key and text-macro writes with physical output confirmation. Intel, receiver operation, other macro types, lighting writes, profile switching, and Store distribution remain unverified on Mac.

The [browser configurator](../web/) is also available without installing the desktop app.

## Store releases and assets

[Store setup](store/README.md) documents the Windows x64/ARM64 upload bundle,
universal Mac Catalyst signing, Internal Testing / TestFlight staging, required
identities/secrets, listing copy, privacy policy,
and reproducible original artwork and shared-UI previews. Uploads are opt-in;
real Store records, final native screenshots and platform acceptance are required
before publishing. No Mac hardware support is implied by these workflows.

## Included

- An accurate flat pad editor for the 15 main keys, knob press/turns, joystick press/directions and the small RGB switch on the pad's underside (factory: LED mode cycle).
- Custom keycaps: your own legend and color for each of the 15 keys, shown on the on-screen pad only.
- Keyboard keys, modifier shortcuts, typed text (US layout), media/system/device actions, and disabling a control, matching the browser configurator's action types. Shortcuts and text can repeat up to 255 times.
- Both onboard profiles, with explicit switching of the pad's active profile. The app follows slot changes made with the pad's own profile keys.
- Local drafts, explicit Apply, recovery snapshots and exact read-back verification.
- Native vendor input reports for held-key feedback and optional press-to-select.
- A clearly labelled demo that never opens the physical keyboard.
- A persistent local profile library and offline starter gallery: Windows/macOS VS Code, Teams, the standalone GitHub Copilot app, Slack, Zoom, Chrome, Microsoft Edge, Figma and Discord, plus OBS Studio and Media & music for either platform.
- Pad-based profile editing: pick any control to change its purpose and assignment, and delete profiles you no longer need.
- Opt-in focused-app rules selecting onboard slot 1 or 2, optionally loading a saved profile into it, with a General fallback.
- Protected factory mappings and first-seen onboard mappings in Profiles and Gallery.
- An offline lighting gallery with editable, reusable presets and optional profile attachments.
- Explicit lighting Apply and a confirmed, time-limited on-pad preview with guarded restoration.

## Profile library and gallery

The top navigation separates **Keyboard**, **Profiles**, **Gallery** and **App switching**. Your saved profiles have **no app-imposed count limit** and live in the app-data `Profiles` directory. Only the hardware has **two onboard slots**, labelled separately in Keyboard.

**Factory defaults** are saved locally on startup and are always offered in Gallery. On a real connection, each onboard slot is also preserved the first time this installation reads it, before any mapping writes. These entries are labelled **First seen**, not factory: they may already contain your customizations. The inactive slot is captured when you explicitly switch/load it or an enabled rule selects it; connecting alone never switches slots to collect defaults. Originals cannot be overwritten by gallery actions. Create a copy to customize them. Complete version-1 backups of first-seen slots, including hidden settings, are kept in `Profiles\Originals`; profile-library entries themselves contain mappings only. Device identity is installation/connection-specific; a different USB identity can create another original. Demo mode never creates hardware originals.

In Profiles, create a named profile with factory mappings without connecting a pad, or save the current pad mappings as a new profile. In Gallery, preview a starter and choose **Create a new profile** or select an existing saved profile and explicitly confirm **Apply to saved profile**. Applying to an existing profile keeps its name/identity and any controls the starter does not specify. New profiles combine factory mappings with the starter. Neither action writes to the pad.

Both views show the selected profile on the pad, with each key labelled by its purpose. Both lists scroll within a fixed height. In Gallery the pad is read-only: select a control to see its purpose and assignment. In Profiles, select a control in a saved profile to edit its **purpose** (1-60 characters) and its assignment, using the Keyboard editor's action types (Key, Shortcut, Type text, Media & more and Disable). **Save to profile** updates only that control in the local profile. A profile can hold up to 16 macros (shortcuts and typed text). While a change is unsaved, other keys, the profile list and loading are locked until you save or cancel. **Delete this profile** removes a saved profile from this computer after an inline confirmation; whatever is already on the pad's onboard slots stays there. Factory defaults and first-seen originals are read-only and can't be deleted.

To use a saved profile, open Profiles, review the profile and choose onboard slot 1 or 2 before loading it. Or, on the Keyboard tab, pick it from the list beside the onboard slot buttons and confirm **Load into slot N** to load it into the active slot. Next to that list, Keyboard shows which saved profile the active slot holds, found by comparing mappings and macros (and attached lighting). **Edited** means the slot changed after this app loaded that profile into it during this run; **Custom mappings** means no saved profile matches. The selected slot becomes active before loading and stays active, even if loading cannot finish. Loading writes only the mappings, macros and attached lighting that differ, so reloading a profile the slot already holds writes nothing. Lighting is applied only when the profile has an attached preset; it preserves lighting otherwise, along with sleep settings and the undocumented second knob table. Your other local profiles remain available regardless of which two layouts are on the pad.

Starter profiles are based on the official shortcut references linked in each preview. VS Code, Teams, Slack, Zoom, Chrome, Microsoft Edge, Figma and Discord entries use default US-layout desktop shortcuts; custom keymaps and focus can change their behavior. The **standalone GitHub Copilot app** entry is deliberately a setup-required starter: assign its suggested F13-F18 keys in the app's Help > Keyboard Shortcuts UI. These are not falsely labelled as working default IDE shortcuts. **OBS Studio** has no default hotkeys, so its starter sends F13-F24 for you to bind in Settings > Hotkeys, and **Discord** needs F13 bound to Push to Talk. Teams, Copilot, Slack, Zoom and Discord presets deliberately omit send-message/prompt and hang-up shortcuts.

To customize a starter, create a profile from it in Gallery and edit its controls in Profiles, or load it, edit mappings on the Keyboard tab and save the pad as a new profile. Saved layouts are loaded automatically only by App switching rules you give a profile. During loading, don't press controls on the pad: firmware writes cannot be atomic. Macro slots referenced by untouched/hidden mappings and unreferenced macro data are protected; if there is insufficient safe capacity, loading fails before any mapping write. Switching to the chosen slot may already have occurred. Recovery backups are created before switching and before loading mappings.

## Lighting gallery

Open **Lighting** to browse the W909's built-in firmware effects, adjust brightness, speed, direction (for effects that travel across the pad) and the seven-color RGB palette, then save reusable presets locally. The on-screen animation is illustrative; the keyboard renders the actual firmware effect. Selecting and editing presets never changes the pad.

Each effect record is `[speed, direction, brightness, color mask, 7 × R,G,B]`, with brightness inverted on the wire (0 is brightest), as found in syntaxfm/keyboard#12. Earlier builds of this app wrote brightness into the speed byte and speed into the direction byte. The firmware doesn't run a flowing effect whose direction isn't 0 or 1, which is why themed presets such as Code blue, Copilot violet, Sunset and Ember didn't work on the pad. The built-in presets are corrected. Custom presets saved by those builds are written with a forward direction so they run, but their brightness and speed may need setting again and re-saving.

On firmware 2.3.0400, hardware checks confirmed that Flowing water fills the keys in physical order and clears them in reverse, while Mono water, Neon and Ambilight generate their own spectra and ignore saved palette colors. The palette controls are disabled for those modes so the preview cannot imply that the pad will use colors it ignores. The on-screen Mono water, Neon and Ambilight animations are illustrative approximations of the observed firmware behavior; Flowing water and Enraptured use the observed key-by-key fill and reverse-clear sequence. Code blue and Aurora now use Flowing water so their blue and green/cyan/violet palettes are actually used by the firmware.

A saved profile can carry one lighting preset. Attach or remove it in Lighting; this changes only the local profile. Loading a profile with an attachment applies its lighting to the selected onboard slot, while profiles without an attachment preserve that slot's current lighting. Saved presets and profile attachments are local library data, not part of version-1 device backups.

To change lights directly, connect by USB, reload the pad, select a preset, confirm the visible change and choose **Apply lighting**. The app backs up first, writes the selected effect record before updating the active lighting header, then verifies the result. Other effect records and header bits are preserved. **Preview on pad** uses the same explicit confirmation and backup but is temporary: it restores the prior lighting after 30 seconds or when requested, and also attempts restoration when the app closes. Restore checks that the active slot and current lighting still match the preview; if the pad changed externally, it refuses to overwrite the new state and leaves the recovery backup available. No hardware lighting writes are performed in demo mode.

## Automatic app switching

Open **App switching**, add any number of app rules, select slot 1 or 2 for each, and choose a **General** fallback slot. Each rule, and General, can also name a saved profile: focusing the app then selects the slot and, when the slot holds something else, loads that profile into it. For example, VS Code can use slot 1 with your VS Code profile while General uses slot 1 with Factory defaults. A rule set to **Keep what's in the slot** only selects the slot, so you can still load layouts into slots yourself in Profiles or Keyboard. Multiple apps can share a slot; this does not put more than two layouts onboard. When apps sharing a slot name different profiles, moving between them rewrites the slot, and the page points this out. Give your two most-used profiles a slot each so moving between their apps is only a slot switch. A rule whose profile was deleted is flagged, can't be saved until you change it, and pauses automation if it's already saved.

Windows rules match exact process names, case-insensitively (`Code.exe` and `Code` are equivalent). Mac rules match bundle IDs. **Add app** opens a picker instead of asking you to type identities. It shows **Running now**, which lists apps with a normal window on Windows (name and icon from the exe) or regular Dock apps on Mac (`NSWorkspace`). It also shows **Suggested**: known apps such as VS Code, Teams, Slack, Zoom, Edge, Chrome, Figma, Discord and OBS. Search filters both lists. **Add last focused** adds the app you used just before returning to the configurator. If an app isn't listed, enter its process name or bundle ID by hand. The running-app list is read only while the picker is open and is never saved or sent anywhere; only the rules you add are stored. Only app identity is read: no window titles, keystrokes or app content. Detection polls every 500 ms without installing keyboard hooks. No recognized foreground app means no switch; the configurator itself never triggers General.

Switching is **off by default**. Check **Automatically switch onboard slots** and save to authorize automatic slot-switch writes and, for rules with a profile, profile loads. The setting and rules persist in app-data `AppSwitching.json`. A focused app must stay unchanged for one second before a slot switch and three seconds before a profile load, so quickly passing through apps never rewrites the pad. Already-active destinations are skipped, and a profile load is skipped when the slot's contents (read since connecting) already match the profile. Automation waits while device work is running, editor drafts exist, the pad needs reloading, firmware is unacknowledged, or the connection is absent/read-only. Slot switches use the existing serialized, backed-up and verified profile-switch operation and rewrite nothing else. Profile loads use the same operation as loading from Profiles: a recovery backup, then only the mappings, macros and attached lighting that differ, verified by reading the slot back. Sleep settings and the second knob table are never rewritten. If the slot doesn't match the profile after loading, automation pauses instead of trying again on every focus change.

Pressing a profile key on the pad itself (factory: the knob press cycles slots) is followed: once the pad settles, the app reads the active slot, shows it and pauses automation until you **Resume**, so your choice sticks. If an edit is unsaved, nothing is reloaded; the app warns once that the pad is on another slot and you cancel the edit or switch the pad back before applying. During an on-pad lighting preview, following waits until the preview is restored.

When the pad is unplugged, automation waits and switches again once a writable USB connection is back. A switch error or a focused-app detection failure pauses automation without retry. Reconnect or reload as appropriate, then explicitly **Resume**. You can also pause it yourself. Demo mode can exercise rules without touching physical hardware.

### Tray, menu bar and startup

Open the **Settings** tab (the gear at the end of the tabs). Its **Tray & startup** card (**Menu bar & startup** on Mac) applies immediately; the switching hint on App switching links there too:

- **Keep running in the system tray / menu bar when the window is closed** (on by default) only takes effect while automatic switching is on. Closing the window then hides it and monitoring continues. The tray icon is a yellow `1` or `2` for the active onboard slot, gray while automation is paused, and an outlined dash with no pad connected; the Mac menu bar item shows the slot number, "paused", or a dash. Both show the pad status and let you **Pause/Resume automatic switching**, **Use onboard slot 1/2**, open the app, or quit it. Picking a slot there pauses automation until you resume it, so your choice sticks. Slot picks are refused while an edit is unsaved or the connection isn't a writable USB one. With switching off, or with this setting off, closing the window quits the app as before.
- **Always hide to the system tray** (**Always keep running in the menu bar** on Mac) is off by default. When on, the tray icon or menu bar item stays available even with automatic switching off. On Windows, minimizing or closing the window hides it to the tray instead of the taskbar; on Mac, closing the window keeps the app in the menu bar. Quit from the tray icon or menu bar item. Login starts with this on stay hidden too.
- **Launch at login** is off by default. Store (MSIX) builds use the package's `StartupTask`. Unpackaged development builds write the per-user `HKCU\...\CurrentVersion\Run` value `SyntaxKeyboard`. Mac uses `SMAppService.mainApp` (macOS 13+) and opens the window at login. Windows login starts pass `--background`, so the app starts hidden in the tray when switching and keep-running are on, or when always-hide is on; otherwise the window opens. If the startup entry is turned off in Task Manager or Windows Settings, the checkbox is disabled and **Open Startup apps settings** takes you there. On Mac, an entry awaiting approval in Login Items shows **Open Login Items settings**.
- **Connect automatically over USB** (on by default) scans every few seconds for a cable-connected pad, connects and reads its settings without changing anything, and reconnects after an unplug. Choosing **Disconnect** pauses this until you connect again or turn the setting back on. The 2.4G receiver never connects automatically.

The app is single-instance. Launching it again brings the existing window forward, and a second `--background` launch exits quietly. Preferences are stored in app-data `Preferences.json`.

Windows detection, the tray, launch at login (Run key) and single-instance behavior are covered locally. Mac Catalyst uses the public `NSWorkspace` foreground and running-app APIs, an `NSStatusItem` menu bar item and `SMAppService` through Objective-C interop. An unavailable foreground API pauses automation visibly. Menu bar close/reopen and the app-picker UI were exercised on a Mac; login-item behavior, automatic foreground switching and menu-driven slot writes remain unverified there.

## Shortcuts and typed text

The editor's action types match the browser configurator: **Key**, **Shortcut**, **Type text**, **Media & more** and **Disable**. Shortcuts and typed text are stored in the active profile's 16 macro slots and can repeat 1-255 times. Typed text uses the US keyboard layout (letters, digits, symbols, space, Tab and Enter) with a 1-1000 ms delay between keys, and is limited to the 508 bytes of macro data a slot holds. The editor shows how much of that the text uses. When a key stops using a macro slot that nothing else references, the slot is cleared, as the browser configurator does. Macros the editor can't recognize (mouse events, mixed sequences) are shown as "Keep as is" and preserved unless you choose another action. Encoder turns only take direct actions.

Advanced macro recording, power editing, restore/reset and 3D are not included yet. Existing complex macros and unfamiliar actions are preserved, not reinterpreted or cleared. OS support determines what media, launcher and system usages actually do.

The knob press is matrix index 34 (factory: cycle profiles) and the underside RGB switch is index 2, as confirmed in syntaxfm/keyboard#7. Layouts saved by earlier builds of this app kept the knob press at index 2, so that action now shows on the RGB switch; reassign it in Profiles if needed.

## Keycaps

Select one of the 15 keys on the Keyboard tab and use **Keycap** below the editor to change how it looks in the app, as in the browser configurator (syntaxfm/keyboard#9). Type a legend of up to eight characters (it can be blank), pick one of the spare caps (Syntax., SHIP IT!, Escape and the letter caps) or choose a color from the swatches or **Any color**. Text switches between dark and light ink to stay readable. **Reset to the factory keycap** removes the customization.

Keycaps are display only: they apply to every profile, are never written to the pad and are saved in app-data `Keycaps.json`. The knob, joystick and RGB switch can't be changed. Recovery backups include them in a `keycaps` field the browser configurator understands.

## Windows

Prerequisites: .NET SDK 11.0.100 or its servicing patches, the `maui-windows` workload, Windows App SDK prerequisites and WebView2 Runtime. Visual Studio's .NET MAUI workload provides the normal desktop tooling.

From the repository root:

```powershell
dotnet workload install maui-windows
dotnet build app\src\SyntaxKeyboard.App -f net11.0-windows10.0.19041.0
dotnet run --project app\src\SyntaxKeyboard.App -f net11.0-windows10.0.19041.0
```

In VS Code's Agents window, the **Run** button offers **Run desktop app (Windows)**, **Restore desktop dependencies (Windows)**, and **Test core (no hardware)** from [`.vscode/tasks.json`](../.vscode/tasks.json). New worktrees automatically restore the Windows app's dependencies; install the prerequisites above first. The core-test task explicitly disables the opt-in hardware tests.

Connect the pad using a USB **data** cable. With **Connect automatically over USB** on (the default), the app connects by itself within a few seconds; otherwise select **Scan for a pad**, then **Connect**. Close other configurators if the device is busy. No replacement HID driver is required. The 2.4G receiver can read settings only while the pad is in receiver mode; it cannot save or switch profiles. Bluetooth configuration is not supported.

Configuration uses feature report 6 on vendor page `0xFF01`. Live key state uses report 5 on page `0xFF00`, a separate collection/handle on Windows. The app does not open the standard keyboard/mouse collections or install global keyboard hooks.

## Mac Catalyst handoff

Use a Mac with a compatible Xcode/.NET 11 Apple workload pairing. Consult the workload's required Xcode version rather than assuming any installed Xcode is compatible.

```sh
dotnet workload install maui-maccatalyst
dotnet build app/src/SyntaxKeyboard.App -f net11.0-maccatalyst -p:RuntimeIdentifier=maccatalyst-arm64
```

For Intel use `maccatalyst-x64`; distribution builds must cover both intended architectures. Windows cannot validate either Apple binary.

The transport calls IOHIDManager/IOHIDDevice directly and uses a dedicated run loop for input callbacks. The sandbox entitlement enables USB access. `com.apple.security.network.client` is also required: under App Sandbox, the WKWebView WebContent process exits at launch without it ("Application does not have permission to communicate with network resources"), leaving BlazorWebView blank. Debug builds add it automatically, so only signed Release/Store builds show the problem. The app itself makes no network requests. A real, consistently signed build is needed for meaningful permission testing. If macOS denies HID access, inspect **System Settings > Privacy & Security > Input Monitoring**; do not grant Accessibility or disable system protections speculatively.

On macOS 27.2.1 / Apple Silicon with Xcode 27.2, a signed development build discovered the vendor interface, read firmware and profile data, exported a backup, received report-5 key states, recovered after Input Monitoring was enabled, and reconnected after unplugging. Separately approved Key 1 direct-key and text-macro changes were read back, physically confirmed, restored, and verified. The macro test also required restoring unused raw slot bytes separately, as described below. This does not establish support for untested Mac configurations or operations. If Catalyst/IOKit is blocked, report the actual failure; do not silently introduce a helper process.

## Saving and recovery

Only Apply, Load into Profile, **Load into slot N** on the Keyboard tab, a profile-switch button, a tray/menu bar slot pick or explicitly enabled app-switching rules change configuration. Selecting controls, editing fields, saving a local profile and scanning do not. Connecting, including automatic connection, reads settings and captures originals; previously enabled automation can then select a slot. Profile switching changes what the pad actually uses. Pressing a profile key on the pad is followed as described under App switching; other changes made outside the app (such as the browser configurator) can invalidate the loaded state, so reload before applying.

Before each mutation, the app reads a fresh profile and saves a backup beneath its per-user app-data `Backups` directory. This includes direct lighting Apply, temporary preview and restoration, as well as profile loads that have an attached lighting preset. **Device & recovery** shows the path and provides export/copy actions. These files can contain private macro text; keep them local and do not attach them to public issues. Failed backup creation blocks writing. Partial backup files use a `.partial` suffix and are never presented as completed backups.

Backups use `{"format":"w909-backup","version":1,...}`, plus your display-only `keycaps`, and can be restored using the browser configurator. This release intentionally has no full-profile restore/reset UI.

Version-1 backups contain declared macro events, not unused bytes beyond a macro's recorded length. Clearing a macro writes an empty header but does not securely erase those trailing bytes on firmware 2.3.0400; they can still be read from the pad.

Macro shortcuts use at most 16 slots per profile. Shared and orphaned macro data is not overwritten; encoder turns cannot run shortcuts. The app verifies stored bytes, but the firmware provides no atomic transaction or write acknowledgement. On disconnect, verification error or profile conflict, stop and reload. Unknown-delivery writes are never automatically retried and pending drafts are never replayed on reconnection.

## Development and verification

```powershell
dotnet test app\src\SyntaxKeyboard.Core.Tests
node app\tools\generate-catalog.mjs
node app\tools\verify-compatibility.mjs app\src\SyntaxKeyboard.Core.Tests\bin\Debug\net11.0\compatibility.json
```

The generator derives key/action tables and demo defaults directly from the browser's canonical `web/w909-keys.js`, and the themed lighting presets from `app/tools/lighting-looks.mjs`. Commit its generated output when changing those source files. The desktop pad glow and lighting thumbnails come from `wwwroot/lightsim.js`; they approximate the firmware effects and are not captures of the real LEDs. The Windows tray icons in `Platforms/Windows/Tray` are generated by `python app\tools\generate-tray-icons.py` (Pillow) and embedded as resources; rerun it and commit the `.ico` files after changing their design.

Hardware tests are off by default and report as skipped. Close the desktop app and other configurators before running them:

```powershell
# Read-only protocol queries; SET_FEATURE is used only to request reads.
$env:SYNTAX_HID_READ_TEST = '1'
dotnet test app\src\SyntaxKeyboard.Core.Tests --filter FullyQualifiedName~HardwareReadOnlyProbe
Remove-Item Env:\SYNTAX_HID_READ_TEST
```

The same read-only probe runs on macOS, with the desktop app closed:

```sh
SYNTAX_HID_READ_TEST=1 dotnet test app/src/SyntaxKeyboard.Core.Tests --filter FullyQualifiedName~HardwareReadOnlyProbe
```

The Windows-only write test needs separate explicit approval each time. It saves a backup to `%LOCALAPPDATA%\SyntaxKeyboard\HardwareChecks`, temporarily maps physical Key 1 to F24, verifies it, then restores/verifies the original four bytes in a `finally` block. It does not change macros, lighting or the active profile. It passes only if Key 1 is the only change. All 80 key records, including unused and hidden ones, plus both knob tables, declared macro contents, lighting and sleep must match afterward. Any other change is reported by step. Close the desktop app and browser configurator first; they share the pad's command channel. Do not press a profile-switch control during the test. Unplugging can still prevent restoration; retain the backup.

The app performs the same check after each Apply and gallery load. If the pad changes a record that the save did not target, the app reports it and requires a reload.

```powershell
# Run ONLY after explicit approval for this exact reversible hardware test.
$env:SYNTAX_HID_WRITE_TEST = 'KEY1_F24_RESTORE'
dotnet test app\src\SyntaxKeyboard.Core.Tests --filter FullyQualifiedName~KeyOneTemporarilyUsesF24ThenRestoresOriginalBytes
Remove-Item Env:\SYNTAX_HID_WRITE_TEST
```

CI checks are build/unit evidence, not hardware acceptance. Physical key-output and unplug-persistence tests require a person with the pad on each platform.
