using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using DS4MapperTest.MapperUtil;
using DS4MapperTest.AxisModifiers;
using DS4MapperTest.StickModifiers;
using DS4MapperTest.ActionUtil;

namespace DS4MapperTest.StickActions
{
    // JoyShockMapper's MOUSE_RING stick mode (JoyShock.cpp processStick, bb69784, lines 1119-1137): while the
    // stick is outside its dead zone, its direction (not its distance) places the cursor RadiusPixels pixels from
    // the centre of a ScreenResolutionX by ScreenResolutionY screen. The position is worked out in those
    // configured pixels and sent as a fraction of the primary monitor, which is how JoyShockMapper's
    // setMouseNorm reaches Windows, so the configured resolution is authoritative: on a screen of another size
    // the ring scales with it. In the dead zone the cursor is left where it is.
    //
    // While the ring places the cursor, the mapper ignores the gyro mouse, the Joystick Mouse and the flick
    // stick for that poll (JoyShockMapper's lockMouse, main.cpp 1118); Hybrid Aim, Mouse Area, trackpads and
    // button mouse movement still move it, as they do in JoyShockMapper.
    //
    // One difference from JoyShockMapper bb69784: its vertical centre is SCREEN_RESOLUTION_X * 0.5 + 0.5
    // divided by SCREEN_RESOLUTION_Y (a typo in line 1129), which puts the ring below the centre on a wide
    // screen. The app uses SCREEN_RESOLUTION_Y, the centre of the screen its README and help text describe.
    public class StickMouseRing : StickMapAction
    {
        public class PropertyKeyStrings
        {
            public const string NAME = "Name";
            public const string DEAD_ZONE = "DeadZone";
            public const string MAX_ZONE = "MaxZone";
            public const string SCREEN_RESOLUTION_X = "ScreenResolutionX";
            public const string SCREEN_RESOLUTION_Y = "ScreenResolutionY";
            public const string RADIUS_PIXELS = "RadiusPixels";
        }

        private HashSet<string> fullPropertySet = new HashSet<string>()
        {
            PropertyKeyStrings.NAME,
            PropertyKeyStrings.DEAD_ZONE,
            PropertyKeyStrings.MAX_ZONE,
            PropertyKeyStrings.SCREEN_RESOLUTION_X,
            PropertyKeyStrings.SCREEN_RESOLUTION_Y,
            PropertyKeyStrings.RADIUS_PIXELS,
        };

        public const string ACTION_TYPE_NAME = "StickMouseRingAction";

        // JoyShockMapper's defaults (main.cpp initJsmSettings).
        public const double DefaultScreenResolutionX = 1920.0;
        public const double DefaultScreenResolutionY = 1080.0;
        public const double DefaultRadiusPixels = 128.0;
        public const double MaxScreenResolution = 100000.0;

        // The ring radius of profiles saved before the radius was in pixels: a fraction of the screen
        // height (it was applied to both axes as a fraction of each).
        public const double LegacyScreenHeight = DefaultScreenResolutionY;

        private StickDeadZone deadMod;
        private double screenResolutionX = DefaultScreenResolutionX;
        private double screenResolutionY = DefaultScreenResolutionY;
        private double radiusPixels = DefaultRadiusPixels;

        private double xNorm = 0.0, yNorm = 0.0;
        private double xMotion;
        private double yMotion;

        public StickDeadZone DeadMod { get => deadMod; }

        // The width JoyShockMapper works the position out in (SCREEN_RESOLUTION_X); positive.
        public double ScreenResolutionX
        {
            get => screenResolutionX;
            set => screenResolutionX = double.IsFinite(value) && value > 0.0 ? Math.Min(value, MaxScreenResolution) : screenResolutionX;
        }

        // The height (SCREEN_RESOLUTION_Y); positive.
        public double ScreenResolutionY
        {
            get => screenResolutionY;
            set => screenResolutionY = double.IsFinite(value) && value > 0.0 ? Math.Min(value, MaxScreenResolution) : screenResolutionY;
        }

        // The distance from the centre in pixels of that screen (MOUSE_RING_RADIUS); zero or more.
        public double RadiusPixels
        {
            get => radiusPixels;
            set => radiusPixels = double.IsFinite(value) ? Math.Clamp(value, 0.0, MaxScreenResolution) : radiusPixels;
        }

        public StickMouseRing()
        {
            actionTypeName = ACTION_TYPE_NAME;
            deadMod = new StickDeadZone(0.10, 1.0, 0.0);
            deadMod.CircleDead = true;
        }

        public StickMouseRing(StickDefinition stickDefinition)
        {
            actionTypeName = ACTION_TYPE_NAME;
            this.stickDefinition = stickDefinition;
            deadMod = new StickDeadZone(0.10, 1.0, 0.0);
            deadMod.CircleDead = true;
        }

        public StickMouseRing(StickMouseRing parentAction)
        {
            actionTypeName = ACTION_TYPE_NAME;
            this.parentAction = parentAction;
            parentAction.hasLayeredAction = true;
            mappingId = parentAction.mappingId;
            this.stickDefinition = new StickDefinition(parentAction.stickDefinition);
            deadMod = new StickDeadZone(parentAction.deadMod);
            screenResolutionX = parentAction.screenResolutionX;
            screenResolutionY = parentAction.screenResolutionY;
            radiusPixels = parentAction.radiusPixels;
        }

