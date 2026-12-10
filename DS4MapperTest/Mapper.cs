using DS4MapperTest.ActionUtil;
using DS4MapperTest.ButtonActions;
using DS4MapperTest.DPadActions;
using DS4MapperTest.GyroActions;
using DS4MapperTest.MapperUtil;
using DS4MapperTest.StickActions;
using DS4MapperTest.TouchpadActions;
using DS4MapperTest.TriggerActions;
using NLog;
using Newtonsoft.Json;
using Sensorit.Base;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows; // Rect
using static DS4MapperTest.MapAction;

namespace DS4MapperTest
{
    public abstract class Mapper
    {
        internal readonly struct RouteMouseStateSnapshot
        {
            public RouteMouseStateSnapshot(double x, double y, bool sync, double xRemainder,
                double yRemainder, int wheelX, int wheelY, bool wheelSync)
            {
                X = x;
                Y = y;
                Sync = sync;
                XRemainder = xRemainder;
                YRemainder = yRemainder;
                WheelX = wheelX;
                WheelY = wheelY;
                WheelSync = wheelSync;
            }

            public double X { get; }
            public double Y { get; }
            public bool Sync { get; }
            public double XRemainder { get; }
            public double YRemainder { get; }
            public int WheelX { get; }
            public int WheelY { get; }
            public bool WheelSync { get; }
        }

        private sealed class RelativeRouteMouseState
        {
            public double X;
            public double Y;
            public bool Sync;
            public double XRemainder;
            public double YRemainder;
            public int WheelX;
            public int WheelY;
            public bool WheelSync;

            // Motion the poll drops when a Mouse Ring places the cursor (JoyShockMapper's lockMouse): the gyro
            // mouse, the Joystick Mouse and the flick stick.
            public double LockableX;
            public double LockableY;
        }

        private static readonly Logger logger = LogManager.GetCurrentClassLogger();
        protected const int X360_STICK_MAX = 32767;
        protected const int X360_STICK_MIN = -32768;
        protected const int OUTPUT_X360_RESOLUTION = X360_STICK_MAX - X360_STICK_MIN;

        protected const int DS4_STICK_MAX = 255;
        protected const int DS4_STICK_MIN = 0;
        protected const int DS4_STICK_MID = 128;
        protected const int OUTPUT_DS4_RESOLUTION = DS4_STICK_MAX - DS4_STICK_MIN;

        // Touchpad resolution reported by the emulated virtual DS4/DualSense
        // (VIIPER output), not tied to any physical reader.
        protected const int DS4_TOUCHPAD_MAX_X = 1920;
        protected const int DS4_TOUCHPAD_MAX_Y = 942;
        protected const int DUALSENSE_TOUCHPAD_MAX_X = 1920;
        protected const int DUALSENSE_TOUCHPAD_MAX_Y = 1079;

        protected double absMouseX = 0.0;
        protected double absMouseY = 0.0;
        protected bool absMouseSync;

        public double AbsMouseX
        {
            get => absMouseX; set => absMouseX = value;
        }

        public double AbsMouseY
        {
            get => absMouseY; set => absMouseY = value;
        }

        public bool AbsMouseSync
        {
            get => absMouseSync;
            set => absMouseSync = value;
        }


        /// <summary>
        /// Used to tell the Mapper that a MapAction fired a mouse event. Mainly so
        /// Mapper skips resetting mouse remainders
        /// </summary>
        protected bool mouseEventFired;
        public bool MouseEventFired { get => mouseEventFired; set => mouseEventFired = value; }

        protected double mouseX = 0.0;
        protected double mouseY = 0.0;
        protected bool mouseSync;
        public bool MouseSync { get => mouseSync; set => mouseSync = value; }

        public double MouseX { get => mouseX; set => mouseX = value; }
        public double MouseY { get => mouseY; set => mouseY = value; }
        protected double mouseXRemainder = 0.0;
        protected double mouseYRemainder = 0.0;
        public double MouseXRemainder { get => mouseXRemainder; set => mouseXRemainder = value; }
        public double MouseYRemainder { get => mouseYRemainder; set => mouseYRemainder = value; }

        protected int mouseWheelX;
        protected int mouseWheelY;
        protected bool mouseWheelSync;
        public int MouseWheelX
        {
            get => mouseWheelX; set => mouseWheelX = value;
        }

        public int MouseWheelY
        {
            get => mouseWheelY; set => mouseWheelY = value;
        }

        public bool MouseWheelSync
        {
            get => mouseWheelSync; set => mouseWheelSync = value;
        }

        private readonly Dictionary<MouseOutputRoute, RelativeRouteMouseState> routeMouseStates =
            new Dictionary<MouseOutputRoute, RelativeRouteMouseState>();

        protected MouseOutputDispatcher mouseOutputDispatcher;
        protected MouseOutputProducerId mouseOutputProducerId;

        // Used to ensure output gamepad events are sent only as
        // needed when dealing with multiple input controllers (JoyCon)
        protected bool gamepadSync = true;

        // The last poll sent the virtual pad a report (a centring, a lifted touch or zero motion included).
        internal bool LastPollSentGamepadReport { get; private set; }

        protected double currentRate = 1.0; // Expressed in Hz
        protected double currentLatency = 1.0; // Expressed in sec

        public double CurrentRate { get => currentRate; set => currentRate = value; }
        public double CurrentLatency { get => currentLatency; }

        protected const int EMPTY_QUEUED_ACTION_SET = -1;
        protected int queuedActionSet = EMPTY_QUEUED_ACTION_SET;
        public int QueuedActionSet { get => queuedActionSet; set => queuedActionSet = value; }

        protected const int EMPTY_QUEUED_ACTION_LAYER = -1;
        protected int queuedActionLayer = EMPTY_QUEUED_ACTION_LAYER;
        protected bool applyQueuedActionLayer;
        protected bool switchQueuedActionLayer;
        public int QueuedActionLayer { get => queuedActionLayer; set => queuedActionLayer = value; }

        protected List<InputBindingMeta> bindingList = new List<InputBindingMeta>();
        public List<InputBindingMeta> BindingList
        {
            get => bindingList;
        }

        private struct PendingFlick
        {
            public double totalCounts;
            public double duration;
            public double elapsed;
            public double lastProgress;
            // Sub-integer counts carried between ticks, managed entirely within the flick
            // so accuracy never depends on mouseXRemainder (which is shared and can be reset)
            public double subCountCarry;
        }
        private readonly List<PendingFlick> pendingFlicks = new List<PendingFlick>();

        protected Dictionary<string, InputBindingMeta> bindingDict = new Dictionary<string, InputBindingMeta>();
        public Dictionary<string, InputBindingMeta> BindingDict
        {
            get => bindingDict;
        }

        protected Dictionary<string, StickDefinition> knownStickDefinitions =
            new Dictionary<string, StickDefinition>();
        protected Dictionary<string, TriggerDefinition> knownTriggerDefinitions =
            new Dictionary<string, TriggerDefinition>();
        protected Dictionary<string, TouchpadDefinition> knownTouchpadDefinitions =
            new Dictionary<string, TouchpadDefinition>();
        protected Dictionary<string, GyroSensDefinition> knownGyroSensDefinitions =
            new Dictionary<string, GyroSensDefinition>();

        protected Profile actionProfile = new Profile();
        public Profile ActionProfile => actionProfile;
        protected IntermediateState intermediateState = new IntermediateState();
        public ref IntermediateState IntermediateStateRef => ref intermediateState;

        protected List<OutputActionData> pendingReleaseActions =
            new List<OutputActionData>();
        public List<OutputActionData> PendingReleaseActions { get => pendingReleaseActions; set => pendingReleaseActions = value; }
        protected List<ActionFunc> pendingReleaseFuns = new List<ActionFunc>();
        public List<ActionFunc> PendingReleaseFuns { get => pendingReleaseFuns; }


        protected string profileFile = string.Empty;
        public string ProfileFile
        {
            get => profileFile;
            set
            {
                profileFile = value;
            }
        }

        protected bool processCycle = false;
        protected List<CycleButton> processCycleList = new List<CycleButton>();
        protected List<int> removePendingCandidates = new List<int>();

        protected AppGlobalData appGlobal;
        public AppGlobalData AppGlobal
        {
            get => appGlobal;
        }

        public virtual InputDeviceType DeviceType => InputDeviceType.None;

        // Which device family's sensor convention this mapper's GyroEventFrame
        // is expressed in. For a mapper reading its own hardware that is simply
        // the hardware it reads, but a universal mapper fed by SDL gets one
        // normalised frame whatever the controller is, so the two can differ.
        public virtual InputDeviceType GyroSensorConventionDeviceType => DeviceType;
        public virtual double GetNormalisedTriggerPosition(
            TriggerSensitivityModifierTrigger trigger) => 0.0;
        public abstract DeviceReaderBase BaseReader
        {
            get;
        }
        protected InputDeviceBase baseDevice;
        public InputDeviceBase BaseDevice => baseDevice;

        protected bool quit = false;
        public bool Quit { get => quit; set => quit = value; }

        public event EventHandler<string> ProfileChanged;
        public event EventHandler PostProfileChange;

        protected DeviceActionDefaultsCreator deviceActionDefaults =
            new DummyActionDefaultsCreator();
        public DeviceActionDefaultsCreator DeviceActionDefaults => deviceActionDefaults;

        // Fallback defaults (old Steam Controller button set) for a Mapper
        // with no live device to query. UniversalMapper, the only Mapper in
        // active use, replaces this list in its constructor with one built
        // from the connected controller's actual capabilities.
        protected List<ActionTriggerItem> actionTriggerItems = new List<ActionTriggerItem>()
        {
            new ActionTriggerItem("Always On", JoypadActionCodes.AlwaysOn),
            new ActionTriggerItem("A", JoypadActionCodes.BtnSouth),
            new ActionTriggerItem("B", JoypadActionCodes.BtnEast),
            new ActionTriggerItem("X", JoypadActionCodes.BtnWest),
            new ActionTriggerItem("Y", JoypadActionCodes.BtnNorth),
            new ActionTriggerItem("Left Bumper", JoypadActionCodes.BtnLShoulder),
            new ActionTriggerItem("Right Bumper", JoypadActionCodes.BtnRShoulder),
            new ActionTriggerItem("Left Trigger", JoypadActionCodes.AxisLTrigger),
            new ActionTriggerItem("Right Trigger", JoypadActionCodes.AxisRTrigger),
            new ActionTriggerItem("Left Grip", JoypadActionCodes.BtnLGrip),
            new ActionTriggerItem("Right Grip", JoypadActionCodes.BtnRGrip),
            new ActionTriggerItem("Stick Click", JoypadActionCodes.BtnThumbL),
            new ActionTriggerItem("Left Touchpad Touch", JoypadActionCodes.LPadTouch),
            new ActionTriggerItem("Right Touchpad Touch", JoypadActionCodes.RPadTouch),
            new ActionTriggerItem("Left Touchpad Click", JoypadActionCodes.LPadClick),
            new ActionTriggerItem("Right Touchpad Click", JoypadActionCodes.RPadClick),
            new ActionTriggerItem("Back", JoypadActionCodes.BtnSelect),
            new ActionTriggerItem("Start", JoypadActionCodes.BtnStart),
            new ActionTriggerItem("Steam", JoypadActionCodes.BtnMode),
        };
        public List<ActionTriggerItem> ActionTriggerItems => actionTriggerItems;

        protected VirtualKBMBase eventInputHandler;
        protected VirtualKBMMapping eventInputMapping;
        public VirtualKBMMapping EventInputMapping => eventInputMapping;

        protected nuint viiperServerHandle;
        public nuint VIIPERServerHanle
        {
            get => viiperServerHandle;
            set
            {
                viiperServerHandle = value;
            }
        }

        protected nuint deviceHandle;
        public nuint VIIPERDeviceHanle
        {
            get => deviceHandle;
            set => deviceHandle = value;
        }

        protected uint viiperBusId;
        public uint VIIPerBusId
        {
            get => viiperBusId;
            set => viiperBusId = value;
        }

        protected OutputContType outputControlType = OutputContType.None;

        protected Xbox360RumbleCallbackDelegate viiper360Feedback;
        protected DSOutputCallbackDelegate viiperDSFeedback;
        protected DS4OutputCallbackDelegate viiperDS4Feedback;
        protected NS2ProOutputCallbackDelegate viiperNS2ProFeedback;
        protected bool loggedFirstVirtualState;
        private bool loggedMissingViiperServer;
        private readonly object viiperDeviceLock = new object();

        protected static bool IsPlausibleViiperDeviceHandle(nuint handle)
        {
            return handle != 0 && handle != nuint.MaxValue;
        }

        // The VIIPER server is optional; it fails to start when its port is
        // already taken by another instance. libVIIPER resolves the server
        // through a cgo handle table, and Go panics the whole process when it
        // is handed an id that was never registered, which no managed handler
        // can catch or log. Refuse to enter the native library without a real
        // handle. MouseOutputViiperDevice.TryCreate guards its own calls the
        // same way.
        protected static bool IsPlausibleViiperServerHandle(nuint handle)
        {
            return handle != 0 && handle != nuint.MaxValue;
        }

        public static OutputContType ResolveOutputControllerType(OutputContType type)
        {
            return type == OutputContType.DualSense
                ? OutputContType.DualSenseEdge
                : type;
        }

        protected bool EnsureViiperOutputLocked()
        {
            OutputContType desiredType =
                ResolveOutputControllerType(actionProfile.OutputGamepadSettings.OutputGamepad);
            bool desiredEnabled = actionProfile.OutputGamepadSettings.Enabled &&
                desiredType != OutputContType.None;
            VirtualOutputProblem = null;

            if (outputControlType != OutputContType.None)
            {
                bool handleValid = IsPlausibleViiperDeviceHandle(deviceHandle);
                if (!desiredEnabled || desiredType != outputControlType || !handleValid)
                {
                    RemoveViiperDeviceLocked();
                    Thread.Sleep(100);
                }
            }

            if (desiredEnabled && outputControlType == OutputContType.None)
            {
                if (!IsPlausibleViiperServerHandle(viiperServerHandle))
                {
                    VirtualOutputProblem = "no VIIPER server is running in this session, so no virtual controller can be created";
                    if (!loggedMissingViiperServer)
                    {
                        loggedMissingViiperServer = true;
                        logger.Warn("Skipping virtual gamepad output. " +
                            "No VIIPER server is available for this session.");
                    }

                    deviceHandle = 0;
                    viiperBusId = 0;
                    outputControlType = OutputContType.None;
                    return false;
                }

                if (!LibVIIPER.CreateUSBBus(viiperServerHandle, ref viiperBusId))
                {
                    VirtualOutputProblem = "VIIPER could not create a USB bus for the virtual controller";
                    deviceHandle = 0;
                    viiperBusId = 0;
                    outputControlType = OutputContType.None;
                    return false;
                }

                Thread.Sleep(200);

                if (desiredType == OutputContType.Xbox360)
                {
                    if (!LibVIIPER.CreateXbox360Device(viiperServerHandle, out deviceHandle, viiperBusId, true, 0, 0, 0) ||
                        !IsPlausibleViiperDeviceHandle(deviceHandle))
                    {
                        VirtualOutputProblem = "VIIPER could not create the virtual Xbox 360 controller";
                        deviceHandle = 0;
                        viiperBusId = 0;
                        outputControlType = OutputContType.None;
                        return false;
                    }

                    outputControlType = OutputContType.Xbox360;
                    Universal.VirtualOutputPadRegistry.AddXbox360Pad();
                    logger.Info($"Created VIIPER Xbox 360 device. Handle={deviceHandle} Bus={viiperBusId}");
                }
                else if (desiredType == OutputContType.DualShock4)
                {
                    if (!LibVIIPER.CreateDS4Device(viiperServerHandle, out deviceHandle, viiperBusId, true, 0, 0, IntPtr.Zero) ||
                        !IsPlausibleViiperDeviceHandle(deviceHandle))
                    {
                        VirtualOutputProblem = "VIIPER could not create the virtual DualShock 4";
                        deviceHandle = 0;
                        viiperBusId = 0;
                        outputControlType = OutputContType.None;
                        return false;
                    }

                    outputControlType = OutputContType.DualShock4;
                    logger.Info($"Created VIIPER DS4 device. Handle={deviceHandle} Bus={viiperBusId}");
                }
                else if (desiredType == OutputContType.DualSenseEdge)
                {
                    if (!LibVIIPER.CreateDualSenseEdgeDevice(viiperServerHandle, out deviceHandle, viiperBusId, true, 0, 0, IntPtr.Zero) ||
                        !IsPlausibleViiperDeviceHandle(deviceHandle))
                    {
                        VirtualOutputProblem = "VIIPER could not create the virtual DualSense Edge";
                        Trace.WriteLine($"Fatal Error: Failed to create DualSense Edge virtual device. Handle={deviceHandle}");
                        logger.Error($"Failed to create VIIPER DualSense Edge device. Handle={deviceHandle} Bus={viiperBusId}");
                        deviceHandle = 0;
                        viiperBusId = 0;
                        outputControlType = OutputContType.None;
                        return false;
                    }

                    outputControlType = OutputContType.DualSenseEdge;
                    logger.Info($"Created VIIPER DualSense Edge device. Handle={deviceHandle} Bus={viiperBusId}");
                }
                else if (desiredType == OutputContType.SwitchPro2)
                {
                    if (!LibVIIPER.CreateNS2ProDevice(viiperServerHandle, out deviceHandle, viiperBusId, true, 0, 0, IntPtr.Zero) ||
                        !IsPlausibleViiperDeviceHandle(deviceHandle))
                    {
                        VirtualOutputProblem = "VIIPER could not create the virtual Switch Pro Controller 2";
                        logger.Error($"Failed to create VIIPER Switch 2 Pro device. Handle={deviceHandle} Bus={viiperBusId}");
                        deviceHandle = 0;
                        viiperBusId = 0;
                        outputControlType = OutputContType.None;
                        return false;
                    }

                    outputControlType = OutputContType.SwitchPro2;
                    logger.Info($"Created VIIPER Switch 2 Pro device. Handle={deviceHandle} Bus={viiperBusId}");
                }
            }

            return true;
        }

        // Why the virtual controller the profile asks for is not running (null when it is, or none is asked for).
        public string VirtualOutputProblem { get; protected set; }

        protected void RefreshViiperOutput()
        {
            lock (viiperDeviceLock)
            {
                if (!EnsureViiperOutputLocked())
                {
                    // No virtual controller, so no game can rumble through it.
                    SetRumble(0.0, 0.0);
                    return;
                }
            }

            if (actionProfile.OutputGamepadSettings.ForceFeedbackEnabled &&
                (outputControlType == OutputContType.Xbox360 ||
                outputControlType == OutputContType.DualShock4 ||
                outputControlType == OutputContType.DualSense ||
                outputControlType == OutputContType.DualSenseEdge ||
                outputControlType == OutputContType.SwitchPro2))
            {
                Thread.Sleep(100);
                EstablishForceFeedback();
                HookFeedback();
            }
            else
            {
                // Off, or no virtual controller: no callback stays hooked and nothing keeps rumbling.
                RemoveFeedback();
            }
        }

        public void ApplyOutputSettings()
        {
            loggedFirstVirtualState = false;
            RefreshViiperOutput();
            PostProfileChange?.Invoke(this, EventArgs.Empty);
        }

        protected void RemoveViiperDeviceLocked()
        {
            // The game that rumbled through this device is gone with it.
            SetRumble(0.0, 0.0);
            if (outputControlType == OutputContType.Xbox360)
            {
                LibVIIPER.RemoveXbox360Device(deviceHandle);
                Universal.VirtualOutputPadRegistry.RemoveXbox360Pad();
            }
            else if (outputControlType == OutputContType.DualShock4)
            {
                LibVIIPER.RemoveDS4Device(deviceHandle);
            }
            else if (outputControlType == OutputContType.DualSense ||
                outputControlType == OutputContType.DualSenseEdge)
            {
                LibVIIPER.RemoveDualSenseDevice(deviceHandle);
            }
            else if (outputControlType == OutputContType.SwitchPro2)
            {
                LibVIIPER.RemoveNS2ProDevice(deviceHandle);
            }

            deviceHandle = 0;
            viiperBusId = 0;
            outputControlType = OutputContType.None;
        }

