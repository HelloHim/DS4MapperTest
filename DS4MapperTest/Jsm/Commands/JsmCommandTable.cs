using DS4MapperTest.Jsm.Parsing;
using System;
using System.Collections.Generic;
using System.Linq;

namespace DS4MapperTest.Jsm.Commands
{
    // Every JSM command this app knows, by name (JSM_PLAN.md 6.1). Immutable.
    // Names are case sensitive, like JoyShockMapper's.
    public sealed class JsmCommandTable
    {
        private static readonly Lazy<JsmCommandTable> defaultTable =
            new Lazy<JsmCommandTable>(JsmCommandTableBuilder.BuildDefault);

        private readonly Dictionary<string, JsmCommand> byName;
        private readonly JsmCommand[] all;
        private readonly string[] names;

        // The table of the JSM and JSM-CC commands. Built once.
        public static JsmCommandTable Default => defaultTable.Value;

        public IEnumerable<JsmCommand> All => all;

        public int Count => all.Length;

        internal JsmCommandTable(IEnumerable<JsmCommand> commands)
        {
            all = commands.ToArray();
            byName = new Dictionary<string, JsmCommand>(all.Length, StringComparer.Ordinal);
            foreach (JsmCommand command in all)
            {
                byName.Add(command.Info.Name, command);
            }

            names = all.Select(command => command.Info.Name).ToArray();
        }

        public bool TryGet(string name, out JsmCommand command)
        {
            if (name == null)
            {
                command = null;
                return false;
            }

            return byName.TryGetValue(name, out command);
        }

        // Finds a command whose name differs from 'name' only by case, for the
        // JSM0102 "write it in upper case" diagnostic.
        public bool TryGetIgnoringCase(string name, out JsmCommand command)
        {
            command = null;
            if (string.IsNullOrEmpty(name))
            {
                return false;
            }

            string upper = name.ToUpperInvariant();
            return byName.TryGetValue(upper, out command);
        }

        // Command names closest to 'unknown' by edit distance, for "did you mean".
        public IEnumerable<string> NearestNames(string unknown, int max)
        {
            if (string.IsNullOrEmpty(unknown) || max <= 0)
            {
                return Array.Empty<string>();
            }

            return JsmKeyNames.SuggestFrom(unknown, names, max);
        }
    }
}
