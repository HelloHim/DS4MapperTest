namespace DS4MapperUnitTests.Jsm
{
    // JoyShockMapper bb69784's HYBRID_AIM, ported line for line in single precision from JoyShock.cpp (radial and
    // angleBasedDeadzone, lines 13-28; processStick, lines 1048-1057 and 1325-1469) and win32/InputHelpers.cpp
    // (moveMouse, lines 146-166), with the previous stick position kept as main.cpp 870-884 keeps it. The test
    // reference for the app's Hybrid Aim in mouse counts: written from the C++ source, not from the app.
    internal sealed class JsmHybridAimReference
    {
        private const int SMOOTHING_STEPS = 4;
        private const double M_PI = Math.PI;

        public float InnerDeadzone = 0.15f;
        public float OuterDeadzone = 0.1f;
        public float SensX = 360f, SensY = 360f;
        public float MouselikeX = 90f, MouselikeY = 90f;
        public float Power = 1f;
        public bool ReturnDeadzoneIsActive = true;
        public bool EdgePushIsActive = true;
        public float ReturnDeadzoneAngle = 45f;
        public float ReturnDeadzoneAngleCutoff = 90f;

        private float lastX, lastY;
        private float edgePushAmount;
        private float smallestMagnitude;
        private int smoothingCounter;
        private readonly float[] previousOutputX = new float[SMOOTHING_STEPS];
        private readonly float[] previousOutputY = new float[SMOOTHING_STEPS];
        private readonly float[] previousOutputRadial = new float[SMOOTHING_STEPS];
        private readonly float[] previousVelocitiesX = new float[SMOOTHING_STEPS];
        private readonly float[] previousVelocitiesY = new float[SMOOTHING_STEPS];

        private float accumulatedX, accumulatedY;
        public int X, Y;

        private static float radial(float vX, float vY, float X, float Y)
        {
            if (X != 0.0f && Y != 0.0f)
                return (vX * X + vY * Y) / MathF.Sqrt(X * X + Y * Y);
            else
                return 0.0f;
        }

        private static float angleBasedDeadzone(float theta, float returnDeadzone, float returnDeadzoneCutoff)
        {
            if (theta <= returnDeadzoneCutoff)
            {
                return (theta - returnDeadzone) / returnDeadzoneCutoff;
            }
            return 0f;
        }

        private void moveMouse(float x, float y)
        {
            accumulatedX += x;
            accumulatedY += y;
            int applicableX = (int)accumulatedX;
            int applicableY = (int)accumulatedY;
            accumulatedX -= applicableX;
            accumulatedY -= applicableY;
            X += applicableX;
            Y += applicableY;
        }

        // One poll: the stick as the controller reports it (y up positive) and the poll's time in seconds.
        public void Poll(float stickX, float stickY, float deltaTime)
        {
            float outerDeadzone = 1.0f - OuterDeadzone;
            float innerDeadzone = InnerDeadzone;
            float rawX = stickX;
            float rawY = stickY;
            float rawLength = MathF.Sqrt(rawX * rawX + rawY * rawY);
            float rawLastX = lastX;
            float rawLastY = lastY;

            float velocityX = rawX - rawLastX;
            float velocityY = -rawY + rawLastY;
            float velocityRadial = radial(velocityX, velocityY, rawX, -rawY);
            float deflection = rawLength;
            float previousDeflection = MathF.Sqrt(rawLastX * rawLastX + rawLastY * rawLastY);
            float magnitude = 0;
            float angle = MathF.Atan2(-rawY, rawX);
            bool inDeadzone = false;

            if (deflection > innerDeadzone)
            {
                inDeadzone = false;
                magnitude = (deflection - innerDeadzone) / (outerDeadzone - innerDeadzone);
                if (deflection > outerDeadzone)
                {
                    if (velocityRadial > 0.0f)
                    {
                        float dotProduct = velocityX * MathF.Sin(angle) + velocityY * -MathF.Cos(angle);
                        velocityX = dotProduct * MathF.Sin(angle);
                        velocityY = dotProduct * -MathF.Cos(angle);
                    }
                    magnitude = 1.0f;
                    if (previousDeflection <= outerDeadzone)
                    {
                        float averageVelocityX = 0.0f;
                        float averageVelocityY = 0.0f;
                        int steps = 0;
                        int counter = smoothingCounter;
                        while (steps < SMOOTHING_STEPS)
                        {
                            averageVelocityX += previousVelocitiesX[counter];
                            averageVelocityY += previousVelocitiesY[counter];
                            if (counter == 0)
                                counter = SMOOTHING_STEPS - 1;
                            else
                                counter--;
                            steps++;
                        }

                        if (EdgePushIsActive)
                        {
                            edgePushAmount *= smallestMagnitude;
                            edgePushAmount += radial(averageVelocityX, averageVelocityY, rawX, -rawY) / steps;
                            smallestMagnitude = 1f;
                        }
                    }
                }
            }
            else
            {
                edgePushAmount = 0.0f;
                inDeadzone = true;
            }

            if (magnitude < smallestMagnitude)
                smallestMagnitude = magnitude;

            float outputX = SensX / 2f * MathF.Pow(magnitude, Power) * MathF.Cos(angle) * deltaTime;
            float outputY = SensY / 2f * MathF.Pow(magnitude, Power) * MathF.Sin(angle) * deltaTime;
            outputX += MouselikeX * MathF.Pow(smallestMagnitude, Power) * MathF.Cos(angle) * edgePushAmount;
            outputY += MouselikeY * MathF.Pow(smallestMagnitude, Power) * MathF.Sin(angle) * edgePushAmount;
            outputX += MouselikeX * velocityX;
            outputY += MouselikeY * velocityY;

            if (smoothingCounter < SMOOTHING_STEPS - 1)
                smoothingCounter++;
            else
                smoothingCounter = 0;

            previousVelocitiesX[smoothingCounter] = velocityX;
            previousVelocitiesY[smoothingCounter] = velocityY;
            float outputRadial = radial(outputX, outputY, rawX, -rawY);
            previousOutputRadial[smoothingCounter] = outputRadial;
            previousOutputX[smoothingCounter] = outputX;
            previousOutputY[smoothingCounter] = outputY;

            if (ReturnDeadzoneIsActive)
            {
                float averageOutputX = 0f;
                float averageOutputY = 0f;
                for (int i = 0; i < SMOOTHING_STEPS; i++)
                {
                    averageOutputX += previousOutputX[i];
                    averageOutputY += previousOutputY[i];
                }
                float averageOutput = MathF.Sqrt(averageOutputX * averageOutputX + averageOutputY * averageOutputY) / SMOOTHING_STEPS;
                averageOutputX /= SMOOTHING_STEPS;
                averageOutputY /= SMOOTHING_STEPS;

                float averageOutputRadial = 0;
                for (int i = 0; i < SMOOTHING_STEPS; i++)
                {
                    averageOutputRadial += previousOutputRadial[i];
                }
                averageOutputRadial /= SMOOTHING_STEPS;
                float returnDeadzone1 = 1f;
                float angleOutputToCenter = 0;
                float returningDeadzone = (float)(ReturnDeadzoneAngle / 180f * M_PI);
                float returningCutoff = (float)(ReturnDeadzoneAngleCutoff / 180f * M_PI);

                if (averageOutputRadial < 0f)
                {
                    angleOutputToCenter = (float)Math.Abs(M_PI - MathF.Acos((averageOutputX * rawLastX + averageOutputY * -rawLastY) / (averageOutput * previousDeflection)));
                    returnDeadzone1 = angleBasedDeadzone(angleOutputToCenter, returningDeadzone, returningCutoff);
                }
                float returnDeadzone2 = 1f;
                if (inDeadzone)
                {
                    if (averageOutputRadial < 0f)
                    {
                        float angleEquivalent = MathF.Abs(rawLastX * averageOutputY + -rawLastY * -averageOutputX) / averageOutput;
                        returnDeadzone2 = angleBasedDeadzone(angleEquivalent, returningDeadzone, returningCutoff);
                    }
                    else
                    {
                        float angleEquivalent = MathF.Asin(previousDeflection / innerDeadzone);
                        returnDeadzone2 = angleBasedDeadzone(angleEquivalent, returningDeadzone, returningCutoff);
                    }
                }
                // std::min({ a, b }) keeps the first unless the second compares smaller.
                float returnDeadzone = returnDeadzone2 < returnDeadzone1 ? returnDeadzone2 : returnDeadzone1;
                outputX *= returnDeadzone;
                outputY *= returnDeadzone;
                if (returnDeadzone == 0f)
                    edgePushAmount = 0f;
            }

            moveMouse(outputX, outputY);
            lastX = stickX;
            lastY = stickY;
        }
    }
}
