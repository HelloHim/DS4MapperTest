using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Parsing;

namespace DS4MapperUnitTests.Jsm
{
    internal static class JsmTestTables
    {
        // Every command is Implemented, Preserved or Ignored now, so the Pending status is tested on a command that only
        // exists here.
        public const string PendingCommand = "TEST_PENDING";

        public static readonly JsmCommandTable WithPending = JsmCommandTableBuilder.BuildDefaultWith(builder =>
            builder.Pending(PendingCommand, 14, valueKind: JsmValueKind.Float, category: "Gyro", help: "A command no step runs yet.",
                syntax: "x", example: "TEST_PENDING = 1", defaultText: "1"));
    }
}
