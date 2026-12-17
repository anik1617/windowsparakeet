using System.Formats.Tar;
using ICSharpCode.SharpZipLib.BZip2;

namespace WindowParakeet.Core.Media;

public static class Archive
{
    /// <summary>
    /// Unpacks a .tar.bz2 file. Windows' own tar.exe is not used, because on Windows 10 it cannot read bzip2 and waits for ever.
    /// </summary>
    public static Task UnpackAsync(string archive, string folder, CancellationToken ct) => Task.Run(async () =>
    {
        Directory.CreateDirectory(folder);
        await using var file = new FileStream(archive, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16);
        await using var unzipped = new BZip2InputStream(file);
        // Refuses entries that point outside the folder.
        await TarFile.ExtractToDirectoryAsync(unzipped, folder, overwriteFiles: false, ct);
    }, ct);
}
