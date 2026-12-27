using System.Drawing;
using System.Text;
using ID6ModeTray;

if (args.Length == 2 && args[0] == "--render-popup")
{
    var outputDirectory = Path.GetFullPath(args[1]);
    UiThread.Run(() => RenderPopupScreenshots(outputDirectory, useLiveState: true));
    UiThread.Shutdown();
    return 0;
}
if (args.Length == 4 && args[0] == "--lock-worker")
{
    return RunLockWorker(args[1], args[2], args[3]);
}

var tests = new List<(string Name, Action Body)>
{
    ("Profile discovery isolates malformed files", ProfileDiscoveryIsolatesMalformedFiles),
    ("Mode catalog caches until fingerprint changes", ModeCatalogCachesUntilFingerprintChanges),
    ("Mode catalog preserves snapshot after load failure", ModeCatalogPreservesSnapshotAfterLoadFailure),
    ("Mode catalog rechecks changes during load", ModeCatalogRechecksChangesDuringLoad),
    ("Mode state reads the active Turbo profile", ModeStateReadsActiveTurboProfile),
    ("Mode state classifies missing and malformed files", ModeStateClassifiesMissingAndMalformedFiles),
    ("Mode state retries a transient malformed file", ModeStateRetriesTransientMalformedFile),
    ("Mode state classifies a locked file", ModeStateClassifiesLockedFile),
    ("Mode state rejects a missing operating mode", ModeStateRejectsMissingOperatingMode),
    ("Mode catalog starts when initial fingerprinting fails", ModeCatalogStartsWhenInitialFingerprintingFails),
    ("Cleared profile alias does not return from cache", ClearedProfileAliasDoesNotReturnFromCache),
    ("Popup placement supports all taskbar edges", PopupPlacementSupportsAllTaskbarEdges),
    ("Popup placement clamps negative and small monitors", PopupPlacementClampsNegativeAndSmallMonitors),
    ("Toast placement supports negative monitor coordinates", ToastPlacementSupportsNegativeMonitorCoordinates),
    ("CLI status emits active mode and JSON state", CliStatusEmitsActiveModeAndJsonState),
    ("CLI distinguishes saved Turbo OC from active OC", CliStatusDistinguishesSavedTurboOc),
    ("CLI list exposes executable command IDs", CliListExposesExecutableCommandIds),
    ("CLI JSON errors have stable failure schema", CliJsonErrorsHaveStableFailureSchema),
    ("Control lock serializes separate processes", ControlLockSerializesSeparateProcesses),
    ("CLI exception output remains valid JSON", CliExceptionOutputRemainsValidJson),
    ("CLI list IDs round-trip through switch parsing", CliListIdsRoundTripThroughSwitchParsing),
    ("Control lock recovers from abandoned mutex", ControlLockRecoversFromAbandonedMutex),
    ("Control lock times out and releases cleanly", ControlLockTimesOutAndReleasesCleanly),
    ("Publish acknowledgement accepts early confirmation", PublishAcknowledgementAcceptsEarlyConfirmation),
    ("Publish acknowledgement waits for its own message", PublishAcknowledgementWaitsForItsOwnMessage),
    ("CLI rejects unknown arguments without running actions", CliRejectsUnknownArgumentsWithoutRunningActions),
    ("CLI control commands report success and failure", CliControlCommandsReportSuccessAndFailure),
    ("Mode items describe standard and custom modes", ModeItemsDescribeStandardAndCustomModes),
    ("Popup view model tracks state and busy operations", PopupViewModelTracksStateAndBusyOperations),
    ("Popup view model reports read errors", PopupViewModelReportsReadErrors),
    ("Mode palette keeps text contrast in both themes", ModePaletteKeepsTextContrastInBothThemes),
    ("WPF popup renders every mode in light and dark", WpfPopupRendersEveryModeInLightAndDark),
    ("Toast does not cover the open popup", ToastDoesNotCoverTheOpenPopup),
    ("App settings clamp and round-trip popup scale", AppSettingsClampAndRoundTripPopupScale),
    ("Popup scale setting drives view model and window width", PopupScaleSettingDrivesViewModelAndWindowWidth),
    ("Header logo follows the current mode color", HeaderLogoFollowsTheCurrentModeColor),
    ("Popup entrance slides in from the taskbar edge", PopupEntranceSlidesInFromTheTaskbarEdge)
};
tests.AddRange(CustomProfileTests.All);
var failures = 0;
foreach (var test in tests)
{
    try
    {
        test.Body();
        Console.WriteLine($"PASS: {test.Name}");
    }
    catch (Exception ex)
    {
        failures++;
        Console.WriteLine($"FAIL: {test.Name}: {ex}");
    }
}
UiThread.Shutdown();
Console.WriteLine($"{tests.Count - failures}/{tests.Count} tests passed.");
return failures == 0 ? 0 : 1;

static void ProfileDiscoveryIsolatesMalformedFiles()
{
    var directory = Directory.CreateDirectory(Path.Combine(
        AppContext.BaseDirectory,
        "test-data",
        Guid.NewGuid().ToString("N")));
    try
    {
        var configured = Path.Combine(directory.FullName, "profiles.json");
        var first = Path.Combine(directory.FullName, "Mode4_Profile1.json");
        var malformed = Path.Combine(directory.FullName, "Mode4_Profile2.json");
        var inactive = Path.Combine(directory.FullName, "Mode4_Profile3.json");
        var fourth = Path.Combine(directory.FullName, "Mode4_Profile4.json");
        File.WriteAllText(configured, "[]");
        File.WriteAllText(first, "{\"Activated\":true,\"CustomizeName\":\"1\"}");
        File.WriteAllText(malformed, "{not-json");
        File.WriteAllText(inactive, "{\"Activated\":false}");
        File.WriteAllText(fourth, "{\"Activated\":true,\"CustomizeName\":\"Custom name\"}");

        var modes = ModeDefinition.Load(
            configured,
            new[] { (0, first), (1, malformed), (2, inactive), (3, fourth) },
            new Dictionary<int, string> { [0] = "One", [3] = "Four" });

        // The malformed file is skipped; the factory-state (Activated=false) slot is still listed,
        // because Control Center lists every custom slot and restore defaults resets Activated.
        AssertEqual(3, modes.Count);
        AssertEqual(0, modes[0].ProfileIndex);
        AssertEqual("Profile 1 - One", modes[0].Label);
        AssertEqual(2, modes[1].ProfileIndex);
        AssertEqual("Profile 3", modes[1].Label);
        AssertEqual(3, modes[2].ProfileIndex);
        AssertEqual("Profile 4 - Four", modes[2].Label);
    }
    finally
    {
        directory.Delete(recursive: true);
    }
}

