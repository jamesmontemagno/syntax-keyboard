using System.Text.Json;
using SyntaxKeyboard.Core;

namespace SyntaxKeyboard.Core.Tests;

public sealed class LightingTests
{
    [Fact]
    public void GalleryAndFactoryPresetsUseDocumentedFirmwareModeAndPaletteRanges()
    {
        Assert.Equal(9, LightingGallery.All.Count);
        Assert.Equal(8, LightingGallery.All.Where(s => s.Mode < 9).Count());
        Assert.Contains(LightingGallery.All, s => s.Mode == 9 && s.Record is null);
        Assert.Equal((byte)8, LightingGallery.FactoryDefault.Mode);
        Assert.True(LightingGallery.FactoryDefault.IsOriginal);
        foreach (var scene in LightingGallery.All.Append(LightingGallery.FactoryDefault))
        {
            scene.Validate();
            if (scene.Record is { } record)
            {
                Assert.Equal(25, record.Length);
                Assert.InRange(record[0], (byte)0, (byte)6);
                Assert.InRange(record[1], (byte)0, (byte)7);
                Assert.InRange(record[3], (byte)0, (byte)0x7f);
            }
        }
    }

    [Fact]
    public void ThemedLooksAreValidUniquelyNamedAndMatchTheirPalette()
    {
        Assert.NotEmpty(LightingGallery.Themes);
        Assert.Equal(LightingGallery.Catalog.Count, LightingGallery.Catalog.Select(s => s.Name.ToLowerInvariant()).Distinct().Count());
        foreach (var theme in LightingGallery.Themes)
        {
            theme.Validate();
            Assert.NotEqual((byte)9, theme.Mode);
            Assert.True(theme.Record![3] != 0, $"{theme.Name} must enable at least one color.");
            var enabled = Enumerable.Range(0, 7).Count(i => (theme.Record[3] & (1 << i)) != 0);
            Assert.Equal(theme.Mode == 1 ? 1 : theme.GetColors().Count(c => c != "#000000"), enabled);
        }
    }

    [Fact]
    public void SceneEditorChangesOnlySupportedBrightnessSpeedAndSevenRgbColors()
    {
        var source = LightingGallery.All.Single(s => s.Mode == 4);
        var colors = source.GetColors();
        colors[0] = "#12ABEF";
        var edited = source.WithValues(6, 7, 1, colors) with { Name = "My glow" };
        edited.Validate();
        Assert.Equal((byte)6, edited.Record![0]);
        Assert.Equal((byte)7, edited.Record[1]);
        Assert.Equal((byte)1, edited.Record[3]);
        Assert.Equal((byte)0x12, edited.Record[4]);
        Assert.Equal((byte)0xab, edited.Record[5]);
        Assert.Equal((byte)0xef, edited.Record[6]);
        Assert.Equal(source.Record, LightingGallery.All.Single(s => s.Mode == 4).Record);
        Assert.Throws<InvalidDataException>(() => source.WithValues(7, 1, 1, colors));
        Assert.Throws<InvalidDataException>(() => source.WithValues(4, 8, 1, colors));
        Assert.Throws<InvalidDataException>(() => source.WithValues(4, 3, 0x80, colors));
        Assert.Throws<InvalidOperationException>(() => LightingGallery.All.Single(s => s.Mode == 9).WithValues(1, 1, 1, colors));
    }

    [Fact]
    public async Task LightingApplyBacksUpWritesSelectedRecordBeforeHeaderAndPreservesEverythingElse()
    {
        var demo = new DemoTransport();
        var backups = new MemoryBackups();
        await using var session = new KeyboardSession(demo, backups);
        var before = await session.LoadAsync();
        var scene = LightingGallery.All.Single(s => s.Mode == 4);
        demo.Requests.Clear();

        await session.ApplyLightingAsync(scene);

        var after = session.Snapshot!;
        Assert.Equal(before.Keys, after.Keys);
        Assert.Equal(before.Knob[0], after.Knob[0]);
        Assert.Equal(before.Knob[1], after.Knob[1]);
        Assert.Equal(before.Macros.Select(m => Convert.ToHexString(m.Encode())), after.Macros.Select(m => Convert.ToHexString(m.Encode())));
        Assert.Equal(before.SleepSeconds, after.SleepSeconds);
        Assert.Equal((byte)0x84, after.LightHeader[0]);
        Assert.Equal(before.LightHeader[1..], after.LightHeader[1..]);
        Assert.Equal(scene.Record, after.LightModes[scene.Mode - 1]);
        for (var index = 0; index < 8; index++)
            if (index != scene.Mode - 1) Assert.Equal(before.LightModes[index], after.LightModes[index]);

        var writes = demo.Requests.Where(p => p[2] == 9).ToArray();
        Assert.Equal(2, writes.Length);
        Assert.Equal(scene.Mode * 25, writes[0][5] | writes[0][6] << 8);
        Assert.Equal(25, writes[0][7]);
        Assert.Equal(scene.Record, writes[0][8..33]);
        Assert.Equal(0, writes[1][5] | writes[1][6] << 8);
        Assert.Equal(3, writes[1][7]);
        Assert.Equal((byte)0x84, writes[1][8]);
        using var backup = JsonDocument.Parse(Assert.Single(backups.Saved));
        Assert.Equal(Convert.ToHexString(before.LightHeader).ToLowerInvariant(),
            backup.RootElement.GetProperty("lighting").GetProperty("header").GetString());
    }

