using DS4MapperTest.Jsm.Parsing;
using DS4MapperTest.Jsm.Projection;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DS4MapperUnitTests.Jsm
{
    // One test per row of the func to JSM item table, the output rules and Join's behaviour.
    [TestClass]
    public class JsmButtonSlotTests
    {
        internal static string K(string code) => "{\"Type\":\"Keyboard\",\"Code\":\"" + code + "\"}";

        internal static string F(string type, string outputs, string settings = null)
        {
            return "{\"Type\":\"" + type + "\",\"OutputActions\":[" + outputs + "]" + (settings == null ? "" : ",\"Settings\":" + settings) + "}";
        }

        internal static JObject P(params string[] funcs)
        {
            return JObject.Parse("{\"Id\":3,\"ActionMode\":\"ButtonAction\",\"Functions\":[" + string.Join(",", funcs) + "]}");
        }

        private const string Tap150 = "{\"MaxHoldTimeEnabled\":true,\"MaxHoldTimeMs\":150,\"DelayDuration\":40}";

        private static JsmButtonSplit Split(JObject payload, JsmTimingSettings timing = null) => JsmButtonSlot.Split(payload, timing);

        private static void AssertExact(JObject payload, string text)
        {
            JsmButtonSplit split = Split(payload);
            Assert.AreEqual(JsmReadKind.Exact, split.Read.Kind, split.Read.ToString());
            Assert.AreEqual(text, split.Read.Value.Text);
            Assert.IsTrue(split.Funcs.Where(func => func.Role.HasValue).All(func => func.Kind == JsmReadKind.Exact));
        }

        private static JsmButtonSplit AssertUiOnly(JObject payload, string reasonPart, JsmTimingSettings timing = null)
        {
            JsmButtonSplit split = Split(payload, timing);
            Assert.AreEqual(JsmReadKind.UiOnly, split.Read.Kind, split.Read.ToString());
            StringAssert.Contains(split.Read.Reason, reasonPart);
            Assert.IsTrue(split.Read.AffectsFeel);
            return split;
        }

        // ---- NormalPress -----------------------------------------------------

        [TestMethod]
        public void Press_OneKey_IsK()
        {
            AssertExact(P(F("NormalPress", K("A"))), "A");
        }

        [TestMethod]
        public void Press_SeveralKeys_AreStartPressItemsInOrder()
        {
            AssertExact(P(F("NormalPress", K("A") + "," + K("LeftShift") + ",{\"Type\":\"MouseButton\",\"Code\":\"LeftButton\"}")), "A\\ LSHIFT\\ LMOUSE\\");
        }

        [TestMethod]
        public void Press_Turbo_IsExact_AtTurboPeriod()
        {
            AssertExact(P(F("NormalPress", K("A"), "{\"TurboEnabled\":true,\"TurboDurationMs\":80}")), "A+");
            AssertUiOnly(P(F("NormalPress", K("A"), "{\"TurboEnabled\":true,\"TurboDurationMs\":100}")), "differs from TURBO_PERIOD 80");
        }

        [TestMethod]
        public void Press_Toggle_IsExact()
        {
            // A toggled regular press now turns off at the next press, as JSM ^K\ (JsmToggleParityTests).
            AssertExact(P(F("NormalPress", K("A"), "{\"Toggle\":true}")), "^A\\");
        }

        [TestMethod]
        public void Press_FireDelay_IsUiOnly_AndStaysResidue()
        {
            JsmButtonSplit split = AssertUiOnly(P(F("NormalPress", K("A"), "{\"FireDelayMs\":20}")), "fire delay of 20 ms");
            Assert.AreEqual(20, (int)split.Residue.RoleResidueJson(new JsmFuncRole(JsmFuncKind.Press))["settings"]["FireDelayMs"]);
        }

        [TestMethod]
        public void Press_Interruptable_WithHold_IsUiOnly()
        {
            AssertUiOnly(P(F("NormalPress", K("R")), F("HoldPress", K("E"), "{\"HoldTime\":150}")), "Interruptable is on");
        }

        [TestMethod]
        public void Press_InterruptableOff_WithHold_IsExact()
        {
            AssertExact(P(F("NormalPress", K("R"), "{\"Interruptable\":false}"), F("HoldPress", K("E"), "{\"HoldTime\":150}")), "R\\ E_");
        }

        [TestMethod]
        public void Press_LegacyInterruptableOff_OnTheHold_IsExact()
        {
            // ButtonAction.MigrateLegacyInterruptable turns this into a regular press that does not wait.
            AssertExact(P(F("NormalPress", K("R")), F("HoldPress", K("E"), "{\"HoldTime\":150,\"Interruptable\":false}")), "R\\ E_");
        }

        [TestMethod]
        public void Press_Interruptable_WithNothingElse_IsExact()
        {
            AssertExact(P(F("NormalPress", K("R"), "{\"Interruptable\":true}")), "R");
        }

        // ---- HoldPress -------------------------------------------------------

        [TestMethod]
        public void Hold_AtHoldPressTime_IsUnderscore()
        {
            AssertExact(P(F("HoldPress", K("E"), "{\"HoldTime\":150}")), "E_");
        }

        [TestMethod]
        public void Hold_OtherTime_IsUiOnly()
        {
            AssertUiOnly(P(F("HoldPress", K("E"))), "hold time 450 ms differs from HOLD_PRESS_TIME 150");
            Assert.AreEqual(JsmReadKind.Exact, Split(P(F("HoldPress", K("E"), "{\"HoldTime\":200}")), JsmTimingSettings.JsmDefaults.WithHoldPressTime(200)).Read.Kind);
        }

        [TestMethod]
        public void Hold_Turbo_IsUiOnly_AndInstantTapIsExact()
        {
            // K+ is the regular press with turbo now (an intended difference from JSM: it starts at the press), so a
            // Hold Press with turbo has no JSM form.
            AssertUiOnly(P(F("HoldPress", K("E"), "{\"HoldTime\":150,\"TurboEnabled\":true,\"TurboDurationMs\":80}")), "a hold press with turbo has no JSM form");
            AssertExact(P(F("HoldPress", K("E"), "{\"HoldTime\":150,\"InstantTap\":true}")), "!E_");
            AssertUiOnly(P(F("HoldPress", K("E"), "{\"HoldTime\":150,\"InstantTap\":true,\"Toggle\":true}")), "toggled instant tap");
        }

        [TestMethod]
        public void Hold_Toggle_IsExact()
        {
            // A toggled hold now switches when the hold fires, as JSM ^K_ (JsmToggleParityTests).
            AssertExact(P(F("HoldPress", K("E"), "{\"HoldTime\":150,\"Toggle\":true}")), "^E_");
        }

        // ---- Release ---------------------------------------------------------

        [TestMethod]
        public void Tap_IsApostrophe()
        {
            AssertExact(P(F("Release", K("R"), Tap150)), "R'");
        }

        [TestMethod]
        public void TapAndHold_IsTheRESpelling()
        {
            AssertExact(P(F("Release", K("R"), Tap150), F("HoldPress", K("E"), "{\"HoldTime\":150}")), "R' E_");
        }

        [TestMethod]
        public void Tap_Toggle_IsExact()
        {
            AssertExact(P(F("Release", K("R"), "{\"MaxHoldTimeEnabled\":true,\"MaxHoldTimeMs\":150,\"DelayDuration\":40,\"Toggle\":true}")), "^R'");
        }

        [TestMethod]
        public void Tap_PulseNot40_IsUiOnly()
        {
            AssertUiOnly(P(F("Release", K("R"), "{\"MaxHoldTimeEnabled\":true,\"MaxHoldTimeMs\":150}")), "tap pulse lasts 100 ms");
        }

        [TestMethod]
        public void Tap_LimitNotHoldPressTime_IsUiOnly()
        {
            AssertUiOnly(P(F("Release", K("R"), "{\"MaxHoldTimeEnabled\":true,\"DelayDuration\":40}")), "tap limit 250 ms");
        }

        [TestMethod]
        public void Release_Instant_IsBangSlash()
        {
            AssertExact(P(F("Release", K("K"), "{\"DelayDuration\":40}")), "!K/");
        }

        [TestMethod]
        public void Release_Toggle_IsCaretSlash_WhateverTheDelay()
        {
            AssertExact(P(F("Release", K("K"), "{\"Toggle\":true}")), "^K/");
        }

        [TestMethod]
        public void Release_OtherPulse_IsUiOnly()
        {
            AssertUiOnly(P(F("Release", K("K"))), "release pulse lasts 100 ms");
        }

        // ---- StartPress ------------------------------------------------------

        [TestMethod]
        public void Start_40_IsBangBackslash()
        {
            AssertExact(P(F("StartPress", K("K"), "{\"DurationMs\":40}")), "!K\\");
        }

        [TestMethod]
        public void Start_OtherDuration_IsUiOnly()
        {
            AssertUiOnly(P(F("StartPress", K("K"), "{\"DurationMs\":30}")), "instant press lasts 30 ms");
        }

        [TestMethod]
        public void Start_NewlyCreated_IsBangWithNoDurationSetting()
        {
            // A Start/Instant Press made in the UI has JSM's fixed 40 ms, so it is exact.
            AssertExact(P(F("StartPress", K("K"))), "!K\\");
        }

        [TestMethod]
        public void Start_Toggle_IsUiOnly()
        {
            AssertUiOnly(P(F("StartPress", K("K"), "{\"DurationMs\":40,\"Toggle\":true}")), "has no JSM form");
        }

        // ---- DoublePress -----------------------------------------------------

        [TestMethod]
        public void Double_Alone_IsTheDoublePressLine()
        {
            JsmButtonSplit split = Split(P(F("DoublePress", K("X"), "{\"DurationMs\":150,\"FirstPressLimitMs\":150}")));
            Assert.AreEqual(JsmReadKind.Exact, split.Read.Kind, split.Read.ToString());
            Assert.AreEqual("X", split.Read.Value.Text);
            Assert.IsFalse(split.Value.TryFormatBase(out _));
            Assert.IsTrue(split.Value.TryFormatDoublePress(out string text));
            Assert.AreEqual("X", text);
        }

        [TestMethod]
        public void Double_NextToARegularPress_IsExact()
        {
            // The double press now claims its second press, so Interruptable off next to it is
            // JSM (JsmDoublePressParityTests); with no First Press Limit it stays UI only.
            AssertExact(P(F("NormalPress", K("N"), "{\"Interruptable\":false}"), F("DoublePress", K("X"), "{\"DurationMs\":150,\"FirstPressLimitMs\":150}")), "N");
            AssertUiOnly(P(F("NormalPress", K("N"), "{\"Interruptable\":false}"), F("DoublePress", K("X"), "{\"DurationMs\":150}")), "First Press Limit is off");
            AssertUiOnly(P(F("DoublePress", K("X"), "{\"DurationMs\":150,\"FirstPressLimitMs\":200}")), "differs from HOLD_PRESS_TIME 150");
        }

        [TestMethod]
        public void Double_Toggle_IsExact()
        {
            // A toggled double press now flips on each double press, as JSM (JsmToggleParityTests).
            AssertExact(P(F("DoublePress", K("X"), "{\"DurationMs\":150,\"FirstPressLimitMs\":150,\"Toggle\":true}")), "^X\\");
        }

        [TestMethod]
        public void Double_OtherWindow_IsUiOnly()
        {
            AssertUiOnly(P(F("DoublePress", K("X"), "{\"DurationMs\":200}")), "DBL_PRESS_WINDOW 150");
        }

        // ---- SimultaneousPress -----------------------------------------------

        [TestMethod]
        public void Simultaneous_IsExactPerSlot_TheMergeChecksThePartner()
        {
            // The pairing now follows JSM (JsmSimultaneousParityTests); a half is exact on its own
            // slot, and JsmMergeCompiler.Read checks the partner holds the mirrored half.
            JsmButtonSplit split = Split(P(F("NormalPress", K("LeftShift"), "{\"Interruptable\":false}"),
                F("SimultaneousPress", K("Q"), "{\"Trigger\":\"BtnEast\",\"SimultaneousPressTimeMs\":50}")));
            Assert.AreEqual(JsmReadKind.Exact, split.Read.Kind, split.Read.ToString());
            Assert.IsTrue(split.NeedsMirrorCheck);
            Assert.IsTrue(split.Value.Has(new JsmFuncRole(JsmFuncKind.Simultaneous, (uint)DS4MapperTest.MapperUtil.JoypadActionCodes.BtnEast)));
        }

        // ---- residue funcs and outputs ---------------------------------------

        [TestMethod]
        public void ResidueFuncs_KeepTheLineExact_AndAreNoted()
        {
            JsmButtonSplit split = Split(P(F("NormalPress", K("A")), F("ChordedPress", K("B"), "{\"Trigger\":\"BtnEast\"}"), F("Analog", "")));
            Assert.AreEqual(JsmReadKind.Exact, split.Read.Kind, split.Read.ToString());
            Assert.AreEqual(2, split.ResidueNotes.Count);
            Assert.AreEqual(2, split.Residue.ResidueFuncs.Count);
        }

        [TestMethod]
        public void OnlyResidueFuncs_IsDefault()
        {
            Assert.AreEqual(JsmReadKind.Default, Split(P(F("ChordedPress", K("B"), "{\"Trigger\":\"BtnEast\"}"))).Read.Kind);
        }

        [TestMethod]
        public void SecondFuncOfARole_IsNoted_AndGoesWithTheRole()
        {
            JObject payload = P(F("NormalPress", K("A")), F("HoldPress", K("E"), "{\"HoldTime\":150}"), F("NormalPress", K("B")));
            JsmButtonSplit split = Split(payload);
            Assert.AreEqual("A", split.Value.Item(new JsmFuncRole(JsmFuncKind.Press)).Outputs.Single().JsmName);
            Assert.AreEqual(1, split.Residue.Duplicates.Count);

            JObject withoutPress = JsmButtonSlot.Join(split.Value.Without(new JsmFuncRole(JsmFuncKind.Press)), split.Residue);
            Assert.AreEqual(1, ((JArray)withoutPress["Functions"]).Count, withoutPress.ToString(Formatting.None));
        }

        [TestMethod]
        public void Output_WithoutJsmName_IsUiOnly()
        {
            AssertUiOnly(P(F("NormalPress", K("Pause"))), "'Pause' has no JSM name");
        }

        [TestMethod]
        public void Output_TheLoaderDrops_IsUiOnly()
        {
            AssertUiOnly(P(F("NormalPress", K("OEM1"))), "'OEM1' loads as no output at all");
        }

        [TestMethod]
        public void Output_WithASetting_IsUiOnly()
        {
            AssertUiOnly(P(F("NormalPress", "{\"Type\":\"MouseWheel\",\"Code\":\"WheelUp\",\"Settings\":{\"TickTime\":50}}")), "output setting 'Settings'");
            AssertUiOnly(P(F("NormalPress", "{\"Type\":\"GamepadControl\",\"PadOutput\":\"X360_A\",\"Settings\":{\"Negative\":true}}")), "output setting 'Settings'");
        }

        [TestMethod]
        public void Output_OtherTypeBeforeOrBetweenKeys_IsUiOnly()
        {
            AssertUiOnly(P(F("NormalPress", "{\"Type\":\"Wait\",\"Period\":50}," + K("A"))), "the order matters");
            AssertUiOnly(P(F("NormalPress", K("A") + ",{\"Type\":\"Wait\",\"Period\":50}," + K("B"))), "the order matters");
        }

        [TestMethod]
        public void Output_OtherTypeAfterTheKeys_KeepsTheLineExact()
        {
            JsmButtonSplit split = Split(P(F("NormalPress", K("A") + ",{\"Type\":\"CameraTurn\",\"Angle\":90,\"Duration\":50},{\"Type\":\"Wait\",\"Period\":50}")));
            Assert.AreEqual(JsmReadKind.Exact, split.Read.Kind, split.Read.ToString());
            Assert.AreEqual("A", split.Read.Value.Text);
            Assert.AreEqual(2, split.ResidueNotes.Count);
        }

        [TestMethod]
        public void Output_EmptyIsInert()
        {
            AssertExact(P(F("NormalPress", "{\"Type\":\"Empty\"}," + K("A"))), "A");
            Assert.AreEqual(JsmReadKind.Default, Split(P(F("NormalPress", "{\"Type\":\"Empty\"}"))).Read.Kind);
        }

        [TestMethod]
        public void Output_GamepadAndMouse_HaveJsmNames()
        {
            AssertExact(P(F("NormalPress", "{\"Type\":\"GamepadControl\",\"PadOutput\":\"BtnSouth\"}," +
                "{\"Type\":\"MouseWheel\",\"Code\":\"WheelDown\"},{\"Type\":\"MouseButton\",\"Code\":\"XButton1\"}," + K("Return"))),
                "X_A\\ SCROLLDOWN\\ BMOUSE\\ ENTER\\");
        }

        [TestMethod]
        public void AMinusKey_NextToOtherKeys_HasNoSpelling()
        {
            // JoyShockMapper reads "-\" as the release-only modifier on the key "\".
            AssertExact(P(F("NormalPress", K("Minus"))), "-");
            AssertUiOnly(P(F("NormalPress", K("Minus") + "," + K("A"))), "would read '-\\ A\\' as something else");
        }

        [TestMethod]
        public void EmptySlots_AreDefault()
        {
            Assert.AreEqual(JsmReadKind.Default, Split(P()).Read.Kind);
            Assert.AreEqual(JsmReadKind.Default, Split(P(F("NormalPress", ""))).Read.Kind);
            Assert.AreEqual(JsmReadKind.Default, Split(JObject.Parse("{\"Id\":1,\"ActionMode\":\"ButtonNoAction\"}")).Read.Kind);
        }

        [TestMethod]
        public void NotASlot_Throws()
        {
            Assert.ThrowsExactly<ArgumentException>(() => Split(JObject.Parse("{\"Id\":1,\"ActionMode\":\"StickMouseAction\"}")));
        }

        // ---- Join ------------------------------------------------------------

        [TestMethod]
        public void Join_UpdatesTheFuncOfARoleInPlace_KeepingItsResidue()
        {
            JObject payload = P(F("ChordedPress", K("C"), "{\"Trigger\":\"BtnEast\"}"),
                "{\"Type\":\"NormalPress\",\"Note\":\"kept\",\"OutputActions\":[" + K("A") + ",{\"Type\":\"Wait\",\"Period\":5}],\"Settings\":{\"FireDelayMs\":7,\"Zz\":1}}");
            JsmButtonSplit split = Split(payload);
            JsmButtonSlot value = new JsmButtonSlot(new[] { new JsmSlotItem(new JsmFuncRole(JsmFuncKind.Press), new[] { JsmSlotOutput.FromJsmName("B") }, toggle: true) });

            JObject joined = JsmButtonSlot.Join(value, split.Residue);

            JArray funcs = (JArray)joined["Functions"];
            Assert.AreEqual("ChordedPress", (string)funcs[0]["Type"]);
            JObject press = (JObject)funcs[1];
            Assert.AreEqual("kept", (string)press["Note"]);
            Assert.AreEqual(7, (int)press["Settings"]["FireDelayMs"]);
            Assert.AreEqual(1, (int)press["Settings"]["Zz"]);
            Assert.IsTrue((bool)press["Settings"]["Toggle"]);
            Assert.AreEqual("[{\"Type\":\"Keyboard\",\"Code\":\"B\"},{\"Type\":\"Wait\",\"Period\":5}]", press["OutputActions"].ToString(Formatting.None),
                "value outputs first, residue outputs after in their order");
        }

        [TestMethod]
        public void Join_KeepsTheProfilesSpellingOfAnUnchangedKey()
        {
            JObject payload = P(F("NormalPress", K("Return") + "," + K("A")));
            JsmButtonSplit split = Split(payload);
            JsmButtonSlot reordered = new JsmButtonSlot(new[] { new JsmSlotItem(new JsmFuncRole(JsmFuncKind.Press),
                new[] { JsmSlotOutput.FromJsmName("A"), JsmSlotOutput.FromJsmName("ENTER") }) });
            JObject joined = JsmButtonSlot.Join(reordered, split.Residue);
            Assert.AreEqual("[{\"Type\":\"Keyboard\",\"Code\":\"A\"},{\"Type\":\"Keyboard\",\"Code\":\"Return\"}]",
                joined["Functions"][0]["OutputActions"].ToString(Formatting.None));
        }

        [TestMethod]
        public void Join_CreatesAMissingRole_WithTheJsmBaseline()
        {
            JsmButtonSplit split = Split(JObject.Parse("{\"Id\":9,\"Name\":\"n\",\"ActionMode\":\"ButtonNoAction\"}"));
            JsmButtonSlot slot = JsmButtonSlot.FromBinding(JsmBindingValueParser.Parse("R E").Value, null, out IReadOnlyList<string> problems);
            Assert.AreEqual(0, problems.Count);

            JObject joined = JsmButtonSlot.Join(slot, split.Residue, JsmTimingSettings.JsmDefaults.WithHoldPressTime(200));

            Assert.AreEqual("{\"Id\":9,\"Name\":\"n\",\"ActionMode\":\"ButtonAction\",\"Functions\":[" +
                "{\"Type\":\"Release\",\"OutputActions\":[{\"Type\":\"Keyboard\",\"Code\":\"R\"}],\"Settings\":{\"MaxHoldTimeEnabled\":true,\"MaxHoldTimeMs\":200,\"DelayDuration\":40}}," +
                "{\"Type\":\"HoldPress\",\"OutputActions\":[{\"Type\":\"Keyboard\",\"Code\":\"E\"}],\"Settings\":{\"HoldTime\":200}}]}",
                joined.ToString(Formatting.None));

            JObject press = JsmButtonSlot.Join(JsmButtonSlot.FromBinding(JsmBindingValueParser.Parse("A").Value, null, out _), split.Residue);
            Assert.IsFalse((bool)press["Functions"][0]["Settings"]["Interruptable"], "a regular press made from text never waits");
        }

        [TestMethod]
        public void Join_RemovesARoleWithItsResidue_AndAnEmptyButtonBecomesButtonNoAction()
        {
            JObject payload = JObject.Parse("{\"Id\":4,\"Name\":\"keep\",\"ActionMode\":\"ButtonAction\",\"Functions\":[" +
                F("NormalPress", K("A"), "{\"FireDelayMs\":9}") + "]}");
            JsmButtonSplit split = Split(payload);

            JObject joined = JsmButtonSlot.Join(JsmButtonSlot.Empty, split.Residue);

            Assert.AreEqual("{\"Id\":4,\"Name\":\"keep\",\"ActionMode\":\"ButtonNoAction\"}", joined.ToString(Formatting.None));
        }

        [TestMethod]
        public void Join_OfAnotherFunctionsHolder_KeepsItsKeys()
        {
            JObject trigger = JObject.Parse("{\"Id\":2,\"ActionMode\":\"TriggerButtonAction\",\"Functions\":[" + F("NormalPress", K("A")) + "],\"Settings\":{\"DeadZone\":0.3}}");
            JObject joined = JsmButtonSlot.Join(JsmButtonSlot.Empty, Split(trigger).Residue);
            Assert.AreEqual("{\"Id\":2,\"ActionMode\":\"TriggerButtonAction\",\"Functions\":[],\"Settings\":{\"DeadZone\":0.3}}", joined.ToString(Formatting.None));
        }

        // ---- text conversions --------------------------------------------------

        [TestMethod]
        public void FromBinding_MapsTheEventsOfTable22()
        {
            JsmButtonSlot slot = JsmButtonSlot.FromBinding(JsmBindingValueParser.Parse("A\\ !B\\ C' D_ ^E/").Value,
                JsmBindingValueParser.Parse("X").Value, out IReadOnlyList<string> problems);
            Assert.AreEqual(0, problems.Count, string.Join("; ", problems));
            Assert.AreEqual("Press[A] | Start[B] time jsm | Tap[C] time jsm delay 40 | Hold[D] time jsm | Release[E] toggle delay 40 | Double[X] time jsm limit jsm",
                slot.ToString());

            JsmButtonSlot turbo = JsmButtonSlot.FromBinding(JsmBindingValueParser.Parse("F+").Value, null, out problems);
            Assert.AreEqual("Press[F] turbo period jsm", turbo.ToString());
            Assert.AreEqual("Press[F] turbo period 80", turbo.Resolve(JsmTimingSettings.JsmDefaults).ToString());

            JsmButtonSlot instant = JsmButtonSlot.FromBinding(JsmBindingValueParser.Parse("!G+ !H_").Value, null, out problems);
            Assert.AreEqual(0, problems.Count, string.Join("; ", problems));
            Assert.AreEqual("Start[G] turbo time jsm period jsm | Hold[H] instant time jsm", instant.ToString());

            // D_ and !D_ would need one HoldPress with and without instant tap.
            JsmButtonSlot.FromBinding(JsmBindingValueParser.Parse("D_ !E_").Value, null, out problems);
            Assert.AreEqual(1, problems.Count);
        }

        [TestMethod]
        public void FromBinding_ReportsWhatHasNoAppFunc()
        {
            JsmButtonSlot.FromBinding(JsmBindingValueParser.Parse("CALIBRATE -K !L_ GYRO_OFF").Value, null, out IReadOnlyList<string> problems);
            Assert.AreEqual(3, problems.Count, string.Join("; ", problems));
        }

        // Every exact read parses back, through the text, to the value it came
        // from (Release toggles excepted: their pulse length is not spoken).
        [TestMethod]
        public void ExactReads_ReparseToTheSameValue()
        {
            int exact = 0;
            foreach (JsmSlotCorpus.Slot corpusSlot in JsmSlotCorpus.TemplateSlots().Concat(JsmSlotCorpus.Generated()))
            {
                JsmButtonSplit split = JsmButtonSlot.Split(corpusSlot.Json);
                if (split.Read.Kind != JsmReadKind.Exact) continue;
                if (split.Value.Items.Any(item => item.Role.Kind == JsmFuncKind.Release && item.Toggle)) continue;
                // A simultaneous press is said by its own "A+B" line (JsmMergeCompiler.Read checks the pair).
                JsmButtonSlot spoken = new JsmButtonSlot(split.Value.Items.Where(item => item.Role.Kind != JsmFuncKind.Simultaneous));
                if (spoken.IsEmpty) continue;
                exact++;
                bool hasBase = split.Value.TryFormatBase(out string baseText);
                bool hasDouble = split.Value.TryFormatDoublePress(out string doubleText);
                JsmButtonSlot reparsed = JsmButtonSlot.FromBinding(hasBase ? JsmBindingValueParser.Parse(baseText).Value : null,
                    hasDouble ? JsmBindingValueParser.Parse(doubleText).Value : null, out IReadOnlyList<string> problems);
                Assert.AreEqual(0, problems.Count, corpusSlot + ": " + string.Join("; ", problems));
                Assert.AreEqual(spoken, reparsed.Resolve(JsmTimingSettings.JsmDefaults), corpusSlot.ToString());
            }

            Assert.IsTrue(exact > 400, "exact reads: " + exact);
        }
    }
}