static void ModeCatalogCachesUntilFingerprintChanges()
{
    var fingerprint = "a";
    var loads = 0;
    var catalog = new ModeCatalog(
        () => fingerprint,
        () => { loads++; return new ModeDefinition[] { new($"Mode {loads}", "ACTION", 0, 0) }; });

    AssertEqual(1, loads);
    AssertFalse(catalog.Refresh(), "Unchanged fingerprint must not reload.");
    fingerprint = "b";
    AssertTrue(catalog.Refresh(), "Changed fingerprint must reload.");
    AssertEqual("Mode 2", catalog.Modes.Single().Label);
    AssertFalse(catalog.Refresh(), "New fingerprint must be cached.");
    AssertEqual(2, loads);
}

static void ModeCatalogPreservesSnapshotAfterLoadFailure()
{
    var fingerprint = "a";
    var fail = false;
    var loads = 0;
    var catalog = new ModeCatalog(
        () => fingerprint,
        () =>
        {
            loads++;
            if (fail) { throw new InvalidDataException("bad profile"); }
            return new ModeDefinition[] { new($"Mode {loads}", "ACTION", 0, 0) };
        });

    fingerprint = "b";
    fail = true;
    AssertFalse(catalog.Refresh(), "Failed reload must report no updated snapshot.");
    AssertEqual("Mode 1", catalog.Modes.Single().Label);
    fail = false;
    AssertTrue(catalog.Refresh(), "A later refresh must retry after failure.");
    AssertEqual("Mode 3", catalog.Modes.Single().Label);
}

static void ModeCatalogRechecksChangesDuringLoad()
{
    var fingerprint = "a";
    var loads = 0;
    var catalog = new ModeCatalog(
        () => fingerprint,
        () =>
        {
            loads++;
            if (loads == 2) { fingerprint = "c"; }
            return new ModeDefinition[] { new($"Mode {loads}", "ACTION", 0, 0) };
        });

    fingerprint = "b";
    AssertTrue(catalog.Refresh(), "Changed fingerprint must reload.");
    AssertTrue(catalog.Refresh(), "A change during load must force another refresh.");
    AssertEqual(3, loads);
}

static void ModeStateReadsActiveTurboProfile()
{
    var directory = CreateTestDirectory();
    try
    {
        var main = Path.Combine(directory.FullName, "MainOption.json");
        var turbo = Path.Combine(directory.FullName, "Mode3_Profile1.json");
        WriteMainState(main, operatingMode: 2);
        File.WriteAllText(turbo, "{\"Silent\":1,\"Extreme\":0}");

        var result = ModeState.ReadFrom(main, _ => turbo, maxAttempts: 1);

        AssertEqual<ModeStateError?>(null, result.Error);
        AssertEqual(2, result.State!.Value.OperatingMode);
        AssertEqual(1, result.State.Value.TurboSilent);
        AssertEqual(0, result.State.Value.TurboExtreme);
        AssertEqual(150, result.State.Value.TurboGpuOcOffset);
    }
    finally { directory.Delete(recursive: true); }
}

static void ModeStateClassifiesMissingAndMalformedFiles()
{
    var directory = CreateTestDirectory();
    try
    {
        var main = Path.Combine(directory.FullName, "MainOption.json");
        var missing = ModeState.ReadFrom(main, _ => main, maxAttempts: 1);
        AssertEqual(ModeStateErrorKind.NotFound, missing.Error!.Kind);

        File.WriteAllText(main, "{not-json");
        var malformed = ModeState.ReadFrom(main, _ => main, maxAttempts: 1);
        AssertEqual(ModeStateErrorKind.InvalidData, malformed.Error!.Kind);
        AssertEqual<ModeState?>(null, malformed.State);
    }
    finally { directory.Delete(recursive: true); }
}

static void ModeStateRetriesTransientMalformedFile()
{
    var directory = CreateTestDirectory();
    try
    {
        var main = Path.Combine(directory.FullName, "MainOption.json");
        File.WriteAllText(main, "{not-json");
        var repair = Task.Run(async () =>
        {
            await Task.Delay(150);
            WriteMainState(main);
        });

        var result = ModeState.ReadFrom(main, _ => main, maxAttempts: 10);
        repair.Wait();
        AssertEqual<ModeStateError?>(null, result.Error);
        AssertEqual(3, result.State!.Value.OperatingMode);
    }
    finally { directory.Delete(recursive: true); }
}

