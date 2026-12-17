using WindowParakeet.Core.Media;

namespace WindowParakeet.Tests;

public class ByteRangeTests
{
    private const int Most = 2 * 1024 * 1024;

    [Theory]
    [InlineData(null, 1000, 0, 1000)]
    [InlineData("bytes=0-", 1000, 0, 1000)]
    [InlineData("bytes=200-299", 1000, 200, 100)]
    [InlineData("bytes=900-5000", 1000, 900, 100)]
    [InlineData("bytes=-100", 1000, 900, 100)]
    [InlineData("bytes=-5000", 1000, 0, 1000)]
    [InlineData("bytes=999-", 1000, 999, 1)]
    [InlineData("bytes=0-", 50_000_000, 0, Most)]
    public void Gives_the_part_that_was_asked_for(string? header, long file, long start, int length) =>
        Assert.Equal(new ByteRange(start, length), ByteRange.Parse(header, file));

    [Theory]
    [InlineData("bytes=1000-", 1000)]
    [InlineData("bytes=300-200", 1000)]
    [InlineData("bytes=-", 1000)]
    [InlineData("bytes=-0", 1000)]
    [InlineData("lines=1-2", 1000)]
    [InlineData("bytes=a-b", 1000)]
    [InlineData("bytes=0-", 0)]
    public void Refuses_what_it_cannot_serve(string header, long file) => Assert.Null(ByteRange.Parse(header, file));
}
