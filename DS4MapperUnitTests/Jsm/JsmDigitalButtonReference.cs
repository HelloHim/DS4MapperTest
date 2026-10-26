// A reference port of JoyShockMapper's digital button state machine, used only as a test
// oracle. Ported from src/DigitalButton.cpp, src/Mapping.cpp and include/DigitalButton.h of
// https://github.com/Electronicks/JoyShockMapper at commit
// bb69784488937e0a5e21988b966eccd9f04d504e (MIT licence, Copyright (c) 2018-2020 Julian
// "Jibb" Smart and Nicolas "Electronicks" Lessard), with state transitions as pocket_fsm
// (https://github.com/Electronicks/pocket_fsm, commit e447ec24c7a547bd1fbe8d964baa866a9cf146c8,
// MIT licence) performs them: a react only records the next state; the old state then gets
// OnExit and the new one OnEntry.
//
// It is independent of the app: it has its own binding parser (the regular expression of
// Mapping.cpp) and its own key state, and shares no code with DS4MapperTest. Covered: the
// event and action modifiers, tap and hold, turbo, toggles, instant presses, simultaneous
// presses and double presses. Not covered: chords, diagonal presses, gyro, calibration and
// command actions, rumble, touch buttons.
using System.Text.RegularExpressions;

namespace DS4MapperUnitTests.Jsm
{
    internal sealed class JsmDigitalButtonReference
    {
        // JoyShockMapper.h
        private const float MagicInstantDuration = 40f;
        private const float MagicTapDuration = 40f;

        internal enum BtnEvent { OnPress, OnRelease, OnTap, OnHold, OnTurbo, OnTapRelease, OnHoldRelease }

        private enum State
        {
            NoPress, BtnPress, TapPress, WaitSim, SimPressMaster, SimPressSlave, SimRelease,
            DblPressStart, DblPressNoPress, DblPressNoPressTap, DblPressPress, InstRelease,
        }

        private enum Nested { None, ActiveStartPress, ActiveHoldPress }

        public float HoldPressTime { get; set; } = 150f;
        public float TurboPeriod { get; set; } = 80f;
        public float SimPressWindow { get; set; } = 50f;
        public float DblPressWindow { get; set; } = 150f;

        private readonly List<Button> buttons = new List<Button>();
        private readonly HashSet<string> keysDown = new HashSet<string>(StringComparer.Ordinal);
        private readonly List<(string Button, string Key)> activeToggles = new List<(string, string)>();
        private readonly List<(int Time, string Key, bool Down)> timeline = new List<(int, string, bool)>();
        private HashSet<string> reported = new HashSet<string>(StringComparer.Ordinal);

        // ---- Mapping (Mapping.cpp) ------------------------------------------

        private sealed class Mapping
        {
            public readonly Dictionary<BtnEvent, Action<Button>> Events = new Dictionary<BtnEvent, Action<Button>>();
            public float TapDurationMs = MagicTapDuration;

            public void Process(BtnEvent evt, Button button)
            {
                if (Events.TryGetValue(evt, out Action<Button> action) && action != null)
                {
                    action(button);
                }
            }

            public void Insert(BtnEvent evt, Action<Button> action)
            {
                if (action == null) return;
                Events[evt] = Events.TryGetValue(evt, out Action<Button> existing) ? (b => { existing(b); action(b); }) : action;
            }
        }

