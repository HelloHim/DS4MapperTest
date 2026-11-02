using DS4MapperTest.Jsm.Sync;
using DS4MapperTest.Universal.Profiles;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DS4MapperUnitTests.Jsm
{
    // Shared by the Step 8 tests: a fake runtime and a snapshot of a session's state.
    internal static class JsmSessionTestKit
    {
        // One controller's runtime: GetLiveModel is the model it runs plus any unsaved UI edit
        // (Edit), and a successful switch makes the switched model the running one, as the real
        // UniversalMappingRuntime does. Every switch is recorded; Throw makes the next ones fail.
        internal sealed class FakeRuntime : IJsmLiveModelSource, IJsmRuntimeSwitch
        {
            public FakeRuntime(UniversalProfile running, bool connected = true)
            {
                Running = running?.Clone();
                LogicalControllerId = connected ? Guid.NewGuid() : (Guid?)null;
            }

            public UniversalProfile Running { get; private set; }
            public Guid? LogicalControllerId { get; set; }
            public List<UniversalProfile> Switches { get; } = new List<UniversalProfile>();
            public Exception Throw { get; set; }
            public int LiveReads { get; private set; }

            // What VirtualOutputProblem reports after a switch (a virtual controller that did not start).
            public string OutputProblem { get; set; }
            public string VirtualOutputProblem(Guid logicalControllerId) => OutputProblem;

            // An unsaved UI edit: changes the running model in place, as the classic editor does.
            public void Edit(Action<UniversalProfile> edit) => edit(Running);

            // An unsaved UI edit of anything: the running model becomes 'model' (no switch is recorded).
            public void Replace(UniversalProfile model) => Running = model.Clone();

            public UniversalProfile GetLiveModel()
            {
                LiveReads++;
                return Running?.Clone();
            }

            public void SwitchProfile(Guid logicalControllerId, UniversalProfile model)
            {
                Assert.AreEqual(LogicalControllerId, logicalControllerId);
                if (Throw != null) throw Throw;
                Switches.Add(model.Clone());
                Running = model.Clone();
            }
        }

        public static JsmProfileSession Session(UniversalProfile profile, FakeRuntime runtime)
        {
            return JsmProfileSession.FromProfile(profile, runtime, runtime);
        }

        public static string Text(UniversalProfile profile) => JsmMergeTestKit.Json(profile).ToString(Formatting.None);

        public static bool Equivalent(UniversalProfile a, UniversalProfile b)
        {
            return DS4MapperTest.Jsm.Projection.JsmModelEquivalence.AreEquivalent(JsmMergeTestKit.Json(a), JsmMergeTestKit.Json(b));
        }

        // Everything a rejected or failed Apply must leave as it was.
        internal sealed class Snapshot
        {
            private readonly string draft, applied, hash, baseline, undo, undoText, running;
            private readonly bool dirty, unapplied, generated, canUndo;
            private readonly int switches;

            public Snapshot(JsmProfileSession session, FakeRuntime runtime)
            {
                draft = session.DraftText;
                applied = session.AppliedText;
                hash = session.AppliedTextHash;
                baseline = Text(session.Baseline);
                undo = session.UndoModel == null ? null : Text(session.UndoModel);
                undoText = session.UndoText;
                dirty = session.IsDraftDirty;
                unapplied = session.HasUnappliedChanges;
                generated = session.IsGeneratedUnsaved;
                canUndo = session.CanUndo;
                running = runtime?.Running == null ? null : Text(runtime.Running);
                switches = runtime?.Switches.Count ?? 0;
            }

            public void AssertUnchanged(JsmProfileSession session, FakeRuntime runtime, string what)
            {
                Snapshot now = new Snapshot(session, runtime);
                Assert.AreEqual(draft, now.draft, what + ": draft");
                Assert.AreEqual(applied, now.applied, what + ": applied text");
                Assert.AreEqual(hash, now.hash, what + ": applied hash");
                Assert.AreEqual(baseline, now.baseline, what + ": baseline");
                Assert.AreEqual(undo, now.undo, what + ": undo model");
                Assert.AreEqual(undoText, now.undoText, what + ": undo text");
                Assert.AreEqual(dirty, now.dirty, what + ": dirty");
                Assert.AreEqual(unapplied, now.unapplied, what + ": unapplied");
                Assert.AreEqual(generated, now.generated, what + ": generated, unsaved");
                Assert.AreEqual(canUndo, now.canUndo, what + ": can undo");
                Assert.AreEqual(running, now.running, what + ": the running model");
                Assert.AreEqual(switches, now.switches, what + ": the runtime was switched");
            }
        }

        // The settings a typical UI gyro profile carries that JSM cannot say (residue).
        public static void AddUiGyroResidue(UniversalProfile profile)
        {
            JObject settings = (JObject)JsmMergeTestKit.PayloadOf(profile, DS4MapperTest.Universal.UniversalInputId.Gyroscope)["Settings"];
            settings["DeadZone"] = 0.2;
            settings["JitterCompensation"] = true;
            settings["UseMouseOffset"] = true;
        }
    }
}
