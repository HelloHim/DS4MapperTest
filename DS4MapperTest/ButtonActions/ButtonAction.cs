using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading.Tasks;
using DS4MapperTest.ActionUtil;
using DS4MapperTest.MapperUtil;

namespace DS4MapperTest.ButtonActions
{
    public class ButtonAction : ButtonMapAction
    {
        public const string ACTION_TYPE_NAME = "ButtonAction";

        public class PropertyKeyStrings
        {
            public const string NAME = "Name";
            public const string FUNCTIONS = "Functions";
        }

        private class PrivateStateData
        {
        }

        protected ButtonAction parentButtonAct;
        protected bool useParentActions;
        public bool UseParentActions => useParentActions;
        // Hold reference to usable PrivateStateData instance
        private PrivateStateData privateState;

        private List<OutputActionData> activeActions = new List<OutputActionData>();
        protected List<ActionFunc> actionFuncs = new List<ActionFunc>();
        protected List<ActionFunc> actionFuncCandidates = new List<ActionFunc>();

        // Cleared at start of event loop. Populated during event loop
        private List<ActionFunc> activeFuns = new List<ActionFunc>();

        // No press is under way: the button is up and no func is running. A mode shift swaps the action only then, so a press in progress
        // is never cut off.
        public bool IsIdle => !active && !stateData.state && activeFuns.Count == 0 && actionFuncCandidates.Count == 0;
        private List<ActionFunc> releaseFuns = new List<ActionFunc>();
        private List<ActionFunc> distanceFuns = new List<ActionFunc>();
        private List<int> removeFuncsCandiates = new List<int>();
        // Outputs let go of during this event, for ReleaseTogglesOf.
        private readonly List<OutputActionData> releasedOutputs = new List<OutputActionData>();

        private List<ActionFunc> usedFuncList;

        protected event EventHandler ActionFuncsUpdated;
        private event EventHandler<NotifyPropertyChangeArgs> NotifyPropertyChanged;

        public List<ActionFunc> ActionFuncs { get => actionFuncs; }

        public override double ButtonDistance
        {
            get
            {
                double result = 0.0;
                if (status) result = 1.0;
                return result;
            }
        }

        public override double AxisUnit
        {
            get
            {
                double result = 0.0;
                if (status) result = 1.0;
                return result;
            }
        }

        // Specify the input state of the button
        protected bool status;

        public ButtonAction()
        {
            privateState = new PrivateStateData();
            actionTypeName = ACTION_TYPE_NAME;
        }

        protected ButtonAction(ButtonAction parentAction)
        {
            if (parentAction != null)
            {
                this.CopyBaseProps(parentAction);

                foreach (ActionFunc func in parentAction.actionFuncs)
                {
                    actionFuncs.Add(ActionFuncCopyFactory.CopyFunc(func));
                }
                parentAction.hasLayeredAction = true;
                mappingId = parentAction.mappingId;

                this.parentAction = parentAction;
                this.parentButtonAct = parentAction;
                useParentActions = true;

                privateState = parentAction.privateState;
            }

            actionTypeName = ACTION_TYPE_NAME;
        }

        public ButtonAction(ActionFunc actionFunc)
        {
            actionFuncs.Add(actionFunc);
            privateState = new PrivateStateData();

            actionTypeName = ACTION_TYPE_NAME;
        }

        public ButtonAction(OutputActionData outputAction)
        {

            NormalPressFunc pressFunc = new NormalPressFunc(outputAction);
            actionFuncs.Add(pressFunc);
            privateState = new PrivateStateData();

            actionTypeName = ACTION_TYPE_NAME;
        }

        public ButtonAction(IEnumerable<OutputActionData> outputActions)
        {

            NormalPressFunc pressFunc = new NormalPressFunc(outputActions);
            actionFuncs.Add(pressFunc);
            privateState = new PrivateStateData();

            actionTypeName = ACTION_TYPE_NAME;
        }

        public override void Prepare(Mapper mapper, bool status, bool alterState = true)
        {
            if (this.status != status)
            {
                if (status)
                {
                    {
                        usedFuncList = actionFuncs;
                    }

                    ConfigureRegularPressInterruptDelay(usedFuncList);
                    actionFuncCandidates.AddRange(usedFuncList);
                    ClaimChordedPress(mapper, actionFuncCandidates);
                    BeginPressClaim(actionFuncCandidates);
                    if (alterState)
                    {
                        stateData.elapsed.Restart();
                    }
                }

                this.status = status;
                if (alterState)
                {
                    stateData.wasActive = stateData.state;
                    stateData.state = status;
                    stateData.axisNormValue = status ? 1.0 : 0.0;
                }

                active = true;
                activeEvent = true;
            }
        }

        private bool interruptFound = false;

