using DS4MapperTest;
using DS4MapperTest.Jsm.Translation;
using DS4MapperTest.MapperUtil;
using DS4MapperTest.Universal;
using DS4MapperTest.Universal.Mapping;
using DS4MapperTest.Universal.Profiles;

namespace DS4MapperUnitTests.Jsm
{
    // The runtime rig of JSM_PLAN.md 12.6: a UniversalProfile (built from JSM text or given)
    // runs in the real UniversalMapper (UniversalProfileRuntimeCompiler, then
    // Mapper.LoadProfileFromJson) for a controller that has every input of the catalog. One
    // report per virtual millisecond; the Stopwatches of the loaded profile follow a virtual
    // clock (JsmVirtualClock, the Step 5a harness), so timelines are exact to the millisecond.
    //
    //   JsmRig rig = JsmRig.FromText("W = R E");
    //   rig.Press(UniversalInputId.FaceButtonWest).Tick(60).Release(UniversalInputId.FaceButtonWest).Tick(100);
    //   rig.Describe() -> "R down@60, R up@100"
    internal sealed class JsmRig
    {
        private sealed class SilentOutput : VirtualKBMBase
        {
            public override bool Connect() => true;
            public override bool Disconnect() => true;
            public override void MoveRelativeMouse(int x, int y) { }
            public override void MoveAbsoluteMouse(double x, double y) { }
            public override void PerformMouseWheelEvent(int vertical, int horizontal) { }
            public override void PerformMouseButtonEvent(uint mouseButton) { }
            public override void PerformMouseButtonPress(uint mouseButton) { }
            public override void PerformMouseButtonRelease(uint mouseButton) { }
            public override void PerformKeyPress(uint key) { }
            public override void PerformKeyPressAlt(uint key) { }
            public override void PerformKeyRelease(uint key) { }
            public override void PerformKeyReleaseAlt(uint key) { }
            public override string GetDisplayName() => "rig";
            public override string GetIdentifier() => "rig";
            public override string GetFullDisplayName() => "rig";
        }

        private readonly Dictionary<UniversalInputId, bool> buttons = new Dictionary<UniversalInputId, bool>();
        private readonly Dictionary<UniversalInputId, double> axes = new Dictionary<UniversalInputId, double>();
        private readonly Dictionary<UniversalInputId, (double X, double Y)> sticks = new Dictionary<UniversalInputId, (double, double)>();
        private readonly List<JsmSpikeRig.Edge> timeline = new List<JsmSpikeRig.Edge>();
        private readonly JsmVirtualClock clock;
        private HashSet<string> held = new HashSet<string>(StringComparer.Ordinal);
        private long sequence;

        public UniversalMapper Mapper { get; }
        public UniversalProfile Model { get; }

        // The merge that built the model, when the rig was made from text.
        public JsmMergeResult Merge { get; private set; }

        // The time of the last report, in virtual milliseconds (-1 before the first).
        public int Now { get; private set; } = -1;
        public IReadOnlyList<JsmSpikeRig.Edge> Timeline => timeline;

        private JsmRig(UniversalProfile model)
        {
            TestMapper.KeyReferenceCountDict.Clear();
            TestMapper.MouseButtonReferenceCountDict.Clear();
            SendInputMapping mapping = new SendInputMapping();
            ProfileSerializer.EventInputMapper = mapping;

            ControllerCapabilities capabilities = Capabilities();
            UniversalController controller = new UniversalController(
                new UniversalControllerIdentity(Guid.NewGuid(), UniversalControllerBackendIds.Sdl3, "rig",
                    new UniversalDeviceIdentity(UniversalControllerBackendIds.Sdl3, "rig"), DateTimeOffset.UnixEpoch),
                capabilities,
                UniversalControllerStateSnapshot.Disconnected());

            Model = model;
            Mapper = new UniversalMapper(controller, model.Clone());
            Mapper.Start(new SilentOutput(), mapping);
            clock = new JsmVirtualClock(Mapper.ActionProfile);
        }

        // A controller with every input of the catalog.
        public static ControllerCapabilities Capabilities()
        {
            return new ControllerCapabilities(ControllerDisplayInfo.Unknown(),
                UniversalInputCatalog.All.Select(metadata => new ControllerInputDescriptor(metadata.Id, metadata.ValueKind)));
        }

        public static JsmRig FromModel(UniversalProfile model)
        {
            return new JsmRig(model);
        }

