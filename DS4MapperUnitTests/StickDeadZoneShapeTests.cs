using DS4MapperTest;
using DS4MapperTest.GyroActions;
using DS4MapperTest.MapperUtil;
using DS4MapperTest.StickActions;
using DS4MapperTest.StickModifiers;
using DS4MapperTest.TouchpadActions;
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
    // The stick dead zone (JSM_PLAN.md G19): one step on the stick's distance from the centre with the
    // direction kept, as JoyShockMapper's processDeadZones does. With Split Axes it is an oval with the
    // semi-axes DeadZoneX and DeadZoneY, worked out the same way; with the two equal it is the circle.
    [TestClass]
    public class StickDeadZoneShapeTests
    {
        private const int Max = 30000;

        // The actions pass the axis end on the side the stick is on (negative below the centre).
        private static (double X, double Y) Calc(StickDeadZone deadZone, int x, int y)
        {
            deadZone.CalcOutValues(x, y, x < 0 ? -Max : Max, y < 0 ? -Max : Max, out double outX, out double outY);
            return (outX, outY);
        }

        private static (int X, int Y) Axis(double x, double y) => ((int)Math.Round(x * Max), (int)Math.Round(y * Max));

        private static (double X, double Y) Calc(StickDeadZone deadZone, double x, double y)
        {
            (int ax, int ay) = Axis(x, y);
            return Calc(deadZone, ax, ay);
        }

        private static double Length((double X, double Y) v) => Math.Sqrt((v.X * v.X) + (v.Y * v.Y));

        // JoyShockMapper's processDeadZones (outer edge = 1 - STICK_DEADZONE_OUTER), in double, with the
        // app's anti dead zone on top.
        private static (double X, double Y) Reference(int axisX, int axisY, double inner, double edge, double anti = 0.0)
        {
            double x = axisX / (double)Max, y = axisY / (double)Max;
            double length = Math.Sqrt((x * x) + (y * y));
            if (length <= inner) return (0.0, 0.0);
            double scaled = length >= edge ? 1.0 : (length - inner) / (edge - inner);
            scaled = ((1.0 - anti) * scaled) + anti;
            return (x * scaled / length, y * scaled / length);
        }

        private static IEnumerable<(int X, int Y)> Grid()
        {
            for (int degrees = 0; degrees < 360; degrees += 5)
            {
                double a = degrees * Math.PI / 180.0;
                foreach (double radius in new[] { 0.0, 0.05, 0.1, 0.149, 0.151, 0.2, 0.3, 0.45, 0.6, 0.75, 0.89, 0.9, 0.95, 1.0 })
                {
                    yield return Axis(radius * Math.Cos(a), radius * Math.Sin(a));
                }
            }

            // The corners of a square gate.
            foreach ((int x, int y) in new[] { (Max, Max), (-Max, Max), (Max, -Max), (-Max, -Max), (Max, 12000), (-7000, -Max) })
            {
                yield return (x, y);
            }
        }

        private static StickDeadZone Split(double x, double y, double maxZone = 0.9, double deadZone = 0.15)
        {
            return new StickDeadZone(deadZone, maxZone, 0.0) { SeparateAxisDeadZones = true, DeadZoneX = x, DeadZoneY = y };
        }

        // --- The circle ----------------------------------------------------------------------

        [TestMethod]
        public void Circle_MatchesJsmAtEveryAngleAndRadius()
        {
            int points = 0;
            foreach (double inner in new[] { 0.0, 0.1, 0.15, 0.3 })
            {
                foreach (double edge in new[] { 1.0, 0.9, 0.75 })
                {
                    StickDeadZone deadZone = new StickDeadZone(inner, edge, 0.0);
                    foreach ((int x, int y) in Grid())
                    {
                        (double ox, double oy) = Calc(deadZone, x, y);
                        (double jx, double jy) = Reference(x, y, inner, edge);
                        Assert.AreEqual(jx, ox, 1e-12, inner + " " + edge + " at " + x + ", " + y);
                        Assert.AreEqual(jy, oy, 1e-12, inner + " " + edge + " at " + x + ", " + y);
                        Assert.AreEqual(jx != 0.0 || jy != 0.0, deadZone.inSafeZone, "active at " + x + ", " + y);
                        points++;
                    }
                }
            }

            Assert.IsTrue(points > 10000, points.ToString());
        }

        [TestMethod]
        public void Circle_KeepsTheDirection_AndNeverExceedsOne()
        {
            foreach (double anti in new[] { 0.0, 0.2 })
            {
                StickDeadZone deadZone = new StickDeadZone(0.15, 0.9, anti);
                foreach ((int x, int y) in Grid())
                {
                    (double ox, double oy) = Calc(deadZone, x, y);
                    (double jx, double jy) = Reference(x, y, 0.15, 0.9, anti);
                    Assert.AreEqual(jx, ox, 1e-12);
                    Assert.AreEqual(jy, oy, 1e-12);
                    Assert.IsTrue(Length((ox, oy)) <= 1.0 + 1e-12, x + ", " + y);
                    if (ox != 0.0 || oy != 0.0)
                    {
                        Assert.AreEqual(Math.Atan2(y, x), Math.Atan2(oy, ox), 1e-12, x + ", " + y);
                    }
                }
            }
        }

        [TestMethod]
        public void Circle_ADeadZoneAtOrPastTheMaxZone_JumpsToFull()
        {
            StickDeadZone deadZone = new StickDeadZone(0.9, 0.9, 0.0);
            Assert.AreEqual((0.0, 0.0), Calc(deadZone, 0.9, 0.0));
            Assert.AreEqual(1.0, Length(Calc(deadZone, 0.91, 0.0)), 1e-12);

            deadZone = new StickDeadZone(0.95, 0.9, 0.0);
            Assert.AreEqual((0.0, 0.0), Calc(deadZone, 0.93, 0.0));
            (double x, double y) = Calc(deadZone, 0.96 * Math.Sqrt(0.5), 0.96 * Math.Sqrt(0.5));
            Assert.AreEqual(1.0, Length((x, y)), 1e-12);
            Assert.AreEqual(x, y, 1e-12);
        }

        // --- The oval (Split Axes) -----------------------------------------------------------

        [TestMethod]
        public void Oval_IsHorizontalAlongXAndVerticalAlongY()
        {
            StickDeadZone deadZone = Split(0.1, 0.4);
            Assert.AreEqual(0.1, deadZone.RadiusAlong(1.0, 0.0), 1e-12);
            Assert.AreEqual(0.1, deadZone.RadiusAlong(-1.0, 0.0), 1e-12);
            Assert.AreEqual(0.4, deadZone.RadiusAlong(0.0, 1.0), 1e-12);
            Assert.AreEqual(0.4, deadZone.RadiusAlong(0.0, -1.0), 1e-12);

            Assert.AreEqual((0.0, 0.0), Calc(deadZone, 0.099, 0.0));
            Assert.IsTrue(Calc(deadZone, 0.101, 0.0).X > 0.0);
            Assert.AreEqual((0.0, 0.0), Calc(deadZone, -0.099, 0.0));
            Assert.IsTrue(Calc(deadZone, -0.101, 0.0).X < 0.0);
            Assert.AreEqual((0.0, 0.0), Calc(deadZone, 0.0, 0.399));
            Assert.IsTrue(Calc(deadZone, 0.0, 0.401).Y > 0.0);
            Assert.AreEqual((0.0, 0.0), Calc(deadZone, 0.0, -0.399));
            Assert.IsTrue(Calc(deadZone, 0.0, -0.401).Y < 0.0);

            // The same along the axes as a circle of that size.
            foreach (double v in new[] { 0.2, 0.5, 0.8, 0.95 })
            {
                Assert.AreEqual(Calc(new StickDeadZone(0.1, 0.9, 0.0), v, 0.0).X, Calc(deadZone, v, 0.0).X, 1e-12);
                Assert.AreEqual(Calc(new StickDeadZone(0.4, 0.9, 0.0), 0.0, -v).Y, Calc(deadZone, 0.0, -v).Y, 1e-12);
            }
        }

        [TestMethod]
        public void Oval_ChangesSmoothlyAndSteadilyBetweenTheAxes()
        {
            foreach ((double a, double b) in new[] { (0.1, 0.4), (0.4, 0.1), (0.15, 0.16), (0.0001, 0.5) })
            {
                StickDeadZone deadZone = Split(a, b);
                double previous = deadZone.RadiusAlong(1.0, 0.0);
                for (double degrees = 0.25; degrees <= 90.0; degrees += 0.25)
                {
                    double t = degrees * Math.PI / 180.0;
                    double radius = deadZone.RadiusAlong(Math.Cos(t), Math.Sin(t));
                    Assert.IsTrue(b > a ? radius >= previous - 1e-15 : radius <= previous + 1e-15, a + " " + b + " at " + degrees);
                    // A nearly flat oval turns sharply next to its long axis; the others change in small steps.
                    if (Math.Min(a, b) / Math.Max(a, b) >= 0.1)
                    {
                        Assert.IsTrue(Math.Abs(radius - previous) < Math.Abs(b - a) * 0.02 + 1e-12, "no jump at " + degrees);
                    }

                    Assert.IsTrue(radius >= Math.Min(a, b) - 1e-15 && radius <= Math.Max(a, b) + 1e-15);

                    // The four quadrants are mirror images.
                    Assert.AreEqual(radius, deadZone.RadiusAlong(-Math.Cos(t), Math.Sin(t)), 1e-15);
                    Assert.AreEqual(radius, deadZone.RadiusAlong(Math.Cos(t), -Math.Sin(t)), 1e-15);
                    previous = radius;
                }

                Assert.AreEqual(b, previous, 1e-12);
            }
        }

        // The edge is the ellipse (x / DeadZoneX)^2 + (y / DeadZoneY)^2 = 1: a point on it scaled by 0.99 is
        // inside, by 1.01 outside, and the stick works from there to the max zone with its direction kept.
        [TestMethod]
        public void Oval_FollowsTheEllipse_AndScalesFromItsEdgeToTheMaxZone()
        {
            const double a = 0.12, b = 0.35, edge = 0.9;
            StickDeadZone deadZone = Split(a, b, edge);
            for (int degrees = 0; degrees < 360; degrees += 3)
            {
                double t = degrees * Math.PI / 180.0;
                double ex = a * Math.Cos(t), ey = b * Math.Sin(t);
                Assert.AreEqual((0.0, 0.0), Calc(deadZone, ex * 0.99, ey * 0.99), "inside at " + degrees);
                Assert.IsFalse(deadZone.inSafeZone);
                Assert.AreNotEqual((0.0, 0.0), Calc(deadZone, ex * 1.01, ey * 1.01), "outside at " + degrees);
                Assert.IsTrue(deadZone.inSafeZone);

                foreach (double length in new[] { 0.4, 0.6, 0.85, 1.0 })
                {
                    double d = degrees * Math.PI / 180.0;
                    (int x, int y) = Axis(length * Math.Cos(d), length * Math.Sin(d));
                    (double ox, double oy) = Calc(deadZone, x, y);
                    double ux = x / (double)Max, uy = y / (double)Max, l = Math.Sqrt((ux * ux) + (uy * uy));
                    double radius = deadZone.RadiusAlong(ux / l, uy / l);
                    double expected = l >= edge ? 1.0 : (l - radius) / (edge - radius);
                    Assert.AreEqual(expected, Length((ox, oy)), 1e-12, degrees + " " + length);
                    Assert.AreEqual(Math.Atan2(uy, ux), Math.Atan2(oy, ox), 1e-12, degrees + " " + length);
                    Assert.IsTrue(Length((ox, oy)) <= 1.0 + 1e-12);
                }
            }
        }

        [TestMethod]
        public void Oval_WithEqualAxes_IsExactlyTheCircle()
        {
            foreach (double size in new[] { 0.0, 0.1, 0.25, 0.3 })
            {
                StickDeadZone circle = new StickDeadZone(size, 0.9, 0.1);
                StickDeadZone oval = Split(size, size, 0.9, deadZone: 0.5);
                oval.AntiDeadZone = 0.1;
                foreach ((int x, int y) in Grid())
                {
                    Assert.AreEqual(Calc(circle, x, y), Calc(oval, x, y), size + " at " + x + ", " + y);
                    Assert.AreEqual(circle.inSafeZone, oval.inSafeZone);
                }
            }
        }

        [TestMethod]
        public void SplitAxesOff_UsesTheDeadZone_AndIgnoresTheAxisValues()
        {
            StickDeadZone off = new StickDeadZone(0.15, 0.9, 0.0) { DeadZoneX = 0.5, DeadZoneY = 0.05 };
            StickDeadZone circle = new StickDeadZone(0.15, 0.9, 0.0);
            foreach ((int x, int y) in Grid())
            {
                Assert.AreEqual(Calc(circle, x, y), Calc(off, x, y));
            }
        }

        [TestMethod]
        public void Oval_DegenerateSizes_NeverGiveNaNOrALengthPastOne()
        {
            // An oval radius at or past the max zone jumps straight to full deflection, as the circle does.
            StickDeadZone wide = Split(0.95, 0.2, 0.9);
            Assert.AreEqual((0.0, 0.0), Calc(wide, 0.94, 0.0));
            Assert.AreEqual(1.0, Calc(wide, 0.96, 0.0).X, 1e-12);
            Assert.AreEqual(1.0, Calc(Split(0.9, 0.2, 0.9), 0.91, 0.0).X, 1e-12);

            // A zero semi-axis flattens the oval to a line along the other axis.
            StickDeadZone flat = Split(0.0, 0.3);
            Assert.IsTrue(Calc(flat, 0.01, 0.0).X > 0.0);
            Assert.AreEqual((0.0, 0.0), Calc(flat, 0.0, 0.29));
            Assert.IsTrue(Calc(flat, 0.0, 0.31).Y > 0.0);
            Assert.AreNotEqual((0.0, 0.0), Calc(flat, 0.05, 0.05));

            foreach (StickDeadZone deadZone in new[] { wide, flat, Split(0.0, 0.0), Split(1.0, 1.0), Split(0.3, 0.0), Split(1.0, 0.5, 0.5) })
            {
                foreach ((int x, int y) in Grid())
                {
                    (double ox, double oy) = Calc(deadZone, x, y);
                    Assert.IsFalse(double.IsNaN(ox) || double.IsNaN(oy) || double.IsInfinity(ox) || double.IsInfinity(oy), x + ", " + y);
                    Assert.IsTrue(Length((ox, oy)) <= 1.0 + 1e-12, x + ", " + y);
                }
            }
        }

        // --- Types: Bowtie is gone, Axial is the gyro pad's only -------------------------------

        [TestMethod]
        public void Bowtie_IsTheCircle_AndNoStickCanBeAxial()
        {
            StickDeadZone deadZone = new StickDeadZone(0.15, 0.9, 0.0) { DeadZoneType = StickDeadZone.DeadZoneTypes.Bowtie };
            Assert.AreEqual(StickDeadZone.DeadZoneTypes.Radial, deadZone.DeadZoneType);
            deadZone.DeadZoneType = StickDeadZone.DeadZoneTypes.Axial;
            Assert.AreEqual(StickDeadZone.DeadZoneTypes.Radial, deadZone.DeadZoneType);
            deadZone.CircleDead = false;
            Assert.AreEqual(StickDeadZone.DeadZoneTypes.Radial, deadZone.DeadZoneType);
            foreach ((int x, int y) in Grid())
            {
                Assert.AreEqual(Calc(new StickDeadZone(0.15, 0.9, 0.0), x, y), Calc(deadZone, x, y));
            }
        }

        // The gyro direction pad keeps its per-axis dead zone (0.3 each way, max zone 0.9): each axis on its own.
        [TestMethod]
        public void GyroPad_KeepsItsPerAxisDeadZone()
        {
            StickDeadZone deadZone = new GyroPadAction().DeadMod;
            Assert.AreEqual(StickDeadZone.DeadZoneTypes.Axial, deadZone.DeadZoneType);
            (double x, double y) = Calc(deadZone, 15000, 15000);
            Assert.AreEqual(6000.0 / 18000.0, x, 1e-12);
            Assert.AreEqual(6000.0 / 18000.0, y, 1e-12);
            Assert.AreEqual((0.0, 0.0), Calc(deadZone, 8000, 8000), "inside on both axes, although 0.38 from the centre");
            Assert.AreEqual(StickDeadZone.DeadZoneTypes.Axial, new StickDeadZone(deadZone).DeadZoneType, "copies keep it");
        }

        // Every other action that uses the stick dead zone gets the circle, with its own default sizes.
        [TestMethod]
        public void EveryOtherUser_HasTheCircle()
        {
            (string Name, StickDeadZone DeadZone)[] users =
            {
                ("Directional Pad", new StickPadAction().DeadMod),
                ("Joystick Mouse", new StickMouse().DeadMod),
                ("Joystick", new StickTranslate().DeadMod),
                ("Absolute Mouse", new StickAbsMouse().DeadMod),
                ("Mouse Ring", new StickMouseRing().DeadMod),
                ("Circular", new StickCircular().DeadMod),
                ("Analog Emulation", new StickAnalogEmulationAction().DeadMod),
                ("Hybrid Aim (its own dead zone code; the modifier is unused there)", new StickHybridAim().DeadMod),
                ("Touchpad Directional Pad", new TouchpadActionPad().DeadMod),
                ("Touchpad Stick", new TouchpadStickAction().DeadMod),
                ("Touchpad Absolute Mouse", new TouchpadAbsAction().DeadMod),
                ("Touchpad Circular", new TouchpadCircular().DeadMod),
                ("Touchpad Single Button", new TouchpadSingleButton().DeadMod),
            };
            foreach ((string name, StickDeadZone deadZone) in users)
            {
                Assert.AreEqual(StickDeadZone.DeadZoneTypes.Radial, deadZone.DeadZoneType, name);
                Assert.IsFalse(deadZone.SeparateAxisDeadZones, name);
                deadZone.DeadZoneType = StickDeadZone.DeadZoneTypes.Bowtie;
                Assert.AreEqual(StickDeadZone.DeadZoneTypes.Radial, deadZone.DeadZoneType, name + ": an old Bowtie");
                foreach ((int x, int y) in Grid())
                {
                    (double ox, double oy) = Calc(deadZone, x, y);
                    (double jx, double jy) = Reference(x, y, deadZone.DeadZone, deadZone.MaxZone, deadZone.AntiDeadZone);
                    Assert.AreEqual(jx, ox, 1e-12, name + " at " + x + ", " + y);
                    Assert.AreEqual(jy, oy, 1e-12, name + " at " + x + ", " + y);
                }
            }
        }

        // A Directional Pad presses its direction where the stick leaves the dead zone, the oval too.
        [TestMethod]
        public void DirectionalPad_PressesAtTheDeadZoneEdge()
        {
            JsmRig rig = JsmRig.FromText("LUP = W\nLDOWN = S\nLLEFT = A\nLRIGHT = D");
            UniversalProfile model = rig.Model.Clone();
            JsmMergeTestKit.PayloadOf(model, UniversalInputId.LeftStick)["Settings"] = new JObject
            {
                ["DeadZone"] = 0.15, ["SeparateAxisDeadZones"] = true, ["DeadZoneX"] = 0.2, ["DeadZoneY"] = 0.4,
            };
            JsmRig oval = JsmRig.FromModel(model);
            double diagonal = 0.2 * 0.4 / Math.Sqrt((0.4 * 0.4 * 0.5) + (0.2 * 0.2 * 0.5));
            foreach ((double x, double y, string pressed) in new[]
            {
                (0.19, 0.0, ""), (0.21, 0.0, "D"), (-0.19, 0.0, ""), (-0.21, 0.0, "A"),
                (0.0, 0.39, ""), (0.0, 0.41, "W"), (0.0, -0.39, ""), (0.0, -0.41, "S"),
                ((diagonal - 0.01) * Math.Sqrt(0.5), (diagonal - 0.01) * Math.Sqrt(0.5), ""),
                ((diagonal + 0.01) * Math.Sqrt(0.5), (diagonal + 0.01) * Math.Sqrt(0.5), "WD"),
            })
            {
                oval.SetStick(UniversalInputId.LeftStick, x, y).Tick(3);
                Assert.AreEqual(pressed, string.Concat(new[] { "W", "A", "S", "D" }.Where(oval.IsDown)), x + ", " + y);
                oval.SetStick(UniversalInputId.LeftStick, 0.0, 0.0).Tick(3);
            }
        }

        // --- Serializer --------------------------------------------------------------------

        private static StickMouse LoadMouse(string settingsJson)
        {
            StickMouseSerializer serializer = new StickMouseSerializer();
            JsonConvert.PopulateObject(@"{ ""Id"": 0, ""ActionMode"": ""StickMouseAction"", ""Settings"": " + settingsJson + " }", serializer);
            serializer.PopulateMap();
            return (StickMouse)serializer.MapAction;
        }

        private static StickPadAction LoadPad(string settingsJson)
        {
            StickPadActionSerializer serializer = new StickPadActionSerializer();
            JsonConvert.PopulateObject(@"{ ""Id"": 0, ""ActionMode"": ""StickPadAction"", ""Bindings"": {}, ""Settings"": " + settingsJson + " }", serializer);
            serializer.PopulateMap();
            return (StickPadAction)serializer.MapAction;
        }

        private static string MouseSettings(StickMouse action) =>
            JsonConvert.SerializeObject(new StickMouseSerializer.StickMouseSettings(action));

        private static string PadSettings(StickPadAction action) =>
            JsonConvert.SerializeObject(new StickPadActionSerializer.StickPadActionSettings(action));

        [TestMethod]
        public void SplitAxes_RoundTripsOnAndOff()
        {
            const string on = @"{ ""DeadZone"": 0.2, ""SeparateAxisDeadZones"": true, ""DeadZoneX"": 0.1, ""DeadZoneY"": 0.3 }";
            foreach (StickDeadZone loaded in new[] { LoadMouse(on).DeadMod, LoadPad(on).DeadMod,
                LoadMouse(MouseSettings(LoadMouse(on))).DeadMod, LoadPad(PadSettings(LoadPad(on))).DeadMod })
            {
                Assert.IsTrue(loaded.SeparateAxisDeadZones);
                Assert.AreEqual(0.2, loaded.DeadZone);
                Assert.AreEqual(0.1, loaded.DeadZoneX);
                Assert.AreEqual(0.3, loaded.DeadZoneY);
            }

            const string off = @"{ ""DeadZone"": 0.2 }";
            StickMouse mouse = LoadMouse(off);
            StickPadAction pad = LoadPad(off);
            Assert.IsFalse(mouse.DeadMod.SeparateAxisDeadZones);
            Assert.IsFalse(pad.DeadMod.SeparateAxisDeadZones);
            Assert.IsFalse(MouseSettings(mouse).Contains("SeparateAxisDeadZones"));
            Assert.IsFalse(PadSettings(pad).Contains("SeparateAxisDeadZones"));
            Assert.AreEqual(0.2, LoadMouse(MouseSettings(mouse)).DeadMod.DeadZone);
            Assert.AreEqual(0.2, LoadPad(PadSettings(pad)).DeadMod.DeadZone);
        }

        // Profiles saved while the app had the "Circular dead zone" option and the Bowtie type still load: the
        // leftover keys mean nothing, the stick has the circle, and a save drops them.
        [TestMethod]
        [DataRow(@"{ ""DeadZone"": 0.2, ""CircularDeadZone"": false }")]
        [DataRow(@"{ ""DeadZone"": 0.2, ""CircularDeadZone"": true }")]
        [DataRow(@"{ ""DeadZone"": 0.2, ""CircularDeadZone"": false, ""DeadZoneType"": ""Bowtie"" }")]
        public void OldProfiles_WithLeftoverKeys_LoadAsTheCircle(string settings)
        {
            StickMouse mouse = LoadMouse(settings);
            StickPadAction pad = LoadPad(settings);
            foreach ((string name, StickDeadZone deadZone, string saved) in new[]
            {
                ("mouse", mouse.DeadMod, MouseSettings(mouse)),
                ("pad", pad.DeadMod, PadSettings(pad)),
            })
            {
                Assert.AreEqual(StickDeadZone.DeadZoneTypes.Radial, deadZone.DeadZoneType, name);
                foreach ((int x, int y) in Grid())
                {
                    Assert.AreEqual(Calc(new StickDeadZone(0.2, 1.0, 0.0), x, y), Calc(deadZone, x, y), name);
                }

                Assert.IsFalse(saved.Contains("CircularDeadZone"), name + ": " + saved);
                Assert.IsFalse(saved.Contains("Bowtie"), name + ": " + saved);
            }
        }

        // --- Classic editor save -----------------------------------------------------------

        private static UniversalMapper MapperFor(UniversalProfile profile)
        {
            ProfileSerializer.EventInputMapper = new SendInputMapping();
            UniversalController controller = new UniversalController(
                new UniversalControllerIdentity(Guid.NewGuid(), UniversalControllerBackendIds.Sdl3, "stick dead zone",
                    new UniversalDeviceIdentity(UniversalControllerBackendIds.Sdl3, "stick dead zone"), DateTimeOffset.UnixEpoch),
                JsmRig.Capabilities(),
                UniversalControllerStateSnapshot.Disconnected());
            return new UniversalMapper(controller, profile.Clone());
        }

        private static StickMapAction LiveStick(UniversalMapper mapper, string stick) =>
            mapper.ActionProfile.ActionSets[0].DefaultActionLayer.stickActionDict[stick];

        private static JObject SavedSettings(UniversalProfile saved, UniversalInputId stick) =>
            (JObject)JsmMergeTestKit.PayloadOf(saved, stick)["Settings"];

        // Split Axes and its two sizes, through each stick panel's view model.
        [TestMethod]
        public void ClassicEditorSave_KeepsSplitAxesThroughSaveAndReload()
        {
            UniversalProfile source = JsmStickKit.ProfileWithRightStick(40, 1, JsmStickKit.AimPayload(360, 360, 0.15, 0.1));
            source = JsmStickKit.WithAction(source, UniversalInputId.LeftStick,
                new JObject { ["ActionMode"] = "StickPadAction", ["Bindings"] = new JObject(), ["Settings"] = new JObject { ["DeadZone"] = 0.15 } });
            UniversalMapper mapper = MapperFor(source);
            try
            {
                StickMouse mouse = (StickMouse)LiveStick(mapper, "RightStick");
                StickPadAction pad = (StickPadAction)LiveStick(mapper, "LeftStick");
                Assert.IsFalse(mouse.DeadMod.SeparateAxisDeadZones);
                Assert.IsFalse(pad.DeadMod.SeparateAxisDeadZones);

                // What the editor sets when it opens set 0, layer 0.
                mapper.EditActionSet = mapper.ActionProfile.ActionSets[0];
                mapper.EditLayer = mapper.ActionProfile.ActionSets[0].DefaultActionLayer;
                StickMousePropViewModel mouseView = new StickMousePropViewModel(mapper, mouse);
                mouseView.SeparateAxisDeadZones = true;
                mouseView.DeadZoneX = 0.25;
                StickPadActionPropViewModel padView = new StickPadActionPropViewModel(mapper, pad);
                padView.SeparateAxisDeadZones = true;
                padView.DeadZoneY = 0.35;
                Assert.AreEqual(0.15, mouse.DeadMod.DeadZoneY, "turning Split Axes on starts both sizes at the dead zone");
                Assert.AreEqual(0.15, pad.DeadMod.DeadZoneX);

                UniversalProfile saved = UniversalClassicProfileProjector.BuildUpdatedProfile(mapper, mapper.ActionProfile, source);
                JObject right = SavedSettings(saved, UniversalInputId.RightStick), left = SavedSettings(saved, UniversalInputId.LeftStick);
                Assert.AreEqual(true, (bool)right["SeparateAxisDeadZones"]);
                Assert.AreEqual(0.25, (double)right["DeadZoneX"]);
                Assert.AreEqual(true, (bool)left["SeparateAxisDeadZones"]);
                Assert.AreEqual(0.35, (double)left["DeadZoneY"]);
                Assert.IsNull(right["CircularDeadZone"]);
                Assert.IsNull(left["CircularDeadZone"]);

                UniversalMapper reloaded = MapperFor(saved);
                try
                {
                    StickDeadZone reloadedMouse = ((StickMouse)LiveStick(reloaded, "RightStick")).DeadMod;
                    StickDeadZone reloadedPad = ((StickPadAction)LiveStick(reloaded, "LeftStick")).DeadMod;
                    Assert.IsTrue(reloadedMouse.SeparateAxisDeadZones);
                    Assert.AreEqual(0.25, reloadedMouse.DeadZoneX);
                    Assert.AreEqual(0.15, reloadedMouse.DeadZoneY);
                    Assert.IsTrue(reloadedPad.SeparateAxisDeadZones);
                    Assert.AreEqual(0.15, reloadedPad.DeadZoneX);
                    Assert.AreEqual(0.35, reloadedPad.DeadZoneY);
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

        // No template stores the removed key, and none saves it.
        [TestMethod]
        public void EveryTemplate_LoadsAndSavesWithoutTheRemovedKey()
        {
            int sticks = 0;
            foreach (string file in TemplateProfileRoundTripTests.TemplateFiles())
            {
                string text = File.ReadAllText(file);
                Assert.IsFalse(text.Contains("CircularDeadZone"), file);
                JObject saved = TemplateProfileRoundTripTests.Save(text);
                Assert.IsFalse(saved.ToString(Formatting.None).Contains("CircularDeadZone"), file);
                sticks += saved.Descendants().OfType<JObject>()
                    .Count(o => (string)o["ActionMode"] == "StickMouseAction" || (string)o["ActionMode"] == "StickPadAction");
            }

            Assert.IsTrue(sticks > 0, "templates hold Aim or pad sticks");
        }
    }
}
