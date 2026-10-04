using DS4MapperTest.Jsm.Document;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace DS4MapperTest.Jsm.Parsing
{
    // Result of parsing the text after '=' as one JsmValueKind.
    //
    // Diagnostics have Line == 0 and spans that start at the 'offset' the
    // caller passed (the column where the value begins in the line's Raw), so
    // they can be attached to a line unchanged.
    public sealed class JsmParseResult<T>
    {
        public bool Success { get; }
        public T Value { get; }
        public IReadOnlyList<JsmDiagnostic> Diagnostics { get; }

        internal JsmParseResult(bool success, T value, IReadOnlyList<JsmDiagnostic> diagnostics)
        {
            Success = success;
            Value = value;
            Diagnostics = diagnostics;
        }
    }

    public readonly struct JsmFloatXY
    {
        public double X { get; }
        public double Y { get; }

        public JsmFloatXY(double x, double y)
        {
            X = x;
            Y = y;
        }
    }

    // AxisMode: STANDARD is 1, INVERTED is -1.
    public readonly struct JsmAxisSignPair
    {
        public int First { get; }
        public int Second { get; }

        public JsmAxisSignPair(int first, int second)
        {
            First = first;
            Second = second;
        }
    }

    public readonly struct JsmColor
    {
        public byte Red { get; }
        public byte Green { get; }
        public byte Blue { get; }

        public JsmColor(byte red, byte green, byte blue)
        {
            Red = red;
            Green = green;
            Blue = blue;
        }
    }

    public enum JsmGyroButtonKind
    {
        Button,
        LeftStick,
        RightStick,
    }

    // The value of GYRO_ON or GYRO_OFF: a button, or a stick.
    public sealed class JsmGyroButtonValue
    {
        public JsmGyroButtonKind Kind { get; }

        // ButtonID enum name ("NONE" included); null for a stick.
        public string Button { get; }

        // True for the special form "NONE\", which assigns "no button" instead
        // of removing a modeshift.
        public bool NoneWithBackslash { get; }

        internal JsmGyroButtonValue(JsmGyroButtonKind kind, string button, bool noneWithBackslash)
        {
            Kind = kind;
            Button = button;
            NoneWithBackslash = noneWithBackslash;
        }
    }

    // Pure parsers for the typed values of JSM_PLAN.md 4.3. They are not
    // attached to commands yet (Step 3). All are case sensitive, like JSM's
    // magic_enum, and none throws.
    public static class JsmValueParsers
    {
        public const int MaxPathLength = 259;

        public static readonly IReadOnlyList<string> SwitchNames = new[] { "OFF", "ON" };
        public static readonly IReadOnlyList<string> AxisNames = new[] { "STANDARD", "INVERTED", "1", "-1" };
        public static readonly IReadOnlyList<string> FlickSnapNames = new[] { "NONE", "0", "FOUR", "4", "EIGHT", "8" };

        // TriggerMode enum names; PS_L2 and PS_R2 are accepted aliases of X_LT and X_RT.
        public static readonly IReadOnlyList<string> TriggerModeNames = new[]
        {
            "NO_FULL", "NO_SKIP", "MAY_SKIP", "MUST_SKIP", "MAY_SKIP_R", "MUST_SKIP_R",
            "NO_SKIP_EXCLUSIVE", "X_LT", "X_RT",
        };

        // ---- Float ---------------------------------------------------------

        // One float, read like stof and filtered like filterFloat. 'min' and
        // 'max' only produce the JSM0203 warning; JSM applies out of range values.
        public static JsmParseResult<double> ParseFloat(string text, int offset = 0,
            double? min = null, double? max = null)
        {
            text = text ?? string.Empty;
            List<JsmDiagnostic> diagnostics = new List<JsmDiagnostic>();
            JsmNumberResult number = JsmNumber.Lex(text, 0);
            if (!CheckNumber(number, text, offset, diagnostics))
            {
                return new JsmParseResult<double>(false, number.Value, diagnostics.AsReadOnly());
            }

            CheckRange(number.Value, min, max, offset + number.Start, number.End - number.Start, diagnostics);
            AddTrailing(text, number.End, offset, diagnostics);
            return new JsmParseResult<double>(true, number.Value, diagnostics.AsReadOnly());
        }

        // "x [y]": y defaults to x. JSM ignores a second value it cannot read
        // (with a warning here) and rejects the pair when either is not finite.
        public static JsmParseResult<JsmFloatXY> ParseFloatXY(string text, int offset = 0,
            double? min = null, double? max = null)
        {
            text = text ?? string.Empty;
            List<JsmDiagnostic> diagnostics = new List<JsmDiagnostic>();
            JsmNumberResult first = JsmNumber.Lex(text, 0);
            if (!CheckNumber(first, text, offset, diagnostics))
            {
                return new JsmParseResult<JsmFloatXY>(false, default(JsmFloatXY), diagnostics.AsReadOnly());
            }

            CheckRange(first.Value, min, max, offset + first.Start, first.End - first.Start, diagnostics);
            double x = first.Value;
            double y = x;

            int p = SkipSpace(text, first.End);
            if (p < text.Length)
            {
                JsmNumberResult second = JsmNumber.Lex(text, p);
                if (second.Status == JsmNumberStatus.NoNumber)
                {
                    AddTrailing(text, first.End, offset, diagnostics);
                }
                else if (!CheckNumber(second, text, offset, diagnostics))
                {
                    return new JsmParseResult<JsmFloatXY>(false, default(JsmFloatXY), diagnostics.AsReadOnly());
                }
                else
                {
                    y = second.Value;
                    CheckRange(y, min, max, offset + second.Start, second.End - second.Start, diagnostics);
                    AddTrailing(text, second.End, offset, diagnostics);
                }
            }

            return new JsmParseResult<JsmFloatXY>(true, new JsmFloatXY(x, y), diagnostics.AsReadOnly());
        }

        // ---- Enumerations --------------------------------------------------

        // The first word must be exactly one of 'names' (case sensitive).
        public static JsmParseResult<string> ParseEnum(string text, IReadOnlyList<string> names, int offset = 0)
        {
            text = text ?? string.Empty;
            List<JsmDiagnostic> diagnostics = new List<JsmDiagnostic>();
            if (!ReadToken(text, 0, out int start, out int end))
            {
                diagnostics.Add(NotAllowed(string.Empty, new JsmSpan(offset + start, 0), names));
                return new JsmParseResult<string>(false, null, diagnostics.AsReadOnly());
            }

            string token = text.Substring(start, end - start);
            foreach (string name in names)
            {
                if (string.Equals(name, token, StringComparison.Ordinal))
                {
                    AddTrailing(text, end, offset, diagnostics);
                    return new JsmParseResult<string>(true, name, diagnostics.AsReadOnly());
                }
            }

            diagnostics.Add(NotAllowed(token, new JsmSpan(offset + start, end - start), names));
            return new JsmParseResult<string>(false, null, diagnostics.AsReadOnly());
        }

        public static JsmParseResult<bool> ParseSwitch(string text, int offset = 0)
        {
            JsmParseResult<string> result = ParseEnum(text, SwitchNames, offset);
            return new JsmParseResult<bool>(result.Success, result.Success && result.Value == "ON", result.Diagnostics);
        }

        // NONE or 0, FOUR or 4, EIGHT or 8. The value is 0, 4 or 8.
        public static JsmParseResult<int> ParseFlickSnap(string text, int offset = 0)
        {
            JsmParseResult<string> result = ParseEnum(text, FlickSnapNames, offset);
            int value = 0;
            if (result.Success)
            {
                value = (result.Value == "FOUR" || result.Value == "4") ? 4
                    : (result.Value == "EIGHT" || result.Value == "8") ? 8
                    : 0;
            }

            return new JsmParseResult<int>(result.Success, value, result.Diagnostics);
        }

        // The trigger modes, with PS_L2 and PS_R2 as aliases. The value is the
        // canonical name (PS_L2 becomes X_LT).
        public static JsmParseResult<string> ParseTriggerMode(string text, int offset = 0)
        {
            string[] accepted = TriggerModeNames.Concat(new[] { "PS_L2", "PS_R2" }).ToArray();
            JsmParseResult<string> result = ParseEnum(text, accepted, offset);
            if (result.Success)
            {
                string canonical = result.Value == "PS_L2" ? "X_LT" : result.Value == "PS_R2" ? "X_RT" : result.Value;
                return new JsmParseResult<string>(true, canonical, result.Diagnostics);
            }

            return result;
        }

        // STANDARD or INVERTED (or 1 / -1), optionally followed by a second one.
        public static JsmParseResult<JsmAxisSignPair> ParseAxisSignPair(string text, int offset = 0)
        {
            text = text ?? string.Empty;
            List<JsmDiagnostic> diagnostics = new List<JsmDiagnostic>();
            JsmAxisSignPair none = default(JsmAxisSignPair);

            if (!ReadAxis(text, 0, offset, diagnostics, out int first, out int firstEnd))
            {
                return new JsmParseResult<JsmAxisSignPair>(false, none, diagnostics.AsReadOnly());
            }

            int second = first;
            int end = firstEnd;
            if (SkipSpace(text, firstEnd) < text.Length)
            {
                if (!ReadAxis(text, firstEnd, offset, diagnostics, out second, out end))
                {
                    return new JsmParseResult<JsmAxisSignPair>(false, none, diagnostics.AsReadOnly());
                }
            }

            AddTrailing(text, end, offset, diagnostics);
            return new JsmParseResult<JsmAxisSignPair>(true, new JsmAxisSignPair(first, second), diagnostics.AsReadOnly());
        }

        // A ButtonID name (NONE included), LEFT_STICK, RIGHT_STICK, or NONE\ .
        // Note that magic_enum sees MINUS and PLUS, not "-" and "+".
        public static JsmParseResult<JsmGyroButtonValue> ParseGyroButton(string text, int offset = 0)
        {
            text = text ?? string.Empty;
            List<JsmDiagnostic> diagnostics = new List<JsmDiagnostic>();
            if (!ReadToken(text, 0, out int start, out int end))
            {
                diagnostics.Add(NotAllowed(string.Empty, new JsmSpan(offset + start, 0), GyroButtonNames()));
                return new JsmParseResult<JsmGyroButtonValue>(false, null, diagnostics.AsReadOnly());
            }

            string token = text.Substring(start, end - start);
            JsmGyroButtonValue value = null;
            if (token == "NONE\\")
            {
                value = new JsmGyroButtonValue(JsmGyroButtonKind.Button, "NONE", true);
            }
            else if (token == "NONE" || JsmKeyNames.IsButtonEnumName(token))
            {
                value = new JsmGyroButtonValue(JsmGyroButtonKind.Button, token, false);
            }
            else if (token == "LEFT_STICK")
            {
                value = new JsmGyroButtonValue(JsmGyroButtonKind.LeftStick, null, false);
            }
            else if (token == "RIGHT_STICK")
            {
                value = new JsmGyroButtonValue(JsmGyroButtonKind.RightStick, null, false);
            }

            if (value == null)
            {
                diagnostics.Add(NotAllowed(token, new JsmSpan(offset + start, end - start), GyroButtonNames()));
                return new JsmParseResult<JsmGyroButtonValue>(false, null, diagnostics.AsReadOnly());
            }

            AddTrailing(text, end, offset, diagnostics);
            return new JsmParseResult<JsmGyroButtonValue>(true, value, diagnostics.AsReadOnly());
        }

        // ---- Colour, path, text --------------------------------------------

        // xRRGGBB (lowercase x, hexadecimal), an uppercase colour name from
        // ColorCodes.h, or three integers "r g b" (clamped to 0..255).
        public static JsmParseResult<JsmColor> ParseColor(string text, int offset = 0)
        {
            text = text ?? string.Empty;
            List<JsmDiagnostic> diagnostics = new List<JsmDiagnostic>();
            JsmColor none = default(JsmColor);
            int p = SkipSpace(text, 0);
            if (p >= text.Length)
            {
                diagnostics.Add(JsmDiagnosticCodes.Create(JsmDiagnosticCodes.ExpectedNumber, new JsmSpan(offset + p, 0),
                    "Expected xRRGGBB, a colour name or three numbers."));
                return new JsmParseResult<JsmColor>(false, none, diagnostics.AsReadOnly());
            }

            if (text[p] == 'x')
            {
                int q = p + 1;
                uint raw = 0;
                int digits = 0;
                while (q < text.Length && Uri.IsHexDigit(text[q]) && digits < 8)
                {
                    raw = (raw << 4) | (uint)Convert.ToInt32(text[q].ToString(), 16);
                    q++;
                    digits++;
                }

                if (digits == 0)
                {
                    diagnostics.Add(JsmDiagnosticCodes.Create(JsmDiagnosticCodes.ExpectedNumber,
                        new JsmSpan(offset + p, 1), "Expected hexadecimal digits after the 'x'."));
                    return new JsmParseResult<JsmColor>(false, none, diagnostics.AsReadOnly());
                }

                AddTrailing(text, q, offset, diagnostics);
                return new JsmParseResult<JsmColor>(true, FromRaw(raw), diagnostics.AsReadOnly());
            }

            if (text[p] >= 'A' && text[p] <= 'Z')
            {
                ReadToken(text, p, out int start, out int end);
                string name = text.Substring(start, end - start);
                if (JsmColorTable.Names.TryGetValue(name, out uint raw))
                {
                    AddTrailing(text, end, offset, diagnostics);
                    return new JsmParseResult<JsmColor>(true, FromRaw(raw), diagnostics.AsReadOnly());
                }

                diagnostics.Add(JsmDiagnosticCodes.Create(JsmDiagnosticCodes.NotAllowedValue,
                    new JsmSpan(offset + start, end - start),
                    "Colour names are uppercase, with underscores, for example DARK_ORANGE.",
                    JsmKeyNames.SuggestFrom(name, JsmColorTable.Names.Keys, 5), name));
                return new JsmParseResult<JsmColor>(false, none, diagnostics.AsReadOnly());
            }

            int[] channels = new int[3];
            int cursor = p;
            for (int i = 0; i < 3; i++)
            {
                cursor = SkipSpace(text, cursor);
                int start = cursor;
                int sign = 1;
                if (cursor < text.Length && (text[cursor] == '+' || text[cursor] == '-'))
                {
                    sign = text[cursor] == '-' ? -1 : 1;
                    cursor++;
                }

                long value = 0;
                int digits = 0;
                while (cursor < text.Length && text[cursor] >= '0' && text[cursor] <= '9')
                {
                    if (value < 100000) value = value * 10 + (text[cursor] - '0');
                    cursor++;
                    digits++;
                }

                if (digits == 0)
                {
                    diagnostics.Add(JsmDiagnosticCodes.Create(JsmDiagnosticCodes.ExpectedNumber,
                        new JsmSpan(offset + start, Math.Max(0, text.Length - start)),
                        "Expected three numbers 'r g b', a colour name, or xRRGGBB."));
                    return new JsmParseResult<JsmColor>(false, none, diagnostics.AsReadOnly());
                }

                channels[i] = (int)Math.Clamp(sign * value, 0, 255);
            }

            AddTrailing(text, cursor, offset, diagnostics);
            return new JsmParseResult<JsmColor>(true,
                new JsmColor((byte)channels[0], (byte)channels[1], (byte)channels[2]), diagnostics.AsReadOnly());
        }

        // The rest of the line, as JSM reads a PathString (at most 259 characters).
        public static JsmParseResult<string> ParsePath(string text, int offset = 0)
        {
            text = text ?? string.Empty;
            List<JsmDiagnostic> diagnostics = new List<JsmDiagnostic>();
            if (text.Length > MaxPathLength)
            {
                diagnostics.Add(JsmDiagnosticCodes.Create(JsmDiagnosticCodes.TextAfterValue,
                    new JsmSpan(offset + MaxPathLength, text.Length - MaxPathLength),
                    "JoyShockMapper reads at most " + MaxPathLength + " characters of a path."));
                text = text.Substring(0, MaxPathLength);
            }

            return new JsmParseResult<string>(true, text, diagnostics.AsReadOnly());
        }

        public static JsmParseResult<string> ParseText(string text)
        {
            return new JsmParseResult<string>(true, text ?? string.Empty, new JsmDiagnostic[0]);
        }

        // ---- Helpers -------------------------------------------------------

        private static IReadOnlyList<string> GyroButtonNames()
        {
            List<string> names = new List<string>();
            names.AddRange(JsmKeyNames.ButtonEnumNames);
            names.Add("NONE");
            names.Add("NONE\\");
            names.Add("LEFT_STICK");
            names.Add("RIGHT_STICK");
            return names;
        }

        private static JsmColor FromRaw(uint raw)
        {
            return new JsmColor((byte)((raw >> 16) & 0xFF), (byte)((raw >> 8) & 0xFF), (byte)(raw & 0xFF));
        }

        private static bool ReadAxis(string text, int from, int offset, List<JsmDiagnostic> diagnostics,
            out int sign, out int end)
        {
            sign = 0;
            ReadToken(text, from, out int start, out end);
            string token = text.Substring(start, end - start);
            if (token == "STANDARD" || token == "1")
            {
                sign = 1;
                return true;
            }

            if (token == "INVERTED" || token == "-1")
            {
                sign = -1;
                return true;
            }

            diagnostics.Add(NotAllowed(token, new JsmSpan(offset + start, end - start), AxisNames));
            return false;
        }

        // Reads the next whitespace delimited word at or after 'from'. Returns
        // false (with start == end == the end position) when there is none.
        private static bool ReadToken(string text, int from, out int start, out int end)
        {
            start = SkipSpace(text, from);
            end = start;
            while (end < text.Length && !JsmLine.IsSpace(text[end]))
            {
                end++;
            }

            return end > start;
        }

        private static int SkipSpace(string text, int position)
        {
            while (position < text.Length && JsmLine.IsSpace(text[position]))
            {
                position++;
            }

            return position;
        }

        // Adds the diagnostic for a number that is not usable. Returns true when it is.
        private static bool CheckNumber(JsmNumberResult number, string text, int offset, List<JsmDiagnostic> diagnostics)
        {
            switch (number.Status)
            {
                case JsmNumberStatus.Ok:
                    return true;
                case JsmNumberStatus.NoNumber:
                    diagnostics.Add(JsmDiagnosticCodes.Create(JsmDiagnosticCodes.ExpectedNumber,
                        new JsmSpan(offset + number.Start, Math.Max(0, text.Length - number.Start))));
                    return false;
                case JsmNumberStatus.NonFinite:
                    diagnostics.Add(JsmDiagnosticCodes.Create(JsmDiagnosticCodes.NotFinite,
                        new JsmSpan(offset + number.Start, number.End - number.Start),
                        "JoyShockMapper rejects infinity and nan and keeps the previous value.", null,
                        "infinity and nan are not allowed"));
                    return false;
                case JsmNumberStatus.OutOfRange:
                    diagnostics.Add(JsmDiagnosticCodes.Create(JsmDiagnosticCodes.NotFinite,
                        new JsmSpan(offset + number.Start, number.End - number.Start),
                        "The value does not fit in a 32 bit float.", null, "too large"));
                    return false;
                default:
                    diagnostics.Add(JsmDiagnosticCodes.Create(JsmDiagnosticCodes.NotFinite,
                        new JsmSpan(offset + number.Start, number.End - number.Start),
                        "Values closer to zero than 1.17549435E-38 (other than 0) are rejected by JoyShockMapper.",
                        null, "too close to zero"));
                    return false;
            }
        }

        private static void CheckRange(double value, double? min, double? max, int start, int length,
            List<JsmDiagnostic> diagnostics)
        {
            if ((min.HasValue && value < min.Value) || (max.HasValue && value > max.Value))
            {
                diagnostics.Add(JsmDiagnosticCodes.Create(JsmDiagnosticCodes.OutOfRange, new JsmSpan(start, length),
                    "JoyShockMapper still applies the value.", null,
                    value.ToString(CultureInfo.InvariantCulture),
                    min.HasValue ? min.Value.ToString(CultureInfo.InvariantCulture) : "-infinity",
                    max.HasValue ? max.Value.ToString(CultureInfo.InvariantCulture) : "infinity"));
            }
        }

        private static void AddTrailing(string text, int from, int offset, List<JsmDiagnostic> diagnostics)
        {
            int p = SkipSpace(text, from);
            if (p < text.Length)
            {
                int last = text.Length;
                while (last > p && JsmLine.IsSpace(text[last - 1]))
                {
                    last--;
                }

                diagnostics.Add(JsmDiagnosticCodes.Create(JsmDiagnosticCodes.TextAfterValue,
                    new JsmSpan(offset + p, last - p)));
            }
        }

        private static JsmDiagnostic NotAllowed(string token, JsmSpan span, IReadOnlyList<string> names)
        {
            return JsmDiagnosticCodes.Create(JsmDiagnosticCodes.NotAllowedValue, span,
                "Allowed values: " + string.Join(", ", names) + ".",
                JsmKeyNames.SuggestFrom(token, names, 3), token);
        }
    }
}