        // A press a func has claimed (ActionFunc.claimsPress), and the funcs that started
        // during the current press, which a claim cancels.
        private bool pressClaimed;
        private readonly List<ActionFunc> startedThisPress = new List<ActionFunc>();

        // At a press: the funcs that can claim it are prepared first, so a double press's
        // second press is known before any other func reacts to it.
        protected void BeginPressClaim(List<ActionFunc> candidates)
        {
            pressClaimed = false;
            startedThisPress.Clear();
            if (candidates.Any(func => func.canClaimPress))
            {
                List<ActionFunc> ordered = candidates.Where(func => func.canClaimPress)
                    .Concat(candidates.Where(func => !func.canClaimPress)).ToList();
                candidates.Clear();
                candidates.AddRange(ordered);
            }
        }

        // 'claimer' owns the rest of the press: funcs that started during it are cancelled
        // without their outputs and armed Release Presses are disarmed. Funcs held on by a
        // toggle from an earlier press are left alone.
        private void ClaimPress(Mapper mapper, ActionFunc claimer)
        {
            pressClaimed = true;
            foreach (ActionFunc func in startedThisPress.Distinct().ToList())
            {
                if (ReferenceEquals(func, claimer)) continue;
                foreach (OutputActionData action in func.OutputActions)
                {
                    if (action.activatedEvent)
                    {
                        mapper.RunEventFromButton(action, false);
                    }

                    action.Release();
                    action.firstRun = true;
                }

                func.Release(mapper);
                activeFuns.RemoveAll(activeFunc => ReferenceEquals(activeFunc, func));
            }

            startedThisPress.RemoveAll(func => !ReferenceEquals(func, claimer));
            foreach (ActionFunc func in releaseFuns)
            {
                if (func is ReleaseFunc releaseFunc) releaseFunc.Disarm();
            }

            releaseFuns.Clear();

            // A double press takes the second press: the first press's tap never fires.
            DropDeferredTaps();
        }

        // A Chorded Press whose trigger is held when this input is pressed (the same
        // report counts) claims the press, like a JoyShockMapper chord: the input's
        // other functions do not fire for it, and the chorded outputs last until the
        // input is released. A press that started before the trigger keeps its other
        // functions. When several Chorded Presses claim one press they all fire
        // (JoyShockMapper uses only the latest pressed trigger, but the mapper does
        // not record press order). A Chorded Press left Unbound (Empty, the same
        // value as Always On) never claims a press and fires on every press, as before.
        protected static void ClaimChordedPress(Mapper mapper, List<ActionFunc> candidates)
        {
            bool claimed = false;
            foreach (ActionFunc func in candidates)
            {
                if (func is ChordedPressFunc chordedPress && chordedPress.ClaimsPress(mapper))
                {
                    claimed = true;
                    break;
                }
            }

            if (claimed)
            {
                candidates.RemoveAll(func => func is not ChordedPressFunc);
            }
        }

        // Steam Input delays the regular press whenever its Interruptable setting is on
        // and a Hold, Double or Simultaneous Press on the same input can still claim it.
        // With several of those present, the longest configured interval is the single
        // decision window, and an early release sends a short tap when it ends.
        // A Simultaneous Press holds the regular press back for its window whatever
        // Interruptable says (JoyShockMapper's WaitSim). With Interruptable off that is the
        // only wait, and a release inside it sends the regular press for one report at the
        // release, as JoyShockMapper does. With nothing else bound the regular press fires
        // immediately.
        protected static void ConfigureRegularPressInterruptDelay(IList<ActionFunc> funcs)
        {
            MigrateLegacyInterruptable(funcs);

            int simultaneousWindowMs = 0;
            foreach (ActionFunc func in funcs)
            {
                if (func is SimultaneousPressFunc simultaneous)
                {
                    simultaneousWindowMs = Math.Max(simultaneousWindowMs, simultaneous.SimultaneousPressTimeMs);
                }
            }

            int decisionWindowMs = 0;
            foreach (ActionFunc func in funcs)
            {
                switch (func)
                {
                    case HoldPressFunc hold:
                        decisionWindowMs = Math.Max(decisionWindowMs, hold.DurationMs);
                        break;
                    case DoublePressFunc doublePress:
                        decisionWindowMs = Math.Max(decisionWindowMs, doublePress.DurationMs);
                        break;
                    case SimultaneousPressFunc simultaneousPress:
                        decisionWindowMs = Math.Max(decisionWindowMs, simultaneousPress.SimultaneousPressTimeMs);
                        break;
                }
            }

            foreach (ActionFunc func in funcs)
            {
                if (func is NormalPressFunc regularPress)
                {
                    int regularWindowMs = regularPress.Interruptable ? decisionWindowMs : simultaneousWindowMs;
                    regularPress.ConfigureInterruptDelay(regularWindowMs, pulseAtEarlyRelease: !regularPress.Interruptable);
                    // The existing output path already knows how to cancel an
                    // active normal func when a press activator wins. With
                    // Interruptable off only a claimed press cancels it (a paired
                    // Simultaneous Press): a hold that fires does not.
                    regularPress.interruptable = regularPress.Interruptable && regularWindowMs > 0;
                }
            }
        }

