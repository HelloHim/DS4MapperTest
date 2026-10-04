using DS4MapperTest.Jsm.Document;
using DS4MapperTest.Jsm.Parsing;
using System.Text;

namespace DS4MapperUnitTests.Jsm
{
    [TestClass]
    public class JsmBindingValueParserTests
    {
        private static JsmBindingParseResult Parse(string text)
        {
            return JsmBindingValueParser.Parse(text);
        }

        private static string[] Codes(JsmBindingParseResult result)
        {
            return JsmTestHelpers.Codes(result.Diagnostics);
        }

        // Each case: the value text and the items it must produce, written
        // "Action|Key|Event" with the names of JsmActionModifier and JsmEventModifier.
        private static readonly (string text, string[] items)[] StructureCases =
        {
            // README 1.1
            ("R E", new[] { "None|R|TapPress", "None|E|HoldPress" }),
            ("R NONE", new[] { "None|R|TapPress", "None|NONE|HoldPress" }),

            // README 1.2, the example block
            ("^RMOUSE\\ RMOUSE_", new[] { "Toggle|RMOUSE|StartPress", "None|RMOUSE|HoldPress" }),
            ("!C\\ !C/", new[] { "Instant|C|StartPress", "Instant|C|ReleasePress" }),
            ("!1\\ 1", new[] { "Instant|1|StartPress", "None|1|HoldPress" }),
            ("R E\\", new[] { "None|R|TapPress", "None|E|StartPress" }),
            ("SPACE+", new[] { "None|SPACE|TurboPress" }),
            ("!1\\ LMOUSE+ !Q/", new[] { "Instant|1|StartPress", "None|LMOUSE|TurboPress", "Instant|Q|ReleasePress" }),
            ("!ENTER\\ LSHIFT\\ !G\\ !L\\ !SPACE\\ !H\\ !F\\ !ENTER/", new[]
            {
                "Instant|ENTER|StartPress", "None|LSHIFT|StartPress", "Instant|G|StartPress", "Instant|L|StartPress",
                "Instant|SPACE|StartPress", "Instant|H|StartPress", "Instant|F|StartPress", "Instant|ENTER|ReleasePress",
            }),
            ("BACKSPACE+", new[] { "None|BACKSPACE|TurboPress" }),

            // Other README examples
            ("LSHIFT", new[] { "None|LSHIFT|StartPress" }),
            ("Q NONE", new[] { "None|Q|TapPress", "None|NONE|HoldPress" }),
            ("LMOUSE ^LMOUSE", new[] { "None|LMOUSE|TapPress", "Toggle|LMOUSE|HoldPress" }),
            ("LMOUSE'", new[] { "None|LMOUSE|TapPress" }),
            ("!E\\", new[] { "Instant|E|StartPress" }),
            ("GYRO_OFF GYRO_INVERT", new[] { "None|GYRO_OFF|TapPress", "None|GYRO_INVERT|HoldPress" }),
            ("LCONTROL NONE", new[] { "None|LCONTROL|TapPress", "None|NONE|HoldPress" }),
            ("V G", new[] { "None|V|TapPress", "None|G|HoldPress" }),
            ("CONTROL\\ LWINDOWS\\ O\\", new[] { "None|CONTROL|StartPress", "None|LWINDOWS|StartPress", "None|O|StartPress" }),
            ("LALT\\ !TAB\\", new[] { "None|LALT|StartPress", "Instant|TAB|StartPress" }),
            ("X_UP", new[] { "None|X_UP|StartPress" }),
            ("F10", new[] { "None|F10|StartPress" }),

            // Empty and spacing
            ("", new string[0]),
            ("   ", new string[0]),
            ("  R   E  ", new[] { "None|R|TapPress", "None|E|HoldPress" }),
        };

        [TestMethod]
        public void Structure_OfTheReadmeAndOtherExamples()
        {
            foreach ((string text, string[] items) in StructureCases)
            {
                JsmBindingParseResult result = Parse(text);

                CollectionAssert.AreEqual(items, JsmTestHelpers.Describe(result.Value), $"\"{text}\"");
                Assert.IsFalse(result.HasErrors, $"\"{text}\" should be valid: {string.Join(", ", Codes(result))}");
                Assert.AreEqual(items.Length == 0, result.Value.IsEmpty, text);
            }
        }

