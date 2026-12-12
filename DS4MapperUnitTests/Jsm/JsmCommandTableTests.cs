using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Document;
using DS4MapperTest.Jsm.Interpretation;
using DS4MapperTest.Jsm.Parsing;
using DS4MapperTest.Jsm.Projection;
using DS4MapperTest.Jsm.Translation;

namespace DS4MapperUnitTests.Jsm
{
    [TestClass]
    public class JsmCommandTableTests
    {
        private const string UpstreamList = "jsm-3.6.2-commands.txt";
        private const string CcList = "jsm-cc-commands.txt";

        private static JsmCommandTable Table => JsmCommandTable.Default;

        private static JsmCommandInfo Info(string name)
        {
            Assert.IsTrue(Table.TryGet(name, out JsmCommand command), "not registered: " + name);
            return command.Info;
        }

        private static Dictionary<string, JsmCommandKind> FrozenNames(params string[] files)
        {
            Dictionary<string, JsmCommandKind> names = new Dictionary<string, JsmCommandKind>(StringComparer.Ordinal);
            foreach (string file in files)
            {
                IReadOnlyDictionary<string, IReadOnlyList<string>> groups = JsmCorpus.FrozenList(file);
                foreach (string name in groups["setting"]) Add(names, name, JsmCommandKind.Setting, file);
                foreach (string name in groups["button"]) Add(names, name, JsmCommandKind.Button, file);
                foreach (string name in groups["macro"]) Add(names, name, JsmCommandKind.Macro, file);
            }

            return names;
        }

        private static void Add(Dictionary<string, JsmCommandKind> names, string name, JsmCommandKind kind, string file)
        {
            Assert.IsFalse(names.ContainsKey(name), "listed twice in the frozen lists: " + name + " (" + file + ")");
            names.Add(name, kind);
        }

        // ---- The registry against the frozen lists ------------------------------

        [TestMethod]
        public void Registry_ContainsEveryJsmCommand()
        {
            Dictionary<string, JsmCommandKind> frozen = FrozenNames(UpstreamList, CcList);

            Assert.IsTrue(frozen.Count > 200, "the frozen lists look empty: " + frozen.Count);
            foreach (KeyValuePair<string, JsmCommandKind> pair in frozen)
            {
                Assert.IsTrue(Table.TryGet(pair.Key, out JsmCommand command), "not registered: " + pair.Key);
                Assert.AreEqual(pair.Value, command.Info.Kind, "kind of " + pair.Key);
            }
        }

        [TestMethod]
        public void Registry_ContainsOnlyUpstreamCommands()
        {
            Dictionary<string, JsmCommandKind> frozen = FrozenNames(UpstreamList, CcList);

            foreach (JsmCommand command in Table.All)
            {
                Assert.IsTrue(frozen.ContainsKey(command.Info.Name), "not in a frozen list: " + command.Info.Name);
                Assert.IsFalse(command.Info.IsExtension, command.Info.Name + " is an extension");
                Assert.IsTrue(command.Info.IsUpstream, command.Info.Name);
            }

            Assert.AreEqual(frozen.Count, Table.Count, "the table and the frozen lists have the same size");
        }

        [TestMethod]
        public void Registry_JsmccFlagMatchesTheJsmccList()
        {
            Dictionary<string, JsmCommandKind> cc = FrozenNames(CcList);
            Dictionary<string, JsmCommandKind> upstream = FrozenNames(UpstreamList);

            foreach (JsmCommand command in Table.All)
            {
                Assert.AreEqual(cc.ContainsKey(command.Info.Name), command.Info.IsJsmcc, command.Info.Name);
                Assert.AreEqual(upstream.ContainsKey(command.Info.Name), !command.Info.IsJsmcc, command.Info.Name);
            }
        }

        [TestMethod]
        public void Registry_NoDuplicateNames()
        {
            string[] names = Table.All.Select(command => command.Info.Name).ToArray();
            Assert.AreEqual(names.Length, names.Distinct(StringComparer.Ordinal).Count());

            JsmCommandTableBuilder builder = new JsmCommandTableBuilder();
            builder.Pending("GYRO_SENS", 6);
            InvalidOperationException error = Assert.ThrowsExactly<InvalidOperationException>(() => builder.Ignored("GYRO_SENS", "twice"));
            StringAssert.Contains(error.Message, "GYRO_SENS");
        }