        // The cursor position for a stick direction, as fractions of the screen (JoyShock.cpp 1124-1132).
        public static (double X, double Y) RingPosition(double stickX, double stickY, double resolutionX,
            double resolutionY, double radius)
        {
            double length = Math.Sqrt(stickX * stickX + stickY * stickY);
            double normX = stickX / length;
            double normY = stickY / length;
            double mouseX = resolutionX * 0.5 + 0.5 + normX * radius;
            double mouseY = resolutionY * 0.5 + 0.5 - normY * radius;
            return (mouseX / resolutionX, mouseY / resolutionY);
        }

        public override void Prepare(Mapper mapper, int axisXVal, int axisYVal,
            bool alterState = true)
        {
            active = false;
            activeEvent = false;

            xNorm = 0.0; yNorm = 0.0;
            int axisXMid = stickDefinition.xAxis.mid, axisYMid = stickDefinition.yAxis.mid;
            int axisXDir = axisXVal - axisXMid, axisYDir = axisYVal - axisYMid;
            bool xNegative = axisXDir < 0;
            bool yNegative = axisYDir < 0;
            int maxDirX = (!xNegative ? stickDefinition.xAxis.max : stickDefinition.xAxis.min) - axisXMid;
            int maxDirY = (!yNegative ? stickDefinition.yAxis.max : stickDefinition.yAxis.min) - axisYMid;
            deadMod.CalcOutValues(axisXDir, axisYDir, maxDirX,
                    maxDirY, out xNorm, out yNorm);

            if (xNorm != 0.0 || yNorm != 0.0)
            {
                (xMotion, yMotion) = RingPosition(xNorm, yNorm, screenResolutionX, screenResolutionY, radiusPixels);
                active = true;
                activeEvent = true;
            }
        }

        public override void Event(Mapper mapper)
        {
            if (activeEvent)
            {
                mapper.SetAbsoluteMouseOnPrimaryMonitor(xMotion, yMotion);
                mapper.LockRelativeMouseForPoll();
            }

            active = xNorm != 0.0 || yNorm != 0.0;
            activeEvent = false;
        }

        public override void Release(Mapper mapper, bool resetState = true, bool ignoreReleaseActions = false)
        {
            xNorm = yNorm = 0.0;
            xMotion = yMotion = 0.0;
            active = false;
            activeEvent = false;
        }

        public override void SoftRelease(Mapper mapper, MapAction _, bool resetState = true)
        {
            xNorm = yNorm = 0.0;
            xMotion = yMotion = 0.0;
            active = false;
            activeEvent = false;
        }

        public override StickMapAction DuplicateAction()
        {
            return new StickMouseRing(this);
        }

        public override void SoftCopyFromParent(StickMapAction parentAction)
        {
            if (parentAction is StickMouseRing tempRingAction)
            {
                base.SoftCopyFromParent(parentAction);

                this.parentAction = parentAction;
                tempRingAction.hasLayeredAction = true;
                mappingId = tempRingAction.mappingId;

                this.stickDefinition =
                    new StickDefinition(tempRingAction.stickDefinition);

                tempRingAction.NotifyPropertyChanged += TempRingAction_NotifyPropertyChanged;

                IEnumerable<string> useParentProList =
                    fullPropertySet.Except(changedProperties);

                foreach (string parentPropType in useParentProList)
                {
                    ApplyParentProperty(tempRingAction, parentPropType);
                }
            }
        }

        private void TempRingAction_NotifyPropertyChanged(object sender, NotifyPropertyChangeArgs e)
        {
            CascadePropertyChange(e.Mapper, e.PropertyName);
        }

        protected override void CascadePropertyChange(Mapper mapper, string propertyName)
        {
            if (changedProperties.Contains(propertyName))
            {
                // Property already overridden in action. Leave
                return;
            }
            else if (parentAction == null)
            {
                // No parent action. Leave
                return;
            }

            StickMouseRing tempRingAction = parentAction as StickMouseRing;
            ApplyParentProperty(tempRingAction, propertyName);
        }

        private void ApplyParentProperty(StickMouseRing tempRingAction, string propertyType)
        {
            switch (propertyType)
            {
                case PropertyKeyStrings.NAME:
                    name = tempRingAction.name;
                    break;
                case PropertyKeyStrings.DEAD_ZONE:
                    deadMod.DeadZone = tempRingAction.deadMod.DeadZone;
                    break;
                case PropertyKeyStrings.MAX_ZONE:
                    deadMod.MaxZone = tempRingAction.deadMod.MaxZone;
                    break;
                case PropertyKeyStrings.SCREEN_RESOLUTION_X:
                    screenResolutionX = tempRingAction.screenResolutionX;
                    break;
                case PropertyKeyStrings.SCREEN_RESOLUTION_Y:
                    screenResolutionY = tempRingAction.screenResolutionY;
                    break;
                case PropertyKeyStrings.RADIUS_PIXELS:
                    radiusPixels = tempRingAction.radiusPixels;
                    break;
                default:
                    break;
            }
        }
    }
}