        [TestMethod]
        public void EventModifier_ExplicitVersusDefaulted()
        {
            JsmBindingValue explicitStart = Parse("A\\").Value;
            JsmBindingValue defaultStart = Parse("A").Value;
            JsmBindingValue tapThenHold = Parse("A B").Value;

            Assert.IsTrue(explicitStart.Items[0].EventExplicit);
            Assert.IsFalse(defaultStart.Items[0].EventExplicit);
            Assert.IsFalse(tapThenHold.Items[0].EventExplicit);
            Assert.IsFalse(tapThenHold.Items[1].EventExplicit);
            Assert.AreEqual(JsmEventModifier.StartPress, defaultStart.Items[0].Event);
        }

        [TestMethod]
        public void Spans_AreColumnsOfTheParsedText()
        {
            JsmBindingValue value = Parse("  !C\\  ^RMOUSE_ ").Value;

            JsmBindingItem first = value.Items[0];
            Assert.AreEqual(new JsmSpan(2, 3), first.Span);
            Assert.AreEqual(new JsmSpan(2, 1), first.ActionSpan);
            Assert.AreEqual(new JsmSpan(3, 1), first.KeySpan);
            Assert.AreEqual(new JsmSpan(4, 1), first.EventSpan);

            JsmBindingItem second = value.Items[1];
            Assert.AreEqual(new JsmSpan(7, 8), second.Span);
            Assert.AreEqual(new JsmSpan(8, 6), second.KeySpan);
            Assert.AreEqual(new JsmSpan(14, 1), second.EventSpan);
        }

        // ---- The ambiguities of JSM_PLAN.md 4.4, one test each ---------------

        [TestMethod]
        public void Ambiguity_PlusKeyFollowedByTurbo()
        {
            CollectionAssert.AreEqual(new[] { "None|+|TurboPress" }, JsmTestHelpers.Describe(Parse("++").Value));
            CollectionAssert.AreEqual(new[] { "None|+|StartPress" }, JsmTestHelpers.Describe(Parse("+").Value));
            Assert.IsTrue(Parse("++").Value.Items[0].EventExplicit);
            Assert.AreEqual(JsmKeyKind.Key, Parse("++").Value.Items[0].KeyKind);
        }

        [TestMethod]
        public void Ambiguity_MinusIsAKeyAloneAndAnActionModifierBeforeAKey()
        {
            CollectionAssert.AreEqual(new[] { "None|-|StartPress" }, JsmTestHelpers.Describe(Parse("-").Value),
                "alone, '-' backtracks to the minus key");
            CollectionAssert.AreEqual(new[] { "Release|LALT|StartPress" }, JsmTestHelpers.Describe(Parse("-LALT").Value));
            CollectionAssert.AreEqual(new[] { "Release|-|StartPress" }, JsmTestHelpers.Describe(Parse("--").Value));
            CollectionAssert.AreEqual(new[] { "Release|+|StartPress" }, JsmTestHelpers.Describe(Parse("-+").Value),
                "'-+' reads '-' as the action modifier and '+' as the key");
        }

        [TestMethod]
        public void Ambiguity_BackslashAsAKeyFollowedByBackslash()
        {
            CollectionAssert.AreEqual(new[] { "None|\\|StartPress" }, JsmTestHelpers.Describe(Parse("\\\\").Value));
            Assert.IsTrue(Parse("\\\\").Value.Items[0].EventExplicit, "the second backslash is the event modifier");
            CollectionAssert.AreEqual(new[] { "None|\\|StartPress" }, JsmTestHelpers.Describe(Parse("\\").Value));
            Assert.IsFalse(Parse("\\").Value.Items[0].EventExplicit, "a lone backslash is the key");
        }

        [TestMethod]
        public void Ambiguity_ApostropheAsAKey()
        {
            CollectionAssert.AreEqual(new[] { "None|'|StartPress" }, JsmTestHelpers.Describe(Parse("'").Value));
            CollectionAssert.AreEqual(new[] { "None|'|TapPress" }, JsmTestHelpers.Describe(Parse("''").Value));
            Assert.AreEqual(JsmKeyKind.Key, Parse("'").Value.Items[0].KeyKind);
        }

