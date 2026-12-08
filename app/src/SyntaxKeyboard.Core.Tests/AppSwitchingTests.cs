using SyntaxKeyboard.Core;

namespace SyntaxKeyboard.Core.Tests;

public sealed class AppSwitchingTests
{
    [Fact]
    public void MultipleAppsShareSlotsAndUnmatchedAppsUseGeneral()
    {
        var settings = Settings();
        settings.Validate();
        Assert.Equal(1, settings.Resolve(" CODE.EXE "));
        Assert.Equal(1, settings.Resolve("ms-teams.exe"));
        Assert.Equal(1, settings.Resolve("GitHubCopilot.exe"));
        Assert.Equal(1, settings.Resolve("slack.exe"));
        Assert.Equal(0, settings.Resolve("notepad.exe"));
        var mac = new AppSwitchSettings(true, 1, [new("com.microsoft.VSCode", 0)]);
        Assert.Equal(0, mac.Resolve("com.microsoft.VSCode"));
        Assert.Equal(1, mac.Resolve("com.apple.finder"));
    }

    [Fact]
    public void FocusMustSettleAndSameSlotDoesNotWrite()
    {
        var policy = new AppSwitchPolicy();
        var now = DateTimeOffset.UtcNow;
        Assert.Null(policy.Observe(Settings(), new("Code.exe"), On(0), true, now));
        Assert.Null(policy.Observe(Settings(), new("Code.exe"), On(0), true, now.AddMilliseconds(999)));
        Assert.Equal((byte)1, policy.Observe(Settings(), new("Code.exe"), On(0), true, now.AddSeconds(1))?.Slot);
        Assert.Null(policy.Observe(Settings(), new("Code.exe"), On(1), true, now.AddSeconds(2)));
        Assert.Null(policy.Observe(Settings(), new("notepad.exe"), On(1), true, now.AddSeconds(3)));
        Assert.Equal((byte)0, policy.Observe(Settings(), new("notepad.exe"), On(1), true, now.AddSeconds(4))?.Slot);
    }

    [Fact]
    public void RulesTargetTheirProfileAndLoadsWaitLongerThanSwitches()
    {
        var code = Guid.NewGuid();
        var general = Guid.NewGuid();
        var settings = new AppSwitchSettings(true, 0, [new("Code.exe", 0, "VS Code", code), new("slack.exe", 1)],
            FallbackProfileId: general);
        settings.Validate();
        Assert.Equal(new AppSwitchTarget(0, code), settings.Target("code"));
        Assert.Equal(new AppSwitchTarget(1), settings.Target("slack.exe"));
        Assert.Equal(new AppSwitchTarget(0, general), settings.Target("notepad.exe"));
        Assert.Equal(new[] { code, general }, settings.ProfileIds());

        var policy = new AppSwitchPolicy();
        var now = DateTimeOffset.UtcNow;
        Func<AppSwitchTarget, AppSwitchWork> load = _ => AppSwitchWork.Load;
        Assert.Null(policy.Observe(settings, new("Code.exe"), load, true, now));
        Assert.Null(policy.Observe(settings, new("Code.exe"), load, true, now.AddSeconds(2.9)));
        Assert.Equal(new AppSwitchTarget(0, code), policy.Observe(settings, new("Code.exe"), load, true, now.AddSeconds(3)));
        // Once the slot holds the profile, staying on the app does nothing.
        Assert.Null(policy.Observe(settings, new("Code.exe"), On(0), true, now.AddSeconds(4)));
    }

    [Fact]
    public void FocusChangesBlockedWorkOwnWindowAndUnknownAppsResetDebounce()
    {
        var policy = new AppSwitchPolicy();
        var now = DateTimeOffset.UtcNow;
        var settings = Settings();
        Assert.Null(policy.Observe(settings, new("Code.exe"), On(0), true, now));
        Assert.Null(policy.Observe(settings, new("slack.exe"), On(0), true, now.AddSeconds(.5)));
        Assert.Null(policy.Observe(settings, new("slack.exe"), On(0), true, now.AddSeconds(1)));
        Assert.Null(policy.Observe(settings, new("slack.exe"), On(0), false, now.AddSeconds(2)));
        Assert.Null(policy.Observe(settings, new("slack.exe"), On(0), true, now.AddSeconds(3)));
        Assert.Null(policy.Observe(settings, new("", true), On(1), true, now.AddSeconds(4)));
        Assert.Null(policy.Observe(settings, null, On(1), true, now.AddSeconds(5)));
        Assert.Null(policy.Observe(settings, new("slack.exe"), On(0), true, now.AddSeconds(6)));
        Assert.Null(policy.Observe(settings with { Enabled = false }, new("slack.exe"), On(0), true, now.AddSeconds(7)));
        Assert.Null(policy.Observe(settings, new("slack.exe"), On(0), true, now.AddSeconds(8)));
        Assert.Equal((byte)1, policy.Observe(settings, new("slack.exe"), On(0), true, now.AddSeconds(9))?.Slot);
    }

