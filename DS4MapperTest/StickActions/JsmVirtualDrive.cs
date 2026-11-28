using DS4MapperTest.MapperUtil;
using System;

namespace DS4MapperTest.StickActions
{
    // What a stick mode that drives a virtual stick does (JoyShock::processStick, JSM-CC 0ace2da): the stick itself through the virtual
    // stick output, the angle to an axis, winding, or (the motion stick's own) steering.
    public enum JsmVirtualStickKind
    {
        None,
        Stick,
        AngleToX,
        AngleToY,
        WindX,
        SteerX,
    }

    // One physical stick's state for these modes: after the orientation and dead zones, and the same for the last poll.
    public struct JsmVirtualStickInput
    {
        public float StickX, StickY, StickLength;
        public float PreviousX, PreviousY;

        // The touch stick of a finger that is not down: JSM-CC's second touch stick would overwrite the first with a centred virtual
        // stick every poll, so a single finger could never drive LEFT_STICK or RIGHT_STICK; the idle one adds nothing here instead.
        public bool Idle;

        // Steering only: what JsmMotionStick.Steer gave.
        public bool SteerWritten;
        public float SteerValue;
    }

    // Runs one of those modes each poll for one physical stick and keeps what it needs between polls (the winding, whether it wrote).
    public sealed class JsmVirtualDrive
    {
        private readonly JsmStickShapes shapes = new JsmStickShapes();
        private bool written;
        private StickActionCodes writtenTarget;

        public void Reset()
        {
            shapes.Reset();
            written = false;
        }

        // 'settings': the profile's angle and wind settings; 'write': the virtual stick sink (stick space, x right, y up).
        public void Update(JsmVirtualStickKind kind, StickActionCodes target, in JsmVirtualStickInput input, Profile profile, float deltaTime,
            JsmVirtualStickMixer mixer, Action<StickActionCodes, double, double> write)
        {
            bool doWrite = false;
            float value = 0.0f;
            bool isX = true;
            if (kind == JsmVirtualStickKind.None || target == StickActionCodes.Empty)
            {
                shapes.Reset();
            }
            else
            {
                JsmVirtualStickShaping shaping = profile.OutputGamepadSettings?.VirtualSticks?.For(target) ?? new JsmVirtualStickShaping();
                JsmUndeadzone undeadzone = new JsmUndeadzone((float)shaping.UndeadzoneInner, (float)shaping.UndeadzoneOuter, (float)shaping.Unpower);
                switch (kind)
                {
                    case JsmVirtualStickKind.Stick:
                        if (!input.Idle) mixer.AddStick(target, input.PreviousX, input.PreviousY, input.StickLength);
                        break;
                    case JsmVirtualStickKind.AngleToX:
                    case JsmVirtualStickKind.AngleToY:
                        isX = kind == JsmVirtualStickKind.AngleToX;
                        doWrite = JsmStickShapes.AngleTo(input.StickX, input.StickY, isX, (float)profile.AngleToAxisDeadZoneInner,
                            (float)profile.AngleToAxisDeadZoneOuter, 1.0f, undeadzone, out value);
                        break;
                    case JsmVirtualStickKind.WindX:
                        doWrite = shapes.Wind(input.StickX, input.StickY, input.PreviousX, input.PreviousY, deltaTime,
                            (float)profile.WindStickRange, (float)profile.WindStickPower, (float)profile.UnwindRate, undeadzone, out value);
                        break;
                    case JsmVirtualStickKind.SteerX:
                        doWrite = input.SteerWritten;
                        value = input.SteerValue;
                        break;
                }
            }

            if (doWrite)
            {
                write(target, isX ? value : 0.0, isX ? 0.0 : value);
                written = true;
                writtenTarget = target;
            }
            else if (written && (kind == JsmVirtualStickKind.None || kind != JsmVirtualStickKind.WindX))
            {
                write(writtenTarget, 0.0, 0.0);
                written = false;
            }
        }
    }
}