        // TODO: Move elsewhere
        public enum OutputContType : ushort
        {
            None,
            Xbox360,
            DualShock4,
            DualSense,
            DualSenseEdge,
            SwitchPro2,
        }

        // Keep reference to current editing action set from GUI
        // Allows different profile usage from mapper
        private ActionSet editActionSet;
        public ActionSet EditActionSet
        {
            get => editActionSet; set => editActionSet = value;
        }

        // Keep reference to current editing action layer from GUI
        // Allows different profile usage from mapper
        private ActionLayer editLayer;
        public ActionLayer EditLayer
        {
            get => editLayer; set => editLayer = value;
        }

        private int suppressProfileDirtyTracking;
        public event EventHandler ProfileEditCommitted;

        public IDisposable SuppressProfileDirtyTracking()
        {
            suppressProfileDirtyTracking++;
            return new ProfileDirtyTrackingScope(this);
        }

        private sealed class ProfileDirtyTrackingScope : IDisposable
        {
            private Mapper mapper;

            public ProfileDirtyTrackingScope(Mapper mapper)
            {
                this.mapper = mapper;
            }

            public void Dispose()
            {
                if (mapper == null) return;
                mapper.suppressProfileDirtyTracking =
                    Math.Max(0, mapper.suppressProfileDirtyTracking - 1);
                mapper = null;
            }
        }

        // VK, Count
        protected static Dictionary<uint, int> keyReferenceCountDict = new Dictionary<uint, int>();
        // VK, once per output pressed or released during the report. Lists, not sets: two
        // outputs of one key released in the same report must both drop their reference,
        // or the key stays down ("W = R\ R_" held: R from the press and again from the hold).
        protected static List<uint> activeKeys = new List<uint>();
        // VK
        protected static List<uint> releasedKeys = new List<uint>();

        // Mouse buttons need the same ownership model as keyboard keys. Without
        // reference counts, two bindings sharing LeftButton can desync the OS state.
        protected static Dictionary<int, int> mouseButtonReferenceCountDict = new Dictionary<int, int>();
        protected static HashSet<int> currentMouseButtons = new HashSet<int>();
        protected readonly List<int> activeMouseButtons = new List<int>();
        protected readonly List<int> releasedMouseButtons = new List<int>();

        // Holders per mouse button of this mapper on the routed dispatcher path, which keeps
        // one on/off state per producer.
        private readonly Dictionary<int, int> dispatcherMouseButtonHolds = new Dictionary<int, int>();

        // The net change of each code over one report: presses minus releases. A press and
        // a release of the same code in one report cancel out, as they always did.
        private static List<(T Code, int Net)> NetChanges<T>(List<T> pressed, List<T> released)
        {
            List<(T Code, int Net)> changes = new List<(T, int)>();
            foreach (T code in released.Concat(pressed).Distinct())
            {
                int net = pressed.Count(item => EqualityComparer<T>.Default.Equals(item, code)) -
                    released.Count(item => EqualityComparer<T>.Default.Equals(item, code));
                if (net != 0) changes.Add((code, net));
            }

            // Releases first, then presses, as before.
            return changes.OrderBy(change => change.Net > 0 ? 1 : 0).ToList();
        }

        // mouseButtonReferenceCountDict is shared across every Mapper instance
        // (one per controller) *and*, since physical-mouse forwarding routes
        // through AcquireSharedMouseButton/ReleaseSharedMouseButton below, the
        // physical-mouse capture thread too. Guards read-modify-write access
        // to it so a controller thread and the capture thread can't race.
        private static readonly object mouseButtonRefLock = new object();

        protected bool hasInputEvts;
        protected ReaderWriterLockSlim eventQueueLocker = new ReaderWriterLockSlim();
        protected Queue<Action> eventQueue = new Queue<Action>();

        protected ReaderWriterLockSlim mapperActiveEditLock = new ReaderWriterLockSlim();
        protected bool mapperActionActive;
        protected bool pauseMapper;
        protected bool skipMapping;

        private void ReadFromProfile()
        {
            editActionSet = null;
            editLayer = null;

            actionProfile = new Profile();
            Profile tempProfile = actionProfile;

            tempProfile.ActionSets.Clear();
            List<ProfileActionsMapping> tempMappings = null;

            using (StreamReader sreader = new StreamReader(profileFile))
            {
                ProfileSerializer profileSerializer = new ProfileSerializer(tempProfile);

                string json = sreader.ReadToEnd();

                try
                {
                    JsonConvert.PopulateObject(json, profileSerializer);
                }
                catch (JsonSerializationException)
                {
                    UseBlankProfile();
                    return;
                }

                profileSerializer.PopulateProfile();
                tempProfile.ResetAliases();
                tempMappings = profileSerializer.ActionMappings;
            }

            // Populate ActionLayer dicts with default no action elements
            foreach (ActionSet set in tempProfile.ActionSets)
            {
                int layerIndex = 0;
                foreach (ActionLayer layer in set.ActionLayers)
                {
                    if (layerIndex == 0)
                    {
                        foreach (KeyValuePair<string, InputBindingMeta> tempMeta in bindingDict)
                        {
                            switch (tempMeta.Value.controlType)
                            {
                                case InputBindingMeta.InputControlType.Button:
                                    ButtonNoAction btnNoAction = new ButtonNoAction();
                                    btnNoAction.MappingId = tempMeta.Key;
                                    layer.buttonActionDict.Add(tempMeta.Key, btnNoAction);
                                    break;
                                case InputBindingMeta.InputControlType.DPad:
                                    DPadNoAction dpadNoAction = new DPadNoAction();
                                    dpadNoAction.MappingId = tempMeta.Key;
                                    layer.dpadActionDict.Add(tempMeta.Key, dpadNoAction);
                                    break;
                                case InputBindingMeta.InputControlType.Stick:
                                    {
                                        StickNoAction stickNoAct = new StickNoAction();
                                        stickNoAct.MappingId = tempMeta.Key;
                                        if (knownStickDefinitions.TryGetValue(tempMeta.Key,
                                            out StickDefinition tempDef))
                                        {
                                            stickNoAct.StickDefinition = tempDef;
                                        }
                                        layer.stickActionDict.Add(tempMeta.Key, stickNoAct);
                                    }

                                    break;
                                case InputBindingMeta.InputControlType.Trigger:
                                    {
                                        TriggerNoAction trigNoAct = new TriggerNoAction();
                                        trigNoAct.MappingId = tempMeta.Key;
                                        if (knownTriggerDefinitions.TryGetValue(tempMeta.Key,
                                            out TriggerDefinition tempDef))
                                        {
                                            trigNoAct.TriggerDef = tempDef;
                                        }
                                        layer.triggerActionDict.Add(tempMeta.Key, trigNoAct);
                                    }

                                    break;
                                case InputBindingMeta.InputControlType.Touchpad:
                                    {
                                        TouchpadPassthruAction touchNoAct = new TouchpadPassthruAction();
                                        touchNoAct.MappingId = tempMeta.Key;
                                        if (knownTouchpadDefinitions.TryGetValue(tempMeta.Key,
                                            out TouchpadDefinition tempDef))
                                        {
                                            touchNoAct.TouchDefinition = tempDef;
                                        }
                                        layer.touchpadActionDict.Add(tempMeta.Key, touchNoAct);
                                    }

                                    break;
                                case InputBindingMeta.InputControlType.TouchpadRegion:
                                    {
                                        TouchpadPassthruAction touchNoAct = new TouchpadPassthruAction();
                                        touchNoAct.MappingId = tempMeta.Key;
                                        if (knownTouchpadDefinitions.TryGetValue(tempMeta.Key,
                                            out TouchpadDefinition tempDef))
                                        {
                                            touchNoAct.TouchDefinition = tempDef;
                                        }
                                        layer.touchpadActionDict.Add(tempMeta.Key, touchNoAct);
                                    }

                                    break;
                                case InputBindingMeta.InputControlType.Gyro:
                                    {
                                        GyroPassthruAction gyroNoMapAct = new GyroPassthruAction();
                                        gyroNoMapAct.MappingId = tempMeta.Key;
                                        if (knownGyroSensDefinitions.TryGetValue(tempMeta.Key,
                                            out GyroSensDefinition tempDef))
                                        {
                                            gyroNoMapAct.GyroSensDefinition = tempDef;
                                        }
                                        
                                        layer.gyroActionDict.Add(tempMeta.Key, gyroNoMapAct);
                                    }

                                    break;
                                default:
                                    break;
                            }
                        }

                        ButtonNoAction btnNoActionSet = new ButtonNoAction();
                        btnNoActionSet.MappingId = $"{ActionSet.ACTION_SET_ACTION_PREFIX}{set.Index}";
                        layer.actionSetActionDict.Add(btnNoActionSet.MappingId, btnNoActionSet);
                    }

                    layerIndex++;
                }
            }

            if (tempMappings != null)
            {
                foreach (ProfileActionsMapping mapping in tempMappings)
                {
                    ActionSet tempSet = null;
                    ActionLayer tempLayer = null;
                    if (mapping.ActionSet >= 0 && mapping.ActionSet < tempProfile.ActionSets.Count)
                    {
                        tempSet = tempProfile.ActionSets[mapping.ActionSet];
                        if (mapping.ActionLayer >= 0 && mapping.ActionLayer < tempSet.ActionLayers.Count)
                        {
                            tempLayer = tempSet.ActionLayers[mapping.ActionLayer];
                        }
                    }

                    if (tempLayer != null)
                    {
                        ActionLayer parentLayer = tempLayer != tempSet.DefaultActionLayer ? tempSet.DefaultActionLayer : null;
                        foreach (LayerMapping layerMapping in mapping.LayerMappings)
                        {
                            MapAction tempAction = layerMapping.ActionIndex >= 0 ?
                                tempLayer.LayerActions.Find((act) => act.Id == layerMapping.ActionIndex) : null;
                            if (tempAction != null)// layerMapping.ActionIndex < tempLayer.LayerActions.Count)
                            {
                                if (bindingDict.TryGetValue(layerMapping.InputBinding, out InputBindingMeta tempBind))
                                {
                                    switch (tempBind.controlType)
                                    {
                                        case InputBindingMeta.InputControlType.Button:
                                            if (tempAction is ButtonMapAction)
                                            {
                                                // Unlike every other control type below, button
                                                // actions deliberately do not soft-copy from the
                                                // parent layer.
                                                tempAction.MappingId = tempBind.id;
                                                tempLayer.buttonActionDict[tempBind.id] = tempAction as ButtonMapAction;
                                            }

                                            break;
                                        case InputBindingMeta.InputControlType.DPad:
                                            if (tempAction is DPadMapAction)
                                            {
                                                tempAction.MappingId = tempBind.id;
                                                tempLayer.dpadActionDict[tempBind.id] = tempAction as DPadMapAction;
                                                if (parentLayer != null && parentLayer.dpadActionDict.TryGetValue(tempBind.id, out DPadMapAction tempParentDpadAction) &&
                                                    MapAction.IsSameType(tempAction, tempParentDpadAction))
                                                {
                                                    (tempAction as DPadMapAction).SoftCopyFromParent(tempParentDpadAction);
                                                }
                                            }

                                            break;
                                        case InputBindingMeta.InputControlType.Stick:
                                            if (tempAction is StickMapAction)
                                            {
                                                StickMapAction tempStickAction = tempAction as StickMapAction;
                                                if (knownStickDefinitions.TryGetValue(tempBind.id,
                                                    out StickDefinition tempDef))
                                                {
                                                    tempStickAction.StickDefinition = tempDef;
                                                }

                                                tempAction.MappingId = tempBind.id;
                                                tempLayer.stickActionDict[tempBind.id] = tempStickAction;

                                                if (parentLayer != null && parentLayer.stickActionDict.TryGetValue(tempBind.id, out StickMapAction tempParentStickAction) &&
                                                    MapAction.IsSameType(tempAction, tempParentStickAction))
                                                {
                                                    (tempAction as StickMapAction).SoftCopyFromParent(tempParentStickAction);
                                                }
                                            }

                                            break;
                                        case InputBindingMeta.InputControlType.Trigger:
                                            if (tempAction is TriggerMapAction)
                                            {
                                                TriggerMapAction triggerAct = tempAction as TriggerMapAction;
                                                if (knownTriggerDefinitions.TryGetValue(tempBind.id, out TriggerDefinition tempDef))
                                                {
                                                    triggerAct.TriggerDef = tempDef;
                                                }

                                                tempAction.MappingId = tempBind.id;
                                                tempLayer.triggerActionDict[tempBind.id] = tempAction as TriggerMapAction;
                                                if (parentLayer != null && parentLayer.triggerActionDict.TryGetValue(tempBind.id, out TriggerMapAction tempParentTrigAction) &&
                                                    MapAction.IsSameType(tempAction, tempParentTrigAction))
                                                {
                                                    (tempAction as TriggerMapAction).SoftCopyFromParent(tempParentTrigAction);
                                                }
                                            }

                                            break;
                                        case InputBindingMeta.InputControlType.Touchpad:
                                            if (tempAction is TouchpadMapAction)
                                            {
                                                TouchpadMapAction touchAct = tempAction as TouchpadMapAction;
                                                if (knownTouchpadDefinitions.TryGetValue(tempBind.id, out TouchpadDefinition tempDef))
                                                {
                                                    touchAct.TouchDefinition = tempDef;
                                                }

                                                tempAction.MappingId = tempBind.id;
                                                tempLayer.touchpadActionDict[tempBind.id] = tempAction as TouchpadMapAction;
                                                if (parentLayer != null && parentLayer.touchpadActionDict.TryGetValue(tempBind.id, out TouchpadMapAction tempParentTouchAction) &&
                                                    MapAction.IsSameType(tempAction, tempParentTouchAction))
                                                {
                                                    (tempAction as TouchpadMapAction).SoftCopyFromParent(tempParentTouchAction);
                                                }

                                                touchAct.PrepareActions();
                                            }

                                            break;
                                        case InputBindingMeta.InputControlType.TouchpadRegion:
                                            if (tempAction is TouchpadMapAction)
                                            {
                                                TouchpadMapAction touchAct = tempAction as TouchpadMapAction;
                                                if (knownTouchpadDefinitions.TryGetValue(tempBind.id, out TouchpadDefinition tempDef))
                                                {
                                                    touchAct.TouchDefinition = tempDef;
                                                }

                                                tempAction.MappingId = tempBind.id;
                                                tempLayer.touchpadActionDict[tempBind.id] = tempAction as TouchpadMapAction;
                                                if (parentLayer != null && parentLayer.touchpadActionDict.TryGetValue(tempBind.id, out TouchpadMapAction tempParentTouchAction) &&
                                                    MapAction.IsSameType(tempAction, tempParentTouchAction))
                                                {
                                                    (tempAction as TouchpadMapAction).SoftCopyFromParent(tempParentTouchAction);
                                                }

                                                touchAct.PrepareActions();
                                            }

                                            break;
                                        case InputBindingMeta.InputControlType.Gyro:
                                            if (tempAction is GyroMapAction)
                                            {
                                                GyroMapAction gyroAction = tempAction as GyroMapAction;
                                                if (knownGyroSensDefinitions.TryGetValue(tempBind.id, out GyroSensDefinition tempDef))
                                                {
                                                    gyroAction.GyroSensDefinition = tempDef;
                                                }

                                                tempAction.MappingId = tempBind.id;
                                                tempLayer.gyroActionDict[tempBind.id] = tempAction as GyroMapAction;
                                                if (parentLayer != null && parentLayer.gyroActionDict.TryGetValue(tempBind.id, out GyroMapAction tempParentGyroAction) &&
                                                    MapAction.IsSameType(tempAction, tempParentGyroAction))
                                                {
                                                    (tempAction as GyroMapAction).SoftCopyFromParent(tempParentGyroAction);
                                                }
                                            }

                                            break;
                                        default:
                                            break;
                                    }
                                }
                                else if (layerMapping.InputBinding == $"{ActionSet.ACTION_SET_ACTION_PREFIX}{mapping.ActionSet}" && tempAction is ButtonMapAction)
                                {
                                    // Action set actions are button actions, and like the
                                    // button bindings above they deliberately do not
                                    // soft-copy from the parent layer.
                                    tempAction.MappingId = $"{ActionSet.ACTION_SET_ACTION_PREFIX}{mapping.ActionSet}";
                                    tempLayer.actionSetActionDict[tempAction.MappingId] = tempAction as ButtonMapAction;
                                }
                            }
                        }

                    }
                }
            }

            MigrateLegacyTouchpadClickBindings(tempProfile);

            // Compile convenience List for MapActions instances in layers
            foreach (ActionSet set in tempProfile.ActionSets)
            {
                foreach (ActionLayer layer in set.ActionLayers)
                {
                    layer.SyncActions();
                }
            }

            // Prepare initial composite ActionLayer instance using
            // base ActionLayer references
            foreach (ActionSet set in tempProfile.ActionSets)
            {
                set.ClearCompositeLayerActions();
                set.PrepareCompositeLayer();
            }
        }

        // Steam Controller 2 previously drove LeftPadClick/RightPadClick purely off the
        // digital click bit through a plain ButtonAction ("Regular Press"). Profiles saved
        // before pressure support was added still have that shape on disk. Upgrade them here,
        // once per load, into a TouchpadPressureDualStageAction: the old binding's entire
        // output (including any Hold/Double/etc. the user already configured) moves onto
        // Full Press unchanged, Soft Press starts unbound, and defaults are
        // Threshold/4096/17096/100ms.
        // Other device types never carry a TouchpadPressureDualStageAction, so this is a no-op
        // for them even if a binding named LeftPadClick/RightPadClick happens to exist.
        protected void MigrateLegacyTouchpadClickBindings(Profile tempProfile)
        {
            if (DeviceType != InputDeviceType.SteamControllerTriton) return;

            string[] pressureBindingIds = { "LeftPadClick", "RightPadClick" };

            foreach (ActionSet set in tempProfile.ActionSets)
            {
                foreach (ActionLayer layer in set.ActionLayers)
                {
                    foreach (string bindingId in pressureBindingIds)
                    {
                        if (!layer.buttonActionDict.TryGetValue(bindingId, out ButtonMapAction existing) ||
                            existing is not ButtonAction legacyAction)
                        {
                            continue;
                        }

                        TouchpadPressureDualStageAction migrated = new TouchpadPressureDualStageAction
                        {
                            Id = legacyAction.Id,
                            MappingId = bindingId,
                            Name = legacyAction.Name,
                            ActivationStyle = TriggerDualStageAction.DualStageMode.NoSkip,
                            SoftPressThreshold = TouchpadPressureDualStageAction.DEFAULT_SOFT_THRESHOLD,
                            FullPressThreshold = TouchpadPressureDualStageAction.DEFAULT_FULL_THRESHOLD,
                        };

                        migrated.FullPressActButton.ActionFuncs.Clear();
                        migrated.FullPressActButton.ActionFuncs.AddRange(legacyAction.ActionFuncs);
                        migrated.FullPressActButton.Name = legacyAction.Name;

                        layer.buttonActionDict[bindingId] = migrated;

                        int layerActionIndex = layer.LayerActions.IndexOf(legacyAction);
                        if (layerActionIndex >= 0)
                        {
                            layer.LayerActions[layerActionIndex] = migrated;
                        }
                    }
                }
            }
        }

        public void UseBlankProfile()
        {
            actionProfile = new Profile();
            actionProfile.Name = "Blank";
            Profile tempProfile = actionProfile;
            profileFile = string.Empty;

            PrepareProfileActions(null);
        }

        protected void LoadProfileFromJson(string json, string loadedProfileFile = "")
        {
            editActionSet = null;
            editLayer = null;

            actionProfile = new Profile();
            Profile tempProfile = actionProfile;
            tempProfile.ActionSets.Clear();

            ProfileSerializer profileSerializer = new ProfileSerializer(tempProfile);
            JsonConvert.PopulateObject(json, profileSerializer);
            profileSerializer.PopulateProfile();
            tempProfile.ResetAliases();
            profileFile = loadedProfileFile ?? string.Empty;

            PrepareProfileActions(profileSerializer.ActionMappings);
        }

