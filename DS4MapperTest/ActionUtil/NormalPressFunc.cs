using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using DS4MapperTest.MapperUtil;

namespace DS4MapperTest.ActionUtil
{
    public class NormalPressFunc : ActionFunc
    {
        public const int DEFAULT_TURBO_DURATION_MS = 0;
        public const int FIRE_DELAY_MS_DEFAULT = 0;

        private bool inputStatus;
        // Toggle only: whether the outputs are toggled on. Each press flips it.
        private bool toggledOn;
        public override bool IsToggledOn => Latching && toggledOn;

        // ^K+ is not a latch: with turbo on, the toggle flag is kept (it is the JSM spelling) but the
        // outputs follow the button, pulsing while it is held and let go when it is released.
        private bool Latching => toggleEnabled && !turboEnabled;

        public override void ClearToggle()
        {
            toggledOn = false;
            active = false;
            outputActive = false;
            finished = true;
        }

        private bool turboEnabled;
        public bool TurboEnabled { get => turboEnabled; set => turboEnabled = value; }

        private int turboDurationMs;
        public int TurboDurationMs { get => turboDurationMs; set => turboDurationMs = value; }

        private Stopwatch turboStopwatch = new Stopwatch();

        // Steam Input's "Interruptable". On: the regular press waits to see whether a Hold,
        // Double or Simultaneous press on the same input claims it, and only fires if none
        // does. Off (what JoyShockMapper does, and what text writes): it fires straight away
        // and keeps going when a hold fires; it waits only for a Simultaneous Press window.
        // Either way the second press of a Double Press and a paired Simultaneous Press
        // claim their press, so the regular press does not fire for it (ButtonAction).
        public bool Interruptable { get; set; } = true;

        private int fireDelayMs;
        public int FireDelayMs { get => fireDelayMs; set => fireDelayMs = value; }

        private Stopwatch fireDelaySw = new Stopwatch();
        private bool fireDelayPassed;

        // A per-press delay supplied by ButtonAction when an interruptable
        // Hold/Double Press shares this input. It deliberately produces a
        // short tap after an early release instead of dropping the regular
        // binding altogether.
        private int interruptDelayMs;
        private readonly Stopwatch interruptDelaySw = new Stopwatch();
        private bool interruptDelayPassed;
        private bool releaseDeferredTap;
        private bool releaseTapSent;
        private readonly Stopwatch deferredTapSw = new Stopwatch();
        private const int DEFERRED_TAP_DURATION_MS = 30;
        public bool IsInterruptDelayPending => interruptDelayMs > 0 && active;

        // Interruptable off: a release inside the window sends the outputs at the release
        // and lets go in the next report (JoyShockMapper's WaitSim::Released), instead of
        // a tap when the window ends. 1: down in this report, 2: up in the next.
        private bool pulseAtEarlyRelease;
        private int releasePulseStage;

        public void ConfigureInterruptDelay(int durationMs, bool pulseAtEarlyRelease = false)
        {
            interruptDelayMs = Math.Max(0, durationMs);
            this.pulseAtEarlyRelease = pulseAtEarlyRelease;
        }

        public NormalPressFunc()
        {
        }

        public NormalPressFunc(OutputActionData outputAction)
        {
            outputActions.Add(outputAction);
            outputActionEnumerator = new OutputActionDataEnumerator(outputActions);
        }

        public NormalPressFunc(IEnumerable<OutputActionData> outputActions)
        {
            this.outputActions.AddRange(outputActions);
            outputActionEnumerator =
                new OutputActionDataEnumerator(this.outputActions);
        }

        public NormalPressFunc(NormalPressFunc secondFunc)
        {
            secondFunc.CopyTo(this);
            Interruptable = secondFunc.Interruptable;
            turboEnabled = secondFunc.turboEnabled;
            turboDurationMs = secondFunc.turboDurationMs;
            fireDelayMs = secondFunc.fireDelayMs;
        }

        public override void Prepare(Mapper mapper, bool state,
            ActionFuncStateData stateData)
        {
            if (inputStatus != state)
            {
                bool oldActive = active;
                inputStatus = state;
                activeEvent = true;
                if (inputStatus)
                {
                    interruptDelayPassed = false;
                    releaseDeferredTap = false;
                    releaseTapSent = false;
                    releasePulseStage = 0;
                    deferredTapSw.Reset();
                    bool fireDelayEnabled = fireDelayMs > FIRE_DELAY_MS_DEFAULT;
                    if (!Latching)
                    {
                        active = true;
                        outputActive = active;
                        finished = false;
                        if (turboEnabled)
                        {
                            turboStopwatch.Restart();
                        }

                        if (fireDelayEnabled)
                        {
                            outputActive = false;
                            fireDelaySw.Restart();
                        }

                        if (interruptDelayMs > 0)
                        {
                            outputActive = false;
                            interruptDelaySw.Restart();
                        }
                    }
                    else if (!toggledOn)
                    {
                        // Toggle on at this press (JoyShockMapper ^K\: OnPress applies it).
                        toggledOn = true;
                        active = true;
                        outputActive = active;
                        finished = false;

                        if (turboEnabled && !oldActive)
                        {
                            turboStopwatch.Restart();
                        }

                        if (fireDelayEnabled)
                        {
                            fireDelaySw.Restart();
                        }
                    }
                    else
                    {
                        // Toggle off at the next press, not at its release. The func stays
                        // active with its outputs up until the button is released, so the
                        // same press cannot toggle it straight back on.
                        toggledOn = false;
                        active = true;
                        outputActive = false;
                        finished = false;
                    }
                }
                else
                {
                    if (interruptDelayMs > 0 && !interruptDelayPassed && pulseAtEarlyRelease && !Latching)
                    {
                        active = true;
                        outputActive = true;
                        finished = false;
                        releasePulseStage = 1;
                        return;
                    }

                    if (interruptDelayMs > 0 && !interruptDelayPassed)
                    {
                        // Keep the func alive after an early release. Event()
                        // will emit one automatic regular-press tap once the
                        // shared decision window expires.
                        active = true;
                        outputActive = false;
                        finished = false;
                        releaseDeferredTap = true;
                        return;
                    }
                    bool fireDelayEnabled = fireDelayMs > FIRE_DELAY_MS_DEFAULT;
                    if (!Latching)
                    {
                        active = false;
                        outputActive = active;
                        finished = true;
                        if (turboEnabled && turboStopwatch.IsRunning)
                        {
                            turboStopwatch.Reset();
                        }

                        if (fireDelayEnabled && fireDelaySw.IsRunning)
                        {
                            fireDelaySw.Reset();
                        }
                    }
                    else if (!toggledOn)
                    {
                        // The release of the press that toggled off retires the func.
                        active = false;
                        outputActive = active;
                        finished = true;
                        if (turboEnabled && turboStopwatch.IsRunning)
                        {
                            turboStopwatch.Reset();
                        }

                        if (fireDelayEnabled && fireDelaySw.IsRunning)
                        {
                            fireDelaySw.Reset();
                        }
                    }
                    else
                    {
                        // Toggled on: stays active after the release.
                        active = true;
                        finished = false;
                    }
                }
            }
        }

