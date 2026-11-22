using System.Globalization;
using System.Reflection;
using System.Text;
using DS4MapperTest;
using DS4MapperTest.GyroActions;
using DS4MapperTest.MapperUtil;
using DS4MapperTest.Jsm.Translation;
using DS4MapperTest.Universal;
using DS4MapperTest.Universal.Mapping;
using DS4MapperTest.Universal.Profiles;
using Newtonsoft.Json.Linq;

namespace DS4MapperUnitTests.Jsm
{
    // Gyro feel parity. The same deterministic gyro streams go
    // through JsmGyroReference (JoyShockMapper's gyro step) and through the app: a profile
    // built from JSM text on the JSM baseline, loaded in the real UniversalMapper, with the
    // integer mouse counts recorded at the output handler. Per poll the movement before
    // rounding is compared (relative 1e-6); over the stream the whole counts are compared
    // (within 1 per second). Every run is printed, with the mouse offset off and on.
    //
    // Axis convention: the app's yaw maps to JoyShockLibrary's -Y and pitch to -X, which is
    // what makes the default MOUSE_X_FROM_GYRO_AXIS = Y and MOUSE_Y_FROM_GYRO_AXIS = X move
    // the pointer the same way in both.
    [TestClass]
    public class JsmGyroParityTests
    {
        public TestContext TestContext { get; set; }

        private const double Seconds = 2.0;
        private const double RelativeTolerance = 1e-6;
        private static readonly int[] Rates = { 125, 250, 1000 };
        private static readonly double[] Calibrations = { 40.0, 5.3333 };

        // ---- streams (deg/s in the app's yaw, pitch, roll) ----------------------------------

        private sealed class Stream
        {
            public string Name;
            public Func<int, int, (double Yaw, double Pitch, double Roll)> At; // (poll index, rate)
        }

        private static readonly Stream[] Streams =
        {
            new Stream { Name = "slow 2 deg/s", At = (i, rate) => (2.0, 0.0, 0.0) },
            new Stream { Name = "steady 90 deg/s", At = (i, rate) => (90.0, 0.0, 0.0) },
            new Stream
            {
                // a 100 ms half-sine flick of 600 deg/s every 250 ms, alternating direction, plus a little pitch
                Name = "flicks",
                At = (i, rate) =>
                {
                    double t = (double)i / rate;
                    int flick = (int)(t / 0.25);
                    double phase = t - flick * 0.25;
                    double sign = flick % 2 == 0 ? 1.0 : -1.0;
                    double yaw = phase < 0.1 ? sign * 600.0 * Math.Sin(Math.PI * phase / 0.1) : 0.0;
                    return (yaw, yaw * 0.1, 0.0);
                },
            },
            new Stream
            {
                // seeded hand-shake noise of up to 3 deg/s on yaw and pitch
                Name = "noise",
                At = (i, rate) =>
                {
                    Random random = new Random(unchecked(i * 7919 + rate));
                    return (random.NextDouble() * 6.0 - 3.0, random.NextDouble() * 6.0 - 3.0, 0.0);
                },
            },
        };

        // ---- one run --------------------------------------------------------------------------

        private sealed class Result
        {
            public string Label;
            public int AppX, AppY, JsmX, JsmY;
            public double MaxRelative;
            public int TickMismatches;
            public double Seconds;

            public bool TotalsWithinTolerance =>
                Math.Abs(AppX - JsmX) <= Math.Ceiling(Seconds) && Math.Abs(AppY - JsmY) <= Math.Ceiling(Seconds);

            public override string ToString()
            {
                return string.Format(CultureInfo.InvariantCulture,
                    "{0,-58} app {1,7} {2,7} | jsm {3,7} {4,7} | diff {5,5} {6,5} | max rel/poll {7:E2}, polls off {8}",
                    Label, AppX, AppY, JsmX, JsmY, AppX - JsmX, AppY - JsmY, MaxRelative, TickMismatches);
            }
        }

        private static string Text(double rwc, string sensitivity)
        {
            return "REAL_WORLD_CALIBRATION = " + rwc.ToString("R", CultureInfo.InvariantCulture) +
                "\nIN_GAME_SENS = 1\n" + sensitivity;
        }

