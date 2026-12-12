using DS4MapperTest.Universal.Profiles;
using System;

namespace DS4MapperTest.Jsm.Sync
{
    // Switches the running mapper of one controller to a profile. The real
    // implementation wraps UniversalMappingRuntime.SwitchProfile, the call the classic save
    // path uses, so the old profile is released cleanly. An exception means the switch did not
    // happen; Apply then reports a failure and changes nothing.
    public interface IJsmRuntimeSwitch
    {
        void SwitchProfile(Guid logicalControllerId, UniversalProfile model);

        // After a switch: why the virtual controller the profile asks for is not running, or null (also when unknown).
        string VirtualOutputProblem(Guid logicalControllerId) => null;
    }
}
