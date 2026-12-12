using System.Collections;
using System.Reflection;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using DS4MapperTest;
using DS4MapperTest.MapperUtil;

namespace DS4MapperUnitTests
{
    [TestClass]
    public class FlickTurnMultiplierCompensationTests
    {
        private static OutputActionData CreateFlickTurn()
        {
            return new OutputActionData(OutputActionData.ActionType.CameraTurn, 0)
            {
                cameraTurnAngle = 90.0,
                cameraTurnDurationMs = 100.0,
                cameraTurnCounts360 = 2000.0,
            };
        }

        private static double TotalCountsOfQueuedFlick(OutputActionData data)
        {
            TestMapper mapper = new();
            mapper.RunEventFromButton(data, true);

            FieldInfo field = typeof(Mapper).GetField("pendingFlicks", BindingFlags.Instance | BindingFlags.NonPublic);
            IList flicks = (IList)field.GetValue(mapper);
            Assert.AreEqual(1, flicks.Count, "The press should queue one flick.");
            object flick = flicks[0];
            return (double)flick.GetType().GetField("totalCounts").GetValue(flick);
        }

        [TestMethod]
        public void CompensationIsOffByDefault()
        {
            OutputActionData data = CreateFlickTurn();

            Assert.IsFalse(data.cameraTurnMultiplierCompensation);
            Assert.AreEqual(1.0, data.cameraTurnAccelerationMultiplier);
            Assert.AreEqual(500.0, TotalCountsOfQueuedFlick(data), 0.0001);
        }

        [TestMethod]
        public void EnabledCompensationDividesTheTurnByTheMultiplier()
        {
            OutputActionData data = CreateFlickTurn();
            data.cameraTurnMultiplierCompensation = true;
            data.cameraTurnAccelerationMultiplier = 2.5;

            Assert.AreEqual(200.0, TotalCountsOfQueuedFlick(data), 0.0001);
        }

        [TestMethod]
        public void DisabledCompensationIgnoresTheMultiplier()
        {
            OutputActionData data = CreateFlickTurn();
            data.cameraTurnAccelerationMultiplier = 4.0;

            Assert.AreEqual(500.0, TotalCountsOfQueuedFlick(data), 0.0001);
        }

        [TestMethod]
        public void MultiplierIsKeptInTheSafeRangeAtRunTime()
        {
            OutputActionData data = CreateFlickTurn();
            data.cameraTurnMultiplierCompensation = true;
            data.cameraTurnAccelerationMultiplier = 0.0;

            // Clamped to the 0.01 minimum rather than dividing by zero.
            Assert.AreEqual(50000.0, TotalCountsOfQueuedFlick(data), 0.0001);
        }

        [TestMethod]
        public void CopyingAnActionKeepsTheCompensation()
        {
            OutputActionData source = CreateFlickTurn();
            source.cameraTurnMultiplierCompensation = true;
            source.cameraTurnAccelerationMultiplier = 1.75;

            OutputActionData copy = new(source);

            Assert.IsTrue(copy.cameraTurnMultiplierCompensation);
            Assert.AreEqual(1.75, copy.cameraTurnAccelerationMultiplier);
        }

        private static string Serialise(OutputActionData data)
        {
            return JsonConvert.SerializeObject(new OutputActionDataSerializer(data));
        }

        [TestMethod]
        public void ProfilesWithoutCompensationSaveExactlyAsBefore()
        {
            string json = Serialise(CreateFlickTurn());

            Assert.IsFalse(json.Contains("MultiplierCompensation"));
            Assert.IsFalse(json.Contains("AccelerationMultiplier"));
        }

        [TestMethod]
        public void CompensationRoundTripsThroughTheProfile()
        {
            OutputActionData data = CreateFlickTurn();
            data.cameraTurnMultiplierCompensation = true;
            data.cameraTurnAccelerationMultiplier = 3.25;

            string json = Serialise(data);
            JObject parsed = JObject.Parse(json);
            Assert.AreEqual(true, parsed["MultiplierCompensation"]?.Value<bool>());
            Assert.AreEqual(3.25, parsed["AccelerationMultiplier"]?.Value<double>());

            OutputActionDataSerializer restored = JsonConvert.DeserializeObject<OutputActionDataSerializer>(json);
            Assert.IsTrue(restored.OutputData.cameraTurnMultiplierCompensation);
            Assert.AreEqual(3.25, restored.OutputData.cameraTurnAccelerationMultiplier);
            Assert.AreEqual(90.0, restored.OutputData.cameraTurnAngle);
        }

        [TestMethod]
        public void LoadedMultiplierIsClampedToTheSafeRange()
        {
            string json = "{\"Type\":\"CameraTurn\",\"Angle\":90,\"Duration\":100," +
                "\"MultiplierCompensation\":true,\"AccelerationMultiplier\":500}";

            OutputActionDataSerializer restored = JsonConvert.DeserializeObject<OutputActionDataSerializer>(json);

            Assert.AreEqual(100.0, restored.OutputData.cameraTurnAccelerationMultiplier);
        }
    }
}
