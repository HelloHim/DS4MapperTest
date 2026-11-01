using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using System.Collections.Generic;

namespace DS4MapperTest.MapperUtil
{
    // The name each JoypadActionCodes value is saved under. Most values have several names
    // (BtnLShoulder, X360_LB, Btn5), and which one Enum.ToString or StringEnumConverter picks
    // depends on how many names the enum has, so adding a code could rename existing ones in
    // saved profiles. These are the names written before the misc button codes were added;
    // every name still loads, as Enum.Parse accepts any of them. A new code must be added here.
    public static class JoypadActionCodeNames
    {
        private static readonly Dictionary<JoypadActionCodes, string> names = new Dictionary<JoypadActionCodes, string>()
        {
            [JoypadActionCodes.AlwaysOn] = "AlwaysOn",
            [JoypadActionCodes.BtnNorth] = "BtnNorth",
            [JoypadActionCodes.X360_B] = "X360_B",
            [JoypadActionCodes.BtnSouth] = "BtnSouth",
            [JoypadActionCodes.Btn4] = "Btn4",
            [JoypadActionCodes.X360_LB] = "X360_LB",
            [JoypadActionCodes.BtnRShoulder] = "BtnRShoulder",
            [JoypadActionCodes.Btn7] = "Btn7",
            [JoypadActionCodes.Btn8] = "Btn8",
            [JoypadActionCodes.BtnSelect] = "BtnSelect",
            [JoypadActionCodes.Btn10] = "Btn10",
            [JoypadActionCodes.Btn11] = "Btn11",
            [JoypadActionCodes.BtnDPadUp] = "BtnDPadUp",
            [JoypadActionCodes.X360_DPAD_DOWN] = "X360_DPAD_DOWN",
            [JoypadActionCodes.BtnDPadLeft] = "BtnDPadLeft",
            [JoypadActionCodes.Btn15] = "Btn15",
            [JoypadActionCodes.Btn16] = "Btn16",
            [JoypadActionCodes.Btn17] = "Btn17",
            [JoypadActionCodes.Btn18] = "Btn18",
            [JoypadActionCodes.Btn19] = "Btn19",
            [JoypadActionCodes.Btn20] = "Btn20",
            [JoypadActionCodes.LPadClick] = "LPadClick",
            [JoypadActionCodes.RPadTouch] = "RPadTouch",
            [JoypadActionCodes.RPadClick] = "RPadClick",
            [JoypadActionCodes.LTFullPull] = "LTFullPull",
            [JoypadActionCodes.Btn25] = "Btn25",
            [JoypadActionCodes.Btn26] = "Btn26",
            [JoypadActionCodes.Btn27] = "Btn27",
            [JoypadActionCodes.Btn28] = "Btn28",
            [JoypadActionCodes.Btn29] = "Btn29",
            [JoypadActionCodes.Btn30] = "Btn30",
            [JoypadActionCodes.Btn31] = "Btn31",
            [JoypadActionCodes.Btn32] = "Btn32",
            [JoypadActionCodes.Btn33] = "Btn33",
            [JoypadActionCodes.CenterPadTouch] = "CenterPadTouch",
            [JoypadActionCodes.CenterPadClick] = "CenterPadClick",
            [JoypadActionCodes.Btn36] = "Btn36",
            [JoypadActionCodes.Btn37] = "Btn37",
            [JoypadActionCodes.BtnMax] = "BtnMax",
            [JoypadActionCodes.AxisLX] = "AxisLX",
            [JoypadActionCodes.Axis2] = "Axis2",
            [JoypadActionCodes.X360_RX] = "X360_RX",
            [JoypadActionCodes.AxisRY] = "AxisRY",
            [JoypadActionCodes.Axis5] = "Axis5",
            [JoypadActionCodes.AxisRTrigger] = "AxisRTrigger",
            [JoypadActionCodes.AxisMax] = "AxisMax",
            [JoypadActionCodes.AxisLXNeg] = "AxisLXNeg",
            [JoypadActionCodes.Axis1Pos] = "Axis1Pos",
            [JoypadActionCodes.Axis2Neg] = "Axis2Neg",
            [JoypadActionCodes.AxisLYPos] = "AxisLYPos",
            [JoypadActionCodes.Axis3Neg] = "Axis3Neg",
            [JoypadActionCodes.Axis3Pos] = "Axis3Pos",
            [JoypadActionCodes.AxisRYNeg] = "AxisRYNeg",
            [JoypadActionCodes.Axis4Pos] = "Axis4Pos",
            [JoypadActionCodes.MiscButton1] = "MiscButton1",
            [JoypadActionCodes.MiscButton2] = "MiscButton2",
            [JoypadActionCodes.MiscButton3] = "MiscButton3",
            [JoypadActionCodes.MiscButton4] = "MiscButton4",
            [JoypadActionCodes.MiscButton5] = "MiscButton5",
            [JoypadActionCodes.MiscButton6] = "MiscButton6",
            [JoypadActionCodes.MiscButton7] = "MiscButton7",
            [JoypadActionCodes.MiscButton8] = "MiscButton8",
            [JoypadActionCodes.MiscButton9] = "MiscButton9",
            [JoypadActionCodes.MiscButton10] = "MiscButton10",
            [JoypadActionCodes.MiscButton11] = "MiscButton11",
            [JoypadActionCodes.MiscButton12] = "MiscButton12",
            [JoypadActionCodes.MiscButton13] = "MiscButton13",
            [JoypadActionCodes.MiscButton14] = "MiscButton14",
            [JoypadActionCodes.MiscButton15] = "MiscButton15",
            [JoypadActionCodes.MiscButton16] = "MiscButton16",
        };

        public static IReadOnlyDictionary<JoypadActionCodes, string> All => names;

        public static string Name(JoypadActionCodes code)
        {
            return names.TryGetValue(code, out string name) ? name : code.ToString();
        }
    }

    // Writes a JoypadActionCodes under its pinned name. Reading is unchanged.
    public sealed class JoypadActionCodeConverter : StringEnumConverter
    {
        public override void WriteJson(JsonWriter writer, object value, JsonSerializer serializer)
        {
            if (value is JoypadActionCodes code)
            {
                writer.WriteValue(JoypadActionCodeNames.Name(code));
                return;
            }

            base.WriteJson(writer, value, serializer);
        }
    }
}
