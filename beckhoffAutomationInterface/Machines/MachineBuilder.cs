using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Web.Script.Serialization;
using BeckhoffAutomationInterface.Sync;
using static BeckhoffAutomationInterface.Clock;

namespace BeckhoffAutomationInterface.Machines
{
    /// <summary>One line of the summary table.</summary>
    sealed class MachineRow
    {
        public string Machine;
        public string Mode = "-";
        public string Parse = "-";
        public string Build = "-";
        public string Links = "-";
        public string Activate = "-";
        public string Verify = "-";
        public string Tests = "-";
        public string Time = "-";
        /// <summary>The shell crashed or hung (RPC error or timeout): retried once, fresh.</summary>
        public bool Crashed;

        public MachineRow(string machine) { Machine = machine; }

        public bool BuildPassed => Parse == "PASS" && Build.StartsWith("PASS") && !Links.StartsWith("FAIL");
        public bool TestPassed => BuildPassed && Activate == "PASS" && Verify == "PASS" && Tests.StartsWith("PASS");
    }

    /// <summary>What a machine build must do.</summary>
    sealed class MachineBuildRequest
    {
        public MachineLayout Layout;
        public bool Fresh;
        public bool Release;
        public bool Simulation;
        public string Platform;
        public string Shell;
        public IReadOnlyList<string> BuildInputs = MachineManifest.DefaultBuildInputs;
        /// <summary>Activate on UmRT in the same session after the build (machine test).</summary>
        public bool Activate;
        public string ActivateNetId;
        /// <summary>With Activate: takes the UmRT lock just before the activation (waits while another
        /// run tests); false = not activated, Activate is BUSY.</summary>
        public Func<bool> AcquireUmRt;
        public int TimeoutS = 60;
        /// <summary>machine dev: after the first activation, keep the session open and run
        /// MachineDev rounds (VerifyAndTest after each activation).</summary>
        public bool Develop;
        /// <summary>(row, verify): verify expect.json (true only right after an activation) and run the scenarios; sets row.Verify and row.Tests.</summary>
        public Action<MachineRow, bool> VerifyAndTest;
    }

    /// <summary>The saved state of a kept project: what it was built from and how it ended.</summary>
    sealed class MachineState
    {
        public string Stamp;
        public bool Simulation;
        /// <summary>running (the process ended before the sync completed), synced (the process ended
        /// after the sync: in the compile, the activation or machine dev), passed, failed or crashed.</summary>
        public string Result;
        /// <summary>With failed or crashed: where the run stopped (see FailureKind). Null: passed, or older bai.</summary>
        public string Failure;

        public static MachineState Read(string file)
        {
            try
            {
                if (!File.Exists(file))
                    return null;
                var d = new JavaScriptSerializer().DeserializeObject(File.ReadAllText(file)) as Dictionary<string, object>;
                return d == null ? null : new MachineState
                {
                    Stamp = d.TryGetValue("stamp", out object s) ? s as string : null,
                    Simulation = d.TryGetValue("simulation", out object m) && m is bool b && b,
                    Result = d.TryGetValue("result", out object r) ? r as string : null,
                    Failure = d.TryGetValue("failure", out object f) ? f as string : null,
                };
            }
            catch (ArgumentException) { return null; }
        }

        /// <summary>Through a temporary file: a run that ends during the write leaves the old state.</summary>
        public void Write(string file)
        {
            var d = new Dictionary<string, object> { ["stamp"] = Stamp, ["simulation"] = Simulation, ["result"] = Result };
            if (Failure != null)
                d["failure"] = Failure;
            string temp = file + ".tmp";
            File.WriteAllText(temp, new JavaScriptSerializer().Serialize(d));
            if (File.Exists(file))
                File.Replace(temp, file, null);
            else
                File.Move(temp, file);
        }

