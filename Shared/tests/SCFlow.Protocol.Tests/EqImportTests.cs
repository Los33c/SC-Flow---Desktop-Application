using SCFlow.Protocol.Audio;

namespace SCFlow.Protocol.Tests;

public class EqImportTests
{
    private static readonly double[] Bands = [400, 1000, 2500, 6300, 16000];

    [Theory]
    [InlineData("400", 400)]
    [InlineData("1k", 1000)]
    [InlineData("2.5k", 2500)]
    [InlineData("16 kHz", 16000)]
    [InlineData("63 Hz", 63)]
    public void Band_labels_are_read_as_hertz(string label, double hz) => Assert.Equal(hz, EqImport.ParseBandHz(label));

    [Fact]
    public void Unreadable_band_label_is_null() => Assert.Null(EqImport.ParseBandHz("Clear Bass"));

    [Fact]
    public void Parametric_lines_are_parsed_and_disabled_filters_skipped()
    {
        var f = EqImport.ParseParametric("""
            Preamp: -6.2 dB
            Filter 1: ON PK Fc 1000 Hz Gain 6.0 dB Q 1.41
            Filter 2: OFF PK Fc 400 Hz Gain -9 dB Q 1
            Filter 3: ON HSC Fc 10000 Hz Gain -4.5 dB Q 0.7
            """);
        Assert.Equal(2, f.Count);
        Assert.Equal(new EqImport.Filter('P', 1000, 6.0, 1.41), f[0]);
        Assert.Equal('H', f[1].Type);
    }

    [Fact]
    public void Peaking_filter_gives_its_gain_at_the_centre_and_nothing_far_away()
    {
        var f = new[] { new EqImport.Filter('P', 1000, 6, 1.41) };
        Assert.Equal(6, EqImport.ResponseDb(f, 1000), 2);
        Assert.InRange(EqImport.ResponseDb(f, 16000), -0.3, 0.3);
    }

    [Fact]
    public void Shelves_reach_their_gain_on_the_right_side()
    {
        Assert.Equal(5, EqImport.ResponseDb([new EqImport.Filter('L', 200, 5, 0.7)], 20), 1);
        Assert.InRange(EqImport.ResponseDb([new EqImport.Filter('L', 200, 5, 0.7)], 8000), -0.2, 0.2);
        Assert.Equal(-4, EqImport.ResponseDb([new EqImport.Filter('H', 4000, -4, 0.7)], 18000), 1);
    }

    [Fact]
    public void Parametric_curve_is_fitted_to_the_bands()
    {
        var bands = EqImport.ToBands("Filter 1: ON PK Fc 1000 Hz Gain -6 dB Q 1.0", Bands, -10, 10)!;
        Assert.Equal(5, bands.Length);
        Assert.True(bands[1] <= -3, $"1 kHz band should be cut, got {bands[1]}");
        Assert.Equal(0, bands[4]);
    }

    [Fact]
    public void Curve_is_shifted_down_rather_than_flattened_when_it_exceeds_the_range()
    {
        var bands = EqImport.ToBands("GraphicEQ: 100 14; 400 14; 1000 10; 2500 10; 6300 10; 16000 10", Bands, -10, 10)!;
        Assert.Equal(10, bands[0]);
        Assert.Equal(6, bands[2]);
    }

    [Fact]
    public void Text_without_a_curve_gives_null() => Assert.Null(EqImport.ToBands("hello", Bands, -10, 10));
}
