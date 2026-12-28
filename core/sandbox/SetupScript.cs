namespace Katvera.Core;

internal sealed partial class SandboxService
{
    private const string Script = """
        $ErrorActionPreference = 'Stop'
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
                Write-Log ("Hata / Error [$label] " + $_.Exception.Message)
            }
        }
        function Start-Program($file, $arguments, $wait) {
            $options = @{ FilePath = $file; WorkingDirectory = (Split-Path -Parent $file); PassThru = $true }
            if ($arguments) { $options.ArgumentList = $arguments }
            if ($wait) { $options.Wait = $true }
            $process = Start-Process @options
            if ($wait -and $process.ExitCode -notin @(0, 3010)) { throw "Çıkış kodu / Exit code $($process.ExitCode)" }
        }
        $config = Get-Content -LiteralPath "$PSScriptRoot\setup.json" -Encoding UTF8 -Raw | ConvertFrom-Json
        if ($config.theme -ne 'system') {
            Invoke-Step 'Tema / Theme' {
                $key = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize'
                New-Item -Path $key -Force | Out-Null
                foreach ($name in 'AppsUseLightTheme','SystemUsesLightTheme') {
                    New-ItemProperty -Path $key -Name $name -Value ([int]($config.theme -eq 'light')) -PropertyType DWord -Force | Out-Null
                }
            }
        }
        foreach ($dep in $config.dependencies) {
            Invoke-Step $dep.file {
                $target = Join-Path $env:TEMP $dep.file
                Invoke-WebRequest -UseBasicParsing -Uri $dep.url -OutFile $target
                $sig = Get-AuthenticodeSignature -LiteralPath $target
                if ($sig.Status -ne 'Valid' -or $sig.SignerCertificate.Subject -notmatch '(^|,\s*)O=Microsoft Corporation(,|$)') {
                    throw 'Microsoft imzası doğrulanamadı. / Invalid Microsoft signature.'
                }
                Start-Program $target $dep.arguments $true
            }
        }
        foreach ($app in $config.apps) {
            Invoke-Step $app.name { Start-Program $app.file $app.arguments $true }
        }
        if ($config.profile) {
            Invoke-Step $config.profile.file { Start-Program $config.profile.file $config.profile.arguments $false }
        }
        """;
}
