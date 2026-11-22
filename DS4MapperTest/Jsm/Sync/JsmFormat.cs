using DS4MapperTest.Jsm.Parsing;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace DS4MapperTest.Jsm.Sync
{
    // Text for JSM values: the shortest spelling that JoyShockMapper reads
    // back as the same value. JSM numbers are 32 bit floats (JsmNumber), so a number is written as the
    // shortest text naming the same float, and the model value it stands for is that text read as a
    // double (JsmNumber.ToModelValue).
    public static class JsmFormat
    {
        // The shortest text for a number: plain decimal or "1e-7" exponent form, whichever is shorter
        // (plain on a tie), checked by lexing it back. Null for a value JSM cannot hold (not finite,
        // too large for a float, or subnormal).
        public static string Number(double value)
        {
            if (!JsmNumber.IsNormalOrZero(value))
            {
                return null;
            }

            float target = (float)value;
            if (target == 0.0f)
            {
                return "0";
            }

            string shortest = target.ToString("R", CultureInfo.InvariantCulture);
            List<string> candidates = new List<string>();
            string plain = Plain(shortest);
            if (plain != null) candidates.Add(plain);
            string exponent = Exponent(shortest);
            if (exponent != null) candidates.Add(exponent);
            candidates.Add(shortest);

            return candidates
                .Where(text => ReadsBackAs(text, target))
                .OrderBy(text => text.Length)
                .FirstOrDefault();
        }

        // "x" when both are the same number, otherwise "x y" (JSM's x [y] values).
        public static string Pair(double x, double y)
        {
            string first = Number(x);
            string second = Number(y);
            if (first == null || second == null) return null;
            return (float)x == (float)y ? first : first + " " + second;
        }

        public static string Integer(int value)
        {
            return value.ToString(CultureInfo.InvariantCulture);
        }

        // LIGHT_BAR's xRRGGBB form.
        public static string Color(byte red, byte green, byte blue)
        {
            return "x" + red.ToString("X2", CultureInfo.InvariantCulture) + green.ToString("X2", CultureInfo.InvariantCulture) +
                blue.ToString("X2", CultureInfo.InvariantCulture);
        }

        // "NAME = value", the spacing JSM's own examples use.
        public static string Line(string command, string value)
        {
            // A macro (COUNTER_OS_MOUSE_SPEED) has no value.
            return value.Length == 0 ? command : command + " = " + value;
        }

        private static bool ReadsBackAs(string text, float target)
        {
            JsmNumberResult result = JsmNumber.Lex(text, 0);
            return result.IsOk && result.Start == 0 && result.End == text.Length && (float)result.Value == target;
        }

        // The digits of "R" text without an exponent ("1.5E-07" -> "0.00000015").
        private static string Plain(string shortest)
        {
            if (!decimal.TryParse(shortest, NumberStyles.Float, CultureInfo.InvariantCulture, out decimal exact))
            {
                return null;
            }

            string text = exact.ToString(CultureInfo.InvariantCulture);
            if (text.Contains('.'))
            {
                text = text.TrimEnd('0').TrimEnd('.');
            }

            return text;
        }

        // Mantissa and exponent with no padding ("1E-07" -> "1e-7", "1000000" -> "1e6").
        // The power comes from the digits of the shortest text, never from the double (1e-7 as a
        // double prints as 9.99...E-008).
        private static string Exponent(string shortest)
        {
            string text = shortest;
            bool negative = text.StartsWith("-", StringComparison.Ordinal);
            if (negative) text = text.Substring(1);

            int exponent = 0;
            int marker = text.IndexOfAny(new[] { 'E', 'e' });
            if (marker >= 0)
            {
                if (!int.TryParse(text.Substring(marker + 1), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out exponent))
                {
                    return null;
                }

                text = text.Substring(0, marker);
            }

            int point = text.IndexOf('.');
            string integer = point < 0 ? text : text.Substring(0, point);
            string all = integer + (point < 0 ? string.Empty : text.Substring(point + 1));
            int first = 0;
            while (first < all.Length && all[first] == '0') first++;
            if (first == all.Length) return null;

            int power = exponent + integer.Length - 1 - first;
            string digits = all.Substring(first).TrimEnd('0');
            string mantissa = digits.Length == 1 ? digits : digits[0] + "." + digits.Substring(1);
            return (negative ? "-" : string.Empty) + mantissa + "e" + power.ToString(CultureInfo.InvariantCulture);
        }
    }
}
