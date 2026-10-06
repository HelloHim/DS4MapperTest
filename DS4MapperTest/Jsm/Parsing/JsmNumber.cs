using DS4MapperTest.Jsm.Document;
using System;
using System.Globalization;

namespace DS4MapperTest.Jsm.Parsing
{
    public enum JsmNumberStatus
    {
        Ok,
        NoNumber,   // no digits where a number was expected
        NonFinite,  // inf, infinity, nan (stof accepts them, filterFloat rejects them)
        OutOfRange, // too large for a float (stof throws out_of_range)
        Subnormal,  // non zero but below the smallest normal float (filterFloat rejects it)
    }

    public readonly struct JsmNumberResult
    {
        public JsmNumberStatus Status { get; }

        // The parsed value as a double. Meaningful when Status is Ok, and also
        // for Subnormal and OutOfRange (the value as written).
        public double Value { get; }

        // Column range of the number token inside the text that was lexed. For
        // NoNumber Start == End == the position where a number was expected.
        public int Start { get; }
        public int End { get; }

        public bool IsOk => Status == JsmNumberStatus.Ok;

        internal JsmNumberResult(JsmNumberStatus status, double value, int start, int end)
        {
            Status = status;
            Value = value;
            Start = start;
            End = end;
        }
    }

    // Reads a number the way JSM does for float settings: C++ stof (leading
    // whitespace, sign, decimal digits with an optional point and exponent,
    // hexadecimal floats, inf and nan), then JSM's filterFloat, which keeps only
    // values that are zero or normal. JSM stores 32 bit floats, so range checks
    // are made against float.
    public static class JsmNumber
    {
        // std::numeric_limits<float>::min()
        public const float SmallestNormalFloat = 1.17549435E-38f;

        // Lexes one number starting at 'start' (leading whitespace skipped) and
        // stops at the first character that cannot continue it. Never throws.
        public static JsmNumberResult Lex(string text, int start)
        {
            if (text == null) text = string.Empty;
            if (start < 0) start = 0;
            int i = start;
            while (i < text.Length && JsmLine.IsSpace(text[i]))
            {
                i++;
            }

            int tokenStart = i;
            bool negative = false;
            if (i < text.Length && (text[i] == '+' || text[i] == '-'))
            {
                negative = text[i] == '-';
                i++;
            }

            if (MatchWord(text, i, "infinity", out int wordEnd) || MatchWord(text, i, "inf", out wordEnd))
            {
                double infinity = negative ? double.NegativeInfinity : double.PositiveInfinity;
                return new JsmNumberResult(JsmNumberStatus.NonFinite, infinity, tokenStart, wordEnd);
            }

            if (MatchWord(text, i, "nan", out wordEnd))
            {
                // nan may carry a payload: nan(n-char-sequence)
                if (wordEnd < text.Length && text[wordEnd] == '(')
                {
                    int close = wordEnd + 1;
                    while (close < text.Length && (char.IsAsciiLetterOrDigit(text[close]) || text[close] == '_'))
                    {
                        close++;
                    }

                    if (close < text.Length && text[close] == ')')
                    {
                        wordEnd = close + 1;
                    }
                }

                return new JsmNumberResult(JsmNumberStatus.NonFinite, double.NaN, tokenStart, wordEnd);
            }

            if (i + 1 < text.Length && text[i] == '0' && (text[i + 1] == 'x' || text[i + 1] == 'X') &&
                TryLexHex(text, i + 2, out double hexValue, out int hexEnd))
            {
                return Classify(negative ? -hexValue : hexValue, tokenStart, hexEnd);
            }

            int digitsStart = i;
            int integerDigits = 0;
            while (i < text.Length && text[i] >= '0' && text[i] <= '9')
            {
                i++;
                integerDigits++;
            }

            int fractionDigits = 0;
            if (i < text.Length && text[i] == '.')
            {
                int afterPoint = i + 1;
                int j = afterPoint;
                while (j < text.Length && text[j] >= '0' && text[j] <= '9')
                {
                    j++;
                    fractionDigits++;
                }

                if (integerDigits + fractionDigits > 0)
                {
                    i = j;
                }
            }

            if (integerDigits + fractionDigits == 0)
            {
                return new JsmNumberResult(JsmNumberStatus.NoNumber, 0.0, tokenStart, tokenStart);
            }

            if (i < text.Length && (text[i] == 'e' || text[i] == 'E'))
            {
                int j = i + 1;
                if (j < text.Length && (text[j] == '+' || text[j] == '-'))
                {
                    j++;
                }

                int exponentStart = j;
                while (j < text.Length && text[j] >= '0' && text[j] <= '9')
                {
                    j++;
                }

                if (j > exponentStart)
                {
                    i = j;
                }
            }

            string token = text.Substring(digitsStart, i - digitsStart);
            if (!double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out double value))
            {
                // Digits only, so this does not happen; kept so Lex cannot throw.
                return new JsmNumberResult(JsmNumberStatus.NoNumber, 0.0, tokenStart, tokenStart);
            }

