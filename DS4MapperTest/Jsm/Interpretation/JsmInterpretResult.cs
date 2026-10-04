using DS4MapperTest.Jsm.Document;
using System.Collections.Generic;

namespace DS4MapperTest.Jsm.Interpretation
{
    // The outcome of running a script (JSM_PLAN.md 5.3, 7.1).
    public sealed class JsmInterpretResult
    {
        // The final state of JoyShockMapper after the script.
        public JsmScriptState State { get; }

        // Semantic diagnostics only (JSM0401 and the like). The syntactic ones stay in JsmDocument.Diagnostics.
        // Lines are one based; Line and File say where (File is null for the document that was run, otherwise
        // the name of the included file). Sorted by file (document first), line, column, code.
        public IReadOnlyList<JsmDiagnostic> Diagnostics { get; }

        // The winning line of every stored value; the same object as State.Origins.
        public JsmLineMap Origins => State.Origins;

        internal JsmInterpretResult(JsmScriptState state, IReadOnlyList<JsmDiagnostic> diagnostics)
        {
            State = state;
            Diagnostics = diagnostics;
        }
    }
}
