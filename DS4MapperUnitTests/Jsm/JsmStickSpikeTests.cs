using System.Globalization;
using System.Reflection;
using System.Text;
using DS4MapperTest;
using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Interpretation;
using DS4MapperTest.Jsm.Translation;
using DS4MapperTest.StickActions;
using DS4MapperTest.StickModifiers;
using DS4MapperTest.Universal;
using DS4MapperTest.Universal.Mapping;
using DS4MapperTest.Universal.Profiles;
using DS4MapperTest.ViewModels;
using Newtonsoft.Json.Linq;

namespace DS4MapperUnitTests.Jsm
{
    // Step 12a spikes (JSM_PLAN.md "Step 12 spike results"). Each test pins one finding about the app's
    // stick actions against JoyShockMapper at bb69784 (JoyShock.cpp processStick, processDeadZones,
    // handleFlickStick; main.cpp initJsmSettings). No production code is changed by these tests.
    [TestClass]
    public class JsmStickSpikeTests
    {
        public TestContext TestContext { get; set; }

        private static HashSet<string> Keys(Type propertyKeyStrings)
        {
            return new HashSet<string>(propertyKeyStrings.GetFields(BindingFlags.Public | BindingFlags.Static)
                .Where(field => field.IsLiteral).Select(field => (string)field.GetRawConstantValue()), StringComparer.Ordinal);
        }

        // ---- spike a: mode to action, owned properties and residue ---------------------------------
        //
        // JSM mode   -> app action (JSM_PLAN.md 2.6)
        //   NO_MOUSE (and INNER_RING/OUTER_RING) -> StickPadAction
        //   AIM                                   -> StickMouseAction
        //   FLICK, FLICK_ONLY, ROTATE_ONLY        -> StickFlickStickAction, SubMode Standard, FlickOnly, RotateOnly
        //
        // Every property key of each action falls in exactly one group:
        //   owned:      a JSM line says it (the text would write it);
        //   condition:  JSM has no line for it, and only its neutral value behaves as JSM does, so any
        //               other value makes the stick UI only (the text cannot say it);
        //   residue:    JSM has no line for it and it does not change what the owned lines mean (kept
        //               untouched by the text).
        // Owned is the candidate list: whether each owned property is EXACT is what the parity harness
        // measures (JsmStickParityTests). Its verdict for 12a: the AIM deadzones were not exact off the
        // axes until G19 made them radial, and the flick timing and smoothing differ, see spikes b and d.
        private static readonly string[] MouseOwned = { "DegreesPerSecond", "VerticalScale", "DeadZone", "MaxZone", "StickPower" };
        // OutputCurve Linear (STICK_POWER 1, G8), DeltaSettings off, DiagonalRange 90, MultiplierCompensation off,
        // and the dead zone shape (DeadZone covers the type, SeparateAxisDeadZones and DeadZoneX/Y in the serializer).
        // Since G19 the dead zone itself is always JSM's radial one (spike b).
        private static readonly string[] MouseCondition = { "OutputCurve", "DeltaSettings", "DiagonalRange", "MultiplierCompensation" };
        // Only read when MultiplierCompensation is on; directions are bindings of the direction slots.
        private static readonly string[] MouseResidue = { "Name", "DirUp", "DirDown", "DirLeft", "DirRight",
            "AccelerationMultiplier", "VerticalAccelerationMultiplier", "VerticalAccelerationScaleMode" };

        // FlickThreshold is 1 - STICK_DEADZONE_OUTER (JSM flicks once the deadzone-processed length reaches 1).
        // ReleaseThreshold (added after these spikes, G22) is inner + 0.9 * (FlickThreshold - inner), from the deadzone lines.
        private static readonly string[] FlickOwned = { "SubMode", "FlickTime", "FlickTimeExponent", "SnapAngle", "SnapStrength",
            "FrontAngleDeadzone", "RotateSmoothOverride", "FlickThreshold", "ReleaseThreshold",
            // FLICK_STICK_OUTPUT (the second virtual controller round).
            "OutputMode" };
        // ReleaseDampeningSpeed 0 (app default 2.5), SweepSensitivity 1, MultiplierCompensation off.
        private static readonly string[] FlickCondition = { "ReleaseDampeningSpeed", "SweepSensitivity", "MultiplierCompensation" };
        // RealWorldCalibration and InGameSens are the profile's calibration (REAL_WORLD_CALIBRATION and IN_GAME_SENS,
        // pushed into the action by ProfileSerializer); MinAngleThreshold is disabled in code.
        private static readonly string[] FlickResidue = { "Name", "RealWorldCalibration", "InGameSens", "MinAngleThreshold", "AccelerationMultiplier" };