        [TestMethod]
        public void Ambiguity_TheDesktopConfigLine()
        {
            // Desktop.txt: "+ = LALT\ !TAB\           # Task view"
            JsmLine line = JsmTestHelpers.ParseLine("+ = LALT\\ !TAB\\           # Task view");

            Assert.AreEqual("+", JsmTestHelpers.TextOf(line, line.Name));
            CollectionAssert.AreEqual(new[] { "None|LALT|StartPress", "Instant|TAB|StartPress" },
                JsmTestHelpers.Describe(line.Binding));
            Assert.AreEqual(0, line.Diagnostics.Count);
        }

        [TestMethod]
        public void Ambiguity_UnderscoreAtTheEndOfAKeyIsTheHoldModifier()
        {
            CollectionAssert.AreEqual(new[] { "None|RMOUSE|HoldPress" }, JsmTestHelpers.Describe(Parse("RMOUSE_").Value));
            CollectionAssert.AreEqual(new[] { "None|SCROLL_LOCK|StartPress" }, JsmTestHelpers.Describe(Parse("SCROLL_LOCK").Value));
            CollectionAssert.AreEqual(new[] { "None|CAPS_LOCK|HoldPress" }, JsmTestHelpers.Describe(Parse("CAPS_LOCK_").Value));
        }

        // ---- Rules ----------------------------------------------------------

        [TestMethod]
        public void Rule_QuotedCommand_IsMadeInstant()
        {
            JsmBindingItem implied = Parse("\"GyroConfigs/walk.txt\"").Value.Items[0];

            Assert.AreEqual(JsmKeyKind.Command, implied.KeyKind);
            Assert.AreEqual(JsmActionModifier.Instant, implied.Action);
            Assert.IsTrue(implied.ActionImplied);
            Assert.IsFalse(Parse("\"GyroConfigs/walk.txt\"").HasErrors);

            JsmBindingItem written = Parse("!\"RESET_MAPPINGS\"").Value.Items[0];
            Assert.AreEqual(JsmActionModifier.Instant, written.Action);
            Assert.IsFalse(written.ActionImplied);
            Assert.AreEqual("\"RESET_MAPPINGS\"", written.Key);
        }

        [TestMethod]
        public void Rule_Calibrate_DefaultsToToggleOnTapAndRelease()
        {
            JsmBindingValue tapAndHold = Parse("CALIBRATE CALIBRATE").Value;
            Assert.AreEqual(JsmActionModifier.Toggle, tapAndHold.Items[0].Action);
            Assert.IsTrue(tapAndHold.Items[0].ActionImplied);
            Assert.AreEqual(JsmActionModifier.None, tapAndHold.Items[1].Action, "hold does not default to toggle");

            JsmBindingParseResult release = Parse("CALIBRATE/");
            Assert.AreEqual(JsmActionModifier.Toggle, release.Value.Items[0].Action);
            Assert.IsFalse(release.HasErrors, "the implied toggle satisfies the release rule");

            Assert.AreEqual(JsmActionModifier.None, Parse("CALIBRATE").Value.Items[0].Action);
            Assert.AreEqual(JsmActionModifier.Instant, Parse("!CALIBRATE'").Value.Items[0].Action);
        }

        [TestMethod]
        public void Rule_NonJsmCharactersAreSingleCharacterKeys()
        {
            foreach (char punctuation in JsmKeyNames.PunctuationKeys)
            {
                JsmBindingParseResult result = Parse(punctuation.ToString());

                Assert.IsFalse(result.HasErrors, "'" + punctuation + "' is a key");
                Assert.AreEqual(JsmKeyKind.Key, result.Value.Items[0].KeyKind);
            }
        }

        // ---- Errors ---------------------------------------------------------

