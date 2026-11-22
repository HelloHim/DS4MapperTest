// A reference for the stick to mouse step of JoyShockMapper, ported from
// https://github.com/Electronicks/JoyShockMapper at commit bb69784 (MIT licence,
// Copyright 2018-2021 Julian "Jibb" Smart; Copyright 2021- Nicolas Lessard; see JsmCorpus/LICENSE-JoyShockMapper.md):
//   JoyShockMapper/src/JoyShock.cpp  JoyShock::processDeadZones, JoyShock::processStick (the AIM and
//                                    flick branches), JoyShock::handleFlickStick (mouse output),
//                                    JoyShock::getSmoothedStickRotation
//   JoyShockMapper/src/main.cpp      joyShockPollCallback: one stick per call, camSpeedX/Y summed and
//                                    sent once through shapedSensitivityMoveMouse(.., camSpeedX, -camSpeedY)
//   JoyShockMapper/include/InputHelpers.h shapedSensitivityMoveMouse
//   JoyShockMapper/src/win32/InputHelpers.cpp moveMouse (float accumulation, truncation to int)
// It covers the modes (NO_MOUSE gives no mouse motion, AIM, FLICK,
// FLICK_ONLY, ROTATE_ONLY) for one stick, with STICK_POWER fixed at 1 and no stick acceleration
// (STICK_ACCELERATION_RATE 0), CONTROLLER_ORIENTATION FORWARD, FLICK_STICK_OUTPUT MOUSE and
// os_mouse_speed 1 (the Windows default). Arithmetic is single precision, as in JoyShockMapper;
// where C++ promotes to double (M_PI), so does this port.
//
// Time: JoyShockMapper sets _timeNow at the start of a poll and a new flick takes
// started_flick = steady_clock::now() a few microseconds later in the same poll, so the poll that
// starts a flick moves (almost) nothing and the next poll is the first to turn. The port uses
// started_flick = _timeNow (the microseconds are not modelled): the flick starts in the poll after
// the stick crosses the threshold, exactly as in JoyShockMapper up to those microseconds.
namespace DS4MapperUnitTests.Jsm
{
    internal sealed class JsmStickReference
    {
        public enum Mode
        {
            NoMouse,
            Aim,
            Flick,
            FlickOnly,
            RotateOnly,
        }

        // JoyShock::NUM_SAMPLES.
        private const int NumSamples = 256;

        public Mode StickMode = Mode.NoMouse;
        public float InnerDeadzone = 0.15f;
        public float OuterDeadzone = 0.1f;
        public float StickSensX = 360.0f;
        public float StickSensY = 360.0f;
        public float StickPower = 1.0f;
        // STICK_ACCELERATION_RATE and STICK_ACCELERATION_CAP (JSM-CC and JoyShockMapper 3.6).
        public float StickAccelerationRate = 0.0f;
        public float StickAccelerationCap = 1000000.0f;
        // LEFT_STICK_AXIS or RIGHT_STICK_AXIS (1 STANDARD, -1 INVERTED), applied to the raw stick (main.cpp 1259-1276).
        public int AxisX = 1;
        public int AxisY = 1;
        // CONTROLLER_ORIENTATION: 0 FORWARD, 1 LEFT, 2 RIGHT, 3 BACKWARD (JoyShock::processStick, JoyShock.cpp 1106-1131).
        public int Orientation;
        public float RealWorldCalibration = 40.0f;
        public float InGameSens = 1.0f;
        public float FlickTime = 0.1f;
        public float FlickTimeExponent = 0.0f;
        // FLICK_SNAP_MODE: 0 (NONE), 4 (FOUR) or 8 (EIGHT).
        public int FlickSnapMode;
        public float FlickSnapStrength = 1.0f;
        public float FlickDeadzoneAngle = 0.0f;
        public float RotateSmoothOverride = -1.0f;
        // TICK_TIME: the flick smoothing window is ceil(64 / TICK_TIME) samples, whatever the poll rate.
        public float TickTimeMs = 3.0f;

        // Stick state (struct Stick).
        private float lastX;
        private float lastY;
        private bool isFlicking;
        // Stick::acceleration.
        private float acceleration = 1.0f;
        private long startedFlickMicros;
        private float deltaFlick;
        private float flickPercentDone;
        private float flickRotationCounter;

        // JoyShock state.
        private readonly float[] flickSamples = new float[NumSamples];
        private int frontSample;
        private long nowMicros;

        // moveMouse.
        private float accumulatedX;
        private float accumulatedY;

        public int TotalX { get; private set; }
        public int TotalY { get; private set; }
        public bool IsFlicking => isFlicking;

