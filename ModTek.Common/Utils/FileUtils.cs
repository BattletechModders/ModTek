using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using ModTek.Common.Globals;

namespace ModTek.Common.Utils;

internal static class FileUtils
{
    // returns the relative path relative to the game's base directory using Unix path separators
    internal static string GetRelativePath(string absolutePath)
    {
        try
        {
            return GetRealRelativePath(absolutePath, Paths.BaseDirectory).Replace(Path.DirectorySeparatorChar, '/');
        }
        catch
        {
            return absolutePath;
        }
    }

    // returns the relative path relative to basePath, including ../ for outside-base paths
    internal static string GetRealRelativePath(string absolutePath, string basePath)
    {
        basePath = Path.GetFullPath(basePath);
        var fullPath = Path.GetFullPath(absolutePath);

        // fast and quick comparison if absolutePath is below basePath
        // saves around 300ms to 100ms on big modpacks
        {
            var baseLength = basePath.Length;
            var fullLength = fullPath.Length;

            // basePath already ends with a separator
            if (baseLength > 0 && basePath[baseLength - 1] == Path.DirectorySeparatorChar)
            {
                if (fullLength > baseLength && fullPath.StartsWith(basePath, StringComparison.Ordinal))
                {
                    return fullPath[baseLength..];
                }
            }
            // basePath has no trailing separator
            else if (fullLength > baseLength + 1 && fullPath[baseLength] == Path.DirectorySeparatorChar)
            {
                if (fullPath.StartsWith(basePath, StringComparison.Ordinal))
                {
                    return fullPath[(baseLength + 1)..];
                }
            }

            if (baseLength > 0 && basePath[baseLength - 1] != Path.DirectorySeparatorChar)
            {
                basePath += Path.DirectorySeparatorChar;
            }
        }

        // slower fallback that can also make relative paths via ../
        {
            var pathUri = new Uri(fullPath, UriKind.Absolute);
            var rootUri = new Uri(basePath, UriKind.Absolute);

            var relativeUri = rootUri.MakeRelativeUri(pathUri);
            var relativePath = Uri.UnescapeDataString(relativeUri.ToString());

            return relativePath.Replace(Path.AltDirectorySeparatorChar, Path.DirectorySeparatorChar);
        }
    }

    private static readonly string[] IGNORE_LIST =
    {
        ".DS_STORE",
        "~",
        ".nomedia"
    };

    internal static bool FileIsOnDenyList(string filePath)
    {
        return IGNORE_LIST.Any(x => filePath.EndsWith(x, StringComparison.OrdinalIgnoreCase));
    }

    internal static List<string> FindFiles(string basePath, params string[] suffixes)
    {
        var query = Directory.GetFiles(basePath, "*.*", SearchOption.AllDirectories)
            .Where(path => !FileIsOnDenyList(path));
        if (suffixes != null && suffixes.Length > 0)
        {
            query = query.Where(path => suffixes.Any(p => path.EndsWith(p, StringComparison.OrdinalIgnoreCase)));
        }
        return query.ToList();
    }

    internal const string JSON_TYPE = ".json";
    private const string CSV_TYPE = ".csv";
    private const string TXT_TYPE = ".txt";

    internal static bool IsJson(string name)
    {
        return name.HasExtension(JSON_TYPE);
    }

    internal static bool IsCsv(string name)
    {
        return name.HasExtension(CSV_TYPE);
    }

    internal static bool IsTxt(string name)
    {
        return name.HasExtension(TXT_TYPE);
    }

    internal static string GetExtension(this string str)
    {
        var index = str.LastIndexOf('.');
        return index >= 0 ? str.Substring(index) : default;
    }

    internal static bool HasExtension(this string str, string ext)
    {
        var index = str.LastIndexOf('.');
        return index >= 0 && str.Substring(index).Equals(ext);
    }

    internal static bool HasStringExtension(this string str)
    {
        var ext = str.GetExtension();
        return ext != null && StringExtensions.Contains(ext);
    }

    internal static readonly string[] StringExtensions = {
        JSON_TYPE,
        CSV_TYPE,
        TXT_TYPE,
    };

    internal static void CleanDirectory(string path)
    {
        if (Directory.Exists(path))
        {
            Directory.Delete(path, true);
        }
        Directory.CreateDirectory(path);
    }

    public static void CreateParentOfPath(string path)
    {
        var fi = new FileInfo(path);
        var dir = fi.Directory;
        if (dir != null && !dir.Exists)
        {
            dir.Create();
        }
    }

    internal static StreamReader StreamReaderFromString(string s)
    {
        var stream = new MemoryStream();
        var writer = new StreamWriter(stream);
        writer.Write(s);
        writer.Flush();
        stream.Position = 0;
        return new StreamReader(stream);
    }

    internal static void RotatePath(string path, int backups)
    {
        for (var i = backups - 1; i >= 0; i--)
        {
            var pathCurrent = path + (i == 0 ? "" : "." + i);
            var pathNext = path + "." + (i + 1);
            File.Delete(pathNext);
            if (File.Exists(pathCurrent))
            {
                File.Move(pathCurrent, pathNext);
            }
        }
    }

    internal static void CreateDirectoryForFile(string filePath)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(filePath) ?? throw new Exception($"Could not find directory for {filePath}"));
    }

    internal static void SetupCleanDirectory(string path, bool recursive = false)
    {
        var di = new DirectoryInfo(path);
        if (di.Exists)
        {
            foreach (var file in di.GetFiles())
            {
                file.Delete();
            }
            if (recursive)
            {
                foreach (var dir in di.GetDirectories())
                {
                    dir.Delete(true);
                }
            }
        }
        else
        {
            di.Create();
        }
    }

    public static StreamWriter LogStream(string path)
    {
        return new StreamWriter(
            File.Open(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete),
            Encoding.UTF8,
            32 * 1024
        )
        {
            AutoFlush = true
        };
    }
}