        private static JsmGyroReference Reference(double rwc, int rate, bool blend)
        {
            JsmGyroReference jsm = new JsmGyroReference
            {
                // The text's number is single precision in both programs.
                RealWorldCalibration = (float)rwc,
                InGameSens = 1.0f,
                TickTimeMs = 1000.0f / rate,
            };
            if (blend)
            {
                jsm.MinSensX = jsm.MinSensY = 1.0f;
                jsm.MaxSensX = jsm.MaxSensY = 3.0f;
                jsm.MinThreshold = 5.0f;
                jsm.MaxThreshold = 50.0f;
            }
            else
            {
                jsm.SetGyroSens(1.0f, 1.0f);
            }

            return jsm;
        }

        private const string Linear = "GYRO_SENS = 1";
        private const string Blend = "MIN_GYRO_SENS = 1\nMAX_GYRO_SENS = 3\nMIN_GYRO_THRESHOLD = 5\nMAX_GYRO_THRESHOLD = 50";

        private static Result Run(Stream stream, int rate, double rwc, bool blend, bool useMouseOffset,
            double seconds = Seconds, string extraText = "", GyroSpaceChoice referenceSpace = GyroSpaceChoice.LocalSpace,
            (double X, double Y, double Z) gravity = default, Action<JsmGyroReference> configure = null)
        {
            UniversalProfile model = JsmMergeTestKit.Merge(JsmBaseline.CreateProfile("parity"),
                Text(rwc, blend ? Blend : Linear) + extraText).Model;
            if (useMouseOffset)
            {
                ((JObject)JsmMergeTestKit.PayloadOf(model, UniversalInputId.Gyroscope)["Settings"])["UseMouseOffset"] = true;
            }

            JsmGyroReference jsm = Reference(rwc, rate, blend);
            jsm.Space = referenceSpace;
            configure?.Invoke(jsm);
            Result result = new Result
            {
                Label = string.Format(CultureInfo.InvariantCulture, "{0}, {1} Hz, RWC {2}, {3}, offset {4}",
                    stream.Name, rate, rwc, blend ? "blend 1-3" : "sens 1", useMouseOffset ? "ON" : "off"),
                Seconds = seconds,
            };

            using (AppRig app = new AppRig(model, rate, gravity))
            {
                int polls = (int)Math.Round(seconds * rate);
                for (int i = 0; i < polls; i++)
                {
                    (double yaw, double pitch, double roll) = stream.At(i, rate);
                    (double appX, double appY) = app.Step(yaw, pitch, roll);

                    // The same motion in JoyShockMapper's (GamepadMotion) axes, through the app's
                    // own conversion for this controller's sensor convention.
                    GyroMotionAxisAdapter.ToMotionSpace(app.Mapper.GyroSensorConventionDeviceType,
                        yaw, pitch, roll, gravity.X, gravity.Y, gravity.Z,
                        out double inGyroX, out double inGyroY, out double inGyroZ,
                        out double accelX, out double accelY, out double accelZ);
                    (int _, int _, float rawX, float rawY) = jsm.Step((float)inGyroX, (float)inGyroY, (float)inGyroZ,
                        (float)(GravitySign * accelX), (float)(GravitySign * accelY), (float)(GravitySign * accelZ), 1.0f / rate);

                    double relative = Math.Max(Relative(appX, rawX), Relative(appY, rawY));
                    result.MaxRelative = Math.Max(result.MaxRelative, relative);
                    if (relative > RelativeTolerance) result.TickMismatches++;
                }

                result.AppX = app.TotalX;
                result.AppY = app.TotalY;
            }

            result.JsmX = jsm.TotalX;
            result.JsmY = jsm.TotalY;
            return result;
        }

        // The gravity GamepadMotion reports for a still pad, as a multiple of its accelerometer.
        private const double GravitySign = -1.0;

        private static double Relative(double app, double jsm)
        {
            double scale = Math.Max(Math.Abs(app), Math.Abs(jsm));
            return scale < 1e-9 ? 0.0 : Math.Abs(app - jsm) / scale;
        }

        // ---- the app side: the real UniversalMapper ------------------------------------------

