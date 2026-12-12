using DS4MapperTest.Jsm.Document;
using System;
using System.Collections.Generic;

namespace DS4MapperTest.Jsm.Parsing
{
    // Reads the right hand side of a button assignment: the Mapping grammar of
    // The binding grammar, which is JoyShockMapper's operator>>(istream&, Mapping&).
    //
    // JSM reads one item at a time with this regular expression:
    //     \s*([!\^-]?)((\".*?\")|\w*[0-9A-Z]|\W)([\\\/+'_]?)\s*(.*)
    // This parser is hand written but follows its semantics exactly, including
    // the greedy longest-key rule and the backtracking that makes "-" alone the
    // minus key. JSM stops reading at the first text its expression cannot
    // match (such as a lowercase word) and ignores the rest without an error;
    // so does this parser, which reports the ignored text as JSM0307 (a warning)
    // when at least one item was read before it. It never throws.
    public static class JsmBindingValueParser
    {
        private struct Match
        {
            public int ActionStart;     // -1 when there is no action modifier
            public int KeyStart;
            public int KeyEnd;
            public bool Quoted;
            public bool Unterminated;   // a '"' with no closing '"', read as the one character key '"'
            public int EventPos;        // -1 when there is no event modifier
            public int ItemEnd;
        }

        public static JsmBindingParseResult Parse(string text)
        {
            text = text ?? string.Empty;
            return Parse(text, 0, text.Length);
        }

        // Parses text[start, end). Spans in the result are columns of 'text'.
        public static JsmBindingParseResult Parse(string text, int start, int end)
        {
            text = text ?? string.Empty;
            if (start < 0) start = 0;
            if (end > text.Length) end = text.Length;
            if (end < start) end = start;

            List<JsmBindingItem> items = new List<JsmBindingItem>();
            List<JsmDiagnostic> diagnostics = new List<JsmDiagnostic>();
            int position = start;
            int matched = 0;

            while (true)
            {
                int p = SkipSpace(text, position, end);
                if (p >= end)
                {
                    break;
                }

                if (!TryMatchItem(text, p, end, out Match match))
                {
                    AddUnmatched(text, p, end, matched, diagnostics);
                    break;
                }

                string key = text.Substring(match.KeyStart, match.KeyEnd - match.KeyStart);
                JsmKeyKind kind = match.Unterminated ? JsmKeyKind.Unknown : JsmKeyNames.Classify(key);

                JsmActionModifier action = JsmActionModifier.None;
                JsmSpan actionSpan = new JsmSpan(match.KeyStart, 0);
                if (match.ActionStart >= 0)
                {
                    action = ActionOf(text[match.ActionStart]);
                    actionSpan = new JsmSpan(match.ActionStart, 1);
                }

                bool eventExplicit = match.EventPos >= 0;
                JsmSpan eventSpan = new JsmSpan(match.KeyEnd, 0);
                JsmEventModifier eventModifier;
                if (eventExplicit)
                {
                    eventModifier = EventOf(text[match.EventPos]);
                    eventSpan = new JsmSpan(match.EventPos, 1);
                }
                else
                {
                    // JSM: first item is a tap when more text follows, otherwise a
                    // start press; the second item is a hold; later items need one.
                    bool more = SkipSpace(text, match.ItemEnd, end) < end;
                    eventModifier = matched == 0
                        ? (more ? JsmEventModifier.TapPress : JsmEventModifier.StartPress)
                        : (matched == 1 ? JsmEventModifier.HoldPress : JsmEventModifier.Unresolved);
                }

                bool actionImplied = false;
                if (kind == JsmKeyKind.Command && action == JsmActionModifier.None)
                {
                    action = JsmActionModifier.Instant;
                    actionImplied = true;
                }
                else if (kind == JsmKeyKind.Calibrate && action == JsmActionModifier.None &&
                    (eventModifier == JsmEventModifier.TapPress || eventModifier == JsmEventModifier.ReleasePress))
                {
                    action = JsmActionModifier.Toggle;
                    actionImplied = true;
                }

                JsmSpan keySpan = new JsmSpan(match.KeyStart, match.KeyEnd - match.KeyStart);
                JsmSpan itemSpan = new JsmSpan(p, match.ItemEnd - p);
                items.Add(new JsmBindingItem(action, actionImplied, eventModifier, eventExplicit, key, kind,
                    true, itemSpan, actionSpan, keySpan, eventSpan));

                CheckKey(key, kind, match, keySpan, diagnostics);
                if (!match.Unterminated)
                {
                    CheckModifiers(kind, action, actionImplied, eventModifier, actionSpan, eventSpan, itemSpan, diagnostics);
                }

                matched++;
                position = match.ItemEnd;
            }

            JsmBindingValue value = new JsmBindingValue(text.Substring(start, end - start), items.AsReadOnly());
            return new JsmBindingParseResult(value, diagnostics.AsReadOnly());
        }

