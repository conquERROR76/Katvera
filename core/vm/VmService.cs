using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace Katvera.Core;

internal sealed class VmService : IVmService
{
    private static string Viewer => Path.Combine(Environment.SystemDirectory, "vmconnect.exe");
    private static string PowerShell => Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");

    internal static string MachineName(Guid id) => "Katvera-" + id.ToString("N");

    public SandboxAvailability CheckAvailability() => File.Exists(Viewer)
        ? new(SandboxState.Ready, new("Hyper-V hazır. Oturum kapanınca korunur.", "Hyper-V is ready. The session is kept."))
        : new(SandboxState.NotInstalled, new("Hyper-V kurulu değil. Windows Özellikleri'nden Hyper-V'yi etkinleştirip bilgisayarı yeniden başlatın.",
            "Hyper-V is not installed. Turn it on in Windows Features, then restart your PC."));

    public LaunchResult Create(CloneProfile profile, VmOptions options)
    {
        if (!Path.IsPathFullyQualified(options.IsoPath) || !File.Exists(options.IsoPath)
            || !Path.GetExtension(options.IsoPath).Equals(".iso", StringComparison.OrdinalIgnoreCase))
            return new(false, new("Windows kurulum dosyasını (.iso) seçin.", "Choose a Windows setup image (.iso)."));
        if (options.MemoryInMB is < 4096 or > 262144 || options.DiskInGB is < 64 or > 2048
            || options.CpuCount < 2 || options.CpuCount > Environment.ProcessorCount)
            return new(false, new("Windows 11 en az 4096 MB bellek, 64 GB disk ve 2 çekirdek ister.", "Windows 11 needs at least 4096 MB memory, a 64 GB disk and 2 cores."));
        return Elevated(CreateScript(profile.Id, options));
    }

    public LaunchResult Open(CloneProfile profile) => Elevated(OpenScript(profile.Id));
    public LaunchResult Checkpoint(CloneProfile profile) => Elevated(CheckpointScript(profile.Id));
    public LaunchResult Revert(CloneProfile profile) => Elevated(RevertScript(profile.Id));
    public LaunchResult Delete(CloneProfile profile) => Elevated(DeleteScript(profile.Id));

    private static string Quote(string text) => "'" + text.Replace("'", "''").Replace("\u2018", "\u2018\u2018").Replace("\u2019", "\u2019\u2019")
        .Replace("\u201A", "\u201A\u201A").Replace("\u201B", "\u201B\u201B") + "'";

    // The note proves that Katvera made the machine, so another one with this name is never touched.
    private static string Find(Guid id) => $$"""
        $name = {{Quote(MachineName(id))}}
        $vm = Get-VM -Name $name -ErrorAction SilentlyContinue | Where-Object { $_.Notes -eq $name }
        if (!$vm) { throw 'Sanal makine bulunamadı. / Virtual machine not found.' }

        """;

    internal static string CreateScript(Guid id, VmOptions o) => $$"""
        $name = {{Quote(MachineName(id))}}
        $iso = {{Quote(o.IsoPath)}}
        if (Get-VM -Name $name -ErrorAction SilentlyContinue) { throw 'Bu sanal makine zaten var. / This virtual machine already exists.' }
        $folder = Join-Path (Get-VMHost).VirtualHardDiskPath $name
        if (Test-Path -LiteralPath $folder) { throw "Klasör zaten var / Folder already exists: $folder" }
        $vm = $null
        try {
            New-Item -ItemType Directory -Path $folder | Out-Null
            $vm = New-VM -Name $name -Generation 2 -MemoryStartupBytes {{o.MemoryInMB}}MB -NewVHDPath (Join-Path $folder 'disk.vhdx') -NewVHDSizeBytes {{o.DiskInGB}}GB
            Set-VM -VM $vm -Notes $name -ProcessorCount {{o.CpuCount}} -AutomaticCheckpointsEnabled $false -CheckpointType Standard -AutomaticStartAction Nothing
            {{(o.Networking ? "Get-VMSwitch -Name 'Default Switch' -ErrorAction Stop | ForEach-Object { Connect-VMNetworkAdapter -VMName $name -SwitchName $_.Name }" : "Remove-VMNetworkAdapter -VMName $name")}}
            Set-VMKeyProtector -VMName $name -NewLocalKeyProtector
            Enable-VMTPM -VMName $name
            $dvd = Add-VMDvdDrive -VMName $name -Path $iso -Passthru
            Set-VMFirmware -VMName $name -FirstBootDevice $dvd
        } catch {
            # Only what this run created.
            if ($vm) { Remove-VM -VM $vm -Force }
            Remove-Item -LiteralPath $folder -Recurse -Force -ErrorAction SilentlyContinue
            throw
        }
        """;