        protected void PrepareProfileActions(List<ProfileActionsMapping> tempMappings)
        {
            Profile tempProfile = actionProfile;

            // Populate ActionLayer dicts with default no action elements
            foreach (ActionSet set in tempProfile.ActionSets)
            {
                int layerIndex = 0;
                foreach (ActionLayer layer in set.ActionLayers)
                {
                    if (layerIndex == 0)
                    {
                        foreach (KeyValuePair<string, InputBindingMeta> tempMeta in bindingDict)
                        {
                            switch (tempMeta.Value.controlType)
                            {
                                case InputBindingMeta.InputControlType.Button:
                                    ButtonNoAction btnNoAction = new ButtonNoAction();
                                    btnNoAction.MappingId = tempMeta.Key;
                                    layer.buttonActionDict.Add(tempMeta.Key, btnNoAction);
                                    break;
                                case InputBindingMeta.InputControlType.DPad:
                                    DPadNoAction dpadNoAction = new DPadNoAction();
                                    dpadNoAction.MappingId = tempMeta.Key;
                                    layer.dpadActionDict.Add(tempMeta.Key, dpadNoAction);
                                    break;
                                case InputBindingMeta.InputControlType.Stick:
                                    {
                                        StickNoAction stickNoAct = new StickNoAction();
                                        stickNoAct.MappingId = tempMeta.Key;
                                        if (knownStickDefinitions.TryGetValue(tempMeta.Key, out StickDefinition tempDef))
                                        {
                                            stickNoAct.StickDefinition = tempDef;
                                        }
                                        layer.stickActionDict.Add(tempMeta.Key, stickNoAct);
                                    }

                                    break;
                                case InputBindingMeta.InputControlType.Trigger:
                                    {
                                        TriggerNoAction trigNoAct = new TriggerNoAction();
                                        trigNoAct.MappingId = tempMeta.Key;
                                        if (knownTriggerDefinitions.TryGetValue(tempMeta.Key, out TriggerDefinition tempDef))
                                        {
                                            trigNoAct.TriggerDef = tempDef;
                                        }
                                        layer.triggerActionDict.Add(tempMeta.Key, trigNoAct);
                                    }

                                    break;
                                case InputBindingMeta.InputControlType.Touchpad:
                                    {
                                        TouchpadPassthruAction touchNoAct = new TouchpadPassthruAction();
                                        touchNoAct.MappingId = tempMeta.Key;
                                        if (knownTouchpadDefinitions.TryGetValue(tempMeta.Key, out TouchpadDefinition tempDef))
                                        {
                                            touchNoAct.TouchDefinition = tempDef;
                                        }
                                        layer.touchpadActionDict.Add(tempMeta.Key, touchNoAct);
                                    }

                                    break;
                                case InputBindingMeta.InputControlType.TouchpadRegion:
                                    {
                                        TouchpadPassthruAction touchNoAct = new TouchpadPassthruAction();
                                        touchNoAct.MappingId = tempMeta.Key;
                                        if (knownTouchpadDefinitions.TryGetValue(tempMeta.Key, out TouchpadDefinition tempDef))
                                        {
                                            touchNoAct.TouchDefinition = tempDef;
                                        }
                                        layer.touchpadActionDict.Add(tempMeta.Key, touchNoAct);
                                    }

                                    break;
                                case InputBindingMeta.InputControlType.Gyro:
                                    {
                                        GyroPassthruAction gyroNoMapAct = new GyroPassthruAction();
                                        gyroNoMapAct.MappingId = tempMeta.Key;
                                        if (knownGyroSensDefinitions.TryGetValue(tempMeta.Key, out GyroSensDefinition tempDef))
                                        {
                                            gyroNoMapAct.GyroSensDefinition = tempDef;
                                        }

                                        layer.gyroActionDict.Add(tempMeta.Key, gyroNoMapAct);
                                    }

                                    break;
                                default:
                                    break;
                            }
                        }

                        if (!layer.actionSetActionDict.ContainsKey($"{ActionSet.ACTION_SET_ACTION_PREFIX}{set.Index}"))
                        {
                            ButtonNoAction btnNoActionSet = new ButtonNoAction();
                            btnNoActionSet.MappingId = $"{ActionSet.ACTION_SET_ACTION_PREFIX}{set.Index}";
                            layer.actionSetActionDict.Add(btnNoActionSet.MappingId, btnNoActionSet);
                        }
                    }

                    layerIndex++;
                }
            }

            if (tempMappings != null)
            {
                foreach (ProfileActionsMapping mapping in tempMappings)
                {
                    ActionSet tempSet = null;
                    ActionLayer tempLayer = null;
                    if (mapping.ActionSet >= 0 && mapping.ActionSet < tempProfile.ActionSets.Count)
                    {
                        tempSet = tempProfile.ActionSets[mapping.ActionSet];
                        if (mapping.ActionLayer >= 0 && mapping.ActionLayer < tempSet.ActionLayers.Count)
                        {
                            tempLayer = tempSet.ActionLayers[mapping.ActionLayer];
                        }
                    }

                    if (tempLayer != null)
                    {
                        ActionLayer parentLayer = tempLayer != tempSet.DefaultActionLayer ? tempSet.DefaultActionLayer : null;
                        foreach (LayerMapping layerMapping in mapping.LayerMappings)
                        {
                            MapAction tempAction = layerMapping.ActionIndex >= 0 ?
                                tempLayer.LayerActions.Find((act) => act.Id == layerMapping.ActionIndex) : null;
                            if (tempAction != null)// layerMapping.ActionIndex < tempLayer.LayerActions.Count)
                            {
                                if (bindingDict.TryGetValue(layerMapping.InputBinding, out InputBindingMeta tempBind))
                                {
                                    switch (tempBind.controlType)
                                    {
                                        case InputBindingMeta.InputControlType.Button:
                                            if (tempAction is ButtonMapAction)
                                            {
                                                // Unlike every other control type below, button
                                                // actions deliberately do not soft-copy from the
                                                // parent layer.
                                                tempAction.MappingId = tempBind.id;
                                                tempLayer.buttonActionDict[tempBind.id] = tempAction as ButtonMapAction;
                                            }

                                            break;
                                        case InputBindingMeta.InputControlType.DPad:
                                            if (tempAction is DPadMapAction)
                                            {
                                                tempAction.MappingId = tempBind.id;
                                                tempLayer.dpadActionDict[tempBind.id] = tempAction as DPadMapAction;
                                                if (parentLayer != null && parentLayer.dpadActionDict.TryGetValue(tempBind.id, out DPadMapAction tempParentDpadAction) &&
                                                    MapAction.IsSameType(tempAction, tempParentDpadAction))
                                                {
                                                    (tempAction as DPadMapAction).SoftCopyFromParent(tempParentDpadAction);
                                                }
                                            }

                                            break;
                                        case InputBindingMeta.InputControlType.Stick:
                                            if (tempAction is StickMapAction)
                                            {
                                                StickMapAction tempStickAction = tempAction as StickMapAction;
                                                if (knownStickDefinitions.TryGetValue(tempBind.id, out StickDefinition tempDef))
                                                {
                                                    tempStickAction.StickDefinition = tempDef;
                                                }

                                                tempAction.MappingId = tempBind.id;
                                                tempLayer.stickActionDict[tempBind.id] = tempStickAction;

                                                if (parentLayer != null && parentLayer.stickActionDict.TryGetValue(tempBind.id, out StickMapAction tempParentStickAction) &&
                                                    MapAction.IsSameType(tempAction, tempParentStickAction))
                                                {
                                                    (tempAction as StickMapAction).SoftCopyFromParent(tempParentStickAction);
                                                }
                                            }

                                            break;
                                        case InputBindingMeta.InputControlType.Trigger:
                                            if (tempAction is TriggerMapAction)
                                            {
                                                TriggerMapAction triggerAct = tempAction as TriggerMapAction;
                                                if (knownTriggerDefinitions.TryGetValue(tempBind.id, out TriggerDefinition tempDef))
                                                {
                                                    triggerAct.TriggerDef = tempDef;
                                                }

                                                tempAction.MappingId = tempBind.id;
                                                tempLayer.triggerActionDict[tempBind.id] = tempAction as TriggerMapAction;
                                                if (parentLayer != null && parentLayer.triggerActionDict.TryGetValue(tempBind.id, out TriggerMapAction tempParentTrigAction) &&
                                                    MapAction.IsSameType(tempAction, tempParentTrigAction))
                                                {
                                                    (tempAction as TriggerMapAction).SoftCopyFromParent(tempParentTrigAction);
                                                }
                                            }

                                            break;
                                        case InputBindingMeta.InputControlType.Touchpad:
                                            if (tempAction is TouchpadMapAction)
                                            {
                                                TouchpadMapAction touchAct = tempAction as TouchpadMapAction;
                                                if (knownTouchpadDefinitions.TryGetValue(tempBind.id, out TouchpadDefinition tempDef))
                                                {
                                                    touchAct.TouchDefinition = tempDef;
                                                }

                                                tempAction.MappingId = tempBind.id;
                                                tempLayer.touchpadActionDict[tempBind.id] = tempAction as TouchpadMapAction;
                                                if (parentLayer != null && parentLayer.touchpadActionDict.TryGetValue(tempBind.id, out TouchpadMapAction tempParentTouchAction) &&
                                                    MapAction.IsSameType(tempAction, tempParentTouchAction))
                                                {
                                                    (tempAction as TouchpadMapAction).SoftCopyFromParent(tempParentTouchAction);
                                                }

                                                touchAct.PrepareActions();
                                            }

                                            break;
                                        case InputBindingMeta.InputControlType.Gyro:
                                            if (tempAction is GyroMapAction)
                                            {
                                                GyroMapAction gyroAction = tempAction as GyroMapAction;
                                                if (knownGyroSensDefinitions.TryGetValue(tempBind.id, out GyroSensDefinition tempDef))
                                                {
                                                    gyroAction.GyroSensDefinition = tempDef;
                                                }

                                                tempAction.MappingId = tempBind.id;
                                                tempLayer.gyroActionDict[tempBind.id] = tempAction as GyroMapAction;
                                                if (parentLayer != null && parentLayer.gyroActionDict.TryGetValue(tempBind.id, out GyroMapAction tempParentGyroAction) &&
                                                    MapAction.IsSameType(tempAction, tempParentGyroAction))
                                                {
                                                    (tempAction as GyroMapAction).SoftCopyFromParent(tempParentGyroAction);
                                                }
                                            }

                                            break;
                                        default:
                                            break;
                                    }
                                }
                                else if (layerMapping.InputBinding == $"{ActionSet.ACTION_SET_ACTION_PREFIX}{mapping.ActionSet}" && tempAction is ButtonMapAction)
                                {
                                    // Action set actions are button actions, and like the
                                    // button bindings above they deliberately do not
                                    // soft-copy from the parent layer.
                                    tempAction.MappingId = $"{ActionSet.ACTION_SET_ACTION_PREFIX}{mapping.ActionSet}";
                                    tempLayer.actionSetActionDict[tempAction.MappingId] = tempAction as ButtonMapAction;
                                }
                            }
                        }

                    }
                }
            }

            // Compile convenience List for MapActions instances in layers
            foreach (ActionSet set in tempProfile.ActionSets)
            {
                foreach (ActionLayer layer in set.ActionLayers)
                {
                    layer.SyncActions();
                }
            }

            // Prepare initial composite ActionLayer instance using
            // base ActionLayer references
            foreach (ActionSet set in tempProfile.ActionSets)
            {
                set.ClearCompositeLayerActions();
                set.PrepareCompositeLayer();
            }
        }

        public void PrepopulateBlankActionLayer(ActionLayer layer)
        {
            foreach (KeyValuePair<string, InputBindingMeta> tempMeta in bindingDict)
            {
                switch (tempMeta.Value.controlType)
                {
                    case InputBindingMeta.InputControlType.Button:
                        ButtonNoAction btnNoAction = new ButtonNoAction();
                        btnNoAction.MappingId = tempMeta.Key;
                        layer.buttonActionDict.Add(tempMeta.Key, btnNoAction);
                        break;
                    case InputBindingMeta.InputControlType.DPad:
                        DPadNoAction dpadNoAction = new DPadNoAction();
                        dpadNoAction.MappingId = tempMeta.Key;
                        layer.dpadActionDict.Add(tempMeta.Key, dpadNoAction);
                        break;
                    case InputBindingMeta.InputControlType.Stick:
                        {
                            StickNoAction stickNoAct = new StickNoAction();
                            stickNoAct.MappingId = tempMeta.Key;
                            if (knownStickDefinitions.TryGetValue(tempMeta.Key, out StickDefinition tempDef))
                            {
                                stickNoAct.StickDefinition = tempDef;
                            }
                            layer.stickActionDict.Add(tempMeta.Key, stickNoAct);
                        }

                        break;
                    case InputBindingMeta.InputControlType.Trigger:
                        {
                            TriggerNoAction trigNoAct = new TriggerNoAction();
                            trigNoAct.MappingId = tempMeta.Key;
                            if (knownTriggerDefinitions.TryGetValue(tempMeta.Key, out TriggerDefinition tempDef))
                            {
                                trigNoAct.TriggerDef = tempDef;
                            }
                            layer.triggerActionDict.Add(tempMeta.Key, trigNoAct);
                        }

                        break;
                    case InputBindingMeta.InputControlType.Touchpad:
                        {
                            TouchpadPassthruAction touchNoAct = new TouchpadPassthruAction();
                            touchNoAct.MappingId = tempMeta.Key;
                            if (knownTouchpadDefinitions.TryGetValue(tempMeta.Key, out TouchpadDefinition tempDef))
                            {
                                touchNoAct.TouchDefinition = tempDef;
                            }
                            layer.touchpadActionDict.Add(tempMeta.Key, touchNoAct);
                        }

                        break;
                    case InputBindingMeta.InputControlType.Gyro:
                        {
                            GyroPassthruAction gyroNoMapAct = new GyroPassthruAction();
                            gyroNoMapAct.MappingId = tempMeta.Key;
                            if (knownGyroSensDefinitions.TryGetValue(tempMeta.Key, out GyroSensDefinition tempDef))
                            {
                                gyroNoMapAct.GyroSensDefinition = tempDef;
                            }

                            layer.gyroActionDict.Add(tempMeta.Key, gyroNoMapAct);
                        }

                        break;
                    default:
                        break;
                }
            }

            layer.SyncActions();
        }

        public void ChangeProfile(string profilePath)
        {
            {
                actionProfile.CurrentActionSet.ReleaseActions(this, true);

                // Relay changes to event systems
                SyncKeyboard();
                SyncMouseButtons();
                eventInputHandler.Sync();

                // Might use this info later. Output controller device switch?
                EmulatedControllerSettings oldEmuControlSettings =
                    new EmulatedControllerSettings()
                    {
                        enabled = actionProfile.OutputGamepadSettings.enabled,
                        outputGamepad = actionProfile.OutputGamepadSettings.outputGamepad,
                    };

                OutputContType oldContType = outputControlType;

                profileFile = profilePath;
                loggedFirstVirtualState = false;

                // Read file
                try
                {
                    ReadFromProfile();
                    ProfileChanged?.Invoke(this, profileFile);
                    logger.Info($"Mapper {DeviceType} applying profile '{Path.GetFileNameWithoutExtension(profileFile)}' output={actionProfile.OutputGamepadSettings.OutputGamepad} enabled={actionProfile.OutputGamepadSettings.Enabled}");
                }
                catch (JsonException e)
                {
                    UseBlankProfile();
                    profileFile = string.Empty;
                    ProfileChanged?.Invoke(this, profileFile);
                    throw e;
                }

                RefreshViiperOutput();
                PostProfileChange?.Invoke(this, EventArgs.Empty);
            }
        }

        public virtual void HookFeedback()
        {
            lock (viiperDeviceLock)
            {
                if (!IsPlausibleViiperDeviceHandle(deviceHandle))
                {
                    return;
                }

                if (outputControlType == OutputContType.Xbox360)
                {
                    LibVIIPER.SetXbox360RumbleCallback(deviceHandle, viiper360Feedback);
                }
                else if (outputControlType == OutputContType.DualShock4)
                {
                    LibVIIPER.SetDS4OutputCallback(deviceHandle, viiperDS4Feedback);
                }
                else if (outputControlType == OutputContType.DualSense ||
                    outputControlType == OutputContType.DualSenseEdge)
                {
                    LibVIIPER.SetDualSenseOutputCallback(deviceHandle, viiperDSFeedback);
                }
                else if (outputControlType == OutputContType.SwitchPro2)
                {
                    LibVIIPER.SetNS2ProOutputCallback(deviceHandle, viiperNS2ProFeedback);
                }
            }
        }

        public virtual void RemoveFeedback()
        {
            SetRumble(0.0, 0.0);
            if (!IsPlausibleViiperDeviceHandle(deviceHandle))
            {
                return;
            }

            if (outputControlType == OutputContType.Xbox360)
            {
                bool _ = LibVIIPER.SetXbox360RumbleCallback(deviceHandle, null);
            }
            else if (outputControlType == OutputContType.DualShock4)
            {
                bool _ = LibVIIPER.SetDS4OutputCallback(deviceHandle, null);
            }
            else if (outputControlType == OutputContType.DualSense ||
                outputControlType == OutputContType.DualSenseEdge)
            {
                bool _ = LibVIIPER.SetDualSenseOutputCallback(deviceHandle, null);
            }
            else if (outputControlType == OutputContType.SwitchPro2)
            {
                bool _ = LibVIIPER.SetNS2ProOutputCallback(deviceHandle, null);
            }
        }

        // JoyShockMapper's "-K": lets go of the key or mouse button whoever holds it. Another button that still holds it
        // does not keep it down; it stays up until something presses it again.
        public void ForceReleaseOutput(OutputActionData data)
        {
            switch (data.OutputType)
            {
                case OutputActionData.ActionType.Keyboard:
                    {
                        uint vk = data.OutputCodeAlias;
                        if (keyReferenceCountDict.Remove(vk))
                        {
#if !MAKE_TESTS
                            eventInputHandler?.PerformKeyRelease(vk);
#endif
                        }

                        break;
                    }
                case OutputActionData.ActionType.MouseButton:
                    {
                        int mouseCode = (int)data.OutputCode;
                        if (mouseOutputDispatcher != null)
                        {
                            if (dispatcherMouseButtonHolds.Remove(mouseCode))
                            {
                                mouseOutputDispatcher.SetButton(mouseOutputProducerId, MouseOutputRoute.Gyro, mouseCode, false);
                            }
                        }
                        else if (mouseButtonReferenceCountDict.ContainsKey(mouseCode))
                        {
                            mouseButtonReferenceCountDict[mouseCode] = 1;
                            ReleaseSharedMouseButton(eventInputHandler, eventInputMapping, mouseCode);
                        }

                        break;
                    }
            }
        }

        public void SyncKeyboard()
        {
            foreach ((uint vk, int net) in NetChanges(activeKeys, releasedKeys))
            {
                if (net < 0)
                {
                    if (keyReferenceCountDict.TryGetValue(vk, out int refCount))
                    {
                        refCount += net;
                        if (refCount <= 0)
                        {
#if !MAKE_TESTS
                            eventInputHandler?.PerformKeyRelease(vk);
#endif
                            keyReferenceCountDict.Remove(vk);
                        }
                        else
                        {
                            keyReferenceCountDict[vk] = refCount;
                        }
                    }
                }
                else if (!keyReferenceCountDict.TryGetValue(vk, out int refCount))
                {
#if !MAKE_TESTS
                    eventInputHandler?.PerformKeyPress(vk);
#endif
                    keyReferenceCountDict.Add(vk, net);
                }
                else
                {
                    keyReferenceCountDict[vk] = refCount + net;
                }
            }

            releasedKeys.Clear();
            activeKeys.Clear();
        }

