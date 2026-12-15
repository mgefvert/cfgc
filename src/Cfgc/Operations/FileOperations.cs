using System.Text;
using Gefvert.Cfgc.Diagnostics;

namespace Gefvert.Cfgc.Operations;

/// <summary>File discovery and safe writing.</summary>
internal static class FileOperations
{
    private static readonly UTF8Encoding Utf8NoBom = new(false);

    /// <summary>
    /// Finds files in a directory, optionally recursively. Dot directories (<c>.git</c>, <c>.vs</c> ...),
    /// <c>node_modules</c> and any extra excluded directory names are skipped.
    /// </summary>
    public static IEnumerable<string> FindFiles(string directory, bool recursive, Func<string, bool> predicate,
        params string[] excludedDirectories)
    {
        var excluded = new HashSet<string>(excludedDirectories.Append("node_modules"), StringComparer.OrdinalIgnoreCase);
        var pending = new Stack<string>();
        pending.Push(Path.GetFullPath(directory));

        while (pending.Count > 0)
        {
            var dir = pending.Pop();
            string[] files, subdirectories;
            try
            {
                files = Directory.GetFiles(dir);
                subdirectories = recursive ? Directory.GetDirectories(dir) : [];
            }
            catch (UnauthorizedAccessException)
            {
                continue;
            }

            Array.Sort(files, StringComparer.OrdinalIgnoreCase);
            foreach (var file in files)
                if (predicate(file))
                    yield return file;

            Array.Sort(subdirectories, StringComparer.OrdinalIgnoreCase);
            for (var i = subdirectories.Length - 1; i >= 0; i--)
            {
                var name = Path.GetFileName(subdirectories[i]);
                if (!name.StartsWith('.') && !excluded.Contains(name))
                    pending.Push(subdirectories[i]);
            }
        }
    }

    /// <summary>Writes UTF-8 text (no BOM) if it differs from the current content. Returns true if written.</summary>
    public static bool WriteIfChanged(string path, string content) => WriteIfChanged(path, content, Utf8NoBom);

    /// <summary>Writes text if it differs from the current content. Returns true if written.</summary>
    public static bool WriteIfChanged(string path, string content, Encoding encoding)
    {
        var preamble = encoding.GetPreamble();
        var body = encoding.GetBytes(content);
        var bytes = new byte[preamble.Length + body.Length];
        preamble.CopyTo(bytes, 0);
        body.CopyTo(bytes, preamble.Length);

        try
        {
            if (File.Exists(path) && File.ReadAllBytes(path).AsSpan().SequenceEqual(bytes))
                return false;

            // Write to a temporary file and move it into place, so a concurrent reader (or a parallel build of
            // another target framework) never sees a half-written file.
            var temp = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!, $".{Path.GetFileName(path)}.{Guid.NewGuid():N}.tmp");
            File.WriteAllBytes(temp, bytes);
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    File.Move(temp, path, overwrite: true);
                    return true;
                }
                catch (IOException) when (attempt < 5)
                {
                    Thread.Sleep(50 * attempt);
                }
                catch
                {
                    File.Delete(temp);
                    throw;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new CfgcException(DiagnosticCodes.IoError, $"Cannot write {path}: {ex.Message}", null, ex);
        }
    }

    /// <summary>Reads a text file, detecting its encoding from the byte order mark.</summary>
    public static (string Text, Encoding Encoding) ReadText(string path)
    {
        var bytes = File.ReadAllBytes(path);
        using var reader = new StreamReader(new MemoryStream(bytes), Utf8NoBom, detectEncodingFromByteOrderMarks: true);
        var text = reader.ReadToEnd();
        var encoding = reader.CurrentEncoding;

        // StreamReader reports UTF-8 either way; keep the BOM only if the file had one.
        if (encoding is UTF8Encoding)
            encoding = bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble) ? new UTF8Encoding(true) : Utf8NoBom;

        return (text, encoding);
    }
}
