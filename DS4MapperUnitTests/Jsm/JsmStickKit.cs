using System.Globalization;
using DS4MapperTest.Common;
using DS4MapperTest.Jsm.Translation;
using DS4MapperTest.StickActions;
using DS4MapperTest.StickModifiers;
using DS4MapperTest.Universal;
using DS4MapperTest.Universal.Mapping;
using DS4MapperTest.Universal.Profiles;
using Newtonsoft.Json.Linq;

namespace DS4MapperUnitTests.Jsm
{
    // Hand built stick actions for the spikes and parity harness: each JSM mode as the app
    // action, with the exact JSM values (deadzones as DeadZone and
    // MaxZone = 1 - outer, STICK_SENS as DegreesPerSecond and VerticalScale = y / x, the flick
    // settings), and the app's own options that JoyShockMapper does not have set to their neutral
    // values (no output curve, no delta acceleration, no release dampening, sweep sensitivity 1).
    internal static class JsmStickKit
    {
        // The JSM baseline with the calibration of the text, plus one right stick action.
        public static UniversalProfile ProfileWithRightStick(double rwc, double inGameSens, JObject payload, string extraText = "")
        {
            string text = "REAL_WORLD_CALIBRATION = " + rwc.ToString("R", CultureInfo.InvariantCulture) +
                "\nIN_GAME_SENS = " + inGameSens.ToString("R", CultureInfo.InvariantCulture) + (extraText.Length == 0 ? "" : "\n" + extraText);
            UniversalProfile model = JsmMergeTestKit.Merge(JsmBaseline.CreateProfile("stick"), text).Model;
            return WithAction(model, UniversalInputId.RightStick, payload);
        }

        // Adds the payload as a new action of set 0, layer 0 bound to the input (replacing its binding).
        public static UniversalProfile WithAction(UniversalProfile model, UniversalInputId input, JObject payload)
        {
            UniversalProfileActionLayer layer = model.ActionSets.Single(s => s.Index == 0).Layers.Single(l => l.Index == 0);
            int id = layer.Actions.Count == 0 ? 0 : layer.Actions.Max(a => (int)a["id"]) + 1;
            payload = (JObject)payload.DeepClone();
            payload["Id"] = id;
            layer.Actions.Add(new JObject
            {
                ["id"] = id,
                ["type"] = payload["ActionMode"]?.ToString(),
                ["payload"] = payload,
            });

            model.Bindings.RemoveAll(b => b.ActionSet == 0 && b.ActionLayer == 0 && b.Input == input);
            model.Bindings.Add(new UniversalProfileBinding
            {
                ActionSet = 0,
                ActionLayer = 0,
                Input = input,
                ValueKind = UniversalInputCatalog.GetMetadata(input).ValueKind,
                Action = id,
                LegacyInput = UniversalLegacyBindingMap.TryGetBinding(input, out UniversalRuntimeBinding runtime) ? runtime.LegacyBindingId : string.Empty,
            });
            return model;
        }

        public static JObject Payload(JsmStickParityTests.Config config)
        {
            switch (config.Mode)
            {
                case JsmStickReference.Mode.Aim:
                    return AimPayload(Decimal(config.SensX), Decimal(config.SensY), Decimal(config.Inner), Decimal(config.Outer),
                        Decimal(config.AccelRate), Decimal(config.AccelCap));
                case JsmStickReference.Mode.Flick:
                case JsmStickReference.Mode.FlickOnly:
                case JsmStickReference.Mode.RotateOnly:
                    return FlickPayload(config);
                default:
                    throw new ArgumentOutOfRangeException(nameof(config));
            }
        }

