using System.Globalization;
using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Sync;
using DS4MapperTest.Jsm.Translation;
using DS4MapperTest.StickActions;
using DS4MapperTest.Universal;
using DS4MapperTest.Universal.Mapping;
using DS4MapperTest.Universal.Profiles;
using Newtonsoft.Json.Linq;

namespace DS4MapperUnitTests.Jsm
{
    // Subsystem 3 of the JoyShockMapper port: the stick extras. STICK_ACCELERATION_RATE and STICK_ACCELERATION_CAP
    // (JoyShock::processStick, AIM) are checked here against JsmStickReference, the same way the stick parity table
    // checks the rest of AIM: the same stream through the reference and through the app's stick action in the real mapper.
    [TestClass]
    public class JsmStickExtrasTests
    {
        public TestContext TestContext { get; set; }

        private static readonly int[] Rates = { 125, 250, 1000 };

        // The multiplier is summed a poll at a time: JoyShockMapper in single precision, the app in double, so the two drift
        // apart as the sum grows: each addition in single precision loses up to half a unit of the last place, 2e-5 of the multiplier
        // after 2000 polls at 1000 Hz (worst measured), 1.6e-6 at 125 Hz. A plain AIM poll agrees to 1e-6.
        private const double AccumulationTolerance = 1e-4;

        private static JsmStickParityTests.Config Accelerating(float rate, float cap) => new JsmStickParityTests.Config
        {
            Name = "AIM accel " + rate.ToString(CultureInfo.InvariantCulture) + " cap " + cap.ToString(CultureInfo.InvariantCulture),
            Mode = JsmStickReference.Mode.Aim,
            AccelRate = rate,
            AccelCap = cap,
        };

        private static JsmStickParityTests.Stream StreamNamed(string name) => JsmStickParityTests.Streams.Single(s => s.Name == name);

        // AIM with acceleration: every poll is JoyShockMapper's before rounding, for a stick held at the edge (the speed
        // multiplier grows and stops at the cap), a circle on the rim, and quick flicks that return to the centre (the
        // multiplier goes back to 1 each time).
        [TestMethod]
        [DataRow(2.0f, 1000000.0f)]
        [DataRow(4.0f, 3.0f)]
        [DataRow(10.0f, 2.0f)]
        [DataRow(0.5f, 1.0f)]
        public void Acceleration_MatchesJsmPerPoll(float rate, float cap)
        {
            JsmStickParityTests.Config config = Accelerating(rate, cap);
            foreach (string stream in new[] { "full push", "full push diagonal", "circular sweep", "quick flick and return" })
            {
                foreach (int pollRate in Rates)
                {
                    JsmStickParityTests.Result row = JsmStickParityTests.Run(StreamNamed(stream), config, pollRate, 40.0, 1.0);
                    TestContext.WriteLine(row.ToString());
                    Assert.IsTrue(row.MaxRelative <= AccumulationTolerance, row.ToString());
                    Assert.IsTrue(Math.Abs(row.JsmX - row.AppX) <= 20 && Math.Abs(row.JsmY - row.AppY) <= 20, row.ToString());
                }
            }
        }

        // The multiplier is what the numbers say: a stick held at the edge turns faster every second, then stops at the cap.
        [TestMethod]
        public void Acceleration_GrowsWhileTheStickIsAtTheEdge()
        {
            JsmStickParityTests.Stream held = StreamNamed("full push");
            JsmStickParityTests.Result plain = JsmStickParityTests.Run(held, Accelerating(0.0f, 1000000.0f), 1000, 40.0, 1.0);
            JsmStickParityTests.Result fast = JsmStickParityTests.Run(held, Accelerating(1.0f, 1000000.0f), 1000, 40.0, 1.0);
            JsmStickParityTests.Result capped = JsmStickParityTests.Run(held, Accelerating(1.0f, 1.5f), 1000, 40.0, 1.0);

            // 2 s at 1x; the multiplier 1 + t gives 1 + 2 * 1 = 3x on average over 2 s (the integral of 1 + t is 4, so twice).
            Assert.AreEqual(2.0, (double)fast.JsmX / plain.JsmX, 0.01, "the reference: the integral of 1 + t over 2 s is 4, twice the plain 2");
            Assert.AreEqual(fast.JsmX, fast.AppX, 20);
            Assert.IsTrue(capped.AppX < fast.AppX, "the cap stops it");
            Assert.AreEqual(capped.JsmX, capped.AppX, 20);
        }

