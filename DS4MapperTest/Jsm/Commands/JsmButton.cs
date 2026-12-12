using System;
using System.Collections.Generic;

namespace DS4MapperTest.Jsm.Commands
{
    // JoyShockMapper's ButtonID (JoyShockMapper.h), names as in the enum. NONE
    // is not a button but "no button" (an explicit non assignment). T1..T25 are
    // the virtual touchpad grid buttons; SL and SR are not in the enum (see JsmSideButtons: they
    // are names for two side buttons each). The last ten are JSM-CC buttons.
    public enum JsmButton
    {
        NONE,
        UP, DOWN, LEFT, RIGHT,
        L, ZL, MINUS, E, S, N, W, R, ZR, PLUS, HOME,
        LSL, LSR, RSL, RSR, L3, R3,
        LEAN_LEFT, LEAN_RIGHT, MIC,
        LUP, LDOWN, LLEFT, LRIGHT, LRING,
        RUP, RDOWN, RLEFT, RRIGHT, RRING,
        MUP, MDOWN, MLEFT, MRIGHT, MRING,
        TOUCH, ZLF, CAPTURE, ZRF,
        TUP, TDOWN, TLEFT, TRIGHT, TRING,
        T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, T11, T12, T13,
        T14, T15, T16, T17, T18, T19, T20, T21, T22, T23, T24, T25,

        // JSM-CC only buttons (they are not in upstream JoyShockMapper).
        LMINI, RMINI, LTOUCH, RTOUCH, MISC1, MISC2, MISC3, MISC4, MISC5, MISC6,
    }

    public static class JsmButtons
    {
        private static readonly Dictionary<string, JsmButton> byCommandName = BuildByCommandName();

        // The name used as a command or chord: "-" and "+" for MINUS and PLUS,
        // the enum name for every other button.
        public static string NameOf(JsmButton button)
        {
            switch (button)
            {
                case JsmButton.MINUS: return "-";
                case JsmButton.PLUS: return "+";
                default: return button.ToString();
            }
        }

        // Resolves a command name ("-", "+", "ZLF", "T7"). NONE and every name
        // that is not a single button return false. SL and SR stand for two buttons (JsmSideButtons).
        public static bool TryParse(string name, out JsmButton button)
        {
            if (name != null && byCommandName.TryGetValue(name, out button))
            {
                return true;
            }

            button = JsmButton.NONE;
            return false;
        }

        // The touch stick directions cannot be chord, simultaneous or diagonal partners.
        public static bool IsTouchStick(JsmButton button)
        {
            return button >= JsmButton.TUP && button <= JsmButton.TRING;
        }

        private static Dictionary<string, JsmButton> BuildByCommandName()
        {
            Dictionary<string, JsmButton> map = new Dictionary<string, JsmButton>(StringComparer.Ordinal);
            foreach (JsmButton button in (JsmButton[])Enum.GetValues(typeof(JsmButton)))
            {
                if (button != JsmButton.NONE)
                {
                    map[NameOf(button)] = button;
                }
            }

            return map;
        }
    }
}
