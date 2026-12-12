// SET_MOTION_STICK_NEUTRAL of JoyShockMapper-CC: main.cpp joyShockPollCallback lines 503 to 518 and 1282 to 1283 at
// https://github.com/evan1mclean/JSM_custom_curve (no licence file), commit 0ace2daec59816d35e2859dcf2b2fc27d5958863, with
// quatMaths.cpp's Quat and Vec. Single precision, as there.
using System;

namespace DS4MapperTest.GyroActions
{
    // The orientation the motion stick treats as flat: the gravity direction when it was set is turned to straight down.
    public sealed class JsmMotionNeutral
    {
        private float w = 1.0f, x, y, z;

        public void Reset()
        {
            w = 1.0f;
            x = y = z = 0.0f;
        }

        // The neutral quaternion for a gravity direction (the controller's, before any neutral).
        public void SetFromGravity(float gravX, float gravY, float gravZ)
        {
            float length = MathF.Sqrt(gravX * gravX + gravY * gravY + gravZ * gravZ);
            float nx = gravX, ny = gravY, nz = gravZ;
            if (length != 0.0f)
            {
                float fix = 1.0f / length;
                nx *= fix;
                ny *= fix;
                nz *= fix;
            }

            float diffAngle = MathF.Acos(Math.Clamp(-gravY, -1.0f, 1.0f));

            // (0, -1, 0) cross the normalised gravity.
            float ax = -1.0f * nz - 0.0f * ny;
            float ay = 0.0f * nx - 0.0f * nz;
            float az = 0.0f * ny - (-1.0f) * nx;
            float qw = MathF.Cos(diffAngle * 0.5f);

            // Quat::Normalize keeps w and rescales the vector part to match it.
            float vectorLength = MathF.Sqrt(ax * ax + ay * ay + az * az);
            float targetLength = 1.0f - qw * qw;
            if (targetLength <= 0.0f || vectorLength <= 0.0f)
            {
                Reset();
                return;
            }

            float fixFactor = MathF.Sqrt(targetLength) / vectorLength;
            w = qw;
            x = ax * fixFactor;
            y = ay * fixFactor;
            z = az * fixFactor;
        }

        // grav * neutral.Inverse(): the gravity in the neutral frame.
        public (float X, float Y, float Z) Apply(float gravX, float gravY, float gravZ)
        {
            if (w == 1.0f && x == 0.0f && y == 0.0f && z == 0.0f) return (gravX, gravY, gravZ);

            // Vec * Quat q is q * (0, v) * q.Inverse(), with q = neutral.Inverse().
            (float W, float X, float Y, float Z) q = (w, -x, -y, -z);
            (float W, float X, float Y, float Z) temp = Multiply(q, (0.0f, gravX, gravY, gravZ));
            (float W, float X, float Y, float Z) result = Multiply(temp, (q.W, -q.X, -q.Y, -q.Z));
            return (result.X, result.Y, result.Z);
        }

        private static (float W, float X, float Y, float Z) Multiply((float W, float X, float Y, float Z) l, (float W, float X, float Y, float Z) r)
        {
            return (l.W * r.W - l.X * r.X - l.Y * r.Y - l.Z * r.Z,
                l.W * r.X + l.X * r.W + l.Y * r.Z - l.Z * r.Y,
                l.W * r.Y - l.X * r.Z + l.Y * r.W + l.Z * r.X,
                l.W * r.Z + l.X * r.Y - l.Y * r.X + l.Z * r.W);
        }
    }
}