static void ModeStateClassifiesLockedFile()
{
    var directory = CreateTestDirectory();
    try
    {
        var main = Path.Combine(directory.FullName, "MainOption.json");
        WriteMainState(main);
        using var locked = new FileStream(main, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        var result = ModeState.ReadFrom(main, _ => main, maxAttempts: 2);
        AssertEqual(ModeStateErrorKind.IO, result.Error!.Kind);
        AssertEqual<ModeState?>(null, result.State);
    }
    finally { directory.Delete(recursive: true); }
}

static void ModeStateRejectsMissingOperatingMode()
{
    var directory = CreateTestDirectory();
    try
    {
        var main = Path.Combine(directory.FullName, "MainOption.json");
        File.WriteAllText(main, "{\"CustomProfileIndex\":1}");
        var result = ModeState.ReadFrom(main, _ => main, maxAttempts: 1);
        AssertEqual(ModeStateErrorKind.InvalidData, result.Error!.Kind);
    }
    finally { directory.Delete(recursive: true); }
}

static void ModeCatalogStartsWhenInitialFingerprintingFails()
{
    var fingerprintAttempts = 0;
    var loads = 0;
    var catalog = new ModeCatalog(
        () =>
        {
            fingerprintAttempts++;
            if (fingerprintAttempts == 1) { throw new DirectoryNotFoundException("missing OEM directory"); }
            return "available";
        },
        () => { loads++; return new ModeDefinition[] { new($"Mode {loads}", "ACTION", 0, 0) }; });

    AssertEqual("Mode 1", catalog.Modes.Single().Label);
    AssertTrue(catalog.Refresh(), "Initial fingerprint failure must be retried.");
    AssertEqual("Mode 2", catalog.Modes.Single().Label);
    AssertFalse(catalog.Refresh(), "Recovered fingerprint must be cached.");
    AssertEqual(2, loads);
}

static void ClearedProfileAliasDoesNotReturnFromCache()
{
    var directory = CreateTestDirectory();
    try
    {
        var settings = Path.Combine(directory.FullName, "settings.dat");
        File.WriteAllText(
            settings,
            "[{\"Mode\": \"Custom\", \"Index\": \"0\", \"AliasName\": \"One\"}]",
            Encoding.Unicode);
        AssertEqual("One", ControlCenterProfileNames.Load(settings)[0]);

        File.WriteAllText(settings, "[]", Encoding.Unicode);
        AssertEqual(0, ControlCenterProfileNames.Load(settings).Count);
        File.Delete(settings);
        AssertEqual(0, ControlCenterProfileNames.Load(settings).Count);
    }
    finally { directory.Delete(recursive: true); }
}

static void PopupPlacementSupportsAllTaskbarEdges()
{
    var popup = new Size(705, 1140);
    AssertEqual(
        new Point(1139, 388),
        PopupPlacement.Calculate(
            new Rectangle(0, 0, 2560, 1600),
            new Rectangle(0, 0, 2560, 1536),
            popup,
            new Point(1820, 1552)));
    AssertEqual(
        new Point(1139, 72),
        PopupPlacement.Calculate(
            new Rectangle(0, 0, 2560, 1600),
            new Rectangle(0, 64, 2560, 1536),
            popup,
            new Point(1820, 100)));
    AssertEqual(
        new Point(88, 8),
        PopupPlacement.Calculate(
            new Rectangle(0, 0, 1920, 1080),
            new Rectangle(80, 0, 1920, 1080),
            new Size(470, 760),
            new Point(30, 600)));
    AssertEqual(
        new Point(1362, 124),
        PopupPlacement.Calculate(
            new Rectangle(0, 0, 1920, 1080),
            new Rectangle(0, 0, 1840, 1080),
            new Size(470, 300),
            new Point(1870, 400)));
}

static void PopupPlacementClampsNegativeAndSmallMonitors()
{
    AssertEqual(
        new Point(-526, 412),
        PopupPlacement.Calculate(
            new Rectangle(-1600, 0, 1600, 1200),
            new Rectangle(-1600, 0, 1600, 1120),
            new Size(500, 700),
            new Point(-50, 1100)));
    AssertEqual(
        new Point(100, 100),
        PopupPlacement.Calculate(
            new Rectangle(100, 100, 600, 500),
            new Rectangle(100, 100, 600, 500),
            new Size(800, 900),
            new Point(650, 550)));
    AssertEqual(568, PopupPlacement.FitHeight(1000, 600, 32));
    AssertEqual(1, PopupPlacement.FitHeight(100, 20, 32));
    AssertEqual(470, PopupPlacement.FitWidth(470, 1000, 16));
    AssertEqual(184, PopupPlacement.FitWidth(470, 200, 16));
    AssertEqual(1, PopupPlacement.FitWidth(470, 12, 16));
}

static void ToastPlacementSupportsNegativeMonitorCoordinates()
{
    AssertEqual(
        new Point(-378, 990),
        PopupPlacement.BottomRight(
            new Rectangle(-1600, 0, 1600, 1120),
            new Size(360, 112),
            18));
}

static void CliStatusEmitsActiveModeAndJsonState()
{
    var modes = TestModes();
    var state = new ModeState(3, 1, 0, -1, -1, 150, 0);
    var output = new List<string>();
    var exitCode = CommandLineInterface.Execute(
        new[] { "--status", "--json" },
        output.Add,
        modes,
        new ModeReadResult(state, null));
    using var json = System.Text.Json.JsonDocument.Parse(output.Single());
    AssertEqual(0, exitCode);
    AssertEqual(1, json.RootElement.GetProperty("schemaVersion").GetInt32());
    AssertEqual("custom:2", json.RootElement.GetProperty("mode").GetString());
    AssertEqual("Profile 2 - 静音办公", json.RootElement.GetProperty("label").GetString());
    AssertEqual(150, json.RootElement.GetProperty("state").GetProperty("turboGpuOcOffset").GetInt32());
    AssertFalse(json.RootElement.GetProperty("state").GetProperty("fanBoostEnabled").GetBoolean(), "Fan must be false.");

    output.Clear();
    exitCode = CommandLineInterface.Execute(new[] { "--status" }, output.Add, modes, new ModeReadResult(state, null));
    AssertEqual(0, exitCode);
    AssertTrue(output[0].Contains("Profile 2 - 静音办公"), "Human status must contain the active label.");
}

static void CliStatusDistinguishesSavedTurboOc()
{
    var modes = TestModes();
    foreach (var (mode, offset, active, expected) in new[]
    {
        (0, 150, false, "不适用"),
        (1, 150, false, "不适用"),
        (3, 150, false, "不适用"),
        (2, 0, false, "关闭"),
        (2, 150, true, "开启（+150 MHz）"),
        (2, 100, false, "非标准偏移（100 MHz）")
    })
    {
        var read = new ModeReadResult(new ModeState(mode, 2, 0, 0, 1, offset, 1), null);
        var output = new List<string>();
        AssertEqual(0, CommandLineInterface.Execute(["--status"], output.Add, modes, read));
        AssertEqual($"狂暴模式 GPU OC：{expected}", output[1]);
        AssertEqual("一键强冷：开启", output[2]);

        output.Clear();
        AssertEqual(0, CommandLineInterface.Execute(["--status", "--json"], output.Add, modes, read));
        using var json = System.Text.Json.JsonDocument.Parse(output.Single());
        var state = json.RootElement.GetProperty("state");
        AssertEqual(offset, state.GetProperty("turboGpuOcOffset").GetInt32());
        AssertEqual(active, state.GetProperty("turboOcActive").GetBoolean());
    }
}

static void CliListExposesExecutableCommandIds()
{
    var output = new List<string>();
    var exitCode = CommandLineInterface.Execute(
        new[] { "--list", "--json" },
        output.Add,
        TestModes(),
        new ModeReadResult(new ModeState(3, 1, 0, -1, -1, 150, 0), null));
    using var json = System.Text.Json.JsonDocument.Parse(output.Single());
    var modes = json.RootElement.GetProperty("modes").EnumerateArray().ToArray();
    AssertEqual(0, exitCode);
    AssertEqual(9, modes.Length);
    AssertEqual("office", modes[0].GetProperty("id").GetString());
    AssertEqual("turbo:silent", modes[2].GetProperty("id").GetString());
    AssertEqual("custom:5", modes[8].GetProperty("id").GetString());
    AssertTrue(modes[5].GetProperty("active").GetBoolean(), "Custom Profile 2 must be active.");
}

static void CliJsonErrorsHaveStableFailureSchema()
{
    var output = new List<string>();
    var error = new ModeStateError(ModeStateErrorKind.IO, "locked");
    var exitCode = CommandLineInterface.Execute(
        new[] { "--json", "--status" },
        output.Add,
        TestModes(),
        new ModeReadResult(null, error));
    using var json = System.Text.Json.JsonDocument.Parse(output.Single());
    AssertEqual(1, exitCode);
    AssertFalse(json.RootElement.GetProperty("ok").GetBoolean(), "Status must report failure.");
    AssertEqual("IO", json.RootElement.GetProperty("error").GetProperty("kind").GetString());
    AssertEqual(error.UserMessage, json.RootElement.GetProperty("error").GetProperty("message").GetString());
}

static void ControlLockSerializesSeparateProcesses()
{
    var directory = CreateTestDirectory();
    try
    {
        var events = Path.Combine(directory.FullName, "events.csv");
        var gate = Path.Combine(directory.FullName, "start.gate");
        var mutexName = "Local\\ID6ModeTray.Test." + Guid.NewGuid().ToString("N");
        var executable = Environment.ProcessPath ?? throw new InvalidOperationException("No test executable path.");
        var children = Enumerable.Range(0, 2).Select(_ =>
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = executable,
                Arguments = $"--lock-worker \"{events}\" {mutexName} \"{gate}\"",
                UseShellExecute = false,
                CreateNoWindow = true
            }) ?? throw new InvalidOperationException("Unable to start lock worker.")).ToArray();
        foreach (var child in children)
        {
            AssertTrue(WaitForFile($"{events}.ready.{child.Id}", 5000), "Lock worker did not reach start gate.");
        }
        File.WriteAllText(gate, "go");
        foreach (var child in children)
        {
            AssertTrue(child.WaitForExit(10000), "Lock worker timed out.");
            AssertEqual(0, child.ExitCode);
            child.Dispose();
        }
        var intervals = File.ReadAllLines(events)
            .Select(line => line.Split(','))
            .GroupBy(parts => parts[0])
            .Select(group => new
            {
                Start = long.Parse(group.Single(parts => parts[1] == "enter")[2]),
                End = long.Parse(group.Single(parts => parts[1] == "exit")[2])
            })
            .OrderBy(interval => interval.Start)
            .ToArray();
        AssertEqual(2, intervals.Length);
        AssertTrue(intervals[0].End <= intervals[1].Start, "Critical sections in separate processes overlapped.");
    }
    finally { directory.Delete(recursive: true); }
}

