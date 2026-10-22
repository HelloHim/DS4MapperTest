using System.Globalization;
using System.Reflection;
using System.Text;
using DS4MapperTest;
using DS4MapperTest.Common;
using DS4MapperTest.StickActions;
using DS4MapperTest.Universal;
using DS4MapperTest.Universal.Mapping;
using DS4MapperTest.Universal.Profiles;
using Newtonsoft.Json.Linq;

namespace DS4MapperUnitTests.Jsm
{
    // Stick feel parity (JSM_PLAN.md Step 12a, commit 1). The same deterministic right stick streams
    // go through JsmStickReference (JoyShockMapper's stick step) and through the app: the stick
    // action configured with the exact JSM values (JsmStickKit), loaded in the real UniversalMapper,
    // with the integer mouse counts recorded at the output handler. Per poll the movement before
    // rounding is compared (relative 1e-6); over the stream the whole counts are compared (within 1
    // per second). Every run is printed. The reference receives exactly what the app's action sees:
    // the stream value rounded to the app's integer stick axis (UniversalLegacyBindingMap.ScaleStickAxis,
    // +-30000) and divided back.
    [TestClass]
    public class JsmStickParityTests
    {
        public TestContext TestContext { get; set; }

        private const double Seconds = 2.0;
        private const double RelativeTolerance = 1e-6;
        private static readonly int[] Rates = { 125, 250, 1000 };
        private static readonly double[] Calibrations = { 40.0, 5.3333 };
        private static readonly double[] InGameSensitivities = { 1.0, 2.0 };

        // ---- streams (right stick x right, y up, in -1..1) ------------------------------------------

        internal sealed class Stream
        {
            public string Name;
            public Func<int, int, (double X, double Y)> At; // (poll index, rate)
        }

        private static (double, double) Polar(double radius, double degreesClockwiseFromUp)
        {
            double a = degreesClockwiseFromUp * Math.PI / 180.0;
            return (radius * Math.Sin(a), radius * Math.Cos(a));
        }

        internal static readonly Stream[] Streams =
        {
            // right, from centre to the edge over the whole run
            new Stream { Name = "slow push", At = (i, rate) => (Math.Min(1.0, (double)i / rate / Seconds), 0.0) },
            new Stream { Name = "full push", At = (i, rate) => (1.0, 0.0) },
            // up and right at 45 degrees, on the unit circle
            new Stream { Name = "full push diagonal", At = (i, rate) => Polar(1.0, 45.0) },
            // one clockwise turn a second on the unit circle, starting up
            new Stream { Name = "circular sweep", At = (i, rate) => Polar(1.0, 360.0 * i / rate) },
            new Stream
            {
                // every 500 ms: out to the edge in 30 ms, hold 100 ms, back to centre in 30 ms
                Name = "quick flick and return",
                At = (i, rate) =>
                {
                    double[] angles = { 90.0, -135.0, 30.0, 180.0 };
                    double t = (double)i / rate;
                    int cycle = (int)(t / 0.5);
                    double phase = t - cycle * 0.5;
                    double radius = phase < 0.03 ? phase / 0.03 : phase < 0.13 ? 1.0 : phase < 0.16 ? (0.16 - phase) / 0.03 : 0.0;
                    return Polar(radius, angles[cycle % angles.Length]);
                },
            },
            new Stream
            {
                // seeded jitter of radius 0.12 to 0.18 in any direction, around the 0.15 inner deadzone
                Name = "noise around the deadzone",
                At = (i, rate) =>
                {
                    Random random = new Random(unchecked(i * 7919 + rate));
                    return Polar(0.12 + random.NextDouble() * 0.06, random.NextDouble() * 360.0);
                },
            },
            // from the edge, through the centre to the opposite edge and back, along a line 26.6 degrees off the axis
            new Stream { Name = "return through the deadzone", At = (i, rate) => (Math.Cos(Math.PI * i / rate), 0.5 * Math.Cos(Math.PI * i / rate)) },
        };

        // ---- configurations -------------------------------------------------------------------------