        // Interruptable used to be saved on each Hold, Double and Simultaneous press. It now
        // lives only on the regular press. A legacy profile that switched it off on every
        // such activator (so the regular press never waited) becomes a regular press with
        // Interruptable off. Mixed settings keep the regular press waiting.
        public static void MigrateLegacyInterruptable(IList<ActionFunc> funcs)
        {
            int activators = 0;
            int legacyOff = 0;
            foreach (ActionFunc func in funcs)
            {
                bool? off = func switch
                {
                    HoldPressFunc hold => hold.LegacyNonInterruptable,
                    DoublePressFunc doublePress => doublePress.LegacyNonInterruptable,
                    SimultaneousPressFunc simultaneousPress => simultaneousPress.LegacyNonInterruptable,
                    _ => null,
                };

                if (off == null) continue;
                activators++;
                if (off == true) legacyOff++;
            }

            if (legacyOff == 0) return;

            foreach (ActionFunc func in funcs)
            {
                switch (func)
                {
                    case NormalPressFunc regularPress when legacyOff == activators:
                        regularPress.Interruptable = false;
                        break;
                    case HoldPressFunc hold:
                        hold.LegacyNonInterruptable = false;
                        break;
                    case DoublePressFunc doublePress:
                        doublePress.LegacyNonInterruptable = false;
                        break;
                    case SimultaneousPressFunc simultaneousPress:
                        simultaneousPress.LegacyNonInterruptable = false;
                        break;
                }
            }
        }