            return Classify(negative ? -value : value, tokenStart, i);
        }

        // JSM's filterFloat: only FP_NORMAL and FP_ZERO pass.
        public static bool IsNormalOrZero(double value)
        {
            return Classify(value, 0, 0).Status == JsmNumberStatus.Ok;
        }

        // The double the model stores for a JSM number (JSM_PLAN.md 2.12, Step 7). JoyShockMapper
        // keeps 32 bit floats; the model keeps the shortest decimal that names the same float, so
        // "GYRO_SENS = 1.3" stores 1.3 rather than 1.2999999523162842, and a model value that is
        // already such a decimal reads back as itself. Values a float cannot hold come back as given.
        public static double ToModelValue(double value)
        {
            if (double.IsNaN(value) || double.IsInfinity(value))
            {
                return value;
            }

            float narrowed = (float)value;
            if (float.IsInfinity(narrowed))
            {
                return value;
            }

            return double.Parse(narrowed.ToString("R", CultureInfo.InvariantCulture), NumberStyles.Float,
                CultureInfo.InvariantCulture);
        }

        // True when a model value can be written as a JSM number and read back as exactly itself.
        public static bool IsExactModelValue(double value)
        {
            return IsNormalOrZero(value) && ToModelValue(value) == value;
        }

        private static JsmNumberResult Classify(double value, int start, int end)
        {
            if (double.IsNaN(value) || double.IsInfinity(value))
            {
                return new JsmNumberResult(JsmNumberStatus.OutOfRange, value, start, end);
            }

            float narrowed = (float)value;
            if (float.IsInfinity(narrowed))
            {
                return new JsmNumberResult(JsmNumberStatus.OutOfRange, value, start, end);
            }

            if (value != 0.0 && (narrowed == 0.0f || Math.Abs(narrowed) < SmallestNormalFloat))
            {
                return new JsmNumberResult(JsmNumberStatus.Subnormal, value, start, end);
            }

            return new JsmNumberResult(JsmNumberStatus.Ok, value, start, end);
        }

        private static bool MatchWord(string text, int index, string word, out int end)
        {
            end = index;
            if (index + word.Length > text.Length)
            {
                return false;
            }

            for (int k = 0; k < word.Length; k++)
            {
                if (char.ToLowerInvariant(text[index + k]) != word[k])
                {
                    return false;
                }
            }

            end = index + word.Length;
            return true;
        }

        // 0x1F, 0x1.8p3, 0x.8: hexadecimal digits, optional fraction, optional
        // binary exponent. Returns false when no hexadecimal digit follows "0x"
        // (strtof then reads just the "0").
        private static bool TryLexHex(string text, int start, out double value, out int end)
        {
            value = 0.0;
            end = start;
            int i = start;
            int digits = 0;
            double mantissa = 0.0;
            while (i < text.Length && Uri.IsHexDigit(text[i]))
            {
                mantissa = mantissa * 16.0 + HexValue(text[i]);
                i++;
                digits++;
            }

            int fractionDigits = 0;
            if (i < text.Length && text[i] == '.')
            {
                int j = i + 1;
                double scale = 1.0 / 16.0;
                double fraction = 0.0;
                while (j < text.Length && Uri.IsHexDigit(text[j]))
                {
                    fraction += HexValue(text[j]) * scale;
                    scale /= 16.0;
                    j++;
                    fractionDigits++;
                }

                if (digits + fractionDigits > 0)
                {
                    mantissa += fraction;
                    i = j;
                }
            }

            if (digits + fractionDigits == 0)
            {
                return false;
            }

            if (i < text.Length && (text[i] == 'p' || text[i] == 'P'))
            {
                int j = i + 1;
                bool negativeExponent = false;
                if (j < text.Length && (text[j] == '+' || text[j] == '-'))
                {
                    negativeExponent = text[j] == '-';
                    j++;
                }

                int exponentStart = j;
                int exponent = 0;
                while (j < text.Length && text[j] >= '0' && text[j] <= '9')
                {
                    if (exponent < 100000) exponent = exponent * 10 + (text[j] - '0');
                    j++;
                }

                if (j > exponentStart)
                {
                    mantissa *= Math.Pow(2.0, negativeExponent ? -exponent : exponent);
                    i = j;
                }
            }

            value = mantissa;
            end = i;
            return true;
        }

        private static int HexValue(char c)
        {
            if (c >= '0' && c <= '9') return c - '0';
            if (c >= 'a' && c <= 'f') return c - 'a' + 10;
            return c - 'A' + 10;
        }
    }
}