        /// <summary>Where a failed run stopped. "compile": the sync completed (the compiler, the
        /// links check or the activation failed): the project is fine. "shell": a kept project, the
        /// shell did not start: the project was not touched. "open": a kept project whose solution
        /// did not open. "sync": the sync did not complete (always so for a new project before its
        /// sync completed).</summary>
        internal static string FailureKind(bool kept, bool shellStarted, bool opened, bool synced) =>
            synced ? "compile" : !kept ? "sync" : !shellStarted ? "shell" : !opened ? "open" : "sync";

        /// <summary>Null: the kept project can be used. Otherwise why it is built fresh. A compile
        /// error is a source error: the project is kept. Fresh only when the solution did not open or
        /// the sync did not complete (or the state is from another build mode).</summary>
        internal static string FreshReason(MachineState s, bool simulation)
        {
            if (s == null || s.Stamp == null)
                return "no state of an earlier build";
            if (s.Simulation != simulation)
                return "the earlier build had the other build mode";
            switch (s.Result)
            {
                case "passed":
                case "synced":
                    return null;
                case "running":
                    return "the earlier run ended before its sync completed";
                case "failed":
                case "crashed":
                    // No kind: a state of an older bai, kept after a failure as before.
                    if (s.Failure == "compile" || s.Failure == "shell" || (s.Failure == null && s.Result == "failed"))
                        return null;
                    return s.Failure == "open" ? "the earlier run could not open the solution"
                        : string.Format("the earlier run {0} before its sync completed", s.Result == "crashed" ? "crashed" : "failed");
                default:
                    return "unknown state '" + s.Result + "'";
            }
        }

        /// <summary>A kept project can be used (see FreshReason).</summary>
        internal static bool Usable(MachineState s, bool simulation) => FreshReason(s, simulation) == null;
    }

    /// <summary>
    /// Builds one machine: assemble the source folder, write the build identity, parse (no
    /// TwinCAT), then init a fresh project or sync the kept one and build it, in ONE TwinCAT
    /// session. With Activate, the same session also activates the project on UmRT (no second
    /// shell, no second full compile). The results are values (PipelineOutcome), not log text.
    /// </summary>
    static class MachineBuilder
    {
        const string SimulationDefine = "SIMULATION";

        public static MachineRow Build(MachineBuildRequest r) => Build(r, retried: false, forceFresh: false, freshReason: null);