        public override void Event(Mapper mapper)
        {
            if (active)
            {
                if (status)
                {
                    // Activate current actions

                    // A press after a double press window has passed: its held back tap
                    // goes out first (JoyShockMapper raises it at that press).
                    FireDeferredTapsWhenWindowPassed(mapper);

                    // Check for new function candidates to add
                    int i = 0;
                    bool removed = false;
                    bool distanceNonInterruptable = false;
                    bool pressNonInterruptable = false;
                    distanceFuns.Clear();
                    double distancePercent = 0.0;
                    foreach (ActionFunc func in actionFuncCandidates)
                    {
                        if (pressClaimed && !func.claimsPress)
                        {
                            // A claimed press runs only the func that claimed it.
                            removeFuncsCandiates.Add(i);
                            removed = true;
                            i++;
                            continue;
                        }

                        func.Prepare(mapper, true, stateData);
                        if (func.claimsPress && !pressClaimed)
                        {
                            ClaimPress(mapper, func);
                        }

                        if (func.onRelease)
                        {
                            releaseFuns.Add(func);
                            removeFuncsCandiates.Add(i);
                            removed = true;
                        }
                        else if (func.onDistance)
                        {
                            distanceFuns.Add(func);
                            if (!func.interruptable && func.active)
                            {
                                distanceNonInterruptable = true;
                            }

                            if (func.distance > distancePercent)
                            {
                                distancePercent = func.distance;
                            }
                        }
                        else if (func.active)
                        {
                            if (func.canPressInterrupt)
                            {
                                pressNonInterruptable = true;
                            }

                            activeFuns.Add(func);
                            startedThisPress.Add(func);
                            removeFuncsCandiates.Add(i);
                            removed = true;
                        }

                        i++;
                    }

                    if (removed)
                    {
                        removeFuncsCandiates.Reverse();
                        foreach (int index in removeFuncsCandiates)
                        {
                            actionFuncCandidates.RemoveAt(index);
                        }

                        removeFuncsCandiates.Clear();
                    }

                    i = 0;
                    removed = false;

                    // Change DistanceFunc action states before other ActionFunc instances
                    if (distanceFuns.Count > 0)
                    {
                        foreach (ActionFunc func in distanceFuns)
                        {
                            bool shouldInterrupt = func.interruptable && func.distance < distancePercent;
                            if (func.active && !shouldInterrupt)
                            {
                                foreach (OutputActionData action in func.OutputActions)
                                {
                                    if (!action.checkTick)
                                    {
                                        if (action.processOutput)
                                        {
                                            action.ProcessAction();
                                        }

                                        if (action.breakSequence) break;
                                        mapper.RunEventFromButton(action, status);
                                        action.firstRun = false;
                                    }
                                    else
                                    {
                                        WrapTickProcess(action);
                                        if (action.ProcessTick())
                                        {
                                            mapper.RunEventFromButton(action, status);
                                            action.firstRun = false;
                                            action.EffectiveDurationMs = (int)(action.DurationMs / ButtonDistance);
                                        }
                                        else if (action.breakSequence)
                                        {
                                            break;
                                        }
                                    }
                                }
                            }
                            else if ((func.active && shouldInterrupt) ||
                                func.finished)
                            {
                                OutputActionDataEnumerator activeActionsEnumerator =
                                    new OutputActionDataEnumerator(func.OutputActions);
                                activeActionsEnumerator.MoveToEnd();
                                while (activeActionsEnumerator.MovePrevious())
                                {
                                    OutputActionData action = activeActionsEnumerator.Current;
                                    if (action.activatedEvent)
                                    {
                                        mapper.RunEventFromButton(action, false);
                                        action.Release();
                                    }

                                    action.firstRun = true;
                                }


                                func.Release(mapper);
                                removed = true;
                            }
                        }
                    }

                    i = 0;
                    removed = false;
                    foreach (ActionFunc func in activeFuns)
                    {
                        func.Event(mapper, stateData);
                        bool shouldInterrupt = func.interruptable && pressNonInterruptable;
                        bool outputStatus = func.outputActive;
                        if (func.active && !shouldInterrupt)
                        {
                            foreach (OutputActionData action in func.OutputActions)
                            {

                                if (!action.checkTick)
                                {
                                    if (action.processOutput) action.ProcessAction();
                                    if (action.breakSequence) break;

                                    if (processAction)
                                    {
                                        ProcessAction(mapper, outputStatus, action);
                                    }
                                    else if (analog)
                                    {
                                        mapper.RunEventFromAnalog(action, outputStatus, ButtonDistance, AxisUnit);
                                    }
                                    else
                                    {
                                        mapper.RunEventFromButton(action, outputStatus);
                                    }

                                    action.firstRun = false;
                                }
                                else if (action.checkTick)
                                {
                                    WrapTickProcess(action);
                                    if (action.ProcessTick())
                                    {
                                        if (processAction)
                                        {
                                            ProcessAction(mapper, outputStatus, action);
                                        }
                                        else if (analog)
                                        {
                                            mapper.RunEventFromAnalog(action, outputStatus, ButtonDistance, AxisUnit);
                                        }
                                        else
                                        {
                                            mapper.RunEventFromButton(action, outputStatus);
                                        }

                                        action.firstRun = false;
                                        action.EffectiveDurationMs = (int)(action.DurationMs / ButtonDistance);
                                    }
                                    else if (action.breakSequence)
                                    {
                                        break;
                                    }
                                }
                            }
                        }
                        else if (func.active && shouldInterrupt)
                        {
                            foreach (OutputActionData action in func.OutputActions)
                            {
                                activeActions.Remove(action);
                                if (action.activatedEvent)
                                {
                                    mapper.RunEventFromButton(action, false);
                                }

                                action.firstRun = false;
                                action.Release();
                            }

                            func.Release(mapper);
                            removeFuncsCandiates.Add(i);
                            removed = true;
                        }
                        else if (func.onChorded && func.finished)
                        {
                            OutputActionDataEnumerator activeActionsEnumerator =
                                new OutputActionDataEnumerator(func.OutputActions);
                            activeActionsEnumerator.MoveToEnd();
                            while (activeActionsEnumerator.MovePrevious())
                            {
                                OutputActionData action = activeActionsEnumerator.Current;
                                if (action.activatedEvent)
                                {
                                    mapper.RunEventFromButton(action, false);
                                    action.Release();
                                }

                                action.firstRun = true;
                            }

                            func.Release(mapper);

                            // Need to add func back to candiates list for future
                            // evaluation
                            actionFuncCandidates.Add(func);

                            // Remove func from currently active func list
                            removeFuncsCandiates.Add(i);
                            removed = true;

                        }
                        else if (func.finished)
                        {
                            OutputActionDataEnumerator activeActionsEnumerator =
                                new OutputActionDataEnumerator(func.OutputActions);
                            activeActionsEnumerator.MoveToEnd();
                            while (activeActionsEnumerator.MovePrevious())
                            {
                                OutputActionData action = activeActionsEnumerator.Current;
                                if (action.activatedEvent)
                                {
                                    releasedOutputs.Add(action);
                                    mapper.RunEventFromButton(action, false);
                                    action.Release();
                                }

                                action.firstRun = true;
                            }

                            func.Release(mapper);
                            removeFuncsCandiates.Add(i);
                            removed = true;
                        }

                        i++;
                    }

                    if (removed)
                    {
                        removeFuncsCandiates.Reverse();
                        foreach (int index in removeFuncsCandiates)
                        {
                            activeFuns.RemoveAt(index);
                        }

                        removeFuncsCandiates.Clear();
                    }

                    ReleaseTogglesOf(mapper, releasedOutputs);
                }
                else if (!status)
                {
                    activeActions.Clear();

                    foreach (ActionFunc func in actionFuncCandidates)
                    {
                        func.Prepare(mapper, false, stateData);
                    }

                    actionFuncCandidates.Clear();

                    bool stillActiveFun = false;
                    foreach (ActionFunc func in activeFuns)
                    {
                        func.Prepare(mapper, false, stateData);
                        if (!func.active)
                        {
                            activeActions.AddRange(func.OutputActions);
                        }
                        else
                        {
                            actionFuncCandidates.Add(func);
                            stillActiveFun = true;
                        }
                    }

                    activeFuns.Clear();
                    if (stillActiveFun)
                    {
                        activeFuns.AddRange(actionFuncCandidates);
                        actionFuncCandidates.Clear();
                    }

                    // A deferred regular press remains alive after an early
                    // release so it can emit the Steam-style automatic tap at
                    // the end of the decision window.
                    for (int pendingIndex = activeFuns.Count - 1; pendingIndex >= 0; pendingIndex--)
                    {
                        if (activeFuns[pendingIndex] is not NormalPressFunc regularPress ||
                            !regularPress.IsInterruptDelayPending)
                        {
                            continue;
                        }

                        regularPress.Event(mapper, stateData);
                        foreach (OutputActionData action in regularPress.OutputActions)
                        {
                            if (processAction)
                            {
                                ProcessAction(mapper, regularPress.outputActive, action);
                            }
                            else if (analog)
                            {
                                mapper.RunEventFromAnalog(action, regularPress.outputActive,
                                    ButtonDistance, AxisUnit);
                            }
                            else
                            {
                                mapper.RunEventFromButton(action, regularPress.outputActive);
                            }

                            action.firstRun = false;
                        }

                        if (regularPress.finished)
                        {
                            foreach (OutputActionData action in regularPress.OutputActions)
                            {
                                action.Release();
                                action.firstRun = true;
                            }
                            activeFuns.RemoveAt(pendingIndex);
                        }
                    }

                    OutputActionDataEnumerator activeActionsEnumerator =
                        new OutputActionDataEnumerator(activeActions);
                    activeActionsEnumerator.MoveToEnd();
                    while (activeActionsEnumerator.MovePrevious())
                    {
                        OutputActionData action = activeActionsEnumerator.Current;
                        if (action.activatedEvent)
                        {
                            releasedOutputs.Add(action);
                            mapper.RunEventFromButton(action, status);
                            action.Release();
                        }

                        action.firstRun = true;
                    }

                    activeActions.Clear();
                    ReleaseTogglesOf(mapper, releasedOutputs);

                    if (distanceFuns.Count > 0)
                    {
                        ActionFuncEnumerator distanceFuncsEnumerator =
                            new ActionFuncEnumerator(distanceFuns);
                        distanceFuncsEnumerator.MoveToEnd();
                        while (distanceFuncsEnumerator.MovePrevious())
                        {
                            ActionFunc func = distanceFuncsEnumerator.Current;
                            if (!func.active) continue;

                            foreach(OutputActionData action in func.OutputActions)
                            {
                                if (action.activatedEvent)
                                {
                                    mapper.RunEventFromButton(action, status);
                                    action.Release();
                                }

                                action.firstRun = true;
                            }
                        }
                    }

                    // Genuine digital falling edge: fire any Release Press-style functions
                    // that were armed while the source was held.
                    if (releaseFuns.Count > 0)
                    {
                        FireArmedReleaseFuncs(mapper);
                    }

                    FireDeferredTapsWhenWindowPassed(mapper);

                    interruptFound = false;

                }

            }

            active = status || activeFuns.Count > 0 || deferredTaps.Count > 0;
            activeEvent = false;
        }

