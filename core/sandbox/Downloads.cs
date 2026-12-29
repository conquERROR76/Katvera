using System.Text.RegularExpressions;

namespace Katvera.Core;

/// <summary>What Katvera can install in a sandbox. Always the publisher's own download, checked by signature or by the published SHA-256.</summary>
internal sealed partial class SandboxService
{
    /// <summary>Signer is null when the publisher does not sign. Then Latest must deliver a "sha" group.</summary>
    private sealed record Download(string File, string? Url, string Arguments, string? InstalledKey = null, string? Signer = "Microsoft Corporation")
    {
        /// <summary>Set for everything that the user can pick as a ready app.</summary>
        public string? AppName { get; init; }
        /// <summary>Installed folder inside the sandbox, and the file in it that proves the copy is complete.</summary>
        public string? Folder { get; init; }
        public string? Program { get; init; }
        /// <summary>Desktop folder for the shortcut. Empty means no shortcut at all.</summary>
        public string? Group { get; init; }
        /// <summary>File types that this app opens on double click.</summary>
        public string[] Types { get; init; } = [];
        /// <summary>PowerShell that copies the files instead of Folder. $out is the target and $file the download.</summary>
        public string? Take { get; init; }
        /// <summary>PowerShell that runs in every sandbox. $dir is the read-only app folder.</summary>
        public string? After { get; init; }
        /// <summary>A web app needs no files. It opens in its own Edge window.</summary>
        public string? Web { get; init; }
        /// <summary>A single program without an installer.</summary>
        public bool Portable { get; init; }
        [System.Text.Json.Serialization.JsonIgnore] public Latest? Latest { get; init; }
    }

    /// <summary>Finds the newest version on a publisher's page. Url may use the groups of Pattern.</summary>
    public sealed record Latest(string Page, string Pattern, string Url)
    {
        /// <summary>The highest version wins when the first group is one. Otherwise the first match.</summary>
        public (string Url, string? Sha256)? Find(string page)
        {
            var matches = Regex.Matches(page, Pattern, RegexOptions.IgnoreCase, TimeSpan.FromSeconds(5));
            var match = matches.OrderByDescending(m => Version.TryParse(m.Groups[1].Value, out var v) ? v : new Version(0, 0)).FirstOrDefault();
            if (match == null) return null;
            return (match.Result(Url), match.Groups["sha"] is { Success: true } sha ? sha.Value : null);
        }
    }

    private static string CopyRuntime(string system) => $$"""
        Get-ChildItem "$env:SystemRoot\{{system}}\*" -Include msvcp140*.dll,vcruntime140*.dll,concrt140.dll,vccorlib140.dll,vcamp140.dll,vcomp140.dll,mfc140*.dll,mfcm140*.dll |
            Copy-Item -Destination $out
        """;

    // Setups look in the registry before they install the runtime again.
    private static string UseRuntime(string system, string cpu) => $$"""
        Get-ChildItem "$dir\*.dll" | Where-Object { !(Test-Path "$env:SystemRoot\{{system}}\$($_.Name)") } | Copy-Item -Destination "$env:SystemRoot\{{system}}"
        $v = (Get-Item "$dir\vcruntime140.dll").VersionInfo
        foreach ($root in 'HKLM:\SOFTWARE','HKLM:\SOFTWARE\WOW6432Node') {
            $key = (New-Item "$root\Microsoft\VisualStudio\14.0\VC\Runtimes\{{cpu}}" -Force).PSPath
            Set-ItemProperty $key Version "v$($v.FileMajorPart).$($v.FileMinorPart).$($v.FileBuildPart).00"
            foreach ($pair in @(('Installed',1),('Major',$v.FileMajorPart),('Minor',$v.FileMinorPart),('Bld',$v.FileBuildPart),('Rbld',0))) {
                New-ItemProperty $key $pair[0] -Value $pair[1] -PropertyType DWord -Force | Out-Null
            }
        }
        """;

    // https://learn.microsoft.com/dotnet/core/install/how-to-detect-installed-versions
    private const string UseDotNet = """
        foreach ($root in 'HKLM:\SOFTWARE','HKLM:\SOFTWARE\WOW6432Node') {
            $key = (New-Item "$root\dotnet\Setup\InstalledVersions\x64" -Force).PSPath
            Set-ItemProperty $key InstallLocation "$dir\"
        }
        [Environment]::SetEnvironmentVariable('DOTNET_ROOT', $dir, 'User')
        $env:DOTNET_ROOT = $dir
        if (!(Test-Path "$env:ProgramFiles\dotnet")) { New-Item -ItemType SymbolicLink -Path "$env:ProgramFiles\dotnet" -Target $dir | Out-Null }
        """;

