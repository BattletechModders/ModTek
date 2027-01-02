namespace ModTek.Features.Manifest.MDD;

internal sealed class DataAddendumFile
{
    internal string ModName { get; }
    internal string Name { get; }
    internal string FilePath { get; }
    internal FileVersionTuple Version { get; }

    internal DataAddendumFile(string modName, string name, string filePath, FileVersionTuple version)
    {
        ModName = modName;
        Name = name;
        FilePath = filePath;
        Version = version;
    }
}
