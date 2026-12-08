using System.Text.Json;
using SyntaxKeyboard.Core;

namespace SyntaxKeyboard.Core.Tests;

public sealed class ProfileLibraryTests
{
    [Fact]
    public async Task DefaultsAndFirstSeenSlotsArePersistentProtectedAndInGallery()
    {
        var folder = Path.Combine(Path.GetTempPath(), $"syntax-originals-{Guid.NewGuid():N}");
        try
        {
            var library = new ProfileLibrary(folder);
            await library.EnsureDefaultsAsync();
            await library.EnsureDefaultsAsync();
            var factory = Assert.Single(await library.ReadAsync());
            Assert.Equal(PresetGallery.Factory.Id, factory.Id);
            Assert.True(factory.IsOriginal);
            Assert.Contains(PresetGallery.All, p => p.Id == factory.Id);
            await Assert.ThrowsAsync<InvalidOperationException>(() => library.ApplyToAsync(factory.Id, PresetGallery.All.First()));

            var device = new HidDeviceInfo("test-unit", "Test", 0xb6a4, 0x4100);
            var initial = ActionCatalog.Factory();
            initial.Keys[40 * 4 + 1] = 0x73;
            await library.CaptureInitialAsync(device, initial, default);
            var original = (await library.ReadAsync()).Single(p => p.Id != factory.Id);
            Assert.True(original.IsOriginal);
            var bytes = await File.ReadAllTextAsync(Path.Combine(folder, $"{original.Id:N}.json"));
            initial.Keys[40 * 4 + 1] = 4;
            await library.CaptureInitialAsync(device, initial, default);
            Assert.Equal(bytes, await File.ReadAllTextAsync(Path.Combine(folder, $"{original.Id:N}.json")));
            await library.CaptureInitialAsync(device, initial with { Profile = 1 }, default);
            Assert.Equal(3, (await new ProfileLibrary(folder).ReadAsync()).Count);
            var originalBackups = Directory.GetFiles(Path.Combine(folder, "Originals"));
            Assert.Equal(2, originalBackups.Length);
            using var backup = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(folder, "Originals", $"{original.Id:N}.json")));
            Assert.Equal(1, backup.RootElement.GetProperty("version").GetInt32());
            Assert.Contains("02730000", backup.RootElement.GetProperty("keys").GetString());
            var copy = await library.CreateFromAsync(original, "My copy", "Windows");
            Assert.False(copy.IsOriginal);
            Assert.Equal(original.Mappings[0].Action, copy.Mappings[0].Action);
        }
        finally
        {
            if (Directory.Exists(Path.Combine(folder, "Originals")))
            {
                foreach (var file in Directory.GetFiles(Path.Combine(folder, "Originals"))) File.Delete(file);
                Directory.Delete(Path.Combine(folder, "Originals"));
            }
            if (Directory.Exists(folder))
            {
                foreach (var file in Directory.GetFiles(folder)) File.Delete(file);
                Directory.Delete(folder);
            }
        }
    }

    [Fact]
    public async Task SessionSkipsOriginalCaptureForDemo()
    {
        var folder = Path.Combine(Path.GetTempPath(), $"syntax-initial-{Guid.NewGuid():N}");
        try
        {
            var library = new ProfileLibrary(folder);
            var demo = new DemoTransport();
            await using var session = new KeyboardSession(demo, new MemoryBackups(), library);
            await session.LoadAsync();
            Assert.Empty(await library.ReadAsync());
            Assert.DoesNotContain(demo.Requests, r => r[2] < 0x80);
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder); }
    }

    [Fact]
    public async Task EachSlotIsCapturedBeforeMappingChangesWithoutAnExtraSwitch()
    {
        var folder = Path.Combine(Path.GetTempPath(), $"syntax-capture-{Guid.NewGuid():N}");
        try
        {
            var library = new ProfileLibrary(folder);
            var transport = new IdentifiedDemoTransport();
            await using var session = new KeyboardSession(transport, new MemoryBackups(), library);
            var first = await session.LoadAsync();
            var original = Assert.Single(await library.ReadAsync());
            Assert.DoesNotContain(transport.Inner.Requests, r => r[2] < 0x80);
            Assert.Equal(first.Action(Control.All[0]), original.Mappings[0].Action);

            var changed = SavedLayout.Capture(ActionCatalog.Factory(), "Changed", "Windows") with
            {
                Mappings = [new(40, false, "F24", [2, 0x73, 0, 0])]
            };
            transport.Inner.Requests.Clear();
            await session.ApplyLayoutToProfileAsync(changed, 1);
            Assert.Single(transport.Inner.Requests, r => r[2] == 2 && r[4] == 2);
            var second = (await library.ReadAsync()).Single(p => p.Id != original.Id);
            Assert.NotEqual(session.Snapshot!.Action(Control.All[0]), second.Mappings[0].Action);
            using var backup = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(folder, "Originals", $"{second.Id:N}.json")));
            Assert.Equal(2, backup.RootElement.GetProperty("profile").GetInt32());
            Assert.Equal(2, (await library.ReadAsync()).Count);
        }
        finally
        {
            if (Directory.Exists(Path.Combine(folder, "Originals")))
            {
                foreach (var file in Directory.GetFiles(Path.Combine(folder, "Originals"))) File.Delete(file);
                Directory.Delete(Path.Combine(folder, "Originals"));
            }
            if (Directory.Exists(folder))
            {
                foreach (var file in Directory.GetFiles(folder)) File.Delete(file);
                Directory.Delete(folder);
            }
        }
    }

    [Fact]
    public async Task FailedOriginalCaptureBlocksConnectingWithoutAnyConfigurationWrites()
    {
        var path = Path.Combine(Path.GetTempPath(), $"syntax-blocked-{Guid.NewGuid():N}");
        try
        {
            await File.WriteAllTextAsync(path, "Not a directory");
            var transport = new IdentifiedDemoTransport();
            await using var session = new KeyboardSession(transport, new MemoryBackups(), new ProfileLibrary(path));
            await Assert.ThrowsAsync<IOException>(() => session.LoadAsync());
            Assert.Null(session.Snapshot);
            Assert.True(session.NeedsReload);
            Assert.DoesNotContain(transport.Inner.Requests, r => r[2] < 0x80);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task GalleryCreatesIndependentProfilesBeyondTwoAndPersistsThem()
    {
        var folder = Path.Combine(Path.GetTempPath(), $"syntax-library-{Guid.NewGuid():N}");
        try
        {
            var library = new ProfileLibrary(folder);
            var starter = PresetGallery.All.First();
            for (var index = 0; index < 6; index++)
            {
                var created = await library.CreateFromAsync(starter, $"Setup {index}", starter.Platform);
                Assert.NotEqual(starter.Id, created.Id);
                Assert.Equal(Control.All.Length, created.Mappings.Length);
                foreach (var mapping in starter.Mappings)
                    Assert.Equal(mapping.Action, created.Mappings.Single(m => m.Index == mapping.Index && m.IsEncoder == mapping.IsEncoder).Action);
            }
            var reopened = await new ProfileLibrary(folder).ReadAsync();
            Assert.Equal(6, reopened.Count);
            Assert.Equal(6, reopened.Select(p => p.Id).Distinct().Count());
            await Assert.ThrowsAsync<InvalidOperationException>(() => library.CreateFromAsync(starter, "Setup 0", starter.Platform));
        }
        finally
        {
            if (Directory.Exists(folder))
            {
                foreach (var path in Directory.GetFiles(folder)) File.Delete(path);
                Directory.Delete(folder);
            }
        }
    }

    [Fact]
    public async Task GalleryUpdatesChosenProfilePreservingIdentityAndUnspecifiedMappings()
    {
        var folder = Path.Combine(Path.GetTempPath(), $"syntax-library-{Guid.NewGuid():N}");
        try
        {
            var library = new ProfileLibrary(folder);
            var first = SavedLayout.Capture(ActionCatalog.Factory(), "Work", "Windows");
            var second = first with { Id = Guid.NewGuid(), Name = "Personal" };
            await library.SaveNewAsync(first);
            await library.SaveNewAsync(second);
            var mapping = first.Mappings.First() with { Action = [2, 0x73, 0, 0], Label = "F24" };
            var starter = PresetGallery.All.First() with { Mappings = [mapping] };
            var updated = await library.ApplyToAsync(first.Id, starter);
            Assert.Equal(first.Id, updated.Id);
            Assert.Equal("Work", updated.Name);
            Assert.Equal("Windows", updated.Platform);
            var reopened = await new ProfileLibrary(folder).ReadAsync();
            Assert.Equal(2, reopened.Count);
            foreach (var actual in reopened.Single(p => p.Id == first.Id).Mappings)
            {
                var expected = actual.Index == mapping.Index && actual.IsEncoder == mapping.IsEncoder
                    ? mapping : first.Mappings.Single(m => m.Index == actual.Index && m.IsEncoder == actual.IsEncoder);
                Assert.Equal(expected.Action, actual.Action);
            }
            Assert.Equal(second.Mappings.First().Action, reopened.Single(p => p.Id == second.Id).Mappings.First().Action);
            await Assert.ThrowsAsync<InvalidOperationException>(() => library.ApplyToAsync(Guid.NewGuid(), starter));
            Assert.Equal(2, (await library.ReadAsync()).Count);
        }
        finally
        {
            if (Directory.Exists(folder))
            {
                foreach (var path in Directory.GetFiles(folder)) File.Delete(path);
                Directory.Delete(folder);
            }
        }
    }

    [Fact]
    public async Task MappingEditsReplaceOrAddOneControlAndProtectOriginals()
    {
        var folder = Path.Combine(Path.GetTempPath(), $"syntax-library-{Guid.NewGuid():N}");
        try
        {
            var library = new ProfileLibrary(folder);
            await library.EnsureDefaultsAsync();
            var created = await library.CreateFromAsync(PresetGallery.All.First(), "Editing", "Windows");
            var knobPress = created.Mappings.Single(m => m.Index == 34);
            var draft = new ActionDraft();
            draft.Load(knobPress.Action, knobPress.Macro, false);
            draft.ChangeKind("text");
            draft.Text = "LGTM!";
            var (action, macro) = draft.BuildMapping();
            var updated = await library.UpdateMappingAsync(created.Id, new LayoutMapping(34, false, "  Approve PR  ", action, macro));
            var saved = (await new ProfileLibrary(folder).ReadAsync()).Single(p => p.Id == created.Id);
            Assert.Equal(created.Mappings.Length, saved.Mappings.Length);
            var edited = saved.Mappings.Single(m => m.Index == 34);
            Assert.Equal("Approve PR", edited.Label);
            Assert.Equal(new byte[] { 10, 0, 0, 0 }, edited.Action);
            Assert.Equal("LGTM!", ActionCatalog.ParseMacro(edited.Macro!)!.Text);
            Assert.All(saved.Mappings.Where(m => m != edited), m =>
                Assert.Equal(created.Mappings.Single(c => c.Index == m.Index && c.IsEncoder == m.IsEncoder).Action, m.Action));

            var sparse = updated with { Id = Guid.NewGuid(), Name = "Sparse", Mappings = [edited] };
            await library.SaveNewAsync(sparse);
            var added = await library.UpdateMappingAsync(sparse.Id, new LayoutMapping(40, false, "Escape", [2, 0x29, 0, 0]));
            Assert.Equal(2, added.Mappings.Length);

            await Assert.ThrowsAsync<InvalidOperationException>(() => library.UpdateMappingAsync(created.Id, edited with { Label = "   " }));
            await Assert.ThrowsAsync<InvalidOperationException>(() => library.UpdateMappingAsync(created.Id, edited with { Label = new string('x', ProfileLibrary.MaxPurposeLength + 1) }));
            await Assert.ThrowsAsync<InvalidOperationException>(() => library.UpdateMappingAsync(PresetGallery.Factory.Id, edited));

            var macroKeys = created.Mappings.Where(m => !m.IsEncoder).Take(16).Select(m => m.Index).ToHashSet();
            var full = await library.CreateFromAsync(created with
            {
                Mappings = created.Mappings.Select(m => !m.IsEncoder && macroKeys.Contains(m.Index)
                    ? m with { Action = [10, 0, 0, 0], Macro = ActionCatalog.Shortcut(4, [0xe0]) }
                    : m with { Action = [2, 0x29, 0, 0], Macro = null }).ToArray()
            }, "Full", "Windows");
            Assert.Equal(16, full.Mappings.Count(m => m.Macro is not null));
            var direct = full.Mappings.First(m => m.Macro is null && !m.IsEncoder);
            var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                library.UpdateMappingAsync(full.Id, direct with { Action = [10, 0, 0, 0], Macro = ActionCatalog.Shortcut(0x1d, [0xe0]) }));
            Assert.Contains("16 macro slots", error.Message);
            Assert.Empty(Directory.GetFiles(folder, "*.partial"));
        }
        finally
        {
            if (Directory.Exists(folder))
            {
                foreach (var path in Directory.GetFiles(folder)) File.Delete(path);
                Directory.Delete(folder);
            }
        }
    }

    [Fact]
    public async Task DeletingRemovesOnlyTheChosenSavedProfileAndKeepsOriginals()
    {
        var folder = Path.Combine(Path.GetTempPath(), $"syntax-library-{Guid.NewGuid():N}");
        try
        {
            var library = new ProfileLibrary(folder);
            await library.EnsureDefaultsAsync();
            var keep = await library.CreateFromAsync(PresetGallery.All.First(), "Keep", "Windows");
            var remove = await library.CreateFromAsync(PresetGallery.All.First(), "Remove", "Windows");
            await library.DeleteAsync(remove.Id);
            var remaining = await new ProfileLibrary(folder).ReadAsync();
            Assert.Equal(new[] { PresetGallery.Factory.Id, keep.Id }.Order(), remaining.Select(p => p.Id).Order());
            var error = await Assert.ThrowsAsync<InvalidOperationException>(() => library.DeleteAsync(PresetGallery.Factory.Id));
            Assert.Contains("can't be deleted", error.Message);
            await Assert.ThrowsAsync<InvalidOperationException>(() => library.DeleteAsync(remove.Id));
            Assert.Equal(2, (await library.ReadAsync()).Count);
        }
        finally
        {
            if (Directory.Exists(folder))
            {
                foreach (var path in Directory.GetFiles(folder)) File.Delete(path);
                Directory.Delete(folder);
            }
        }
    }

    [Fact]
    public void ActionDraftRoundTripsSavedMappingsAndKeepsUnknownBytes()
    {
        var shortcut = ActionCatalog.Shortcut(0x13, [0xe0, 0xe1], 2);
        var draft = new ActionDraft();
        draft.Load([10, 0, 0, 0], shortcut, false);
        Assert.Equal("shortcut", draft.Kind);
        Assert.Equal(0x13, draft.Usage);
        Assert.Equal(new byte[] { 0xe0, 0xe1 }, draft.Modifiers.Order());
        Assert.Equal(2, draft.Repeat);
        var (action, macro) = draft.BuildMapping();
        Assert.Equal(new byte[] { 10, 0, 0, 0 }, action);
        Assert.Equal(shortcut.Encode(), macro!.Encode());
        Assert.Equal("Ctrl+Shift+P \u00d72", draft.Describe());

        byte[] unknown = [0x0d, 0x01, 0x02, 0x03];
        draft.Load(unknown, null, false);
        Assert.Equal("preserve", draft.Kind);
        draft.ChangeKind("key");
        draft.MarkModified();
        var (keyAction, keyMacro) = draft.BuildMapping();
        Assert.Equal(new byte[] { 2, 4, 0, 0 }, keyAction);
        Assert.Null(keyMacro);
        draft.ChangeKind("preserve");
        Assert.False(draft.Modified);
        Assert.Equal(unknown, draft.BuildMapping().Action);
        Assert.Throws<InvalidOperationException>(() => draft.BuildAction());

        draft.Load([2, 4, 0, 0], null, true);
        Assert.DoesNotContain(draft.KindOptions, k => k.Value is "shortcut" or "text" or "preserve");
    }

    [Theory]
    [InlineData("Windows")]
    [InlineData("macOS")]
    public async Task EveryPresetLoadsMappingsWithoutWritingLightingPowerOrHiddenKnob(string platform)
    {
        foreach (var layout in PresetGallery.All.Where(p => p.Platform == platform || (p.Platform == "Any" && p.Lighting is null)))
        {
            var demo = new DemoTransport();
            await using var session = new KeyboardSession(demo, new MemoryBackups());
            var before = await session.LoadAsync();
            await session.ApplyLayoutAsync(layout);
            var after = session.Snapshot!;
            foreach (var mapping in layout.Mappings)
            {
                var stored = after.Action(mapping.Control);
                if (mapping.Macro is not null)
                {
                    Assert.Equal(10, stored[0]);
                    Assert.Equal(mapping.Macro.Encode(), after.Macros[stored[2]].Encode());
                }
                else Assert.Equal(mapping.Action, stored);
            }
            Assert.Equal(before.SleepSeconds, after.SleepSeconds);
            Assert.Equal(before.LightHeader, after.LightHeader);
            Assert.Equal(before.Knob[1], after.Knob[1]);
            Assert.DoesNotContain(demo.Requests, p => p[2] < 0x80 && p[2] is not (4 or 5 or 8));
            Assert.DoesNotContain(demo.Requests, p => p[2] == 5 && p[4] != 0);
        }
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 0)]
    public async Task LayoutLoadsIntoChosenSlotWithoutChangingTheOtherSlot(int initialSlot, int targetSlot)
    {
        var demo = new DemoTransport();
        var backups = new MemoryBackups();
        await using var session = new KeyboardSession(demo, backups);
        await session.LoadAsync();
        if (targetSlot != 0) await session.SwitchProfileAsync((byte)targetSlot);
        var targetBefore = session.Snapshot!;
        await session.SwitchProfileAsync((byte)initialSlot);
        var otherBefore = session.Snapshot!;
        var key = Control.All.Single(c => c.Index == 40 && !c.IsEncoder);
        var shortcut = ActionCatalog.Shortcut(6, [0xe0]);
        var layout = SavedLayout.Capture(ActionCatalog.Factory(), "Copy", "Windows") with
        {
            Mappings = [new LayoutMapping(key.Index, false, "Copy", [10, 0, 0, 0], shortcut)]
        };
        backups.Saved.Clear();
        demo.Requests.Clear();

        await session.ApplyLayoutToProfileAsync(layout, (byte)targetSlot);

        var after = session.Snapshot!;
        Assert.Equal((byte)targetSlot, after.Profile);
        var action = after.Action(key);
        Assert.Equal(10, action[0]);
        Assert.Equal(shortcut.Encode(), after.Macros[action[2]].Encode());
        var expectedKeys = targetBefore.Keys.ToArray();
        action.CopyTo(expectedKeys, key.Index * 4);
        Assert.Equal(expectedKeys, after.Keys);
        for (var table = 0; table < 2; table++) Assert.Equal(targetBefore.Knob[table], after.Knob[table]);
        for (var slot = 0; slot < 16; slot++)
            if (slot != action[2]) Assert.Equal(targetBefore.Macros[slot].Encode(), after.Macros[slot].Encode());
        Assert.Equal(targetBefore.LightHeader, after.LightHeader);
        for (var mode = 0; mode < 8; mode++) Assert.Equal(targetBefore.LightModes[mode], after.LightModes[mode]);
        Assert.Equal(targetBefore.SleepSeconds, after.SleepSeconds);
        Assert.Equal(2, backups.Saved.Count);
        using var sourceBackup = JsonDocument.Parse(backups.Saved[0]);
        using var targetBackup = JsonDocument.Parse(backups.Saved[1]);
        Assert.Equal(initialSlot + 1, sourceBackup.RootElement.GetProperty("profile").GetInt32());
        Assert.Equal(targetSlot + 1, targetBackup.RootElement.GetProperty("profile").GetInt32());
        var switchRequest = Assert.Single(demo.Requests, p => p[2] == 2 && p[4] == 2);
        Assert.Equal((byte)targetSlot, switchRequest[8]);

        await session.SwitchProfileAsync((byte)initialSlot);
        Assert.Equal(otherBefore.Keys, session.Snapshot!.Keys);
        for (var table = 0; table < 2; table++) Assert.Equal(otherBefore.Knob[table], session.Snapshot.Knob[table]);
        for (var slot = 0; slot < 16; slot++) Assert.Equal(otherBefore.Macros[slot].Encode(), session.Snapshot.Macros[slot].Encode());
        Assert.Equal(otherBefore.LightHeader, session.Snapshot.LightHeader);
        for (var mode = 0; mode < 8; mode++) Assert.Equal(otherBefore.LightModes[mode], session.Snapshot.LightModes[mode]);
        Assert.Equal(otherBefore.SleepSeconds, session.Snapshot.SleepSeconds);
        await session.SwitchProfileAsync((byte)targetSlot);
        Assert.Equal(action, session.Snapshot!.Action(key));
        Assert.Equal(shortcut.Encode(), session.Snapshot.Macros[action[2]].Encode());
    }

    [Fact]
    public async Task ReloadingWhatTheSlotAlreadyHoldsWritesNothing()
    {
        var demo = new DemoTransport();
        var backups = new MemoryBackups();
        await using var session = new KeyboardSession(demo, backups);
        await session.LoadAsync();
        var layout = PresetGallery.All.First(p => p.Mappings.Any(m => m.Macro is not null)) with
        {
            Lighting = LightingGallery.All.Single(s => s.Mode == 4)
        };
        await session.ApplyLayoutToProfileAsync(layout, 0);
        Assert.True(layout.Matches(session.Snapshot!));
        backups.Saved.Clear();
        demo.Requests.Clear();

        await session.ApplyLayoutToProfileAsync(layout, 0);

        Assert.DoesNotContain(demo.Requests, p => p[2] < 0x80);
        Assert.Empty(backups.Saved);
        Assert.True(layout.Matches(session.Snapshot!));

        var key = layout.Mappings.First(m => m.Macro is null && !m.IsEncoder);
        var changed = layout with { Mappings = layout.Mappings.Select(m => m == key ? m with { Action = [2, 0x73, 0, 0] } : m).ToArray() };
        await session.ApplyLayoutToProfileAsync(changed, 0);
        var write = Assert.Single(demo.Requests, p => p[2] < 0x80);
        Assert.Equal(key.Index * 4, write[5] | write[6] << 8);
        Assert.Single(backups.Saved);
    }

    [Fact]
    public void SlotsAreIdentifiedByContentAndTheLastLoadedProfile()
    {
        var factory = ActionCatalog.Factory();
        var f24 = SavedLayout.Capture(factory, "F24", "Windows") with { Mappings = [new LayoutMapping(40, false, "F24", [2, 0x73, 0, 0])] };
        var copy = PresetGallery.Factory with { Id = Guid.NewGuid(), Name = "My factory", IsOriginal = false };
        SavedLayout[] profiles = [PresetGallery.Factory, copy, f24];

        Assert.Equal(new SlotProfile(copy, false), SlotProfile.Identify(factory, profiles, null));
        Assert.Equal(new SlotProfile(PresetGallery.Factory, false), SlotProfile.Identify(factory, profiles, PresetGallery.Factory.Id));

        var withF24 = factory with { Keys = factory.Keys.ToArray() };
        new byte[] { 2, 0x73, 0, 0 }.CopyTo(withF24.Keys, 40 * 4);
        Assert.Equal(new SlotProfile(f24, false), SlotProfile.Identify(withF24, profiles, f24.Id));

        var edited = withF24 with { Keys = withF24.Keys.ToArray() };
        edited.Keys[40 * 4 + 1] = 0x72;
        Assert.Equal(new SlotProfile(f24, true), SlotProfile.Identify(edited, profiles, f24.Id));
        Assert.Equal(new SlotProfile(null, false), SlotProfile.Identify(edited, profiles, null));

        // Attached lighting is part of the profile: the header must select its mode and the record must match.
        var lit = f24 with { Lighting = LightingGallery.All.Single(s => s.Mode == 4) };
        Assert.False(lit.Matches(withF24));
        var header = withF24.LightHeader.ToArray();
        header[0] = (byte)((header[0] & 0xc0) | 4);
        var modes = withF24.LightModes.Select(m => m.ToArray()).ToArray();
        Assert.False(lit.Matches(withF24 with { LightHeader = header }));
        modes[3] = lit.Lighting!.Record!.ToArray();
        Assert.True(lit.Matches(withF24 with { LightHeader = header, LightModes = modes }));
    }

    [Fact]
    public async Task LoadingIntoActiveSlotDoesNotSwitchProfiles()
    {
        var demo = new DemoTransport();
        var backups = new MemoryBackups();
        await using var session = new KeyboardSession(demo, backups);
        await session.LoadAsync();
        demo.Requests.Clear();

        await session.ApplyLayoutToProfileAsync(PresetGallery.All.First(), 0);

        Assert.Equal(0, session.Snapshot!.Profile);
        Assert.Single(backups.Saved);
        Assert.DoesNotContain(demo.Requests, p => p[2] == 2 && p[4] == 2);
    }

    [Fact]
    public async Task SlotAssignmentRejectsInvalidInputsAndReadOnlyDevices()
    {
        var demo = new DemoTransport();
        await using var session = new KeyboardSession(demo, new MemoryBackups());
        await session.LoadAsync();
        demo.Requests.Clear();
        var layout = PresetGallery.All.First();
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(async () => await session.ApplyLayoutToProfileAsync(layout, 2));
        await Assert.ThrowsAsync<InvalidDataException>(() => session.ApplyLayoutToProfileAsync(layout with { Mappings = [] }, 1));
        Assert.DoesNotContain(demo.Requests, p => p[2] < 0x80);

        var receiver = new DemoTransport(true);
        await using var receiverSession = new KeyboardSession(receiver, new MemoryBackups());
        await receiverSession.LoadAsync();
        await Assert.ThrowsAsync<InvalidOperationException>(() => receiverSession.ApplyLayoutToProfileAsync(layout, 1));
        Assert.DoesNotContain(receiver.Requests, p => p[2] < 0x80);
    }

    [Fact]
    public async Task SlotAssignmentRejectsAnExternalProfileSwitch()
    {
        var demo = new DemoTransport();
        await using var session = new KeyboardSession(demo, new MemoryBackups());
        await session.LoadAsync();
        await new W909Protocol(demo).WriteAsync(2, 2, 0, [1], default);
        demo.Requests.Clear();

        await Assert.ThrowsAsync<IOException>(() => session.ApplyLayoutToProfileAsync(PresetGallery.All.First(), 1));

        Assert.True(session.NeedsReload);
        Assert.DoesNotContain(demo.Requests, p => p[2] < 0x80);
    }

    [Fact]
    public async Task AnotherSwitchWaitsUntilTheChosenSlotHasFinishedLoading()
    {
        var demo = new DemoTransport();
        await using var session = new KeyboardSession(demo, new MemoryBackups());
        var before = await session.LoadAsync();
        var key = Control.All.Single(c => c.Index == 40 && !c.IsEncoder);
        var action = new byte[] { 2, 0x73, 0, 0 };
        var layout = SavedLayout.Capture(ActionCatalog.Factory(), "F24", "Windows") with
        {
            Mappings = [new LayoutMapping(key.Index, false, "F24", action)]
        };

        var load = session.ApplyLayoutToProfileAsync(layout, 1);
        var switchBack = session.SwitchProfileAsync(0);
        await Task.WhenAll(load, switchBack);

        Assert.Equal(0, session.Snapshot!.Profile);
        Assert.Equal(before.Keys, session.Snapshot.Keys);
        await session.SwitchProfileAsync(1);
        Assert.Equal(action, session.Snapshot!.Action(key));
    }

    [Fact]
    public async Task FailedTargetBackupLeavesTheChosenSlotActiveWithoutMappingWrites()
    {
        var demo = new DemoTransport();
        await using var session = new KeyboardSession(demo, new FailSecondBackup());
        await session.LoadAsync();
        demo.Requests.Clear();

        await Assert.ThrowsAsync<IOException>(() => session.ApplyLayoutToProfileAsync(PresetGallery.All.First(), 1));

        Assert.Equal(1, session.Snapshot!.Profile);
        Assert.False(session.NeedsReload);
        var write = Assert.Single(demo.Requests, p => p[2] < 0x80);
        Assert.Equal(2, write[2]);
        Assert.Equal(2, write[4]);
        Assert.Equal(1, write[8]);
    }

    [Fact]
    public async Task HiddenReferencesAndOrphanMacrosArePreservedDuringLoad()
    {
        var demo = new DemoTransport();
        var protocol = new W909Protocol(demo);
        var rawMacro = new MacroData(7, [0xfb, 0x81, 0x05, 0x00]);
        await protocol.WriteAsync(8, 0, 0, rawMacro.Encode(), default);
        await protocol.WriteAsync(8, 1, 0, rawMacro.Encode(), default);
        await protocol.WriteAsync(4, 0, 3 * 4, [10, 0, 0, 0], default);
        await using var session = new KeyboardSession(demo, new MemoryBackups());
        await session.LoadAsync();
        await session.ApplyLayoutAsync(PresetGallery.All.First());
        Assert.Equal(rawMacro.Encode(), session.Snapshot!.Macros[0].Encode());
        Assert.Equal(rawMacro.Encode(), session.Snapshot.Macros[1].Encode());
        Assert.Equal(new byte[] { 10, 0, 0, 0 }, session.Snapshot.Keys[(3 * 4)..(4 * 4)]);
    }

    [Fact]
    public async Task MacroCapacityFailureIsDetectedBeforeAnyMutation()
    {
        var demo = new DemoTransport();
        var protocol = new W909Protocol(demo);
        for (byte i = 0; i < 16; i++)
            await protocol.WriteAsync(8, i, 0, new MacroData(3, [0xfb, i]).Encode(), default);
        await using var session = new KeyboardSession(demo, new MemoryBackups());
        await session.LoadAsync();
        demo.Requests.Clear();
        await Assert.ThrowsAsync<InvalidOperationException>(() => session.ApplyLayoutAsync(PresetGallery.All.First()));
        Assert.DoesNotContain(demo.Requests, p => p[2] < 0x80);
    }

    [Fact]
    public async Task LocalLibraryPersistsUnknownActionsAndComplexMacrosAndRejectsDuplicateNames()
    {
        var folder = Path.Combine(Path.GetTempPath(), $"syntax-library-{Guid.NewGuid():N}");
        try
        {
            var snapshot = ActionCatalog.Factory();
            snapshot.Keys[40 * 4] = 0x7d;
            snapshot.Keys[32 * 4] = 10;
            snapshot.Macros[0] = new(0x1234, [0xfb, 4, 0x80, 5]);
            var captured = SavedLayout.Capture(snapshot, "My custom profile", "Windows");
            var library = new ProfileLibrary(folder);
            await library.SaveNewAsync(captured);
            var reopened = Assert.Single(await new ProfileLibrary(folder).ReadAsync());
            Assert.Equal(captured.Mappings[0].Action, reopened.Mappings[0].Action);
            Assert.Equal(snapshot.Macros[0].Encode(), reopened.Mappings.Single(m => m.Index == 32 && !m.IsEncoder).Macro!.Encode());
            await Assert.ThrowsAsync<InvalidOperationException>(() => library.SaveNewAsync(captured with { Id = Guid.NewGuid() }));
            await File.WriteAllTextAsync(Path.Combine(folder, "broken.json"), "{");
            var error = await Assert.ThrowsAsync<IOException>(() => library.ReadAsync());
            Assert.Contains("broken.json", error.Message);
        }
        finally
        {
            if (Directory.Exists(folder))
            {
                foreach (var path in Directory.GetFiles(folder)) File.Delete(path);
                Directory.Delete(folder);
            }
        }
    }

    [Fact]
    public async Task FailedBackupPreventsSingleAndGalleryWrites()
    {
        var demo = new DemoTransport();
        await using var session = new KeyboardSession(demo, new FailingBackups());
        await session.LoadAsync();
        await Assert.ThrowsAsync<IOException>(() => session.ApplyAsync(Control.All[0], [2, 4, 0, 0]));
        await Assert.ThrowsAsync<IOException>(() => session.ApplyLayoutAsync(PresetGallery.All.First()));
        await Assert.ThrowsAsync<IOException>(() => session.ApplyLayoutToProfileAsync(PresetGallery.All.First(), 1));
        Assert.DoesNotContain(demo.Requests, p => p[2] < 0x80);
    }

    [Fact]
    public async Task ReceiverCannotLoadGallery()
    {
        var demo = new DemoTransport(true);
        await using var session = new KeyboardSession(demo, new MemoryBackups());
        await session.LoadAsync();
        await Assert.ThrowsAsync<InvalidOperationException>(() => session.ApplyLayoutAsync(PresetGallery.All.First()));
        Assert.DoesNotContain(demo.Requests, p => p[2] < 0x80);
    }

    private sealed class FailingBackups : IBackupStore
    {
        public Task<string> SaveAsync(ProfileSnapshot snapshot, CancellationToken ct) => Task.FromException<string>(new IOException("Disk full."));
    }

    private sealed class IdentifiedDemoTransport : IHidTransport
    {
        public DemoTransport Inner { get; } = new();
        public HidDeviceInfo Device { get; } = new("test-unit", "Simulated USB unit", 0xb6a4, 0x4100);
        public event Action<int[]>? KeysChanged { add => Inner.KeysChanged += value; remove => Inner.KeysChanged -= value; }
        public Task SendFeatureAsync(byte[] payload, CancellationToken cancellationToken) => Inner.SendFeatureAsync(payload, cancellationToken);
        public Task<byte[]> GetFeatureAsync(CancellationToken cancellationToken) => Inner.GetFeatureAsync(cancellationToken);
        public ValueTask DisposeAsync() => Inner.DisposeAsync();
    }

    private sealed class FailSecondBackup : IBackupStore
    {
        private int count;
        public Task<string> SaveAsync(ProfileSnapshot snapshot, CancellationToken ct) => ++count == 2
            ? Task.FromException<string>(new IOException("Disk full."))
            : Task.FromResult("backup");
    }
}
