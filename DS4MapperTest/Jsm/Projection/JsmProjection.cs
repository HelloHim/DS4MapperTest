using System;
using System.Collections.Generic;
using System.Linq;

namespace DS4MapperTest.Jsm.Projection
{
    // A part of the model that JSM commands own (JSM_PLAN.md 7.1, 8.6(a)): the
    // projections are the expressible surface, everything else is residue.
    // Step 5a only fixes the shape; the button projection (Step 5b) and the
    // others subclass it and add Read and Write.
    public abstract class JsmProjection
    {
        // A short name for reports ("Buttons", "Gyro").
        public string Name { get; }

        // The JSM command names this projection reads and writes. The command
        // table test of JSM_PLAN.md 6.2 checks that every Implemented command
        // is listed by exactly one projection.
        public IReadOnlyList<string> Commands { get; }

        protected JsmProjection(string name, IEnumerable<string> commands)
        {
            Name = name ?? throw new ArgumentNullException(nameof(name));
            Commands = (commands ?? Enumerable.Empty<string>()).ToArray();
        }

        public override string ToString()
        {
            return Name;
        }
    }
}