        static MachineRow Build(MachineBuildRequest r, bool retried, bool forceFresh, string freshReason)
        {
            MachineLayout l = r.Layout;
            var row = new MachineRow(l.Machine);
            BuildLocation.Assert(l.RepoRoot, l.Dir);
            Console.WriteLine();
            // A native family: every build is the full native project (I/O, NC axes, safety). The
            // simulation copy (-sim) has simulated NC axes and SIMULATION.
            bool native = l.Family.IsNative;
            bool nativeConfig = native;
            ConsoleReport.Heading(l.Machine +
                (r.Simulation ? (native ? " (native, simulation: SIMULATION and simulated NC axes)" : " (simulation)") : native ? " (native)" : ""));
            List<NativeProject.FileEntry> safetyBefore = nativeConfig ? NativeProject.Inventory(NativeProject.SafetySource(l)) : null;

            // 1. Kept or fresh. All checks before TwinCAT starts.
            MachineState state = MachineState.Read(l.StateFile);
            string stateProblem = MachineState.FreshReason(state, r.Simulation);
            bool keep = !r.Fresh && !r.Release && !forceFresh && File.Exists(l.Sln) && Directory.Exists(l.Src) && stateProblem == null;
            row.Mode = keep ? "kept" : freshReason ?? "fresh";
            if (!keep && state != null && stateProblem != null && Directory.Exists(l.Dir))
                Console.WriteLine("{0}: Not keeping the project: {1}.", Now(), stateProblem);
            if (keep)
            {
                MachineSources.Assemble(l, RunCommand);
                if (MachineSources.Stamp(l.Src) != state.Stamp)
                {
                    Console.WriteLine("{0}: A manifest (I/O tree, links, variants, libraries, events, tasks, safety) changed: building fresh.", Now());
                    keep = false;
                    row.Mode = "fresh (manifest changed)";
                }
            }
            // A kept project loses the objects whose source is gone or moved in the sync
            // (SyncPipeline.DeleteStaleObjects); only what it cannot delete builds fresh (drift).
            List<StPouSource> parsed = null;
            if (keep)
            {
                parsed = Parse(l.Src, row);
                if (parsed == null)
                    return row;
            }
            if (!keep)
            {
                if (Directory.Exists(l.Dir))
                {
                    if (state != null && state.Result != "passed" && state.Result != "synced")
                        Console.WriteLine("{0}: Previous failed build kept ({1}{2}): {3}", Now(), state.Result,
                            state.Failure != null ? ", at " + state.Failure : "", BuildLocation.SaveFailedEvidence(l.FamilyWork, l.Dir, l.Machine));
                    BuildLocation.Delete(l.Dir);
                }
                MachineSources.Assemble(l, RunCommand);
                parsed = Parse(l.Src, row);
                if (parsed == null)
                    return row;
            }

            // 2. The build identity, in the build copy only.
            string buildInfo = MachineSources.RepoPath(l.Src, l.Family.BuildInfo);
            BuildInfo.Write(buildInfo, BuildInfo.FromGit(l.RepoRoot, l.Machine, r.BuildInputs, BuildInfo.RunGit, DateTime.UtcNow));

            // 3. One TwinCAT session: init or sync, build, (activate).
            var progress = new StateRecorder(l.StateFile, MachineSources.Stamp(l.Src), r.Simulation);
            progress.Running();
            TwinCatSession current = null;
            // A fresh native build bootstraps the project and applies the native configuration
            // first: the main session then syncs into that project (not 'init').
            var options = Options(r, init: !keep && !nativeConfig);
            int declaredLinks = MachineChecks.DeclaredLinks(options.IoManifestPath) + MachineChecks.DeclaredFileLinks(options.VarLinksManifestPath);
            string phase = "build";
            PipelineOutcome outcome = null;
            bool executionFailed = false;
            string safetyProblem = null, axesProblem = null;
            try
            {
                if (nativeConfig && !keep)
                {
                    phase = "bootstrap";
                    NativeProject.Bootstrap(l, r.Shell, r.Platform ?? l.Family.Platform);
                    phase = "build";
                }
                else if (nativeConfig)
                    NativeProject.CopySafety(l); // kept: only files whose bytes differ (XAE is closed)
                using (var session = new TwinCatSession(options))
                {
                    current = session;
                    var pipeline = new SyncPipeline(session, options, IgnoreRules.Load(options.SourceFolder, options.IgnorePatterns));
                    outcome = pipeline.Outcome;
                    outcome.ExpectedLinks = declaredLinks;
                    pipeline.DeleteStaleObjects = keep;
                    pipeline.BeforeBuild = progress.Synced;
                    if (nativeConfig)
                        pipeline.ValidateBuild = () =>
                        {
                            safetyProblem = NativeProject.SafetyProblem(l, safetyBefore);
                            axesProblem = NativeProject.AxesProblem(l.Tsproj, r.Simulation);
                            foreach (string problem in new[] { safetyProblem, axesProblem }.Where(p => p != null))
                            {
                                Console.WriteLine("{0}: VALIDATION FAILED — {1}", Now(), problem);
                                outcome.Fail(PipelinePhase.Validation, problem);
                            }
                        };
                    // In the build session (the project is still open): a release needs no other shell start.
                    pipeline.CheckBuiltProject = s =>
                    {
                        if (!IsDrift(keep, outcome, ioFromManifest: !native) && !r.Simulation && !CheckNoSimulationDefine(s, options))
                            outcome.Fail(PipelinePhase.Validation, "Release project contains SIMULATION.");
                    };
                    pipeline.AfterBuild = s =>
                    {
                        // A kept project with I/O items the manifest no longer has: build fresh, activate that one.
                        if (IsDrift(keep, outcome, ioFromManifest: !native))
                            return;
                        if (!r.Activate)
                            return;
                        string links = MachineChecks.LinkResult(declaredLinks, outcome);
                        if (!MachineChecks.LinksPassed(declaredLinks, outcome))
                        {
                            Console.WriteLine("{0}: Not activated: links {1}.", Now(), links);
                            return;
                        }
                        if (r.AcquireUmRt != null && !r.AcquireUmRt())
                        {
                            row.Activate = MachineCommands.Busy;
                            return;
                        }
                        phase = "activate";
                        s.EnsureOpen();
                        Console.WriteLine("{0}: Activate on UmRT_Default (SIMULATION, I/O disabled), same session.", Now());
                        row.Activate = Runtime.RuntimeCommands.ActivateOpenProject(s.Vs, s.SysManager, options.PlcProjectName, options.Variant,
                            new[] { SimulationDefine }, Runtime.RuntimeTargets.UmRt, r.ActivateNetId, r.TimeoutS, p => p) ? "PASS" : "FAIL";
                        if (row.Activate == "PASS" && r.Develop)
                            Develop(r, s, row, progress);
                    };
                    pipeline.Run();
                }
            }
            catch (COMException ex) when (IsShellCrash(ex.HResult))
            {
                Console.WriteLine("{0}: ERROR: the TwinCAT shell crashed or stopped answering ({1}): {2}", Now(), phase, ex.Message);
                row.Crashed = true;
                executionFailed = true;
            }
            catch (Exception ex) when (ex is InvalidOperationException || ex is IOException || ex is UnauthorizedAccessException
                                       || ex is FormatException || ex is ArgumentException || ex is System.Xml.XmlException || ex is COMException)
            {
                Console.WriteLine("{0}: ERROR ({1}): {2}", Now(), phase, ex.Data[TreeItemFactory.CreationContextKey] ?? ex.Message);
                if (phase == "activate")
                    row.Activate = "FAIL";
                else
                    executionFailed = true;
            }
            if (outcome != null && outcome.BuildTimedOut)
                row.Crashed = true;
            bool failed = executionFailed || outcome == null || !outcome.Succeeded;

            // The state for the next run: a sync that did not complete (also a machine dev round
            // stopped by an exception) is a failure, whatever the first build did.
            bool stateFailed = failed || !progress.IsSynced;
            bool completeSync = progress.IsSynced && outcome != null && outcome.SyncCompleted && !outcome.ValidationFailed;
            string failure = row.Crashed || stateFailed
                ? MachineState.FailureKind(keep, current != null && current.ShellStarted, current != null && current.Opened, completeSync) : null;
            progress.Write(row.Crashed ? "crashed" : stateFailed ? "failed" : "passed", failure);

            if (!row.Crashed && keep && failure == "open" && !retried)
            {
                Console.WriteLine("{0}: The kept project could not be opened: building it fresh.", Now());
                return Build(r, retried: true, forceFresh: true, freshReason: "fresh (cannot open)");
            }
            if (!row.Crashed && IsDrift(keep, outcome, ioFromManifest: !native))
            {
                Console.WriteLine("{0}: The kept project has objects the source no longer has: building it fresh.", Now());
                return Build(r, retried, forceFresh: true, freshReason: "fresh (drift)");
            }
            if (row.Crashed)
            {
                if (!retried)
                {
                    // The fresh build keeps the failed one in _failed (its state is 'crashed') before it deletes it.
                    Console.WriteLine("{0}: {1}: the shell crashed or hung; building once more, fresh.", Now(), l.Machine);
                    MachineRow again = Build(r, retried: true, forceFresh: true, freshReason: "fresh (retry)");
                    if (again.Build.StartsWith("PASS"))
                        again.Build += " (retry)";
                    return again;
                }
                row.Build = "FAIL (shell crashed)";
                return row;
            }

            row.Build = safetyProblem != null ? "FAIL (safety changed)" : axesProblem != null ? "FAIL (NC axes)" : failed ? "FAIL" : "PASS";
            row.Links = outcome == null ? "-" : MachineChecks.LinkResult(declaredLinks, outcome);
            if (r.Release && row.BuildPassed && !BuildInfo.ShowsCleanTag(File.ReadAllText(buildInfo), ReleaseTag ?? ""))
            {
                Console.WriteLine("{0}: {1}: GVL_BuildInfo does not show tag {2} with bDirty FALSE.", Now(), l.Machine, ReleaseTag);
                row.Build = "FAIL (build info)";
            }
            if (r.Release && row.BuildPassed)
                Console.WriteLine("{0}: {1}: release project {2} (compiled boot files: {3})", Now(), l.Machine, Path.GetDirectoryName(l.Tsproj),
                    Path.Combine(Path.GetDirectoryName(l.Tsproj), "_Boot", r.Platform ?? l.Family.Platform));
            return row;
        }

