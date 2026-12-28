using Katvera.Core;

namespace Katvera.Tests;

public sealed class RecycleBinTests
{
    [Fact]
    [Trait("Category", "RecycleBin")]
    public void Remove_WithDeleteDataTrue_RemovesProfileDirectoryFromDiskViaRecycleBin()
    {
        using var ws = new TestWorkspace();
        var profile = new CloneProfile
        {
            Id = Guid.NewGuid(),
            Name = "Recycle Test",
            AppName = "Cursor",
            ExecutablePath = @"C:\Fake\Cursor.exe",
            Method = IsolationMethod.LightProfile
        };

        ws.Services.Profiles.Save(profile);

        var profileDir = ws.Services.Paths.ProfileData(profile.Id);
        Directory.CreateDirectory(profileDir);
        File.WriteAllText(Path.Combine(profileDir, "sample.txt"), "katvera recycle bin test");
        Assert.True(Directory.Exists(profileDir));

        ws.Services.Profiles.Remove(profile.Id, deleteData: true);

        Assert.DoesNotContain(ws.Services.Profiles.GetAll(), p => p.Id == profile.Id);
        Assert.False(Directory.Exists(profileDir));
    }
}