        // The direction bindings and the ring buttons are the button projection's (LUP, LRING, ...): LRING is the
        // outer or the inner ring button by the ring mode; DeadZone is STICK_DEADZONE_INNER (outer has no effect on
        // directions).
        private static readonly string[] PadOwned = { "DirUp", "DirDown", "DirLeft", "DirRight", "OuterRingButton", "InnerRingButton", "DeadZone" };
        // JSM's four overlapping directions are PadMode Standard; see SpikeA_NoMouseDirections for the angles. The
        // ring zones and inverts match JSM's fixed rings only at their defaults.
        private static readonly string[] PadCondition = { "PadMode", "DeadZoneType", "SeparateAxisDeadZones", "DeadZoneX", "DeadZoneY",
            "Rotation", "DiagonalRange", "OuterRingDeadZone", "OuterRingInvert", "InnerRingDeadZone", "InnerRingInvert",
            "CounterMovementReleasePressEnabled" };
        private static readonly string[] PadResidue = { "Name", "MaxZone", "DirUpLeft", "DirUpRight", "DirDownLeft", "DirDownRight",
            "UseArrowKeysForCounterMovementPresses", "CounterMovementPressLengthPreset", "CounterPressLengthMode", "CounterPressLengthMs",
            "CounterPressLengthVariancePercent", "CounterPressLengthMinimumMs", "CounterPressLengthMaximumMs", "CounterPressStartDelayMode",
            "CounterPressStartDelayMs", "CounterPressStartDelayVariancePercent", "CounterPressStartDelayMinimumMs", "CounterPressStartDelayMaximumMs",
            "CounterMovementMinimumHoldMs", "RequiredStickDeflectionThreshold" };

        [TestMethod]
        [DataRow(typeof(StickMouse.PropertyKeyStrings), "mouse")]
        [DataRow(typeof(StickFlickStick.PropertyKeyStrings), "flick")]
        [DataRow(typeof(StickPadAction.PropertyKeyStrings), "pad")]
        public void SpikeA_EveryPropertyIsOwnedConditionOrResidue(Type keys, string which)
        {
            (string[] owned, string[] condition, string[] residue) = which == "mouse" ? (MouseOwned, MouseCondition, MouseResidue)
                : which == "flick" ? (FlickOwned, FlickCondition, FlickResidue) : (PadOwned, PadCondition, PadResidue);
            List<string> all = owned.Concat(condition).Concat(residue).ToList();
            Assert.AreEqual(all.Count, all.Distinct(StringComparer.Ordinal).Count(), "a key is in two groups");
            CollectionAssert.AreEquivalent(Keys(keys).ToList(), all, "every property key of the action has a group");
        }