        public override void Release(Mapper mapper, bool resetState=true, bool ignoreReleaseActions=false)
        {
            if (active || activeFuns.Count > 0)
            {
                if (resetState)
                {
                    stateData.Reset(true);
                }

                foreach (ActionFunc func in activeFuns)
                {
                    activeActions.AddRange(func.OutputActions);
                    func.Release(mapper);
                }

                activeFuns.Clear();
                actionFuncCandidates.Clear();

                OutputActionDataEnumerator activeActionsEnumerator =
                    new OutputActionDataEnumerator(activeActions);
                activeActionsEnumerator.MoveToEnd();
                while (activeActionsEnumerator.MovePrevious())
                {
                    OutputActionData action = activeActionsEnumerator.Current;
                    if (action.activatedEvent)
                    {
                        mapper.RunEventFromButton(action, false);
                        action.Release();
                    }
                }

                activeActions.Clear();

                if (distanceFuns.Count > 0)
                {
                    ActionFuncEnumerator distanceFuncsEnumerator =
                        new ActionFuncEnumerator(distanceFuns);
                    distanceFuncsEnumerator.MoveToEnd();
                    while (distanceFuncsEnumerator.MovePrevious())
                    {
                        ActionFunc func = distanceFuncsEnumerator.Current;
                        if (!func.active) continue;
                        foreach (OutputActionData action in func.OutputActions)
                        {
                            if (action.activatedEvent)
                            {
                                mapper.RunEventFromButton(action, false);
                                action.Release();
                            }

                            action.firstRun = true;
                        }
                    }

                    distanceFuns.Clear();
                }

            }

            ReleaseToggledFuncs(mapper);

            if (releaseFuns.Count > 0)
            {
                if (!ignoreReleaseActions)
                {
                    FireArmedReleaseFuncs(mapper);
                }
                else
                {
                    DiscardArmedReleaseFuncs(mapper);
                }
            }

            DropDeferredTaps();

            active = false;
            activeEvent = false;
            interruptFound = false;
            status = false;
        }

