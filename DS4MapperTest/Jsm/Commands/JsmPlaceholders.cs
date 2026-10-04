using DS4MapperTest.Jsm.Document;
using DS4MapperTest.Jsm.Parsing;
using System;
using System.Collections.Generic;

namespace DS4MapperTest.Jsm.Commands
{
    // The smallest versions of the types the JsmCommand signatures need
    // (JSM_PLAN.md 6.1). Each is filled in by the step named on it; nothing
    // here may depend on WPF.

    // A typed value after "=" (JSM_PLAN.md 6.1). Immutable.
    public sealed class JsmValue
    {
        public JsmValueKind Kind { get; }

        // The value text as written (trimmed).
        public string Text { get; }

        // Float: X (Y equals X). FloatXY: both. FlickSnap: X is the angle count (0, 4 or 8).
        public double X { get; }
        public double Y { get; }

        // Enum, TriggerMode, Path and Text: the name or the text.
        public string Name { get; }

        // Switch.
        public bool IsOn { get; }

        public JsmAxisSignPair Axis { get; }
        public JsmGyroButtonValue GyroButton { get; }
        public JsmColor Color { get; }
        public JsmBindingValue Binding { get; }

        private JsmValue(JsmValueKind kind, string text, double x, double y, string name, bool isOn,
            JsmAxisSignPair axis, JsmGyroButtonValue gyroButton, JsmColor color, JsmBindingValue binding)
        {
            Kind = kind;
            Text = text ?? string.Empty;
            X = x;
            Y = y;
            Name = name;
            IsOn = isOn;
            Axis = axis;
            GyroButton = gyroButton;
            Color = color;
            Binding = binding;
        }

        public static JsmValue None(string text)
        {
            return new JsmValue(JsmValueKind.None, text, 0, 0, null, false, default(JsmAxisSignPair), null, default(JsmColor), null);
        }

        public static JsmValue FromFloat(string text, double value)
        {
            value = (double)(float)value;
            return new JsmValue(JsmValueKind.Float, text, value, value, null, false, default(JsmAxisSignPair), null, default(JsmColor), null);
        }

        public static JsmValue FromFloatXY(string text, double x, double y)
        {
            x = (double)(float)x;
            y = (double)(float)y;
            return new JsmValue(JsmValueKind.FloatXY, text, x, y, null, false, default(JsmAxisSignPair), null, default(JsmColor), null);
        }

        public static JsmValue FromName(JsmValueKind kind, string text, string name)
        {
            return new JsmValue(kind, text, 0, 0, name, false, default(JsmAxisSignPair), null, default(JsmColor), null);
        }

        public static JsmValue FromNumber(JsmValueKind kind, string text, double number)
        {
            return new JsmValue(kind, text, number, number, null, false, default(JsmAxisSignPair), null, default(JsmColor), null);
        }

        public static JsmValue FromSwitch(string text, bool isOn)
        {
            return new JsmValue(JsmValueKind.Switch, text, 0, 0, null, isOn, default(JsmAxisSignPair), null, default(JsmColor), null);
        }

        public static JsmValue FromAxis(string text, JsmAxisSignPair axis)
        {
            return new JsmValue(JsmValueKind.AxisSignPair, text, 0, 0, null, false, axis, null, default(JsmColor), null);
        }

        // commandName is GYRO_ON or GYRO_OFF: the two share one variable, so the value says which wrote it.
        public static JsmValue FromGyroButton(string text, JsmGyroButtonValue gyroButton, string commandName = null)
        {
            return new JsmValue(JsmValueKind.GyroButton, text, 0, 0, commandName, false, default(JsmAxisSignPair), gyroButton, default(JsmColor), null);
        }

        public static JsmValue FromColor(string text, JsmColor color)
        {
            return new JsmValue(JsmValueKind.Color, text, 0, 0, null, false, default(JsmAxisSignPair), null, color, null);
        }

        public static JsmValue FromBinding(string text, JsmBindingValue binding)
        {
            return new JsmValue(JsmValueKind.Binding, text, 0, 0, null, false, default(JsmAxisSignPair), null, default(JsmColor), binding);
        }

        public override string ToString()
        {
            return Text;
        }

