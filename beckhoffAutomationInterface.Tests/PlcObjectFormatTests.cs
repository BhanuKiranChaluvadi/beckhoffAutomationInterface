using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using BeckhoffAutomationInterface.Sync;
using Xunit;

namespace BeckhoffAutomationInterface.Tests
{
    /// <summary>The object format keys the object file store and the sync manifest. A new bai
    /// build keeps both; only a change of how bai makes PLC objects starts them new.</summary>
    public class PlcObjectFormatTests
    {
        /// <summary>The SHA-256 of PlcObjectFormat.WriterSources (LF line ends) at PlcObjectFormat.Version.
        /// When this test fails: a writer source changed. If XAE can now save other object files from
        /// the same source, raise PlcObjectFormat.Version. Then put the new hash here.</summary>
        const string WriterSourcesSha256 = "308e33123b7aa53679b61f9cad7a59712cae49040d1be02af39735002a814a6d";

        [Fact]
        public void TheIdentityNamesTheFormatVersionNotTheBaiBuild()
        {
            Assert.Equal("plc-object-format " + PlcObjectFormat.Version, PlcObjectFormat.Identity);
        }

        [Fact]
        public void TheWriterSourcesAreAsRecordedForThisFormatVersion()
        {
            string root = SourceRoot();
            string text = string.Concat(PlcObjectFormat.WriterSources.Select(relative =>
                relative + "\n" + File.ReadAllText(Path.Combine(root, relative)).Replace("\r\n", "\n")));
            string actual;
            using (var sha = SHA256.Create())
                actual = string.Concat(sha.ComputeHash(Encoding.UTF8.GetBytes(text)).Select(b => b.ToString("x2")));
            Assert.True(actual == WriterSourcesSha256, "The PLC object writers changed (" + string.Join(", ", PlcObjectFormat.WriterSources)
                + "). If XAE can now save other object files from the same source, raise PlcObjectFormat.Version. Then set WriterSourcesSha256 to " + actual + ".");
        }

        /// <summary>The folder of the bai project sources (holds Sync/PouSyncEngine.cs), above the test output.</summary>
        static string SourceRoot()
        {
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
            {
                string candidate = Path.Combine(dir.FullName, "beckhoffAutomationInterface");
                if (File.Exists(Path.Combine(candidate, PlcObjectFormat.WriterSources[0])))
                    return candidate;
            }
            throw new DirectoryNotFoundException("The bai sources were not found above " + AppContext.BaseDirectory);
        }
    }
}