        // NO_MOUSE directions: JoyShockMapper presses left when x < -0.5|y| (and so on) on the deadzone-processed
        // vector, so each direction covers 63.4 degrees either side of its axis and two directions are held
        // together between 26.6 and 63.4 degrees, from a radius of STICK_DEADZONE_INNER (0.15). The app's
        // StickPadAction (Standard mode) takes the angle after its dead zone, which keeps the direction (G19), and a
        // new pad's diagonal range is 37 degrees: with no settings (DeadZone 0.3) the bands match JSM's at every
        // whole degree at full deflection, and a direction presses from a radius of 0.3, not 0.15. With DeadZone
        // 0.15 the bands still match. Measured at every whole degree through the real mapper.
        [TestMethod]
        public void SpikeA_NoMouseDirections()
        {
            // The merge sets this pad up as JoyShockMapper's NO_MOUSE stick (DeadZone 0.15, diagonal range 37;
            // JsmStickParityTests.NoMouse_MatchesJsmDirections). A pad with no settings (the app's defaults) is
            // built here by hand.
            UniversalProfile appDefaults = JsmRig.FromText("LUP = W\nLDOWN = S\nLLEFT = A\nLRIGHT = D").Model.Clone();
            JObject pad = JsmMergeTestKit.PayloadOf(appDefaults, UniversalInputId.LeftStick);
            Assert.AreEqual("StickPadAction", (string)pad["ActionMode"]);
            pad.Remove("Settings");
            JsmRig rig = JsmRig.FromModel(appDefaults);
            StickPadAction runtime = (StickPadAction)rig.Mapper.ActionProfile.CurrentActionSet.CurrentActionLayer.stickActionDict["LeftStick"];
            Assert.AreEqual(0.3, runtime.DeadMod.DeadZone);
            Assert.AreEqual(37, runtime.DiagonalRange);
            Assert.AreEqual(StickPadAction.DPadMode.Standard, runtime.CurrentMode);

            List<int> differing = DifferingDegrees(rig, out string ranges);
            TestContext.WriteLine("DeadZone 0.3: " + differing.Count + " of 360 degrees differ at full deflection: " + ranges);
            Assert.AreEqual(0, differing.Count, ranges);

            // Activation radius on an axis: JSM presses from just above 0.15, the app from just above 0.3.
            Assert.AreEqual("", PressedAt(rig, 0.29));
            Assert.AreEqual("D", PressedAt(rig, 0.31));

            UniversalProfile model = rig.Model.Clone();
            ((JObject)JsmMergeTestKit.PayloadOf(model, UniversalInputId.LeftStick))["Settings"] = new JObject { ["DeadZone"] = 0.15 };
            JsmRig narrow = JsmRig.FromModel(model);
            Assert.AreEqual("D", PressedAt(narrow, 0.16));
            differing = DifferingDegrees(narrow, out ranges);
            TestContext.WriteLine("DeadZone 0.15: " + differing.Count + " of 360 degrees differ at full deflection: " + ranges);
            Assert.AreEqual(0, differing.Count, ranges);
        }

        internal static string PressedAt(JsmRig rig, double radius)
        {
            rig.SetStick(UniversalInputId.LeftStick, radius, 0.0).Tick(3);
            string pressed = string.Concat(new[] { "W", "A", "S", "D" }.Where(rig.IsDown));
            rig.SetStick(UniversalInputId.LeftStick, 0.0, 0.0).Tick(3);
            return pressed;
        }

        internal static List<int> DifferingDegrees(JsmRig rig, out string ranges)
        {
            List<int> differing = new List<int>();
            StringBuilder text = new StringBuilder();
            for (int degrees = 0; degrees < 360; degrees++)
            {
                double a = degrees * Math.PI / 180.0;
                double x = Math.Sin(a), y = Math.Cos(a);
                rig.SetStick(UniversalInputId.LeftStick, x, y).Tick(3);
                string app = string.Concat(new[] { "W", "A", "S", "D" }.Where(rig.IsDown));
                float fx = (float)(UniversalLegacyBindingMap.ScaleStickAxis(x) / 30000.0);
                float fy = (float)(UniversalLegacyBindingMap.ScaleStickAxis(y) / 30000.0);
                JsmStickReference.ProcessDeadZones(ref fx, ref fy, 0.15f, 0.9f);
                float ax = Math.Abs(fx), ay = Math.Abs(fy);
                string jsm = (fy > 0.5f * ax ? "W" : "") + (fx < -0.5f * ay ? "A" : "") + (fy < -0.5f * ax ? "S" : "") + (fx > 0.5f * ay ? "D" : "");
                if (app != jsm)
                {
                    differing.Add(degrees);
                    text.Append(degrees).Append(": app ").Append(app).Append(" jsm ").Append(jsm).Append("; ");
                }

                rig.SetStick(UniversalInputId.LeftStick, 0.0, 0.0).Tick(3);
            }

            ranges = text.ToString();
            return differing;
        }