        [TestMethod]
        public void Error_ReleaseWithoutActionModifier_IsJsm0303()
        {
            CollectionAssert.AreEqual(new[] { JsmDiagnosticCodes.ReleaseNeedsActionModifier }, Codes(Parse("A/")));
            Assert.IsFalse(Parse("!A/").HasErrors);
            Assert.IsFalse(Parse("-A/").HasErrors);
            Assert.IsFalse(Parse("^A/").HasErrors);

            JsmDiagnostic diagnostic = Parse("A B/").Diagnostics.Single();
            Assert.AreEqual(new JsmSpan(3, 1), diagnostic.Span, "points at the '/'");
        }

        [TestMethod]
        public void Error_ThreeItemsWithoutModifiers_IsJsm0304()
        {
            CollectionAssert.AreEqual(new[] { JsmDiagnosticCodes.TooManyItems }, Codes(Parse("A B C")));
            Assert.IsFalse(Parse("A B C\\").HasErrors);
            Assert.IsFalse(Parse("A\\ B\\ C\\").HasErrors);
            Assert.AreEqual(2, Codes(Parse("A B C D")).Length);
            Assert.AreEqual(JsmEventModifier.Unresolved, Parse("A B C").Value.Items[2].Event);
        }

        [TestMethod]
        public void Error_UnterminatedQuote_IsJsm0001()
        {
            CollectionAssert.Contains(Codes(Parse("\"abc")), JsmDiagnosticCodes.UnterminatedQuote);
            CollectionAssert.Contains(Codes(Parse("\"")), JsmDiagnosticCodes.UnterminatedQuote);
            CollectionAssert.Contains(Codes(Parse("A \"x")), JsmDiagnosticCodes.UnterminatedQuote);
            Assert.IsFalse(Codes(Parse("\"abc\"")).Contains(JsmDiagnosticCodes.UnterminatedQuote));
        }

        [TestMethod]
        public void Error_CommandNotInstant_IsJsm0305()
        {
            CollectionAssert.AreEqual(new[] { JsmDiagnosticCodes.CommandMustBeInstant }, Codes(Parse("^\"cmd\"")));
            CollectionAssert.AreEqual(new[] { JsmDiagnosticCodes.CommandMustBeInstant }, Codes(Parse("-\"cmd\"")));
            Assert.IsFalse(Parse("!\"cmd\"").HasErrors);
        }

        [TestMethod]
        public void Error_UnknownKey_IsJsm0301_WithSuggestions()
        {
            JsmBindingParseResult result = Parse("LMOSE");

            JsmDiagnostic diagnostic = result.Diagnostics.Single();
            Assert.AreEqual(JsmDiagnosticCodes.UnknownKey, diagnostic.Code);
            CollectionAssert.Contains(diagnostic.Suggestions.ToArray(), "LMOUSE");
            Assert.AreEqual(new JsmSpan(0, 5), diagnostic.Span);

            CollectionAssert.AreEqual(new[] { JsmDiagnosticCodes.UnknownKey }, Codes(Parse("FOO")));
            CollectionAssert.AreEqual(new[] { JsmDiagnosticCodes.UnknownKey }, Codes(Parse("\"\"")));
            CollectionAssert.AreEqual(new[] { JsmDiagnosticCodes.UnknownKey }, Codes(Parse("F30")));
            CollectionAssert.AreEqual(new[] { JsmDiagnosticCodes.UnknownKey }, Codes(Parse("é")));
        }

        [TestMethod]
        public void TrailingText_AfterAnItem_IsJsm0307_AWarning_AndTheParseIsKept()
        {
            // JSM's loop ends at the first text its expression cannot match, without a failbit.
            JsmBindingParseResult result = Parse("R e");

            CollectionAssert.AreEqual(new[] { "None|R|TapPress" }, JsmTestHelpers.Describe(result.Value),
                "the first item is a tap because JSM sees leftover text");
            CollectionAssert.AreEqual(new[] { JsmDiagnosticCodes.TrailingTextIgnored }, Codes(result));
            Assert.IsFalse(result.HasErrors);
            Assert.AreEqual(JsmSeverity.Warning, result.Diagnostics[0].Severity);
            Assert.AreEqual(new JsmSpan(2, 1), result.Diagnostics[0].Span);

            JsmBindingParseResult many = Parse("A B e f  ");
            CollectionAssert.AreEqual(new[] { "None|A|TapPress", "None|B|HoldPress" }, JsmTestHelpers.Describe(many.Value));
            CollectionAssert.AreEqual(new[] { JsmDiagnosticCodes.TrailingTextIgnored }, Codes(many));
            Assert.AreEqual(new JsmSpan(4, 3), many.Diagnostics[0].Span, "from the first unreadable word to the last non space");

            CollectionAssert.AreEqual(new[] { JsmDiagnosticCodes.TrailingTextIgnored }, Codes(Parse("LMOUSE lmouse")));
            CollectionAssert.AreEqual(new[] { "None|A|StartPress" }, JsmTestHelpers.Describe(Parse("A\\ x").Value));
        }

