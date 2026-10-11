using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Document;
using DS4MapperTest.Jsm.Interpretation;
using DS4MapperTest.Universal.Profiles;
using System.Globalization;
using System.Linq;

namespace DS4MapperTest.Jsm.Sync
{
    // A brand new text profile from the New Profile panel (JSM_PLAN.md 8.8), ready to save. Blank
    // text is the template. Text that applies is applied onto JsmBaseline at creation. Text that
    // does not (Error lines, or a merge that fails) is still created: the model is JsmBaseline's and
    // the text is stored exactly as given with no applied hash, so the editor opens on it with its
    // diagnostics and the unapplied marker until it is fixed and applied. No text is ever dropped.
    public sealed class JsmNewTextProfile
    {
        private JsmNewTextProfile(UniversalProfile profile, bool applied, int errorCount, string message)
        {
            Profile = profile;
            Applied = applied;
            ErrorCount = errorCount;
            Message = message ?? string.Empty;
        }

        public UniversalProfile Profile { get; }

        // False when the text was stored without being applied.
        public bool Applied { get; }

        public int ErrorCount { get; }

        // What the New Profile panel says when the text was not applied; empty otherwise.
        public string Message { get; }

        public static JsmNewTextProfile Create(string name, string text)
        {
            string draft = string.IsNullOrWhiteSpace(text) ? JsmProfileSession.NewProfileTemplate : text;
            JsmProfileSession session = JsmProfileSession.CreateNew(name, draft, new JsmApplyCoordinator(null, null));
            JsmApplyOutcome outcome = session.Apply(JsmApplyPolicy.Strict, confirmResets: true);
            bool applied = outcome.Status == JsmApplyStatus.Applied;

            UniversalProfile profile = applied ? outcome.Model ?? session.Baseline.Clone() : session.Baseline.Clone();
            profile.DisplayName = name;
            profile.Description = name;
            session.StampInto(profile);
            if (applied)
            {
                return new JsmNewTextProfile(profile, true, 0, string.Empty);
            }

            int errors = CountErrors(draft);
            string message = errors > 0 ? NotAppliedMessage(errors) : "The text could not be applied (" + outcome.Message +
                "), so it was stored not applied; the profile starts from JoyShockMapper's defaults.";
            return new JsmNewTextProfile(profile, false, errors, message);
        }

        // What Create would say for this text, for the New Profile panel before the profile is made.
        public static string Notice(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return string.Empty;
            int errors = CountErrors(text);
            return errors > 0 ? NotAppliedMessage(errors) : string.Empty;
        }

        // Errors as the JSM Editor counts them: one per line with an error, or one for an error that
        // belongs to no line.
        private static int CountErrors(string text)
        {
            JsmInterpretResult run = JsmInterpreter.Run(JsmDocument.Parse(text, JsmCommandTable.Default), null, null);
            int lines = run.LineStatuses.Count(status => status.File == null && status.Status == JsmLineStatus.Error);
            return lines > 0 ? lines : run.HasErrors ? 1 : 0;
        }

        private static string NotAppliedMessage(int errors)
        {
            string count = errors.ToString(CultureInfo.InvariantCulture) + (errors == 1 ? " error" : " errors");
            return "The text has " + count + ", so it is stored not applied: the profile starts from JoyShockMapper's defaults " +
                "until the errors are fixed and the text is applied in the JSM Editor.";
        }
    }
}