        // The multiplier goes back to 1 when the stick leaves the edge, even for one poll.
        [TestMethod]
        public void Acceleration_StartsAgainAfterTheStickLeavesTheEdge()
        {
            JsmStickParityTests.Config config = Accelerating(5.0f, 1000000.0f);
            JsmStickParityTests.Stream flickBack = StreamNamed("quick flick and return");
            JsmStickParityTests.Result row = JsmStickParityTests.Run(flickBack, config, 250, 40.0, 1.0);
            Assert.IsTrue(row.MaxRelative <= AccumulationTolerance, row.ToString());
        }

        // The stick action keeps its acceleration settings in the profile, and a default is not written.
        [TestMethod]
        public void Acceleration_IsSavedOnlyWhenSet()
        {
            JObject payload = JsmStickKit.AimPayload(360.0, 360.0, 0.15, 0.1, 2.0, 5.0);
            Assert.AreEqual(2.0, payload["Settings"]["StickAccelerationRate"].Value<double>());
            Assert.AreEqual(5.0, payload["Settings"]["StickAccelerationCap"].Value<double>());
            JObject plain = JsmStickKit.AimPayload(360.0, 360.0, 0.15, 0.1);
            Assert.IsNull(plain["Settings"]["StickAccelerationRate"]);
            Assert.IsNull(plain["Settings"]["StickAccelerationCap"]);
        }
        // ---- LEFT_STICK_AXIS, RIGHT_STICK_AXIS and CONTROLLER_ORIENTATION ------------------------------------

        // JoyShock::processStick: LEFT turns the stick (x, y) to (-y, x), RIGHT to (y, -x), BACKWARD to (-x, -y); the axis
        // signs come first (main.cpp 1259-1276).
        [TestMethod]
        public void Transform_IsJsms()
        {
            Assert.AreEqual((3, 4), StickInputTransform.Apply(3, 4, false, false, ControllerOrientationChoice.Forward));
            Assert.AreEqual((-4, 3), StickInputTransform.Apply(3, 4, false, false, ControllerOrientationChoice.Left));
            Assert.AreEqual((4, -3), StickInputTransform.Apply(3, 4, false, false, ControllerOrientationChoice.Right));
            Assert.AreEqual((-3, -4), StickInputTransform.Apply(3, 4, false, false, ControllerOrientationChoice.Backward));
            Assert.AreEqual((3, 4), StickInputTransform.Apply(3, 4, false, false, ControllerOrientationChoice.JoyconSideways));
            Assert.AreEqual((-3, 4), StickInputTransform.Apply(3, 4, true, false, ControllerOrientationChoice.Forward));
            Assert.AreEqual((3, -4), StickInputTransform.Apply(3, 4, false, true, ControllerOrientationChoice.Forward));
            // inverted x first, then LEFT: (-3, 4) becomes (-4, -3)
            Assert.AreEqual((-4, -3), StickInputTransform.Apply(3, 4, true, false, ControllerOrientationChoice.Left));
            Assert.AreEqual(ControllerOrientationChoice.Forward, StickInputTransform.ParseOrientation("nonsense"));
            Assert.AreEqual(ControllerOrientationChoice.Right, StickInputTransform.ParseOrientation("right"));
        }

        private static JsmStickParityTests.Config Turned(JsmStickReference.Mode mode, int axisX, int axisY, int orientation, string name) =>
            new JsmStickParityTests.Config { Name = name, Mode = mode, AxisX = axisX, AxisY = axisY, Orientation = orientation };

