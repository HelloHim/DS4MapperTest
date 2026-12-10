using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace DS4MapperTest.Jsm.Sync
{
    // The way JSM_custom_curve's own editor lays a config out: the three required lines first, then every other line in a fixed
    // section under a "# " heading, whatever order it was typed in. A line for line port of the JSM_GUI app's
    //   src/utils/config.ts            ensureHeaderLines
    //   src/utils/configSerializer.ts  parseConfigText, serializeConfig (classify, the section and keymap orders, the stick and touch sorts)
    //   src/constants/configKeys.ts and src/keymap/schema.ts for the key and button names it sorts by
    // of https://github.com/evan1mclean/JSM_custom_curve (commit 0ace2daec59816d35e2859dcf2b2fc27d5958863). The GUI runs it on every
    // Apply (hooks/useProfileLibrary.ts applyConfig: ensureHeaderLines, then serializeConfig(parseConfigText(...))), so the text comes
    // back in this layout. Full line comments are not kept, as there; a comment after a value is.
    internal static class JsmccLayout
    {
        // ---- configKeys.ts ---------------------------------------------------------------------------------

        private static readonly string[] GyroBehaviorKeys =
        {
            "GYRO_SPACE", "GYRO_AXIS_X", "GYRO_AXIS_Y", "TICK_TIME", "IGNORE_GYRO_DEVICES", "COUNTER_OS_MOUSE_SPEED",
        };

        private static readonly string[] NoiseKeys =
        {
            "GYRO_CUTOFF_SPEED", "GYRO_CUTOFF_RECOVERY", "GYRO_SMOOTH_TIME", "GYRO_SMOOTH_THRESHOLD", "GYRO_SMOOTHING_DECAY", "ONE_EURO_FILTER",
            "ONE_EURO_MIN_CUTOFF", "ONE_EURO_SPEED_COEFF", "GYRO_ANGLE_SNAP", "GYRO_ANGLE_SNAP_EASE", "DECEL_BRAKE_STRENGTH", "DECEL_BRAKE_THRESHOLD",
        };

        private static readonly string[] SensitivityKeys =
        {
            "GYRO_SENS", "ROLL_CONTRIBUTION", "MIN_GYRO_SENS", "MAX_GYRO_SENS", "MIN_GYRO_THRESHOLD", "MAX_GYRO_THRESHOLD", "ACCEL_CURVE",
            "ACCEL_NATURAL_VHALF", "ACCEL_POWER_VREF", "ACCEL_POWER_EXPONENT", "ACCEL_SIGMOID_MID", "ACCEL_SIGMOID_WIDTH", "ACCEL_JUMP_TAU",
            "IN_GAME_SENS", "REAL_WORLD_CALIBRATION",
        };

        private static readonly string[] TimingKeys =
        {
            "HOLD_PRESS_TIME", "DBL_PRESS_WINDOW", "SIM_PRESS_WINDOW", "TRIGGER_THRESHOLD", "LIGHT_BAR",
        };

        private static readonly string[] TouchpadKeys = { "TOUCHPAD_MODE", "GRID_SIZE", "TOUCHPAD_SENS" };

        private static readonly string[] StickKeys =
        {
            "STICK_DEADZONE_INNER", "STICK_DEADZONE_OUTER", "LEFT_STICK_DEADZONE_INNER", "LEFT_STICK_DEADZONE_OUTER", "RIGHT_STICK_DEADZONE_INNER",
            "RIGHT_STICK_DEADZONE_OUTER", "LEFT_STICK_MODE", "RIGHT_STICK_MODE", "LEFT_RING_MODE", "RIGHT_RING_MODE", "STICK_SENS", "STICK_POWER",
            "STICK_ACCELERATION_RATE", "STICK_ACCELERATION_CAP", "FLICK_TIME", "FLICK_TIME_EXPONENT", "FLICK_SNAP_MODE", "FLICK_SNAP_STRENGTH",
            "FLICK_DEADZONE_ANGLE", "MOUSE_RING_RADIUS", "SCROLL_SENS",
        };

        private static readonly string[] BindingSpecialKeys =
        {
            "GYRO_OFF", "GYRO_ON", "GYRO_OFF_ALL", "GYRO_ON_ALL", "GYRO_INVERT", "GYRO_INV_X", "GYRO_INV_Y", "GYRO_TRACKBALL", "GYRO_TRACK_X", "GYRO_TRACK_Y",
        };

        // ---- schema.ts: the buttons of each group, in the order the file lists them -----------------------------

        private static readonly string[] FaceButtons = { "N", "E", "S", "W" };
        private static readonly string[] DPadButtons = { "UP", "RIGHT", "DOWN", "LEFT" };
        private static readonly string[] BumperButtons = { "L", "R" };
        private static readonly string[] MiniButtons = { "LMINI", "RMINI" };
        private static readonly string[] TriggerButtons = { "ZL", "ZLF", "ZR", "ZRF" };
        private static readonly string[] CenterButtons = { "+", "-", "MIC", "HOME" };
        private static readonly string[] PaddleButtons = { "LSL", "RSR", "LSR", "RSL" };
        private static readonly string[] TouchButtons = { "TOUCH", "CAPTURE" };
        private static readonly string[] LeftStickButtons = { "LUP", "LDOWN", "LLEFT", "LRIGHT", "L3", "LRING", "LTOUCH" };
        private static readonly string[] RightStickButtons = { "RUP", "RDOWN", "RLEFT", "RRIGHT", "R3", "RRING", "RTOUCH" };
        private static readonly string[] MiscButtons = { "MISC1", "MISC2", "MISC3", "MISC4", "MISC5", "MISC6" };

        // ---- config.ts -------------------------------------------------------------------------------------------

        private static readonly (Regex Pattern, string Value)[] RequiredHeaderLines =
        {
            (new Regex(@"^RESET_MAPPINGS\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant), "RESET_MAPPINGS"),
            (new Regex(@"^TELEMETRY_ENABLED\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant), "TELEMETRY_ENABLED = ON"),
            (new Regex(@"^TELEMETRY_PORT\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant), "TELEMETRY_PORT = 8974"),
        };

        // The lines of the "# Required Settings" block, as written.
        internal static IReadOnlyList<string> RequiredLines => RequiredHeaderLines.Select(entry => entry.Value).ToArray();

        // ensureHeaderLines: the required lines first (written again if they were there), then the rest.
        internal static string EnsureHeaderLines(string text)
        {
            string[] lines = SplitLines(text);
            List<string> remaining = new List<string>();
            foreach (string line in lines)
            {
                string trimmed = line.Trim();
                if (trimmed.Length == 0)
                {
                    remaining.Add(line);
                    continue;
                }

                if (RequiredHeaderLines.Any(entry => entry.Pattern.IsMatch(trimmed))) continue;
                remaining.Add(line);
            }

            string header = string.Join("\n", RequiredHeaderLines.Select(entry => entry.Value));
            string rest = string.Join("\n", remaining).TrimStart();
            return rest.Length > 0 ? header + "\n" + rest : header;
        }

        // What Apply does in the GUI: ensureHeaderLines, then serializeConfig(parseConfigText(...)). Lines end in CRLF here, as the editor's do.
        internal static string Normalise(string text)
        {
            return Serialise(Parse(EnsureHeaderLines(text ?? string.Empty))).Replace("\n", "\r\n") + "\r\n";
        }

        // ---- configSerializer.ts ---------------------------------------------------------------------------------

        // VirtualController is the one section JSM_custom_curve's editor does not have (see Classify).
        private enum Section { GyroBehavior, Noise, Sensitivity, Keymap, Touchpad, Sticks, Custom, VirtualController }

        private enum Keymap { Global, Face, DPad, Bumpers, Triggers, Center, Paddles, Touch, StickButtons, Extra, Misc }

        private sealed class ParsedLine
        {
            public string Line;
            public Keymap? Subsection;
        }

        private sealed class ParsedConfig
        {
            public readonly Dictionary<Section, List<ParsedLine>> Sections = Enum.GetValues(typeof(Section)).Cast<Section>()
                .ToDictionary(section => section, section => new List<ParsedLine>());

            public readonly List<ParsedLine> Directives = new List<ParsedLine>();
        }

        private static readonly Dictionary<Section, string> SectionHeaders = new Dictionary<Section, string>
        {
            [Section.GyroBehavior] = "# Gyro Behavior",
            [Section.Noise] = "# Noise & Steadying",
            [Section.Sensitivity] = "# Sensitivity",
            [Section.Keymap] = "# Keymap",
            [Section.Touchpad] = "# Touchpad",
            [Section.Sticks] = "# Sticks",
            [Section.Custom] = "# Custom",
            [Section.VirtualController] = "# Virtual Controller",
        };

        private static readonly Dictionary<Keymap, string> KeymapHeaders = new Dictionary<Keymap, string>
        {
            [Keymap.Global] = "# Global",
            [Keymap.Face] = "# Face Buttons",
            [Keymap.DPad] = "# D-pad",
            [Keymap.Bumpers] = "# Bumpers",
            [Keymap.Triggers] = "# Triggers",
            [Keymap.Center] = "# Center buttons",
            [Keymap.Paddles] = "# Paddles",
            [Keymap.Touch] = "# Touchpad",
            [Keymap.StickButtons] = "# Stick bindings",
            [Keymap.Extra] = "# Extra buttons",
            [Keymap.Misc] = "# Misc keymap",
        };

        private static readonly Section[] SectionOrder =
        {
            Section.VirtualController, Section.GyroBehavior, Section.Noise, Section.Sensitivity, Section.Keymap, Section.Touchpad, Section.Sticks, Section.Custom,
        };

        private static readonly Keymap[] KeymapOrder =
        {
            Keymap.Global, Keymap.Face, Keymap.DPad, Keymap.Bumpers, Keymap.Triggers, Keymap.Center, Keymap.Paddles, Keymap.Touch,
            Keymap.StickButtons, Keymap.Extra, Keymap.Misc,
        };

        private static readonly (string[] Commands, Keymap Subsection)[] ButtonToSubsection =
        {
            (FaceButtons, Keymap.Face),
            (DPadButtons, Keymap.DPad),
            (BumperButtons.Concat(MiniButtons).ToArray(), Keymap.Bumpers),
            (TriggerButtons, Keymap.Triggers),
            (CenterButtons, Keymap.Center),
            (PaddleButtons, Keymap.Paddles),
            (TouchButtons, Keymap.Touch),
            (LeftStickButtons.Concat(RightStickButtons).ToArray(), Keymap.StickButtons),
            (MiscButtons, Keymap.Extra),
        };

        private static readonly HashSet<string> SpecialBindCommands = new HashSet<string>(BindingSpecialKeys.Select(key => key.ToUpperInvariant()), StringComparer.Ordinal);

        private static readonly Regex TouchToken = new Regex(@"^T\d+$", RegexOptions.CultureInvariant);
        private static readonly Regex TouchTokenAnyCase = new Regex(@"^T\d+$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private static string[] SplitLines(string text) => Regex.Split(text ?? string.Empty, "\r?\n");

        // normalizeLine
        internal static string NormaliseLine(string line)
        {
            string trimmed = line.Trim();
            string[] parts = trimmed.Split('=');
            if (parts.Length < 2) return trimmed;
            string left = parts[0].Trim();
            string right = string.Join("=", parts.Skip(1)).Trim();
            return left + " = " + right;
        }

        // isDirectiveKey
        private static bool IsDirectiveKey(string key)
        {
            string upper = key.ToUpperInvariant();
            if (upper == "RESET_MAPPINGS") return true;
            if (upper == "TELEMETRY" || upper == "TELEMETRY_ENABLE" || upper == "TELEMETRY_ENABLED") return true;
            return upper.StartsWith("TELEMETRY_", StringComparison.Ordinal);
        }

        // classifyButton
        private static Keymap ClassifyButton(string command)
        {
            if (string.IsNullOrEmpty(command)) return Keymap.Misc;
            string upper = command.ToUpperInvariant();
            foreach ((string[] commands, Keymap subsection) in ButtonToSubsection)
            {
                if (commands.Contains(upper, StringComparer.Ordinal)) return subsection;
            }

            return TouchToken.IsMatch(upper) ? Keymap.Touch : Keymap.Misc;
        }

        private static bool IsKnownKey(string key, string[] candidates)
        {
            string upper = key.ToUpperInvariant();
            return candidates.Any(candidate => candidate.ToUpperInvariant() == upper);
        }

        // classify
        private static (Section Section, Keymap? Subsection) Classify(string rawKey, string value)
        {
            string key = rawKey.Trim().ToUpperInvariant();

            // The one difference from JSM_custom_curve's editor, which files this under "# Custom", after the bindings: JoyShockMapper
            // refuses a gamepad output (X_A, DS_CROSS, ...) written before the VIRTUAL_CONTROLLER line, so it goes first.
            if (key == "VIRTUAL_CONTROLLER") return (Section.VirtualController, null);
            if (IsKnownKey(key, GyroBehaviorKeys) || key == "IN_GAME_SENS" || key == "REAL_WORLD_CALIBRATION") return (Section.GyroBehavior, null);
            if (key == "TRIGGER_THRESHOLD") return (Section.Keymap, Keymap.Triggers);
            if (key == "ADAPTIVE_TRIGGER" || key == "ZL_MODE" || key == "ZR_MODE") return (Section.Keymap, Keymap.Triggers);
            if (IsKnownKey(key, TimingKeys)) return (Section.Keymap, Keymap.Global);
            if (IsKnownKey(key, NoiseKeys)) return (Section.Noise, null);
            if (IsKnownKey(key, SensitivityKeys)) return (Section.Sensitivity, null);

            // A mode shift prefix such as "W,GYRO_SENS", or a combination.
            string[] keyTokens = key.Split(',').Select(part => part.Trim()).ToArray();
            if (keyTokens.Length > 1)
            {
                string lastToken = keyTokens[keyTokens.Length - 1];
                string lastBase = lastToken.Contains('+') ? lastToken.Split('+').Last() : lastToken;
                if (IsKnownKey(lastBase, SensitivityKeys)) return (Section.Sensitivity, null);
            }

            string[] plusSplit = key.Contains('+') ? key.Split('+').Select(part => part.Trim()).ToArray() : Array.Empty<string>();
            if (plusSplit.Length > 1 && IsKnownKey(plusSplit[plusSplit.Length - 1], SensitivityKeys)) return (Section.Sensitivity, null);

            if (IsKnownKey(key, TouchpadKeys)) return (Section.Keymap, Keymap.Touch);
            if (IsKnownKey(key, StickKeys)) return (Section.Sticks, null);

            // Special binds keyed by command: grouped by the first button token of the value.
            if (SpecialBindCommands.Contains(key))
            {
                string firstToken = Regex.Split(value.Trim(), @"\s+")[0];
                return firstToken.Length > 0 ? (Section.Keymap, ClassifyButton(firstToken)) : (Section.Keymap, Keymap.Misc);
            }

            Keymap direct = ClassifyButton(key);
            if (direct != Keymap.Misc) return (Section.Keymap, direct);

            // Keymap bindings by combination (L3,S or SHIFT+S or UP*RIGHT).
            if (key.Contains(',') || key.Contains('*') || (key.Contains('+') && key.Length > 1))
            {
                string[] parts = Regex.Split(key, "[,+*]").Select(part => part.Trim()).Where(part => part.Length > 0).ToArray();
                string button = parts.Length > 0 ? parts[parts.Length - 1] : null;
                return (Section.Keymap, ClassifyButton(button));
            }

            return (Section.Custom, null);
        }

        // parseConfigText
        private static ParsedConfig Parse(string text)
        {
            ParsedConfig parsed = new ParsedConfig();
            HashSet<string> seenDirectives = new HashSet<string>(StringComparer.Ordinal);
            List<ParsedLine> trailingCustom = new List<ParsedLine>();

            foreach (string line in SplitLines(text).Select(item => item.Trim()).Where(item => item.Length > 0))
            {
                string normalised = NormaliseLine(line);
                string[] split = normalised.Split('=');
                string rawKey = split[0];
                string[] rest = split.Skip(1).ToArray();
                string keyOnly = rawKey.Trim();

                if (keyOnly.Length == 0) continue;
                if (keyOnly.StartsWith("#", StringComparison.Ordinal)) continue;
                if (IsDirectiveKey(keyOnly))
                {
                    string upper = keyOnly.ToUpperInvariant();
                    if (seenDirectives.Add(upper)) parsed.Directives.Add(new ParsedLine { Line = normalised });
                    continue;
                }

                if (rest.Length == 0)
                {
                    string upper = keyOnly.ToUpperInvariant();
                    if (upper == "CLEAR") trailingCustom.Add(new ParsedLine { Line = normalised });
                    else if (IsKnownKey(upper, GyroBehaviorKeys)) parsed.Sections[Section.GyroBehavior].Add(new ParsedLine { Line = normalised });
                    else if (IsKnownKey(upper, NoiseKeys)) parsed.Sections[Section.Noise].Add(new ParsedLine { Line = normalised });
                    else parsed.Sections[Section.Custom].Add(new ParsedLine { Line = normalised });
                    continue;
                }

                string value = string.Join("=", rest).Trim();
                (Section section, Keymap? subsection) = Classify(rawKey, value);
                parsed.Sections[section].Add(new ParsedLine { Line = normalised, Subsection = subsection });
            }

            if (trailingCustom.Count > 0) parsed.Sections[Section.Custom].AddRange(trailingCustom);
            return parsed;
        }

        private const long NoRank = 9007199254740991L;

        private static readonly Regex OwnTimingLine = new Regex(@"^\s*([^,=\s+*]+)\s*,\s*(HOLD_PRESS_TIME|TURBO_PERIOD)\s*=", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        // "S,HOLD_PRESS_TIME = 300" and "S,TURBO_PERIOD = 40" are the time of the binding "S = ...": the lines go right below it (or
        // below the "S,X = ..." chord lines when S has only those). A line with no binding of its button stays where it is.
        private static void PlaceOwnTimingLines(List<string> output)
        {
            for (int i = 0; i < output.Count; i++)
            {
                Match timing = OwnTimingLine.Match(output[i]);
                if (!timing.Success) continue;
                string button = timing.Groups[1].Value;

                int target = -1;
                for (int j = 0; j < output.Count; j++)
                {
                    if (j == i || OwnTimingLine.IsMatch(output[j]) || !output[j].Contains("=") || output[j].TrimStart().StartsWith("#")) continue;
                    string left = output[j].Split('=')[0].Trim();
                    if (string.Equals(left, button, StringComparison.OrdinalIgnoreCase)) target = j;
                    else if (target < 0 && left.StartsWith(button + ",", StringComparison.OrdinalIgnoreCase)) target = j;
                }

                if (target < 0) continue;
                string line = output[i];
                output.RemoveAt(i);
                if (target > i) target--;
                int at = target + 1;
                while (at < output.Count && OwnTimingLine.Match(output[at]) is Match next && next.Success &&
                    string.Equals(next.Groups[1].Value, button, StringComparison.OrdinalIgnoreCase))
                {
                    at++;
                }

                output.Insert(at, line);

                // A line moved up leaves the unread lines where they were; one moved down leaves the next unread one in its place.
                if (at > i) i--;
            }
        }

        // serializeConfig, with "\n" line ends as there
        private static string Serialise(ParsedConfig parsed)
        {
            List<string> output = new List<string>();
            List<string> miscKeymapLines = new List<string>();

            if (parsed.Directives.Count > 0)
            {
                output.Add("# Required Settings");
                output.AddRange(parsed.Directives.Select(directive => directive.Line));
                output.Add(string.Empty);
            }

            foreach (Section sectionKey in SectionOrder)
            {
                List<ParsedLine> entries = parsed.Sections[sectionKey];
                if (entries.Count == 0) continue;

                if (sectionKey == Section.Keymap)
                {
                    // No top-level keymap header; the subsections are written directly.
                    Dictionary<string, int> stickOrder = new Dictionary<string, int>(StringComparer.Ordinal);
                    LeftStickButtons.Concat(RightStickButtons).Select((button, index) => (button, index)).ToList()
                        .ForEach(pair => stickOrder[pair.button.ToUpperInvariant()] = pair.index);

                    long ResolveStickRank(string line)
                    {
                        string left = line.Split('=')[0].Trim();
                        string keyPart = left.Contains(',') || left.Contains('+') || left.Contains('*')
                            ? Regex.Split(left, "[,+*]").Where(part => part.Length > 0).LastOrDefault() ?? left
                            : left;
                        return stickOrder.TryGetValue(keyPart.ToUpperInvariant(), out int rank) ? rank : NoRank;
                    }

                    Dictionary<string, int> touchPriority = new Dictionary<string, int>(StringComparer.Ordinal)
                    {
                        ["TOUCHPAD_MODE"] = 0, ["GRID_SIZE"] = 1, ["TOUCHPAD_SENS"] = 2, ["TOUCH"] = 3, ["CAPTURE"] = 4,
                    };

                    long TouchRank(string line)
                    {
                        string[] sides = line.Split('=');
                        string lhsRaw = sides[0];
                        string rhsRaw = sides.Length > 1 ? sides[1] : string.Empty;
                        string[] lhsTokens = Regex.Split(lhsRaw, "[,+*]").Select(token => token.Trim()).Where(token => token.Length > 0).ToArray();
                        string[] rhsTokens = Regex.Split(rhsRaw, @"\s+").Select(token => token.Trim()).Where(token => token.Length > 0).ToArray();
                        string firstTouchToken = lhsTokens.Concat(rhsTokens).FirstOrDefault(token => TouchTokenAnyCase.IsMatch(token)) ?? string.Empty;

                        // The first touch token (T1, T2, ...) when there is one.
                        if (firstTouchToken.Length > 0)
                        {
                            Match match = Regex.Match(firstTouchToken, @"^T(\d+)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
                            if (match.Success) return 100 + long.Parse(match.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
                        }

                        // Otherwise the explicit priority (mode, grid, sens, touch, capture).
                        string keyPart = lhsTokens.Length > 0 ? lhsTokens[lhsTokens.Length - 1] : lhsRaw.Trim();
                        return touchPriority.TryGetValue(keyPart.ToUpperInvariant(), out int priority) ? priority : NoRank;
                    }

                    foreach (Keymap sub in KeymapOrder)
                    {
                        IEnumerable<string> subLines = entries.Where(entry => (entry.Subsection ?? Keymap.Misc) == sub).Select(entry => entry.Line);
                        if (sub == Keymap.StickButtons)
                        {
                            subLines = subLines.OrderBy(ResolveStickRank);
                        }
                        else if (sub == Keymap.Touch)
                        {
                            subLines = subLines
                                .OrderBy(line => SpecialBindCommands.Contains(line.Split('=')[0].Trim().ToUpperInvariant()) ? 0 : 1)
                                .ThenBy(TouchRank);
                        }

                        List<string> block = subLines.ToList();
                        if (block.Count == 0) continue;
                        if (sub == Keymap.Misc)
                        {
                            miscKeymapLines.AddRange(block);
                        }
                        else
                        {
                            output.Add(KeymapHeaders[sub]);
                            output.AddRange(block);
                            output.Add(string.Empty);
                        }
                    }

                    continue;
                }

                List<string> lines = entries.Select(entry => entry.Line).ToList();
                if (sectionKey == Section.Sticks)
                {
                    string[] defaultsOrder =
                    {
                        "STICK_DEADZONE_INNER", "STICK_DEADZONE_OUTER", "STICK_SENS", "STICK_POWER", "STICK_ACCELERATION_RATE", "STICK_ACCELERATION_CAP",
                        "MOUSE_RING_RADIUS", "SCROLL_SENS", "FLICK_TIME", "FLICK_TIME_EXPONENT", "FLICK_SNAP_MODE", "FLICK_SNAP_STRENGTH", "FLICK_DEADZONE_ANGLE",
                    };
                    string[] leftOrder = { "LEFT_STICK_DEADZONE_INNER", "LEFT_STICK_DEADZONE_OUTER", "LEFT_STICK_MODE", "LEFT_RING_MODE" };
                    string[] rightOrder = { "RIGHT_STICK_DEADZONE_INNER", "RIGHT_STICK_DEADZONE_OUTER", "RIGHT_STICK_MODE", "RIGHT_RING_MODE" };

                    int Rank(string line)
                    {
                        string keyPart = line.Split('=')[0].Trim().ToUpperInvariant();
                        int d = Array.IndexOf(defaultsOrder, keyPart);
                        if (d >= 0) return d;
                        int l = Array.IndexOf(leftOrder, keyPart);
                        if (l >= 0) return 100 + l;
                        int r = Array.IndexOf(rightOrder, keyPart);
                        if (r >= 0) return 200 + r;
                        return 1000;
                    }

                    lines = lines.OrderBy(Rank).ToList();
                }

                output.Add(SectionHeaders[sectionKey]);
                output.AddRange(lines);
                output.Add(string.Empty);
            }

            if (miscKeymapLines.Count > 0)
            {
                output.Add(KeymapHeaders[Keymap.Misc]);
                output.AddRange(miscKeymapLines);
                output.Add(string.Empty);
            }

            PlaceOwnTimingLines(output);

            // Trailing blank lines go.
            while (output.Count > 0 && output[output.Count - 1].Trim().Length == 0) output.RemoveAt(output.Count - 1);
            return string.Join("\n", output);
        }
    }
}
