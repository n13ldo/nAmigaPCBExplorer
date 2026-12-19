using System.IO;
using System.IO.Compression;
using System.Reflection;

namespace AmigaPcbExplorer;

// Board data bundled inside the exe (Assets/amigapcb-data.zip, embedded as a
// manifest resource) so a single-file release runs with no external folder.
// Entry names are relative paths with '/' separators, rooted at the data dir.
public static class EmbeddedData
{
    static ZipArchive _zip;
    static bool _opened;

    static ZipArchive Zip
    {
        get
        {
            if (!_opened)
            {
                _opened = true;
                var asm = typeof(EmbeddedData).Assembly;
                foreach (var name in asm.GetManifestResourceNames())
                {
                    if (!name.EndsWith("amigapcb-data.zip", StringComparison.OrdinalIgnoreCase))
                        continue;
                    // Copy to memory: the bundle resource stream is not always
                    // seekable, and ZipArchive needs random access.
                    using var src = asm.GetManifestResourceStream(name);
                    var ms = new MemoryStream();
                    src.CopyTo(ms);
                    ms.Position = 0;
                    _zip = new ZipArchive(ms, ZipArchiveMode.Read);
                    break;
                }
            }
            return _zip;
        }
    }

    public static bool Available => Zip != null;

    public static bool Has(string relPath) => Zip?.GetEntry(relPath.Replace('\\', '/')) != null;

    public static Stream Open(string relPath)
    {
        var entry = Zip?.GetEntry(relPath.Replace('\\', '/'))
                    ?? throw new IOException("embedded board data missing: " + relPath);
        return entry.Open();
    }

    public static string ReadText(string relPath)
    {
        using var s = Open(relPath);
        using var r = new StreamReader(s);
        return r.ReadToEnd();
    }
}