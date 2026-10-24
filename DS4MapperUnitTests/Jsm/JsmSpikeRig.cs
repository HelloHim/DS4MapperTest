using DS4MapperTest;
using DS4MapperTest.MapperUtil;
using DS4MapperTest.SteamControllerLibrary;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System.Collections;
using System.Diagnostics;
using System.Reflection;

namespace DS4MapperUnitTests.Jsm
{
    // A tick stepped harness for the Step 5a spikes (JSM_PLAN.md 12.6): loads
    // ButtonAction payloads through the real ProfileSerializer, drives
    // TestMapper.Reader_Report once per virtual millisecond and records when
    // each key and mouse button goes down and up.
    //
    // The funcs measure time with real Stopwatches (ActionFuncStateData.elapsed,
    // ReleaseFunc's delay timer, the turbo timers, ...). JsmVirtualClock walks
    // the loaded profile, finds every Stopwatch in it and sets each running one
    // to the virtual time since it was last (re)started before every report, so
    // a timeline is exact to the millisecond and never depends on Thread.Sleep.
    internal sealed class JsmSpikeRig : BindingHelperBase
    {
        // Rig input name -> SteamControllerState field. The names are the
        // legacy binding ids TestMapper knows.
        private static readonly Dictionary<string, string> StateFields = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["A"] = "A",
            ["B"] = "B",
            ["X"] = "X",
            ["Y"] = "Y",
            ["LShoulder"] = "LB",
            ["RShoulder"] = "RB",
        };

        private sealed class NoOpVirtualKBM : VirtualKBMBase
        {
            public override bool Connect() => true;
            public override bool Disconnect() => true;
            public override void MoveRelativeMouse(int x, int y) { }
            public override void MoveAbsoluteMouse(double x, double y) { }
            public override void PerformMouseWheelEvent(int vertical, int horizontal) { }
            public override void PerformMouseButtonEvent(uint mouseButton) { }
            public override void PerformMouseButtonPress(uint mouseButton) { }
            public override void PerformMouseButtonRelease(uint mouseButton) { }
            public override void PerformKeyPress(uint key) { }
            public override void PerformKeyPressAlt(uint key) { }
            public override void PerformKeyRelease(uint key) { }
            public override void PerformKeyReleaseAlt(uint key) { }
            public override string GetDisplayName() => "NoOp";
            public override string GetIdentifier() => "noop";
            public override string GetFullDisplayName() => "NoOp";
        }

        public readonly struct Edge
        {
            public int Time { get; }
            public string Output { get; }
            public bool Down { get; }

            public Edge(int time, string output, bool down)
            {
                Time = time;
                Output = output;
                Down = down;
            }

            public override string ToString()
            {
                return Output + (Down ? " down@" : " up@") + Time;
            }
        }

        private readonly JsmVirtualClock clock;
        private readonly List<Edge> timeline = new List<Edge>();
        private HashSet<string> held = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> pressedInputs = new HashSet<string>(StringComparer.Ordinal);

        public int Now { get; private set; } = -1;
        public IReadOnlyList<Edge> Timeline => timeline;
        public TestMapper Mapper => mapper;

