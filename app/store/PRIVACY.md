# W909 desktop configurator privacy

W909 Keyboard Configurator (macOS) and Syntax Keyboard Configurator (Windows) are
community-built desktop companions for the W909 macro pad. No account is required.

## What stays on your computer

The app reads the connected pad's configuration to display and edit its settings.
Saved profiles, lighting presets, custom keycaps, app-switching rules, preferences and recovery backups are
stored in your operating system's per-user application data. Backups may contain
macro data already stored on your keyboard and your keycap labels. Treat exported backups as private.

When you enable automatic app switching, the app checks the foreground
application's process name on Windows or bundle identifier on macOS. It does not
read window titles, document contents or typed text. It does not install a global
keyboard hook. Switching operates while the app runs, including from the system
tray or menu bar after you close the window if you keep that setting on.

When you open the app list to add a rule, the app lists the apps currently running
with a window (process name, display name and icon on Windows; bundle identifier,
name and icon on macOS) so you can pick one. This list is shown only on your
computer, is not saved, and is read again only when you open or refresh it. Only
the rules you add are stored.

The optional pad feedback feature reads vendor input reports from the connected
macro pad to highlight its controls. This is distinct from recording input from
your computer's other keyboards.

## Transmission and third parties

The application has no analytics, advertising or cloud-sync service and does not
send your keyboard configuration, profiles, backups or foreground-app identifiers
to the developer. Opening an external shortcut-reference or support link uses
your browser and that destination's privacy policy. The Microsoft Store, Mac App
Store and operating system may separately process installation, purchase or
diagnostic information under their own policies.

## Your choices

App switching is off by default. You can turn it off in App switching at any time.
Quitting the application, including from the tray or menu bar, stops
foreground-app monitoring. If you turn on always hiding to the tray or menu bar, closing
the window keeps the app running until you quit it there. Launch at login is off unless you turn it on. Uninstalling may leave
exported files and, depending on the platform, local app data. Delete those local
files using your operating system if you no longer want to retain them.

For questions or concerns, open a
[support issue](https://github.com/jamesmontemagno/syntax-keyboard/issues).
Do not post backups, private macros or other personal information in public issues.

This policy must be reviewed against the shipped Store build and published at a
stable public URL before the first Store submission.
