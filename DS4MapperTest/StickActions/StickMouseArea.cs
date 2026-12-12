using System;
using System.Collections.Generic;
using System.Linq;
using DS4MapperTest.MapperUtil;

namespace DS4MapperTest.StickActions
{
    // JoyShockMapper's MOUSE_AREA stick mode (JoyShock.cpp processStick, bb69784, lines 1110-1118): every poll
    // the cursor moves by how far the stick moved since the last poll, times RadiusPixels (MOUSE_RING_RADIUS).
    // Pushing the stick from the centre to the edge moves the cursor RadiusPixels pixels; returning it moves
    // the cursor back. The stick's raw position is used, with no dead zone, and the previous position is the
    // physical stick's last poll whatever it was bound to, so turning the mode on never jumps the cursor.
    //
    // The movement is relative, so it adds to the gyro and every other mouse source (it is not stopped by a
    // Mouse Ring either). Fractions of a pixel are kept and carried to the next poll, as JoyShockMapper's
    // moveMouse does. Not the app's Absolute Mouse, which places the cursor inside a box.
    public class StickMouseArea : StickMapAction
    {
        public class PropertyKeyStrings
        {
            public const string NAME = "Name";
            public const string RADIUS_PIXELS = "RadiusPixels";
        }

        private HashSet<string> fullPropertySet = new HashSet<string>()
        {
            PropertyKeyStrings.NAME,
            PropertyKeyStrings.RADIUS_PIXELS,
        };

        public const string ACTION_TYPE_NAME = "StickMouseAreaAction";

        public const double DefaultRadiusPixels = StickMouseRing.DefaultRadiusPixels;
        public const double MaxRadiusPixels = StickMouseRing.MaxScreenResolution;

        private double radiusPixels = DefaultRadiusPixels;

        // The pixels not sent yet (JoyShockMapper's moveMouse accumulator).
        private double remainderX, remainderY;
        private int xMotion, yMotion;

        // Pixels the cursor moves for a stick travel from the centre to the edge (MOUSE_RING_RADIUS).
        public double RadiusPixels
        {
            get => radiusPixels;
            set => radiusPixels = double.IsFinite(value) ? Math.Clamp(value, 0.0, MaxRadiusPixels) : radiusPixels;
        }

        public StickMouseArea()
        {
            actionTypeName = ACTION_TYPE_NAME;
        }

        public StickMouseArea(StickDefinition stickDefinition) : this()
        {
            this.stickDefinition = stickDefinition;
        }

        public StickMouseArea(StickMouseArea parentAction)
        {
            actionTypeName = ACTION_TYPE_NAME;
            this.parentAction = parentAction;
            parentAction.hasLayeredAction = true;
            mappingId = parentAction.mappingId;
            this.stickDefinition = new StickDefinition(parentAction.stickDefinition);
            radiusPixels = parentAction.radiusPixels;
        }

        // An axis value as a fraction of its half range, as JoyShockMapper's stick values are.
        private static double Raw(int value, StickDefinition.StickAxisData axis)
        {
            int direction = value - axis.mid;
            int extent = (direction >= 0 ? axis.max : axis.min) - axis.mid;
            return extent != 0 ? direction / (double)Math.Abs(extent) : 0.0;
        }

        // The cursor movement for one poll, before rounding (JoyShock.cpp 1114-1115).
        public static (double X, double Y) Movement(double rawX, double rawY, double lastX, double lastY, double radius)
        {
            return ((rawX - lastX) * radius, (rawY - lastY) * -1.0 * radius);
        }

        public override void Prepare(Mapper mapper, int axisXVal, int axisYVal, bool alterState = true)
        {
            (int previousX, int previousY) = mapper.PreviousStickAxes;
            (double moveX, double moveY) = Movement(Raw(axisXVal, stickDefinition.xAxis), Raw(axisYVal, stickDefinition.yAxis),
                Raw(previousX, stickDefinition.xAxis), Raw(previousY, stickDefinition.yAxis), radiusPixels);

            // moveMouse: add, send the whole pixels (towards zero), keep the rest.
            remainderX += moveX;
            remainderY += moveY;
            xMotion = (int)remainderX;
            yMotion = (int)remainderY;
            remainderX -= xMotion;
            remainderY -= yMotion;

            active = xMotion != 0 || yMotion != 0;
            activeEvent = active;
        }

        public override void Event(Mapper mapper)
        {
            if (xMotion != 0 || yMotion != 0)
            {
                mapper.AddRouteRelativeMouseMotion(MouseOutputRoute.JoystickMouse, xMotion, yMotion);
                mapper.SetRouteRelativeMouseSync(MouseOutputRoute.JoystickMouse, true);
            }

            xMotion = yMotion = 0;
            active = false;
            activeEvent = false;
        }

        public override void Release(Mapper mapper, bool resetState = true, bool ignoreReleaseActions = false)
        {
            remainderX = remainderY = 0.0;
            xMotion = yMotion = 0;
            active = false;
            activeEvent = false;
        }

        public override void SoftRelease(Mapper mapper, MapAction _, bool resetState = true)
        {
            Release(mapper, resetState);
        }

        public override StickMapAction DuplicateAction()
        {
            return new StickMouseArea(this);
        }

        public override void SoftCopyFromParent(StickMapAction parentAction)
        {
            if (parentAction is StickMouseArea tempAreaAction)
            {
                base.SoftCopyFromParent(parentAction);

                this.parentAction = parentAction;
                tempAreaAction.hasLayeredAction = true;
                mappingId = tempAreaAction.mappingId;
                this.stickDefinition = new StickDefinition(tempAreaAction.stickDefinition);
                tempAreaAction.NotifyPropertyChanged += (sender, e) => CascadePropertyChange(e.Mapper, e.PropertyName);

                foreach (string parentPropType in fullPropertySet.Except(changedProperties))
                {
                    ApplyParentProperty(tempAreaAction, parentPropType);
                }
            }
        }

        protected override void CascadePropertyChange(Mapper mapper, string propertyName)
        {
            if (changedProperties.Contains(propertyName) || !(parentAction is StickMouseArea tempAreaAction)) return;
            ApplyParentProperty(tempAreaAction, propertyName);
        }

        private void ApplyParentProperty(StickMouseArea tempAreaAction, string propertyType)
        {
            switch (propertyType)
            {
                case PropertyKeyStrings.NAME:
                    name = tempAreaAction.name;
                    break;
                case PropertyKeyStrings.RADIUS_PIXELS:
                    radiusPixels = tempAreaAction.radiusPixels;
                    break;
            }
        }
    }
}