        public void SyncMouseButtons()
        {
            foreach ((int mouseCode, int net) in NetChanges(activeMouseButtons, releasedMouseButtons))
            {
                if (mouseOutputDispatcher != null)
                {
                    dispatcherMouseButtonHolds.TryGetValue(mouseCode, out int holds);
                    int after = Math.Max(0, holds + net);
                    if (after == 0) dispatcherMouseButtonHolds.Remove(mouseCode);
                    else dispatcherMouseButtonHolds[mouseCode] = after;

                    if (holds == 0 && after > 0)
                    {
                        mouseOutputDispatcher.SetButton(mouseOutputProducerId, MouseOutputRoute.Gyro, mouseCode, true);
                    }
                    else if (holds > 0 && after == 0)
                    {
                        mouseOutputDispatcher.SetButton(mouseOutputProducerId, MouseOutputRoute.Gyro, mouseCode, false);
                    }
                    else if (net < 0 && holds == 0)
                    {
                        // A release with no recorded holder still lets go, as before.
                        mouseOutputDispatcher.SetButton(mouseOutputProducerId, MouseOutputRoute.Gyro, mouseCode, false);
                    }
                }
                else
                {
                    for (int i = 0; i < Math.Abs(net); i++)
                    {
                        if (net < 0) ReleaseSharedMouseButton(eventInputHandler, eventInputMapping, mouseCode);
                        else AcquireSharedMouseButton(eventInputHandler, eventInputMapping, mouseCode);
                    }
                }
            }

            releasedMouseButtons.Clear();
            activeMouseButtons.Clear();
        }

        /// <summary>
        /// Adds one holder to a shared virtual mouse button, pressing it on
        /// the underlying handler only on the 0-to-1 transition. Used by
        /// SyncMouseButtons() for controller bindings and by physical-mouse
        /// forwarding (see DS4MapperTest.PhysicalMouse.PhysicalMouseForwarder)
        /// so neither source can release a button the other still holds.
        /// </summary>
        internal static void AcquireSharedMouseButton(VirtualKBMBase handler, VirtualKBMMapping mapping, int mouseCode)
        {
            lock (mouseButtonRefLock)
            {
                if (!mouseButtonReferenceCountDict.TryGetValue(mouseCode, out int refCount))
                {
                    uint mouseButton = GetMouseButtonDownFlag(mapping, mouseCode);
                    if (mouseButton != 0)
                    {
                        int xbuttonData = GetXButtonData(mapping, mouseCode);
                        if (xbuttonData != 0)
                        {
                            handler.PerformMouseButtonPressAlt(mouseButton, xbuttonData);
                        }
                        else
                        {
                            handler.PerformMouseButtonPress(mouseButton);
                        }
                        mouseButtonReferenceCountDict.Add(mouseCode, 1);
                        currentMouseButtons.Add(mouseCode);
                    }
                }
                else
                {
                    mouseButtonReferenceCountDict[mouseCode] = refCount + 1;
                }
            }
        }

        /// <summary>
        /// Removes one holder from a shared virtual mouse button, releasing
        /// it on the underlying handler only once every holder has released
        /// it (refcount reaches 0). See <see cref="AcquireSharedMouseButton"/>.
        /// </summary>
        internal static void ReleaseSharedMouseButton(VirtualKBMBase handler, VirtualKBMMapping mapping, int mouseCode)
        {
            lock (mouseButtonRefLock)
            {
                if (mouseButtonReferenceCountDict.TryGetValue(mouseCode, out int refCount))
                {
                    refCount--;
                    if (refCount <= 0)
                    {
                        uint mouseButton = GetMouseButtonUpFlag(mapping, mouseCode);
                        if (mouseButton != 0)
                        {
                            int xbuttonData = GetXButtonData(mapping, mouseCode);
                            if (xbuttonData != 0)
                            {
                                handler.PerformMouseButtonReleaseAlt(mouseButton, xbuttonData);
                            }
                            else
                            {
                                handler.PerformMouseButtonRelease(mouseButton);
                            }
                        }

                        mouseButtonReferenceCountDict.Remove(mouseCode);
                        currentMouseButtons.Remove(mouseCode);
                    }
                    else
                    {
                        mouseButtonReferenceCountDict[mouseCode] = refCount;
                    }
                }
            }
        }

        private static uint GetMouseButtonDownFlag(VirtualKBMMapping mapping, int mouseCode)
        {
            switch (mouseCode)
            {
                case MouseButtonCodes.MOUSE_LEFT_BUTTON:
                    return mapping.MOUSEEVENTF_LEFTDOWN;
                case MouseButtonCodes.MOUSE_MIDDLE_BUTTON:
                    return mapping.MOUSEEVENTF_MIDDLEDOWN;
                case MouseButtonCodes.MOUSE_RIGHT_BUTTON:
                    return mapping.MOUSEEVENTF_RIGHTDOWN;
                case MouseButtonCodes.MOUSE_XBUTTON1:
                    return mapping.MOUSEEVENTF_XBUTTON1DOWN;
                case MouseButtonCodes.MOUSE_XBUTTON2:
                    return mapping.MOUSEEVENTF_XBUTTON2DOWN;
                default:
                    return 0;
            }
        }

        private static uint GetMouseButtonUpFlag(VirtualKBMMapping mapping, int mouseCode)
        {
            switch (mouseCode)
            {
                case MouseButtonCodes.MOUSE_LEFT_BUTTON:
                    return mapping.MOUSEEVENTF_LEFTUP;
                case MouseButtonCodes.MOUSE_MIDDLE_BUTTON:
                    return mapping.MOUSEEVENTF_MIDDLEUP;
                case MouseButtonCodes.MOUSE_RIGHT_BUTTON:
                    return mapping.MOUSEEVENTF_RIGHTUP;
                case MouseButtonCodes.MOUSE_XBUTTON1:
                    return mapping.MOUSEEVENTF_XBUTTON1UP;
                case MouseButtonCodes.MOUSE_XBUTTON2:
                    return mapping.MOUSEEVENTF_XBUTTON2UP;
                default:
                    return 0;
            }
        }

        private static int GetXButtonData(VirtualKBMMapping mapping, int mouseCode)
        {
            switch (mouseCode)
            {
                case MouseButtonCodes.MOUSE_XBUTTON1:
                    return mapping.MOUSEEVENTF_XBUTTON1DATA;
                case MouseButtonCodes.MOUSE_XBUTTON2:
                    return mapping.MOUSEEVENTF_XBUTTON2DATA;
                default:
                    return 0;
            }
        }

        public void TranslateCoorToAbsDisplay(double inX, double inY,
            ref Rect absDisplayBounds, ref Rect fullDesktopBounds,
            out double outX, out double outY)
        {
            double widthRatio = (absDisplayBounds.Left + absDisplayBounds.Right) / fullDesktopBounds.Width;
            double heightRatio = (absDisplayBounds.Top + absDisplayBounds.Bottom) / fullDesktopBounds.Height;
            double bX = absDisplayBounds.Left / fullDesktopBounds.Width;
            double bY = absDisplayBounds.Top / fullDesktopBounds.Height;

            outX = widthRatio * inX + bX;
            outY = heightRatio * inY + bY;
        }


        protected void GenerateMouseMoveEvent()
        {
            if (mouseX != 0.0 || mouseY != 0.0)
            {
                if ((mouseX > 0.0 && mouseXRemainder > 0.0) || (mouseX < 0.0 && mouseXRemainder < 0.0))
                {
                    mouseX += mouseXRemainder;
                }
                else
                {
                    mouseXRemainder = 0.0;
                }

                if ((mouseY > 0.0 && mouseYRemainder > 0.0) || (mouseY < 0.0 && mouseYRemainder < 0.0))
                {
                    mouseY += mouseYRemainder;
                }
                else
                {
                    mouseYRemainder = 0.0;
                }

                double mouseXTemp = mouseX - (remainderCutoff(mouseX * 100.0, 1.0) / 100.0);
                int mouseXInt = (int)(mouseXTemp);
                mouseXRemainder = mouseXTemp - mouseXInt;

                double mouseYTemp = mouseY - (remainderCutoff(mouseY * 100.0, 1.0) / 100.0);
                int mouseYInt = (int)(mouseYTemp);
                mouseYRemainder = mouseYTemp - mouseYInt;
                eventInputHandler.MoveRelativeMouse(mouseXInt, mouseYInt);
            }
            else
            {
                mouseXRemainder = mouseYRemainder = 0.0;
            }

            mouseX = mouseY = 0.0;
        }

        // TODO: Possibly remove
        public void GenerateMouseEventFiltered(OneEuroFilter filterX, OneEuroFilter filterY)
        {
            if (mouseX != 0.0 || mouseY != 0.0)
            {
                if ((mouseX > 0.0 && mouseXRemainder > 0.0) || (mouseX < 0.0 && mouseXRemainder < 0.0))
                {
                    mouseX += mouseXRemainder;
                }
                else
                {
                    mouseXRemainder = 0.0;
                }

                if ((mouseY > 0.0 && mouseYRemainder > 0.0) || (mouseY < 0.0 && mouseYRemainder < 0.0))
                {
                    mouseY += mouseYRemainder;
                }
                else
                {
                    mouseYRemainder = 0.0;
                }

                mouseX = filterX.Filter(mouseX, currentRate);
                mouseY = filterY.Filter(mouseY, currentRate);

                // Filter does not go back to absolute zero for reasons. Check
                // for low number and reset to zero
                if (Math.Abs(mouseX) < 0.0001) mouseX = 0.0;
                if (Math.Abs(mouseY) < 0.0001) mouseY = 0.0;

                double mouseXTemp = mouseX - (remainderCutoff(mouseX * 100.0, 1.0) / 100.0);
                int mouseXInt = (int)(mouseXTemp);
                mouseXRemainder = mouseXTemp - mouseXInt;

                double mouseYTemp = mouseY - (remainderCutoff(mouseY * 100.0, 1.0) / 100.0);
                int mouseYInt = (int)(mouseYTemp);
                mouseYRemainder = mouseYTemp - mouseYInt;
                eventInputHandler.MoveRelativeMouse(mouseXInt, mouseYInt);
            }
            else
            {
                mouseXRemainder = mouseYRemainder = 0.0;
                filterX.Filter(mouseX, currentRate);
                filterY.Filter(mouseY, currentRate);
            }

            mouseX = mouseY = 0.0;
        }

        // TODO: Maybe make new version
        public void GenerateMouseEventFilteredV2(OneEuroFilter filterX, OneEuroFilter filterY,
            ref double mouseX, ref double mouseY)
        {
            if (mouseX != 0.0 || mouseY != 0.0)
            {
                mouseX = filterX.Filter(mouseX, currentRate);
                mouseY = filterY.Filter(mouseY, currentRate);

                // Filter does not go back to absolute zero for reasons. Check
                // for low number and reset to zero
                if (Math.Abs(mouseX) < 0.0001) mouseX = 0.0;
                if (Math.Abs(mouseY) < 0.0001) mouseY = 0.0;
            }
            else
            {
                filterX.Filter(mouseX, currentRate);
                filterY.Filter(mouseY, currentRate);
            }
        }

        public double remainderCutoff(double dividend, double divisor)
        {
            return dividend - (divisor * (int)(dividend / divisor));
        }

        private RelativeRouteMouseState GetRouteMouseState(MouseOutputRoute route)
        {
            if (!routeMouseStates.TryGetValue(route, out RelativeRouteMouseState state))
            {
                state = new RelativeRouteMouseState();
                routeMouseStates[route] = state;
            }

            return state;
        }

        public void AddRouteRelativeMouseMotion(MouseOutputRoute route, double x, double y)
        {
            RelativeRouteMouseState state = GetRouteMouseState(route);
            state.X += x;
            state.Y += y;
        }

        public void SetRouteRelativeMouseMotion(MouseOutputRoute route, double x, double y)
        {
            RelativeRouteMouseState state = GetRouteMouseState(route);
            state.X = x;
            state.Y = y;
        }

        // JoyShockMapper's os_mouse_speed: 1, or with COUNTER_OS_MOUSE_SPEED the OS pointer speed multiplier, read once when
        // the profile starts. The gyro, AIM and flick stick motion (the lockable routes) and the hybrid aim are divided by it.
        private Profile osSpeedProfile;
        private bool osSpeedCountered;
        private double osSpeedDivisor = 1.0;

        public double OsMouseSpeedDivisor
        {
            get
            {
                Profile profile = actionProfile;
                if (profile == null || !profile.CounterOsMouseSpeed)
                {
                    osSpeedCountered = false;
                    return 1.0;
                }

                if (!osSpeedCountered || !ReferenceEquals(profile, osSpeedProfile))
                {
                    osSpeedProfile = profile;
                    osSpeedCountered = true;
                    double speed = DS4MapperTest.MapperUtil.OsMouseSpeed.Provider();
                    osSpeedDivisor = speed > 0.0 ? speed : 1.0;
                }

                return osSpeedDivisor;
            }
        }

        // Motion JoyShockMapper puts through its gyro mouse path (gyro, AIM and flick sticks), which a Mouse Ring
        // that places the cursor this poll stops (main.cpp 1118, lockMouse).
        public void AddLockableRouteRelativeMouseMotion(MouseOutputRoute route, double x, double y)
        {
            RelativeRouteMouseState state = GetRouteMouseState(route);
            double osSpeed = OsMouseSpeedDivisor;
            x /= osSpeed;
            y /= osSpeed;
            state.LockableX += x;
            state.LockableY += y;
        }

        public void SetLockableRouteRelativeMouseMotion(MouseOutputRoute route, double x, double y)
        {
            RelativeRouteMouseState state = GetRouteMouseState(route);
            double osSpeed = OsMouseSpeedDivisor;
            x /= osSpeed;
            y /= osSpeed;
            state.LockableX = x;
            state.LockableY = y;
        }

        // Set by a Mouse Ring while it places the cursor; cleared when the poll is sent.
        private bool relativeMouseLocked;
        internal bool RelativeMouseLocked => relativeMouseLocked;

        public void LockRelativeMouseForPoll()
        {
            relativeMouseLocked = true;
        }

        // Places the cursor at a fraction of the primary monitor, as JoyShockMapper's setMouseNorm does.
        public void SetAbsoluteMouseOnPrimaryMonitor(double x, double y)
        {
            (absMouseX, absMouseY) = DesktopGeometry.PrimaryToVirtualDesktop(x, y);
            absMouseSync = true;
        }

        public void SetRouteRelativeMouseSync(MouseOutputRoute route, bool sync)
        {
            GetRouteMouseState(route).Sync = sync;
        }

        public void SetRouteMouseRemainder(MouseOutputRoute route, double x, double y)
        {
            RelativeRouteMouseState state = GetRouteMouseState(route);
            state.XRemainder = x;
            state.YRemainder = y;
        }

        public void AddRouteWheel(MouseOutputRoute route, int horizontal, int vertical)
        {
            RelativeRouteMouseState state = GetRouteMouseState(route);
            state.WheelX += horizontal;
            state.WheelY += vertical;
            state.WheelSync = true;
        }

        public void SetRouteWheel(MouseOutputRoute route, int horizontal, int vertical)
        {
            RelativeRouteMouseState state = GetRouteMouseState(route);
            state.WheelX = horizontal;
            state.WheelY = vertical;
            state.WheelSync = true;
        }

        private void FlushRelativeRoute(MouseOutputRoute route, RelativeRouteMouseState state)
        {
            if (state.X != 0.0 || state.Y != 0.0)
            {
                if ((state.X > 0.0 && state.XRemainder > 0.0) || (state.X < 0.0 && state.XRemainder < 0.0))
                {
                    state.X += state.XRemainder;
                }
                else
                {
                    state.XRemainder = 0.0;
                }

                if ((state.Y > 0.0 && state.YRemainder > 0.0) || (state.Y < 0.0 && state.YRemainder < 0.0))
                {
                    state.Y += state.YRemainder;
                }
                else
                {
                    state.YRemainder = 0.0;
                }

                double mouseXTemp = state.X - (remainderCutoff(state.X * 100.0, 1.0) / 100.0);
                int mouseXInt = (int)mouseXTemp;
                state.XRemainder = mouseXTemp - mouseXInt;

                double mouseYTemp = state.Y - (remainderCutoff(state.Y * 100.0, 1.0) / 100.0);
                int mouseYInt = (int)mouseYTemp;
                state.YRemainder = mouseYTemp - mouseYInt;

                if (mouseOutputDispatcher != null)
                {
                    mouseOutputDispatcher.QueueRelative(mouseOutputProducerId, route, mouseXInt, mouseYInt);
                }
                else
                {
                    eventInputHandler.MoveRelativeMouse(mouseXInt, mouseYInt);
                }
            }
            else
            {
                state.XRemainder = 0.0;
                state.YRemainder = 0.0;
            }

            state.X = 0.0;
            state.Y = 0.0;
            state.Sync = false;
        }

        public void ResetRouteMouseRemainder(MouseOutputRoute route)
        {
            RelativeRouteMouseState state = GetRouteMouseState(route);
            state.XRemainder = 0.0;
            state.YRemainder = 0.0;
        }

        internal bool TryGetRouteMouseStateForTest(MouseOutputRoute route,
            out RouteMouseStateSnapshot snapshot)
        {
            if (routeMouseStates.TryGetValue(route, out RelativeRouteMouseState state))
            {
                snapshot = new RouteMouseStateSnapshot(state.X + state.LockableX, state.Y + state.LockableY, state.Sync,
                    state.XRemainder, state.YRemainder, state.WheelX, state.WheelY,
                    state.WheelSync);
                return true;
            }

            snapshot = default;
            return false;
        }

        internal void FlushQueuedMouseOutputForTest()
        {
            ProcessSyncEvents();
        }

        public virtual ref TouchEventFrame GetPreviousTouchEventFrame(TouchpadActionCodes padID)
        {
            throw new NotImplementedException();
        }

        public void RunEventFromRelative(OutputActionData actionData, bool pressed, double outputValue,
            bool fullRelease = true)
        {
            switch (actionData.OutputType)
            {
                case OutputActionData.ActionType.MouseWheel:
                    if (pressed && !actionData.activatedEvent)
                    {
                        int vWheel = 0; int hWheel = 0;
                        double absValue = Math.Abs(outputValue);
                        switch (actionData.OutputCode)
                        {
                            case 1: // Wheel Up
                                vWheel = (int)(1 * absValue);
                                mouseWheelY = vWheel;
                                mouseWheelSync = true;
                                break;
                            case 2: // Wheel Down
                                vWheel = (int)(-1 * absValue);
                                mouseWheelY = vWheel;
                                mouseWheelSync = true;
                                break;
                            case 3: // Wheel Left
                                hWheel = (int)(1 * absValue);
                                mouseWheelX = hWheel;
                                mouseWheelSync = true;
                                break;
                            case 4: // Wheel Right
                                hWheel = (int)(-1 * absValue);
                                mouseWheelX = hWheel;
                                mouseWheelSync = true;
                                break;
                            default:
                                break;
                        }

                        actionData.activatedEvent = true;
                    }
                    else if (!pressed)
                    {
                        actionData.activatedEvent = false;
                    }

                    break;
                case OutputActionData.ActionType.RelativeMouse:
                    {
                        if (pressed)
                        {
                            double distance = 0.0;
                            double absValue = Math.Abs(outputValue);
                            bool xDir = false;
                            bool yDir = false;

                            switch (actionData.mouseDir)
                            {
                                case OutputActionData.RelativeMouseDir.MouseUp:
                                    distance = -1.0 * absValue;
                                    xDir = false;
                                    yDir = true;
                                    break;
                                case OutputActionData.RelativeMouseDir.MouseDown:
                                    distance = 1.0 * absValue;
                                    xDir = false;
                                    yDir = true;
                                    break;
                                case OutputActionData.RelativeMouseDir.MouseLeft:
                                    distance = -1.0 * absValue;
                                    xDir = true;
                                    yDir = false;
                                    break;
                                case OutputActionData.RelativeMouseDir.MouseRight:
                                    distance = 1.0 * absValue;
                                    xDir = true;
                                    yDir = false;
                                    break;
                                default:
                                    break;
                            }

                            int xSpeed = actionData.extraSettings.mouseXSpeed;
                            int ySpeed = actionData.extraSettings.mouseYSpeed;

                            const int MOUSESPEEDFACTOR = 20;
                            const double MOUSE_VELOCITY_OFFSET = 0.013;
                            double timeDelta = currentLatency - (remainderCutoff(currentLatency * 10000.0, 1.0) / 10000.0);
                            int mouseVelocity = xDir ? xSpeed * MOUSESPEEDFACTOR : ySpeed * MOUSESPEEDFACTOR;
                            double mouseOffset = MOUSE_VELOCITY_OFFSET * mouseVelocity;
                            double tempMouseOffset = mouseOffset;

                            if (xDir)
                            {
                                double xMotion = ((mouseVelocity - tempMouseOffset) * timeDelta * distance + (mouseOffset * timeDelta));
                                AddRouteRelativeMouseMotion(MouseOutputRoute.Gyro, xMotion, 0.0);
                                SetRouteRelativeMouseSync(MouseOutputRoute.Gyro, true);
                            }
                            else if (yDir)
                            {
                                double yMotion = ((mouseVelocity - tempMouseOffset) * timeDelta * distance + (mouseOffset * timeDelta));
                                AddRouteRelativeMouseMotion(MouseOutputRoute.Gyro, 0.0, yMotion);
                                SetRouteRelativeMouseSync(MouseOutputRoute.Gyro, true);
                            }
                        }
                    }

                    break;
                default:
                    break;
            }
        }