        private static readonly Regex Item = new Regex(@"^\s*([!\^-]?)((\"".*?\"")|\w*[0-9A-Z]|\W)([\\\/+'_]?)\s*(.*)$");

        // operator>> for Mapping: plain keys only (key names are kept as written).
        private Mapping Parse(string text)
        {
            Mapping mapping = new Mapping();
            string rest = text;
            int count = 0;
            while (rest.Length > 0)
            {
                Match match = Item.Match(rest);
                if (!match.Success || match.Value.Length == 0)
                {
                    throw new ArgumentException("not a binding: " + text);
                }

                char act = match.Groups[1].Value.Length == 0 ? ' ' : match.Groups[1].Value[0];
                string key = match.Groups[2].Value;
                char evt = match.Groups[4].Value.Length == 0 ? ' ' : match.Groups[4].Value[0];
                string leftovers = match.Groups[5].Value;
                if (evt == ' ')
                {
                    evt = count == 0 ? (leftovers.Length == 0 ? '\\' : '\'') : count == 1 ? '_' : '?';
                }

                if (evt == '?' || (evt == '/' && act == ' '))
                {
                    throw new ArgumentException("not a binding: " + text);
                }

                AddMapping(mapping, key, act, evt);
                rest = leftovers;
                count++;
            }

            return mapping;
        }

        private void AddMapping(Mapping mapping, string key, char act, char evt)
        {
            Action<Button> apply = b => ApplyBtnPress(key);
            Action<Button> release = b => ApplyBtnRelease(key);
            BtnEvent applyEvt;
            BtnEvent releaseEvt;
            switch (evt)
            {
                case '\\': applyEvt = BtnEvent.OnPress; releaseEvt = BtnEvent.OnRelease; break;
                case '\'': applyEvt = BtnEvent.OnTap; releaseEvt = BtnEvent.OnTapRelease; break;
                case '_': applyEvt = BtnEvent.OnHold; releaseEvt = BtnEvent.OnHoldRelease; break;
                case '/': applyEvt = BtnEvent.OnRelease; releaseEvt = BtnEvent.OnRelease; break;
                default: applyEvt = BtnEvent.OnTurbo; releaseEvt = BtnEvent.OnRelease; break;
            }

            Action<Button> press = apply;
            Action<Button> unpress = release;
            switch (act)
            {
                case '^':
                    apply = b => ApplyButtonToggle(b, key, press, unpress);
                    release = null;
                    break;
                case '!':
                    BtnEvent instantEvt = applyEvt;
                    apply = b => { press(b); b.RegisterInstant(instantEvt, unpress); };
                    release = null;
                    break;
                case '-':
                    apply = unpress;
                    release = null;
                    break;
            }

            if (evt == '+' && act == ' ')
            {
                // Regular turbo holds the key down and lifts it during the instant window.
                BtnEvent instantEvt = applyEvt;
                apply = b => { unpress(b); b.RegisterInstant(instantEvt, press); };
            }

            mapping.Insert(applyEvt, apply);
            mapping.Insert(releaseEvt, release);
        }

        // ---- EventActionIf (DigitalButtonImpl) --------------------------------

        private bool HasActiveToggle(string key) => activeToggles.Any(pair => pair.Key == key);

        private void ApplyBtnPress(string key)
        {
            if (key != "NONE" && !HasActiveToggle(key)) keysDown.Add(key);
        }

        private void ApplyBtnRelease(string key)
        {
            if (key == "NONE") return;
            keysDown.Remove(key);
            activeToggles.RemoveAll(pair => pair.Key == key);
        }

        private void ApplyButtonToggle(Button button, string key, Action<Button> apply, Action<Button> release)
        {
            if (!activeToggles.Contains((button.Id, key)))
            {
                apply(button);
                activeToggles.Insert(0, (button.Id, key));
            }
            else
            {
                release(button);
            }
        }

        // ---- The button (DigitalButtonImpl and the states) --------------------

        private sealed class Button
        {
            public readonly JsmDigitalButtonReference Owner;
            public readonly string Id;
            public readonly int Order;
            public Mapping Base;
            public Mapping Double;
            public readonly List<(string Partner, Mapping Mapping)> Sims = new List<(string, Mapping)>();

            public State State = State.NoPress;
            public Nested Nested = Nested.None;
            public float PressTime;
            public Mapping KeyToRelease;
            public readonly List<(BtnEvent Evt, Action<Button> Action)> InstantQueue = new List<(BtnEvent, Action<Button>)>();
            public int TurboApplies;
            public int TurboReleases;
            public Button Master;

            // pocket_fsm: the state recorded by changeState in the running react.
            private State? next;

            public Button(JsmDigitalButtonReference owner, string id, int order)
            {
                Owner = owner;
                Id = id;
                Order = order;
            }

            public float Duration(float now) => (float)Math.Truncate(now - PressTime);

            public void RegisterInstant(BtnEvent evt, Action<Button> action)
            {
                if (action != null) InstantQueue.Add((evt, action));
            }

            public void ReleaseInstant(BtnEvent evt)
            {
                List<(BtnEvent Evt, Action<Button> Action)> due = InstantQueue.Where(entry => entry.Evt == evt).ToList();
                foreach ((BtnEvent _, Action<Button> action) in due) action(this);
                InstantQueue.RemoveAll(entry => entry.Evt == evt);
            }

            public void ClearKey()
            {
                KeyToRelease = null;
                InstantQueue.Clear();
                TurboApplies = 0;
                TurboReleases = 0;
            }

            public Mapping GetPressMapping()
            {
                return KeyToRelease ??= Base;
            }

            private static bool HasNested(State state) =>
                state == State.BtnPress || state == State.DblPressStart || state == State.DblPressPress || state == State.SimPressMaster;

            private void Change(State state)
            {
                next = state;
            }

            // FiniteStateMachine::sendEvent's loop after a react.
            private void Settle()
            {
                while (next.HasValue)
                {
                    State target = next.Value;
                    next = null;
                    OnExit(State);
                    State = target;
                    Nested = Nested.None;
                    OnEntry(target);
                }
            }

            private void OnExit(State state)
            {
                if (state == State.TapPress)
                {
                    KeyToRelease?.Process(BtnEvent.OnTapRelease, this);
                    ClearKey();
                }
            }

            private void OnEntry(State state)
            {
                switch (state)
                {
                    case State.TapPress:
                        KeyToRelease?.Process(BtnEvent.OnTap, this);
                        break;
                    case State.DblPressPress:
                        KeyToRelease = Double;
                        EnterActiveStartPress();
                        break;
                    default:
                        if (HasNested(state)) EnterActiveStartPress();
                        break;
                }
            }

            private void EnterActiveStartPress()
            {
                Nested = Nested.ActiveStartPress;
                GetPressMapping().Process(BtnEvent.OnPress, this);
            }

            private void EnterActiveHoldPress()
            {
                Nested = Nested.ActiveHoldPress;
                KeyToRelease.Process(BtnEvent.OnHold, this);
                KeyToRelease.Process(BtnEvent.OnTurbo, this);
                TurboApplies++;
            }

            public void Pressed(float now)
            {
                JsmDigitalButtonReference r = Owner;
                switch (State)
                {
                    case State.NoPress:
                        PressTime = now;
                        if (Sims.Count > 0 && Duration(now) < r.SimPressWindow) Change(State.WaitSim);
                        else if (Double != null) Change(State.DblPressStart);
                        else Change(State.BtnPress);
                        break;
                    case State.BtnPress:
                    case State.DblPressStart:
                    case State.DblPressPress:
                    case State.SimPressMaster:
                        NestedPressed(now);
                        break;
                    case State.TapPress:
                        ReleaseInstant(BtnEvent.OnRelease);
                        ReleaseInstant(BtnEvent.OnTap);
                        Change(State.BtnPress);
                        break;
                    case State.WaitSim:
                        Button partner = r.MatchingSim(this);
                        if (partner != null)
                        {
                            Change(State.SimPressSlave);
                            PressTime = now;
                            KeyToRelease = Sims.First(sim => sim.Partner == partner.Id).Mapping;
                            Master = partner;
                            partner.SyncFromWaitSim(now, KeyToRelease);
                        }
                        else if (Duration(now) > r.SimPressWindow)
                        {
                            Change(Double != null ? State.DblPressStart : State.BtnPress);
                        }

                        break;
                    case State.SimPressSlave:
                        if (Master.State != State.SimPressMaster)
                        {
                            Change(State.SimRelease);
                            Master = null;
                        }

                        break;
                    case State.DblPressNoPress:
                        PressTime = now;
                        Change(Duration(now) > r.DblPressWindow ? State.BtnPress : State.DblPressPress);
                        break;
                    case State.DblPressNoPressTap:
                        if (Duration(now) > r.DblPressWindow)
                        {
                            PressTime = now;
                            Change(State.TapPress);
                        }
                        else
                        {
                            KeyToRelease = Double;
                            PressTime = now;
                            Change(State.DblPressPress);
                        }

                        break;
                    case State.InstRelease:
                        ReleaseInstant(BtnEvent.OnRelease);
                        ClearKey();
                        Change(State.NoPress);
                        break;
                }

                Settle();
            }

            private void NestedPressed(float now)
            {
                JsmDigitalButtonReference r = Owner;
                float elapsed = Duration(now);
                if (Nested == Nested.ActiveStartPress)
                {
                    if (elapsed > MagicInstantDuration) ReleaseInstant(BtnEvent.OnPress);
                    if (elapsed > r.HoldPressTime) EnterActiveHoldPress();
                }
                else
                {
                    if (elapsed > r.HoldPressTime + MagicInstantDuration) ReleaseInstant(BtnEvent.OnHold);
                    if (MathF.Floor((elapsed - r.HoldPressTime) / r.TurboPeriod) >= TurboApplies)
                    {
                        KeyToRelease.Process(BtnEvent.OnTurbo, this);
                        TurboApplies++;
                    }

                    if (elapsed > r.HoldPressTime + TurboReleases * r.TurboPeriod + MagicInstantDuration)
                    {
                        ReleaseInstant(BtnEvent.OnTurbo);
                        TurboReleases++;
                    }
                }
            }

            // ActiveStartPress/ActiveHoldPress Released: the core state they hand to the parent.
            private State NestedReleased(float now)
            {
                KeyToRelease.Process(BtnEvent.OnRelease, this);
                if (Nested == Nested.ActiveStartPress)
                {
                    PressTime = now;
                    return State.TapPress;
                }

                KeyToRelease.Process(BtnEvent.OnHoldRelease, this);
                if (InstantQueue.Count == 0)
                {
                    ClearKey();
                    return State.NoPress;
                }

                PressTime = now;
                return State.InstRelease;
            }

            public void Released(float now)
            {
                JsmDigitalButtonReference r = Owner;
                switch (State)
                {
                    case State.BtnPress:
                    case State.DblPressPress:
                    case State.SimPressMaster:
                        Change(NestedReleased(now));
                        break;
                    case State.DblPressStart:
                        State handed = NestedReleased(now);
                        Change(handed == State.NoPress ? State.DblPressNoPress : handed == State.TapPress ? State.DblPressNoPressTap : handed);
                        break;
                    case State.TapPress:
                        if (Duration(now) > MagicInstantDuration)
                        {
                            ReleaseInstant(BtnEvent.OnRelease);
                            ReleaseInstant(BtnEvent.OnTap);
                        }

                        if (KeyToRelease == null || Duration(now) > KeyToRelease.TapDurationMs) Change(State.NoPress);
                        break;
                    case State.WaitSim:
                        Change(Double != null ? State.DblPressStart : State.BtnPress);
                        break;
                    case State.SimPressSlave:
                        if (Master.State != State.SimPressMaster)
                        {
                            Change(State.SimRelease);
                            Master = null;
                        }
                        else
                        {
                            Change(Master.SyncRelease(now));
                        }

                        break;
                    case State.SimRelease:
                        Change(State.NoPress);
                        ClearKey();
                        break;
                    case State.DblPressNoPress:
                        if (Duration(now) > MagicInstantDuration) ReleaseInstant(BtnEvent.OnRelease);
                        if (Duration(now) > r.DblPressWindow) Change(State.NoPress);
                        break;
                    case State.DblPressNoPressTap:
                        if (Duration(now) > r.DblPressWindow)
                        {
                            PressTime = now;
                            Change(State.TapPress);
                        }

                        break;
                    case State.InstRelease:
                        if (Duration(now) > MagicInstantDuration)
                        {
                            ReleaseInstant(BtnEvent.OnRelease);
                            ClearKey();
                            Change(State.NoPress);
                        }

                        break;
                }

                Settle();
            }

            // WaitSim::react(Sync): the partner found becomes the master.
            private void SyncFromWaitSim(float now, Mapping simMapping)
            {
                Master = null;
                PressTime = now;
                KeyToRelease = simMapping;
                Change(State.SimPressMaster);
                Settle();
            }

            // ActiveMappingState::react(Sync) with no next state: the slave released. The
            // master runs its own release and moves to SimRelease; the slave takes the
            // state the release produced.
            private State SyncRelease(float now)
            {
                State handed = NestedReleased(now);
                Change(State.SimRelease);
                Settle();
                return handed;
            }
        }

        // JoyShock::getMatchingSimBtn: a sim partner in the same state.
        private Button MatchingSim(Button button)
        {
            foreach ((string partnerId, Mapping _) in button.Sims)
            {
                Button partner = buttons.First(other => other.Id == partnerId);
                if (partner != button && partner.State == button.State) return partner;
            }

            return null;
        }

        // ---- Building and running ---------------------------------------------

        private Button Get(string id)
        {
            Button button = buttons.FirstOrDefault(found => found.Id == id);
            if (button == null)
            {
                button = new Button(this, id, buttons.Count);
                buttons.Add(button);
            }

            return button;
        }

        // Buttons are polled in the order they are first named, as JSM polls in ButtonID order.
        public JsmDigitalButtonReference Declare(params string[] ids)
        {
            foreach (string id in ids) Get(id);
            return this;
        }

        // "N = value"
        public JsmDigitalButtonReference Bind(string button, string value)
        {
            Get(button).Base = Parse(value);
            return this;
        }

        // "N,N = value"
        public JsmDigitalButtonReference BindDouble(string button, string value)
        {
            Get(button).Double = Parse(value);
            return this;
        }

        // "A+B = value": stored under both buttons, as JSMButton::atSimPress does.
        public JsmDigitalButtonReference BindSimultaneous(string a, string b, string value)
        {
            Mapping mapping = Parse(value);
            Get(a).Sims.Add((b, mapping));
            Get(b).Sims.Add((a, mapping));
            return this;
        }

        // Polls at t = 0, dt, ..., end. A button is pressed in the polls with downAt <= t < upAt.
        public JsmDigitalButtonReference Run(int endMs, int dtMs, params (string Button, int DownAt, int UpAt)[] presses)
        {
            foreach (Button button in buttons) button.Base ??= new Mapping();
            for (int t = 0; t <= endMs; t += dtMs)
            {
                foreach (Button button in buttons.OrderBy(b => b.Order))
                {
                    bool pressed = presses.Any(press => press.Button == button.Id && t >= press.DownAt && t < press.UpAt);
                    if (pressed) button.Pressed(t); else button.Released(t);
                }

                Record(t);
            }

            return this;
        }

        public JsmDigitalButtonReference Run(int endMs, params (string Button, int DownAt, int UpAt)[] presses)
        {
            return Run(endMs, 1, presses);
        }

        private void Record(int t)
        {
            foreach (string key in keysDown.Where(key => !reported.Contains(key)).OrderBy(key => key, StringComparer.Ordinal))
            {
                timeline.Add((t, key, true));
            }

            foreach (string key in reported.Where(key => !keysDown.Contains(key)).OrderBy(key => key, StringComparer.Ordinal))
            {
                timeline.Add((t, key, false));
            }

            reported = new HashSet<string>(keysDown, StringComparer.Ordinal);
        }

        // The same format as JsmSpikeRig.Describe: "K down@10, K up@60". 'rename' maps JSM key
        // names to the names the app's rigs print (RMOUSE -> Mouse3, SPACE -> Space).
        public string Describe(Func<string, string> rename = null)
        {
            rename ??= JsmName;
            return string.Join(", ", timeline.Select(edge => rename(edge.Key) + (edge.Down ? " down@" : " up@") + edge.Time));
        }

        public static string JsmName(string key)
        {
            switch (key)
            {
                case "LMOUSE": return "Mouse1";
                case "RMOUSE": return "Mouse3";
                case "MMOUSE": return "Mouse2";
                case "SPACE": return "Space";
                case "LSHIFT": return "LeftShift";
                default: return key.Length == 1 && char.IsDigit(key[0]) ? "N" + key : key;
            }
        }
    }
}
