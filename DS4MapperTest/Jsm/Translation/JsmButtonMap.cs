using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.MapperUtil;
using DS4MapperTest.Universal;
using DS4MapperTest.Universal.Mapping;
using System;
using System.Collections.Generic;
using System.Linq;

namespace DS4MapperTest.Jsm.Translation
{
    // Where a JSM button's binding lives in a UniversalProfile.
    public enum JsmSlotKind
    {
        // A ButtonAction (or ButtonNoAction) bound to a button input.
        Button,

        // One direction of the DPadAction bound to the four D-pad inputs (they share one action).
        DPadDirection,

        // One direction of the StickPadAction bound to a stick (JSM's NO_MOUSE stick mode).
        StickDirection,

        // The soft pull of a trigger: a ButtonAction or TriggerButtonAction bound to the trigger,
        // or the SoftPull of a TriggerDualStageAction.
        TriggerSoftPull,

        // The full pull of a trigger: the FullPull of a TriggerDualStageAction bound to the
        // trigger, otherwise the ButtonAction of the trigger's full pull button input.
        TriggerFullPull,
    }

    // One JSM button and the model slot(s) it writes.
    public sealed class JsmButtonTarget
    {
        public JsmButton Button { get; }
        public JsmSlotKind Kind { get; }

        // The inputs the binding is written to. Two for CAPTURE (Capture and the touchpad
        // click); one otherwise. For a direction: the D-pad input or stick.
        // For a full pull: the trigger, then the full pull button input.
        public IReadOnlyList<UniversalInputId> Inputs { get; }

        // "Up", "Down", "Left" or "Right" for a direction slot (the Bindings key).
        public string Direction { get; }

        // The JoypadActionCodes a SimultaneousPress uses to watch this button, or null when the
        // button is not one of UniversalMapper's activation candidates (it cannot be a partner).
        public JoypadActionCodes? ActivationCode { get; }

        public string Name => JsmButtons.NameOf(Button);

        internal JsmButtonTarget(JsmButton button, JsmSlotKind kind, UniversalInputId[] inputs, string direction, JoypadActionCodes? activationCode)
        {
            Button = button;
            Kind = kind;
            Inputs = inputs;
            Direction = direction;
            ActivationCode = activationCode;
        }

        public override string ToString() => Name;
    }

    // JsmButton -> model slot, for every official JSM button the app can hold
    //. Every other button stays
    // in the command table but has no slot yet (Unmapped says why).
    public static class JsmButtonMap
    {
        private static readonly List<JsmButtonTarget> targets = new List<JsmButtonTarget>();
        private static readonly Dictionary<JsmButton, JsmButtonTarget> byButton = new Dictionary<JsmButton, JsmButtonTarget>();

