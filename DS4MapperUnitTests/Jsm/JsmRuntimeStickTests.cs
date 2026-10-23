using DS4MapperTest.Jsm.Document;
using DS4MapperTest.Jsm.Projection;
using DS4MapperTest.Jsm.Translation;
using DS4MapperTest.Universal;
using DS4MapperTest.Universal.Mapping;
using DS4MapperTest.Universal.Profiles;
using Newtonsoft.Json.Linq;

namespace DS4MapperUnitTests.Jsm
{
    // The stick lines run through the real mapper (JSM_PLAN.md Step 12a, commit 4): one report a millisecond
    // (JsmRig), the mouse counts the app sends compared with JsmStickReference fed the same stick, every 10 ms,
    // and keys checked down and up explicitly. Each scenario also runs a deliberately broken variant that must
    // fail the same check, so the check can fail.
    [TestClass]
    public class JsmRuntimeStickTests
    {
        public TestContext TestContext { get; set; }

        private const int Window = 10;

        // A stick position at time t (milliseconds after the scenario starts), x right and y up.
        private delegate (double X, double Y) Path(int t);

        // Runs the path on the right stick for 'ms' milliseconds after a centred start; returns the app's and
        // JoyShockMapper's cumulative mouse counts (x, y) at the end of every window.
        private static List<((int X, int Y) App, (int X, int Y) Jsm)> Run(JsmRig rig, JsmStickReference jsm, Path path, int ms)
        {
            rig.SetStick(UniversalInputId.RightStick, 0.0, 0.0).Tick(5);
            int startX = rig.MouseX, startY = rig.MouseY;
            List<((int, int), (int, int))> windows = new List<((int, int), (int, int))>();
            for (int t = 1; t <= ms; t++)
            {
                (double x, double y) = path(t);
                rig.SetStick(UniversalInputId.RightStick, x, y).Tick(1);
                jsm.Step((float)(UniversalLegacyBindingMap.ScaleStickAxis(x) / 30000.0), (float)(UniversalLegacyBindingMap.ScaleStickAxis(y) / 30000.0), 0.001f);
                if (t % Window == 0)
                {
                    windows.Add(((rig.MouseX - startX, rig.MouseY - startY), (jsm.TotalX, jsm.TotalY)));
                }
            }

            return windows;
        }

        // Every window within 'tolerance' counts of JoyShockMapper (the dropped remainder, G18); the first
        // difference otherwise.
        private static string Mismatch(List<((int X, int Y) App, (int X, int Y) Jsm)> windows, int tolerance)
        {
            for (int i = 0; i < windows.Count; i++)
            {
                ((int ax, int ay), (int jx, int jy)) = windows[i];
                if (Math.Abs(ax - jx) > tolerance || Math.Abs(ay - jy) > tolerance)
                {
                    return "at " + ((i + 1) * Window) + " ms: app " + ax + " " + ay + ", JSM " + jx + " " + jy;
                }
            }

            return null;
        }

        private static string Show(List<((int X, int Y) App, (int X, int Y) Jsm)> windows) =>
            string.Join("; ", windows.Select((w, i) => ((i + 1) * Window) + "ms app " + w.App.X + "," + w.App.Y + " jsm " + w.Jsm.X + "," + w.Jsm.Y));

        private static JObject RightSettings(JsmRig rig) => (JObject)JsmMergeTestKit.PayloadOf(rig.Model, UniversalInputId.RightStick)["Settings"];

        private static (double, double) Polar(double radius, double degreesClockwiseFromUp)
        {
            double a = degreesClockwiseFromUp * Math.PI / 180.0;
            return (radius * Math.Sin(a), radius * Math.Cos(a));
        }

        // ---- AIM -----------------------------------------------------------------------------------------