        public void RunEventFromAnalog(OutputActionData actionData, bool pressed, double outputNorm,
            double axisUnit, bool fullRelease = true)
        {
            switch (actionData.OutputType)
            {
                case OutputActionData.ActionType.MouseWheel:
                    {
                        if (pressed && !actionData.activatedEvent)
                        {
                            int vWheel = 0; int hWheel = 0;
                            switch (actionData.OutputCode)
                            {
                                case 1: // Wheel Up
                                    vWheel = 1;
                                    mouseWheelY = vWheel;
                                    mouseWheelSync = true;
                                    break;
                                case 2: // Wheel Down
                                    vWheel = -1;
                                    mouseWheelY = vWheel;
                                    mouseWheelSync = true;
                                    break;
                                case 3: // Wheel Left
                                    hWheel = 1;
                                    mouseWheelX = hWheel;
                                    mouseWheelSync = true;
                                    break;
                                case 4: // Wheel Right
                                    hWheel = -1;
                                    mouseWheelX = hWheel;
                                    mouseWheelSync = true;
                                    break;
                                default:
                                    break;
                            }

                            actionData.activatedEvent = true;
                        }
                        else if (!pressed)
                        {
                            actionData.activatedEvent = false;
                        }
                    }

                    break;
                case OutputActionData.ActionType.Keyboard:
                    {
                        if (pressed)
                        {
                            if (!actionData.activatedEvent)
                            {
                                activeKeys.Add(actionData.OutputCodeAlias);
                                actionData.activatedEvent = true;
                            }
                        }
                        else
                        {
                            if (actionData.activatedEvent)
                            {
                                releasedKeys.Add(actionData.OutputCodeAlias);
                                actionData.activatedEvent = false;
                            }
                        }
                    }

                    break;
                case OutputActionData.ActionType.MouseButton:
                    {
                        switch (actionData.OutputCode)
                        {
                            case MouseButtonCodes.MOUSE_LEFT_BUTTON:
                            case MouseButtonCodes.MOUSE_MIDDLE_BUTTON:
                            case MouseButtonCodes.MOUSE_RIGHT_BUTTON:
                            case MouseButtonCodes.MOUSE_XBUTTON1:
                            case MouseButtonCodes.MOUSE_XBUTTON2:
                                if (pressed)
                                {
                                    if (!actionData.activatedEvent)
                                    {
                                        activeMouseButtons.Add(actionData.OutputCode);
                                        actionData.activatedEvent = true;
                                    }
                                }
                                else
                                {
                                    if (actionData.activatedEvent)
                                    {
                                        releasedMouseButtons.Add(actionData.OutputCode);
                                        actionData.activatedEvent = false;
                                    }
                                }

                                break;
                            default:
                                break;
                        }
                    }

                    break;
                case OutputActionData.ActionType.RelativeMouse:
                    {
                        if (pressed)
                        {
                            double distance = 0.0;
                            double absNorm = Math.Abs(outputNorm);
                            bool xDir = false;
                            bool yDir = false;
                            switch (actionData.mouseDir)
                            {
                                case OutputActionData.RelativeMouseDir.MouseUp:
                                    distance = -1.0 * absNorm;
                                    xDir = false;
                                    yDir = true;
                                    break;
                                case OutputActionData.RelativeMouseDir.MouseDown:
                                    distance = 1.0 * absNorm;
                                    xDir = false;
                                    yDir = true;
                                    break;
                                case OutputActionData.RelativeMouseDir.MouseLeft:
                                    distance = -1.0 * absNorm;
                                    xDir = true;
                                    yDir = false;
                                    break;
                                case OutputActionData.RelativeMouseDir.MouseRight:
                                    distance = 1.0 * absNorm;
                                    xDir = true;
                                    yDir = false;
                                    break;
                                default:
                                    break;
                            }

                            int xSpeed = actionData.extraSettings.mouseXSpeed;
                            int ySpeed = actionData.extraSettings.mouseYSpeed;

                            const int MOUSESPEEDFACTOR = 20;
                            const double MOUSE_VELOCITY_OFFSET = 0.013;
                            double timeDelta = currentLatency - (remainderCutoff(currentLatency * 10000.0, 1.0) / 10000.0);
                            int mouseVelocity = xDir ? xSpeed * MOUSESPEEDFACTOR : ySpeed * MOUSESPEEDFACTOR;
                            double mouseOffset = MOUSE_VELOCITY_OFFSET * mouseVelocity;
                            double tempMouseOffset = axisUnit * mouseOffset;

                            if (xDir)
                            {
                                double xMotion = ((mouseVelocity - tempMouseOffset) * timeDelta * distance + (mouseOffset * timeDelta));
                                AddRouteRelativeMouseMotion(MouseOutputRoute.Gyro, xMotion, 0.0);
                                SetRouteRelativeMouseSync(MouseOutputRoute.Gyro, true);
                            }
                            else if (yDir)
                            {
                                double yMotion = ((mouseVelocity - tempMouseOffset) * timeDelta * distance + (mouseOffset * timeDelta));
                                AddRouteRelativeMouseMotion(MouseOutputRoute.Gyro, 0.0, yMotion);
                                SetRouteRelativeMouseSync(MouseOutputRoute.Gyro, true);
                            }
                        }
                    }

                    break;
                case OutputActionData.ActionType.GamepadControl:
                    {
                        GamepadFromAxisInput(actionData, outputNorm);
                    }

                    break;
                case OutputActionData.ActionType.SwitchSet:
                case OutputActionData.ActionType.SwitchActionLayer:
                case OutputActionData.ActionType.ApplyActionLayer:
                case OutputActionData.ActionType.RemoveActionLayer:
                case OutputActionData.ActionType.HoldActionLayer:
                case OutputActionData.ActionType.CycleStep:
                    RunEventFromButton(actionData, pressed);
                    break;
                case OutputActionData.ActionType.Empty:
                    break;
                default:
                    break;
            }
        }

        public void RunEventFromButton(OutputActionData actionData, bool pressed, bool fullRelease = true)
        {
            switch (actionData.OutputType)
            {
                case OutputActionData.ActionType.Keyboard:
                    {
                        if (pressed)
                        {
                            if (!actionData.activatedEvent)
                            {
                                activeKeys.Add(actionData.OutputCodeAlias);
                                actionData.activatedEvent = true;
                            }
                        }
                        else
                        {
                            if (actionData.activatedEvent)
                            {
                                releasedKeys.Add(actionData.OutputCodeAlias);
                                actionData.activatedEvent = false;
                            }
                        }
                    }

                    break;
                case OutputActionData.ActionType.MouseButton:
                    {
                        switch (actionData.OutputCode)
                        {
                            case MouseButtonCodes.MOUSE_LEFT_BUTTON:
                            case MouseButtonCodes.MOUSE_MIDDLE_BUTTON:
                            case MouseButtonCodes.MOUSE_RIGHT_BUTTON:
                            case MouseButtonCodes.MOUSE_XBUTTON1:
                            case MouseButtonCodes.MOUSE_XBUTTON2:
                                if (pressed)
                                {
                                    if (!actionData.activatedEvent)
                                    {
                                        activeMouseButtons.Add(actionData.OutputCode);
                                        actionData.activatedEvent = true;
                                    }
                                }
                                else
                                {
                                    if (actionData.activatedEvent)
                                    {
                                        releasedMouseButtons.Add(actionData.OutputCode);
                                        actionData.activatedEvent = false;
                                    }
                                }

                                break;
                            default:
                                break;
                        }

                        break;
                    }
                case OutputActionData.ActionType.MouseWheel:
                    {
                        if (pressed && !actionData.activatedEvent)
                        {
                            int vWheel = 0; int hWheel = 0;
                            switch (actionData.OutputCode)
                            {
                                case 1: // Wheel Up
                                    vWheel = 1;
                                    mouseWheelY = vWheel;
                                    mouseWheelSync = true;
                                    break;
                                case 2: // Wheel Down
                                    vWheel = -1;
                                    mouseWheelY = vWheel;
                                    mouseWheelSync = true;
                                    break;
                                case 3: // Wheel Left
                                    hWheel = 1;
                                    mouseWheelX = hWheel;
                                    mouseWheelSync = true;
                                    break;
                                case 4: // Wheel Right
                                    hWheel = -1;
                                    mouseWheelX = hWheel;
                                    mouseWheelSync = true;
                                    break;
                                default:
                                    break;
                            }

                            actionData.activatedEvent = true;
                        }
                        else if (!pressed)
                        {
                            actionData.activatedEvent = false;
                        }

                        break;
                    }
                case OutputActionData.ActionType.RelativeMouse:
                    {
                        if (pressed)
                        {
                            double distance = 0.0;
                            bool xDir = false;
                            bool yDir = false;

                            switch (actionData.mouseDir)
                            {
                                case OutputActionData.RelativeMouseDir.MouseUp:
                                    distance = -1.0;
                                    xDir = false;
                                    yDir = true;
                                    break;
                                case OutputActionData.RelativeMouseDir.MouseDown:
                                    distance = 1.0;
                                    xDir = false;
                                    yDir = true;
                                    break;
                                case OutputActionData.RelativeMouseDir.MouseLeft:
                                    distance = -1.0;
                                    xDir = true;
                                    yDir = false;
                                    break;
                                case OutputActionData.RelativeMouseDir.MouseRight:
                                    distance = 1.0;
                                    xDir = true;
                                    yDir = false;
                                    break;
                                default:
                                    break;
                            }

                            int xSpeed = actionData.extraSettings.mouseXSpeed;
                            int ySpeed = actionData.extraSettings.mouseYSpeed;

                            const int MOUSESPEEDFACTOR = 20;
                            const double MOUSE_VELOCITY_OFFSET = 0.013;
                            double timeDelta = currentLatency - (remainderCutoff(currentLatency * 10000.0, 1.0) / 10000.0);
                            int mouseXVelocity = xSpeed * MOUSESPEEDFACTOR;
                            int mouseYVelocity = ySpeed * MOUSESPEEDFACTOR;
                            double mouseXOffset = MOUSE_VELOCITY_OFFSET * mouseXVelocity;
                            double mouseYOffset = MOUSE_VELOCITY_OFFSET * mouseYVelocity;

                            if (xDir)
                            {
                                double xMotion = ((mouseXVelocity - mouseXOffset) * timeDelta * distance + (mouseXOffset * timeDelta));
                                AddRouteRelativeMouseMotion(MouseOutputRoute.Gyro, xMotion, 0.0);
                                SetRouteRelativeMouseSync(MouseOutputRoute.Gyro, true);
                            }

                            if (yDir)
                            {
                                double yMotion = ((mouseYVelocity - mouseYOffset) * timeDelta * distance + (mouseYOffset * timeDelta));
                                AddRouteRelativeMouseMotion(MouseOutputRoute.Gyro, 0.0, yMotion);
                                SetRouteRelativeMouseSync(MouseOutputRoute.Gyro, true);
                            }
                        }
                    }

                    break;
                case OutputActionData.ActionType.GamepadControl:
                    actionData.activatedEvent = pressed;
                    GamepadFromButtonInput(actionData, pressed);
                    break;

                case OutputActionData.ActionType.SwitchSet:
                    OutputActionData.SetChangeCondition cond = actionData.ChangeCondition;
                    actionData.activatedEvent = pressed;
                    if (pressed)
                    {
                        if (cond == OutputActionData.SetChangeCondition.Pressed)
                        {
                            queuedActionSet = actionData.ChangeToSet;
                        }
                    }
                    else
                    {
                        if (cond == OutputActionData.SetChangeCondition.Released)
                        {
                            queuedActionSet = actionData.ChangeToSet;
                        }
                    }

                    break;
                case OutputActionData.ActionType.SwitchActionLayer:
                    actionData.activatedEvent = pressed;
                    if (pressed)
                    {
                        OutputActionData.ActionLayerChangeCondition layerSwitchCond = actionData.LayerChangeCondition;
                        if (layerSwitchCond == OutputActionData.ActionLayerChangeCondition.Pressed)
                        {
                            queuedActionLayer = actionData.ChangeToLayer;
                            switchQueuedActionLayer = true;
                        }
                    }
                    else
                    {
                        OutputActionData.ActionLayerChangeCondition layerSwitchCond = actionData.LayerChangeCondition;
                        if (layerSwitchCond == OutputActionData.ActionLayerChangeCondition.Released)
                        {
                            queuedActionLayer = actionData.ChangeToLayer;
                            switchQueuedActionLayer = true;
                        }
                    }

                    break;
                case OutputActionData.ActionType.ApplyActionLayer:
                    OutputActionData.ActionLayerChangeCondition layerApplyCond = actionData.LayerChangeCondition;
                    actionData.activatedEvent = pressed;
                    if (pressed)
                    {
                        if (layerApplyCond == OutputActionData.ActionLayerChangeCondition.Pressed)
                        {
                            queuedActionLayer = actionData.ChangeToLayer;
                            applyQueuedActionLayer = true;
                        }
                    }
                    else
                    {
                        if (layerApplyCond == OutputActionData.ActionLayerChangeCondition.Released)
                        {
                            queuedActionLayer = actionData.ChangeToLayer;
                            applyQueuedActionLayer = true;
                        }
                    }

                    break;
                case OutputActionData.ActionType.RemoveActionLayer:
                    OutputActionData.ActionLayerChangeCondition layerRemoveCond = actionData.LayerChangeCondition;
                    actionData.activatedEvent = pressed;
                    if (pressed)
                    {
                        if (layerRemoveCond == OutputActionData.ActionLayerChangeCondition.Pressed)
                        {
                            queuedActionLayer = actionData.ChangeToLayer;
                            applyQueuedActionLayer = false;
                        }
                    }
                    else
                    {
                        if (layerRemoveCond == OutputActionData.ActionLayerChangeCondition.Released)
                        {
                            queuedActionLayer = actionData.ChangeToLayer;
                            applyQueuedActionLayer = false;
                        }
                    }

                    break;
                case OutputActionData.ActionType.HoldActionLayer:
                    if (pressed)
                    {
                        if (!actionData.activatedEvent)
                        {
                            actionData.activatedEvent = true;
                            queuedActionLayer = actionData.ChangeToLayer;
                            applyQueuedActionLayer = true;
                            // Temporarily skip release step. Need to reset the flag after
                            actionData.skipRelease = true;
                            actionData.waitForRelease = true;
                        }
                    }
                    else if (!pressed)
                    {
                        if (actionData.activatedEvent)
                        {
                            actionData.activatedEvent = false;
                            queuedActionLayer = actionData.ChangeToLayer;
                            applyQueuedActionLayer = false;
                            actionData.waitForRelease = false;
                        }

                        // Happens on initial Release call from default ActionLayer
                        actionData.skipRelease = false;
                    }
                    break;
                case OutputActionData.ActionType.CycleStep:
                    {
                        if (pressed)
                        {
                            if (!actionData.activatedEvent)
                            {
                                ActivateCycle(actionData.cycleStepAct.cycleId, actionData.cycleStepAct);
                                actionData.activatedEvent = true;
                            }
                        }
                        else
                        {
                            actionData.activatedEvent = false;
                        }
                    }

                    break;
                case OutputActionData.ActionType.CameraTurn:
                    {
                        if (pressed && !actionData.cameraTurnActive)
                        {
                            // On first press: commit the full flick to the pending queue.
                            // ProcessSyncEvents drives it to completion every tick regardless
                            // of whether the button is still held.
                            double durationSec = actionData.cameraTurnDurationMs / 1000.0;
                            double totalCounts = (actionData.cameraTurnAngle / 360.0) * actionData.cameraTurnCounts360;
                            if (actionData.cameraTurnMultiplierCompensation)
                            {
                                totalCounts /= Math.Clamp(actionData.cameraTurnAccelerationMultiplier,
                                    OutputActionData.CAMERA_TURN_MULTIPLIER_MIN,
                                    OutputActionData.CAMERA_TURN_MULTIPLIER_MAX);
                            }

                            pendingFlicks.Add(new PendingFlick
                            {
                                totalCounts = totalCounts,
                                duration = durationSec,
                                elapsed = 0.0,
                                lastProgress = 0.0,
                            });
                            actionData.cameraTurnActive = true;
                            actionData.activatedEvent = true;
                        }
                        else if (!pressed)
                        {
                            actionData.activatedEvent = false;
                            actionData.cameraTurnActive = false;
                        }
                    }

                    break;
                case OutputActionData.ActionType.GyroControl:
                    {
                        if (pressed != actionData.activatedEvent)
                        {
                            int index = (int)actionData.OutputCode;
                            if (index == (int)OutputActionData.GyroControlCode.SetMotionNeutral)
                            {
                                if (pressed) RequestMotionStickNeutral();
                            }
                            else if (index > 0 && index < gyroControlHolds.Length)
                            {
                                gyroControlHolds[index] = Math.Max(0, gyroControlHolds[index] + (pressed ? 1 : -1));
                                if (pressed) gyroControlPressOrder[index] = ++gyroControlSequence;
                            }

                            actionData.activatedEvent = pressed;
                        }
                    }

                    break;
                case OutputActionData.ActionType.RecalibrateGyro:
                    {
                        if (pressed)
                        {
                            if (!actionData.activatedEvent)
                            {
                                BaseReader?.RequestGyroCalibration();
                                actionData.activatedEvent = true;
                            }
                        }
                        else
                        {
                            actionData.activatedEvent = false;
                        }
                    }

                    break;
                default:
                    break;
            }

        }

        public void ActivateCycle(string cycleId,
            OutputActionData.CycleStepAction stepAction)
        {
            if (actionProfile.CycleBindings.TryGetValue(cycleId, out CycleButton testCycle))
            {
                switch (stepAction.stepActionType)
                {
                    case OutputActionData.CycleStepActionType.Forward:
                        {
                            testCycle.MoveNext();
                            testCycle.Prepare(this, true);
                            testCycle.Event(this);
                        }

                        break;
                    case OutputActionData.CycleStepActionType.Backward:
                        {
                            testCycle.MovePrevious();
                            testCycle.Prepare(this, true);
                            testCycle.Event(this);
                        }

                        break;
                    case OutputActionData.CycleStepActionType.MoveToFront:
                        {
                            testCycle.ResetCycle();
                            testCycle.Prepare(this, true);
                            testCycle.Event(this);
                        }

                        break;
                    case OutputActionData.CycleStepActionType.MoveToStep:
                        {
                            testCycle.MoveToStep(stepAction.stepNum);
                            testCycle.Prepare(this, true);
                            testCycle.Event(this);
                        }

                        break;
                    case OutputActionData.CycleStepActionType.MoveToEnd:
                        {
                            testCycle.MoveToEnd();
                            testCycle.Prepare(this, true);
                            testCycle.Event(this);
                        }

                        break;
                    default:
                        break;
                }

                processCycleList.Add(testCycle);
                processCycle = true;
            }
        }

        public virtual void PassVIIPERConnection(nuint serverHandle)
        {
            this.viiperServerHandle = serverHandle;
        }

        public virtual void PassMouseOutputDispatcher(MouseOutputDispatcher dispatcher)
        {
            if (mouseOutputDispatcher != null &&
                !mouseOutputProducerId.Equals(default(MouseOutputProducerId)))
            {
                mouseOutputDispatcher.UnregisterProducer(mouseOutputProducerId);
            }

            mouseOutputDispatcher = dispatcher;
            mouseOutputProducerId = default;
            dispatcherMouseButtonHolds.Clear();
            if (mouseOutputDispatcher != null)
            {
                mouseOutputProducerId = mouseOutputDispatcher.RegisterProducer();
            }
        }