        // ---- spike b: deadzones --------------------------------------------------------------------
        //
        // JSM (processDeadZones, outer = 1 - STICK_DEADZONE_OUTER): radial. Length <= inner gives 0; length >= outer
        // gives the unit vector; between, the vector keeps its direction and its length becomes
        // (length - inner) / (outer - inner).
        // App (StickDeadZone, DeadZone = inner, MaxZone = 1 - outer): the same since G19. Until then it worked per
        // axis, (|v| - inner * |cos|) / (MaxZone - inner * |cos|) for x, which matched JSM only on the axes (at 45
        // degrees it gave 0.4410 at half deflection and 1.0706 at full, sqrt(2) at a square gate corner, and bent the
        // direction: 28.32 degrees for 30). Now the vector keeps its direction and is scaled radially everywhere.
        [TestMethod]
        public void SpikeB_DeadzoneSemantics()
        {
            StickDeadZone app = new StickDeadZone(0.15, 0.9, 0.0);
            (double X, double Y) App(double x, double y)
            {
                app.CalcOutValues(UniversalLegacyBindingMap.ScaleStickAxis(x), UniversalLegacyBindingMap.ScaleStickAxis(y), 30000, 30000,
                    out double ox, out double oy);
                return (ox, oy);
            }

            (double X, double Y) Jsm(double x, double y)
            {
                // The same whole stick units the app reads.
                float fx = (float)(UniversalLegacyBindingMap.ScaleStickAxis(x) / 30000.0), fy = (float)(UniversalLegacyBindingMap.ScaleStickAxis(y) / 30000.0);
                JsmStickReference.ProcessDeadZones(ref fx, ref fy, 0.15f, 0.9f);
                return (fx, fy);
            }

            // On the axis: the same ramp (JSM's single precision aside).
            foreach (double v in new[] { 0.1, 0.16, 0.3, 0.5, 0.75, 0.89, 0.95, 1.0 })
            {
                Assert.AreEqual(Jsm(v, 0).X, App(v, 0).X, 1e-6, "x " + v);
                Assert.AreEqual(Jsm(0, v).Y, App(0, v).Y, 1e-6, "y " + v);
            }

            // Off the axis. Half deflection at 45 degrees: length 0.4667 in both.
            (double ax, double ay) = App(0.5 * Math.Sqrt(0.5), 0.5 * Math.Sqrt(0.5));
            (double jx, double jy) = Jsm(0.5 * Math.Sqrt(0.5), 0.5 * Math.Sqrt(0.5));
            Assert.AreEqual(0.4667, Math.Sqrt(jx * jx + jy * jy), 1e-3);
            Assert.AreEqual(Math.Sqrt(jx * jx + jy * jy), Math.Sqrt(ax * ax + ay * ay), 1e-6);

            // Full deflection at 45 degrees on the unit circle: length 1 in both.
            (ax, ay) = App(Math.Sqrt(0.5), Math.Sqrt(0.5));
            (jx, jy) = Jsm(Math.Sqrt(0.5), Math.Sqrt(0.5));
            Assert.AreEqual(1.0, Math.Sqrt(jx * jx + jy * jy), 1e-6);
            Assert.AreEqual(1.0, Math.Sqrt(ax * ax + ay * ay), 1e-6);

            // Full deflection at 20 degrees from the x axis: (0.940, 0.342) in both.
            (ax, ay) = App(Math.Cos(20 * Math.PI / 180), Math.Sin(20 * Math.PI / 180));
            (jx, jy) = Jsm(Math.Cos(20 * Math.PI / 180), Math.Sin(20 * Math.PI / 180));
            Assert.AreEqual(jx, ax, 1e-6);
            Assert.AreEqual(jy, ay, 1e-6);
            Assert.AreEqual(0.342, ay, 1e-3);

            // A square gate corner (both axes full): length 1 in both.
            (ax, ay) = App(1.0, 1.0);
            Assert.AreEqual(1.0, Math.Sqrt(ax * ax + ay * ay), 1e-9);

            // Between inner and outer the direction is kept: at 30 degrees from x, length 0.5, both point at 30 degrees.
            (ax, ay) = App(0.5 * Math.Cos(Math.PI / 6), 0.5 * Math.Sin(Math.PI / 6));
            (jx, jy) = Jsm(0.5 * Math.Cos(Math.PI / 6), 0.5 * Math.Sin(Math.PI / 6));
            Assert.AreEqual(30.0, Math.Atan2(jy, jx) * 180 / Math.PI, 0.01, "30 degrees in whole stick units");
            Assert.AreEqual(Math.Atan2(jy, jx) * 180 / Math.PI, Math.Atan2(ay, ax) * 180 / Math.PI, 1e-4);
        }

