namespace Katvera.Core;

internal sealed class MethodAdvisor(ICompatibilityCatalog catalog, ISandboxService sandbox, IVmService machines) : IMethodAdvisor
{
    public MethodRecommendation Recommend(string executablePath)
    {
        var entry = catalog.FindByExecutable(executablePath);
        var light = entry is { LightProfileArguments.Count: > 0, LightProfileStatus: not (CompatibilityStatus.Unsupported or CompatibilityStatus.Unknown) };
        var shared = entry?.SharesSignIn == true;
        var vm = machines.CheckAvailability();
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
        // An unknown app keeps its data only in the persistent sandbox.
        IsolationMethod? choice = light && !shared ? IsolationMethod.LightProfile
            : !ready ? null : entry == null ? IsolationMethod.IsolatedClone : IsolationMethod.WindowsSandbox;
        var persistent = !ready ? availability.Message : new LocalizedText(
            "Uygulama sandbox'ta çalışır, ayarları ve verileri kapanınca silinmez. Oturumunu Windows'un anahtarıyla saklayan uygulamalar her açılışta yeniden giriş ister.",
            "The app runs in a sandbox, and its settings and data survive closing. Apps that protect their sign-in with a Windows key ask you to sign in each time.");
        return new(choice, entry, choice switch
        {
            IsolationMethod.LightProfile => reason,
            IsolationMethod.IsolatedClone => persistent,
            IsolationMethod.WindowsSandbox => availability.Message,
            _ => new($"Uygun yöntem Windows Sandbox, ancak şu an kullanılamıyor. {availability.Message.Tr}", $"Windows Sandbox would fit, but it is unavailable now. {availability.Message.En}")
        }, uncertainty,
        [
            new(IsolationMethod.LightProfile, light, true, reason),
            new(IsolationMethod.IsolatedClone, ready, true, persistent),
            new(IsolationMethod.WindowsSandbox, ready, false, availability.Message),
            new(IsolationMethod.PersistentVm, vm.State == SandboxState.Ready, true, vm.State == SandboxState.Ready
                ? new("Ayrı bir Windows kurulumudur, kapatınca her şey yerinde kalır. Uygulamayı içine siz kurarsınız. Windows kurulum dosyası (.iso), ayrı lisans ve disk alanı gerekir.",
                    "A separate Windows installation that keeps everything on close. You install the app inside it. Needs a Windows setup image (.iso), its own licence and disk space.")
                : vm.Message)
        ]);
    }
}
