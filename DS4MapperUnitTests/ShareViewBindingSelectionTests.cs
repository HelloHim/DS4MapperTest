using DS4MapperTest.ViewModels;

namespace DS4MapperUnitTests
{
    [TestClass]
    public class ShareViewBindingSelectionTests
    {
        private static readonly string[] ShareViewAliases =
            { "Share", "Create", "Capture", "Back", "Minus", "View" };

        private static string Select(string[] existing, string[] supported, string[] claimed = null)
        {
            return ProfileEditorTestViewModel.SelectPreferredAlias(
                ShareViewAliases,
                alias => claimed != null && claimed.Contains(alias),
                alias => existing.Contains(alias),
                alias => existing.Contains(alias) ? supported.Contains(alias) : null);
        }

        // A DualShock 4's Share button is View. Capture sits earlier in the alias list and
        // exists as a binding on every controller, so the card used to edit Capture, which
        // the controller never reports: the binding saved, then showed as unbound.
        [TestMethod]
        public void PrefersTheInputTheControllerHasOverAnEarlierAlias()
        {
            Assert.AreEqual("View", Select(
                existing: new[] { "Capture", "View" },
                supported: new[] { "View" }));
        }

        [TestMethod]
        public void KeepsTheFirstAliasWhenTheControllerHasIt()
        {
            Assert.AreEqual("Capture", Select(
                existing: new[] { "Capture", "View" },
                supported: new[] { "Capture", "View" }));
        }

        [TestMethod]
        public void FallsBackToTheFirstExistingAliasWhenNothingIsSupported()
        {
            Assert.AreEqual("Capture", Select(
                existing: new[] { "Capture", "View" },
                supported: Array.Empty<string>()));
        }

        [TestMethod]
        public void SkipsAliasesAlreadyClaimedByAnotherCard()
        {
            Assert.AreEqual("View", Select(
                existing: new[] { "Capture", "View" },
                supported: new[] { "Capture", "View" },
                claimed: new[] { "Capture" }));
        }

        [TestMethod]
        public void ReturnsNullWhenNoAliasExists()
        {
            Assert.IsNull(Select(existing: Array.Empty<string>(), supported: Array.Empty<string>()));
        }
    }
}