static void CliExceptionOutputRemainsValidJson()
{
    using var json = System.Text.Json.JsonDocument.Parse(
        CommandLineInterface.ExceptionJson(new InvalidDataException("broken profile")));
    AssertEqual(1, json.RootElement.GetProperty("schemaVersion").GetInt32());
    AssertFalse(json.RootElement.GetProperty("ok").GetBoolean(), "Exception JSON must be unsuccessful.");
    AssertEqual("Exception", json.RootElement.GetProperty("error").GetProperty("kind").GetString());
    AssertEqual("broken profile", json.RootElement.GetProperty("error").GetProperty("message").GetString());
}

static void CliListIdsRoundTripThroughSwitchParsing()
{
    var modes = TestModes().Concat(new ModeDefinition[]
    {
        new("Unknown", "ACTION", 4, 0),
        new("Invalid Turbo", "ACTION", 2, 0, 0, 0),
        new("Duplicate Office", "ACTION", 0, 0)
    }).ToArray();
    var output = new List<string>();
    var exitCode = CommandLineInterface.Execute(
        new[] { "--list", "--json" },
        output.Add,
        modes,
        new ModeReadResult(new ModeState(3, 1, 0, -1, -1, 150, 0), null));
    using var json = System.Text.Json.JsonDocument.Parse(output.Single());
    var listed = json.RootElement.GetProperty("modes").EnumerateArray().ToArray();
    AssertEqual(0, exitCode);
    AssertEqual(9, listed.Length);
    foreach (var mode in listed)
    {
        var id = mode.GetProperty("id").GetString()!;
        var parsed = ModeDefinition.Parse(id, TestModes());
        AssertEqual(mode.GetProperty("label").GetString(), parsed.Label);
    }
}

static void ControlLockRecoversFromAbandonedMutex()
{
    var name = "Local\\ID6ModeTray.Test.Abandoned." + Guid.NewGuid().ToString("N");
    var thread = new Thread(() =>
    {
        var abandoned = new Mutex(false, name);
        abandoned.WaitOne();
    });
    thread.Start();
    thread.Join();
    using var recovered = ControlOperationLock.Enter(name, TimeSpan.FromSeconds(1));
}

static void ControlLockTimesOutAndReleasesCleanly()
{
    var name = "Local\\ID6ModeTray.Test.Timeout." + Guid.NewGuid().ToString("N");
    using (var held = ControlOperationLock.Enter(name))
    {
        Exception? contention = null;
        var contender = new Thread(() =>
        {
            try
            {
                using var second = ControlOperationLock.Enter(name, TimeSpan.FromMilliseconds(100));
            }
            catch (Exception ex)
            {
                contention = ex;
            }
        });
        contender.Start();
        contender.Join();
        AssertTrue(contention is TimeoutException, "A held lock must time out when requested from another thread.");
    }
    using var reacquired = ControlOperationLock.Enter(name, TimeSpan.FromSeconds(1));
}

static void PublishAcknowledgementAcceptsEarlyConfirmation()
{
    using var acknowledgement = new PublishAcknowledgement();
    // Broker confirms before Publish() has returned the message id.
    acknowledgement.OnPublished(7, true);
    AssertTrue(acknowledgement.Wait(7, TimeSpan.Zero), "An early confirmation must not be lost.");
}

