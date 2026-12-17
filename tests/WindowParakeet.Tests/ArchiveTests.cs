using System.Formats.Tar;
using System.Text;
using ICSharpCode.SharpZipLib.BZip2;
using WindowParakeet.Core.Media;

namespace WindowParakeet.Tests;

public sealed class ArchiveTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("wp-test").FullName;
    private string Contents => Path.Combine(_dir, "contents");

    public void Dispose() => Directory.Delete(_dir, true);

    private string Make(params (string Name, string Text)[] files)
    {
        var path = Path.Combine(_dir, "a.tar.bz2");
        using var tar = new TarWriter(new BZip2OutputStream(File.Create(path)));
        foreach (var (name, text) in files)
            tar.WriteEntry(new UstarTarEntry(TarEntryType.RegularFile, name) { DataStream = new MemoryStream(Encoding.UTF8.GetBytes(text)) });
        return path;
    }

    [Fact]
    public async Task UnpacksFoldersAndFiles()
    {
        var big = string.Concat(Enumerable.Range(0, 300_000).Select(i => i + " ")); // several bzip2 blocks
        await Archive.UnpackAsync(Make(("model/tokens.txt", "a b"), ("model/parts/encoder.onnx", big)), Contents, default);
        Assert.Equal("a b", File.ReadAllText(Path.Combine(Contents, "model", "tokens.txt")));
        Assert.Equal(big, File.ReadAllText(Path.Combine(Contents, "model", "parts", "encoder.onnx")));
    }

    [Fact]
    public async Task RefusesToWriteOutsideTheFolder()
    {
        await Assert.ThrowsAnyAsync<IOException>(() => Archive.UnpackAsync(Make(("../outside.txt", "x")), Contents, default));
        Assert.False(File.Exists(Path.Combine(_dir, "outside.txt")));
    }

    [Fact]
    public async Task DamagedArchivesFailInsteadOfHanging()
    {
        var path = Make(("model/tokens.txt", new string('x', 5000)));
        var bytes = File.ReadAllBytes(path);
        File.WriteAllBytes(path, bytes[..(bytes.Length / 2)]);
        await Assert.ThrowsAnyAsync<Exception>(() => Archive.UnpackAsync(path, Contents, default).WaitAsync(TimeSpan.FromSeconds(10)));
    }
}
