using System;
using System.Collections.Generic;
using DS4MapperTest.MapperUtil;

namespace DS4MapperTest.ActionUtil
{
    // JoyShockMapper's "-K" (the release action modifier, shown in the app as "Release only"). When its
    // button is pressed it sends only a key up for each of its keys and clears any toggle of those keys.
    // It never presses anything, it does not look at whether another button still holds the key (that
    // key stays up until something presses it again), and it has no setting.
    //
    // Not the same as Release Press ("/"), which is an event: it fires when its button is released.
    public class ReleaseOnlyFunc : ActionFunc
    {
        private bool status;

        public ReleaseOnlyFunc()
        {
        }

        public ReleaseOnlyFunc(ReleaseOnlyFunc srcFunc)
        {
            srcFunc.CopyTo(this);
        }

        public override void Prepare(Mapper mapper, bool state, ActionFuncStateData stateData)
        {
            if (status == state)
            {
                return;
            }

            status = state;
            activeEvent = true;
            active = false;
            outputActive = false;
            if (status)
            {
                finished = false;
                foreach (OutputActionData output in outputActions)
                {
                    mapper.ForceReleaseOutput(output);
                }

                ActionFunc.ClearTogglesOf(mapper, outputActions);
            }
            else
            {
                finished = true;
            }
        }

        public override void Event(Mapper mapper, ActionFuncStateData stateData)
        {
            active = false;
            outputActive = false;
            activeEvent = false;
        }

        public override void Release(Mapper mapper)
        {
            status = false;
            active = false;
            outputActive = false;
            activeEvent = false;
            finished = false;
        }

        public override string Describe(Mapper mapper)
        {
            List<string> keys = new List<string>();
            foreach (OutputActionData data in outputActions)
            {
                keys.Add(data.Describe(mapper));
            }

            return keys.Count > 0 ? $"-({string.Join(", ", keys)})" : string.Empty;
        }

        public override string DescribeOutputActions(Mapper mapper)
        {
            List<string> keys = new List<string>();
            foreach (OutputActionData data in outputActions)
            {
                keys.Add(data.Describe(mapper));
            }

            return keys.Count > 0 ? string.Join(", ", keys) : "Unbound";
        }
    }
}
