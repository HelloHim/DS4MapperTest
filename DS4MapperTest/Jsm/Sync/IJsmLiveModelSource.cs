using DS4MapperTest.Universal.Profiles;
using System;

namespace DS4MapperTest.Jsm.Sync
{
    // Where Apply takes its merge base from (JSM_PLAN.md 8.4 step 4). Never a stale disk copy.
    public interface IJsmLiveModelSource
    {
        // The model the profile has now, including unsaved UI edits (the classic editor's
        // UniversalClassicProfileProjector.BuildUpdatedProfile output). Null when no controller is
        // connected: Apply then merges onto the session's own model.
        UniversalProfile GetLiveModel();

        // The controller whose mapper Apply switches, or null when none is connected (Apply then
        // merges and keeps the result in the session only, for the next save).
        Guid? LogicalControllerId { get; }
    }
}
