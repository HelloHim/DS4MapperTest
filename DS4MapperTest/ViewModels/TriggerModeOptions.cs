using System;
using System.Collections.Generic;
using System.Linq;
using DS4MapperTest.ButtonActions;
using DS4MapperTest.MapperUtil;
using DS4MapperTest.TriggerActions;

namespace DS4MapperTest.ViewModels
{
    public enum TriggerBindingMode
    {
        NoFull, NoSkip, NoSkipExclusive, MaySkip, MustSkip, MaySkipR, MustSkipR,
        XLeft, XRight, Mouse, NoAction,
    }

    public sealed class TriggerModeChoice
    {
        public TriggerBindingMode ChoiceValue { get; }
        public string DisplayName { get; }
        public string Description { get; }

        public TriggerModeChoice(TriggerBindingMode mode, string name, string description)
        {
            ChoiceValue = mode;
            DisplayName = name;
            Description = description;
        }
    }

    public static class TriggerModeOptions
    {
        public static IReadOnlyList<TriggerModeChoice> All { get; } = new[]
        {
            new TriggerModeChoice(TriggerBindingMode.NoFull, "NO_FULL", "Only the light press button exists. The full pull is ignored."),
            new TriggerModeChoice(TriggerBindingMode.NoSkip, "NO_SKIP", "Light press fires first, then the full pull adds on top."),
            new TriggerModeChoice(TriggerBindingMode.NoSkipExclusive, "NO_SKIP_EXCLUSIVE", "Light press is held until the full pull, which replaces it, and comes back when you ease off."),
            new TriggerModeChoice(TriggerBindingMode.MaySkip, "MAY_SKIP", "Waits briefly to see if you are squeezing fast. A fast squeeze fires only the full pull; a slow pull fires the light press and can still reach the full pull."),
            new TriggerModeChoice(TriggerBindingMode.MustSkip, "MUST_SKIP", "Like MAY_SKIP, but the full pull only works as a quick squeeze."),
            new TriggerModeChoice(TriggerBindingMode.MaySkipR, "MAY_SKIP_R", "Like MAY_SKIP, but the light press fires at once and is taken back if you squeeze fast to the end."),
            new TriggerModeChoice(TriggerBindingMode.MustSkipR, "MUST_SKIP_R", "Like MUST_SKIP, but the light press fires at once and is taken back if you squeeze fast to the end."),
            new TriggerModeChoice(TriggerBindingMode.XLeft, "X_LT", "Drives the virtual left trigger. Light press and full pull button bindings are inactive."),
            new TriggerModeChoice(TriggerBindingMode.XRight, "X_RT", "Drives the virtual right trigger. Light press and full pull button bindings are inactive."),
            new TriggerModeChoice(TriggerBindingMode.Mouse, "Mouse", "Moves the pointer as you pull the trigger."),
            new TriggerModeChoice(TriggerBindingMode.NoAction, "No Action", "This trigger produces no output."),
        };

        public static bool HasFullStage(TriggerBindingMode mode) => mode >= TriggerBindingMode.NoSkip && mode <= TriggerBindingMode.MustSkipR;
        public static bool UsesThreshold(TriggerBindingMode mode) => mode == TriggerBindingMode.NoFull || HasFullStage(mode);
        public static bool UsesSkipDelay(TriggerBindingMode mode) => mode >= TriggerBindingMode.MaySkip && mode <= TriggerBindingMode.MustSkipR;
        public static TriggerModeChoice Choice(TriggerBindingMode mode) => All[(int)mode];

        public static TriggerBindingMode Read(TriggerMapAction action)
        {
            return action switch
            {
                TriggerDualStageAction dual => (TriggerBindingMode)(1 + (int)dual.TriggerStateMode),
                TriggerButtonAction => TriggerBindingMode.NoFull,
                TriggerTranslate translate => translate.OutputData.JoypadCode == JoypadActionCodes.X360_RT ? TriggerBindingMode.XRight : TriggerBindingMode.XLeft,
                TriggerMouse => TriggerBindingMode.Mouse,
                _ => TriggerBindingMode.NoAction,
            };
        }

        public static string BindingLossWarning(TriggerMapAction action, TriggerBindingMode next)
        {
            bool soft = !UsesThreshold(next) && HasBindings(SoftButton(action));
            bool full = !HasFullStage(next) && action is TriggerDualStageAction dual && HasBindings(dual.FullPullActButton);
            if (!soft && !full) return null;
            string bindings = soft && full ? "light press and full pull bindings" : soft ? "light press bindings" : "full pull bindings";
            return "Changing to " + Choice(next).DisplayName + " removes the " + bindings + ". Continue?";
        }