        private JsmSpikeRig(IReadOnlyList<(string Input, JObject Payload)> bindings)
        {
            TestMapper.KeyReferenceCountDict.Clear();
            TestMapper.MouseButtonReferenceCountDict.Clear();

            VirtualKBMMapping eventInputMapping = new SendInputMapping();
            ProfileSerializer.EventInputMapper = eventInputMapping;

            Profile profile = new Profile();
            TestMapper testMapper = new TestMapper(profile);
            mapper = testMapper;
            typeof(DS4MapperTest.Mapper).GetField("eventInputHandler", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(testMapper, new NoOpVirtualKBM());
            typeof(DS4MapperTest.Mapper).GetField("eventInputMapping", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(testMapper, eventInputMapping);
            profile.ActionSets.Clear();

            ProfileSerializer profileSerializer = new ProfileSerializer(profile);
            JsonConvert.PopulateObject(BuildProfileJson(bindings).ToString(), profileSerializer);
            profileSerializer.PopulateProfile();
            profile.ResetAliases();

            FillMappingProfileInitialData(profile, profileSerializer.ActionMappings);
            SyncActionData(profile);
            testMapper.EditActionSet = profile.ActionSets[0];
            testMapper.EditLayer = profile.ActionSets[0].ActionLayers[0];

            clock = new JsmVirtualClock(profile);
        }

        public static JsmSpikeRig Load(params (string Input, JObject Payload)[] bindings)
        {
            return new JsmSpikeRig(bindings);
        }

        public static JsmSpikeRig Load(string input, string payloadJson)
        {
            return Load((input, JObject.Parse(payloadJson)));
        }

        // A legacy profile with one set and one layer holding the payloads.
        // Payload ids are rewritten to 0..n-1 so they can be bound.
        public static JObject BuildProfileJson(IReadOnlyList<(string Input, JObject Payload)> bindings)
        {
            JArray actions = new JArray();
            JArray inputMappings = new JArray();
            for (int i = 0; i < bindings.Count; i++)
            {
                JObject payload = (JObject)bindings[i].Payload.DeepClone();
                payload["Id"] = i;
                actions.Add(payload);
                if (bindings[i].Input != null)
                {
                    inputMappings.Add(new JObject { ["Input"] = bindings[i].Input, ["Action"] = i });
                }
            }

            return new JObject
            {
                ["Name"] = "JsmSpike",
                ["Description"] = "JsmSpike",
                ["Creator"] = "test",
                ["CreationDate"] = "2026-10-06T00:00:00+0000",
                ["ActionSets"] = new JArray
                {
                    new JObject
                    {
                        ["Index"] = 0,
                        ["Name"] = "Set 1",
                        ["ActionLayers"] = new JArray
                        {
                            new JObject { ["Index"] = 0, ["Name"] = "Default", ["MappedActions"] = actions },
                        },
                    },
                },
                ["Mappings"] = new JArray
                {
                    new JObject { ["ActionSet"] = 0, ["ActionLayer"] = 0, ["InputMappings"] = inputMappings },
                },
            };
        }

        // Runs reports at t = 0, 1, ..., endMs (dtMs apart). An input is
        // pressed in the reports with downAt <= t < upAt.
        public JsmSpikeRig Run(int endMs, params (string Input, int DownAt, int UpAt)[] presses)
        {
            return Run(endMs, 1, presses);
        }

        public JsmSpikeRig Run(int endMs, int dtMs, params (string Input, int DownAt, int UpAt)[] presses)
        {
            for (int t = Now < 0 ? 0 : Now + dtMs; t <= endMs; t += dtMs)
            {
                pressedInputs.Clear();
                foreach ((string input, int downAt, int upAt) in presses)
                {
                    if (t >= downAt && t < upAt)
                    {
                        pressedInputs.Add(input);
                    }
                }

                Report(t, dtMs);
            }

            return this;
        }

        private void Report(int t, int dtMs)
        {
            if (Now >= 0)
            {
                clock.Advance(t - Now);
            }

            Now = t;
            SteamControllerState state = new SteamControllerState { timeElapsed = dtMs / 1000.0 };
            object boxed = state;
            foreach (string input in pressedInputs)
            {
                typeof(SteamControllerState).GetField(StateFields[input]).SetValue(boxed, true);
            }

            mapper.Reader_Report((SteamControllerState)boxed, out IntermediateState _);
            clock.AfterReport();
            RecordEdges();
        }

        private void RecordEdges()
        {
            HashSet<string> now = new HashSet<string>(StringComparer.Ordinal);
            foreach (uint key in TestMapper.KeyReferenceCountDict.Keys)
            {
                now.Add(((VirtualKeys)key).ToString());
            }

            foreach (int button in TestMapper.MouseButtonReferenceCountDict.Keys)
            {
                now.Add("Mouse" + button);
            }

            foreach (string output in now.OrderBy(s => s, StringComparer.Ordinal))
            {
                if (!held.Contains(output)) timeline.Add(new Edge(Now, output, true));
            }

            foreach (string output in held.OrderBy(s => s, StringComparer.Ordinal))
            {
                if (!now.Contains(output)) timeline.Add(new Edge(Now, output, false));
            }

            held = now;
        }

        public bool IsDown(string output)
        {
            return held.Contains(output);
        }

        // "R down@100, R up@140": the whole timeline in one comparable string.
        public string Describe()
        {
            return string.Join(", ", timeline.Select(edge => edge.ToString()));
        }

        // The loaded payload of an action, serialized back with the real
        // ProfileSerializer.
        public static JObject SerializeProfile(Profile profile)
        {
            return JObject.Parse(JsonConvert.SerializeObject(new ProfileSerializer(profile), Formatting.None));
        }
    }

    // See JsmSpikeRig. Only the Stopwatches inside the loaded profile are
    // controlled; the mapper's own timers are left alone.
    internal sealed class JsmVirtualClock
    {
        private static readonly FieldInfo ElapsedField =
            typeof(Stopwatch).GetField("_elapsed", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo StartField =
            typeof(Stopwatch).GetField("_startTimeStamp", BindingFlags.Instance | BindingFlags.NonPublic);

        internal sealed class ReplayTimeProvider : TimeProvider
        {
            public long Ticks;
            public override long TimestampFrequency => TimeSpan.TicksPerSecond;
            public override long GetTimestamp() => Ticks;
        }

        private readonly ReplayTimeProvider triggerClock = new ReplayTimeProvider();
        private readonly List<Stopwatch> watches = new List<Stopwatch>();

        // Virtual milliseconds each running watch was set to before the last
        // report, and the raw ticks that corresponds to.
        private readonly Dictionary<Stopwatch, double> virtualMs = new Dictionary<Stopwatch, double>(ReferenceEqualityComparer.Instance);
        private readonly Dictionary<Stopwatch, long> setTicks = new Dictionary<Stopwatch, long>(ReferenceEqualityComparer.Instance);
        private readonly Dictionary<Stopwatch, long> afterTicks = new Dictionary<Stopwatch, long>(ReferenceEqualityComparer.Instance);

        public JsmVirtualClock(object root)
        {
            if (ElapsedField == null || StartField == null)
            {
                throw new InvalidOperationException("Stopwatch internals changed; JsmVirtualClock needs _elapsed and _startTimeStamp.");
            }

            Collect(root, new HashSet<object>(ReferenceEqualityComparer.Instance), 0);
        }

        public int WatchCount => watches.Count;

        // Records how far each watch ran during the report that just finished.
        public void AfterReport()
        {
            afterTicks.Clear();
            foreach (Stopwatch watch in watches)
            {
                if (watch.IsRunning)
                {
                    afterTicks[watch] = watch.ElapsedTicks;
                }
            }
        }

        // Moves virtual time forward by deltaMs. A watch that is running now
        // but was not running (or read less than it was set to) before the
        // last report was (re)started during that report, at its time.
        public void Advance(int deltaMs)
        {
            triggerClock.Ticks += deltaMs * TimeSpan.TicksPerMillisecond;
            foreach (Stopwatch watch in watches)
            {
                if (!watch.IsRunning)
                {
                    virtualMs.Remove(watch);
                    setTicks.Remove(watch);
                    continue;
                }

                double ms = 0;
                if (virtualMs.TryGetValue(watch, out double previous) &&
                    afterTicks.TryGetValue(watch, out long after) &&
                    setTicks.TryGetValue(watch, out long set) && after >= set)
                {
                    ms = previous;
                }

                ms += deltaMs;
                Set(watch, ms);
            }
        }

        private void Set(Stopwatch watch, double ms)
        {
            // A few microseconds over the whole millisecond, so integer
            // ElapsedMilliseconds reads exactly 'ms' however the conversion rounds.
            long ticks = (long)Math.Ceiling(ms * Stopwatch.Frequency / 1000.0) + Stopwatch.Frequency / 200000;
            ElapsedField.SetValue(watch, 0L);
            StartField.SetValue(watch, Stopwatch.GetTimestamp() - ticks);
            virtualMs[watch] = ms;
            setTicks[watch] = ticks;
        }

        private void Collect(object value, HashSet<object> seen, int depth)
        {
            if (value == null || depth > 16)
            {
                return;
            }

            Type type = value.GetType();
            if (type.IsPrimitive || type.IsEnum || value is string || value is Delegate || value is DS4MapperTest.Mapper)
            {
                return;
            }

            if (!type.IsValueType && !seen.Add(value))
            {
                return;
            }

            if (value is DS4MapperTest.MapperUtil.DualStageEvaluatorState triggerState)
            {
                triggerState.Clock = triggerClock;
                return;
            }

            if (value is Stopwatch watch)
            {
                watches.Add(watch);
                return;
            }

            if (value is IDictionary dictionary)
            {
                foreach (object item in dictionary.Values)
                {
                    Collect(item, seen, depth + 1);
                }

                return;
            }

            if (value is IEnumerable enumerable)
            {
                foreach (object item in enumerable)
                {
                    Collect(item, seen, depth + 1);
                }

                return;
            }

            if (type.Namespace == null || !type.Namespace.StartsWith("DS4MapperTest", StringComparison.Ordinal))
            {
                return;
            }

            for (Type current = type; current != null && current != typeof(object); current = current.BaseType)
            {
                foreach (FieldInfo field in current.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    if (field.FieldType.IsPrimitive || field.FieldType.IsEnum || field.FieldType == typeof(string))
                    {
                        continue;
                    }

                    Collect(field.GetValue(value), seen, depth + 1);
                }
            }
        }
    }
}
