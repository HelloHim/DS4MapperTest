using DS4MapperTest;
using DS4MapperTest.Jsm.Translation;
using DS4MapperTest.MapperUtil;
using DS4MapperTest.Universal;
using DS4MapperTest.Universal.Mapping;
using DS4MapperTest.Universal.Profiles;

namespace DS4MapperUnitTests.Jsm
{
    // The runtime rig: a UniversalProfile (built from JSM text or given)
    // runs in the real UniversalMapper (UniversalProfileRuntimeCompiler, then
    // Mapper.LoadProfileFromJson) for a controller that has every input of the catalog. One
    // report per virtual millisecond; the Stopwatches of the loaded profile follow a virtual
    // clock (JsmVirtualClock, the harness), so timelines are exact to the millisecond.
    //
    //   JsmRig rig = JsmRig.FromText("W = R E");
    //   rig.Press(UniversalInputId.FaceButtonWest).Tick(60).Release(UniversalInputId.FaceButtonWest).Tick(100);
    //   rig.Describe() -> "R down@60, R up@100"
    internal sealed class JsmRig
    {
        // Sends nothing; adds up the relative mouse counts it is given.
        private sealed class SilentOutput : VirtualKBMBase
        {
            public int MouseX { get; private set; }
            public int MouseY { get; private set; }
            public override bool Connect() => true;
            public override bool Disconnect() => true;
            public override void MoveRelativeMouse(int x, int y) { MouseX += x; MouseY += y; }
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
        private JsmVirtualClock clock;
        private readonly SilentOutput output = new SilentOutput();
        private (double Yaw, double Pitch, double Roll) gyro;
        private (double X, double Y, double Z)? accel;
        private readonly Dictionary<UniversalInputId, UniversalTouchContact[]> touches = new Dictionary<UniversalInputId, UniversalTouchContact[]>();
        private HashSet<string> held = new HashSet<string>(StringComparer.Ordinal);
        private long sequence;

        public UniversalMapper Mapper { get; }
        public UniversalProfile Model { get; private set; }

        // The merge that built the model, when the rig was made from text.
        public JsmMergeResult Merge { get; private set; }

        // The time of the last report, in virtual milliseconds (-1 before the first).
        public int Now { get; private set; } = -1;
        public IReadOnlyList<JsmSpikeRig.Edge> Timeline => timeline;

        private JsmRig(UniversalProfile model, ControllerCapabilities capabilities = null, UniversalDeviceIdentity device = null)
        {
            TestMapper.KeyReferenceCountDict.Clear();
            TestMapper.MouseButtonReferenceCountDict.Clear();
            SendInputMapping mapping = new SendInputMapping();
            ProfileSerializer.EventInputMapper = mapping;

            capabilities = capabilities ?? Capabilities();
            UniversalController controller = new UniversalController(
                new UniversalControllerIdentity(Guid.NewGuid(), UniversalControllerBackendIds.Sdl3, "rig",
                    device ?? new UniversalDeviceIdentity(UniversalControllerBackendIds.Sdl3, "rig"), DateTimeOffset.UnixEpoch),
                capabilities,
                UniversalControllerStateSnapshot.Disconnected());

            Model = model;
            Mapper = new UniversalMapper(controller, model.Clone());
            Mapper.Start(output, mapping);
            JsmMergeTestKit.EndStartupGyroCalibration(Mapper);
            clock = new JsmVirtualClock(Mapper.ActionProfile);
        }

        // The relative mouse counts sent so far.
        public int MouseX => output.MouseX;
        public int MouseY => output.MouseY;

        // A controller with every input of the catalog.
        public static ControllerCapabilities Capabilities()
        {
            return new ControllerCapabilities(ControllerDisplayInfo.Unknown(),
                UniversalInputCatalog.All.Select(metadata => new ControllerInputDescriptor(metadata.Id, metadata.ValueKind)));
        }

        public static JsmRig FromModel(UniversalProfile model, ControllerCapabilities capabilities = null)
        {
            return new JsmRig(model, capabilities);
        }