        internal sealed class Config
        {
            public string Name;
            public JsmStickReference.Mode Mode;
            public float SensX = 360.0f, SensY = 360.0f;
            public float FlickTime = 0.1f, FlickTimeExponent, SnapStrength = 1.0f, DeadzoneAngle, RotateSmoothOverride = -1.0f;
            public int SnapMode;
            public float Inner = 0.15f, Outer = 0.1f;
        }

        // ---- one run --------------------------------------------------------------------------------

        internal sealed class Result
        {
            public string Label;
            public string Mode;
            public string Stream;
            public int AppX, AppY, JsmX, JsmY;
            public double MaxRelative;
            public int Polls, PollMismatches;
            public double Seconds;

            public bool TotalsWithinTolerance =>
                Math.Abs(AppX - JsmX) <= Math.Ceiling(Seconds) && Math.Abs(AppY - JsmY) <= Math.Ceiling(Seconds);

            public override string ToString()
            {
                return string.Format(CultureInfo.InvariantCulture,
                    "{0,-74} app {1,7} {2,7} | jsm {3,7} {4,7} | diff {5,6} {6,6} | max rel/poll {7:E2}, polls off {8}/{9}",
                    Label, AppX, AppY, JsmX, JsmY, AppX - JsmX, AppY - JsmY, MaxRelative, PollMismatches, Polls);
            }
        }

        internal static Result Run(Stream stream, Config config, int rate, double rwc, double inGameSens, double seconds = Seconds)
        {
            UniversalProfile model = JsmStickKit.ProfileWithRightStick(rwc, inGameSens, JsmStickKit.Payload(config));
            JsmStickReference jsm = new JsmStickReference
            {
                StickMode = config.Mode,
                InnerDeadzone = config.Inner,
                OuterDeadzone = config.Outer,
                StickSensX = config.SensX,
                StickSensY = config.SensY,
                // The text's numbers are single precision in JoyShockMapper.
                RealWorldCalibration = (float)rwc,
                InGameSens = (float)inGameSens,
                FlickTime = config.FlickTime,
                FlickTimeExponent = config.FlickTimeExponent,
                FlickSnapMode = config.SnapMode,
                FlickSnapStrength = config.SnapStrength,
                FlickDeadzoneAngle = config.DeadzoneAngle,
                RotateSmoothOverride = config.RotateSmoothOverride,
            };

            Result result = new Result
            {
                Label = string.Format(CultureInfo.InvariantCulture, "{0}, {1}, {2} Hz, RWC {3}, sens {4}",
                    config.Name, stream.Name, rate, rwc, inGameSens),
                Mode = config.Name,
                Stream = stream.Name,
                Seconds = seconds,
            };

            using (StickAppRig app = new StickAppRig(model, rate))
            {
                JsmStickKit.AssertConfigured(app.Action, config, rwc, inGameSens);
                int polls = (int)Math.Round(seconds * rate);
                result.Polls = polls;
                for (int i = 0; i < polls; i++)
                {
                    (double x, double y) = stream.At(i, rate);
                    (double appX, double appY) = app.Step(x, y);

                    int ix = UniversalLegacyBindingMap.ScaleStickAxis(x);
                    int iy = UniversalLegacyBindingMap.ScaleStickAxis(y);
                    (int _, int _, float rawX, float rawY) = jsm.Step((float)(ix / 30000.0), (float)(iy / 30000.0), 1.0f / rate);

                    double relative = Math.Max(Relative(appX, rawX), Relative(appY, rawY));
                    result.MaxRelative = Math.Max(result.MaxRelative, relative);
                    if (relative > RelativeTolerance) result.PollMismatches++;
                }

                result.AppX = app.TotalX;
                result.AppY = app.TotalY;
            }

            result.JsmX = jsm.TotalX;
            result.JsmY = jsm.TotalY;
            return result;
        }

        private static double Relative(double app, double jsm)
        {
            double scale = Math.Max(Math.Abs(app), Math.Abs(jsm));
            return scale < 1e-9 ? 0.0 : Math.Abs(app - jsm) / scale;
        }

        // ---- the app side: the real UniversalMapper ---------------------------------------------

