using DS4MapperTest;
using DS4MapperTest.ViewModels;

namespace DS4MapperUnitTests
{
    [TestClass]
    public class ProfileDirtyStateTests
    {
        [TestMethod]
        public void DirtyStateTracksTheSavedProfileRepresentation()
        {
            Profile profile = new Profile { Name = "Original" };
            profile.ActionSets[0].ActionLayers[0].Name = "Layer 1";
            TestMapper mapper = new TestMapper(profile);
            var viewModel = new ProfileEditorTestViewModel(mapper,
                new ProfileEntity(string.Empty, "Original", InputDeviceType.None), profile);

            Assert.IsFalse(viewModel.IsProfileDirty);

            viewModel.ProfileName = "Changed";
            Assert.IsTrue(viewModel.IsProfileDirty);
            Assert.IsTrue(profile.Dirty);

            viewModel.ProfileName = "Original";
            Assert.IsFalse(viewModel.IsProfileDirty);
            Assert.IsFalse(profile.Dirty);

            viewModel.ProfileName = "Saved";
            viewModel.MarkProfileClean();
            Assert.IsFalse(viewModel.IsProfileDirty);
            Assert.IsFalse(profile.Dirty);

            profile.Name = "Changed outside the editor";
            profile.Dirty = true;
            Assert.IsTrue(viewModel.IsProfileDirty);

            profile.Name = "Saved";
            profile.Dirty = true;
            Assert.IsFalse(viewModel.IsProfileDirty);
            Assert.IsFalse(profile.Dirty);
        }

        [TestMethod]
        public void StaleProfileDirtyFlagDoesNotMarkANewEditorSessionUnsaved()
        {
            Profile profile = new Profile { Name = "Original", Dirty = true };
            profile.ActionSets[0].ActionLayers[0].Name = "Layer 1";
            TestMapper mapper = new TestMapper(profile);

            var viewModel = new ProfileEditorTestViewModel(mapper,
                new ProfileEntity(string.Empty, "Original", InputDeviceType.None), profile);

            Assert.IsFalse(viewModel.IsProfileDirty);
            Assert.IsFalse(profile.Dirty);
        }

        // The JSM text view marks the profile dirty from outside the classic editor (an applied
        // or typed change). It counts for the prompts, is not a classic edit, and a save clears it.
        [TestMethod]
        public void ExternalDirtyCountsAsUnsaved_IsNotAClassicEdit_AndIsClearedBySaving()
        {
            Profile profile = new Profile { Name = "Original" };
            profile.ActionSets[0].ActionLayers[0].Name = "Layer 1";
            TestMapper mapper = new TestMapper(profile);
            var viewModel = new ProfileEditorTestViewModel(mapper,
                new ProfileEntity(string.Empty, "Original", InputDeviceType.None), profile);

            viewModel.ExternalDirty = true;
            Assert.IsTrue(viewModel.IsProfileDirty);
            Assert.IsTrue(profile.Dirty);
            Assert.IsFalse(viewModel.HasClassicEdits);

            viewModel.MarkProfileDirty();
            Assert.IsTrue(viewModel.IsProfileDirty, "a classic dirty refresh does not erase it");

            viewModel.ExternalDirty = false;
            Assert.IsFalse(viewModel.IsProfileDirty);

            viewModel.ProfileName = "Changed";
            Assert.IsTrue(viewModel.HasClassicEdits);
            viewModel.ExternalDirty = true;
            viewModel.MarkProfileClean();
            Assert.IsFalse(viewModel.ExternalDirty);
            Assert.IsFalse(viewModel.HasClassicEdits);
            Assert.IsFalse(viewModel.IsProfileDirty);
            Assert.IsFalse(profile.Dirty);
        }
    }
}