        [TestMethod]
        public void Aim_FromText_MovesTheMouseAsJsm_IncludingAFullDiagonalPush()
        {
            const string text = "RIGHT_STICK_MODE = AIM\nSTICK_SENS = 360 180\nSTICK_DEADZONE_INNER = 0.15\nSTICK_DEADZONE_OUTER = 0.1";
            foreach ((string name, Path path) in new (string, Path)[]
            {
                ("full push right", t => (1.0, 0.0)),
                ("full push up and right", t => Polar(1.0, 45.0)),
                ("half push at 30 degrees", t => Polar(0.5, 30.0)),
                ("push and release", t => t < 100 ? Polar(1.0, 135.0) : (0.0, 0.0)),
            })
            {
                JsmRig rig = JsmRig.FromText(text);
                List<((int, int), (int, int))> windows = Run(rig, new JsmStickReference { StickMode = JsmStickReference.Mode.Aim, StickSensY = 180.0f }, path, 200);
                TestContext.WriteLine(name + ": " + Show(windows));
                Assert.IsNull(Mismatch(windows, 2), name + ": " + Show(windows));
                Assert.IsTrue(windows.Last().Item1.Item1 != 0 || windows.Last().Item1.Item2 != 0, name + ": the mouse moved");
            }

            // After a release the mouse stays put: explicitly no count in 50 polls.
            JsmRig released = JsmRig.FromText(text);
            Run(released, new JsmStickReference { StickMode = JsmStickReference.Mode.Aim }, t => (1.0, 0.0), 50);
            released.SetStick(UniversalInputId.RightStick, 0.0, 0.0).Tick(2);
            int x = released.MouseX;
            released.Tick(50);
            Assert.AreEqual(x, released.MouseX, "no counts after the stick is centred");

            // Mutation control: an oval dead zone (Split Axes, vertical 0.45) is 16 % slow at half deflection 30 degrees
            // from up and must fail the check.
            JsmRig broken = JsmRig.FromText(text);
            UniversalProfile model = broken.Model.Clone();
            JObject settings = (JObject)JsmMergeTestKit.PayloadOf(model, UniversalInputId.RightStick)["Settings"];
            settings["SeparateAxisDeadZones"] = true;
            settings["DeadZoneX"] = 0.15;
            settings["DeadZoneY"] = 0.45;
            List<((int, int), (int, int))> wrong = Run(JsmRig.FromModel(model), new JsmStickReference { StickMode = JsmStickReference.Mode.Aim, StickSensY = 180.0f },
                t => Polar(0.5, 30.0), 200);
            Assert.IsNotNull(Mismatch(wrong, 2), "the check must fail for an oval dead zone");
        }

        // ---- the flick modes -------------------------------------------------------------------------------