        /// <summary>The state file during one build, written where a later run must know how far
        /// this one came: 'running' until the sync completed, then 'synced' (a process that ends
        /// now leaves a complete project), and the result at the end.</summary>
        sealed class StateRecorder
        {
            readonly string _file, _stamp;
            readonly bool _simulation;

            public StateRecorder(string file, string stamp, bool simulation)
            {
                _file = file;
                _stamp = stamp;
                _simulation = simulation;
            }

            public bool IsSynced { get; private set; }

            public void Running()
            {
                IsSynced = false;
                Write("running", null);
            }

            public void Synced()
            {
                IsSynced = true;
                Write("synced", null);
            }

            public void Write(string result, string failure) =>
                new MachineState { Stamp = _stamp, Simulation = _simulation, Result = result, Failure = failure }.Write(_file);
        }

        /// <summary>The release tag (set by the command after its release checks).</summary>
        internal static string ReleaseTag { get; set; }

        /// <summary>machine dev in the open session: verify and test the activated PLC, then one
        /// round per change (MachineDev). The manifests must stay as they were at the start.</summary>
        static void Develop(MachineBuildRequest r, TwinCatSession s, MachineRow row, StateRecorder progress)
        {
            MachineLayout l = r.Layout;
            string stamp = MachineSources.Stamp(l.Src);
            string first = Test(r, row, verify: true);
            Console.WriteLine("{0}: DEV RESULT 0: {1}", Now(), first);
            string machines = Path.GetDirectoryName(l.MachineFolder).Substring(l.RepoRoot.Length).TrimStart('\\', '/');
            MachineDev.Watch(l.RepoRoot, l.Family.Sources, l.Family.Tests, new[] { machines, MachineManifest.FileName, "Safety" },
                Path.Combine(l.FamilyWork, l.Machine + ".dev-stop"),
                step => step == DevStep.TestsOnly ? Test(r, row, verify: false) : Rebuild(r, s, row, stamp, progress));
        }

