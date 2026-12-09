namespace FreeSpaceManager.Presentation.Tests;

[TestClass]
[TestProperty("Requirement", "NFR-L10N-01")]
public sealed class UiLanguageTests
{
    private static string[] List(string windowsList) => windowsList.Split(',', StringSplitOptions.RemoveEmptyEntries);

    [TestMethod]
    [DataRow("uk,ru-UA,en-US", "uk-UA")]
    [DataRow("be-BY,ru-UA,en-US", "ru-RU")]
    [DataRow("ru", "ru-RU")]
    [DataRow("ru-RU,en-US", "ru-RU")]
    [DataRow("en-US,ru-RU", "en-US")]
    [DataRow("en-GB,ru-RU", "en-US")]
    [DataRow("EN-gb", "en-US")]
    [DataRow("uk-UA,de-DE", "uk-UA")]
    [DataRow("fr-CA,en-US", "fr-FR")]
    [DataRow("de-AT", "de-DE")]
    [DataRow("pt-BR,es-ES", "en-US")]
    [DataRow("pt-BR,de-CH,fr-FR", "de-DE")]
    [DataRow("", "en-US")]
    public void Choose_takes_the_first_language_of_the_Windows_list_the_app_has(string windowsList, string expected) =>
        Assert.AreEqual(expected, UiLanguage.Choose(List(windowsList)));

    [TestMethod]
    [DataRow("de-DE", "de-DE")]
    [DataRow("fr", "fr-FR")]
    [DataRow(" UK-ua ", "uk-UA")]
    [DataRow("en-US", "en-US")]
    public void Choose_takes_a_supported_override_before_the_Windows_list(string overrideLanguage, string expected) =>
        Assert.AreEqual(expected, UiLanguage.Choose(List("ru-RU"), overrideLanguage));

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("   ")]
    [DataRow("ja-JP")]
    [DataRow("garbage")]
    public void Choose_ignores_an_empty_or_unknown_override(string? overrideLanguage) =>
        Assert.AreEqual("ru-RU", UiLanguage.Choose(List("ru-RU"), overrideLanguage));

    [TestMethod]
    public void Supported_starts_with_the_fallback_and_has_five_languages()
    {
        Assert.AreEqual(UiLanguage.Fallback, UiLanguage.Supported[0]);
        CollectionAssert.AreEquivalent(new[] { "en-US", "ru-RU", "uk-UA", "fr-FR", "de-DE" }, UiLanguage.Supported.ToArray());
    }
}
