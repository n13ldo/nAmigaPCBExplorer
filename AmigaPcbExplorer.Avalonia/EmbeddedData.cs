using System.IO;
using System.IO.Compression;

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

    // Unpack the bundled copy once into dir and return the folder path.
    public static string ExtractTo(string dir)
    {
        var zip = Zip;
        if (zip == null) return null;
        Directory.CreateDirectory(dir);
        if (!File.Exists(Path.Combine(dir, "index.json")))
        {
            foreach (var e in zip.Entries)
            {
                if (e.Length == 0 && e.FullName.EndsWith("/")) continue;
                var target = Path.Combine(dir, e.FullName);
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                using var s = e.Open();
                using var f = File.Create(target);
                s.CopyTo(f);
            }
        }
        return dir;
    }
}