        public static JsmRig FromText(string text, UniversalProfile baseModel = null)
        {
            JsmMergeResult merge = JsmMergeTestKit.Merge(baseModel ?? JsmBaseline.CreateProfile("rig"), text);
            JsmRig rig = new JsmRig(merge.Model);
            rig.Merge = merge;
            return rig;
        }

        public JsmRig Press(UniversalInputId input)
        {
            buttons[input] = true;
            return this;
        }

        public JsmRig Release(UniversalInputId input)
        {
            buttons[input] = false;
            return this;
        }

        public JsmRig SetTrigger(UniversalInputId trigger, double value)
        {
            axes[trigger] = value;
            return this;
        }

        public JsmRig SetStick(UniversalInputId stick, double x, double y)
        {
            sticks[stick] = (x, y);
            return this;
        }

        // Runs 'milliseconds' reports, one per virtual millisecond.
        public JsmRig Tick(int milliseconds = 1)
        {
            for (int i = 0; i < milliseconds; i++)
            {
                Report();
            }

            return this;
        }

        // Reports at t = Now + 1 .. endMs with each input held for downAt <= t < upAt.
        public JsmRig Run(int endMs, params (UniversalInputId Input, int DownAt, int UpAt)[] presses)
        {
            while (Now < endMs)
            {
                int t = Now + 1;
                foreach (IGrouping<UniversalInputId, (UniversalInputId Input, int DownAt, int UpAt)> group in presses.GroupBy(p => p.Input))
                {
                    bool down = group.Any(p => t >= p.DownAt && t < p.UpAt);
                    if (UniversalInputCatalog.GetMetadata(group.Key).ValueKind == UniversalInputValueKind.AnalogAxis1D)
                    {
                        axes[group.Key] = down ? 1.0 : 0.0;
                    }
                    else
                    {
                        buttons[group.Key] = down;
                    }
                }

                Report();
            }

            return this;
        }

        private void Report()
        {
            if (Now >= 0)
            {
                clock.Advance(1);
            }

            Now++;
            Dictionary<UniversalInputId, UniversalInputValue> values = new Dictionary<UniversalInputId, UniversalInputValue>();
            foreach (UniversalInputMetadata metadata in UniversalInputCatalog.All)
            {
                switch (metadata.ValueKind)
                {
                    case UniversalInputValueKind.DigitalButton:
                        values[metadata.Id] = UniversalInputValue.DigitalButton(buttons.TryGetValue(metadata.Id, out bool pressed) && pressed);
                        break;
                    case UniversalInputValueKind.AnalogAxis1D:
                        values[metadata.Id] = UniversalInputValue.AnalogAxis(axes.TryGetValue(metadata.Id, out double value) ? value : 0.0);
                        break;
                    case UniversalInputValueKind.Stick2D:
                        (double x, double y) = sticks.TryGetValue(metadata.Id, out (double, double) stick) ? stick : (0.0, 0.0);
                        values[metadata.Id] = UniversalInputValue.Stick(x, y);
                        break;
                }
            }

            Mapper.ProcessSnapshot(new UniversalControllerStateSnapshot(DateTimeOffset.UnixEpoch.AddMilliseconds(Now), ++sequence, true, values));
            clock.AfterReport();
            RecordEdges();
        }

        private void RecordEdges()
        {
            HashSet<string> now = new HashSet<string>(StringComparer.Ordinal);
            foreach (uint key in TestMapper.KeyReferenceCountDict.Keys)
            {
                now.Add(((VirtualKeys)key).ToString());
            }

            foreach (int button in TestMapper.MouseButtonReferenceCountDict.Keys)
            {
                now.Add("Mouse" + button);
            }

            foreach (string output in now.OrderBy(s => s, StringComparer.Ordinal))
            {
                if (!held.Contains(output)) timeline.Add(new JsmSpikeRig.Edge(Now, output, true));
            }

            foreach (string output in held.OrderBy(s => s, StringComparer.Ordinal))
            {
                if (!now.Contains(output)) timeline.Add(new JsmSpikeRig.Edge(Now, output, false));
            }

            held = now;
        }

        public bool IsDown(string output) => held.Contains(output);

        public string Describe() => string.Join(", ", timeline.Select(edge => edge.ToString()));

        // The virtual pad state the last report produced (what the DS4 or Xbox output is built from).
        public IntermediateState PadState => Mapper.IntermediateStateRef;
    }
}
