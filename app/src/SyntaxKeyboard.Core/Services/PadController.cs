using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace SyntaxKeyboard.Core;

public enum SwitchingPause { None, User, Error }

// Owns the pad connection and automatic switching so both keep working while the window is hidden.
// The UI takes a lease for every device operation; the background tick skips while a lease is held.
// Event handlers must not block: they can be raised from any thread.
public sealed class PadController(IHidProvider provider, IBackupStore backups, ProfileLibrary library, AppSwitchStore switchStore,
    AppPreferencesStore preferencesStore, IForegroundApplicationSource foreground, ILogger<PadController>? logger = null,
    TimeProvider? timeProvider = null) : IAsyncDisposable
{
    private static readonly TimeSpan ConnectInterval = TimeSpan.FromSeconds(3), ConnectRetry = TimeSpan.FromSeconds(15);
    // How long after a profile key on the pad is pressed before the active slot is read again.
    private static readonly TimeSpan FollowDelay = TimeSpan.FromMilliseconds(300);
    private readonly ILogger log = logger ?? NullLogger<PadController>.Instance;
    private readonly TimeProvider time = timeProvider ?? TimeProvider.System;
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly AppSwitchPolicy policy = new();
    private readonly CancellationTokenSource stop = new();
    private readonly object startLock = new();
    private Task? initialization, loop;
    private DateTimeOffset nextConnect;
    private volatile bool deviceLost, userDisconnected, disposed;
    // A profile key pressed on the pad: when to check the slot (UTC ticks, 0 = nothing pending) and the slot shown at the press.
    private long followAt;
    private int followFrom = -1;
    private bool followWarned;
    private int[] held = [];
    // The last contents read from each onboard slot, used to tell whether a rule's profile is already there.
    private readonly ProfileSnapshot?[] seen = new ProfileSnapshot?[2];
    // The profile this app last loaded into each slot of the pad identified by loadedOn. Kept in memory only.
    private readonly object loadedLock = new();
    private readonly Guid?[] loaded = new Guid?[2];
    private string? loadedOn;
    private IReadOnlyList<SavedLayout> profiles = [];
    private int profilesRevision = -1;

    public KeyboardSession? Session { get; private set; }
    public bool DeviceLost => deviceLost;
    public AppSwitchSettings Switching { get; private set; } = AppSwitchSettings.Default;
    public bool SwitchingReady { get; private set; }
    public SwitchingPause Pause { get; private set; }
    public string? PauseReason { get; private set; }
    public string? LastApplication { get; private set; }
    public AppPreferences Preferences { get; private set; } = new();
    public string? StartupProblem { get; private set; }
    public string? ConnectionProblem { get; private set; }
    // Set by the editor: automatic and tray switches wait while a control edit is unsaved.
    public bool HasDraft { get; set; }
    // Set while the App switching page is open so the last focused app updates even when switching is off.
    public bool WatchFocusedApp { get; set; }
    public bool WindowVisible { get; private set; } = true;

    public event Action? Changed;
    public event Action<int[]>? KeysChanged;
    public event Action<string, bool>? Notice;
    public event Action<bool>? WindowVisibilityChanged;

    public bool IsDemo => Session?.Device.Id == "demo";
    public byte? ActiveSlot => Session?.Snapshot?.Profile;
    public bool CanWrite => !deviceLost && Session is { Device.IsReadOnly: false, NeedsReload: false, HasLightingPreview: false, Snapshot: { } snapshot } session &&
        (snapshot.Firmware == "2.3.0400" || session.FirmwareAcknowledged);
    public bool KeepsRunningInBackground => SwitchingReady && Switching.Enabled && Preferences.KeepRunningInBackground;
    // Closing the window hides it to the tray or menu bar instead of quitting.
    public bool HidesToTray => KeepsRunningInBackground || Preferences.AlwaysHideToTray;
    public static string BackgroundPlace => OperatingSystem.IsMacCatalyst() || OperatingSystem.IsMacOS() ? "menu bar" : "system tray";

    public string SwitchingStatus => !SwitchingReady ? "Switching settings could not be loaded. Automation is unavailable."
        : !Switching.Enabled ? "Automatic switching is off."
        : Pause == SwitchingPause.Error ? $"Automatic switching is paused. {PauseReason} Reconnect or reload the pad, then resume."
        : Pause == SwitchingPause.User ? $"Automatic switching is paused. Resume it here or from the {BackgroundPlace}."
        : Session is null ? Preferences.ConnectAutomatically && !userDisconnected
            ? "Waiting for your pad. It connects automatically when plugged in by USB." : "Waiting for a connected pad."
        : IsDemo ? "Demo connected: rules affect only the simulated pad."
        : !CanWrite ? "Waiting for a writable USB connection and verified pad state."
        : HasDraft ? "Paused during editing. Apply or cancel the change to resume."
        : $"Watching the focused app. General uses slot {Switching.FallbackSlot + 1}{(Switching.FallbackProfileId is { } id ? $" with {ProfileName(id)}" : "")}.";

    private string ProfileName(Guid id) =>
        FindProfile(id)?.Name ?? (profilesRevision < 0 ? "its saved profile" : "a deleted profile");

    private SavedLayout? FindProfile(Guid id) =>
        profiles.FirstOrDefault(p => p.Id == id) ?? (id == PresetGallery.Factory.Id ? PresetGallery.Factory : null);

    /// <summary>The profile this app last loaded into <paramref name="slot"/> of the connected pad, if any.</summary>
    public Guid? LoadedProfile(byte slot)
    {
        lock (loadedLock) return Session?.Device.Id == loadedOn ? loaded[slot] : null;
    }

    /// <summary>Records a profile the editor loaded into a slot so the slot can be shown as that profile, or as edited.</summary>
    public void RecordLoaded(byte slot, Guid profileId)
    {
        SetLoaded(slot, profileId);
        RaiseChanged();
    }

    private void SetLoaded(byte slot, Guid profileId)
    {
        if (slot > 1) throw new ArgumentOutOfRangeException(nameof(slot));
        lock (loadedLock)
        {
            var device = Session?.Device.Id;
            if (device != loadedOn) Array.Clear(loaded);
            loadedOn = device;
            loaded[slot] = profileId;
        }
    }

    public string SlotLabel => Session is null ? "Pad not connected"
        : ActiveSlot is { } slot ? $"Onboard slot {slot + 1} active{(IsDemo ? " (demo)" : "")}" : "Pad connected";

    public string AutomationLabel => !SwitchingReady || !Switching.Enabled ? "Automatic switching off"
        : Pause == SwitchingPause.Error ? "Automatic switching paused by an error"
        : Pause == SwitchingPause.User ? "Automatic switching paused"
        : "Automatic switching on";

    public Task InitializeAsync()
    {
        lock (startLock) return initialization ??= LoadSettingsAsync();
    }

    public void Start()
    {
        lock (startLock) loop ??= Task.Run(RunAsync);
    }

    private async Task LoadSettingsAsync()
    {
        try
        {
            Switching = await switchStore.ReadAsync();
            SwitchingReady = true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            log.LogError(ex, "Reading automatic switching settings failed");
            StartupProblem = ex.Message;
        }
        try { Preferences = await preferencesStore.ReadAsync(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            log.LogError(ex, "Reading app preferences failed");
            StartupProblem ??= ex.Message;
        }
        nextConnect = time.GetUtcNow();
        RaiseChanged();
    }

    private async Task RunAsync()
    {
        try
        {
            await InitializeAsync();
            using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(500), time);
            while (await timer.WaitForNextTickAsync(stop.Token))
            {
                try { await TickAsync(stop.Token); }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    log.LogError(ex, "Background pad check failed");
                }
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
    }

    public sealed class Lease : IDisposable
    {
        private PadController? owner;
        internal Lease(PadController owner) => this.owner = owner;
        internal bool Holds(PadController controller) => ReferenceEquals(owner, controller);

        public void Dispose()
        {
            var released = Interlocked.Exchange(ref owner, null);
            if (released is null) return;
            released.gate.Release();
            released.RaiseChanged();
        }
    }

    public async Task<Lease> AcquireAsync(CancellationToken cancellationToken = default)
    {
        await gate.WaitAsync(cancellationToken);
        return new Lease(this);
    }

    private void Require(Lease lease)
    {
        if (!lease.Holds(this)) throw new InvalidOperationException("This pad operation is no longer active.");
    }

    public async Task OpenAsync(Lease lease, IHidTransport transport, CancellationToken cancellationToken = default)
    {
        Require(lease);
        await AttachAsync(transport, cancellationToken);
    }

    public async Task CloseAsync(Lease lease)
    {
        Require(lease);
        await ReplaceSessionAsync(null);
        userDisconnected = true;
        ConnectionProblem = null;
    }

    public async Task ReloadAsync(Lease lease, CancellationToken cancellationToken = default)
    {
        Require(lease);
        if (Session is null) return;
        await Session.LoadAsync(cancellationToken);
        deviceLost = false;
    }

    public async Task SaveSwitchingAsync(Lease lease, AppSwitchSettings settings)
    {
        Require(lease);
        if (!SwitchingReady) throw new InvalidOperationException("Resolve the settings file error and reopen the app before saving rules.");
        await switchStore.SaveAsync(settings);
        Switching = settings;
        policy.Reset();
    }

    public async Task SavePreferencesAsync(AppPreferences preferences)
    {
        await preferencesStore.SaveAsync(preferences);
        var reconnect = preferences.ConnectAutomatically && !Preferences.ConnectAutomatically;
        Preferences = preferences;
        if (!preferences.ConnectAutomatically || reconnect) ConnectionProblem = null;
        if (reconnect)
        {
            userDisconnected = false;
            nextConnect = time.GetUtcNow();
        }
        RaiseChanged();
    }

    public void SetWindowVisible(bool visible)
    {
        if (WindowVisible == visible) return;
        WindowVisible = visible;
        WindowVisibilityChanged?.Invoke(visible);
        RaiseChanged();
    }

    public void PauseSwitching()
    {
        if (!Switching.Enabled || Pause != SwitchingPause.None) return;
        Pause = SwitchingPause.User;
        PauseReason = null;
        Notice?.Invoke("Automatic switching paused.", false);
        RaiseChanged();
    }

    public bool ResumeSwitching()
    {
        if (Pause == SwitchingPause.Error && !CanWrite)
        {
            Notice?.Invoke("Connect by cable and reload the pad before resuming automatic switching.", true);
            return false;
        }
        Pause = SwitchingPause.None;
        PauseReason = null;
        Notice?.Invoke("Automatic switching resumed.", false);
        RaiseChanged();
        return true;
    }

    // A slot picked from the tray or menu bar sticks: automatic switching pauses until it is resumed.
    public async Task<bool> SwitchSlotAsync(byte slot)
    {
        if (slot > 1) throw new ArgumentOutOfRangeException(nameof(slot));
        if (!await gate.WaitAsync(TimeSpan.FromSeconds(5)))
        {
            Notice?.Invoke("The pad is busy. Try again in a moment.", true);
            return false;
        }
        var switched = false;
        try
        {
            var session = Session;
            if (session is null || !CanWrite) throw new InvalidOperationException("Connect the pad by USB and reload it before switching slots.");
            if (HasDraft) throw new InvalidOperationException("Apply or cancel the control you're editing before switching slots.");
            if (session.Snapshot!.Profile != slot) await session.SwitchProfileAsync(slot);
            var paused = SwitchingReady && Switching.Enabled && Pause == SwitchingPause.None;
            if (paused) Pause = SwitchingPause.User;
            policy.Reset();
            switched = true;
            Notice?.Invoke($"Onboard slot {slot + 1} is active.{(paused ? " Automatic switching is paused until you resume it." : "")}", false);
        }
        catch (Exception ex) when (IsDeviceError(ex))
        {
            log.LogError(ex, "Switching slots from the {Place} failed", BackgroundPlace);
            if (Session?.NeedsReload == true && Switching.Enabled) PauseWithError(ex.Message);
            Notice?.Invoke(ex.Message, true);
        }
        finally { gate.Release(); }
        RaiseChanged();
        return switched;
    }

    public async Task TickAsync(CancellationToken cancellationToken = default)
    {
        if (disposed || !await gate.WaitAsync(0, cancellationToken)) return;
        bool changed;
        try { changed = await MaintainConnectionAsync(cancellationToken) | await FollowPadAsync(cancellationToken) | await ObserveAsync(cancellationToken); }
        finally { gate.Release(); }
        if (changed) RaiseChanged();
    }

    private async Task<bool> MaintainConnectionAsync(CancellationToken cancellationToken)
    {
        if (!Preferences.ConnectAutomatically || userDisconnected) return false;
        var changed = false;
        if (Session is not null && deviceLost)
        {
            if (HasDraft) return false;
            await ReplaceSessionAsync(null);
            nextConnect = time.GetUtcNow();
            changed = true;
        }
        var now = time.GetUtcNow();
        if (Session is not null || now < nextConnect) return changed;
        nextConnect = now + ConnectInterval;
        try
        {
            // The 2.4G receiver ignores writes, so only the cable connects automatically.
            var device = (await provider.DiscoverAsync()).FirstOrDefault(d => !d.IsReadOnly);
            if (device is null)
            {
                if (ConnectionProblem is null) return changed;
                ConnectionProblem = null;
                Notice?.Invoke("No pad found. Plug it in by USB to connect automatically.", false);
                return true;
            }
            await AttachAsync(await provider.OpenAsync(device), cancellationToken);
            Notice?.Invoke("Connected to your pad over USB. Settings loaded; nothing was changed.", false);
            return true;
        }
        catch (Exception ex) when (IsDeviceError(ex))
        {
            nextConnect = time.GetUtcNow() + ConnectRetry;
            var problem = $"Couldn't connect to your pad automatically. {ex.Message} Retrying in the background.";
            if (ConnectionProblem != problem)
            {
                ConnectionProblem = problem;
                log.LogWarning(ex, "Automatic connection failed");
                Notice?.Invoke(problem, true);
                return true;
            }
            return changed;
        }
    }

    private async Task<bool> ObserveAsync(CancellationToken cancellationToken)
    {
        if (!SwitchingReady) return false;
        if (Pause != SwitchingPause.None || (!Switching.Enabled && !WatchFocusedApp))
        {
            policy.Reset();
            return false;
        }
        ForegroundApplication? app;
        try { app = foreground.GetCurrent(); }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or UnauthorizedAccessException or
            System.ComponentModel.Win32Exception or NotSupportedException or EntryPointNotFoundException or DllNotFoundException)
        {
            log.LogError(ex, "Foreground app detection failed");
            PauseWithError($"Focused-app detection failed: {ex.Message}");
            Notice?.Invoke($"Automatic switching paused: {ex.Message}", true);
            return true;
        }
        var changed = false;
        if (app is { IsConfigurator: false } && LastApplication != app.Identity)
        {
            LastApplication = app.Identity;
            changed = true;
        }
        var session = Session;
        if (session is { Snapshot: { } shown, NeedsReload: false }) seen[shown.Profile] = shown;
        var canSwitch = CanWrite && !HasDraft;
        if (canSwitch && Switching.Enabled && Switching.ProfileIds().Any() && library.Revision != profilesRevision)
        {
            var revision = library.Revision;
            try { profiles = await library.ReadAsync(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                log.LogError(ex, "Reading saved profiles for automatic switching failed");
                PauseWithError(ex.Message);
                Notice?.Invoke($"Automatic switching paused: {ex.Message}", true);
                return true;
            }
            profilesRevision = revision;
            changed = true;
        }
        var target = policy.Observe(Switching, app, WorkFor, canSwitch, time.GetUtcNow());
        if (target is null || session is null) return changed;
        var work = WorkFor(target);
        policy.Reset();
        try
        {
            var name = DisplayName(app!.Identity);
            if (work == AppSwitchWork.Load)
            {
                var profile = await LoadProfileAsync(session, target, name, cancellationToken);
                Notice?.Invoke($"Onboard slot {target.Slot + 1} has {profile.Name} for {name}.", false);
            }
            else
            {
                await session.SwitchProfileAsync(target.Slot, cancellationToken);
                Notice?.Invoke($"Onboard slot {target.Slot + 1} is active for {name}.", false);
            }
        }
        catch (Exception ex) when (IsDeviceError(ex))
        {
            log.LogError(ex, "Automatic slot switch failed");
            PauseWithError(ex.Message);
            Notice?.Invoke($"Automatic switching paused: {ex.Message}", true);
        }
        return true;
    }

    // A rule without a profile keeps whatever is in its slot. A rule with one loads it when the slot holds anything else.
    private AppSwitchWork WorkFor(AppSwitchTarget target)
    {
        var holds = target.ProfileId is not { } id ||
            FindProfile(id) is { } profile && seen[target.Slot] is { } content && profile.Matches(content);
        return !holds ? AppSwitchWork.Load : target.Slot == ActiveSlot ? AppSwitchWork.None : AppSwitchWork.Switch;
    }

    // Loads only the records that differ (see KeyboardSession.ApplyLayoutToProfileAsync), with a recovery backup first.
    private async Task<SavedLayout> LoadProfileAsync(KeyboardSession session, AppSwitchTarget target, string application,
        CancellationToken cancellationToken)
    {
        var id = target.ProfileId!.Value;
        var profile = (await library.ReadAsync()).FirstOrDefault(p => p.Id == id)
            ?? (id == PresetGallery.Factory.Id ? PresetGallery.Factory : null)
            ?? throw new InvalidOperationException($"The profile chosen for {application} was deleted. Choose another one in App switching.");
        await session.ApplyLayoutToProfileAsync(profile, target.Slot, cancellationToken);
        // Without this check a profile the pad can't hold would be loaded again on every focus change.
        if (session.Snapshot is not { } after || after.Profile != target.Slot || !profile.Matches(after))
            throw new IOException($"Onboard slot {target.Slot + 1} doesn't match {profile.Name} after loading it. Reload the pad and check it.");
        seen[target.Slot] = after;
        SetLoaded(target.Slot, id);
        return profile;
    }

    // The pad's own profile keys (the knob press from the factory) change the slot without the app. Show the slot the
    // pad is on, and pause automatic switching so it doesn't undo the pick. An unsaved edit is never thrown away.
    private async Task<bool> FollowPadAsync(CancellationToken cancellationToken)
    {
        var due = Interlocked.Read(ref followAt);
        if (due == 0 || time.GetUtcNow().UtcTicks < due) return false;
        var session = Session;
        if (session?.Snapshot is not { } shown || deviceLost || session.NeedsReload)
        {
            ClearFollow();
            return false;
        }
        if (session.HasLightingPreview) return false;
        byte active;
        try { active = await session.ReadActiveProfileAsync(cancellationToken); }
        catch (Exception ex) when (IsDeviceError(ex))
        {
            log.LogWarning(ex, "Reading the active slot after a profile key failed");
            ClearFollow();
            return false;
        }
        var from = followFrom < 0 ? shown.Profile : followFrom;
        if (active == from && active == shown.Profile)
        {
            ClearFollow();
            return false;
        }
        if (active != shown.Profile && HasDraft)
        {
            if (!followWarned)
            {
                followWarned = true;
                Notice?.Invoke($"Onboard slot {active + 1} was picked on the pad. Cancel your edit to show it, or switch the pad back to slot {shown.Profile + 1} before applying.", true);
            }
            return false;
        }
        ClearFollow();
        if (active != shown.Profile)
        {
            try { await session.LoadAsync(cancellationToken); }
            catch (Exception ex) when (IsDeviceError(ex))
            {
                log.LogError(ex, "Reloading after a slot change on the pad failed");
                Notice?.Invoke(ex.Message, true);
                return true;
            }
        }
        var paused = SwitchingReady && Switching.Enabled && Pause == SwitchingPause.None;
        if (paused) Pause = SwitchingPause.User;
        policy.Reset();
        Notice?.Invoke($"Onboard slot {active + 1} was picked on the pad.{(paused ? " Automatic switching is paused until you resume it." : "")}", false);
        return true;
    }

    private void ClearFollow()
    {
        Interlocked.Exchange(ref followAt, 0);
        followFrom = -1;
        followWarned = false;
    }

    public string DisplayName(string identity) =>
        Switching.Rules.FirstOrDefault(r => AppSwitchSettings.SameApplication(r.Application, identity))?.Name
        ?? KnownApplications.NameOf(identity, OperatingSystem.IsMacCatalyst() || OperatingSystem.IsMacOS())
        ?? AppSwitchSettings.Normalize(identity);

    private void PauseWithError(string reason)
    {
        Pause = SwitchingPause.Error;
        PauseReason = reason.EndsWith('.') ? reason : reason + ".";
    }

    private async Task AttachAsync(IHidTransport transport, CancellationToken cancellationToken)
    {
        var next = new KeyboardSession(transport, backups, library);
        try { await next.LoadAsync(cancellationToken); }
        catch { await next.DisposeAsync(); throw; }
        await ReplaceSessionAsync(next);
        userDisconnected = false;
        ConnectionProblem = null;
    }

    private async Task ReplaceSessionAsync(KeyboardSession? next)
    {
        var previous = Session;
        if (previous is not null)
        {
            previous.KeysChanged -= OnKeys;
            Session = null;
            await previous.DisposeAsync();
            // A new demo pad starts from factory settings, so nothing loaded into the old one is still there.
            if (previous.Device.Id == "demo")
                lock (loadedLock) { Array.Clear(loaded); loadedOn = null; }
        }
        Session = next;
        deviceLost = false;
        Array.Clear(seen);
        policy.Reset();
        held = [];
        ClearFollow();
        if (next is not null) next.KeysChanged += OnKeys;
    }

    private void OnKeys(int[] indexes)
    {
        var lost = indexes.Contains(-1);
        if (lost) deviceLost = true;
        else if (Session?.Snapshot is { } shown &&
            indexes.Any(i => i is >= 0 and < 80 && !held.Contains(i) && ActionCatalog.ProfileAfter(shown.Keys.AsSpan(i * 4, 4), shown.Profile) is not null))
        {
            if (Interlocked.Read(ref followAt) == 0) followFrom = shown.Profile;
            Interlocked.Exchange(ref followAt, (time.GetUtcNow() + FollowDelay).UtcTicks);
        }
        held = lost ? [] : indexes;
        KeysChanged?.Invoke(indexes);
        if (lost) RaiseChanged();
    }

    private void RaiseChanged()
    {
        try { Changed?.Invoke(); }
        catch (Exception ex) { log.LogError(ex, "A pad state listener failed"); }
    }

    private static bool IsDeviceError(Exception ex) => ex is IOException or InvalidDataException or InvalidOperationException or
        UnauthorizedAccessException or TimeoutException or System.ComponentModel.Win32Exception;

    public async ValueTask DisposeAsync()
    {
        if (disposed) return;
        disposed = true;
        await stop.CancelAsync();
        if (loop is not null) await loop;
        if (!await gate.WaitAsync(TimeSpan.FromSeconds(5)))
        {
            log.LogWarning("A pad operation was still running at shutdown");
            return;
        }
        try
        {
            if (Session is { HasLightingPreview: true } session)
            {
                try { await session.RestoreLightingPreviewAsync(); }
                catch (Exception ex) when (IsDeviceError(ex))
                {
                    log.LogError(ex, "Could not restore temporary lighting while closing; use the local recovery backup if needed");
                }
            }
            await ReplaceSessionAsync(null);
        }
        finally { gate.Release(); }
    }
}