        private sealed class AppRig : IDisposable
        {
            private static readonly FieldInfo XMotion = typeof(GyroMouse).GetField("xMotion", BindingFlags.Instance | BindingFlags.NonPublic);
            private static readonly FieldInfo YMotion = typeof(GyroMouse).GetField("yMotion", BindingFlags.Instance | BindingFlags.NonPublic);

            private readonly JsmMergeTestKit.CountingOutput recorder = new JsmMergeTestKit.CountingOutput();
            private readonly UniversalController controller;
            private readonly long periodTicks;
            private readonly (double X, double Y, double Z) gravity;
            private long sequence;

            public UniversalMapper Mapper { get; }
            public int TotalX => recorder.X;
            public int TotalY => recorder.Y;

            public AppRig(UniversalProfile model, int rate, (double X, double Y, double Z) gravity)
            {
                SendInputMapping mapping = new SendInputMapping();
                ProfileSerializer.EventInputMapper = mapping;
                controller = new UniversalController(
                    new UniversalControllerIdentity(Guid.NewGuid(), UniversalControllerBackendIds.Sdl3, "parity",
                        new UniversalDeviceIdentity(UniversalControllerBackendIds.Sdl3, "parity"), DateTimeOffset.UnixEpoch),
                    JsmRig.Capabilities(),
                    UniversalControllerStateSnapshot.Disconnected());
                Mapper = new UniversalMapper(controller, model.Clone());
                Mapper.Start(recorder, mapping);
                JsmMergeTestKit.EndStartupGyroCalibration(Mapper);
                periodTicks = TimeSpan.TicksPerSecond / rate;
                this.gravity = gravity;

                // A still first poll, so the stream's first poll has a real elapsed time.
                Report(0.0, 0.0, 0.0);
            }

            public GyroMouse Action => (GyroMouse)Mapper.ActionProfile.CurrentActionSet.CurrentActionLayer.gyroActionDict["Gyroscope"];

            // One poll; returns the action's movement before rounding.
            public (double X, double Y) Step(double yawDps, double pitchDps, double rollDps)
            {
                Report(yawDps, pitchDps, rollDps);
                GyroMouse action = Action;
                return ((double)XMotion.GetValue(action), (double)YMotion.GetValue(action));
            }

            private void Report(double yawDps, double pitchDps, double rollDps)
            {
                Dictionary<UniversalInputId, UniversalInputValue> values = new Dictionary<UniversalInputId, UniversalInputValue>();
                foreach (UniversalInputMetadata metadata in UniversalInputCatalog.All)
                {
                    switch (metadata.ValueKind)
                    {
                        case UniversalInputValueKind.DigitalButton:
                            values[metadata.Id] = UniversalInputValue.DigitalButton(false);
                            break;
                        case UniversalInputValueKind.AnalogAxis1D:
                            values[metadata.Id] = UniversalInputValue.AnalogAxis(0.0);
                            break;
                        case UniversalInputValueKind.Stick2D:
                            values[metadata.Id] = UniversalInputValue.Stick(0.0, 0.0);
                            break;
                    }
                }

                const double toRadians = Math.PI / 180.0;
                values[UniversalInputId.Gyroscope] = UniversalInputValue.Gyroscope(pitchDps * toRadians, yawDps * toRadians, rollDps * toRadians);
                values[UniversalInputId.Accelerometer] = UniversalInputValue.Accelerometer(
                    gravity.X * 9.80665, gravity.Y * 9.80665, gravity.Z * 9.80665);
                sequence++;
                Mapper.ProcessSnapshot(new UniversalControllerStateSnapshot(
                    DateTimeOffset.UnixEpoch.AddTicks(sequence * periodTicks), sequence, true, values));
            }

            public void Dispose()
            {
                Mapper.Stop(finalSync: false);
                controller.Dispose();
            }
        }

        // ---- the parity table -------------------------------------------------------------------

