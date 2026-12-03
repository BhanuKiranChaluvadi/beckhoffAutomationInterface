using BeckhoffAutomationInterface;
using BeckhoffAutomationInterface.Cli;
using Xunit;

namespace BeckhoffAutomationInterface.Tests
{
    /// <summary>
    /// The subcommand parser. Filesystem fixtures only — no TwinCAT.
    /// </summary>
    public class CommandLineTests : System.IDisposable
    {
        readonly string _dir;
        readonly string _source;      // ST\Shark
        readonly string _tsproj;      // an adopted project: PLC_NFL_SHARK\PLC_NFL_SHARK.tsproj
        readonly string _ownedSln;    // a tool-created project: TwinCAT\Shark\Shark.sln
        readonly string _ownedTsproj; //                          TwinCAT\Shark\Shark\Shark.tsproj

        public CommandLineTests()
        {
            _dir = Path.Combine(Path.GetTempPath(), "CommandLineTests_" + Guid.NewGuid().ToString("N").Substring(0, 8));
            _source = Path.Combine(_dir, "ST", "Shark");
            Directory.CreateDirectory(_source);
            string adopted = Path.Combine(_dir, "PLC_NFL_SHARK");
            Directory.CreateDirectory(adopted);
            _tsproj = Path.Combine(adopted, "PLC_NFL_SHARK.tsproj");
            File.WriteAllText(_tsproj, "<TcSmProject/>");
            string solutionDir = Path.Combine(_dir, "TwinCAT", "Shark");
            Directory.CreateDirectory(Path.Combine(solutionDir, "Shark"));
            _ownedSln = Path.Combine(solutionDir, "Shark.sln");
            File.WriteAllText(_ownedSln, "");
            _ownedTsproj = Path.Combine(solutionDir, "Shark", "Shark.tsproj");
            File.WriteAllText(_ownedTsproj, "<TcSmProject/>");
        }

        public void Dispose() => Directory.Delete(_dir, recursive: true);

        RunOptions Parse(params string[] args) => CommandLine.Parse(args, cwd: _dir);

        static void Rejected(string expectedText, System.Func<RunOptions> parse)
        {
            var ex = Assert.Throws<UsageException>(() => parse());
            Assert.Contains(expectedText, ex.Message);
        }

        // ---------------------------------------------------------------- build

        [Theory]
        [InlineData("TwinCAT RT (x86)")]
        [InlineData("TwinCAT RT (x64)")]
        [InlineData("TwinCAT OS (x64)")]
        public void TargetPlatformIsExplicitForBuildSyncAndInit(string platform)
        {
            Assert.Equal(platform, Parse("build", _tsproj, "--platform", platform).TargetPlatform);
            Assert.Equal(platform, Parse("sync", "all", _source, "--project", _ownedSln, "--platform", platform).TargetPlatform);
            Assert.Equal(platform, Parse("init", _source, "--into", _dir, "--platform", platform).TargetPlatform);
            Assert.Null(Parse("build", _tsproj).TargetPlatform);
        }

        [Fact]
        public void InvalidTargetPlatformIsRejectedBeforeXae()
        {
            Rejected("Unsupported --platform", () => Parse("build", _tsproj, "--platform", "wrong"));
        }

        [Fact]
        public void Build_AdoptsTheProject()
        {
            RunOptions o = Parse("build", _tsproj);

            Assert.Equal(_tsproj, o.ExistingTsprojPath);
            Assert.Equal("PLC_NFL_SHARK", o.PlcProjectName);
            Assert.True(o.BuildOnly);
            Assert.False(o.SourceFolderExplicit);
        }

        [Fact]
        public void Build_FolderWithOneTsproj_AndOptions()
        {
            RunOptions o = Parse("build", Path.GetDirectoryName(_tsproj), "--plc", "PLC_NFL_prj", "--clean", "--variant", "SAS");

            Assert.Equal(_tsproj, o.ExistingTsprojPath);
            Assert.Equal("PLC_NFL_prj", o.PlcProjectName);
            Assert.True(o.Clean);
            Assert.Equal("SAS", o.Variant);
        }

        [Fact]
        public void Build_Errors()
        {
            Rejected("exactly one <project>", () => Parse("build"));
            Rejected("unknown option --plc-name", () => Parse("build", _tsproj, "--plc-name", "X"));      // renamed to --plc
            Rejected("either --variant or --all-variants", () => Parse("build", _tsproj, "--variant", "A", "--all-variants"));
        }

        [Fact]
        public void Init_IndependentPlcName_PersistsThroughSyncResolution()
        {
            RunOptions initial = Parse("init", _source, "--into", Path.Combine(_dir, "New"), "--name", "SAS", "--plc", "NFLite");
            Assert.Equal("SAS", initial.ProjectName);
            Assert.Equal("NFLite", initial.PlcProjectName);
            Assert.Equal("TIPC^NFLite", initial.PlcItemPath);
            File.WriteAllText(_ownedTsproj, "<TcSmProject><Project><Plc><Project Name='NFLite' PrjFilePath='NFLite/NFLite.plcproj'/></Plc></Project></TcSmProject>");
            RunOptions synced = Parse("sync", "all", _source, "--project", _ownedSln);
            Assert.Equal("NFLite", synced.PlcProjectName);
        }