    [Fact]
    public async Task ApplyingOffChangesOnlyHeaderAndReadOnlyReceiverCannotWriteLighting()
    {
        var demo = new DemoTransport();
        await using var session = new KeyboardSession(demo, new MemoryBackups());
        var before = await session.LoadAsync();
        demo.Requests.Clear();
        var off = LightingGallery.All.Single(s => s.Mode == 9);
        await session.ApplyLightingAsync(off);
        Assert.Equal((byte)0x89, session.Snapshot!.LightHeader[0]);
        Assert.Equal(before.LightModes.Select(Convert.ToHexString), session.Snapshot.LightModes.Select(Convert.ToHexString));
        Assert.Single(demo.Requests, p => p[2] == 9 && p[5] == 0 && p[6] == 0 && p[7] == 3);

        var receiver = new DemoTransport(true);
        await using var receiverSession = new KeyboardSession(receiver, new MemoryBackups());
        await receiverSession.LoadAsync();
        await Assert.ThrowsAsync<InvalidOperationException>(() => receiverSession.ApplyLightingAsync(off));
        Assert.DoesNotContain(receiver.Requests, p => p[2] < 0x80);
    }

    [Fact]
    public async Task TemporaryPreviewRestoresExactPriorRecordAndHeader()
    {
        var demo = new DemoTransport();
        var backups = new MemoryBackups();
        await using var session = new KeyboardSession(demo, backups);
        var before = await session.LoadAsync();
        var scene = LightingGallery.All.Single(s => s.Mode == 1);
        await session.StartLightingPreviewAsync(scene);
        Assert.True(session.HasLightingPreview);
        Assert.Equal(scene.Record, session.Snapshot!.LightModes[0]);
        Assert.Equal((byte)0x81, session.Snapshot.LightHeader[0]);
        Assert.Single(backups.Saved);
        await Assert.ThrowsAsync<InvalidOperationException>(() => session.ApplyLightingAsync(scene));
        await Assert.ThrowsAsync<InvalidOperationException>(() => session.SwitchProfileAsync(1));

        await session.RestoreLightingPreviewAsync();

        Assert.False(session.HasLightingPreview);
        Assert.Equal(before.LightHeader, session.Snapshot!.LightHeader);
        Assert.Equal(before.LightModes.Select(Convert.ToHexString), session.Snapshot.LightModes.Select(Convert.ToHexString));
        Assert.Equal(before.Keys, session.Snapshot.Keys);
        Assert.Equal(before.Knob.SelectMany(x => x), session.Snapshot.Knob.SelectMany(x => x));
    }

    [Fact]
    public async Task ReloadKeepsPreviewLeaseOnlyWhileTheAppliedLightingStillMatches()
    {
        var demo = new DemoTransport();
        await using var session = new KeyboardSession(demo, new MemoryBackups());
        await session.LoadAsync();
        await session.StartLightingPreviewAsync(LightingGallery.All.Single(s => s.Mode == 2));
        await session.LoadAsync();
        Assert.False(session.NeedsReload);
        Assert.True(session.HasLightingPreview);
        await session.RestoreLightingPreviewAsync();
        Assert.False(session.HasLightingPreview);
    }

