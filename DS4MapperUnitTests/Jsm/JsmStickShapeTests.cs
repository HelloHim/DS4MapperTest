using DS4MapperTest.Jsm.Sync;
using DS4MapperTest.Jsm.Translation;
using DS4MapperTest.Universal;
using DS4MapperTest.Universal.Profiles;

namespace DS4MapperUnitTests.Jsm
{
    // LEFT_/RIGHT_ANGLE_TO_X, _ANGLE_TO_Y and LEFT_/RIGHT_WIND_X (JSM-CC 0ace2da JoyShock.cpp 1263-1415), against a transcription
    // of the C++ in single precision, every poll.
    [TestClass]
    public class JsmStickShapeTests
    {
        private const float Inner = 0.15f;
        private const float OuterDz = 0.1f;

        // The part of processStick for these modes, line for line.
        private sealed class Reference
        {
            public float AngleInner = 0.0f, AngleOuter = 10.0f, StickPower = 1.0f;
            public float Range = 900.0f, WindPower = 1.0f, UnwindRate = 1800.0f;
            public float UndeadInner, UndeadOuter, Unpower;
            private float lastX, lastY, winding;

            public (bool Written, float X, float Y) Step(string mode, float rawX, float rawY, float deltaTime)
            {
                float stickX = rawX, stickY = rawY;
                float outer = 1.0f - OuterDz;
                float lx = lastX, ly = lastY;
                Dead(ref lx, ref ly, Inner, outer);
                Dead(ref stickX, ref stickY, Inner, outer);
                lastX = rawX;
                lastY = rawY;
                float absX = MathF.Abs(stickX), absY = MathF.Abs(stickY);
                float stickLength = MathF.Sqrt(stickX * stickX + stickY * stickY);
                float rawLength = MathF.Sqrt(rawX * rawX + rawY * rawY);
                float livezone = 1.0f - UndeadOuter - UndeadInner;
                if (mode.Contains("ANGLE_TO"))
                {
                    if (!(rawLength > Inner)) return (false, 0, 0);
                    bool isX = mode.EndsWith("_X");
                    float stickAngle = isX ? MathF.Atan2(stickX, absY) : MathF.Atan2(stickY, absX);
                    float absAngle = MathF.Abs(stickAngle * 180.0f / MathF.PI);
                    float signAngle = stickAngle < 0.0f ? -1.0f : 1.0f;
                    float v = MathF.Max(0.0f, MathF.Min(1.0f, (absAngle - AngleInner) / (90.0f - AngleOuter - AngleInner)));
                    v *= MathF.Pow(stickLength, StickPower);
                    if (livezone <= 0.0f) return (false, 0, 0);
                    if (Unpower != 0.0f) v = MathF.Pow(v, 1.0f / Unpower);
                    if (v < 1.0f) v = UndeadInner + v * livezone;
                    float s = signAngle * v;
                    return (true, isX ? s : 0.0f, isX ? 0.0f : s);
                }

                if (stickLength > 0.0f && lx != 0.0f && ly != 0.0f)
                {
                    float stickAngle = MathF.Atan2(-stickX, stickY);
                    float lastAngle = MathF.Atan2(-lx, ly);
                    float change = ((stickAngle - lastAngle) + MathF.PI) % (2.0f * MathF.PI);
                    if (change < 0) change += 2.0f * MathF.PI;
                    change -= MathF.PI;
                    winding -= change * stickLength * 180.0f / MathF.PI;
                }

                if (stickLength < 1.0f)
                {
                    float absWinding = MathF.Abs(winding);
                    float unwind = UnwindRate * (1.0f - stickLength) * deltaTime;
                    float sign = winding < 0.0f ? -1.0f : 1.0f;
                    if (absWinding <= unwind) winding = 0.0f; else winding -= unwind * sign;
                }

                float newSign = winding < 0.0f ? -1.0f : 1.0f;
                float power = WindPower == 0.0f ? 1.0f : WindPower;
                float remapped = MathF.Min(MathF.Pow(MathF.Abs(winding) / Range * 2.0f, power), 1.0f);
                if (livezone <= 0.0f) return (false, 0, 0);
                if (Unpower != 0.0f) remapped = MathF.Pow(remapped, 1.0f / Unpower);
                if (remapped < 1.0f) remapped = UndeadInner + remapped * livezone;
                return (true, newSign * remapped, 0.0f);
            }