        private List<Result> Table(bool useMouseOffset)
        {
            List<Result> results = new List<Result>();
            foreach (Stream stream in Streams)
            {
                foreach (int rate in Rates)
                {
                    foreach (double rwc in Calibrations)
                    {
                        results.Add(Run(stream, rate, rwc, blend: false, useMouseOffset));
                    }

                    if (stream.Name != "slow 2 deg/s")
                    {
                        results.Add(Run(stream, rate, 40.0, blend: true, useMouseOffset));
                    }
                }
            }

            StringBuilder text = new StringBuilder();
            text.AppendLine("gyro parity, mouse offset " + (useMouseOffset ? "ON" : "off") + ", " + Seconds + " s per run (totals X Y in counts)");
            foreach (Result result in results) text.AppendLine(result.ToString());
            TestContext.WriteLine(text.ToString());
            return results;
        }

        // With the offset off, every poll's movement before rounding is JSM's, for every
        // stream, rate, calibration and the blended sensitivity.
        [TestMethod]
        public void OffsetOff_EveryPollMatchesJsmBeforeRounding()
        {
            List<Result> results = Table(useMouseOffset: false);

            List<Result> off = results.Where(result => result.TickMismatches > 0).ToList();
            Assert.AreEqual(0, off.Count, string.Join(" || ", off));
        }

        // The whole counts. The app's mouse route keeps a remainder at 0.01 count precision and
        // drops it when the direction changes or a poll has no motion (Mapper.FlushRelativeRoute);
        // JSM keeps the full float remainder (moveMouse). The runs where that loses more than one
        // count per second are pinned here so a change shows up; all others must be within tolerance.
        [TestMethod]
        public void OffsetOff_TotalCounts()
        {
            List<Result> results = Table(useMouseOffset: false);
            Dictionary<string, (int X, int Y)> knownGaps = KnownRemainderGaps();

            List<string> failures = new List<string>();
            foreach (Result result in results)
            {
                if (knownGaps.TryGetValue(result.Label, out (int X, int Y) gap))
                {
                    if (result.AppX - result.JsmX != gap.X || result.AppY - result.JsmY != gap.Y)
                    {
                        failures.Add("gap changed: " + result);
                    }
                }
                else if (!result.TotalsWithinTolerance)
                {
                    failures.Add("outside tolerance: " + result);
                }
            }

            Assert.AreEqual(0, failures.Count, string.Join(" || ", failures));
        }

        // Filled from the measured table (see the test output); each entry is app minus JSM. With RWC
        // 5.3333 the app stores the decimal 5.3333 (JsmNumber.ToModelValue) while JoyShockMapper keeps
        // the float 5.33330011, 8e-8 apart; at 250 Hz that moves one count across a truncation (a later step:
        // -4 before, -5 since).
        private static Dictionary<string, (int X, int Y)> KnownRemainderGaps()
        {
            return new Dictionary<string, (int X, int Y)>(StringComparer.Ordinal)
            {
                ["slow 2 deg/s, 1000 Hz, RWC 40, sens 1, offset off"] = (-3, 0),
                ["steady 90 deg/s, 250 Hz, RWC 40, sens 1, offset off"] = (-4, 0),
                ["steady 90 deg/s, 250 Hz, RWC 5.3333, sens 1, offset off"] = (-5, 0),
                ["steady 90 deg/s, 250 Hz, RWC 40, blend 1-3, offset off"] = (-3, 0),
                ["steady 90 deg/s, 1000 Hz, RWC 40, sens 1, offset off"] = (-13, 0),
                ["steady 90 deg/s, 1000 Hz, RWC 5.3333, sens 1, offset off"] = (-19, 0),
                ["steady 90 deg/s, 1000 Hz, RWC 40, blend 1-3, offset off"] = (-11, 0),
            };
        }

