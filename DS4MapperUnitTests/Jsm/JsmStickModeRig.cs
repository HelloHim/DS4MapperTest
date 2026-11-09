using DS4MapperTest;
using DS4MapperTest.MapperUtil;
using DS4MapperTest.StickActions;
using DS4MapperTest.Universal;
using DS4MapperTest.Universal.Mapping;
using DS4MapperTest.Universal.Profiles;

namespace DS4MapperUnitTests.Jsm
{
    // The real mapper (UniversalMapper) on a profile, polled with both sticks, recording everything it sends:
    // relative mouse counts, absolute cursor positions, wheel steps and key and mouse button presses. Used by the
    // MOUSE_RING, MOUSE_AREA, HYBRID_AIM and SCROLL_WHEEL tests.
    internal sealed class JsmStickModeRig : IDisposable
    {
        internal sealed class Recorder : VirtualKBMBase
        {
            public int X { get; private set; }
            public int Y { get; private set; }
            public List<(double X, double Y)> Absolute { get; } = new List<(double, double)>();
            public int WheelVertical { get; private set; }
            public List<string> Events { get; } = new List<string>();
            public HashSet<uint> KeysDown { get; } = new HashSet<uint>();

            public override bool Connect() => true;
            public override bool Disconnect() => true;
            public override void MoveRelativeMouse(int x, int y) { X += x; Y += y; }
            public override void MoveAbsoluteMouse(double x, double y) => Absolute.Add((x, y));
            public override void PerformMouseWheelEvent(int vertical, int horizontal)
            {
                WheelVertical += vertical;
                Events.Add("wheel " + vertical);
            }

            public override void PerformMouseButtonEvent(uint mouseButton) => Events.Add("button " + mouseButton);
            public override void PerformMouseButtonPress(uint mouseButton) => Events.Add("button down " + mouseButton);
            public override void PerformMouseButtonRelease(uint mouseButton) => Events.Add("button up " + mouseButton);
            public override void PerformKeyPress(uint key)
            {
                KeysDown.Add(key);
                Events.Add("down " + key);
            }

            public override void PerformKeyPressAlt(uint key) => PerformKeyPress(key);
            public override void PerformKeyRelease(uint key)
            {
                KeysDown.Remove(key);
                Events.Add("up " + key);
            }

            public override void PerformKeyReleaseAlt(uint key) => PerformKeyRelease(key);
            public override string GetDisplayName() => "stick mode rig";
            public override string GetIdentifier() => "stick mode rig";
            public override string GetFullDisplayName() => "stick mode rig";
        }

        private readonly UniversalController controller;
        private readonly long periodTicks;
        private long sequence;
        private long elapsedTicks;

        public Recorder Output { get; } = new Recorder();
        public UniversalMapper Mapper { get; }

        // The milliseconds since the rig's first poll.
        public double Milliseconds => elapsedTicks / (double)TimeSpan.TicksPerMillisecond;

        public JsmStickModeRig(UniversalProfile model, int rate = 1000)
        {
            SendInputMapping mapping = new SendInputMapping();
            ProfileSerializer.EventInputMapper = mapping;
            controller = new UniversalController(
                new UniversalControllerIdentity(Guid.NewGuid(), UniversalControllerBackendIds.Sdl3, "stick mode rig",
                    new UniversalDeviceIdentity(UniversalControllerBackendIds.Sdl3, "stick mode rig"), DateTimeOffset.UnixEpoch),
                JsmRig.Capabilities(),
                UniversalControllerStateSnapshot.Disconnected());
            // Test builds keep pressed keys in this shared table instead of sending them (Mapper.SyncKeyboard, MAKE_TESTS).
            TestMapper.KeyReferenceCountDict.Clear();
            Mapper = new UniversalMapper(controller, model.Clone());
            Mapper.Start(Output, mapping);
            JsmMergeTestKit.EndStartupGyroCalibration(Mapper);
            periodTicks = TimeSpan.TicksPerSecond / rate;

            // A centred first poll, so the first real poll has an elapsed time.
            Poll();
            elapsedTicks = 0;
        }

        public StickMapAction Action(UniversalInputId stick) =>
            Mapper.ActionProfile.CurrentActionSet.CurrentActionLayer.stickActionDict[stick == UniversalInputId.LeftStick ? "LeftStick" : "RightStick"];

        // One poll with the two sticks (y up positive); returns the relative counts this poll sent.
        public (int X, int Y) Poll(double leftX = 0.0, double leftY = 0.0, double rightX = 0.0, double rightY = 0.0)
        {
            int x = Output.X, y = Output.Y;
            Dictionary<UniversalInputId, UniversalInputValue> values = new Dictionary<UniversalInputId, UniversalInputValue>();
            foreach (UniversalInputMetadata metadata in UniversalInputCatalog.All)
            {
                switch (metadata.ValueKind)
                {
                    case UniversalInputValueKind.DigitalButton:
                        values[metadata.Id] = UniversalInputValue.DigitalButton(false);
                        break;
                    case UniversalInputValueKind.AnalogAxis1D:
                        values[metadata.Id] = UniversalInputValue.AnalogAxis(0.0);
                        break;
                    case UniversalInputValueKind.Stick2D:
                        values[metadata.Id] = UniversalInputValue.Stick(0.0, 0.0);
                        break;
                }
            }

            values[UniversalInputId.LeftStick] = UniversalInputValue.Stick(leftX, leftY);
            values[UniversalInputId.RightStick] = UniversalInputValue.Stick(rightX, rightY);
            sequence++;
            elapsedTicks += periodTicks;
            Mapper.ProcessSnapshot(new UniversalControllerStateSnapshot(
                DateTimeOffset.UnixEpoch.AddTicks(sequence * periodTicks), sequence, true, values));
            RecordKeys();
            return (Output.X - x, Output.Y - y);
        }

        // The keys the mapper holds now against the last poll's: presses and releases, in key order.
        public void RecordKeys()
        {
            HashSet<uint> now = new HashSet<uint>(TestMapper.KeyReferenceCountDict.Keys);
            foreach (uint key in Output.KeysDown.Except(now).OrderBy(key => key).ToList()) Output.PerformKeyRelease(key);
            foreach (uint key in now.Except(Output.KeysDown).OrderBy(key => key).ToList()) Output.PerformKeyPress(key);
        }

        public void Dispose()
        {
            Mapper.Stop(finalSync: false);
            controller.Dispose();
        }

        // One monitor of the given size: the primary monitor is the whole virtual desktop.
        public static IDisposable OneMonitor(int width = 1920, int height = 1080) =>
            Layout(new DesktopGeometry.Layout(0, 0, width, height, width, height));

        public static IDisposable Layout(DesktopGeometry.Layout layout)
        {
            Func<DesktopGeometry.Layout> saved = DesktopGeometry.Source;
            DesktopGeometry.Source = () => layout;
            return new Restore(() => DesktopGeometry.Source = saved);
        }

        private sealed class Restore : IDisposable
        {
            private readonly Action action;
            public Restore(Action action) => this.action = action;
            public void Dispose() => action();
        }
    }
}
