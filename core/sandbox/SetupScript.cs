namespace Katvera.Core;

internal sealed partial class SandboxService
{
    // Used by the setup script and by the hidden preparation.
    private const string Functions = """
        function Start-Program($file, $arguments, $wait) {
            if ([IO.Path]::GetExtension($file) -eq '.msi') {
                $arguments = "/i `"$file`" $arguments".TrimEnd()
                $file = "$env:SystemRoot\System32\msiexec.exe"
            }
            $options = @{ FilePath = $file; WorkingDirectory = (Split-Path -Parent $file); PassThru = $true }
            if ($arguments) { $options.ArgumentList = $arguments }
            if (!$wait) {
                # Electron apps crash on their next log line when this script's output pipe closes.
                $options.RedirectStandardOutput = Join-Path $env:TEMP 'Katvera-app.out.log'
                $options.RedirectStandardError = Join-Path $env:TEMP 'Katvera-app.err.log'
            }
            $process = Start-Process @options
            if (!$wait) { return }
            # Start-Process -Wait also waits for background updaters the installer leaves behind.
            $null = $process.Handle
            $process.WaitForExit()
            if ($process.ExitCode -notin @(0, 3010)) { throw "Çıkış kodu / Exit code $($process.ExitCode)" }
        }
        function Test-Signature($file, $signer) {
            if (!(Test-Path -LiteralPath $file)) { return $false }
            $sig = Get-AuthenticodeSignature -LiteralPath $file
            $sig.Status -eq 'Valid' -and $sig.SignerCertificate.Subject -match ('(^|,\s*)O="?' + [regex]::Escape($signer) + '"?(,|$)')
        }
        function Test-Download($file, $signer) {
            if ($signer) { return Test-Signature $file $signer }
            # Unsigned. Katvera compared it with the publisher's SHA-256 and noted that next to the cached file.
            $note = Join-Path 'C:\Katvera\Cache' ((Split-Path -Leaf $file) + '.sha256')
            (Test-Path -LiteralPath $file) -and (Test-Path -LiteralPath $note) -and
                (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash -eq (Get-Content -LiteralPath $note -Raw).Trim()
        }
        function Disable-SmartAppControl {
            $ci = 'HKLM:\SYSTEM\CurrentControlSet\Control\CI\Policy'
            if (!(Get-ItemProperty -LiteralPath $ci -ErrorAction SilentlyContinue).VerifiedAndReputablePolicyState) { return }
            Set-ItemProperty -LiteralPath $ci -Name VerifiedAndReputablePolicyState -Value 0
            CiTool.exe --refresh --json | Out-Null
            if ($LASTEXITCODE) { throw "CiTool $LASTEXITCODE" }
        }

        """;

