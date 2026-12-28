namespace Katvera.Core;

public static class LocalizedErrors
{
    private const string Key = "Katvera.Text";

    internal static T WithText<T>(this T exception, string tr, string en) where T : Exception
    {
        exception.Data[Key] = new LocalizedText(tr, en);
        return exception;
    }

    /// <summary>The message for the user in both languages, or null for errors that Katvera did not raise.</summary>
    public static LocalizedText? GetLocalizedText(this Exception exception) => exception.Data[Key] as LocalizedText;
}