        // The shortest decimal of a JSM number, which is what the merge stores (JsmNumber.ToModelValue).
        public static double Decimal(float value)
        {
            return double.Parse(value.ToString("R", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
        }

        public static JObject AimPayload(double sensX, double sensY, double inner, double outer, double accelRate = 0.0, double accelCap = 1000000.0)
        {
            JObject payload = new JObject
            {
                ["ActionMode"] = "StickMouseAction",
                ["Settings"] = new JObject
                {
                    ["DegreesPerSecond"] = sensX,
                    ["VerticalScale"] = sensY / sensX,
                    ["DeadZone"] = inner,
                    ["MaxZone"] = 1.0 - outer,
                    ["OutputCurve"] = "Linear",
                    ["DiagonalRange"] = 90,
                    ["DeltaSettings"] = new JObject { ["Enabled"] = false },
                },
            };
            if (accelRate != 0.0) payload["Settings"]["StickAccelerationRate"] = accelRate;
            if (accelCap != 1000000.0) payload["Settings"]["StickAccelerationCap"] = accelCap;
            return payload;
        }

        public static JObject FlickPayload(JsmStickParityTests.Config config)
        {
            string subMode = config.Mode == JsmStickReference.Mode.FlickOnly ? "FlickOnly"
                : config.Mode == JsmStickReference.Mode.RotateOnly ? "RotateOnly" : "Standard";
            string snap = config.SnapMode == 4 ? "Ninety" : config.SnapMode == 8 ? "FortyFive" : "Off";
            JObject payload = new JObject
            {
                ["ActionMode"] = "StickFlickStickAction",
                ["Settings"] = new JObject
                {
                    ["SubMode"] = subMode,
                    ["FlickThreshold"] = 1.0 - Decimal(config.Outer),
                    ["FlickTime"] = Decimal(config.FlickTime),
                    ["FlickTimeExponent"] = Decimal(config.FlickTimeExponent),
                    ["SnapAngle"] = snap,
                    ["SnapStrength"] = Decimal(config.SnapStrength),
                    ["FrontAngleDeadzone"] = Decimal(config.DeadzoneAngle),
                    ["RotateSmoothOverride"] = Decimal(config.RotateSmoothOverride),
                    ["ReleaseDampeningSpeed"] = 0.0,
                    ["SweepSensitivity"] = 1.0,
                },
            };
            if (config.JsmRelease)
            {
                payload["Settings"]["ReleaseThreshold"] = JsmReleaseThreshold(config);
            }

            return payload;
        }

        // JoyShockMapper ends a flick when the deadzone-processed length drops below 0.9: a raw length of
        // inner + 0.9 * (outer edge - inner), 0.825 with the default zones (G22).
        public static double JsmReleaseThreshold(JsmStickParityTests.Config config)
        {
            double inner = Decimal(config.Inner), outerEdge = 1.0 - Decimal(config.Outer);
            return inner + 0.9 * (outerEdge - inner);
        }

        // The loaded action holds what the payload says (so the harness compares what it means to).
        public static void AssertConfigured(StickMapAction action, JsmStickParityTests.Config config, double rwc, double inGameSens)
        {
            const double tolerance = 1e-6;
            switch (config.Mode)
            {
                case JsmStickReference.Mode.Aim:
                    {
                        StickMouse mouse = (StickMouse)action;
                        Assert.AreEqual(config.SensX, mouse.DegreesPerSecond, tolerance);
                        Assert.AreEqual(config.SensY / config.SensX, mouse.VerticalScale, tolerance);
                        Assert.AreEqual(config.Inner, mouse.DeadMod.DeadZone, tolerance);
                        Assert.AreEqual(1.0 - config.Outer, mouse.DeadMod.MaxZone, tolerance);
                        Assert.AreEqual(0.0, mouse.DeadMod.AntiDeadZone, tolerance);
                        Assert.AreEqual(StickDeadZone.DeadZoneTypes.Radial, mouse.DeadMod.DeadZoneType);
                        Assert.IsFalse(mouse.DeadMod.SeparateAxisDeadZones);
                        Assert.AreEqual(StickOutCurve.Curve.Linear, mouse.OutputCurve);
                        Assert.IsFalse(mouse.MouseDeltaSettings.Enabled);
                        Assert.IsFalse(mouse.MultiplierCompensation);
                        Assert.AreEqual(90, mouse.DiagonalRange);
                        Assert.AreEqual(config.AccelRate, mouse.StickAccelerationRate, tolerance);
                        Assert.AreEqual(config.AccelCap, mouse.StickAccelerationCap, tolerance);
                        break;
                    }

                default:
                    {
                        StickFlickStick flick = (StickFlickStick)action;
                        FlickStickSubMode subMode = config.Mode == JsmStickReference.Mode.FlickOnly ? FlickStickSubMode.FlickOnly
                            : config.Mode == JsmStickReference.Mode.RotateOnly ? FlickStickSubMode.RotateOnly : FlickStickSubMode.Standard;
                        Assert.AreEqual(subMode, flick.SubMode);
                        Assert.AreEqual(1.0 - config.Outer, flick.FlickThreshold, tolerance);
                        Assert.AreEqual(config.JsmRelease, flick.HasReleaseThreshold);
                        Assert.AreEqual(config.JsmRelease ? JsmReleaseThreshold(config) : flick.FlickThreshold, flick.ReleaseThreshold, tolerance);
                        Assert.AreEqual(config.FlickTime, flick.FlickTime, tolerance);
                        Assert.AreEqual(config.FlickTimeExponent, flick.FlickTimeExponent, tolerance);
                        Assert.AreEqual(config.SnapMode == 4 ? FlickSnapAngle.Ninety : config.SnapMode == 8 ? FlickSnapAngle.FortyFive : FlickSnapAngle.Off, flick.SnapAngle);
                        Assert.AreEqual(config.SnapStrength, flick.SnapStrength, tolerance);
                        Assert.AreEqual(config.DeadzoneAngle, flick.FrontAngleDeadzone, tolerance);
                        Assert.AreEqual(config.RotateSmoothOverride, flick.RotateSmoothOverride, tolerance);
                        Assert.AreEqual(0.0, flick.ReleaseDampeningSpeed, tolerance);
                        Assert.AreEqual(1.0, flick.SweepSensitivity, tolerance);
                        Assert.IsFalse(flick.MultiplierCompensation);
                        Assert.AreEqual(rwc, flick.RealWorldCalibration, tolerance);
                        Assert.AreEqual(inGameSens, flick.InGameSens, tolerance);
                        break;
                    }
            }
        }
    }
}