        [TestMethod]
        public void Registry_HasImplementedProjections()
        {
            string[] implemented = Table.All.Where(command => command.Info.Support == JsmSupport.Implemented)
                .Select(command => command.Info.Name).OrderBy(name => name).ToArray();
            string[] expected =
            {
                // Buttons with a model slot (JsmButtonMap) and the SL and SR shorthands.
                "+", "-", "CAPTURE", "DOWN", "E", "HOME", "L", "L3", "LDOWN", "LEFT", "LLEFT", "LRIGHT", "LSL", "LSR", "LUP",
                "LRING", "RRING", "MIC", "N", "R", "R3", "RDOWN", "RIGHT", "RLEFT", "RRIGHT", "RSL", "RSR", "RUP", "S", "SL", "SR", "TOUCH",
                "UP", "W", "ZL", "ZLF", "ZR", "ZRF",
                // Timing, macros, gyro, calibration and output.
                "DBL_PRESS_WINDOW", "HOLD_PRESS_TIME", "SIM_PRESS_WINDOW", "TURBO_PERIOD", "NO_GYRO_BUTTON", "RESET_MAPPINGS",
                "GYRO_AXIS_X", "GYRO_AXIS_Y", "GYRO_OFF", "GYRO_ON", "GYRO_SENS", "GYRO_SPACE",
                "GYRO_SMOOTH_TIME", "GYRO_SMOOTH_THRESHOLD", "GYRO_CUTOFF_SPEED", "GYRO_CUTOFF_RECOVERY", "COUNTER_OS_MOUSE_SPEED", "IGNORE_OS_MOUSE_SPEED", "TRACKBALL_DECAY",
                "IN_GAME_SENS", "LIGHT_BAR", "MAX_GYRO_SENS", "MAX_GYRO_THRESHOLD",
                "MIN_GYRO_SENS", "MIN_GYRO_THRESHOLD", "MOUSE_X_FROM_GYRO_AXIS", "MOUSE_Y_FROM_GYRO_AXIS",
                "REAL_WORLD_CALIBRATION", "VIRTUAL_CONTROLLER",
                "ZL_MODE", "ZR_MODE", "TRIGGER_THRESHOLD", "TRIGGER_SKIP_DELAY",
                // Sticks.
                "LEFT_STICK_MODE", "RIGHT_STICK_MODE", "STICK_SENS", "STICK_DEADZONE_INNER", "STICK_DEADZONE_OUTER",
                "LEFT_STICK_DEADZONE_INNER", "LEFT_STICK_DEADZONE_OUTER", "RIGHT_STICK_DEADZONE_INNER", "RIGHT_STICK_DEADZONE_OUTER",
                "FLICK_TIME", "FLICK_TIME_EXPONENT", "FLICK_SNAP_MODE", "FLICK_SNAP_STRENGTH", "FLICK_DEADZONE_ANGLE", "ROTATE_SMOOTH_OVERRIDE",
                // The virtual controller outputs: gyro and touchpad passthrough, gyro to a virtual stick, the virtual stick settings.
                "GYRO_OUTPUT", "TOUCHPAD_MODE", "VIRTUAL_STICK_CALIBRATION",
                "LEFT_STICK_UNDEADZONE_INNER", "LEFT_STICK_UNDEADZONE_OUTER", "LEFT_STICK_UNPOWER", "LEFT_STICK_VIRTUAL_SCALE",
                "RIGHT_STICK_UNDEADZONE_INNER", "RIGHT_STICK_UNDEADZONE_OUTER", "RIGHT_STICK_UNPOWER", "RIGHT_STICK_VIRTUAL_SCALE",
                "FLICK_STICK_OUTPUT", "RUMBLE",
                // MOUSE_RING.
                "SCREEN_RESOLUTION_X", "SCREEN_RESOLUTION_Y", "MOUSE_RING_RADIUS",
                // HYBRID_AIM and STICK_POWER.
                "STICK_POWER", "MOUSELIKE_FACTOR", "RETURN_DEADZONE_IS_ACTIVE", "EDGE_PUSH_IS_ACTIVE", "RETURN_DEADZONE_ANGLE", "RETURN_DEADZONE_ANGLE_CUTOFF",
                // SCROLL_WHEEL.
                "SCROLL_SENS",
                // JSM-CC gyro: the curves, smoothing decay, One Euro filter, angle snap, deceleration brake and yaw plus roll.
                "ACCEL_CURVE", "ACCEL_NATURAL_VHALF", "ACCEL_POWER_VREF", "ACCEL_POWER_EXPONENT", "ACCEL_SIGMOID_MID", "ACCEL_SIGMOID_WIDTH",
                "ACCEL_JUMP_TAU", "ONE_EURO_FILTER", "ONE_EURO_MIN_CUTOFF", "ONE_EURO_SPEED_COEFF", "GYRO_ANGLE_SNAP", "GYRO_ANGLE_SNAP_EASE",
                "ROLL_CONTRIBUTION", "GYRO_SMOOTHING_DECAY", "DECEL_BRAKE_STRENGTH", "DECEL_BRAKE_THRESHOLD",
                // Stick extras: the AIM acceleration, the axis inversion and the controller orientation.
                "STICK_ACCELERATION_RATE", "STICK_ACCELERATION_CAP", "LEFT_STICK_AXIS", "RIGHT_STICK_AXIS", "STICK_AXIS_X", "STICK_AXIS_Y",
                "CONTROLLER_ORIENTATION",
                // The stick rings.
                "LEFT_RING_MODE", "RIGHT_RING_MODE",
                // The touchpad grid and touch stick, the motion stick and leaning, JSM-CC's extra buttons.
                "GRID_SIZE", "TOUCHPAD_SENS", "TOUCH_STICK_MODE", "TOUCH_RING_MODE", "TOUCH_STICK_AXIS", "TOUCH_STICK_RADIUS", "TOUCH_DEADZONE_INNER", "TOUCHPAD_DUAL_STAGE_MODE",
                "ANGLE_TO_AXIS_DEADZONE_INNER", "ANGLE_TO_AXIS_DEADZONE_OUTER", "WIND_STICK_RANGE", "WIND_STICK_POWER", "UNWIND_RATE",
                "MOTION_STICK_MODE", "MOTION_RING_MODE", "MOTION_STICK_AXIS", "MOTION_DEADZONE_INNER", "MOTION_DEADZONE_OUTER", "LEAN_THRESHOLD",
                "MUP", "MDOWN", "MLEFT", "MRIGHT", "MRING", "LEAN_LEFT", "LEAN_RIGHT", "TUP", "TDOWN", "TLEFT", "TRIGHT", "TRING",
                "LMINI", "RMINI", "LTOUCH", "RTOUCH", "MISC1", "MISC2", "MISC3", "MISC4", "MISC5", "MISC6",
                "ADAPTIVE_TRIGGER", "LEFT_TRIGGER_EFFECT", "RIGHT_TRIGGER_EFFECT", "LEFT_TRIGGER_OFFSET", "LEFT_TRIGGER_RANGE", "RIGHT_TRIGGER_OFFSET", "RIGHT_TRIGGER_RANGE",
                "T1", "T2", "T3", "T4", "T5", "T6", "T7", "T8", "T9", "T10", "T11", "T12", "T13", "T14", "T15", "T16", "T17", "T18", "T19", "T20", "T21", "T22", "T23", "T24", "T25",
            };
            CollectionAssert.AreEqual(expected.OrderBy(name => name).ToArray(), implemented);
            Assert.AreEqual(207, implemented.Length);
            Assert.AreEqual(JsmSupport.Implemented, Info("MOUSE_X_FROM_GYRO_AXIS").Support, "Part 2 (G6)");
            Assert.AreEqual(JsmSupport.Implemented, Info("MOUSE_Y_FROM_GYRO_AXIS").Support, "Part 2 (G6)");
            Assert.IsTrue(Table.All.Any(command => command.Info.Support == JsmSupport.Preserved));
            Assert.IsTrue(Table.All.Any(command => command.Info.Support == JsmSupport.Ignored));
        }

        // Each Implemented command is declared by exactly one projection...
        [TestMethod]
        public void Registry_EveryImplementedCommandHasExactlyOneConsumer()
        {
            string[][] consumers =
            {
                JsmMergeCompiler.ImplementedCommands, JsmGyroProjection.ImplementedCommands, JsmProfileSettingsProjection.ImplementedCommands,
                JsmStickProjection.ImplementedCommands, JsmTriggerProjection.ImplementedCommands,
                JsmVirtualStickProjection.ImplementedCommands, JsmTouchpadProjection.ImplementedCommands, JsmDeviceSettingsProjection.ImplementedCommands,
            };
            string[] declared = consumers.SelectMany(names => names).OrderBy(name => name, StringComparer.Ordinal).ToArray();
            string[] implemented = Table.All.Where(command => command.Info.Support == JsmSupport.Implemented)
                .Select(command => command.Info.Name).OrderBy(name => name, StringComparer.Ordinal).ToArray();

            Assert.AreEqual(declared.Length, declared.Distinct(StringComparer.Ordinal).Count(), "a command with two consumers");
            CollectionAssert.AreEqual(implemented, declared);
        }

