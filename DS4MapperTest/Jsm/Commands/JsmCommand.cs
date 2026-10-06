using DS4MapperTest.Jsm.Document;
using DS4MapperTest.Jsm.Interpretation;
using DS4MapperTest.Jsm.Parsing;
using DS4MapperTest.Jsm.Projection;
using DS4MapperTest.Universal.Profiles;
using System;
using System.Collections.Generic;

namespace DS4MapperTest.Jsm.Commands
{
    // One JSM command (JSM_PLAN.md 6.1). The command table holds one per name.
    public abstract class JsmCommand
    {
        public JsmCommandInfo Info { get; }

        protected JsmCommand(JsmCommandInfo info)
        {
            Info = info ?? throw new ArgumentNullException(nameof(info));
        }

        // 1. Parses the text after '=' into a typed value and appends JSM02xx
        //    and JSM03xx diagnostics to ctx. Never throws.
        public abstract bool TryParse(string valueText, JsmParseContext ctx, out JsmValue value);

        // 2. Interpreter step: mutates the script state, running the JSM filter
        //    and keeping the current value when the filter rejects. 'value' is the
        //    parsed value, or null when the line is "= DEFAULT" (line.IsReset) or
        //    when the value could not be used. The default stores the value, and
        //    the line that wrote it, in the state; Pending, Preserved and Ignored
        //    commands do the same, so later steps only add consumers (JsmCommandApplier).
        public virtual void Apply(JsmScriptState state, JsmChord chord, JsmValue value, JsmLine line)
        {
            JsmCommandApplier.Apply(this, state, chord, value, line);
        }

        // 3. Projection, model to text (JSM_PLAN.md 2.12 and 8.6). Says what the
        //    model holds for the properties this command owns in 'chord'.
        //    Steps 5 and later override it.
        public virtual JsmReadResult Read(UniversalProfile model, JsmChord chord)
        {
            return JsmReadResult.UiOnly("no projection yet", false);
        }

        // 4. Projection, text to model. Writes 'value' (null means the JSM
        //    default) into the properties this command owns, through Split and
        //    Join so every UI only property is kept (JSM_PLAN.md 8.6(b)).
        public virtual void Write(JsmMergeContext ctx, JsmChord chord, JsmValue value)
        {
        }

        // 5. Completion candidates for the value position. Step 16 overrides it.
        public virtual IEnumerable<JsmCompletionItem> CompleteValue(JsmCompletionContext ctx)
        {
            yield break;
        }

        public override string ToString()
        {
            return Info.ToString();
        }
    }

    // The command every table entry is, until a later step gives a command its
    // own projection. TryParse follows Info.ValueKind with the Step 2 parsers.
    internal sealed class JsmTableCommand : JsmCommand
    {
        public JsmTableCommand(JsmCommandInfo info)
            : base(info)
        {
        }

        public override bool TryParse(string valueText, JsmParseContext ctx, out JsmValue value)
        {
            valueText = valueText ?? string.Empty;
            ctx = ctx ?? new JsmParseContext();
            string text = valueText.Trim();
            int offset = ctx.ValueOffset;

            switch (Info.ValueKind)
            {
                case JsmValueKind.Float:
                {
                    JsmParseResult<double> result = JsmValueParsers.ParseFloat(valueText, offset);
                    ctx.Diagnostics.AddRange(result.Diagnostics);
                    value = result.Success ? JsmValue.FromFloat(text, result.Value) : null;
                    return result.Success;
                }

                case JsmValueKind.FloatXY:
                {
                    JsmParseResult<JsmFloatXY> result = JsmValueParsers.ParseFloatXY(valueText, offset);
                    ctx.Diagnostics.AddRange(result.Diagnostics);
                    value = result.Success ? JsmValue.FromFloatXY(text, result.Value.X, result.Value.Y) : null;
                    return result.Success;
                }

                case JsmValueKind.Enum:
                {
                    JsmParseResult<string> result = JsmValueParsers.ParseEnum(valueText, Info.EnumValues, offset);
                    ctx.Diagnostics.AddRange(result.Diagnostics);
                    value = result.Success ? JsmValue.FromName(JsmValueKind.Enum, text, result.Value) : null;
                    return result.Success;
                }

                case JsmValueKind.Switch:
                {
                    JsmParseResult<bool> result = JsmValueParsers.ParseSwitch(valueText, offset);
                    ctx.Diagnostics.AddRange(result.Diagnostics);
                    value = result.Success ? JsmValue.FromSwitch(text, result.Value) : null;
                    return result.Success;
                }

                case JsmValueKind.AxisSignPair:
                {
                    JsmParseResult<JsmAxisSignPair> result = JsmValueParsers.ParseAxisSignPair(valueText, offset);
                    ctx.Diagnostics.AddRange(result.Diagnostics);
                    value = result.Success ? JsmValue.FromAxis(text, result.Value) : null;
                    return result.Success;
                }

                case JsmValueKind.FlickSnap:
                {
                    JsmParseResult<int> result = JsmValueParsers.ParseFlickSnap(valueText, offset);
                    ctx.Diagnostics.AddRange(result.Diagnostics);
                    value = result.Success ? JsmValue.FromNumber(JsmValueKind.FlickSnap, text, result.Value) : null;
                    return result.Success;
                }

                case JsmValueKind.TriggerMode:
                {
                    JsmParseResult<string> result = JsmValueParsers.ParseTriggerMode(valueText, offset);
                    ctx.Diagnostics.AddRange(result.Diagnostics);
                    value = result.Success ? JsmValue.FromName(JsmValueKind.TriggerMode, text, result.Value) : null;
                    return result.Success;
                }

                case JsmValueKind.GyroButton:
                {
                    JsmParseResult<JsmGyroButtonValue> result = JsmValueParsers.ParseGyroButton(valueText, offset);
                    ctx.Diagnostics.AddRange(result.Diagnostics);
                    value = result.Success ? JsmValue.FromGyroButton(text, result.Value, Info.Name) : null;
                    return result.Success;
                }

                case JsmValueKind.Color:
                {
                    JsmParseResult<JsmColor> result = JsmValueParsers.ParseColor(valueText, offset);
                    ctx.Diagnostics.AddRange(result.Diagnostics);
                    value = result.Success ? JsmValue.FromColor(text, result.Value) : null;
                    return result.Success;
                }

                case JsmValueKind.Path:
                {
                    JsmParseResult<string> result = JsmValueParsers.ParsePath(valueText, offset);
                    ctx.Diagnostics.AddRange(result.Diagnostics);
                    value = result.Success ? JsmValue.FromName(JsmValueKind.Path, text, result.Value) : null;
                    return result.Success;
                }

                case JsmValueKind.Text:
                {
                    JsmParseResult<string> result = JsmValueParsers.ParseText(valueText);
                    ctx.Diagnostics.AddRange(result.Diagnostics);
                    value = result.Success ? JsmValue.FromName(JsmValueKind.Text, text, result.Value) : null;
                    return result.Success;
                }

                case JsmValueKind.Binding:
                {
                    // Spans of the binding parser are columns of valueText.
                    JsmBindingParseResult result = JsmBindingValueParser.Parse(valueText);
                    foreach (JsmDiagnostic diagnostic in result.Diagnostics)
                    {
                        ctx.Diagnostics.Add(diagnostic.Shifted(offset));
                    }

                    value = JsmValue.FromBinding(text, result.Value);
                    return !result.HasErrors;
                }

                default:
                    value = JsmValue.None(text);
                    return true;
            }
        }
    }
}
