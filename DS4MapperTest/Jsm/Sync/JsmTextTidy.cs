using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Document;
using DS4MapperTest.Jsm.Interpretation;
using DS4MapperTest.Jsm.Translation;
using DS4MapperTest.Universal.Profiles;
using Newtonsoft.Json.Linq;
using System;
using System.Linq;
using System.Text.RegularExpressions;

namespace DS4MapperTest.Jsm.Sync
{
    // The text an Apply or a save leaves in the editor: JsmccLayout (JSM_custom_curve's layout) when it says the same to JoyShockMapper as
    // the text did. JSM_custom_curve's own editor does not ask; here a text that merges differently once its lines have moved (a
    // RESET_MAPPINGS in the middle of the script, say) or that does not run keeps its order, and only gets the three required lines
    // it lacks (TELEMETRY_ENABLED, TELEMETRY_PORT and RESET_MAPPINGS), so that no text is ever without them.
    internal static class JsmTextTidy
    {
        private static readonly Regex[] Required =
        {
            new Regex(@"^\s*RESET_MAPPINGS\b", RegexOptions.IgnoreCase | RegexOptions.Multiline | RegexOptions.CultureInvariant),
            new Regex(@"^\s*TELEMETRY_ENABLED\b", RegexOptions.IgnoreCase | RegexOptions.Multiline | RegexOptions.CultureInvariant),
            new Regex(@"^\s*TELEMETRY_PORT\b", RegexOptions.IgnoreCase | RegexOptions.Multiline | RegexOptions.CultureInvariant),
        };

        // 'model' is what the text is merged onto to compare the two; the text itself is not changed when it differs.
        internal static string Tidy(string text, UniversalProfile model)
        {
            text = text ?? string.Empty;
            string laidOut = JsmccLayout.Normalise(text);
            if (string.Equals(laidOut, text, StringComparison.Ordinal)) return text;
            return SameMeaning(text, laidOut, model) ? laidOut : WithRequiredLines(text);
        }

        // The required lines that are missing, ahead of the text as it is.
        internal static string WithRequiredLines(string text)
        {
            text = text ?? string.Empty;
            string[] lines = JsmccLayout.RequiredLines.ToArray();
            string missing = string.Concat(Required.Select((pattern, index) => pattern.IsMatch(text) ? string.Empty : lines[index] + "\r\n"));
            return missing.Length == 0 ? text : missing + text;
        }

        private static bool SameMeaning(string before, string after, UniversalProfile model)
        {
            try
            {
                JsmInterpretResult first = JsmInterpreter.Run(JsmDocument.Parse(before, JsmCommandTable.Default), null, null);
                JsmInterpretResult second = JsmInterpreter.Run(JsmDocument.Parse(after, JsmCommandTable.Default), null, null);
                if (first.HasErrors || second.HasErrors) return false;

                UniversalProfile baseModel = (model ?? JsmBaseline.CreateNewTextProfile("tidy")).Clone();
                JsmMergeResult one = JsmMergeCompiler.Merge(baseModel.Clone(), first.State);
                JsmMergeResult two = JsmMergeCompiler.Merge(baseModel.Clone(), second.State);
                if (!one.Succeeded || !two.Succeeded || one.Model == null || two.Model == null) return false;
                return JToken.DeepEquals(UniversalProfileSerializer.ToJObject(one.Model), UniversalProfileSerializer.ToJObject(two.Model));
            }
            catch (Exception exception) when (exception is InvalidOperationException || exception is ArgumentException || exception is NullReferenceException)
            {
                return false;
            }
        }
    }
}
