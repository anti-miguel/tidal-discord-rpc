namespace TidalDiscordRpcHelper.Tests;

public sealed class LineBufferingTextWriterTests
{
    [Fact]
    public void WriteLine_KeepsConcurrentLinesIntact()
    {
        var lines = new List<string>();
        using var writer = new LineBufferingTextWriter(lines.Add);
        Parallel.For(0, 200, i => writer.WriteLine($"line-{i:D3}"));

        Assert.Equal(Enumerable.Range(0, 200).Select(i => $"line-{i:D3}"), lines.OrderBy(line => line));
    }

    [Fact]
    public void Dispose_FlushesPartialLineWithoutOwningSecondaryWriter()
    {
        var lines = new List<string>();
        using var secondary = new StringWriter();
        var writer = new LineBufferingTextWriter(lines.Add, secondary);
        writer.Write("first\r\npartial");
        writer.Dispose();
        secondary.Write("more");

        Assert.Equal(["first", "partial"], lines);
        Assert.Equal("first\r\npartialmore", secondary.ToString());
    }
}