        [TestMethod]
        public void TrailingText_WhenNothingWasRead_IsAnUnknownKey()
        {
            // JSM would produce an empty binding; that is a typo, not tolerable trailing text.
            JsmBindingParseResult result = Parse("lmouse");

            Assert.AreEqual(0, result.Value.Items.Count);
            CollectionAssert.AreEqual(new[] { JsmDiagnosticCodes.UnknownKey }, Codes(result));
            CollectionAssert.Contains(result.Diagnostics[0].Suggestions.ToArray(), "LMOUSE");
            Assert.IsTrue(result.HasErrors);
        }

        [TestMethod]
        public void TrailingText_PartialUppercaseKeysStillMatchLikeTheRegularExpression()
        {
            // "Foo": \w*[0-9A-Z] backtracks to the key "F"; "oo" is then unreadable trailing text.
            JsmBindingParseResult result = Parse("R Foo");

            CollectionAssert.AreEqual(new[] { "None|R|TapPress", "None|F|HoldPress" }, JsmTestHelpers.Describe(result.Value));
            CollectionAssert.AreEqual(new[] { JsmDiagnosticCodes.TrailingTextIgnored }, Codes(result));
        }

        [TestMethod]
        public void TrailingText_IsAWarningSoTheLineStatusStaysUsable()
        {
            JsmLine line = JsmTestHelpers.ParseLine("S = R e");

            Assert.AreEqual(JsmLineStatus.Ok, line.Status);
            JsmTestHelpers.AssertHasCode("S = R e", JsmDiagnosticCodes.TrailingTextIgnored);
            JsmTestHelpers.AssertHasNoErrors("S = R e");
        }

        [TestMethod]
        public void Error_ModifierWithoutKey_IsJsm0302()
        {
            CollectionAssert.AreEqual(new[] { JsmDiagnosticCodes.ModifierWithoutKey }, Codes(Parse("!")));
            CollectionAssert.AreEqual(new[] { JsmDiagnosticCodes.ModifierWithoutKey }, Codes(Parse("^")));
            CollectionAssert.AreEqual(new[] { JsmDiagnosticCodes.ModifierWithoutKey }, Codes(Parse("E !")));
            Assert.IsFalse(Parse("E -").HasErrors, "a '-' with no key after it is the minus key");
        }

        [TestMethod]
        public void Error_MalformedRumble_IsJsm0306()
        {
            CollectionAssert.AreEqual(new[] { JsmDiagnosticCodes.MalformedRumble }, Codes(Parse("R80G0")));
            CollectionAssert.AreEqual(new[] { JsmDiagnosticCodes.MalformedRumble }, Codes(Parse("RFFFG")));
            Assert.IsFalse(Parse("R8000").HasErrors);
            Assert.IsFalse(Parse("RFFFF").HasErrors);
            Assert.AreEqual(JsmKeyKind.Rumble, Parse("R8000").Value.Items[0].KeyKind);
            Assert.IsFalse(Parse("RIGHT").HasErrors, "RIGHT is a key, not a rumble code");
            Assert.IsFalse(Parse("RMOUSE").HasErrors);
            CollectionAssert.AreEqual(new[] { JsmDiagnosticCodes.UnknownKey }, Codes(Parse("R800")), "four characters is not a rumble code");
        }

        // ---- '@' and ':' (no extension syntax) --------------------------------

