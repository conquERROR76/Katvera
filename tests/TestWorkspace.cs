using Katvera.Core;

namespace Katvera.Tests;

internal sealed class TestWorkspace : IDisposable
{
    public string BaseDir { get; }
    public string Root { get; }
    public KatveraServices Services { get; }

    public TestWorkspace()
    {
        BaseDir = Path.Combine(Path.GetTempPath(), "KatveraTests", Guid.NewGuid().ToString("N"));
        Root = Path.Combine(BaseDir, "katvera-root");
        Directory.CreateDirectory(Root);
        Services = KatveraServices.CreateDefault(Root);
    }

    public string CreateSiblingDir(string name)
    {
        var path = Path.Combine(BaseDir, name);
        Directory.CreateDirectory(path);
        return path;
    }

    public string CreateSiblingFile(string folderName, string fileName, string content = "placeholder")
    {
        var dir = CreateSiblingDir(folderName);
        var path = Path.Combine(dir, fileName);
        File.WriteAllText(path, content);
        return path;
    }

    public string CopyHelperExecutable(string folderName = "helper-app", string exeFileName = "Cursor.exe")
    {
        var sourceDir = Path.Combine(AppContext.BaseDirectory, "HelperApp");
        if (!Directory.Exists(sourceDir))
            throw new DirectoryNotFoundException($"HelperApp output directory not found at '{sourceDir}'.");

        var destDir = CreateSiblingDir(folderName);
        foreach (var file in Directory.EnumerateFiles(sourceDir, "Cursor.*"))
        {
            var destName = Path.GetFileName(file);
            if (string.Equals(destName, "Cursor.exe", StringComparison.OrdinalIgnoreCase))
                destName = exeFileName;
            File.Copy(file, Path.Combine(destDir, destName), overwrite: true);
        }

        var exePath = Path.Combine(destDir, exeFileName);
        if (!File.Exists(exePath))
            throw new FileNotFoundException($"Helper executable not copied to '{exePath}'.");
        return exePath;
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(BaseDir))
                Directory.Delete(BaseDir, recursive: true);
        }
        catch
        {
            // Best-effort cleanup of temp test directory.
        }
    }
}