    [Fact]
    public void InvalidRulesAreRejected()
    {
        Assert.Throws<InvalidDataException>(() => new AppSwitchSettings(true, 2, []).Validate());
        Assert.Throws<InvalidDataException>(() => new AppSwitchSettings(true, 0, [new("Code", 2)]).Validate());
        Assert.Throws<InvalidDataException>(() => new AppSwitchSettings(true, 0, [new("Code", 0), new("CODE.exe", 1)]).Validate());
        foreach (var identity in new[] { "", ".exe", "*.exe", @"C:\Code.exe", "Code\n.exe" })
            Assert.Throws<InvalidDataException>(() => new AppSwitchSettings(true, 0, [new(identity, 0)]).Validate());
        Assert.Throws<InvalidDataException>(() => new AppSwitchSettings(true, 0, [new("Code", 0, ProfileId: Guid.Empty)]).Validate());
        Assert.Throws<InvalidDataException>(() => new AppSwitchSettings(true, 0, [], FallbackProfileId: Guid.Empty).Validate());
    }

    [Fact]
    public async Task SettingsPersistAndCorruptionDoesNotSilentlyEnableOrOverwrite()
    {
        var folder = Path.Combine(Path.GetTempPath(), $"syntax-switch-{Guid.NewGuid():N}");
        var path = Path.Combine(folder, "AppSwitching.json");
        try
        {
            var store = new AppSwitchStore(path);
            Assert.False((await store.ReadAsync()).Enabled);
            await store.SaveAsync(Settings());
            var reopened = await new AppSwitchStore(path).ReadAsync();
            Assert.True(reopened.Enabled);
            Assert.Equal(Settings().Rules, reopened.Rules);
            var withProfiles = Settings() with { Rules = [new("Code.exe", 1, "VS Code", Guid.NewGuid())], FallbackProfileId = Guid.NewGuid() };
            await store.SaveAsync(withProfiles);
            reopened = await store.ReadAsync();
            Assert.Equal(withProfiles.Rules, reopened.Rules);
            Assert.Equal(withProfiles.FallbackProfileId, reopened.FallbackProfileId);
            // Rules saved before profiles could be chosen still read, and keep the slot's contents.
            await File.WriteAllTextAsync(path, """{"Enabled":true,"FallbackSlot":1,"Rules":[{"Application":"Code.exe","Slot":0,"Name":null}],"Version":1}""");
            var older = await store.ReadAsync();
            Assert.Equal(new AppSwitchTarget(0), older.Target("Code.exe"));
            Assert.Equal(new AppSwitchTarget(1), older.Target("notepad.exe"));
            await store.SaveAsync(Settings());
            await Assert.ThrowsAsync<InvalidDataException>(() => store.SaveAsync(Settings() with { FallbackSlot = 2 }));
            Assert.Equal(0, (await store.ReadAsync()).FallbackSlot);
            await File.WriteAllTextAsync(path, "{");
            await Assert.ThrowsAsync<IOException>(() => store.ReadAsync());
            Assert.Equal("{", await File.ReadAllTextAsync(path));
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
            if (Directory.Exists(folder)) Directory.Delete(folder);
        }
    }

    [Fact]
    public async Task RulesSwitchOnlySlotsOnDemoAndNeverRewriteMappings()
    {
        var demo = new DemoTransport();
        await using var session = new KeyboardSession(demo, new MemoryBackups());
        await session.LoadAsync();
        demo.Requests.Clear();
        var policy = new AppSwitchPolicy();
        var now = DateTimeOffset.UtcNow;
        var app = new ForegroundApplication("Code.exe");
        policy.Observe(Settings(), app, On(session.Snapshot!.Profile), true, now);
        var destination = policy.Observe(Settings(), app, On(session.Snapshot.Profile), true, now.AddSeconds(1));
        Assert.NotNull(destination);
        await session.SwitchProfileAsync(destination.Slot);
        var write = Assert.Single(demo.Requests, r => r[2] < 0x80);
        Assert.Equal(2, write[2]);
        Assert.Equal(2, write[4]);
        Assert.Equal(1, write[8]);
        Assert.Null(policy.Observe(Settings(), app, On(session.Snapshot!.Profile), true, now.AddSeconds(2)));
    }

    // Slot-only rules: nothing to do on the active slot, a switch for the other one.
    private static Func<AppSwitchTarget, AppSwitchWork> On(byte active) =>
        target => target.Slot == active ? AppSwitchWork.None : AppSwitchWork.Switch;

    private static AppSwitchSettings Settings() => new(true, 0,
        [new("Code.exe", 1), new("ms-teams.exe", 1), new("GitHubCopilot.exe", 1), new("slack.exe", 1)]);
}
