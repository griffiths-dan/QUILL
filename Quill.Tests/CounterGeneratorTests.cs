using Quill.Core.Models;
using Quill.Core.Services;
using Xunit;

namespace Quill.Tests;

public class CounterGeneratorTests
{
    private static CounterSettings Continuous(int start, int count) => new()
    {
        Mode = CounterMode.Continuous,
        StartNumber = start,
        SlideCount = count,
    };

    private static CounterSettings Set(int perSet, int sets, int startSet = 1, char startLetter = 'A') => new()
    {
        Mode = CounterMode.Set,
        SlidesPerSet = perSet,
        NumberOfSets = sets,
        StartSetNumber = startSet,
        StartLetter = startLetter,
    };

    [Fact]
    public void Continuous_SimpleRange()
    {
        var slides = CounterGenerator.Generate(Continuous(1, 5));
        Assert.Equal(new[] { "1", "2", "3", "4", "5" }, slides.Select(s => s.ToString()));
        Assert.All(slides, s => Assert.Null(s.Letter));
    }

    [Fact]
    public void Continuous_StartOffset()
    {
        var slides = CounterGenerator.Generate(Continuous(40, 3));
        Assert.Equal(new[] { 40, 41, 42 }, slides.Select(s => s.Number));
    }

    [Fact]
    public void Continuous_SingleSlide()
    {
        var slides = CounterGenerator.Generate(Continuous(999, 1));
        Assert.Single(slides);
        Assert.Equal(999, slides[0].Number);
    }

    [Fact]
    public void Continuous_ReachesCapExactly()
    {
        var slides = CounterGenerator.Generate(Continuous(990, 10));
        Assert.Equal(999, slides[^1].Number);
    }

    [Fact]
    public void Continuous_ExceedingCapIsInvalid()
    {
        Assert.NotEmpty(CounterGenerator.Validate(Continuous(990, 11)));
        Assert.Throws<ArgumentException>(() => CounterGenerator.Generate(Continuous(990, 11)));
    }

    [Theory]
    [InlineData(0, 5)]
    [InlineData(1000, 5)]
    [InlineData(1, 0)]
    [InlineData(1, -3)]
    public void Continuous_InvalidInputs(int start, int count)
    {
        Assert.NotEmpty(CounterGenerator.Validate(Continuous(start, count)));
    }

    [Fact]
    public void Set_LetterCyclesWithinSet_NumberIncrementsPerSet()
    {
        var slides = CounterGenerator.Generate(Set(perSet: 8, sets: 2));
        Assert.Equal(16, slides.Count);
        Assert.Equal("1A", slides[0].ToString());
        Assert.Equal("1H", slides[7].ToString());
        Assert.Equal("2A", slides[8].ToString());
        Assert.Equal("2H", slides[15].ToString());
    }

    [Fact]
    public void Set_StartOffsets()
    {
        var slides = CounterGenerator.Generate(Set(perSet: 3, sets: 2, startSet: 7, startLetter: 'C'));
        Assert.Equal(new[] { "7C", "7D", "7E", "8C", "8D", "8E" }, slides.Select(s => s.ToString()));
    }

    [Fact]
    public void Set_LetterWrapsAt26()
    {
        // Start at Y with 4 per set: Y, Z, wrap to A, B.
        var slides = CounterGenerator.Generate(Set(perSet: 4, sets: 1, startLetter: 'Y'));
        Assert.Equal(new[] { "1Y", "1Z", "1A", "1B" }, slides.Select(s => s.ToString()));
    }

    [Fact]
    public void Set_FullAlphabet()
    {
        var slides = CounterGenerator.Generate(Set(perSet: 26, sets: 1));
        Assert.Equal('A', slides[0].Letter);
        Assert.Equal('Z', slides[25].Letter);
    }

    [Fact]
    public void Set_SingleSlideSets()
    {
        var slides = CounterGenerator.Generate(Set(perSet: 1, sets: 3, startSet: 5));
        Assert.Equal(new[] { "5A", "6A", "7A" }, slides.Select(s => s.ToString()));
    }

    [Fact]
    public void Set_NumberCap()
    {
        Assert.Empty(CounterGenerator.Validate(Set(perSet: 2, sets: 3, startSet: 997)));
        Assert.NotEmpty(CounterGenerator.Validate(Set(perSet: 2, sets: 4, startSet: 997)));
    }

    [Theory]
    [InlineData(0, 1, 1, 'A')]
    [InlineData(27, 1, 1, 'A')]
    [InlineData(5, 0, 1, 'A')]
    [InlineData(5, 1, 0, 'A')]
    [InlineData(5, 1, 1, '5')]
    [InlineData(5, 1, 1, 'a')]
    public void Set_InvalidInputs(int perSet, int sets, int startSet, char startLetter)
    {
        Assert.NotEmpty(CounterGenerator.Validate(Set(perSet, sets, startSet, startLetter)));
    }

    [Fact]
    public void TotalSlides_MatchesGeneratedCount()
    {
        var cont = Continuous(10, 25);
        Assert.Equal(CounterGenerator.Generate(cont).Count, CounterGenerator.TotalSlides(cont));
        var set = Set(perSet: 6, sets: 4);
        Assert.Equal(CounterGenerator.Generate(set).Count, CounterGenerator.TotalSlides(set));
    }
}