    private const string Script = Functions + """
        $ErrorActionPreference = 'Stop'
        # The progress bar slows downloads down in Windows PowerShell 5.
        $ProgressPreference = 'SilentlyContinue'
        $failed = $false
        if ($PSScriptRoot -ne 'C:\Katvera\Setup' -or $env:USERNAME -ne 'WDAGUtilityAccount') {
            throw 'This script must run inside Windows Sandbox.'
        }
        $log = Join-Path ([Environment]::GetFolderPath('DesktopDirectory')) 'Katvera.log'
        function Write-Log($line) {
            Write-Host $line
            Add-Content -LiteralPath $log -Value $line -Encoding UTF8
        }
        function Invoke-Step($label, [scriptblock]$action) {
            try {
                Write-Log $label
                & $action
                Write-Log 'OK'
            } catch {
                $script:failed = $true
                Write-Log ("Hata / Error [$label] " + $_.Exception.Message)
            }
        }
        $edge = "${env:ProgramFiles(x86)}\Microsoft\Edge\Application\msedge.exe"
        function Show-Text($file) {
            $editor = ($config.ready | Where-Object { $_.id -eq 'app-notepadpp' }).file
            if ($editor) {
                Start-Process $editor -ArgumentList "`"$file`""
                return
            }
            # Newer sandbox images have no Notepad. The .txt copy keeps Edge from treating scripts as downloads.
            if (Get-Command notepad.exe -ErrorAction SilentlyContinue) {
                Start-Process notepad.exe -ArgumentList "`"$file`""
                return
            }
            $view = Join-Path $env:TEMP ([IO.Path]::GetFileName($file) + '.txt')
            Copy-Item -LiteralPath $file -Destination $view -Force
            Start-Process $edge -ArgumentList '--no-first-run', "`"$view`""
        }
        $config = Get-Content -LiteralPath "$PSScriptRoot\setup.json" -Encoding UTF8 -Raw | ConvertFrom-Json
        if ($config.theme -ne 'system') {
            Invoke-Step 'Tema / Theme' {
                $key = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize'
                if (!(Test-Path -LiteralPath $key)) { New-Item -Path $key -Force | Out-Null }
                foreach ($name in 'AppsUseLightTheme','SystemUsesLightTheme') {
                    New-ItemProperty -Path $key -Name $name -Value ([int]($config.theme -eq 'light')) -PropertyType DWord -Force | Out-Null
                }
                # Tell the taskbar and open windows to repaint.
                Add-Type -Namespace Katvera -Name Native -MemberDefinition '[DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr SendMessageTimeout(IntPtr window, uint message, IntPtr wParam, string lParam, uint flags, uint timeout, out IntPtr result);'
                $result = [IntPtr]::Zero
                [void][Katvera.Native]::SendMessageTimeout([IntPtr]0xffff, 0x1A, [IntPtr]::Zero, 'ImmersiveColorSet', 2, 1000, [ref]$result)
            }
        }
        # Smart App Control stalls every MSI for about two minutes inside Windows Sandbox.
        # https://github.com/microsoft/Windows-Sandbox/issues/68
        # It cannot be turned back on for this session. The template check tells the user.
        if ($config.dependencies -or $config.apps -or $config.runsProgram) {
            Invoke-Step 'Akıllı Uygulama Denetimi kapatılıyor / Turning off Smart App Control' { Disable-SmartAppControl }
        }
        Invoke-Step 'Dosya uzantıları / File extensions' {
            Add-Type -Namespace Katvera -Name Shell -MemberDefinition @'
        [StructLayout(LayoutKind.Sequential)] public struct State { public uint Flags; public uint A, B, C; public int D, E; public uint F, G, H, I; }
        [DllImport("shell32.dll")] public static extern void SHGetSetSettings(ref State state, uint mask, bool set);
        [DllImport("shell32.dll")] public static extern void SHChangeNotify(int id, uint flags, IntPtr a, IntPtr b);
        '@
            # SSF_SHOWEXTENSIONS. Unlike a registry write, open windows and the desktop follow at once.
            $state = New-Object Katvera.Shell+State
            $state.Flags = 2
            [Katvera.Shell]::SHGetSetSettings([ref]$state, 2, $true)
        }
        if ($config.keyboards) {
            Invoke-Step 'Klavye / Keyboard' {
                $list = $null
                foreach ($keyboard in $config.keyboards) {
                    $language = $list | Where-Object { $_.InputMethodTips -like "$($keyboard.tip.Substring(0, 4)):*" } | Select-Object -First 1
                    if (!$language) {
                        $new = New-WinUserLanguageList $keyboard.language
                        $language = $new[0]
                        $language.InputMethodTips.Clear()
                        if ($list) { $list.Add($language) } else { $list = $new }
                    }
                    $language.InputMethodTips.Add($keyboard.tip)
                }
                Set-WinUserLanguageList $list -Force
            }
        }
        if ($config.ready) {
            Invoke-Step 'Hazır uygulamalar / Ready apps' {
                $shell = New-Object -ComObject WScript.Shell
                $desktop = [Environment]::GetFolderPath('DesktopDirectory')
                foreach ($app in $config.ready) {
                    if ($app.group -eq '') { continue }
                    $place = if ($app.group) { (New-Item -ItemType Directory -Path (Join-Path $desktop $app.group) -Force).FullName } else { $desktop }
                    $link = $shell.CreateShortcut((Join-Path $place "$($app.name).lnk"))
                    if ($app.web) {
                        $link.TargetPath = $edge
                        $link.Arguments = "--no-first-run --app=$($app.web)"
                    } else {
                        $link.TargetPath = $app.file
                        $link.WorkingDirectory = Split-Path -Parent $app.file
                    }
                    $link.Save()
                }
                # A newly registered app would otherwise bring up a question on the first double click.
                $policy = (New-Item 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\Explorer' -Force).PSPath
                Set-ItemProperty $policy NoNewAppAlert 1 -Type DWord
                $user = [Microsoft.Win32.Registry]::CurrentUser
                $classes = $user.CreateSubKey('Software\Classes')
                $system = [Microsoft.Win32.Registry]::LocalMachine.OpenSubKey('SOFTWARE\Classes', $true)
                foreach ($app in $config.ready) {
                    if (!$app.types) { continue }
                    $class = "Katvera.$($app.id)"
                    $command = "`"$($app.file)`" `"%1`""
                    $classes.CreateSubKey("$class\DefaultIcon").SetValue('', "`"$($app.file)`",0")
                    $classes.CreateSubKey("$class\shell\open\command").SetValue('', $command)
                    foreach ($type in $app.types) {
                        $key = $classes.CreateSubKey(".$type")
                        $key.SetValue('', $class)
                        $key.CreateSubKey('OpenWithProgids').SetValue($class, '')
                        # Windows asks which app to use while another one is registered for the type.
                        $other = $system.OpenSubKey(".$type\OpenWithProgids")
                        if ($other) {
                            $archive = "$($other.GetValueNames())" -match 'CompressedFolder|ArchiveFolder'
                            $other.Close()
                            $system.DeleteSubKeyTree($(if ($archive) { ".$type" } else { ".$type\OpenWithProgids" }), $false)
                        }
                        # Windows protects its own choice, such as Edge for PDF. Point that choice to this app instead.
                        $explorer = "Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts\.$type"
                        $made = $user.OpenSubKey("$explorer\UserChoice")
                        $choice = if ($made) { $made.GetValue('ProgId') } elseif ($type -eq 'pdf') { 'MSEdgePDF' }
                        if ($choice) { $classes.CreateSubKey("$choice\shell\open\command").SetValue('', $command) }
                        else { $user.DeleteSubKeyTree($explorer, $false) }
                    }
                }
                [Katvera.Shell]::SHChangeNotify(0x08000000, 0, [IntPtr]::Zero, [IntPtr]::Zero)
            }
            foreach ($app in $config.ready) {
                if (!$app.after) { continue }
                Invoke-Step $app.name {
                    $dir = $app.folder
                    . ([scriptblock]::Create($app.after))
                }
            }
        }
        if ($config.shared) {
            Invoke-Step 'Ortak klasörler / Shared folders' {
                $shell = New-Object -ComObject WScript.Shell
                foreach ($folder in $config.shared) {
                    $link = $shell.CreateShortcut((Join-Path ([Environment]::GetFolderPath('DesktopDirectory')) "$($folder.name).lnk"))
                    $link.TargetPath = $folder.folder
                    $link.Save()
                }
            }
        }
        foreach ($dep in $config.dependencies) {
            Invoke-Step $(if ($dep.appName) { $dep.appName } else { $dep.file }) {
                if ($dep.installedKey -and (Get-ItemProperty -LiteralPath $dep.installedKey -ErrorAction SilentlyContinue).pv) {
                    Write-Log 'Zaten kurulu / Already installed'
                    return
                }
                $target = Join-Path $env:TEMP $dep.file
                $cached = Join-Path 'C:\Katvera\Cache' $dep.file
                if (Test-Path -LiteralPath $cached) { Copy-Item -LiteralPath $cached -Destination $target }
                if (!(Test-Download $target $dep.signer) -and $dep.url) {
                    Invoke-WebRequest -UseBasicParsing -Uri $dep.url -OutFile $target
                }
                if (!(Test-Download $target $dep.signer)) {
                    throw "$($dep.signer) imzası doğrulanamadı. / Invalid $($dep.signer) signature."
                }
                Start-Program $target $dep.arguments $true
            }
        }
        foreach ($app in $config.apps) {
            Invoke-Step $app.name { Start-Program $app.file $app.arguments $true }
        }
        if ($config.persistent) {
            Invoke-Step 'Kalıcı veriler / Persistent data' {
                $data = 'C:\Katvera\Data'
                # New processes find their folders here, so the app writes to the host folder from its first start.
                $places = @{
                    'AppData' = 'Roaming'; 'Local AppData' = 'Local'; '{A520A1A4-1780-4FF6-BD18-167343C5AF16}' = 'LocalLow'
                    'Personal' = 'Documents'; '{374DE290-123F-4565-9164-39C4925E467B}' = 'Downloads'
                }
                $key = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders'
                foreach ($place in $places.GetEnumerator()) {
                    $folder = (New-Item -ItemType Directory -Path "$data\$($place.Value)" -Force).FullName
                    New-ItemProperty -Path $key -Name $place.Key -Value $folder -PropertyType ExpandString -Force | Out-Null
                }
                $env:APPDATA = "$data\Roaming"
                $env:LOCALAPPDATA = "$data\Local"
                $registry = (New-Item -ItemType Directory -Path "$data\Registry" -Force).FullName
                foreach ($file in Get-ChildItem $registry -Filter *.reg) { cmd.exe /c "reg.exe import `"$($file.FullName)`" >nul 2>&1" }
                # Windows Sandbox closes without a warning, so save the app's registry settings all the time.
                $save = @'
        $saved = @{}
        while ($true) {
            foreach ($key in Get-ChildItem HKCU:\Software -ErrorAction SilentlyContinue) {
                if ($key.PSChildName -in 'Microsoft','Classes','Policies','Wow6432Node','RegisteredApplications') { continue }
                $name = $key.PSChildName -replace '[\\/:*?"<>|]', '_'
                $temp = Join-Path $env:TEMP "$name.reg"
                reg.exe export "HKCU\Software\$($key.PSChildName)" $temp /y 2>&1 | Out-Null
                $hash = (Get-FileHash -LiteralPath $temp).Hash
                if ($saved[$name] -eq $hash) { continue }
                Copy-Item -LiteralPath $temp -Destination "C:\Katvera\Data\Registry\$name.new" -Force
                Move-Item -LiteralPath "C:\Katvera\Data\Registry\$name.new" -Destination "C:\Katvera\Data\Registry\$name.reg" -Force
                $saved[$name] = $hash
            }
            Start-Sleep -Seconds 10
        }
        '@
                $file = Join-Path $env:TEMP 'Katvera-save.ps1'
                Set-Content -LiteralPath $file -Value $save -Encoding UTF8
                Start-Process powershell.exe -WindowStyle Hidden -ArgumentList '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$file`""
            }
        }
        if ($config.profile) {
            Invoke-Step $config.profile.file { Start-Program $config.profile.file $config.profile.arguments $false }
        }
        if ($config.openFile) {
            Invoke-Step $config.openFile {
                $copy = Join-Path ([Environment]::GetFolderPath('DesktopDirectory')) $config.openFile
                Copy-Item -LiteralPath (Join-Path 'C:\Katvera\File' $config.openFile) -Destination $copy -Recurse
                if ($config.isFolder) {
                    Start-Process explorer.exe -ArgumentList "`"$copy`""
                    return
                }
                # The sandbox image has no app registered for most file types.
                $type = [IO.Path]::GetExtension($copy).TrimStart('.').ToLowerInvariant()
                if ($type -in $config.ready.types) {
                    Invoke-Item -LiteralPath $copy
                } elseif ($type -in 'txt','log','csv','json','xml','md','ini','cfg','yml','yaml','ps1','bat','cmd','vbs','js','reg') {
                    Show-Text $copy
                } elseif ($type -in 'pdf','htm','html','svg','png','jpg','jpeg','gif','webp','bmp','mp3','mp4','webm' -and (Test-Path -LiteralPath $edge)) {
                    Start-Process $edge -ArgumentList '--no-first-run', "`"$copy`""
                } else {
                    Invoke-Item -LiteralPath $copy
                }
            }
        }
        if ($failed) { Show-Text $log }
        """;
}
