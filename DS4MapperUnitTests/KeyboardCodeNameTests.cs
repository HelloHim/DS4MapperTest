using System.Collections;
using System.Reflection;
using DS4MapperTest;
using DS4MapperTest.ButtonActions;
using DS4MapperTest.MapperUtil;
using DS4MapperUnitTests.Jsm;
using Newtonsoft.Json.Linq;

namespace DS4MapperUnitTests
{
    // Keyboard outputs are saved as name strings and loaded through
    // OutputActionDataSerializer.ParseKeyboardCodeString. Every name the app
    // writes must load as the key it was written for, and every name older
    // profiles used must keep loading.
    [TestClass]
    public class KeyboardCodeNameTests
    {
        // Every spelling the loader accepted before the alias fix, with the key it
        // loads as now. Only "Equal" (was NEC_Equal) and "PrintScreen" (was
        // VK_PRINT) changed: both are the names the UI writes for OEMPlus and
        // Snapshot.
        private static readonly (string Name, VirtualKeys Key)[] AcceptedSpellings =
        {
            ("A", VirtualKeys.A), ("B", VirtualKeys.B), ("C", VirtualKeys.C), ("D", VirtualKeys.D), ("E", VirtualKeys.E), ("F", VirtualKeys.F),
            ("G", VirtualKeys.G), ("H", VirtualKeys.H), ("I", VirtualKeys.I), ("J", VirtualKeys.J), ("K", VirtualKeys.K), ("L", VirtualKeys.L),
            ("M", VirtualKeys.M), ("N", VirtualKeys.N), ("O", VirtualKeys.O), ("P", VirtualKeys.P), ("Q", VirtualKeys.Q), ("R", VirtualKeys.R),
            ("S", VirtualKeys.S), ("T", VirtualKeys.T), ("U", VirtualKeys.U), ("V", VirtualKeys.V), ("W", VirtualKeys.W), ("X", VirtualKeys.X),
            ("Y", VirtualKeys.Y), ("Z", VirtualKeys.Z), ("N1", VirtualKeys.N1), ("N2", VirtualKeys.N2), ("N3", VirtualKeys.N3), ("N4", VirtualKeys.N4),
            ("N5", VirtualKeys.N5), ("N6", VirtualKeys.N6), ("N7", VirtualKeys.N7), ("N8", VirtualKeys.N8), ("N9", VirtualKeys.N9), ("N0", VirtualKeys.N0),
            ("Minus", VirtualKeys.OEMMinus), ("Equal", VirtualKeys.OEMPlus), ("LeftBracket", VirtualKeys.OEM4), ("RightBracket", VirtualKeys.OEM6),
            ("Backslash", VirtualKeys.OEM5), ("Semicolor", VirtualKeys.OEM1), ("Quote", VirtualKeys.OEM7), ("Comma", VirtualKeys.OEMComma),
            ("Period", VirtualKeys.OEMPeriod), ("Slash", VirtualKeys.OEM2), ("Space", VirtualKeys.Space), ("Spacebar", VirtualKeys.Space),
            ("Backspace", VirtualKeys.Back), ("CapsLock", VirtualKeys.CapsLock), ("LeftAlt", VirtualKeys.LeftMenu), ("RightAlt", VirtualKeys.RightMenu),
            ("Windows", VirtualKeys.LeftWindows), ("LeftWindows", VirtualKeys.LeftWindows), ("RightWindows", VirtualKeys.RightWindows),
            ("LeftControl", VirtualKeys.LeftControl), ("RightControl", VirtualKeys.RightControl), ("Esc", VirtualKeys.Escape), ("Escape", VirtualKeys.Escape),
            ("LeftShift", VirtualKeys.LeftShift), ("RightShift", VirtualKeys.RightShift), ("Enter", VirtualKeys.Return), ("Return", VirtualKeys.Return),
            ("Tab", VirtualKeys.Tab), ("F1", VirtualKeys.F1), ("F2", VirtualKeys.F2), ("F3", VirtualKeys.F3), ("F4", VirtualKeys.F4), ("F5", VirtualKeys.F5),
            ("F6", VirtualKeys.F6), ("F7", VirtualKeys.F7), ("F8", VirtualKeys.F8), ("F9", VirtualKeys.F9), ("F10", VirtualKeys.F10), ("F11", VirtualKeys.F11),
            ("F12", VirtualKeys.F12), ("Up", VirtualKeys.Up), ("Down", VirtualKeys.Down), ("Left", VirtualKeys.Left), ("Right", VirtualKeys.Right),
            ("Insert", VirtualKeys.Insert), ("Delete", VirtualKeys.Delete), ("Home", VirtualKeys.Home), ("End", VirtualKeys.End),
            ("PageUp", VirtualKeys.Prior), ("PageDown", VirtualKeys.Next), ("PrintScreen", VirtualKeys.Snapshot), ("ScrollLock", VirtualKeys.ScrollLock),
            ("Pause", VirtualKeys.Pause), ("Break", VirtualKeys.Pause), ("VolumeUp", VirtualKeys.VolumeUp), ("VolumeDown", VirtualKeys.VolumeDown),
            ("VolumeMute", VirtualKeys.VolumeMute), ("MediaPlayPause", VirtualKeys.MediaPlayPause), ("Grave", VirtualKeys.OEM3), ("Tilde", VirtualKeys.OEM3),
        };

