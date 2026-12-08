using System.Text;

namespace SyntaxKeyboard.Core;

public interface IBackupStore
{
    Task<string> SaveAsync(ProfileSnapshot snapshot, CancellationToken ct);
}

public sealed class KeyboardSession(IHidTransport transport, IBackupStore backups, ProfileLibrary? library = null) : IAsyncDisposable
{
    private readonly W909Protocol protocol = new(transport);
    private readonly SemaphoreSlim gate = new(1);
    private bool disposed;
    private LightingPreview? lightingPreview;
    public HidDeviceInfo Device => transport.Device;
    public ProfileSnapshot? Snapshot { get; private set; }
    public string? RecoveryPath { get; private set; }
    public bool FirmwareAcknowledged { get; set; }
    public bool NeedsReload { get; private set; }
    public bool HasLightingPreview => lightingPreview is not null;
    public event Action<int[]>? KeysChanged
    {
        add => transport.KeysChanged += value;
        remove => transport.KeysChanged -= value;
    }

    public async Task<ProfileSnapshot> LoadAsync(CancellationToken ct = default)
    {
        await gate.WaitAsync(ct);
        try
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            NeedsReload = true;
            var fresh = await ReadSnapshotAsync(ct);
            if (lightingPreview is { } preview)
            {
                var lightingStillMatches = fresh.Profile == preview.Profile &&
                    preview.Expected.LightHeader.SequenceEqual(fresh.LightHeader) &&
                    preview.Expected.LightModes.SelectMany(x => x).SequenceEqual(fresh.LightModes.SelectMany(x => x));
                Snapshot = fresh;
                NeedsReload = false;
                if (!lightingStillMatches)
                {
                    lightingPreview = null;
                    throw new IOException($"The temporary lighting preview no longer matches the pad. It was not overwritten; review the recovery backup at {RecoveryPath}.");
                }
                return Snapshot;
            }
            Snapshot = fresh;
            NeedsReload = false;
            return Snapshot;
        }
        finally { gate.Release(); }
    }

    private async Task<byte> ProfileAsync(CancellationToken ct)
    {
        var profile = (await protocol.ReadAsync(2, 2, 0, 1, ct))[0];
        if (profile > 1) throw new IOException($"Invalid active profile {profile}.");
        return profile;
    }

    /// <summary>Reads which onboard slot the pad is on now, without changing the snapshot.</summary>
    public async Task<byte> ReadActiveProfileAsync(CancellationToken ct = default)
    {
        await gate.WaitAsync(ct);
        try
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            return await ProfileAsync(ct);
        }
        finally { gate.Release(); }
    }

    private async Task<ProfileSnapshot> ReadSnapshotAsync(CancellationToken ct)
    {
        var active = await ProfileAsync(ct);
        static string Text(byte[] bytes) => Encoding.ASCII.GetString(bytes).TrimEnd('\0');
        var firmware = Text(await protocol.ReadAsync(0xf0, 1, 0, 8, ct));
        var board = Text(await protocol.ReadAsync(0xf0, 2, 0, 16, ct));
        var keys = await protocol.ReadAsync(4, 0, 0, 320, ct);
        var knob = new[] { await protocol.ReadAsync(5, 0, 0, 8, ct), await protocol.ReadAsync(5, 1, 0, 8, ct) };
        var macros = new MacroData[16];
        for (byte slot = 0; slot < 16; slot++)
        {
            var head = await protocol.ReadAsync(8, slot, 0, 4, ct);
            var length = head[2] | head[3] << 8;
            if (length > 508) throw new IOException($"Macro slot {slot + 1} has an invalid length. Editing is blocked to protect its data.");
            macros[slot] = new((ushort)(head[0] | head[1] << 8), await protocol.ReadAsync(8, slot, 4, length, ct));
        }
        var header = await protocol.ReadAsync(9, 0, 0, 3, ct);
        var modes = new byte[8][];
        for (var mode = 1; mode <= 8; mode++) modes[mode - 1] = await protocol.ReadAsync(9, 0, mode * 25, 25, ct);
        var sleep = await protocol.ReadAsync(2, 3, 0, 2, ct);
        if (await ProfileAsync(ct) != active)
        {
            NeedsReload = true;
            throw new IOException("The profile changed during loading. Reload before editing.");
        }
        var snapshot = new ProfileSnapshot(firmware, board, active, keys, knob, macros, header, modes, (ushort)(sleep[0] | sleep[1] << 8));
        if (library is not null) await library.CaptureInitialAsync(Device, snapshot, ct);
        return snapshot;
    }

    private void GuardWrite(bool allowLightingPreview = false, bool allowReloadRequired = false)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (Device.IsReadOnly) throw new InvalidOperationException("Connect the USB cable to save or switch profiles.");
        if (Snapshot is null || (NeedsReload && !allowReloadRequired)) throw new InvalidOperationException("Reload the keyboard before making another change.");
        if (lightingPreview is not null && !allowLightingPreview)
            throw new InvalidOperationException("Restore the temporary lighting preview before making another change.");
        if (Snapshot.Firmware != "2.3.0400" && !FirmwareAcknowledged)
            throw new InvalidOperationException("Acknowledge the untested firmware warning before writing.");
    }

    public async Task<string> ExportAsync(CancellationToken ct = default)
    {
        await gate.WaitAsync(ct);
        try
        {
            Snapshot = await ReadSnapshotAsync(ct);
            return RecoveryPath = await backups.SaveAsync(Snapshot, ct);
        }
        finally { gate.Release(); }
    }

    public async Task ApplyAsync(Control control, byte[] action, MacroData? macro = null, CancellationToken ct = default)
    {
        if (!Control.All.Contains(control) || action.Length != 4) throw new ArgumentException("Select a known control and a four-byte action.");
        if (control.IsEncoder && (macro is not null || action[0] == 0x0a))
            throw new InvalidOperationException("Encoder turns cannot use macros.");
        if (macro is null && action[0] == 0x0a)
            throw new InvalidOperationException("A new macro mapping requires verified macro data.");
        if (macro is not null) _ = macro.Encode();
        await gate.WaitAsync(ct);
        var mutationStarted = false;
        try
        {
            GuardWrite();
            var baseline = Snapshot!;
            var fresh = await ReadSnapshotAsync(ct);
            EnsureBaselineMatches(baseline, fresh);
            RecoveryPath = await backups.SaveAsync(fresh, ct);
            var value = action.ToArray();
            var slots = new List<int>();
            if (macro is not null)
            {
                var slot = AllocateMacro(fresh, control);
                value = [0x0a, 0, (byte)slot, 0];
                slots.Add(slot);
                await EnsureProfileAsync(fresh.Profile, ct);
                mutationStarted = true;
                await protocol.WriteAsync(8, (byte)slot, 0, macro.Encode(), ct);
                Verify(macro.Encode(), await protocol.ReadAsync(8, (byte)slot, 0, macro.Encode().Length, ct));
            }
            var released = ReleasedMacro(fresh, control, value);
            await EnsureProfileAsync(fresh.Profile, ct);
            mutationStarted = true;
            var command = (byte)(control.IsEncoder ? 5 : 4);
            await protocol.WriteAsync(command, 0, control.Index * 4, value, ct);
            Verify(value, await protocol.ReadAsync(command, 0, control.Index * 4, 4, ct));
            if (released is int freed)
            {
                // Clear the slot this key no longer uses, as the browser configurator does, so edits never run out of slots.
                var empty = new MacroData(0, []).Encode();
                await protocol.WriteAsync(8, (byte)freed, 0, empty, ct);
                Verify(empty, await protocol.ReadAsync(8, (byte)freed, 0, empty.Length, ct));
                slots.Add(freed);
            }
            await EnsureProfileAsync(fresh.Profile, ct);
            Snapshot = await ReadSnapshotAsync(ct);
            VerifyOnlyTargetsChanged(fresh, Snapshot, [control], slots);
        }
        catch
        {
            if (mutationStarted) NeedsReload = true;
            throw;
        }
        finally { gate.Release(); }
    }

    public static int AllocateMacro(ProfileSnapshot snapshot, Control target)
    {
        var references = new int[16];
        for (var index = 0; index < 80; index++)
            if (snapshot.Keys[index * 4] == 0x0a)
            {
                var slot = snapshot.Keys[index * 4 + 2];
                if (slot >= 16) throw new IOException("An existing mapping points to an invalid macro slot.");
                references[slot]++;
            }
        // Empty, unreferenced slots only: do not overwrite orphaned user macros.
        for (var slot = 0; slot < 16; slot++)
            if (references[slot] == 0 && snapshot.Macros[slot].Events.Length == 0) return slot;
        var old = snapshot.Action(target);
        if (old[0] == 0x0a && old[2] < 16 && references[old[2]] == 1) return old[2];
        throw new InvalidOperationException("All 16 macro slots contain data or are shared. Use a direct action or manage macros in the browser app.");
    }

    // The macro slot a key stops using when it gets a new value, if nothing else on the profile points at it.
    public static int? ReleasedMacro(ProfileSnapshot snapshot, Control target, byte[] value)
    {
        if (target.IsEncoder) return null;
        var old = snapshot.Action(target);
        if (old[0] != 0x0a || old[2] >= 16 || (value[0] == 0x0a && value[2] == old[2])) return null;
        var users = Enumerable.Range(0, 80).Count(i => snapshot.Keys[i * 4] == 0x0a && snapshot.Keys[i * 4 + 2] == old[2]);
        var knobUses = snapshot.Knob.Any(table => Enumerable.Range(0, table.Length / 4).Any(i => table[i * 4] == 0x0a && table[i * 4 + 2] == old[2]));
        return users == 1 && !knobUses ? old[2] : null;
    }

    public Task ApplyLayoutAsync(SavedLayout layout, CancellationToken ct = default) =>
        ApplyLayoutCoreAsync(layout, null, ct);

    public Task ApplyLayoutToProfileAsync(SavedLayout layout, byte profile, CancellationToken ct = default)
    {
        if (profile > 1) throw new ArgumentOutOfRangeException(nameof(profile));
        return ApplyLayoutCoreAsync(layout, profile, ct);
    }

    private async Task ApplyLayoutCoreAsync(SavedLayout layout, byte? profile, CancellationToken ct)
    {
        layout.Validate();
        if (layout.Lighting is { } attached) layout = layout with { Lighting = attached.ForPad() };
        await gate.WaitAsync(ct);
        var mutationStarted = false;
        try
        {
            GuardWrite();
            if (profile is { } target && target != Snapshot!.Profile)
                await SwitchProfileCoreAsync(target, ct);
            var fresh = await ReadSnapshotAsync(ct);
            EnsureBaselineMatches(Snapshot!, fresh);
            var changedIndexes = layout.Mappings.Where(m => !m.IsEncoder).Select(m => m.Index).ToHashSet();
            var protectedReferences = new int[16];
            var totalReferences = new int[16];
            for (var index = 0; index < 80; index++)
            {
                if (fresh.Keys[index * 4] != 10) continue;
                var slot = fresh.Keys[index * 4 + 2];
                if (slot >= 16) throw new InvalidDataException("A current mapping references an invalid macro slot.");
                totalReferences[slot]++;
                if (!changedIndexes.Contains(index)) protectedReferences[slot]++;
            }
            var desired = new Dictionary<Control, byte[]>();
            var assignedMacros = new Dictionary<int, MacroData>();
            var macroSlots = new Dictionary<string, int>();
            foreach (var mapping in layout.Mappings)
            {
                var value = mapping.Action.ToArray();
                if (mapping.Macro is { } macro)
                {
                    var encoded = macro.Encode();
                    var fingerprint = Convert.ToHexString(encoded);
                    if (!macroSlots.TryGetValue(fingerprint, out var slot))
                    {
                        // Keep the key on its own slot when that already holds this macro, so reloading writes nothing.
                        var currentAction = fresh.Action(mapping.Control);
                        slot = currentAction is [10, 0, < 16, 0] && !assignedMacros.ContainsKey(currentAction[2]) &&
                            fresh.Macros[currentAction[2]].Encode().SequenceEqual(encoded) ? currentAction[2] : -1;
                        if (slot < 0)
                            slot = Enumerable.Range(0, 16).FirstOrDefault(s =>
                                !assignedMacros.ContainsKey(s) && fresh.Macros[s].Encode().SequenceEqual(encoded), -1);
                        if (slot < 0)
                            slot = Enumerable.Range(0, 16).FirstOrDefault(s => !assignedMacros.ContainsKey(s) &&
                                protectedReferences[s] == 0 && (fresh.Macros[s].Events.Length == 0 || totalReferences[s] > 0), -1);
                        if (slot < 0) throw new InvalidOperationException("This layout needs more available macro slots. Shared or orphaned macros will not be overwritten. Manage them in the browser app first.");
                        macroSlots[fingerprint] = slot;
                        assignedMacros[slot] = macro;
                    }
                    value = [10, 0, (byte)slot, 0];
                }
                desired[mapping.Control] = value;
            }
            var rewrittenMacros = assignedMacros.Where(pair => !fresh.Macros[pair.Key].Encode().SequenceEqual(pair.Value.Encode())).ToArray();
            // Only records that differ are written; the pad keeps every write, so an identical reload writes nothing.
            var current = desired.Keys.ToDictionary(c => c, fresh.Action);
            var writeLighting = layout.Lighting is { } scene && !scene.MatchesPad(fresh);
            if (rewrittenMacros.Length == 0 && !writeLighting && desired.All(pair => current[pair.Key].SequenceEqual(pair.Value)))
            {
                Snapshot = fresh;
                return;
            }
            RecoveryPath = await backups.SaveAsync(fresh, ct);

            async Task WriteVerified(byte command, byte arg, int address, byte[] bytes)
            {
                await EnsureProfileAsync(fresh.Profile, ct);
                mutationStarted = true;
                await protocol.WriteAsync(command, arg, address, bytes, ct);
                Verify(bytes, await protocol.ReadAsync(command, arg, address, bytes.Length, ct));
            }

            // Disable target references before reusing their slots. Untargeted/shared references are protected above.
            foreach (var control in desired.Keys.Where(c => !c.IsEncoder))
            {
                var old = fresh.Action(control);
                if (old[0] == 10 && rewrittenMacros.Any(pair => pair.Key == old[2]))
                {
                    await WriteVerified(4, 0, control.Index * 4, new byte[4]);
                    current[control] = new byte[4];
                }
            }
            foreach (var pair in rewrittenMacros)
                await WriteVerified(8, (byte)pair.Key, 0, pair.Value.Encode());
            foreach (var pair in desired.Where(pair => !current[pair.Key].SequenceEqual(pair.Value)))
                await WriteVerified((byte)(pair.Key.IsEncoder ? 5 : 4), 0, pair.Key.Index * 4, pair.Value);
            var expectedHeader = fresh.LightHeader.ToArray();
            if (writeLighting && layout.Lighting is { } lighting)
            {
                await WriteLightingAsync(lighting, fresh, ct, WriteVerified);
                expectedHeader[0] = (byte)((expectedHeader[0] & 0xc0) | lighting.Mode);
            }
            await EnsureProfileAsync(fresh.Profile, ct);
            Snapshot = await ReadSnapshotAsync(ct);
            foreach (var pair in desired) Verify(pair.Value, Snapshot.Action(pair.Key));
            foreach (var pair in assignedMacros) Verify(pair.Value.Encode(), Snapshot.Macros[pair.Key].Encode());
            if (layout.Lighting is { Mode: < 9 } chosen) Verify(chosen.Record!, Snapshot.LightModes[chosen.Mode - 1]);
            VerifyOnlyTargetsChanged(fresh, Snapshot, desired.Keys, rewrittenMacros.Select(pair => pair.Key),
                writeLighting && layout.Lighting is { Mode: < 9 } active ? [active.Mode - 1] : [], writeLighting ? expectedHeader : null);
        }
        catch { if (mutationStarted) NeedsReload = true; throw; }
        finally { gate.Release(); }
    }

    private void EnsureBaselineMatches(ProfileSnapshot baseline, ProfileSnapshot fresh)
    {
        if (fresh.Profile != baseline.Profile || !fresh.Keys.SequenceEqual(baseline.Keys) ||
            !fresh.Knob.SelectMany(x => x).SequenceEqual(baseline.Knob.SelectMany(x => x)) ||
            !fresh.Macros.SelectMany(x => x.Encode()).SequenceEqual(baseline.Macros.SelectMany(x => x.Encode())))
        {
            NeedsReload = true;
            throw new IOException("The keyboard changed outside this editor. Reload and review your mapping.");
        }
    }

    public async Task ApplyLightingAsync(LightingScene scene, CancellationToken ct = default)
    {
            scene.Validate();
            scene = scene.ForPad();
            await gate.WaitAsync(ct);
            var mutationStarted = false;
            try
            {
                GuardWrite();
                var baseline = Snapshot!;
                var fresh = await ReadSnapshotAsync(ct);
                EnsureBaselineMatches(baseline, fresh);
                RecoveryPath = await backups.SaveAsync(fresh, ct);
                async Task Write(byte command, byte argument, int address, byte[] bytes)
                {
                    await EnsureProfileAsync(fresh.Profile, ct);
                    mutationStarted = true;
                    await protocol.WriteAsync(command, argument, address, bytes, ct);
                    Verify(bytes, await protocol.ReadAsync(command, argument, address, bytes.Length, ct));
                }
                await WriteLightingAsync(scene, fresh, ct, Write);
                var expectedHeader = WithLightingMode(fresh.LightHeader, scene.Mode);
                await EnsureProfileAsync(fresh.Profile, ct);
                Snapshot = await ReadSnapshotAsync(ct);
                if (scene.Mode < 9) Verify(scene.Record!, Snapshot.LightModes[scene.Mode - 1]);
                Verify(expectedHeader, Snapshot.LightHeader);
                VerifyOnlyTargetsChanged(fresh, Snapshot, [], [], scene.Mode < 9 ? [scene.Mode - 1] : [], expectedHeader);
            }
            catch
            {
                if (mutationStarted) NeedsReload = true;
                throw;
            }
            finally { gate.Release(); }
    }

    public async Task StartLightingPreviewAsync(LightingScene scene, CancellationToken ct = default)
    {
            scene.Validate();
            scene = scene.ForPad();
            await gate.WaitAsync(ct);
            var mutationStarted = false;
            try
            {
                GuardWrite();
                if (lightingPreview is not null) throw new InvalidOperationException("A lighting preview is already active.");
                var baseline = Snapshot!;
                var fresh = await ReadSnapshotAsync(ct);
                EnsureBaselineMatches(baseline, fresh);
                RecoveryPath = await backups.SaveAsync(fresh, ct);
                async Task Write(byte command, byte argument, int address, byte[] bytes)
                {
                    await EnsureProfileAsync(fresh.Profile, ct);
                    mutationStarted = true;
                    await protocol.WriteAsync(command, argument, address, bytes, ct);
                    Verify(bytes, await protocol.ReadAsync(command, argument, address, bytes.Length, ct));
                }
                await WriteLightingAsync(scene, fresh, ct, Write);
                var expectedHeader = WithLightingMode(fresh.LightHeader, scene.Mode);
                await EnsureProfileAsync(fresh.Profile, ct);
                Snapshot = await ReadSnapshotAsync(ct);
                if (scene.Mode < 9) Verify(scene.Record!, Snapshot.LightModes[scene.Mode - 1]);
                Verify(expectedHeader, Snapshot.LightHeader);
                VerifyOnlyTargetsChanged(fresh, Snapshot, [], [], scene.Mode < 9 ? [scene.Mode - 1] : [], expectedHeader);
                lightingPreview = new(fresh.Profile, scene.Mode, fresh.LightModes[scene.Mode < 9 ? scene.Mode - 1 : 0].ToArray(), fresh.LightHeader.ToArray(), Snapshot);
            }
            catch
            {
                if (mutationStarted) NeedsReload = true;
                throw;
            }
            finally { gate.Release(); }
    }

    // If the pad's own profile key moved it to the other slot during the preview, the previewed slot is restored and
    // the pad is then put back on the slot that was picked, so the temporary lighting is never left saved.
    public async Task RestoreLightingPreviewAsync(CancellationToken ct = default)
    {
            await gate.WaitAsync(ct);
            var mutationStarted = false;
            byte? returnTo = null;
            try
            {
                GuardWrite(allowLightingPreview: true, allowReloadRequired: true);
                var preview = lightingPreview ?? throw new InvalidOperationException("There is no temporary lighting preview to restore.");
                var picked = await ProfileAsync(ct);
                if (picked != preview.Profile)
                {
                    returnTo = picked;
                    mutationStarted = true;
                    await SelectProfileAsync(preview.Profile, ct);
                }
                var fresh = await ReadSnapshotAsync(ct);
                EnsureBaselineMatches(preview.Expected, fresh);
                if (!preview.Expected.LightHeader.SequenceEqual(fresh.LightHeader) ||
                    !preview.Expected.LightModes.SelectMany(x => x).SequenceEqual(fresh.LightModes.SelectMany(x => x)))
                {
                    NeedsReload = true;
                    throw new IOException("Lighting changed outside this preview. Reload and compare with the recovery backup; the app did not overwrite the newer lighting.");
                }
                async Task Write(byte command, byte argument, int address, byte[] bytes)
                {
                    await EnsureProfileAsync(preview.Profile, ct);
                    mutationStarted = true;
                    await protocol.WriteAsync(command, argument, address, bytes, ct);
                    Verify(bytes, await protocol.ReadAsync(command, argument, address, bytes.Length, ct));
                }
                if (preview.Mode < 9) await Write(9, 0, preview.Mode * 25, preview.OriginalRecord);
                await Write(9, 0, 0, preview.OriginalHeader);
                await EnsureProfileAsync(preview.Profile, ct);
                Snapshot = await ReadSnapshotAsync(ct);
                Verify(preview.OriginalHeader, Snapshot.LightHeader);
                if (preview.Mode < 9) Verify(preview.OriginalRecord, Snapshot.LightModes[preview.Mode - 1]);
                VerifyOnlyTargetsChanged(fresh, Snapshot, [], [], preview.Mode < 9 ? [preview.Mode - 1] : [], preview.OriginalHeader);
                lightingPreview = null;
                if (returnTo is { } back)
                {
                    await SelectProfileAsync(back, ct);
                    returnTo = null;
                    Snapshot = await ReadSnapshotAsync(ct);
                }
            }
            catch
            {
                if (returnTo is { } back)
                {
                    try { await protocol.WriteAsync(2, 2, 0, [back], CancellationToken.None); }
                    catch (Exception ex) when (ex is IOException or TimeoutException) { }
                }
                if (mutationStarted) NeedsReload = true;
                throw;
            }
            finally { gate.Release(); }
    }

    private async Task SelectProfileAsync(byte profile, CancellationToken ct)
    {
        await protocol.WriteAsync(2, 2, 0, [profile], ct);
        await Task.Delay(150, ct);
        await EnsureProfileAsync(profile, ct);
    }

    private async Task WriteLightingAsync(LightingScene scene, ProfileSnapshot baseline, CancellationToken ct,
        Func<byte, byte, int, byte[], Task> write)
    {
            if (scene.Mode < 9) await write(9, 0, scene.Mode * 25, scene.Record!);
            await write(9, 0, 0, WithLightingMode(baseline.LightHeader, scene.Mode));
    }

    private static byte[] WithLightingMode(byte[] header, byte mode)
    {
            var result = header.ToArray();
            result[0] = (byte)((result[0] & 0xc0) | mode);
            return result;
    }

    private sealed record LightingPreview(byte Profile, byte Mode, byte[] OriginalRecord, byte[] OriginalHeader, ProfileSnapshot Expected);

    public async Task SwitchProfileAsync(byte profile, CancellationToken ct = default)
    {
        if (profile > 1) throw new ArgumentOutOfRangeException(nameof(profile));
        await gate.WaitAsync(ct);
        try { await SwitchProfileCoreAsync(profile, ct); }
        finally { gate.Release(); }
    }

    private async Task SwitchProfileCoreAsync(byte profile, CancellationToken ct)
    {
        var mutationStarted = false;
        try
        {
            GuardWrite();
            var previousProfile = Snapshot!.Profile;
            await EnsureProfileAsync(previousProfile, ct);
            var before = await ReadSnapshotAsync(ct);
            if (before.Profile != previousProfile)
            {
                NeedsReload = true;
                throw new IOException("The active profile changed. Reload before continuing.");
            }
            RecoveryPath = await backups.SaveAsync(before, ct);
            await EnsureProfileAsync(previousProfile, ct);
            mutationStarted = true;
            await protocol.WriteAsync(2, 2, 0, [profile], ct);
            await Task.Delay(150, ct);
            await EnsureProfileAsync(profile, ct);
            var after = await ReadSnapshotAsync(ct);
            if (after.Profile != profile) throw new IOException("The active profile changed. Reload before continuing.");
            Snapshot = after;
        }
        catch { if (mutationStarted) NeedsReload = true; throw; }
    }

    private async Task EnsureProfileAsync(byte expected, CancellationToken ct)
    {
        try
        {
            if (await ProfileAsync(ct) != expected) throw new IOException("The active profile changed. Reload before continuing.");
        }
        catch (Exception ex) when (ex is IOException or TimeoutException)
        {
            NeedsReload = true;
            throw;
        }
    }

    // Every record a save did not target, including unused and hidden key indexes, must read back unchanged.
    private static void VerifyOnlyTargetsChanged(ProfileSnapshot before, ProfileSnapshot after, IEnumerable<Control> targets,
        IEnumerable<int> macroSlots, IEnumerable<int>? lightingModes = null, byte[]? expectedLightHeader = null)
    {
        var keys = targets.Where(c => !c.IsEncoder).Select(c => c.Index).ToHashSet();
        var encoders = targets.Where(c => c.IsEncoder).Select(c => c.Index).ToHashSet();
        var slots = macroSlots.ToHashSet();
        var allowedLightingModes = lightingModes?.ToHashSet() ?? [];
        var changed = Enumerable.Range(0, 80).Where(i => !keys.Contains(i) &&
                !before.Keys.AsSpan(i * 4, 4).SequenceEqual(after.Keys.AsSpan(i * 4, 4))).Select(i => $"key index {i}")
            .Concat(Enumerable.Range(0, 2).Where(i => !encoders.Contains(i) &&
                !before.Knob[0].AsSpan(i * 4, 4).SequenceEqual(after.Knob[0].AsSpan(i * 4, 4))).Select(i => $"knob turn {i}"))
            .Concat(Enumerable.Range(0, 16).Where(s => !slots.Contains(s) &&
                !before.Macros[s].Encode().SequenceEqual(after.Macros[s].Encode())).Select(s => $"macro slot {s + 1}"))
            .ToList();
        if (!before.Knob[1].SequenceEqual(after.Knob[1])) changed.Add("hidden knob table");
        if (Enumerable.Range(0, 8).Any(i => !allowedLightingModes.Contains(i) &&
                !before.LightModes[i].SequenceEqual(after.LightModes[i]))) changed.Add("lighting mode record");
        var expectedHeader = expectedLightHeader ?? before.LightHeader;
        if (!expectedHeader.SequenceEqual(after.LightHeader)) changed.Add("lighting header");
        if (before.SleepSeconds != after.SleepSeconds) changed.Add("sleep timer");
        if (changed.Count > 0)
            throw new IOException($"The keyboard also changed settings this save did not touch ({string.Join(", ", changed)}). Reload and compare with your recovery backup.");
    }

    private static void Verify(byte[] expected, byte[] actual)
    {
        if (!expected.SequenceEqual(actual)) throw new IOException("The keyboard did not store the expected bytes. The result is uncertain; reload and use your recovery backup.");
    }

    public async ValueTask DisposeAsync()
    {
        await gate.WaitAsync();
        try { if (!disposed) { disposed = true; await transport.DisposeAsync(); } }
        finally { gate.Release(); }
    }
}
