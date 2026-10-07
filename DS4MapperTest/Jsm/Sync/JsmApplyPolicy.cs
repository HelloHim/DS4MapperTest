namespace DS4MapperTest.Jsm.Sync
{
    // What Apply does with lines whose effective status is Error (JSM_PLAN.md 8.7).
    public enum JsmApplyPolicy
    {
        // The default: Apply is refused while any line is an Error, and nothing changes.
        Strict,

        // JoyShockMapper's own behaviour: the valid lines are applied, the invalid ones are
        // skipped (an errored line already changes nothing in the interpreter) and counted.
        SkipInvalidLines,
    }
}