static void PublishAcknowledgementWaitsForItsOwnMessage()
{
    using var acknowledgement = new PublishAcknowledgement();
    acknowledgement.OnPublished(3, true);
    acknowledgement.OnPublished(4, false);
    AssertFalse(acknowledgement.Wait(4, TimeSpan.FromMilliseconds(50)), "Other or failed confirmations must not count.");

    var late = new Thread(() =>
    {
        Thread.Sleep(50);
        acknowledgement.OnPublished(5, true);
    });
    late.Start();
    AssertTrue(acknowledgement.Wait(5, TimeSpan.FromSeconds(2)), "A later confirmation must release the waiter.");
    late.Join();
    acknowledgement.Dispose();
    acknowledgement.OnPublished(6, true);
}

static ControlActions RecordingActions(List<string> calls, Exception? failure = null) => new(
    value => ModeDefinition.Parse(value, TestModes()),
    mode => { calls.Add($"switch:{mode.CommandId}"); if (failure is not null) { throw failure; } },
    enabled => { calls.Add($"oc:{enabled}"); if (failure is not null) { throw failure; } },
    enabled => { calls.Add($"fan:{enabled}"); if (failure is not null) { throw failure; } });

static void CliRejectsUnknownArgumentsWithoutRunningActions()
{
    string[][] invalid =
    [
        ["--swtich", "office"],
        ["--switch"],
        ["--switch", "office", "extra"],
        ["--oc", "maybe"],
        ["--fan-boost"],
        ["office"]
    ];
    foreach (var args in invalid)
    {
        var calls = new List<string>();
        var output = new List<string>();
        var exitCode = CommandLineInterface.Run(args, output.Add, RecordingActions(calls));
        AssertEqual(CommandLineInterface.UsageExitCode, exitCode);
        AssertEqual(0, calls.Count);
        AssertTrue(output.Contains(CommandLineInterface.Usage), $"Usage must be printed for: {string.Join(' ', args)}");
    }
}

static void CliControlCommandsReportSuccessAndFailure()
{
    var calls = new List<string>();
    var output = new List<string>();
    AssertEqual(0, CommandLineInterface.Run(["--switch", "custom:2"], output.Add, RecordingActions(calls)));
    AssertEqual(0, CommandLineInterface.Run(["--OC", "On"], output.Add, RecordingActions(calls)));
    AssertEqual(0, CommandLineInterface.Run(["--fan-boost", "off"], output.Add, RecordingActions(calls)));
    AssertEqual("switch:custom:2|oc:True|fan:False", string.Join('|', calls));
    AssertEqual("已切换：Profile 2 - 静音办公", output[0]);
    AssertEqual(3, output.Count);

    calls.Clear();
    output.Clear();
    var exitCode = CommandLineInterface.Run(
        ["--oc", "on"],
        output.Add,
        RecordingActions(calls, new InvalidOperationException("GPU OC 只能在狂暴模式下切换。")));
    AssertEqual(CommandLineInterface.FailureExitCode, exitCode);
    AssertEqual("失败：GPU OC 只能在狂暴模式下切换。", output.Single());

    output.Clear();
    exitCode = CommandLineInterface.Run(["--switch", "custom:9"], output.Add, RecordingActions(calls));
    AssertEqual(CommandLineInterface.FailureExitCode, exitCode);
    AssertTrue(output.Single().StartsWith("失败："), "Unknown profile must report a failure message.");
}

static void ModeItemsDescribeStandardAndCustomModes()
{
    var office = new ModeItemViewModel(new ModeDefinition("办公模式", "A", 0, 0), dark: false);
    AssertEqual("办公模式", office.Title);
    AssertEqual("安静 · 省电", office.Subtitle);
    AssertEqual(ModeKind.Office, office.Kind);

    var named = new ModeItemViewModel(new ModeDefinition("Profile 2 - 静音办公", "A", 3, 1), dark: false);
    AssertEqual("静音办公", named.Title);
    AssertEqual("Profile 2", named.Subtitle);

    var bare = new ModeItemViewModel(new ModeDefinition("Profile 4", "A", 3, 3), dark: false);
    AssertEqual("Profile 4", bare.Title);
    AssertEqual("自定义配置", bare.Subtitle);

    AssertEqual(ModeKind.TurboSilent, ModePalette.KindOf(new ModeDefinition("S", "A", 2, 0, 1, 0)));
    AssertEqual(ModeKind.TurboExtreme, ModePalette.KindOf(new ModeDefinition("E", "A", 2, 0, 0, 1)));
}

static PopupViewModel TestPopupViewModel(List<string> calls, bool dark = false) => new(
    TestModes(),
    dark,
    mode => calls.Add($"switch:{mode.CommandId}"),
    enabled => calls.Add($"oc:{enabled}"),
    enabled => calls.Add($"fan:{enabled}"),
    () => calls.Add("refresh"),
    () => calls.Add("open"),
    enabled => calls.Add($"startup:{enabled}"),
    () => calls.Add("exit"));

static void PopupViewModelTracksStateAndBusyOperations()
{
    var calls = new List<string>();
    var vm = TestPopupViewModel(calls);
    AssertEqual(4, vm.StandardModes.Count);
    AssertEqual(5, vm.CustomModes.Count);
    AssertEqual("正在读取状态…", vm.StatusText);

    // Turbo extreme with GPU OC on.
    vm.UpdateState(new ModeReadResult(new ModeState(2, -1, 0, 0, 1, 150, 0), null));
    AssertEqual(ModeKind.TurboExtreme, vm.ActiveMode!.Kind);
    AssertEqual("当前：狂暴 · 极速", vm.StatusText);
    AssertTrue(vm.TurboOcAvailable && vm.TurboOcOn, "OC must be available and on in turbo with +150.");
    AssertEqual(1, vm.StandardModes.Count(item => item.IsActive) + vm.CustomModes.Count(item => item.IsActive));

    // Clicking the active mode does nothing; another mode switches.
    vm.SwitchModeCommand.Execute(vm.ActiveMode);
    vm.SwitchModeCommand.Execute(vm.StandardModes[0]);
    vm.ToggleTurboOcCommand.Execute(null);
    AssertEqual("switch:office|oc:False", string.Join("|", calls));

    // While busy every control is locked and the target shows as pending.
    vm.BeginOperation("正在切换到 办公模式…", vm.StandardModes[0].Mode);
    AssertTrue(vm.IsBusy, "Must be busy.");
    AssertFalse(vm.SwitchModeCommand.CanExecute(vm.StandardModes[1]), "Switching must be locked while busy.");
    AssertFalse(vm.ToggleTurboOcCommand.CanExecute(null), "OC must be locked while busy.");
    AssertFalse(vm.ToggleFanBoostCommand.CanExecute(null), "Fan boost must be locked while busy.");
    AssertTrue(vm.StandardModes[0].IsPending, "Target mode must be pending.");
    AssertEqual("正在切换到 办公模式…", vm.StatusText);
    vm.EndOperation();
    AssertFalse(vm.IsBusy, "Must leave busy state.");
    AssertFalse(vm.StandardModes[0].IsPending, "Pending must clear.");

    // Outside turbo, OC is unavailable; custom status names the profile.
    vm.UpdateState(new ModeReadResult(new ModeState(3, 1, 0, -1, -1, 150, 1), null));
    AssertFalse(vm.TurboOcAvailable, "OC must be unavailable outside turbo.");
    AssertFalse(vm.TurboOcOn, "OC must read as off outside turbo.");
    AssertTrue(vm.FanBoostOn, "Fan boost state must be shown.");
    AssertEqual("当前：Profile 2 · 静音办公", vm.StatusText);
}