        // ---------------------------------------------------------------- check

        [Theory]
        [InlineData("parse")]
        [InlineData("format")]
        public void Check_SourceModes(string mode)
        {
            RunOptions o = Parse("check", mode, _source, "--ignore", "Old*.st", "--ignore", "Tmp*.st");

            Assert.Equal(_source, o.SourceFolder);
            Assert.Equal(mode == "parse", o.ParseOnly);
            Assert.Equal(mode == "format", o.FormatCheck);
            Assert.Equal(new[] { "Old*.st", "Tmp*.st" }, o.IgnorePatterns);
        }

        [Fact]
        public void CheckEvents_NeedsTheProject()
        {
            RunOptions o = Parse("check", "events", _source, "--project", _tsproj);

            Assert.True(o.CheckEvents);
            Assert.Equal(_tsproj, o.ExistingTsprojPath);
            Rejected("needs --project", () => Parse("check", "events", _source));
            Rejected("unknown 'check' mode", () => Parse("check", "style", _source));
        }

        // ---------------------------------------------------------------- export

        [Fact]
        public void Export_Modes()
        {
            RunOptions io = Parse("export", "io", _source, "--project", _tsproj, "--overwrite");
            RunOptions all = Parse("export", "all", _source, "--project", _tsproj);
            RunOptions links = Parse("export", "links", _source, "--project", _tsproj, "--plc", "PLC_NFL_prj");

            Assert.Equal(ReverseExports.Io, io.ReverseExports);
            Assert.True(io.Overwrite);
            Assert.Equal(ReverseExports.All, all.ReverseExports);
            Assert.True(all.ExportLinks);                     // export all includes links.xml
            Assert.False(links.IsReverseExport);
            Assert.True(links.ExportLinks);
            Assert.Equal("PLC_NFL_prj", links.PlcProjectName);
        }

        [Fact]
        public void ExportObject()
        {
            RunOptions o = Parse("export", "object", "FB_Motor", _source, "--project", _tsproj);

            Assert.Equal("FB_Motor", o.ExportObjectName);
            Assert.False(o.IsReverseExport);
            Rejected("needs --project", () => Parse("export", "io", _source));
            Rejected("needs <ObjectName>", () => Parse("export", "object", "--project", _tsproj));
        }

        // ---------------------------------------------------------------- sync

        [Theory]
        [InlineData("code", 1)]
        [InlineData("libs", 2)]
        [InlineData("io", 4)]
        [InlineData("events", 8)]
        [InlineData("variants", 32)]
        [InlineData("safety", 64)]
        [InlineData("tasks", 128)]
        [InlineData("all", 255)]
        public void Sync_ModeSelectsTheStage(string mode, int stage) // SyncStages is internal: passed as int
        {
            Assert.Equal((SyncStages)stage, Parse("sync", mode, _source, "--project", _ownedSln).Stages);
        }

        [Fact]
        public void Sync_ProjectMayBeTheSln_ItsFolder_OrTheTsproj()
        {
            foreach (string project in new[] { _ownedSln, Path.GetDirectoryName(_ownedSln), _ownedTsproj })
            {
                RunOptions o = Parse("sync", "code", _source, "--project", project);

                Assert.Equal(_ownedSln, o.SolutionFilePath);
                Assert.Equal(_ownedTsproj, o.TsprojFilePath);
                Assert.Null(o.ExistingTsprojPath);     // tool-owned: opened and saved normally
                Assert.False(o.Init);
            }
        }

        [Fact]
        public void Sync_Options()
        {
            RunOptions o = Parse("sync", "all", _source, "--project", _ownedSln, "--confirm-delete",
                "--confirm-delete-io", "--clean", "--ignore", "Old*.st", "--variant", "SAS");

            Assert.True(o.ConfirmDeleteIo && o.Clean);   // --confirm-delete: accepted, no effect
            Assert.Equal(new[] { "Old*.st" }, o.IgnorePatterns);
            Assert.Equal("SAS", o.Variant);
        }

        [Fact]
        public void Sync_And_Init_ActivateInTheSameSession_OnlyWhenAsked()
        {
            Assert.Null(Parse("sync", "all", _source, "--project", _ownedSln).ActivateTarget);
            Assert.Equal("umrt", Parse("sync", "all", _source, "--project", _ownedSln, "--activate", "UmRT").ActivateTarget);
            Assert.Equal("umrt", Parse("init", _source, "--into", _dir, "--activate", "umrt").ActivateTarget);
            Rejected("unknown target", () => Parse("sync", "all", _source, "--project", _ownedSln, "--activate", "plc7"));
        }