        // ...and that projection really applies it: the line changes the merged model.
        [TestMethod]
        public void Registry_EveryImplementedCommandChangesTheMergedModel()
        {
            Dictionary<string, (string Before, string Line)> samples = new Dictionary<string, (string, string)>(StringComparer.Ordinal)
            {
                ["ZL_MODE"] = ("", "ZL_MODE = MAY_SKIP"),
                ["ZR_MODE"] = ("", "ZR_MODE = MUST_SKIP_R"),
                ["TRIGGER_THRESHOLD"] = ("ZL_MODE = NO_FULL", "TRIGGER_THRESHOLD = 0.2"),
                ["TRIGGER_SKIP_DELAY"] = ("ZL_MODE = MAY_SKIP", "TRIGGER_SKIP_DELAY = 250"),
                ["GYRO_SENS"] = ("", "GYRO_SENS = 2"),
                ["MIN_GYRO_SENS"] = ("GYRO_SENS = 2", "MIN_GYRO_SENS = 1"),
                ["MAX_GYRO_SENS"] = ("GYRO_SENS = 2", "MAX_GYRO_SENS = 3"),
                ["MIN_GYRO_THRESHOLD"] = ("GYRO_SENS = 2", "MIN_GYRO_THRESHOLD = 5"),
                ["MAX_GYRO_THRESHOLD"] = ("GYRO_SENS = 2", "MAX_GYRO_THRESHOLD = 10"),
                ["GYRO_SPACE"] = ("GYRO_SENS = 2", "GYRO_SPACE = PLAYER_TURN"),
                ["GYRO_AXIS_X"] = ("GYRO_SENS = 2", "GYRO_AXIS_X = INVERTED"),
                ["GYRO_AXIS_Y"] = ("GYRO_SENS = 2", "GYRO_AXIS_Y = INVERTED"),
                ["GYRO_SMOOTH_TIME"] = ("GYRO_SENS = 2\nGYRO_SMOOTH_THRESHOLD = 30", "GYRO_SMOOTH_TIME = 0.2"),
                ["GYRO_SMOOTH_THRESHOLD"] = ("GYRO_SENS = 2", "GYRO_SMOOTH_THRESHOLD = 30"),
                ["GYRO_CUTOFF_SPEED"] = ("GYRO_SENS = 2", "GYRO_CUTOFF_SPEED = 5"),
                ["GYRO_CUTOFF_RECOVERY"] = ("GYRO_SENS = 2", "GYRO_CUTOFF_RECOVERY = 10"),
                ["TRACKBALL_DECAY"] = ("GYRO_SENS = 2", "TRACKBALL_DECAY = 3"),
                ["COUNTER_OS_MOUSE_SPEED"] = ("", "COUNTER_OS_MOUSE_SPEED"),
                ["IGNORE_OS_MOUSE_SPEED"] = ("COUNTER_OS_MOUSE_SPEED", "IGNORE_OS_MOUSE_SPEED"),
                ["MOUSE_X_FROM_GYRO_AXIS"] = ("GYRO_SENS = 2", "MOUSE_X_FROM_GYRO_AXIS = NONE"),
                ["MOUSE_Y_FROM_GYRO_AXIS"] = ("GYRO_SENS = 2", "MOUSE_Y_FROM_GYRO_AXIS = NONE"),
                ["GYRO_ON"] = ("GYRO_SENS = 2", "GYRO_ON = ZR"),
                ["GYRO_OFF"] = ("GYRO_SENS = 2", "GYRO_OFF = ZR"),
                ["NO_GYRO_BUTTON"] = ("GYRO_SENS = 2\nGYRO_ON = ZR", "NO_GYRO_BUTTON"),
                ["REAL_WORLD_CALIBRATION"] = ("", "REAL_WORLD_CALIBRATION = 80"),
                ["IN_GAME_SENS"] = ("", "IN_GAME_SENS = 2"),
                ["VIRTUAL_CONTROLLER"] = ("", "VIRTUAL_CONTROLLER = DS4"),
                ["LIGHT_BAR"] = ("", "LIGHT_BAR = x123456"),
                ["HOLD_PRESS_TIME"] = ("E = Q R", "HOLD_PRESS_TIME = 200"),
                ["TURBO_PERIOD"] = ("E = Q+", "TURBO_PERIOD = 100"),
                ["SIM_PRESS_WINDOW"] = ("L+R = Q", "SIM_PRESS_WINDOW = 60"),
                ["DBL_PRESS_WINDOW"] = ("E,E = Q", "DBL_PRESS_WINDOW = 200"),
                ["RESET_MAPPINGS"] = ("E = Q\nGYRO_SENS = 2", "RESET_MAPPINGS"),
                ["LEFT_STICK_MODE"] = ("", "LEFT_STICK_MODE = AIM"),
                ["RIGHT_STICK_MODE"] = ("", "RIGHT_STICK_MODE = FLICK"),
                ["STICK_SENS"] = ("RIGHT_STICK_MODE = AIM", "STICK_SENS = 400 300"),
                ["STICK_DEADZONE_INNER"] = ("RIGHT_STICK_MODE = AIM", "STICK_DEADZONE_INNER = 0.2"),
                ["STICK_DEADZONE_OUTER"] = ("RIGHT_STICK_MODE = AIM", "STICK_DEADZONE_OUTER = 0.2"),
                ["LEFT_STICK_DEADZONE_INNER"] = ("LEFT_STICK_MODE = AIM", "LEFT_STICK_DEADZONE_INNER = 0.2"),
                ["LEFT_STICK_DEADZONE_OUTER"] = ("LEFT_STICK_MODE = AIM", "LEFT_STICK_DEADZONE_OUTER = 0.2"),
                ["RIGHT_STICK_DEADZONE_INNER"] = ("RIGHT_STICK_MODE = FLICK", "RIGHT_STICK_DEADZONE_INNER = 0.2"),
                ["RIGHT_STICK_DEADZONE_OUTER"] = ("RIGHT_STICK_MODE = FLICK", "RIGHT_STICK_DEADZONE_OUTER = 0.2"),
                ["FLICK_TIME"] = ("RIGHT_STICK_MODE = FLICK", "FLICK_TIME = 0.2"),
                ["FLICK_TIME_EXPONENT"] = ("RIGHT_STICK_MODE = FLICK", "FLICK_TIME_EXPONENT = 0.5"),
                ["FLICK_SNAP_MODE"] = ("RIGHT_STICK_MODE = FLICK", "FLICK_SNAP_MODE = FOUR"),
                ["FLICK_SNAP_STRENGTH"] = ("RIGHT_STICK_MODE = FLICK", "FLICK_SNAP_STRENGTH = 0.5"),
                ["FLICK_DEADZONE_ANGLE"] = ("RIGHT_STICK_MODE = FLICK", "FLICK_DEADZONE_ANGLE = 10"),
                ["ROTATE_SMOOTH_OVERRIDE"] = ("RIGHT_STICK_MODE = ROTATE_ONLY", "ROTATE_SMOOTH_OVERRIDE = 0.05"),
                ["GYRO_OUTPUT"] = ("VIRTUAL_CONTROLLER = XBOX\nGYRO_SENS = 2", "GYRO_OUTPUT = RIGHT_STICK"),
                ["TOUCHPAD_MODE"] = ("VIRTUAL_CONTROLLER = DS4", "TOUCHPAD_MODE = PS_TOUCHPAD"),
                ["VIRTUAL_STICK_CALIBRATION"] = ("", "VIRTUAL_STICK_CALIBRATION = 270"),
                ["LEFT_STICK_UNDEADZONE_INNER"] = ("", "LEFT_STICK_UNDEADZONE_INNER = 0.1"),
                ["LEFT_STICK_UNDEADZONE_OUTER"] = ("", "LEFT_STICK_UNDEADZONE_OUTER = 0.1"),
                ["LEFT_STICK_UNPOWER"] = ("", "LEFT_STICK_UNPOWER = 2"),
                ["LEFT_STICK_VIRTUAL_SCALE"] = ("", "LEFT_STICK_VIRTUAL_SCALE = 2"),
                ["RIGHT_STICK_UNDEADZONE_INNER"] = ("", "RIGHT_STICK_UNDEADZONE_INNER = 0.1"),
                ["RIGHT_STICK_UNDEADZONE_OUTER"] = ("", "RIGHT_STICK_UNDEADZONE_OUTER = 0.1"),
                ["RIGHT_STICK_UNPOWER"] = ("", "RIGHT_STICK_UNPOWER = 2"),
                ["RIGHT_STICK_VIRTUAL_SCALE"] = ("", "RIGHT_STICK_VIRTUAL_SCALE = 2"),
                ["FLICK_STICK_OUTPUT"] = ("VIRTUAL_CONTROLLER = XBOX\nRIGHT_STICK_MODE = FLICK", "FLICK_STICK_OUTPUT = RIGHT_STICK"),
                ["RUMBLE"] = ("VIRTUAL_CONTROLLER = XBOX", "RUMBLE = OFF"),
                ["SCREEN_RESOLUTION_X"] = ("RIGHT_STICK_MODE = MOUSE_RING", "SCREEN_RESOLUTION_X = 2560"),
                ["SCREEN_RESOLUTION_Y"] = ("RIGHT_STICK_MODE = MOUSE_RING", "SCREEN_RESOLUTION_Y = 1440"),
                ["MOUSE_RING_RADIUS"] = ("RIGHT_STICK_MODE = MOUSE_RING", "MOUSE_RING_RADIUS = 200"),
                ["STICK_POWER"] = ("RIGHT_STICK_MODE = HYBRID_AIM", "STICK_POWER = 2"),
                ["MOUSELIKE_FACTOR"] = ("RIGHT_STICK_MODE = HYBRID_AIM", "MOUSELIKE_FACTOR = 120"),
                ["RETURN_DEADZONE_IS_ACTIVE"] = ("RIGHT_STICK_MODE = HYBRID_AIM", "RETURN_DEADZONE_IS_ACTIVE = OFF"),
                ["EDGE_PUSH_IS_ACTIVE"] = ("RIGHT_STICK_MODE = HYBRID_AIM", "EDGE_PUSH_IS_ACTIVE = OFF"),
                ["RETURN_DEADZONE_ANGLE"] = ("RIGHT_STICK_MODE = HYBRID_AIM", "RETURN_DEADZONE_ANGLE = 30"),
                ["RETURN_DEADZONE_ANGLE_CUTOFF"] = ("RIGHT_STICK_MODE = HYBRID_AIM", "RETURN_DEADZONE_ANGLE_CUTOFF = 60"),
                ["SCROLL_SENS"] = ("RIGHT_STICK_MODE = SCROLL_WHEEL", "SCROLL_SENS = 45"),
                ["ACCEL_CURVE"] = ("GYRO_SENS = 2", "ACCEL_CURVE = NATURAL"),
                ["ACCEL_NATURAL_VHALF"] = ("ACCEL_CURVE = NATURAL", "ACCEL_NATURAL_VHALF = 80"),
                ["ACCEL_POWER_VREF"] = ("ACCEL_CURVE = POWER", "ACCEL_POWER_VREF = 30"),
                ["ACCEL_POWER_EXPONENT"] = ("ACCEL_CURVE = POWER", "ACCEL_POWER_EXPONENT = 1.7"),
                ["ACCEL_SIGMOID_MID"] = ("ACCEL_CURVE = SIGMOID", "ACCEL_SIGMOID_MID = 40"),
                ["ACCEL_SIGMOID_WIDTH"] = ("ACCEL_CURVE = SIGMOID", "ACCEL_SIGMOID_WIDTH = 4"),
                ["ACCEL_JUMP_TAU"] = ("ACCEL_CURVE = JUMP", "ACCEL_JUMP_TAU = 6"),
                ["ONE_EURO_FILTER"] = ("GYRO_SENS = 2", "ONE_EURO_FILTER"),
                ["ONE_EURO_MIN_CUTOFF"] = ("ONE_EURO_FILTER", "ONE_EURO_MIN_CUTOFF = 3"),
                ["ONE_EURO_SPEED_COEFF"] = ("ONE_EURO_FILTER", "ONE_EURO_SPEED_COEFF = 0.1"),
                ["GYRO_ANGLE_SNAP"] = ("GYRO_SENS = 2", "GYRO_ANGLE_SNAP = 10"),
                ["GYRO_ANGLE_SNAP_EASE"] = ("GYRO_SENS = 2", "GYRO_ANGLE_SNAP_EASE = ON"),
                ["ROLL_CONTRIBUTION"] = ("GYRO_SPACE = YAW_PLUS_ROLL", "ROLL_CONTRIBUTION = 40"),
                ["GYRO_SMOOTHING_DECAY"] = ("GYRO_SENS = 2", "GYRO_SMOOTHING_DECAY = ON"),
                ["DECEL_BRAKE_STRENGTH"] = ("GYRO_SENS = 2", "DECEL_BRAKE_STRENGTH = 0.5"),
                ["DECEL_BRAKE_THRESHOLD"] = ("DECEL_BRAKE_STRENGTH = 0.5", "DECEL_BRAKE_THRESHOLD = 10"),
                ["STICK_ACCELERATION_RATE"] = ("RIGHT_STICK_MODE = AIM", "STICK_ACCELERATION_RATE = 2"),
                ["STICK_ACCELERATION_CAP"] = ("RIGHT_STICK_MODE = AIM", "STICK_ACCELERATION_CAP = 3"),
                ["LEFT_STICK_AXIS"] = ("", "LEFT_STICK_AXIS = INVERTED"),
                ["RIGHT_STICK_AXIS"] = ("", "RIGHT_STICK_AXIS = STANDARD INVERTED"),
                ["STICK_AXIS_X"] = ("", "STICK_AXIS_X = INVERTED"),
                ["STICK_AXIS_Y"] = ("", "STICK_AXIS_Y = INVERTED"),
                ["CONTROLLER_ORIENTATION"] = ("", "CONTROLLER_ORIENTATION = LEFT"),
                ["LEFT_RING_MODE"] = ("", "LEFT_RING_MODE = INNER"),
                ["RIGHT_RING_MODE"] = ("", "RIGHT_RING_MODE = INNER"),
                ["GRID_SIZE"] = ("", "GRID_SIZE = 3 3"),
                ["TOUCHPAD_SENS"] = ("", "TOUCHPAD_SENS = 2"),
                ["TOUCH_STICK_MODE"] = ("", "TOUCH_STICK_MODE = INNER_RING"),
                ["TOUCH_RING_MODE"] = ("", "TOUCH_RING_MODE = INNER"),
                ["TOUCH_STICK_AXIS"] = ("", "TOUCH_STICK_AXIS = INVERTED"),
                ["TOUCH_STICK_RADIUS"] = ("", "TOUCH_STICK_RADIUS = 200"),
                ["TOUCH_DEADZONE_INNER"] = ("", "TOUCH_DEADZONE_INNER = 0.2"),
                ["TOUCHPAD_DUAL_STAGE_MODE"] = ("", "TOUCHPAD_DUAL_STAGE_MODE = MAY_SKIP"),
                ["ANGLE_TO_AXIS_DEADZONE_INNER"] = ("", "ANGLE_TO_AXIS_DEADZONE_INNER = 4"),
                ["ANGLE_TO_AXIS_DEADZONE_OUTER"] = ("", "ANGLE_TO_AXIS_DEADZONE_OUTER = 14"),
                ["WIND_STICK_RANGE"] = ("", "WIND_STICK_RANGE = 700"),
                ["WIND_STICK_POWER"] = ("", "WIND_STICK_POWER = 2"),
                ["UNWIND_RATE"] = ("", "UNWIND_RATE = 900"),
                ["MOTION_STICK_MODE"] = ("", "MOTION_STICK_MODE = INNER_RING"),
                ["MOTION_RING_MODE"] = ("", "MOTION_RING_MODE = INNER"),
                ["MOTION_STICK_AXIS"] = ("", "MOTION_STICK_AXIS = INVERTED"),
                ["MOTION_DEADZONE_INNER"] = ("", "MOTION_DEADZONE_INNER = 20"),
                ["MOTION_DEADZONE_OUTER"] = ("", "MOTION_DEADZONE_OUTER = 120"),
                ["LEAN_THRESHOLD"] = ("", "LEAN_THRESHOLD = 20"),
                ["ADAPTIVE_TRIGGER"] = ("", "ADAPTIVE_TRIGGER = OFF"),
                ["LEFT_TRIGGER_EFFECT"] = ("", "LEFT_TRIGGER_EFFECT = RESISTANCE 2 5"),
                ["RIGHT_TRIGGER_EFFECT"] = ("", "RIGHT_TRIGGER_EFFECT = AUTOMATIC 3 8 10"),
                ["LEFT_TRIGGER_OFFSET"] = ("", "LEFT_TRIGGER_OFFSET = 30"),
                ["LEFT_TRIGGER_RANGE"] = ("", "LEFT_TRIGGER_RANGE = 120"),
                ["RIGHT_TRIGGER_OFFSET"] = ("", "RIGHT_TRIGGER_OFFSET = 30"),
                ["RIGHT_TRIGGER_RANGE"] = ("", "RIGHT_TRIGGER_RANGE = 120"),
            };
            foreach (string button in JsmMergeCompiler.ImplementedCommands.Where(name => Info(name).Kind == JsmCommandKind.Button))
            {
                samples.Add(button, (button == "ZLF" ? "ZL_MODE = NO_SKIP" : button == "ZRF" ? "ZR_MODE = NO_SKIP" : "", button + " = Q"));
            }

            string[] implemented = Table.All.Where(command => command.Info.Support == JsmSupport.Implemented)
                .Select(command => command.Info.Name).OrderBy(name => name, StringComparer.Ordinal).ToArray();
            CollectionAssert.AreEqual(implemented, samples.Keys.OrderBy(name => name, StringComparer.Ordinal).ToArray(),
                "every Implemented command needs a sample here");

            foreach (KeyValuePair<string, (string Before, string Line)> sample in samples)
            {
                string without = JsmMergeTestKit.Json(JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), sample.Value.Before).Model)
                    .ToString(Newtonsoft.Json.Formatting.None);
                string with = JsmMergeTestKit.Json(JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(),
                    sample.Value.Before + "\n" + sample.Value.Line).Model).ToString(Newtonsoft.Json.Formatting.None);
                Assert.AreNotEqual(without, with, sample.Key + " did not change the model");
            }
        }

        [TestMethod]
        public void Registry_EveryEntryIsComplete()
        {
            int[] steps = { 11, 12, 13, 14, 15 };
            foreach (JsmCommand command in Table.All)
            {
                JsmCommandInfo info = command.Info;
                Assert.IsFalse(string.IsNullOrWhiteSpace(info.Category), info.Name + " category");
                Assert.IsFalse(string.IsNullOrWhiteSpace(info.Help), info.Name + " help");
                Assert.IsFalse(string.IsNullOrWhiteSpace(info.Example), info.Name + " example");

                switch (info.Support)
                {
                    case JsmSupport.Pending:
                        CollectionAssert.Contains(steps, info.PendingStep, info.Name + " step");
                        Assert.AreEqual("", info.SupportReason, info.Name);
                        break;
                    case JsmSupport.Preserved:
                    case JsmSupport.Ignored:
                        Assert.IsFalse(string.IsNullOrWhiteSpace(info.SupportReason), info.Name + " reason");
                        Assert.AreEqual(0, info.PendingStep, info.Name);
                        break;
                }

                if (info.Kind == JsmCommandKind.Setting && info.ValueKind == JsmValueKind.Enum)
                {
                    Assert.IsTrue(info.EnumValues.Count >= 2, info.Name + " enum values");
                }

                if (info.Kind == JsmCommandKind.Setting)
                {
                    Assert.AreNotEqual(JsmValueKind.None, info.ValueKind, info.Name + " value kind");
                    Assert.IsFalse(string.IsNullOrEmpty(info.Syntax), info.Name + " syntax");
                }

                if (info.Kind == JsmCommandKind.Button)
                {
                    Assert.AreEqual(JsmValueKind.Binding, info.ValueKind, info.Name);
                    Assert.IsTrue(info.Chordable, info.Name);
                }
            }
        }

        [TestMethod]
        public void Registry_CategoriesAreTheDocumentedOnes()
        {
            string[] allowed = { "Gyro", "Calibration", "Sticks", "Triggers", "Timing", "Buttons", "Touchpad", "Output", "Macros", "App", "JSM-CC" };
            foreach (JsmCommand command in Table.All)
            {
                CollectionAssert.Contains(allowed, command.Info.Category, command.Info.Name);
            }

            Assert.IsTrue(Table.All.All(command => command.Info.Kind != JsmCommandKind.Button ||
                command.Info.Category == "Buttons" || command.Info.Category == "JSM-CC"));
        }

        // ---- Specific entries ----------------------------------------------------

        [TestMethod]
        public void Registry_UnchordableCommands()
        {
            string[] mustBeFalse =
            {
                "SIM_PRESS_WINDOW", "TICK_TIME", "GRID_SIZE", "AUTOLOAD", "JSM_DIRECTORY", "HIDE_MINIMIZED", "VIRTUAL_CONTROLLER",
            };
            foreach (string name in mustBeFalse)
            {
                Assert.IsFalse(Info(name).Chordable, name);
            }

            // JSMVariable based commands in main.cpp: JSM creates no modeshift for them either.
            foreach (string name in new[] { "AUTOCONNECT", "RUMBLE", "AUTO_CALIBRATE_GYRO", "LEFT_TRIGGER_OFFSET", "RIGHT_TRIGGER_RANGE" })
            {
                Assert.IsFalse(Info(name).Chordable, name);
            }

            foreach (string name in new[] { "GYRO_SENS", "HOLD_PRESS_TIME", "DBL_PRESS_WINDOW", "STICK_SENS", "E", "GYRO_ON" })
            {
                Assert.IsTrue(Info(name).Chordable, name);
            }
        }

        [TestMethod]
        public void Registry_SideButtonShorthandAndTouchButtons()
        {
            CollectionAssert.AreEqual(new[] { "SL" }, Info("LSL").Aliases.ToArray());
            CollectionAssert.AreEqual(new[] { "SL" }, Info("RSL").Aliases.ToArray());
            CollectionAssert.AreEqual(new[] { "SR" }, Info("LSR").Aliases.ToArray());
            CollectionAssert.AreEqual(new[] { "LSL", "RSL" }, Info("SL").Aliases.ToArray());
            CollectionAssert.AreEqual(new[] { "LSR", "RSR" }, Info("SR").Aliases.ToArray());
            Assert.IsTrue(Table.TryGet("-", out _));
            Assert.IsTrue(Table.TryGet("+", out _));
            Assert.IsFalse(Table.TryGet("MINUS", out _), "the command name is -");
            Assert.IsTrue(Table.TryGet("T25", out _));
            Assert.IsFalse(Table.TryGet("T26", out _));
        }

        [TestMethod]
        public void Registry_LegacyNames()
        {
            string[] legacy = Table.All.Where(command => command.Info.IsLegacy).Select(command => command.Info.Name).OrderBy(name => name).ToArray();

            CollectionAssert.AreEqual(new[] { "STICK_AXIS_X", "STICK_AXIS_Y" }, legacy);
        }

        [TestMethod]
        public void Registry_SupportFollowsTheMappingTables()
        {
            Assert.AreEqual(JsmSupport.Implemented, Info("E").Support);
            Assert.AreEqual(JsmSupport.Implemented, Info("HOLD_PRESS_TIME").Support);
            Assert.AreEqual(JsmSupport.Implemented, Info("RESET_MAPPINGS").Support);
            Assert.AreEqual(0, Info("E").PendingStep);
            Assert.AreEqual(0, Info("LRING").PendingStep);
            Assert.AreEqual(0, Info("LEFT_STICK_AXIS").PendingStep);
            Assert.AreEqual(0, Info("MUP").PendingStep);
            Assert.AreEqual(JsmSupport.Implemented, Info("COUNTER_OS_MOUSE_SPEED").Support);
            Assert.AreEqual(JsmSupport.Implemented, Info("RUMBLE").Support, "the vibration option, relayed through SDL");
            Assert.AreEqual(JsmSupport.Implemented, Info("GYRO_SENS").Support);
            Assert.AreEqual(JsmSupport.Implemented, Info("REAL_WORLD_CALIBRATION").Support);
            Assert.AreEqual(JsmSupport.Implemented, Info("VIRTUAL_CONTROLLER").Support);
            Assert.AreEqual(JsmSupport.Implemented, Info("LIGHT_BAR").Support);
            Assert.AreEqual(JsmSupport.Implemented, Info("LEFT_STICK_MODE").Support);
            Assert.AreEqual(0, Info("LEFT_RING_MODE").PendingStep);
            Assert.AreEqual(0, Info("ZL_MODE").PendingStep);
            Assert.AreEqual(JsmSupport.Implemented, Info("ZL_MODE").Support);
            Assert.AreEqual(JsmSupport.Implemented, Info("TRACKBALL_DECAY").Support);
            Assert.AreEqual(0, Info("T3").PendingStep);
            Assert.AreEqual(JsmSupport.Implemented, Info("TOUCHPAD_MODE").Support, "PS_TOUCHPAD");

            Assert.AreEqual(JsmSupport.Ignored, Info("AUTOLOAD").Support);
            Assert.AreEqual(JsmSupport.Ignored, Info("TICK_TIME").Support);
            Assert.AreEqual(JsmSupport.Ignored, Info("WHITELIST_ADD").Support);
            Assert.AreEqual(JsmSupport.Ignored, Info("TELEMETRY_PORT").Support);
            Assert.AreEqual(JsmSupport.Ignored, Info("IGNORE_GYRO_DEVICES").Support);
            Assert.AreEqual(JsmSupport.Implemented, Info("MOTION_STICK_MODE").Support);
            Assert.AreEqual(JsmSupport.Implemented, Info("TUP").Support);
            Assert.AreEqual(JsmSupport.Implemented, Info("LMINI").Support);
            Assert.AreEqual(JsmSupport.Implemented, Info("ADAPTIVE_TRIGGER").Support);
            Assert.AreEqual(JsmSupport.Preserved, Info("CALIBRATE_TRIGGERS").Support);

            StringAssert.Contains(Info("TICK_TIME").SupportReason, "Polling Rate panel");
            StringAssert.Contains(Info("WHITELIST_SHOW").SupportReason, "HidHide");
            StringAssert.Contains(Info("TELEMETRY_ENABLED").SupportReason, "live curve");
        }

        [TestMethod]
        public void Registry_ButtonsMatchTheLineParserButtonList()
        {
            foreach (string name in JsmKeyNames.ButtonCommandNames)
            {
                Assert.IsTrue(Table.TryGet(name, out JsmCommand command), name);
                Assert.AreEqual(JsmCommandKind.Button, command.Info.Kind, name);
            }

            foreach (string name in JsmKeyNames.MacroCommandNames)
            {
                Assert.IsTrue(Table.TryGet(name, out JsmCommand command), name);
                Assert.AreEqual(JsmCommandKind.Macro, command.Info.Kind, name);
            }
        }

        [TestMethod]
        public void Registry_DefaultsAndEnumValuesFollowJsm()
        {
            Assert.AreEqual("150", Info("HOLD_PRESS_TIME").DefaultText);
            Assert.AreEqual("80", Info("TURBO_PERIOD").DefaultText);
            Assert.AreEqual("50", Info("SIM_PRESS_WINDOW").DefaultText);
            Assert.AreEqual("40", Info("REAL_WORLD_CALIBRATION").DefaultText);
            Assert.AreEqual("360", Info("STICK_SENS").DefaultText);
            Assert.AreEqual("0.15", Info("LEFT_STICK_DEADZONE_INNER").DefaultText);
            Assert.AreEqual("OUTER", Info("LEFT_RING_MODE").DefaultText);
            Assert.AreEqual("NO_MOUSE", Info("LEFT_STICK_MODE").DefaultText);
            Assert.AreEqual("LOCAL", Info("GYRO_SPACE").DefaultText);
            Assert.AreEqual("xFFFFFF", Info("LIGHT_BAR").DefaultText);
            Assert.AreEqual("2 1", Info("GRID_SIZE").DefaultText);
            Assert.AreEqual("ms", Info("HOLD_PRESS_TIME").Unit);
            CollectionAssert.AreEqual(new[] { "OUTER", "INNER" }, Info("LEFT_RING_MODE").EnumValues.ToArray());
            CollectionAssert.AreEqual(new[] { "NONE", "XBOX", "DS4" }, Info("VIRTUAL_CONTROLLER").EnumValues.ToArray());
            CollectionAssert.Contains(Info("LEFT_STICK_MODE").EnumValues.ToArray(), "HYBRID_AIM");
            Assert.AreEqual(JsmValueKind.TriggerMode, Info("ZL_MODE").ValueKind);
            Assert.AreEqual(JsmValueKind.FlickSnap, Info("FLICK_SNAP_MODE").ValueKind);
            Assert.AreEqual(JsmValueKind.GyroButton, Info("GYRO_ON").ValueKind);
            Assert.AreEqual(JsmValueKind.AxisSignPair, Info("LEFT_STICK_AXIS").ValueKind);
            Assert.AreEqual(JsmValueKind.Color, Info("LIGHT_BAR").ValueKind);
            Assert.AreEqual(JsmValueKind.Switch, Info("RUMBLE").ValueKind);
        }

        // ---- Lookup ----------------------------------------------------------

        [TestMethod]
        public void Lookup_IsCaseSensitive_ButCanIgnoreCase()
        {
            Assert.IsTrue(Table.TryGet("GYRO_SENS", out _));
            Assert.IsFalse(Table.TryGet("gyro_sens", out _));
            Assert.IsFalse(Table.TryGet(null, out _));
            Assert.IsTrue(Table.TryGetIgnoringCase("gyro_sens", out JsmCommand command));
            Assert.AreEqual("GYRO_SENS", command.Info.Name);
        }

        [TestMethod]
        public void NearestNames_ProposesCloseNames()
        {
            CollectionAssert.Contains(Table.NearestNames("GYRO_SENSE", 5).ToArray(), "GYRO_SENS");
            CollectionAssert.Contains(Table.NearestNames("HOLD_PRES_TIME", 5).ToArray(), "HOLD_PRESS_TIME");
            Assert.IsTrue(Table.NearestNames("GYRO_SENSE", 3).Count() <= 3);
            Assert.AreEqual(0, Table.NearestNames("", 5).Count());
            Assert.AreEqual(0, Table.NearestNames("QQQQQQQQQQQQQQ", 5).Count());
        }

        // ---- Buttons ----------------------------------------------------------

        [TestMethod]
        public void Buttons_NamesRoundTrip()
        {
            Assert.AreEqual("-", JsmButtons.NameOf(JsmButton.MINUS));
            Assert.AreEqual("+", JsmButtons.NameOf(JsmButton.PLUS));
            Assert.AreEqual("ZLF", JsmButtons.NameOf(JsmButton.ZLF));
            Assert.IsTrue(JsmButtons.TryParse("-", out JsmButton minus));
            Assert.AreEqual(JsmButton.MINUS, minus);
            Assert.IsFalse(JsmButtons.TryParse("NONE", out _));
            Assert.IsFalse(JsmButtons.TryParse("SL", out _));
            Assert.IsFalse(JsmButtons.TryParse("MINUS", out _));
            Assert.IsTrue(JsmButtons.IsTouchStick(JsmButton.TRING));
            Assert.IsFalse(JsmButtons.IsTouchStick(JsmButton.T1));

            foreach (JsmButton button in Enum.GetValues<JsmButton>().Where(item => item != JsmButton.NONE))
            {
                Assert.IsTrue(Table.TryGet(JsmButtons.NameOf(button), out JsmCommand command), button.ToString());
                Assert.AreEqual(JsmCommandKind.Button, command.Info.Kind);
            }
        }

        [TestMethod]
        public void Chord_HasAKindAndAButton()
        {
            Assert.AreEqual(JsmChordKind.None, JsmChord.None.Kind);
            JsmChord chord = new JsmChord(JsmChordKind.Chord, JsmButton.L);
            Assert.AreEqual(JsmButton.L, chord.Button);
            Assert.AreEqual("Chord L", chord.ToString());
        }

        // ---- The command base class --------------------------------------------

        [TestMethod]
        public void Command_DefaultsAreSafe()
        {
            Assert.IsTrue(Table.TryGet("GYRO_SENS", out JsmCommand command));

            JsmReadResult read = command.Read(null, JsmChord.None);
            Assert.AreEqual(JsmReadKind.UiOnly, read.Kind);
            Assert.AreEqual("no projection yet", read.Reason);
            Assert.IsFalse(read.AffectsFeel);

            command.Write(new JsmMergeContext(), JsmChord.None, null);
            command.Apply(new JsmScriptState(), JsmChord.None, null, null);
            Assert.AreEqual(0, command.CompleteValue(new JsmCompletionContext("")).Count());
            Assert.AreEqual(JsmReadKind.Default, JsmReadResult.Default.Kind);
            Assert.AreEqual(JsmReadKind.Exact, JsmReadResult.Exact(JsmValue.FromFloat("1", 1)).Kind);
            Assert.ThrowsExactly<ArgumentNullException>(() => JsmReadResult.Exact(null));
        }

        [TestMethod]
        public void TryParse_FloatXY()
        {
            Assert.IsTrue(Table.TryGet("GYRO_SENS", out JsmCommand command));
            JsmParseContext context = new JsmParseContext(10);

            Assert.IsTrue(command.TryParse("2 3", context, out JsmValue value));
            Assert.AreEqual(JsmValueKind.FloatXY, value.Kind);
            Assert.AreEqual(2, value.X, 1e-9);
            Assert.AreEqual(3, value.Y, 1e-9);
            Assert.AreEqual(0, context.Diagnostics.Count);

            Assert.IsFalse(command.TryParse("abc", context, out value));
            Assert.IsNull(value);
            Assert.AreEqual(JsmDiagnosticCodes.ExpectedNumber, context.Diagnostics[0].Code);
            Assert.AreEqual(10, context.Diagnostics[0].Span.Start, "spans are columns of the line");
        }

        [TestMethod]
        public void TryParse_EachValueKind()
        {
            JsmParseContext context = new JsmParseContext();
            JsmValue value;

            Assert.IsTrue(Table.TryGet("HOLD_PRESS_TIME", out JsmCommand holdPress));
            Assert.IsTrue(holdPress.TryParse("200", context, out value));
            Assert.AreEqual(200, value.X, 1e-9);

            Assert.IsTrue(Table.TryGet("RUMBLE", out JsmCommand rumble));
            Assert.IsTrue(rumble.TryParse("OFF", context, out value));
            Assert.IsFalse(value.IsOn);
            Assert.IsFalse(rumble.TryParse("off", context, out value));

            Assert.IsTrue(Table.TryGet("LEFT_STICK_MODE", out JsmCommand stickMode));
            Assert.IsTrue(stickMode.TryParse("FLICK", context, out value));
            Assert.AreEqual("FLICK", value.Name);
            Assert.IsFalse(stickMode.TryParse("FLICKY", context, out value));

            Assert.IsTrue(Table.TryGet("ZL_MODE", out JsmCommand triggerMode));
            Assert.IsTrue(triggerMode.TryParse("PS_L2", context, out value));

            Assert.IsTrue(Table.TryGet("FLICK_SNAP_MODE", out JsmCommand snap));
            Assert.IsTrue(snap.TryParse("FOUR", context, out value));
            Assert.AreEqual(4, value.X, 1e-9);

            Assert.IsTrue(Table.TryGet("LEFT_STICK_AXIS", out JsmCommand axis));
            Assert.IsTrue(axis.TryParse("INVERTED STANDARD", context, out value));
            Assert.AreEqual(-1, value.Axis.First);

            Assert.IsTrue(Table.TryGet("GYRO_ON", out JsmCommand gyroOn));
            Assert.IsTrue(gyroOn.TryParse("NONE\\", context, out value));
            Assert.IsTrue(value.GyroButton.NoneWithBackslash);

            Assert.IsTrue(Table.TryGet("LIGHT_BAR", out JsmCommand lightBar));
            Assert.IsTrue(lightBar.TryParse("xFF0000", context, out value));
            Assert.AreEqual(255, value.Color.Red);

            Assert.IsTrue(Table.TryGet("JSM_DIRECTORY", out JsmCommand directory));
            Assert.IsTrue(directory.TryParse("C:/JSM", context, out value));
            Assert.AreEqual("C:/JSM", value.Name);

            Assert.IsTrue(Table.TryGet("IGNORE_GYRO_DEVICES", out JsmCommand devices));
            Assert.IsTrue(devices.TryParse("0x054c:0x0ce6", context, out value));
        }

        [TestMethod]
        public void TryParse_Binding_ShiftsDiagnosticsToTheLine()
        {
            Assert.IsTrue(Table.TryGet("E", out JsmCommand button));
            JsmParseContext context = new JsmParseContext(4);

            Assert.IsTrue(button.TryParse("R E", context, out JsmValue value));
            CollectionAssert.AreEqual(new[] { "None|R|TapPress", "None|E|HoldPress" }, JsmTestHelpers.Describe(value.Binding));

            Assert.IsFalse(button.TryParse("A/", context, out value));
            Assert.AreEqual(JsmDiagnosticCodes.ReleaseNeedsActionModifier, context.Diagnostics[0].Code);
            Assert.AreEqual(4 + 1, context.Diagnostics[0].Span.Start);
        }

        [TestMethod]
        public void TryParse_NeverThrows()
        {
            Random random = new Random(JsmTestHelpers.FuzzSeed + 7);
            JsmCommand[] commands = Table.All.ToArray();
            const string alphabet = "AZaz09 .+-!^\\/'_\"@:#=,xX\t";
            for (int i = 0; i < 4000; i++)
            {
                char[] chars = new char[random.Next(0, 16)];
                for (int c = 0; c < chars.Length; c++) chars[c] = alphabet[random.Next(alphabet.Length)];

                JsmCommand command = commands[random.Next(commands.Length)];
                command.TryParse(new string(chars), new JsmParseContext(random.Next(0, 5)), out _);
            }

            commands[0].TryParse(null, null, out _);
        }
    }
}
