namespace Highlr.Tests;

/// <summary>A folder for one test, gone after it.</summary>
internal sealed class Scratch : IDisposable
{
    public string Folder { get; } = Directory.CreateTempSubdirectory("highlr-test-").FullName;

    /// <summary>A path in it, as Windows writes one.</summary>
    public string At(string path) => Path.Combine(Folder, path.Replace('/', '\\'));

    /// <summary>A file in it, with its folders.</summary>
    public string Write(string path, string content = "")
    {
        var file = At(path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, content);
        return file;
    }

    public void Dispose() => Directory.Delete(Folder, true);
}