        [Fact]
        public void Sync_DeletesStaleObjects_OnlyWhenAsked()
        {
            Assert.False(Parse("sync", "all", _source, "--project", _ownedSln).DeleteStaleObjects);
            Assert.True(Parse("sync", "all", _source, "--project", _ownedSln, "--delete-stale").DeleteStaleObjects);
        }

        [Fact]
        public void Sync_RefusesAProjectTheToolDidNotCreate_OrAMissingOne()
        {
            Rejected("not a project created by this tool", () => Parse("sync", "code", _source, "--project", _tsproj));
            Rejected("project not found", () => Parse("sync", "code", _source, "--project", Path.Combine(_dir, "Nope")));
            Rejected("needs --project", () => Parse("sync", "code", _source));
            Rejected("unknown 'sync' mode", () => Parse("sync", "everything", _source, "--project", _ownedSln));
            Rejected("unknown option --dest", () => Parse("sync", "all", _source, "--dest", _dir));   // replaced by --project
        }

        [Fact]
        public void RemovedFlagsAndModes_AreUnknown()
        {
            Rejected("unknown option --incremental.", () => Parse("sync", "all", _source, "--project", _ownedSln, "--incremental"));
            Rejected("unknown option --parse-only.", () => Parse("check", "format", _source, "--parse-only"));
            Rejected("unknown 'check' mode 'links'", () => Parse("check", "links", _source));
            Rejected("unknown option --colour.", () => Parse("build", _tsproj, "--colour"));
        }

        [Fact]
        public void Sync_ProjectFromStConfig()
        {
            File.WriteAllText(Path.Combine(_source, ".stconfig"), "project=" + _ownedSln + "\n");

            RunOptions o = Parse("sync", "all", _source);

            Assert.Equal(_ownedSln, o.SolutionFilePath);
        }

        [Fact]
        public void Sync_SafetyChoices_NeverComeFromStConfig()
        {
            File.WriteAllText(Path.Combine(_source, ".stconfig"), "confirm-delete=true\n");

            Rejected("unknown key 'confirm-delete'", () => Parse("sync", "all", _source, "--project", _ownedSln));
        }

        // ---------------------------------------------------------------- init

        [Fact]
        public void Init_CreatesUnderInto_NamedAfterTheSourceFolder()
        {
            string into = Path.Combine(_dir, "New");

            RunOptions o = Parse("init", _source, "--into", into);

            Assert.True(o.Init);
            Assert.Equal(SyncStages.All, o.Stages);
            Assert.Equal(Path.Combine(into, "Shark", "Shark.sln"), o.SolutionFilePath);
            Assert.Equal("SharkB", Parse("init", _source, "--into", into, "--name", "SharkB").ProjectName);
            Rejected("needs --into", () => Parse("init", _source));
        }

        // ---------------------------------------------------------------- .stconfig

        [Fact]
        public void StConfig_SuppliesProjectShellClean_AndCommandLineWins()
        {
            File.WriteAllText(Path.Combine(_source, ".stconfig"),
                "project=" + _tsproj + "\nshell=xae\nclean=true\n");

            RunOptions fromConfig = Parse("export", "io", _source);
            RunOptions overridden = CommandLine.Parse(new[] { "export", "io", _source }, shell: "vs2022", cwd: _dir);

            Assert.True(fromConfig.ConfigFileLoaded);
            Assert.Equal(_tsproj, fromConfig.ExistingTsprojPath);
            Assert.Equal("xae", fromConfig.Shell);
            Assert.True(fromConfig.Clean);
            Assert.Equal("vs2022", overridden.Shell);
        }

        [Fact]
        public void StConfig_RemovedKeys_AreUnknown()
        {
            File.WriteAllText(Path.Combine(_source, ".stconfig"), "dest=C:\\X\nincremental=true\nplc-name=P\n");

            var ex = Assert.Throws<UsageException>(() => Parse("check", "parse", _source));

            Assert.Contains("unknown key 'dest'", ex.Message);
            Assert.Contains("unknown key 'incremental'", ex.Message);
            Assert.Contains("unknown key 'plc-name'", ex.Message);
        }

        [Fact]
        public void StConfig_UnknownKey_Fails_NoConfig_Skips()
        {
            File.WriteAllText(Path.Combine(_source, ".stconfig"), "colour=blue\n");

            Rejected("unknown key 'colour'", () => Parse("check", "parse", _source));
            Assert.False(Parse("check", "parse", _source, "--no-config").ConfigFileLoaded);
        }

        [Fact]
        public void StConfig_ConfigFlag_PointsAtAnotherFolder()
        {
            string elsewhere = Path.Combine(_dir, "cfg");
            Directory.CreateDirectory(elsewhere);
            File.WriteAllText(Path.Combine(elsewhere, ".stconfig"), "shell=vs2022\n");

            Assert.Equal("vs2022", Parse("check", "parse", _source, "--config", elsewhere).Shell);
        }

        [Fact]
        public void UnknownCommand_IsRejected()
        {
            Rejected("unknown command", () => Parse("deploy", _source));
        }
    }
}