        [TestMethod]
        public void FlickModes_FromText_TurnAsJsm()
        {
            const string settings = "\nFLICK_TIME = 0.15\nFLICK_TIME_EXPONENT = 0.5\nFLICK_SNAP_MODE = FOUR\nFLICK_SNAP_STRENGTH = 0.5\nFLICK_DEADZONE_ANGLE = 5\nROTATE_SMOOTH_OVERRIDE = 0.05";
            // A flick to 100 degrees, held, then a quarter turn sweep on the rim, then back to the centre.
            Path path = t => t < 200 ? Polar(1.0, 100.0) : t < 450 ? Polar(1.0, 100.0 + 90.0 * (t - 200) / 250.0) : t < 700 ? Polar(1.0, 190.0) : (0.0, 0.0);
            foreach ((string mode, JsmStickReference.Mode reference) in new[]
            {
                ("FLICK", JsmStickReference.Mode.Flick), ("FLICK_ONLY", JsmStickReference.Mode.FlickOnly), ("ROTATE_ONLY", JsmStickReference.Mode.RotateOnly),
            })
            {
                JsmRig rig = JsmRig.FromText("RIGHT_STICK_MODE = " + mode + settings);
                JsmStickReference jsm = new JsmStickReference
                {
                    StickMode = reference, FlickTime = 0.15f, FlickTimeExponent = 0.5f, FlickSnapMode = 4, FlickSnapStrength = 0.5f,
                    FlickDeadzoneAngle = 5.0f, RotateSmoothOverride = 0.05f,
                };
                List<((int, int), (int, int))> windows = Run(rig, jsm, path, 800);
                TestContext.WriteLine(mode + ": " + Show(windows));

                // The flick and the sweep end where JoyShockMapper's do. Within the flick the app is one poll early
                // (G20) and the sweep's smoothing window differs (G21), so the windows in between get a wider margin.
                int flickWindow = 150 / Window, sweepEnd = 700 / Window;
                Assert.IsNull(Mismatch(windows.Skip(flickWindow + 1).Take(200 / Window - flickWindow - 1).ToList(), 2), mode + " after the flick: " + Show(windows));
                Assert.IsNull(Mismatch(windows.Skip(sweepEnd).ToList(), 3), mode + " at the end: " + Show(windows));
                // G21: while sweeping, the app's 64 ms smoothing window holds back about 300 counts more than JSM's 22 samples
                // (303 measured at 1000 Hz with ROTATE_SMOOTH_OVERRIDE 0.05); the totals agree again once the sweep stops.
                Assert.IsNull(Mismatch(windows, 320), mode + " throughout: " + Show(windows));
                if (mode == "ROTATE_ONLY") Assert.AreEqual(0, windows[flickWindow].Item1.Item1, "ROTATE_ONLY does not flick");
                else Assert.AreNotEqual(0, windows[flickWindow].Item1.Item1, mode + " flicks");
            }

            // Mutation control: another flick time ends the flick elsewhere in time.
            JsmRig slow = JsmRig.FromText("RIGHT_STICK_MODE = FLICK" + settings.Replace("FLICK_TIME = 0.15", "FLICK_TIME = 0.4"));
            List<((int, int), (int, int))> wrong = Run(slow, new JsmStickReference
            {
                StickMode = JsmStickReference.Mode.Flick, FlickTime = 0.15f, FlickTimeExponent = 0.5f, FlickSnapMode = 4, FlickSnapStrength = 0.5f,
                FlickDeadzoneAngle = 5.0f, RotateSmoothOverride = 0.05f,
            }, path, 800);
            Assert.IsNotNull(Mismatch(wrong.Skip(16).Take(3).ToList(), 2), "the check must fail for another flick time");
        }

        // ---- NO_MOUSE ----------------------------------------------------------------------------------------

        [TestMethod]
        public void NoMouse_FromText_PressesJsmsDirections()
        {
            JsmRig rig = JsmRig.FromText("LEFT_STICK_MODE = NO_MOUSE\nLUP = W\nLDOWN = S\nLLEFT = A\nLRIGHT = D\nSTICK_DEADZONE_INNER = 0.2");
            string Held() => string.Concat(new[] { "W", "A", "S", "D" }.Where(rig.IsDown));
            foreach ((double radius, double degrees, string expected) in new[]
            {
                (1.0, 0.0, "W"), (1.0, 20.0, "W"), (1.0, 30.0, "WD"), (1.0, 45.0, "WD"), (1.0, 60.0, "WD"), (1.0, 70.0, "D"),
                (0.5, 135.0, "SD"), (0.5, 250.0, "A"), (0.21, 90.0, "D"), (0.19, 90.0, ""), (0.19, 45.0, ""), (0.0, 0.0, ""),
            })
            {
                (double x, double y) = Polar(radius, degrees);
                rig.SetStick(UniversalInputId.LeftStick, x, y).Tick(3);
                Assert.AreEqual(expected, Held(), radius + " at " + degrees + " degrees");
                rig.SetStick(UniversalInputId.LeftStick, 0.0, 0.0).Tick(3);
                Assert.AreEqual(string.Empty, Held(), "released after " + radius + " at " + degrees);
            }

            // Mutation control: the app's default pad (dead zone 0.3) does not press at 0.21.
            UniversalProfile model = rig.Model.Clone();
            JsmMergeTestKit.PayloadOf(model, UniversalInputId.LeftStick)["Settings"] = new JObject();
            JsmRig broken = JsmRig.FromModel(model);
            (double bx, double by) = Polar(0.21, 90.0);
            broken.SetStick(UniversalInputId.LeftStick, bx, by).Tick(3);
            Assert.IsFalse(broken.IsDown("D"), "the check must fail for the app's default pad");
        }

