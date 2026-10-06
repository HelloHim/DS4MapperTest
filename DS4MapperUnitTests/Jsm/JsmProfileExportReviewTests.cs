using DS4MapperTest.Jsm.Sync;
using DS4MapperTest.Universal.Profiles;
using System.Text;

namespace DS4MapperUnitTests.Jsm
{
    // A review helper, not a regression test: generates JSM text and the report from one of your own
    // profiles and writes <name>.jsm.txt and <name>.report.txt for reading. It runs only when
    // JSM_EXPORT_PROFILE names a .universal-profile.json; otherwise it is reported as inconclusive.
    // The output goes to JSM_EXPORT_OUT (default: the test output folder) and never into the folder
    // the profile came from. The profile file itself is only read.
    //
    // PowerShell, from the repository root:
    //   $env:JSM_EXPORT_PROFILE = "$env:APPDATA\DS4TestUniversal\Profiles\<file>.universal-profile.json"
    //   $env:JSM_EXPORT_OUT = "$env:USERPROFILE\Desktop\jsm-review"
    //   dotnet test DS4MapperTest.sln -c "Debug Tests" -p:Platform=x64 --filter "FullyQualifiedName~JsmProfileExportReviewTests" --logger "console;verbosity=detailed"
    //   Remove-Item Env:JSM_EXPORT_PROFILE, Env:JSM_EXPORT_OUT
    [TestClass]
    public class JsmProfileExportReviewTests
    {
        private const string ProfileVariable = "JSM_EXPORT_PROFILE";
        private const string OutputVariable = "JSM_EXPORT_OUT";

        public TestContext TestContext { get; set; }

        [TestMethod]
        public void ExportProfileForReview()
        {
            string path = Environment.GetEnvironmentVariable(ProfileVariable);
            if (string.IsNullOrWhiteSpace(path))
            {
                Assert.Inconclusive("Skipped: set " + ProfileVariable + " to a .universal-profile.json to export it for review.");
            }

            Assert.IsTrue(File.Exists(path), ProfileVariable + " does not name a file: " + path);
            string profileFolder = Path.GetFullPath(Path.GetDirectoryName(path));
            string output = Environment.GetEnvironmentVariable(OutputVariable);
            output = Path.GetFullPath(string.IsNullOrWhiteSpace(output) ? TestContext.TestRunResultsDirectory ?? AppContext.BaseDirectory : output);
            Assert.IsFalse(IsInside(output, profileFolder), "the output folder must not be the profiles folder: " + output);

            string json = File.ReadAllText(path, Encoding.UTF8);
            UniversalProfile profile = UniversalProfileSerializer.Deserialize(json);
            JsmExportTestKit.RoundTrip result = JsmExportTestKit.Check(profile);

            string name = Path.GetFileName(path);
            name = name.EndsWith(".universal-profile.json", StringComparison.OrdinalIgnoreCase)
                ? name.Substring(0, name.Length - ".universal-profile.json".Length)
                : Path.GetFileNameWithoutExtension(name);
            Directory.CreateDirectory(output);
            string textPath = Path.Combine(output, name + ".jsm.txt");
            string reportPath = Path.Combine(output, name + ".report.txt");
            File.WriteAllText(textPath, result.Text, new UTF8Encoding(false));
            File.WriteAllText(reportPath, "Profile: " + profile.DisplayName + "\r\nSource: " + path + "\r\nSelf check passes: " +
                result.Report.SelfCheckPasses + "\r\nIndependent round trip check: " + (result.Problem ?? "passed") + "\r\n\r\n" +
                result.Report.Render(), new UTF8Encoding(false));

            TestContext.WriteLine("wrote " + textPath);
            TestContext.WriteLine("wrote " + reportPath);
            TestContext.WriteLine(result.Text);
            TestContext.WriteLine(result.Report.Render());
            Assert.AreEqual(json, File.ReadAllText(path, Encoding.UTF8), "the profile file is never written");
            Assert.IsNull(result.Problem, result.Problem);
        }

        private static bool IsInside(string folder, string parent)
        {
            string a = folder.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            string b = parent.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            return a.StartsWith(b, StringComparison.OrdinalIgnoreCase);
        }
    }
}
