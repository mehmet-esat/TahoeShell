using TahoeShell.Core.Audio;

namespace TahoeShell.Core.Tests;

public class AudioRulesTests
{
    [Fact]
    public void Volume_math()
    {
        Assert.Equal(0f, AudioRules.FromPointer(-5, 200));
        Assert.Equal(0.5f, AudioRules.FromPointer(100, 200));
        Assert.Equal(1f, AudioRules.FromPointer(250, 200));
        Assert.Equal(0.52f, AudioRules.Wheel(0.5f, 120), 3);
        Assert.Equal(0.46f, AudioRules.Wheel(0.5f, -240), 3);
        Assert.Equal(1f, AudioRules.Wheel(0.99f, 120));
        Assert.Equal(0f, AudioRules.Wheel(0.01f, -120));
    }

    [Theory]
    [InlineData(1u, AudioKind.Speakers)]
    [InlineData(3u, AudioKind.Headphones)]
    [InlineData(5u, AudioKind.Headphones)]
    [InlineData(9u, AudioKind.Display)]
    [InlineData(8u, AudioKind.Other)]
    public void Audio_kind(uint ff, AudioKind k) => Assert.Equal(k, AudioRules.Kind(ff));

    [Fact]
    public void Audio_names_fall_back_to_friendly_on_duplicates() =>
        Assert.Equal(["Hoparlörler", "SAMSUNG (NVIDIA High Definition Audio)", "SAMSUNG (Realtek)"],
            AudioRules.DisplayNames([
                ("Hoparlörler", "Hoparlörler (Realtek)"),
                ("SAMSUNG", "SAMSUNG (NVIDIA High Definition Audio)"),
                ("SAMSUNG", "SAMSUNG (Realtek)")]));
}
