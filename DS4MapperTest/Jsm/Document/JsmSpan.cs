using System;

namespace DS4MapperTest.Jsm.Document
{
    // A column range inside JsmLine.Raw. Columns are zero based UTF-16 offsets
    // from the start of Raw, so a span never includes the line ending.
    public readonly struct JsmSpan : IEquatable<JsmSpan>
    {
        public static readonly JsmSpan Empty = new JsmSpan(0, 0);

        public int Start { get; }
        public int Length { get; }
        public int End => Start + Length;
        public bool IsEmpty => Length == 0;

        public JsmSpan(int start, int length)
        {
            if (start < 0) throw new ArgumentOutOfRangeException(nameof(start));
            if (length < 0) throw new ArgumentOutOfRangeException(nameof(length));

            Start = start;
            Length = length;
        }

        public bool Equals(JsmSpan other)
        {
            return Start == other.Start && Length == other.Length;
        }

        public override bool Equals(object obj)
        {
            return obj is JsmSpan other && Equals(other);
        }

        public override int GetHashCode()
        {
            return (Start * 397) ^ Length;
        }

        public static bool operator ==(JsmSpan left, JsmSpan right)
        {
            return left.Equals(right);
        }

        public static bool operator !=(JsmSpan left, JsmSpan right)
        {
            return !left.Equals(right);
        }

        public override string ToString()
        {
            return $"[{Start}, {End})";
        }
    }
}