        // ---- Matching ------------------------------------------------------

        // Text the regular expression cannot match: a run of word characters
        // that holds no uppercase letter and no digit. JSM's loop ends here
        // without failing, so every item read before it is kept and this text
        // and everything after it is ignored (JSM0307). When nothing was read
        // the whole binding comes out empty in JSM, which is almost certainly
        // a typo of a key name, so that case stays an unknown key (JSM0301).
        private static void AddUnmatched(string text, int p, int end, int matched, List<JsmDiagnostic> diagnostics)
        {
            int trimmedEnd = end;
            while (trimmedEnd > p && JsmLine.IsSpace(text[trimmedEnd - 1]))
            {
                trimmedEnd--;
            }

            string ignored = text.Substring(p, trimmedEnd - p);
            if (matched > 0)
            {
                diagnostics.Add(JsmDiagnosticCodes.Create(JsmDiagnosticCodes.TrailingTextIgnored,
                    new JsmSpan(p, trimmedEnd - p),
                    "JoyShockMapper stops at the first text it cannot read as a key and ignores the rest without an error.",
                    null, ignored));
                return;
            }

            int run = p;
            while (run < end && IsWordChar(text[run]))
            {
                run++;
            }

            string word = text.Substring(p, Math.Max(run - p, 1));
            diagnostics.Add(JsmDiagnosticCodes.Create(JsmDiagnosticCodes.UnknownKey, new JsmSpan(p, word.Length),
                "JoyShockMapper cannot read this as a key (keys are uppercase letters, digits or names such as LMOUSE), so the binding would be empty.",
                JsmKeyNames.Suggest(word), word));
        }

        // The item grammar with the regex's backtracking: first try with the
        // action modifier, and if no key can follow it, try without.
        private static bool TryMatchItem(string text, int p, int end, out Match match)
        {
            char first = text[p];
            if (IsActionChar(first) && TryMatchKey(text, p, p + 1, end, out match))
            {
                return true;
            }

            return TryMatchKey(text, -1, p, end, out match);
        }

        private static bool TryMatchKey(string text, int actionStart, int k, int end, out Match match)
        {
            match = new Match { ActionStart = actionStart, KeyStart = k, EventPos = -1 };
            if (k >= end)
            {
                return false;
            }

            char c = text[k];
            if (c == '"')
            {
                int close = text.IndexOf('"', k + 1, end - (k + 1));
                if (close >= 0)
                {
                    match.KeyEnd = close + 1;
                    match.Quoted = true;
                }
                else
                {
                    // No closing quote: \W matches the quote as a one character key.
                    match.KeyEnd = k + 1;
                    match.Unterminated = true;
                }
            }
            else if (IsWordChar(c))
            {
                int run = k;
                while (run < end && IsWordChar(text[run]))
                {
                    run++;
                }

                // \w*[0-9A-Z]: the key ends at the last digit or uppercase letter
                // of the run; what follows can only be an event modifier ('_').
                int last = -1;
                for (int i = run - 1; i >= k; i--)
                {
                    if (IsUpperOrDigit(text[i]))
                    {
                        last = i;
                        break;
                    }
                }

                if (last < 0)
                {
                    return false;
                }

                match.KeyEnd = last + 1;
            }
            else
            {
                match.KeyEnd = k + 1;
            }

            match.ItemEnd = match.KeyEnd;
            if (match.KeyEnd < end && IsEventChar(text[match.KeyEnd]))
            {
                match.EventPos = match.KeyEnd;
                match.ItemEnd = match.KeyEnd + 1;
            }

            return true;
        }