static void PopupViewModelReportsReadErrors()
{
    var vm = TestPopupViewModel(new List<string>());
    var error = new ModeStateError(ModeStateErrorKind.NotFound, "missing");
    vm.UpdateState(new ModeReadResult(null, error));
    AssertEqual(error.UserMessage, vm.StatusText);
    AssertTrue(vm.ActiveMode is null, "No mode may be active without state.");
    AssertFalse(vm.TurboOcAvailable, "OC must be unavailable without state.");
}

static void ModePaletteKeepsTextContrastInBothThemes()
{
    foreach (var dark in new[] { false, true })
    {
        var card = dark ? Color.FromArgb(0x2D, 0x2D, 0x2D) : Color.FromArgb(0xFB, 0xFB, 0xFB);
        foreach (var kind in new[] { ModeKind.Office, ModeKind.Gaming, ModeKind.TurboSilent, ModeKind.TurboExtreme, ModeKind.Custom })
        {
            var accent = ToDrawing(ModePalette.Accent(kind, dark));
            var onAccent = ToDrawing(ModePalette.OnAccent(dark));
            AssertTrue(ContrastRatio(onAccent, accent) >= 4.5, $"{kind} dark={dark}: text on accent below 4.5:1.");
            AssertTrue(ContrastRatio(accent, card) >= 4.5, $"{kind} dark={dark}: accent on card below 4.5:1.");
        }
    }
}

static Color ToDrawing(System.Windows.Media.Color color) => Color.FromArgb(color.A, color.R, color.G, color.B);

static double ContrastRatio(Color foreground, Color background)
{
    static double Channel(byte value)
    {
        var channel = value / 255.0;
        return channel <= 0.03928 ? channel / 12.92 : Math.Pow((channel + 0.055) / 1.055, 2.4);
    }
    static double Luminance(Color color) =>
        0.2126 * Channel(color.R) + 0.7152 * Channel(color.G) + 0.0722 * Channel(color.B);
    var first = Luminance(foreground);
    var second = Luminance(background);
    return (Math.Max(first, second) + 0.05) / (Math.Min(first, second) + 0.05);
}

static void WpfPopupRendersEveryModeInLightAndDark()
{
    var directory = Path.Combine(AppContext.BaseDirectory, "test-data", "popup-render");
    UiThread.Run(() => RenderPopupScreenshots(directory, useLiveState: false));
    foreach (var name in new[] { "popup-light.png", "popup-dark.png" })
    {
        var file = new FileInfo(Path.Combine(directory, name));
        AssertTrue(file.Exists && file.Length > 10_000, $"{name} must be rendered.");
    }
}

static void RenderPopupScreenshots(string directory, bool useLiveState)
{
    Directory.CreateDirectory(directory);
    var modes = useLiveState
        ? ModeDefinition.Load(
            Path.Combine(Environment.CurrentDirectory, "ModeTray", "profiles.json"),
            ControlCenterPaths.CustomProfiles(),
            ControlCenterProfileNames.Load())
        : TestModes();
    ModeReadResult? liveState = useLiveState ? ModeState.Read() : null;
    foreach (var dark in new[] { false, true })
    {
        var application = UiBootstrap.CreateApplication();
#pragma warning disable WPF0001
        application.ThemeMode = dark ? System.Windows.ThemeMode.Dark : System.Windows.ThemeMode.Light;
#pragma warning restore WPF0001
        var vm = new PopupViewModel(modes, dark, _ => { }, _ => { }, _ => { }, () => { }, () => { }, _ => { }, () => { });
        // Show the same saved offset in Turbo and in a custom profile.
        vm.UpdateState(liveState ?? new ModeReadResult(
            dark ? new ModeState(2, -1, 0, 0, 1, 150, 0) : new ModeState(3, 2, 0, -1, -1, 150, 0), null));
        var window = new ModePopupWindow(vm) { Left = -32000, Top = -32000, ShowActivated = false };
        window.Show();
        window.UpdateLayout();
        AssertEqual(modes.Count, CountModeButtons(window));
        var root = (System.Windows.FrameworkElement)window.Content;
        var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(window);
        var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(
            (int)Math.Ceiling(root.ActualWidth * dpi.DpiScaleX),
            (int)Math.Ceiling(root.ActualHeight * dpi.DpiScaleY),
            dpi.PixelsPerInchX,
            dpi.PixelsPerInchY,
            System.Windows.Media.PixelFormats.Pbgra32);
        bitmap.Render(root);
        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
        var path = Path.Combine(directory, dark ? "popup-dark.png" : "popup-light.png");
        using (var stream = File.Create(path))
        {
            encoder.Save(stream);
        }
        window.CloseForExit();
        Console.WriteLine($"Rendered {bitmap.PixelWidth}x{bitmap.PixelHeight} to {path}");

        var settings = new SettingsWindow(vm) { Left = -32000, Top = -32000, ShowActivated = false };
        settings.Show();
        settings.UpdateLayout();
        SaveVisual((System.Windows.FrameworkElement)System.Windows.Media.VisualTreeHelper.GetChild(settings, 0), Path.Combine(directory, dark ? "settings-dark.png" : "settings-light.png"));
        settings.Close();
    }
}

