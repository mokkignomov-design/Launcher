using System.Globalization;
using Runia.Domain.Models;
using Xunit;

namespace Runia.Tests;

public class ServerPackTests
{
    [Fact]
    public void DisplayImageUrl_WithoutLocalImage_UsesBundledPlaceholder()
    {
        var pack = new ServerPack { ImageUrl = "https://example.com/image.png" };

        Assert.Equal("avares://Runia/assets/Images/news_default.png", pack.DisplayImageUrl);
    }

    [Fact]
    public void LocalImagePath_Change_UpdatesDisplayImageAndNotifies()
    {
        var pack = new ServerPack();
        List<string?> changed = [];
        pack.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        pack.LocalImagePath = @"C:\cache\image.png";
        pack.LocalImagePath = @"C:\cache\image.png";

        Assert.Equal(@"C:\cache\image.png", pack.DisplayImageUrl);
        Assert.Equal([nameof(ServerPack.LocalImagePath), nameof(ServerPack.DisplayImageUrl)], changed);
    }

    [Fact]
    public void NullCollectionsAndStrings_AreNormalized()
    {
        var pack = new ServerPack { Mods = ["jei"], ImageUrl = "image", ModsHash = "hash" };

        pack.Mods = null!;
        pack.ImageUrl = null!;
        pack.ModsHash = null!;

        Assert.Empty(pack.Mods);
        Assert.Equal(string.Empty, pack.ImageUrl);
        Assert.Equal(string.Empty, pack.ModsHash);
    }
}

public class BoolToInvertBoolConverterTests
{
    private readonly BoolToInvertBoolConverter _converter = new();

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void Convert_And_ConvertBack_InvertBooleans(bool input, bool expected)
    {
        Assert.Equal(expected, _converter.Convert(input, typeof(bool), null, CultureInfo.InvariantCulture));
        Assert.Equal(expected, _converter.ConvertBack(input, typeof(bool), null, CultureInfo.InvariantCulture));
    }

    [Fact]
    public void Convert_NonBoolean_ReturnsInputUnchanged()
    {
        Assert.Equal("text", _converter.Convert("text", typeof(bool), null, CultureInfo.InvariantCulture));
    }

    [Fact]
    public void Convert_And_ConvertBack_Null_ReturnNull()
    {
        Assert.Null(_converter.Convert(null, typeof(bool), null, CultureInfo.InvariantCulture));
        Assert.Null(_converter.ConvertBack(null, typeof(bool), null, CultureInfo.InvariantCulture));
    }
}