        internal sealed class StickAppRig : IDisposable
        {
            private static readonly FieldInfo MouseXMotion = typeof(StickMouse).GetField("xMotion", BindingFlags.Instance | BindingFlags.NonPublic);
            private static readonly FieldInfo MouseYMotion = typeof(StickMouse).GetField("yMotion", BindingFlags.Instance | BindingFlags.NonPublic);
            private static readonly FieldInfo FlickDeltaX = typeof(StickFlickStick).GetField("tempMouseDeltaX", BindingFlags.Instance | BindingFlags.NonPublic);

            private readonly JsmMergeTestKit.CountingOutput recorder = new JsmMergeTestKit.CountingOutput();
            private readonly UniversalController controller;
            private readonly long periodTicks;
            private long sequence;

            public UniversalMapper Mapper { get; }
            public int TotalX => recorder.X;
            public int TotalY => recorder.Y;

            public StickAppRig(UniversalProfile model, int rate)
            {
                SendInputMapping mapping = new SendInputMapping();
                ProfileSerializer.EventInputMapper = mapping;
                controller = new UniversalController(
                    new UniversalControllerIdentity(Guid.NewGuid(), UniversalControllerBackendIds.Sdl3, "stick parity",
                        new UniversalDeviceIdentity(UniversalControllerBackendIds.Sdl3, "stick parity"), DateTimeOffset.UnixEpoch),
                    JsmRig.Capabilities(),
                    UniversalControllerStateSnapshot.Disconnected());
                Mapper = new UniversalMapper(controller, model.Clone());
                Mapper.Start(recorder, mapping);
                JsmMergeTestKit.EndStartupGyroCalibration(Mapper);
                periodTicks = TimeSpan.TicksPerSecond / rate;

                // A centred first poll, so the stream's first poll has a real elapsed time.
                Report(0.0, 0.0);
            }

            public StickMapAction Action => Mapper.ActionProfile.CurrentActionSet.CurrentActionLayer.stickActionDict["RightStick"];

            // One poll; returns the action's movement before rounding.
            public (double X, double Y) Step(double x, double y)
            {
                Report(x, y);
                switch (Action)
                {
                    case StickMouse mouse:
                        return ((double)MouseXMotion.GetValue(mouse), (double)MouseYMotion.GetValue(mouse));
                    case StickFlickStick flick:
                        return ((double)FlickDeltaX.GetValue(flick), 0.0);
                    default:
                        return (0.0, 0.0);
                }
            }

            private void Report(double x, double y)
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

                values[UniversalInputId.RightStick] = UniversalInputValue.Stick(x, y);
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

        internal static readonly Config Aim = new Config { Name = "AIM", Mode = JsmStickReference.Mode.Aim };
        internal static readonly Config AimScaled = new Config { Name = "AIM 450 225", Mode = JsmStickReference.Mode.Aim, SensX = 450.0f, SensY = 225.0f };
        internal static readonly Config Flick = new Config { Name = "FLICK", Mode = JsmStickReference.Mode.Flick };
        internal static readonly Config FlickOnly = new Config { Name = "FLICK_ONLY", Mode = JsmStickReference.Mode.FlickOnly };
        internal static readonly Config RotateOnly = new Config { Name = "ROTATE_ONLY", Mode = JsmStickReference.Mode.RotateOnly };
        internal static readonly Config FlickTuned = new Config
        {
            Name = "FLICK tuned",
            Mode = JsmStickReference.Mode.Flick,
            FlickTime = 0.2f,
            FlickTimeExponent = 0.5f,
            SnapMode = 4,
            SnapStrength = 0.5f,
            DeadzoneAngle = 10.0f,
            RotateSmoothOverride = 0.05f,
        };

        private static List<Result> table;

        internal static List<Result> Table()
        {
            if (table != null) return table;

            List<Result> results = new List<Result>();
            foreach (Config config in new[] { Aim, Flick, FlickOnly, RotateOnly })
            {
                foreach (Stream stream in Streams)
                {
                    foreach (int rate in Rates)
                    {
                        foreach (double rwc in Calibrations)
                        {
                            foreach (double sens in InGameSensitivities)
                            {
                                results.Add(Run(stream, config, rate, rwc, sens));
                            }
                        }
                    }
                }
            }

            foreach (Config config in new[] { AimScaled, FlickTuned })
            {
                foreach (Stream stream in Streams)
                {
                    foreach (int rate in Rates)
                    {
                        results.Add(Run(stream, config, rate, 40.0, 1.0));
                    }
                }
            }

            table = results;
            return results;
        }

