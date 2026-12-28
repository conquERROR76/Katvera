namespace Katvera.Core;

public sealed partial class KatveraServices
{
    public static KatveraServices CreateDefault(string? root = null)
    {
        var paths = new KatveraPaths(root);
        var settings = new SettingsStore(paths);
        var profiles = new ProfileStore(paths);
        var catalog = new CompatibilityCatalog();
        var sandbox = new SandboxService(paths);
        var templates = new TemplateStore(paths, sandbox);
        var advisor = new MethodAdvisor(catalog, sandbox);
        return new()
        {
            Paths = paths, Settings = settings, Profiles = profiles, Compatibility = catalog,
            Sandbox = sandbox, Templates = templates, Advisor = advisor,
            Launcher = new ProfileLauncher(paths, settings, profiles, advisor, sandbox, templates)
        };
    }
}