        // With the offset on, each poll with motion gains the 0.3 count term (its share per axis
        // follows the direction), which is the only difference; the totals are printed.
        [TestMethod]
        public void OffsetOn_TheConstantTermIsTheMeasuredDifference()
        {
            List<Result> on = Table(useMouseOffset: true);
            Stream steadyStream = Streams.Single(stream => stream.Name == "steady 90 deg/s");
            Result steady = on.Single(result => result.Label == "steady 90 deg/s, 125 Hz, RWC 40, sens 1, offset ON");
            Result steadyOff = Run(steadyStream, 125, 40.0, blend: false, useMouseOffset: false);

            // 250 polls of 28.8 counts. JSM: 7200. The app without the offset: 7198 (the remainder
            // gap). With it: 7274, so the offset adds 76 counts in 2 s (0.3 a poll, 75, plus one
            // count the larger per-poll value saves from the remainder truncation).
            Assert.AreEqual(7200, steady.JsmX);
            Assert.AreEqual(7198, steadyOff.AppX);
            Assert.AreEqual(7274, steady.AppX);
            Assert.IsTrue(on.Where(result => !result.Label.StartsWith("noise", StringComparison.Ordinal))
                .All(result => result.TickMismatches > 0), "the offset changes every poll with motion");
        }

        // The gravity spaces, with the pad pitched 45 degrees and turning at 90 deg/s about the
        // vertical. The stream is physically consistent (the accelerometer stays constant in the
        // pad's frame), so the app's sensor fusion keeps the true gravity the reference is given;
        // JSM's gravity is GamepadMotion's, the opposite of the accelerometer (GravitySign). A
        // turn about the vertical is a full turn in the TURN spaces and none in the LEAN spaces.
        // The LEAN spaces are only checked at zero here: a non-zero lean needs an accelerometer
        // that rotates with the pad.
        [TestMethod]
        [DataRow("PLAYER_TURN", GyroSpaceChoice.PlayerTurn, true, 2)]
        [DataRow("WORLD_TURN", GyroSpaceChoice.WorldTurn, true, 1)]
        [DataRow("PLAYER_LEAN", GyroSpaceChoice.PlayerLean, false, 0)]
        [DataRow("WORLD_LEAN", GyroSpaceChoice.WorldLean, false, 0)]
        public void GravitySpaces_MatchJsmTurningAboutTheVertical(string space, GyroSpaceChoice choice, bool turns, int remainderGapX)
        {
            (double, double, double) pitched = (0.0, Math.Cos(Math.PI / 4), Math.Sin(Math.PI / 4));
            Stream turn = new Stream
            {
                Name = "90 deg/s about the vertical, pitched 45",
                At = (i, rate) => (90.0 * Math.Cos(Math.PI / 4), 0.0, -90.0 * Math.Sin(Math.PI / 4)),
            };

            Result result = Run(turn, 250, 40.0, blend: false, useMouseOffset: false, 1.0,
                "\nGYRO_SPACE = " + space, choice, pitched);
            TestContext.WriteLine(space + ": " + result);

            Assert.AreEqual(0, result.TickMismatches, result.ToString());
            Assert.AreEqual(turns ? 3600 : 0, Math.Abs(result.JsmX), result.ToString());
            Assert.AreEqual(remainderGapX, result.AppX - result.JsmX, "the remainder gap: " + result);
            Assert.AreEqual(result.JsmY, result.AppY, result.ToString());
        }

        // GYRO_SMOOTH_TIME and GYRO_SMOOTH_THRESHOLD: JoyShockMapper's smoothing window, in the same single precision, for
        // every stream and poll rate. The window is counted in polls (the poll time stands in for TICK_TIME).
        [TestMethod]
        [DataRow(30.0f, 0.125f)]
        [DataRow(100.0f, 0.05f)]
        [DataRow(1000.0f, 0.3f)]
        public void Smoothing_EveryPollMatchesJsm(float threshold, float time)
        {
            List<Result> mismatched = RunFilterTable(
                "\nGYRO_SMOOTH_THRESHOLD = " + threshold.ToString("R", CultureInfo.InvariantCulture) +
                "\nGYRO_SMOOTH_TIME = " + time.ToString("R", CultureInfo.InvariantCulture),
                jsm => { jsm.GyroSmoothThreshold = threshold; jsm.GyroSmoothTime = time; });
            Assert.AreEqual(0, mismatched.Count, string.Join(" || ", mismatched));
        }