        // The value in a stable, normalised form: how the interpreter compares values and how
        // JsmStateDump prints them. Floats are the 32 bit values JoyShockMapper stores.
        public string Format()
        {
            switch (Kind)
            {
                case JsmValueKind.Float:
                    return FormatFloat(X);
                case JsmValueKind.FloatXY:
                    return X == Y ? FormatFloat(X) : FormatFloat(X) + " " + FormatFloat(Y);
                case JsmValueKind.Switch:
                    return IsOn ? "ON" : "OFF";
                case JsmValueKind.FlickSnap:
                    return X == 4 ? "FOUR" : X == 8 ? "EIGHT" : "NONE";
                case JsmValueKind.AxisSignPair:
                    return Axis.First == Axis.Second ? AxisName(Axis.First) : AxisName(Axis.First) + " " + AxisName(Axis.Second);
                case JsmValueKind.Color:
                    return "x" + Color.Red.ToString("X2") + Color.Green.ToString("X2") + Color.Blue.ToString("X2");
                case JsmValueKind.GyroButton:
                    if (GyroButton == null) return string.Empty;
                    return GyroButton.Kind == JsmGyroButtonKind.LeftStick ? "LEFT_STICK"
                        : GyroButton.Kind == JsmGyroButtonKind.RightStick ? "RIGHT_STICK"
                        : GyroButton.NoneWithBackslash ? "NONE\\" : GyroButton.Button;
                case JsmValueKind.Binding:
                    return Binding == null ? string.Empty : Binding.Text.Trim();
                case JsmValueKind.None:
                    return Text;
                default:
                    return Name ?? Text;
            }
        }

        // Two values are equal when they print the same (and, for GYRO_ON and GYRO_OFF, came from the same command).
        public bool SameAs(JsmValue other)
        {
            return other != null && Kind == other.Kind && Format() == other.Format() &&
                (Kind != JsmValueKind.GyroButton || Name == other.Name);
        }

        private static string FormatFloat(double value)
        {
            return ((float)value).ToString("R", System.Globalization.CultureInfo.InvariantCulture);
        }

        private static string AxisName(int sign)
        {
            return sign < 0 ? "INVERTED" : "STANDARD";
        }
    }

    // What TryParse appends its diagnostics to.
    public sealed class JsmParseContext
    {
        public List<JsmDiagnostic> Diagnostics { get; } = new List<JsmDiagnostic>();

        // The column in the line where the value text starts, so diagnostic
        // spans are columns of Raw.
        public int ValueOffset { get; }

        public JsmParseContext(int valueOffset = 0)
        {
            ValueOffset = valueOffset;
        }
    }


    // What a projection writes into when a script is applied to a profile.
    // Filled in at Step 5.
    public sealed class JsmMergeContext
    {
    }

    // What Read says about the model for the properties a command owns
    // (JSM_PLAN.md 2.12 and 6.1).
    public enum JsmReadKind
    {
        // The JSM default, nothing to write.
        Default,

        // A value JSM can say exactly; the text for it is Value.Text.
        Exact,

        // Something JSM cannot say exactly; never written.
        UiOnly,
    }

    public sealed class JsmReadResult
    {
        public static readonly JsmReadResult Default = new JsmReadResult(JsmReadKind.Default, null, null, false);

        public JsmReadKind Kind { get; }
        public JsmValue Value { get; }
        public string Reason { get; }

        // For UiOnly: whether the UI only part changes how the profile feels.
        public bool AffectsFeel { get; }

        private JsmReadResult(JsmReadKind kind, JsmValue value, string reason, bool affectsFeel)
        {
            Kind = kind;
            Value = value;
            Reason = reason;
            AffectsFeel = affectsFeel;
        }

        public static JsmReadResult Exact(JsmValue value)
        {
            if (value == null) throw new ArgumentNullException(nameof(value));
            return new JsmReadResult(JsmReadKind.Exact, value, null, false);
        }

        public static JsmReadResult UiOnly(string reason, bool affectsFeel)
        {
            return new JsmReadResult(JsmReadKind.UiOnly, null, reason ?? string.Empty, affectsFeel);
        }
    }

    // One completion candidate. Filled in at Step 16.
    public sealed class JsmCompletionItem
    {
        public string Text { get; }
        public string Description { get; }

        public JsmCompletionItem(string text, string description)
        {
            Text = text ?? throw new ArgumentNullException(nameof(text));
            Description = description ?? string.Empty;
        }
    }

    // What completion is asked for. Filled in at Step 16.
    public sealed class JsmCompletionContext
    {
        // The text typed so far in the value position.
        public string Prefix { get; }

        public JsmCompletionContext(string prefix)
        {
            Prefix = prefix ?? string.Empty;
        }
    }
}
