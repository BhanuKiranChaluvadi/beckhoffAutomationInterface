# bai: Beckhoff Automation Interface tool

`bai` (`beckhoffAutomationInterface.exe`) is a command-line tool for TwinCAT 3 PLC projects.
You keep the PLC code as `.st` text files and XML manifests in git. The tool does these tasks:

- It puts the `.st` files and manifests into a TwinCAT project (`init`, `sync`).
- It compiles the project and maps each error to the `.st` file and line (`build`).
- It writes `.st` files and manifests from an existing project (`export`).
- It activates a project on a runtime and reads live PLC values over ADS (`activate`, `verify`).
- It runs test scenarios against a PLC in simulation (`test`).
- It runs acceptance scenarios on a real machine after a deployment (`acceptance`).
- It makes and checks offline release artifacts (`package`, `libraries`, `toolchain`, `esi`).
- It makes a release bundle and installs a compiled package with rollback (`release`, `package install`).

The tool uses the TwinCAT Automation Interface (COM). You do not use the XAE window. The tool
never shows a Yes/No dialog box and never waits for a person.

## Contents

1. [Install and build](#1-install-and-build)
2. [Words](#2-words)
3. [Quick start](#3-quick-start)
4. [Command reference](#4-command-reference)
5. [The source folder](#5-the-source-folder)
6. [Manifest files](#6-manifest-files)
7. [Runtime test files](#7-runtime-test-files)
8. [Limits](#8-limits)
9. [Problems and fixes](#9-problems-and-fixes)
10. [Test the tool](#10-test-the-tool)

## 1. Install and build

### Requirements

| Item | Requirement |
|---|---|
| Operating system | Windows 10 or 11. COM automation works only on Windows. |
| TwinCAT | TwinCAT 3.1 XAE, build 4024 or later (4026 recommended). Variants need 4024 or later. |
| DTE shell | The TwinCAT XAE shell (default). Visual Studio 2022 (17.x) with TwinCAT integration also works (`--shell vs2022`). Visual Studio 2026 is not supported. |
| .NET | .NET SDK 6.0 or later to build. The tool targets .NET Framework 4.8, x64. |
| Runtime commands | `activate`, `verify`, `test`, `acceptance` and `runtime-state` need a TwinCAT runtime: UmRT_Default on this PC, the local runtime, or an AMS Net ID. UmRT needs a license. |

If you install Visual Studio 2022 after TwinCAT, repair the TwinCAT integration (as Administrator):

```powershell
MsiExec.exe /f{23005E9B-9FED-4C05-B4EB-6AC0ECC0BA7F}
```

The repository contains `Interop.TCatSysManager.dll` (namespace `Interop.TCatSysManager`). To make
it again, use `TlbImp.exe` from the Windows SDK:

```powershell
TlbImp.exe "C:\Program Files (x86)\Beckhoff\TwinCAT\3.1\Components\Base\TypeLib\3.4\TCatSysManager.tlb" /out:Interop.TCatSysManager.dll
```

### Build and unit tests

Main pushes also run [Build and distribute BAI](.github/workflows/distribute.yml) on a
GitHub-hosted Windows runner: all unit tests, Release build and an executable startup check.
No TwinCAT installation is needed for these unit tests. A successful current-main build
publishes `build-<full commit>` with `bai.zip` and `bai-release.json` (source commit, version,
archive SHA256 and every installed file's SHA256). Published builds are never overwritten.
Pull requests run the same checks without publishing. A stale main build cannot promote itself.

BeckhoffLib polls published builds every 15 minutes, commits its pin and derived release
approval, then dispatches PLC validation. Its runner downloads the pinned bundle into an
immutable directory in `C:\bai\bin`; no manual file copy or SHA variable update is required.
The BAI publisher uses only its own `GITHUB_TOKEN`; there is no cross-repository secret.

```powershell
dotnet build beckhoffAutomationInterface -c Debug -f net48
dotnet test beckhoffAutomationInterface.Tests
```

The tool is `beckhoffAutomationInterface\bin\Debug\net48\beckhoffAutomationInterface.exe`.
It is a standalone `.exe`. In this README, the short name is `bai`:

```powershell
Set-Alias bai "C:\path\to\beckhoffAutomationInterface\bin\Debug\net48\beckhoffAutomationInterface.exe"
bai --help
bai doctor
```

`doctor` shows the DTE shells, the TwinCAT version, the state of each runtime, the boot projects
and the license expiry dates. It changes nothing.

## 2. Words

| Word | Meaning |
|---|---|
| Source folder | The folder with the `.st` files and the manifests. Example: `ST\sample`. |
| Project | A TwinCAT solution that `init` made: `<folder>\<name>\<name>.sln`, with the `.tsproj` in `<folder>\<name>\<name>\`. |
| Adopted project | A TwinCAT project that the tool did not make. `build`, `export`, `activate` and `check events` open it read-only and never save it. `sync` refuses it. |
| Variant | One machine of a machine family. One project can hold all variants (TwinCAT variant management). |
| Feature group | A named set of variants in `variants.xml`. It becomes a PLC compiler define. |
| Target | The runtime that runs the PLC: `umrt` (UmRT_Default on this PC), `local` (the TwinCAT runtime of this PC), or an AMS Net ID. |

## 3. Quick start

Try the tool on the small sample in `ST\sample` first.

```powershell
bai check parse ST\sample                            # read all .st files (no TwinCAT, seconds)
bai init ST\sample --into C:\bai\work                # make C:\bai\work\sample\sample.sln, sync all, build
# change .st files, then:
bai sync all ST\sample --project C:\bai\work\sample  # send the changes, then build
bai build C:\bai\work\sample                         # build only
```

A second `sync` with no changes reports `0 created, 0 updated, 0 deleted`.

## 4. Command reference

Type `bai --help` for commands grouped by workflow. Each command and subcommand has
help with usage, option descriptions, examples, and exit codes:

```powershell
bai build --help
bai package verify --help
bai help machine test
bai --version
```

Help works without opening TwinCAT or reading project files. `help` and `--help` are
equivalent; `-h` is also accepted. The examples use the `bai` alias from the installation
section; the executable remains `beckhoffAutomationInterface.exe`.

Help wraps to the terminal width (80 columns when redirected). Text reports use plain
headings and aligned fields without terminal escape codes. Paths and hashes are kept
intact for copying. Artifact commands that support `--json` emit only JSON on standard
output when that flag is supplied; use it for scripts. Native configuration commands
continue to emit JSON. Command-line errors go to standard error with the relevant usage
and a command-specific help hint.

### Global options

| Option | Commands | Meaning |
|---|---|---|
| `--shell xae\|vs2022` | each command that opens TwinCAT | The DTE shell. Default: the XAE shell if it is installed, else Visual Studio 2022. Also `shell=` in `.stconfig`. |
| `--config <folder>` | `init`, `sync`, `build`, `check`, `export` | Read `.stconfig` from this folder. |
| `--no-config` | `init`, `sync`, `build`, `check`, `export` | Do not read `.stconfig`. |
| `--help`, `-h` | all | Show the usage. Exit code 0. |
| `--version` | top level | Print the tool version and exit. |

`bai` with no arguments shows the usage and gives exit code 1.

### Exit codes

| Code | Meaning |
|---|---|
| 0 | The command is done and the result is as expected (`BUILD PASSED`, `VERIFY PASSED`, `TEST PASSED`, no problem found). |
| 1 | A problem: compile error, failed check, failed scenario, missing project, wrong command line (most commands), or a refused `package check`/`install`. |
| 2 | Only `test`, `machine`, `native`, `release`, `package`, `libraries`, `toolchain`, `esi`: the command line or an input file is not correct. Nothing was changed. |
| 3 | Only `machine test`: another run holds the UmRT lock. Nothing was changed. |

### `init`: make a new project

```
bai init <source> --into <folder> [--name <name>] [--plc <name>] [--platform <name>] [--ignore <glob>]...
         [--activate umrt|local|<AMS-Net-ID>]
```

- Makes `<folder>\<name>\<name>.sln` with a TwinCAT project and a PLC project. Then it runs
  `sync all` (all stages and a build).
- `--name`: the project name. Default: the name of the source folder.
- `--plc`: the PLC project name, if it must be different from `--name`.
- The PLC project name must contain only letters, digits and `_`. The tool refuses a name like
  `my-plc` before TwinCAT starts.
- `--platform`: `TwinCAT RT (x86)`, `TwinCAT RT (x64)` or `TwinCAT OS (x64)`.
- Only `init` can make a project. All other commands refuse a project that does not exist.
- `--activate <target>`: see `sync`.

### `sync`: send the source to the project

```
bai sync code|libs|io|events|variants|safety|tasks|all <source> --project <project>
         [--clean] [--confirm-delete-io] [--ignore <glob>]... [--variant <name> | --all-variants] [--platform <name>]
         [--activate umrt|local|<AMS-Net-ID>] [--delete-stale]
```

`--project` is the `.sln` that `init` made, its folder, or its `.tsproj`. `sync` accepts only a
project that `init` made.

| Mode | What it sends | Opens TwinCAT |
|---|---|---|
| `code` | `.st` files to POUs, DUTs and GVLs. No build. | Yes |
| `libs` | `libraries.xml` to library references | Yes |
| `io` | `io-devices.xml` to the I/O tree, PLC data types, CoE and PDO settings, and links | Yes |
| `events` | `events.xml` to event classes (direct `.tsproj` edit) | No |
| `variants` | `variants.xml` to project variants and groups | Yes |
| `safety` | `safety.xml` to the TwinSAFE project | Yes |
| `tasks` | `tasks.xml` to real-time tasks and PLC task calls | Yes |
| `all` | All stages, then a build | Yes |

Order of `sync all`: variants, code, libraries, tasks, I/O tree, `.tsproj` edits (I/O templates
and events), safety, I/O links, build. A missing manifest means "nothing to do" for its stage.
When the shell crashes or stops answering (RPC error, also while it closes), `sync` runs once
more with a new shell; `init` does not (its first run may have made the solution).

| Option | Meaning |
|---|---|
| `--clean` | Clean the solution before the build. Also `clean=true` in `.stconfig`. |
| `--confirm-delete-io` | Delete I/O items that `io-devices.xml` does not declare. Without it, the tool only shows a warning. It also lets the tool delete and make again a device of the wrong network layout. |
| `--ignore <glob>` | Skip `.st` files that match. You can use it more than one time. |
| `--variant`, `--all-variants` | The variants to build at the end (see `build`). |
| `--delete-stale` | Before the code sync, delete the PLC objects whose `.st` is gone or moved to another folder (as `machine` does). Without it, `sync` only warns, and a moved object fails with "already exists". For a project made only from the source (benches). |
| `--activate <target>` | After a passed build, activate the project on the target in the same shell session (also for `init`): the same steps as `activate`, without its second shell start, project open and build. A failed activation gives exit 1. |
| `--platform` | The build platform (see `init`). |
| `--confirm-delete` | Accepted, but has no effect. Scripts of the PLC repository still pass it. |

What `sync code` does with old objects:

- `sync code` never deletes a PLC object, METHOD or PROPERTY. If the `.st` source of a synced
  name is gone, it shows a `[drift]` warning with the name. Delete the old object in TwinCAT. The
  list of synced names is in `.st-known-names` in the source folder. (`machine build|test`
  deletes them; see `machine build` and `machine test`.)
- If two `.st` files define the same object, it stops before it changes anything.

### `build`: compile

```
bai build <project> [--plc <name>] [--clean] [--variant <name> | --all-variants] [--platform <name>] [--define <NAME>]...
```

- `<project>`: a `.tsproj`, a `.sln`, or a folder with exactly one `.tsproj`. It can be an
  adopted project.
- `--plc`: the PLC project name in `TIPC`, if it is not the `.tsproj` name. The name of the
  `.plcproj` file is the PLC project name.
- A project with variants: the tool builds each variant one after the other, with a clean. It
  shows one result for each variant and a summary. `--variant <name>` builds one variant.
- `--define NAME`: add a PLC compiler define for this build only (for example `SIMULATION`).
  You can use it more than one time. `sync` and `init` do not accept it, because they save the
  project.
- The tool builds a temporary copy of the project folder. Your project files do not change.
- Each error shows the `.st` file and line. For a project without `.st` source, it shows the
  compiler text.
- Each compiler warning (`[WARN]`) shows the `.st` file and line too. They come from the Build
  output, which has every message also when the XAE window is hidden. `[TwinCAT]` shows
  TwinCAT's own count line (`Build complete -- 0 errors, 0 warnings`). A warning does not fail
  the build.
- A build that does not finish in 15 minutes stops with `TIMEOUT`. The tool closes the shell.
- Exit code 0 = `BUILD PASSED`. Exit code 1 = errors, a failed variant, or a timeout.

### `check`: fast checks without TwinCAT

```
bai check parse|format <source> [--ignore <glob>]...
bai check events <source> --project <project>
```

| Mode | What it does | Exit code 1 when |
|---|---|---|
| `parse` | Reads all `.st` files. Shows parse errors, objects in two files, naming warnings, and the link report (`[check-links]`: each `AT %I*`/`%Q*` variable of a GVL or PROGRAM against the links in `io-devices.xml` and `links.xml`). | a file cannot be parsed, or one object is in two files. Unlinked variables do not change the exit code. |
| `format` | Shows mixed line endings, spaces at line end, a missing newline at file end, and empty lines at file end. It changes no file. | never: the exit code is always 0 (report only) |
| `events` | Compares the event classes of `events.xml` with the `.tsproj`. | an event class is missing |

Naming warnings (never errors): `FB_` (function block), `PRG_` (program), `I_` (interface),
`F_` (function), `E_` (enum), `ST_` (struct), `T_` (alias), `GVL_` (global variable list).
METHODs and PROPERTYs are not checked.

### `export`: write source from a project

```
bai export code|libs|io|events|tasks|safety|variants|native|links|all <source> --project <project> [--plc <name>] [--overwrite]
bai export object <ObjectName> <source> --project <project> [--plc <name>]
```

| Mode | What it writes into `<source>` |
|---|---|
| `code` | All POUs, DUTs and GVLs as `.st` files, in the folders of the PLC project |
| `libs` | `libraries.xml`. A library outside the Beckhoff `Tc<N>_*` names becomes an XML comment for review. |
| `io` | `io-devices.xml`: devices, adapters, boxes, CoE startup lists and PDO configuration. Lines marked `! verify` need a check of `Product` against the real hardware. |
| `events` | `events.xml` and `event-classes\*.xml` (no TwinCAT window) |
| `tasks` | `tasks.xml` |
| `safety` | `safety.xml` and a byte-equal copy of the safety project in `safety\<Name>\` |
| `variants` | `variants.xml` |
| `native` | `native-project.zip`: a verified snapshot of the native project files |
| `links` | `links.xml`: the current variable links |
| `all` | All of the above |
| `object <Name>` | One object (with its METHODs and PROPERTYs) as one `.st` file |

- The tool opens the project read-only and never saves it. TwinCAT can change a version stamp
  in the `.tsproj` when it opens it. This change has no effect; `git checkout` removes it.
- If `<source>` already has `.st` files or manifests, the tool refuses. Add `--overwrite`.
- Characters that are not ASCII can change in a round trip, because TwinCAT keeps POU text in
  a legacy code page.
- After the export, commit the folder to git and use `sync`. To rebuild an exported project
  with links, keep the PLC instance name: `links.xml` contains it.

### `activate`: run a project on a target

```
bai activate <project> --target umrt|local|<AMS-Net-ID> [--variant <name>] [--plc <name>] [--define <NAME>]... [--timeout-seconds <s>]
```

**CAUTION: Activation replaces the boot project of the target.** For a machine, use
`package install` (it checks first and keeps the old image).

- The tool first shows the boot project that is on the target now.
- Then it selects the variant, sets the target, builds, activates, restarts TwinCAT and waits
  until the PLC is in Run (`--timeout-seconds`, default 60). A failed build stops before the
  activation, so the running program stays.
- The tool works on a temporary copy. Your project files do not change.
- On `umrt`, the tool disables the EtherCAT devices, because UmRT has no EtherCAT adapter.
- `--define SIMULATION` starts the PLC in simulation for a test run.
- A kept project whose target already is the runtime sends only the PLC on activation, also when
  another project was activated there since. The tool sets the target to the local system and back
  first, so the full system configuration goes to the runtime, and on a local runtime it checks
  that the boot folder has it before the restart.
- If the PLC stays in Config, the tool tells you the cause it finds: a system configuration this
  activation did not write, or the license of the target.

### `verify`: check live values once

```
bai verify --target umrt|local|<AMS-Net-ID> --expect <expect.json> [--variant <name>] [--timeout-seconds <s>]
```

The tool waits until the PLC is in Run (`--timeout-seconds`, default 60). Then it reads the values of
`expect.json` (section 7) over ADS. Each check shows `OK` or `FAIL`, the actual value and the
expected value. Exit code 0 = `VERIFY PASSED`. It needs no TwinCAT window.

### `test`: run scenarios

```
bai test --target umrt|local|<AMS-Net-ID> --scenarios <file-or-folder>... [--variant <name>]
         [--variants-file <variants.xml> | --groups <G1,G2>] [--tags <a,b>] [--exclude-tags <a,b>] [--junit <file>] [--timeout-seconds <s>]
         [--family <name>] [--manifest <file>]
```

**CAUTION: A scenario sends real commands to the PLC. Use `test` only on a PLC in simulation.**

| Option | Meaning |
|---|---|
| `--scenarios` | One scenario file, or a folder. The tool reads all `*.json` files in the folder and its subfolders. You can give the option more than one time. Two folders must not have a file with the same relative path. |
| `--variants-file`, `--variant` | Read the feature groups of the variant from `variants.xml`. If the file has one variant, `--variant` is not necessary. |
| `--groups` | The feature groups, for example `PCV_MODBUS,SPECTROMETER_PLC`. Use it instead of `--variants-file`. |
| `--tags` | Run only the scenarios that have one of these tags. |
| `--exclude-tags` | Leave out the scenarios that have any of these tags, also when `--tags` selects them. A run with excluded tags is not a complete suite (`completeScenarioSuite` false in validation.json). |
| `--junit` | Write the results as JUnit XML (one test case for each scenario). |
| `--timeout-seconds` | The time for the PLC to go to Run, and for the machine to become idle before each scenario. Default: 60. |
| `--family`, `--manifest` | The family whose enums give the numbers of the names in the scenarios (see "Scenario files"), and its `bai.machines.json`. Default: the family whose name is a folder of the `--scenarios` path (`Tests\Acceptance\NFPro`), and the first `bai.machines.json` above that path. Files with numbers only need no family. |

What the tool does:

1. It reads all scenario files first. If a file is not correct, it shows `file: step n:` and the
   problem. It sends nothing (exit code 2).
2. It skips a scenario if the machine does not have all its `requires` groups. Without
   `--variants-file` or `--groups`, it skips each scenario that has `requires`.
3. Before each scenario, it requires `GVL_Simulation.bActive = TRUE` and a readable
   `GVL_Simulation.bReset`. It waits until no sequence runs (`eActiveSequence` = 0 or 99). It
   sends ErrorAcknowledge (9999), sets `bReset`, waits until `bReset` is FALSE, and waits for
   `eActiveSequence` = 0.
4. It runs the steps and stops the scenario at the first failure. It keeps the value before each
   `write` step and writes it back after the scenario. It stops a failed scenario, or a sequence
   that still runs, with CancelProcess (1). It records the diagnostics before this cleanup.
5. It runs the optional `cleanup` steps last, also after a failure, with their own timeout.
   A cleanup failure fails the scenario. After a failed cleanup or restore, the tool sends no
   more commands: the remaining scenarios fail.
6. It shows one line for each scenario (`PASS`, `FAIL` or `SKIP`) and a summary. For a failure,
   it shows the step, the symbol, the expected and actual value, and `eActiveSequence`, `sStatus`
   and `stLastError` of `PRG_Sequence.fbOrchestrator`.

Exit code: 0 = at least one scenario passed and none failed (`TEST PASSED`). 1 = a scenario
failed, no scenario ran, or the PLC is not in Run. 2 = wrong command line or scenario file.
The tool cannot recover from a lost PLC connection. Check the runtime before you start again.

### `acceptance`: run scenarios on a real machine

```
bai acceptance --target local|<AMS-Net-ID>|umrt --scenarios <file-or-folder>... [--variant <name>]
               [--variants-file <variants.xml> | --groups <G1,G2>] [--tags <a,b>] [--exclude-tags <a,b>] [--junit <file>] [--timeout-seconds <s>]
               [--family <name>] [--manifest <file>]
```

The same options, scenario files and exit codes as `test`, with the opposite safety rules, for the
acceptance check of a machine after a deployment:

1. Every `write` step (also in `cleanup`) is refused when the files are read, and so is a scenario
   without `purpose` or `estimateS`. It sends nothing (exit code 2). A scenario changes the machine
   only with client commands, so the PLC interlocks stay the only authority.
2. It shows the run plan (each scenario in run order: name, estimated time, `purpose` as "Why",
   `prepare` as "Prepare", then one line per `send`, `waitUntil` and `check` step with its file
   step number and the names as written, e.g. `Step 4: send SetValve (50) valveId
   E_ValveIdentifier.VALV_EX_PUMP, enabled true`; skipped ones with the reason) and asks "Start the acceptance run?".
   Anything but `y` stops it (exit code 1, nothing sent). Before each scenario it shows
   `RUN <name>: <purpose>`.
3. An `instruct` step (`{ "do": "instruct", "text": "Place a 100 mm test wafer on the chuck" }`)
   shows the text and waits for Enter. A `confirm` step (`"text": "Is the beacon green?"`) waits
   for `y` or `n`; `n` fails the step. Both answers are in the report. Without a user (input
   closed) the step fails. In `test` (simulation) both are answered automatically and the report
   says "auto (simulation)".
4. Before each scenario it requires `GVL_Simulation.bActive = FALSE` (a simulation build is
   refused) and `eActiveSequence` = 0. It does not wait: a running sequence may be someone's
   process, and Error (99) needs a person first. It never sends ErrorAcknowledge (9999) and never
   writes `bReset`.
5. At the first failed scenario it runs that scenario's cleanup and CancelProcess (1), then stops.
   The remaining scenarios show `SKIP` with "not run: an earlier scenario failed".
6. Under each scenario it shows each value that a `check` or `waitUntil` step read, passed or
   failed: `step 4: MFCT_[3].Measure = 99.6 (expected > 95 and < 105)`. The JUnit file (also of
   `test`) has these lines in the `system-out` of each test case: the evidence of the run.

### `runtime-state`: read or change the runtime state

```
bai runtime-state --target umrt|local|<AMS-Net-ID> [--check config|run | --set config|run]
```

- No option: show the state (Config or Run). Exit code 0.
- `--check config|run`: exit code 0 if the runtime is in that state, else 1. Changes nothing.
- `--set config|run`: switch the runtime and wait until it is in that state (45 s maximum).
- It uses the system service over ADS. It needs no TwinCAT window and no compiler.

### `doctor`: show the PC state

```
bai doctor
```

It shows the DTE shells, the TwinCAT version, the state of the local runtime and UmRT, the boot
projects and the license expiry dates. It changes nothing. Exit code 0.

### `license check` and `license trial`: the licenses of a runtime

```
bai license check [--target local|umrt] [--package <zip> | --licenses <name[,name]>]
bai license trial [--target local|umrt] [--package <zip> | --licenses <name[,name]>] [--work <folder>] [--wait-minutes <minutes>]
```

`check` lists each license file of the runtime on this PC (local: `3.1\License`, older builds
`3.1\Target\License`; UmRT: its `Target\License`) with its system id, expiry and licenses. With
`--package` (the licenses that a compiled package needs: TC3 ADS, TC3 IO / PLC / NC PTP + Axis for the drivers in its `CurrentConfig.xml`, and each license id in its PLC `.tmc`, for example TF4110) or `--licenses` it checks each one: OK, expired or missing. A license on a dongle is not in a file:
see XAE > SYSTEM > License > Online Licenses. Exit code 0 = all valid, 1 = one is missing or expired.

`trial` makes a license-only project in a new folder below `--work` (default `C:\bai\work\license`)
that selects only the licenses that are missing or end within 2 days. Without `--package` or
`--licenses` it takes every license bai knows (the 8 names below: what the machines and the CI
need) and any other license of the trial files on the target, so `bai license trial --target umrt`
is the one command for a new PC and for each week. It opens XAE on it with
the target set, and waits (default 15 min) while you click "7 Days Trial License..." and type the
security code (Beckhoff makes that step manual). Then it checks the new file and closes XAE
without saving. It never activates: activation would replace the boot project of the target.
Names: `TC3 ADS`, `TC3 IO`, `TC3 PLC`, `TC3 NC PTP`, `TC3 NC PTP Axis`, `TC3 Controller Toolbox`,
`TC3 Temperature-Controller`, `TC3 Modbus-RTU`, or a license id `{...}`.

### `machine build` and `machine test`: the machines of a PLC repository

```
bai machine build [<Machine>...] [--fresh] [--release] [--simulation] [--parallel] [--platform <name>] [--manifest <file>] [--work <folder>]
bai machine test  [<Machine>...] [--fresh] [--tags <a,b>] [--exclude-tags <a,b>] [--junit <file>] [--timeout-seconds <s>] [--manifest <file>] [--work <folder>]
bai machine dev   <Machine> [--fresh] [--tags <a,b>] [--exclude-tags <a,b>] [--timeout-seconds <s>] [--manifest <file>] [--work <folder>]
```

Run these commands in a PLC repository that has a `bai.machines.json` file. The tool finds the
file in the current folder or in a parent folder (or use `--manifest`). No machine name = all
machines of the file.

```json
{ "work": "C:/bai/work", "lock": "C:/bai/lock/umrt.lock",
  "preCheck": ["python", "Tools/check_interlock_sources.py"],
  "buildInputs": ["Lib", "App", "Machines", "Safety", "Tools"],
  "families": { "NFLite": {
      "plc": "NFLite", "platform": "TwinCAT RT (x64)", "sources": ["Lib", "App/NFLite"],
      "shared": "Machines/NFLite", "buildInfo": "App/NFLite/Version/GVL_BuildInfo.st",
      "tests": "Tests/Integration/NFLite", "machines": ["Shark", "UVM", "SAS", "Google"],
      "simulationGas": { "provenance": "Machines/simulation-models.provenance.json", "program": "PRG_GAS_SIMULATION",
                         "cycleTimeUs": 100000, "generator": ["python", "Tools/generate_app_gas_model.py", "{model}",
                         "App/NFLite", "{src}/App/NFLite/Simulation/GVL_SimulationGasModel.st"] } } } }
```

`tests` is one folder or a list of folders. Use a list when families have the same scenarios, for example
`["Tests/Integration/Shared", "Tests/Integration/NFLite"]`. The tool runs the scenarios of all the
folders. It refuses a folder that is inside another folder of the list. It also refuses two files
with the same relative path, because such a scenario would run two times.

`machine build` does these steps for each machine:

1. It puts the source folder together in `<work>\<family>\<Machine>\src`: the `sources`, the
   shared manifests of `shared` (`libraries.xml`, `events.xml`, `event-classes\`,
   `plc-data-types\`), and the files of `shared\<Machine>\`: `variants.xml`, `io-devices.xml`
   (with its `Base` file and the `Set`/`Replace`/`Add` changes resolved, and `${PLC_INSTANCE}`
   replaced), `tasks.xml`, `safety.xml` with its TwinSAFE files (byte for byte), and the
   simulation gas model (`simulation-gas.json`, checked against the provenance file).
2. It writes the build identity (git tag, commit, dirty flag, machine, UTC time) into the copy
   of `buildInfo`. The file in git does not change.
3. It reads all `.st` files (as `check parse`). A parse error stops the machine before TwinCAT starts.
4. In ONE TwinCAT session, it makes a new project (`init`) or syncs the kept project, and builds
   the variant of the machine. Each declared link must resolve.

The project is kept between runs. Before the sync of a kept project, the tool deletes the objects,
METHODs and PROPERTYs whose `.st` source is gone (`- deleted  FB_X (gone)`), and the objects
whose `.st` file moved to another folder (`- deleted  FB_X (moved from A)`; the sync makes them
again in the new folder). A PROGRAM is updated where it is. An empty PLC folder stays. The tool
builds a fresh project when you give `--fresh`, when a manifest changed, when it cannot delete an
old object (two objects with the name, or TwinCAT refuses), when the kept project has I/O items
that the manifest does not have, when the last run could not open the solution, or when the last
run ended (or failed) before its sync completed. A compile error is a source error: the project
is kept and the next run syncs it. A run that ends after its sync (in the compile, the activation
or `machine dev`) also keeps it. `bai-machine.json` in the project folder records this (`result`:
`running`, `synced`, `passed`, `failed`, `crashed`; `failure`: `open`, `sync`, `compile`,
`shell`). When the shell crashes or stops (RPC error or time-out), or the kept solution does not
open, the tool keeps the failed folder in `<work>\<family>\_failed\` and builds once more, fresh.
A compile error is not tried again.

The code sync of a kept project reads an object over COM only when it may have changed.
`bai-sync-manifest.json` next to the `.tsproj` records, per object (with its METHODs and
PROPERTYs), the SHA-256 of the texts bai sends and of its object file (`.TcPOU`, `.TcDUT`,
`.TcGVL`, `.TcIO`, as the `.plcproj` names it) after the save; an object is recorded only when
its file holds every text. The next sync skips an object when both hashes are the same
(`Sync complete (..., of which N not read: unchanged in the sync manifest)`). A changed source,
a file saved again (an edit in XAE), or a missing manifest or one of another object format
(see Shared object files): the object is compared as before. Deleting gone objects does not change.

| Option | Meaning |
|---|---|
| `--simulation` | Build with the compiler define `SIMULATION`, in `<work>\<family>\<Machine>-sim`. |
| `--release` | A build for a real machine: the tree must be clean, `HEAD` must have a tag, the manifests must not have `SIMULATION` or a test adapter address. Always fresh. A refused release gives exit code 2. |
| `--parallel` | Build two machines at the same time (one process and one shell for each machine, about 1 GB RAM each). |

`machine test` runs `preCheck` once, then for each machine: `machine build --simulation`, activation on UmRT_Default in the same
TwinCAT session (no second shell), `verify` with the machine's `expect.json` and the compiled
build identity, and `test` with the scenarios of `tests` and the feature groups of the machine.
The JUnit result is `<work>\<family>\<Machine>-sim\test-results.xml`. With `--junit <file>` and
more than one machine, the tool adds the machine name to the file name. When all steps pass,
the tool writes `validation.json` (and its `.sha256`) in the same folder: the scenarios with
their hashes, the compiled identity, and the hashes of the TMC and of bai. If a scenario file
changes during the run, the test fails.

One run on UmRT_Default at a time: `machine test` takes the lock file just before the first
activation and keeps it until its tests end. The build does not need it, so a second run can
build while the first one tests; it then waits for the lock (a message once), at most 60 min,
and else ends with exit code 3 (Busy, nothing activated).

**CAUTION: `machine test` replaces the boot project of UmRT_Default.**

#### A native family (`"kind": "native"`)

A native family has one machine. Its I/O tree, NC axes, data types and mappings are not
manifests. They are one native configuration from a reviewed project. Its machine folder is the
`shared` folder (no `variants.xml`; `expect.json` is optional).

```json
"NFPro": { "kind": "native", "plc": "NFPro", "platform": "TwinCAT OS (x64)", "sources": ["Lib", "App/NFPro"],
  "shared": "Machines/NFPro", "buildInfo": "App/NFPro/Version/GVL_BuildInfo.st", "tests": "Tests/Integration/NFPro",
  "machines": ["NFPro"],
  "native": { "configuration": "Machines/NFPro/native/configuration.xml", "safety": "Safety/NFPro/Nanofabricator_Safety",
              "runtimeLicenses": ["TC3 NC PTP", "TC3 NC PTP Axis"] } }
```

There is one build: the full native project. A fresh build makes an empty project with one
PLC, copies the `safety` folder byte for byte next to the `.tsproj`, and applies the
configuration to the closed `.tsproj`. Then the normal session syncs the source and applies the
mappings (`links.xml`) after the PLC compile. All links must read back. After XAE closes, the
safety files must be byte-equal to the source.

- `machine build NFPro`: the project for the machine (release platform). No NC axis may have
  `SimulationMode`; the build fails if one has it.
- `machine build NFPro --simulation` and `machine test NFPro`: the same project in the `-sim`
  folder, with `SIMULATION` and `SimulationMode="1"` on each NC axis (simulated drive and
  encoder). `machine test` activates it on UmRT_Default with the I/O disabled. **Never put the
  `-sim` project on a machine.**
- Before `machine test` builds, it checks that UmRT_Default has each license of
  `runtimeLicenses` and that it has not expired. The folder is
  `C:\ProgramData\Beckhoff\TwinCAT\3.1\Runtimes\UmRT_Default\3.1\Target\License`. A 7-day trial
  file only in the general TwinCAT license folder is not enough.
- A kept project is used again only when the configuration, the safety files and the other
  manifests did not change.

`native` works on the configuration file without TwinCAT (same rules and same bytes as the
Python tool `native_configuration.py` that it replaces):

```
bai native capture --project <reviewed tsproj> --output <new folder>     # configuration.xml + provenance.json
bai native apply   --configuration <configuration.xml> --project <closed tsproj>
bai native links   --configuration <configuration.xml> --plc <PLC name> --output <links.xml>
```

`apply` keeps the original as `<tsproj>.before-native`. It changes only the PLC instance prefix.

The log of each machine is `<work>\<family>\<Machine>[-sim].log`. The log of the run before is
`<Machine>[-sim].previous.log`.

Exit codes: 0 = all machines passed all steps, 1 = a step failed, 2 = wrong command line,
manifest or machine name, or a refused release (nothing was built), 3 = another run holds the
UmRT lock.

### Release artifacts: `package`, `libraries`, `toolchain`, `esi`

These commands work offline. They need no XAE and no runtime. Add `--json` for a result in
JSON. A new archive or baseline file never overwrites an existing file.

```
bai package create --payload <folder> --metadata <json> --output <new-zip> [--json]
bai package verify --package <zip> [--sha256 <hash>] [--json]
bai libraries lock --project <tsproj> --machine <label> --platform <platform> [--variant <name>] [--library-list <libraries.xml>] --output <new-json>
bai libraries verify --project <tsproj> --machine <label> --platform <platform> [--variant <name>] [--library-list <libraries.xml>] --library-lock <json> --library-lock-sha256 <hash> [--json]
bai toolchain capture --components <folder> --xae-shell <folder> --twincat-version <version> --output <new-zip> [--json]
bai toolchain verify --toolchain <zip> --sha256 <hash> --twincat-version <version> [--check-installed] [--json]
bai toolchain check|install [--manifest <bai.machines.json>]
bai esi install|verify --system-esi <folder> --required-esi <folder> --user-esi <folder> [--output <new-json>] [--json]
```

| Command | What it does |
|---|---|
| `package create` | Makes a PLC package ZIP from a payload folder (`boot\`, `project.zip`, `evidence.json`, and `identity.expect.json` for schema 2 and 3). BAI also writes `README.md` into the package: the role of each part, from the metadata (machine, tag, commit, kind); the payload must not contain one. The metadata JSON has the package fields but no `files` field. `status` must be `Packaged` and `deploymentApproved` must be false. The tool writes the inventory and `release.json`, then verifies the package. |
| `package verify` | Checks a schema 1, 2 or 3 package (3: compact `evidence.json`): the inventory, sizes, SHA256 hashes, boot files and identity data. It refuses unlisted files, duplicate names, links and unsafe paths. Without `--sha256`, it checks only the internal integrity. A pass is not a deployment approval. |
| `libraries lock` | Reads the compiled TMC (platform and variant) and records all `_Libraries` files, also the dependencies, in a new lock file. The project must have one PLC. Omit `--variant` for a project with no variants. `--library-list` also checks the names and versions of `libraries.xml`. |
| `libraries verify` | Compares the project with an approved lock file. Never make an approved lock file again only to pass a check. |
| `toolchain capture` | Archives the TwinCAT `Components` folder and the XAE shell folder. Give the real folders; the tool does not guess. The archive does not install Windows parts, register COM or supply licenses. |
| `toolchain verify` | Checks an archive. `--check-installed` also compares it with the folders on this PC. |
| `toolchain check` | Compares the installed TwinCAT packages (`tcpkg list -i`) with `"release"` `"packages"` of `bai.machines.json` (name, exact version, why; `alias` = an older name of the package, `lib` = the library package that also counts). Also checks the 64-bit XAE shell setting and the feed sign-in. It changes nothing. Exit code 0 = all there, 1 = a package missing or the 64-bit shell off. |
| `toolchain install` | As administrator: switches on the 64-bit XAE shell, shows a TcPkg dry run of the missing packages and installs them after you type `y`. It never changes an installed version: the packages decide the library versions of each build, so change one on purpose and then make a new library lock. |
| `esi install` | Copies ESI catalog files into the system and user folders. It checks all conflicts first and never replaces a different file. Open a new XAE session after the install. |
| `esi verify` | Checks the catalog folders. It writes no file. |

Exit code: 0 = pass, 1 = a check or file operation failed, 2 = wrong arguments.

### `machine dev`: a fast loop on one machine

`machine dev Google --tags ozone` does what `machine test` does (kept project), then keeps
TwinCAT XAE open and the UmRT lock held, and watches the repository. Each time you save, it runs
one round:

| You changed | The round |
|---|---|
| A `.st` file of the family's sources | Sync of the changed code (old objects deleted), build, activation, startup check, the scenarios. About 45 s on Google with one scenario. |
| Only scenario files (`.json` in the test folder) | The scenarios again on the running PLC (no startup check: the values changed). |
| A manifest (`Machines/<family>`, `bai.machines.json`, `Safety`) | The loop stops: run `machine test`. |
| Anything else | Nothing. |

Each round prints `DEV RUN <n>` and `DEV RESULT <n>: <result> (<time>)`. Stop it with Ctrl+C or by
creating `<work>\<family>\<Machine>.dev-stop`; then XAE closes as after `machine test`. The
summary row is that of the last round.

### `release` and `package check|install|rollback`: make a release and update a machine

```
bai release build [--tag <tag> | --include-uncommitted] [--machines <family|M[,M]>]   # usually all you need
    [--output <new-folder>] [--bai-sha256 <hash>] [--twincat-version <major>]
    [--library-lock <json> --library-lock-sha256 <hash>] [--toolchain <zip> --toolchain-sha256 <hash>]
    [--platform <name>] [--manifest <file>] [--system-esi <folder>] [--user-esi <folder>]
bai release lock --machines <family|M[,M]> --output <new-json> [--twincat-version <major>] [--work <folder>] [--platform <name>]
bai package check   --package <zip>        # every check of an install; changes nothing
bai package install --package <zip>        # the same checks, then the install
bai package rollback                       # undo the last install
    Options of check and install: [--sha256 <hash>] [--installed <zip> [--installed-sha256 <hash>]
    [--saved-project <folder>] | --first-install] [--target local|umrt] [--rehearsal]; install also
    [--record <new-folder>]; rollback [--record <install-folder>] [--target local|umrt].
bai package check|install --package <zip> --ssh <user@host>  # a Windows IPC from this PC (OpenSSH)
bai package rollback --ssh <user@host>
bai package install --package <zip> --installed <zip> --installed-sha256 <hash> --saved-project <folder>
    --record <new-folder> --target <AMS-Net-ID> --ssh <user@host>      # TwinCAT/BSD
bai package drift --baseline <project.zip> --sha256 <hash> --saved-project <folder> --output <new-json>
```

Run `release` in the PLC repository. It reads `bai.machines.json`.

| Command | What it does |
|---|---|
| `release build` | Makes one release bundle for each family in a new folder. The default folder is `<work>\release\<family or machines>-<version>[-dirty]-<time>`. `--machines` takes a family name (all its machines) or machine names; without it, all machines. Defaults: `"release"` in `bai.machines.json` gives the TwinCAT major (`"twincat"`) and the approved bai (`"bai": { "version", "sha256" }`), so each tag records them; the library lock is `<family folder>\libraries.lock.json` of the source (git keeps it, so its hash is taken from the file). The options override them; `--library-lock` from outside needs `--library-lock-sha256`. With `--tag`: when the tag is not `HEAD` or the repository has changes, the tool makes a clean checkout of the tag in `<work>\checkout` (the tag commit must be on the server) and removes it at the end; your working tree is not touched. Without `--tag`, the version is `git describe`, and `HEAD` must be on the server (push it first). Without `--include-uncommitted`, the repository must be clean. `--include-uncommitted` also builds the uncommitted and untracked files of the build inputs and keeps `working-tree.patch`. This gives a `DevelopmentValidation` package: use it only for a rehearsal on UmRT. The tool checks its own SHA256, the library lock and the release manifests. `--twincat-version` is the TwinCAT major, for example `3.1.4026` (a build such as `3.1.4026.24` also works; only `3.1.4026` is compared): the project and the library lock must have that major, any build. `release.json` records the build of each project. The library lock still compares each compiled library byte by byte, so other library versions need a new, examined lock. `--toolchain` is optional: with it, the tool also checks that archive against the installed TwinCAT files (before and after the build) and records its hash. It copies the source and tool into the bundle and records the hash of every installed ESI file (`system/` and `user/` paths) in `release.json`; it keeps no ESI archive. The tool copy builds each machine with the `machine build --release` steps (always fresh, no SIMULATION). Then the tool checks the compiled project and writes `packages\<M>.zip` and `<M>.zip.sha256`. Its service `project.zip` retains the compiler information that the boot project names (the build fails when it names none or more than one), TMC files and libraries, while excluding `_Boot` (already in `boot/`), the `.vs` IDE cache, `*.bak`, `bai-sync-manifest.json` and stale compiler information. The package `evidence.json` is `release.json` with its long file lists replaced by their SHA-256 (schema 3). After a passed build the bundle keeps `release.json`, the packages, the build logs and (development package) the working-tree record; the source, tool, lock, toolchain and generated projects are removed. It never activates. When a step fails, `release.json` has status `Failed` and the reason, and the bundle keeps everything. |
| `release lock` | Makes a candidate library lock from built machines. The default folder is the `work` of `bai.machines.json` (a `machine build --release`; a release bundle keeps no generated projects). Examine the lock one time and keep its SHA256. Do not make it again for each release; make it again only when the compiled libraries change (for example after a TwinCAT update). |
| `package check` | Runs every check of `install` and changes nothing: the package, the boot platform of the target, the licenses that the package needs (see `license check --package`) and the preflight of the installed program. Preflight: the live identity must agree with the installed package and the online-change counter must be 0; with `--saved-project`, that project must agree with the package's `project.zip`. On a first install (bai installed nothing on the target, or `--first-install`) it only checks that the PLC is in Run and the online-change counter is 0. |
| `package install` | Installs a compiled package without XAE. It verifies both packages and does the preflight. Then it sets Config, copies the boot files, sets Run and verifies the live identity. It runs the checks of `package check` first. It keeps the old image, `*.bootdata` and the event journal. When a step after Config fails, it puts the old image back and verifies the old identity. A machine accepts only a `ReleaseCandidate`. `--rehearsal` (UmRT only) also accepts a development package. With `--ssh`, the target is TwinCAT/BSD: the tool copies the package and a helper over SSH. The BSD host needs `python3`, a known host key and `doas` for the helper. A missing or expired license stops the install before any change. Without `--sha256` it reads `<zip>.sha256`; without `--record` it uses `C:\bai\updates\<machine>-<time>`. The old image is also written to `boot-before.zip` (+ `.sha256`) in the record folder, read back and checked before the first boot file changes: copy it off the IPC. On Windows bai finds the current package itself: each install keeps a copy of the package and `current.json` in `Boot.installed` beside the boot folder, and the next install uses it. Without that record it is a first install (the same as `--first-install`): the PLC must run with no online change, and the rollback check is that the old PLC runs again. `--installed` (hash from `--installed-sha256` or `<zip>.sha256`) and `--first-install` still choose it by hand; `--saved-project` is optional and adds the drift check. |
| `package rollback` | Undoes the last install on the target (or the one in `--record`), for example after a failed acceptance check (Windows: run it on the IPC). It sets Config, restores the old files from `Boot.before.<id>`, sets Run and verifies the old identity (after a first install: the PLC runs). The replaced files go to `Boot.rolled-back.<id>`, and `Boot.installed` names the previous package again, so a second `rollback` undoes the install before. It writes `rollback\rollback.json` in the record folder and runs only once for each install. |
| `--ssh` to a Windows IPC | Runs `package check`, `install` or `rollback` on the IPC from this PC over OpenSSH (a Windows feature). bai checks that the host is Windows and that the user is an administrator, copies itself and the package to `C:\bai\remote\<id>`, runs the command there (target local) with its output shown here, copies the install record (with `boot-before.zip`) back to `C:\bai\updates\<host>-<machine>-<time>\record`, and removes `C:\bai\remote\<id>`. One-time setup: an administrator account on the IPC with this PC's public key in `C:\ProgramData\ssh\administrators_authorized_keys`, and the IPC host key accepted here (`ssh user@host` once). Without a working login it stops before any change. |
| `package drift` | Compares a saved XAE project (`--saved-project`) with a `project.zip`. It ignores the XML format. Code, values, element order and comments must agree. Exit code 0 = same, 1 = drift, 2 = error. |

Only one update can run at a time. The lock is `C:\bai\lock\umrt.lock` (UmRT),
`%ProgramData%\Beckhoff\TwinCAT\3.1\boot-update.lock` (local) or `plc-release.lock` on the BSD
host. The record folder of `install` has `install.json`, `preflight\`, `transaction.json`,
`boot-before.zip` (Windows) and one log for each step. These commands do not prove that the hardware is ready: physical
acceptance is a separate step.

Exit code: 0 = pass, 1 = refused or failed (the record gives the reason), 2 = wrong arguments.

### What the tool never does

- It never makes a project, except with `init`.
- It never saves an adopted project.
- It never deletes PLC objects, tasks or task calls. It deletes I/O items only with
  `--confirm-delete-io`.
- It never writes over source files on `export`, except with `--overwrite`.
- It never activates, and never changes the runtime state, except with `activate`, `package install`,
  `package rollback`, `runtime-state --set` or `machine test` (only on UmRT_Default).
- It never reads `--confirm-delete-io`, `--overwrite` or `--plc` from `.stconfig`.

### Shared object files

After each code sync of an owned project, bai keeps the object files that XAE saved
(.TcPOU/.TcDUT/.TcGVL) for other projects on this PC. A project that lacks an object then
imports the kept file with the Automation Interface (`CreateChild(null, 58, null, paths)`, one
call per PLC folder) instead of building the object and its texts over COM. bai never writes
these files itself.

- Key: the source texts of the object with its methods and properties (not its folder), the
  TwinCAT version that saved the project (`TcVersion` of the .tsproj) and the object format of
  bai (`PlcObjectFormat.Version`), not the bai build. So one Lib object serves the NFLite
  machines, NFPro and the test projects, and a new bai keeps the store and the sync manifests.
  Raise `PlcObjectFormat.Version` when a change can make XAE save other object files from the
  same source; `PlcObjectFormatTests` fails on each change of the object writers
  (`PouSyncEngine`, `PlcObjectImport`) until the hash in the test is set again.
- A file is kept, and imported, only while it holds every source text.
- After an import bai saves the project and checks each imported object: in its folder, with
  all its texts. If XAE did not keep one, the sync fails, names the objects and removes their
  files from the store; the next build makes them over COM.
- Store: `%LOCALAPPDATA%\BeckhoffAutomationInterface\object-files`, or `BAI_OBJECT_FILES`.
  Deleting it only loses the reuse.
- Not for adopted projects (`--project`).

## 5. The source folder

### Layout

The tool reads all `.st` files under the source folder. The folder of a file becomes a PLC
folder: `<source>\App\Shark\PRG_MAIN.st` becomes `<PLC> Project > App > Shark > PRG_MAIN`.
One file can hold one object, or one object with its METHODs and PROPERTYs. The manifests
(section 6) are at the top level of the source folder.

### `.stignore`: skip files

One pattern on each line. `#` starts a comment.

```
# A file name, at any depth
FB_Scratch.st
*_deprecated.st
# A full folder: the trailing /** is necessary
Lib/Legacy/**
# The files of one folder, but not its subfolders
Lib/WorkInProgress/*.st
# A folder name at any depth
**/Generated/**
```

- A pattern with no `/` matches the file name at any depth.
- A pattern with `/` matches the full path, from the source folder.
- `*` does not cross `/`. `**` crosses `/`. `?` is one character. Case is not important.
- There is no `!pattern`. `--ignore <glob>` adds patterns for one run.

### `.stconfig`: default options

Put `.stconfig` in the source folder, or give its folder with `--config`.

```
project=C:\bai\work\Shark
shell=xae
clean=true
```

Then `bai sync all ST\Shark` is sufficient.

- Keys: `source`, `project`, `shell`, `clean`. Another key is an error.
- `source` is necessary only when the file is not in the source folder.
- Relative paths are relative to the folder of the file.
- `true`, `1` and `yes` are true (any case). All other values are false.
- An option on the command line always wins. The command (`sync code`, `check parse`, ...)
  always selects the stage.
- The tool says when it loaded the file. `--no-config` ignores it.

## 6. Manifest files

All manifests are optional and are at the top level of the source folder. A second `sync` with
no change changes nothing.

### `libraries.xml`

```xml
<Libraries>
  <Library Name="Tc2_Standard" Version="*" Company="Beckhoff Automation GmbH" />
</Libraries>
```

`sync libs` adds the missing references and removes the references that the file does not list.

### `io-devices.xml`

```xml
<IoTree>
  <Device Name="Device 1 (EtherCAT)" Disabled="false" Adapter="02000000B101">
    <Box Name="Term 1 (EK1100)" Product="EK1100">
      <Terminal Name="Term 2 (EL1008)" Product="EL1008" />
      <Terminal Name="Term 3 (EL2008)" Product="EL2008" Variants="MachineA" />
    </Box>
  </Device>
  <Links>
    <Link PlcVar="sample Instance^PlcTask Inputs^GVL_Shark.bMotorRunSensor"
          IoChannel="Device 1 (EtherCAT)^Term 1 (EK1100)^Term 2 (EL1008)^Channel 1^Input" />
  </Links>
</IoTree>
```

Devices, boxes and terminals:

- `<Box>` and `<Terminal>` are the same. They can be nested to any depth. Put E-bus terminals
  under their coupler (for example EK1100), not under another terminal.
- `Product` is the Beckhoff type name. `Disabled="true"` disables the device.
- An enabled EtherCAT master with no linked variable stops the build with a modal dialog box.
  If the links cannot be made, the tool disables the master so the build can pass.
- `Variants="A,B"` (on `<Device>`, `<Box>`, `<Terminal>`): the item is enabled only in these
  variants. No attribute = all variants. A child cannot be in a variant where its parent is not.
  `Variants` on `<Link>` is an error: TwinCAT keeps one set of links for all variants.

Network layout. There are two layouts. You can use both in one file.

- **One EtherCAT master for each device:** `<Device Name="BH 1" Adapter="02000000B101">`.
  `Adapter` is the MAC address (12 hex digits). Two enabled masters with the same (empty) adapter
  fail the build with no error text. On a PC with no EtherCAT card, use test addresses.
- **One adapter with ports (CU2508):** declare the adapter before the devices, then put each
  device on a port.

  ```xml
  <Adapter Name="Device 1 (RT-Ethernet Adapter)" Mac="000105992C32" Ports="8"
           DeviceName="\DEVICE\{GUID}" />
  <Device Name="BH1" Via="Device 1 (RT-Ethernet Adapter)" Port="1">
    <Box Name="Box 1 (CU2508)" Product="CU2508-0000-0000" />
  </Device>
  ```

  `Mac`: 12 hex digits (`-` and `:` are permitted). `DeviceDesc` and `Disabled` are optional.
  `DeviceName` is the Windows name of the network card (XAE: Adapter tab). A real machine needs
  it, else the activation fails with "Failed to connect to network adapter". `Via` and `Port`
  go together. `Via` and `Adapter` are not permitted on the same device. One device for each
  port. `Product="CU2508"` makes the "Configuration Port" box, which is not the correct one.
- TwinCAT cannot change a device from one layout to the other. `sync io` then stops. Add
  `--confirm-delete-io` to delete the device and make it again (with its links).

Boxes that are not Beckhoff boxes. Give the three numbers from the ESI file (`<Vendor><Id>`,
`<Type ProductCode RevisionNo>`), or from the `.xti` file of the box:

```xml
<Box Name="Box 11 (MARPOSS P3XF STANDARD)" Product="MARPOSS P3XF STANDARD"
     VendorId="#x00000916" ProductCode="#x00004000" RevisionNo="#x00010002" />
```

Give all three or none, as `#x...`, `0x...` or decimal. The tool makes the box from the numbers
and compares its type name with `Product`. The ESI file must be installed
(`C:\Program Files (x86)\Beckhoff\TwinCAT\3.1\Config\Io\EtherCAT`).

CoE startup list. An optional `<CoE>` under a `<Box>` or `<Terminal>`, in the native TwinCAT
`InitCmd` format:

```xml
<Terminal Name="Term 4 (EL3174)" Product="EL3174">
  <CoE>
    <InitCmd>
      <Transition>PS</Transition>
      <Comment>Example only</Comment>
      <Timeout>1000</Timeout>
      <Ccs>1</Ccs>
      <Index>#x8000</Index>
      <SubIndex>19</SubIndex>
      <Data>0500</Data>
    </InitCmd>
  </CoE>
</Terminal>
```

- No `<CoE>`: the tool does not change the user startup commands.
- `<CoE/>`: the tool removes all user startup commands of the terminal.
- A list: the tool replaces the user startup list with it, in this order.
- `Data` is a hex byte string in device byte order. `Ccs` is 1 or 2. TwinCAT makes the `Fixed`
  commands from the ESI and PDO settings. They are not in the manifest.
- The tool reads the list back and stops on a difference. These are project settings, not
  online writes. Confirm the values on the real terminal.

PDO configuration. An optional `<ProcessData>` under a box, in the native TwinCAT format, with
the full list of `<RxPdo>` and `<TxPdo>`. Each `<Entry>` has `Index`, `SubIndex`, `BitLen`,
`Name` and `DataType`. `export io` writes it. Start from an export and edit it.

Links:

- `PlcVar`: `<PLC> Instance^<Task> Inputs|Outputs^<GVL or PROGRAM>.<variable>`.
- `IoChannel`: the I/O tree path without `TIID^`, for example `<Device>^<Coupler>^<Terminal>^Channel 1^Input`.
- The code must use the `AT %I*`/`%Q*` variable. If not, it is not in the process image and the
  link fails (`0x98510001`).

PLC data types. Put already computed `<DataType>` XML for a terminal in
`plc-data-types\<Product>.xml`. `sync io` adds it to the `.tsproj`.

### `variants.xml`

```xml
<Variants DefineMode="Implicit">
  <Variant Name="MachineA" />
  <Variant Name="MachineB" />
  <Group Name="PCV_MODBUS"><Member>MachineA</Member></Group>
  <Group Name="PCV_ETHERCAT"><Member>MachineB</Member></Group>
</Variants>
```

- The PLC gets the name of the active variant and the names of its groups as compiler defines.
  In the code, test the group (the feature), not the machine name:
  `{IF defined (PCV_MODBUS)} ... {END_IF}`.
- Names must be valid PLC identifiers. `DefineMode` must be `Implicit`.
- `sync variants` writes the variants and groups and switches on the defines. It removes a
  variant that the file does not list.
- See `ST\VariantSample` and `ST\VariantIoSample`.

### `safety.xml`

```xml
<Safety Name="SHARK_Safety_prj" Folder="safety/SHARK_Safety_prj" />
```

- `Folder` holds the safety project exactly as the TwinCAT safety editor saved it:
  `<Name>.splcproj` and `TargetSystemConfig.xml`. Optional `TargetSystemConfig="<file>"`
  replaces `TargetSystemConfig.xml` in the copy (same logic, different terminals).
- `sync safety` sets the object IDs of the EtherCAT boxes and modules to the IDs in the safety
  files. It finds the boxes by name (for example `Term 34 (EL1918)`) and edits the `.tsproj`
  with TwinCAT closed. Then it copies the folder next to the `.tsproj`, checks each file
  byte by byte, and adds the safety project one time. It stops with `SAFETY FAILED` if the logic
  terminal has no Standard In/Out channels, or if a copied file is not equal to the source.
- If the IDs are not the same, TwinCAT adds the project with no error but with no Standard
  In/Out channels.
- **CAUTION: Do not edit the safety files. A changed file causes a CRC dialog box that the tool
  cannot close.** The tool does not download the safety project to the terminal.

### `tasks.xml`

```xml
<Tasks BaseTimeUs="1000">
  <Task Name="PlcTask" CycleTimeUs="10000" Priority="20"><Call>MAIN</Call></Task>
  <Task Name="SpectrometerTask" CycleTimeUs="1000" Priority="2"><Call>PRG_Spectrometer</Call></Task>
</Tasks>
```

- Write all tasks, also `PlcTask`. Without the file, the project keeps the one template task
  (`PlcTask`, 10 ms, priority 20, calls `MAIN`).
- `CycleTimeUs` must be a multiple of the base time. `BaseTimeUs` is optional (default 1000).
  The tool does not change the base time.
- Each task has its own priority (1 is the highest). `<Call>` names a PROGRAM of the source.
  A program can be in one task only. A task calls its programs in the given order.
- The tool makes missing tasks and calls and corrects a wrong cycle time or priority. It shows
  a `WARNING` for a task or call that the file does not list. It never deletes one.

### `events.xml`

```xml
<EventClasses>
  <EventClass Name="BeckhoffLibEvents" Guid="{00000000-0000-0000-0000-000000000000}">
    <Event Name="Verbose" Id="1" Severity="Verbose" Message="{0} - {1}" />
  </EventClass>
</EventClasses>
```

- Each class needs a template `event-classes\<Name>.xml` with the `<DataType>` XML and its real
  GUID (from a working project, or from `export events`).
- The Automation Interface cannot make event classes. `sync events` adds the missing classes
  directly to the `.tsproj`, with TwinCAT closed.

### `links.xml`

```xml
<VarLinks>
  <OwnerA Name="TIPC^sample^sample Instance">
    <OwnerB Name="TIID^Device 1 (EtherCAT)^Term 1 (EK1100)^Term 2 (EL1008)">
      <Link VarA="PlcTask Inputs^GVL_Shark.bMotorRunSensor" VarB="Channel 1^Input" />
    </OwnerB>
  </OwnerA>
</VarLinks>
```

- This is the native TwinCAT "Export Variable Mapping" format. `sync io` applies it first, in
  one call. Then it applies the `<Links>` of `io-devices.xml`.
- Use it to find a channel path: link the variable one time in XAE, run `export links`, then
  copy the channel into a `<Link>` in `io-devices.xml`. `links.xml` is in `.gitignore`.
- One `OwnerA` for each PLC instance. Put the task group into `VarA` (no `GrpA`). Other shapes
  can be read by `check parse`, but TwinCAT did not apply them. If you are not sure, use
  `export links`.

## 7. Runtime test files

### `expect.json` (for `verify`)

```json
{
  "variants": {
    "MachineA": [
      { "symbol": "MAIN.sMachine",           "type": "STRING(16)", "equals": "MachineA" },
      { "symbol": "MAIN.rMaxPressure",       "type": "REAL",  "equals": 3.0, "tolerance": 0.001 },
      { "symbol": "PRG_PcvModbus.nCycles",   "type": "UDINT", "increases": true },
      { "symbol": "PRG_PcvEtherCAT.nCycles", "type": "UDINT", "absentOrZero": true }
    ]
  }
}
```

Each line has one check: `equals` (optional `tolerance`), `increases` (read two times, 0.5 s
apart; the code runs) or `absentOrZero` (the code is not compiled in, or does not run). For a
project with no variants, use `"default": [ ... ]`.

### Scenario files (for `test`)

```json
{
  "name": "Purge precursor",
  "tags": ["sequence", "smoke"],
  "requires": ["PCV_ETHERCAT"],
  "timeoutS": 300,
  "steps": [
    { "do": "send", "command": 200, "parameters": { "mode": 1, "side": 1 }, "expect": "accepted" },
    { "do": "waitUntil", "symbol": "PRG_Sequence.fbOrchestrator.eActiveSequence", "type": "INT", "equals": 7, "timeoutS": 5 },
    { "do": "check", "symbol": "PRG_Sequence.fbOrchestrator.bError", "equals": false },
    { "do": "write", "symbol": "GVL_Simulation.bSafetyOk", "value": false },
    { "do": "wait", "seconds": 2 }
  ],
  "cleanup": [
    { "do": "write", "symbol": "GVL_Simulation.bSafetyOk", "value": true }
  ]
}
```

A scenario file can have `// comments`, on their own line or after a value. `bai` ignores them. A
`//` inside a text is not a comment. JSON has no other comment form (`#` and `/* */` are errors).

| Field | Meaning |
|---|---|
| `name` | Required. The name in the results. |
| `tags` | Optional. Names that select a set of scenarios. |
| `requires` | Optional. Feature groups that the machine must have. Never a machine name. |
| `timeoutS` | Optional. One shared budget for scenario steps (default 600 s). Prepare shares one prepare timeout across its operations; cleanup has its own prepare-timeout budget. Pending simulation reset and injected values are restored before cancellation, which gets a separate bounded acknowledgment window even after slow restoration. Explicit cleanup uses the original cleanup deadline; overrunning it fails cleanup. The whole-run limit is `timeoutS + 2 * prepareTimeoutS + 30` seconds. A blocking ADS call cannot be interrupted; elapsed time is checked on return. Cleanup still runs after step timeout, and cleanup failure blocks later scenarios. Calls longer than 1 s appear in the slow ADS report. |
| `steps` | Required. The steps, in order. |
| `cleanup` | Optional. Steps that run after the scenario, also after a failure. Use them to undo manual commands: CancelProcess does not undo all of them. |
| `purpose`, `estimateS`, `prepare` | Optional for `test`; `purpose` and `estimateS` are required by `acceptance`. What the scenario proves, its expected duration in seconds, and a list of what the user does before it. `acceptance` shows them in its run plan. |
| `simulationFault` | Optional. `{ "write": [ { "symbol", "type", "value" } ], "failsAtStep": n }`. In `test` the scenario runs healthy (it must pass), then again with these writes (an observed condition or command-answer mismatch must occur at step n); the values are restored. ADS errors and late observations cannot prove the fault. A scenario that passes with the fault fails: its checks cannot see the fault. `acceptance` ignores it. |

| `do` | Fields | What it does |
|---|---|---|
| `send` | `command`, `parameters`, `expect` (`accepted` or `rejected`, default `accepted`), `timeoutS` (default 10) | Writes the command JSON into `PRG_Telemetry.fbCommandReceiver.AdsStream`. Waits until `nLastCommandIndex` (accepted) or `nLastRejectedCommandIndex` (rejected) shows its index. |
| `waitUntil` | `symbol`, `type`, a condition, `timeoutS` | Reads the symbol until the condition is true. Without `timeoutS`, it waits until the scenario time ends. |
| `check` | `symbol`, `type`, a condition | Reads the symbol one time. |
| `write` | `symbol`, `type`, `value` | Writes the value. |
| `wait` | `seconds` | Waits. |
| `instruct` | `text` | `acceptance`: shows the text and waits for Enter. `test`: answered automatically. |
| `confirm` | `text` | `acceptance`: asks the question, `y` or `n`; `n` fails the step. `test`: answered automatically. |

A condition is `equals` or `notEquals` (optional `tolerance`), `contains` (a `STRING` holds this
part, case counts, for example `"contains": "HETR_EXH_02"`), or `lessThan` and/or `greaterThan`
(numbers only). `type` is `BOOL`, `BYTE`, `SINT`, `INT`, `UINT`, `DINT`, `UDINT`,
`LINT`, `ULINT`, `REAL`, `LREAL` or `STRING(n)`. For an enum, use `INT`. You can omit `type` only
for `true` or `false`. The tool reads the size of each symbol from the PLC. If `type` does not
agree, the step fails and shows the PLC type.

**Enum names instead of numbers.** The tool reads the ST enums of the family under test (its
`sources` in `bai.machines.json`) and sends the numbers; the PLC sees no difference. The same name
can have a different number in each family.

| Where | Write | Instead of |
|---|---|---|
| `command` | a member of `E_Command`: `"command": "SetValve"` | `50` |
| a `parameters` value | `"valveId": "E_ValveIdentifier.VALV_EX_PUMP"` | `27` |
| an index in `symbol` (`check`, `waitUntil`, `write`, `simulationFault`) | `stTelemetry.SAFE_[E_SafetyIdentifier.EXHAUST_OK].State` | `SAFE_[10]` |
| `equals`, `notEquals`, `lessThan`, `greaterThan` (number types) | `"equals": "E_Sequence.None"` | `0` |

Only a text of the form `E_<Enum>.<Member>` is a name (case is ignored, as in ST); other texts stay
texts. The exception is `command`: there a text is always a bare `E_Command` member (`"SetValve"`),
and `"E_Command.SetValve"` is refused. Numbers still work. An unknown name, or a name that only another family has, stops the load
before anything is sent: `file: step n: "field": 'name': enum '...' has no member '...' (family F)`.
The results and the JUnit report show the text as written, for example `command SetValve (50)`.

## 8. Limits

- `MDP5001_*` PLC data type names contain a hash of the terminal configuration. They can be
  different on a machine with other terminal revisions. If an alias shows `Unknown type`, build
  one time, read the names in the saved `.tsproj`, and update the alias and `plc-data-types`.
- A link needs the I/O image of the PLC instance. The link check covers only `AT %I*`/`%Q*`
  variables of GVLs and PROGRAMs, not of function block instances.
- UmRT has no EtherCAT adapter. Real I/O needs the real machine.
- The UmRT trial license is valid for 7 days. Only a person can renew it in XAE (it asks for a
  security code). `doctor` shows the expiry date.

## 9. Problems and fixes

| Problem | Fix |
|---|---|
| `Class not registered` | The shell is not installed or not registered. Run `bai doctor`. Use `--shell xae` or `--shell vs2022`. |
| `REGDB_E_CLASSNOTREG (0x80040154)` | The tool runs as x86. Build it unchanged (x64). |
| `TwinCAT project template not found` | Install TwinCAT 3.1 XAE, or repair it (section 1). |
| `project not found` | Check the `--project` path. Make the project with `init` first. |
| `not a project created by this tool` on `sync` | `sync` works only on a project that `init` made. Use `build` or `export` for other projects. |
| `PLC project name ... is not valid` | Rename the source folder, or give `--name` to `init`. |
| `BUILD FAILED — variant defines are off` | Run `bai sync variants` first. |
| `object(s) are defined in more than one .st file` | Delete or rename the old file. |
| `[drift] ... no longer in .st source` | The `.st` file of an object is gone, but the object is still in the project. Delete it in TwinCAT. |
| `io-devices.xml: TwinCAT placed '...' at '...'` | The nesting is wrong. Put E-bus terminals under their coupler. |
| `io-devices.xml: TwinCAT cannot make box '...'` | Install the ESI file, or give `VendorId`/`ProductCode`/`RevisionNo`. |
| `box '...': ... made a "...", but Product says "..."` | The three numbers make a different box. Compare them with the ESI file. |
| `IO SYNC FAILED — ... item(s) have the wrong kind` | The device has the other network layout. Add `--confirm-delete-io`, or make a new project. |
| `Device '...' Via=...` or `... Port=...` | `Via` must name an `<Adapter>`. `Port` must be from 1 to `Ports`. |
| Linking fails with `0x98510001` | Use the `%I*`/`%Q*` variable in the code. |
| `SAFETY FAILED — ... box(es) named ...` | Use the box names of the real project in `io-devices.xml`. |
| `SAFETY FAILED — ... has not got its Standard In/Out channels` | The object IDs do not agree. Look at the `~ id` lines and at the box names. |
| `SAFETY FAILED — ... not byte-equal to the source` | Get the safety folder again from git. Do not edit it. |
| The PLC stays in Config after `activate` | Read the cause under the message. "wrote only the PLC": activate again with this version. Else run `bai doctor` and look at the license expiry date. |
| `verify` shows `FAIL` | Another variant runs, or the code does not do what `expect.json` says. Look at the actual values. |
| `test`: `send` gives `no answer` | The command id is not known, or the command receiver does not run. |
| `TIMEOUT — Build did not finish in 15 minute(s)` | The shell locked during the build. The tool closed it. Run again. |
| A `TcXaeShell` or `devenv` process stays open | The tool closes its shell in about 10 s. After a killed run: `Get-Process TcXaeShell,devenv \| Stop-Process -Force`. Do not pipe the tool output into `Select-Object -First`: it stops the tool early. |
| `RPC_E_SERVERCALL_RETRYLATER` | The tool tries again. If it continues, close old `devenv`/`TcXaeShell` processes. |

The tool sets TwinCAT silent mode during a run, so TwinCAT answers its own questions with the
default. It sets your setting back at the end.

## 10. Test the tool

Unit tests (no TwinCAT): `dotnet test beckhoffAutomationInterface.Tests`.

The scripts in `e2e\` run the real tool on real TwinCAT. They work on copies in a temporary
folder and read the fixtures in `ST\` (`sample`, `VariantSample`, `VariantIoSample`). Each script
ends with `E2E PASSED` (exit code 0) or `E2E FAILED` (exit code 1).

| Script | What it tests | Needs |
|---|---|---|
| `e2e\all-commands.ps1` | Each command: wrong command lines, checks, init/sync/build/export, a compile error on the correct line, read-only runtime checks | XAE, UmRT (run `variant-sample.ps1` first) |
| `e2e\variant-sample.ps1` | Activate and verify each variant on UmRT; the wrong variant fails | XAE, UmRT with license |
| `e2e\variant-io-sample.ps1` | Per-variant I/O: init, sync, export, round trip, build of all variants | XAE |
| `e2e\coe-startup.ps1` | CoE startup lists: import, export, clear, fresh rebuild | XAE |
| `e2e\pdo-configuration.ps1` | PDO configuration and links: import, export, fresh rebuild | XAE |
| `e2e\com-errors.ps1`, `e2e\dispose-timeout.ps1` | COM error reports and shell shutdown | XAE |
| `e2e\release-artifacts.ps1` | Release commands on a kept package and project | a kept package |
| `e2e\cleanup-workspace.ps1` | `scripts\Manage-BaiWorkspace.ps1` on test folders | nothing |

`scripts\Manage-BaiWorkspace.ps1` lists old `C:\bai-*` work folders and moves or deletes them.
Each action only shows a preview until you add `-Apply`. Use short work paths such as
`C:\bai\work`: long paths can exceed the Windows path limit.

To install a GitHub Actions runner for PLC CI, see
[docs/github-self-hosted-runner-install-steps.md](docs/github-self-hosted-runner-install-steps.md).

Build and scenario ownership is described in [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md).