        /// <summary>verify: the startup values hold only right after an activation, not after scenarios ran.</summary>
        static string Test(MachineBuildRequest r, MachineRow row, bool verify)
        {
            r.VerifyAndTest(row, verify);
            return row.Verify != "PASS" ? "FAIL (verify)" : row.Tests;
        }

        /// <summary>One dev round: the changed code into the open project (gone objects deleted),
        /// then build, activate, verify and test.</summary>
        static string Rebuild(MachineBuildRequest r, TwinCatSession s, MachineRow row, string stamp, StateRecorder progress)
        {
            MachineLayout l = r.Layout;
            MachineSources.Assemble(l, RunCommand);
            if (MachineSources.Stamp(l.Src) != stamp)
                return "STOP — a manifest changed: run 'bai machine test'.";
            if (Parse(l.Src, row) == null)
                return "FAIL (parse)";
            BuildInfo.Write(MachineSources.RepoPath(l.Src, l.Family.BuildInfo),
                BuildInfo.FromGit(l.RepoRoot, l.Machine, r.BuildInputs, BuildInfo.RunGit, DateTime.UtcNow));
            RunOptions code = Options(r, init: false, stages: SyncStages.Code);
            var pipeline = new SyncPipeline(s, code, IgnoreRules.Load(code.SourceFolder, code.IgnorePatterns)) { DeleteStaleObjects = true };
            progress.Running(); // a process that ends in this sync leaves a project to build fresh
            pipeline.Run();
            if (!pipeline.Outcome.SyncCompleted || pipeline.Outcome.HasErrors)
                return "FAIL (sync)";
            progress.Synced();
            if (pipeline.Outcome.StaleNames > 0)
                return "STOP — the kept project has objects it cannot delete: run 'bai machine test'.";
            if (!Runtime.RuntimeCommands.ActivateOpenProject(s.Vs, s.SysManager, code.PlcProjectName, code.Variant,
                    new[] { SimulationDefine }, Runtime.RuntimeTargets.UmRt, r.ActivateNetId, r.TimeoutS, p => p))
                return "FAIL (build or activation)";
            return Test(r, row, verify: true);
        }

