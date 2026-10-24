using DS4MapperTest;
using DS4MapperTest.AxisModifiers;
using DS4MapperTest.MapperUtil;
using DS4MapperTest.TriggerActions;
using static DS4MapperTest.TriggerActions.TriggerDualStageAction;

namespace DS4MapperUnitTests.Jsm
{
    [TestClass]
    public class JsmTriggerParityTests
    {
        public TestContext TestContext { get; set; }
        internal static readonly string[] Modes = { "NO_FULL", "NO_SKIP", "NO_SKIP_EXCLUSIVE", "MAY_SKIP", "MUST_SKIP", "MAY_SKIP_R", "MUST_SKIP_R" };
        internal static readonly DualStageMode[] DualModes = { DualStageMode.NoSkip, DualStageMode.NoSkipExclusive,
            DualStageMode.MaySkip, DualStageMode.MustSkip, DualStageMode.MaySkipR, DualStageMode.MustSkipR };

        // Raw controller curves: ramp, instant squeeze, partial hold, quick tap,
        // full-to-soft release, fast squeeze, rise/fall/rise, and a resting pad.
        internal static short Raw(int curve, int t)
        {
            if (t < 16 || t >= 800) return 0;
            int x = t - 16;
            return (short)(curve switch
            {
                0 => x < 255 ? x : x < 500 ? 255 : Math.Max(0, 755 - x),
                1 => x < 500 ? 255 : 0,
                2 => x < 500 ? 180 : 0,
                3 => x < 60 ? 180 : 0,
                4 => x < 30 ? 180 : x < 300 ? 255 : x < 550 ? 180 : 0,
                5 => x < 8 ? 30 : x < 300 ? 255 : x < 500 ? 100 : x < 550 ? 255 : 0,
                6 => x < 200 ? x : x < 350 ? 400 - x : x < 550 ? x - 300 : Math.Max(0, 800 - x),
                _ => 3,
            });
        }

        [TestMethod]
        public void EveryMode_MatchesReferencePollForPoll()
        {
            TestMapper mapper = new TestMapper();
            TestContext.WriteLine("Mode | curves | polls | README mismatches | upstream code mismatches");
            for (int mode = 0; mode < Modes.Length; mode++)
            {
                long polls = 0, mismatches = 0, codeMismatches = 0;
                int curves = 0;
                List<string> examples = new List<string>();
                foreach (double threshold in new[] { 0.0, 0.02, 0.1, 0.5, -1.0 })
                foreach (int delay in new[] { 0, 50, 150, 300 })
                foreach (int interval in new[] { 1, 4, 8 })
                foreach (bool click in new[] { false, true })
                for (int curve = 0; curve < 8; curve++)
                {
                    curves++;
                    TriggerMapAction action;
                    if (mode == 0)
                    {
                        TriggerButtonAction button = new TriggerButtonAction { HairTrigger = threshold < 0 };
                        button.DeadZone.DeadZone = Math.Max(0, threshold);
                        action = button;
                    }
                    else
                    {
                        TriggerDualStageAction dual = new TriggerDualStageAction
                        {
                            HairTrigger = threshold < 0, TriggerStateMode = DualModes[mode - 1], TriggerSkipDelay = delay,
                        };
                        dual.DeadMod.DeadZone = Math.Max(0, threshold);
                        action = dual;
                    }
                    action.TriggerDef = new TriggerDefinition(new TriggerDefinition.TriggerAxisData
                    {
                        min = 0, max = 255, hasClickButton = click,
                    }, TriggerActionCodes.LeftTrigger);
                    JsmVirtualClock clock = new JsmVirtualClock(action);
                    JsmDualStageReference reference = new JsmDualStageReference { Mode = Modes[mode], Threshold = (float)threshold, SkipDelay = delay };
                    JsmDualStageReference code = new JsmDualStageReference
                    {
                        Mode = Modes[mode], Threshold = (float)threshold, SkipDelay = delay, UseUpstreamNoSkipExclusivePulse = true,
                    };
                    for (int t = 0; t <= 900; t += interval)
                    {
                        if (t > 0) clock.Advance(interval);
                        short raw = Raw(curve, t);
                        // A real click arrives one poll after reaching the end. A max
                        // position alone must not override that physical switch.
                        bool fullClick = raw == 255 && Raw(curve, t - interval) == 255;
                        TriggerEventFrame frame = new TriggerEventFrame { axisValue = raw, fullClick = fullClick };
                        action.Prepare(mapper, ref frame);
                        action.Event(mapper);
                        clock.AfterReport();
                        reference.Tick(t, raw / 255f, click ? fullClick : null);
                        code.Tick(t, raw / 255f, click ? fullClick : null);
                        bool soft = action is TriggerButtonAction b ? b.EventButton.StateData.state
                            : ((TriggerDualStageAction)action).SoftPullActButton.StateData.state;
                        bool full = action is TriggerDualStageAction d && d.FullPullActButton.StateData.state;
                        polls++;
                        if (soft != reference.Soft || full != reference.Full)
                        {
                            mismatches++;
                            if (examples.Count < 5) examples.Add($"{Modes[mode]} threshold={threshold} delay={delay} poll={interval} click={click} curve={curve} t={t}: app={soft}/{full}, reference={reference.Soft}/{reference.Full}");
                        }
                        if (soft != code.Soft || full != code.Full) codeMismatches++;
                    }
                }
                TestContext.WriteLine($"{Modes[mode]} | {curves} | {polls} | {mismatches} | {codeMismatches}");
                Assert.AreEqual(0L, mismatches, string.Join("; ", examples));
                if (Modes[mode] == "NO_SKIP_EXCLUSIVE") Assert.IsTrue(codeMismatches > 0, "The documented deviation must be observed.");
                else Assert.AreEqual(0L, codeMismatches, Modes[mode]);
            }
        }

        [TestMethod]
        public void NonNegativeThreshold_IsIdenticalForEveryThousandthAndRawValue()
        {
            for (int step = 0; step <= 1000; step++)
            for (int raw = 0; raw <= 255; raw++)
            {
                double threshold = step / 1000.0;
                AxisDeadZone zone = new AxisDeadZone(threshold, 1, 0);
                zone.CalcOutValues(raw, 255, out double output);
                Assert.AreEqual(raw / 255f > (float)threshold, output > 0,
                    $"threshold={threshold}, raw={raw}");
            }
        }
    }
}