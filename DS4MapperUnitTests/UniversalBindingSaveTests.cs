using DS4MapperTest.Universal;
using DS4MapperTest.Universal.Editor;
using DS4MapperTest.Universal.Profiles;

namespace DS4MapperUnitTests
{
    [TestClass]
    public class UniversalBindingSaveTests
    {
        private static UniversalProfileBinding Binding(UniversalInputId input, int action,
            int set = 0, int layer = 0)
        {
            return new UniversalProfileBinding
            {
                ActionSet = set,
                ActionLayer = layer,
                Input = input,
                ValueKind = UniversalInputCatalog.GetMetadata(input).ValueKind,
                Action = action,
            };
        }

        // A stored binding for an input the connected controller does not expose survives the
        // visible-input sweep, then collided with the same input coming back from the editor,
        // and the store refused the whole save with "Duplicate binding for Capture".
        [TestMethod]
        public void EditorBindingReplacesAStoredBindingForTheSameInput()
        {
            List<UniversalProfileBinding> bindings = new()
            {
                Binding(UniversalInputId.Capture, action: 14),
                Binding(UniversalInputId.Menu, action: 3),
            };

            UniversalClassicProfileProjector.AddOrReplaceBinding(bindings, Binding(UniversalInputId.Capture, action: 20));

            Assert.AreEqual(2, bindings.Count);
            Assert.AreEqual(20, bindings.Single(item => item.Input == UniversalInputId.Capture).Action);
            Assert.AreEqual(3, bindings.Single(item => item.Input == UniversalInputId.Menu).Action);
        }

        [TestMethod]
        public void AnInputListedTwiceByTheEditorKeepsTheLaterEntry()
        {
            List<UniversalProfileBinding> bindings = new();

            UniversalClassicProfileProjector.AddOrReplaceBinding(bindings, Binding(UniversalInputId.View, action: 5));
            UniversalClassicProfileProjector.AddOrReplaceBinding(bindings, Binding(UniversalInputId.View, action: 9));

            Assert.AreEqual(1, bindings.Count);
            Assert.AreEqual(9, bindings[0].Action);
        }

        [TestMethod]
        public void BindingsOnDifferentSetsAndLayersAreLeftAlone()
        {
            List<UniversalProfileBinding> bindings = new()
            {
                Binding(UniversalInputId.Capture, action: 1, set: 0, layer: 0),
                Binding(UniversalInputId.Capture, action: 2, set: 0, layer: 1),
                Binding(UniversalInputId.Capture, action: 3, set: 1, layer: 0),
            };

            UniversalClassicProfileProjector.AddOrReplaceBinding(bindings, Binding(UniversalInputId.Capture, action: 4, set: 0, layer: 1));

            Assert.AreEqual(3, bindings.Count);
            Assert.AreEqual(1, bindings.Single(item => item.ActionSet == 0 && item.ActionLayer == 0).Action);
            Assert.AreEqual(4, bindings.Single(item => item.ActionSet == 0 && item.ActionLayer == 1).Action);
            Assert.AreEqual(3, bindings.Single(item => item.ActionSet == 1).Action);
        }
    }
}