        static RunOptions Options(MachineBuildRequest r, bool init, SyncStages stages = SyncStages.All)
        {
            MachineLayout l = r.Layout;
            return new RunOptions(
                sourceFolder: l.Src, destinationFolder: l.Dir, projectName: l.Machine, stages: stages,
                init: init, checkEvents: false, parseOnly: false, ignorePatterns: new string[0], exportObjectName: null,
                exportLinks: false, formatCheck: false, confirmDeleteIo: false, reverseExports: ReverseExports.None,
                overwrite: false, plcProjectName: l.Family.Plc, existingTsprojPath: null, configFileLoaded: false,
                shell: r.Shell, clean: false, sourceFolderExplicit: true, variant: l.Family.IsNative ? null : l.Machine, allVariants: false,
                defines: r.Simulation ? new[] { SimulationDefine } : new string[0], targetPlatform: r.Platform ?? l.Family.Platform);
        }

        /// <summary>A build that is not a simulation build must not have SIMULATION. (A simulation
        /// build adds it before the compile; 'verify' then checks GVL_Simulation.bActive.)</summary>
        static bool CheckNoSimulationDefine(TwinCatSession s, RunOptions options)
        {
            string defines = CompilerDefines.Read(s.SysManager.LookupTreeItem(options.ProjectRootPath).ProduceXml());
            if (!HasDefine(defines, SimulationDefine))
                return true;
            Console.WriteLine("{0}: BUILD FAILED — compiler defines '{1}' contain SIMULATION, but this is not a simulation build.", Now(), defines);
            return false;
        }

        /// <summary>A kept project that the sync found different from the source: objects whose
        /// source is gone ([drift]) or I/O items no longer in io-devices.xml (I/O warnings). The
        /// I/O of a native family is not in io-devices.xml: its I/O warnings are no drift.</summary>
        internal static bool IsDrift(bool kept, PipelineOutcome o, bool ioFromManifest = true) =>
            kept && o != null && (o.StaleNames > 0 || (ioFromManifest && o.IoWarnings > 0));

        internal static bool HasDefine(string defines, string name) =>
            (defines ?? "").Split(',').Select(d => d.Trim()).Contains(name, StringComparer.OrdinalIgnoreCase);

        /// <summary>The shell is gone or could not start: retry once, fresh (a compile error is never retried).</summary>
        internal static bool IsShellCrash(int hresult) =>
            BuildRunner.IsShellGone(hresult) || (uint)hresult == 0x80080005; // CO_E_SERVER_EXEC_FAILURE