        // ---- changing the mode with a second Apply ---------------------------------------------------------

        [TestMethod]
        public void ASecondApply_ChangesTheMode_WithNoStuckKeyOrMotion()
        {
            // NO_MOUSE with W held, then AIM: W comes up, the held stick now aims.
            JsmRig rig = JsmRig.FromText("RIGHT_STICK_MODE = NO_MOUSE\nRUP = W");
            rig.SetStick(UniversalInputId.RightStick, 0.0, 1.0).Tick(5);
            Assert.IsTrue(rig.IsDown("W"));
            UniversalProfile aim = JsmMergeTestKit.Merge(rig.Model, "RIGHT_STICK_MODE = AIM\nRUP = W").Model;
            rig.Mapper.ActivateProfile(aim);
            rig.Tick(5);
            Assert.IsFalse(rig.IsDown("W"), "no stuck key");
            int y = rig.MouseY;
            rig.Tick(10);
            Assert.IsTrue(rig.MouseY < y, "the held stick aims up after the switch: " + y + " -> " + rig.MouseY);

            // AIM with the stick held, then FLICK_ONLY: no motion is carried over; then back to NO_MOUSE with
            // the stick still held: W comes down again.
            UniversalProfile flick = JsmMergeTestKit.Merge(aim, "RIGHT_STICK_MODE = FLICK_ONLY").Model;
            rig.Mapper.ActivateProfile(flick);
            rig.Tick(200);
            int x = rig.MouseX;
            y = rig.MouseY;
            rig.Tick(50);
            Assert.AreEqual(x, rig.MouseX, "no stuck motion while held in FLICK_ONLY");
            Assert.AreEqual(y, rig.MouseY, "no stuck motion while held in FLICK_ONLY");

            UniversalProfile pad = JsmMergeTestKit.Merge(flick, "RUP = W").Model;
            Assert.AreEqual("StickPadAction", (string)JsmMergeTestKit.PayloadOf(pad, UniversalInputId.RightStick)["ActionMode"]);
            rig.Mapper.ActivateProfile(pad);
            rig.Tick(5);
            Assert.IsTrue(rig.IsDown("W"), "the direction presses again");
            rig.SetStick(UniversalInputId.RightStick, 0.0, 0.0).Tick(5);
            Assert.IsFalse(rig.IsDown("W"));
            x = rig.MouseX;
            rig.Tick(20);
            Assert.AreEqual(x, rig.MouseX);
        }

        // ---- the shipped configs -------------------------------------------------------------------------------