        private void Print(IEnumerable<Result> results, string title)
        {
            StringBuilder text = new StringBuilder();
            text.AppendLine(title + " (" + Seconds + " s per run, totals X Y in counts)");
            foreach (Result result in results) text.AppendLine(result.ToString());
            TestContext.WriteLine(text.ToString());
        }

        [TestMethod]
        public void PrintTheParityTable()
        {
            List<Result> results = Table();
            Print(results, "stick parity");

            StringBuilder summary = new StringBuilder("summary per mode and stream: runs, runs with polls off, runs outside the count tolerance, worst count diff\n");
            foreach (IGrouping<(string Mode, string Stream), Result> group in results.GroupBy(r => (r.Mode, r.Stream)))
            {
                int worst = group.Max(r => Math.Max(Math.Abs(r.AppX - r.JsmX), Math.Abs(r.AppY - r.JsmY)));
                summary.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0,-12} {1,-28} {2,3} {3,3} {4,3} {5,6}",
                    group.Key.Mode, group.Key.Stream, group.Count(), group.Count(r => r.PollMismatches > 0),
                    group.Count(r => !r.TotalsWithinTolerance), worst));
            }

            TestContext.WriteLine(summary.ToString());
            Assert.AreEqual(4 * Streams.Length * Rates.Length * Calibrations.Length * InGameSensitivities.Length + 2 * Streams.Length * Rates.Length,
                results.Count);
        }

        private static IEnumerable<Result> Rows(string mode, params string[] streams)
        {
            return Table().Where(r => r.Mode == mode && (streams.Length == 0 || streams.Contains(r.Stream)));
        }

        // AIM on an axis (the slow push and the full push to the right): every poll is JSM's before rounding, up to
        // JSM's single precision next to the inner deadzone edge (worst measured 1.3e-5, where the poll is a
        // fraction of a count). The whole counts lose only the mouse remainder (G18: the app never sends more,
        // and at most 20 counts fewer in 2 s, at 1000 Hz and RWC 5.3333).
        [TestMethod]
        public void Aim_OnAnAxis_MatchesJsm()
        {
            List<Result> rows = Rows("AIM", "slow push", "full push").Concat(Rows("AIM 450 225", "slow push", "full push")).ToList();
            Assert.AreEqual(30, rows.Count);
            foreach (Result row in rows)
            {
                Assert.IsTrue(row.MaxRelative <= 2e-5, row.ToString());
                Assert.IsTrue(row.AppX <= row.JsmX && row.JsmX - row.AppX <= 20, row.ToString());
                Assert.AreEqual(row.JsmY, row.AppY, row.ToString());
            }

            Assert.IsTrue(rows.Where(r => r.Stream == "full push").All(r => r.PollMismatches == 0));
        }

        // AIM off the axes: the deadzones are applied per axis in the app (spike b), radially in JSM. At the rim the
        // app is faster: full deflection at 45 degrees gives 7.05 % more counts (1436 more in 2 s at RWC 40, STICK_SENS
        // 360), and a polled circle differs by up to 10 % per poll (the circle sums to zero, so its totals hide it).
        // Between the inner and outer zones it is slower: the quick flicks to 90, -135, 30 and 180 degrees give about
        // 3.5 % fewer counts (52 to 55 fewer of about 1470 on X, 65 to 69 of about 1555 on Y).
        [TestMethod]
        public void Aim_OffTheAxes_TheDeadzoneShapeDiffers()
        {
            foreach (Result row in Rows("AIM", "full push diagonal").Where(r => r.Label.Contains("RWC 40,")))
            {
                Assert.AreEqual(1.0705, (double)row.AppX / row.JsmX, 0.001, row.ToString());
                Assert.AreEqual(-row.AppX, row.AppY, row.ToString());
            }

            Assert.AreEqual(1436, Rows("AIM", "full push diagonal").Single(r => r.Label.EndsWith("1000 Hz, RWC 40, sens 1")).AppX
                - Rows("AIM", "full push diagonal").Single(r => r.Label.EndsWith("1000 Hz, RWC 40, sens 1")).JsmX);

            foreach (Result row in Rows("AIM", "circular sweep"))
            {
                Assert.AreEqual(0.0999, row.MaxRelative, 0.001, row.ToString());
                Assert.IsTrue(row.TotalsWithinTolerance, row.ToString());
            }

            foreach (Result row in Rows("AIM", "quick flick and return").Where(r => r.Label.Contains("RWC 40, sens 1")))
            {
                double ratioX = (double)row.AppX / row.JsmX, ratioY = (double)row.AppY / row.JsmY;
                Assert.IsTrue(ratioX > 0.96 && ratioX < 0.97, row.ToString());
                Assert.IsTrue(ratioY > 0.95 && ratioY < 0.96, row.ToString());
            }
        }

        // FLICK, FLICK_ONLY and ROTATE_ONLY: the whole counts match JSM for every stream but a continuous sweep, at every
        // rate and calibration, including the tuned settings (flick time and exponent, snap, deadzone angle, rotation
        // smoothing override). Per poll they do not: the app turns a new flick one poll earlier (spike d), and a held
        // flick stick in JSM drifts by 0.0002 counts a poll (spike d), so the per-poll comparison fails wherever a
        // flick happens.
        [TestMethod]
        public void Flick_TotalsMatchJsm_ExceptWhileSweeping()
        {
            foreach (string mode in new[] { "FLICK", "FLICK_ONLY", "ROTATE_ONLY", "FLICK tuned" })
            {
                foreach (Result row in Rows(mode).Where(r => r.Stream != "circular sweep"))
                {
                    Assert.IsTrue(row.TotalsWithinTolerance, row.ToString());
                    Assert.AreEqual(0, row.AppY, row.ToString());
                }
            }

            Assert.IsTrue(Rows("FLICK", "full push", "quick flick and return").All(r => r.PollMismatches > 0));
            Assert.IsTrue(Rows("FLICK_ONLY", "circular sweep").All(r => r.PollMismatches == 0 && r.AppX == 0 && r.JsmX == 0),
                "FLICK_ONLY never turns with a sweep, as in JSM");
            Assert.IsTrue(new[] { "FLICK", "FLICK_ONLY", "ROTATE_ONLY" }.SelectMany(m => Rows(m, "noise around the deadzone"))
                .All(r => r.PollMismatches == 0 && r.AppX == 0 && r.JsmX == 0), "no flick below the threshold");
        }

        // A continuous sweep (one turn a second on the rim) is smoothed over a different window: JSM averages 22 samples
        // (ceil(64 / TICK_TIME), TICK_TIME 3) at any poll rate, the app 64 ms of polls (8, 16 or 64). The turn is
        // the same in the long run; what differs is how much is still in the window, so the counts in 2 s differ by
        // -1 (125 Hz), +126 (250 Hz) and -313 (1000 Hz) of about 28,600 at RWC 40, and up to 66 % in a poll.
        [TestMethod]
        public void Flick_ASweepIsSmoothedOverADifferentWindow()
        {
            int[] diffs = Rates.Select(rate => Rows("FLICK", "circular sweep").Single(r => r.Label.EndsWith(rate + " Hz, RWC 40, sens 1")))
                .Select(r => r.AppX - r.JsmX).ToArray();
            CollectionAssert.AreEqual(new[] { -1, 126, -313 }, diffs);
            int[] rotateOnly = Rates.Select(rate => Rows("ROTATE_ONLY", "circular sweep").Single(r => r.Label.EndsWith(rate + " Hz, RWC 40, sens 1")))
                .Select(r => r.AppX - r.JsmX).ToArray();
            CollectionAssert.AreEqual(diffs, rotateOnly, "ROTATE_ONLY turns exactly like FLICK during a sweep");
        }
    }
}
