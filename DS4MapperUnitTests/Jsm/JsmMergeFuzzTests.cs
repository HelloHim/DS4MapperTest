using DS4MapperTest.Jsm.Interpretation;
using DS4MapperTest.Jsm.Translation;
using DS4MapperTest.Universal.Profiles;
using System.Text;

namespace DS4MapperUnitTests.Jsm
{
    // 2,000 seeded random scripts (valid and invalid lines: every button form, chords,
    // simultaneous and double presses, diagonals, every modifier and event, pad and gyro
    // outputs, stick modes, timing) merged into random migrated templates and the baseline.
    // A merge never throws, always succeeds, and always leaves a valid profile.
    [TestClass]
    public class JsmMergeFuzzTests
    {
        private static readonly string[] Buttons =
        {
            "N", "E", "S", "W", "L", "R", "ZL", "ZR", "ZLF", "ZRF", "-", "+", "HOME", "CAPTURE", "L3", "R3", "MIC", "TOUCH",
            "UP", "DOWN", "LEFT", "RIGHT", "LUP", "LDOWN", "LLEFT", "LRIGHT", "RUP", "RDOWN", "RLEFT", "RRIGHT",
            "SL", "SR", "LSL", "LSR", "RSL", "RSR", "LRING", "MUP", "T1", "TUP", "LEAN_LEFT",
        };

        private static readonly string[] Keys =
        {
            "A", "Q", "1", "F5", "SPACE", "ENTER", "LSHIFT", "CONTROL", "LMOUSE", "RMOUSE", "SCROLLUP", "BACKSPACE",
            "X_A", "X_LB", "PS_CROSS", "PS_PAD_CLICK", "GYRO_OFF", "GYRO_INVERT", "CALIBRATE", "NONE", "NOTAKEY",
        };

        private static readonly string[] Prefixes = { "", "", "", "!", "^", "-" };
        private static readonly string[] Suffixes = { "", "", "\\", "/", "'", "_", "+" };

        private static readonly string[] Settings =
        {
            "VIRTUAL_CONTROLLER = XBOX", "VIRTUAL_CONTROLLER = DS4", "VIRTUAL_CONTROLLER = NONE",
            "LEFT_STICK_MODE = NO_MOUSE", "LEFT_STICK_MODE = AIM", "RIGHT_STICK_MODE = NO_MOUSE", "RIGHT_STICK_MODE = FLICK",
            "HOLD_PRESS_TIME = 120", "HOLD_PRESS_TIME = 333.3", "TURBO_PERIOD = 60", "SIM_PRESS_WINDOW = 75", "DBL_PRESS_WINDOW = 250",
            "ZL_MODE = NO_FULL", "ZR_MODE = MUST_SKIP", "RESET_MAPPINGS", "GYRO_SENS = 2",
        };

        private static string Pick(Random random, string[] values) => values[random.Next(values.Length)];

        private static string Items(Random random)
        {
            int count = random.Next(0, 4);
            StringBuilder text = new StringBuilder();
            for (int i = 0; i < count; i++)
            {
                if (i > 0) text.Append(' ');
                text.Append(Pick(random, Prefixes)).Append(Pick(random, Keys)).Append(Pick(random, Suffixes));
            }

            return text.ToString();
        }

        internal static string Script(Random random)
        {
            StringBuilder text = new StringBuilder();
            int lines = random.Next(1, 12);
            for (int i = 0; i < lines; i++)
            {
                string a = Pick(random, Buttons);
                string b = Pick(random, Buttons);
                switch (random.Next(8))
                {
                    case 0:
                        text.Append(Pick(random, Settings));
                        break;
                    case 1:
                        text.Append(a).Append(',').Append(a).Append(" = ").Append(Items(random));
                        break;
                    case 2:
                        text.Append(a).Append(" + ").Append(b).Append(" = ").Append(Items(random));
                        break;
                    case 3:
                        text.Append(a).Append(',').Append(b).Append(" = ").Append(Items(random));
                        break;
                    case 4:
                        text.Append(a).Append('*').Append(b).Append(" = ").Append(Items(random));
                        break;
                    default:
                        text.Append(a).Append(" = ").Append(Items(random));
                        break;
                }

                text.Append('\n');
            }

            return text.ToString();
        }

        [TestMethod]
        public void RandomScripts_IntoRandomTemplates_AlwaysMergeAndValidate()
        {
            Random random = new Random(5_202);
            List<(string Name, UniversalProfile Profile)> templates = JsmMergeTestKit.Templates().ToList();
            List<string> failures = new List<string>();
            int changed = 0;
            for (int i = 0; i < 2000; i++)
            {
                string script = Script(random);
                int pick = random.Next(templates.Count + 1);
                string name = pick == templates.Count ? "baseline" : templates[pick].Name;
                UniversalProfile model = pick == templates.Count ? JsmMergeTestKit.Baseline() : templates[pick].Profile.Clone();
                try
                {
                    JsmScriptState state = JsmMergeTestKit.State(script);
                    JsmMergeResult result = JsmMergeCompiler.Merge(model, state);
                    if (!result.Succeeded || !UniversalProfileValidator.Validate(result.Model).IsValid)
                    {
                        failures.Add("#" + i + " " + name + ": " + string.Join("; ", result.Diagnostics.Select(d => d.Code + " " + d.Message)) + " <<" + script + ">>");
                        continue;
                    }

                    if (!result.Report.NoChanges) changed++;
                }
                catch (Exception exception)
                {
                    failures.Add("#" + i + " " + name + ": " + exception.GetType().Name + " " + exception.Message + " <<" + script + ">>");
                }

                if (failures.Count >= 5) break;
            }

            Assert.AreEqual(0, failures.Count, string.Join(" || ", failures));
            Assert.IsTrue(changed > 1000, "merges that changed something: " + changed);
        }
    }
}
