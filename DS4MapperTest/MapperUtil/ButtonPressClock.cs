using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace DS4MapperTest.MapperUtil
{
    // When each activation button went down, sampled once a report before the buttons are
    // processed. A Simultaneous Press pairs two buttons only when the second is pressed
    // within the window of the first (JoyShockMapper's WaitSim), so it needs the age of its
    // partner's press, not just whether the partner is held. Kept in the profile so a profile
    // switch starts clean.
    public sealed class ButtonPressClock
    {
        private readonly Dictionary<JoypadActionCodes, Stopwatch> since = new Dictionary<JoypadActionCodes, Stopwatch>();
        private readonly HashSet<JoypadActionCodes> down = new HashSet<JoypadActionCodes>();

        public ButtonPressClock()
        {
            // One watch per code up front: nothing is allocated while mapping.
            foreach (JoypadActionCodes code in Enum.GetValues<JoypadActionCodes>())
            {
                since.TryAdd(code, new Stopwatch());
            }
        }

        public void Sample(Mapper mapper, IReadOnlyList<JoypadActionCodes> codes)
        {
            for (int i = 0; i < codes.Count; i++)
            {
                JoypadActionCodes code = codes[i];
                if (mapper.IsButtonActive(code))
                {
                    if (down.Add(code))
                    {
                        since[code].Restart();
                    }
                }
                else if (down.Remove(code))
                {
                    since[code].Reset();
                }
            }
        }

        // How long the button has been held, when it is held and was sampled going down.
        public bool TryGetPressAge(JoypadActionCodes code, out long milliseconds)
        {
            milliseconds = 0;
            if (!down.Contains(code) || !since.TryGetValue(code, out Stopwatch watch))
            {
                return false;
            }

            milliseconds = watch.ElapsedMilliseconds;
            return true;
        }
    }
}