        static JsmButtonMap()
        {
            Button(JsmButton.N, UniversalInputId.FaceButtonNorth, JoypadActionCodes.BtnNorth);
            Button(JsmButton.E, UniversalInputId.FaceButtonEast, JoypadActionCodes.BtnEast);
            Button(JsmButton.S, UniversalInputId.FaceButtonSouth, JoypadActionCodes.BtnSouth);
            Button(JsmButton.W, UniversalInputId.FaceButtonWest, JoypadActionCodes.BtnWest);
            Button(JsmButton.L, UniversalInputId.LeftShoulder, JoypadActionCodes.BtnLShoulder);
            Button(JsmButton.R, UniversalInputId.RightShoulder, JoypadActionCodes.BtnRShoulder);
            Button(JsmButton.MINUS, UniversalInputId.View, JoypadActionCodes.BtnSelect);
            Button(JsmButton.PLUS, UniversalInputId.Menu, JoypadActionCodes.BtnStart);
            Button(JsmButton.HOME, UniversalInputId.System, JoypadActionCodes.BtnMode);
            Add(JsmButton.CAPTURE, JsmSlotKind.Button, new[] { UniversalInputId.Capture, UniversalInputId.PrimaryTouchSurfaceClick }, null, JoypadActionCodes.BtnCapture);
            Button(JsmButton.L3, UniversalInputId.LeftStickClick, JoypadActionCodes.BtnThumbL);
            Button(JsmButton.R3, UniversalInputId.RightStickClick, JoypadActionCodes.BtnThumbR);
            Button(JsmButton.LSL, UniversalInputId.LeftSidePrimary, JoypadActionCodes.BtnLSideL);
            Button(JsmButton.LSR, UniversalInputId.LeftSideSecondary, JoypadActionCodes.BtnLSideR);
            Button(JsmButton.RSL, UniversalInputId.RightSidePrimary, JoypadActionCodes.BtnRSideL);
            Button(JsmButton.RSR, UniversalInputId.RightSideSecondary, JoypadActionCodes.BtnRSideR);
            Button(JsmButton.MIC, UniversalInputId.Mute, null);
            Button(JsmButton.TOUCH, UniversalInputId.PrimaryTouchContact, null);

            Add(JsmButton.UP, JsmSlotKind.DPadDirection, new[] { UniversalInputId.DPadUp }, "Up", null);
            Add(JsmButton.DOWN, JsmSlotKind.DPadDirection, new[] { UniversalInputId.DPadDown }, "Down", null);
            Add(JsmButton.LEFT, JsmSlotKind.DPadDirection, new[] { UniversalInputId.DPadLeft }, "Left", null);
            Add(JsmButton.RIGHT, JsmSlotKind.DPadDirection, new[] { UniversalInputId.DPadRight }, "Right", null);

            Add(JsmButton.ZL, JsmSlotKind.TriggerSoftPull, new[] { UniversalInputId.LeftTrigger }, null, JoypadActionCodes.AxisLTrigger);
            Add(JsmButton.ZR, JsmSlotKind.TriggerSoftPull, new[] { UniversalInputId.RightTrigger }, null, JoypadActionCodes.AxisRTrigger);
            Add(JsmButton.ZLF, JsmSlotKind.TriggerFullPull, new[] { UniversalInputId.LeftTrigger, UniversalInputId.LeftTriggerFullPull }, null, JoypadActionCodes.LTFullPull);
            Add(JsmButton.ZRF, JsmSlotKind.TriggerFullPull, new[] { UniversalInputId.RightTrigger, UniversalInputId.RightTriggerFullPull }, null, JoypadActionCodes.RTFullPull);

            Add(JsmButton.LUP, JsmSlotKind.StickDirection, new[] { UniversalInputId.LeftStick }, "Up", null);
            Add(JsmButton.LDOWN, JsmSlotKind.StickDirection, new[] { UniversalInputId.LeftStick }, "Down", null);
            Add(JsmButton.LLEFT, JsmSlotKind.StickDirection, new[] { UniversalInputId.LeftStick }, "Left", null);
            Add(JsmButton.LRIGHT, JsmSlotKind.StickDirection, new[] { UniversalInputId.LeftStick }, "Right", null);
            Add(JsmButton.RUP, JsmSlotKind.StickDirection, new[] { UniversalInputId.RightStick }, "Up", null);
            Add(JsmButton.RDOWN, JsmSlotKind.StickDirection, new[] { UniversalInputId.RightStick }, "Down", null);
            Add(JsmButton.RLEFT, JsmSlotKind.StickDirection, new[] { UniversalInputId.RightStick }, "Left", null);
            Add(JsmButton.RRIGHT, JsmSlotKind.StickDirection, new[] { UniversalInputId.RightStick }, "Right", null);

            // The stick rings: virtual buttons the mapper presses from the stick (LEFT_RING_MODE, RIGHT_RING_MODE), in every stick mode.
            Button(JsmButton.LRING, UniversalInputId.LeftStickRing, null);
            Button(JsmButton.RRING, UniversalInputId.RightStickRing, null);

            // The motion stick and leaning (MOTION_STICK_MODE, LEAN_THRESHOLD): virtual buttons the mapper presses from the gravity.
            Button(JsmButton.MUP, UniversalInputId.MotionStickUp, null);
            Button(JsmButton.MDOWN, UniversalInputId.MotionStickDown, null);
            Button(JsmButton.MLEFT, UniversalInputId.MotionStickLeft, null);
            Button(JsmButton.MRIGHT, UniversalInputId.MotionStickRight, null);
            Button(JsmButton.MRING, UniversalInputId.MotionStickRing, null);
            Button(JsmButton.LEAN_LEFT, UniversalInputId.LeanLeft, null);
            Button(JsmButton.LEAN_RIGHT, UniversalInputId.LeanRight, null);

            // The touch stick and the touch grid (TouchpadActions.JsmTouchpad), for a touchpad with no action of the app's own.
            Button(JsmButton.TUP, UniversalInputId.TouchStickUp, null);
            Button(JsmButton.TDOWN, UniversalInputId.TouchStickDown, null);
            Button(JsmButton.TLEFT, UniversalInputId.TouchStickLeft, null);
            Button(JsmButton.TRIGHT, UniversalInputId.TouchStickRight, null);
            Button(JsmButton.TRING, UniversalInputId.TouchStickRing, null);
            for (int i = 0; i < 25; i++)
            {
                Button(JsmButton.T1 + i, (UniversalInputId)((int)UniversalInputId.TouchGrid1 + i), null);
            }

            // JSM-CC's extra buttons: the stick touch sensors and SDL's misc buttons by number.
            Button(JsmButton.LTOUCH, UniversalInputId.LeftStickTouch, JoypadActionCodes.LSTouch);
            Button(JsmButton.RTOUCH, UniversalInputId.RightStickTouch, JoypadActionCodes.RSTouch);
            Button(JsmButton.MISC1, UniversalInputId.MiscButton1, JoypadActionCodes.MiscButton1);
            Button(JsmButton.MISC2, UniversalInputId.MiscButton2, JoypadActionCodes.MiscButton2);
            Button(JsmButton.MISC3, UniversalInputId.MiscButton3, JoypadActionCodes.MiscButton3);
            Button(JsmButton.MISC4, UniversalInputId.MiscButton4, JoypadActionCodes.MiscButton4);
            Button(JsmButton.MISC5, UniversalInputId.MiscButton5, JoypadActionCodes.MiscButton5);
            Button(JsmButton.MISC6, UniversalInputId.MiscButton6, JoypadActionCodes.MiscButton6);
        }

