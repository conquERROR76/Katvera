namespace Katvera.Core;

internal sealed class MethodAdvisor(ICompatibilityCatalog catalog, ISandboxService sandbox) : IMethodAdvisor
{
    public MethodRecommendation Recommend(string executablePath)
    {
        var entry = catalog.FindByExecutable(executablePath);
        var light = entry is { LightProfileArguments.Count: > 0, LightProfileStatus: not (CompatibilityStatus.Unsupported or CompatibilityStatus.Unknown) };
        var shared = entry?.SharesSignIn == true;
        var availability = sandbox.CheckAvailability();
        var ready = availability.State == SandboxState.Ready;
        LocalizedText? uncertainty = shared
            ? new("Oturum bilgileri profiller arasında paylaşılır. Hafif klon hesapları ayırmaz.", "Sign-in data is shared. Light profiles do not separate accounts.")
            : entry?.LightProfileStatus != CompatibilityStatus.Verified
                ? new("Bu uygulamada hesapların ayrı kalacağı doğrulanmadı.", "Account separation has not been verified for this app.")
                : null;
        LocalizedText reason = !light
            ? new("Bu uygulama için kullanılabilir bir profil komutu yok.", "No usable profile arguments are available for this app.")
            : uncertainty ?? new("Ayrı veri klasörü kullanır. Güvenlik sınırı sağlamaz.", "Uses a separate data folder. This provides no security boundary.");
        IsolationMethod? choice = light && !shared ? IsolationMethod.LightProfile : ready ? IsolationMethod.WindowsSandbox : null;
        return new(choice, entry, choice switch
        {
            IsolationMethod.LightProfile => reason,
            IsolationMethod.WindowsSandbox => availability.Message,
            _ => new($"Uygun yöntem Windows Sandbox, ancak şu an kullanılamıyor. {availability.Message.Tr}", $"Windows Sandbox would fit, but it is unavailable now. {availability.Message.En}")
        }, uncertainty,
        [
            new(IsolationMethod.LightProfile, light, true, reason),
            new(IsolationMethod.IsolatedClone, false, false, new("İzole klon için henüz bir altyapı seçilmedi.", "No backend has been chosen for isolated clones yet.")),
            new(IsolationMethod.WindowsSandbox, ready, false, availability.Message)
        ]);
    }
}