        // ---- spike c: STICK_SENS -----------------------------------------------------------------
        //
        // JSM: counts per second = STICK_SENS * REAL_WORLD_CALIBRATION / IN_GAME_SENS at full deflection (x and y
        // separately). App: DegreesPerSecond / 360 * CalibCounts, vertical times VerticalScale, and the merge keeps
        // CalibCounts = RWC * 360 / IN_GAME_SENS. So DegreesPerSecond = STICK_SENS x and VerticalScale = y / x are
        // exact (at full deflection on an axis, for every calibration).
        [TestMethod]
        [DataRow(40.0, 1.0)]
        [DataRow(40.0, 2.0)]
        [DataRow(5.3333, 1.0)]
        [DataRow(5.3333, 2.0)]
        public void SpikeC_StickSensIsDegreesPerSecondAtTheProfileCalibration(double rwc, double inGameSens)
        {
            UniversalProfile model = JsmStickKit.ProfileWithRightStick(rwc, inGameSens, JsmStickKit.AimPayload(450, 225, 0.15, 0.1));
            Assert.AreEqual(rwc * 360.0 / inGameSens, (double)model.ProfileSettings["CalibCounts"], 1e-6);
            using (JsmStickParityTests.StickAppRig app = new JsmStickParityTests.StickAppRig(model, 1000))
            {
                (double x, double _) = app.Step(1.0, 0.0);
                Assert.AreEqual(450.0 * rwc / inGameSens * 0.001, x, 1e-9);
                (double _, double y) = app.Step(0.0, 1.0);
                Assert.AreEqual(-225.0 * rwc / inGameSens * 0.001, y, 1e-9, "up is negative mouse y, as JSM's -camSpeedY");
            }
        }

        // ---- spike d: flick stick ------------------------------------------------------------------
        //
        // Same: the flick shape (1 - (1 - t)^2 over FLICK_TIME * (|angle| / pi)^FLICK_TIME_EXPONENT), the snap
        // (FLICK_SNAP_MODE NONE/FOUR/EIGHT = SnapAngle Off/Ninety/FortyFive, the strength lerp), the front deadzone
        // angle, the smoothing function and its thresholds (ROTATE_SMOOTH_OVERRIDE, -1 = 0.01 rad steps), FLICK_ONLY
        // (no rotation) and ROTATE_ONLY (no flick), the start threshold (FlickThreshold = 1 - outer).
        // Different (pinned below): the first poll, the release threshold, the smoothing window, the defaults.
        [TestMethod]
        public void SpikeD_TheAppStartsAFlickOnePollEarlier()
        {
            UniversalProfile model = JsmStickKit.ProfileWithRightStick(40, 1, JsmStickKit.Payload(JsmStickParityTests.Flick));
            JsmStickReference jsm = new JsmStickReference { StickMode = JsmStickReference.Mode.Flick };
            List<double> app = new List<double>(), reference = new List<double>();
            using (JsmStickParityTests.StickAppRig rig = new JsmStickParityTests.StickAppRig(model, 125))
            {
                for (int i = 0; i < 16; i++)
                {
                    app.Add(rig.Step(1.0, 0.0).X);
                    reference.Add(jsm.Step(1.0f, 0.0f, 0.008f).RawX);
                }
            }

            // 90 degrees at RWC 40 is 3600 counts over FLICK_TIME 0.1 s: 12.5 polls at 125 Hz.
            Assert.AreEqual(552.96, app[0], 1e-6);
            Assert.AreEqual(0.0, reference[0], 1e-9, "JoyShockMapper's flick starts at the poll after the stick reaches the edge");
            for (int i = 1; i < 15; i++)
            {
                Assert.AreEqual(app[i - 1], reference[i], Math.Abs(app[i - 1]) * 1e-6 + 1e-3, "poll " + i);
            }

            Assert.AreEqual(3600.0, app.Sum(), 1e-6);
        }