        [TestMethod]
        public void EveryPreviouslyAcceptedSpelling_StillLoads()
        {
            foreach ((string name, VirtualKeys key) in AcceptedSpellings)
            {
                Assert.AreEqual((uint)key, OutputActionDataSerializer.ParseKeyboardCodeString(name), name);
            }
        }

        // The names the editor's key list and alias table write (OutputDataAliasUtil)
        // and the names Quick Bind writes. The alias table's NEC_Equal entry is
        // only a display name: nothing writes NEC_Equal, and "Equal" means the
        // '=' key (OEMPlus) everywhere it is written.
        private static IEnumerable<(VirtualKeys Key, string Name, string Source)> NamesTheAppWrites()
        {
            foreach (KeyValuePair<VirtualKeys, string> pair in OutputDataAliasUtil.KeyboardStringAliasDict)
            {
                if (pair.Key != VirtualKeys.NEC_Equal) yield return (pair.Key, pair.Value, "OutputDataAliasUtil");
            }

            Type mapper = typeof(Mapper).Assembly.GetType("DS4MapperTest.Views.QuickBindKeyMapper", true);
            IDictionary keyMap = (IDictionary)mapper.GetField("keyMap", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
            foreach (object value in keyMap.Values)
            {
                (VirtualKeys key, string alias) = ((VirtualKeys, string))value;
                yield return (key, alias, "QuickBindKeyMapper");
            }
        }

        [TestMethod]
        public void EveryNameTheAppWrites_LoadsAsTheKeyItWasWrittenFor()
        {
            List<string> wrong = new List<string>();
            foreach ((VirtualKeys key, string name, string source) in NamesTheAppWrites())
            {
                uint parsed = OutputActionDataSerializer.ParseKeyboardCodeString(name);
                if (parsed != (uint)key) wrong.Add(source + " writes '" + name + "' for " + key + " but it loads as " + (VirtualKeys)parsed);
            }

            Assert.AreEqual(0, wrong.Count, string.Join("; ", wrong));
        }

        // The same through the real serializer: load, check the key, save, and
        // get the same name back.
        [TestMethod]
        public void EveryNameTheAppWrites_SurvivesLoadAndSave()
        {
            foreach ((VirtualKeys key, string name, string source) in NamesTheAppWrites())
            {
                JObject payload = JObject.Parse("{\"Id\":0,\"ActionMode\":\"ButtonAction\",\"Functions\":[{\"Type\":\"NormalPress\",\"OutputActions\":[{\"Type\":\"Keyboard\",\"Code\":\"" + name + "\"}]}]}");
                ButtonAction action = (ButtonAction)JsmSerializerRoundTrip.LoadAction(payload);
                Assert.AreEqual((int)key, action.ActionFuncs.Single().OutputActions.Single().OutputCode, source + " " + name);
                Assert.AreEqual(name, (string)JsmSerializerRoundTrip.RoundTrip(payload)["Functions"][0]["OutputActions"][0]["Code"], name);
            }
        }
    }
}
