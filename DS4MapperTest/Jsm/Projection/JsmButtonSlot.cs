using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Parsing;
using DS4MapperTest.Jsm.Translation;
using DS4MapperTest.MapperUtil;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace DS4MapperTest.Jsm.Projection
{
    // One output of a slot's value: a key, mouse button, wheel direction or
    // virtual pad button (JsmOutputNameMap). Two outputs are equal when the
    // loader resolves them to the same thing, whatever the spelling.
    public sealed class JsmSlotOutput : IEquatable<JsmSlotOutput>
    {
        // JsmOutputNameMap identity key ("Keyboard:65").
        public string Key { get; }

        // The JSM name, or null when the output has none (it is then UI only).
        public string JsmName { get; }

        // The JSON it was read from, when it was read from a payload. Not part
        // of equality; Join uses it to keep the profile's own spelling.
        internal JObject Fragment { get; }

        internal JsmSlotOutput(string key, string jsmName, JObject fragment)
        {
            Key = key;
            JsmName = jsmName;
            Fragment = fragment;
        }

        public static JsmSlotOutput FromJsmName(string jsmName)
        {
            if (!JsmOutputNameMap.TryGet(jsmName, out JsmOutputName name))
            {
                throw new ArgumentException("'" + jsmName + "' is not a JSM key name with an app output.", nameof(jsmName));
            }

            string key = JsmOutputNameMap.KeyOf(name.Kind, name.Code);
            return new JsmSlotOutput(key, JsmOutputNameMap.NameForKey(key), null);
        }

        public bool Equals(JsmSlotOutput other) => other != null && Key == other.Key;
        public override bool Equals(object obj) => Equals(obj as JsmSlotOutput);
        public override int GetHashCode() => Key.GetHashCode();
        public override string ToString() => JsmName ?? Key;
    }

    // One func of a slot's value: a role, its outputs in order, and the func
    // settings JSM owns. A null time means "the JSM
    // setting": Resolve fills it from JsmTimingSettings.
    public sealed class JsmSlotItem : IEquatable<JsmSlotItem>
    {
        public JsmFuncRole Role { get; }
        public IReadOnlyList<JsmSlotOutput> Outputs { get; }
        public bool Toggle { get; }

        // Press, Start and Hold. JSM's K+ and !K+ are a Press and a Start with turbo (the period is
        // PeriodMs: each phase of K+, the length of each period of !K+). A Hold with turbo is the app's
        // own (its turbo starts after the hold) and has no JSM form.
        public bool Turbo { get; }

        // Hold only: JSM's !K_, one short tap when the hold time passes instead of holding the key.
        public bool Instant { get; }

        // Hold: HoldTime; Tap: MaxHoldTimeMs (both HOLD_PRESS_TIME when null).
        // Start: DurationMs (40 when null). Double: DurationMs (DBL_PRESS_WINDOW).
        // Simultaneous: SimultaneousPressTimeMs (SIM_PRESS_WINDOW). Unused otherwise.
        public int? TimeMs { get; }

        // Tap and Release: DelayDuration, the pulse length (40 when null).
        public int? DelayMs { get; }

        // Double only: FirstPressLimitMs (HOLD_PRESS_TIME when null; 0 in the model means
        // no limit). Hold with turbo only: TurboDurationMs (TURBO_PERIOD when null).
        public int? LimitMs { get; }
        public int? PeriodMs { get; }

        public JsmSlotItem(JsmFuncRole role, IEnumerable<JsmSlotOutput> outputs, bool toggle = false,
            bool turbo = false, int? timeMs = null, int? delayMs = null, int? limitMs = null, int? periodMs = null,
            bool instant = false)
        {
            Role = role;
            Outputs = (outputs ?? Enumerable.Empty<JsmSlotOutput>()).ToArray();
            Toggle = toggle;
            bool hasTurbo = role.Kind == JsmFuncKind.Press || role.Kind == JsmFuncKind.Hold || role.Kind == JsmFuncKind.Start;
            Turbo = hasTurbo && turbo;
            Instant = role.Kind == JsmFuncKind.Hold && instant;
            TimeMs = UsesTime(role.Kind) ? timeMs : null;
            DelayMs = role.Kind == JsmFuncKind.Tap || role.Kind == JsmFuncKind.Release ? delayMs : null;
            LimitMs = role.Kind == JsmFuncKind.Double ? limitMs : null;
            PeriodMs = Turbo ? periodMs : null;
        }

        internal static bool UsesTime(JsmFuncKind kind)
        {
            return kind == JsmFuncKind.Hold || kind == JsmFuncKind.Tap || kind == JsmFuncKind.Start ||
                kind == JsmFuncKind.Double || kind == JsmFuncKind.Simultaneous;
        }

        // The item with every null time replaced by its JSM value.
        public JsmSlotItem Resolve(JsmTimingSettings timing)
        {
            timing = timing ?? JsmTimingSettings.JsmDefaults;
            int? time = TimeMs;
            if (time == null && UsesTime(Role.Kind))
            {
                switch (Role.Kind)
                {
                    case JsmFuncKind.Hold:
                    case JsmFuncKind.Tap:
                        time = timing.HoldPressTimeMs;
                        break;
                    case JsmFuncKind.Start:
                        time = JsmTimingSettings.MagicPulseMs;
                        break;
                    case JsmFuncKind.Double:
                        time = timing.DblPressWindowMs;
                        break;
                    default:
                        time = timing.SimPressWindowMs;
                        break;
                }
            }

            int? delay = DelayMs ?? JsmTimingSettings.MagicPulseMs;
            int? limit = LimitMs ?? (Role.Kind == JsmFuncKind.Double ? timing.HoldPressTimeMs : (int?)null);
            int? period = PeriodMs ?? (Turbo ? timing.TurboPeriodMs : (int?)null);
            return new JsmSlotItem(Role, Outputs, Toggle, Turbo, time, delay, limit, period, Instant);
        }

        public bool Equals(JsmSlotItem other)
        {
            return other != null && Role.Equals(other.Role) && Toggle == other.Toggle && Turbo == other.Turbo && Instant == other.Instant &&
                TimeMs == other.TimeMs && DelayMs == other.DelayMs && LimitMs == other.LimitMs && PeriodMs == other.PeriodMs &&
                Outputs.SequenceEqual(other.Outputs);
        }

        public override bool Equals(object obj) => Equals(obj as JsmSlotItem);

        public override int GetHashCode()
        {
            return HashCode.Combine(Role, Toggle, Turbo, TimeMs, DelayMs, LimitMs, PeriodMs, HashCode.Combine(Instant, Outputs.Count));
        }

        public override string ToString()
        {
            StringBuilder text = new StringBuilder(Role.ToString());
            text.Append('[').Append(string.Join(" ", Outputs.Select(output => output.ToString()))).Append(']');
            if (Toggle) text.Append(" toggle");
            if (Turbo) text.Append(" turbo");
            if (Instant) text.Append(" instant");
            if (UsesTime(Role.Kind)) text.Append(" time ").Append(TimeMs?.ToString(CultureInfo.InvariantCulture) ?? "jsm");
            if (Role.Kind == JsmFuncKind.Tap || Role.Kind == JsmFuncKind.Release) text.Append(" delay ").Append(DelayMs?.ToString(CultureInfo.InvariantCulture) ?? "40");
            if (Role.Kind == JsmFuncKind.Double) text.Append(" limit ").Append(LimitMs?.ToString(CultureInfo.InvariantCulture) ?? "jsm");
            if (Turbo) text.Append(" period ").Append(PeriodMs?.ToString(CultureInfo.InvariantCulture) ?? "jsm");
            return text.ToString();
        }
    }

    // What JSM can say about one button slot: the items of its roles
    //. The value of "W = R E" is a Tap item [R] and
    // a Hold item [E]; "W,W = X" adds a Double item [X]. Items are kept in role
    // order and a role appears at most once.
    public sealed class JsmButtonSlot : IEquatable<JsmButtonSlot>
    {
        public static readonly JsmButtonSlot Empty = new JsmButtonSlot(Array.Empty<JsmSlotItem>());

        public IReadOnlyList<JsmSlotItem> Items { get; }

        public JsmButtonSlot(IEnumerable<JsmSlotItem> items)
        {
            JsmSlotItem[] list = (items ?? Enumerable.Empty<JsmSlotItem>()).OrderBy(item => item.Role).ToArray();
            for (int i = 1; i < list.Length; i++)
            {
                if (list[i].Role.Equals(list[i - 1].Role))
                {
                    throw new ArgumentException("A slot has at most one item per role (" + list[i].Role + ").", nameof(items));
                }
            }

            Items = list;
        }

        public bool IsEmpty => Items.Count == 0;

        public JsmSlotItem Item(JsmFuncRole role)
        {
            return Items.FirstOrDefault(item => item.Role.Equals(role));
        }

        public bool Has(JsmFuncRole role) => Item(role) != null;

        // The items of the "N = ..." line (all but Double and Simultaneous).
        public IEnumerable<JsmSlotItem> BaseItems =>
            Items.Where(item => item.Role.Kind != JsmFuncKind.Double && item.Role.Kind != JsmFuncKind.Simultaneous);

        public JsmButtonSlot Resolve(JsmTimingSettings timing)
        {
            return new JsmButtonSlot(Items.Select(item => item.Resolve(timing)));
        }

        public JsmButtonSlot With(JsmSlotItem item)
        {
            return new JsmButtonSlot(Items.Where(existing => !existing.Role.Equals(item.Role)).Concat(new[] { item }));
        }

        public JsmButtonSlot Without(JsmFuncRole role)
        {
            return new JsmButtonSlot(Items.Where(existing => !existing.Role.Equals(role)));
        }

        public bool Equals(JsmButtonSlot other) => other != null && Items.SequenceEqual(other.Items);

        // Equal as JSM text says it: like Equals, except that a toggled release
        // press does not say its pulse length (^K/ is the same line whatever its
        // DelayDuration). Both slots must have their times resolved.
        public bool SameAsText(JsmButtonSlot other)
        {
            return other != null && Items.Count == other.Items.Count && Items.Zip(other.Items, (a, b) =>
                a.Role.Equals(b.Role) && a.Toggle == b.Toggle && a.Turbo == b.Turbo && a.Instant == b.Instant && a.TimeMs == b.TimeMs &&
                a.LimitMs == b.LimitMs && a.PeriodMs == b.PeriodMs &&
                (a.DelayMs == b.DelayMs || (a.Role.Kind == JsmFuncKind.Release && a.Toggle)) &&
                a.Outputs.SequenceEqual(b.Outputs)).All(same => same);
        }
        public override bool Equals(object obj) => Equals(obj as JsmButtonSlot);
        public override int GetHashCode() => Items.Aggregate(17, (hash, item) => hash * 31 + item.GetHashCode());
        public override string ToString() => string.Join(" | ", Items.Select(item => item.ToString()));

        // ---- JSM text ------------------------------------------------------

        // The value of the "N = ..." line, in explicit JSM spelling ("R' E_",
        // "K" for a lone regular press). False when there are no base items or
        // an item has no JSM spelling (an output without a JSM name, a toggled
        // instant press). Spelling is not exactness: Split decides that.
        public bool TryFormatBase(out string text)
        {
            List<JsmSlotItem> items = BaseItems.ToList();
            text = null;
            if (items.Count == 0)
            {
                return false;
            }

            if (items.Count == 1 && items[0].Role.Kind == JsmFuncKind.Press && !items[0].Toggle && !items[0].Turbo &&
                items[0].Outputs.Count <= 1)
            {
                text = items[0].Outputs.Count == 0 ? "NONE" : items[0].Outputs[0].JsmName;
                return text != null;
            }

            List<string> parts = new List<string>();
            foreach (JsmSlotItem item in items)
            {
                if (!TrySpell(item, out string prefix, out string suffix))
                {
                    return false;
                }

                IEnumerable<string> names = item.Outputs.Count == 0 ? new[] { "NONE" } : item.Outputs.Select(output => output.JsmName);
                foreach (string name in names)
                {
                    if (name == null) return false;
                    parts.Add(prefix + name + suffix);
                }
            }

            text = string.Join(" ", parts);
            return true;
        }

        // The value of the "N,N = ..." line. JSM's double press binding is a
        // whole mapping, but a DoublePress func can only stand for start press
        // items (spike 6), so it is "K" or "K1\ K2\".
        public bool TryFormatDoublePress(out string text)
        {
            text = null;
            JsmSlotItem item = Items.FirstOrDefault(found => found.Role.Kind == JsmFuncKind.Double);
            if (item == null || item.Outputs.Any(output => output.JsmName == null))
            {
                return false;
            }

            if (item.Outputs.Count == 0)
            {
                text = item.Toggle ? "^NONE\\" : "NONE";
                return true;
            }

            text = !item.Toggle && item.Outputs.Count == 1
                ? item.Outputs[0].JsmName
                : string.Join(" ", item.Outputs.Select(output => (item.Toggle ? "^" : string.Empty) + output.JsmName + "\\"));
            return true;
        }

        // The value of an "A+B = ..." line: like the double press, a Simultaneous Press func stands
        // for start press items only, so it is "K" or "K1\ K2\".
        public bool TryFormatSimultaneous(JsmSlotItem item, out string text)
        {
            text = null;
            if (item == null || item.Role.Kind != JsmFuncKind.Simultaneous || item.Outputs.Any(output => output.JsmName == null))
            {
                return false;
            }

            text = item.Outputs.Count == 0 ? "NONE"
                : item.Outputs.Count == 1 ? item.Outputs[0].JsmName
                : string.Join(" ", item.Outputs.Select(output => output.JsmName + "\\"));
            return true;
        }

        private static bool TrySpell(JsmSlotItem item, out string prefix, out string suffix)
        {
            prefix = string.Empty;
            suffix = string.Empty;
            switch (item.Role.Kind)
            {
                case JsmFuncKind.Press:
                    prefix = item.Toggle ? "^" : string.Empty;
                    suffix = item.Turbo ? "+" : "\\";
                    return true;
                case JsmFuncKind.ReleaseOnly:
                    prefix = "-";
                    suffix = "\\";
                    return true;
                case JsmFuncKind.Start:
                    if (item.Toggle) return false;
                    prefix = "!";
                    suffix = item.Turbo ? "+" : "\\";
                    return true;
                case JsmFuncKind.Tap:
                    prefix = item.Toggle ? "^" : string.Empty;
                    suffix = "'";
                    return true;
                case JsmFuncKind.Hold:
                    if (item.Turbo || (item.Instant && item.Toggle)) return false;
                    prefix = item.Instant ? "!" : item.Toggle ? "^" : string.Empty;
                    suffix = "_";
                    return true;
                case JsmFuncKind.Release:
                    prefix = item.Toggle ? "^" : "!";
                    suffix = "/";
                    return true;
                default:
                    return false;
            }
        }

        // Text to value: the items a parsed binding stands
        // for, with every JSM timing left null (Resolve fills them). 'doublePress'
        // is the "N,N" binding, or null. Problems lists what has no app func
        // (CALIBRATE, GYRO_*, rumble, commands, "-K", "!K_", two items that need
        // different settings on one func); those items are left out.
        public static JsmButtonSlot FromBinding(JsmBindingValue baseBinding, JsmBindingValue doublePress, out IReadOnlyList<string> problems)
        {
            List<string> found = new List<string>();
            Dictionary<JsmFuncRole, (bool toggle, bool turbo, bool instant, int? delay, List<JsmSlotOutput> outputs)> roles =
                new Dictionary<JsmFuncRole, (bool, bool, bool, int?, List<JsmSlotOutput>)>();

            foreach (JsmBindingItem item in baseBinding?.Items ?? Array.Empty<JsmBindingItem>())
            {
                if (!TryRole(item, out JsmFuncRole role, out bool toggle, out bool turbo, out bool instant, out string problem))
                {
                    found.Add(problem);
                    continue;
                }

                if (!TryOutput(item, out JsmSlotOutput output, out problem))
                {
                    found.Add(problem);
                    continue;
                }

                AddToRole(roles, role, toggle, turbo, instant, output, item, found);
            }

            if (doublePress != null)
            {
                JsmFuncRole role = new JsmFuncRole(JsmFuncKind.Double);
                foreach (JsmBindingItem item in doublePress.Items)
                {
                    bool startPress = item.Event == JsmEventModifier.StartPress &&
                        (item.Action == JsmActionModifier.None || item.Action == JsmActionModifier.Toggle);
                    if (!startPress)
                    {
                        found.Add("'" + item.Key + "' in a double press binding: only start press items have an app func");
                        continue;
                    }

                    if (!TryOutput(item, out JsmSlotOutput output, out string problem))
                    {
                        found.Add(problem);
                        continue;
                    }

                    AddToRole(roles, role, item.Action == JsmActionModifier.Toggle, false, false, output, item, found);
                }
            }

            problems = found;
            return new JsmButtonSlot(roles.Select(pair => new JsmSlotItem(pair.Key, pair.Value.outputs, pair.Value.toggle,
                pair.Value.turbo, null, pair.Value.delay, instant: pair.Value.instant)));
        }

        private static void AddToRole(Dictionary<JsmFuncRole, (bool toggle, bool turbo, bool instant, int? delay, List<JsmSlotOutput> outputs)> roles,
            JsmFuncRole role, bool toggle, bool turbo, bool instant, JsmSlotOutput output, JsmBindingItem item, List<string> problems)
        {
            if (roles.TryGetValue(role, out var existing))
            {
                if (existing.toggle != toggle || existing.turbo != turbo || existing.instant != instant)
                {
                    problems.Add("'" + item.Key + "' needs different settings on the " + role.FuncType + " func than the items before it");
                    return;
                }
            }
            else
            {
                existing = (toggle, turbo, instant, null, new List<JsmSlotOutput>());
                roles[role] = existing;
            }

            if (output != null)
            {
                existing.outputs.Add(output);
            }
        }

        // 'instantHold' is the "!" of "!K_": a Hold that taps once instead of holding. A "!" with any
        // other event is the instant press (Start) or release press; K+ (and ^K+) is a Press with turbo
        // and !K+ a Start with turbo, so a turbo starts at the press (an intended difference from JSM,
        // which waits for HOLD_PRESS_TIME).
        private static bool TryRole(JsmBindingItem item, out JsmFuncRole role, out bool toggle, out bool turbo, out bool instantHold, out string problem)
        {
            role = default(JsmFuncRole);
            toggle = item.Action == JsmActionModifier.Toggle;
            turbo = false;
            instantHold = false;
            problem = null;
            bool instant = item.Action == JsmActionModifier.Instant;
            if (item.Action == JsmActionModifier.Release)
            {
                if (item.Event == JsmEventModifier.StartPress)
                {
                    role = new JsmFuncRole(JsmFuncKind.ReleaseOnly);
                    toggle = false;
                    return true;
                }

                problem = "'-" + item.Key + "' with an event other than start press has no app func";
                return false;
            }

            switch (item.Event)
            {
                case JsmEventModifier.StartPress:
                    role = new JsmFuncRole(instant ? JsmFuncKind.Start : JsmFuncKind.Press);
                    return true;
                case JsmEventModifier.TapPress:
                    role = new JsmFuncRole(JsmFuncKind.Tap);
                    return true;
                case JsmEventModifier.HoldPress:
                    role = new JsmFuncRole(JsmFuncKind.Hold);
                    instantHold = instant;
                    return true;
                case JsmEventModifier.ReleasePress:
                    role = new JsmFuncRole(JsmFuncKind.Release);
                    return true;
                case JsmEventModifier.TurboPress:
                    role = new JsmFuncRole(instant ? JsmFuncKind.Start : JsmFuncKind.Press);
                    turbo = true;
                    return true;
                default:
                    problem = "'" + item.Key + "' has no event";
                    return false;
            }
        }

        private static bool TryOutput(JsmBindingItem item, out JsmSlotOutput output, out string problem)
        {
            output = null;
            problem = null;
            if (item.Key == "NONE")
            {
                return true;
            }

            if (JsmOutputNameMap.TryGet(item.Key, out JsmOutputName _))
            {
                output = JsmSlotOutput.FromJsmName(item.Key);
                return true;
            }

            problem = "'" + item.Key + "' has no app output";
            return false;
        }

        // ---- Split and Join ---------------------------------------------------

        // Splits a slot into the value JSM owns and the residue it does not
        //, and reads the value against 'timing' (normally
        // the layer's consensus, JsmTimingConsensus) using the func table of 2.12.
        //
        // A slot is a ButtonAction or ButtonNoAction payload ({ "Id", "ActionMode",
        // "Functions": [...] }) or any other object with a "Functions" array
        // (a TriggerButtonAction payload, a d-pad or stick direction binding).
        public static JsmButtonSplit Split(JObject slot, JsmTimingSettings timing = null)
        {
            if (slot == null) throw new ArgumentNullException(nameof(slot));
            timing = timing ?? JsmTimingSettings.JsmDefaults;

            JsmButtonResidue residue = JsmButtonResidue.Build(slot, out List<JsmSlotItem> items);
            JsmButtonSlot value = new JsmButtonSlot(items);
            JsmSlotAnalysis analysis = JsmSlotAnalysis.Analyse(slot, value, residue, timing, JsmTimingField.None);
            return new JsmButtonSplit(analysis.ToReadResult(value), value, residue, analysis.Funcs, analysis.Notes,
                value.Items.Any(item => item.Role.Kind == JsmFuncKind.Simultaneous));
        }

        // Rebuilds a slot from a value and a residue. Funcs are matched by role:
        // the func of a role the value keeps is updated in place (its residue
        // fields stay), a role the residue does not know is created after the
        // existing funcs, and a role the value no longer has is removed with its
        // residue. Inside a func, outputs keep the residue's layout while the
        // value's outputs are the ones it was split from; otherwise the value's
        // outputs come first in value order and residue outputs follow in their
        // original order. A ButtonAction payload left with no funcs becomes a
        // ButtonNoAction payload. Null times in the value
        // come from 'timing'. Neither argument is changed.
        public static JObject Join(JsmButtonSlot value, JsmButtonResidue residue, JsmTimingSettings timing = null)
        {
            if (value == null) throw new ArgumentNullException(nameof(value));
            if (residue == null) throw new ArgumentNullException(nameof(residue));
            timing = timing ?? JsmTimingSettings.JsmDefaults;
            return residue.Join(value.Resolve(timing), timing);
        }
    }

    // The result of Split: how JSM reads the slot, the value and the residue.
    public sealed class JsmButtonSplit
    {
        // Default: nothing JSM would write (no funcs, or funcs that send
        // nothing). Exact: Read.Value is the "N = ..." binding (or, for a slot
        // with only a double press, the "N,N = ..." binding). UiOnly: the reasons.
        public JsmReadResult Read { get; }
        public JsmButtonSlot Value { get; }
        public JsmButtonResidue Residue { get; }

        // One entry per func: its role (or residue type), Exact or UiOnly and why.
        public IReadOnlyList<JsmFuncRead> Funcs { get; }

        // UI only content that sits next to the value without changing how the
        // value's keys behave (a CameraTurn after the keys, a ChordedPress func).
        // The line stays exact; the generator's report lists these.
        public IReadOnlyList<JsmUiOnlyReason> ResidueNotes { get; }

        // True when the slot has a SimultaneousPress func. Its exactness also
        // needs the mirrored func on the partner button, a cross button check
        // that is a later step's (spike 7 found it is never exact on its own anyway).
        public bool NeedsMirrorCheck { get; }

        internal JsmButtonSplit(JsmReadResult read, JsmButtonSlot value, JsmButtonResidue residue,
            IReadOnlyList<JsmFuncRead> funcs, IReadOnlyList<JsmUiOnlyReason> residueNotes, bool needsMirrorCheck)
        {
            Read = read;
            Value = value;
            Residue = residue;
            Funcs = funcs;
            ResidueNotes = residueNotes;
            NeedsMirrorCheck = needsMirrorCheck;
        }
    }

    // How one func of a slot reads.
    public sealed class JsmFuncRead
    {
        // The role, or null for a residue func.
        public JsmFuncRole? Role { get; }

        // The func's "Type".
        public string FuncType { get; }

        public JsmReadKind Kind { get; }
        public IReadOnlyList<JsmUiOnlyReason> Reasons { get; }

        internal JsmFuncRead(JsmFuncRole? role, string funcType, IReadOnlyList<JsmUiOnlyReason> reasons)
        {
            Role = role;
            FuncType = funcType ?? string.Empty;
            Reasons = reasons;
            Kind = reasons.Count == 0 ? JsmReadKind.Exact : JsmReadKind.UiOnly;
        }

        public override string ToString()
        {
            return (Role?.ToString() ?? FuncType) + ": " + (Kind == JsmReadKind.Exact ? "Exact" : string.Join("; ", Reasons.Select(r => r.Reason)));
        }
    }

    // Which timing comparison an analysis skips (used by the consensus, which
    // asks whether a func is exact apart from the timing it is voting on).
    internal enum JsmTimingField
    {
        None,
        HoldPressTime,
        DblPressWindow,
        TurboPeriod,
        SimPressWindow,
        // Every time: the consensus votes with funcs that are exact apart from their times (a
        // double press has two, a turbo hold two).
        All,
    }

    // The exactness rules, as revised by the spikes
    // (JsmSpikeTests records the timelines behind each rule).
    //
    // A reason makes the value UiOnly: something the value owns, or residue
    // that changes how the value's keys behave (Interruptable, FireDelayMs, an
    // output ahead of the keys). Residue that leaves the keys alone is a note.
    internal sealed class JsmSlotAnalysis
    {
        public List<JsmFuncRead> Funcs { get; } = new List<JsmFuncRead>();
        public List<JsmUiOnlyReason> Notes { get; } = new List<JsmUiOnlyReason>();

        // True when no item has an output: JSM would write nothing (Default).
        public bool SendsNothing { get; private set; }

        private JsmTimingSettings timing;

        public static JsmSlotAnalysis Analyse(JObject slot, JsmButtonSlot value, JsmButtonResidue residue,
            JsmTimingSettings timing, JsmTimingField ignore)
        {
            JsmSlotAnalysis analysis = new JsmSlotAnalysis();
            analysis.timing = timing;
            HashSet<string> types = new HashSet<string>(JsmFuncRoles.Funcs(slot).Select(func => func["Type"]?.ToString() ?? string.Empty));
            bool waits = types.Contains(JsmFuncRoles.HoldPress) || types.Contains(JsmFuncRoles.DoublePress) || types.Contains(JsmFuncRoles.SimultaneousPress);
            bool interruptable = JsmFuncRoles.EffectiveInterruptable(slot);
            bool hasDouble = value.Items.Any(item => item.Role.Kind == JsmFuncKind.Double);
            bool hasSimultaneous = value.Items.Any(item => item.Role.Kind == JsmFuncKind.Simultaneous);
            bool anyOutput = false;

            foreach (JsmSlotItem item in value.Items)
            {
                List<JsmUiOnlyReason> reasons = new List<JsmUiOnlyReason>();
                string subject = item.Role.ToString();
                JObject func = JsmFuncRoles.Find(slot, item.Role);
                JsmRoleResidue roleResidue = residue.RoleResidue(item.Role);
                anyOutput |= item.Outputs.Count > 0;

                switch (item.Role.Kind)
                {
                    case JsmFuncKind.Press:
                        if (item.Turbo && !Ignores(ignore, JsmTimingField.TurboPeriod) && item.PeriodMs != timing.TurboPeriodMs)
                            reasons.Add(new JsmUiOnlyReason(subject, "turbo time " + item.PeriodMs + " ms differs from TURBO_PERIOD " + timing.TurboPeriodMs, true));
                        if (item.Toggle && hasSimultaneous)
                            reasons.Add(new JsmUiOnlyReason(subject, "a toggled regular press next to a simultaneous press toggles at once; JSM waits for SIM_PRESS_WINDOW", true));
                        if (waits && interruptable)
                            reasons.Add(new JsmUiOnlyReason(subject, "Interruptable is on, so the press waits for the hold, double or simultaneous window; JSM presses at once", true));
                        int fireDelay = JsmFuncRoles.ReadInt(func, "FireDelayMs", JsmFuncRoles.FireDelayDefault);
                        if (fireDelay > 0)
                            reasons.Add(new JsmUiOnlyReason(subject, "fire delay of " + fireDelay + " ms; JSM has none", true));
                        break;
                    case JsmFuncKind.Start:
                        if (item.Toggle)
                            reasons.Add(new JsmUiOnlyReason(subject, "a toggled start/instant press has no JSM form", true));
                        if (item.TimeMs != JsmTimingSettings.MagicPulseMs)
                            reasons.Add(new JsmUiOnlyReason(subject, "instant press lasts " + item.TimeMs + " ms; JSM !K\\ lasts 40 ms", true));
                        if (item.Turbo && !Ignores(ignore, JsmTimingField.TurboPeriod) && item.PeriodMs != timing.TurboPeriodMs)
                            reasons.Add(new JsmUiOnlyReason(subject, "turbo time " + item.PeriodMs + " ms differs from TURBO_PERIOD " + timing.TurboPeriodMs, true));
                        if (hasDouble || hasSimultaneous)
                            reasons.Add(new JsmUiOnlyReason(subject, "an instant press next to a double or simultaneous press: JSM ends it at a different time", true));
                        break;
                    case JsmFuncKind.Tap:
                        if (!Ignores(ignore, JsmTimingField.HoldPressTime) && item.TimeMs != timing.HoldPressTimeMs)
                            reasons.Add(new JsmUiOnlyReason(subject, "tap limit " + item.TimeMs + " ms differs from HOLD_PRESS_TIME " + timing.HoldPressTimeMs, true));
                        if (item.DelayMs != JsmTimingSettings.MagicPulseMs)
                            reasons.Add(new JsmUiOnlyReason(subject, "tap pulse lasts " + item.DelayMs + " ms; JSM taps last 40 ms", true));
                        break;
                    case JsmFuncKind.Hold:
                        if (!Ignores(ignore, JsmTimingField.HoldPressTime) && item.TimeMs != timing.HoldPressTimeMs)
                            reasons.Add(new JsmUiOnlyReason(subject, "hold time " + item.TimeMs + " ms differs from HOLD_PRESS_TIME " + timing.HoldPressTimeMs, true));
                        if (item.Turbo)
                            reasons.Add(new JsmUiOnlyReason(subject, "a hold press with turbo has no JSM form (JSM K+ is the regular press with turbo)", true));
                        if (item.Instant && item.Toggle)
                            reasons.Add(new JsmUiOnlyReason(subject, "a toggled instant tap on hold has no JSM form", true));
                        break;
                    case JsmFuncKind.Release:
                        if (!item.Toggle && item.DelayMs != JsmTimingSettings.MagicPulseMs)
                            reasons.Add(new JsmUiOnlyReason(subject, "release pulse lasts " + item.DelayMs + " ms; JSM !K/ lasts 40 ms", true));
                        if (!item.Toggle && hasDouble)
                            reasons.Add(new JsmUiOnlyReason(subject, "an instant release press next to a double press: JSM keeps its pulse until the double press window ends", true));
                        break;
                    case JsmFuncKind.Double:
                        if (!Ignores(ignore, JsmTimingField.DblPressWindow) && item.TimeMs != timing.DblPressWindowMs)
                            reasons.Add(new JsmUiOnlyReason(subject, "double press window " + item.TimeMs + " ms differs from DBL_PRESS_WINDOW " + timing.DblPressWindowMs, true));
                        if (!Ignores(ignore, JsmTimingField.HoldPressTime) && item.LimitMs != timing.HoldPressTimeMs)
                            reasons.Add(new JsmUiOnlyReason(subject, item.LimitMs == JsmFuncRoles.FirstPressLimitDefault
                                ? "First Press Limit is off; JSM counts the window from the start of a first press held past HOLD_PRESS_TIME"
                                : "First Press Limit " + item.LimitMs + " ms differs from HOLD_PRESS_TIME " + timing.HoldPressTimeMs, true));
                        if (hasSimultaneous)
                            reasons.Add(new JsmUiOnlyReason(subject, "a double press and a simultaneous press on one button are not compared with JSM", true));
                        break;
                    case JsmFuncKind.Simultaneous:
                        if (!Ignores(ignore, JsmTimingField.SimPressWindow) && item.TimeMs != timing.SimPressWindowMs)
                            reasons.Add(new JsmUiOnlyReason(subject, "simultaneous window " + item.TimeMs + " ms differs from SIM_PRESS_WINDOW " + timing.SimPressWindowMs, true));
                        break;
                }

                roleResidue.AddOutputReasons(subject, reasons, analysis.Notes);
                analysis.Funcs.Add(new JsmFuncRead(item.Role, func?["Type"]?.ToString(), reasons));
            }

            foreach (JToken func in residue.ResidueFuncs)
            {
                string type = (func as JObject)?["Type"]?.ToString() ?? func.Type.ToString();
                JsmUiOnlyReason note = new JsmUiOnlyReason(type, "a " + type + " func has no JSM item and is kept as it is", true);
                analysis.Notes.Add(note);
                analysis.Funcs.Add(new JsmFuncRead(null, type, new[] { note }));
            }

            foreach ((JsmFuncRole role, JToken func) in residue.Duplicates)
            {
                string type = (func as JObject)?["Type"]?.ToString() ?? string.Empty;
                JsmUiOnlyReason note = new JsmUiOnlyReason(role.ToString(), "a second " + type + " func of the role is kept next to the first", true);
                analysis.Notes.Add(note);
                analysis.Funcs.Add(new JsmFuncRead(null, type, new[] { note }));
            }

            analysis.SendsNothing = !anyOutput;
            return analysis;
        }

        private static bool Ignores(JsmTimingField ignore, JsmTimingField field) => ignore == field || ignore == JsmTimingField.All;

        public JsmReadResult ToReadResult(JsmButtonSlot value)
        {
            if (SendsNothing)
            {
                return JsmReadResult.Default;
            }

            List<JsmUiOnlyReason> reasons = Funcs.Where(func => func.Role.HasValue).SelectMany(func => func.Reasons).ToList();
            if (reasons.Count > 0)
            {
                return JsmReadResult.UiOnly(reasons);
            }

            bool hasBase = value.TryFormatBase(out string baseText);
            bool hasDouble = value.TryFormatDoublePress(out string doubleText);
            if (!hasBase && !hasDouble)
            {
                // Only simultaneous presses: they are said by their "A+B" lines (the
                // partner's half is checked by JsmMergeCompiler.Read).
                if (value.Items.Count > 0 && value.Items.All(item => item.Role.Kind == JsmFuncKind.Simultaneous) &&
                    value.TryFormatSimultaneous(value.Items[0], out string simultaneousText))
                {
                    JsmBindingParseResult parsed = JsmBindingValueParser.Parse(simultaneousText);
                    if (!parsed.HasErrors) return JsmReadResult.Exact(JsmValue.FromBinding(simultaneousText, parsed.Value));
                }

                return JsmReadResult.UiOnly(new[] { new JsmUiOnlyReason("binding", "has no JSM spelling", true) });
            }

            // The text must read back, through JSM's own grammar, as this value.
            // It does not always: JSM reads "-\" as the release-only modifier on
            // the key "\", so a '-' key next to other keys has no spelling.
            if (!ReadsBackAs(hasBase ? baseText : null, hasDouble ? doubleText : null, value, timing,
                out JsmBindingValue parsedBase, out JsmBindingValue parsedDouble))
            {
                return JsmReadResult.UiOnly(new[] { new JsmUiOnlyReason("binding", "JoyShockMapper would read '" +
                    (hasBase ? baseText : doubleText) + "' as something else", true) });
            }

            string text = hasBase ? baseText : doubleText;
            return JsmReadResult.Exact(JsmValue.FromBinding(text, hasBase ? parsedBase : parsedDouble));
        }

        // True when the "N = ..." text and the "N,N = ..." text (either may be null) read back,
        // through JSM's grammar and with 'timing', as exactly 'value'. Used by Split and by
        // JsmBindingFormatter when it tries shorter spellings.
        internal static bool ReadsBackAs(string baseText, string doubleText, JsmButtonSlot value, JsmTimingSettings timing,
            out JsmBindingValue parsedBase, out JsmBindingValue parsedDouble)
        {
            JsmBindingParseResult baseResult = baseText != null ? JsmBindingValueParser.Parse(baseText) : null;
            JsmBindingParseResult doubleResult = doubleText != null ? JsmBindingValueParser.Parse(doubleText) : null;
            parsedBase = baseResult?.Value;
            parsedDouble = doubleResult?.Value;
            if ((baseResult?.HasErrors ?? false) || (doubleResult?.HasErrors ?? false))
            {
                return false;
            }

            JsmButtonSlot reread = JsmButtonSlot.FromBinding(parsedBase, parsedDouble, out _)
                .Resolve(timing ?? JsmTimingSettings.JsmDefaults);
            JsmButtonSlot spoken = new JsmButtonSlot(value.Items.Where(item => item.Role.Kind != JsmFuncKind.Simultaneous));
            return reread.SameAsText(spoken);
        }

    }

    // Everything of a slot its value does not own: the
    // payload's other keys (Id, Name, unknown keys, a trigger's Settings),
    // funcs of other kinds and second funcs of a role, and per role the func's
    // other keys, the Settings keys JSM lacks (Interruptable, FireDelayMs,
    // unknown keys), outputs of other types with their places, and the JSON
    // spelling of the value's outputs. Immutable.
    public sealed class JsmButtonResidue : IEquatable<JsmButtonResidue>
    {
        private const string Placeholder = "\u0001";

        private readonly bool buttonContainer;
        private readonly JObject shell;
        private readonly List<object> layout; // JsmFuncRole, Duplicate, or JToken (a residue func)
        private readonly Dictionary<JsmFuncRole, JsmRoleResidue> roles;

        private JsmButtonResidue(bool buttonContainer, JObject shell, List<object> layout, Dictionary<JsmFuncRole, JsmRoleResidue> roles)
        {
            this.buttonContainer = buttonContainer;
            this.shell = shell;
            this.layout = layout;
            this.roles = roles;
        }

        // True for a ButtonAction or ButtonNoAction payload.
        public bool IsButtonPayload => buttonContainer;

        // The roles the residue holds per role data for, in layout order.
        public IReadOnlyList<JsmFuncRole> Roles => layout.OfType<JsmFuncRole>().ToList();

        // Funcs of kinds JSM has no item for, kept whatever the value is.
        public IReadOnlyList<JToken> ResidueFuncs => layout.OfType<JToken>().ToList();

        // Second funcs of a role, kept only while the value has the role.
        public IReadOnlyList<(JsmFuncRole Role, JToken Func)> Duplicates =>
            layout.OfType<Duplicate>().Select(duplicate => (duplicate.Role, duplicate.Func)).ToList();

        private sealed class Duplicate
        {
            public JsmFuncRole Role { get; }
            public JToken Func { get; }

            public Duplicate(JsmFuncRole role, JToken func)
            {
                Role = role;
                Func = func;
            }
        }

        // The payload's own keys (without ActionMode and Functions for a button payload).
        public JObject PayloadKeys
        {
            get
            {
                JObject keys = (JObject)shell.DeepClone();
                foreach (JProperty property in keys.Properties().ToList())
                {
                    if (property.Value.Type == JTokenType.String && (string)property.Value == Placeholder) property.Remove();
                }

                return keys;
            }
        }

        internal JsmRoleResidue RoleResidue(JsmFuncRole role)
        {
            return roles.TryGetValue(role, out JsmRoleResidue found) ? found : JsmRoleResidue.None;
        }

        // The residue of one role as JSON: "template" (the func's other keys),
        // "settings" (Settings keys JSM lacks), "explicit", "outputs",
        // "fragments", "trigger". Null when the residue has no func of the role.
        public JObject RoleResidueJson(JsmFuncRole role)
        {
            return roles.TryGetValue(role, out JsmRoleResidue found) ? found.ToJson() : null;
        }

        internal static JsmButtonResidue Build(JObject slot, out List<JsmSlotItem> items)
        {
            string mode = slot["ActionMode"]?.ToString();
            bool button = mode == "ButtonAction" || mode == "ButtonNoAction";
            JToken functions = slot["Functions"];
            if (!button && !(functions is JArray))
            {
                throw new ArgumentException("A slot is a ButtonAction or ButtonNoAction payload or an object with a Functions array.", nameof(slot));
            }

            // A button payload says by its funcs whether it is a ButtonAction
            // or a ButtonNoAction, so ActionMode and Functions are not residue.
            JObject shell = (JObject)slot.DeepClone();
            if (button)
            {
                shell["ActionMode"] = Placeholder;
                if (functions is JArray) shell.Remove("Functions");
            }
            else
            {
                shell["Functions"] = Placeholder;
            }

            items = new List<JsmSlotItem>();
            List<object> layout = new List<object>();
            Dictionary<JsmFuncRole, JsmRoleResidue> roles = new Dictionary<JsmFuncRole, JsmRoleResidue>();
            if (functions is JArray array)
            {
                foreach (JToken token in array)
                {
                    JObject func = token as JObject;
                    JsmFuncRole? role = JsmFuncRoles.Classify(func);
                    if (role != null && !roles.ContainsKey(role.Value))
                    {
                        JsmRoleResidue roleResidue = JsmRoleResidue.Build(func, role.Value, out JsmSlotItem item);
                        roles.Add(role.Value, roleResidue);
                        layout.Add(role.Value);
                        items.Add(item);
                    }
                    else if (role != null)
                    {
                        // A second func of a role belongs to that role: it stays
                        // where it is while the value has the role and goes with it.
                        layout.Add(new Duplicate(role.Value, token.DeepClone()));
                    }
                    else
                    {
                        layout.Add(token.DeepClone());
                    }
                }
            }

            return new JsmButtonResidue(button, shell, layout, roles);
        }

        internal JObject Join(JsmButtonSlot value, JsmTimingSettings timing)
        {
            JArray funcs = new JArray();
            HashSet<JsmFuncRole> placed = new HashSet<JsmFuncRole>();
            foreach (object entry in layout)
            {
                if (entry is JsmFuncRole role)
                {
                    JsmSlotItem item = value.Item(role);
                    if (item != null)
                    {
                        funcs.Add(roles[role].Join(item));
                        placed.Add(role);
                    }
                }
                else if (entry is Duplicate duplicate)
                {
                    if (value.Has(duplicate.Role)) funcs.Add(duplicate.Func.DeepClone());
                }
                else
                {
                    funcs.Add(((JToken)entry).DeepClone());
                }
            }

            foreach (JsmSlotItem item in value.Items)
            {
                if (!placed.Contains(item.Role))
                {
                    funcs.Add(JsmRoleResidue.Create(item, timing));
                }
            }

            JObject result = (JObject)shell.DeepClone();
            if (buttonContainer)
            {
                if (funcs.Count == 0)
                {
                    result["ActionMode"] = "ButtonNoAction";
                    result.Remove("Functions");
                }
                else
                {
                    result["ActionMode"] = "ButtonAction";
                    result["Functions"] = funcs;
                }
            }
            else
            {
                result["Functions"] = funcs;
            }

            return result;
        }

        // A canonical JSON form of the residue: two residues are equal when
        // these are equal (JToken.DeepEquals, so key order counts).
        public JObject ToJson()
        {
            JArray layoutJson = new JArray();
            foreach (object entry in layout)
            {
                layoutJson.Add(entry is JsmFuncRole role
                    ? new JObject { ["role"] = role.ToString(), ["residue"] = roles[role].ToJson() }
                    : entry is Duplicate duplicate
                        ? new JObject { ["duplicate"] = duplicate.Role.ToString(), ["func"] = duplicate.Func.DeepClone() }
                        : new JObject { ["func"] = ((JToken)entry).DeepClone() });
            }

            return new JObject
            {
                ["button"] = buttonContainer,
                ["shell"] = shell.DeepClone(),
                ["layout"] = layoutJson,
            };
        }

        public bool Equals(JsmButtonResidue other) => other != null && JToken.DeepEquals(ToJson(), other.ToJson());
        public override bool Equals(object obj) => Equals(obj as JsmButtonResidue);
        public override int GetHashCode() => ToJson().ToString(Newtonsoft.Json.Formatting.None).GetHashCode();
        public override string ToString() => ToJson().ToString(Newtonsoft.Json.Formatting.None);
    }

    // The residue of one role's func.
    internal sealed class JsmRoleResidue
    {
        private const string Placeholder = "\u0001";

        public static readonly JsmRoleResidue None =
            new JsmRoleResidue(null, null, new List<string>(), new List<JToken>(), new List<(string, JObject)>(), null);

        // The func with Type, OutputActions and Settings replaced by placeholders.
        private readonly JObject template;

        // Settings without the keys JSM owns; null when the func had no Settings.
        private readonly JObject settingsExtras;

        // Owned Settings keys the func wrote out explicitly, so an unchanged value
        // keeps its explicit or implicit form.
        private readonly List<string> explicitOwned;

        // The OutputActions in order: an integer is the index of a value output,
        // anything else is a residue output (Wait, CameraTurn, Empty, ...).
        private readonly List<JToken> outputLayout;

        // The value outputs as written: identity key and the JSON fragment.
        private readonly List<(string Key, JObject Fragment)> valueFragments;

        // SimultaneousPress "Trigger" as written ("BtnEast" and "X360_B" are one code).
        private readonly JToken triggerText;

        private JsmRoleResidue(JObject template, JObject settingsExtras, List<string> explicitOwned,
            List<JToken> outputLayout, List<(string, JObject)> valueFragments, JToken triggerText)
        {
            this.template = template;
            this.settingsExtras = settingsExtras;
            this.explicitOwned = explicitOwned;
            this.outputLayout = outputLayout;
            this.valueFragments = valueFragments;
            this.triggerText = triggerText;
        }

        public static JsmRoleResidue Build(JObject func, JsmFuncRole role, out JsmSlotItem item)
        {
            JObject template = (JObject)func.DeepClone();
            template["Type"] = Placeholder;
            if (template["OutputActions"] != null) template["OutputActions"] = Placeholder;
            if (template["Settings"] != null) template["Settings"] = Placeholder;

            IReadOnlyList<string> owned = JsmFuncRoles.OwnedKeys(role.Kind);
            JObject settings = func["Settings"] as JObject;
            JObject extras = null;
            List<string> explicitOwned = new List<string>();
            if (settings != null)
            {
                extras = new JObject();
                foreach (JProperty property in settings.Properties())
                {
                    if (owned.Contains(property.Name))
                    {
                        explicitOwned.Add(property.Name);
                    }
                    else
                    {
                        extras.Add(property.Name, property.Value.DeepClone());
                    }
                }
            }
            else if (func["Settings"] != null)
            {
                // Settings that is not an object: keep it whole as residue.
                template["Settings"] = func["Settings"].DeepClone();
            }

            List<JToken> outputLayout = new List<JToken>();
            List<(string, JObject)> fragments = new List<(string, JObject)>();
            List<JsmSlotOutput> outputs = new List<JsmSlotOutput>();
            if (func["OutputActions"] is JArray actions)
            {
                foreach (JToken token in actions)
                {
                    JsmOutputIdentity identity = token is JObject fragment ? JsmOutputNameMap.Identify(fragment) : null;
                    if (identity?.Kind != null)
                    {
                        outputLayout.Add(new JValue(fragments.Count));
                        fragments.Add((identity.Key, (JObject)token.DeepClone()));
                        outputs.Add(new JsmSlotOutput(identity.Key, identity.JsmName, (JObject)token.DeepClone()));
                    }
                    else
                    {
                        outputLayout.Add(token.DeepClone());
                    }
                }
            }
            else if (func["OutputActions"] != null)
            {
                template["OutputActions"] = func["OutputActions"].DeepClone();
            }

            item = ReadItem(func, role, outputs);
            JToken trigger = role.Kind == JsmFuncKind.Simultaneous ? func["Settings"]?["Trigger"]?.DeepClone() : null;
            return new JsmRoleResidue(template, extras, explicitOwned, outputLayout, fragments, trigger);
        }

        private static JsmSlotItem ReadItem(JObject func, JsmFuncRole role, List<JsmSlotOutput> outputs)
        {
            bool toggle = JsmFuncRoles.ReadBool(func, "Toggle", false);
            switch (role.Kind)
            {
                case JsmFuncKind.Press:
                    return new JsmSlotItem(role, outputs, toggle, JsmFuncRoles.ReadBool(func, "TurboEnabled", false),
                        periodMs: JsmFuncRoles.ReadInt(func, "TurboDurationMs", JsmFuncRoles.TurboDurationDefault));
                case JsmFuncKind.ReleaseOnly:
                    return new JsmSlotItem(role, outputs);
                case JsmFuncKind.Start:
                    return new JsmSlotItem(role, outputs, toggle, JsmFuncRoles.ReadBool(func, "TurboEnabled", false),
                        JsmFuncRoles.ReadInt(func, "DurationMs", JsmFuncRoles.StartDurationDefault),
                        periodMs: JsmFuncRoles.ReadInt(func, "TurboDurationMs", JsmFuncRoles.StartTurboDurationDefault));
                case JsmFuncKind.Tap:
                    return new JsmSlotItem(role, outputs, toggle, timeMs: JsmFuncRoles.ReadInt(func, "MaxHoldTimeMs", JsmFuncRoles.MaxHoldTimeDefault),
                        delayMs: JsmFuncRoles.ReadInt(func, "DelayDuration", JsmFuncRoles.ReleaseDelayDefault));
                case JsmFuncKind.Hold:
                    return new JsmSlotItem(role, outputs, toggle, JsmFuncRoles.ReadBool(func, "TurboEnabled", false),
                        JsmFuncRoles.ReadInt(func, "HoldTime", JsmFuncRoles.HoldTimeDefault),
                        periodMs: JsmFuncRoles.ReadInt(func, "TurboDurationMs", JsmFuncRoles.TurboDurationDefault),
                        instant: JsmFuncRoles.ReadBool(func, "InstantTap", false));
                case JsmFuncKind.Release:
                    return new JsmSlotItem(role, outputs, toggle, delayMs: JsmFuncRoles.ReadInt(func, "DelayDuration", JsmFuncRoles.ReleaseDelayDefault));
                case JsmFuncKind.Double:
                    return new JsmSlotItem(role, outputs, toggle, timeMs: JsmFuncRoles.ReadInt(func, "DurationMs", JsmFuncRoles.DoubleDurationDefault),
                        limitMs: JsmFuncRoles.ReadInt(func, "FirstPressLimitMs", JsmFuncRoles.FirstPressLimitDefault));
                default:
                    return new JsmSlotItem(role, outputs, timeMs: JsmFuncRoles.ReadInt(func, "SimultaneousPressTimeMs", JsmFuncRoles.SimWindowDefault));
            }
        }

        // Output rules. An
        // output of another type after the keys is a note; before or between
        // them it changes when the keys go down (spike 5), so it is a reason.
        public void AddOutputReasons(string subject, List<JsmUiOnlyReason> reasons, List<JsmUiOnlyReason> notes)
        {
            bool residueSeen = false;
            foreach (JToken token in outputLayout)
            {
                if (token.Type == JTokenType.Integer)
                {
                    (string key, JObject fragment) = valueFragments[(int)token];
                    JsmOutputIdentity identity = JsmOutputNameMap.Identify(fragment);
                    if (identity.Code == 0)
                    {
                        reasons.Add(new JsmUiOnlyReason(subject, identity.TypeName + " output '" + CodeText(fragment) + "' loads as no output at all", true));
                    }
                    else if (identity.JsmName == null)
                    {
                        reasons.Add(new JsmUiOnlyReason(subject, identity.TypeName + " output '" + CodeText(fragment) + "' has no JSM name", true));
                    }

                    foreach (string extra in identity.ExtraKeys)
                    {
                        reasons.Add(new JsmUiOnlyReason(subject, identity.TypeName + " output setting '" + extra + "' has no JSM equivalent", true));
                    }

                    if (residueSeen)
                    {
                        reasons.Add(new JsmUiOnlyReason(subject, "a non-JSM output comes before a key, so the order matters (a Wait delays what follows it)", true));
                        residueSeen = false;
                    }
                }
                else if (!IsEmptyOutput(token))
                {
                    residueSeen = true;
                    notes.Add(new JsmUiOnlyReason(subject, ResidueOutputName(token) + " output has no JSM equivalent and is kept after the keys", true));
                }
            }
        }

        private static string CodeText(JObject fragment)
        {
            return (fragment["Code"] ?? fragment["PadOutput"])?.ToString() ?? string.Empty;
        }

        private static string ResidueOutputName(JToken token)
        {
            return (token as JObject)?["Type"]?.ToString() ?? token.Type.ToString();
        }

        private static bool IsEmptyOutput(JToken token)
        {
            return token is JObject fragment && JsmOutputNameMap.Identify(fragment).IsEmpty;
        }

        public JObject Join(JsmSlotItem item)
        {
            JObject func = (JObject)template.DeepClone();
            func["Type"] = item.Role.FuncType;
            JToken outputsToken = func["OutputActions"];
            bool placeholder = outputsToken is JValue marker && marker.Type == JTokenType.String && (string)marker == Placeholder;
            if (placeholder || (outputsToken == null && item.Outputs.Count > 0))
            {
                func["OutputActions"] = JoinOutputs(item);
            }

            if (settingsExtras != null)
            {
                JObject settings = (JObject)settingsExtras.DeepClone();
                WriteValueTimes(settings, item);
                WriteOwned(settings, item, explicitOwned, triggerText);
                func["Settings"] = settings;
            }
            else if (func["Settings"] == null)
            {
                JObject settings = new JObject();
                WriteValueTimes(settings, item);
                WriteOwned(settings, item, explicitOwned, triggerText);
                if (settings.Count > 0) func["Settings"] = settings;
            }

            return func;
        }

        private JArray JoinOutputs(JsmSlotItem item)
        {
            JArray outputs = new JArray();
            if (item.Outputs.Select(output => output.Key).SequenceEqual(valueFragments.Select(fragment => fragment.Key)))
            {
                foreach (JToken token in outputLayout)
                {
                    outputs.Add(token.Type == JTokenType.Integer ? valueFragments[(int)token].Fragment.DeepClone() : token.DeepClone());
                }

                return outputs;
            }

            Dictionary<string, Queue<JObject>> pool = new Dictionary<string, Queue<JObject>>(StringComparer.Ordinal);
            foreach ((string key, JObject fragment) in valueFragments)
            {
                if (!pool.TryGetValue(key, out Queue<JObject> queue)) pool[key] = queue = new Queue<JObject>();
                queue.Enqueue(fragment);
            }

            foreach (JsmSlotOutput output in item.Outputs)
            {
                outputs.Add(pool.TryGetValue(output.Key, out Queue<JObject> queue) && queue.Count > 0
                    ? queue.Dequeue().DeepClone()
                    : CreateFragment(output));
            }

            foreach (JToken token in outputLayout)
            {
                if (token.Type != JTokenType.Integer) outputs.Add(token.DeepClone());
            }

            return outputs;
        }

        private static JObject CreateFragment(JsmSlotOutput output)
        {
            if (output.Fragment != null) return (JObject)output.Fragment.DeepClone();
            if (output.JsmName != null && JsmOutputNameMap.TryCreateFragment(output.JsmName, out JObject fragment)) return fragment;
            throw new InvalidOperationException("Output " + output.Key + " has neither JSON nor a JSM name.");
        }

        // A func for a role the residue does not have: the JSM owned settings
        // with every time written out, and the JSM baseline for the residue
        //.
        public static JObject Create(JsmSlotItem item, JsmTimingSettings timing)
        {
            // Residue keys first, owned keys after: the order Join writes them
            // in, so joining the result again changes nothing.
            JObject settings = new JObject();
            if (item.Role.Kind == JsmFuncKind.Press)
            {
                settings["Interruptable"] = false;
            }

            WriteValueTimes(settings, item);
            WriteOwned(settings, item, AlwaysWritten(item.Role.Kind), null);

            JObject func = new JObject
            {
                ["Type"] = item.Role.FuncType,
                ["OutputActions"] = new JArray(item.Outputs.Select(CreateFragment)),
            };
            if (settings.Count > 0) func["Settings"] = settings;
            return func;
        }

        private static List<string> AlwaysWritten(JsmFuncKind kind)
        {
            switch (kind)
            {
                case JsmFuncKind.Start: return new List<string> { "DurationMs" };
                case JsmFuncKind.Tap: return new List<string> { "MaxHoldTimeEnabled", "MaxHoldTimeMs", "DelayDuration" };
                case JsmFuncKind.Hold: return new List<string> { "HoldTime" };
                case JsmFuncKind.Release: return new List<string> { "DelayDuration" };
                case JsmFuncKind.Double: return new List<string> { "DurationMs" };
                case JsmFuncKind.Simultaneous: return new List<string> { "Trigger", "SimultaneousPressTimeMs" };
                default: return new List<string>();
            }
        }

        // The times a value holds in keys that stay with the residue when the value does not
        // use them: a hold's turbo period (TurboDurationMs is kept while turbo is off) and a
        // double press's First Press Limit (HOLD_PRESS_TIME). Written in place, ahead of the
        // owned keys, so joining again changes nothing.
        private static void WriteValueTimes(JObject settings, JsmSlotItem item)
        {
            if (item.Turbo && item.PeriodMs.HasValue &&
                (item.PeriodMs.Value != (item.Role.Kind == JsmFuncKind.Start ? JsmFuncRoles.StartTurboDurationDefault : JsmFuncRoles.TurboDurationDefault) ||
                    settings["TurboDurationMs"] != null))
            {
                settings["TurboDurationMs"] = item.PeriodMs.Value;
            }

            if (item.Role.Kind == JsmFuncKind.Double && item.LimitMs.HasValue &&
                (item.LimitMs.Value != JsmFuncRoles.FirstPressLimitDefault || settings["FirstPressLimitMs"] != null))
            {
                settings["FirstPressLimitMs"] = item.LimitMs.Value;
            }
        }

        // Writes the owned keys: a key is written when the func wrote it before
        // or when the value differs from what the loader assumes without it.
        private static void WriteOwned(JObject settings, JsmSlotItem item, List<string> explicitKeys, JToken triggerText)
        {
            void Bool(string key, bool value, bool fallback)
            {
                if (explicitKeys.Contains(key) || value != fallback) settings[key] = value; else settings.Remove(key);
            }

            void Int(string key, int value, int fallback)
            {
                if (explicitKeys.Contains(key) || value != fallback) settings[key] = value; else settings.Remove(key);
            }

            switch (item.Role.Kind)
            {
                case JsmFuncKind.Press:
                    Bool("Toggle", item.Toggle, false);
                    Bool("TurboEnabled", item.Turbo, false);
                    break;
                case JsmFuncKind.ReleaseOnly:
                    break;
                case JsmFuncKind.Start:
                    Int("DurationMs", item.TimeMs.Value, JsmFuncRoles.StartDurationDefault);
                    Bool("Toggle", item.Toggle, false);
                    Bool("TurboEnabled", item.Turbo, false);
                    break;
                case JsmFuncKind.Tap:
                    Bool("MaxHoldTimeEnabled", true, false);
                    Int("MaxHoldTimeMs", item.TimeMs.Value, JsmFuncRoles.MaxHoldTimeDefault);
                    Int("DelayDuration", item.DelayMs.Value, JsmFuncRoles.ReleaseDelayDefault);
                    Bool("Toggle", item.Toggle, false);
                    break;
                case JsmFuncKind.Hold:
                    Int("HoldTime", item.TimeMs.Value, JsmFuncRoles.HoldTimeDefault);
                    Bool("Toggle", item.Toggle, false);
                    Bool("TurboEnabled", item.Turbo, false);
                    Bool("InstantTap", item.Instant, false);
                    break;
                case JsmFuncKind.Release:
                    Bool("MaxHoldTimeEnabled", false, false);
                    Int("DelayDuration", item.DelayMs.Value, JsmFuncRoles.ReleaseDelayDefault);
                    Bool("Toggle", item.Toggle, false);
                    break;
                case JsmFuncKind.Double:
                    Int("DurationMs", item.TimeMs.Value, JsmFuncRoles.DoubleDurationDefault);
                    Bool("Toggle", item.Toggle, false);
                    break;
                case JsmFuncKind.Simultaneous:
                    if (item.Role.Trigger != 0 || explicitKeys.Contains("Trigger"))
                    {
                        bool sameCode = triggerText != null && Enum.TryParse(triggerText.ToString(), out JoypadActionCodes written) &&
                            (uint)written == item.Role.Trigger;
                        settings["Trigger"] = sameCode ? triggerText.DeepClone() : (JToken)TriggerName((JoypadActionCodes)item.Role.Trigger);
                    }

                    Int("SimultaneousPressTimeMs", item.TimeMs.Value, JsmFuncRoles.SimWindowDefault);
                    break;
            }
        }

        // The name the app's serializer writes for a code: several names share a value, so it
        // is the pinned name from JoypadActionCodeNames.
        private static string TriggerName(JoypadActionCodes code)
        {
            return JoypadActionCodeNames.Name(code);
        }

        public JObject ToJson()
        {
            return new JObject
            {
                ["template"] = template?.DeepClone(),
                ["settings"] = settingsExtras?.DeepClone(),
                ["explicit"] = new JArray(explicitOwned),
                ["outputs"] = new JArray(outputLayout.Select(token => token.DeepClone())),
                ["fragments"] = new JArray(valueFragments.Select(fragment => fragment.Fragment.DeepClone())),
                ["trigger"] = triggerText?.DeepClone(),
            };
        }
    }
}