        // One poll. stickX right positive, stickY up positive, both in -1..1 as JoyShockLibrary gives
        // them. Returns the counts sent this poll and the movement before truncation (moveMouse's
        // arguments: x = camSpeedX, y = -camSpeedY, so y is positive downwards like the mouse).
        public (int Dx, int Dy, float RawX, float RawY) Step(float stickX, float stickY, float deltaTime)
        {
            nowMicros += (long)Math.Round(deltaTime * 1000000.0);
            float camSpeedX = 0.0f;
            float camSpeedY = 0.0f;
            float calX = stickX * AxisX;
            float calY = stickY * AxisY;
            ProcessStick(calX, calY, deltaTime, ref camSpeedX, ref camSpeedY);
            lastX = calX;
            lastY = calY;

            float x = 0.0f * deltaTime + camSpeedX;
            float y = 0.0f * deltaTime + -camSpeedY;
            (int dx, int dy) = MoveMouse(x, y);
            return (dx, dy, x, y);
        }

        // JoyShock::processDeadZones: returns true when the stick reaches the outer deadzone.
        public static bool ProcessDeadZones(ref float x, ref float y, float innerDeadzone, float outerDeadzone)
        {
            float length = MathF.Sqrt(x * x + y * y);
            if (length <= innerDeadzone)
            {
                x = 0.0f;
                y = 0.0f;
                return false;
            }

            if (length >= outerDeadzone)
            {
                x /= length;
                y /= length;
                return true;
            }

            if (length > innerDeadzone)
            {
                float scaledLength = (length - innerDeadzone) / (outerDeadzone - innerDeadzone);
                float rescale = scaledLength / length;
                x *= rescale;
                y *= rescale;
            }

            return false;
        }

        private void ProcessStick(float stickX, float stickY, float deltaTime, ref float camSpeedX, ref float camSpeedY)
        {
            float rotatedLastX = lastX;
            float rotatedLastY = lastY;
            float temp;
            switch (Orientation)
            {
                case 1:
                    temp = stickX;
                    stickX = -stickY;
                    stickY = temp;
                    temp = rotatedLastX;
                    rotatedLastX = -rotatedLastY;
                    rotatedLastY = temp;
                    break;
                case 2:
                    temp = stickX;
                    stickX = stickY;
                    stickY = -temp;
                    temp = rotatedLastX;
                    rotatedLastX = rotatedLastY;
                    rotatedLastY = -temp;
                    break;
                case 3:
                    stickX = -stickX;
                    stickY = -stickY;
                    rotatedLastX = -rotatedLastX;
                    rotatedLastY = -rotatedLastY;
                    break;
            }

            float outerDeadzone = 1.0f - OuterDeadzone;
            float innerDeadzone = InnerDeadzone;
            float processedLastX = rotatedLastX;
            float processedLastY = rotatedLastY;
            ProcessDeadZones(ref processedLastX, ref processedLastY, innerDeadzone, outerDeadzone);
            bool pegged = ProcessDeadZones(ref stickX, ref stickY, innerDeadzone, outerDeadzone);
            float stickLength = MathF.Sqrt(stickX * stickX + stickY * stickY);

            if (StickMode == Mode.Flick || StickMode == Mode.FlickOnly || StickMode == Mode.RotateOnly)
            {
                camSpeedX += HandleFlickStick(stickX, stickY, processedLastX, processedLastY, stickLength);
            }
            else if (StickMode == Mode.Aim)
            {
                if (!pegged)
                {
                    acceleration = 1.0f;
                }

                if (stickLength != 0.0f)
                {
                    float warpedStickLengthX = MathF.Pow(stickLength, StickPower);
                    float warpedStickLengthY = warpedStickLengthX;
                    warpedStickLengthX *= StickSensX * RealWorldCalibration / 1.0f / InGameSens;
                    warpedStickLengthY *= StickSensY * RealWorldCalibration / 1.0f / InGameSens;
                    camSpeedX += stickX / stickLength * warpedStickLengthX * acceleration * deltaTime;
                    camSpeedY += stickY / stickLength * warpedStickLengthY * acceleration * deltaTime;
                    if (pegged)
                    {
                        acceleration += StickAccelerationRate * deltaTime;
                        if (acceleration > StickAccelerationCap)
                        {
                            acceleration = StickAccelerationCap;
                        }
                    }
                }
            }
        }

