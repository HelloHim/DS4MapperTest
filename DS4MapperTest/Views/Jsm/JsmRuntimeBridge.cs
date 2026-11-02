using DS4MapperTest.Jsm.Sync;
using DS4MapperTest.Universal.Editor;
using DS4MapperTest.Universal.Mapping;
using DS4MapperTest.Universal.Profiles;
using DS4MapperTest.ViewModels;
using System;

namespace DS4MapperTest.Views.Jsm
{
    // The live model Apply merges onto (JSM_PLAN.md 8.4 step 4): what Save would write now, unsaved
    // classic editor edits included. It is the same projection the classic save uses
    // (UniversalClassicProfileProjector.BuildUpdatedProfile over the profile file), read under
    // the controller's session lock because the mapper thread owns the live Profile.
    public sealed class JsmLiveModelSource : IJsmLiveModelSource
    {
        private readonly Func<ProfileEditorTestViewModel> editor;
        private readonly Func<UniversalMapperSession> controllerSession;
        private readonly UniversalProfileStore store;

        public JsmLiveModelSource(Func<ProfileEditorTestViewModel> editor, Func<UniversalMapperSession> controllerSession, UniversalProfileStore store)
        {
            this.editor = editor ?? throw new ArgumentNullException(nameof(editor));
            this.controllerSession = controllerSession ?? throw new ArgumentNullException(nameof(controllerSession));
            this.store = store ?? throw new ArgumentNullException(nameof(store));
        }

        // Null (the session's own model is used) when the classic editor is not editing a universal profile.
        public UniversalProfile GetLiveModel()
        {
            ProfileEditorTestViewModel vm = editor();
            if (vm?.DeviceMapper is not UniversalMapper mapper || vm.ProfileEnt == null)
            {
                return null;
            }

            UniversalProfile latest = store.LoadFromPath(vm.ProfileEnt.ProfilePath);
            UniversalProfile live = null;
            UniversalMapperSession session = controllerSession();
            if (session != null)
            {
                session.RunExclusive(() => live = UniversalClassicProfileProjector.BuildUpdatedProfile(mapper, vm.DeviceMapper.ActionProfile, latest));
            }
            else
            {
                live = UniversalClassicProfileProjector.BuildUpdatedProfile(mapper, vm.DeviceMapper.ActionProfile, latest);
            }

            return live;
        }

        public Guid? LogicalControllerId => controllerSession()?.LogicalControllerId;
    }

    // Switches the controller's running profile through UniversalMappingRuntime.SwitchProfile, the
    // call the classic save path uses (JSM_PLAN.md 8.4 step 7).
    public sealed class JsmRuntimeSwitch : IJsmRuntimeSwitch
    {
        private readonly Func<UniversalMappingRuntime> runtime;

        public JsmRuntimeSwitch(Func<UniversalMappingRuntime> runtime)
        {
            this.runtime = runtime ?? throw new ArgumentNullException(nameof(runtime));
        }

        public void SwitchProfile(Guid logicalControllerId, UniversalProfile model)
        {
            UniversalMappingRuntime current = runtime() ?? throw new InvalidOperationException("The mapping runtime is not running.");
            current.SwitchProfile(logicalControllerId, model);
        }

        public string VirtualOutputProblem(Guid logicalControllerId)
        {
            return runtime()?.VirtualOutputProblem(logicalControllerId);
        }
    }
}