        [TestMethod]
        public void AtSign_IsAnOrdinarySingleCharacterKey_ThatNoKeyHasTheNameOf()
        {
            // In JSM's regular expression '@' is \W, so it matches as a one
            // character key. nameToKey has no such key, so JSM rejects it.
            JsmBindingParseResult result = Parse("@Name");

            Assert.AreEqual("@", result.Value.Items[0].Key);
            Assert.AreEqual(JsmKeyKind.Unknown, result.Value.Items[0].KeyKind);
            Assert.AreEqual(JsmDiagnosticCodes.UnknownKey, result.Diagnostics[0].Code);
            Assert.AreEqual(new JsmSpan(0, 1), result.Diagnostics[0].Span);
            StringAssert.Contains(result.Diagnostics[0].Detail, "no '@' syntax");
            Assert.IsTrue(result.HasErrors);
        }

        [TestMethod]
        public void Colon_AndAtSign_InKeyPosition_AreJsm0301()
        {
            foreach (string text in new[] { "@Reload", "@", "S @Reload", ":", "CAMERA_TURN:180:100", "A:B", "@preset.Valorant", "LSHIFT\\ @x" })
            {
                JsmBindingParseResult result = Parse(text);

                CollectionAssert.Contains(Codes(result), JsmDiagnosticCodes.UnknownKey, text);
                Assert.IsTrue(result.HasErrors, text);
            }

            JsmTestHelpers.AssertHasCode("S = @Reload", JsmDiagnosticCodes.UnknownKey);
            JsmTestHelpers.AssertHasCode("@Reload = R E", JsmDiagnosticCodes.ExpectedEquals);
            JsmTestHelpers.AssertHasCode("S = CAMERA_TURN:180:100", JsmDiagnosticCodes.UnknownKey);
        }

        // ---- Robustness -------------------------------------------------------

        [TestMethod]
        public void Parser_Fuzz_NeverThrows_AndSpansAreInsideTheText()
        {
            char[] alphabet =
            {
                '!', '^', '-', '\\', '/', '+', '\'', '_', '"', '@', ':', ' ', '\t', 'a', 'z', 'A', 'Z', 'R', '0', '9',
                'F', 'X', 'L', 'M', 'O', 'U', 'S', 'E', ';', '.', ',', '[', ']', '`', '#',
            };
            Random random = new Random(JsmTestHelpers.FuzzSeed + 5);
            for (int i = 0; i < JsmTestHelpers.FuzzCases; i++)
            {
                int length = random.Next(0, 30);
                StringBuilder builder = new StringBuilder(length);
                for (int c = 0; c < length; c++)
                {
                    builder.Append(alphabet[random.Next(alphabet.Length)]);
                }

                string text = builder.ToString();
                JsmBindingParseResult result = Parse(text);

                int previousEnd = 0;
                foreach (JsmBindingItem item in result.Value.Items)
                {
                    Assert.IsTrue(item.Span.Start >= previousEnd && item.Span.End <= text.Length, text);
                    Assert.IsTrue(item.KeySpan.Start >= item.Span.Start && item.KeySpan.End <= item.Span.End, text);
                    previousEnd = item.Span.End;
                }

                foreach (JsmDiagnostic diagnostic in result.Diagnostics)
                {
                    Assert.IsTrue(diagnostic.Span.End <= text.Length, text);
                }

                int matched = result.Value.Items.Count(item => item.IsMatchedByJsm);
                Assert.IsTrue(matched <= result.Value.Items.Count);
            }
        }

        [TestMethod]
        public void Parse_WithBoundsAndNull_NeverThrows()
        {
            Assert.IsTrue(JsmBindingValueParser.Parse(null).Value.IsEmpty);
            Assert.IsTrue(JsmBindingValueParser.Parse("abc", -5, 99).Value.Items.Count >= 0);
            Assert.IsTrue(JsmBindingValueParser.Parse("abc", 2, 1).Value.IsEmpty);

            JsmBindingValue inner = JsmBindingValueParser.Parse("E = R E # c", 4, 7).Value;
            Assert.AreEqual("R E", inner.Text);
            Assert.AreEqual(new JsmSpan(4, 1), inner.Items[0].Span, "spans are columns of the whole text");
        }
    }
}
