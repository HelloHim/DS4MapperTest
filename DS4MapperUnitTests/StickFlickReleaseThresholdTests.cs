using DS4MapperTest;
using DS4MapperTest.MapperUtil;
using DS4MapperTest.StickActions;
using DS4MapperTest.Universal;
using DS4MapperTest.Universal.Editor;
using DS4MapperTest.Universal.Mapping;
using DS4MapperTest.Universal.Profiles;
using DS4MapperTest.ViewModels.StickActionPropViewModels;
using DS4MapperUnitTests.Jsm;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DS4MapperUnitTests
{
    // The flick stick's "Release threshold" (StickFlickStickAction "ReleaseThreshold"): how far back
    // towards the centre the stick has to move before a flick ends. Unset, it is the flick threshold
    // itself, which is how every flick stick behaved before the setting existed (JSM_PLAN.md G22).
    [TestClass]
    public class StickFlickReleaseThresholdTests
    {
        private static StickDefinition Definition() =>
            new StickDefinition(new StickDefinition.StickAxisData(), new StickDefinition.StickAxisData(), StickActionCodes.Empty);

        [TestMethod]
        public void Unset_FollowsTheFlickThreshold()
        {
            StickFlickStick flick = new StickFlickStick();
            Assert.IsFalse(flick.HasReleaseThreshold);
            Assert.AreEqual(0.7, flick.ReleaseThreshold);
            flick.FlickThreshold = 0.9;
            Assert.AreEqual(0.9, flick.ReleaseThreshold);

            flick.ReleaseThreshold = 0.825;
            Assert.IsTrue(flick.HasReleaseThreshold);
            Assert.AreEqual(0.825, flick.ReleaseThreshold);
            flick.FlickThreshold = 0.95;
            Assert.AreEqual(0.825, flick.ReleaseThreshold, "a set value stays");
        }

        // The JSM values the text uses for a flick stick are existing settings: no release dampening (0) and a
        // front dead zone angle of 0 degrees.
        [TestMethod]
        public void ReleaseDampeningAndFrontAngleCanBeZero()
        {
            StickFlickStick flick = Load(@"{ ""ReleaseDampeningSpeed"": 0.0, ""FrontAngleDeadzone"": 0.0 }");
            Assert.AreEqual(0.0, flick.ReleaseDampeningSpeed);
            Assert.AreEqual(0.0, flick.FrontAngleDeadzone);
        }

        // --- Serializer --------------------------------------------------------------------

        private static StickFlickStick Load(string settingsJson)
        {
            StickFlickStickActionSerializer serializer = new StickFlickStickActionSerializer();
            JsonConvert.PopulateObject(@"{ ""Id"": 0, ""ActionMode"": ""StickFlickStickAction"", ""Settings"": " + settingsJson + " }", serializer);
            serializer.PopulateMap();
            return (StickFlickStick)serializer.MapAction;
        }

        private static string Settings(StickFlickStick action) =>
            JsonConvert.SerializeObject(new StickFlickStickActionSerializer.FlickStickSettings(action));

        [TestMethod]
        [DataRow(@"{ ""FlickThreshold"": 0.9 }")]
        [DataRow(@"{ ""FlickThreshold"": 0.9, ""ReleaseThreshold"": 0.9 }")]
        public void UnsetOrEqualToTheFlickThreshold_IsNotWritten(string settings)
        {
            StickFlickStick flick = Load(settings);
            Assert.AreEqual(0.9, flick.ReleaseThreshold);
            Assert.IsFalse(Settings(flick).Contains("ReleaseThreshold"));
            Assert.IsFalse(Load(Settings(flick)).HasReleaseThreshold);
        }

        [TestMethod]
        public void ADifferentValueIsWrittenAndLoadsBack()
        {
            StickFlickStick flick = Load(@"{ ""FlickThreshold"": 0.9, ""ReleaseThreshold"": 0.825 }");
            Assert.IsTrue(flick.ChangedProperties.Contains(StickFlickStick.PropertyKeyStrings.RELEASE_THRESHOLD));
            string json = Settings(flick);
            StringAssert.Contains(json, "\"ReleaseThreshold\":0.825");
            StickFlickStick reloaded = Load(json);
            Assert.IsTrue(reloaded.HasReleaseThreshold);
            Assert.AreEqual(0.825, reloaded.ReleaseThreshold);
        }

        // --- Layers and copies -------------------------------------------------------------

        [TestMethod]
        public void LayeredActionsInheritIt_AndKeepTheirOwn()
        {
            StickFlickStick parent = new StickFlickStick(Definition()) { FlickThreshold = 0.9, ReleaseThreshold = 0.825 };
            StickFlickStick child = new StickFlickStick(Definition());
            child.SoftCopyFromParent(parent);
            Assert.AreEqual(0.825, child.ReleaseThreshold);
            Assert.IsTrue(child.HasReleaseThreshold);

            StickFlickStick own = new StickFlickStick(Definition()) { ReleaseThreshold = 0.5 };
            own.ChangedProperties.Add(StickFlickStick.PropertyKeyStrings.RELEASE_THRESHOLD);
            own.SoftCopyFromParent(parent);
            Assert.AreEqual(0.5, own.ReleaseThreshold, "a child that set its own value keeps it");
        }

        [TestMethod]
        public void DuplicatesCarryIt()
        {
            StickFlickStick flick = new StickFlickStick(Definition()) { FlickThreshold = 0.9, ReleaseThreshold = 0.825 };
            StickFlickStick copy = (StickFlickStick)flick.DuplicateAction();
            Assert.IsTrue(copy.HasReleaseThreshold);
            Assert.AreEqual(0.825, copy.ReleaseThreshold);
            Assert.IsFalse(((StickFlickStick)new StickFlickStick(Definition()).DuplicateAction()).HasReleaseThreshold);
        }

        // --- Behaviour ---------------------------------------------------------------------

        private static JObject Payload(double? release)
        {
            JObject settings = new JObject
            {
                ["SubMode"] = "RotateOnly",
                ["FlickThreshold"] = 0.9,
                ["ReleaseDampeningSpeed"] = 0.0,
            };
            if (release.HasValue) settings["ReleaseThreshold"] = release.Value;
            return new JObject { ["ActionMode"] = "StickFlickStickAction", ["Settings"] = settings };
        }

        // Out to the edge, a quarter turn at the given radius, back to centre: the counts sent.
        private static int QuarterTurn(double? release, double radius)
        {
            UniversalProfile model = JsmStickKit.ProfileWithRightStick(40, 1, Payload(release));
            using (JsmStickParityTests.StickAppRig rig = new JsmStickParityTests.StickAppRig(model, 1000))
            {
                rig.Step(0.0, 1.0);
                for (int i = 1; i <= 250; i++)
                {
                    double a = Math.PI / 2 * i / 250;
                    rig.Step(radius * Math.Sin(a), radius * Math.Cos(a));
                }

                for (int i = 0; i < 300; i++) rig.Step(radius, 0.0);
                rig.Step(0.0, 0.0);
                return rig.TotalX;
            }
        }

        [TestMethod]
        public void TheFlickLastsUntilTheStickDropsBelowTheReleaseThreshold()
        {
            Assert.AreEqual(0, QuarterTurn(null, 0.86), "unset: the flick ends below the flick threshold, as before");
            Assert.AreEqual(0, QuarterTurn(0.9, 0.86), "equal to the flick threshold: the same");
            Assert.AreEqual(3600, QuarterTurn(0.825, 0.86), 5, "a quarter turn at RWC 40 is 3600 counts, less the dropped remainder (G18)");
            Assert.AreEqual(0, QuarterTurn(0.825, 0.80), "below the release threshold the flick has ended");
            Assert.AreEqual(QuarterTurn(null, 1.0), QuarterTurn(0.825, 1.0), "above both thresholds nothing changes");
        }

        // A value above the flick threshold acts as the flick threshold.
        [TestMethod]
        public void AValueAboveTheFlickThresholdActsAsIt()
        {
            Assert.AreEqual(QuarterTurn(null, 0.95), QuarterTurn(0.99, 0.95));
        }

        // --- Classic editor save -----------------------------------------------------------

        [TestMethod]
        public void ClassicEditorSave_KeepsItThroughSaveAndReload()
        {
            ProfileSerializer.EventInputMapper = new SendInputMapping();
            UniversalProfile source = JsmStickKit.ProfileWithRightStick(40, 1, Payload(null));
            UniversalController controller = new UniversalController(
                new UniversalControllerIdentity(Guid.NewGuid(), UniversalControllerBackendIds.Sdl3, "release threshold",
                    new UniversalDeviceIdentity(UniversalControllerBackendIds.Sdl3, "release threshold"), DateTimeOffset.UnixEpoch),
                JsmRig.Capabilities(),
                UniversalControllerStateSnapshot.Disconnected());
            UniversalMapper mapper = new UniversalMapper(controller, source.Clone());
            try
            {
                StickFlickStick live = (StickFlickStick)mapper.ActionProfile.ActionSets[0].DefaultActionLayer.stickActionDict["RightStick"];
                UniversalProfile untouched = UniversalClassicProfileProjector.BuildUpdatedProfile(mapper, mapper.ActionProfile, source);
                Assert.IsNull(JsmMergeTestKit.PayloadOf(untouched, UniversalInputId.RightStick)["Settings"]["ReleaseThreshold"]);

                mapper.EditActionSet = mapper.ActionProfile.ActionSets[0];
                mapper.EditLayer = mapper.ActionProfile.ActionSets[0].DefaultActionLayer;
                StickFlickStickPropViewModel viewModel = new StickFlickStickPropViewModel(mapper, live);
                Assert.AreEqual(0.9, viewModel.ReleaseThreshold, "the panel shows the flick threshold while unset");
                viewModel.ReleaseThreshold = 0.825;
                Assert.IsTrue(live.ChangedProperties.Contains(StickFlickStick.PropertyKeyStrings.RELEASE_THRESHOLD));

                UniversalProfile saved = UniversalClassicProfileProjector.BuildUpdatedProfile(mapper, mapper.ActionProfile, source);
                Assert.AreEqual(0.825, JsmMergeTestKit.PayloadOf(saved, UniversalInputId.RightStick)["Settings"].Value<double>("ReleaseThreshold"));

                UniversalMapper reloaded = new UniversalMapper(controller, saved.Clone());
                try
                {
                    StickFlickStick again = (StickFlickStick)reloaded.ActionProfile.ActionSets[0].DefaultActionLayer.stickActionDict["RightStick"];
                    Assert.AreEqual(0.825, again.ReleaseThreshold);
                }
                finally
                {
                    reloaded.Stop(finalSync: false);
                }
            }
            finally
            {
                mapper.Stop(finalSync: false);
            }
        }

        // --- Shipped templates -------------------------------------------------------------

        [TestMethod]
        public void EveryTemplate_LoadsAndSavesWithoutIt()
        {
            foreach (string file in TemplateProfileRoundTripTests.TemplateFiles())
            {
                string text = File.ReadAllText(file);
                Assert.IsFalse(text.Contains("ReleaseThreshold"), file);
                Assert.IsFalse(TemplateProfileRoundTripTests.Save(text).ToString(Formatting.None).Contains("ReleaseThreshold"), file);
            }
        }
    }
}
