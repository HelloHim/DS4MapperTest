using DS4MapperTest.Universal;
using System;
using System.Collections.Generic;

namespace DS4MapperTest.Jsm.Commands
{
    // SL and SR, the side buttons (JSM_PLAN.md 2.3).
    //
    // What they are. JoyShockMapper has four side buttons: LSL, LSR on the left and RSL, RSR on the right
    // (ButtonID). "SL" and "SR" are names that stand for two of them: SL is LSL and RSL (the SL button of a
    // left and of a right Joy-Con, or the left paddles of an Xbox Elite), SR is LSR and RSR. The README
    // (section 1.7: "SL + SR = GYRO_OFF GYRO_INVERT") and the shipped xbox_joycons.txt ("SL+SR = X_RS")
    // use them as ordinary buttons, in bindings and as the chord or partner of a combination, so this app
    // accepts them wherever a button can appear.
    //
    // What JoyShockMapper itself does (checked against commit bb69784). main.cpp registers "SL" as two
    // commands (LSL and RSL) and "SR" as two (LSR and RSR), so "SL = X" and "X,SL = Y" set both buttons.
    // The chord part of "A,B", "A+B" and "A*B" is read with operator>>(ButtonID), which knows no "SL" and
    // gives INVALID, so JSM's own getModifiedCmd declines "SL+SR" and "SL,X" ("Unrecognized command"),
    // although README 1.7 and the shipped xbox_joycons.txt write them. This app follows the README: the
    // meaning below is the one those two describe.
    //
    // Meaning of a line that mentions SL or SR:
    //  - As the name ("SL = X", "L,SL = X", "L+SL = X"): the line is applied once for LSL and once for RSL
    //    (SR: LSR and RSR), exactly like two commands of the same name.
    //  - As the chord part ("SL,E = X", "SL+E = X"): once for LSL and once for RSL as the partner.
    //  - SL or SR on both sides of a combination ("SL+SR", "SL*SR", "SL,SR"): each side is paired with the
    //    same side only, which gives LSL with LSR and RSL with RSR (one pair per Joy-Con or paddle pair).
    //    The unlike pairs LSL with RSR and RSL with LSR are not built. Each simultaneous or diagonal pair is
    //    stored under both of its buttons, as for any "A+B".
    //  - SL, SR next to an explicit side button ("LSL+SR"): the alias expands to both of its buttons.
    //
    // The app's inputs (UniversalInputId, the same table as UniversalMapper's BtnLSideL, BtnLSideR,
    // BtnRSideL, BtnRSideR):
    //     LSL -> LeftSidePrimary     LSR -> LeftSideSecondary
    //     RSL -> RightSidePrimary    RSR -> RightSideSecondary
    //     SL  -> LeftSidePrimary and RightSidePrimary
    //     SR  -> LeftSideSecondary and RightSideSecondary
    // A controller that supplies none of these inputs (most pads) cannot press a binding written on them.
    // That is not an error in the text: the translator (Step 5) drops the binding for that controller and
    // reports it as an inert line (JSM0402, a warning), the way the existing runtime compiler drops bindings
    // a controller cannot supply. A controller with only one side (a single Joy-Con) keeps the half that it has.
    public static class JsmSideButtons
    {
        public static bool IsAlias(string name)
        {
            return name == "SL" || name == "SR";
        }

        public static bool IsSideButton(JsmButton button)
        {
            return button == JsmButton.LSL || button == JsmButton.LSR || button == JsmButton.RSL || button == JsmButton.RSR;
        }

        // SL -> LSL, RSL; SR -> LSR, RSR; any other name -> empty.
        public static IReadOnlyList<JsmButton> Expand(string name)
        {
            switch (name)
            {
                case "SL": return new[] { JsmButton.LSL, JsmButton.RSL };
                case "SR": return new[] { JsmButton.LSR, JsmButton.RSR };
                default: return Array.Empty<JsmButton>();
            }
        }

        // The app input a side button stands for. Null for every other button.
        public static UniversalInputId? InputOf(JsmButton button)
        {
            switch (button)
            {
                case JsmButton.LSL: return UniversalInputId.LeftSidePrimary;
                case JsmButton.LSR: return UniversalInputId.LeftSideSecondary;
                case JsmButton.RSL: return UniversalInputId.RightSidePrimary;
                case JsmButton.RSR: return UniversalInputId.RightSideSecondary;
                default: return null;
            }
        }

        // True when 'a' and 'b' are on the same side: LSL with LSR, RSL with RSR.
        public static bool SameSide(JsmButton a, JsmButton b)
        {
            return IsSideButton(a) && IsSideButton(b) && a.ToString()[0] == b.ToString()[0];
        }
    }
}
