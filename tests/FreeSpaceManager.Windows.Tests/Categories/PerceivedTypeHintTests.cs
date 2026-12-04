using FreeSpaceManager.Core.Categories;
using FreeSpaceManager.Windows.Categories;

using global::Windows.Win32.UI.Shell.Common;

namespace FreeSpaceManager.Windows.Tests.Categories;

[TestClass]
public sealed class PerceivedTypeHintTests
{
    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-03")]
    public void GetCategory_RegisteredExtension_FromWindows()
    {
        var hint = new PerceivedTypeHint();

        Assert.AreEqual(FileCategory.Images, hint.GetCategory("jpg"));
        Assert.AreEqual(FileCategory.Documents, hint.GetCategory("txt"));
        Assert.IsNull(hint.GetCategory("fsm-no-such-ext"));
        Assert.IsNull(hint.GetCategory(string.Empty));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-03")]
    public void Map_PerceivedTypes()
    {
        Assert.AreEqual(FileCategory.Video, PerceivedTypeHint.Map(PERCEIVED.PERCEIVED_TYPE_VIDEO));
        Assert.AreEqual(FileCategory.Audio, PerceivedTypeHint.Map(PERCEIVED.PERCEIVED_TYPE_AUDIO));
        Assert.AreEqual(FileCategory.Archives, PerceivedTypeHint.Map(PERCEIVED.PERCEIVED_TYPE_COMPRESSED));
        Assert.AreEqual(FileCategory.Programs, PerceivedTypeHint.Map(PERCEIVED.PERCEIVED_TYPE_APPLICATION));
        Assert.AreEqual(FileCategory.System, PerceivedTypeHint.Map(PERCEIVED.PERCEIVED_TYPE_SYSTEM));
        Assert.IsNull(PerceivedTypeHint.Map(PERCEIVED.PERCEIVED_TYPE_UNKNOWN));
        Assert.IsNull(PerceivedTypeHint.Map(PERCEIVED.PERCEIVED_TYPE_CONTACTS));
    }
}