        // GYRO_CUTOFF_SPEED with a recovery speed (the ramp) and without (the hard threshold).
        [TestMethod]
        [DataRow(5.0f, 20.0f)]
        [DataRow(3.0f, 0.0f)]
        [DataRow(10.0f, 10.0f)]
        public void Cutoff_EveryPollMatchesJsm(float speed, float recovery)
        {
            List<Result> mismatched = RunFilterTable(
                "\nGYRO_CUTOFF_SPEED = " + speed.ToString("R", CultureInfo.InvariantCulture) +
                "\nGYRO_CUTOFF_RECOVERY = " + recovery.ToString("R", CultureInfo.InvariantCulture),
                jsm => { jsm.GyroCutoffSpeed = speed; jsm.GyroCutoffRecovery = recovery; });
            Assert.AreEqual(0, mismatched.Count, string.Join(" || ", mismatched));
        }

        // Smoothing first, then the cutoff on the smoothed speed, as JoyShockMapper orders them.
        [TestMethod]
        public void SmoothingThenCutoff_EveryPollMatchesJsm()
        {
            List<Result> mismatched = RunFilterTable(
                "\nGYRO_SMOOTH_THRESHOLD = 60\nGYRO_SMOOTH_TIME = 0.1\nGYRO_CUTOFF_SPEED = 4\nGYRO_CUTOFF_RECOVERY = 12",
                jsm =>
                {
                    jsm.GyroSmoothThreshold = 60.0f;
                    jsm.GyroSmoothTime = 0.1f;
                    jsm.GyroCutoffSpeed = 4.0f;
                    jsm.GyroCutoffRecovery = 12.0f;
                });
            Assert.AreEqual(0, mismatched.Count, string.Join(" || ", mismatched));
        }

        // COUNTER_OS_MOUSE_SPEED: JoyShockMapper divides the mouse calibration by the OS pointer speed, so with Windows'
        // speed 14 (a multiplier of 2) the mouse counts are halved. The totals are compared (the per poll check reads the
        // action before the mapper divides) and the same run without the macro gives twice as many.
        [TestMethod]
        [DataRow(14, 2.0f)]
        [DataRow(6, 0.5f)]
        [DataRow(20, 3.5f)]
        public void CounterOsMouseSpeed_TheMouseCountsAreDividedLikeJsm(int windowsSetting, float multiplier)
        {
            Stream steady = Streams.Single(stream => stream.Name == "steady 90 deg/s");
            Func<double> previous = OsMouseSpeed.Provider;
            try
            {
                OsMouseSpeed.Provider = () => OsMouseSpeed.FromWindowsSetting(windowsSetting);
                Result plain = Run(steady, 250, 40.0, blend: false, useMouseOffset: false, 2.0);
                Result countered = Run(steady, 250, 40.0, blend: false, useMouseOffset: false, 2.0, "\nCOUNTER_OS_MOUSE_SPEED",
                    GyroSpaceChoice.LocalSpace, default, jsm => jsm.OsMouseSpeed = multiplier);
                TestContext.WriteLine(plain + Environment.NewLine + countered);

                // The mouse route keeps a remainder at 0.01 count precision (see OffsetOff_TotalCounts): a few counts a run.
                Assert.IsTrue(Math.Abs(countered.AppX - countered.JsmX) <= 4 && Math.Abs(countered.AppY - countered.JsmY) <= 4, countered.ToString());
                Assert.AreEqual(plain.AppX / multiplier, countered.AppX, 8.0, "the app's counts are divided by " + multiplier);
                Assert.AreEqual(plain.AppY / multiplier, countered.AppY, 8.0, "the app's counts are divided by " + multiplier);
            }
            finally
            {
                OsMouseSpeed.Provider = previous;
            }
        }

        private List<Result> RunFilterTable(string extraText, Action<JsmGyroReference> configure)
        {
            List<Result> results = new List<Result>();
            foreach (Stream stream in Streams)
            {
                foreach (int rate in Rates)
                {
                    results.Add(Run(stream, rate, 40.0, blend: false, useMouseOffset: false, 1.0, extraText,
                        GyroSpaceChoice.LocalSpace, default, configure));
                }
            }

            StringBuilder text = new StringBuilder();
            foreach (Result result in results) text.AppendLine(result.ToString());
            TestContext.WriteLine(text.ToString());
            return results.Where(result => result.TickMismatches > 0).ToList();
        }
    }
}