        // As FromText, for a controller with this vendor, product and GUID.
        public static JsmRig FromTextOn(string text, ushort vendorId, ushort productId, string guid = "")
        {
            JsmMergeResult merge = JsmMergeTestKit.Merge(JsmBaseline.CreateProfile("rig"), text);
            JsmRig rig = new JsmRig(merge.Model, null, new UniversalDeviceIdentity(UniversalControllerBackendIds.Sdl3, "rig", vendorId: vendorId, productId: productId, guid: guid));
            rig.Merge = merge;
            return rig;
        }

        public static JsmRig FromText(string text, UniversalProfile baseModel = null)
        {
            JsmMergeResult merge = JsmMergeTestKit.Merge(baseModel ?? JsmBaseline.CreateProfile("rig"), text);
            JsmRig rig = new JsmRig(merge.Model);
            rig.Merge = merge;
            return rig;
        }

        // Exercise the same release/load path used by Apply, retaining held hardware inputs.
        public void ActivateProfile(UniversalProfile model)
        {
            Mapper.ActivateProfile(model);
            Model = model;
            JsmMergeTestKit.EndStartupGyroCalibration(Mapper);
            clock = new JsmVirtualClock(Mapper.ActionProfile);
            if (Now > 0) clock.Advance(Now);
            RecordEdges();
        }

        // The virtual clock finds the stopwatches of the profile's actions when it is made; call this after a mode shift swapped in actions it
        // has not seen.
        public JsmRig RefreshClock()
        {
            clock = new JsmVirtualClock(Mapper.ActionProfile);
            if (Now > 0) clock.Advance(Now);
            return this;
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

        // Angular velocity in radians per second, sent with every report from now on.
        // UniversalInputValue.Gyroscope takes (pitch, yaw, roll).
        public JsmRig SetGyro(double yaw, double pitch, double roll)
        {
            gyro = (yaw, pitch, roll);
            return this;
        }


        // Acceleration in metres per second squared as SDL reports it (a controller lying flat reads +9.8 on y), sent with
        // every report from now on, in the snapshot's frame as the SDL adapter converts it (SdlSensorConvention: x and y
        // negated). Until it is set the rig sends no accelerometer.
        public JsmRig SetAccel(double x, double y, double z)
        {
            accel = (-x, -y, z);
            return this;
        }

        // The contacts a touch surface reports from now on (none: the finger lifted). x from the left, y from the bottom.
        public JsmRig SetTouch(UniversalInputId surface, params (int Id, double X, double Y)[] contacts)
        {
            touches[surface] = contacts.Select(contact => new UniversalTouchContact(contact.Id, true, contact.X, contact.Y, null)).ToArray();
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
            return Run(endMs, 1, presses);
        }

        // The same with one report every dtMs (the first at t = 0, or dtMs after the last).
        public JsmRig Run(int endMs, int dtMs, params (UniversalInputId Input, int DownAt, int UpAt)[] presses)
        {
            while ((Now < 0 ? 0 : Now + dtMs) <= endMs)
            {
                int t = Now < 0 ? 0 : Now + dtMs;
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

                Report(dtMs);
            }

            return this;
        }

        private void Report(int dtMs = 1)
        {
            if (Now >= 0)
            {
                clock.Advance(dtMs);
                Now += dtMs;
            }
            else
            {
                Now = 0;
            }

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
                    case UniversalInputValueKind.Gyroscope:
                        values[metadata.Id] = UniversalInputValue.Gyroscope(gyro.Pitch, gyro.Yaw, gyro.Roll);
                        break;
                    case UniversalInputValueKind.Accelerometer:
                        if (accel is (double X, double Y, double Z) a) values[metadata.Id] = UniversalInputValue.Accelerometer(a.X, a.Y, a.Z);
                        break;
                    case UniversalInputValueKind.TouchSurface:
                        values[metadata.Id] = UniversalInputValue.TouchSurface(touches.TryGetValue(metadata.Id, out UniversalTouchContact[] contacts)
                            ? contacts : Array.Empty<UniversalTouchContact>());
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

        // The last report sent the virtual pad a new state (the dirty flag is cleared once the report is built).
        public bool PadReportSent => Mapper.LastPollSentGamepadReport;
    }
}