        public static IReadOnlyList<JsmButtonTarget> Targets => targets;

        public static bool TryGet(JsmButton button, out JsmButtonTarget target)
        {
            return byButton.TryGetValue(button, out target);
        }

        // The buttons a command name stands for: SL and SR are two each.
        public static IReadOnlyList<JsmButtonTarget> ForName(string name)
        {
            if (JsmSideButtons.IsAlias(name))
            {
                return JsmSideButtons.Expand(name).Select(button => byButton[button]).ToArray();
            }

            return JsmButtons.TryParse(name, out JsmButton parsed) && byButton.TryGetValue(parsed, out JsmButtonTarget target)
                ? new[] { target }
                : Array.Empty<JsmButtonTarget>();
        }

        // Why a button has no slot (null for a mapped button).
        public static string Unmapped(JsmButton button)
        {
            if (byButton.ContainsKey(button)) return null;
            if (button == JsmButton.LMINI || button == JsmButton.RMINI)
                return "the mini shoulder buttons are the controller's SDL Misc buttons (Misc 2 and 3 on the G7 Pro 8K and Flydigi Apex 5, Misc 4 and 5 on the Flydigi Vader 5 Pro) or paddles (8BitDo Pro 3 and Ultimate 2), which the app names MISC2 to MISC5 and by paddle";
            return "this button has no input in the app";
        }

        // True when the app's runtime can deliver the input (UniversalLegacyBindingMap has a
        // legacy binding for it). The side buttons have none yet: a binding written to them is
        // kept in the profile but does nothing until the app drives those inputs.
        public static bool HasRuntimeBinding(UniversalInputId input)
        {
            return UniversalLegacyBindingMap.TryGetBinding(input, out _);
        }

        private static void Button(JsmButton button, UniversalInputId input, JoypadActionCodes? activationCode)
        {
            Add(button, JsmSlotKind.Button, new[] { input }, null, activationCode);
        }

        private static void Add(JsmButton button, JsmSlotKind kind, UniversalInputId[] inputs, string direction, JoypadActionCodes? activationCode)
        {
            JsmButtonTarget target = new JsmButtonTarget(button, kind, inputs, direction, activationCode);
            targets.Add(target);
            byButton.Add(button, target);
        }
    }
}