    [Fact]
    public async Task PreviewRestoreRefusesExternalLightingOrProfileChanges()
    {
        var demo = new DemoTransport();
        var protocol = new W909Protocol(demo);
        await using var session = new KeyboardSession(demo, new MemoryBackups());
        await session.LoadAsync();
        await session.StartLightingPreviewAsync(LightingGallery.All.Single(s => s.Mode == 2));
        var untouched = LightingGallery.All.Single(s => s.Mode == 4).Record!.ToArray();
        untouched[4] ^= 0x01;
        await protocol.WriteAsync(9, 0, 4 * 25, untouched, default);
        demo.Requests.Clear();
        await Assert.ThrowsAsync<IOException>(() => session.RestoreLightingPreviewAsync());
        Assert.True(session.NeedsReload);
        Assert.True(session.HasLightingPreview);
        Assert.DoesNotContain(demo.Requests, p => p[2] < 0x80);
        await Assert.ThrowsAsync<IOException>(() => session.LoadAsync());
        Assert.False(session.HasLightingPreview);
        Assert.False(session.NeedsReload);

        var second = new DemoTransport();
        var secondProtocol = new W909Protocol(second);
        await using var otherSession = new KeyboardSession(second, new MemoryBackups());
        await otherSession.LoadAsync();
        await otherSession.StartLightingPreviewAsync(LightingGallery.All.Single(s => s.Mode == 2));
        await secondProtocol.WriteAsync(2, 2, 0, [1], default);
        second.Requests.Clear();
        await Assert.ThrowsAsync<IOException>(() => otherSession.RestoreLightingPreviewAsync());
        Assert.True(otherSession.NeedsReload);
        Assert.DoesNotContain(second.Requests, p => p[2] < 0x80 && p[2] != 2);
        await Assert.ThrowsAsync<IOException>(() => otherSession.LoadAsync());
        Assert.False(otherSession.HasLightingPreview);
        Assert.False(otherSession.NeedsReload);
    }

    [Fact]
    public async Task AttachedLightingAppliesDuringProfileLoadAndUnattachedLayoutsKeepExistingLights()
    {
        var demo = new DemoTransport();
        await using var session = new KeyboardSession(demo, new MemoryBackups());
        var before = await session.LoadAsync();
        var scene = LightingGallery.All.Single(s => s.Mode == 1);
        var layout = SavedLayout.Capture(ActionCatalog.Factory(), "Profile", "Windows") with
        {
            Mappings = [new(40, false, "F24", [2, 0x73, 0, 0])],
            Lighting = scene
        };
        demo.Requests.Clear();

        await session.ApplyLayoutToProfileAsync(layout, 0);

        Assert.Equal(scene.Record, session.Snapshot!.LightModes[0]);
        Assert.Equal((byte)0x81, session.Snapshot.LightHeader[0]);
        Assert.Equal(before.LightModes.Skip(1).Select(Convert.ToHexString),
            session.Snapshot.LightModes.Skip(1).Select(Convert.ToHexString));
        var lightingWrites = demo.Requests.Where(p => p[2] == 9).ToArray();
        Assert.Equal(scene.Mode * 25, lightingWrites[0][5] | lightingWrites[0][6] << 8);
        Assert.Equal(0, lightingWrites[1][5] | lightingWrites[1][6] << 8);

        var same = session.Snapshot;
        var mappingsOnly = layout with { Lighting = null };
        await session.ApplyLayoutToProfileAsync(mappingsOnly, 0);
        Assert.Equal(same.LightHeader, session.Snapshot!.LightHeader);
        Assert.Equal(same.LightModes.Select(Convert.ToHexString), session.Snapshot.LightModes.Select(Convert.ToHexString));
    }

    [Fact]
    public async Task LightingLibraryPersistsCustomPresetsAndRejectsDuplicateNames()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"syntax-light-{Guid.NewGuid():N}");
        try
        {
            var library = new LightingLibrary(directory);
            var source = LightingGallery.All.Single(s => s.Mode == 1);
            var scene = source.WithValues(2, 4, 1, source.GetColors()) with { Name = "Evening", Description = "My custom lighting." };
            await library.SaveAsync(scene);
            var reopened = Assert.Single(await new LightingLibrary(directory).ReadAsync());
            Assert.Equal(scene.Id, reopened.Id);
            Assert.Equal(scene.Record, reopened.Record);
            await Assert.ThrowsAsync<InvalidOperationException>(() => library.SaveAsync(scene with { Id = Guid.NewGuid() }));
            await Assert.ThrowsAsync<InvalidOperationException>(() => library.SaveAsync(scene with { Name = "LED off" }));
            await Assert.ThrowsAsync<InvalidOperationException>(() => library.SaveAsync(LightingGallery.FactoryDefault));
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                foreach (var path in Directory.GetFiles(directory)) File.Delete(path);
                Directory.Delete(directory);
            }
        }
    }

    [Fact]
    public async Task ExistingVersionOneLayoutsWithoutLightingRemainKeepExistingCompatible()
    {
        var source = SavedLayout.Capture(ActionCatalog.Factory(), "Legacy", "Windows");
        var json = JsonSerializer.Serialize(source);
        var old = JsonSerializer.Deserialize<SavedLayout>(json.Replace(",\"Lighting\":null", ""))!;
        old.Validate();
        Assert.Null(old.Lighting);
    }
}