            private static void Dead(ref float x, ref float y, float inner, float outer)
            {
                float length = MathF.Sqrt(x * x + y * y);
                if (length <= inner) { x = 0; y = 0; return; }
                if (length >= outer) { x /= length; y /= length; return; }
                float rescale = (length - inner) / (outer - inner) / length;
                x *= rescale;
                y *= rescale;
            }
        }

        private static IEnumerable<(float X, float Y)> Stream(string name)
        {
            switch (name)
            {
                case "circle":
                    for (int i = 0; i < 2400; i++)
                    {
                        double a = i * 0.01;
                        yield return ((float)(0.85 * Math.Cos(a)), (float)(0.85 * Math.Sin(a)));
                    }
                    break;
                case "spiral":
                    for (int i = 0; i < 2000; i++)
                    {
                        double a = i * 0.02, r = 0.05 + 0.9 * i / 2000.0;
                        yield return ((float)(r * Math.Cos(-a)), (float)(r * Math.Sin(-a)));
                    }
                    break;
                default:
                    // Out and back along changing angles, with rests.
                    for (int k = 0; k < 8; k++)
                    {
                        double a = k * 0.83;
                        for (int i = 0; i <= 100; i++) yield return ((float)(i / 100.0 * Math.Cos(a)), (float)(i / 100.0 * Math.Sin(a)));
                        for (int i = 0; i < 50; i++) yield return (0.0f, 0.0f);
                    }
                    break;
            }
        }

        private static (float X, float Y) AppStick(JsmRig rig, bool left) => left ? ((float)rig.PadState.LX, (float)rig.PadState.LY) : ((float)rig.PadState.RX, (float)rig.PadState.RY);

        private static void Compare(string mode, string settings, Reference reference, string stream)
        {
            string text = "VIRTUAL_CONTROLLER = XBOX\nLEFT_STICK_MODE = " + mode + "\nSTICK_DEADZONE_INNER = 0.15\nSTICK_DEADZONE_OUTER = 0.1\n" + settings;
            JsmRig rig = JsmRig.FromText(text);
            bool left = mode.StartsWith("LEFT_");
            double worst = 0.0;
            int polls = 0, jumps = 0;
            foreach ((float x, float y) in Stream(stream))
            {
                rig.SetStick(UniversalInputId.LeftStick, x, y).Tick(1);
                (bool written, float ex, float ey) = reference.Step(mode, x, y, 0.001f);
                (float ax, float ay) = AppStick(rig, left);
                bool saturating = Math.Abs(MathF.Sqrt(x * x + y * y) - 0.9f) < 3e-3f; // JSM normalises to 0.99999994 or 1 here, and the curve jumps at 1
                if (written && !saturating)
                {
                    double d = Math.Max(Math.Abs(ax - ex), Math.Abs(ay - ey));
                    // Where the 0..1 value reaches 1 the curve jumps (it is remapped only below 1), so a poll that is 1 in one precision and
                    // just below 1 in the other is the size of the jump apart. A few polls of a stream, never a drift.
                    if (d > 2e-4) jumps++; else worst = Math.Max(worst, d);
                }

                polls++;
            }

            Assert.IsTrue(polls > 0);
            Assert.IsTrue(jumps <= 12, mode + " on " + stream + " " + settings.Replace("\n", " ") + ": " + jumps + " polls differ");
            Assert.IsTrue(worst <= 2e-4, mode + " on " + stream + " " + settings.Replace("\n", " ") + ": worst difference " + worst);
        }

        [TestMethod]
        [DataRow("LEFT_ANGLE_TO_X")]
        [DataRow("LEFT_ANGLE_TO_Y")]
        [DataRow("RIGHT_ANGLE_TO_X")]
        [DataRow("RIGHT_ANGLE_TO_Y")]
        public void AngleTo_MatchesTheSource(string mode)
        {
            foreach (string stream in new[] { "circle", "spiral", "rays" })
            {
                Compare(mode, string.Empty, new Reference(), stream);
                Compare(mode, "ANGLE_TO_AXIS_DEADZONE_INNER = 5\nANGLE_TO_AXIS_DEADZONE_OUTER = 20\nSTICK_POWER = 2",
                    new Reference { AngleInner = 5.0f, AngleOuter = 20.0f, StickPower = 2.0f }, stream);
                string side = mode.StartsWith("LEFT") ? "LEFT" : "RIGHT";
                Compare(mode, side + "_STICK_UNDEADZONE_INNER = 0.2\n" + side + "_STICK_UNDEADZONE_OUTER = 0.1\n" + side + "_STICK_UNPOWER = 2",
                    new Reference { UndeadInner = 0.2f, UndeadOuter = 0.1f, Unpower = 2.0f }, stream);
            }
        }

