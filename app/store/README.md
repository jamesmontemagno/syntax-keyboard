# Store release setup

These workflows package the community-built Syntax Keyboard companion for
Windows and W909 Keyboard Configurator for Mac. Syntax branding is retained on
Windows with the team's permission; the Mac app uses W909 branding without the
Syntax wordmark. They do not reserve names, create Store entries, change
repository secrets, or publish anything just by being committed. No Store
upload has been performed locally.

The implementation follows the workflow and repository-secret conventions in
[app-fire-calculator](https://github.com/jamesmontemagno/app-fire-calculator/tree/b6121f2c1482029b34c6e617b84daa257ffbc05d/.github/workflows).
Differences are intentional: Windows uploads to an Internal Testing flight,
Mac packages are universal, and release inputs reach scripts through environment
variables rather than interpolated shell code.

## Pipelines

- [Windows](../../.github/workflows/maui-windows.yml): automatic secret-free
  tests, generated table/backup compatibility checks and Windows build. A manual
  run builds the x64/ARM64 Store package and can upload to Internal Testing.
- [Mac Catalyst](../../.github/workflows/maui-maccatalyst.yml): automatic
  secret-free tests and unsigned Mac compile. A manual run builds a signed
  universal Store package and can upload it to TestFlight.
- [Store tooling and assets](../../.github/workflows/store-tooling.yml): publishing
  guard tests, reproducible branded artwork, real Razor-component preview
  build and six hardware-free screenshot captures. These are **shared-UI
  previews**, not native-platform validation.

Manual runs are restricted to `main` and upload only when the corresponding
checkbox is selected. There is no automated production submission. Complete
the acceptance checks and review the listing in the Store portal before
submitting to production.

## Toolchain and runners

The application remains on its existing SDK **11.0.100**. Commands run under
`app/global.json`. Desktop workloads are pinned to **11.0.100.1**.
The [matching Apple release](https://github.com/dotnet/macios/releases/tag/dotnet-11.0.1xx-xcode27.2.11039)
requires **Xcode 27.2**. The standard `macos-latest` image only has Xcode 26.x,
so the Mac workflow runs on GitHub's hosted `xcode-27` image (`xcode-27-arm64`,
the same label the reference project uses), which includes Xcode 27.0-27.2.

The actions install .NET and the pinned MAUI workload; `setup-xcode` selects an
already installed Xcode, it does not download one. If the `xcode-27` image ever
drops Xcode 27.2, set repository variable `MACOS_RUNNER` to a runner label that
has it. Do not silently downgrade Xcode, the
SDK, or required architectures to make a run green.

Use an ephemeral runner for Apple signing, not a personal/shared interactive
machine. The certificate action creates/removes its temporary keychain; the
workflow removes only its own provisioning profile. Do not grant fork PRs
signing credentials or use `pull_request_target` for untrusted code.

## One-time Store work

1. Reserve **Syntax Keyboard Configurator** for Windows and
   **W909 Keyboard Configurator** for Mac; record each product's identifiers.
   The Windows `ApplicationTitle` must match the Windows reserved name; MAUI
   uses it for the Windows package and application display names. The release validator
   checks both names in the x64 and ARM64 payloads against `windowsListing.name`
   in [listing copy](listing.en-US.json). The development identity in the app
   is not a Partner Center association and must not be used as one.
2. In Partner Center complete the initial submission, ratings and required
   listing information. The submission API requires a completed initial
   submission. Create a flight named **Internal Testing**, assign its tester
   group, and record its flight ID.
3. Associate an Entra application with Partner Center and give it the appropriate
   submission-management role. Keep its credentials in GitHub repository
   secrets. The direct MSIX submission API does not require the seller ID used
   by the reference project's CLI.
4. In Apple Developer / App Store Connect create the actual Mac Catalyst bundle
   identifier, Mac App Store record, distribution provisioning profile, Apple
   Distribution certificate and Mac Installer Distribution certificate. Export
   both certificates **with private keys** in one password-protected P12.
5. Complete listing, review contact, pricing, availability, ratings, encryption
   compliance and privacy declarations in each portal. Configure an internal
   TestFlight group with automatic build distribution, add testers, and resolve
   any build-processing/compliance questions there. Upload acceptance alone does
   not mean testers can install or that review passed.
6. Publish and review [the privacy policy](PRIVACY.md) at a stable public URL.
   The proposed URL in [listing copy](listing.en-US.json) only works after these
   files are on a publicly accessible default branch.
7. Official Syntax branding permission has been confirmed by the project owner
   for Windows. The Windows hero uses the bundled official wordmark, and the
   Store icon retains this project's original keyboard glyph. Keep the actual
   Store publisher accurate: branding permission does not by itself establish
   company ownership, sponsorship or endorsement.

## GitHub configuration

Use repository secrets, as in My Fire. No GitHub environments are required.
Protect `main` with review and required CI.

| Repository secrets | Used for |
|---|---|
| `APPLE_MACCATALYST_APPSTORE_CERTIFICATE_P12` | Base64-encoded P12 containing both distribution certificates and private keys |
| `APPLE_MACCATALYST_APPSTORE_CERTIFICATE_PASSWORD` | P12 password |
| `APPLE_MACCATALYST_APPSTORE_PROFILE` | Base64-encoded Mac App Store profile for `com.refractored.syntaxkeyboard` |
| `APPLE_REFRACTORED_ISSUER_ID`, `APPLE_REFRACTORED_KEY_ID`, `APPLE_REFRACTORED_P8_KEY` | App Store Connect API credentials for TestFlight; the P8 secret is the complete `.p8` text |
| `PARTNER_CENTER_TENANT_ID`, `PARTNER_CENTER_CLIENT_ID`, `PARTNER_CENTER_CLIENT_SECRET` | Partner Center submission credentials for Internal Testing |

The Mac job discovers signing identities from the P12. The profile must match
this app's bundle ID; a profile for My Fire will not work. Never commit
credentials or paste their values into issues, logs, screenshots or chat.

Repository variables (the five `MICROSOFT_STORE_*` values may instead be stored
as secrets of the same name; a variable wins when both exist):

| Variable | Required value |
|---|---|
| `MICROSOFT_STORE_IDENTITY_NAME` | Exact Package/Identity/Name from Product identity |
| `MICROSOFT_STORE_PUBLISHER` | Exact publisher distinguished name, including `CN=` |
| `MICROSOFT_STORE_PUBLISHER_DISPLAY_NAME` | Exact registered publisher display name |
| `MICROSOFT_STORE_PRODUCT_ID` | Partner Center application/product ID used by the submission API |
| `MICROSOFT_STORE_FLIGHT_ID` | Existing **Internal Testing** flight ID |
| `APPLE_BUNDLE_ID` | Optional override; defaults to `com.refractored.syntaxkeyboard` |
| `MACOS_RUNNER` | Optional label of an isolated runner with Xcode 27.2; defaults to GitHub's hosted `xcode-27` image |

Set secrets directly in GitHub or with `gh secret set <name>` using standard
input or a secure local prompt. Do not put credential literals in command history.

## Store listing copy

Ready-to-paste English copy is in [listing.en-US.json](listing.en-US.json):
`windowsListing` contains the Microsoft Store name, short description,
description, feature bullets and release notes; `macosListing` contains the Mac
App Store name, subtitle, promotional text, description, keywords and release
notes. The Microsoft Store name remains **Syntax Keyboard Configurator**. Rename
the existing App Store Connect listing to **W909 Keyboard Configurator** without
changing the bundle ID or creating a new record. The Mac package check requires
the bundle names to match the listing and the app to omit the Syntax wordmark.
App Store name, subtitle, promotional-text and keyword lengths follow
[Apple's product-page limits](https://developer.apple.com/app-store/product-page/).
The JSON is a copy deck, not an automated Store submission; paste each field
into the matching language listing in Partner Center or App Store Connect.

## Running a release

1. Merge reviewed changes to `main`; wait for the platform and Store tooling checks.
2. Run **Windows** or **Mac Catalyst** manually and supply the visible version.
   Mac accepts an optional build number. Each manual run builds a Store package;
   check the upload option only when ready for Internal Testing or TestFlight.
3. Package-only Windows runs need the three Windows identity variables but no
   publishing secrets. Mac package-only runs need the signing secrets. Package
   artifacts are retained for 30 days.
4. Wait for the flight to be Published / TestFlight build to finish processing.
   Install from the testing channel and perform the acceptance checklist below.
5. Submit to production separately in the Store portal after reviewing the
   tested candidate and completing all Store requirements.

Windows versions are `major.minor.patch.0`; revision `0` is reserved for Store
processing. All three components must fit MSIX limits. Increment the version
for subsequent Windows candidates. Apple uses the specified display version
and an optional positive integer build number; leaving it blank uses the GitHub
Actions run number. Each uploaded Apple build number must be unique for that
version. Rerunning the same run does not allocate a new run number. If an upload
outcome is uncertain, inspect the Store first. Do not blindly retry it.

The Windows client never deletes a pre-existing pending flight submission.
Resolve pending drafts in Partner Center before retrying. It preserves existing
submission metadata and replaces package entries only. API-created submissions
should not then be edited through the dashboard while in progress.
Failures after creation print the submission ID for investigation; credentials
and SAS upload URLs are never printed unmasked.

## Assets and screenshots

Generated listing artwork is in [assets](assets/):

- Windows app tile: 300x300 RGB PNG.
- Windows optional titled hero: 1920x1080 RGB PNG.
- Windows optional title-free promotional square: 1080x1080 RGB PNG.
- Mac icon masters: 1024x1024 and 512x512 RGB PNG, no alpha or pre-rounded corners.
- Official Syntax wordmark: transparent PNG rasterized from the bundled SVG.
- The packaged platform icon families are generated by MAUI from the same
  existing SVG source; the artwork generator reads that source rather than
  maintaining a second glyph.

Reproduce the artwork:

Use Windows with Edge installed, Node.js 22 or later, and Python 3.13 or later.
The committed `syntax-wordmark.png` is the generator's wordmark input because
Edge versions anti-alias it slightly differently. After changing the bundled
SVG, add `--render-wordmark` to re-rasterize it with the same isolated browser
dependency as capture; the generator refuses to run against a stale raster.
The SVG geometry and official colors are unchanged.

```powershell
python -m pip install -r app\tools\store\requirements.txt
npm ci --prefix app\tools\store --ignore-scripts
python app\tools\store\generate_assets.py
```

The [shared-UI previews](assets/shared-ui-previews/) show the actual shipped Razor
components with isolated fictional fixtures and the real demo transport. They
contain no synthetic operating-system chrome, marketing overlays or real device
data. They are **not native Windows/Mac screenshots** and are explicitly marked
`releaseReady: false` in [provenance](assets/shared-ui-previews/provenance.json).
Do not upload them as proof that either native app was run.

The [W909-branded Mac Gallery preview](assets/shared-ui-previews/03-gallery-macos-w909.png)
sits alongside the original Syntax-branded Mac Gallery preview. Regenerate the
W909 preview with the Mac marketing capture below.

To reproduce the original six previews, start the isolated host in one terminal:

```powershell
$env:SYNTAX_PREVIEW_DATA = Join-Path (Resolve-Path .) 'artifacts\fresh-store-fixtures'
dotnet run --project app\tools\StorePreview -c Release --urls http://127.0.0.1:8918
```

The fixture directory must be new or empty. No personal app-data directory is
read or modified, and the host cannot open any physical HID provider. In another
terminal run:

```powershell
npm ci --prefix app\tools\store --ignore-scripts
node app\tools\store\capture.mjs
```

The capture script uses an isolated Edge browser context, checks real CSS/image
loading, fails on browser errors and closes its browser. Stop the host when done.

### Native Store screenshots

**Windows: done.** [assets/windows/screenshots](assets/windows/screenshots/)
holds five 1920x1080 captures of the native Release win-x64 MAUI app window,
including its real WinUI title bar, in **Try demo** mode. See
[provenance](assets/windows/screenshots/provenance.json). Reproduce them on
Windows after building the app:

```powershell
dotnet build app\src\SyntaxKeyboard.App -c Release -f net11.0-windows10.0.19041.0
npm ci --prefix app\tools\store --ignore-scripts
node app\tools\store\capture-native-windows.mjs
python app\tools\store\generate_assets.py --native-platform windows --native-directory app\artifacts\native-windows-captures
```

[capture-native-windows.mjs](../tools/store/capture-native-windows.mjs) moves
the app's data folder aside, so the app starts with fresh, fictional data. It
restores the folder afterwards and refuses to run if a previous backup remains.
It drives the WebView2 UI through a loopback-only remote-debugging port, never
connects hardware, and captures only the app window with Win32 `PrintWindow`
([WindowCapture.ps1](../tools/store/WindowCapture.ps1)). Starter profiles are
created through the real Gallery UI. App-switching rules are added from the
app picker's Suggested list (VS Code, Teams, Slack) and the picker is closed
before capture, so this machine's running apps never appear. Rules are neither
saved nor enabled. The script refuses to start if the app is already running,
because it is single-instance. The "Last focused" button shows a live process
name, so check it before uploading.

**Mac: capture the renamed app on a Mac.** Replace any old branded images in
App Store Connect with native captures of **W909 Keyboard Configurator**. Don't
substitute Windows or shared-UI captures. On a Mac, build the app and run the
guided helper. Terminal needs Accessibility and Screen Recording permission:

```bash
bash app/tools/store/capture-native-macos.sh <path-to-built.app>
python3 app/tools/store/generate_assets.py --native-platform macos --native-directory app/artifacts/native-macos-captures
```

[capture-native-macos.sh](../tools/store/capture-native-macos.sh) sizes the
window to 1440x900 points and prompts for each view. It saves shadow-free
window captures, which are 2880x1800 on Retina. It hasn't been run yet.
The import rejects any size other than Apple's exact
16:10 Mac sizes.

For any capture, use demo mode with fictional local layouts and no hardware.
Do not capture notifications, accounts, personal paths, real backups or
unrelated windows.

The five views are `01-keyboard.png`, `02-profiles.png`, `03-gallery.png`,
`04-lighting.png` and `05-app-switching.png`. Select a control, profile or
effect so each screen shows its editor or preview. Keep the demo label visible.

For Windows use a clean app-window capture at least 1366x768, ideally 1920x1080.
For Mac use exactly 1280x800, 1440x900, 2560x1600 or 2880x1800.
No Windows chrome in Mac captures, no synthetic desktops, no marketing overlays,
and no stretching, padding or misleading cropping.

The import validates the captures and doesn't change their pixels beyond RGB
conversion:

```powershell
python app\tools\store\generate_assets.py --native-platform windows --native-directory <capture-folder>
python app\tools\store\generate_assets.py --native-platform macos --native-directory <capture-folder>
```

Upload the resulting `assets/windows/screenshots/` or `assets/macos/screenshots/`
files in the corresponding Store portal. Captions are in the listing JSON.
Store screenshots, final publisher/review details and mandatory questionnaires
are intentionally not uploaded by these workflows.

Specifications:
[Microsoft MSIX listing images](https://learn.microsoft.com/en-us/windows/apps/publish/publish-your-app/msix/screenshots-and-images),
[Apple screenshot sizes](https://developer.apple.com/help/app-store-connect/reference/app-information/screenshot-specifications/),
[Mac Catalyst Store distribution](https://learn.microsoft.com/en-us/dotnet/maui/mac-catalyst/deployment/publish-app-store).
Microsoft recommends plain app screenshots without added logos/marketing text;
the separate optional hero is **not** a screenshot.

### Marketing images

[assets/marketing](assets/marketing/) holds branded slides for the website,
social posts and press. The [W909 Keyboard Configurator set](assets/marketing/macos-w909/)
contains six 2880x1800 Mac slides without the Syntax wordmark. The
[original Syntax-branded Mac set](assets/marketing/macos/) is retained for
reference only; do not use it for the Mac release. The Windows set is unchanged.
See [provenance](assets/marketing/provenance.json).

They are **not Store screenshots**: they add logos and marketing text, and the
window chrome is drawn rather than captured. Upload the native Mac captures
above for App Store Connect instead.

To regenerate only the W909-branded Mac slides and Gallery preview,
start the preview host with a fresh fixture directory and the preview-only Mac
identity in one PowerShell terminal:

```powershell
$env:SYNTAX_PREVIEW_PLATFORM = 'macOS'
$env:SYNTAX_PREVIEW_DATA = Join-Path $env:TEMP ('w909-marketing-fixtures-' + [guid]::NewGuid())
dotnet run --project app\tools\StorePreview -c Release --urls http://127.0.0.1:8918
```

In another terminal, run:

```powershell
npm ci --prefix app\tools\store --ignore-scripts
npm run --prefix app\tools\store capture-macos-marketing
```

This override is compiled only into StorePreview; it does not change the
Windows or Mac app. The capture runs on Edge for Windows with demo data and
drawn window chrome, so it remains marketing artwork—not evidence of a native
Mac run and not suitable for App Store screenshot slots.

## Acceptance before production

Windows: run the Windows App Certification Kit, install from Internal Testing on
x64 and ARM64, launch WebView2, inspect permissions, read the cable/receiver, and
exercise disconnect/recovery and app-switching pause/resume. Also check the tray
(close to tray, minimize to tray with "Always hide to the system tray", menu actions, Quit), launch at login through the package's
StartupTask (enable, sign out and in, then disable in Settings > Apps > Startup),
following a slot change made with the knob press, and automatic USB reconnect. Local packaging
currently reports four PRI263 warnings for MAUI's translated controls resource
DLLs; packaging succeeds, but do not assume Store certification accepts them.
Check resource loading and WACK results before approving production.

Mac: neither a Windows build nor the preview host establishes Mac support. Test
the consistently Store-signed sandboxed app on Intel and Apple Silicon. Verify
vendor HID discovery, reads/backups, report-5 input callbacks, permission denial
and recovery, unplug/reconnect, public foreground-app detection, the running-app
picker, the menu bar item (close to menu bar, "Always keep running in the menu bar", Dock reopen, Quit) and the
`SMAppService` login item under Sandbox. The existing USB entitlement is necessary but does not establish HID
permission behavior or App Review eligibility. The outgoing network entitlement (`com.apple.security.network.client`)
is needed only so WKWebView's WebContent process can start under Sandbox; without it, the Store build shows a
blank window. The app makes no network requests, so say so if App Review asks. Have a person approve and observe
any reversible physical write test separately. Do not add a privileged helper,
disable library validation, or weaken Sandbox just to get through signing.
Do not submit to production until these checks pass.

Local checks: 46 core tests and 11 release-safety tests passed, two opt-in
hardware tests skipped. Workflow lint and the disposable Windows identity test
passed, as did the ordinary unpackaged Windows build with no warnings or errors.
All six shared-UI captures passed CSS/image-loading and browser-error checks.
The real
x64/ARM64 Store bundle was built and its payload architectures were inspected.
The first bundle attempt failed with a win-x64/ARM64 mismatch; packaged-only
platform-to-RID selection fixes it without changing unpackaged development.
Apple compilation/signing, Store API calls, WACK and native Mac screenshots
remain external acceptance steps, not results from this Windows machine.
