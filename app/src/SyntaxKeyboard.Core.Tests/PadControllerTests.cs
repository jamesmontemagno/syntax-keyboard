using SyntaxKeyboard.Core;

namespace SyntaxKeyboard.Core.Tests;

public sealed class PadControllerTests : IDisposable
{
    private readonly string folder = Path.Combine(Path.GetTempPath(), $"syntax-pad-{Guid.NewGuid():N}");
    private readonly FakeProvider provider = new();
    private readonly FakeForeground foreground = new();
    private readonly ManualTime time = new();

    [Fact]
    public async Task ConnectsAutomaticallyOverUsbOnlyAndReconnectsAfterUnplug()
    {
        await using var pad = await CreateAsync();
        provider.Devices.Add(Receiver);
        await pad.TickAsync();
        Assert.Null(pad.Session);
        Assert.Empty(provider.Opened);

        provider.Devices.Add(Usb);
        time.Advance(TimeSpan.FromSeconds(3));
        await pad.TickAsync();
        Assert.Equal(0x4100, pad.Session!.Device.ProductId);
        Assert.True(pad.CanWrite);

        provider.Opened[^1].Press(-1);
        Assert.True(pad.DeviceLost);
        Assert.False(pad.CanWrite);
        await pad.TickAsync();
        Assert.False(pad.DeviceLost);
        Assert.True(pad.CanWrite);
        Assert.Equal(2, provider.Opened.Count);
    }

    [Fact]
    public async Task AutomaticConnectionErrorRemainsAvailableUntilThePadIsGoneOrConnects()
    {
        await using var pad = await CreateAsync();
        provider.Devices.Add(Usb);
        provider.OpenError = new IOException("Input Monitoring denied.");
        await pad.TickAsync();
        Assert.Contains("Input Monitoring denied.", pad.ConnectionProblem);

        var notices = new List<(string Text, bool Error)>();
        pad.Notice += (text, error) => notices.Add((text, error));
        time.Advance(TimeSpan.FromSeconds(15));
        await pad.TickAsync();
        Assert.Empty(notices);
        Assert.Contains("Input Monitoring denied.", pad.ConnectionProblem);

        provider.Devices.Clear();
        time.Advance(TimeSpan.FromSeconds(15));
        await pad.TickAsync();
        Assert.Null(pad.ConnectionProblem);
        Assert.Contains(notices, notice => !notice.Error && notice.Text.Contains("No pad found"));

        provider.Devices.Add(Usb);
        time.Advance(TimeSpan.FromSeconds(3));
        await pad.TickAsync();
        Assert.Single(notices, notice => notice.Error);

        provider.OpenError = null;
        time.Advance(TimeSpan.FromSeconds(15));
        await pad.TickAsync();
        Assert.Null(pad.ConnectionProblem);
        Assert.NotNull(pad.Session);
    }

    [Fact]
    public async Task UserDisconnectSuppressesAutoConnectUntilPreferenceIsTurnedBackOn()
    {
        await using var pad = await CreateAsync();
        provider.Devices.Add(Usb);
        await pad.TickAsync();
        using (var lease = await pad.AcquireAsync()) await pad.CloseAsync(lease);
        time.Advance(TimeSpan.FromSeconds(10));
        await pad.TickAsync();
        Assert.Null(pad.Session);

        await pad.SavePreferencesAsync(new(ConnectAutomatically: false));
        await pad.SavePreferencesAsync(new(KeepRunningInBackground: false, ConnectAutomatically: true));
        await pad.TickAsync();
        Assert.NotNull(pad.Session);
        Assert.Equal(new AppPreferences(false, true), await new AppPreferencesStore(Path.Combine(folder, "Preferences.json")).ReadAsync());
    }

    [Fact]
    public async Task AlwaysHideToTrayHidesEvenWithSwitchingOffAndOlderPreferencesStillLoad()
    {
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, "Preferences.json");
        await File.WriteAllTextAsync(path, """{"KeepRunningInBackground":true,"ConnectAutomatically":true,"Version":1}""");
        await using var pad = await CreateAsync();
        Assert.False(pad.Preferences.AlwaysHideToTray);
        Assert.False(pad.HidesToTray);

