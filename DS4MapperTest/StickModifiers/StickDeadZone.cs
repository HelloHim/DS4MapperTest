using System;

namespace DS4MapperTest.StickModifiers
{
    // The dead zone of a stick (and of the touchpad actions that work like one). It is applied in
    // one step to the stick's distance from the centre and keeps the direction, as JoyShockMapper's
    // processDeadZones does: the length is 0 up to the dead zone, 1 from MaxZone and linear in
    // between. With SeparateAxisDeadZones the dead zone is an oval with the semi-axes DeadZoneX
    // (horizontal) and DeadZoneY (vertical), worked out the same way along the stick's direction;
    // with the two equal it is exactly the circle of that size. MaxZone is always one circle.
    //
    // The per-axis Axial type is kept only for a dead zone built with per-axis settings (the
    // second constructor, used by the gyro direction pad); no stick can select it.
    public class StickDeadZone
    {
        public enum DeadZoneTypes : ushort
        {
            Radial,

            // An older shape; a profile that still names it loads as the circle.
            Bowtie,

            // Per-axis, for a dead zone built with per-axis settings only (GyroPadAction).
            Axial,
        }

        public class AxialDeadSettings
        {
            public double deadZone;
            public double maxZone = 1.0;
            public double antiDeadZone;

            public void CopyTo(AxialDeadSettings other)
            {
                other.deadZone = deadZone;
                other.maxZone = maxZone;
                other.antiDeadZone = antiDeadZone;
            }
        }

        private double deadZone;
        private double maxZone = 1.0;
        private double antiDeadZone;
        private bool circleDead = true;
        private DeadZoneTypes deadZoneType;
        private bool separateAxisDeadZones;
        private double deadZoneX;
        private double deadZoneY;

        // Built with per-axis settings: only then can the type be Axial.
        private readonly bool perAxisSettings;

        private AxialDeadSettings deadSettingsXAxis = new AxialDeadSettings();
        private AxialDeadSettings deadSettingsYAxis = new AxialDeadSettings();

        public bool inSafeZone;

        public bool CircleDead
        {
            get => circleDead;
            set
            {
                circleDead = value;
                DeadZoneType = circleDead ? DeadZoneTypes.Radial : DeadZoneTypes.Axial;
            }
        }

        public double DeadZone { get => deadZone; set => deadZone = value; }
        public double MaxZone { get => maxZone; set => maxZone = value; }
        public double AntiDeadZone { get => antiDeadZone; set => antiDeadZone = value; }

        // Radial, or Axial for a dead zone built with per-axis settings. Anything else (an old
        // Bowtie, or Axial on a stick) is the circle.
        public DeadZoneTypes DeadZoneType
        {
            get => deadZoneType;
            set => deadZoneType = value == DeadZoneTypes.Axial && perAxisSettings ? DeadZoneTypes.Axial : DeadZoneTypes.Radial;
        }

        public bool SeparateAxisDeadZones { get => separateAxisDeadZones; set => separateAxisDeadZones = value; }
        public double DeadZoneX { get => deadZoneX; set => deadZoneX = value; }
        public double DeadZoneY { get => deadZoneY; set => deadZoneY = value; }

        public AxialDeadSettings DeadSettingsXAxis
        {
            get => deadSettingsXAxis;
        }

        public AxialDeadSettings DeadSettingsYAxis
        {
            get => deadSettingsYAxis;
        }

        public StickDeadZone(double deadZone, double maxZone, double antiDeadZone)
        {
            this.deadZone = deadZone;
            this.maxZone = maxZone;
            this.antiDeadZone = antiDeadZone;
            deadZoneX = deadZone;
            deadZoneY = deadZone;
            circleDead = true;
            deadZoneType = DeadZoneTypes.Radial;
        }

        public StickDeadZone(double deadZoneX, double deadZoneY,
            double maxZoneX, double maxZoneY,
            double antiDeadZoneX, double antiDeadZoneY)
        {
            deadSettingsXAxis.deadZone = deadZoneX;
            deadSettingsXAxis.maxZone = maxZoneX;
            deadSettingsXAxis.antiDeadZone = antiDeadZoneX;

            deadSettingsYAxis.maxZone = maxZoneY;
            deadSettingsYAxis.deadZone = deadZoneY;
            deadSettingsYAxis.antiDeadZone = antiDeadZoneY;
            this.deadZoneX = deadZoneX;
            this.deadZoneY = deadZoneY;
            separateAxisDeadZones = true;
            perAxisSettings = true;
            circleDead = false;
            deadZoneType = DeadZoneTypes.Axial;
        }

        public StickDeadZone(StickDeadZone other)
        {
            deadZone = other.deadZone;
            maxZone = other.maxZone;
            antiDeadZone = other.antiDeadZone;
            separateAxisDeadZones = other.separateAxisDeadZones;
            deadZoneX = other.deadZoneX;
            deadZoneY = other.deadZoneY;
            other.deadSettingsXAxis.CopyTo(this.deadSettingsXAxis);
            other.deadSettingsYAxis.CopyTo(this.deadSettingsYAxis);
            perAxisSettings = other.perAxisSettings;
            circleDead = other.circleDead;
            deadZoneType = other.deadZoneType;
        }

