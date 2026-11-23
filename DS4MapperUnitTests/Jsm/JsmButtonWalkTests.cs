using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Translation;
using DS4MapperTest.Universal;
using DS4MapperTest.Universal.Profiles;
using System.Text;

namespace DS4MapperUnitTests.Jsm
{
    // Every button of JsmButtonMap bound to its own key in one script, merged into the JSM
    // baseline, then each driven alone in the real mapper: its key goes down once and up once,
    // and no other key moves. A mutation control removes one binding and shows the walk notices.
    [TestClass]
    public class JsmButtonWalkTests
    {
        private static readonly string[] Keys =
        {
            "A", "B", "C", "D", "E", "F", "G", "H", "I", "J", "K", "L", "M", "N", "O", "P", "Q", "R", "S",
            "T", "U", "V", "W", "X", "Y", "Z", "F1", "F2", "F3", "F4", "F5", "F6", "F7", "F8",
            "F9", "F10", "F11", "F12", "F13", "F14", "F15", "F16",
        };

        // The rig cannot drive these: UniversalLegacyBindingMap has no legacy binding for the
        // side buttons, so the runtime drops their bindings (UnsupportedBindings) and no report
        // reaches them. The merge keeps the binding and says so (JSM0411).
        private static readonly JsmButton[] NotDrivable = { JsmButton.LSL, JsmButton.LSR, JsmButton.RSL, JsmButton.RSR };

        // The buttons a press drives. The virtual buttons (stick rings, motion stick, lean, touch stick, touch grid) are
        // worked out from a stick, the gravity or the touchpad and have their own tests (JsmStickRingTests, JsmTouchpadTests,
        // JsmMotionStickTests).
        private static readonly List<JsmButtonTarget> Walked = JsmButtonMap.Targets
            .Where(target => !DS4MapperTest.Universal.Mapping.UniversalLegacyBindingMap.IsVirtualButton(target.Inputs[0])).ToList();

        private static string Script()
        {
            StringBuilder text = new StringBuilder("LEFT_STICK_MODE = NO_MOUSE\nRIGHT_STICK_MODE = NO_MOUSE\nZL_MODE = NO_SKIP\nZR_MODE = NO_SKIP\n");
            for (int i = 0; i < Walked.Count; i++)
            {
                text.Append(Walked[i].Name).Append(" = ").Append(Keys[i]).Append('\n');
            }

            return text.ToString();
        }

        private static string KeyOf(JsmButtonTarget target) => Keys[Walked.IndexOf(target)];

        // Drives one button from t = 10 to t = 100 and returns the timeline.
        private static string Drive(UniversalProfile model, JsmButtonTarget target, UniversalInputId input)
        {
            JsmRig rig = JsmRig.FromModel(model);
            switch (target.Kind)
            {
                case JsmSlotKind.StickDirection:
                    (double x, double y) = target.Direction switch
                    {
                        "Up" => (0.0, 1.0),
                        "Down" => (0.0, -1.0),
                        "Left" => (-1.0, 0.0),
                        _ => (1.0, 0.0),
                    };
                    rig.Tick(10).SetStick(input, x, y).Tick(90).SetStick(input, 0, 0).Tick(100);
                    break;
                case JsmSlotKind.TriggerFullPull:
                    // A full pull is a full trigger and the full pull button together.
                    rig.Tick(10).SetTrigger(target.Inputs[0], 1.0).Press(input).Tick(90).SetTrigger(target.Inputs[0], 0).Release(input).Tick(100);
                    break;
                default:
                    rig.Run(200, (input, 10, 100));
                    break;
            }

            return rig.Describe();
        }

        // The inputs a button is driven through: each input of CAPTURE on its own, the full pull
        // button for ZLF/ZRF.
        private static IEnumerable<UniversalInputId> DriveInputs(JsmButtonTarget target)
        {
            return target.Kind == JsmSlotKind.TriggerFullPull ? new[] { target.Inputs[1] } : target.Inputs;
        }

        [TestMethod]
        public void EveryDrivableButton_FiresItsKeyExactlyOnce()
        {
            JsmMergeResult merge = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), Script());
            List<string> walked = new List<string>();
            foreach (JsmButtonTarget target in Walked)
            {
                if (NotDrivable.Contains(target.Button))
                {
                    Assert.IsFalse(JsmButtonMap.HasRuntimeBinding(target.Inputs[0]), target.Name + " became drivable: walk it");
                    Assert.IsNotNull(JsmMergeTestKit.PayloadOf(merge.Model, target.Inputs[0]), target.Name + " is still merged");
                    continue;
                }

                string key = KeyOf(target);
                foreach (UniversalInputId input in DriveInputs(target))
                {
                    string timeline = Drive(merge.Model, target, input);
                    string own = string.Join(", ", timeline.Split(", ").Where(edge => edge.StartsWith(key + " ", StringComparison.Ordinal)));
                    int down = target.Kind == JsmSlotKind.TriggerFullPull ? 11 : 10;
                    Assert.AreEqual(key + " down@" + down + ", " + key + " up@100", own, target.Name + " via " + input + ": " + timeline);

                    // A full pull is also a soft pull: the soft pull key may fire with it.
                    string companion = target.Button == JsmButton.ZLF ? KeyOf(Target(JsmButton.ZL))
                        : target.Button == JsmButton.ZRF ? KeyOf(Target(JsmButton.ZR)) : null;
                    string[] others = timeline.Split(", ").Where(edge => edge.Length > 0 && !edge.StartsWith(key + " ", StringComparison.Ordinal) &&
                        (companion == null || !edge.StartsWith(companion + " ", StringComparison.Ordinal))).ToArray();
                    Assert.AreEqual(0, others.Length, target.Name + " via " + input + " also moved: " + string.Join(", ", others));
                    walked.Add(target.Name + "/" + input);
                }
            }

            Assert.AreEqual(39, walked.Count, string.Join(" ", walked));
        }

        [TestMethod]
        public void MutationControl_ADroppedBindingIsNoticed()
        {
            JsmMergeResult merge = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), Script());
            JsmButtonTarget south = Target(JsmButton.S);
            string key = KeyOf(south);
            Assert.AreEqual(key + " down@10, " + key + " up@100", Drive(merge.Model, south, UniversalInputId.FaceButtonSouth));

            UniversalProfile mutated = merge.Model.Clone();
            Assert.AreEqual(1, mutated.Bindings.RemoveAll(b => b.ActionSet == 0 && b.ActionLayer == 0 && b.Input == UniversalInputId.FaceButtonSouth));
            Assert.AreEqual("", Drive(mutated, south, UniversalInputId.FaceButtonSouth), "the walk must fail when a binding is dropped");
        }

        private static JsmButtonTarget Target(JsmButton button)
        {
            JsmButtonMap.TryGet(button, out JsmButtonTarget target);
            return target;
        }
    }
}