        await pad.SavePreferencesAsync(pad.Preferences with { AlwaysHideToTray = true });
        Assert.False(pad.KeepsRunningInBackground);
        Assert.True(pad.HidesToTray);
        Assert.True((await new AppPreferencesStore(path).ReadAsync()).AlwaysHideToTray);
    }

    [Fact]
    public async Task RulesWaitForDraftsAndATraySlotPickPausesAutomation()
    {
        await new AppSwitchStore(Path.Combine(folder, "AppSwitching.json")).SaveAsync(new(true, 0, [new("Code.exe", 1, "VS Code")]));
        await using var pad = await CreateAsync();
        Assert.True(pad.KeepsRunningInBackground);
        provider.Devices.Add(Usb);
        foreground.Current = new("Code.exe");
        await pad.TickAsync();
        time.Advance(TimeSpan.FromSeconds(1));
        await pad.TickAsync();
        Assert.Equal((byte)1, pad.ActiveSlot);
        Assert.Equal("Code.exe", pad.LastApplication);

        foreground.Current = new("notepad.exe");
        pad.HasDraft = true;
        await TickForAsync(3);
        Assert.Equal((byte)1, pad.ActiveSlot);
        Assert.False(await pad.SwitchSlotAsync(0));
        pad.HasDraft = false;
        await TickForAsync(2);
        Assert.Equal((byte)0, pad.ActiveSlot);

        Assert.True(await pad.SwitchSlotAsync(1));
        Assert.Equal(SwitchingPause.User, pad.Pause);
        await TickForAsync(3);
        Assert.Equal((byte)1, pad.ActiveSlot);

        Assert.True(pad.ResumeSwitching());
        await TickForAsync(2);
        Assert.Equal((byte)0, pad.ActiveSlot);

        async Task TickForAsync(int seconds)
        {
            for (var i = 0; i < seconds; i++)
            {
                await pad.TickAsync();
                time.Advance(TimeSpan.FromSeconds(1));
            }
            await pad.TickAsync();
        }
    }

    [Fact]
    public async Task AProfileKeyOnThePadIsFollowedAndPausesAutomationButNeverDropsADraft()
    {
        await new AppSwitchStore(Path.Combine(folder, "AppSwitching.json")).SaveAsync(new(true, 0, [new("Code.exe", 1, "VS Code")]));
        await using var pad = await CreateAsync();
        var notices = new List<(string Text, bool Error)>();
        pad.Notice += (text, error) => notices.Add((text, error));
        provider.Devices.Add(Usb);
        foreground.Current = new("notepad.exe");
        await pad.TickAsync();
        Assert.Equal((byte)0, pad.ActiveSlot);
        var demo = provider.Opened[^1];

        demo.Press(16);
        demo.Press();
        time.Advance(TimeSpan.FromSeconds(1));
        await pad.TickAsync();
        Assert.Equal(SwitchingPause.None, pad.Pause);

        // The knob press is the factory "Profile cycle".
        pad.HasDraft = true;
        demo.Press(34);
        demo.Press();
        time.Advance(TimeSpan.FromSeconds(1));
        await pad.TickAsync();
        await pad.TickAsync();
        Assert.Equal((byte)0, pad.ActiveSlot);
        Assert.Equal(SwitchingPause.None, pad.Pause);
        Assert.Single(notices, n => n.Error && n.Text.Contains("Cancel your edit"));

        pad.HasDraft = false;
        await pad.TickAsync();
        Assert.Equal((byte)1, pad.ActiveSlot);
        Assert.Equal(SwitchingPause.User, pad.Pause);
        Assert.Contains(notices, n => !n.Error && n.Text.StartsWith("Onboard slot 2 was picked on the pad."));
        for (var i = 0; i < 3; i++)
        {
            time.Advance(TimeSpan.FromSeconds(1));
            await pad.TickAsync();
        }
        Assert.Equal((byte)1, pad.ActiveSlot);
    }

    [Fact]
    public async Task ARuleWithAProfileLoadsItOnceAfterFocusSettlesAndThenOnlySwitches()
    {
        var profile = await SaveProfileAsync("F24 profile", F24);
        await SaveRulesAsync(new(true, 0, [new("Code.exe", 1, "VS Code", profile.Id)]));
        await using var pad = await CreateAsync();
        var notices = new List<(string Text, bool Error)>();
        pad.Notice += (text, error) => notices.Add((text, error));
        provider.Devices.Add(Usb);
        foreground.Current = new("Code.exe");
        await pad.TickAsync();
        var demo = provider.Opened[^1];
        time.Advance(TimeSpan.FromSeconds(2));
        await pad.TickAsync();
        Assert.Equal((byte)0, pad.ActiveSlot);
        Assert.DoesNotContain(demo.Requests, p => p[2] < 0x80);

        time.Advance(TimeSpan.FromSeconds(1));
        await pad.TickAsync();
        Assert.Equal((byte)1, pad.ActiveSlot);
        Assert.Equal(F24, pad.Session!.Snapshot!.Action(Key1));
        Assert.Equal(profile.Id, pad.LoadedProfile(1));
        Assert.Null(pad.LoadedProfile(0));
        Assert.Contains(notices, n => !n.Error && n.Text == "Onboard slot 2 has F24 profile for VS Code.");

        foreground.Current = new("notepad.exe");
        await TickForAsync(pad, 1);
        Assert.Equal((byte)0, pad.ActiveSlot);

        // Slot 2 still holds the profile, so coming back is a plain slot switch after a second.
        demo.Requests.Clear();
        foreground.Current = new("Code.exe");
        await TickForAsync(pad, 1);
        Assert.Equal((byte)1, pad.ActiveSlot);
        Assert.Equal(2, Assert.Single(demo.Requests, p => p[2] < 0x80)[2]);
        Assert.Equal(SwitchingPause.None, pad.Pause);
    }

    [Fact]
    public async Task ProfilesSharingASlotRewriteOnlyTheirDifferences()
    {
        var profile = await SaveProfileAsync("F24 profile", F24);
        await SaveRulesAsync(new(true, 0, [new("Code.exe", 0, null, profile.Id)], FallbackProfileId: PresetGallery.Factory.Id));
        await using var pad = await CreateAsync();
        provider.Devices.Add(Usb);
        foreground.Current = new("notepad.exe");
        await TickForAsync(pad, 4);
        var demo = provider.Opened[^1];
        // The demo pad starts with factory settings, which General already wants.
        Assert.DoesNotContain(demo.Requests, p => p[2] < 0x80);

        foreground.Current = new("Code.exe");
        await TickForAsync(pad, 3);
        var write = Assert.Single(demo.Requests, p => p[2] < 0x80);
        Assert.Equal(4, write[2]);
        Assert.Equal(Key1.Index * 4, write[5] | write[6] << 8);
        Assert.Equal(profile.Id, pad.LoadedProfile(0));

        demo.Requests.Clear();
        foreground.Current = new("notepad.exe");
        await TickForAsync(pad, 3);
        write = Assert.Single(demo.Requests, p => p[2] < 0x80);
        Assert.Equal(ActionCatalog.Factory().Action(Key1), write[8..12]);
        Assert.Equal(PresetGallery.Factory.Id, pad.LoadedProfile(0));
        Assert.Equal((byte)0, pad.ActiveSlot);
        Assert.Equal(SwitchingPause.None, pad.Pause);
    }

    [Fact]
    public async Task ARuleWhoseProfileWasDeletedPausesWithoutWriting()
    {
        await SaveRulesAsync(new(true, 0, [new("Code.exe", 1, "VS Code", Guid.NewGuid())]));
        await using var pad = await CreateAsync();
        provider.Devices.Add(Usb);
        foreground.Current = new("Code.exe");
        await TickForAsync(pad, 3);
        Assert.Equal(SwitchingPause.Error, pad.Pause);
        Assert.Contains("deleted", pad.PauseReason);
        Assert.Equal((byte)0, pad.ActiveSlot);
        Assert.DoesNotContain(provider.Opened[^1].Requests, p => p[2] < 0x80);
    }

    [Fact]
    public async Task RuleNamesAreOptionalAndValidated()
    {
        var path = Path.Combine(folder, "AppSwitching.json");
        Directory.CreateDirectory(folder);
        await File.WriteAllTextAsync(path, """{"Enabled":true,"FallbackSlot":0,"Rules":[{"Application":"Code.exe","Slot":1}],"Version":1}""");
        var settings = await new AppSwitchStore(path).ReadAsync();
        Assert.Null(Assert.Single(settings.Rules).Name);
        Assert.Throws<InvalidDataException>(() => new AppSwitchSettings(true, 0, [new("Code.exe", 1, "VS\nCode")]).Validate());
        Assert.Equal("Visual Studio Code", KnownApplications.NameOf("code", mac: false));
        Assert.Equal("Visual Studio Code", KnownApplications.NameOf("com.microsoft.VSCode", mac: true));
    }

    private static readonly byte[] F24 = [2, 0x73, 0, 0];
    private static readonly Control Key1 = Control.All.Single(c => c.Index == 40 && !c.IsEncoder);

    private async Task<SavedLayout> SaveProfileAsync(string name, byte[] action)
    {
        var layout = SavedLayout.Capture(ActionCatalog.Factory(), name, "Windows") with
        {
            Mappings = [new LayoutMapping(Key1.Index, false, name, action)]
        };
        await new ProfileLibrary(Path.Combine(folder, "Profiles")).SaveNewAsync(layout);
        return layout;
    }

    private Task SaveRulesAsync(AppSwitchSettings settings) =>
        new AppSwitchStore(Path.Combine(folder, "AppSwitching.json")).SaveAsync(settings);

    private async Task TickForAsync(PadController pad, int seconds)
    {
        for (var i = 0; i < seconds; i++)
        {
            await pad.TickAsync();
            time.Advance(TimeSpan.FromSeconds(1));
        }
        await pad.TickAsync();
    }

    private async Task<PadController> CreateAsync()
    {
        var pad = new PadController(provider, new MemoryBackups(), new ProfileLibrary(Path.Combine(folder, "Profiles")),
            new AppSwitchStore(Path.Combine(folder, "AppSwitching.json")), new AppPreferencesStore(Path.Combine(folder, "Preferences.json")),
            foreground, timeProvider: time);
        await pad.InitializeAsync();
        return pad;
    }

    public void Dispose()
    {
        if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
    }

    private static readonly HidDeviceInfo Usb = new("usb", "Syntax pad", 0xb6a4, 0x4100);
    private static readonly HidDeviceInfo Receiver = new("receiver", "Syntax receiver", 0xb6a4, 0x4101);

    private sealed class FakeProvider : IHidProvider
    {
        public List<HidDeviceInfo> Devices { get; } = [];
        public List<DemoTransport> Opened { get; } = [];
        public Exception? OpenError { get; set; }
        public Task<IReadOnlyList<HidDeviceInfo>> DiscoverAsync() => Task.FromResult<IReadOnlyList<HidDeviceInfo>>(Devices.ToArray());

        public Task<IHidTransport> OpenAsync(HidDeviceInfo device)
        {
            if (OpenError is { } error) throw error;
            var transport = new DemoTransport(device.IsReadOnly);
            Opened.Add(transport);
            return Task.FromResult<IHidTransport>(transport);
        }
    }

    private sealed class FakeForeground : IForegroundApplicationSource
    {
        public ForegroundApplication? Current { get; set; }
        public ForegroundApplication? GetCurrent() => Current;
    }

    private sealed class ManualTime : TimeProvider
    {
        private DateTimeOffset now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => now;
        public void Advance(TimeSpan by) => now += by;
    }
}
