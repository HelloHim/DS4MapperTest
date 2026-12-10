using DS4MapperTest.ButtonActions;
using DS4MapperTest.DPadActions;
using DS4MapperTest.GyroActions;
using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Document;
using DS4MapperTest.Jsm.Interpretation;
using DS4MapperTest.Jsm.Projection;
using DS4MapperTest.Jsm.Sync;
using DS4MapperTest.Jsm.Translation;
using DS4MapperTest.MapperUtil;
using DS4MapperTest.StickActions;
using DS4MapperTest.TouchpadActions;
using DS4MapperTest.TriggerActions;
using DS4MapperTest.Universal.Profiles;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace DS4MapperTest.Jsm.ModeShifts
{
    // Runs the profile's mode shifts: while a shift's button is held its settings are in force, and when several are held the one pressed
    // last wins a setting they both give (JSM-docs, "Modeshifts").
    //
    // The settings are not applied one by one. What the profile would be with the held shifts' lines as ordinary settings is worked out the
    // way the text editor works out any profile (the profile as text, the lines added, merged again), and the parts of the live profile
    // that differ are swapped for that profile's parts while the buttons are held: the profile wide values, and the stick, trigger, gyro,
    // touchpad and D-pad actions that changed. Letting go swaps the originals back. Every setting the text can say can be shifted this
    // way, a stick mode included, and nothing about action sets or layers is involved.
    internal sealed class JsmModeShiftEngine
    {
        // What a combination of held shifts changes, worked out once and kept.
        private sealed class Variant
        {
            public readonly Dictionary<PropertyInfo, object> ProfileValues = new Dictionary<PropertyInfo, object>();
            public readonly List<(ActionKind Kind, string Id, MapAction Action)> Actions = new List<(ActionKind, string, MapAction)>();
        }

        public enum ActionKind
        {
            Stick,
            Trigger,
            Gyro,
            Touchpad,
            DPad,
            Button,
        }

        // Settings that are only the profile's own bookkeeping, never a mode shift's.
        private static readonly HashSet<string> NotShifted = new HashSet<string>(StringComparer.Ordinal)
        {
            nameof(Profile.Name), nameof(Profile.Description), nameof(Profile.ModeShifts),
        };

        private readonly Func<UniversalProfile, string> compile;
        private readonly Func<string, Profile> load;
        private readonly Action<MapAction> release;
        private readonly Action<ActionKind, string, MapAction, MapAction> swapped;

        private readonly List<string> pressOrder = new List<string>();
        private readonly Dictionary<string, Variant> variants = new Dictionary<string, Variant>(StringComparer.Ordinal);
        private readonly List<Action> undo = new List<Action>();

        // A button action is swapped only while no press of it is under way, so a press is never cut off: the action each button slot should
        // hold, and the action it held before it was first swapped.
        private readonly Dictionary<string, MapAction> buttonDesired = new Dictionary<string, MapAction>(StringComparer.Ordinal);
        private readonly Dictionary<string, MapAction> buttonOriginals = new Dictionary<string, MapAction>(StringComparer.Ordinal);
        private ActionLayer liveLayer;
        private Profile current;
        private UniversalProfile baseModel;
        private string appliedKey = string.Empty;

        // 'compile' turns a model into the legacy profile JSON, 'load' makes a profile of it without touching the live one, 'release' lets go of
        // what an action holds before it is swapped out, and 'swapped' tells the mapper an action was replaced (old, new).
        public JsmModeShiftEngine(Func<UniversalProfile, string> compile, Func<string, Profile> load, Action<MapAction> release,
            Action<ActionKind, string, MapAction, MapAction> swapped)
        {
            this.compile = compile;
            this.load = load;
            this.release = release;
            this.swapped = swapped;
        }

        // The buttons held now, oldest press first.
        public IReadOnlyList<string> Held => pressOrder;

        public bool IsActive => appliedKey.Length > 0;

        // Called every poll. 'isHeld' answers for a button by its activation code.
        public void Update(Profile profile, ActionLayer layer, UniversalProfile model, Func<JoypadActionCodes, bool> isHeld)
        {
            if (!ReferenceEquals(profile, current) || !ReferenceEquals(model, baseModel))
            {
                Reset();
                current = profile;
                baseModel = model;
                variants.Clear();
            }

            if (profile == null || layer == null || model == null || profile.ModeShifts.Count == 0)
            {
                if (IsActive || pressOrder.Count > 0) Reset();
                return;
            }

            foreach (ProfileModeShift shift in profile.ModeShifts)
            {
                JsmButtonTarget target = JsmButtonMap.ForName(shift.Button).FirstOrDefault(item => item.ActivationCode != null);
                if (target == null) continue;
                bool held = isHeld(target.ActivationCode.Value);
                bool listed = pressOrder.Contains(shift.Button);
                if (held && !listed) pressOrder.Add(shift.Button);
                else if (!held && listed) pressOrder.Remove(shift.Button);
            }

            pressOrder.RemoveAll(button => profile.ModeShifts.All(shift => shift.Button != button));

            List<ProfileModeShift> stack = pressOrder
                .SelectMany(button => profile.ModeShifts.Where(shift => shift.Button == button)).ToList();
            string key = string.Join("|", stack.Select(shift => shift.Button + ":" + string.Join(";", shift.Lines.Select(line => line.Command + "=" + line.Value))));
            liveLayer = layer;
            if (key != appliedKey)
            {
                Restore();
                if (stack.Count > 0)
                {
                    if (!variants.TryGetValue(key, out Variant variant))
                    {
                        variant = Build(profile, layer, model, stack);
                        variants[key] = variant;
                    }

                    if (variant != null) Apply(profile, layer, variant);
                    appliedKey = key;
                }
            }

            SettleButtons();
        }

        // Puts every swapped part back (the profile changed, or the mapper stopped).
        public void Reset()
        {
            Restore();
            pressOrder.Clear();

            // Nothing is under way any more: the buttons go back at once.
            if (liveLayer != null)
            {
                foreach (KeyValuePair<string, MapAction> pair in buttonOriginals.ToList())
                {
                    MapAction held = Slot(liveLayer, ActionKind.Button, pair.Key);
                    if (held != null && !ReferenceEquals(held, pair.Value)) Place(liveLayer, ActionKind.Button, pair.Key, held, pair.Value);
                }
            }

            buttonOriginals.Clear();
            buttonDesired.Clear();
        }

        private void Restore()
        {
            for (int i = undo.Count - 1; i >= 0; i--) undo[i]();
            undo.Clear();
            appliedKey = string.Empty;

            // Every button that was swapped is to go back; each does when its press is over.
            foreach (KeyValuePair<string, MapAction> pair in buttonOriginals) buttonDesired[pair.Key] = pair.Value;
        }

        private static bool IsIdle(MapAction action)
        {
            if (action is ButtonAction button) return button.IsIdle;
            return !(action is ButtonMapAction other) || !other.active;
        }

        // Swaps each button action that is not mid press for the one it should hold.
        private void SettleButtons()
        {
            if (liveLayer == null) return;
            foreach (string id in buttonDesired.Keys.ToList())
            {
                MapAction wanted = buttonDesired[id];
                MapAction held = Slot(liveLayer, ActionKind.Button, id);
                if (held == null || ReferenceEquals(held, wanted))
                {
                    if (buttonOriginals.TryGetValue(id, out MapAction original) && ReferenceEquals(original, wanted))
                    {
                        buttonOriginals.Remove(id);
                        buttonDesired.Remove(id);
                    }

                    continue;
                }

                if (!IsIdle(held)) continue;
                Place(liveLayer, ActionKind.Button, id, held, wanted);
            }
        }

        // ---- working out what the held shifts change --------------------------------------------------

        private Variant Build(Profile profile, ActionLayer layer, UniversalProfile model, List<ProfileModeShift> stack)
        {
            try
            {
                // The shifts stay in the model while the text is generated: a stick's direction lines are written only when a shift can use them.
                UniversalProfile plain = model.Clone();
                string text = JsmExporter.Generate(plain).Text;
                string lines = string.Join("\r\n", stack.SelectMany(shift => shift.Lines).Select(line => line.Command + " = " + line.Value));
                JsmScriptState state = JsmInterpreter.Run(JsmDocument.Parse(text + "\r\n" + lines + "\r\n", JsmCommandTable.Default)).State;
                JsmMergeResult merged = JsmMergeCompiler.Merge(plain, state);
                if (!merged.Succeeded || merged.Model == null) return null;

                Profile shifted = load(compile(merged.Model));
                if (shifted == null || shifted.ActionSets.Count == 0) return null;
                Variant variant = new Variant();
                foreach (PropertyInfo property in ShiftableProperties)
                {
                    object now = property.GetValue(profile);
                    object then = property.GetValue(shifted);
                    if (!Equals(now, then)) variant.ProfileValues[property] = then;
                }

                ActionLayer other = shifted.ActionSets[0].DefaultActionLayer;
                Diff(ActionKind.Stick, layer.stickActionDict, other.stickActionDict, layer, variant);
                Diff(ActionKind.Trigger, layer.triggerActionDict, other.triggerActionDict, layer, variant);
                Diff(ActionKind.Gyro, layer.gyroActionDict, other.gyroActionDict, layer, variant);
                Diff(ActionKind.Touchpad, layer.touchpadActionDict, other.touchpadActionDict, layer, variant);
                Diff(ActionKind.DPad, layer.dpadActionDict, other.dpadActionDict, layer, variant);

                // A button action not yet swapped back is compared by the one it was.
                Dictionary<string, ButtonMapAction> buttons = new Dictionary<string, ButtonMapAction>(layer.buttonActionDict, StringComparer.Ordinal);
                foreach (KeyValuePair<string, MapAction> original in buttonOriginals) buttons[original.Key] = (ButtonMapAction)original.Value;
                Diff(ActionKind.Button, buttons, other.buttonActionDict, layer, variant);
                return variant;
            }
            catch (Exception exception) when (exception is InvalidOperationException || exception is ArgumentException || exception is JsonException ||
                exception is KeyNotFoundException || exception is NullReferenceException)
            {
                return null;
            }
        }

        // "S,HOLD_PRESS_TIME" and "S,TURBO_PERIOD" on a button whose own binding uses that time are the button's own time (JsmPerButtonTiming):
        // they are written into its funcs, and holding the button does not change any other button's timing.
        private static bool IsOwnButtonTiming(UniversalProfile model, ProfileModeShift shift, ProfileModeShiftLine line)
        {
            if (!JsmPerButtonTiming.IsTimingCommand(line.Command)) return false;
            JsmButtonTarget target = JsmButtonMap.ForName(shift.Button).FirstOrDefault(item => item.ActivationCode != null);
            if (target == null) return false;
            JsmButtonRead read = JsmMergeCompiler.Read(model, target.Button);
            return read.Kind == JsmReadKind.Exact && read.Value != null && read.Value.Items.Any(item => JsmTimingSettings.Uses(line.Command, item));
        }

        private static readonly PropertyInfo[] ShiftableProperties = typeof(Profile).GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(property => property.CanRead && property.CanWrite && property.GetIndexParameters().Length == 0 && !NotShifted.Contains(property.Name) &&
                (property.PropertyType.IsPrimitive || property.PropertyType.IsEnum || property.PropertyType == typeof(string) ||
                 (property.PropertyType.IsValueType && !property.PropertyType.IsGenericType)))
            .ToArray();

        private static void Diff<T>(ActionKind kind, Dictionary<string, T> live, Dictionary<string, T> shifted, ActionLayer layer, Variant variant)
            where T : MapAction
        {
            foreach (KeyValuePair<string, T> pair in shifted)
            {
                if (!live.TryGetValue(pair.Key, out T now)) continue;
                if (Describe(layer, now) == Describe(layer, pair.Value)) continue;
                variant.Actions.Add((kind, pair.Key, pair.Value));
            }
        }

        // An action as the profile file would write it, so two actions are the same when they would be saved the same.
        private static string Describe(ActionLayer layer, MapAction action)
        {
            MapActionSerializer serializer = MapActionSerializerFactory.CreateSerializer(layer, action);
            return JsonConvert.SerializeObject(serializer);
        }

        // ---- swapping --------------------------------------------------------------------------------

        private void Apply(Profile profile, ActionLayer layer, Variant variant)
        {
            foreach (KeyValuePair<PropertyInfo, object> pair in variant.ProfileValues)
            {
                PropertyInfo property = pair.Key;
                object before = property.GetValue(profile);
                property.SetValue(profile, pair.Value);
                undo.Add(() => property.SetValue(profile, before));
            }

            foreach ((ActionKind kind, string id, MapAction action) in variant.Actions)
            {
                MapAction old = Slot(layer, kind, id);
                if (old == null) continue;
                if (kind == ActionKind.Button)
                {
                    // Swapped by SettleButtons once the button is not mid press.
                    if (!buttonOriginals.ContainsKey(id)) buttonOriginals[id] = old;
                    buttonDesired[id] = action;
                    continue;
                }

                Place(layer, kind, id, old, action);
                string slotId = id;
                ActionKind slotKind = kind;
                MapAction replaced = old;
                MapAction inserted = action;
                undo.Add(() => Place(layer, slotKind, slotId, inserted, replaced));
            }
        }

        private void Place(ActionLayer layer, ActionKind kind, string id, MapAction from, MapAction to)
        {
            release(from);
            switch (kind)
            {
                case ActionKind.Stick: layer.stickActionDict[id] = (StickMapAction)to; break;
                case ActionKind.Trigger: layer.triggerActionDict[id] = (TriggerMapAction)to; break;
                case ActionKind.Gyro: layer.gyroActionDict[id] = (GyroMapAction)to; break;
                case ActionKind.Touchpad: layer.touchpadActionDict[id] = (TouchpadMapAction)to; break;
                case ActionKind.DPad: layer.dpadActionDict[id] = (DPadMapAction)to; break;
                default: layer.buttonActionDict[id] = (ButtonMapAction)to; break;
            }

            if (layer.normalActionDict.ContainsKey(id)) layer.normalActionDict[id] = to;
            swapped(kind, id, from, to);
        }

        private static MapAction Slot(ActionLayer layer, ActionKind kind, string id)
        {
            switch (kind)
            {
                case ActionKind.Stick: return layer.stickActionDict.TryGetValue(id, out StickMapAction stick) ? stick : null;
                case ActionKind.Trigger: return layer.triggerActionDict.TryGetValue(id, out TriggerMapAction trigger) ? trigger : null;
                case ActionKind.Gyro: return layer.gyroActionDict.TryGetValue(id, out GyroMapAction gyro) ? gyro : null;
                case ActionKind.Touchpad: return layer.touchpadActionDict.TryGetValue(id, out TouchpadMapAction touchpad) ? touchpad : null;
                case ActionKind.DPad: return layer.dpadActionDict.TryGetValue(id, out DPadMapAction dpad) ? dpad : null;
                default: return layer.buttonActionDict.TryGetValue(id, out ButtonMapAction button) ? button : null;
            }
        }
    }
}