        // JoyShockMapper lets go of every toggle of a key whenever a binding lets go of that
        // key (DigitalButtonImpl::ApplyBtnRelease calls ClearAllActiveToggle). That is what
        // makes "ZL = ^RMOUSE\ RMOUSE_" hold to aim: the hold's release also ends the toggle
        // the press started. Done here within the button: a toggle of this button that holds
        // one of the released outputs is turned off and its outputs are let go.
        private void ReleaseTogglesOf(Mapper mapper, List<OutputActionData> released)
        {
            if (released.Count == 0) return;
            foreach (ActionFunc func in ToggleHolders())
            {
                if (!func.IsToggledOn || !func.OutputActions.Any(output =>
                    released.Any(other => !ReferenceEquals(other, output) && SameOutput(other, output))))
                {
                    continue;
                }

                func.ClearToggle();
                foreach (OutputActionData action in func.OutputActions)
                {
                    if (action.activatedEvent)
                    {
                        mapper.RunEventFromButton(action, false);
                        action.Release();
                    }

                    action.firstRun = true;
                }

                activeFuns.RemoveAll(activeFunc => ReferenceEquals(activeFunc, func));
            }

            released.Clear();
        }

        // A toggle can hold its outputs on outside activeFuns (a toggled Release Press fires
        // at the release and is done). Letting go of the action lets go of those too, so a
        // profile switch or disconnect never leaves a toggled key down.
        private void ReleaseToggledFuncs(Mapper mapper)
        {
            foreach (ActionFunc func in ToggleHolders())
            {
                if (!func.IsToggledOn) continue;
                func.ClearToggle();
                foreach (OutputActionData action in func.OutputActions)
                {
                    if (action.activatedEvent)
                    {
                        mapper.RunEventFromButton(action, false);
                        action.Release();
                    }

                    action.firstRun = true;
                }
            }
        }

        // The funcs that can hold a toggle: this action's own, and those it runs from its
        // parent (an AxisDirButton that inherits runs the parent's func objects).
        private List<ActionFunc> ToggleHolders()
        {
            IEnumerable<ActionFunc> funcs = actionFuncs.Concat(activeFuns).Concat(actionFuncCandidates);
            if (useParentActions && parentButtonAct != null)
            {
                funcs = funcs.Concat(parentButtonAct.ActionFuncs);
            }

            return funcs.Distinct().ToList();
        }

        private static bool SameOutput(OutputActionData first, OutputActionData second)
        {
            return first.OutputType == second.OutputType && first.OutputCode == second.OutputCode &&
                first.JoypadCode == second.JoypadCode;
        }

        // Fires any Release Press-style functions that were armed while the source was
        // held, exactly once per genuine falling edge. Presses configured outputs
        // immediately and, for a non-toggle firing, hands the func to the mapper's pending
        // list so the matching release lands on a later output synchronization pass.
        private void FireArmedReleaseFuncs(Mapper mapper)
        {
            DoublePressFunc waitingDouble = WaitingDoublePress();
            foreach (ActionFunc func in releaseFuns)
            {
                // A tap next to a Double Press waits for the window (JoyShockMapper's
                // DblPressNoPressTap): decided now, sent when the window has passed.
                if (waitingDouble != null && func is ReleaseFunc tap && tap.MaxHoldTimeEnabled)
                {
                    if (tap.DecideAtRelease(stateData))
                    {
                        deferredTaps.Add(tap);
                    }

                    continue;
                }

                func.Prepare(mapper, false, stateData);
                if (func.active)
                {
                    foreach (OutputActionData action in func.OutputActions)
                    {
                        mapper.RunEventFromButton(action, func.outputActive);
                        action.firstRun = true;
                    }

                    if (!func.finished)
                    {
                        mapper.PendingReleaseFuns.Add(func);
                    }
                }
            }

            releaseFuns.Clear();
        }

