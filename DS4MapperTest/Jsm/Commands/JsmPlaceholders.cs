using DS4MapperTest.Jsm.Document;
using DS4MapperTest.Jsm.Parsing;
using System;
using System.Collections.Generic;

namespace DS4MapperTest.Jsm.Commands
{
    // The smallest versions of the types the JsmCommand signatures need
    // (JSM_PLAN.md 6.1). Each is filled in by the step named on it; nothing
    // here may depend on WPF.

    // A typed value after "=". Filled in at Step 4, which adds the arithmetic
    // the interpreter needs. Step 3 only carries what the Step 2 value parsers
    // return.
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
            return new JsmValue(JsmValueKind.Float, text, value, value, null, false, default(JsmAxisSignPair), null, default(JsmColor), null);
        }

        public static JsmValue FromFloatXY(string text, double x, double y)
        {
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

        public static JsmValue FromGyroButton(string text, JsmGyroButtonValue gyroButton)
        {
            return new JsmValue(JsmValueKind.GyroButton, text, 0, 0, null, false, default(JsmAxisSignPair), gyroButton, default(JsmColor), null);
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
    }

    // What TryParse appends its diagnostics to. Filled in at Step 4 (the
    // interpreter adds the script state).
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

    // The semantic model of a script: the value of every setting after running
    // the lines in order. Filled in at Step 4.
    public sealed class JsmScriptState
    {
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