        public override void Event(Mapper mapper, ActionFuncStateData stateData)
        {
            if (Latching && !toggledOn)
            {
                // Toggled off by this press: outputs stay up until it is released.
                outputActive = false;
                activeEvent = false;
                return;
            }

            if (releasePulseStage == 1)
            {
                outputActive = true;
                releasePulseStage = 2;
                activeEvent = false;
                return;
            }
            else if (releasePulseStage == 2)
            {
                releasePulseStage = 0;
                outputActive = false;
                active = false;
                finished = true;
                interruptDelaySw.Reset();
                activeEvent = false;
                return;
            }

            if (interruptDelayMs > 0)
            {
                if (!interruptDelayPassed && interruptDelaySw.ElapsedMilliseconds >= interruptDelayMs)
                {
                    interruptDelayPassed = true;
                    outputActive = true;
                    if (releaseDeferredTap)
                    {
                        // Keep the synthetic tap down long enough for the
                        // virtual-input backend and games to observe it.
                        deferredTapSw.Restart();
                    }
                }
                else if (releaseDeferredTap && interruptDelayPassed && !releaseTapSent &&
                    deferredTapSw.ElapsedMilliseconds >= DEFERRED_TAP_DURATION_MS)
                {
                    // The preceding outputActive=true pass is the tap down;
                    // this pass releases it and retires the function.
                    releaseTapSent = true;
                    outputActive = false;
                    active = false;
                    finished = true;
                    interruptDelaySw.Reset();
                }

                if (!interruptDelayPassed || releaseDeferredTap || !inputStatus)
                {
                    activeEvent = false;
                    return;
                }
            }

            if (!turboEnabled)
            {
                if (fireDelayMs == FIRE_DELAY_MS_DEFAULT)
                {
                    outputActive = active;
                }
                else if (fireDelaySw.IsRunning && fireDelaySw.ElapsedMilliseconds >= fireDelayMs)
                {
                    fireDelaySw.Reset();
                    fireDelayPassed = true;
                    outputActive = active;
                }
            }
            else
            {
                if (active)
                {
                    bool fireDelayEnabled = fireDelayMs > 0;
                    if (!fireDelayEnabled || (fireDelayEnabled && fireDelayPassed))
                    {
                        if (turboStopwatch.ElapsedMilliseconds >= turboDurationMs)
                        {
                            // Make state change occur
                            turboStopwatch.Restart();
                            outputActive = !outputActive;
                        }
                    }
                    else if (fireDelayEnabled && fireDelaySw.IsRunning &&
                        fireDelaySw.ElapsedMilliseconds >= fireDelayMs)
                    {
                        fireDelaySw.Reset();
                        fireDelayPassed = true;
                    }
                }
                else if (!active)
                {
                    turboStopwatch.Reset();
                    fireDelaySw.Reset();
                    fireDelayPassed = false;
                    outputActive = false;
                }
            }

            activeEvent = false;
        }

        public override void Release(Mapper mapper)
        {
            inputStatus = false;
            active = false;
            activeEvent = false;
            outputActive = false;
            finished = true;
            toggledOn = false;
            fireDelayPassed = false;
            interruptDelayPassed = false;
            releaseDeferredTap = false;
            releaseTapSent = false;
            releasePulseStage = 0;
            interruptDelaySw.Reset();
            deferredTapSw.Reset();

            if (turboEnabled && turboStopwatch.IsRunning)
            {
                turboStopwatch.Reset();
            }

            if (fireDelaySw.IsRunning)
            {
                fireDelaySw.Reset();
            }
        }

        public override string Describe(Mapper mapper)
        {
            string result = "";
            List<string> tempList = new List<string>();
            foreach(OutputActionData data in outputActions)
            {
                tempList.Add(data.Describe(mapper));
            }

            if (tempList.Count > 0)
            {
                result = string.Join(", ", tempList);
            }
            else
            {
                result = "Unbound";
            }

            return result;
        }

        public override string DescribeOutputActions(Mapper mapper)
        {
            return Describe(mapper);
        }
    }
}