    private static Download Sysinternals(string file, string name) => new(file, "https://live.sysinternals.com/" + file, "")
    {
        AppName = name, Program = file, Group = "Sysinternals", Portable = true,
        Take = "Copy-Item -LiteralPath $file -Destination $out",
        After = "New-Item 'HKCU:\\Software\\Sysinternals' -Force:$false -ErrorAction SilentlyContinue | Out-Null; Set-ItemProperty 'HKCU:\\Software\\Sysinternals' EulaAccepted 1 -Type DWord"
    };

    private static Latest GitHub(string repository, string asset) =>
        new($"https://api.github.com/repos/{repository}/releases/latest", asset, "$1");

    private static readonly Dictionary<string, Download> Downloads = new()
    {
        ["dotnet-desktop-8"] = new("windowsdesktop-runtime-8-win-x64.exe", "https://aka.ms/dotnet/8.0/windowsdesktop-runtime-win-x64.exe", "/install /quiet /norestart"),
        ["webview2"] = new("MicrosoftEdgeWebview2Setup.exe", "https://go.microsoft.com/fwlink/p/?LinkId=2124703", "/silent /install",
            @"HKLM:\SOFTWARE\WOW6432Node\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}"),
        ["app-chrome"] = new("ChromeSetup.msi", "https://dl.google.com/dl/chrome/install/googlechromestandaloneenterprise64.msi", "/qn /norestart", Signer: "Google LLC")
        {
            AppName = "Google Chrome", Folder = @"%ProgramFiles%\Google\Chrome\Application", Program = "chrome.exe"
        },
        ["app-firefox"] = new("FirefoxSetup.exe", "https://download.mozilla.org/?product=firefox-latest-ssl&os=win64&lang=tr", "/S", Signer: "Mozilla Corporation")
        {
            AppName = "Mozilla Firefox", Folder = @"%ProgramFiles%\Mozilla Firefox", Program = "firefox.exe"
        },
        // WhatsApp ships only through the Store, which a sandbox does not have.
        ["app-whatsapp"] = new("", null, "") { AppName = "WhatsApp", Web = "https://web.whatsapp.com/" },
        ["app-telegram"] = new("TelegramSetup.exe", "https://telegram.org/dl/desktop/win64", "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART", Signer: "Telegram FZ-LLC")
        {
            AppName = "Telegram Desktop", Folder = @"%APPDATA%\Telegram Desktop", Program = "Telegram.exe"
        },
        ["app-vlc"] = new("VlcSetup.exe", null, "/L=1055 /S", Signer: "VideoLAN")
        {
            AppName = "VLC", Folder = @"%ProgramFiles%\VideoLAN\VLC", Program = "vlc.exe",
            Types = ["mp4", "mkv", "avi", "mov", "wmv", "webm", "m4v", "mpg", "mpeg", "flv", "ts", "mp3", "flac", "wav", "ogg", "m4a", "aac", "opus", "wma"],
            Latest = new("https://get.videolan.org/vlc/last/win64/", @"vlc-([\d.]+)-win64\.exe", "https://get.videolan.org/vlc/last/win64/$0")
        },
        ["app-klite"] = new("KLiteSetup.exe", null, "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART", Signer: null)
        {
            AppName = "K-Lite Codec Pack (MPC-HC)", Folder = @"%ProgramFiles(x86)%\K-Lite Codec Pack", Program = @"MPC-HC64\mpc-hc64.exe",
            After = """
                foreach ($filter in Get-ChildItem "$dir\MPC-HC64\LAVFilters64\*.ax","$dir\Filters\LAV\*.ax" -ErrorAction SilentlyContinue) {
                    Start-Process regsvr32.exe -ArgumentList '/s', "`"$($filter.FullName)`""
                }
                """,
            Latest = new("https://www.codecguide.com/download_k-lite_codec_pack_standard.htm",
                @"href=""(https://files\d\.codecguide\.com/[^""]+_Standard\.exe)""[\s\S]*?SHA256</b>:\s*(?<sha>[0-9a-f]{64})", "$1")
        },
        ["dotnet-desktop-10"] = new("windowsdesktop-runtime-10-win-x64.exe", "https://aka.ms/dotnet/10.0/windowsdesktop-runtime-win-x64.exe", "/install /quiet /norestart")
        {
            AppName = ".NET Desktop Runtime 10", Folder = @"%ProgramFiles%\dotnet", Program = "dotnet.exe", Group = "", After = UseDotNet
        },
        ["app-notepadpp"] = new("NotepadPlusPlusSetup.exe", null, "/S", Signer: "NOTEPAD++")
        {
            AppName = "Notepad++", Folder = @"%ProgramFiles%\Notepad++", Program = "notepad++.exe",
            Types = ["txt", "log", "json", "xml", "md", "ini", "cfg", "conf", "yml", "yaml"],
            Latest = GitHub("notepad-plus-plus/notepad-plus-plus", @"""browser_download_url"":\s*""([^""]+\.Installer\.x64\.exe)""")
        },
        ["app-irfanview"] = new("IrfanViewSetup.exe", null, "/silent /desktop=0 /group=0 /allusers=1 /assoc=0", Signer: "Irfan Skiljan")
        {
            AppName = "IrfanView", Folder = @"%ProgramFiles%\IrfanView", Program = "i_view64.exe",
            Types = ["jpg", "jpeg", "png", "gif", "bmp", "tif", "tiff", "webp", "ico"],
            // The publisher's page names this mirror and the checksum.
            Latest = new("https://www.irfanview.com/64bit.htm", @"SHA-256 checksum:\s*(?<sha>[0-9a-f]{64})[\s\S]*?/iview(\d+)_x64\.zip",
                "https://download.fileforum.com/download/967963863-1/iview$1_x64_setup.exe")
        },
        ["app-libreoffice"] = new("LibreOffice.msi", null, "/qn /norestart REGISTER_NO_MSO_TYPES=1 ISCHECKFORPRODUCTUPDATES=0", Signer: "The Document Foundation")
        {
            AppName = "LibreOffice", Folder = @"%ProgramFiles%\LibreOffice", Program = @"program\soffice.exe",
            Types = ["doc", "docx", "docm", "rtf", "odt", "xls", "xlsx", "xlsm", "ods", "csv", "ppt", "pptx", "pptm", "odp"],
            Latest = new("https://download.documentfoundation.org/libreoffice/stable/", @"href=""(\d[\d.]+)/""",
                "https://download.documentfoundation.org/libreoffice/stable/$1/win/x86_64/LibreOffice_$1_Win_x86-64.msi")
        },
        ["app-pdfxchange"] = new("PdfXChangeEditor.msi", "https://www.pdf-xchange.com/EditorV10.x64.msi", "/qn /norestart", Signer: "TRACKER SOFTWARE PRODUCTS (CANADA) LIMITED")
        {
            AppName = "PDF-XChange Editor", Folder = @"%ProgramFiles%\Tracker Software\PDF Editor", Program = "PDFXEdit.exe", Types = ["pdf"]
        },
        ["app-7zip"] = new("7ZipSetup.exe", null, "/S", Signer: null)
        {
            AppName = "7-Zip", Folder = @"%ProgramFiles%\7-Zip", Program = "7zFM.exe",
            Types = ["zip", "7z", "rar", "tar", "gz", "bz2", "xz", "tgz", "cab"],
            Latest = GitHub("ip7z/7zip", @"""name"":\s*""7z\d+-x64\.exe""[\s\S]*?""digest"":\s*""sha256:(?<sha>[0-9a-f]{64})""[\s\S]*?""browser_download_url"":\s*""([^""]+)""")
        },
        ["vcredist-x64"] = new("VC_redist.x64.exe", "https://aka.ms/vs/17/release/vc_redist.x64.exe", "/install /quiet /norestart")
        {
            AppName = "Visual C++ 2015+ x64", Program = "vcruntime140.dll", Group = "", Take = CopyRuntime("System32"), After = UseRuntime("System32", "x64")
        },
        ["vcredist-x86"] = new("VC_redist.x86.exe", "https://aka.ms/vs/17/release/vc_redist.x86.exe", "/install /quiet /norestart")
        {
            AppName = "Visual C++ 2015+ x86", Program = "vcruntime140.dll", Group = "", Take = CopyRuntime("SysWOW64"), After = UseRuntime("SysWOW64", "x86")
        },
        ["app-procexp"] = Sysinternals("procexp64.exe", "Process Explorer"),
        ["app-autoruns"] = Sysinternals("Autoruns64.exe", "Autoruns"),
        ["app-tcpview"] = Sysinternals("tcpview64.exe", "TCPView"),
        ["app-procmon"] = Sysinternals("Procmon64.exe", "Process Monitor"),
        ["app-vscode"] = new("VSCodeSetup.exe", "https://code.visualstudio.com/sha/download?build=stable&os=win32-x64",
            "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /MERGETASKS=desktopicon,!runcode")
        {
            AppName = "Visual Studio Code", Folder = @"%ProgramFiles%\Microsoft VS Code", Program = "Code.exe"
        }
    };
}
