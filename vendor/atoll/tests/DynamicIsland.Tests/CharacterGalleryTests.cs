using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DynamicIsland.Services;
using DynamicIsland.Views;
using Xunit;

namespace DynamicIsland.Tests;

public class CharacterGalleryTests
{
    private static void Sta(Action body)
    {
        Exception? error = null;
        var t = new Thread(() => { try { body(); } catch (Exception e) { error = e; } });
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        t.Join();
        if (error != null) throw error;
    }

    private static BitmapSource Swatch(Color color)
    {
        var px = new byte[4 * 4 * 4];
        for (int i = 0; i < 16; i++) { px[i * 4] = color.B; px[i * 4 + 1] = color.G; px[i * 4 + 2] = color.R; px[i * 4 + 3] = 255; }
        return BitmapSource.Create(4, 4, 96, 96, PixelFormats.Bgra32, null, px, 16);
    }

    private static void WithStore(Action<string> body)
    {
        string root = Path.Combine(Path.GetTempPath(), "tideisle-characters-" + Guid.NewGuid().ToString("N"));
        string input = Path.Combine(root, "input");
        string store = Path.Combine(root, "store");
        Directory.CreateDirectory(input);
        CustomCharacters.FolderOverride = store;
        try { body(input); }
        finally
        {
            CustomCharacters.FolderOverride = null;
            try { Directory.Delete(root, recursive: true); } catch { }
        }
    }

    [Fact]
    public void CatalogKeepsFourDefaultsAndAllOriginalPresetsAvailable()
    {
        Assert.Equal(["eyes", "robot", "dafeiyu", "clawd"], CharacterCatalog.BaseIds);
        Assert.Contains("cat", CharacterCatalog.PresetIds);
        Assert.Contains("panda", CharacterCatalog.PresetIds);
        Assert.Contains("dafeiyu", CharacterCatalog.PresetIds);
        Assert.Contains("none", CharacterCatalog.PresetIds);
        Assert.True(CharacterCatalog.IsExtraPreset("dog"));
        Assert.False(CharacterCatalog.IsExtraPreset("eyes"));
        Assert.Equal(CharacterCatalog.PresetIds.Length, CharacterCatalog.PresetIds.Distinct().Count());
        var initial = CharacterCatalog.AvailablePresets([]).ToList();
        Assert.Equal(38, initial.Count);
        Assert.DoesNotContain("eyes", initial);
        Assert.Contains("cat", initial);
        var later = CharacterCatalog.AvailablePresets(["cat", "dog"]).ToList();
        Assert.Equal(36, later.Count);
        Assert.DoesNotContain("cat", later);
        Assert.DoesNotContain("dog", later);
    }

    [Fact]
    public void ImportedPngIsStoredListedAndRemovable() => Sta(() => WithStore(input =>
    {
        string source = Path.Combine(input, "我的角色.png");
        using (var file = File.Create(source))
            new PngBitmapEncoder { Frames = { BitmapFrame.Create(Swatch(Colors.Red)) } }.Save(file);
        string id = CustomCharacters.Import(source);
        Assert.StartsWith(CustomCharacters.Prefix, id);
        Assert.True(CustomCharacters.Exists(id));
        Assert.Contains(CustomCharacters.All(), e => e.Id == id && e.Name == "我的角色");
        var frames = CustomCharacters.ReadFrames(id);
        Assert.NotNull(frames);
        Assert.Single(frames);
        CustomCharacters.Delete(id);
        Assert.False(CustomCharacters.Exists(id));
        Assert.DoesNotContain(CustomCharacters.All(), e => e.Id == id);
    }));

    [Fact]
    public void AnimatedGifKeepsAllFrames() => Sta(() => WithStore(input =>
    {
        string source = Path.Combine(input, "spark.gif");
        using (var file = File.Create(source))
        {
            var enc = new GifBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(Swatch(Colors.Red)));
            enc.Frames.Add(BitmapFrame.Create(Swatch(Colors.Blue)));
            enc.Save(file);
        }
        string id = CustomCharacters.Import(source);
        var frames = CustomCharacters.ReadFrames(id);
        Assert.NotNull(frames);
        Assert.Equal(2, frames.Count);
        Assert.All(frames, f => Assert.InRange(f.DelayMs, 20, 1000));
    }));

    [Fact]
    public void UnsupportedOrMissingFilesAreRejected() => WithStore(input =>
    {
        string text = Path.Combine(input, "notes.txt");
        File.WriteAllText(text, "not a character");
        Assert.Throws<InvalidOperationException>(() => CustomCharacters.Import(text));
        Assert.Throws<InvalidOperationException>(() => CustomCharacters.Import(Path.Combine(input, "missing.png")));
        Assert.False(CustomCharacters.Exists("custom:../outside.png"));
    });

    [Fact]
    public void FeatureLimitsKeepAddedPresetsAndExistingCustomCharacters() => Sta(() => WithStore(input =>
    {
        string source = Path.Combine(input, "pet.png");
        using (var file = File.Create(source))
            new PngBitmapEncoder { Frames = { BitmapFrame.Create(Swatch(Colors.Green)) } }.Save(file);
        string id = CustomCharacters.Import(source);
        var s = new Settings { Character = id, AddedCharacters = ["cat", "eyes", "not-a-character", "cat", "panda"] };
        s.ApplyFeatureLimits();
        Assert.Equal(id, s.Character);
        Assert.Equal(["cat", "panda"], s.AddedCharacters);
        s.Character = "removed-preset";
        s.AddedCharacters.Add("fox");
        s.ApplyFeatureLimits();
        Assert.Equal("dafeiyu", s.Character);
        Assert.Contains("fox", s.AddedCharacters);
    }));

    [Fact]
    public void CustomPictureRendersInsideTheCharacterBox() => Sta(() => WithStore(input =>
    {
        string source = Path.Combine(input, "red.png");
        using (var file = File.Create(source))
            new PngBitmapEncoder { Frames = { BitmapFrame.Create(Swatch(Colors.Red)) } }.Save(file);
        string id = CustomCharacters.Import(source);
        var view = new CharacterView { Placeholder = true, Kind = id };
        view.Resources["Fg"] = Brushes.White;
        view.Resources["PlayFg"] = Brushes.Black;
        view.Resources["Accent"] = Brushes.LimeGreen;
        var host = new Border { Background = Brushes.Black, Child = view };
        host.Measure(new Size(30, 22)); host.Arrange(new Rect(0, 0, 30, 22)); host.UpdateLayout();
        var rtb = new RenderTargetBitmap(30, 22, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(host);
        var px = new byte[30 * 22 * 4];
        rtb.CopyPixels(px, 30 * 4, 0);
        int red = 0;
        for (int i = 0; i < px.Length; i += 4) if (px[i + 2] > 150 && px[i + 1] < 100 && px[i] < 100) red++;
        Assert.True(red > 250, $"only {red} red pixels were drawn");
    }));
}