        public virtual void Start(VirtualKBMBase fakerInputHandler, VirtualKBMMapping eventInputMapping)
        {
            this.eventInputHandler = fakerInputHandler;
            this.eventInputMapping = eventInputMapping;

            if (!string.IsNullOrEmpty(profileFile))
            {
                try
                {
                    ChangeProfile(profileFile);
                    actionProfile.ControllerType = baseDevice.DeviceType.ToString();
                }
                catch (JsonException)
                {
                    // Place some log message here eventually
                    // Blank profile will be loaded before exception is rethrown
                }
            }
            else
            {
                UseBlankProfile();
            }
        }

        protected const ushort NS2PRO_STICK_MIN = 0x0000;
        protected const ushort NS2PRO_STICK_CENTER = 0x0800;
        protected const ushort NS2PRO_STICK_MAX = 0x0FFF;

        Xbox360DeviceState xboxState = new Xbox360DeviceState();
        DS4DeviceState ds4State = new DS4DeviceState();
        DSDeviceState dualSenseState = new DSDeviceState();
        NS2ProDeviceState ns2ProState = new NS2ProDeviceState();

        protected void PopulateXbox()
        {
            lock (viiperDeviceLock)
            {
                if (!IsPlausibleViiperDeviceHandle(deviceHandle))
                {
                    deviceHandle = 0;
                    outputControlType = OutputContType.None;
                    viiperBusId = 0;
                    return;
                }

                unchecked
                {
                    xboxState.Buttons = Xbox360Buttons(intermediateState);
                    xboxState.LX = (short)(intermediateState.LX * (intermediateState.LX >= 0 ? X360_STICK_MAX : -X360_STICK_MIN));
                    xboxState.LY = (short)(intermediateState.LY * (intermediateState.LY >= 0 ? X360_STICK_MAX : -X360_STICK_MIN));
                    xboxState.RX = (short)(intermediateState.RX * (intermediateState.RX >= 0 ? X360_STICK_MAX : -X360_STICK_MIN));
                    xboxState.RY = (short)(intermediateState.RY * (intermediateState.RY >= 0 ? X360_STICK_MAX : -X360_STICK_MIN));
                    xboxState.LT = (byte)(intermediateState.LTrigger * 255);
                    xboxState.RT = (byte)(intermediateState.RTrigger * 255);

                    LibVIIPER.SetXbox360DeviceState(deviceHandle, xboxState);
                    if (!loggedFirstVirtualState)
                    {
                        logger.Info($"Submitted first Xbox 360 state. Handle={deviceHandle} Buttons=0x{xboxState.Buttons:X4} LT={xboxState.LT} RT={xboxState.RT}");
                        loggedFirstVirtualState = true;
                    }
                }
            }
        }

        protected void PopulateDualShock4()
        {
            lock (viiperDeviceLock)
            {
                if (!IsPlausibleViiperDeviceHandle(deviceHandle))
                {
                    deviceHandle = 0;
                    outputControlType = OutputContType.None;
                    viiperBusId = 0;
                    return;
                }

                unchecked
                {
                    ds4State.Buttons = DualShock4Buttons(intermediateState, out byte ds4DPad);
                    ds4State.Dpad = ds4DPad;
                }

                ds4State.Sticklx = (sbyte)((intermediateState.LX >= 0 ? (DS4_STICK_MAX - DS4_STICK_MID) : -(DS4_STICK_MIN - DS4_STICK_MID)) * intermediateState.LX);
                ds4State.Stickly = (sbyte)((intermediateState.LY >= 0 ? -(DS4_STICK_MIN - DS4_STICK_MID) : (DS4_STICK_MAX - DS4_STICK_MID)) * -intermediateState.LY);
                ds4State.Stickrx = (sbyte)((intermediateState.RX >= 0 ? (DS4_STICK_MAX - DS4_STICK_MID) : -(DS4_STICK_MIN - DS4_STICK_MID)) * intermediateState.RX);
                ds4State.Stickry = (sbyte)((intermediateState.RY >= 0 ? -(DS4_STICK_MIN - DS4_STICK_MID) : (DS4_STICK_MAX - DS4_STICK_MID)) * -intermediateState.RY);

                ds4State.Triggerl2 = (byte)(intermediateState.LTrigger * 255);
                ds4State.Triggerr2 = (byte)(intermediateState.RTrigger * 255);
                ds4State.Touch1x = ScaleTouchAxis(intermediateState.Touch1XNorm, DS4_TOUCHPAD_MAX_X);
                ds4State.Touch1y = ScaleTouchAxis(intermediateState.Touch1YNorm, DS4_TOUCHPAD_MAX_Y);
                ds4State.Touch1active = (byte)(intermediateState.Touch1Active ? 1 : 0);
                ds4State.Touch2x = ScaleTouchAxis(intermediateState.Touch2XNorm, DS4_TOUCHPAD_MAX_X);
                ds4State.Touch2y = ScaleTouchAxis(intermediateState.Touch2YNorm, DS4_TOUCHPAD_MAX_Y);
                ds4State.Touch2active = (byte)(intermediateState.Touch2Active ? 1 : 0);
                ds4State.Gyrox = VirtualGyro(intermediateState.GyroYaw, ViiperDs4GyroCountsPerDps);
                ds4State.Gyroy = VirtualGyro(intermediateState.GyroPitch, ViiperDs4GyroCountsPerDps);
                ds4State.Gyroz = VirtualGyro(intermediateState.GyroRoll, ViiperDs4GyroCountsPerDps);
                ds4State.Accelx = VirtualAccel(intermediateState.AccelX, ViiperDs4AccelCountsPerMs2);
                ds4State.Accely = VirtualAccel(intermediateState.AccelY, ViiperDs4AccelCountsPerMs2);
                ds4State.Accelz = VirtualAccel(intermediateState.AccelZ, ViiperDs4AccelCountsPerMs2);

                LibVIIPER.SetDS4DeviceState(deviceHandle, ds4State);
                if (!loggedFirstVirtualState)
                {
                    logger.Info($"Submitted first DS4 state. Handle={deviceHandle} Buttons=0x{ds4State.Buttons:X4} L2={ds4State.Triggerl2} R2={ds4State.Triggerr2}");
                    loggedFirstVirtualState = true;
                }
            }

            intermediateState.PacketCounter = intermediateState.PacketCounter + 1;
        }

        protected void PopulateDualSense()
        {
            lock (viiperDeviceLock)
            {
                if (!IsPlausibleViiperDeviceHandle(deviceHandle))
                {
                    deviceHandle = 0;
                    outputControlType = OutputContType.None;
                    viiperBusId = 0;
                    return;
                }

                unchecked
                {
                    dualSenseState.Buttons = DualSenseButtons(intermediateState, outputControlType == OutputContType.DualSenseEdge, out byte dualSenseDPad);
                    dualSenseState.DPad = dualSenseDPad;
                }

                dualSenseState.LX = (sbyte)((intermediateState.LX >= 0 ? (DS4_STICK_MAX - DS4_STICK_MID) : -(DS4_STICK_MIN - DS4_STICK_MID)) * intermediateState.LX);
                dualSenseState.LY = (sbyte)((intermediateState.LY >= 0 ? -(DS4_STICK_MIN - DS4_STICK_MID) : (DS4_STICK_MAX - DS4_STICK_MID)) * -intermediateState.LY);
                dualSenseState.RX = (sbyte)((intermediateState.RX >= 0 ? (DS4_STICK_MAX - DS4_STICK_MID) : -(DS4_STICK_MIN - DS4_STICK_MID)) * intermediateState.RX);
                dualSenseState.RY = (sbyte)((intermediateState.RY >= 0 ? -(DS4_STICK_MIN - DS4_STICK_MID) : (DS4_STICK_MAX - DS4_STICK_MID)) * -intermediateState.RY);

                dualSenseState.L2 = (byte)(intermediateState.LTrigger * 255);
                dualSenseState.R2 = (byte)(intermediateState.RTrigger * 255);
                dualSenseState.Touch1X = ScaleTouchAxis(intermediateState.Touch1XNorm, DUALSENSE_TOUCHPAD_MAX_X);
                dualSenseState.Touch1Y = ScaleTouchAxis(intermediateState.Touch1YNorm, DUALSENSE_TOUCHPAD_MAX_Y);
                dualSenseState.Touch1Active = (byte)(intermediateState.Touch1Active ? 1 : 0);
                dualSenseState.Touch2X = ScaleTouchAxis(intermediateState.Touch2XNorm, DUALSENSE_TOUCHPAD_MAX_X);
                dualSenseState.Touch2Y = ScaleTouchAxis(intermediateState.Touch2YNorm, DUALSENSE_TOUCHPAD_MAX_Y);
                dualSenseState.Touch2Active = (byte)(intermediateState.Touch2Active ? 1 : 0);

                dualSenseState.GyroX = VirtualGyro(intermediateState.GyroYaw, ViiperDualSenseGyroCountsPerDps);
                dualSenseState.GyroY = VirtualGyro(intermediateState.GyroPitch, ViiperDualSenseGyroCountsPerDps);
                dualSenseState.GyroZ = VirtualGyro(intermediateState.GyroRoll, ViiperDualSenseGyroCountsPerDps);
                dualSenseState.AccelX = VirtualAccel(intermediateState.AccelX, ViiperDualSenseAccelCountsPerMs2);
                dualSenseState.AccelY = VirtualAccel(intermediateState.AccelY, ViiperDualSenseAccelCountsPerMs2);
                dualSenseState.AccelZ = VirtualAccel(intermediateState.AccelZ, ViiperDualSenseAccelCountsPerMs2);

                LibVIIPER.SetDualSenseDeviceState(deviceHandle, dualSenseState);
                if (!loggedFirstVirtualState)
                {
                    logger.Info($"Submitted first DualSense state. Handle={deviceHandle} Buttons=0x{dualSenseState.Buttons:X8} L2={dualSenseState.L2} R2={dualSenseState.R2}");
                    loggedFirstVirtualState = true;
                }
            }

            intermediateState.PacketCounter = intermediateState.PacketCounter + 1;
        }

        protected void PopulateSwitchPro2()
        {
            lock (viiperDeviceLock)
            {
                if (!IsPlausibleViiperDeviceHandle(deviceHandle))
                {
                    deviceHandle = 0;
                    outputControlType = OutputContType.None;
                    viiperBusId = 0;
                    return;
                }

                unchecked
                {
                    ns2ProState.Buttons = SwitchPro2Buttons(intermediateState);
                }

                ns2ProState.LX = ScaleSwitchPro2StickAxis(intermediateState.LX);
                ns2ProState.LY = ScaleSwitchPro2StickAxis(-intermediateState.LY);
                ns2ProState.RX = ScaleSwitchPro2StickAxis(intermediateState.RX);
                ns2ProState.RY = ScaleSwitchPro2StickAxis(-intermediateState.RY);
                ns2ProState.GyroX = intermediateState.GyroYaw;
                ns2ProState.GyroY = intermediateState.GyroPitch;
                ns2ProState.GyroZ = intermediateState.GyroRoll;
                ns2ProState.AccelX = intermediateState.AccelX;
                ns2ProState.AccelY = intermediateState.AccelY;
                ns2ProState.AccelZ = intermediateState.AccelZ;

                LibVIIPER.SetNS2ProDeviceState(deviceHandle, ns2ProState);
                if (!loggedFirstVirtualState)
                {
                    logger.Info($"Submitted first Switch 2 Pro state. Handle={deviceHandle} Buttons=0x{ns2ProState.Buttons:X8}");
                    loggedFirstVirtualState = true;
                }
            }
        }

        // ---- the logical virtual pad state to each controller type's buttons --------------------------------
        //
        // IntermediateState holds logical controls (south, east, west and north face buttons, start, select,
        // mode, ...), so one binding reaches the same control on every virtual controller type: east is B on an
        // Xbox 360, Circle on a DualShock 4 or DualSense Edge and A on a Switch Pro Controller 2. A control a type
        // does not have (the touchpad click on Xbox 360 and Switch Pro Controller 2, the Edge buttons on a plain
        // DualShock 4) is dropped, never sent to another control.

        // ---- motion in each virtual controller's units ----------------------------------------------------------
        //
        // The virtual pad state holds motion in the app's own units, in the DualShock 4's axes
        // (GyroMotionAxisAdapter.ToDualShock4OutputSpace): 16 counts per degree a second
        // (UniversalMapper.LegacyGyroUnitsPerDegreePerSecond) and 16384 counts per g. VIIPER's devices take other
        // fixed-point units (VIIPER docs/devices and device/*/const.go): the DualShock 4 16 counts per degree a
        // second and 512 per m/s2, the DualSense 16.384 and 835.07. Sending the app's counts as they were made the
        // passed-through acceleration 3.26 times too large on a virtual DualShock 4 and twice on a DualSense. The
        // Switch Pro Controller 2 takes raw report values whose scale VIIPER does not define, so it gets the app's
        // counts unchanged (not verified).
        internal const double AppGyroCountsPerDps = 16.0;
        internal const double AppAccelCountsPerG = 16384.0;
        internal const double StandardGravity = 9.80665;
        internal const double ViiperDs4GyroCountsPerDps = 16.0;
        internal const double ViiperDs4AccelCountsPerMs2 = 512.0;
        internal const double ViiperDualSenseGyroCountsPerDps = 16.384;
        internal const double ViiperDualSenseAccelCountsPerMs2 = 835.07;

        internal static short VirtualGyro(short appCounts, double countsPerDps)
        {
            return (short)Math.Clamp(Math.Round(appCounts / AppGyroCountsPerDps * countsPerDps), short.MinValue, short.MaxValue);
        }

        internal static short VirtualAccel(short appCounts, double countsPerMs2)
        {
            return (short)Math.Clamp(Math.Round(appCounts / AppAccelCountsPerG * StandardGravity * countsPerMs2), short.MinValue, short.MaxValue);
        }

        internal static ushort Xbox360Buttons(IntermediateState state)
        {
            unchecked
            {
                ushort buttons = 0;
                if (state.BtnSouth) buttons |= Xbox360Button.A;
                if (state.BtnEast) buttons |= Xbox360Button.B;
                if (state.BtnWest) buttons |= Xbox360Button.X;
                if (state.BtnNorth) buttons |= Xbox360Button.Y;
                if (state.BtnStart) buttons |= Xbox360Button.Start;
                if (state.BtnSelect) buttons |= Xbox360Button.Back;
                if (state.BtnLShoulder) buttons |= Xbox360Button.LeftShoulder;
                if (state.BtnRShoulder) buttons |= Xbox360Button.RightShoulder;
                if (state.BtnMode) buttons |= Xbox360Button.Guide;

                if (state.BtnThumbL) buttons |= Xbox360Button.LeftThumb;
                if (state.BtnThumbR) buttons |= Xbox360Button.RightThumb;

                if (state.DpadUp) buttons |= Xbox360Button.Up;
                if (state.DpadDown) buttons |= Xbox360Button.Down;
                if (state.DpadLeft) buttons |= Xbox360Button.Left;
                if (state.DpadRight) buttons |= Xbox360Button.Right;
                return buttons;
            }
        }

        internal static ushort DualShock4Buttons(IntermediateState state, out byte dpadOut)
        {
            unchecked
            {
                ushort buttons = 0;
                VIIPERDPadDir dpad = 0;
                if (state.BtnSouth) buttons |= DS4Button.Cross;
                if (state.BtnEast) buttons |= DS4Button.Circle;
                if (state.BtnWest) buttons |= DS4Button.Square;
                if (state.BtnNorth) buttons |= DS4Button.Triangle;
                if (state.BtnStart) buttons |= DS4Button.Options;
                if (state.BtnSelect) buttons |= DS4Button.Share;

                if (state.BtnLShoulder) buttons |= DS4Button.ShoulderLeft;
                if (state.BtnRShoulder) buttons |= DS4Button.ShoulderRight;
                if (state.LTrigger > 0) buttons |= DS4Button.TriggerLeft;
                if (state.RTrigger > 0) buttons |= DS4Button.TriggerRight;

                if (state.BtnThumbL) buttons |= DS4Button.ThumbLeft;
                if (state.BtnThumbR) buttons |= DS4Button.ThumbRight;

                if (state.DpadUp && state.DpadRight) dpad = VIIPERDPadDir.PadUp | VIIPERDPadDir.PadRight;
                else if (state.DpadUp && state.DpadLeft) dpad = VIIPERDPadDir.PadUp | VIIPERDPadDir.PadLeft;
                else if (state.DpadUp) dpad = VIIPERDPadDir.PadUp;
                else if (state.DpadRight && state.DpadDown) dpad = VIIPERDPadDir.PadDown | VIIPERDPadDir.PadRight;
                else if (state.DpadRight) dpad = VIIPERDPadDir.PadRight;
                else if (state.DpadDown && state.DpadLeft) dpad = VIIPERDPadDir.PadDown | VIIPERDPadDir.PadLeft;
                else if (state.DpadDown) dpad = VIIPERDPadDir.PadDown;
                else if (state.DpadLeft) dpad = VIIPERDPadDir.PadLeft;

                if (state.BtnMode) buttons |= DS4Button.Ps;
                if (state.BtnTouchClick) buttons |= DS4Button.Touchpad;

                dpadOut = (byte)dpad;
                return buttons;
            }
        }

        internal static uint DualSenseButtons(IntermediateState state, bool edge, out byte dpadOut)
        {
            unchecked
            {
                uint buttons = 0;
                VIIPERDPadDir dpad = 0;
                if (state.BtnSouth) buttons |= DualSenseButton.Cross;
                if (state.BtnEast) buttons |= DualSenseButton.Circle;
                if (state.BtnWest) buttons |= DualSenseButton.Square;
                if (state.BtnNorth) buttons |= DualSenseButton.Triangle;
                if (state.BtnStart) buttons |= DualSenseButton.Options;
                if (state.BtnSelect) buttons |= DualSenseButton.Create;

                if (state.BtnLShoulder) buttons |= DualSenseButton.ShoulderLeft;
                if (state.BtnRShoulder) buttons |= DualSenseButton.ShoulderRight;
                if (state.LTrigger > 0) buttons |= DualSenseButton.TriggerLeft;
                if (state.RTrigger > 0) buttons |= DualSenseButton.TriggerRight;

                if (state.BtnThumbL) buttons |= DualSenseButton.ThumbLeft;
                if (state.BtnThumbR) buttons |= DualSenseButton.ThumbRight;

                if (state.DpadUp && state.DpadRight) dpad = VIIPERDPadDir.PadUp | VIIPERDPadDir.PadRight;
                else if (state.DpadUp && state.DpadLeft) dpad = VIIPERDPadDir.PadUp | VIIPERDPadDir.PadLeft;
                else if (state.DpadUp) dpad = VIIPERDPadDir.PadUp;
                else if (state.DpadRight && state.DpadDown) dpad = VIIPERDPadDir.PadDown | VIIPERDPadDir.PadRight;
                else if (state.DpadRight) dpad = VIIPERDPadDir.PadRight;
                else if (state.DpadDown && state.DpadLeft) dpad = VIIPERDPadDir.PadDown | VIIPERDPadDir.PadLeft;
                else if (state.DpadDown) dpad = VIIPERDPadDir.PadDown;
                else if (state.DpadLeft) dpad = VIIPERDPadDir.PadLeft;

                if (state.BtnMode) buttons |= DualSenseButton.Ps;
                if (state.BtnTouchClick) buttons |= DualSenseButton.Touchpad;
                if (edge)
                {
                    if (state.BtnMode2) buttons |= DualSenseButton.LFn;
                    if (state.BtnMode3) buttons |= DualSenseButton.RFn;
                    if (state.BtnLGrip) buttons |= DualSenseButton.L4;
                    if (state.BtnRGrip) buttons |= DualSenseButton.R4;
                }

                dpadOut = (byte)dpad;
                return buttons;
            }
        }