static void SaveVisual(System.Windows.FrameworkElement root, string path)
{
    var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(root);
    var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(
        (int)Math.Ceiling(root.ActualWidth * dpi.DpiScaleX),
        (int)Math.Ceiling(root.ActualHeight * dpi.DpiScaleY),
        dpi.PixelsPerInchX,
        dpi.PixelsPerInchY,
        System.Windows.Media.PixelFormats.Pbgra32);
    var background = new System.Windows.Media.DrawingVisual();
    using (var context = background.RenderOpen())
    {
        var brush = (System.Windows.Media.Brush)root.FindResource("SolidBackgroundFillColorBaseBrush");
        context.DrawRectangle(brush, null, new System.Windows.Rect(0, 0, root.ActualWidth, root.ActualHeight));
    }
    bitmap.Render(background);
    bitmap.Render(root);
    var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
    encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
    using var stream = File.Create(path);
    encoder.Save(stream);
}

static int CountModeButtons(System.Windows.DependencyObject root)
{
    var count = 0;
    for (var i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(root); i++)
    {
        var child = System.Windows.Media.VisualTreeHelper.GetChild(root, i);
        if (child is System.Windows.Controls.Button { DataContext: ModeItemViewModel })
        {
            count++;
        }
        count += CountModeButtons(child);
    }
    return count;
}

static void ToastDoesNotCoverTheOpenPopup()
{
    var work = new Rectangle(0, 0, 1920, 1040);
    var toast = new Size(340, 80);

    // No popup: bottom-right corner as before.
    AssertEqual(new Point(1562, 942), PopupPlacement.ToastPosition(work, toast, null, 18));

    // Popup docked at the bottom-right: toast moves to its left, bottom-aligned.
    var popup = new Rectangle(1540, 290, 372, 742);
    var beside = PopupPlacement.ToastPosition(work, toast, popup, 18);
    AssertFalse(new Rectangle(beside, toast).IntersectsWith(popup), "Toast must not overlap the popup.");
    // Bottom-aligned with the popup, clamped to the working area margin.
    AssertEqual(new Point(1540 - 340 - 9, 1040 - 80 - 9), beside);

    // No room on the left (narrow screen): toast goes above the popup.
    var narrow = new Rectangle(0, 0, 500, 1040);
    var tall = new Rectangle(100, 400, 372, 600);
    var above = PopupPlacement.ToastPosition(narrow, toast, tall, 18);
    AssertFalse(new Rectangle(above, toast).IntersectsWith(tall), "Toast must not overlap the popup.");
    AssertTrue(above.Y + toast.Height <= tall.Top, "Toast must sit above the popup.");
}

static void AppSettingsClampAndRoundTripPopupScale()
{
    AssertEqual(0.8, AppSettings.ClampScale(0.1));
    AssertEqual(1.3, AppSettings.ClampScale(9));
    AssertEqual(1.0, AppSettings.ClampScale(double.NaN));
    AssertEqual(1.15, AppSettings.ClampScale(1.149));

    var directory = CreateTestDirectory();
    try
    {
        var path = Path.Combine(directory.FullName, "nested", "settings.json");
        AssertEqual(1.0, AppSettings.Load(path).PopupScale);
        AssertTrue(new AppSettings { PopupScale = 1.2 }.Save(path), "Save must succeed.");
        AssertEqual(1.2, AppSettings.Load(path).PopupScale);

        File.WriteAllText(path, "{\"PopupScale\": 5}");
        AssertEqual(1.3, AppSettings.Load(path).PopupScale);
        File.WriteAllText(path, "not json");
        AssertEqual(1.0, AppSettings.Load(path).PopupScale);
    }
    finally { directory.Delete(recursive: true); }
}

static void PopupScaleSettingDrivesViewModelAndWindowWidth()
{
    var opened = 0;
    var vm = new PopupViewModel(TestModes(), false, _ => { }, _ => { }, _ => { }, () => { }, () => { }, _ => { }, () => { }, () => opened++);
    AssertEqual("100%", vm.PopupScalePercent);
    vm.PopupScale = 1.25;
    AssertEqual("125%", vm.PopupScalePercent);
    vm.PopupScale = 3;
    AssertEqual(1.3, vm.PopupScale);
    vm.ResetPopupScaleCommand.Execute(null);
    AssertEqual(1.0, vm.PopupScale);
    vm.OpenSettingsCommand.Execute(null);
    AssertEqual(1, opened);

    UiThread.Run(() =>
    {
        UiBootstrap.CreateApplication();
        var window = new ModePopupWindow(vm) { Left = -32000, Top = -32000, ShowActivated = false };
        window.Show();
        try
        {
            // WPF caps the native window at the desktop height (768 px on hosted runners).
            // Measure the full layout separately from the scrollable viewport.
            (double Width, double Height) MeasurePanel(double scale)
            {
                window.ApplyScale(scale);
                window.UpdateLayout();
                var root = (System.Windows.FrameworkElement)window.Content;
                root.Measure(new System.Windows.Size(window.ActualWidth, double.PositiveInfinity));
                return (window.ActualWidth, root.DesiredSize.Height);
            }

            var small = MeasurePanel(0.8);
            var large = MeasurePanel(1.3);
            AssertTrue(Math.Abs(small.Width - 298) <= 1, $"80% width should be ~298, was {small.Width}.");
            AssertTrue(Math.Abs(large.Width - 484) <= 1, $"130% width should be ~484, was {large.Width}.");
            AssertTrue(large.Height > small.Height * 1.5, $"Panel heights were {small.Height} and {large.Height}.");

            window.MaxHeight = 500;
            window.UpdateLayout();
            var body = (System.Windows.Controls.ScrollViewer)window.FindName("Body");
            AssertTrue(window.ActualHeight <= 501 && body.ScrollableHeight > 0,
                "The mode list must scroll when the scaled panel exceeds the available height.");
        }
        finally
        {
            window.CloseForExit();
        }
    });
}

static void HeaderLogoFollowsTheCurrentModeColor()
{
    var vm = TestPopupViewModel(new List<string>(), dark: true);
    AssertTrue(ReferenceEquals(ModePalette.BrandGradient, vm.LogoFill), "Unknown mode must use the brand gradient.");
    vm.UpdateState(new ModeReadResult(new ModeState(1, -1, 0, -1, -1, 0, 0), null));
    var fill = (System.Windows.Media.SolidColorBrush)vm.LogoFill;
    // Same deeper tone the tray icon uses, regardless of app theme.
    AssertEqual(ModePalette.Accent(ModeKind.Gaming, dark: false), fill.Color);
}

