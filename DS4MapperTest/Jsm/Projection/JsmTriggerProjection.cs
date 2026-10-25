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
    internal enum JsmTrigger
    {
        Left, Right,
    }

    // Trigger modes own the action type and DualStageMode/OutputTrigger. The
    // button projection owns Functions, SoftPull and FullPull. Only base set 0,
    // layer 0 is represented. Shared setting values are never approximated.
    internal static class JsmTriggerProjection
    {
        internal const string Threshold = "TRIGGER_THRESHOLD";
        internal const string SkipDelay = "TRIGGER_SKIP_DELAY";
        internal const double SafeMinimum = 0.02;
        internal const string ButtonType = "TriggerButtonAction";
        internal const string DualType = "TriggerDualStageAction";
        internal const string TranslateType = "TriggerTranslateAction";
        internal const string ModeShiftMessage = "Trigger mode shifts are not supported in the app yet. This line is not applied.";
        internal static readonly string[] ImplementedCommands = { "ZL_MODE", "ZR_MODE", Threshold, SkipDelay };
        internal static readonly JsmTrigger[] Triggers = { JsmTrigger.Left, JsmTrigger.Right };
        internal static readonly string[] Modes = { "NO_FULL", "NO_SKIP", "NO_SKIP_EXCLUSIVE", "MAY_SKIP", "MUST_SKIP", "MAY_SKIP_R", "MUST_SKIP_R", "X_LT", "X_RT" };
        private static readonly string[] DualNames = { "NoSkip", "NoSkipExclusive", "MaySkip", "MustSkip", "MaySkipR", "MustSkipR" };

        internal static string ModeCommand(JsmTrigger trigger) => trigger == JsmTrigger.Left ? "ZL_MODE" : "ZR_MODE";
        internal static UniversalInputId Input(JsmTrigger trigger) => trigger == JsmTrigger.Left ? UniversalInputId.LeftTrigger : UniversalInputId.RightTrigger;
        internal static string Title(JsmTrigger trigger) => trigger == JsmTrigger.Left ? "Left trigger" : "Right trigger";
        internal static bool HasFull(string mode) => Array.IndexOf(Modes, mode) is int index && index >= 1 && index <= 6;
        internal static bool Uses(string mode, string setting) => setting == Threshold ? mode == "NO_FULL" || HasFull(mode) :
            setting == SkipDelay && (mode == "MAY_SKIP" || mode == "MUST_SKIP" || mode == "MAY_SKIP_R" || mode == "MUST_SKIP_R");
        internal static string TypeOf(string mode) => mode == "NO_FULL" ? ButtonType : HasFull(mode) ? DualType : TranslateType;

        internal sealed class TriggerRead
        {
            public JsmTrigger Trigger { get; }
            public JObject Action { get; }
            public JObject Payload => Action?["payload"] as JObject;
            public JObject Settings => Payload?["Settings"] as JObject;
            public string Type => Payload?["ActionMode"]?.ToString() ?? Action?["type"]?.ToString();
            public string Mode { get; set; }
            public List<JsmUiOnlyReason> Reasons { get; } = new List<JsmUiOnlyReason>();
            public Dictionary<string, string> Values { get; } = new Dictionary<string, string>(StringComparer.Ordinal);
            public Dictionary<string, string> SettingReasons { get; } = new Dictionary<string, string>(StringComparer.Ordinal);
            public bool Readable => Mode != null && Reasons.Count == 0;
            public TriggerRead(JsmTrigger trigger, JObject action)
            {
                Trigger = trigger;
                Action = action;
            }
        }

        internal static TriggerRead ReadTrigger(UniversalProfile model, JsmTrigger trigger, bool enablingVirtualOutput = false)
        {
            return ReadAction(model, new TriggerRead(trigger, Action(model, trigger)), enablingVirtualOutput);
        }

        private static TriggerRead ReadAction(UniversalProfile model, TriggerRead read, bool enablingVirtualOutput)
        {
            JObject settings = read.Settings;
            try
            {
                if (read.Action == null) return read;
                switch (read.Type)
                {
                    case ButtonType:
                        read.Mode = "NO_FULL";
                        break;
                    case DualType:
                        string mode = Text(settings, "DualStageMode", "NoSkip");
                        // Templates can still contain the old names; the loader accepts them.
                        mode = mode switch { "Threshold" => "NoSkip", "ExclusiveButtons" => "NoSkipExclusive", "HipFire" => "MaySkip",
                            "HipFireExclusiveButtons" => "MustSkip", "HairTrigger" => "NoSkip", _ => mode };
                        int index = Array.IndexOf(DualNames, mode);
                        if (index >= 0) read.Mode = Modes[index + 1];
                        else Because(read, "uses an unknown trigger mode");
                        Check(read, "AntiDeadZone", 0, "AntiDeadZone");
                        Check(read, "MaxZone", 1, "Soft Max Zone");
                        if (Bool(settings, "ForceHipFireDelay")) Because(read, "uses Force Hip Fire Delay");
                        if (!Off(settings?["SoftPullHapticsIntensity"])) Because(read, "uses soft pull haptics");
                        if (!Off(settings?["FullPullHapticsIntensity"])) Because(read, "uses full pull haptics");
                        break;
                    case TranslateType:
                        if (Enum.TryParse(Text(settings, "OutputTrigger", "AxisLTrigger"), out JoypadActionCodes output))
                        {
                            if (output == JoypadActionCodes.X360_LT) read.Mode = "X_LT";
                            else if (output == JoypadActionCodes.X360_RT) read.Mode = "X_RT";
                        }
                        if (read.Mode == null) Because(read, "has no virtual trigger output selected");
                        Check(read, "DeadZone", 0, "translate dead zone");
                        Check(read, "AntiDeadZone", 0, "translate AntiDeadZone");
                        Check(read, "MaxZone", 1, "translate Max Zone");
                        if (!JsmMergeCompiler.ExpressesGamepadOutputs(model, out string outputReason) && !enablingVirtualOutput) Because(read, outputReason);
                        break;
                    default:
                        Because(read, read.Type == "TriggerMouseAction" ? "uses Mouse, which has no trigger mode in the text" :
                            read.Type == "TriggerNoAction" ? "uses No Action, which stays in the app" : "uses a trigger action the text cannot describe");
                        break;
                }

                string[] known = read.Type == ButtonType ? new[] { "DeadZone", "HairTrigger" } : read.Type == TranslateType ?
                    new[] { "DeadZone", "AntiDeadZone", "MaxZone", "OutputTrigger" } :
                    new[] { "DeadZone", "HairTrigger", "AntiDeadZone", "MaxZone", "DualStageMode", "HipFireDelay", "ForceHipFireDelay", "SoftPullHapticsIntensity", "FullPullHapticsIntensity" };
                if (settings != null && settings.Properties().Any(property => !known.Contains(property.Name))) Because(read, "has additional saved settings");
                string[] payloadKeys = { "Id", "ActionMode", "Name", "Settings", "Functions", "SoftPull", "FullPull" };
                if (read.Payload.Properties().Any(property => !payloadKeys.Contains(property.Name))) Because(read, "has additional saved action details");

                if (Uses(read.Mode, Threshold))
                {
                    if (Bool(settings, "HairTrigger")) read.Values[Threshold] = "-1";
                    else
                    {
                        double value = Number(settings, "DeadZone", read.Type == ButtonType ? 30 / 255.0 : 0);
                        ReadNumber(read, Threshold, value, value >= SafeMinimum && value <= 1,
                            value >= 0 && value < SafeMinimum ? "is below the safe minimum" : "cannot be written exactly as a trigger threshold");
                    }
                }
                if (Uses(read.Mode, SkipDelay))
                {
                    double value = Number(settings, "HipFireDelay", 150);
                    ReadNumber(read, SkipDelay, value, true, "cannot be written exactly as a trigger skip delay");
                }
            }
            catch (Exception exception) when (exception is FormatException || exception is InvalidCastException || exception is OverflowException || exception is ArgumentException || exception is InvalidOperationException)
            {
                Because(read, "has settings stored in a form the text cannot describe");
            }
            return read;
        }

        private static void Because(TriggerRead read, string reason) => read.Reasons.Add(new JsmUiOnlyReason(Title(read.Trigger), reason, true));
        private static void Check(TriggerRead read, string key, double expected, string label)
        {
            if (Number(read.Settings, key, expected) != expected) Because(read, "uses " + label);
        }
        private static bool Off(JToken token) => token == null || token.ToString() == "Off" || token.ToString() == "0";
        private static void ReadNumber(TriggerRead read, string key, double value, bool allowed, string reason)
        {
            if (allowed && double.IsFinite(value) && JsmNumber.IsExactModelValue(value)) read.Values[key] = JsmFormat.Number(value);
            else read.SettingReasons[key] = Title(read.Trigger) + " " + key + " " + reason;
        }
        private static double Number(JObject obj, string key, double fallback) => obj?[key] == null ? fallback : obj[key].Value<double>();
        private static bool Bool(JObject obj, string key) => obj?[key] != null && obj[key].Value<bool>();
        private static string Text(JObject obj, string key, string fallback) => obj?[key]?.ToString() ?? fallback;

        internal static TriggerRead[] Read(UniversalProfile model) => Triggers.Select(trigger => ReadTrigger(model, trigger)).ToArray();

        // Two users make a tie; the first readable user is the left one. The
        // consensus remains useful for reports, but unequal values cannot be
        // exported as a global line without changing the other trigger.
        internal static string Consensus(IEnumerable<TriggerRead> reads, string setting) => reads
            .Where(read => read.Readable && Uses(read.Mode, setting) && read.Values.ContainsKey(setting))
            .GroupBy(read => read.Values[setting]).OrderByDescending(group => group.Count()).FirstOrDefault()?.Key;

        internal static JsmProjectionRead ReadMode(TriggerRead read)
        {
            if (read.Action == null) return new JsmProjectionRead(JsmReadKind.Default, null, null);
            if (!read.Readable || read.SettingReasons.Count != 0)
                return new JsmProjectionRead(JsmReadKind.UiOnly, null, read.Reasons.Concat(read.SettingReasons.Values.Select(why => new JsmUiOnlyReason(string.Empty, why, true))).ToArray());
            return new JsmProjectionRead(JsmReadKind.Exact, new[] { new JsmSettingLine(ModeCommand(read.Trigger), read.Mode) }, null);
        }

        internal static JsmProjectionRead ReadGlobal(TriggerRead[] reads, string setting)
        {
            TriggerRead[] users = reads.Where(read => Uses(read.Mode, setting)).ToArray();
            TriggerRead[] readable = users.Where(read => read.Readable).ToArray();
            if (users.Length == 0) return new JsmProjectionRead(JsmReadKind.Default, null, null);
            if (readable.Length == 0) return JsmProjectionRead.UiOnly("Only triggers with app-only settings use " + setting + ".", true);
            string consensus = Consensus(readable, setting);
            // A setting cannot stand alone when an inexact value prevents its mode
            // being written. Keep all of that trigger's settings in the app.
            List<JsmUiOnlyReason> reasons = readable.SelectMany(read => read.SettingReasons.Values)
                .Select(reason => new JsmUiOnlyReason(string.Empty, reason, true)).ToList();
            foreach (TriggerRead read in readable.Where(read => read.Values.TryGetValue(setting, out string value) && value != consensus))
            {
                reasons.Add(new JsmUiOnlyReason(Title(read.Trigger), setting + " differs from the shared value " + consensus +
                    ". The shared line is left out so applying generated text keeps both trigger values.", true));
            }
            if (reasons.Count > 0 || consensus == null) return new JsmProjectionRead(JsmReadKind.UiOnly, null, reasons);
            return new JsmProjectionRead(JsmReadKind.Exact, new[] { new JsmSettingLine(setting, consensus) }, null);
        }

        internal static IEnumerable<JsmProjectionEntry> Entries()
        {
            foreach (JsmTrigger trigger in Triggers)
            {
                JsmTrigger side = trigger;
                yield return new JsmProjectionEntry(ModeCommand(side), Title(side) + " mode", "set 0, layer 0: " + Input(side),
                    JsmProjectionSection.Triggers, new[] { new JsmEntryKey(ModeCommand(side)) },
                    (model, context) => ReadMode(ReadTrigger(model, side)), model => ModeRegion(model, side));
            }
            foreach (string command in new[] { Threshold, SkipDelay })
            {
                string key = command;
                yield return new JsmProjectionEntry(key, key, "both triggers in set 0, layer 0", JsmProjectionSection.Triggers,
                    new[] { new JsmEntryKey(key) }, (model, context) => ReadGlobal(Read(model), key), model => SettingRegion(model, key));
            }
        }

        internal static JToken ModeRegion(UniversalProfile model, JsmTrigger trigger)
        {
            TriggerRead read = ReadTrigger(model, trigger);
            return new JObject { ["Type"] = read.Type, ["Mode"] = read.Mode };
        }

        internal static JToken SettingRegion(UniversalProfile model, string setting)
        {
            JObject result = new JObject();
            foreach (TriggerRead read in Read(model).Where(read => Uses(read.Mode, setting)))
            {
                result[Title(read.Trigger)] = setting == Threshold
                    ? new JObject { ["HairTrigger"] = Bool(read.Settings, "HairTrigger"),
                        ["DeadZone"] = read.Settings?["DeadZone"]?.DeepClone() ?? (read.Type == ButtonType ? 30 / 255.0 : 0) }
                    : new JObject { ["HipFireDelay"] = read.Settings?["HipFireDelay"]?.DeepClone() ?? 150 };
            }
            return result;
        }

        internal static string InertReason(JsmScriptState state, JsmButton button)
        {
            if (button != JsmButton.ZL && button != JsmButton.ZR && button != JsmButton.ZLF && button != JsmButton.ZRF) return null;
            string key = button == JsmButton.ZL || button == JsmButton.ZLF ? "ZL_MODE" : "ZR_MODE";
            string mode = state.Settings.Get(key)?.Name ?? "NO_FULL";
            return mode == "X_LT" || mode == "X_RT" || mode == "NO_FULL" && (button == JsmButton.ZLF || button == JsmButton.ZRF)
                ? button + " has no effect while " + key + " is " + mode + "." : null;
        }

        internal static void Merge(UniversalProfile model, JsmScriptState state, JsmMergeReport report, List<JsmDiagnostic> diagnostics)
        {
            // VIRTUAL_CONTROLLER is applied later in the merge. Read the trigger surface
            // with an explicit enabled output now, so a second Apply cannot acquire new ownership.
            bool enablingOutput = state.Settings.TryGetExplicit("VIRTUAL_CONTROLLER", JsmButton.NONE, out _) && state.VirtualController != JsmVirtualController.NONE;
            TriggerRead[] before = Triggers.Select(side => ReadTrigger(model, side, enablingOutput)).ToArray();
            Dictionary<string, bool> resetShared = new[] { Threshold, SkipDelay }.ToDictionary(key => key,
                key => ReadGlobal(before, key).Kind == JsmReadKind.Exact);
            foreach (TriggerRead old in before)
            {
                JsmTrigger side = old.Trigger;
                string key = ModeCommand(side);
                bool hasMode = state.Settings.TryGetExplicit(key, JsmButton.NONE, out _);
                string mode = state.Settings.Get(key)?.Name ?? "NO_FULL";
                if (!Modes.Contains(mode)) continue;
                JsmButton soft = side == JsmTrigger.Left ? JsmButton.ZL : JsmButton.ZR;
                JsmButtonBindings bindings = state.ButtonOrNull(soft);
                bool hasSoft = bindings != null && (bindings.Base != null || bindings.Chords.Count != 0 || bindings.Simultaneous.Count != 0);
                bool absent = old.Action == null || old.Type == "TriggerNoAction";
                bool modeReadable = ReadMode(old).Kind == JsmReadKind.Exact;
                bool hasSetting = old.Readable && new[] { Threshold, SkipDelay }.Any(setting => Uses(old.Mode, setting) &&
                    state.Settings.TryGetExplicit(setting, JsmButton.NONE, out _));
                if (!hasMode && !modeReadable && !(absent && hasSoft) && !hasSetting) continue;
                if (!hasMode && !modeReadable && !absent) mode = old.Mode;
                if (absent && !hasMode && !hasSoft) continue;

                bool replace = old.Type != TypeOf(mode);
                JObject action = old.Action == null ? null : (JObject)old.Action.DeepClone();
                if (replace)
                {
                    JObject payload = BaselinePayload(mode);
                    CarryBindings(old, payload, mode);
                    if (old.Payload?["Name"] != null) payload["Name"] = old.Payload["Name"].DeepClone();
                    List<string> lost = LostContent(old, mode);
                    if (lost.Count != 0 && old.Action != null)
                    {
                        report.Add(new JsmMergeEntry(JsmMergeEntryKind.ReplacedUiOnly, key, Input(side).ToString(),
                            "The " + Title(side).ToLowerInvariant() + " has settings JoyShockMapper cannot describe (" + string.Join(", ", lost) +
                            "). Changing it to " + mode + " replaces them.", 0, LineOf(state, key)));
                    }
                    action = SetAction(model, side, payload);
                }
                else if (HasFull(mode))
                {
                    JObject settings = EnsureSettings((JObject)action["payload"]);
                    string desired = DualNames[Array.IndexOf(Modes, mode) - 1];
                    // Keep an old saved spelling when it already means the same mode.
                    if (old.Mode != mode) settings["DualStageMode"] = desired;
                }
                else if (mode == "X_LT" || mode == "X_RT")
                {
                    if (old.Mode != mode) EnsureSettings((JObject)action["payload"])["OutputTrigger"] = mode == "X_LT" ? "X360_LT" : "X360_RT";
                }

                if (replace || old.Mode != mode)
                {
                    report.Add(new JsmMergeEntry(old.Action == null ? JsmMergeEntryKind.Created : hasMode ? JsmMergeEntryKind.Changed : JsmMergeEntryKind.Reset,
                        key, Input(side).ToString(), Title(side) + " changed from " + (old.Mode ?? TypeTitle(old.Type)) + " to " + mode,
                        0, LineOf(state, key)));
                }

                TriggerRead current = ReadAction(model, new TriggerRead(side, action), enablingOutput);
                // A mode change within the same action type keeps app-only extras.
                // A replacement uses a new, exact baseline and can take all text settings.
                if (!current.Readable && !replace)
                {
                    if (!JToken.DeepEquals(action, old.Action)) SetAction(model, side, (JObject)action["payload"]);
                    continue;
                }
                JObject target = EnsureSettings((JObject)action["payload"]);
                foreach (string setting in new[] { Threshold, SkipDelay }.Where(setting => Uses(mode, setting)))
                {
                    bool hasLine = state.Settings.TryGetExplicit(setting, JsmButton.NONE, out JsmValue value);
                    if (!hasLine && !replace && !(modeReadable && resetShared[setting])) continue;
                    double number = JsmNumber.ToModelValue((hasLine ? value : state.Settings.Get(setting))?.X ?? (setting == Threshold ? 0 : 150));
                    if (setting == Threshold && number >= 0 && number < SafeMinimum) number = SafeMinimum;
                    if (setting == Threshold && number > 1)
                    {
                        string message = "The app supports a trigger threshold up to 1. This line is not applied.";
                        report.Add(new JsmMergeEntry(JsmMergeEntryKind.NotMerged, setting, Input(side).ToString(), message, 0, LineOf(state, setting)));
                        Diagnose(state, setting, JsmDiagnosticCodes.Pending, message, diagnostics);
                        continue;
                    }
                    bool changed;
                    if (setting == Threshold)
                    {
                        changed = SetBool(target, "HairTrigger", number < 0);
                        // The dormant numeric threshold is UI residue while hair trigger is on.
                        if (number >= 0) changed |= SetNumber(target, "DeadZone", current.Type == ButtonType ? 30 / 255.0 : 0, number);
                    }
                    else changed = SetNumber(target, "HipFireDelay", 150, number);
                    if (changed && !replace)
                        report.Add(new JsmMergeEntry(hasLine ? JsmMergeEntryKind.Changed : JsmMergeEntryKind.Reset, setting, Input(side).ToString(),
                            hasLine ? "now " + JsmFormat.Number(number) : "its line is gone: back to the default", 0, LineOf(state, setting)));
                }
                if (!replace && !JToken.DeepEquals(action, old.Action)) SetAction(model, side, (JObject)action["payload"]);
            }
        }

        private static string TypeTitle(string type) => type switch
        {
            null => "unbound", ButtonType => "NO_FULL", DualType => "a dual stage trigger", TranslateType => "a virtual trigger",
            "TriggerMouseAction" => "Mouse", "TriggerNoAction" => "No Action", _ => "another action",
        };
        private static int LineOf(JsmScriptState state, string key) => state.Origins.TryGetSetting(key, JsmButton.NONE, out JsmOrigin origin) ? origin.Line : 0;
        private static void Diagnose(JsmScriptState state, string key, string code, string message, List<JsmDiagnostic> diagnostics)
        {
            if (state.Origins.TryGetSetting(key, JsmButton.NONE, out JsmOrigin origin))
                diagnostics.Add(JsmDiagnosticCodes.CreateWithMessage(code, origin.Span, message).WithLine(origin.Line).WithFile(origin.File));
        }
        private static JObject EnsureSettings(JObject payload)
        {
            if (payload["Settings"] is JObject settings) return settings;
            settings = new JObject();
            payload["Settings"] = settings;
            return settings;
        }
        private static bool SetBool(JObject settings, string key, bool value)
        {
            if (Bool(settings, key) == value) return false;
            settings[key] = value;
            return true;
        }
        private static bool SetNumber(JObject settings, string key, double fallback, double value)
        {
            if (Number(settings, key, fallback) == value) return false;
            settings[key] = value;
            return true;
        }
        private static JObject SoftSlot(TriggerRead old)
        {
            if (old.Type == DualType) return old.Payload?["SoftPull"] as JObject;
            if (old.Type == ButtonType || old.Type == "ButtonAction")
                return new JObject { ["Functions"] = old.Payload?["Functions"]?.DeepClone() ?? new JArray() };
            return null;
        }
        private static void CarryBindings(TriggerRead old, JObject payload, string mode)
        {
            JObject soft = SoftSlot(old);
            if (soft != null && mode == "NO_FULL") payload["Functions"] = soft["Functions"]?.DeepClone() ?? new JArray();
            else if (soft != null && HasFull(mode)) payload["SoftPull"] = soft.DeepClone();
            if (HasFull(mode) && old.Payload?["FullPull"] is JObject full) payload["FullPull"] = full.DeepClone();
        }
        private static List<string> LostContent(TriggerRead old, string next)
        {
            List<string> lost = old.Reasons.Select(reason => reason.Reason).ToList();
            JObject full = old.Payload?["FullPull"] as JObject;
            if (!HasFull(next) && full?["Functions"] is JArray fullFuncs && fullFuncs.Count > 0) lost.Add("full pull bindings");
            if (!Uses(next, Threshold) && SoftSlot(old)?["Functions"] is JArray softFuncs && softFuncs.Count > 0) lost.Add("light press bindings");
            return lost.Distinct().ToList();
        }

        internal static JObject BaselinePayload(string mode)
        {
            JObject settings = new JObject();
            JObject payload = new JObject { ["ActionMode"] = TypeOf(mode), ["Settings"] = settings };
            if (mode == "NO_FULL") payload["Functions"] = new JArray();
            else if (HasFull(mode))
            {
                payload["SoftPull"] = new JObject { ["Functions"] = new JArray() };
                payload["FullPull"] = new JObject { ["Functions"] = new JArray() };
                settings["DualStageMode"] = DualNames[Array.IndexOf(Modes, mode) - 1];
                settings["HipFireDelay"] = 150;
                settings["ForceHipFireDelay"] = false;
                settings["SoftPullHapticsIntensity"] = "Off";
                settings["FullPullHapticsIntensity"] = "Off";
            }
            else settings["OutputTrigger"] = mode == "X_LT" ? "X360_LT" : "X360_RT";
            settings["DeadZone"] = Uses(mode, Threshold) ? SafeMinimum : 0;
            if (Uses(mode, Threshold)) settings["HairTrigger"] = false;
            if (mode != "NO_FULL")
            {
                settings["AntiDeadZone"] = 0;
                settings["MaxZone"] = 1;
            }
            return payload;
        }

        internal static void AddBaselineTriggers(UniversalProfile model)
        {
            foreach (JsmTrigger trigger in Triggers)
            {
                if (Action(model, trigger) == null) SetAction(model, trigger, BaselinePayload("NO_FULL"));
            }
        }

        internal static JObject Action(UniversalProfile model, JsmTrigger trigger)
        {
            UniversalProfileBinding binding = model.Bindings.FirstOrDefault(item => item.ActionSet == 0 && item.ActionLayer == 0 && item.Input == Input(trigger));
            return binding == null ? null : model.ActionSets.FirstOrDefault(set => set.Index == 0)?.Layers.FirstOrDefault(layer => layer.Index == 0)?
                .Actions.FirstOrDefault(action => ActionId(action) == binding.Action);
        }
        private static int ActionId(JObject action) => (action["id"] ?? action["Id"])?.Value<int?>() ?? -1;

        // Isolate a shared action before replacing it, exactly as the stick projection does.
        internal static JObject SetAction(UniversalProfile model, JsmTrigger trigger, JObject payload)
        {
            UniversalProfileActionSet set = model.ActionSets.FirstOrDefault(item => item.Index == 0);
            if (set == null)
            {
                set = new UniversalProfileActionSet { Index = 0, Name = "Set 1" };
                model.ActionSets.Insert(0, set);
            }
            UniversalProfileActionLayer layer = set.Layers.FirstOrDefault(item => item.Index == 0);
            if (layer == null)
            {
                layer = new UniversalProfileActionLayer { Index = 0, Name = "Default" };
                set.Layers.Insert(0, layer);
            }
            JObject existing = Action(model, trigger);
            if (existing != null && !model.Bindings.Any(binding => binding.ActionSet == 0 && binding.ActionLayer == 0 &&
                binding.Action == ActionId(existing) && binding.Input != Input(trigger)))
            {
                payload["Id"] = ActionId(existing);
                existing["type"] = payload["ActionMode"]?.ToString();
                existing["payload"] = payload;
                return existing;
            }
            int id = layer.Actions.Count == 0 ? 0 : layer.Actions.Max(ActionId) + 1;
            payload["Id"] = id;
            JObject added = existing == null ? new JObject() : (JObject)existing.DeepClone();
            added["id"] = id;
            added["type"] = payload["ActionMode"]?.ToString();
            added["payload"] = payload;
            layer.Actions.Add(added);
            UniversalProfileBinding target = model.Bindings.FirstOrDefault(binding => binding.ActionSet == 0 && binding.ActionLayer == 0 && binding.Input == Input(trigger));
            if (target != null) target.Action = id;
            else model.Bindings.Add(new UniversalProfileBinding
            {
                ActionSet = 0, ActionLayer = 0, Input = Input(trigger), Action = id,
                ValueKind = UniversalInputCatalog.GetMetadata(Input(trigger)).ValueKind,
                LegacyInput = UniversalLegacyBindingMap.TryGetBinding(Input(trigger), out UniversalRuntimeBinding runtime) ? runtime.LegacyBindingId : string.Empty,
            });
            return added;
        }
    }
}