        private static bool HasBindings(AxisDirButton button) => button != null && button.ActionFuncs.Count != 0;

        private static AxisDirButton SoftButton(TriggerMapAction action) => action is TriggerButtonAction button ? button.EventButton :
            (action as TriggerDualStageAction)?.SoftPullActButton;

        // A UI mode change keeps shared settings and independent copies of every
        // binding supported by the destination. Callers confirm any binding loss first.
        public static TriggerMapAction Create(TriggerMapAction old, TriggerBindingMode mode)
        {
            TriggerMapAction result;
            if (HasFullStage(mode))
            {
                TriggerDualStageAction dual = new TriggerDualStageAction
                {
                    TriggerStateMode = (TriggerDualStageAction.DualStageMode)((int)mode - 1),
                };
                if (old is TriggerDualStageAction previous)
                {
                    dual.DeadMod.DeadZone = previous.DeadMod.DeadZone;
                    dual.DeadMod.AntiDeadZone = previous.DeadMod.AntiDeadZone;
                    dual.DeadMod.MaxZone = previous.DeadMod.MaxZone;
                    dual.HairTrigger = previous.HairTrigger;
                    dual.TriggerSkipDelay = previous.TriggerSkipDelay;
                    dual.ForceHipTime = previous.ForceHipTime;
                    dual.SoftPullActionHapticsIntensity = previous.SoftPullActionHapticsIntensity;
                    dual.FullPullActionHapticsIntensity = previous.FullPullActionHapticsIntensity;
                    dual.FullPullActButton = (AxisDirButton)previous.FullPullActButton.DuplicateAction();
                }
                else if (old is TriggerButtonAction button)
                {
                    dual.DeadMod.DeadZone = button.DeadZone.DeadZone;
                    dual.HairTrigger = button.HairTrigger;
                }
                if (SoftButton(old) is AxisDirButton soft) dual.SoftPullActButton = (AxisDirButton)soft.DuplicateAction();
                dual.ChangedProperties.UnionWith(new[] { "Name", "DualStageMode", "DeadZone", "HairTrigger", "AntiDeadZone", "MaxZone",
                    "HipFireDelay", "ForceHipFireTime", "SoftPullHapticsIntensity", "FullPullHapticsIntensity", "SoftPullButton", "FullPullButton" });
                result = dual;
            }
            else if (mode == TriggerBindingMode.NoFull)
            {
                TriggerButtonAction button = new TriggerButtonAction();
                if (old is TriggerDualStageAction dual)
                {
                    button.DeadZone.DeadZone = dual.DeadMod.DeadZone;
                    button.HairTrigger = dual.HairTrigger;
                }
                if (SoftButton(old) is AxisDirButton soft) button.EventButton = (AxisDirButton)soft.DuplicateAction();
                button.ChangedProperties.UnionWith(new[] { "Name", "DeadZone", "HairTrigger", "OutputBinding" });
                result = button;
            }
            else if (mode == TriggerBindingMode.XLeft || mode == TriggerBindingMode.XRight)
            {
                TriggerTranslate translate = new TriggerTranslate();
                translate.OutputData.JoypadCode = mode == TriggerBindingMode.XLeft ? JoypadActionCodes.X360_LT : JoypadActionCodes.X360_RT;
                if (old is TriggerTranslate previous)
                {
                    translate.DeadMod.DeadZone = previous.DeadMod.DeadZone;
                    translate.DeadMod.AntiDeadZone = previous.DeadMod.AntiDeadZone;
                    translate.DeadMod.MaxZone = previous.DeadMod.MaxZone;
                }
                translate.ChangedProperties.UnionWith(new[] { "Name", "OutputTrigger", "DeadZone", "AntiDeadZone", "MaxZone" });
                result = translate;
            }
            else result = mode == TriggerBindingMode.Mouse ? new TriggerMouse() : new TriggerNoAction();

            result.CopyBaseMapProps(old);
            result.Name = old.Name;
            result.Id = old.Id;
            if (result is TriggerMouse mouse) mouse.DirectionDegrees = TriggerMouse.DefaultDirectionForSide(mouse.TriggerDef.trigCode);
            return result;
        }
    }
}