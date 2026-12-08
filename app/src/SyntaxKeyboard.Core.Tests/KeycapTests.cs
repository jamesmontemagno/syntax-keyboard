using System.Text.Json;
using System.Text.Json.Nodes;
using SyntaxKeyboard.Core;

namespace SyntaxKeyboard.Core.Tests;

public sealed class KeycapTests
{
    private static readonly Control Key1 = Control.All.Single(c => c.Index == 40 && !c.IsEncoder);

    [Fact]
    public void UntrustedCapsKeepOnlyWellFormedEntriesForTheFifteenKeys()
    {
        var caps = Keycaps.Parse(JsonNode.Parse("""
            {
              "40": { "legend": "  Syntax.  ", "color": "syntax" },
              "0": { "legend": "🙂🙂🙂🙂🙂🙂🙂🙂🙂🙂", "color": "#ABCDEF" },
              "1": { "color": "purple" },
              "34": { "legend": "X" },
              "2": { "color": "red" },
              "26": "blank",
              "constructor": { "legend": "A" },
              "9": { "legend": 5, "color": "#12345" }
            }
            """));

        Assert.Equal([0, 40], caps.Keys.Order());
        Assert.Equal(new Keycap("Syntax.", "syntax"), caps[40]);
        Assert.Equal(new Keycap(string.Concat(Enumerable.Repeat("🙂", 8)), "#abcdef"), caps[0]);
        Assert.Empty(Keycaps.Parse(JsonNode.Parse("[1, 2]")));
        // The knob encoders reuse matrix numbers 0 and 1 but have no caps.
        Assert.False(Keycaps.IsKey(Control.All.Single(c => c.IsEncoder && c.Index == 0)));
    }

    [Fact]
    public void OnlyChangedFieldsAreStoredAndCustomColorsGetReadableInk()
    {
        Assert.Null(Keycaps.Override(Key1, new(" 1 ", "orange")));
        Assert.Equal(new Keycap("A", null), Keycaps.Override(Key1, new("A", "orange")));
        Assert.Equal(new Keycap(null, "#ff00aa"), Keycaps.Override(Key1, new("1", "#FF00AA")));
        Assert.Equal(new Keycap("", null), Keycaps.Override(Key1, new("", null)));

        Assert.Equal(Keycaps.InkDark, Keycaps.Paint("#ffffff").Ink);
        Assert.Equal(Keycaps.InkLight, Keycaps.Paint("#101010").Ink);
        Assert.Equal(Keycaps.Presets["syntax"], Keycaps.Paint("syntax"));
        Assert.Equal(Keycaps.Presets["dark"], Keycaps.Paint("not-a-color"));
        Assert.Equal("any", Keycaps.SwatchFor("#123456"));
        Assert.Null(Keycaps.SwatchFor("shipit"));
    }

    [Fact]
    public async Task CapsPersistLocallyAndTravelInBackupsWithoutChangingVersionOne()
    {
        var folder = Path.Combine(Path.GetTempPath(), $"syntax-keycaps-{Guid.NewGuid():N}");
        try
        {
            var path = Path.Combine(folder, "Keycaps.json");
            var store = new KeycapStore(path);
            var changes = 0;
            store.Changed += () => changes++;
            await store.SetAsync(Key1, new(Legend: "SHIP IT!"));
            await store.SetAsync(Key1, new(Color: "shipit"));
            Assert.Equal(2, changes);
            await Assert.ThrowsAsync<ArgumentException>(() => store.SetAsync(Control.All.Single(c => c.IsEncoder && c.Index == 0), new("X")));

            var reopened = new KeycapStore(path);
            await reopened.LoadAsync();
            Assert.Equal(("SHIP IT!", "shipit"), reopened.Resolve(Key1));
            Assert.True(reopened.IsCustom(Key1));

            var snapshot = ActionCatalog.Factory();
            using (var json = JsonDocument.Parse(snapshot.ToBackupJson(reopened.Current)))
            {
                Assert.Equal(1, json.RootElement.GetProperty("version").GetInt32());
                var cap = json.RootElement.GetProperty("keycaps").GetProperty("40");
                Assert.Equal("SHIP IT!", cap.GetProperty("legend").GetString());
                Assert.Equal("shipit", cap.GetProperty("color").GetString());
            }
            using (var json = JsonDocument.Parse(snapshot.ToBackupJson()))
                Assert.False(json.RootElement.TryGetProperty("keycaps", out _));

            await reopened.SetAsync(Key1, null);
            Assert.Empty(reopened.Current);
            Assert.Equal(("1", "orange"), reopened.Resolve(Key1));

            await File.WriteAllTextAsync(path, "{ not json");
            var broken = new KeycapStore(path);
            await broken.LoadAsync();
            Assert.Empty(broken.Current);
        }
        finally
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }
    }
}