        // Taps decided at the release and held back while a Double Press waits.
        private readonly List<ReleaseFunc> deferredTaps = new List<ReleaseFunc>();

        private DoublePressFunc WaitingDoublePress()
        {
            IEnumerable<ActionFunc> funcs = actionFuncs.Concat(actionFuncCandidates);
            if (useParentActions && parentButtonAct != null)
            {
                funcs = funcs.Concat(parentButtonAct.ActionFuncs);
            }

            return funcs.OfType<DoublePressFunc>().FirstOrDefault(func => func.IsWaitingForSecondPress);
        }

        // Sends the deferred taps once no Double Press waits any more: at the first report
        // past the window, or at a press that comes after it.
        private void FireDeferredTapsWhenWindowPassed(Mapper mapper)
        {
            if (deferredTaps.Count == 0 || WaitingDoublePress() != null)
            {
                return;
            }

            foreach (ReleaseFunc tap in deferredTaps)
            {
                tap.FireDeferred();
                if (!tap.active) continue;
                foreach (OutputActionData action in tap.OutputActions)
                {
                    mapper.RunEventFromButton(action, tap.outputActive);
                    action.firstRun = true;
                }

                if (!tap.finished)
                {
                    mapper.PendingReleaseFuns.Add(tap);
                }
            }

            deferredTaps.Clear();
        }

        private void DropDeferredTaps()
        {
            foreach (ReleaseFunc tap in deferredTaps)
            {
                tap.CancelDeferred();
            }

            deferredTaps.Clear();
        }