        // JoyShockMapper keeps flicking (turning with the stick) until the processed length drops below 0.9, which
        // with inner 0.15 and outer 0.1 is a raw length of 0.825; the app stops at FlickThreshold (0.9 raw).
        [TestMethod]
        public void SpikeD_JsmKeepsTurningBetweenTheThresholds()
        {
            UniversalProfile model = JsmStickKit.ProfileWithRightStick(40, 1, JsmStickKit.Payload(JsmStickParityTests.RotateOnly));
            JsmStickReference jsm = new JsmStickReference { StickMode = JsmStickReference.Mode.RotateOnly };
            double appTotal = 0.0, jsmTotal = 0.0;
            using (JsmStickParityTests.StickAppRig rig = new JsmStickParityTests.StickAppRig(model, 1000))
            {
                // Out to the edge, then a quarter turn at radius 0.86 over 250 ms.
                rig.Step(0.0, 1.0);
                jsm.Step(0.0f, 1.0f, 0.001f);
                for (int i = 1; i <= 250; i++)
                {
                    double a = Math.PI / 2 * i / 250;
                    double x = 0.86 * Math.Sin(a), y = 0.86 * Math.Cos(a);
                    appTotal += rig.Step(x, y).X;
                    jsmTotal += jsm.Step((float)(UniversalLegacyBindingMap.ScaleStickAxis(x) / 30000.0),
                        (float)(UniversalLegacyBindingMap.ScaleStickAxis(y) / 30000.0), 0.001f).RawX;
                }
            }

            Assert.AreEqual(0.0, appTotal, 1e-9, "the app stopped turning below 0.9");
            Assert.IsTrue(jsmTotal > 3000.0, "JSM turned with the stick: " + jsmTotal.ToString(CultureInfo.InvariantCulture));
        }

        // The rotation smoothing window: JoyShockMapper averages over ceil(64 / TICK_TIME) samples, 22 with the
        // default TICK_TIME 3, at any poll rate; the app over 64 ms of polls (8 at 125 Hz, 16 at 250, 64 at 1000).
        [TestMethod]
        public void SpikeD_TheSmoothingWindowFollowsThePollRateInTheApp()
        {
            Assert.AreEqual(22, Math.Min(256, (int)Math.Ceiling(64.0f / 3.0f)));
            foreach ((int rate, int samples) in new[] { (125, 8), (250, 16), (1000, 64) })
            {
                Assert.AreEqual(samples, Math.Clamp((int)Math.Ceiling(0.064 / (1.0 / rate)), 1, 256), rate + " Hz");
            }
        }

        // Defaults and ranges that differ: the app's flick defaults are not JSM's, so a new flick stick made in the
        // UI is not a JSM default flick stick.
        [TestMethod]
        public void SpikeD_FlickDefaultsAndRanges()
        {
            StickFlickStick flick = new StickFlickStick();
            Assert.AreEqual(0.7, flick.FlickThreshold, "JSM flicks at 1 - outer = 0.9");
            Assert.AreEqual(7.0, flick.FrontAngleDeadzone, "JSM FLICK_DEADZONE_ANGLE 0");
            Assert.AreEqual(2.5, flick.ReleaseDampeningSpeed, "JSM has no release dampening");
            Assert.AreEqual(0.1, flick.FlickTime);
            Assert.AreEqual(0.0, flick.FlickTimeExponent);
            Assert.AreEqual(-1.0, flick.RotateSmoothOverride);
            Assert.AreEqual(1.0, flick.SnapStrength);

            // Ranges: JSM's FLICK_TIME_EXPONENT is any finite number, the app keeps 0..1; ROTATE_SMOOTH_OVERRIDE is
            // unfiltered in JSM, the app keeps -1..1; FLICK_TIME has a minimum of 0.0001 in JSM and none in the app.
            flick.FlickTimeExponent = 2.0;
            Assert.AreEqual(1.0, flick.FlickTimeExponent);
            flick.RotateSmoothOverride = 3.0;
            Assert.AreEqual(1.0, flick.RotateSmoothOverride);
            flick.FlickTime = 0.0;
            Assert.AreEqual(0.0, flick.FlickTime);
        }