        // AIM with the stick turned and flipped: the app and the reference give the same movement every poll, whatever
        // the direction of the stream (a stick held right drives the pointer up, down or left, as the orientation says).
        [TestMethod]
        [DataRow(1, 1, 1)]
        [DataRow(1, 1, 2)]
        [DataRow(1, 1, 3)]
        [DataRow(-1, 1, 0)]
        [DataRow(1, -1, 0)]
        [DataRow(-1, -1, 0)]
        [DataRow(-1, 1, 1)]
        [DataRow(1, -1, 2)]
        public void Aim_TurnedAndFlipped_MatchesJsm(int axisX, int axisY, int orientation)
        {
            JsmStickParityTests.Config config = Turned(JsmStickReference.Mode.Aim, axisX, axisY, orientation, "AIM " + axisX + " " + axisY + " o" + orientation);
            foreach (string stream in new[] { "full push", "full push diagonal", "circular sweep", "quick flick and return" })
            {
                foreach (int pollRate in Rates)
                {
                    JsmStickParityTests.Result row = JsmStickParityTests.Run(StreamNamed(stream), config, pollRate, 40.0, 1.0);
                    TestContext.WriteLine(row.ToString());
                    Assert.AreEqual(0, row.PollMismatches, row.ToString());
                    Assert.IsTrue(Math.Abs(row.JsmX - row.AppX) <= 20 && Math.Abs(row.JsmY - row.AppY) <= 20, row.ToString());
                }
            }
        }

        // A turned stick really moves the other way: a stick held right with LEFT sends the pointer up (up is negative
        // counts), RIGHT sends it down and BACKWARD sends it left.
        [TestMethod]
        public void Aim_TurnedStick_MovesThePointerTheOtherWay()
        {
            JsmStickParityTests.Stream right = StreamNamed("full push");
            JsmStickParityTests.Result plain = JsmStickParityTests.Run(right, Turned(JsmStickReference.Mode.Aim, 1, 1, 0, "plain"), 250, 40.0, 1.0);
            JsmStickParityTests.Result left = JsmStickParityTests.Run(right, Turned(JsmStickReference.Mode.Aim, 1, 1, 1, "left"), 250, 40.0, 1.0);
            JsmStickParityTests.Result rightTurn = JsmStickParityTests.Run(right, Turned(JsmStickReference.Mode.Aim, 1, 1, 2, "right"), 250, 40.0, 1.0);
            JsmStickParityTests.Result backward = JsmStickParityTests.Run(right, Turned(JsmStickReference.Mode.Aim, 1, 1, 3, "backward"), 250, 40.0, 1.0);
            Assert.IsTrue(plain.AppX > 1000 && plain.AppY == 0, plain.ToString());
            Assert.AreEqual(0, left.AppX);
            Assert.IsTrue(left.AppY < -1000, "up is negative counts: " + left);
            Assert.AreEqual(0, rightTurn.AppX);
            Assert.IsTrue(rightTurn.AppY > 1000, "down: " + rightTurn);
            Assert.IsTrue(backward.AppX < -1000 && backward.AppY == 0, "left: " + backward);
        }

        // The flick stick turns the camera by the angle of the stick, so a turned stick flicks to another angle: the totals match JSM.
        [TestMethod]
        [DataRow(1, 1, 1)]
        [DataRow(1, 1, 3)]
        [DataRow(-1, 1, 0)]
        public void Flick_TurnedAndFlipped_TotalsMatchJsm(int axisX, int axisY, int orientation)
        {
            JsmStickParityTests.Config config = Turned(JsmStickReference.Mode.Flick, axisX, axisY, orientation, "FLICK " + axisX + " " + axisY + " o" + orientation);
            // A flipped x sends a stick pointing straight down to -0.0 in JSM (a float times -1), which flicks the other way round (-180 degrees, not 180); the app has whole numbers, so only the right stick is compared there.
            foreach (string stream in axisX < 0 ? new[] { "full push" } : new[] { "full push", "quick flick and return" })
            {
                foreach (int pollRate in Rates)
                {
                    JsmStickParityTests.Result row = JsmStickParityTests.Run(StreamNamed(stream), config, pollRate, 40.0, 1.0);
                    TestContext.WriteLine(row.ToString());
                    Assert.IsTrue(row.TotalsWithinTolerance, row.ToString());
                }
            }
        }

