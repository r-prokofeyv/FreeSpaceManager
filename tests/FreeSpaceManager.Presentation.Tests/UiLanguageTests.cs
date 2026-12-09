namespace FreeSpaceManager.Presentation.Tests;

[TestClass]
[TestProperty("Requirement", "FR-SET-01")]
public sealed class UiLanguageTests
{
    [TestMethod]
    [DataRow("uk,ru-UA,en-US", "ru-RU")]
    [DataRow("ru", "ru-RU")]
    [DataRow("ru-RU,en-US", "ru-RU")]
    [DataRow("en-US,ru-RU", "en-US")]
    [DataRow("en-GB,ru-RU", "en-US")]
    [DataRow("EN-gb", "en-US")]
    [DataRow("uk-UA,de-DE", "en-US")]
    [DataRow("", "en-US")]
    public void Choose_takes_the_first_language_of_the_Windows_list_the_app_has(string windowsList, string expected) =>
        Assert.AreEqual(expected, UiLanguage.Choose(windowsList.Split(',', StringSplitOptions.RemoveEmptyEntries)));
}
