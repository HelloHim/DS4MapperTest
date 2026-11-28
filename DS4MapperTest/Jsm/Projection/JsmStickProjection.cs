using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Document;
using DS4MapperTest.Jsm.Interpretation;
using DS4MapperTest.Jsm.Parsing;
using DS4MapperTest.Jsm.Sync;
using DS4MapperTest.Jsm.Translation;
using DS4MapperTest.MapperUtil;
using DS4MapperTest.Universal;
using DS4MapperTest.Universal.Mapping;
using DS4MapperTest.Universal.Profiles;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace DS4MapperTest.Jsm.Projection
{
    internal enum JsmStick
    {
        Left,
        Right,

        // The motion stick and the touch stick: only their mouse modes have a stick action; the other modes are profile settings.
        Motion,
        Touch,
    }

    // The two sticks' modes and settings. Base layer only: the
    // action bound to LeftStick or RightStick in set 0, layer 0.
    //
    // Mode to action: NO_MOUSE (and the legacy OUTER_RING) is a StickPadAction, or no action at all;
    // AIM a StickMouseAction; FLICK, FLICK_ONLY and ROTATE_ONLY a StickFlickStickAction with SubMode
    // Standard, FlickOnly and RotateOnly.
    //
    // A stick action is text-readable when every setting it has that JoyShockMapper has no line for
    // behaves as JoyShockMapper does (no output curve, no release
    // dampening, ...) and every value its mode uses is a number JoyShockMapper can say exactly. A
    // stick that is not text-readable is wholly UI only: no mode line and no setting lines are read
    // from it, and the text never touches it unless the text states its mode.
    //
    // STICK_SENS, the FLICK_* settings and ROTATE_SMOOTH_OVERRIDE are one setting for both sticks in
    // JoyShockMapper and one per action in the app: the text value is the left stick's when the left
    // stick uses it, otherwise the right stick's (two sticks: the majority is a tie, and ties go to the
    // left stick), and a stick whose own value differs is UI only. The dead zones have a shared and a
    // per stick form; the shared form is read only where both sticks use it and agree.
    internal static class JsmStickProjection
    {
        // The Implemented commands this projection applies (each Implemented command has one consumer).
        internal static readonly string[] ImplementedCommands =
        {
            "LEFT_STICK_MODE", "RIGHT_STICK_MODE", "STICK_SENS",
            "STICK_DEADZONE_INNER", "STICK_DEADZONE_OUTER",
            "LEFT_STICK_DEADZONE_INNER", "LEFT_STICK_DEADZONE_OUTER", "RIGHT_STICK_DEADZONE_INNER", "RIGHT_STICK_DEADZONE_OUTER",
            "FLICK_TIME", "FLICK_TIME_EXPONENT", "FLICK_SNAP_MODE", "FLICK_SNAP_STRENGTH", "FLICK_DEADZONE_ANGLE", "ROTATE_SMOOTH_OVERRIDE",
            "FLICK_STICK_OUTPUT",
            "SCREEN_RESOLUTION_X", "SCREEN_RESOLUTION_Y", "MOUSE_RING_RADIUS",
            "STICK_POWER", "STICK_ACCELERATION_RATE", "STICK_ACCELERATION_CAP", "MOUSELIKE_FACTOR", "RETURN_DEADZONE_IS_ACTIVE", "EDGE_PUSH_IS_ACTIVE", "RETURN_DEADZONE_ANGLE", "RETURN_DEADZONE_ANGLE_CUTOFF",
            "SCROLL_SENS",
        };

        internal const string NoMouse = "NO_MOUSE";
        internal const string Aim = "AIM";
        internal const string Flick = "FLICK";
        internal const string FlickOnly = "FLICK_ONLY";
        internal const string RotateOnly = "ROTATE_ONLY";
        internal const string MouseRing = "MOUSE_RING";
        internal const string MouseArea = "MOUSE_AREA";
        internal const string HybridAim = "HYBRID_AIM";
        internal const string ScrollWheel = "SCROLL_WHEEL";

        // JoyShockMapper's virtual controller stick modes: the stick drives the virtual left or right stick (any physical
        // stick to either), a Joystick (StickTranslateAction) with JsmOutput on.
        internal const string VirtualLeft = "LEFT_STICK";
        internal const string VirtualRight = "RIGHT_STICK";
        internal const string TranslateType = "StickTranslateAction";

        // JSM-CC's modes that write one axis of a virtual stick (StickActions.JsmStickShapes): a Joystick with JsmOutput on and a
        // JsmShape. The name says the virtual stick (LEFT_ or RIGHT_) and the shape.
        internal static readonly string[] ShapeModes = { "LEFT_ANGLE_TO_X", "LEFT_ANGLE_TO_Y", "RIGHT_ANGLE_TO_X", "RIGHT_ANGLE_TO_Y", "LEFT_WIND_X", "RIGHT_WIND_X" };
        internal static bool IsShapeMode(string mode) => Array.IndexOf(ShapeModes, mode) >= 0;
        internal static bool IsVirtualMode(string mode) => mode == VirtualLeft || mode == VirtualRight || IsShapeMode(mode);
        internal static bool IsAngleMode(string mode) => mode != null && mode.Contains("ANGLE_TO");
        // LS or RS.
        internal static string VirtualOutput(string mode) => mode != null && mode.StartsWith("LEFT_", StringComparison.Ordinal) ? "LS" : "RS";
        // The stored JsmShape of a mode.
        internal static string ShapeName(string mode) => mode == null || !IsShapeMode(mode) ? "Stick" : mode.EndsWith("WIND_X", StringComparison.Ordinal) ? "WindX" : mode.EndsWith("ANGLE_TO_X", StringComparison.Ordinal) ? "AngleToX" : "AngleToY";
        private static string ShapeMode(string output, string shape)
        {
            string side = output == "LS" ? "LEFT_" : "RIGHT_";
            return shape == "WindX" ? side + "WIND_X" : shape == "AngleToX" ? side + "ANGLE_TO_X" : shape == "AngleToY" ? side + "ANGLE_TO_Y" : output == "LS" ? VirtualLeft : VirtualRight;
        }

        internal const string MouseType = "StickMouseAction";
        internal const string FlickType = "StickFlickStickAction";
        internal const string PadType = "StickPadAction";

        // ProfileSettings key holding the direction lines (LUP, RDOWN, ...) of a stick that is not in NO_MOUSE, for a mode shift that is.
        internal const string DormantDirectionsKey = "DormantStickDirections";
        internal const string NoActionType = "StickNoAction";
        internal const string RingType = "StickMouseRingAction";
        internal const string AreaType = "StickMouseAreaAction";
        internal const string HybridType = "StickHybridAimAction";
        internal const string CircularType = "StickCircularAction";

        internal const string Sens = "STICK_SENS";
        internal const string FlickTime = "FLICK_TIME";
        internal const string Exponent = "FLICK_TIME_EXPONENT";
        internal const string SnapMode = "FLICK_SNAP_MODE";
        internal const string SnapStrength = "FLICK_SNAP_STRENGTH";
        internal const string DeadzoneAngle = "FLICK_DEADZONE_ANGLE";
        internal const string RotateSmooth = "ROTATE_SMOOTH_OVERRIDE";
        internal const string FlickOutput = "FLICK_STICK_OUTPUT";
        internal const string Inner = "STICK_DEADZONE_INNER";
        internal const string Outer = "STICK_DEADZONE_OUTER";
        internal const string ResolutionX = "SCREEN_RESOLUTION_X";
        internal const string ResolutionY = "SCREEN_RESOLUTION_Y";
        internal const string RingRadius = "MOUSE_RING_RADIUS";
        internal const string Power = "STICK_POWER";
        internal const string AccelRate = "STICK_ACCELERATION_RATE";
        internal const string AccelCap = "STICK_ACCELERATION_CAP";
        internal const string Mouselike = "MOUSELIKE_FACTOR";
        internal const string ReturnActive = "RETURN_DEADZONE_IS_ACTIVE";
        internal const string EdgePush = "EDGE_PUSH_IS_ACTIVE";
        internal const string ReturnAngle = "RETURN_DEADZONE_ANGLE";
        internal const string ReturnCutoff = "RETURN_DEADZONE_ANGLE_CUTOFF";
        internal const string ScrollSens = "SCROLL_SENS";

        // The order is the generator's: SCREEN_RESOLUTION_Y before MOUSE_RING_RADIUS, which JoyShockMapper
        // only takes when it is at most SCREEN_RESOLUTION_Y.
        internal static readonly string[] GlobalSettings = { Sens, FlickTime, Exponent, SnapMode, SnapStrength, DeadzoneAngle, RotateSmooth, FlickOutput,
            ResolutionX, ResolutionY, RingRadius, Power, AccelRate, AccelCap, Mouselike, ReturnActive, EdgePush, ReturnAngle, ReturnCutoff, ScrollSens };
        internal static readonly string[] ZoneSettings = { Inner, Outer };

        // What FLICK uses (FLICK_ONLY the same but ROTATE_SMOOTH_OVERRIDE).
        private static readonly HashSet<string> FlickSettings = new HashSet<string>(StringComparer.Ordinal)
        {
            Inner, Outer, FlickTime, Exponent, SnapMode, SnapStrength, DeadzoneAngle, RotateSmooth, FlickOutput,
        };
        internal static readonly JsmStick[] Sticks = { JsmStick.Left, JsmStick.Right };
        internal static readonly JsmStick[] VirtualSticks = { JsmStick.Motion, JsmStick.Touch };
        internal static readonly JsmStick[] AllSticks = { JsmStick.Left, JsmStick.Right, JsmStick.Motion, JsmStick.Touch };
        internal static bool IsVirtual(JsmStick stick) => stick == JsmStick.Motion || stick == JsmStick.Touch;

        // JoyShockMapper ends a flick when the deadzone-processed length drops below 0.9 (G22).
        internal const double FlickReleaseShare = 0.9;

        // JoyShockMapper holds two NO_MOUSE directions over 36.87 degrees (x < -0.5|y| and so on); the
        // app's whole-degree diagonal range closest to it, and a new Directional Pad's default (G19).
        internal const int NoMouseDiagonalRange = 37;

        // The app's own limits, where JoyShockMapper allows more.
        private const double MaxDegreesPerSecond = 7200.0;
        private const double MaxVerticalScale = 10.0;
        private const double MaxFrontAngle = 180.0;
        private const double MaxScreenResolution = StickActions.StickMouseRing.MaxScreenResolution;

        internal static string Prefix(JsmStick stick) => stick == JsmStick.Left ? "LEFT" : stick == JsmStick.Right ? "RIGHT" : stick == JsmStick.Motion ? "MOTION" : "TOUCH";
        internal static string ModeCommand(JsmStick stick) => Prefix(stick) + "_STICK_MODE";
        internal static string ZoneKey(JsmStick stick, string zone) => Prefix(stick) + "_" + zone;
        internal static UniversalInputId Input(JsmStick stick) => stick == JsmStick.Left ? UniversalInputId.LeftStick : stick == JsmStick.Right ? UniversalInputId.RightStick
            : stick == JsmStick.Motion ? UniversalInputId.MotionStick : UniversalInputId.TouchStick;
        private static string Name(JsmStick stick) => stick == JsmStick.Left ? "left stick" : stick == JsmStick.Right ? "right stick" : stick == JsmStick.Motion ? "motion stick" : "touch stick";
        private static string Title(JsmStick stick) => stick == JsmStick.Left ? "Left stick" : stick == JsmStick.Right ? "Right stick" : stick == JsmStick.Motion ? "Motion stick" : "Touch stick";

        // The settings each mode uses (the others of the action do nothing in that mode).
        internal static bool Uses(string mode, string setting)
        {
            switch (mode)
            {
                case NoMouse: return setting == Inner;
                case Aim: return setting == Sens || setting == Inner || setting == Outer || setting == Power || setting == AccelRate || setting == AccelCap;
                // JoyShock.cpp 1325-1469 (STICK_SENS, STICK_POWER, both zones and the HYBRID_AIM settings).
                case HybridAim: return setting == Sens || setting == Inner || setting == Outer || setting == Power || setting == Mouselike ||
                    setting == ReturnActive || setting == EdgePush || setting == ReturnAngle || setting == ReturnCutoff;
                case Flick: return FlickSettings.Contains(setting);
                case FlickOnly: return FlickSettings.Contains(setting) && setting != RotateSmooth;
                case RotateOnly: return setting == Inner || setting == Outer || setting == RotateSmooth || setting == FlickOutput;
                case VirtualLeft:
                case VirtualRight: return setting == Inner || setting == Outer;
                case "LEFT_ANGLE_TO_X":
                case "LEFT_ANGLE_TO_Y":
                case "RIGHT_ANGLE_TO_X":
                case "RIGHT_ANGLE_TO_Y": return setting == Inner || setting == Outer || setting == Power;
                case "LEFT_WIND_X":
                case "RIGHT_WIND_X": return setting == Inner || setting == Outer;
                // JoyShock.cpp 1119-1137: only the direction after the inner dead zone is used.
                case MouseRing: return setting == Inner || setting == ResolutionX || setting == ResolutionY || setting == RingRadius;
                // JoyShock.cpp 1110-1118: the raw stick, no dead zones.
                case MouseArea: return setting == RingRadius;
                // JoyShock.cpp 1138-1158: the angle after the inner dead zone, and SCROLL_SENS (its first value).
                case ScrollWheel: return setting == Inner || setting == ScrollSens;
                default: return false;
            }
        }

        internal static string TypeOf(string mode)
        {
            switch (mode)
            {
                case NoMouse: return PadType;
                case Aim: return MouseType;
                case Flick:
                case FlickOnly:
                case RotateOnly: return FlickType;
                case VirtualLeft:
                case VirtualRight:
                case "LEFT_ANGLE_TO_X":
                case "LEFT_ANGLE_TO_Y":
                case "RIGHT_ANGLE_TO_X":
                case "RIGHT_ANGLE_TO_Y":
                case "LEFT_WIND_X":
                case "RIGHT_WIND_X": return TranslateType;
                case MouseRing: return RingType;
                case MouseArea: return AreaType;
                case HybridAim: return HybridType;
                case ScrollWheel: return CircularType;
                default: return null;
            }
        }

        private static string SubModeOf(string mode) => mode == FlickOnly ? "FlickOnly" : mode == RotateOnly ? "RotateOnly" : "Standard";

        // The app saves SubMode as a number (FlickStickSubMode has no string converter) and reads either form.
        private static int SubModeNumber(string mode) => mode == FlickOnly ? (int)StickActions.FlickStickSubMode.FlickOnly
            : mode == RotateOnly ? (int)StickActions.FlickStickSubMode.RotateOnly : (int)StickActions.FlickStickSubMode.Standard;

        private static string SubModeName(JObject settings)
        {
            JToken token = settings?["SubMode"];
            if (token == null || token.Type == JTokenType.Null) return "Standard";
            if (token.Type == JTokenType.Integer) return Enum.IsDefined(typeof(StickActions.FlickStickSubMode), token.Value<int>())
                ? ((StickActions.FlickStickSubMode)token.Value<int>()).ToString() : token.ToString();
            return Text(settings, "SubMode", "Standard");
        }

        private static string DefaultText(string setting)
        {
            string key = setting == Inner || setting == Outer ? "LEFT_" + setting : setting;
            return JsmCommandTable.Default.TryGet(key, out JsmCommand command) ? command.Info.DefaultText : string.Empty;
        }

        // ---- the numbers the text writes and reads -------------------------------------------------------

        // MaxZone and the flick threshold are 1 - STICK_DEADZONE_OUTER.
        internal static double OuterEdge(double outer) => 1.0 - outer;

        // The raw length a flick ends below: JoyShockMapper's processed length 0.9 (G22).
        internal static double ReleaseThreshold(double inner, double outerEdge) => inner + FlickReleaseShare * (outerEdge - inner);

        private static bool Exact(double value, out string text)
        {
            text = null;
            if (!double.IsFinite(value) || !JsmNumber.IsExactModelValue(value)) return false;
            text = JsmFormat.Number(value);
            return text != null;
        }

        private static bool OuterFromEdge(double edge, out string text)
        {
            double outer = JsmNumber.ToModelValue(1.0 - edge);
            text = null;
            return outer >= 0.0 && outer <= 1.0 && OuterEdge(outer) == edge && Exact(outer, out text);
        }

        private static bool InnerFromRelease(double release, double edge, out string text)
        {
            text = null;
            double inner = JsmNumber.ToModelValue((release - FlickReleaseShare * edge) / (1.0 - FlickReleaseShare));
            return inner >= 0.0 && inner <= 1.0 && ReleaseThreshold(inner, edge) == release && Exact(inner, out text);
        }

        // STICK_SENS as DegreesPerSecond and VerticalScale = y / x; a stick with no speed is "0".
        private static bool SensText(double degrees, double scale, out string text)
        {
            text = null;
            if (!Exact(degrees, out string x)) return false;
            if (degrees == 0.0)
            {
                text = "0";
                return true;
            }

            double vertical = JsmNumber.ToModelValue(degrees * scale);
            if (vertical / degrees != scale || !Exact(vertical, out string y)) return false;
            text = vertical == degrees ? x : x + " " + y;
            return true;
        }

        private static string SnapName(string snapAngle)
        {
            switch (snapAngle)
            {
                case "Off": return "NONE";
                case "Ninety": return "FOUR";
                case "FortyFive": return "EIGHT";
                default: return null;
            }
        }

        private static string SnapAngle(double count) => count == 4 ? "Ninety" : count == 8 ? "FortyFive" : "Off";

        // ---- reading the model ---------------------------------------------------------------------------

        // How the model holds one stick, and whether the text can say it.
        internal sealed class StickRead
        {
            public JsmStick Stick { get; }
            public JObject Action { get; }
            public string Type { get; }
            public JObject Settings { get; }

            // NO_MOUSE (no action, a StickNoAction or a StickPadAction), AIM, FLICK, FLICK_ONLY,
            // ROTATE_ONLY, or null for an action no JoyShockMapper mode describes.
            public string Mode { get; set; }

            // Why the stick is UI only; empty when the text can say it.
            public List<JsmUiOnlyReason> Reasons { get; } = new List<JsmUiOnlyReason>();

            // What the text never says but keeps next to it (a name, the direction bindings of an Aim stick).
            public List<JsmUiOnlyReason> Residue { get; } = new List<JsmUiOnlyReason>();

            // The JoyShockMapper text of every setting the mode uses that the model holds exactly.
            public Dictionary<string, string> Values { get; } = new Dictionary<string, string>(StringComparer.Ordinal);

            public bool Unbound => Action == null || Type == NoActionType;
            public bool Readable => Mode != null && Reasons.Count == 0;

            // The action has a type whose mode uses the setting.
            public bool User(string setting) => !Unbound && Mode != null && Uses(Mode, setting) && !(IsVirtual(Stick) && ZoneSettings.Contains(setting));

            public StickRead(JsmStick stick, JObject action, string type, JObject settings)
            {
                Stick = stick;
                Action = action;
                Type = type;
                Settings = settings;
            }
        }

        internal sealed class StickSnapshot
        {
            public StickRead Left { get; }
            public StickRead Right { get; }

            public StickRead Motion { get; }
            public StickRead Touch { get; }

            public StickSnapshot(StickRead left, StickRead right, StickRead motion, StickRead touch)
            {
                Left = left;
                Right = right;
                Motion = motion;
                Touch = touch;
            }

            public StickRead this[JsmStick stick] => stick == JsmStick.Left ? Left : stick == JsmStick.Right ? Right : stick == JsmStick.Motion ? Motion : Touch;

            // The two physical sticks (the dead zones are theirs alone).
            public IEnumerable<StickRead> Both => new[] { Left, Right };

            // Every stick with an action: the settings JoyShockMapper keeps once are shared by all of these.
            public IEnumerable<StickRead> All => new[] { Left, Right, Motion, Touch };
        }

        internal static StickSnapshot Read(UniversalProfile model)
        {
            StickSnapshot snapshot = new StickSnapshot(ReadStick(model, JsmStick.Left), ReadStick(model, JsmStick.Right), ReadStick(model, JsmStick.Motion), ReadStick(model, JsmStick.Touch));

            // A Mouse Area's radius is MOUSE_RING_RADIUS, which JoyShockMapper keeps at most SCREEN_RESOLUTION_Y: the
            // height a Mouse Ring on the other stick works in, or the default.
            foreach (StickRead area in snapshot.All.Where(read => read.Mode == MouseArea && read.Readable))
            {
                StickRead ring = snapshot.All.FirstOrDefault(read => read.Mode == MouseRing && read.Readable);
                double height = ring != null ? double.Parse(ring.Values[ResolutionY], CultureInfo.InvariantCulture) : StickActions.StickMouseRing.DefaultScreenResolutionY;
                double radius = double.Parse(area.Values[RingRadius], CultureInfo.InvariantCulture);
                if (radius > height)
                {
                    area.Reasons.Add(new JsmUiOnlyReason(string.Empty, "The " + Name(area.Stick) + " has an area radius of " + Show(radius) +
                        " pixels, larger than the screen height " + Show(height) + "; JoyShockMapper's MOUSE_RING_RADIUS is at most SCREEN_RESOLUTION_Y", true));
                }
            }

            // One value for both sticks: the left stick's when it uses the setting (a tie goes to the left).
            foreach (string setting in GlobalSettings)
            {
                StickRead first = snapshot.All.FirstOrDefault(read => read.Readable && read.User(setting));
                if (first == null) continue;
                foreach (StickRead other in snapshot.All.Where(read => read != first && read.Readable && read.User(setting)))
                {
                    if (!string.Equals(other.Values[setting], first.Values[setting], StringComparison.Ordinal))
                    {
                        other.Reasons.Add(new JsmUiOnlyReason(string.Empty, "The " + Name(other.Stick) + "'s " + setting + " (" + other.Values[setting] +
                            ") differs from the " + Name(first.Stick) + "'s (" + first.Values[setting] + "); JoyShockMapper has one " + setting +
                            " for both sticks", true));
                    }
                }
            }

            return snapshot;
        }

        private static StickRead ReadStick(UniversalProfile model, JsmStick stick)
        {
            JObject action = Layer.Open(model, create: false)?.StickAction(Input(stick));
            JObject payload = action == null ? null : Layer.Payload(action);
            string type = action == null ? null : Layer.ModeOf(action);
            StickRead read = new StickRead(stick, action, type, payload?["Settings"] as JObject);
            try
            {
                switch (type)
                {
                    case null:
                    case NoActionType:
                        read.Mode = NoMouse;
                        break;
                    case PadType:
                        read.Mode = NoMouse;
                        ReadPad(read, payload);
                        break;
                    case MouseType:
                        read.Mode = Aim;
                        ReadMouse(read, payload);
                        break;
                    case FlickType:
                        ReadFlick(read);
                        break;
                    case TranslateType:
                        ReadTranslate(read, payload, model);
                        break;
                    case RingType:
                        read.Mode = MouseRing;
                        ReadRing(read, payload);
                        break;
                    case AreaType:
                        read.Mode = MouseArea;
                        ReadArea(read, payload);
                        break;
                    case HybridType:
                        read.Mode = HybridAim;
                        ReadHybrid(read, payload);
                        break;
                    case CircularType:
                        read.Mode = ScrollWheel;
                        ReadCircular(read, payload);
                        break;
                    default:
                        read.Reasons.Add(new JsmUiOnlyReason(string.Empty, "The " + Name(stick) + " is a " + TypeTitle(type, null) +
                            ", which the text cannot describe yet", true));
                        break;
                }
            }
            catch (Exception exception) when (exception is FormatException || exception is InvalidCastException ||
                exception is OverflowException || exception is ArgumentException || exception is InvalidOperationException)
            {
                read.Reasons.Add(new JsmUiOnlyReason(string.Empty, "The " + Name(stick) + "'s settings are stored in a form the text cannot describe", false));
            }

            return read;
        }

        private static void Because(StickRead read, string why, bool affectsFeel = true)
        {
            read.Reasons.Add(new JsmUiOnlyReason(string.Empty, "The " + Name(read.Stick) + " " + why, affectsFeel));
        }

        private static void Value(StickRead read, string setting, bool exact, string text, string why)
        {
            if (!Uses(read.Mode, setting)) return;
            if (exact)
            {
                read.Values[setting] = text;
            }
            else
            {
                Because(read, why);
            }
        }

        private static void ReadMouse(StickRead read, JObject payload)
        {
            JObject settings = read.Settings ?? new JObject();
            string curve = Text(settings, "OutputCurve", "Linear");
            if (curve != "Linear") Because(read, "has the output curve " + curve + ", which JoyShockMapper does not have (its STICK_POWER is the Stick Power setting)");
            if (DeltaEnabled(settings)) Because(read, "uses delta acceleration, which JoyShockMapper does not have");
            if (Bool(settings, "MultiplierCompensation", false)) Because(read, "uses multiplier compensation, which JoyShockMapper does not have");

            // The app's own: never in the text, so they never stop it describing the stick.
            int diagonal = Integer(settings, "DiagonalRange", 90);
            if (diagonal != 90)
            {
                read.Residue.Add(new JsmUiOnlyReason("Diagonal range", "the " + Name(read.Stick) + " limits diagonal movement (diagonal range " +
                    Show(diagonal) + " degrees), which JoyShockMapper does not do", true));
            }

            NoteSplitAxes(read, settings, MouseType);

            double inner = Number(settings, "DeadZone", 0.1);
            double edge = Number(settings, "MaxZone", 1.0);
            double degrees = Number(settings, "DegreesPerSecond", 360.0);
            double scale = Number(settings, "VerticalScale", 1.0);
            Value(read, Inner, Exact(inner, out string innerText) && inner >= 0.0 && inner <= 1.0, innerText,
                "has the dead zone " + Show(inner) + ", which is not a number JoyShockMapper can store exactly");
            Value(read, Outer, OuterFromEdge(edge, out string outerText), outerText,
                "has the max zone " + Show(edge) + ", which no JoyShockMapper STICK_DEADZONE_OUTER gives exactly");
            Value(read, Sens, SensText(degrees, scale, out string sensText), sensText,
                "has a speed (" + Show(degrees) + " degrees a second, vertical scale " + Show(scale) + ") that no JoyShockMapper STICK_SENS gives exactly");
            double power = Number(settings, "StickPower", 1.0);
            Value(read, Power, Exact(power, out string powerText), powerText, "has a stick power JoyShockMapper cannot store exactly");
            double accelRate = Number(settings, "StickAccelerationRate", StickActions.StickMouse.DefaultStickAccelerationRate);
            Value(read, AccelRate, Exact(accelRate, out string accelRateText) && accelRate >= 0.0, accelRateText,
                "has a stick acceleration rate JoyShockMapper cannot store exactly");
            double accelCap = Number(settings, "StickAccelerationCap", StickActions.StickMouse.DefaultStickAccelerationCap);
            Value(read, AccelCap, Exact(accelCap, out string accelCapText) && accelCap >= 1.0, accelCapText,
                "has a stick acceleration cap JoyShockMapper cannot store exactly");

            if (Text(settings, "Name", null) is string name && name.Length > 0 || Text(payload, "Name", null) is string actionName && actionName.Length > 0)
            {
                read.Residue.Add(new JsmUiOnlyReason("Name", "the " + Name(read.Stick) + "'s name is kept", false));
            }

            if (HasFunctions(payload["DictDirBindings"]))
            {
                read.Residue.Add(new JsmUiOnlyReason("Direction bindings", "the " + Name(read.Stick) +
                    " also presses its direction bindings, which JoyShockMapper does not do in AIM mode", true));
            }
        }

        private static void ReadPad(StickRead read, JObject payload)
        {
            JObject settings = read.Settings ?? new JObject();
            string padMode = Text(settings, "PadMode", "Standard");
            if (padMode != "Standard") Because(read, "is a directional pad in its " + padMode + " mode; JoyShockMapper's directions overlap as in the Standard mode");
            int diagonal = Integer(settings, "DiagonalRange", NoMouseDiagonalRange);
            if (diagonal != NoMouseDiagonalRange)
            {
                read.Residue.Add(new JsmUiOnlyReason("Diagonal range", "the " + Name(read.Stick) + " holds two directions over " + Show(diagonal) +
                    " degrees; JoyShockMapper holds them over 37 (diagonal range 37)", true));
            }

            NoteSplitAxes(read, settings, PadType);
            if (Integer(settings, "Rotation", 0) != 0) Because(read, "is rotated, which JoyShockMapper does not do");
            if (Bool(settings, "CounterMovementReleasePressEnabled", false)) Because(read, "uses counter movement presses, which JoyShockMapper does not have");
            // A ring zone is on whenever its binding has something bound.
            if (HasFunctions(payload["OuterRingBinding"]))
            {
                Because(read, "has an outer ring binding, which the text cannot describe yet");
            }

            if (HasFunctions(payload["InnerRingBinding"]))
            {
                Because(read, "has an inner ring binding, which the text cannot describe yet");
            }

            double inner = Number(settings, "DeadZone", 0.3);
            Value(read, Inner, Exact(inner, out string innerText) && inner >= 0.0 && inner <= 1.0, innerText,
                "has the dead zone " + Show(inner) + ", which is not a number JoyShockMapper can store exactly");
            if (Text(payload, "Name", null) is string name && name.Length > 0)
            {
                read.Residue.Add(new JsmUiOnlyReason("Name", "the " + Name(read.Stick) + "'s name is kept", false));
            }
        }

        // MOUSE_RING: a Mouse Ring. JoyShockMapper floors MOUSE_RING_RADIUS and takes it only up to
        // SCREEN_RESOLUTION_Y (main.cpp 2407-2409), so the text can say a whole radius up to the height.
        private static void ReadRing(StickRead read, JObject payload)
        {
            JObject settings = read.Settings ?? new JObject();
            double inner = Number(settings, "DeadZone", 0.1);
            double width = Number(settings, "ScreenResolutionX", StickActions.StickMouseRing.DefaultScreenResolutionX);
            double height = Number(settings, "ScreenResolutionY", StickActions.StickMouseRing.DefaultScreenResolutionY);
            double radius = RingRadiusOf(settings);
            Value(read, Inner, Exact(inner, out string innerText) && inner >= 0.0 && inner <= 1.0, innerText,
                "has the dead zone " + Show(inner) + ", which is not a number JoyShockMapper can store exactly");
            Value(read, ResolutionX, Exact(width, out string widthText) && width > 0.0, widthText,
                "is worked out on a screen " + Show(width) + " pixels wide, which is not a number JoyShockMapper can store exactly");
            Value(read, ResolutionY, Exact(height, out string heightText) && height > 0.0, heightText,
                "is worked out on a screen " + Show(height) + " pixels high, which is not a number JoyShockMapper can store exactly");
            Value(read, RingRadius, Exact(radius, out string radiusText) && radius == Math.Floor(radius) && radius <= height, radiusText,
                radius > height
                    ? "has a ring radius of " + Show(radius) + " pixels, larger than the screen height; JoyShockMapper's MOUSE_RING_RADIUS is at most SCREEN_RESOLUTION_Y"
                    : "has a ring radius of " + Show(radius) + " pixels; JoyShockMapper's MOUSE_RING_RADIUS is a whole number of pixels");

            if (Text(settings, "Name", null) is string name && name.Length > 0 || Text(payload, "Name", null) is string actionName && actionName.Length > 0)
            {
                read.Residue.Add(new JsmUiOnlyReason("Name", "the " + Name(read.Stick) + "'s name is kept", false));
            }
        }

        // Hybrid Aim in JoyShockMapper's mouse counts (Units "Counts"; profiles saved before the setting are Degrees).
        internal static bool HybridCounts(JObject settings) => settings?["Units"]?.ToString() == "Counts" || settings?["Units"]?.ToString() == "1";

        // HYBRID_AIM: Hybrid Aim measured in mouse counts, with no output curve. STICK_SENS is DegreesPerSecond and
        // VerticalScale, MOUSELIKE_FACTOR is MouselikeFactor and MouselikeVerticalScale (VerticalScale when unset).
        private static void ReadHybrid(StickRead read, JObject payload)
        {
            JObject settings = read.Settings ?? new JObject();
            if (!HybridCounts(settings))
            {
                Because(read, "measures its speeds in calibrated degrees; JoyShockMapper's HYBRID_AIM works in mouse counts (Speed Units: Mouse counts)");
            }

            string curve = Text(settings, "OutputCurve", "Linear");
            if (curve != "Linear") Because(read, "has the output curve " + curve + ", which JoyShockMapper does not have (its STICK_POWER is the Stick Power setting)");

            double inner = Number(settings, "DeadZone", 0.1);
            double edge = Number(settings, "MaxZone", 0.9);
            Value(read, Inner, Exact(inner, out string innerText) && inner >= 0.0 && inner <= 1.0, innerText,
                "has the dead zone " + Show(inner) + ", which is not a number JoyShockMapper can store exactly");
            Value(read, Outer, OuterFromEdge(edge, out string outerText), outerText,
                "has the max zone " + Show(edge) + ", which no JoyShockMapper STICK_DEADZONE_OUTER gives exactly");

            double speed = Number(settings, "DegreesPerSecond", 360.0);
            double scale = Number(settings, "VerticalScale", 1.0);
            Value(read, Sens, SensText(speed, scale, out string sensText), sensText,
                "has a turn speed (" + Show(speed) + ", vertical scale " + Show(scale) + ") that no JoyShockMapper STICK_SENS gives exactly");
            double mouselike = Number(settings, "MouselikeFactor", StickActions.StickHybridAim.DefaultMouselikeFactor);
            double mouselikeScale = settings["MouselikeVerticalScale"] != null && settings["MouselikeVerticalScale"].Type != JTokenType.Null
                ? Number(settings, "MouselikeVerticalScale", scale) : scale;
            Value(read, Mouselike, SensText(mouselike, mouselikeScale, out string mouselikeText), mouselikeText,
                "has a mouselike factor (" + Show(mouselike) + ", vertical scale " + Show(mouselikeScale) + ") that no JoyShockMapper MOUSELIKE_FACTOR gives exactly");
            double power = Number(settings, "StickPower", 1.0);
            Value(read, Power, Exact(power, out string powerText), powerText, "has a stick power JoyShockMapper cannot store exactly");
            Value(read, ReturnActive, true, Bool(settings, "ReturnDeadzoneEnabled", true) ? "ON" : "OFF", null);
            Value(read, EdgePush, true, Bool(settings, "EdgePushEnabled", true) ? "ON" : "OFF", null);
            double angle = Number(settings, "ReturnDeadzoneAngle", 45.0);
            Value(read, ReturnAngle, Exact(angle, out string angleText) && angle <= 90.0, angleText,
                "has a return dead zone angle of " + Show(angle) + " degrees; JoyShockMapper's RETURN_DEADZONE_ANGLE is at most 90");
            double cutoff = Number(settings, "ReturnDeadzoneCutoffAngle", 90.0);
            Value(read, ReturnCutoff, Exact(cutoff, out string cutoffText), cutoffText, "has a return dead zone cutoff angle JoyShockMapper cannot store exactly");

            if (Text(settings, "Name", null) is string name && name.Length > 0 || Text(payload, "Name", null) is string actionName && actionName.Length > 0)
            {
                read.Residue.Add(new JsmUiOnlyReason("Name", "the " + Name(read.Stick) + "'s name is kept", false));
            }
        }

        // Whether a stick direction is a binding in this mode besides NO_MOUSE: SCROLL_WHEEL pulses its left and right ones.
        internal static bool ScrollDirection(string mode, string direction) => mode == ScrollWheel && (direction == "Left" || direction == "Right");

        // A Circular in JoyShockMapper's SCROLL_WHEEL pulses (OutputMode "JsmPulses"; the default is the app's ticks).
        internal static bool CircularPulses(JObject settings) => settings?["OutputMode"]?.ToString() == "JsmPulses" || settings?["OutputMode"]?.ToString() == "1";

        // SCROLL_WHEEL: a Circular in pulse mode. Its counter-clockwise and clockwise bindings are the LLEFT/LRIGHT
        // (RLEFT/RRIGHT) lines, read by the button projection.
        private static void ReadCircular(StickRead read, JObject payload)
        {
            JObject settings = read.Settings ?? new JObject();
            if (!CircularPulses(settings))
            {
                Because(read, "turns in the app's ticks (Output: Ticks); JoyShockMapper's SCROLL_WHEEL pulses its bindings (Output: Pulses)");
            }

            double inner = Number(settings, "DeadZone", StickActions.StickCircular.DEFAULT_DEADZONE);
            Value(read, Inner, Exact(inner, out string innerText) && inner >= 0.0 && inner <= 1.0, innerText,
                "has the dead zone " + Show(inner) + ", which is not a number JoyShockMapper can store exactly");
            double degrees = Number(settings, "DegreesPerPulse", StickActions.StickCircular.DefaultDegreesPerPulse);
            Value(read, ScrollSens, Exact(degrees, out string degreesText), degreesText,
                "pulses every " + Show(degrees) + " degrees, which is not a number JoyShockMapper can store exactly");

            string haptics = settings["HapticsIntensity"]?.ToString();
            if (!string.IsNullOrEmpty(haptics) && haptics != "Off" && haptics != "0")
            {
                read.Residue.Add(new JsmUiOnlyReason("Rumble haptics", "the " + Name(read.Stick) + " rumbles the controller on each pulse (" + haptics +
                    "), which JoyShockMapper does not do", false));
            }

            if (Text(payload, "Name", null) is string name && name.Length > 0)
            {
                read.Residue.Add(new JsmUiOnlyReason("Name", "the " + Name(read.Stick) + "'s name is kept", false));
            }
        }

        // MOUSE_AREA: a Mouse Area, whose only setting is MOUSE_RING_RADIUS (a whole number of pixels; Read
        // checks it against SCREEN_RESOLUTION_Y, which JoyShockMapper holds it to).
        private static void ReadArea(StickRead read, JObject payload)
        {
            JObject settings = read.Settings ?? new JObject();
            double radius = Number(settings, "RadiusPixels", StickActions.StickMouseArea.DefaultRadiusPixels);
            Value(read, RingRadius, Exact(radius, out string radiusText) && radius == Math.Floor(radius), radiusText,
                "has an area radius of " + Show(radius) + " pixels; JoyShockMapper's MOUSE_RING_RADIUS is a whole number of pixels");
            if (Text(settings, "Name", null) is string name && name.Length > 0 || Text(payload, "Name", null) is string actionName && actionName.Length > 0)
            {
                read.Residue.Add(new JsmUiOnlyReason("Name", "the " + Name(read.Stick) + "'s name is kept", false));
            }
        }

        // The ring radius in pixels; a profile saved before the radius was in pixels holds "RingRadius", a
        // fraction of the screen, which the app loads as that fraction of 1080 pixels.
        internal static double RingRadiusOf(JObject settings)
        {
            if (settings?["RadiusPixels"] == null && settings?["RingRadius"] != null)
            {
                double fraction = Number(settings, "RingRadius", 0.0);
                return Math.Floor(Math.Clamp(fraction, 0.0, 1.0) * StickActions.StickMouseRing.LegacyScreenHeight);
            }

            return Number(settings, "RadiusPixels", StickActions.StickMouseRing.DefaultRadiusPixels);
        }

        // ---- Split Axes ---------------------------------------------------------------------------------
        //
        // Split Axes is the app's own: the dead zone becomes an oval of DeadZoneX by DeadZoneY. The text never
        // changes it or the two sizes. STICK_DEADZONE_INNER stays the action's DeadZone, which the stick uses
        // only while Split Axes is off (or the two sizes are both the DeadZone): otherwise the line is dormant,
        // kept for when Split Axes is turned off, and the editor says so on the line.

        // The DeadZone default of each action type, which is also what DeadZoneX and DeadZoneY start at.
        private static double DeadZoneDefault(string type) => type == PadType ? 0.3 : 0.1;

        // True when the action's DeadZone has no effect because of Split Axes.
        internal static bool DeadZoneDormant(JObject settings, string type)
        {
            if ((type != MouseType && type != PadType) || settings == null || !Bool(settings, "SeparateAxisDeadZones", false)) return false;
            double fallback = DeadZoneDefault(type);
            double deadZone = Number(settings, "DeadZone", fallback);
            return Number(settings, "DeadZoneX", fallback) != deadZone || Number(settings, "DeadZoneY", fallback) != deadZone;
        }

        private static void NoteSplitAxes(StickRead read, JObject settings, string type)
        {
            if (!DeadZoneDormant(settings, type)) return;
            read.Residue.Add(new JsmUiOnlyReason("Split Axes", "the " + Name(read.Stick) + " uses separate horizontal and vertical dead zones (" +
                Show(Number(settings, "DeadZoneX", DeadZoneDefault(type))) + " and " + Show(Number(settings, "DeadZoneY", DeadZoneDefault(type))) +
                "), which JoyShockMapper does not have; its " + Inner + " line is kept for when Split Axes is off", true));
        }

        // The editor's note on a dead zone line that is not active because of Split Axes.
        internal static string DormantMessage(IReadOnlyCollection<JsmStick> sticks)
        {
            string who = sticks.Count > 1 ? "both sticks use" : "the " + Name(sticks.First()) + " uses";
            return "Not active right now: " + who + " separate horizontal and vertical dead zones (Split Axes is on), which takes priority. " +
                "The value is kept and applies again when Split Axes is turned off.";
        }

        // The Apply summary's note when the text changed a dormant dead zone.
        internal static string DormantSavedMessage(JsmStick stick) => Title(stick) + ": dead zone saved, but not active while Split Axes is on.";

        // LEFT_STICK and RIGHT_STICK: a Joystick sending the stick, after its dead zones, to that virtual stick
        // through JoyShockMapper's virtual stick output (JsmOutput). JoyShock::processStick, bb69784, lines 1172
        // to 1178, calls processGyroStick with the processed stick; the app's own shaping options (anti dead
        // zone, curve, square stick, max output, vertical scale, rotation, inversion) are applied before it and
        // have to be off for the text to describe the stick.
        private static void ReadTranslate(StickRead read, JObject payload, UniversalProfile model)
        {
            JObject settings = read.Settings ?? new JObject();
            string output = OutputStickOf(settings);
            string shape = Text(settings, "JsmShape", "Stick");
            read.Mode = output == "LS" || output == "RS" ? (Array.IndexOf(new[] { "Stick", "AngleToX", "AngleToY", "WindX" }, shape) >= 0 ? ShapeMode(output, shape) : null) : null;
            if (read.Mode == null)
            {
                read.Reasons.Add(new JsmUiOnlyReason(string.Empty, "The " + Name(read.Stick) + " is a Joystick that drives no virtual stick", true));
                return;
            }

            if (!Bool(settings, "JsmOutput", false))
            {
                Because(read, "writes the virtual stick directly (JoyShockMapper output is off), so its output is not shaped by " +
                    "VIRTUAL_STICK_CALIBRATION and the UNDEADZONE settings, and a gyro on the same stick is not added to it");
            }

            if (Number(settings, "AntiDeadZone", 0.0) != 0.0) Because(read, "has an anti dead zone; JoyShockMapper's is the virtual stick's UNDEADZONE_INNER");
            string curve = Text(settings, "OutputCurve", "Linear");
            if (curve != "Linear") Because(read, "has the output curve " + curve + "; JoyShockMapper's is the virtual stick's UNPOWER");
            if (Bool(settings, "SquareStickEnabled", false)) Because(read, "squares its output, which JoyShockMapper does not do");
            if (Bool(settings, "MaxOutputEnabled", false)) Because(read, "limits its output (max output), which JoyShockMapper does not do");
            if (Number(settings, "VerticalScale", 1.0) != 1.0) Because(read, "scales its vertical output, which JoyShockMapper does not do");
            if (Integer(settings, "Rotation", 0) != 0) Because(read, "is rotated, which JoyShockMapper does not do");
            if (Bool(settings, "InvertX", false) || Bool(settings, "InvertY", false))
            {
                Because(read, "is inverted; LEFT_STICK_AXIS and RIGHT_STICK_AXIS are not supported in the text yet");
            }

            string controller = JsmGyroProjection.TextVirtualController(model?.ProfileSettings);
            if (controller == "NONE") Because(read, "drives the virtual pad, and the profile's output is off; JoyShockMapper needs VIRTUAL_CONTROLLER for this mode", false);
            if (controller == null) Because(read, "drives a virtual controller type the text cannot name", false);

            double inner = Number(settings, "DeadZone", 0.3);
            double edge = Number(settings, "MaxZone", 1.0);
            Value(read, Inner, Exact(inner, out string innerText) && inner >= 0.0 && inner <= 1.0, innerText,
                "has the dead zone " + Show(inner) + ", which is not a number JoyShockMapper can store exactly");
            Value(read, Outer, OuterFromEdge(edge, out string outerText), outerText,
                "has the max zone " + Show(edge) + ", which no JoyShockMapper STICK_DEADZONE_OUTER gives exactly");

            if (Text(settings, "Name", null) is string name && name.Length > 0 || Text(payload, "Name", null) is string actionName && actionName.Length > 0)
            {
                read.Residue.Add(new JsmUiOnlyReason("Name", "the " + Name(read.Stick) + "'s name is kept", false));
            }
        }

        // The Joystick's output stick, in one spelling: the app stores LS, X360_LS or Stick1 (one value of StickActionCodes)
        // and the same for the right stick, or a number.
        internal static string OutputStickOf(JObject settings)
        {
            JToken token = settings?["OutputStick"];
            if (token == null || token.Type == JTokenType.Null) return "Empty";
            StickActionCodes code;
            if (token.Type == JTokenType.Integer) code = (StickActionCodes)token.Value<uint>();
            else if (!Enum.TryParse(token.ToString(), false, out code)) return token.ToString();
            return code == StickActionCodes.LS ? "LS" : code == StickActionCodes.RS ? "RS" : code.ToString();
        }

        private static void ReadFlick(StickRead read)
        {
            JObject settings = read.Settings ?? new JObject();
            string subMode = SubModeName(settings);
            read.Mode = subMode == "Standard" ? Flick : subMode == "FlickOnly" ? FlickOnly : subMode == "RotateOnly" ? RotateOnly : null;
            if (read.Mode == null)
            {
                read.Reasons.Add(new JsmUiOnlyReason(string.Empty, "The " + Name(read.Stick) + " is a flick stick in its " + subMode +
                    " mode, which JoyShockMapper does not have", true));
                return;
            }

            double dampening = Number(settings, "ReleaseDampeningSpeed", 2.5);
            if (dampening != 0.0) Because(read, "slows its turn while the stick returns to the centre (release dampening " + Show(dampening) + "), which JoyShockMapper does not do");
            double sweep = Number(settings, "SweepSensitivity", 1.0);
            if (sweep != 1.0) Because(read, "turns at " + Show(sweep) + " times the stick's own angle while sweeping, which JoyShockMapper does not do");
            if (Bool(settings, "MultiplierCompensation", false)) Because(read, "uses multiplier compensation, which JoyShockMapper does not have");

            double edge = Number(settings, "FlickThreshold", 0.7);
            double release = settings["ReleaseThreshold"] != null ? Number(settings, "ReleaseThreshold", edge) : edge;
            Value(read, Outer, OuterFromEdge(edge, out string outerText), outerText,
                "flicks from " + Show(edge) + ", which no JoyShockMapper STICK_DEADZONE_OUTER gives exactly");
            Value(read, Inner, InnerFromRelease(release, edge, out string innerText), innerText,
                "ends a flick below " + Show(release) + ", which no JoyShockMapper STICK_DEADZONE_INNER gives with this flick threshold");

            double time = Number(settings, "FlickTime", 0.1);
            Value(read, FlickTime, Exact(time, out string timeText) && time >= 0.0001, timeText,
                "has the flick time " + Show(time) + " s, which JoyShockMapper cannot store (its smallest is 0.0001)");
            double exponent = Number(settings, "FlickTimeExponent", 0.0);
            Value(read, Exponent, Exact(exponent, out string exponentText), exponentText, "has a flick time exponent JoyShockMapper cannot store exactly");
            string snap = SnapName(Text(settings, "SnapAngle", "Off"));
            Value(read, SnapMode, snap != null, snap, "snaps flicks in a way JoyShockMapper does not have");
            double strength = Number(settings, "SnapStrength", 1.0);
            Value(read, SnapStrength, Exact(strength, out string strengthText), strengthText, "has a snap strength JoyShockMapper cannot store exactly");
            double angle = Number(settings, "FrontAngleDeadzone", 7.0);
            Value(read, DeadzoneAngle, Exact(angle, out string angleText), angleText, "has a front dead zone angle JoyShockMapper cannot store exactly");
            double smooth = Number(settings, "RotateSmoothOverride", -1.0);
            Value(read, RotateSmooth, Exact(smooth, out string smoothText), smoothText, "has a rotation smoothing value JoyShockMapper cannot store exactly");
            string flickOutput = Text(settings, "OutputMode", "Mouse");
            string flickOutputName = flickOutput == "Mouse" ? "MOUSE" : flickOutput == "LeftStick" ? "LEFT_STICK" : flickOutput == "RightStick" ? "RIGHT_STICK" : null;
            Value(read, FlickOutput, flickOutputName != null, flickOutputName, "sends its turn to " + flickOutput + ", which JoyShockMapper does not have");

            if (Text(settings, "Name", null) is string name && name.Length > 0 || Text(read.Action?["payload"] as JObject, "Name", null) is string actionName && actionName.Length > 0)
            {
                read.Residue.Add(new JsmUiOnlyReason("Name", "the " + Name(read.Stick) + "'s name is kept", false));
            }
        }

        // ---- the projections ----------------------------------------------------------------------------

        // Every stick projection, in the order the generator writes them.
        internal static IEnumerable<JsmProjectionEntry> Entries()
        {
            foreach (JsmStick stick in Sticks)
            {
                JsmStick side = stick;
                yield return new JsmProjectionEntry(ModeCommand(side), Title(side) + " mode", Location(side, "the action type, SubMode"),
                    JsmProjectionSection.Sticks, new[] { new JsmEntryKey(ModeCommand(side)) },
                    (model, context) => ReadMode(Read(model), side), model => ModeRegion(model, side));
            }

            foreach (string name in new[] { Sens, Inner, Outer }.Concat(GlobalSettings.Where(setting => setting != Sens)))
            {
                string setting = name;
                if (setting == Inner || setting == Outer)
                {
                    yield return new JsmProjectionEntry(setting, setting, "both sticks: " + OwnedText(setting), JsmProjectionSection.Sticks,
                        new[] { new JsmEntryKey(setting) }, (model, context) => ReadSharedZone(Read(model), setting),
                        model => SettingRegion(model, setting, Sticks));
                    foreach (JsmStick stick in Sticks)
                    {
                        JsmStick side = stick;
                        yield return new JsmProjectionEntry(ZoneKey(side, setting), ZoneKey(side, setting), Location(side, OwnedText(setting)),
                            JsmProjectionSection.Sticks, new[] { new JsmEntryKey(ZoneKey(side, setting)) },
                            (model, context) => ReadStickZone(Read(model), side, setting),
                            model => SettingRegion(model, setting, new[] { side }));
                    }

                    continue;
                }

                yield return new JsmProjectionEntry(setting, setting, "every stick that uses it: " + OwnedText(setting), JsmProjectionSection.Sticks,
                    new[] { new JsmEntryKey(setting) }, (model, context) => ReadGlobal(Read(model), setting),
                    model => SettingRegion(model, setting, AllSticks));
            }
        }

        private static string Location(JsmStick stick, string what) => "set 0, layer 0: " + Input(stick) + " stick action (" + what + ")";

        private static string OwnedText(string setting)
        {
            switch (setting)
            {
                case Sens: return "Joystick Mouse and Hybrid Aim DegreesPerSecond, VerticalScale";
                case Power: return "Joystick Mouse and Hybrid Aim StickPower";
                case AccelRate: return "Joystick Mouse StickAccelerationRate";
                case AccelCap: return "Joystick Mouse StickAccelerationCap";
                case Mouselike: return "Hybrid Aim MouselikeFactor, MouselikeVerticalScale";
                case ReturnActive: return "Hybrid Aim ReturnDeadzoneEnabled";
                case EdgePush: return "Hybrid Aim EdgePushEnabled";
                case ReturnAngle: return "Hybrid Aim ReturnDeadzoneAngle";
                case ReturnCutoff: return "Hybrid Aim ReturnDeadzoneCutoffAngle";
                case ScrollSens: return "Circular DegreesPerPulse";
                case Inner: return "Joystick Mouse and Directional Pad DeadZone, Flick Stick ReleaseThreshold";
                case Outer: return "Joystick Mouse MaxZone, Flick Stick FlickThreshold and ReleaseThreshold";
                case FlickTime: return "Flick Stick FlickTime";
                case Exponent: return "Flick Stick FlickTimeExponent";
                case SnapMode: return "Flick Stick SnapAngle";
                case SnapStrength: return "Flick Stick SnapStrength";
                case DeadzoneAngle: return "Flick Stick FrontAngleDeadzone";
                case FlickOutput: return "Flick Stick OutputMode";
                case ResolutionX: return "Mouse Ring ScreenResolutionX";
                case ResolutionY: return "Mouse Ring ScreenResolutionY";
                case RingRadius: return "Mouse Ring RadiusPixels, Mouse Area RadiusPixels";
                default: return "Flick Stick RotateSmoothOverride";
            }
        }

        internal static JsmProjectionRead ReadMode(StickSnapshot snapshot, JsmStick stick)
        {
            StickRead read = snapshot[stick];
            if (read.Unbound) return new JsmProjectionRead(JsmReadKind.Default, null, null);
            if (!read.Readable) return new JsmProjectionRead(JsmReadKind.UiOnly, null, read.Reasons);
            return read.Mode == NoMouse
                ? new JsmProjectionRead(JsmReadKind.Default, null, null, read.Residue)
                : new JsmProjectionRead(JsmReadKind.Exact, new[] { new JsmSettingLine(ModeCommand(stick), read.Mode) }, null, read.Residue);
        }

        // A setting both sticks share: Default when no stick uses it, UI only when only sticks the text
        // cannot describe use it (so a line left from before stays as it is), otherwise the value.
        internal static JsmProjectionRead ReadGlobal(StickSnapshot snapshot, string setting)
        {
            StickRead user = snapshot.All.FirstOrDefault(read => read.Readable && read.User(setting));
            if (user == null)
            {
                return snapshot.All.Any(read => read.User(setting))
                    ? JsmProjectionRead.UiOnly("only sticks the text cannot describe use " + setting, true)
                    : new JsmProjectionRead(JsmReadKind.Default, null, null);
            }

            string value = user.Values[setting];
            // 1000000 is written 1e6 (the shortest spelling), so the default is compared as a number too.
            string defaultText = DefaultText(setting);
            bool isDefault = value == defaultText || double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) &&
                double.TryParse(defaultText, NumberStyles.Float, CultureInfo.InvariantCulture, out double defaultNumber) && number == defaultNumber;
            return isDefault
                ? new JsmProjectionRead(JsmReadKind.Default, null, null)
                : new JsmProjectionRead(JsmReadKind.Exact, new[] { new JsmSettingLine(setting, value) }, null);
        }

        // STICK_DEADZONE_INNER or _OUTER: only when both sticks use it, the text can say both, and they agree.
        internal static JsmProjectionRead ReadSharedZone(StickSnapshot snapshot, string zone)
        {
            List<StickRead> users = snapshot.Both.Where(read => read.User(zone)).ToList();
            if (users.Any(read => !read.Readable))
            {
                return JsmProjectionRead.UiOnly("a stick that uses " + zone + " is set up in a way the text cannot describe", true);
            }

            if (users.Count == 2 && users[0].Values[zone] == users[1].Values[zone] && users[0].Values[zone] != DefaultText(zone))
            {
                return new JsmProjectionRead(JsmReadKind.Exact, new[] { new JsmSettingLine(zone, users[0].Values[zone]) }, null);
            }

            return new JsmProjectionRead(JsmReadKind.Default, null, null);
        }

        // LEFT_ or RIGHT_STICK_DEADZONE_*: the stick's own value, unless the shared form says it.
        internal static JsmProjectionRead ReadStickZone(StickSnapshot snapshot, JsmStick stick, string zone)
        {
            StickRead read = snapshot[stick];
            if (!read.User(zone)) return new JsmProjectionRead(JsmReadKind.Default, null, null);
            if (!read.Readable) return new JsmProjectionRead(JsmReadKind.UiOnly, null, read.Reasons);

            StickRead other = snapshot[stick == JsmStick.Left ? JsmStick.Right : JsmStick.Left];
            bool shared = other.User(zone) && other.Readable && other.Values[zone] == read.Values[zone];
            string value = read.Values[zone];
            return shared || value == DefaultText(zone)
                ? new JsmProjectionRead(JsmReadKind.Default, null, null)
                : new JsmProjectionRead(JsmReadKind.Exact, new[] { new JsmSettingLine(ZoneKey(stick, zone), value) }, null);
        }

        // ---- the parts of the model each projection owns, for the self checks ----------------------------

        internal static JToken ModeRegion(UniversalProfile model, JsmStick stick)
        {
            StickRead read = ReadStick(model, stick);
            JObject settings = read.Settings ?? new JObject();
            return new JObject
            {
                ["Type"] = read.Unbound ? NoActionType : read.Type,
                ["SubMode"] = read.Type == FlickType ? SubModeName(settings) : null,
                ["OutputStick"] = read.Type == TranslateType ? OutputStickOf(settings) : null,
                ["JsmOutput"] = read.Type == TranslateType ? Bool(settings, "JsmOutput", false) : (JToken)null,
                ["Units"] = read.Type == HybridType ? (HybridCounts(settings) ? "Counts" : "Degrees") : null,
                ["OutputMode"] = read.Type == CircularType ? (CircularPulses(settings) ? "JsmPulses" : "Ticks") : null,
            };
        }

        internal static JToken SettingRegion(UniversalProfile model, string setting, IEnumerable<JsmStick> sticks)
        {
            JObject region = new JObject();
            foreach (JsmStick stick in sticks)
            {
                StickRead read = ReadStick(model, stick);
                JObject settings = read.Settings ?? new JObject();
                JObject values = new JObject { ["Type"] = read.Unbound ? NoActionType : read.Type };
                foreach ((string key, double fallback) in OwnedKeys(read.Type, setting, settings))
                {
                    values[key] = key == "SnapAngle" ? Text(settings, key, "Off") : key == "OutputMode" ? Text(settings, key, "Mouse")
                        : TryNumber(settings, key, fallback, out double value) ? (JToken)value : settings[key]?.DeepClone();
                }

                region[Prefix(stick)] = values;
            }

            return region;
        }

        // The settings keys of an action type that a setting writes, with the value the loader uses when
        // the key is missing.
        private static IEnumerable<(string Key, double Fallback)> OwnedKeys(string type, string setting, JObject settings)
        {
            double edge = TryNumber(settings, "FlickThreshold", 0.7, out double threshold) ? threshold : 0.7;
            switch (type)
            {
                case HybridType:
                    switch (setting)
                    {
                        case Sens: return new[] { ("DegreesPerSecond", 360.0), ("VerticalScale", 1.0) };
                        case Inner: return new[] { ("DeadZone", 0.1) };
                        case Outer: return new[] { ("MaxZone", 0.9) };
                        case Power: return new[] { ("StickPower", 1.0) };
                        case Mouselike: return new[] { ("MouselikeFactor", StickActions.StickHybridAim.DefaultMouselikeFactor), ("MouselikeVerticalScale", -1.0) };
                        case ReturnActive: return new[] { ("ReturnDeadzoneEnabled", double.NaN) };
                        case EdgePush: return new[] { ("EdgePushEnabled", double.NaN) };
                        case ReturnAngle: return new[] { ("ReturnDeadzoneAngle", 45.0) };
                        case ReturnCutoff: return new[] { ("ReturnDeadzoneCutoffAngle", 90.0) };
                    }

                    break;
                case MouseType:
                    if (setting == Power) return new[] { ("StickPower", 1.0) };
                    if (setting == AccelRate) return new[] { ("StickAccelerationRate", StickActions.StickMouse.DefaultStickAccelerationRate) };
                    if (setting == AccelCap) return new[] { ("StickAccelerationCap", StickActions.StickMouse.DefaultStickAccelerationCap) };
                    if (setting == Sens) return new[] { ("DegreesPerSecond", 360.0), ("VerticalScale", 1.0) };
                    if (setting == Inner) return new[] { ("DeadZone", 0.1) };
                    if (setting == Outer) return new[] { ("MaxZone", 1.0) };
                    break;
                case PadType:
                    if (setting == Inner) return new[] { ("DeadZone", 0.3) };
                    break;
                case TranslateType:
                    if (setting == Inner) return new[] { ("DeadZone", 0.3) };
                    if (setting == Outer) return new[] { ("MaxZone", 1.0) };
                    if (setting == Power) return new[] { ("StickPower", 1.0) };
                    break;
                case RingType:
                    if (setting == Inner) return new[] { ("DeadZone", 0.1) };
                    if (setting == ResolutionX) return new[] { ("ScreenResolutionX", StickActions.StickMouseRing.DefaultScreenResolutionX) };
                    if (setting == ResolutionY) return new[] { ("ScreenResolutionY", StickActions.StickMouseRing.DefaultScreenResolutionY) };
                    if (setting == RingRadius) return new[] { ("RadiusPixels", StickActions.StickMouseRing.DefaultRadiusPixels), ("RingRadius", -1.0) };
                    break;
                case AreaType:
                    if (setting == RingRadius) return new[] { ("RadiusPixels", StickActions.StickMouseArea.DefaultRadiusPixels) };
                    break;
                case CircularType:
                    if (setting == Inner) return new[] { ("DeadZone", StickActions.StickCircular.DEFAULT_DEADZONE) };
                    if (setting == ScrollSens) return new[] { ("DegreesPerPulse", StickActions.StickCircular.DefaultDegreesPerPulse) };
                    break;
                case FlickType:
                    switch (setting)
                    {
                        case Inner: return new[] { ("ReleaseThreshold", edge) };
                        case Outer: return new[] { ("FlickThreshold", 0.7), ("ReleaseThreshold", edge) };
                        case FlickTime: return new[] { ("FlickTime", 0.1) };
                        case Exponent: return new[] { ("FlickTimeExponent", 0.0) };
                        case SnapStrength: return new[] { ("SnapStrength", 1.0) };
                        case DeadzoneAngle: return new[] { ("FrontAngleDeadzone", 7.0) };
                        case RotateSmooth: return new[] { ("RotateSmoothOverride", -1.0) };
                        case SnapMode: return new[] { ("SnapAngle", double.NaN) };
                        case FlickOutput: return new[] { ("OutputMode", double.NaN) };
                    }

                    break;
            }

            return Array.Empty<(string, double)>();
        }

        // ---- text to model --------------------------------------------------------------------------------

        // Merges the stick lines into the model. Runs before the button merge, so
        // the direction lines of a stick in NO_MOUSE land in the directional pad it sets up.
        public static void Merge(UniversalProfile model, JsmScriptState state, JsmMergeReport report, List<JsmDiagnostic> diagnostics)
        {
            // The sticks share STICK_SENS and the flick settings, so what the text does to one stick can make
            // the other one describable (its value no longer differs) and the next Apply would change it. The
            // merge therefore runs again on its own result until it changes nothing, as one Apply should.
            Merging merging = new Merging(model, state, report, diagnostics);
            for (int pass = 0; pass < 4; pass++)
            {
                StickSnapshot before = Read(model);
                string was = StickJson(model);
                foreach (JsmStick stick in Sticks)
                {
                    merging.MergeStick(before[stick]);
                }

                foreach (JsmStick stick in VirtualSticks)
                {
                    merging.MergeVirtualStick(before[stick]);
                }

                if (StickJson(model) == was) break;
            }

            merging.ReportInertLines();
            merging.ReportDormantLines();
        }

        // Whether the stick is one of the modes the text can say (AIM, FLICK, ...): only then are its direction lines kept aside.
        internal static bool IsDescribable(UniversalProfile model, UniversalInputId input)
        {
            foreach (JsmStick stick in Sticks)
            {
                if (Input(stick) == input) return ReadStick(model, stick).Readable;
            }

            return false;
        }

        // Whether a mode shift of the model puts the stick in a mode that reads its directions (NO_MOUSE, INNER_RING, OUTER_RING).
        internal static bool ShiftsIntoPad(UniversalProfile model, UniversalInputId input)
        {
            string command = input == UniversalInputId.LeftStick ? "LEFT_STICK_MODE" : "RIGHT_STICK_MODE";
            if (!(model.ProfileSettings?["ModeShifts"] is JArray shifts)) return false;
            return shifts.SelectMany(shift => shift["Lines"] as JArray ?? new JArray())
                .Any(line => (string)line["Command"] == command && Supported(((string)line["Value"] ?? string.Empty).Trim()) == NoMouse);
        }

        private static string StickJson(UniversalProfile model)
        {
            Layer layer = Layer.Open(model, create: false);
            return layer == null ? string.Empty : string.Join("|", AllSticks.Select(stick =>
                layer.StickAction(Input(stick))?.ToString(Newtonsoft.Json.Formatting.None) ?? "none"));
        }

        // Whether the text has a line for the stick's NO_MOUSE directions (LUP, LDOWN, ...).
        internal static bool HasDirectionLines(JsmScriptState state, JsmStick stick)
        {
            JsmButton[] directions = stick == JsmStick.Left
                ? new[] { JsmButton.LUP, JsmButton.LDOWN, JsmButton.LLEFT, JsmButton.LRIGHT }
                : new[] { JsmButton.RUP, JsmButton.RDOWN, JsmButton.RLEFT, JsmButton.RRIGHT };
            return directions.Select(state.ButtonOrNull).Any(bindings => bindings != null &&
                (bindings.Base != null || bindings.Chords.Count > 0 || bindings.Simultaneous.Count > 0 || bindings.Diagonals.Count > 0));
        }

        // The modes the app can run, by the name JoyShockMapper stores: OUTER_RING and INNER_RING are NO_MOUSE that also
        // set the ring mode (the interpreter writes LEFT_RING_MODE and RIGHT_RING_MODE, JsmDeviceSettingsProjection). Null for the others.
        internal static string Supported(string mode)
        {
            switch (mode)
            {
                case NoMouse:
                case "OUTER_RING":
                case "INNER_RING": return NoMouse;
                case Aim:
                case Flick:
                case FlickOnly:
                case RotateOnly:
                case VirtualLeft:
                case VirtualRight:
                case "LEFT_ANGLE_TO_X":
                case "LEFT_ANGLE_TO_Y":
                case "RIGHT_ANGLE_TO_X":
                case "RIGHT_ANGLE_TO_Y":
                case "LEFT_WIND_X":
                case "RIGHT_WIND_X":
                case ScrollWheel:
                case HybridAim:
                case MouseArea:
                case MouseRing: return mode;
                default: return null;
            }
        }

        private sealed class Merging
        {
            private readonly UniversalProfile model;
            private readonly JsmScriptState state;
            private readonly JsmMergeReport report;
            private readonly List<JsmDiagnostic> diagnostics;
            private readonly HashSet<int> warnedLines = new HashSet<int>();

            // Script lines that set a stick's dead zone, per stick variable: whether that stick took no notice
            // (the last pass decides), and what the line would then say.
            private readonly Dictionary<(int Line, string Key), (bool Inert, JsmOrigin Origin, string Message)> zoneLines =
                new Dictionary<(int, string), (bool, JsmOrigin, string)>();

            // The merge runs until nothing changes (Merge), so an entry, a note or a line count is kept once.
            private readonly HashSet<string> reported = new HashSet<string>(StringComparer.Ordinal);
            private readonly HashSet<string> noted = new HashSet<string>(StringComparer.Ordinal);

            // The sticks whose DeadZone the text changed, and those that took an inner dead zone line.
            private readonly HashSet<JsmStick> innerWritten = new HashSet<JsmStick>();
            private readonly HashSet<JsmStick> innerTaken = new HashSet<JsmStick>();

            public Merging(UniversalProfile model, JsmScriptState state, JsmMergeReport report, List<JsmDiagnostic> diagnostics)
            {
                this.model = model;
                this.state = state;
                this.report = report;
                this.diagnostics = diagnostics;
            }

            private void Report(JsmMergeEntry entry)
            {
                if (reported.Add(entry + "@" + entry.Line.ToString(CultureInfo.InvariantCulture))) report.Add(entry);
            }

            private void Diagnose(JsmDiagnostic diagnostic)
            {
                if (noted.Add(diagnostic.Code + "@" + diagnostic.Line.ToString(CultureInfo.InvariantCulture) + ":" + diagnostic.Message)) diagnostics.Add(diagnostic);
            }

            public void MergeStick(StickRead before)
            {
                JsmStick stick = before.Stick;
                string modeKey = ModeCommand(stick);
                string input = Input(stick).ToString();
                bool hasModeLine = state.Settings.TryGetExplicit(modeKey, JsmButton.NONE, out _);
                string textMode = state.Settings.Get(modeKey)?.Name ?? NoMouse;
                int modeLine = LineOf(modeKey);
                string mode = Supported(textMode);
                if (mode == null)
                {
                    string why = "This stick mode is not supported in the app yet, so this line has no effect.";
                    Report(new JsmMergeEntry(JsmMergeEntryKind.NotMerged, modeKey, input, textMode + ": " + why, 0, modeLine));
                    Pending(modeKey, modeKey + ": " + why);
                    NoteZoneLines(stick, inert: true, modeKey + " is " + textMode);
                    return;
                }

                string type = TypeOf(mode);
                Layer layer = Layer.Open(model, create: true);
                JObject action = before.Action;
                bool fresh = false;
                if (before.Unbound)
                {
                    if (!hasModeLine && !(mode == NoMouse && HasDirectionLines(state, stick)))
                    {
                        // JoyShockMapper's NO_MOUSE with nothing bound does nothing: nothing to set up.
                        NoteZoneLines(stick, inert: false, null);
                        return;
                    }

                    action = layer.SetStickAction(Input(stick), action, BaselinePayload(mode));
                    fresh = true;
                    Report(new JsmMergeEntry(JsmMergeEntryKind.Created, Title(stick), input,
                        "a " + TypeTitle(type, mode) + " set up as JoyShockMapper's " + mode, 0, modeLine));
                }
                else if (before.Type == CircularType && type == CircularType && !CircularPulses(before.Settings) && !hasModeLine)
                {
                    // A Circular in the app's ticks, and the text does not state its mode: left as it is.
                    NoteZoneLines(stick, inert: true, "the " + Name(stick) + " is a Circular in the app's ticks");
                    return;
                }
                else if (before.Type == HybridType && type == HybridType && !HybridCounts(before.Settings) && !hasModeLine)
                {
                    // A Hybrid Aim in calibrated degrees, and the text does not state its mode: its numbers are not
                    // JoyShockMapper's, so the text's lines are not written into it.
                    NoteZoneLines(stick, inert: true, "the " + Name(stick) + " is a Hybrid Aim in calibrated degrees");
                    return;
                }
                else if (before.Type != type || (type == HybridType && !HybridCounts(before.Settings)) || (type == CircularType && !CircularPulses(before.Settings)))
                {
                    if (!hasModeLine && !before.Readable)
                    {
                        // UI only and the text does not state the mode: never touched.
                        NoteZoneLines(stick, inert: true, "the " + Name(stick) + " holds a " + before.Type);
                        return;
                    }

                    string from = before.Type == HybridType && !HybridCounts(before.Settings) ? "Hybrid Aim (calibrated degrees)"
                        : before.Type == CircularType && !CircularPulses(before.Settings) ? "Circular (ticks)" : TypeTitle(before.Type, before.Mode);
                    List<string> lost = LostContent(before);
                    if (lost.Count > 0)
                    {
                        Report(new JsmMergeEntry(JsmMergeEntryKind.ReplacedUiOnly, Title(stick), input,
                            "The " + Name(stick) + " is set up as " + from + " with settings JoyShockMapper cannot describe (" + string.Join(", ", lost) +
                            "). Changing it to " + TypeTitle(type, mode) + " replaces those settings.", 0, modeLine));
                    }

                    action = layer.SetStickAction(Input(stick), action, BaselinePayload(mode));
                    fresh = true;
                    if (hasModeLine)
                    {
                        Report(new JsmMergeEntry(JsmMergeEntryKind.Changed, modeKey, input,
                            Title(stick) + " changed from " + from + " to " + TypeTitle(type, mode), 0, modeLine));
                    }
                    else
                    {
                        Report(new JsmMergeEntry(JsmMergeEntryKind.Reset, modeKey, input,
                            "its line is gone: back to JoyShockMapper's default (NO_MOUSE); " + Title(stick) + " changed from " + from + " to " + TypeTitle(type, mode)));
                    }
                }

                JObject payload = Layer.Payload(action);
                bool hadSettings = payload["Settings"] is JObject;
                JObject settings = Settings(payload);
                if (!fresh)
                {
                    if (type == FlickType && SubModeName(settings) != SubModeOf(mode))
                    {
                        string from = TypeTitle(type, before.Mode);
                        settings["SubMode"] = SubModeNumber(mode);
                        Report(new JsmMergeEntry(JsmMergeEntryKind.Changed, modeKey, input,
                            Title(stick) + " changed from " + from + " to " + TypeTitle(type, mode), 0, modeLine));
                    }

                    if (type == TranslateType)
                    {
                        // The other virtual stick: the Joystick is kept and sends to it. A stick whose mode the text
                        // states uses JoyShockMapper's virtual stick output (as the circular dead zone rule does).
                        string outputStick = VirtualOutput(mode);
                        string shapeName = ShapeName(mode);
                        if (Text(settings, "JsmShape", "Stick") != shapeName)
                        {
                            if (shapeName == "Stick") settings.Remove("JsmShape"); else settings["JsmShape"] = shapeName;
                        }
                        if (OutputStickOf(settings) != outputStick)
                        {
                            settings["OutputStick"] = outputStick;
                            Report(new JsmMergeEntry(JsmMergeEntryKind.Changed, modeKey, input,
                                Title(stick) + " now drives the virtual " + (outputStick == "LS" ? "left" : "right") + " stick", 0, modeLine));
                        }

                        if (hasModeLine && !Bool(settings, "JsmOutput", false))
                        {
                            settings["JsmOutput"] = true;
                            Report(new JsmMergeEntry(JsmMergeEntryKind.Changed, modeKey, input,
                                Title(stick) + ": the Joystick now uses JoyShockMapper's virtual stick output", 0, modeLine));
                        }
                    }
                }

                // Settings without a line go back to JoyShockMapper's default only on a stick the text could
                // describe; a stick it could not keeps them.
                bool resets = !fresh && before.Readable;
                // The outer dead zone first: a flick stick's release threshold is worked out from the flick threshold.
                foreach (string setting in GlobalSettings.Concat(new[] { Outer, Inner }).Where(setting => Uses(mode, setting)))
                {
                    bool hasLine = HasLine(stick, setting);
                    if (ZoneSettings.Contains(setting) && hasLine)
                    {
                        NoteZoneLine(stick, setting, inert: false);
                        if (setting == Inner) innerTaken.Add(stick);
                    }

                    if (!fresh && !hasLine && !resets) continue;
                    string written = Write(settings, type, setting, stick);
                    if (written != null && setting == Inner) innerWritten.Add(stick);
                    if (written == null || fresh) continue;
                    string subject = ZoneSettings.Contains(setting) ? ZoneKey(stick, setting) : setting;
                    Report(hasLine
                        ? new JsmMergeEntry(JsmMergeEntryKind.Changed, subject, input, "now " + written, 0, LineOf(subject))
                        : new JsmMergeEntry(JsmMergeEntryKind.Reset, subject, input, "its line is gone: back to JoyShockMapper's default (" + DefaultText(setting) + ")"));
                }

                // A stick the text could not describe that its lines have just made describable (a shared setting
                // no longer differs from the other stick's): its settings without lines take the text's values now, as
                // the next Apply would, so one Apply does what two would.
                if (!fresh && !resets && ReadStick(model, stick).Readable)
                {
                    // Every setting again, the ones with lines too: a flick stick's release threshold follows a
                    // flick threshold that may have just changed.
                    foreach (string setting in GlobalSettings.Concat(new[] { Outer, Inner }).Where(setting => Uses(mode, setting)))
                    {
                        string written = Write(settings, type, setting, stick);
                        if (written != null && setting == Inner) innerWritten.Add(stick);
                        if (written == null || HasLine(stick, setting)) continue;
                        string subject = ZoneSettings.Contains(setting) ? ZoneKey(stick, setting) : setting;
                        Report(new JsmMergeEntry(JsmMergeEntryKind.Changed, subject, input, "now " + written + ", JoyShockMapper's default (the text has no line)"));
                    }
                }

                foreach (string setting in ZoneSettings.Where(setting => !Uses(mode, setting)))
                {
                    if (HasLine(stick, setting)) NoteZoneLine(stick, setting, inert: false);
                }

                if (!hadSettings && settings.Count == 0)
                {
                    // Nothing was written: the action stays exactly as it was stored.
                    payload.Remove("Settings");
                }

                if (!fresh && !before.Readable && hasModeLine)
                {
                    StickRead after = ReadStick(model, stick);
                    if (!after.Readable)
                    {
                        Report(new JsmMergeEntry(JsmMergeEntryKind.KeptUiOnly, modeKey, input,
                            "UI only content kept next to the line: " + string.Join("; ", after.Reasons.Select(reason => reason.ToString())), 0, modeLine));
                    }
                }
            }

            // The motion stick and the touch stick in a mouse mode: a stick action of the mode's type, with JoyShockMapper's
            // shared settings (STICK_SENS, the flick settings and so on) and none of the zones, which the stick has had already
            // (MOTION_DEADZONE_INNER and TOUCH_DEADZONE_INNER). In any other mode there is no action.
            public void MergeVirtualStick(StickRead before)
            {
                JsmStick stick = before.Stick;
                string modeKey = ModeCommand(stick);
                string input = Input(stick).ToString();
                string textMode = state.Settings.Get(modeKey)?.Name ?? NoMouse;
                int modeLine = LineOf(modeKey);
                Layer layer = Layer.Open(model, create: true);
                if (!VirtualMouseModes.Contains(textMode))
                {
                    if (before.Action != null && layer.RemoveStickAction(Input(stick)))
                    {
                        Report(new JsmMergeEntry(JsmMergeEntryKind.Reset, modeKey, input, "no mouse mode: the " + Name(stick) + "'s action is gone"));
                    }

                    return;
                }

                string type = TypeOf(textMode);
                JObject action = before.Action;
                bool fresh = false;
                if (action == null || before.Type != type)
                {
                    action = layer.SetStickAction(Input(stick), action, VirtualBaselinePayload(textMode));
                    fresh = true;
                    Report(new JsmMergeEntry(JsmMergeEntryKind.Created, Title(stick), input,
                        "a " + TypeTitle(type, textMode) + " set up as JoyShockMapper's " + textMode, 0, modeLine));
                }

                JObject payload = Layer.Payload(action);
                JObject settings = Settings(payload);
                if (!fresh && type == FlickType && SubModeName(settings) != SubModeOf(textMode)) settings["SubMode"] = SubModeNumber(textMode);
                foreach (string setting in GlobalSettings.Where(setting => Uses(textMode, setting)))
                {
                    string written = Write(settings, type, setting, JsmStick.Left);
                    if (written == null || fresh) continue;
                    bool hasLine = state.Settings.TryGetExplicit(setting, JsmButton.NONE, out _);
                    Report(hasLine
                        ? new JsmMergeEntry(JsmMergeEntryKind.Changed, setting, input, "now " + written, 0, LineOf(setting))
                        : new JsmMergeEntry(JsmMergeEntryKind.Reset, setting, input, "its line is gone: back to JoyShockMapper's default (" + DefaultText(setting) + ")"));
                }
            }

            private bool HasLine(JsmStick stick, string setting)
            {
                string key = ZoneSettings.Contains(setting) ? ZoneKey(stick, setting) : setting;
                return state.Settings.TryGetExplicit(key, JsmButton.NONE, out _);
            }

            // Writes the script's value of one setting into the action; returns what it now says, or null
            // when nothing changed.
            private string Write(JObject settings, string type, string setting, JsmStick stick)
            {
                switch (setting)
                {
                    case Inner:
                    {
                        double inner = Model(state.Settings.Get(ZoneKey(stick, Inner)));
                        if (type == FlickType)
                        {
                            double edge = Number(settings, "FlickThreshold", 0.7);
                            double current = settings["ReleaseThreshold"] != null ? Number(settings, "ReleaseThreshold", edge) : edge;
                            double release = ReleaseThreshold(inner, edge);
                            if (current == release) return null;
                            if (release == edge)
                            {
                                // Unset is the flick threshold itself (and what the app saves for it).
                                settings.Remove("ReleaseThreshold");
                            }
                            else
                            {
                                settings["ReleaseThreshold"] = release;
                            }

                            return JsmFormat.Number(inner);
                        }

                        return SetNumber(settings, "DeadZone", type == PadType || type == TranslateType ? 0.3 : type == CircularType ? StickActions.StickCircular.DEFAULT_DEADZONE : 0.1, inner) ? JsmFormat.Number(inner) : null;
                    }

                    case Outer:
                    {
                        double outer = Model(state.Settings.Get(ZoneKey(stick, Outer)));
                        if (type == FlickType)
                        {
                            // The release threshold follows the inner dead zone, which is written after this.
                            double before = Number(settings, "FlickThreshold", 0.7);
                            bool unset = settings["ReleaseThreshold"] == null;
                            bool changed = SetNumber(settings, "FlickThreshold", 0.7, OuterEdge(outer));
                            if (changed && unset)
                            {
                                settings["ReleaseThreshold"] = before;
                            }

                            return changed ? JsmFormat.Number(outer) : null;
                        }

                        return SetNumber(settings, "MaxZone", type == HybridType ? 0.9 : 1.0, OuterEdge(outer)) ? JsmFormat.Number(outer) : null;
                    }

                    case Sens:
                        return WriteSens(settings);
                    case FlickTime:
                        return Simple(settings, "FlickTime", 0.1, setting, value => value);
                    case Exponent:
                        return Simple(settings, "FlickTimeExponent", 0.0, setting, value => Limit(setting, value, 0.0, 1.0));
                    case SnapMode:
                    {
                        string angle = SnapAngle(state.Settings.Get(SnapMode)?.X ?? 0);
                        if (Text(settings, "SnapAngle", "Off") == angle) return null;
                        settings["SnapAngle"] = angle;
                        return SnapName(angle);
                    }

                    case FlickOutput:
                    {
                        // PS_MOTION is not a flick output: JoyShockMapper then sends the flick to the right stick
                        // (JoyShock.cpp 1021-1026), so the app does too.
                        string name = state.Settings.Get(FlickOutput)?.Name ?? "MOUSE";
                        string mode = name == "MOUSE" ? "Mouse" : name == "LEFT_STICK" ? "LeftStick" : "RightStick";
                        if (Text(settings, "OutputMode", "Mouse") == mode) return null;
                        if (mode == "Mouse") settings.Remove("OutputMode"); else settings["OutputMode"] = mode;
                        return name == "PS_MOTION" ? "RIGHT_STICK" : name;
                    }

                    case SnapStrength:
                        return Simple(settings, "SnapStrength", 1.0, setting, value => value);
                    case DeadzoneAngle:
                        return Simple(settings, "FrontAngleDeadzone", 7.0, setting, value => Limit(setting, value, 0.0, MaxFrontAngle));
                    case Power:
                        return Simple(settings, "StickPower", 1.0, setting, value => Limit(setting, value, 0.0, StickActions.StickHybridAim.MaxStickPower));
                    case AccelRate:
                        return Simple(settings, "StickAccelerationRate", StickActions.StickMouse.DefaultStickAccelerationRate, setting, value => Math.Max(0.0, value));
                    case AccelCap:
                        return Simple(settings, "StickAccelerationCap", StickActions.StickMouse.DefaultStickAccelerationCap, setting, value => Math.Max(1.0, value));
                    case Mouselike:
                        return WriteMouselike(settings);
                    case ReturnActive:
                    case EdgePush:
                    {
                        string key = setting == ReturnActive ? "ReturnDeadzoneEnabled" : "EdgePushEnabled";
                        bool on = state.Settings.Get(setting)?.IsOn ?? true;
                        if (Bool(settings, key, true) == on) return null;
                        settings[key] = on;
                        return on ? "ON" : "OFF";
                    }

                    case ScrollSens:
                    {
                        // JoyShockMapper's sticks use the first value (JoyShock.cpp 1155).
                        if (Model(state.Settings.Get(setting)) <= 0.0)
                        {
                            NotApplied(setting, "A SCROLL_SENS of 0 or less is not supported in the app (a pulse needs some turning), so this line has no effect.");
                            return null;
                        }

                        return Simple(settings, "DegreesPerPulse", StickActions.StickCircular.DefaultDegreesPerPulse, setting,
                            value => Limit(setting, value, 0.0, StickActions.StickCircular.MaxDegreesPerPulse));
                    }

                    case ReturnAngle:
                        return Simple(settings, "ReturnDeadzoneAngle", 45.0, setting, value => value);
                    case ReturnCutoff:
                        return Simple(settings, "ReturnDeadzoneCutoffAngle", 90.0, setting, value => Limit(setting, value, 0.0, 180.0));
                    case ResolutionX:
                    case ResolutionY:
                    {
                        // JoyShockMapper turns a negative size into 0 (filterPositive) and then divides by it.
                        if (Model(state.Settings.Get(setting)) <= 0.0)
                        {
                            NotApplied(setting, "A screen size of 0 is not supported in the app (JoyShockMapper would divide by it), so this line has no effect.");
                            return null;
                        }

                        return setting == ResolutionX
                            ? Simple(settings, "ScreenResolutionX", StickActions.StickMouseRing.DefaultScreenResolutionX, setting,
                                value => Limit(setting, value, 0.0, MaxScreenResolution))
                            : Simple(settings, "ScreenResolutionY", StickActions.StickMouseRing.DefaultScreenResolutionY, setting,
                                value => Limit(setting, value, 0.0, MaxScreenResolution));
                    }
                    case RingRadius:
                    {
                        // A legacy fraction becomes the pixels it loads as, then takes the text's value.
                        if (settings["RingRadius"] != null)
                        {
                            if (settings["RadiusPixels"] == null) settings["RadiusPixels"] = RingRadiusOf(settings);
                            settings.Remove("RingRadius");
                        }

                        return Simple(settings, "RadiusPixels", StickActions.StickMouseRing.DefaultRadiusPixels, setting,
                            value => Limit(setting, value, 0.0, MaxScreenResolution));
                    }
                    default:
                        // A negative override is JoyShockMapper's default smoothing, as -1 is in the app.
                        return Simple(settings, "RotateSmoothOverride", -1.0, setting, value => value < -1.0 ? -1.0 : Limit(setting, value, -1.0, 1.0));
                }
            }

            private string Simple(JObject settings, string key, double fallback, string setting, Func<double, double> limit)
            {
                double value = limit(Model(state.Settings.Get(setting)));
                return SetNumber(settings, key, fallback, value) ? JsmFormat.Number(value) : null;
            }

            private string WriteSens(JObject settings)
            {
                JsmValue value = state.Settings.Get(Sens);
                double x = Model(value), y = value == null ? x : JsmNumber.ToModelValue(value.Y);
                if (x < 0.0 || y < 0.0)
                {
                    NotApplied(Sens, "Inverted stick aiming (a negative STICK_SENS) is not supported in the app yet, so this line has no effect.");
                    return null;
                }

                if (x == 0.0 && y != 0.0)
                {
                    NotApplied(Sens, "A vertical stick speed with no horizontal speed is not supported in the app yet, so this line has no effect.");
                    return null;
                }

                double degrees = Limit(Sens, x, 0.0, MaxDegreesPerSecond);
                bool changed = SetNumber(settings, "DegreesPerSecond", 360.0, degrees);
                if (degrees > 0.0)
                {
                    changed |= SetNumber(settings, "VerticalScale", 1.0, Limit(Sens, y / degrees, 0.0, MaxVerticalScale, vertical: true));
                }

                return changed ? (y == x ? JsmFormat.Number(x) : JsmFormat.Number(x) + " " + JsmFormat.Number(y)) : null;
            }

            // MOUSELIKE_FACTOR x [y]: MouselikeFactor and its vertical scale y / x.
            private string WriteMouselike(JObject settings)
            {
                JsmValue value = state.Settings.Get(Mouselike);
                double x = value == null ? 90.0 : Model(value), y = value == null ? x : JsmNumber.ToModelValue(value.Y);
                if (x < 0.0 || y < 0.0)
                {
                    NotApplied(Mouselike, "A negative MOUSELIKE_FACTOR (inverted movement) is not supported in the app yet, so this line has no effect.");
                    return null;
                }

                if (x == 0.0 && y != 0.0)
                {
                    NotApplied(Mouselike, "A vertical mouselike factor with no horizontal one is not supported in the app yet, so this line has no effect.");
                    return null;
                }

                double factor = Limit(Mouselike, x, 0.0, StickActions.StickHybridAim.MaxMouselikeFactor);
                bool changed = SetNumber(settings, "MouselikeFactor", StickActions.StickHybridAim.DefaultMouselikeFactor, factor);
                if (factor > 0.0)
                {
                    double scale = Limit(Mouselike, y / factor, 0.0, MaxVerticalScale, vertical: true);
                    double current = settings["MouselikeVerticalScale"] != null && settings["MouselikeVerticalScale"].Type != JTokenType.Null
                        ? Number(settings, "MouselikeVerticalScale", 1.0) : Number(settings, "VerticalScale", 1.0);
                    if (current != scale || settings["MouselikeVerticalScale"] == null)
                    {
                        changed |= current != scale;
                        settings["MouselikeVerticalScale"] = scale;
                    }
                }

                return changed ? (y == x ? JsmFormat.Number(x) : JsmFormat.Number(x) + " " + JsmFormat.Number(y)) : null;
            }

            // The app's own limits: a larger value is applied as the limit, with a warning on its line.
            private double Limit(string key, double value, double minimum, double maximum, bool vertical = false)
            {
                if (value >= minimum && value <= maximum) return value;
                double limit = value < minimum ? minimum : maximum;
                int line = LineOf(key);
                if (line > 0 && warnedLines.Add(line))
                {
                    string what = vertical ? "the vertical speed is applied as " + Show(limit) + " times the horizontal speed" : "applied as " + Show(limit);
                    string which = value < minimum ? "minimum" : "maximum";
                    Diagnose(JsmDiagnosticCodes.CreateWithMessage(JsmDiagnosticCodes.OutOfRange, SpanOf(key),
                        vertical ? what + ": this app's " + which + " is " + Show(limit) : "applied as " + Show(limit) + ": this app's " + which + " is " + Show(limit))
                        .WithLine(line));
                }

                return limit;
            }

            private void NotApplied(string key, string why)
            {
                int line = LineOf(key);
                if (line > 0 && warnedLines.Add(line))
                {
                    Report(new JsmMergeEntry(JsmMergeEntryKind.NotMerged, key, null, why, 0, line));
                    Pending(key, key + ": " + why);
                }
            }

            private void Pending(string key, string message)
            {
                if (state.Origins.TryGetSetting(key, JsmButton.NONE, out JsmOrigin origin))
                {
                    Diagnose(JsmDiagnosticCodes.CreateWithMessage(JsmDiagnosticCodes.Pending, origin.Span, message)
                        .WithLine(origin.Line).WithFile(origin.File));
                }
            }

            // Dead zone lines that change nothing on a stick: reported once per line, and flagged on the line
            // when no stick it sets took it.
            // 'whileText' finishes "... has no effect while ...": "the left stick holds a StickMouseAction"
            // (the editor words that as a control set up differently on the app's other pages).
            private void NoteZoneLines(JsmStick stick, bool inert, string whileText)
            {
                foreach (string zone in ZoneSettings)
                {
                    if (!state.Settings.TryGetExplicit(ZoneKey(stick, zone), JsmButton.NONE, out _)) continue;
                    if (inert)
                    {
                        Report(new JsmMergeEntry(JsmMergeEntryKind.NotMerged, ZoneKey(stick, zone), Input(stick).ToString(),
                            "has no effect while " + whileText, 0, LineOf(ZoneKey(stick, zone))));
                    }

                    NoteZoneLine(stick, zone, inert, whileText);
                }
            }

            private void NoteZoneLine(JsmStick stick, string zone, bool inert, string whileText = null)
            {
                string key = ZoneKey(stick, zone);
                if (!state.Origins.TryGetSetting(key, JsmButton.NONE, out JsmOrigin origin) || origin.File != null) return;
                zoneLines[(origin.Line, key)] = (inert, origin, inert ? key + " has no effect while " + whileText : null);
            }

            public void ReportInertLines()
            {
                foreach (IGrouping<int, KeyValuePair<(int Line, string Key), (bool Inert, JsmOrigin Origin, string Message)>> line in
                    zoneLines.GroupBy(pair => pair.Key.Line).OrderBy(group => group.Key))
                {
                    if (!line.All(pair => pair.Value.Inert)) continue;
                    KeyValuePair<(int Line, string Key), (bool Inert, JsmOrigin Origin, string Message)> first = line.OrderBy(pair => pair.Key.Key, StringComparer.Ordinal).First();
                    Diagnose(JsmDiagnosticCodes.CreateWithMessage(JsmDiagnosticCodes.Inert, first.Value.Origin.Span, first.Value.Message + ".")
                        .WithLine(line.Key));
                }
            }

            // Dead zone lines a stick keeps but does not use because of Split Axes, judged on the merged
            // model: a warning on the line (one for a line both sticks take), and a note in the summary
            // when the text changed the value.
            public void ReportDormantLines()
            {
                Dictionary<int, (JsmOrigin Origin, List<JsmStick> Sticks)> lines = new Dictionary<int, (JsmOrigin, List<JsmStick>)>();
                foreach (JsmStick stick in Sticks)
                {
                    StickRead read = ReadStick(model, stick);
                    bool dormant;
                    try
                    {
                        dormant = DeadZoneDormant(read.Settings, read.Type);
                    }
                    catch (FormatException)
                    {
                        continue;
                    }

                    if (!dormant) continue;
                    string key = ZoneKey(stick, Inner);
                    if (innerWritten.Contains(stick))
                    {
                        Report(new JsmMergeEntry(JsmMergeEntryKind.Note, DormantSavedMessage(stick), string.Empty, string.Empty, 0, LineOf(key)));
                    }

                    if (innerTaken.Contains(stick) && state.Origins.TryGetSetting(key, JsmButton.NONE, out JsmOrigin origin) && origin.File == null)
                    {
                        if (!lines.TryGetValue(origin.Line, out (JsmOrigin Origin, List<JsmStick> Sticks) entry))
                        {
                            entry = (origin, new List<JsmStick>());
                            lines[origin.Line] = entry;
                        }

                        entry.Sticks.Add(stick);
                    }
                }

                foreach (KeyValuePair<int, (JsmOrigin Origin, List<JsmStick> Sticks)> line in lines.OrderBy(pair => pair.Key))
                {
                    Diagnose(JsmDiagnosticCodes.CreateWithMessage(JsmDiagnosticCodes.DormantDeadZone, line.Value.Origin.Span,
                        DormantMessage(line.Value.Sticks)).WithLine(line.Key));
                }
            }

            private int LineOf(string key)
            {
                return state.Origins.TryGetSetting(key, JsmButton.NONE, out JsmOrigin origin) && origin.File == null ? origin.Line : 0;
            }

            private JsmSpan SpanOf(string key)
            {
                return state.Origins.TryGetSetting(key, JsmButton.NONE, out JsmOrigin origin) ? origin.Span : default(JsmSpan);
            }

            private static double Model(JsmValue value) => value == null ? 0.0 : JsmNumber.ToModelValue(value.X);
        }

        // ---- the actions the text sets up --------------------------------------------------------------

        // The mouse modes the motion stick and the touch stick run.
        internal static readonly HashSet<string> VirtualMouseModes = new HashSet<string>(StringComparer.Ordinal)
        {
            Aim, Flick, FlickOnly, RotateOnly, MouseRing, MouseArea, HybridAim, ScrollWheel,
        };

        // The action of a virtual stick: the mode's baseline with the zones off (the stick has had JoyShockMapper's zones already).
        internal static JObject VirtualBaselinePayload(string mode)
        {
            JObject payload = BaselinePayload(mode);
            if (!(payload["Settings"] is JObject settings)) return payload;
            if (TypeOf(mode) == FlickType)
            {
                settings["FlickThreshold"] = 1.0;
                settings["ReleaseThreshold"] = ReleaseThreshold(0.0, 1.0);
            }
            else if (settings["DeadZone"] != null)
            {
                settings["DeadZone"] = 0.0;
                if (settings["MaxZone"] != null) settings["MaxZone"] = 1.0;
            }

            return payload;
        }

        // A stick action with JoyShockMapper's defaults (main.cpp initJsmSettings): STICK_SENS 360,
        // STICK_DEADZONE_INNER 0.15, STICK_DEADZONE_OUTER 0.1, FLICK_TIME 0.1, no snapping, no front dead
        // zone angle, the default rotation smoothing; and the app's own options at what JoyShockMapper
        // does: one dead zone (Split Axes off), no output curve or delta acceleration, no release dampening.
        internal static JObject BaselinePayload(string mode)
        {
            double edge = OuterEdge(0.1);
            switch (TypeOf(mode))
            {
                case MouseType:
                    return new JObject
                    {
                        ["Id"] = 0,
                        ["ActionMode"] = MouseType,
                        ["Settings"] = new JObject
                        {
                            ["DegreesPerSecond"] = 360.0,
                            ["VerticalScale"] = 1.0,
                            ["DeadZone"] = 0.15,
                            ["MaxZone"] = edge,
                            ["OutputCurve"] = "Linear",
                            ["DiagonalRange"] = 90,
                            // As the app saves them: every field of the delta settings, at its default.
                            ["DeltaSettings"] = new JObject
                            {
                                ["Enabled"] = false, ["Multiplier"] = 4.0, ["MaxTravel"] = 0.2, ["MinTravel"] = 0.01,
                                ["EasingDuration"] = 0.2, ["MinFactor"] = 1.0,
                            },
                        },
                        // The four direction slots the app saves on every Aim stick, with nothing bound.
                        ["DictDirBindings"] = new JObject
                        {
                            ["Up"] = new JObject { ["Functions"] = new JArray() }, ["Down"] = new JObject { ["Functions"] = new JArray() },
                            ["Left"] = new JObject { ["Functions"] = new JArray() }, ["Right"] = new JObject { ["Functions"] = new JArray() },
                        },
                    };
                case FlickType:
                    return new JObject
                    {
                        ["Id"] = 0,
                        ["ActionMode"] = FlickType,
                        ["Settings"] = new JObject
                        {
                            ["SubMode"] = SubModeNumber(mode),
                            ["FlickThreshold"] = edge,
                            ["ReleaseThreshold"] = ReleaseThreshold(0.15, edge),
                            ["FlickTime"] = 0.1,
                            ["FlickTimeExponent"] = 0.0,
                            ["SnapAngle"] = "Off",
                            ["SnapStrength"] = 1.0,
                            ["FrontAngleDeadzone"] = 0.0,
                            ["RotateSmoothOverride"] = -1.0,
                            ["ReleaseDampeningSpeed"] = 0.0,
                            ["SweepSensitivity"] = 1.0,
                        },
                    };
                case TranslateType:
                {
                    // JoyShockMapper's stick dead zones, then its virtual stick output, with none of the app's own shaping.
                    JObject translate = new JObject
                    {
                        ["Id"] = 0,
                        ["ActionMode"] = TranslateType,
                        ["Settings"] = new JObject
                        {
                            ["OutputStick"] = VirtualOutput(mode),
                            ["DeadZone"] = 0.15,
                            ["MaxZone"] = edge,
                            ["AntiDeadZone"] = 0.0,
                            ["OutputCurve"] = "Linear",
                            ["JsmOutput"] = true,
                        },
                    };
                    if (ShapeName(mode) != "Stick") ((JObject)translate["Settings"])["JsmShape"] = ShapeName(mode);
                    return translate;
                }
                case RingType:
                    return new JObject
                    {
                        ["Id"] = 0,
                        ["ActionMode"] = RingType,
                        ["Settings"] = new JObject
                        {
                            ["DeadZone"] = 0.15,
                            ["MaxZone"] = 1.0,
                            ["ScreenResolutionX"] = StickActions.StickMouseRing.DefaultScreenResolutionX,
                            ["ScreenResolutionY"] = StickActions.StickMouseRing.DefaultScreenResolutionY,
                            ["RadiusPixels"] = StickActions.StickMouseRing.DefaultRadiusPixels,
                        },
                    };
                case AreaType:
                    return new JObject
                    {
                        ["Id"] = 0,
                        ["ActionMode"] = AreaType,
                        ["Settings"] = new JObject { ["RadiusPixels"] = StickActions.StickMouseArea.DefaultRadiusPixels },
                    };
                case CircularType:
                    // JoyShockMapper's SCROLL_WHEEL: pulses every SCROLL_SENS degrees, nothing bound until LLEFT/LRIGHT say.
                    return new JObject
                    {
                        ["Id"] = 0,
                        ["ActionMode"] = CircularType,
                        ["Settings"] = new JObject
                        {
                            ["OutputMode"] = "JsmPulses",
                            ["DegreesPerPulse"] = StickActions.StickCircular.DefaultDegreesPerPulse,
                            ["DeadZone"] = 0.15,
                        },
                        ["Clockwise"] = new JObject { ["Functions"] = new JArray() },
                        ["CounterClockwise"] = new JObject { ["Functions"] = new JArray() },
                    };
                case HybridType:
                    // JoyShockMapper's HYBRID_AIM defaults, in its mouse counts.
                    return new JObject
                    {
                        ["Id"] = 0,
                        ["ActionMode"] = HybridType,
                        ["Settings"] = new JObject
                        {
                            ["Units"] = "Counts",
                            ["DegreesPerSecond"] = 360.0,
                            ["VerticalScale"] = 1.0,
                            ["MouselikeFactor"] = 90.0,
                            ["MouselikeVerticalScale"] = 1.0,
                            ["DeadZone"] = 0.15,
                            ["MaxZone"] = edge,
                            ["OutputCurve"] = "Linear",
                            ["EdgePushEnabled"] = true,
                            ["ReturnDeadzoneEnabled"] = true,
                            ["ReturnDeadzoneAngle"] = 45.0,
                            ["ReturnDeadzoneCutoffAngle"] = 90.0,
                        },
                    };
                default:
                    return new JObject
                    {
                        ["Id"] = 0,
                        ["ActionMode"] = PadType,
                        ["Bindings"] = new JObject(),
                        ["Settings"] = new JObject
                        {
                            ["DeadZone"] = 0.15,
                            ["DiagonalRange"] = NoMouseDiagonalRange,
                        },
                    };
            }
        }

        // Binds a JoyShockMapper default NO_MOUSE stick (a directional pad with nothing bound) to both
        // sticks of a brand new profile.
        internal static void AddBaselineSticks(UniversalProfile profile)
        {
            Layer layer = Layer.Open(profile, create: true);
            foreach (JsmStick stick in Sticks)
            {
                if (layer.StickAction(Input(stick)) == null)
                {
                    layer.SetStickAction(Input(stick), null, BaselinePayload(NoMouse));
                }
            }
        }

        // What the app calls a stick action, as the stick panel names its modes.
        internal static string TypeTitle(string type, string mode)
        {
            switch (type)
            {
                case MouseType: return "Joystick Mouse";
                case PadType: return "Directional Pad";
                case FlickType: return mode == FlickOnly ? "Flick Stick (flick only)" : mode == RotateOnly ? "Flick Stick (rotate only)" : "Flick Stick";
                case "StickTranslateAction": return "Joystick";
                case "StickMouseRingAction": return "Mouse Ring";
                case "StickMouseAreaAction": return "Mouse Area";
                case "StickCircularAction": return "Circular";
                case "StickAbsMouseAction": return "Absolute Mouse";
                case "StickHybridAimAction": return "Hybrid Aim";
                case "StickAnalogEmulationAction": return "Analog Emulation";
                case null:
                case NoActionType: return "Unbound";
                default: return type;
            }
        }

        // What replacing the action would lose that the text cannot bring back: settings JoyShockMapper has
        // no line for at a value that is neither the app's default nor JoyShockMapper's, bindings the text
        // cannot describe, and for a stick the text cannot describe, its own speeds and zones too.
        internal static List<string> LostContent(StickRead read)
        {
            List<string> lost = new List<string>();
            JObject settings = read.Settings ?? new JObject();
            JObject payload = read.Action == null ? null : Layer.Payload(read.Action);

            void Check(string key, double appDefault, double jsmValue, string label)
            {
                double value = Number(settings, key, appDefault);
                if (value != appDefault && value != jsmValue) lost.Add(label);
            }

            void CheckOwned(string key, double appDefault, double jsmValue, string label)
            {
                if (!read.Readable) Check(key, appDefault, jsmValue, label);
            }

            switch (read.Type)
            {
                case MouseType:
                    if (Text(settings, "OutputCurve", "Linear") != "Linear") lost.Add("output curve");
                    if (DeltaEnabled(settings)) lost.Add("delta acceleration");
                    if (Integer(settings, "DiagonalRange", 90) != 90) lost.Add("diagonal range");
                    if (Bool(settings, "MultiplierCompensation", false)) lost.Add("multiplier compensation");
                    if (Bool(settings, "SeparateAxisDeadZones", false)) lost.Add("split axes");
                    CheckOwned("DegreesPerSecond", 360.0, 360.0, "speed");
                    CheckOwned("VerticalScale", 1.0, 1.0, "vertical scale");
                    CheckOwned("DeadZone", 0.1, 0.15, "dead zone");
                    CheckOwned("MaxZone", 1.0, OuterEdge(0.1), "max zone");
                    CheckOwned("StickAccelerationRate", 0.0, 0.0, "stick acceleration rate");
                    CheckOwned("StickAccelerationCap", 1000000.0, 1000000.0, "stick acceleration cap");
                    if (HasFunctions(payload?["DictDirBindings"])) lost.Add("direction bindings");
                    break;
                case PadType:
                    if (Text(settings, "PadMode", "Standard") != "Standard") lost.Add("pad mode");
                    Check("DiagonalRange", NoMouseDiagonalRange, NoMouseDiagonalRange, "diagonal range");
                    if (Integer(settings, "Rotation", 0) != 0) lost.Add("rotation");
                    if (Bool(settings, "CounterMovementReleasePressEnabled", false)) lost.Add("counter movement presses");
                    if (Bool(settings, "SeparateAxisDeadZones", false)) lost.Add("split axes");
                    if (HasFunctions(payload?["OuterRingBinding"])) lost.Add("outer ring binding");
                    if (HasFunctions(payload?["InnerRingBinding"])) lost.Add("inner ring binding");
                    if (payload?["Bindings"] is JObject bindings && bindings.Properties()
                        .Any(property => !new[] { "Up", "Down", "Left", "Right" }.Contains(property.Name) && HasFunctions(property.Value)))
                    {
                        lost.Add("diagonal bindings");
                    }

                    CheckOwned("DeadZone", 0.3, 0.15, "dead zone");
                    if (DirectionsTheTextCannotDescribe(read)) lost.Add("direction bindings");
                    break;
                case FlickType:
                    Check("ReleaseDampeningSpeed", 2.5, 0.0, "release dampening");
                    Check("SweepSensitivity", 1.0, 1.0, "sweep sensitivity");
                    if (Bool(settings, "MultiplierCompensation", false)) lost.Add("multiplier compensation");
                    CheckOwned("FlickThreshold", 0.7, OuterEdge(0.1), "flick threshold");
                    CheckOwned("FlickTime", 0.1, 0.1, "flick time");
                    CheckOwned("FrontAngleDeadzone", 7.0, 0.0, "front dead zone angle");
                    CheckOwned("SnapStrength", 1.0, 1.0, "snap strength");
                    CheckOwned("RotateSmoothOverride", -1.0, -1.0, "rotation smoothing");
                    if (!read.Readable && Text(settings, "SnapAngle", "Off") != "Off") lost.Add("snapping");
                    break;
                case TranslateType:
                    if (Number(settings, "AntiDeadZone", 0.0) != 0.0) lost.Add("anti dead zone");
                    if (Text(settings, "OutputCurve", "Linear") != "Linear") lost.Add("output curve");
                    if (Bool(settings, "SquareStickEnabled", false)) lost.Add("square stick");
                    if (Bool(settings, "MaxOutputEnabled", false)) lost.Add("max output");
                    if (Number(settings, "VerticalScale", 1.0) != 1.0) lost.Add("vertical scale");
                    if (Integer(settings, "Rotation", 0) != 0) lost.Add("rotation");
                    if (Bool(settings, "InvertX", false) || Bool(settings, "InvertY", false)) lost.Add("inversion");
                    CheckOwned("DeadZone", 0.3, 0.15, "dead zone");
                    CheckOwned("MaxZone", 1.0, OuterEdge(0.1), "max zone");
                    break;
                case RingType:
                    Check("MaxZone", 1.0, 1.0, "max zone");
                    CheckOwned("DeadZone", 0.1, 0.15, "dead zone");
                    CheckOwned("ScreenResolutionX", StickActions.StickMouseRing.DefaultScreenResolutionX, StickActions.StickMouseRing.DefaultScreenResolutionX, "screen width");
                    CheckOwned("ScreenResolutionY", StickActions.StickMouseRing.DefaultScreenResolutionY, StickActions.StickMouseRing.DefaultScreenResolutionY, "screen height");
                    CheckOwned("RadiusPixels", StickActions.StickMouseRing.DefaultRadiusPixels, StickActions.StickMouseRing.DefaultRadiusPixels, "ring radius");
                    break;
                case AreaType:
                    CheckOwned("RadiusPixels", StickActions.StickMouseArea.DefaultRadiusPixels, StickActions.StickMouseArea.DefaultRadiusPixels, "area radius");
                    break;
                case CircularType:
                    if (!CircularPulses(settings))
                    {
                        lost.Add("its ticks");
                        if (HasFunctions(payload?["Clockwise"]) || HasFunctions(payload?["CounterClockwise"])) lost.Add("its clockwise and counter-clockwise bindings");
                    }

                    if (!string.IsNullOrEmpty(settings["HapticsIntensity"]?.ToString()) && settings["HapticsIntensity"].ToString() != "Off" && settings["HapticsIntensity"].ToString() != "0") lost.Add("rumble haptics");
                    if (Number(settings, "Sensitivity", 1.0) != 1.0) lost.Add("tick sensitivity");
                    CheckOwned("DeadZone", StickActions.StickCircular.DEFAULT_DEADZONE, 0.15, "dead zone");
                    CheckOwned("DegreesPerPulse", 30.0, 30.0, "degrees per pulse");
                    break;
                case HybridType:
                    if (!HybridCounts(settings)) lost.Add("its speeds in calibrated degrees");
                    if (Text(settings, "OutputCurve", "Linear") != "Linear") lost.Add("output curve");
                    CheckOwned("DegreesPerSecond", 360.0, 360.0, "turn speed");
                    CheckOwned("MouselikeFactor", StickActions.StickHybridAim.DefaultMouselikeFactor, 90.0, "mouselike factor");
                    CheckOwned("DeadZone", 0.1, 0.15, "dead zone");
                    CheckOwned("MaxZone", 0.9, 0.9, "max zone");
                    CheckOwned("StickPower", 1.0, 1.0, "stick power");
                    CheckOwned("ReturnDeadzoneAngle", 45.0, 45.0, "return dead zone angle");
                    CheckOwned("ReturnDeadzoneCutoffAngle", 90.0, 90.0, "return dead zone cutoff angle");
                    break;
                default:
                    if (!read.Unbound) lost.Add("its " + TypeTitle(read.Type, null) + " settings");
                    break;
            }

            if (Text(payload, "Name", null) is string name && name.Length > 0) lost.Add("name");
            return lost.Distinct(StringComparer.Ordinal).ToList();
        }

        // A directional pad's four directions that the text cannot say as LUP, LDOWN, ... lines.
        private static bool DirectionsTheTextCannotDescribe(StickRead read)
        {
            JObject payload = read.Action == null ? null : Layer.Payload(read.Action);
            if (!(payload?["Bindings"] is JObject bindings)) return false;
            foreach ((string direction, JsmButton left, JsmButton right) in new[]
            {
                ("Up", JsmButton.LUP, JsmButton.RUP), ("Down", JsmButton.LDOWN, JsmButton.RDOWN),
                ("Left", JsmButton.LLEFT, JsmButton.RLEFT), ("Right", JsmButton.LRIGHT, JsmButton.RRIGHT),
            })
            {
                if (!HasFunctions(bindings[direction])) continue;
                JsmButtonSplit split = JsmButtonSlot.Split((JObject)bindings[direction], JsmTimingSettings.JsmDefaults);
                if (split.Read.Kind == JsmReadKind.UiOnly || split.ResidueNotes.Count > 0) return true;
            }

            return false;
        }

        // ---- stored values ------------------------------------------------------------------------------

        private static JObject Settings(JObject payload)
        {
            if (!(payload["Settings"] is JObject settings))
            {
                settings = new JObject();
                payload["Settings"] = settings;
            }

            return settings;
        }

        // The value the app uses: the stored one, or 'fallback' when the key is missing.
        private static bool TryNumber(JObject obj, string key, double fallback, out double value)
        {
            value = fallback;
            JToken token = obj?[key];
            if (token == null || token.Type == JTokenType.Null) return true;
            if (token.Type != JTokenType.Integer && token.Type != JTokenType.Float) return false;
            value = token.Value<double>();
            return true;
        }

        private static double Number(JObject obj, string key, double fallback)
        {
            if (!TryNumber(obj, key, fallback, out double value)) throw new FormatException(key + " is not a number");
            return value;
        }

        private static int Integer(JObject obj, string key, int fallback)
        {
            double value = Number(obj, key, fallback);
            return (int)value;
        }

        private static bool Bool(JObject obj, string key, bool fallback)
        {
            JToken token = obj?[key];
            if (token == null || token.Type == JTokenType.Null) return fallback;
            if (token.Type != JTokenType.Boolean) throw new FormatException(key + " is not true or false");
            return token.Value<bool>();
        }

        private static string Text(JObject obj, string key, string fallback)
        {
            JToken token = obj?[key];
            if (token == null || token.Type == JTokenType.Null) return fallback;
            if (token.Type != JTokenType.String) throw new FormatException(key + " is not text");
            return token.Value<string>();
        }

        private static bool DeltaEnabled(JObject settings)
        {
            if (!(settings["DeltaSettings"] is JObject delta)) return false;
            JToken enabled = delta.GetValue("Enabled", StringComparison.Ordinal) ?? delta.GetValue("Enabled", StringComparison.OrdinalIgnoreCase);
            return enabled != null && enabled.Type == JTokenType.Boolean && enabled.Value<bool>();
        }

        private static bool HasFunctions(JToken token)
        {
            if (!(token is JContainer container)) return false;
            return container.DescendantsAndSelf().OfType<JObject>().Any(obj => obj["Functions"] is JArray functions && functions.Count > 0);
        }

        // Writes the number unless the key already holds it (or is missing and the loader uses it).
        private static bool SetNumber(JObject settings, string key, double fallback, double value)
        {
            if (TryNumber(settings, key, fallback, out double current) && current == value) return false;
            settings[key] = value;
            return true;
        }

        private static string Show(double value) => value.ToString("0.####", CultureInfo.InvariantCulture);

        // ---- the base layer -----------------------------------------------------------------------------

        private sealed class Layer
        {
            private const int BaseSet = 0;
            private const int BaseLayer = 0;

            private readonly UniversalProfile model;
            private readonly UniversalProfileActionLayer layer;

            private Layer(UniversalProfile model, UniversalProfileActionLayer layer)
            {
                this.model = model;
                this.layer = layer;
            }

            public static Layer Open(UniversalProfile model, bool create)
            {
                UniversalProfileActionSet set = model.ActionSets.FirstOrDefault(item => item.Index == BaseSet);
                if (set == null)
                {
                    if (!create) return null;
                    set = new UniversalProfileActionSet { Index = BaseSet, Name = "Set 1" };
                    model.ActionSets.Insert(0, set);
                }

                UniversalProfileActionLayer layer = set.Layers.FirstOrDefault(item => item.Index == BaseLayer);
                if (layer == null)
                {
                    if (!create) return null;
                    layer = new UniversalProfileActionLayer { Index = BaseLayer, Name = "Default" };
                    set.Layers.Insert(0, layer);
                }

                return new Layer(model, layer);
            }

            public JObject StickAction(UniversalInputId input)
            {
                UniversalProfileBinding binding = Binding(input);
                return binding == null ? null : layer.Actions.FirstOrDefault(action => ActionId(action) == binding.Action);
            }

            // Puts the payload in place of 'existing' (the action bound to the stick) or adds and binds a new
            // action. An action another input shares is not overwritten: the stick gets its own.
            public JObject SetStickAction(UniversalInputId input, JObject existing, JObject payload)
            {
                if (existing != null && !model.Bindings.Any(binding => binding.ActionSet == BaseSet && binding.ActionLayer == BaseLayer &&
                    binding.Action == ActionId(existing) && binding.Input != input))
                {
                    payload["Id"] = ActionId(existing);
                    existing["type"] = payload["ActionMode"]?.ToString();
                    existing["payload"] = payload;
                    return existing;
                }

                int id = layer.Actions.Count == 0 ? 0 : layer.Actions.Max(ActionId) + 1;
                payload["Id"] = id;
                JObject action = new JObject
                {
                    ["id"] = id,
                    ["type"] = payload["ActionMode"]?.ToString(),
                    ["payload"] = payload,
                };
                layer.Actions.Add(action);
                UniversalProfileBinding binding = Binding(input);
                if (binding != null)
                {
                    binding.Action = id;
                }
                else
                {
                    model.Bindings.Add(new UniversalProfileBinding
                    {
                        ActionSet = BaseSet,
                        ActionLayer = BaseLayer,
                        Input = input,
                        ValueKind = UniversalInputCatalog.GetMetadata(input).ValueKind,
                        Action = id,
                        LegacyInput = UniversalLegacyBindingMap.TryGetBinding(input, out UniversalRuntimeBinding runtime) ? runtime.LegacyBindingId : string.Empty,
                    });
                }

                return action;
            }

            private UniversalProfileBinding Binding(UniversalInputId input)
            {
                return model.Bindings.FirstOrDefault(binding => binding.ActionSet == BaseSet && binding.ActionLayer == BaseLayer && binding.Input == input);
            }

            public static int ActionId(JObject action)
            {
                return (action["id"] ?? action["Id"])?.Value<int?>() ?? -1;
            }

            // Takes the stick's action away (and unbinds it) unless another input shares it.
            public bool RemoveStickAction(UniversalInputId input)
            {
                UniversalProfileBinding binding = Binding(input);
                if (binding == null) return false;
                model.Bindings.Remove(binding);
                if (!model.Bindings.Any(other => other.ActionSet == BaseSet && other.ActionLayer == BaseLayer && other.Action == binding.Action))
                {
                    layer.Actions.RemoveAll(action => ActionId(action) == binding.Action);
                }

                return true;
            }

            public static JObject Payload(JObject action)
            {
                return action["payload"] as JObject;
            }

            public static string ModeOf(JObject action)
            {
                return Payload(action)?["ActionMode"]?.ToString() ?? action["type"]?.ToString() ?? string.Empty;
            }
        }
    }
}