        // ---- the text: LEFT_STICK_AXIS, RIGHT_STICK_AXIS, STICK_AXIS_X, STICK_AXIS_Y, CONTROLLER_ORIENTATION ----

        private static UniversalProfile FromText(string text) => JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), text).Model;

        private static JObject ProfileSettings(UniversalProfile model) => model.ProfileSettings ?? new JObject();

        private static string Generated(UniversalProfile model) => JsmExporter.Generate(model).Text;

        [TestMethod]
        [DataRow("LEFT_STICK_AXIS")]
        [DataRow("RIGHT_STICK_AXIS")]
        [DataRow("STICK_AXIS_X")]
        [DataRow("STICK_AXIS_Y")]
        [DataRow("CONTROLLER_ORIENTATION")]
        public void TheCommandIsImplemented(string name)
        {
            Assert.IsTrue(JsmCommandTable.Default.TryGet(name, out JsmCommand command));
            Assert.AreEqual(JsmSupport.Implemented, command.Info.Support, name);
        }

        [TestMethod]
        public void Merge_TheAxisPairs_AreTheFourInversions()
        {
            JObject settings = ProfileSettings(FromText("LEFT_STICK_AXIS = INVERTED STANDARD\nRIGHT_STICK_AXIS = STANDARD INVERTED"));
            Assert.IsTrue(settings.Value<bool>("LeftStickInvertX"));
            Assert.IsNull(settings["LeftStickInvertY"]);
            Assert.IsNull(settings["RightStickInvertX"]);
            Assert.IsTrue(settings.Value<bool>("RightStickInvertY"));
        }

        [TestMethod]
        public void Merge_ASingleWordSaysBothAxes_AndMinusOneIsInverted()
        {
            JObject settings = ProfileSettings(FromText("LEFT_STICK_AXIS = -1\nRIGHT_STICK_AXIS = INVERTED"));
            Assert.IsTrue(settings.Value<bool>("LeftStickInvertX"));
            Assert.IsTrue(settings.Value<bool>("LeftStickInvertY"), "one value says both axes");
            Assert.IsTrue(settings.Value<bool>("RightStickInvertX"));
            Assert.IsTrue(settings.Value<bool>("RightStickInvertY"));
        }

        // onNewStickAxis: the legacy lines write the pair of every stick.
        [TestMethod]
        public void Merge_TheLegacyLines_SetBothSticks()
        {
            JObject settings = ProfileSettings(FromText("STICK_AXIS_Y = INVERTED"));
            Assert.IsTrue(settings.Value<bool>("LeftStickInvertY"));
            Assert.IsTrue(settings.Value<bool>("RightStickInvertY"));
            Assert.IsNull(settings["LeftStickInvertX"]);
            JObject later = ProfileSettings(FromText("STICK_AXIS_X = INVERTED\nRIGHT_STICK_AXIS = STANDARD STANDARD"));
            Assert.IsTrue(later.Value<bool>("LeftStickInvertX"));
            Assert.IsNull(later["RightStickInvertX"], "a later pair line wins for its stick");
        }

        [TestMethod]
        public void Merge_ALineThatIsGone_PutsTheAxesBack()
        {
            UniversalProfile model = FromText("LEFT_STICK_AXIS = INVERTED INVERTED\nCONTROLLER_ORIENTATION = BACKWARD");
            Assert.IsTrue(ProfileSettings(model).Value<bool>("LeftStickInvertX"));
            JsmMergeResult again = JsmMergeTestKit.Merge(model, "");
            JObject settings = ProfileSettings(again.Model);
            Assert.IsNull(settings["LeftStickInvertX"]);
            Assert.IsNull(settings["LeftStickInvertY"]);
            Assert.IsNull(settings["ControllerOrientation"]);
        }

        [TestMethod]
        [DataRow("FORWARD", null)]
        [DataRow("LEFT", "Left")]
        [DataRow("RIGHT", "Right")]
        [DataRow("BACKWARD", "Backward")]
        [DataRow("JOYCON_SIDEWAYS", "JoyconSideways")]
        public void Merge_TheOrientation(string name, string stored)
        {
            JObject settings = ProfileSettings(FromText("CONTROLLER_ORIENTATION = " + name));
            Assert.AreEqual(stored, settings.Value<string>("ControllerOrientation"));
        }

        [TestMethod]
        public void Generate_WritesWhatIsNotTheDefault_AndMergesBackToTheSame()
        {
            UniversalProfile model = FromText("LEFT_STICK_AXIS = STANDARD INVERTED\nRIGHT_STICK_AXIS = INVERTED STANDARD\nCONTROLLER_ORIENTATION = LEFT");
            string generated = Generated(model);
            StringAssert.Contains(generated, "LEFT_STICK_AXIS = STANDARD INVERTED");
            StringAssert.Contains(generated, "RIGHT_STICK_AXIS = INVERTED STANDARD");
            StringAssert.Contains(generated, "CONTROLLER_ORIENTATION = LEFT");
            Assert.IsTrue(JsmMergeTestKit.Merge(model, generated).Report.NoChanges, generated);
            string plain = Generated(FromText("GYRO_SENS = 2"));
            Assert.IsFalse(plain.Contains("STICK_AXIS") || plain.Contains("CONTROLLER_ORIENTATION"), plain);
        }

        // A legacy line stays as the text has it while the profile does not change.
        [TestMethod]
        public void Patch_ALegacyLineIsKept_WhileNothingChanges()
        {
            const string text = "STICK_AXIS_Y = INVERTED\r\nGYRO_SENS = 2\r\n";
            UniversalProfile model = FromText(text);
            string patched = JsmLinePatcherTests.Patch(text, model, model.Clone()).Document.Text;
            Assert.AreEqual(text, patched);
        }

        [TestMethod]
        public void Patch_TheAppTurnsTheStickRound_AddsTheLines()
        {
            const string text = "GYRO_SENS = 2\r\n";
            UniversalProfile off = FromText(text);
            UniversalProfile on = off.Clone();
            on.ProfileSettings = on.ProfileSettings ?? new JObject();
            on.ProfileSettings["RightStickInvertY"] = true;
            on.ProfileSettings["ControllerOrientation"] = "Right";

            string added = JsmLinePatcherTests.Patch(text, off, on).Document.Text;
            StringAssert.Contains(added, "RIGHT_STICK_AXIS = STANDARD INVERTED");
            StringAssert.Contains(added, "CONTROLLER_ORIENTATION = RIGHT");
            Assert.IsTrue(ProfileSettings(FromText(added)).Value<bool>("RightStickInvertY"));
        }

        // A mode shift of the orientation is a mode shift: the profile's own orientation stays.
        [TestMethod]
        public void Merge_AModeShiftOfTheOrientation_IsAModeShiftAndTheProfileKeepsItsOwn()
        {
            JsmMergeResult result = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), "ZL,CONTROLLER_ORIENTATION = LEFT");
            Assert.IsNull(ProfileSettings(result.Model).Value<string>("ControllerOrientation"));
            Assert.IsFalse(result.Report.Entries.Any(entry => entry.Kind == JsmMergeEntryKind.NotMerged), result.Report.Render());
            Assert.AreEqual("CONTROLLER_ORIENTATION", (string)ProfileSettings(result.Model)["ModeShifts"][0]["Lines"][0]["Command"]);
        }

    }
}
