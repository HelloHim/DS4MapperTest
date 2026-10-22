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
            // The stick action's "Circular dead zone" setting (AIM only).
            public bool Circular;
            // The flick stick's release threshold set to JoyShockMapper's (G22); off, the flick ends at the flick threshold.
            public bool JsmRelease;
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
        internal static readonly Config AimCircular = new Config { Name = "AIM circular", Mode = JsmStickReference.Mode.Aim, Circular = true };
        internal static readonly Config AimScaledCircular = new Config { Name = "AIM 450 225 circular", Mode = JsmStickReference.Mode.Aim, SensX = 450.0f, SensY = 225.0f, Circular = true };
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
        internal static readonly Config FlickJsmRelease = new Config { Name = "FLICK jsm release", Mode = JsmStickReference.Mode.Flick, JsmRelease = true };
        internal static readonly Config FlickOnlyJsmRelease = new Config { Name = "FLICK_ONLY jsm release", Mode = JsmStickReference.Mode.FlickOnly, JsmRelease = true };
        internal static readonly Config RotateOnlyJsmRelease = new Config { Name = "ROTATE_ONLY jsm release", Mode = JsmStickReference.Mode.RotateOnly, JsmRelease = true };
        internal static readonly Config FlickTunedJsmRelease = new Config
        {
            Name = "FLICK tuned jsm release",
            Mode = JsmStickReference.Mode.Flick,
            FlickTime = 0.2f,
            FlickTimeExponent = 0.5f,
            SnapMode = 4,
            SnapStrength = 0.5f,
            DeadzoneAngle = 10.0f,
            RotateSmoothOverride = 0.05f,
            JsmRelease = true,
        };

        private static List<Result> table;

        internal static List<Result> Table()
        {
            if (table != null) return table;

            List<Result> results = new List<Result>();
            foreach (Config config in new[] { Aim, AimCircular, Flick, FlickOnly, RotateOnly, FlickJsmRelease, FlickOnlyJsmRelease, RotateOnlyJsmRelease })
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

            foreach (Config config in new[] { AimScaled, AimScaledCircular, FlickTuned, FlickTunedJsmRelease })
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
            Assert.AreEqual(8 * Streams.Length * Rates.Length * Calibrations.Length * InGameSensitivities.Length + 4 * Streams.Length * Rates.Length,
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

        // AIM with the "Circular dead zone" setting on (JSM_PLAN.md G19): the dead zone is applied to the stick's
        // distance from the centre and the direction is kept, as JSM's processDeadZones does. Every stream, the 45
        // degree full push, the quick flicks and the circle on the rim included, then matches JSM per poll before
        // rounding within 1e-6 (worst measured 9.1e-7), and the whole counts lose only the mouse remainder (G18: at most
        // 20 in 2 s, at 1000 Hz and RWC 5.3333; the full pushes never send more than JSM). The streams that sit just
        // above the inner dead zone (the start of the slow push, the line through the centre, the noise) are JSM's single
        // precision there: (length - inner) is a tiny difference and JSM takes it between floats (0.15f is 6e-9 above
        // 0.15), so a poll that moves a ten-thousandth of a count can be 1e-3 apart (measured: slow push 1.3e-5, line
        // 4.6e-6, noise 1.1e-3), with no effect on the whole counts beyond G18.
        [TestMethod]
        public void Aim_CircularDeadZone_MatchesJsm()
        {
            List<Result> rows = Rows("AIM circular").Concat(Rows("AIM 450 225 circular")).ToList();
            Assert.AreEqual(Streams.Length * Rates.Length * (Calibrations.Length * InGameSensitivities.Length + 1), rows.Count);
            Print(rows, "AIM with the circular dead zone");
            string[] innerEdge = { "slow push", "return through the deadzone", "noise around the deadzone" };
            foreach (Result row in rows)
            {
                double bound = row.Stream == "noise around the deadzone" ? 2e-3 : innerEdge.Contains(row.Stream) ? 2e-5 : RelativeTolerance;
                Assert.IsTrue(row.MaxRelative <= bound, row.ToString());
                Assert.IsTrue(Math.Abs(row.JsmX - row.AppX) <= 20 && Math.Abs(row.JsmY - row.AppY) <= 20, row.ToString());
                if (row.Stream.StartsWith("full push", StringComparison.Ordinal))
                {
                    Assert.IsTrue(Math.Abs(row.AppX) <= Math.Abs(row.JsmX) && Math.Abs(row.AppY) <= Math.Abs(row.JsmY), row.ToString());
                }
            }

            // The diagonal that was 7.05 % fast with the setting off is JSM's count (G18 aside).
            Result diagonal = Rows("AIM circular", "full push diagonal").Single(r => r.Label.EndsWith("125 Hz, RWC 40, sens 1"));
            Assert.AreEqual(diagonal.JsmX, diagonal.AppX, 2);

            // JSM's single precision next to the inner dead zone: at length 0.15003 its processed length differs from
            // the exact one by more than 1e-4 of itself.
            float jsmLength = (0.15003f - 0.15f) / (0.9f - 0.15f);
            double exact = (0.15003 - 0.15) / (0.9 - 0.15);
            Assert.IsTrue(Math.Abs(jsmLength - exact) / exact > 1e-4);
        }

        // NO_MOUSE with the "Circular dead zone" setting on, DeadZone = STICK_DEADZONE_INNER (0.15) and DiagonalRange 37
        // (G19, G23): a direction presses from just above the inner dead zone, as in JSM, and the directions match JSM's
        // at every whole degree at full, half and near-inner deflection. JSM holds two directions between 26.565 and
        // 63.435 degrees from an axis (x < -0.5|y| and so on), a diagonal range of 36.87 degrees; the app's range is a
        // whole number of degrees, so with 37 the two directions are held from 0.065 degrees before each of the eight edges
        // (measured in steps of 0.01 degrees: 7 steps an edge, nothing else).
        [TestMethod]
        public void NoMouse_CircularDeadZone_MatchesJsmDirections()
        {
            JsmRig rig = JsmRig.FromText("LUP = W\nLDOWN = S\nLLEFT = A\nLRIGHT = D");
            UniversalProfile model = rig.Model.Clone();
            JsmMergeTestKit.PayloadOf(model, UniversalInputId.LeftStick)["Settings"] =
                new JObject { ["DeadZone"] = 0.15, ["DiagonalRange"] = 37, ["CircularDeadZone"] = true };
            JsmRig circular = JsmRig.FromModel(model);
            StickPadAction runtime = (StickPadAction)circular.Mapper.ActionProfile.CurrentActionSet.CurrentActionLayer.stickActionDict["LeftStick"];
            Assert.IsTrue(runtime.DeadMod.CircularDeadZone);

            Assert.AreEqual("", JsmStickSpikeTests.PressedAt(circular, 0.149));
            Assert.AreEqual("D", JsmStickSpikeTests.PressedAt(circular, 0.151));

            List<double> wholeDegrees = Enumerable.Range(0, 360).Select(d => (double)d).ToList();
            foreach (double radius in new[] { 1.0, 0.5, 0.16 })
            {
                List<double> differing = DirectionDifferences(circular, wholeDegrees, radius, out string ranges);
                TestContext.WriteLine("radius " + radius + ": " + differing.Count + " whole degrees differ " + ranges);
                Assert.AreEqual(0, differing.Count, ranges);
            }

            // Within half a degree of each of JSM's eight band edges, in steps of 0.01 degrees.
            double edge = Math.Atan(0.5) * 180.0 / Math.PI;
            List<double> edges = Enumerable.Range(0, 4).SelectMany(k => new[] { k * 90.0 + edge, k * 90.0 + 90.0 - edge }).ToList();
            List<double> near = edges.SelectMany(e => Enumerable.Range(-50, 101).Select(i => e + i * 0.01)).ToList();
            List<double> fine = DirectionDifferences(circular, near, 1.0, out string fineRanges);
            TestContext.WriteLine("near the edges: " + fine.Count + " of " + near.Count + " differ " + fineRanges);
            Assert.AreEqual(56, fine.Count, fineRanges);
            Assert.IsTrue(fine.All(a => edges.Any(e => Math.Abs(a - e) < 0.066)), fineRanges);
        }

        // The keys the app holds against JSM's (x < -0.5|y| and so on on the deadzone-processed vector, inner 0.15).
        private static List<double> DirectionDifferences(JsmRig rig, IEnumerable<double> degreesClockwiseFromUp, double radius, out string ranges)
        {
            List<double> differing = new List<double>();
            StringBuilder text = new StringBuilder();
            foreach (double degrees in degreesClockwiseFromUp)
            {
                (double x, double y) = Polar(radius, degrees);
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
                    text.Append(degrees.ToString("0.###", CultureInfo.InvariantCulture)).Append(": app ").Append(app).Append(" jsm ").Append(jsm).Append("; ");
                }

                rig.SetStick(UniversalInputId.LeftStick, 0.0, 0.0).Tick(3);
            }

            ranges = text.ToString();
            return differing;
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

        // The flick modes with JoyShockMapper's release threshold (inner + 0.9 * (outer edge - inner) = 0.825, G22):
        // none of the table's streams turns the stick between 0.825 and 0.9, so every run gives the same counts as with
        // the flick ending at the flick threshold, and the sweep keeps only the smoothing window difference (G21).
        [TestMethod]
        public void Flick_JsmReleaseThreshold_GivesTheSameTotals()
        {
            foreach ((string off, string on) in new[]
            {
                ("FLICK", "FLICK jsm release"), ("FLICK_ONLY", "FLICK_ONLY jsm release"),
                ("ROTATE_ONLY", "ROTATE_ONLY jsm release"), ("FLICK tuned", "FLICK tuned jsm release"),
            })
            {
                List<Result> offRows = Rows(off).ToList(), onRows = Rows(on).ToList();
                Assert.AreEqual(offRows.Count, onRows.Count);
                for (int i = 0; i < offRows.Count; i++)
                {
                    Assert.AreEqual(offRows[i].Stream, onRows[i].Stream);
                    Assert.AreEqual(offRows[i].AppX, onRows[i].AppX, onRows[i].ToString());
                    Assert.AreEqual(offRows[i].AppY, onRows[i].AppY, onRows[i].ToString());
                    if (onRows[i].Stream != "circular sweep") Assert.IsTrue(onRows[i].TotalsWithinTolerance, onRows[i].ToString());
                }
            }
        }

        // G22 with the release threshold: out to the edge, a quarter turn at radius 0.86 over 250 ms (between JSM's 0.825
        // and the flick threshold 0.9), then held there for 300 ms so both smoothing windows empty (G21). Ending at the
        // flick threshold the app turns nothing; with JoyShockMapper's release threshold it turns what JSM turns.
        [TestMethod]
        [DataRow("ROTATE_ONLY")]
        [DataRow("FLICK")]
        public void Flick_JsmReleaseThreshold_KeepsTurningLikeJsm(string mode)
        {
            Config off = mode == "FLICK" ? Flick : RotateOnly;
            Config on = mode == "FLICK" ? FlickJsmRelease : RotateOnlyJsmRelease;
            (int appOff, int _) = QuarterTurnBetweenTheThresholds(off);
            (int appOn, int jsm) = QuarterTurnBetweenTheThresholds(on);
            TestContext.WriteLine(mode + ": flick threshold " + appOff + ", JSM release threshold " + appOn + ", JSM " + jsm);
            Assert.AreEqual(0, appOff, "ending at the flick threshold, the app does not turn below it");
            Assert.IsTrue(jsm > 3000, "JSM turns with the stick: " + jsm);
            Assert.AreEqual(jsm, appOn, 1);
        }

        private static (int App, int Jsm) QuarterTurnBetweenTheThresholds(Config config)
        {
            const int rate = 1000;
            UniversalProfile model = JsmStickKit.ProfileWithRightStick(40, 1, JsmStickKit.Payload(config));
            JsmStickReference jsm = new JsmStickReference { StickMode = config.Mode };
            using (StickAppRig rig = new StickAppRig(model, rate))
            {
                JsmStickKit.AssertConfigured(rig.Action, config, 40, 1);
                void Step(double x, double y)
                {
                    rig.Step(x, y);
                    jsm.Step((float)(UniversalLegacyBindingMap.ScaleStickAxis(x) / 30000.0),
                        (float)(UniversalLegacyBindingMap.ScaleStickAxis(y) / 30000.0), 1.0f / rate);
                }

                Step(0.0, 1.0);
                for (int i = 1; i <= 250; i++)
                {
                    double a = Math.PI / 2 * i / 250;
                    Step(0.86 * Math.Sin(a), 0.86 * Math.Cos(a));
                }

                for (int i = 0; i < 300; i++) Step(0.86, 0.0);
                return (rig.TotalX, jsm.TotalX);
            }
        }
    }
}
