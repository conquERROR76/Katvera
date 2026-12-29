using System.Management;

namespace Katvera.Core;

internal sealed class ProfileStore(KatveraPaths paths) : IProfileStore
{
    // Desktop shortcuts run a second Katvera process on the same file.
    private readonly string gate = @"Local\Katvera-profiles-" + Convert.ToHexString(
        System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(paths.Root.ToUpperInvariant())))[..32];

    private sealed class Held(Mutex mutex) : IDisposable
    {
        public void Dispose()
        {
            mutex.ReleaseMutex();
            mutex.Dispose();
        }
    }

    private Held Enter()
    {
        var mutex = new Mutex(false, gate);
        try { mutex.WaitOne(); }
        catch (AbandonedMutexException) { } // The other process died. The file is replaced atomically, so it is intact.
        return new(mutex);
    }

    /// <summary>Changes only the launch time, so edits made meanwhile survive.</summary>
    internal void MarkLaunched(CloneProfile profile)
    {
        using (Enter())
            Save((GetAll().FirstOrDefault(p => p.Id == profile.Id) ?? profile) with { LastLaunchedAt = DateTimeOffset.Now });
    }

    /// <summary>Stores the new path only for a profile that is saved.</summary>
    internal CloneProfile MarkMoved(CloneProfile profile, string executable)
    {
        using (Enter())
            if (GetAll().FirstOrDefault(p => p.Id == profile.Id) is { } saved) Save(saved with { ExecutablePath = executable });
        return profile with { ExecutablePath = executable };
    }

    public IReadOnlyList<CloneProfile> GetAll()
    {
        using (Enter())
            return JsonStore.Load<List<CloneProfile>>(paths.ProfilesFile,
                list => list.All(p => p != null && p.ExtraArguments.All(a => a != null))) ?? [];
    }

    public void Save(CloneProfile profile)
    {
        using (Enter())
        {
            var profiles = GetAll().ToList();
            int i = profiles.FindIndex(p => p.Id == profile.Id);
            if (i < 0) profiles.Add(profile);
            else profiles[i] = profile;
            JsonStore.Write(paths.ProfilesFile, profiles);
        }
    }

    public void Remove(Guid id, bool deleteData)
    {
        using (Enter())
        {
            var profiles = GetAll().ToList();
            if (profiles.RemoveAll(p => p.Id == id) == 0) return;
            if (deleteData)
            {
                var folder = paths.ProfileData(id);
                EnsureSafe(folder);
                if (Running([id], default).Contains(id))
                    throw new InvalidOperationException("Önce çalışan profili kapatın.").WithText("Önce çalışan profili kapatın.", "Close the running profile first.");
                if (Directory.Exists(folder)) RecycleBin.Move(folder);
                if (Directory.Exists(paths.SandboxRun(id))) RecycleBin.Move(paths.SandboxRun(id));
            }
            JsonStore.Write(paths.ProfilesFile, profiles);
        }
    }

    internal void EnsureSafe(string folder)
    {
        var parent = Path.GetFullPath(Path.Combine(paths.Root, "profiles"));
        var directory = new DirectoryInfo(folder);
        if (!string.Equals(directory.Parent?.FullName, parent, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Geçersiz profil yolu.").WithText("Geçersiz profil yolu.", "Invalid profile path.");
        for (var current = directory; current != null; current = current.Parent)
            if (current.LinkTarget != null || current.Exists && current.Attributes.HasFlag(FileAttributes.ReparsePoint))
                throw new InvalidOperationException("Bağlantı içeren profil yolu kullanılamaz.").WithText("Bağlantı içeren profil yolu kullanılamaz.", "Profile paths cannot contain reparse points.");
    }

    internal IReadOnlySet<Guid> Running(IEnumerable<Guid> ids, CancellationToken token)
    {
        var folders = ids.Distinct().ToDictionary(id => id,
            id => new[] { paths.ProfileData(id), paths.SandboxRun(id) });
        HashSet<Guid> running = [];
        if (folders.Count == 0) return running;
        using var query = new ManagementObjectSearcher("SELECT CommandLine FROM Win32_Process WHERE CommandLine IS NOT NULL");
        using var results = query.Get();
        foreach (ManagementBaseObject process in results)
        {
            using (process)
            {
                token.ThrowIfCancellationRequested();
                if (process["CommandLine"] is not string command) continue;
                foreach (var pair in folders)
                    if (pair.Value.Any(folder => command.Contains(folder, StringComparison.OrdinalIgnoreCase))) running.Add(pair.Key);
            }
        }
        return running;
    }
}