        [TestMethod]
        [DataRow("GyroConfigs/_3Dmouse.txt")]
        [DataRow("GyroConfigs/Desktop.txt")]
        public void ShippedConfigs_StickLinesMerge_OrAreReported(string name)
        {
            JsmMergeResult result = JsmMergeCompiler.Merge(JsmBaseline.CreateNewTextProfile("shipped"),
                JsmMergeTestKit.State(JsmCorpus.Get(name).Text, JsmInterpreterTestKit.CorpusResolver()));
            Assert.IsTrue(result.Succeeded, name);
            Assert.IsTrue(UniversalProfileValidator.Validate(result.Model).IsValid, name);

            string[] stickWords = { "STICK", "FLICK", "ROTATE_SMOOTH", "Left stick", "Right stick" };
            List<string> merged = result.Report.Entries.Where(e => e.Kind != JsmMergeEntryKind.NotMerged && stickWords.Any(e.Subject.Contains)).Select(e => e.ToString()).ToList();
            List<string> notMerged = result.Report.Of(JsmMergeEntryKind.NotMerged).Where(e => stickWords.Any(e.Subject.Contains)).Select(e => e.ToString())
                .Concat(result.Diagnostics.Where(d => d.Code == JsmDiagnosticCodes.Pending && stickWords.Any(d.Message.Contains)).Select(d => d.Code + " " + d.Message))
                .ToList();
            JsmInterpretResultLines(name, out List<string> pending);
            TestContext.WriteLine(name + " merged: " + string.Join(" | ", merged));
            TestContext.WriteLine(name + " not merged: " + string.Join(" | ", notMerged.Concat(pending)));

            // Survives a serialize and a reload.
            string json = UniversalProfileSerializer.Serialize(result.Model);
            UniversalProfile reloaded = UniversalProfileSerializer.Deserialize(json);
            Assert.IsTrue(DS4MapperTest.Jsm.Projection.JsmModelEquivalence.AreEquivalent(JsmMergeTestKit.Json(result.Model), JsmMergeTestKit.Json(reloaded)), name);
            JsmRig.FromModel(reloaded).Tick(5);

            if (name.EndsWith("_3Dmouse.txt", StringComparison.Ordinal))
            {
                Assert.AreEqual("StickFlickStickAction", (string)JsmMergeTestKit.PayloadOf(result.Model, UniversalInputId.RightStick)["ActionMode"]);
                Assert.IsTrue(pending.Any(line => line.Contains("STICK_POWER")) && pending.Any(line => line.Contains("STICK_ACCELERATION_RATE")));
            }
            else
            {
                Assert.AreEqual("StickMouseAction", (string)JsmMergeTestKit.PayloadOf(result.Model, UniversalInputId.RightStick)["ActionMode"], "AIM from _2Dmouse");
                Assert.AreEqual(360.0, (double)JsmMergeTestKit.PayloadOf(result.Model, UniversalInputId.RightStick)["Settings"]["DegreesPerSecond"]);
                Assert.IsTrue(notMerged.Any(line => line.Contains("SCROLL_WHEEL")), "the scroll wheel stick is reported");
                Assert.IsTrue(pending.Any(line => line.Contains("STICK_POWER")));
            }
        }

        // The Pending lines of a config (the commands that stay for later), as the interpreter reports them.
        private static void JsmInterpretResultLines(string name, out List<string> pending)
        {
            DS4MapperTest.Jsm.Interpretation.JsmInterpretResult run = JsmInterpreterTestKit.Run(JsmCorpus.Get(name).Text, JsmInterpreterTestKit.CorpusResolver());
            pending = run.LineStatuses.Where(status => status.Status == JsmLineStatus.Pending)
                .Select(status => (status.File ?? name) + " line " + status.Line + ": " + LineText(status.File ?? name, status.Line)).ToList();
        }

        private static string LineText(string file, int line)
        {
            // An include names its file as the config wrote it ("_2dmouse"), without the folder or ".txt".
            string wanted = System.IO.Path.GetFileNameWithoutExtension(file);
            JsmCorpusFile found = JsmCorpus.All.FirstOrDefault(corpus => string.Equals(System.IO.Path.GetFileNameWithoutExtension(corpus.Name), wanted, StringComparison.OrdinalIgnoreCase));
            if (found != null)
            {
                string[] lines = found.Text.Replace("\r\n", "\n").Split('\n');
                if (line >= 1 && line <= lines.Length) return lines[line - 1].Trim();
            }

            return "(not found)";
        }

        // ---- every template with stick actions round trips -----------------------------------------------------

        [TestMethod]
        public void EveryTemplateWithSticks_GeneratesAndMergesBackIdentical()
        {
            List<string> checkedNames = new List<string>(), failures = new List<string>();
            foreach ((string name, UniversalProfile profile) in JsmMergeTestKit.Templates())
            {
                if (!JsmMergeTestKit.Json(profile).ToString().Contains("\"Stick")) continue;
                checkedNames.Add(name);
                JsmExportTestKit.RoundTrip trip = JsmExportTestKit.Check(profile);
                if (trip.Problem != null) failures.Add(name + ": " + trip.Problem);
            }

            TestContext.WriteLine(checkedNames.Count + " templates with stick actions: " + string.Join(", ", checkedNames));
            TestContext.WriteLine("not migrated (skipped by JsmMergeTestKit.Templates): " + string.Join(", ", JsmMergeTestKit.NotMigrated));
            Assert.IsTrue(checkedNames.Count >= 20, string.Join(", ", checkedNames));
            Assert.AreEqual(0, failures.Count, string.Join(" || ", failures));
        }
    }
}
