using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Sync;
using DS4MapperTest.Universal.Profiles;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace DS4MapperTest.Jsm.Projection
{
    // One chord layer the text owns: ExtensionData["jsm"].chordLayers[i] (JSM_PLAN.md 8.1, 8.6(d)).
    public sealed class JsmChordLayerEntry : IEquatable<JsmChordLayerEntry>
    {
        public int Set { get; }
        public int Layer { get; }
        public string Name { get; }
        public JsmButton Chord { get; }

        public JsmChordLayerEntry(int set, int layer, string name, JsmButton chord)
        {
            Set = set;
            Layer = layer;
            Name = name ?? string.Empty;
            Chord = chord;
        }

        public JObject ToJson()
        {
            return new JObject
            {
                ["set"] = Set,
                ["layer"] = Layer,
                ["name"] = Name,
                ["chord"] = JsmButtons.NameOf(Chord),
            };
        }

        public bool Equals(JsmChordLayerEntry other)
        {
            return other != null && Set == other.Set && Layer == other.Layer && Chord == other.Chord &&
                string.Equals(Name, other.Name, StringComparison.Ordinal);
        }

        public override bool Equals(object obj) => Equals(obj as JsmChordLayerEntry);

        public override int GetHashCode() => HashCode.Combine(Set, Layer, Name, Chord);

        public override string ToString()
        {
            return JsmButtons.NameOf(Chord) + " -> set " + Set.ToString(CultureInfo.InvariantCulture) + ", layer " +
                Layer.ToString(CultureInfo.InvariantCulture) + " \"" + Name + "\"";
        }
    }

    // The chord layers a profile's text owns (JSM_PLAN.md 8.6(d)): the stored entries checked
    // against the profile. An entry is valid only while set 0 has a layer (not layer 0) at that
    // index with that name; a layer the user deleted or renamed in the UI makes its entry stale,
    // and the layer is then an ordinary UI layer. One entry per layer and per chord: a later
    // duplicate is stale. Malformed entries are skipped. Reading never throws.
    public sealed class JsmChordLayerRegistry
    {
        public const string LayerNamePrefix = "JSM chord ";

        public static readonly JsmChordLayerRegistry Empty = new JsmChordLayerRegistry(
            Array.Empty<JsmChordLayerEntry>(), Array.Empty<JsmChordLayerEntry>(), Array.Empty<string>());

        // Valid entries, in stored order.
        public IReadOnlyList<JsmChordLayerEntry> Entries { get; }

        // Well formed entries that no longer match a layer (or repeat a layer or chord).
        public IReadOnlyList<JsmChordLayerEntry> Stale { get; }

        // Why malformed entries were skipped.
        public IReadOnlyList<string> Problems { get; }

        private JsmChordLayerRegistry(IReadOnlyList<JsmChordLayerEntry> entries, IReadOnlyList<JsmChordLayerEntry> stale, IReadOnlyList<string> problems)
        {
            Entries = entries;
            Stale = stale;
            Problems = problems;
        }

        // "JSM chord L": the name of the layer a chord button holds.
        public static string LayerName(JsmButton chord) => LayerNamePrefix + JsmButtons.NameOf(chord);

        public static JsmChordLayerRegistry Read(UniversalProfile model)
        {
            if (model == null)
            {
                return Empty;
            }

            IReadOnlyList<JsmChordLayerEntry> stored = JsmProfileTextStore.ReadChordLayers(model, out IReadOnlyList<string> problems);
            UniversalProfileActionSet set = model.ActionSets.FirstOrDefault(item => item.Index == 0);
            List<JsmChordLayerEntry> valid = new List<JsmChordLayerEntry>();
            List<JsmChordLayerEntry> stale = new List<JsmChordLayerEntry>();
            foreach (JsmChordLayerEntry entry in stored)
            {
                bool matches = entry.Set == 0 && entry.Layer > 0 && set != null &&
                    set.Layers.Count(layer => layer.Index == entry.Layer) == 1 &&
                    string.Equals(set.Layers.First(layer => layer.Index == entry.Layer).Name, entry.Name, StringComparison.Ordinal);
                if (matches && !valid.Any(other => other.Layer == entry.Layer || other.Chord == entry.Chord))
                {
                    valid.Add(entry);
                }
                else
                {
                    stale.Add(entry);
                }
            }

            return new JsmChordLayerRegistry(valid, stale, problems);
        }

        public bool TryGet(JsmButton chord, out JsmChordLayerEntry entry)
        {
            entry = Entries.FirstOrDefault(item => item.Chord == chord);
            return entry != null;
        }

        public bool OwnsLayer(int layer) => Entries.Any(entry => entry.Layer == layer);

        // The layer indexes of the valid entries (all in set 0).
        public IReadOnlyCollection<int> Layers => Entries.Select(entry => entry.Layer).ToList();
    }

    // The func that holds a chord layer while its chord button is down (JSM_PLAN.md 7.4 step 4,
    // Step 11a spikes 1 and 2), appended to the Functions of the chord button's slot:
    //   {"Type":"NormalPress","OutputActions":[{"Type":"HoldActionLayer","Layer":n}],"Settings":{"Interruptable":false}}
    // Interruptable must be off: a regular press that is interruptable waits for the decision window
    // of a hold, double or simultaneous press on the same button and is cancelled when one of them
    // claims the press (ButtonAction.ConfigureRegularPressInterruptDelay), so "L = Q NONE" would never
    // hold the layer. JoyShockMapper's chord is active whenever the button is down. Only a func of
    // exactly this shape is the compiler's; anything else that names a layer is the user's (residue).
    public static class JsmChordHolds
    {
        public static JObject Func(int layer)
        {
            return new JObject
            {
                ["Type"] = "NormalPress",
                ["OutputActions"] = new JArray(new JObject { ["Type"] = "HoldActionLayer", ["Layer"] = layer }),
                ["Settings"] = new JObject { ["Interruptable"] = false },
            };
        }

        // The classic save writes the settings of every regular press that has any with
        // "FireDelayMs":0 and "ShouldSerializeFireDelayMs":false (in ActionFuncSerializers that
        // ShouldSerialize member is a property, not a method). Those two keys at those values are the
        // save's normal form, not the user's: a copy of the func without them, or the func itself.
        public static JObject WithoutSaveNoise(JObject func)
        {
            if (!(func?["Settings"] is JObject settings) || !(settings["ShouldSerializeFireDelayMs"] != null ||
                settings["FireDelayMs"]?.Type == JTokenType.Integer && settings.Value<int>("FireDelayMs") == 0))
            {
                return func;
            }

            JObject copy = (JObject)func.DeepClone();
            JObject copySettings = (JObject)copy["Settings"];
            if (copySettings["ShouldSerializeFireDelayMs"]?.Type == JTokenType.Boolean && !copySettings.Value<bool>("ShouldSerializeFireDelayMs"))
            {
                copySettings.Remove("ShouldSerializeFireDelayMs");
            }

            if (copySettings["FireDelayMs"]?.Type == JTokenType.Integer && copySettings.Value<int>("FireDelayMs") == 0)
            {
                copySettings.Remove("FireDelayMs");
            }

            return copy;
        }

        // The layer a func holds when it has exactly the compiler's shape (or that shape as the classic
        // save writes it), otherwise null.
        public static int? HeldLayer(JToken func)
        {
            if (func is JObject raw)
            {
                func = WithoutSaveNoise(raw);
            }

            if (!(func is JObject obj) || obj.Count != 3 || obj["Type"]?.Type != JTokenType.String || obj.Value<string>("Type") != "NormalPress" ||
                !(obj["OutputActions"] is JArray outputs) || outputs.Count != 1 || !(outputs[0] is JObject output) || output.Count != 2 ||
                output["Type"]?.Type != JTokenType.String || output.Value<string>("Type") != "HoldActionLayer" || output["Layer"]?.Type != JTokenType.Integer ||
                !(obj["Settings"] is JObject settings) || settings.Count != 1 || settings["Interruptable"]?.Type != JTokenType.Boolean ||
                settings.Value<bool>("Interruptable"))
            {
                return null;
            }

            long layer = output["Layer"].Value<long>();
            return layer >= 0 && layer <= int.MaxValue ? (int?)layer : null;
        }

        // The layer when this output object is the HoldActionLayer output of a compiler hold func
        // (output -> OutputActions array -> its property -> the func), otherwise null.
        public static int? HeldLayerOfOutput(JObject output)
        {
            return output?.Parent?.Parent?.Parent is JObject func ? HeldLayer(func) : null;
        }

        // The layers held by compiler funcs in a slot (a JSON object with "Functions").
        public static IReadOnlyList<int> HeldLayers(JObject slot)
        {
            if (!(slot?["Functions"] is JArray funcs))
            {
                return Array.Empty<int>();
            }

            return funcs.Select(HeldLayer).Where(layer => layer.HasValue).Select(layer => layer.Value).ToList();
        }

        // The slot without the compiler funcs that hold one of 'layers': a copy when there is any,
        // the slot itself otherwise (null stays null).
        public static JObject Strip(JObject slot, IReadOnlyCollection<int> layers)
        {
            if (slot == null || layers == null || layers.Count == 0 || !(slot["Functions"] is JArray funcs) ||
                !funcs.Any(func => HeldLayer(func) is int held && layers.Contains(held)))
            {
                return slot;
            }

            JObject copy = (JObject)slot.DeepClone();
            JArray copyFuncs = (JArray)copy["Functions"];
            foreach (JToken func in copyFuncs.Where(func => HeldLayer(func) is int held && layers.Contains(held)).ToList())
            {
                func.Remove();
            }

            return copy;
        }

        // Makes the compiler funcs of the 'managed' layers in the slot exactly 'wanted' (each once):
        // a wanted func already there stays where it is, a missing one is appended, the others are
        // removed. Funcs of layers outside 'managed' are never touched. True when the slot changed.
        public static bool Reconcile(JObject slot, IReadOnlyCollection<int> managed, IReadOnlyCollection<int> wanted)
        {
            if (!(slot["Functions"] is JArray funcs))
            {
                if (wanted.Count == 0)
                {
                    return false;
                }

                funcs = new JArray();
                slot["Functions"] = funcs;
            }

            bool changed = false;
            HashSet<int> kept = new HashSet<int>();
            foreach (JToken func in funcs.ToList())
            {
                if (!(HeldLayer(func) is int held) || !(managed.Contains(held) || wanted.Contains(held)))
                {
                    continue;
                }

                if (wanted.Contains(held) && kept.Add(held))
                {
                    continue;
                }

                func.Remove();
                changed = true;
            }

            foreach (int layer in wanted.OrderBy(layer => layer).Where(layer => !kept.Contains(layer)))
            {
                funcs.Add(Func(layer));
                changed = true;
            }

            return changed;
        }
    }
}