        /// <summary>'check parse' without TwinCAT: null (row.Parse = FAIL) on a parse error or a duplicate object.</summary>
        static List<StPouSource> Parse(string src, MachineRow row)
        {
            List<StPouSource> parsed = Program.ParseAllStFiles(src, IgnoreRules.Load(src, new string[0]), out List<string> failures, out int filesOk);
            List<string> duplicates = DuplicateObjects.Find(parsed);
            Console.WriteLine("{0}: Parse: {1} file(s) OK ({2} PLC objects), {3} failed, {4} duplicate(s).", Now(), filesOk, parsed.Count, failures.Count, duplicates.Count);
            foreach (string f in failures)
                Console.WriteLine(f);
            foreach (string d in duplicates)
                Console.WriteLine("    ! DUPLICATE {0}", d);
            row.Parse = failures.Count == 0 && duplicates.Count == 0 ? "PASS" : "FAIL";
            return row.Parse == "PASS" ? parsed : null;
        }

        /// <summary>Runs a command in a folder; its output goes through Console (and so into the log).</summary>
        internal static int RunCommand(IReadOnlyList<string> command, string workingFolder)
        {
            var psi = new ProcessStartInfo(command[0], string.Join(" ", command.Skip(1).Select(BuildInfo.Quote)))
            {
                UseShellExecute = false,
                WorkingDirectory = workingFolder,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            };
            Console.WriteLine("{0}: > {1}", Now(), string.Join(" ", command));
            try
            {
                using (Process p = Process.Start(psi))
                {
                    object gate = new object();
                    p.OutputDataReceived += (s, e) => { if (e.Data != null) lock (gate) Console.WriteLine("    {0}", e.Data); };
                    p.ErrorDataReceived += (s, e) => { if (e.Data != null) lock (gate) Console.WriteLine("    {0}", e.Data); };
                    p.BeginOutputReadLine();
                    p.BeginErrorReadLine();
                    p.WaitForExit();
                    return p.ExitCode;
                }
            }
            catch (System.ComponentModel.Win32Exception ex)
            {
                Console.WriteLine("{0}: ERROR: cannot start '{1}': {2}", Now(), command[0], ex.Message);
                return -1;
            }
        }
    }

    /// <summary>Writes to two writers (the console and the machine's run.log).</summary>
    sealed class TeeWriter : TextWriter
    {
        readonly TextWriter _a, _b;
        public TeeWriter(TextWriter a, TextWriter b) { _a = a; _b = b; }
        public override Encoding Encoding => _a.Encoding;
        public override void Write(char value) { _a.Write(value); _b.Write(value); }
        public override void Write(string value) { _a.Write(value); _b.Write(value); }
        public override void WriteLine(string value) { _a.WriteLine(value); _b.WriteLine(value); }
        public override void Flush() { _a.Flush(); _b.Flush(); }

        /// <summary>Console output and errors also go to 'file' until the result is disposed. An
        /// existing file becomes &lt;name&gt;.previous.log.</summary>
        public static IDisposable Capture(string file)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            if (File.Exists(file))
            {
                string previous = Path.ChangeExtension(file, ".previous.log");
                if (File.Exists(previous))
                    File.Delete(previous);
                File.Move(file, previous);
            }
            var log = new StreamWriter(file, append: false, encoding: new UTF8Encoding(false)) { AutoFlush = true };
            TextWriter output = Console.Out, error = Console.Error;
            Console.SetOut(TextWriter.Synchronized(new TeeWriter(output, log)));
            Console.SetError(TextWriter.Synchronized(new TeeWriter(error, log)));
            return new Restore(() =>
            {
                Console.SetOut(output);
                Console.SetError(error);
                log.Dispose();
            });
        }

        sealed class Restore : IDisposable
        {
            readonly Action _action;
            public Restore(Action action) { _action = action; }
            public void Dispose() => _action();
        }
    }
}