        // JoyShockMapper's angle wrap (fmod with M_PI in double, stored in a float) leaves 8.7e-8 rad of angle change
        // on a held stick, so a held flick stick drifts by about 0.0002 counts a poll at RWC 40 (0.2 counts a second
        // at 1000 Hz). A quirk of JSM, reproduced by the reference; the app sends nothing.
        [TestMethod]
        public void SpikeD_JsmDriftsSlightlyWhileAFlickStickIsHeld()
        {
            JsmStickReference jsm = new JsmStickReference { StickMode = JsmStickReference.Mode.RotateOnly };
            float last = 0.0f;
            for (int i = 0; i < 100; i++) last = jsm.Step(0.0f, 1.0f, 0.001f).RawX;
            Assert.AreEqual(-2.0e-4, last, 1e-5);
        }

        // ---- spike e: the classic editor's type switch and how sticks are stored ---------------------
        //
        // StickBindEditViewModel.PrepareNewAction builds a brand new action of the chosen type: device defaults
        // (StickMouse DeadZone 0.1, StickPadAction DeadZone 0.2 with WASD directions), the flick stick with the
        // profile's calibration; nothing of the old action is carried over (MigrateActionId keeps only the id).
        // Sticks are bound as UniversalInputId.LeftStick / RightStick (value kind Stick2D, legacy ids "LeftStick" /
        // "RightStick"); the runtime puts any Stick* action bound there into the layer's stickActionDict.
        [TestMethod]
        public void SpikeE_TheClassicEditorStartsANewActionOnATypeSwitch()
        {
            UniversalProfile model = JsmStickKit.ProfileWithRightStick(40, 1, JsmStickKit.AimPayload(999, 999, 0.33, 0.2));
            JsmRig rig = JsmRig.FromModel(model);
            StickMouse old = (StickMouse)rig.Mapper.ActionProfile.CurrentActionSet.CurrentActionLayer.stickActionDict["RightStick"];
            Assert.AreEqual(999.0, old.DegreesPerSecond);

            StickBindEditViewModel editor = new StickBindEditViewModel(rig.Mapper, old);
            StickMouse mouse = (StickMouse)editor.PrepareNewAction(3);
            Assert.AreEqual(StickMouse.DefaultDegreesPerSecond, mouse.DegreesPerSecond, "not carried over");
            Assert.AreEqual(0.1, mouse.DeadMod.DeadZone);
            Assert.AreEqual(1.0, mouse.DeadMod.MaxZone);
            StickFlickStick flick = (StickFlickStick)editor.PrepareNewAction(6);
            Assert.AreEqual(40.0, flick.RealWorldCalibration);
            Assert.AreEqual(0.7, flick.FlickThreshold);
            StickPadAction pad = (StickPadAction)editor.PrepareNewAction(2);
            Assert.AreEqual(0.2, pad.DeadMod.DeadZone);
            Assert.IsNotNull(pad.EventCodes4[(int)StickPadAction.DpadDirections.Up]);

            editor.MigrateActionId(mouse);
            Assert.AreEqual(old.Id, mouse.Id, "only the id is kept");

            foreach (UniversalInputId stick in new[] { UniversalInputId.LeftStick, UniversalInputId.RightStick })
            {
                Assert.AreEqual(UniversalInputValueKind.Stick2D, UniversalInputCatalog.GetMetadata(stick).ValueKind);
                Assert.IsTrue(UniversalLegacyBindingMap.TryGetBinding(stick, out UniversalRuntimeBinding binding));
                Assert.AreEqual(stick.ToString(), binding.LegacyBindingId);
            }
        }