        // Used when an armed Release Press func is being discarded rather than genuinely
        // released (ignoreReleaseActions binding edits, or a soft layer/action swap): clears
        // the armed state safely without firing any output.
        private void DiscardArmedReleaseFuncs(Mapper mapper)
        {
            foreach (ActionFunc func in releaseFuns)
            {
                func.Release(mapper);
            }

            releaseFuns.Clear();
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private void ReleaseActions(Mapper mapper, bool resetState = true)
        {
            if (resetState)
            {
                stateData.Reset(true);
            }

            foreach (ActionFunc func in activeFuns)
            {
                activeActions.AddRange(func.OutputActions);
                func.Release(mapper);
            }

            activeFuns.Clear();
            actionFuncCandidates.Clear();
            ReleaseToggledFuncs(mapper);

            // This is a soft/layer-instance release, not a genuine source release - any
            // armed Release Press func is discarded without firing.
            if (releaseFuns.Count > 0)
            {
                DiscardArmedReleaseFuncs(mapper);
            }

            OutputActionDataEnumerator activeActionsEnumerator =
                new OutputActionDataEnumerator(activeActions);
            activeActionsEnumerator.MoveToEnd();
            while (activeActionsEnumerator.MovePrevious())
            {
                OutputActionData action = activeActionsEnumerator.Current;
                if (action.activatedEvent)
                {
                    mapper.RunEventFromButton(action, false);
                    if (action.checkTick) action.Release();
                }
            }

            activeActions.Clear();

            if (distanceFuns.Count > 0)
            {
                ActionFuncEnumerator distanceFuncsEnumerator =
                    new ActionFuncEnumerator(distanceFuns);
                distanceFuncsEnumerator.MoveToEnd();
                while (distanceFuncsEnumerator.MovePrevious())
                {
                    ActionFunc func = distanceFuncsEnumerator.Current;
                    if (!func.active) continue;
                    foreach (OutputActionData action in func.OutputActions)
                    {
                        if (action.activatedEvent)
                        {
                            mapper.RunEventFromButton(action, false);
                            if (action.checkTick) action.Release();
                        }

                        action.firstRun = true;
                    }
                }

                distanceFuns.Clear();
            }

        }

        public override void SoftRelease(Mapper mapper, MapAction _,
            bool resetState = true)
        {
            if (active || activeFuns.Count > 0)
            {
                if (!useParentActions)
                {
                    ReleaseActions(mapper, resetState);
                }


                actionFuncCandidates.Clear();
            }

            DropDeferredTaps();

            active = false;
            activeEvent = false;
            interruptFound = false;
            status = false;
        }

        public override void PrepareAnalog(Mapper mapper, double axisValue, double axisUnit,
            bool alterState = true)
        {
        }

        public virtual void WrapTickProcess(OutputActionData action)
        {
        }

        public virtual void WrapNotchesProcess(OutputActionData action)
        {
        }

        public override ButtonMapAction DuplicateAction()
        {
            Trace.WriteLine("IN ButtonAction");
            return new ButtonAction(this);
        }

        private HashSet<string> fullPropertySet = new HashSet<string>(
            new string[] {
                PropertyKeyStrings.NAME,
                PropertyKeyStrings.FUNCTIONS,
            }
        );

        public override void SoftCopyFromParent(ButtonMapAction parentAction)
        {
            if (parentAction is ButtonAction parentBtnAction)
            {
                base.SoftCopyFromParent(parentAction);

                this.parentAction = parentAction;
                this.parentButtonAct = parentBtnAction;
                privateState = parentBtnAction.privateState;
                parentBtnAction.hasLayeredAction = true;
                mappingId = parentBtnAction.mappingId;

                parentBtnAction.NotifyPropertyChanged += ParentBtnAction_NotifyPropertyChanged;

                // Determine the set with properties that should inherit
                // from the parent action
                IEnumerable<string> useParentProList =
                    fullPropertySet.Except(changedProperties);

                foreach (string parentPropType in useParentProList)
                {
                    switch(parentPropType)
                    {
                        case PropertyKeyStrings.NAME:
                            name = parentBtnAction.name;
                            break;
                        case PropertyKeyStrings.FUNCTIONS:
                            actionFuncs.Clear();
                            foreach (ActionFunc func in parentBtnAction.actionFuncs)
                            {
                                actionFuncs.Add(ActionFuncCopyFactory.CopyFunc(func));
                            }
                            useParentActions = true;
                            break;
                        default:
                            break;
                    }
                }

            }
        }

        public override void SoftCopy(ButtonMapAction parentAction)
        {
            if (parentAction is ButtonAction parentBtnAction)
            {
                base.SoftCopy(parentAction);

                parentBtnAction.NotifyPropertyChanged += ParentBtnAction_NotifyPropertyChanged;

                // Determine the set with properties that should inherit
                // from the parent action
                IEnumerable<string> useParentProList =
                    fullPropertySet.Except(changedProperties);

                foreach (string parentPropType in useParentProList)
                {
                    switch (parentPropType)
                    {
                        case PropertyKeyStrings.NAME:
                            name = parentBtnAction.name;
                            break;
                        case PropertyKeyStrings.FUNCTIONS:
                            actionFuncs.Clear();
                            foreach (ActionFunc func in parentBtnAction.actionFuncs)
                            {
                                actionFuncs.Add(ActionFuncCopyFactory.CopyFunc(func));
                            }
                            useParentActions = true;
                            break;
                        default:
                            break;
                    }
                }

            }
        }

        private void ParentBtnAction_NotifyPropertyChanged(object sender,
            NotifyPropertyChangeArgs e)
        {
            CascadePropertyChange(e.Mapper, e.PropertyName);
        }

        public override void CopyAction(ButtonMapAction sourceAction, bool addProps = true)
        {
            if (sourceAction is ButtonAction tempSrcBtnAction)
            {
                // Determine the set with properties that should inherit
                // from the parent action
                name = tempSrcBtnAction.name;
                foreach (ActionFunc func in tempSrcBtnAction.actionFuncs)
                {
                    actionFuncs.Add(ActionFuncCopyFactory.CopyFunc(func));
                }

                if (addProps)
                {
                    changedProperties.Add(PropertyKeyStrings.NAME);
                    changedProperties.Add(PropertyKeyStrings.FUNCTIONS);
                }
            }
        }

        protected override void CascadePropertyChange(Mapper mapper, string propertyName)
        {
            if (changedProperties.Contains(propertyName))
            {
                // Property already overrridden in action. Leave
                return;
            }
            else if (parentButtonAct == null)
            {
                // No parent action. Leave
                return;
            }

            switch (propertyName)
            {
                case PropertyKeyStrings.NAME:
                    name = parentButtonAct.name;
                    break;
                case PropertyKeyStrings.FUNCTIONS:
                    if (active)
                    {
                        Release(mapper, ignoreReleaseActions: true);
                    }

                    actionFuncs.Clear();
                    foreach (ActionFunc func in parentButtonAct.actionFuncs)
                    {
                        actionFuncs.Add(ActionFuncCopyFactory.CopyFunc(func));
                    }
                    useParentActions = true;
                    break;
                default:
                    break;
            }
        }

        public override void RaiseNotifyPropertyChange(Mapper mapper, string propertyName)
        {
            NotifyPropertyChanged?.Invoke(this,
                new NotifyPropertyChangeArgs(mapper, propertyName));
        }

        public override string Describe()
        {
            string result = "ButtonAction";
            return result;
        }

        public override string DescribeActions(Mapper mapper)
        {
            string result = "";
            List<string> tempList = new List<string>();
            foreach(ActionFunc func in actionFuncs)
            {
                tempList.Add(func.Describe(mapper));
            }

            if (tempList.Count > 0)
            {
                result = string.Join("|", tempList);
            }

            return result;
        }

    }
}
