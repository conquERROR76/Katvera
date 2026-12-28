using System.Collections;
using System.Text.Json;

string? profileDir = null;
foreach (var arg in args)
{
    const string prefix = "--user-data-dir=";
    if (arg.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        profileDir = arg[prefix.Length..];
}

var reportFile = Environment.GetEnvironmentVariable("KATVERA_TEST_REPORT_FILE");
if (string.IsNullOrWhiteSpace(reportFile) && !string.IsNullOrWhiteSpace(profileDir))
    reportFile = Path.Combine(profileDir, "helper-report.json");

if (!string.IsNullOrWhiteSpace(reportFile))
{
    var dir = Path.GetDirectoryName(reportFile);
    if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

    var env = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    foreach (DictionaryEntry entry in Environment.GetEnvironmentVariables())
        if (entry.Key is string key && entry.Value is string value)
            env[key] = value;

    var payload = new
    {
        Pid = Environment.ProcessId,
        Args = args,
        Environment = env
    };

    var tempFile = reportFile + "." + Environment.ProcessId + ".tmp";
    File.WriteAllText(tempFile, JsonSerializer.Serialize(payload));
    File.Move(tempFile, reportFile, overwrite: true);
}

Thread.Sleep(TimeSpan.FromSeconds(60));