        // ---- Diagnostics ---------------------------------------------------

        private static void CheckKey(string key, JsmKeyKind kind, Match match, JsmSpan keySpan,
            List<JsmDiagnostic> diagnostics)
        {
            if (match.Unterminated)
            {
                diagnostics.Add(JsmDiagnosticCodes.Create(JsmDiagnosticCodes.UnterminatedQuote, keySpan,
                    "A console command is written between two double quotes, for example \"GyroConfigs/walk.txt\"."));
                return;
            }

            if (kind != JsmKeyKind.Unknown)
            {
                return;
            }

            if (!match.Quoted && key.Length == 1 && (key[0] == '!' || key[0] == '^'))
            {
                diagnostics.Add(JsmDiagnosticCodes.Create(JsmDiagnosticCodes.ModifierWithoutKey, keySpan,
                    "An action modifier is written directly in front of its key, for example !C or ^RMOUSE.",
                    null, key));
                return;
            }

            if (JsmKeyNames.LooksLikeRumbleCode(key))
            {
                diagnostics.Add(JsmDiagnosticCodes.Create(JsmDiagnosticCodes.MalformedRumble, keySpan,
                    "Rumble codes are R followed by four uppercase hexadecimal digits, for example R8000 or RFFFF.",
                    null, key));
                return;
            }

            string detail = null;
            if (key == "@" || key == ":")
            {
                detail = "JoyShockMapper has no '" + key + "' syntax; this character is read as a key and no key has this name.";
            }
            else if (match.Quoted)
            {
                detail = "A console command in quotes cannot be empty.";
            }

            diagnostics.Add(JsmDiagnosticCodes.Create(JsmDiagnosticCodes.UnknownKey, keySpan, detail,
                match.Quoted ? null : JsmKeyNames.Suggest(key), key));
        }

        private static void CheckModifiers(JsmKeyKind kind, JsmActionModifier action, bool actionImplied,
            JsmEventModifier eventModifier, JsmSpan actionSpan, JsmSpan eventSpan, JsmSpan itemSpan,
            List<JsmDiagnostic> diagnostics)
        {
            if (eventModifier == JsmEventModifier.ReleasePress && action == JsmActionModifier.None)
            {
                diagnostics.Add(JsmDiagnosticCodes.Create(JsmDiagnosticCodes.ReleaseNeedsActionModifier, eventSpan));
            }

            if (eventModifier == JsmEventModifier.Unresolved)
            {
                diagnostics.Add(JsmDiagnosticCodes.Create(JsmDiagnosticCodes.TooManyItems, itemSpan,
                    "Only the first item (tap) and the second item (hold) have a default event. Write \\ / + ' or _ after this key."));
            }

            if (kind == JsmKeyKind.Command && action != JsmActionModifier.Instant)
            {
                diagnostics.Add(JsmDiagnosticCodes.Create(JsmDiagnosticCodes.CommandMustBeInstant, actionSpan));
            }
        }

        // ---- Character classes ---------------------------------------------

        // \w in a narrow C++ regex: ASCII letters, digits and underscore.
        internal static bool IsWordChar(char c)
        {
            return (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '_';
        }

        private static bool IsUpperOrDigit(char c)
        {
            return (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9');
        }

        private static bool IsActionChar(char c)
        {
            return c == '!' || c == '^' || c == '-';
        }

        private static bool IsEventChar(char c)
        {
            return c == '\\' || c == '/' || c == '+' || c == '\'' || c == '_';
        }

        private static JsmActionModifier ActionOf(char c)
        {
            return c == '!' ? JsmActionModifier.Instant
                : c == '^' ? JsmActionModifier.Toggle
                : JsmActionModifier.Release;
        }

        private static JsmEventModifier EventOf(char c)
        {
            switch (c)
            {
                case '\\': return JsmEventModifier.StartPress;
                case '/': return JsmEventModifier.ReleasePress;
                case '+': return JsmEventModifier.TurboPress;
                case '\'': return JsmEventModifier.TapPress;
                default: return JsmEventModifier.HoldPress;
            }
        }

        private static int SkipSpace(string text, int position, int end)
        {
            while (position < end && JsmLine.IsSpace(text[position]))
            {
                position++;
            }

            return position;
        }
    }
}