        // ---- spike f: JSM defaults per stick (main.cpp initJsmSettings at bb69784) --------------------
        //
        // LEFT_STICK_MODE and RIGHT_STICK_MODE NO_MOUSE (both sticks), LEFT/RIGHT_RING_MODE OUTER, STICK_SENS 360 360,
        // STICK_POWER 1, LEFT/RIGHT_STICK_DEADZONE_INNER 0.15 and _OUTER 0.1, FLICK_TIME 0.1 (minimum 0.0001),
        // FLICK_TIME_EXPONENT 0, FLICK_SNAP_MODE NONE, FLICK_SNAP_STRENGTH 1, FLICK_DEADZONE_ANGLE 0,
        // ROTATE_SMOOTH_OVERRIDE -1, STICK_ACCELERATION_RATE 0, STICK_ACCELERATION_CAP 1000000. The interpreter starts
        // from the same values (the command table's defaults).
        [TestMethod]
        public void SpikeF_JsmStickDefaults()
        {
            JsmDefaults defaults = JsmDefaults.For(JsmCommandTable.Default);
            string Text(string key) => defaults.TryGet(key, out JsmValue value) ? value.Format() : "(none)";

            Assert.AreEqual("NO_MOUSE", Text("LEFT_STICK_MODE"));
            Assert.AreEqual("NO_MOUSE", Text("RIGHT_STICK_MODE"));
            Assert.AreEqual("OUTER", Text("LEFT_RING_MODE"));
            Assert.AreEqual("OUTER", Text("RIGHT_RING_MODE"));
            Assert.IsTrue(defaults.TryGet("STICK_SENS", out JsmValue sens));
            Assert.AreEqual(360.0, sens.X);
            Assert.AreEqual(360.0, sens.Y);
            foreach ((string key, double value) in new[]
            {
                ("STICK_POWER", 1.0), ("LEFT_STICK_DEADZONE_INNER", 0.15), ("RIGHT_STICK_DEADZONE_INNER", 0.15),
                ("LEFT_STICK_DEADZONE_OUTER", 0.1), ("RIGHT_STICK_DEADZONE_OUTER", 0.1), ("FLICK_TIME", 0.1),
                ("FLICK_TIME_EXPONENT", 0.0), ("FLICK_SNAP_STRENGTH", 1.0), ("FLICK_DEADZONE_ANGLE", 0.0),
                ("ROTATE_SMOOTH_OVERRIDE", -1.0), ("STICK_ACCELERATION_RATE", 0.0), ("STICK_ACCELERATION_CAP", 1000000.0),
            })
            {
                Assert.IsTrue(defaults.TryGet(key, out JsmValue v), key);
                Assert.AreEqual(value, v.X, 1e-6, key);
            }

            Assert.AreEqual("NONE", Text("FLICK_SNAP_MODE"));
        }

        // ---- spike g: stick settings as mode shifts --------------------------------------------------
        //
        // JoyShockMapper can chord every stick setting (`R,RIGHT_STICK_MODE = AIM`, `R,STICK_SENS = 100`). The app's
        // lightweight chord features are the Chorded press (button bindings), the Button Sensitivity Override and
        // the trigger sensitivity modifier (gyro sensitivity only) and the gyro invert gate: none changes a stick
        // action or its settings while a button is held. Only action layers could, and the text does not build
        // layers (Step 11). So these lines stay not applied, reported once each, and change nothing.
        [TestMethod]
        public void SpikeG_StickModeShiftsHaveNoLightweightFeature()
        {
            string text = "RIGHT_STICK_MODE = AIM\nR,RIGHT_STICK_MODE = FLICK\nR,STICK_SENS = 100\nL,LEFT_STICK_DEADZONE_INNER = 0.3";
            JsmScriptState state = JsmMergeTestKit.State(text);
            Assert.IsTrue(state.Settings.HasChord("RIGHT_STICK_MODE", JsmButton.R));
            Assert.IsTrue(state.Settings.HasChord("STICK_SENS", JsmButton.R));

            UniversalProfile start = JsmBaseline.CreateProfile("g");
            JsmMergeResult with = JsmMergeTestKit.Merge(start.Clone(), text);
            JsmMergeResult without = JsmMergeTestKit.Merge(start.Clone(), "RIGHT_STICK_MODE = AIM");
            Assert.AreEqual(JsmMergeTestKit.Json(without.Model).ToString(), JsmMergeTestKit.Json(with.Model).ToString(),
                "the chorded lines change nothing");
            string report = with.Report.Render();
            // Step 12a words the stick lines as the owner asked.
            StringAssert.Contains(report, "R,RIGHT_STICK_MODE: Stick mode shifts are not supported in the app yet. This line is not applied.");
            StringAssert.Contains(report, "R,STICK_SENS: Stick mode shifts are not supported in the app yet. This line is not applied.");
            StringAssert.Contains(report, "L,LEFT_STICK_DEADZONE_INNER: Stick mode shifts are not supported in the app yet. This line is not applied.");
        }
    }
}
