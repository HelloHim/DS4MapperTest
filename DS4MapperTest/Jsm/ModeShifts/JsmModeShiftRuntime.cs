using DS4MapperTest.Jsm.Translation;
using DS4MapperTest.MapperUtil;
using System;
using System.Collections.Generic;
using System.Linq;

namespace DS4MapperTest.Jsm.ModeShifts
{
    // Runs the profile's mode shifts: while a shift's button is held its settings are in force, and when several are held the one pressed
    // last wins a setting they both give (JSM-docs, "Modeshifts"). A setting is put back when no held shift gives it any more.
    public sealed class JsmModeShiftRuntime
    {
        private sealed class Applied
        {
            public string Value;
            public Action Restore;
        }

        private Profile current;
        private readonly List<string> pressOrder = new List<string>();
        private readonly Dictionary<string, Applied> applied = new Dictionary<string, Applied>(StringComparer.Ordinal);

        // The buttons held now, oldest press first.
        public IReadOnlyList<string> Held => pressOrder;

        // The settings in force and their values.
        public IReadOnlyDictionary<string, string> Active => applied.ToDictionary(pair => pair.Key, pair => pair.Value.Value, StringComparer.Ordinal);

        // Called every poll. 'isHeld' answers for a button by its activation code.
        public void Update(Profile profile, ActionLayer layer, Func<JoypadActionCodes, bool> isHeld)
        {
            if (!ReferenceEquals(profile, current))
            {
                Reset();
                current = profile;
            }

            if (profile == null || profile.ModeShifts.Count == 0)
            {
                if (applied.Count > 0 || pressOrder.Count > 0) Reset();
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

            // Buttons of a shift that is gone.
            pressOrder.RemoveAll(button => profile.ModeShifts.All(shift => shift.Button != button));

            Dictionary<string, string> wanted = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (string button in pressOrder)
            {
                foreach (ProfileModeShift shift in profile.ModeShifts.Where(item => item.Button == button))
                {
                    foreach (ProfileModeShiftLine line in shift.Lines) wanted[line.Command] = line.Value;
                }
            }

            foreach (string command in applied.Keys.ToList())
            {
                if (wanted.TryGetValue(command, out string value) && value == applied[command].Value) continue;
                applied[command].Restore?.Invoke();
                applied.Remove(command);
            }

            foreach (KeyValuePair<string, string> pair in wanted)
            {
                if (applied.ContainsKey(pair.Key)) continue;
                Action restore = JsmModeShiftSettings.Apply(profile, layer, pair.Key, pair.Value);
                if (restore != null) applied[pair.Key] = new Applied { Value = pair.Value, Restore = restore };
            }
        }

        // Puts every setting back (the profile changed, or the mapper stopped).
        public void Reset()
        {
            foreach (Applied item in applied.Values) item.Restore?.Invoke();
            applied.Clear();
            pressOrder.Clear();
        }
    }
}