        private float HandleFlickStick(float stickX, float stickY, float lastOffsetX, float lastOffsetY, float stickLength)
        {
            float mouseCalibrationFactor = (float)(180.0f / Math.PI / 1.0f);

            float camSpeedX = 0.0f;
            float offsetX = stickX;
            float offsetY = stickY;
            float flickStickThreshold = 1.0f;
            if (isFlicking)
            {
                flickStickThreshold *= 0.9f;
            }

            if (stickLength >= flickStickThreshold)
            {
                float stickAngle = MathF.Atan2(-offsetX, offsetY);
                if (!isFlicking)
                {
                    isFlicking = true;
                    if (StickMode != Mode.RotateOnly)
                    {
                        if (FlickSnapMode != 0)
                        {
                            float snapInterval = (float)Math.PI;
                            if (FlickSnapMode == 4)
                            {
                                snapInterval = (float)(Math.PI / 2.0f);
                            }
                            else if (FlickSnapMode == 8)
                            {
                                snapInterval = (float)(Math.PI / 4.0f);
                            }

                            float snappedAngle = MathF.Round(stickAngle / snapInterval, MidpointRounding.AwayFromZero) * snapInterval;
                            stickAngle = stickAngle * (1.0f - FlickSnapStrength) + snappedAngle * FlickSnapStrength;
                        }

                        if (MathF.Abs(stickAngle) * (float)(180.0f / Math.PI) < FlickDeadzoneAngle)
                        {
                            stickAngle = 0.0f;
                        }

                        startedFlickMicros = nowMicros;
                        deltaFlick = stickAngle;
                        flickPercentDone = 0.0f;
                        ResetSmoothSample();
                        flickRotationCounter = stickAngle;
                    }
                }
                else if (StickMode != Mode.FlickOnly)
                {
                    float lastStickAngle = MathF.Atan2(-lastOffsetX, lastOffsetY);
                    float angleChange = stickAngle - lastStickAngle;
                    angleChange = (float)((angleChange + Math.PI) % (2.0f * Math.PI));
                    if (angleChange < 0)
                    {
                        angleChange = (float)(angleChange + 2.0f * Math.PI);
                    }

                    angleChange = (float)(angleChange - Math.PI);
                    flickRotationCounter += angleChange;
                    float flickSpeedConstant = RealWorldCalibration * mouseCalibrationFactor / InGameSens;
                    float flickSpeed = -(angleChange * flickSpeedConstant);
                    int maxSmoothingSamples = Math.Min(NumSamples, (int)MathF.Ceiling(64.0f / TickTimeMs));
                    float stepSize = 0.01f;
                    if (RotateSmoothOverride < 0.0f)
                    {
                        camSpeedX = GetSmoothedStickRotation(flickSpeed, flickSpeedConstant * stepSize * 2.0f,
                            flickSpeedConstant * stepSize * 4.0f, maxSmoothingSamples);
                    }
                    else
                    {
                        camSpeedX = GetSmoothedStickRotation(flickSpeed, flickSpeedConstant * RotateSmoothOverride,
                            flickSpeedConstant * RotateSmoothOverride * 2.0f, maxSmoothingSamples);
                    }
                }
            }
            else if (isFlicking)
            {
                isFlicking = false;
            }

            // The mouse branch: always run, flick or not.
            float secondsSinceFlick = (nowMicros - startedFlickMicros) / 1000000.0f;
            float newPercent = secondsSinceFlick / FlickTime;
            if (MathF.Abs(deltaFlick) > 0.0f)
            {
                newPercent = (float)(newPercent / Math.Pow(MathF.Abs(deltaFlick) / Math.PI, FlickTimeExponent));
            }

            if (newPercent > 1.0f)
            {
                newPercent = 1.0f;
            }

            float oldShapedPercent = 1.0f - flickPercentDone;
            oldShapedPercent *= oldShapedPercent;
            oldShapedPercent = 1.0f - oldShapedPercent;
            flickPercentDone = newPercent;
            newPercent = 1.0f - newPercent;
            newPercent *= newPercent;
            newPercent = 1.0f - newPercent;
            float camSpeedChange = (newPercent - oldShapedPercent) * deltaFlick * RealWorldCalibration * -mouseCalibrationFactor / InGameSens;
            camSpeedX += camSpeedChange;
            return camSpeedX;
        }

        private void ResetSmoothSample()
        {
            frontSample = 0;
            Array.Clear(flickSamples, 0, flickSamples.Length);
        }

        // JoyShock::getSmoothedStickRotation.
        private float GetSmoothedStickRotation(float value, float bottomThreshold, float topThreshold, int maxSamples)
        {
            frontSample--;
            if (frontSample < 0)
            {
                frontSample = NumSamples - 1;
            }

            float length = MathF.Abs(value);
            float immediateFactor;
            if (topThreshold <= bottomThreshold)
            {
                immediateFactor = 1.0f;
            }
            else
            {
                immediateFactor = (length - bottomThreshold) / (topThreshold - bottomThreshold);
            }

            if (immediateFactor < 0.0f)
            {
                immediateFactor = 0.0f;
            }
            else if (immediateFactor > 1.0f)
            {
                immediateFactor = 1.0f;
            }

            float smoothFactor = 1.0f - immediateFactor;
            float front = flickSamples[frontSample] = value * smoothFactor;
            float result = front / maxSamples;
            for (int i = 1; i < maxSamples; i++)
            {
                int rotatedIndex = (frontSample + i) % NumSamples;
                result += flickSamples[rotatedIndex] / maxSamples;
            }

            return result + value * immediateFactor;
        }

        // moveMouse: keeps the float remainder, sends the truncated whole counts.
        private (int, int) MoveMouse(float x, float y)
        {
            accumulatedX += x;
            accumulatedY += y;
            int applicableX = (int)accumulatedX;
            int applicableY = (int)accumulatedY;
            accumulatedX -= applicableX;
            accumulatedY -= applicableY;
            TotalX += applicableX;
            TotalY += applicableY;
            return (applicableX, applicableY);
        }
    }
}
