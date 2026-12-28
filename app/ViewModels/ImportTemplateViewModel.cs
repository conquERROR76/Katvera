using Katvera.App.Infrastructure;
using Katvera.Core;

namespace Katvera.App.ViewModels;

public sealed class ImportTemplateViewModel
{
    public ImportTemplateViewModel(TemplateImportPreview preview, LocalizationService localization)
    {
        Preview = preview;
        TemplateName = localization.For(preview.Template.Name);
        TemplateVersion = preview.Template.Version;
        TemplateId = preview.Template.Id;
        ReplacesExisting = preview.ReplacesExisting;
        CanImport = preview.CanImport;
        Changes = preview.Changes;
        Issues = preview.Issues.Select(i => new IssueDisplayItem(i, localization)).ToList();
    }

    public TemplateImportPreview Preview { get; }
    public string TemplateName { get; }
    public string TemplateVersion { get; }
    public string TemplateId { get; }
    public bool ReplacesExisting { get; }
    public bool CanImport { get; }
    public bool CannotImport => !CanImport;
    public IReadOnlyList<TemplateChange> Changes { get; }
    public IReadOnlyList<IssueDisplayItem> Issues { get; }
    public bool HasChanges => Changes.Count > 0;
    public bool HasIssues => Issues.Count > 0;
}