        internal static uint SwitchPro2Buttons(IntermediateState state)
        {
            unchecked
            {
                uint buttons = 0;
                if (state.BtnSouth) buttons |= NS2ProButton.B;
                if (state.BtnEast) buttons |= NS2ProButton.A;
                if (state.BtnWest) buttons |= NS2ProButton.Y;
                if (state.BtnNorth) buttons |= NS2ProButton.X;
                if (state.BtnLShoulder) buttons |= NS2ProButton.L;
                if (state.BtnRShoulder) buttons |= NS2ProButton.R;
                if (state.LTrigger > 0) buttons |= NS2ProButton.ZL;
                if (state.RTrigger > 0) buttons |= NS2ProButton.ZR;
                if (state.BtnStart) buttons |= NS2ProButton.Plus;
                if (state.BtnSelect) buttons |= NS2ProButton.Minus;
                if (state.BtnThumbL) buttons |= NS2ProButton.LeftStick;
                if (state.BtnThumbR) buttons |= NS2ProButton.RightStick;
                if (state.DpadDown) buttons |= NS2ProButton.Down;
                if (state.DpadRight) buttons |= NS2ProButton.Right;
                if (state.DpadLeft) buttons |= NS2ProButton.Left;
                if (state.DpadUp) buttons |= NS2ProButton.Up;
                if (state.BtnMode) buttons |= NS2ProButton.Home;
                if (state.BtnCapture) buttons |= NS2ProButton.Capture;
                if (state.BtnLGrip) buttons |= NS2ProButton.GL;
                if (state.BtnRGrip) buttons |= NS2ProButton.GR;
                if (state.BtnMode2) buttons |= NS2ProButton.C;
                if (state.BtnMode3) buttons |= NS2ProButton.Headset;
                return buttons;
            }
        }

        protected static ushort ScaleSwitchPro2StickAxis(double value)
        {
            value = Math.Clamp(value, -1.0, 1.0);
            double scaled = NS2PRO_STICK_CENTER +
                (value * (value >= 0.0
                    ? (NS2PRO_STICK_MAX - NS2PRO_STICK_CENTER)
                    : (NS2PRO_STICK_CENTER - NS2PRO_STICK_MIN)));
            return (ushort)Math.Clamp((int)Math.Round(scaled), NS2PRO_STICK_MIN, NS2PRO_STICK_MAX);
        }

        protected static double ApproximateNS2ProRumbleRatio(NS2ProOutputState output, bool leftSide)
        {
            byte[] data = leftSide ? output.LeftRumble : output.RightRumble;
            if (data == null || data.Length == 0)
            {
                return 0.0;
            }

            byte peak = 0;
            for (int i = 0; i < data.Length; i++)
            {
                if (data[i] > peak)
                {
                    peak = data[i];
                }
            }

            return peak / 255.0;
        }

        private readonly GyroMotionGravity motionGravity = new GyroMotionGravity();

        // No explicit reset call needed: on a genuine physical disconnect,
        // UniversalMappingRuntime disposes the stale UniversalMapperSession
        // entirely and constructs a brand new one (and this field) when the
        // controller is re-enumerated, so motionGravity already starts
        // clean. No existing per-device gyro state (including
        // GyroCalibration, whose own reset only fires once per reader thread
        // on its first packet) is reset on any reconnect path either, so
        // there is no existing hook to mirror here.
        public void PopulateStateGyro(ref GyroEventFrame frame)
        {
            WriteMotionState(ref frame);
            UpdateMotionGravity(ref frame);
        }

        // The motion sensors into the virtual pad state (motion passthrough).
        public void WriteMotionState(ref GyroEventFrame frame)
        {
            GyroMotionAxisAdapter.ToDualShock4OutputSpace(GyroSensorConventionDeviceType,
                frame.GyroYaw, frame.GyroPitch, frame.GyroRoll,
                frame.AccelX, frame.AccelY, frame.AccelZ,
                out intermediateState.GyroYaw, out intermediateState.GyroPitch, out intermediateState.GyroRoll,
                out intermediateState.AccelX, out intermediateState.AccelY, out intermediateState.AccelZ);

            // Sensor motion is the only virtual pad output that changes without a
            // button, stick or trigger moving, and the report is submitted solely
            // on the dirty flag. Without this, a profile whose only gamepad-bound
            // output is gyro never submits a single report: the device enumerates
            // but streams a permanently neutral state. Physical pads report on
            // every packet regardless, so mark the state dirty here too.
            intermediateState.Dirty = true;
            motionPassedThrough = true;
        }

        // The gravity estimate the gyro spaces use, every poll whatever the gyro action does.
        public void UpdateMotionGravity(ref GyroEventFrame frame)
        {

            // Keep the gravity estimate warm every tick, regardless of whether any
            // gyro action is currently active. JSM does the same: ProcessMotion runs
            // unconditionally in the poll loop, so gravity is already converged the
            // instant the gyro button is pressed.
            // Each device family reports its sensors in its own convention, so
            // the conversion is selected per family. DeviceType is already the
            // discriminator every mapper subclass overrides.
            GyroMotionAxisAdapter.ToMotionSpace(GyroSensorConventionDeviceType,
                frame.AngGyroYaw, frame.AngGyroPitch, frame.AngGyroRoll,
                frame.AccelXG, frame.AccelYG, frame.AccelZG,
                out double gmGyroX, out double gmGyroY, out double gmGyroZ,
                out double gmAccelX, out double gmAccelY, out double gmAccelZ);

            motionGravity.Update(gmGyroX, gmGyroY, gmGyroZ,
                gmAccelX, gmAccelY, gmAccelZ, frame.timeElapsed);

            frame.GravX = motionGravity.Grav.x;
            frame.GravY = motionGravity.Grav.y;
            frame.GravZ = motionGravity.Grav.z;
            frame.GravValid = motionGravity.HasGravity;
        }

        public void ClearStateGyro()
        {
            intermediateState.GyroYaw = 0;
            intermediateState.GyroPitch = 0;
            intermediateState.GyroRoll = 0;
            intermediateState.AccelX = 0;
            intermediateState.AccelY = 0;
            intermediateState.AccelZ = 0;

            // The virtual pad keeps its last report until a dirty one replaces it: the poll after motion stops
            // being passed through (gyro switched off, another gyro action, a layer or profile change) must
            // send the zeros, or the game keeps seeing the last rotation.
            if (motionPassedThrough)
            {
                intermediateState.Dirty = true;
                motionPassedThrough = false;
            }
        }

        // The last poll passed sensor motion to the virtual pad (PopulateStateGyro).
        private bool motionPassedThrough;

        // ---- JoyShockMapper virtual sticks ---------------------------------------------------------------

        // What drives each virtual stick in JoyShockMapper's way this poll (stick actions with JsmOutput on,
        // the gyro mouse in a stick output mode); written once by FlushJsmVirtualSticks.
        // The raw axes of the physical stick being processed, as the last poll reported them (set by the mapper
        // before a stick action's Prepare). JoyShockMapper keeps them per physical stick (Stick::lastX, lastY).
        internal (int X, int Y) PreviousStickAxes { get; set; }

        // How many held bindings ask for the gyro trackball on each axis (GYRO_TRACKBALL, GYRO_TRACK_X, GYRO_TRACK_Y).
        // The gyro mouse reads them, so the bindings only count and never order against the gyro action.
        private readonly int[] gyroControlHolds = new int[9];
        private readonly long[] gyroControlPressOrder = new long[9];
        private long gyroControlSequence;
        // CALIBRATE_TRIGGERS (MapperUtil.JsmTriggerCalibration): the DualSense trigger calibration, with its prompts.
        public virtual bool TriggerCalibrationActive => false;
        public virtual string TriggerCalibrationMessage => string.Empty;
        public virtual void StartTriggerCalibration()
        {
        }

        public virtual void StopTriggerCalibration()
        {
        }

        // Raised on the mapper's thread when the calibration moved to another prompt, ended or was abandoned; 'completed' says it ended with a result.
        public event EventHandler<TriggerCalibrationEventArgs> TriggerCalibrationChanged;
        protected void RaiseTriggerCalibrationChanged(TriggerCalibrationEventArgs args) => TriggerCalibrationChanged?.Invoke(this, args);

        // SET_MOTION_STICK_NEUTRAL: the next poll's gravity becomes the motion stick's flat.
        public virtual void RequestMotionStickNeutral()
        {
        }

        private bool GyroControlHeld(OutputActionData.GyroControlCode code) => gyroControlHolds[(int)code] > 0;
        public bool GyroTrackballXHeld => GyroControlHeld(OutputActionData.GyroControlCode.Trackball) || GyroControlHeld(OutputActionData.GyroControlCode.TrackX);
        public bool GyroTrackballYHeld => GyroControlHeld(OutputActionData.GyroControlCode.Trackball) || GyroControlHeld(OutputActionData.GyroControlCode.TrackY);
        // GYRO_INV_X, GYRO_INV_Y and GYRO_INVERT: a held binding flips the gyro on its axes.
        public bool GyroInvertXHeld => GyroControlHeld(OutputActionData.GyroControlCode.Invert) || GyroControlHeld(OutputActionData.GyroControlCode.InvertX);
        public bool GyroInvertYHeld => GyroControlHeld(OutputActionData.GyroControlCode.Invert) || GyroControlHeld(OutputActionData.GyroControlCode.InvertY);
        // GYRO_ON and GYRO_OFF as bindings: the one pressed last wins, as in JoyShockMapper's gyro action queue.
        public bool? GyroForcedState
        {
            get
            {
                bool on = GyroControlHeld(OutputActionData.GyroControlCode.On);
                bool off = GyroControlHeld(OutputActionData.GyroControlCode.Off);
                if (on && off) return gyroControlPressOrder[(int)OutputActionData.GyroControlCode.On] > gyroControlPressOrder[(int)OutputActionData.GyroControlCode.Off];
                if (on) return true;
                if (off) return false;
                return null;
            }
        }

        private readonly JsmVirtualStickMixer jsmVirtualSticks = new JsmVirtualStickMixer();
        public JsmVirtualStickMixer JsmVirtualSticks => jsmVirtualSticks;

        protected readonly OutputActionData jsmLeftStickOutput = new OutputActionData(OutputActionData.ActionType.GamepadControl, StickActionCodes.LS);
        protected readonly OutputActionData jsmRightStickOutput = new OutputActionData(OutputActionData.ActionType.GamepadControl, StickActionCodes.RS);
        private Action<StickActionCodes, double, double> jsmVirtualStickWriter;

        // After every action of the poll has run, before the gamepad report is built.
        protected void FlushJsmVirtualSticks()
        {
            if (!jsmVirtualSticks.HasContributions) return;
            jsmVirtualStickWriter = jsmVirtualStickWriter ?? ((stick, x, y) =>
                GamepadFromStickInput(stick == StickActionCodes.LS ? jsmLeftStickOutput : jsmRightStickOutput, x, y, force: true));
            jsmVirtualSticks.Flush(actionProfile?.OutputGamepadSettings?.VirtualSticks, jsmVirtualStickWriter);
        }

        // ---- touchpad passthrough ------------------------------------------------------------------------

        // The contacts a touchpad passthrough action sends to the virtual pad's touchpad, kept from poll to poll
        // so a lifted finger is sent once as lifted and never left down on the virtual pad.
        private readonly VirtualTouchPassthrough touchPassthrough = new VirtualTouchPassthrough();
        internal VirtualTouchPassthrough TouchPassthrough => touchPassthrough;

        // After the touch surfaces of the poll have run.
        protected void FlushTouchPassthrough()
        {
            if (!touchPassthrough.EndFrame(out VirtualTouchPassthrough.Contact first, out VirtualTouchPassthrough.Contact second, out bool changed))
            {
                return;
            }

            SetVirtualTouchContact1(first.X, first.Y, first.Active);
            SetVirtualTouchContact2(second.X, second.Y, second.Active);
            if (changed || first.Active || second.Active)
            {
                intermediateState.Dirty = true;
            }
        }

        public void ProcessActionSetLayerChecks()
        {
            if (queuedActionSet != -1)
            {
                actionProfile.SwitchSets(queuedActionSet, this);

                // Switch to possible new ActionLayer before engaging new actions
                if (queuedActionLayer != -1 &&
                    actionProfile.CurrentActionSet.CurrentActionLayer.Index != queuedActionLayer)
                {
                    if (switchQueuedActionLayer)
                    {
                        actionProfile.CurrentActionSet.SwitchActionLayer(this, queuedActionLayer);
                    }
                    else if (applyQueuedActionLayer)
                    {
                        actionProfile.CurrentActionSet.AddActionLayer(this, queuedActionLayer);
                    }
                    else if (!applyQueuedActionLayer)
                    {
                        int tempIndex = queuedActionLayer;
                        actionProfile.CurrentActionSet.RemovePartialActionLayer(this, tempIndex);
                    }

                    queuedActionLayer = -1;
                    applyQueuedActionLayer = false;
                    switchQueuedActionLayer = false;
                }

                // Put new actions into an active state
                queuedActionSet = -1;
            }
            // Check if only an ActionLayer change is happening
            else if (queuedActionLayer != -1)
            {
                if (switchQueuedActionLayer)
                {
                    actionProfile.CurrentActionSet.SwitchActionLayer(this, queuedActionLayer);
                }
                else if (applyQueuedActionLayer)
                {
                    actionProfile.CurrentActionSet.AddActionLayer(this, queuedActionLayer);
                }
                else if (!applyQueuedActionLayer)
                {
                    int tempIndex = queuedActionLayer;
                    actionProfile.CurrentActionSet.RemovePartialActionLayer(this, tempIndex);
                }


                // Put new actions into an active state
                queuedActionLayer = EMPTY_QUEUED_ACTION_LAYER;
                applyQueuedActionLayer = false;
                switchQueuedActionLayer = false;

            }
        }

        public virtual void ProcessSyncEvents()
        {
            // Advance any pending flick turns to completion independent of button state
            for (int i = pendingFlicks.Count - 1; i >= 0; i--)
            {
                PendingFlick flick = pendingFlicks[i];
                flick.elapsed += currentLatency;
                bool done = flick.elapsed >= flick.duration;
                double progress = done ? 1.0 : flick.elapsed / flick.duration;
                double rawDelta = (progress - flick.lastProgress) * flick.totalCounts;
                flick.lastProgress = progress;

                // Accumulate sub-integer counts in the flick itself; only write whole counts to
                // mouseX so accuracy is never affected by remainderCutoff or mouseXRemainder resets
                double toSend = rawDelta + flick.subCountCarry;
                int intToSend = (int)toSend;
                flick.subCountCarry = toSend - intToSend;

                if (done)
                {
                    // Round the residual sub-count on the final tick rather than discarding it
                    if (Math.Abs(flick.subCountCarry) >= 0.5)
                        intToSend += Math.Sign(flick.subCountCarry);
                    pendingFlicks.RemoveAt(i);
                }
                else
                {
                    pendingFlicks[i] = flick;
                }

                if (intToSend != 0)
                {
                    mouseX += intToSend;
                    mouseSync = true;
                }
            }

            if (mouseSync)
            {
                RelativeRouteMouseState otherState = GetRouteMouseState(MouseOutputRoute.Other);
                otherState.X += mouseX;
                otherState.Y += mouseY;
                otherState.XRemainder = mouseXRemainder;
                otherState.YRemainder = mouseYRemainder;
                otherState.Sync = true;
                FlushRelativeRoute(MouseOutputRoute.Other, otherState);
                mouseX = mouseY = 0.0;
                mouseXRemainder = mouseYRemainder = 0.0;
                mouseSync = false;
            }
            else if (!mouseEventFired)
            {
                mouseXRemainder = mouseYRemainder = 0.0;
            }

            foreach ((MouseOutputRoute route, RelativeRouteMouseState state) in routeMouseStates)
            {
                if (!relativeMouseLocked)
                {
                    state.X += state.LockableX;
                    state.Y += state.LockableY;
                }

                state.LockableX = state.LockableY = 0.0;

                if (route == MouseOutputRoute.Other)
                {
                    continue;
                }

                if (state.Sync)
                {
                    FlushRelativeRoute(route, state);
                }

                if (state.WheelSync)
                {
                    if (mouseOutputDispatcher != null)
                    {
                        mouseOutputDispatcher.QueueWheel(mouseOutputProducerId, route,
                            state.WheelY * eventInputMapping.WHEEL_TICK_BASE,
                            state.WheelX * eventInputMapping.WHEEL_TICK_BASE);
                    }
                    else
                    {
                        eventInputHandler.PerformMouseWheelEvent(state.WheelY * eventInputMapping.WHEEL_TICK_BASE,
                            state.WheelX * eventInputMapping.WHEEL_TICK_BASE);
                    }

                    state.WheelX = state.WheelY = 0;
                    state.WheelSync = false;
                }
            }

            mouseEventFired = false;
            relativeMouseLocked = false;

            if (absMouseSync)
            {
                double outX = absMouseX, outY = absMouseY;
                if (mouseOutputDispatcher != null)
                {
                    mouseOutputDispatcher.QueueAbsolute(mouseOutputProducerId, outX, outY);
                }
                else
                {
                    eventInputHandler.MoveAbsoluteMouse(outX, outY);
                }
                absMouseSync = false;
            }

            if (mouseWheelSync)
            {
                if (mouseOutputDispatcher != null)
                {
                    mouseOutputDispatcher.QueueWheel(mouseOutputProducerId, MouseOutputRoute.Gyro,
                        mouseWheelY * eventInputMapping.WHEEL_TICK_BASE,
                        mouseWheelX * eventInputMapping.WHEEL_TICK_BASE);
                }
                else
                {
                    eventInputHandler.PerformMouseWheelEvent(vertical: mouseWheelY * eventInputMapping.WHEEL_TICK_BASE,
                        horizontal: mouseWheelX * eventInputMapping.WHEEL_TICK_BASE);
                }
                mouseWheelX = mouseWheelY = 0;
                mouseWheelSync = false;
            }

            SyncMouseButtons();

            SyncKeyboard();
            mouseOutputDispatcher?.FlushProducer(mouseOutputProducerId, flushSharedFakerInput: false);
            eventInputHandler.Sync();

            // Whether this poll sends a virtual pad report (the report is built from the dirty state, which is then cleared).
            LastPollSentGamepadReport = gamepadSync && intermediateState.Dirty;
            if (gamepadSync && intermediateState.Dirty)
            {
                {
                    if (outputControlType == OutputContType.Xbox360)
                    {
                        PopulateXbox();
                    }
                    else if (outputControlType == OutputContType.DualShock4)
                    {
                        PopulateDualShock4();
                    }
                    else if (outputControlType == OutputContType.DualSense ||
                        outputControlType == OutputContType.DualSenseEdge)
                    {
                        PopulateDualSense();
                    }
                    else if (outputControlType == OutputContType.SwitchPro2)
                    {
                        PopulateSwitchPro2();
                    }
                }

                intermediateState.Dirty = false;
                intermediateState.LSDirty = intermediateState.RSDirty = false;
                gamepadSync = false;
            }
        }

