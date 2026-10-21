using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Document;
using DS4MapperTest.Jsm.Interpretation;
using DS4MapperTest.Jsm.Parsing;
using DS4MapperTest.Jsm.Translation;
using DS4MapperTest.MapperUtil;
using DS4MapperTest.Universal;
using DS4MapperTest.Universal.Profiles;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace DS4MapperTest.Jsm.Projection
{
    // Gyro sensitivity modeshifts (JSM_PLAN.md, Step 11, lightweight chords): "A,GYRO_SENS = x y",
    // "A,MIN_GYRO_SENS", "A,MAX_GYRO_SENS", "A,MIN_GYRO_THRESHOLD" and "A,MAX_GYRO_THRESHOLD" are the
    // base GyroMouseAction's Button Sensitivity Override: enabled, held by the buttons A, Or.
    //
    // The override holds ONE set of values, written in full on every Apply: a customised override
    // loads a value it leaves out as 0, which stops the gyro. The set is the base sensitivity with the
    // modeshift values in place of the ones the lines give. Buttons whose lines give the same set
    // share the override; when the lines give different sets, the set of the first line is applied
    // and the others are reported. The values are a snapshot: a later edit of the base in the app does
    // not change them, so a line always says the override's own value for its command.
    //
    // The override belongs to the text when it reads Exact: enabled, customised, Or (or one button),
    // every button with a JSM name, a None or Linear curve, and the values that curve uses written back
    // exactly by its lines (the unused ones are kept, as the base's are). Anything else is UI only: never read into the
    // text and never switched off by it. JoyShockMapper applies a modeshift from the poll after the
    // press; the override switches in the report of the press, one report earlier.
    internal static partial class JsmGyroProjection
    {
        internal const string ModeshiftProjection = "Gyro mode shifts";

        // The commands of a sensitivity modeshift line, in the order the generator writes them.
        internal static readonly string[] ModeshiftCommands = { "GYRO_SENS", "MIN_GYRO_SENS", "MAX_GYRO_SENS", "MIN_GYRO_THRESHOLD", "MAX_GYRO_THRESHOLD" };

        // The script variables they set (GYRO_SENS sets both sensitivities).
        internal static readonly string[] ModeshiftKeys = { "MIN_GYRO_SENS", "MAX_GYRO_SENS", "MIN_GYRO_THRESHOLD", "MAX_GYRO_THRESHOLD" };

        internal const string OneSetMessage = "Only one set of held-button sensitivity values is supported at the moment, this line is not applied.";

        private const string OverridePrefix = "ButtonSensitivityOverride";

        private static readonly string[] overrideValueKeys =
        {
            "AccelCurve", "Sensitivity", "VerticalSensitivity", "MinAccelXSens", "MaxAccelXSens", "MinAccelYSens", "MaxAccelYSens",
            "MinGyroThreshold", "MaxGyroThreshold", "PowerVRef", "PowerExponent", "NaturalVHalf",
        };

        // JoyShockMapper's view of a sensitivity: MIN_GYRO_SENS, MAX_GYRO_SENS and the two thresholds.
        private readonly struct Sens : IEquatable<Sens>
        {
            public readonly double MinX, MinY, MaxX, MaxY, MinT, MaxT;

            public Sens(double minX, double minY, double maxX, double maxY, double minT, double maxT)
            {
                MinX = minX; MinY = minY; MaxX = maxX; MaxY = maxY; MinT = minT; MaxT = maxT;
            }

            // Min and max the same: no acceleration, the thresholds do nothing.
            public bool Static => Same(MinX, MaxX) && Same(MinY, MaxY);

            public bool Equals(Sens other) => Same(MinX, other.MinX) && Same(MinY, other.MinY) && Same(MaxX, other.MaxX) &&
                Same(MaxY, other.MaxY) && Same(MinT, other.MinT) && Same(MaxT, other.MaxT);

            public override bool Equals(object obj) => obj is Sens other && Equals(other);
            public override int GetHashCode() => 0;
        }

        // The base GyroMouseAction's power curve values, copied into the override.
        private readonly struct Power
        {
            public readonly double VRef, Exponent, VHalf;

            public Power(double vRef, double exponent, double vHalf)
            {
                VRef = vRef; Exponent = exponent; VHalf = vHalf;
            }
        }

        // ---- reading the base and the override ----------------------------------------------------

        // The base sensitivity as JoyShockMapper says it; false for a curve JSM has no name for.
        private static bool TryBase(JObject settings, out Sens sens, out Power power, out string why)
        {
            sens = default(Sens);
            power = default(Power);
            if (!TryText(settings, "AccelCurve", AppDefaultCurve, out string curve) ||
                !TryNumber(settings, "Sensitivity", AppDefaultSensitivity, out double sensitivity) ||
                !TryNumber(settings, "VerticalSensitivity", AppDefaultVerticalSensitivity, out double vertical) ||
                !TryNumber(settings, "MinAccelXSens", AppDefaultSensitivity, out double minX) ||
                !TryNumber(settings, "MinAccelYSens", AppDefaultVerticalSensitivity, out double minY) ||
                !TryNumber(settings, "MaxAccelXSens", AppDefaultSensitivity, out double maxX) ||
                !TryNumber(settings, "MaxAccelYSens", AppDefaultVerticalSensitivity, out double maxY) ||
                !TryNumber(settings, "MinGyroThreshold", 0.0, out double minT) ||
                !TryNumber(settings, "MaxGyroThreshold", 0.0, out double maxT) ||
                !TryNumber(settings, "PowerVRef", 1.0, out double vRef) ||
                !TryNumber(settings, "PowerExponent", 1.0, out double exponent) ||
                !TryNumber(settings, "NaturalVHalf", 20.0, out double vHalf))
            {
                why = "the base gyro sensitivity is stored in a form the text cannot describe";
                return false;
            }

            power = new Power(vRef, exponent, vHalf);
            switch (curve)
            {
                case "None":
                    sens = new Sens(sensitivity, vertical, sensitivity, vertical, minT, maxT);
                    break;
                case "Linear":
                    sens = new Sens(minX, minY, maxX, maxY, minT, maxT);
                    break;
                default:
                    why = "the base gyro sensitivity uses the " + curve + " curve, which JoyShockMapper has no name for";
                    return false;
            }

            why = null;
            return true;
        }

        private static bool TryOverride(JObject settings, Sens baseSens, out Sens sens, out Power power, out string why)
        {
            sens = default(Sens);
            power = default(Power);
            double Value(string key) => TryNumber(settings, OverridePrefix + key, 0.0, out double value) ? value : double.NaN;
            if (!TryText(settings, OverridePrefix + "AccelCurve", "None", out string curve))
            {
                why = "the override's curve is stored in a form the text cannot describe";
                return false;
            }

            double s = Value("Sensitivity"), v = Value("VerticalSensitivity"), minX = Value("MinAccelXSens"), minY = Value("MinAccelYSens");
            double maxX = Value("MaxAccelXSens"), maxY = Value("MaxAccelYSens"), minT = Value("MinGyroThreshold"), maxT = Value("MaxGyroThreshold");
            power = new Power(Value("PowerVRef"), Value("PowerExponent"), Value("NaturalVHalf"));
            if (new[] { s, v, minX, minY, maxX, maxY, minT, maxT, power.VRef, power.Exponent, power.VHalf }.Any(double.IsNaN))
            {
                why = "an override value is stored in a form the text cannot describe";
                return false;
            }

            switch (curve)
            {
                case "None":
                    // Without a curve the thresholds do nothing; JoyShockMapper's lines leave them at the base.
                    sens = new Sens(s, v, s, v, baseSens.MinT, baseSens.MaxT);
                    why = SensitivityProblem("the override's sensitivity", s) ?? SensitivityProblem("the override's vertical sensitivity", v);
                    break;
                case "Linear":
                    sens = new Sens(minX, minY, maxX, maxY, minT, maxT);
                    why = SensitivityProblem("the override's minimum sensitivity", minX) ?? SensitivityProblem("the override's minimum vertical sensitivity", minY) ??
                        SensitivityProblem("the override's maximum sensitivity", maxX) ?? SensitivityProblem("the override's maximum vertical sensitivity", maxY) ??
                        ThresholdProblem("the override's minimum threshold", minT) ?? ThresholdProblem("the override's maximum threshold", maxT);
                    break;
                default:
                    why = "the override uses the " + curve + " curve, which JoyShockMapper has no name for";
                    break;
            }

            return why == null;
        }

        // The override's buttons as the loader reads them; null when unreadable.
        private static List<JoypadActionCodes> OverrideButtons(JObject settings)
        {
            JToken token = settings[OverridePrefix + "Buttons"];
            List<JoypadActionCodes> codes = new List<JoypadActionCodes>();
            if (token == null || token.Type == JTokenType.Null) return codes;
            foreach (JToken item in token is JArray array ? array : (IEnumerable<JToken>)new[] { token })
            {
                if (item.Type != JTokenType.String || !Enum.TryParse(item.Value<string>(), false, out JoypadActionCodes code)) return null;
                codes.Add(code);
            }

            return codes;
        }

        // The lines that say an override of 'sens' over a base of 'baseSens' for one button: only the
        // commands whose value differs from the base, GYRO_SENS when min and max are the same.
        private static List<JsmSettingLine> ModeshiftLines(string chord, Sens sens, Sens baseSens)
        {
            List<JsmSettingLine> lines = new List<JsmSettingLine>();
            bool minDiffers = !Same(sens.MinX, baseSens.MinX) || !Same(sens.MinY, baseSens.MinY);
            bool maxDiffers = !Same(sens.MaxX, baseSens.MaxX) || !Same(sens.MaxY, baseSens.MaxY);
            if (sens.Static && (minDiffers || maxDiffers))
            {
                lines.Add(new JsmSettingLine(chord + ",GYRO_SENS", Sync.JsmFormat.Pair(sens.MaxX, sens.MaxY)));
            }
            else if (!sens.Static)
            {
                if (minDiffers) lines.Add(new JsmSettingLine(chord + ",MIN_GYRO_SENS", Sync.JsmFormat.Pair(sens.MinX, sens.MinY)));
                if (maxDiffers) lines.Add(new JsmSettingLine(chord + ",MAX_GYRO_SENS", Sync.JsmFormat.Pair(sens.MaxX, sens.MaxY)));
            }

            if (!sens.Static && !Same(sens.MinT, baseSens.MinT)) lines.Add(new JsmSettingLine(chord + ",MIN_GYRO_THRESHOLD", Sync.JsmFormat.Number(sens.MinT)));
            if (!sens.Static && !Same(sens.MaxT, baseSens.MaxT)) lines.Add(new JsmSettingLine(chord + ",MAX_GYRO_THRESHOLD", Sync.JsmFormat.Number(sens.MaxT)));
            return lines;
        }

        // Model to text: the modeshift lines of the base gyro action's override.
        internal static JsmSettingRead ReadModeshifts(UniversalProfile model)
        {
            Layer layer = Layer.Open(model, create: false);
            JObject action = layer?.GyroAction();
            if (action == null || Layer.ModeOf(action) != "GyroMouseAction" || !(Layer.Payload(action)?["Settings"] is JObject settings))
            {
                return JsmSettingRead.Default;
            }

            try
            {
                if (!TryBool(settings, OverridePrefix + "Enabled", false, out bool enabled)) return Unreadable(OverridePrefix + "Enabled");
                if (!enabled) return JsmSettingRead.Default;
                if (!TryBool(settings, OverridePrefix + "Customised", false, out bool customised)) return Unreadable(OverridePrefix + "Customised");
                if (!customised) return JsmSettingRead.UiOnly("the override still follows the base sensitivity, so it changes nothing JoyShockMapper could say", false);

                List<JoypadActionCodes> buttons = OverrideButtons(settings);
                if (buttons == null) return Unreadable(OverridePrefix + "Buttons");
                if (buttons.Count == 0) return JsmSettingRead.UiOnly("the override has no buttons", false);
                if (!TryText(settings, OverridePrefix + "EvalCond", "Or", out string evalCond)) return Unreadable(OverridePrefix + "EvalCond");
                if (evalCond == "And" && buttons.Count > 1)
                {
                    return JsmSettingRead.UiOnly("the override needs all of its buttons held together; a JoyShockMapper mode shift applies to each button on its own", true);
                }

                List<string> chords = new List<string>();
                foreach (JoypadActionCodes code in buttons)
                {
                    if (!JsmChordProjection.TryChordButton((uint)code, out JsmButtonTarget chord))
                    {
                        return JsmSettingRead.UiOnly("the override button " + code + " has no JoyShockMapper name", true);
                    }

                    if (!chords.Contains(chord.Name)) chords.Add(chord.Name);
                }

                if (!TryBase(settings, out Sens baseSens, out Power basePower, out string why) ||
                    !TryOverride(settings, baseSens, out Sens sens, out _, out why))
                {
                    return JsmSettingRead.UiOnly(why, true);
                }

                List<JsmSettingLine> lines = chords.SelectMany(chord => ModeshiftLines(chord, sens, baseSens)).ToList();
                if (lines.Count == 0)
                {
                    return JsmSettingRead.UiOnly("the override has the base sensitivity, so it changes nothing JoyShockMapper could say", false);
                }

                // The lines must write the override back exactly.
                JObject copy = (JObject)settings.DeepClone();
                WriteOverride(copy, buttons, SensOf(baseSens, ModeshiftLines(chords[0], sens, baseSens)), basePower);
                string difference = JsmModelEquivalence.FirstDifference(OverrideRegion(copy), OverrideRegion(settings));
                return difference == null ? JsmSettingRead.Exact(lines) : JsmSettingRead.UiOnly("writing it back would change " + difference, true);
            }
            catch (Exception exception) when (exception is FormatException || exception is InvalidCastException ||
                exception is OverflowException || exception is ArgumentException || exception is InvalidOperationException)
            {
                return JsmSettingRead.UiOnly("the stored override cannot be read: " + exception.Message, false);
            }
        }

        // The override a set of lines for one button says: the base with the lines' values.
        private static Sens SensOf(Sens baseSens, IEnumerable<JsmSettingLine> lines)
        {
            double minX = baseSens.MinX, minY = baseSens.MinY, maxX = baseSens.MaxX, maxY = baseSens.MaxY, minT = baseSens.MinT, maxT = baseSens.MaxT;
            foreach (JsmSettingLine line in lines)
            {
                string command = line.Command.Substring(line.Command.IndexOf(',') + 1);
                string[] parts = line.Value.Split(' ');
                double x = double.Parse(parts[0], CultureInfo.InvariantCulture);
                double y = parts.Length > 1 ? double.Parse(parts[1], CultureInfo.InvariantCulture) : x;
                switch (command)
                {
                    case "GYRO_SENS": minX = maxX = x; minY = maxY = y; break;
                    case "MIN_GYRO_SENS": minX = x; minY = y; break;
                    case "MAX_GYRO_SENS": maxX = x; maxY = y; break;
                    case "MIN_GYRO_THRESHOLD": minT = x; break;
                    case "MAX_GYRO_THRESHOLD": maxT = x; break;
                }
            }

            return new Sens(minX, minY, maxX, maxY, minT, maxT);
        }

        // The override written in full: every value, so none loads as 0.
        private static bool WriteOverride(JObject settings, IReadOnlyList<JoypadActionCodes> buttons, Sens sens, Power power)
        {
            bool changed = Set(settings, OverridePrefix + "Enabled", true);
            List<JoypadActionCodes> current = OverrideButtons(settings);
            if (current == null || !current.SequenceEqual(buttons))
            {
                changed |= Set(settings, OverridePrefix + "Buttons", buttons.Count == 1 ? (JToken)TriggerName(buttons[0]) : new JArray(buttons.Select(TriggerName)));
            }

            changed |= Set(settings, OverridePrefix + "EvalCond", "Or");
            changed |= Set(settings, OverridePrefix + "Customised", true);
            changed |= Set(settings, OverridePrefix + "AccelCurve", sens.Static ? "None" : "Linear");
            changed |= Set(settings, OverridePrefix + "Sensitivity", sens.MaxX);
            changed |= Set(settings, OverridePrefix + "VerticalSensitivity", sens.MaxY);
            changed |= Set(settings, OverridePrefix + "MinAccelXSens", sens.MinX);
            changed |= Set(settings, OverridePrefix + "MaxAccelXSens", sens.MaxX);
            changed |= Set(settings, OverridePrefix + "MinAccelYSens", sens.MinY);
            changed |= Set(settings, OverridePrefix + "MaxAccelYSens", sens.MaxY);
            changed |= Set(settings, OverridePrefix + "MinGyroThreshold", sens.MinT);
            changed |= Set(settings, OverridePrefix + "MaxGyroThreshold", sens.MaxT);
            changed |= Set(settings, OverridePrefix + "PowerVRef", power.VRef);
            changed |= Set(settings, OverridePrefix + "PowerExponent", power.Exponent);
            changed |= Set(settings, OverridePrefix + "NaturalVHalf", power.VHalf);
            return changed;
        }

        // The override as the loader reads it, a missing key at the value it loads as and the buttons
        // as codes, with the values its curve uses: Sensitivity and VerticalSensitivity without a curve,
        // the acceleration values and thresholds with a linear one (the others are kept for when the
        // curve changes, as the base's are). For the self checks, the "writes back exactly" test of a
        // read, and the merge's "already up to date" test.
        private static JObject OverrideRegion(JObject settings)
        {
            JObject region = new JObject();
            TryBool(settings, OverridePrefix + "Enabled", false, out bool enabled);
            TryBool(settings, OverridePrefix + "Customised", false, out bool customised);
            TryText(settings, OverridePrefix + "EvalCond", "Or", out string evalCond);
            JToken curve = settings[OverridePrefix + "AccelCurve"];
            string curveName = curve == null || curve.Type == JTokenType.Null ? "None" : curve.ToString();
            region["Enabled"] = enabled;
            region["Buttons"] = new JArray((OverrideButtons(settings) ?? new List<JoypadActionCodes>()).Select(code => (long)(uint)code));
            region["EvalCond"] = evalCond;
            region["Customised"] = customised;
            region["AccelCurve"] = curveName;
            foreach (string key in overrideValueKeys.Where(key => key != "AccelCurve" && UsedBy(curveName, key)))
            {
                JToken token = settings[OverridePrefix + key];
                region[key] = token == null || token.Type == JTokenType.Null ? 0.0 : token.DeepClone();
            }

            return region;
        }

        private static bool UsedBy(string curve, string key)
        {
            switch (curve)
            {
                case "None":
                    return key == "Sensitivity" || key == "VerticalSensitivity";
                case "Linear":
                    return key == "MinAccelXSens" || key == "MaxAccelXSens" || key == "MinAccelYSens" || key == "MaxAccelYSens" ||
                        key == "MinGyroThreshold" || key == "MaxGyroThreshold";
                default:
                    return true;
            }
        }

        // The base gyro action's override, for the self checks (null without a GyroMouseAction).
        internal static JToken ModeshiftRegion(UniversalProfile model)
        {
            Layer layer = Layer.Open(model, create: false);
            JObject action = layer?.GyroAction();
            if (action == null || Layer.ModeOf(action) != "GyroMouseAction" || !(Layer.Payload(action)?["Settings"] is JObject settings))
            {
                return JValue.CreateNull();
            }

            return OverrideRegion(settings);
        }

        // ---- text to model ------------------------------------------------------------------------

        private sealed class ModeshiftLine
        {
            public JsmButton Chord;
            public string Key;
            public JsmOrigin Origin;
            public JsmValue Value;
        }

        // Runs after the gyro merge, so the base it reads is the merged one. 'before' is the override's
        // read on the model as it was before that merge (whether it is the text's).
        internal static void MergeModeshifts(UniversalProfile model, JsmScriptState state, JsmSettingRead before, JsmMergeReport report,
            List<JsmDiagnostic> diagnostics)
        {
            List<ModeshiftLine> lines = new List<ModeshiftLine>();
            foreach (string key in ModeshiftKeys)
            {
                foreach (JsmButton chord in state.Settings.ChordsOf(key).Where(chord => chord != JsmButton.NONE))
                {
                    if (state.Settings.TryGetExplicit(key, chord, out JsmValue value) && state.Origins.TryGetSetting(key, chord, out JsmOrigin origin))
                    {
                        lines.Add(new ModeshiftLine { Chord = chord, Key = key, Origin = origin, Value = value });
                    }
                }
            }

            Layer layer = Layer.Open(model, create: lines.Count > 0);
            JObject action = layer?.GyroAction();
            string mode = action == null ? null : Layer.ModeOf(action);
            if (lines.Count == 0)
            {
                // A text-owned override goes when its last line goes (8.6(c)); a UI only one stays.
                if (before.Kind == JsmReadKind.Exact && Set(Settings(Layer.Payload(action)), OverridePrefix + "Enabled", false))
                {
                    report.Add(new JsmMergeEntry(JsmMergeEntryKind.Reset, ModeshiftProjection, UniversalInputId.Gyroscope.ToString(),
                        "its lines are gone: the button sensitivity override is switched off"));
                }

                return;
            }

            if (mode != null && mode != "GyroMouseAction" && mode != "GyroNoAction")
            {
                NotMergedModeshifts(lines, "the gyroscope holds a " + mode, "This mode shift has no effect, because the gyro is set up differently on the app's other pages.",
                    report, diagnostics);
                return;
            }

            if (action == null || mode == "GyroNoAction")
            {
                action = layer.ReplaceOrCreateGyroAction(CreateBaselineGyroPayload());
                report.Add(new JsmMergeEntry(JsmMergeEntryKind.Created, "Gyroscope", UniversalInputId.Gyroscope.ToString(),
                    "a JSM-faithful GyroMouseAction for the mode shifts", 0, lines.Min(line => line.Origin.Line)));
            }

            JObject settings = Settings(Layer.Payload(action));
            if (!TryBase(settings, out Sens baseSens, out Power power, out string why))
            {
                NotMergedModeshifts(lines, why, "This mode shift needs a gyro sensitivity that JoyShockMapper can describe, so it is not applied.", report, diagnostics);
                return;
            }

            List<ModeshiftLine> refused = lines.Where(line => !JsmChordProjection.IsChordButton(line.Chord)).ToList();
            NotMergedModeshifts(refused, "not an override button", "This button cannot change the gyro sensitivity while held in the app.", report, diagnostics);

            // One set per button, in the order of each button's first line.
            List<(JsmButton Chord, int FirstLine, Sens Sens)> sets = lines.Except(refused).GroupBy(line => line.Chord)
                .Select(group => (group.Key, group.Min(line => line.Origin.Line), SensAt(state, group.Key, baseSens)))
                .OrderBy(set => set.Item2).ThenBy(set => set.Key)
                .ToList();
            if (sets.Count == 0)
            {
                return;
            }

            Sens wanted = sets[0].Sens;
            List<JsmButton> group = sets.Where(set => set.Sens.Equals(wanted)).Select(set => set.Chord).ToList();
            NotMergedModeshifts(lines.Except(refused).Where(line => !group.Contains(line.Chord)).ToList(),
                "only one set of held-button sensitivity values: the first line's is used", OneSetMessage, report, diagnostics);
            WarnClampedModeshifts(lines.Where(line => group.Contains(line.Chord)), diagnostics);

            List<JoypadActionCodes> buttons = group.Select(chord => JsmButtonMap.TryGet(chord, out JsmButtonTarget target) ? target.ActivationCode.Value : JoypadActionCodes.Empty).ToList();
            // Up to date: the same override, every value stored. Otherwise it is written in full.
            JObject copy = (JObject)settings.DeepClone();
            WriteOverride(copy, buttons, wanted, power);
            bool complete = overrideValueKeys.All(key => settings[OverridePrefix + key] != null && settings[OverridePrefix + key].Type != JTokenType.Null);
            if (complete && JsmModelEquivalence.AreEquivalent(OverrideRegion(copy), OverrideRegion(settings)))
            {
                return;
            }

            WriteOverride(settings, buttons, wanted, power);
            report.Add(new JsmMergeEntry(JsmMergeEntryKind.Changed, ModeshiftProjection, UniversalInputId.Gyroscope.ToString(),
                "the button sensitivity override, held by " + string.Join(", ", group.Select(JsmButtons.NameOf)) + ": " +
                string.Join("; ", ModeshiftLines(JsmButtons.NameOf(group[0]), wanted, baseSens).Select(line => line.ToString())), 0, sets[0].FirstLine));
        }

        // The set of values a button's modeshift lines give, over the base.
        private static Sens SensAt(JsmScriptState state, JsmButton chord, Sens baseSens)
        {
            double minX = baseSens.MinX, minY = baseSens.MinY, maxX = baseSens.MaxX, maxY = baseSens.MaxY, minT = baseSens.MinT, maxT = baseSens.MaxT;
            if (state.Settings.TryGetExplicit("MIN_GYRO_SENS", chord, out JsmValue min))
            {
                minX = JsmNumber.ToModelValue(ClampSensitivity(min.X));
                minY = JsmNumber.ToModelValue(ClampSensitivity(min.Y));
            }

            if (state.Settings.TryGetExplicit("MAX_GYRO_SENS", chord, out JsmValue max))
            {
                maxX = JsmNumber.ToModelValue(ClampSensitivity(max.X));
                maxY = JsmNumber.ToModelValue(ClampSensitivity(max.Y));
            }

            if (state.Settings.TryGetExplicit("MIN_GYRO_THRESHOLD", chord, out JsmValue minThreshold)) minT = JsmNumber.ToModelValue(minThreshold.X);
            if (state.Settings.TryGetExplicit("MAX_GYRO_THRESHOLD", chord, out JsmValue maxThreshold)) maxT = JsmNumber.ToModelValue(maxThreshold.X);
            return new Sens(minX, minY, maxX, maxY, minT, maxT);
        }

        private static void WarnClampedModeshifts(IEnumerable<ModeshiftLine> lines, List<JsmDiagnostic> diagnostics)
        {
            HashSet<int> warned = new HashSet<int>();
            foreach (ModeshiftLine line in lines)
            {
                if ((line.Key == "MIN_GYRO_SENS" || line.Key == "MAX_GYRO_SENS") && (line.Value.X > AppSensitivityMaximum || line.Value.Y > AppSensitivityMaximum) &&
                    warned.Add(line.Origin.Line))
                {
                    diagnostics.Add(JsmDiagnosticCodes.CreateWithMessage(JsmDiagnosticCodes.OutOfRange, line.Origin.Span,
                        "applied as " + MaximumText + ": this app's maximum is " + MaximumText).WithLine(line.Origin.Line).WithFile(line.Origin.File));
                }
            }
        }

        // Lines that are not applied: in the report, and once per line in plain words.
        private static void NotMergedModeshifts(List<ModeshiftLine> lines, string why, string message, JsmMergeReport report, List<JsmDiagnostic> diagnostics)
        {
            HashSet<(string, int)> seen = new HashSet<(string, int)>();
            foreach (ModeshiftLine line in lines)
            {
                report.Add(new JsmMergeEntry(JsmMergeEntryKind.NotMerged, JsmButtons.NameOf(line.Chord) + "," + line.Key, UniversalInputId.Gyroscope.ToString(),
                    why, 0, line.Origin.Line));
                if (seen.Add((line.Origin.File, line.Origin.Line)))
                {
                    diagnostics.Add(JsmDiagnosticCodes.CreateWithMessage(JsmDiagnosticCodes.Inert, line.Origin.Span, message)
                        .WithLine(line.Origin.Line).WithFile(line.Origin.File));
                }
            }
        }
    }
}
