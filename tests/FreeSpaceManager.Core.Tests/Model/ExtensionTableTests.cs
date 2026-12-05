using FreeSpaceManager.Core.Model;

namespace FreeSpaceManager.Core.Tests.Model;

[TestClass]
public sealed class ExtensionTableTests
{
    // Characters whose lower case is not equal to them under OrdinalIgnoreCase.
    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-04")]
    [DataRow("\u03F4", "\u03B8")] // theta symbol
    [DataRow("\u1E9E", "\u00DF")] // capital sharp s
    [DataRow("\u2126", "\u03C9")] // ohm sign
    [DataRow("\u212A", "k")]      // Kelvin sign
    [DataRow("\u212B", "\u00E5")] // angstrom sign
    public void ExtensionsEqualOnlyInLowerCase_ShareOneEntry_InAnyOrder(string special, string lower)
    {
        foreach (var (first, second) in new[] { (lower, special), (special, lower) })
        {
            var tree = new FileTree(@"C:\");

            var a = tree.AddChild(tree.Root, "a." + first, NodeData.File(1, 1));
            var b = tree.AddChild(tree.Root, "b." + second, NodeData.File(1, 1));
            var c = tree.AddChild(tree.Root, "c." + second, NodeData.File(1, 1));

            Assert.AreEqual(tree.GetExtensionId(a), tree.GetExtensionId(b));
            Assert.AreEqual(tree.GetExtensionId(a), tree.GetExtensionId(c));
            Assert.AreEqual(lower, tree.GetExtensionAt(tree.GetExtensionId(a)));
            Assert.AreEqual(2, tree.ExtensionCount, "\"no extension\" and one entry");
        }
    }
}