        public void CalcOutValues(int axisXDir, int axisYDir,
            int maxDirX, int maxDirY,
            out double xNorm, out double yNorm)
        {
            if (deadZoneType == DeadZoneTypes.Axial && perAxisSettings)
            {
                CalcAxialValues(axisXDir, axisYDir, maxDirX, maxDirY, out xNorm, out yNorm);
                return;
            }

            double x = maxDirX != 0 ? axisXDir / (double)Math.Abs(maxDirX) : 0.0;
            double y = maxDirY != 0 ? axisYDir / (double)Math.Abs(maxDirY) : 0.0;
            double length = Math.Sqrt((x * x) + (y * y));
            double radius = length > 0.0 ? RadiusAlong(x / length, y / length) : 0.0;
            inSafeZone = length > radius;
            if (!inSafeZone)
            {
                xNorm = yNorm = 0.0;
                return;
            }

            // A dead zone that reaches the max zone jumps straight to full deflection.
            double scaledLength = length >= maxZone || radius >= maxZone ? 1.0 : (length - radius) / (maxZone - radius);
            scaledLength = (1.0 - antiDeadZone) * scaledLength + antiDeadZone;
            xNorm = x * scaledLength / length;
            yNorm = y * scaledLength / length;
        }

        // The dead zone's size along the direction (cos, sin): the circle's radius, or with split axes
        // the radius of the oval with semi-axes DeadZoneX and DeadZoneY in that direction.
        public double RadiusAlong(double cos, double sin)
        {
            if (!separateAxisDeadZones)
            {
                return deadZone;
            }

            if (deadZoneX == deadZoneY)
            {
                return deadZoneX;
            }

            if (deadZoneX <= 0.0 || deadZoneY <= 0.0)
            {
                // A zero semi-axis flattens the oval to a line along the other axis.
                return Math.Abs(cos) < 1e-12 ? Math.Max(deadZoneY, 0.0) : Math.Abs(sin) < 1e-12 ? Math.Max(deadZoneX, 0.0) : 0.0;
            }

            double a = deadZoneX, b = deadZoneY;
            return a * b / Math.Sqrt((b * cos * b * cos) + (a * sin * a * sin));
        }

        private void CalcAxialValues(int axisXDir, int axisYDir, int maxDirX, int maxDirY,
            out double xNorm, out double yNorm)
        {
            bool xNegative = axisXDir < 0;
            bool yNegative = axisYDir < 0;
            int currentDeadX = (int)(deadSettingsXAxis.deadZone * maxDirX);
            int currentDeadY = (int)(deadSettingsXAxis.deadZone * maxDirY);

            bool tempSafeZone;
            tempSafeZone = axisXDir >= 0 ? (axisXDir > currentDeadX) :
                (axisXDir < currentDeadX);
            if (tempSafeZone)
            {
                inSafeZone = true;
                double antiDeadX = deadSettingsXAxis.antiDeadZone;
                int maxZoneDirX = (int)(deadSettingsXAxis.maxZone * maxDirX);
                int valueX = (axisXDir < 0 && axisXDir < maxZoneDirX) ? maxZoneDirX : (axisXDir > 0 && axisXDir > maxZoneDirX) ? maxZoneDirX : axisXDir;
                xNorm = (1.0 - antiDeadX) * ((valueX - currentDeadX) / (double)(maxZoneDirX - currentDeadX)) + antiDeadX;
                if (xNegative) xNorm *= -1.0;
            }
            else
            {
                xNorm = 0.0;
            }

            tempSafeZone = axisYDir >= 0 ? (axisYDir > currentDeadY) : (axisYDir < currentDeadY);
            if (tempSafeZone)
            {
                inSafeZone = true;
                double antiDeadY = deadSettingsYAxis.antiDeadZone;
                int maxZoneDirY = (int)(deadSettingsYAxis.maxZone * maxDirY);
                int valueY = (axisYDir < 0 && axisYDir < maxZoneDirY) ? maxZoneDirY : (axisYDir > 0 && axisYDir > maxZoneDirY) ? maxZoneDirY : axisYDir;
                yNorm = (1.0 - antiDeadY) * ((valueY - currentDeadY) / (double)(maxZoneDirY - currentDeadY)) + antiDeadY;
                if (yNegative) yNorm *= -1.0;
            }
            else
            {
                yNorm = 0.0;
            }
        }

        public void SetAxialDeadZone(double deadzoneX, double deadzoneY)
        {
            deadSettingsXAxis.deadZone = deadzoneX;
            deadSettingsYAxis.deadZone = deadzoneY;
            DeadZoneType = DeadZoneTypes.Axial;
        }

        public bool ShouldInterpolate()
        {
            if (deadZoneType == DeadZoneTypes.Axial && perAxisSettings)
            {
                return deadSettingsXAxis.deadZone != 0.0 || deadSettingsYAxis.deadZone != 0.0 ||
                    deadSettingsXAxis.maxZone != 1.0 || deadSettingsYAxis.maxZone != 1.0 ||
                    deadSettingsXAxis.antiDeadZone != 0.0 || deadSettingsYAxis.antiDeadZone != 0.0;
            }

            return deadZone != 0.0 || maxZone != 1.0 || antiDeadZone != 0.0 ||
                (separateAxisDeadZones && (deadZoneX != 0.0 || deadZoneY != 0.0));
        }

        public void Release()
        {
            inSafeZone = false;
        }
    }
}