static void PopupEntranceSlidesInFromTheTaskbarEdge()
{
    var monitor = new Rectangle(0, 0, 1920, 1080);
    AssertEqual(TaskbarEdge.Bottom, PopupPlacement.TaskbarEdgeOf(monitor, new Rectangle(0, 0, 1920, 1032)));
    AssertEqual(TaskbarEdge.Top, PopupPlacement.TaskbarEdgeOf(monitor, new Rectangle(0, 48, 1920, 1032)));
    AssertEqual(TaskbarEdge.Left, PopupPlacement.TaskbarEdgeOf(monitor, new Rectangle(64, 0, 1856, 1080)));
    AssertEqual(TaskbarEdge.Right, PopupPlacement.TaskbarEdgeOf(monitor, new Rectangle(0, 0, 1856, 1080)));
    AssertEqual(TaskbarEdge.Bottom, PopupPlacement.TaskbarEdgeOf(monitor, monitor));

    // The panel starts displaced towards the taskbar and settles at its resting place.
    AssertTrue(PopupAnimation.StartOffset(TaskbarEdge.Bottom).Y > 0, "Bottom taskbar: slide up from below.");
    AssertTrue(PopupAnimation.StartOffset(TaskbarEdge.Top).Y < 0, "Top taskbar: slide down from above.");
    AssertTrue(PopupAnimation.StartOffset(TaskbarEdge.Left).X < 0, "Left taskbar: slide in from the left.");
    AssertTrue(PopupAnimation.StartOffset(TaskbarEdge.Right).X > 0, "Right taskbar: slide in from the right.");
    AssertTrue(PopupAnimation.SlideDuration <= TimeSpan.FromMilliseconds(300), "Entrance must stay snappy.");

    // Run the real animation and check it settles fully visible at the resting place.
    UiThread.Run(() =>
    {
        UiBootstrap.CreateApplication();
        var vm = TestPopupViewModel(new List<string>());
        var window = new ModePopupWindow(vm) { Left = -32000, Top = -32000, ShowActivated = false, Opacity = 0 };
        window.Show();
        window.Left = -15000;
        window.Top = -15000;
        var settled = false;
        PopupAnimation.PlayEntrance(window, TaskbarEdge.Bottom, -14000, -14500, () => settled = true);
        var frame = new System.Windows.Threading.DispatcherFrame();
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
        timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
        timer.Start();
        System.Windows.Threading.Dispatcher.PushFrame(frame);
        AssertTrue(settled, "Entrance must complete.");
        AssertEqual(1.0, window.Opacity);
        AssertEqual(-14000.0, window.Left);
        AssertEqual(-14500.0, window.Top);
        AssertFalse(PopupAnimation.IsRunning(window), "Animated values must be released.");
        window.CloseForExit();
    });
}

static bool WaitForFile(string path, int timeoutMs)
{
    var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
    while (DateTime.UtcNow < deadline)
    {
        if (File.Exists(path)) { return true; }
        Thread.Sleep(25);
    }
    return File.Exists(path);
}

static int RunLockWorker(string path, string mutexName, string gatePath)
{
    File.WriteAllText($"{path}.ready.{Environment.ProcessId}", "ready");
    if (!WaitForFile(gatePath, 5000)) { throw new TimeoutException("Start gate timed out."); }
    using var lease = ControlOperationLock.Enter(mutexName);
    var processId = Environment.ProcessId;
    File.AppendAllText(path, $"{processId},enter,{DateTime.UtcNow.Ticks}\n");
    Thread.Sleep(400);
    File.AppendAllText(path, $"{processId},exit,{DateTime.UtcNow.Ticks}\n");
    return 0;
}

static IReadOnlyList<ModeDefinition> TestModes() =>
[
    new("办公模式", "OPERATING_OFFICE_MODE", 0, 0),
    new("游戏模式", "OPERATING_GAMING_MODE", 1, 0),
    new("狂暴 · 静技", "OPERATING_TURBO_MODE", 2, 0, 1, 0),
    new("狂暴 · 极速", "OPERATING_TURBO_MODE", 2, 0, 0, 1),
    new("Profile 1 - 静音均衡", "OPERATING_CUSTOM_MODE", 3, 0),
    new("Profile 2 - 静音办公", "OPERATING_CUSTOM_MODE", 3, 1),
    new("Profile 3 - 静音游戏", "OPERATING_CUSTOM_MODE", 3, 2),
    new("Profile 4 - 视频剪辑", "OPERATING_CUSTOM_MODE", 3, 3),
    new("Profile 5 - 高性能游戏", "OPERATING_CUSTOM_MODE", 3, 4)
];

static DirectoryInfo CreateTestDirectory() => Directory.CreateDirectory(Path.Combine(
    AppContext.BaseDirectory,
    "test-data",
    Guid.NewGuid().ToString("N")));

static void WriteMainState(string path, int operatingMode = 3) => File.WriteAllText(
    path,
    $"{{\"OperatingMode\":{operatingMode},\"CustomProfileIndex\":1,\"TurboProfileIndex\":0,\"TurboGPUOCOffset\":150,\"FanBoostEnable\":0}}");

static void AssertTrue(bool value, string message)
{
    if (!value) { throw new InvalidOperationException(message); }
}

static void AssertFalse(bool value, string message) => AssertTrue(!value, message);

static void AssertEqual<T>(T expected, T actual)
{
    if (!EqualityComparer<T>.Default.Equals(expected, actual))
    {
        throw new InvalidOperationException($"Expected <{expected}>, actual <{actual}>.");
    }
}

/// <summary>One long-lived STA thread that owns the WPF Application for all UI tests.</summary>
static class UiThread
{
    private static System.Windows.Threading.Dispatcher? dispatcher;

    public static void Run(Action action)
    {
        if (dispatcher is null)
        {
            using var ready = new ManualResetEventSlim();
            var thread = new Thread(() =>
            {
                dispatcher = System.Windows.Threading.Dispatcher.CurrentDispatcher;
                ready.Set();
                System.Windows.Threading.Dispatcher.Run();
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.IsBackground = true;
            thread.Start();
            ready.Wait();
        }

        dispatcher!.Invoke(action);
    }

    public static void Shutdown() => dispatcher?.InvokeShutdown();
}