        public void ProcessQueuedActions()
        {
            // Check for any waiting events and call them in this thread
            if (hasInputEvts)
            {
                using (WriteLocker locker = new WriteLocker(eventQueueLocker))
                {
                    Action tempAct = null;
                    for (int actInd = 0, actLen = eventQueue.Count;
                        actInd < actLen; actInd++)
                    {
                        tempAct = eventQueue.Dequeue();
                        tempAct.Invoke();
                    }

                    hasInputEvts = false;
                }
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void ProcessCycleChecks()
        {
            if (processCycle)
            {
                foreach (CycleButton btn in processCycleList)
                {
                    btn.Prepare(this, false);
                    btn.Event(this);
                }

                processCycle = false;
                processCycleList.Clear();
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void ProcessReleaseEvents()
        {
            if (pendingReleaseFuns.Count > 0)
            {
                ActionFuncEnumerator activeFuncEnumerator =
                    new ActionFuncEnumerator(pendingReleaseFuns);
                int ind = 0;
                while (activeFuncEnumerator.MoveNext())
                {
                    ActionFunc actionFunc = activeFuncEnumerator.Current;
                    actionFunc.Event(this, MapAction.trueStateData);
                    if (!actionFunc.active)
                    {
                        removePendingCandidates.Add(ind);
                    }

                    ind++;
                }

                if (removePendingCandidates.Count > 0)
                {
                    removePendingCandidates.Reverse();
                    foreach (int index in removePendingCandidates)
                    {
                        pendingReleaseFuns.RemoveAt(index);
                    }

                    removePendingCandidates.Clear();
                }
            }
        }

        // Force-releases any Release Press-style outputs still mid-pulse (pressed, waiting
        // on their End Delay) so nothing is left stuck down. Called on shutdown/disconnect,
        // where no further mapper ticks will occur to let ProcessReleaseEvents finish them
        // naturally.
        public void ReleaseAllPendingReleaseFuns()
        {
            if (pendingReleaseFuns.Count > 0)
            {
                foreach (ActionFunc actionFunc in pendingReleaseFuns)
                {
                    actionFunc.Release(this);
                }

                pendingReleaseFuns.Clear();
            }
        }

        /// <summary>
        /// Add Action to a list of Actions to call at the end of mapping routine.
        /// Action will be called in input thread
        /// </summary>
        /// <param name="tempAct">Action to enqueue to Queue</param>
        public void QueueEvent(Action tempAct)
        {
            using (WriteLocker locker = new WriteLocker(eventQueueLocker))
            {
                eventQueue.Enqueue(tempAct);
                hasInputEvts = true;
            }
        }

        /// <summary>
        /// Wait for mapping routine to be finished and then call passed Action.
        /// Action will run in called thread
        /// </summary>
        /// <param name="tempAct">Action to call when mapping routine is not running.</param>
        // The activation buttons this mapper can report through IsButtonActive.
        protected virtual IReadOnlyList<JoypadActionCodes> PressClockCodes => Array.Empty<JoypadActionCodes>();

        // Records when each activation button went down (ButtonPressClock). Called once a
        // report, before the buttons are processed.
        protected void SamplePressClock()
        {
            actionProfile?.PressClock.Sample(this, PressClockCodes);
        }

        // How long an activation button has been held in this report.
        public bool TryGetButtonPressAgeMs(JoypadActionCodes code, out long milliseconds)
        {
            milliseconds = 0;
            return actionProfile != null && actionProfile.PressClock.TryGetPressAge(code, out milliseconds);
        }

        public void ProcessMappingChangeAction(Action tempAct)
        {

            // BaseReader is null for mappers with no live device reader to halt
            // (e.g. UniversalActionContentEditorSession's offline UniversalMapper) -
            // there is no reporting thread to pause, so just run the action directly.
            if (BaseReader != null)
            {
                BaseReader.HaltReportingRunAction(tempAct);
            }
            else
            {
                tempAct?.Invoke();
            }

            if (suppressProfileDirtyTracking == 0)
            {
                ProfileEditCommitted?.Invoke(this, EventArgs.Empty);
            }
        }

        public abstract void EstablishForceFeedback();

        public abstract bool IsButtonActive(JoypadActionCodes code);
        public abstract bool IsButtonsActiveDraft(IEnumerable<JoypadActionCodes> codes,
            bool andEval = true);

        public virtual void GamepadFromButtonInput(OutputActionData data, bool pressed)
        {
            data.activatedEvent = true;

            switch (data.JoypadCode)
            {
                case JoypadActionCodes.AxisLX:
                    intermediateState.LX = pressed ? (data.Negative ? -1.0 : 1.0) : 0.0;
                    intermediateState.Dirty = true;
                    break;
                case JoypadActionCodes.AxisLY:
                    intermediateState.LY = pressed ? (data.Negative ? -1.0 : 1.0) : 0.0;
                    intermediateState.Dirty = true;
                    break;
                case JoypadActionCodes.AxisRX:
                    intermediateState.RX = pressed ? (data.Negative ? -1.0 : 1.0) : 0.0;
                    intermediateState.Dirty = true;
                    break;
                case JoypadActionCodes.AxisRY:
                    intermediateState.RY = pressed ? (data.Negative ? -1.0 : 1.0) : 0.0;
                    intermediateState.Dirty = true;
                    break;
                case JoypadActionCodes.AxisLTrigger:
                    intermediateState.LTrigger = pressed ? 1.0 : 0.0;
                    intermediateState.Dirty = true;
                    break;
                case JoypadActionCodes.AxisRTrigger:
                    intermediateState.RTrigger = pressed ? 1.0 : 0.0;
                    intermediateState.Dirty = true;
                    break;

                case JoypadActionCodes.AxisLXNeg:
                    intermediateState.LX = pressed ? -1.0 : 0.0;
                    intermediateState.Dirty = true;
                    break;
                case JoypadActionCodes.AxisLXPos:
                    intermediateState.LX = pressed ? 1.0 : 0.0;
                    intermediateState.Dirty = true;
                    break;

                case JoypadActionCodes.AxisLYNeg:
                    intermediateState.LY = pressed ? -1.0 : 0.0;
                    intermediateState.Dirty = true;
                    break;
                case JoypadActionCodes.AxisLYPos:
                    intermediateState.LY = pressed ? 1.0 : 0.0;
                    intermediateState.Dirty = true;
                    break;

                case JoypadActionCodes.AxisRXNeg:
                    intermediateState.RX = pressed ? -1.0 : 0.0;
                    intermediateState.Dirty = true;
                    break;
                case JoypadActionCodes.AxisRXPos:
                    intermediateState.RX = pressed ? 1.0 : 0.0;
                    intermediateState.Dirty = true;
                    break;

                case JoypadActionCodes.AxisRYNeg:
                    intermediateState.RY = pressed ? -1.0 : 0.0;
                    intermediateState.Dirty = true;
                    break;
                case JoypadActionCodes.AxisRYPos:
                    intermediateState.RY = pressed ? 1.0 : 0.0;
                    intermediateState.Dirty = true;
                    break;

                case JoypadActionCodes.BtnDPadUp:
                    intermediateState.DpadUp = pressed;
                    intermediateState.Dirty = true;
                    break;
                case JoypadActionCodes.BtnDPadDown:
                    intermediateState.DpadDown = pressed;
                    intermediateState.Dirty = true;
                    break;
                case JoypadActionCodes.BtnDPadLeft:
                    intermediateState.DpadLeft = pressed;
                    intermediateState.Dirty = true;
                    break;
                case JoypadActionCodes.BtnDPadRight:
                    intermediateState.DpadRight = pressed;
                    intermediateState.Dirty = true;
                    break;

                case JoypadActionCodes.BtnNorth:
                    intermediateState.BtnNorth = pressed;
                    intermediateState.Dirty = true;
                    break;
                case JoypadActionCodes.BtnEast:
                    intermediateState.BtnEast = pressed;
                    intermediateState.Dirty = true;
                    break;
                case JoypadActionCodes.BtnSouth:
                    intermediateState.BtnSouth = pressed;
                    intermediateState.Dirty = true;
                    break;
                case JoypadActionCodes.BtnWest:
                    intermediateState.BtnWest = pressed;
                    intermediateState.Dirty = true;
                    break;
                case JoypadActionCodes.BtnMode:
                    intermediateState.BtnMode = pressed;
                    intermediateState.Dirty = true;
                    break;
                case JoypadActionCodes.BtnHome:
                    intermediateState.BtnHome = pressed;
                    intermediateState.Dirty = true;
                    break;
                case JoypadActionCodes.BtnCapture:
                    intermediateState.BtnCapture = pressed;
                    intermediateState.Dirty = true;
                    break;
                case JoypadActionCodes.BtnStart:
                    intermediateState.BtnStart = pressed;
                    intermediateState.Dirty = true;
                    break;
                case JoypadActionCodes.BtnSelect:
                    intermediateState.BtnSelect = pressed;
                    intermediateState.Dirty = true;
                    break;
                case JoypadActionCodes.BtnLGrip:
                    intermediateState.BtnLGrip = pressed;
                    intermediateState.Dirty = true;
                    break;
                case JoypadActionCodes.BtnRGrip:
                    intermediateState.BtnRGrip = pressed;
                    intermediateState.Dirty = true;
                    break;
                case JoypadActionCodes.BtnMode2:
                    intermediateState.BtnMode2 = pressed;
                    intermediateState.Dirty = true;
                    break;
                case JoypadActionCodes.BtnMode3:
                    intermediateState.BtnMode3 = pressed;
                    intermediateState.Dirty = true;
                    break;
                case JoypadActionCodes.BtnLGrip2:
                    intermediateState.BtnLGrip2 = pressed;
                    intermediateState.Dirty = true;
                    break;
                case JoypadActionCodes.BtnRGrip2:
                    intermediateState.BtnRGrip2 = pressed;
                    intermediateState.Dirty = true;
                    break;
                case JoypadActionCodes.BtnLShoulder:
                    intermediateState.BtnLShoulder = pressed;
                    intermediateState.Dirty = true;
                    break;
                case JoypadActionCodes.BtnRShoulder:
                    intermediateState.BtnRShoulder = pressed;
                    intermediateState.Dirty = true;
                    break;
                case JoypadActionCodes.BtnThumbL:
                    intermediateState.BtnThumbL = pressed;
                    intermediateState.Dirty = true;
                    break;
                case JoypadActionCodes.BtnThumbR:
                    intermediateState.BtnThumbR = pressed;
                    intermediateState.Dirty = true;
                    break;
                case JoypadActionCodes.CenterPadClick:
                    intermediateState.BtnTouchClick = pressed;
                    intermediateState.Dirty = true;
                    break;

                default:
                    break;
            }
        }

        public virtual void GamepadFromAxisInput(OutputActionData data, double norm)
        {
            bool active = norm != 0.0 ? true : false;
            data.activatedEvent = active;

            switch (data.JoypadCode)
            {
                case JoypadActionCodes.AxisLX:
                    intermediateState.LX = norm;
                    intermediateState.Dirty = true;
                    break;
                case JoypadActionCodes.AxisLY:
                    intermediateState.LY = norm;
                    intermediateState.Dirty = true;
                    break;
                case JoypadActionCodes.AxisRX:
                    intermediateState.RX = norm;
                    intermediateState.Dirty = true;
                    break;
                case JoypadActionCodes.AxisRY:
                    intermediateState.RY = norm;
                    intermediateState.Dirty = true;
                    break;
                case JoypadActionCodes.AxisLTrigger:
                    intermediateState.LTrigger = norm;
                    intermediateState.Dirty = true;
                    break;
                case JoypadActionCodes.AxisRTrigger:
                    intermediateState.RTrigger = norm;
                    intermediateState.Dirty = true;
                    break;

                case JoypadActionCodes.BtnDPadUp:
                    intermediateState.DpadUp = active;
                    intermediateState.Dirty = true;
                    break;
                case JoypadActionCodes.BtnDPadDown:
                    intermediateState.DpadDown = active;
                    intermediateState.Dirty = true;
                    break;
                case JoypadActionCodes.BtnDPadLeft:
                    intermediateState.DpadLeft = active;
                    intermediateState.Dirty = true;
                    break;
                case JoypadActionCodes.BtnDPadRight:
                    intermediateState.DpadRight = active;
                    intermediateState.Dirty = true;
                    break;

                case JoypadActionCodes.BtnNorth:
                    intermediateState.BtnNorth = active;
                    intermediateState.Dirty = true;
                    break;
                case JoypadActionCodes.BtnEast:
                    intermediateState.BtnEast = active;
                    intermediateState.Dirty = true;
                    break;
                case JoypadActionCodes.BtnSouth:
                    intermediateState.BtnSouth = active;
                    intermediateState.Dirty = true;
                    break;
                case JoypadActionCodes.BtnWest:
                    intermediateState.BtnWest = active;
                    intermediateState.Dirty = true;
                    break;
                case JoypadActionCodes.BtnMode:
                    intermediateState.BtnMode = active;
                    intermediateState.Dirty = true;
                    break;
                case JoypadActionCodes.BtnHome:
                    intermediateState.BtnHome = active;
                    intermediateState.Dirty = true;
                    break;
                case JoypadActionCodes.BtnCapture:
                    intermediateState.BtnCapture = active;
                    intermediateState.Dirty = true;
                    break;
                case JoypadActionCodes.BtnStart:
                    intermediateState.BtnStart = active;
                    intermediateState.Dirty = true;
                    break;
                case JoypadActionCodes.BtnSelect:
                    intermediateState.BtnSelect = active;
                    intermediateState.Dirty = true;
                    break;
                case JoypadActionCodes.BtnLGrip:
                    intermediateState.BtnLGrip = active;
                    intermediateState.Dirty = true;
                    break;
                case JoypadActionCodes.BtnRGrip:
                    intermediateState.BtnRGrip = active;
                    intermediateState.Dirty = true;
                    break;
                case JoypadActionCodes.BtnMode2:
                    intermediateState.BtnMode2 = active;
                    intermediateState.Dirty = true;
                    break;
                case JoypadActionCodes.BtnMode3:
                    intermediateState.BtnMode3 = active;
                    intermediateState.Dirty = true;
                    break;
                case JoypadActionCodes.BtnLGrip2:
                    intermediateState.BtnLGrip2 = active;
                    intermediateState.Dirty = true;
                    break;
                case JoypadActionCodes.BtnRGrip2:
                    intermediateState.BtnRGrip2 = active;
                    intermediateState.Dirty = true;
                    break;
                case JoypadActionCodes.BtnLShoulder:
                    intermediateState.BtnLShoulder = active;
                    intermediateState.Dirty = true;
                    break;
                case JoypadActionCodes.BtnRShoulder:
                    intermediateState.BtnRShoulder = active;
                    intermediateState.Dirty = true;
                    break;
                case JoypadActionCodes.BtnThumbL:
                    intermediateState.BtnThumbL = active;
                    intermediateState.Dirty = true;
                    break;
                case JoypadActionCodes.BtnThumbR:
                    intermediateState.BtnThumbR = active;
                    intermediateState.Dirty = true;
                    break;
                case JoypadActionCodes.CenterPadClick:
                    intermediateState.BtnTouchClick = active;
                    intermediateState.Dirty = true;
                    break;
                default:
                    break;
            }
        }

        public virtual void GamepadFromStickInput(OutputActionData data,
            double xNorm, double yNorm, bool force=true)
        {
            data.activatedEvent = true;

            switch (data.StickCode)
            {
                case StickActionCodes.LS:
                    if (force)
                    {
                        intermediateState.LX = xNorm;
                        intermediateState.LY = yNorm;
                        intermediateState.LSDirty = true;
                    }
                    else
                    {
                        if (!intermediateState.LSDirty)
                        {
                            intermediateState.LX = xNorm;
                            intermediateState.LY = yNorm;
                            intermediateState.LSDirty = true;
                        }
                        else
                        {
                            // Attempt to compare current stick data if attempting to overwrite
                            if (Math.Abs(xNorm) > intermediateState.LX)
                            {
                                intermediateState.LX = xNorm;
                            }

                            if (Math.Abs(yNorm) > intermediateState.LY)
                            {
                                intermediateState.LY = yNorm;
                            }
                        }
                    }

                    intermediateState.Dirty = true;
                    break;
                case StickActionCodes.RS:
                    if (force)
                    {
                        intermediateState.RX = xNorm;
                        intermediateState.RY = yNorm;
                        intermediateState.RSDirty = true;
                    }
                    else
                    {
                        if (!intermediateState.RSDirty)
                        {
                            intermediateState.RX = xNorm;
                            intermediateState.RY = yNorm;
                            intermediateState.RSDirty = true;
                        }
                        else
                        {
                            // Attempt to compare current stick data if attempting to overwrite
                            if (Math.Abs(xNorm) > intermediateState.RX)
                            {
                                intermediateState.RX = xNorm;
                            }

                            if (Math.Abs(yNorm) > intermediateState.RY)
                            {
                                intermediateState.RY = yNorm;
                            }
                        }
                    }

                    intermediateState.Dirty = true;
                    break;

                default:
                    break;
            }
        }

        public virtual void GamepadFromDpadInput(OutputActionData data, DpadDirections direction)
        {
            data.activatedEvent = true;

            bool dpadUp = false, dpadLeft = false, dpadDown = false, dpadRight = false;
            unchecked
            {
                if ((direction & DpadDirections.Up) != 0)
                    dpadUp = true;
                if ((direction & DpadDirections.Left) != 0)
                    dpadLeft = true;
                if ((direction & DpadDirections.Down) != 0)
                    dpadDown = true;
                if ((direction & DpadDirections.Right) != 0)
                    dpadRight = true;
            }

            switch (data.DpadCode)
            {
                case DPadActionCodes.DPad1:
                    intermediateState.DpadUp = dpadUp;
                    intermediateState.DpadLeft = dpadLeft;
                    intermediateState.DpadDown = dpadDown;
                    intermediateState.DpadRight = dpadRight;
                    intermediateState.Dirty = true;
                    break;

                default:
                    break;
            }
        }

        protected static double ClampUnit(double value)
        {
            return Math.Clamp(value, 0.0, 1.0);
        }

        protected static double NormaliseTouchAxis(double value, double min, double max)
        {
            if (max <= min)
            {
                return 0.0;
            }

            return ClampUnit((value - min) / (max - min));
        }

        protected static ushort ScaleTouchAxis(double normalisedValue, int max)
        {
            return (ushort)Math.Clamp((int)Math.Round(ClampUnit(normalisedValue) * max), 0, max);
        }

        protected void SetVirtualTouchContact1(double xNorm, double yNorm, bool active)
        {
            intermediateState.Touch1XNorm = ClampUnit(xNorm);
            intermediateState.Touch1YNorm = ClampUnit(yNorm);
            intermediateState.Touch1Active = active;
        }

        protected void SetVirtualTouchContact2(double xNorm, double yNorm, bool active)
        {
            intermediateState.Touch2XNorm = ClampUnit(xNorm);
            intermediateState.Touch2YNorm = ClampUnit(yNorm);
            intermediateState.Touch2Active = active;
        }

        protected void ApplyVirtualTouchState(double touch1XNorm, double touch1YNorm, bool touch1Active,
            double touch2XNorm, double touch2YNorm, bool touch2Active, bool touchClick)
        {
            bool contact1Changed = intermediateState.Touch1Active != touch1Active ||
                intermediateState.Touch1XNorm != ClampUnit(touch1XNorm) ||
                intermediateState.Touch1YNorm != ClampUnit(touch1YNorm);
            bool contact2Changed = intermediateState.Touch2Active != touch2Active ||
                intermediateState.Touch2XNorm != ClampUnit(touch2XNorm) ||
                intermediateState.Touch2YNorm != ClampUnit(touch2YNorm);
            bool oldTouchClick = intermediateState.BtnTouchClick;

            SetVirtualTouchContact1(touch1XNorm, touch1YNorm, touch1Active);
            SetVirtualTouchContact2(touch2XNorm, touch2YNorm, touch2Active);
            intermediateState.BtnTouchClick |= touchClick;
            intermediateState.Dirty |= contact1Changed || contact2Changed ||
                oldTouchClick != intermediateState.BtnTouchClick;
        }

        public virtual void SetFeedback(string mappingId, double ratio,
            MapAction.HapticsSide side = MapAction.HapticsSide.Default)
        {
        }

        public virtual void SetRumble(double ratioLeft, double ratioRight)
        {
        }

        public virtual void Stop(bool finalSync = false)
        {
            quit = true;

            actionProfile.CurrentActionSet.ReleaseActions(this, true);
            ReleaseAllPendingReleaseFuns();
            Array.Clear(gyroControlHolds, 0, gyroControlHolds.Length);

            editActionSet = null;
            editLayer = null;

            // Relay changes to event systems
            SyncKeyboard();
            SyncMouseButtons();
            if (mouseOutputDispatcher != null &&
                !mouseOutputProducerId.Equals(default(MouseOutputProducerId)))
            {
                mouseOutputDispatcher.FlushProducer(mouseOutputProducerId,
                    flushSharedFakerInput: false);
                mouseOutputDispatcher.UnregisterProducer(mouseOutputProducerId);
                mouseOutputProducerId = default;
                mouseOutputDispatcher = null;
                dispatcherMouseButtonHolds.Clear();
            }
            if (finalSync)
            {
                eventInputHandler.Sync();
            }
        }

        public void UnplugViiperVirtualControllers()
        {
            lock (viiperDeviceLock)
            {
                if (deviceHandle != 0 || outputControlType != OutputContType.None)
                {
                    RemoveViiperDeviceLocked();
                    Thread.Sleep(100);
                }
            }
        }
    }
}