    internal static string OpenScript(Guid id) => Find(id) + """
        # The screen comes first. Windows setup waits only a few seconds for a key press.
        Start-Process -FilePath "$env:SystemRoot\System32\vmconnect.exe" -ArgumentList 'localhost', $name
        if ($vm.State -ne 'Running') { Start-Sleep -Seconds 3; Start-VM -VM $vm }
        """;

    internal static string CheckpointScript(Guid id) => Find(id) +
        "Checkpoint-VM -VM $vm -SnapshotName ('Katvera ' + (Get-Date -Format 'yyyy-MM-dd HH.mm.ss'))";

    internal static string RevertScript(Guid id) => Find(id) + """
        $last = Get-VMSnapshot -VM $vm | Sort-Object CreationTime | Select-Object -Last 1
        if (!$last) { throw 'Henüz anlık görüntü yok. / There is no checkpoint yet.' }
        Restore-VMSnapshot -VMSnapshot $last -Confirm:$false
        """;

    internal static string DeleteScript(Guid id) => Find(id) + """
        $folder = Join-Path (Get-VMHost).VirtualHardDiskPath $name
        if ($vm.State -ne 'Off') { Stop-VM -VM $vm -TurnOff -Force }
        Get-VMSnapshot -VM $vm | Remove-VMSnapshot
        while ((Get-VM -Name $name).Status -match 'Merg|Birleş') { Start-Sleep -Milliseconds 500 }
        Remove-VM -VM $vm -Force
        if (Test-Path -LiteralPath $folder) { Remove-Item -LiteralPath $folder -Recurse -Force }
        """;

    /// <summary>The elevated process cannot return text, so it shows its own error.</summary>
    internal static string Wrap(string script) => $$"""
        $ErrorActionPreference = 'Stop'
        $ProgressPreference = 'SilentlyContinue'
        try {
        {{script}}
        } catch {
            Add-Type -AssemblyName System.Windows.Forms
            [void][System.Windows.Forms.MessageBox]::Show($_.Exception.Message, 'Katvera', 'OK', 'Error')
            exit 1
        }
        exit 0
        """;

    private LaunchResult Elevated(string script)
    {
        var status = CheckAvailability();
        if (status.State != SandboxState.Ready) return new(false, status.Message);
        try
        {
            // Encoded on the command line. A script file could be swapped before it runs as administrator.
            using var process = Process.Start(new ProcessStartInfo(PowerShell)
            {
                UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden,
                Arguments = "-NoProfile -NonInteractive -WindowStyle Hidden -EncodedCommand " + Convert.ToBase64String(Encoding.Unicode.GetBytes(Wrap(script)))
            });
            if (process == null) return new(false, new("Hyper-V işlemi başlatılamadı.", "Could not start the Hyper-V operation."));
            process.WaitForExit();
            return process.ExitCode == 0 ? new(true) : new(false, new("Hyper-V işlemi tamamlanamadı.", "The Hyper-V operation did not complete."));
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            return new(false, new("Yönetici onayı verilmedi. Hyper-V bu onay olmadan çalışmaz.", "Administrator approval was declined. Hyper-V needs it."));
        }
    }
}