        [TestMethod]
        [DataRow("LEFT_WIND_X")]
        [DataRow("RIGHT_WIND_X")]
        public void Wind_MatchesTheSource(string mode)
        {
            foreach (string stream in new[] { "circle", "spiral", "rays" })
            {
                Compare(mode, string.Empty, new Reference(), stream);
                Compare(mode, "WIND_STICK_RANGE = 360\nWIND_STICK_POWER = 2\nUNWIND_RATE = 500",
                    new Reference { Range = 360.0f, WindPower = 2.0f, UnwindRate = 500.0f }, stream);
            }
        }

        [TestMethod]
        public void Wind_TurningTheStickRound_WindsTheAxisUp_AndItUnwindsAtRest()
        {
            JsmRig rig = JsmRig.FromText("VIRTUAL_CONTROLLER = XBOX\nLEFT_STICK_MODE = LEFT_WIND_X\nSTICK_DEADZONE_INNER = 0.15\nSTICK_DEADZONE_OUTER = 0.1\nUNWIND_RATE = 360\nWIND_STICK_RANGE = 720");
            for (int i = 0; i < 600; i++)
            {
                double a = i * 0.02;
                rig.SetStick(UniversalInputId.LeftStick, 0.95 * Math.Cos(a), 0.95 * Math.Sin(a)).Tick(1);
            }

            double wound = Math.Abs(rig.PadState.LX);
            Assert.IsTrue(wound > 0.3, "wound up: " + wound);
            rig.SetStick(UniversalInputId.LeftStick, 0.0, 0.0).Tick(3000);
            Assert.AreEqual(0.0, rig.PadState.LX, 1e-6, "unwound at rest");
            Assert.AreEqual(0.0, rig.PadState.LY, 1e-9);
        }

        [TestMethod]
        public void AngleTo_TheStickAngleIsTheAxis()
        {
            JsmRig rig = JsmRig.FromText("VIRTUAL_CONTROLLER = XBOX\nLEFT_STICK_MODE = LEFT_ANGLE_TO_X\nSTICK_DEADZONE_INNER = 0.15\nSTICK_DEADZONE_OUTER = 0.1");
            rig.SetStick(UniversalInputId.LeftStick, 0.0, 1.0).Tick(3);
            Assert.AreEqual(0.0, rig.PadState.LX, 1e-4, "straight up is neutral");
            rig.SetStick(UniversalInputId.LeftStick, 1.0, 0.0).Tick(3);
            Assert.AreEqual(1.0, rig.PadState.LX, 1e-4, "straight right is full");
            rig.SetStick(UniversalInputId.LeftStick, -1.0, 0.0).Tick(3);
            Assert.AreEqual(-1.0, rig.PadState.LX, 1e-4, "straight left is full the other way");
            Assert.AreEqual(0.0, rig.PadState.LY, 1e-9);
        }

        [TestMethod]
        public void Merge_TheModesAndTheirSettingsComeBackAsText()
        {
            string source = "VIRTUAL_CONTROLLER = XBOX\nLEFT_STICK_MODE = LEFT_ANGLE_TO_Y\nRIGHT_STICK_MODE = RIGHT_WIND_X\nANGLE_TO_AXIS_DEADZONE_INNER = 3\nANGLE_TO_AXIS_DEADZONE_OUTER = 12\nWIND_STICK_RANGE = 540\nWIND_STICK_POWER = 1.5\nUNWIND_RATE = 900";
            JsmMergeResult result = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), source);
            string text = JsmExporter.Generate(result.Model).Text;
            foreach (string line in new[] { "LEFT_STICK_MODE = LEFT_ANGLE_TO_Y", "RIGHT_STICK_MODE = RIGHT_WIND_X", "ANGLE_TO_AXIS_DEADZONE_INNER = 3",
                "ANGLE_TO_AXIS_DEADZONE_OUTER = 12", "WIND_STICK_RANGE = 540", "WIND_STICK_POWER = 1.5", "UNWIND_RATE = 900" })
            {
                StringAssert.Contains(text, line);
            }

            Assert.AreEqual(text, JsmExporter.Generate(JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), text).Model).Text, "stable");
        }
    }
}
