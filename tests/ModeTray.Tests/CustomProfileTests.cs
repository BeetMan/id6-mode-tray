using System.Text;
using System.Text.Json;
using ID6ModeTray;

/// <summary>Custom-profile editor tests. No MQTT or hardware: the bridge is a fake.</summary>
internal static class CustomProfileTests
{
    public static IEnumerable<(string Name, Action Body)> All =>
    [
        ("Custom profile: Fan/Status parses strings, nulls and booleans", ParsesFanStatus),
        ("Custom profile: ranges clamp and snap to step", RangesClampAndSnap),
        ("Custom profile: limits come from Fan/Status", LimitsComeFromFanStatus),
        ("Custom profile: PL1 never exceeds PL2", Pl1NeverExceedsPl2),
        ("Custom profile: dependent values need their switch", DependentValuesNeedSwitch),
        ("Custom profile: TGP and Dynamic Boost hidden while overclocking", GpuFieldsHiddenWhileOverclocking),
        ("Custom profile: payload is one string field", PayloadIsOneStringField),
        ("Custom profile: gate accepts only the active target profile", GateAcceptsOnlyActiveTarget),
        ("Custom profile: gate cross-checks a null OperatingMode", GateCrossChecksNullOperatingMode),
        ("Custom profile: verify reports wrong and unexpected values", VerifyReportsMismatches),
        ("Custom profile: editor refuses to write outside the target", EditorRefusesOutsideTarget),
        ("Custom profile: editor writes, clamps and verifies", EditorWritesClampsAndVerifies),
        ("Custom profile: editor reports a mismatch after retries", EditorReportsMismatchAfterRetries),
        ("Custom profile: editor skips unchanged values", EditorSkipsUnchangedValues),
        ("Custom profile CLI: status is read-only", CliStatusIsReadOnly),
        ("Custom profile CLI: set writes and verifies", CliSetWritesAndVerifies),
        ("Custom profile CLI: set refuses outside the target", CliSetRefusesOutsideTarget),
        ("Custom profile CLI: bad arguments never open the bridge", CliBadArgumentsNeverOpenBridge),
        ("Custom editor UI: loads and enables only the active profile", EditorUiLoadsActiveProfile),
        ("Custom editor UI: locked profile sends nothing", EditorUiLockedProfileSendsNothing),
        ("Custom editor UI: slider commit clamps and snaps back", EditorUiSliderCommitClamps),
        ("Custom editor UI: switch unlocks its slider", EditorUiSwitchUnlocksSlider),
        ("Custom editor UI: switching profile needs confirmation", EditorUiSwitchNeedsConfirmation),
        ("Custom editor UI: mismatch is shown as a warning", EditorUiMismatchIsWarning),
        ("Custom profile: switch waits for Fan/Status to catch up", SwitchWaitsForFanStatus),
        ("Custom profile v2: PL4 is doubled for display and halved on the wire", Pl4DoubledAndHalved),
        ("Custom profile v2: PL4 never drops below PL2", Pl4NeverBelowPl2),
        ("Custom profile v2: TCC is a temperature on screen and an offset on the wire", TccConversion),
        ("Custom profile v2: GPU overclock needs support and the OC switch", OverclockRules),
        ("Custom profile v2: fan curve keeps upper levels and stays monotonic", FanCurveRulesBehave),
        ("Custom profile v2: fan payloads match the vendor shape", FanPayloadShapes),
        ("Custom profile v2: editor writes and verifies a fan curve", EditorWritesFanCurve),
        ("Custom profile v2: editor refuses a fan table of another profile", EditorRefusesForeignFanTable),
        ("Custom profile v2: editor restore sends both resets in order", EditorRestoreSendsBothResets),
        ("Custom editor UI v2: overclock switch asks before enabling", EditorUiOverclockAsks),
        ("Custom editor UI v2: fan curve drag pushes neighbours and commits", EditorUiFanCurveCommit),
        ("Profile names survive a locked Control Center settings file", ProfileNamesSurviveLockedSettings),
        ("Custom profile v2: restore saves a backup and undo writes it back", RestoreBackupAndUndo),
        ("Custom editor UI v2: undo restore button after restoring", EditorUiUndoRestore),
        ("Custom editor UI: window renders bound controls", EditorUiWindowRenders)
    ];

    private static Dictionary<string, string?> BaseStatus() => new()
    {
        ["OperatingMode"] = "3",
        ["CustomProfileIndex"] = "2",
        ["ProfileName"] = "Mode4_Profile3",
        ["OverClockingSwitch"] = "0",
        ["CPU_PL1"] = "100",
        ["CPU_PL1Minimum"] = "10",
        ["CPU_PL1Maximum"] = "145",
        ["CPU_PL2"] = "120",
        ["CPU_PL2Minimum"] = "10",
        ["CPU_PL2Maximum"] = "145",
        ["GPU_ConfigurableTGPTarget"] = "115",
        ["GPU_ConfigurableTGPMinimum"] = "65",
        ["GPU_ConfigurableTGPMaximum"] = "115",
        ["GPU_DynamicBoostSwitch"] = "1",
        ["GPU_DynamicBoost"] = "25",
        ["GPU_DynamicBoostMinimum"] = "5",
        ["GPU_DynamicBoostMaximum"] = "25",
        ["FAN_FanSwitchSpeedEnabled"] = "0",
        ["FAN_FanSwitchSpeed"] = "300",
        ["FAN_TableName"] = "M4T3",
        ["CPU_PL4"] = "145",
        ["CPU_PL4Minimum"] = "10",
        ["CPU_PL4Maximum"] = "145",
        ["CPU_PL4_Double_Flag"] = "1",
        ["TjMax"] = "105",
        ["CPU_TccOffsetSwitch"] = "0",
        ["CPU_TccOffset"] = "15",
        ["IsAMDPlatform"] = "false",
        ["OcSupport"] = "true",
        ["GPU_CoreClockOffsetOC"] = "0",
        ["GPU_CoreClockOffsetMinimum"] = "0",
        ["GPU_CoreClockOffsetMaximum"] = "250",
        ["GPU_MemoryClockOffsetOC"] = "0",
        ["GPU_MemoryClockOffsetMinimum"] = "-1000",
        ["GPU_MemoryClockOffsetMaximum"] = "1000"
    };

    private static FanStatusSnapshot Status(Action<Dictionary<string, string?>>? change = null)
    {
        var values = BaseStatus();
        change?.Invoke(values);
        return FanStatusSnapshot.FromValues(values);
    }

    private static void ParsesFanStatus()
    {
        var status = FanStatusSnapshot.Parse(
            "{\"IsAC\":true,\"OperatingMode\":null,\"CustomProfileIndex\":\"1\",\"CPU_PL1\":\"45\",\"GameWhitelistSwitch\":0}");
        AssertEqual<int?>(null, status.OperatingMode);
        AssertEqual<int?>(1, status.CustomProfileIndex);
        AssertEqual<int?>(45, CustomProfileRules.CurrentValue(status, CustomProfileField.Pl1));
        AssertEqual("true", status.Get("IsAC"));
        AssertEqual<int?>(0, status.GetInt("GameWhitelistSwitch"));
        AssertThrows<JsonException>(() => FanStatusSnapshot.Parse("not json"));
    }

    private static void RangesClampAndSnap()
    {
        var fan = CustomProfileFields.FanSwitchSpeedRange;
        AssertEqual(100, fan.Clamp(0));
        AssertEqual(100, fan.Clamp(149));
        AssertEqual(200, fan.Clamp(150));
        AssertEqual(12700, fan.Clamp(99999));
        AssertEqual(1500, fan.Clamp(1500));
        AssertEqual(10, new ValueRange(10, 145).Clamp(-5));
        AssertEqual(145, new ValueRange(10, 145).Clamp(1000));
        // Maximum off the step grid snaps down, never above Maximum.
        AssertEqual(110, new ValueRange(10, 115, 50).Clamp(115));
    }

    private static void LimitsComeFromFanStatus()
    {
        var narrow = Status(v =>
        {
            v["GPU_ConfigurableTGPMinimum"] = "80";
            v["GPU_ConfigurableTGPMaximum"] = "90";
        });
        var tgp = CustomProfileRules.Normalize(narrow, CustomProfileField.GpuTgp, 115);
        AssertEqual(90, tgp.Value);
        AssertTrue(tgp.WasAdjusted, "Clamped value must say it was adjusted.");
        AssertEqual(80, CustomProfileRules.Normalize(narrow, CustomProfileField.GpuTgp, 10).Value);

        var low = CustomProfileRules.Normalize(Status(), CustomProfileField.GpuDynamicBoost, 1);
        AssertEqual(5, low.Value);

        var missing = Status(v => v.Remove("CPU_PL1Maximum"));
        AssertFalse(CustomProfileRules.IsAvailable(missing, CustomProfileField.Pl1), "No limits, no edit.");
        AssertThrows<InvalidOperationException>(
            () => CustomProfileRules.Normalize(missing, CustomProfileField.Pl1, 50));

        var emptyTgp = Status(v => v["GPU_ConfigurableTGPMinimum"] = "115");
        AssertFalse(CustomProfileRules.IsAvailable(emptyTgp, CustomProfileField.GpuTgp), "Empty TGP range is hidden.");

        var fan = CustomProfileRules.Normalize(
            Status(v => v["FAN_FanSwitchSpeedEnabled"] = "1"), CustomProfileField.FanSwitchSpeed, 1234);
        AssertEqual(1200, fan.Value);
    }

    private static void Pl1NeverExceedsPl2()
    {
        var status = Status(); // PL1 100, PL2 120
        var pl1 = CustomProfileRules.Normalize(status, CustomProfileField.Pl1, 130);
        AssertEqual(120, pl1.Value);
        AssertTrue(pl1.Adjustment!.Contains("PL2"), "PL1 adjustment must name PL2.");
        AssertEqual(110, CustomProfileRules.Normalize(status, CustomProfileField.Pl1, 110).Value);

        var pl2 = CustomProfileRules.Normalize(status, CustomProfileField.Pl2, 90);
        AssertEqual(100, pl2.Value);
        AssertEqual(140, CustomProfileRules.Normalize(status, CustomProfileField.Pl2, 140).Value);
        AssertEqual(100, CustomProfileRules.Normalize(status, CustomProfileField.Pl1, 100).Value);
    }

    private static void DependentValuesNeedSwitch()
    {
        AssertThrows<InvalidOperationException>(
            () => CustomProfileRules.Normalize(Status(), CustomProfileField.FanSwitchSpeed, 500));
        AssertThrows<InvalidOperationException>(() => CustomProfileRules.Normalize(
            Status(v => v["GPU_DynamicBoostSwitch"] = "0"), CustomProfileField.GpuDynamicBoost, 10));
        AssertEqual(1, CustomProfileRules.Normalize(Status(), CustomProfileField.FanSwitchSpeedEnabled, 7).Value);
        AssertEqual(0, CustomProfileRules.Normalize(Status(), CustomProfileField.GpuDynamicBoostSwitch, -1).Value);
    }

    private static void GpuFieldsHiddenWhileOverclocking()
    {
        var oc = Status(v => v["OverClockingSwitch"] = "1");
        AssertFalse(CustomProfileRules.IsAvailable(oc, CustomProfileField.GpuTgp), "TGP hidden while OC.");
        AssertFalse(CustomProfileRules.IsAvailable(oc, CustomProfileField.GpuDynamicBoost), "DB hidden while OC.");
        AssertFalse(CustomProfileRules.IsAvailable(oc, CustomProfileField.GpuDynamicBoostSwitch), "DB switch hidden while OC.");
        AssertTrue(CustomProfileRules.IsAvailable(oc, CustomProfileField.Pl1), "PL1 unaffected by OC.");
    }

    private static void PayloadIsOneStringField()
    {
        AssertEqual(
            "{\"Action\":\"SET_OPERATING_MODE_DETAIL\",\"PL1\":\"105\"}",
            Encoding.UTF8.GetString(CustomProfileRules.BuildPayload(CustomProfileField.Pl1, 105)));
        var expected = new Dictionary<CustomProfileField, string>
        {
            [CustomProfileField.Pl1] = "PL1",
            [CustomProfileField.Pl2] = "PL2",
            [CustomProfileField.Pl4] = "PL4",
            [CustomProfileField.TccSwitch] = "CpuTccOffsetSwitch",
            [CustomProfileField.Tcc] = "CpuTccOffset",
            [CustomProfileField.HwOcSwitch] = "OverClockingSwitch",
            [CustomProfileField.GpuCoreOffset] = "GpuCoreClockOffsetOC",
            [CustomProfileField.GpuMemoryOffset] = "GpuMemoryClockOffsetOC",
            [CustomProfileField.GpuTgp] = "GpuConfigurableTGPTarget",
            [CustomProfileField.GpuDynamicBoostSwitch] = "GpuDynamicBoostSwitch",
            [CustomProfileField.GpuDynamicBoost] = "GpuDynamicBoost",
            [CustomProfileField.FanSwitchSpeedEnabled] = "FanSwitchSpeedEnabled",
            [CustomProfileField.FanSwitchSpeed] = "FanSwitchSpeed"
        };
        AssertEqual(expected.Count, Enum.GetValues<CustomProfileField>().Length);
        foreach (var (field, wireName) in expected)
        {
            using var document = JsonDocument.Parse(CustomProfileRules.BuildPayload(field, 1));
            var properties = document.RootElement.EnumerateObject().ToList();
            AssertEqual(2, properties.Count);
            AssertEqual("Action", properties[0].Name);
            AssertEqual("SET_OPERATING_MODE_DETAIL", properties[0].Value.GetString());
            AssertEqual(wireName, properties[1].Name);
            if (field == CustomProfileField.Tcc)
            {
                // The vendor UI sends the TCC offset as a JSON number, everything else as a string.
                AssertEqual(JsonValueKind.Number, properties[1].Value.ValueKind);
                AssertEqual(1, properties[1].Value.GetInt32());
            }
            else
            {
                AssertEqual(JsonValueKind.String, properties[1].Value.ValueKind);
                AssertEqual("1", properties[1].Value.GetString());
            }
        }
    }

    private static void GateAcceptsOnlyActiveTarget()
    {
        AssertEqual(CustomProfileGateStatus.Ready, CustomProfileRules.CheckGate(Status(), 2, null, null).Status);
        AssertEqual(CustomProfileGateStatus.WrongProfile, CustomProfileRules.CheckGate(Status(), 1, null, null).Status);
        foreach (var mode in new[] { "0", "1", "2" })
        {
            AssertEqual(
                CustomProfileGateStatus.NotCustomMode,
                CustomProfileRules.CheckGate(Status(v => v["OperatingMode"] = mode), 2, 3, MainState(3, 2)).Status);
        }

        var nameMismatch = Status(v => v["ProfileName"] = "Mode4_Profile2");
        AssertEqual(CustomProfileGateStatus.WrongProfile, CustomProfileRules.CheckGate(nameMismatch, 2, null, null).Status);
        var noIndex = Status(v => v.Remove("CustomProfileIndex"));
        AssertEqual(CustomProfileGateStatus.Unknown, CustomProfileRules.CheckGate(noIndex, 2, null, null).Status);
    }

    private static void GateCrossChecksNullOperatingMode()
    {
        var nullMode = Status(v => v["OperatingMode"] = null);
        AssertEqual(CustomProfileGateStatus.Unknown, CustomProfileRules.CheckGate(nullMode, 2, null, null).Status);
        AssertEqual(CustomProfileGateStatus.Ready, CustomProfileRules.CheckGate(nullMode, 2, 3, null).Status);
        AssertEqual(CustomProfileGateStatus.Ready, CustomProfileRules.CheckGate(nullMode, 2, null, MainState(3, 2)).Status);
        AssertEqual(CustomProfileGateStatus.NotCustomMode, CustomProfileRules.CheckGate(nullMode, 2, 0, null).Status);
        AssertEqual(CustomProfileGateStatus.NotCustomMode, CustomProfileRules.CheckGate(nullMode, 2, 3, MainState(1, 2)).Status);
        AssertEqual(CustomProfileGateStatus.Unknown, CustomProfileRules.CheckGate(nullMode, 2, 3, MainState(3, 1)).Status);
    }

    private static void VerifyReportsMismatches()
    {
        var before = Status();
        AssertEqual(0, CustomProfileRules.Verify(before, Status(v => v["CPU_PL1"] = "105"), CustomProfileField.Pl1, 105).Count);

        var notApplied = CustomProfileRules.Verify(before, before, CustomProfileField.Pl1, 105);
        AssertEqual(1, notApplied.Count);
        AssertFalse(notApplied[0].Unexpected, "Written field mismatch is not 'unexpected'.");
        AssertEqual("100", notApplied[0].Actual);

        var sideEffect = CustomProfileRules.Verify(
            before,
            Status(v => { v["CPU_PL1"] = "105"; v["GPU_DynamicBoost"] = "20"; }),
            CustomProfileField.Pl1,
            105);
        AssertEqual(CustomProfileField.GpuDynamicBoost, sideEffect.Single().Field);
        AssertTrue(sideEffect[0].Unexpected, "Other field change is unexpected.");
    }

    private static void EditorRefusesOutsideTarget()
    {
        var bridge = new FakeBridge(Status(v => v["OperatingMode"] = "1"));
        var editor = bridge.CreateEditor();
        var error = AssertThrows<CustomProfileGateException>(() => editor.Apply(2, CustomProfileField.Pl1, 105));
        AssertEqual(CustomProfileGateStatus.NotCustomMode, error.Gate.Status);
        AssertEqual(0, bridge.Published.Count);

        bridge = new FakeBridge(Status());
        AssertThrows<CustomProfileGateException>(() => bridge.CreateEditor().Apply(0, CustomProfileField.Pl1, 50));
        AssertEqual(0, bridge.Published.Count);

        bridge = new FakeBridge(Status(v => v["OperatingMode"] = null)) { MainOption = MainState(3, 1) };
        AssertThrows<CustomProfileGateException>(() => bridge.CreateEditor().Apply(2, CustomProfileField.Pl1, 50));
        AssertEqual(0, bridge.Published.Count);
        AssertEqual(1, bridge.LocksTaken);
    }

    private static void EditorWritesClampsAndVerifies()
    {
        var bridge = new FakeBridge(Status());
        bridge.OnPublish = (values, field, value) => values[field] = value;
        var result = bridge.CreateEditor().Apply(2, CustomProfileField.Pl2, 999);

        AssertEqual("{\"Action\":\"SET_OPERATING_MODE_DETAIL\",\"PL2\":\"145\"}", bridge.Published.Single());
        AssertTrue(result.Sent, "Value must be sent.");
        AssertTrue(result.Value.WasAdjusted, "999 W must be clamped.");
        AssertTrue(result.Verified, "Post-write GETSTATUS should match.");
        AssertEqual<int?>(145, result.After.Value(CustomProfileField.Pl2));
        AssertEqual(2, bridge.StatusRequests);
        AssertTrue(bridge.Disposed, "Channel must be closed.");
    }

    private static void EditorReportsMismatchAfterRetries()
    {
        var bridge = new FakeBridge(Status());
        var result = bridge.CreateEditor().Apply(2, CustomProfileField.GpuTgp, 90);
        AssertEqual(1, bridge.Published.Count);
        AssertFalse(result.Verified, "Service ignored the write.");
        AssertEqual(CustomProfileField.GpuTgp, result.Mismatches.Single().Field);
        AssertEqual(6, bridge.StatusRequests);
    }

    private static void EditorSkipsUnchangedValues()
    {
        var bridge = new FakeBridge(Status());
        var result = bridge.CreateEditor().Apply(2, CustomProfileField.Pl1, 100);
        AssertFalse(result.Sent, "Unchanged value must not be sent.");
        AssertEqual(0, bridge.Published.Count);
    }

    private static ControlActions CliActions(Func<CustomProfileEditor> createEditor) => new(
        _ => throw new InvalidOperationException("Not used."),
        _ => throw new InvalidOperationException("Not used."),
        _ => throw new InvalidOperationException("Not used."),
        _ => throw new InvalidOperationException("Not used."),
        createEditor);

    private static void CliStatusIsReadOnly()
    {
        var bridge = new FakeBridge(Status());
        var output = new List<string>();
        AssertEqual(0, CommandLineInterface.Run(["--custom-status", "3"], output.Add, CliActions(bridge.CreateEditor)));
        AssertEqual(0, bridge.Published.Count);
        AssertTrue(output[0].Contains("可以编辑"), output[0]);
        AssertTrue(output[1].Contains("OverClockingSwitch=0"), output[1]);
        AssertTrue(output.Any(line => line.StartsWith("pl1") && line.Contains("100 W") && line.Contains("10–145")), "PL1 line.");
        AssertTrue(output.Any(line => line.StartsWith("fan-speed") && line.Contains("步进 100")), "Fan speed line.");

        output.Clear();
        AssertEqual(0, CommandLineInterface.Run(["--custom-status", "1"], output.Add, CliActions(bridge.CreateEditor)));
        AssertTrue(output[0].Contains("不能编辑"), output[0]);
    }

    private static void CliSetWritesAndVerifies()
    {
        var bridge = new FakeBridge(Status());
        bridge.OnPublish = (values, field, value) => values[field] = value;
        var output = new List<string>();
        AssertEqual(0, CommandLineInterface.Run(["--custom-set", "3", "pl1", "105"], output.Add, CliActions(bridge.CreateEditor)));
        AssertEqual("{\"Action\":\"SET_OPERATING_MODE_DETAIL\",\"PL1\":\"105\"}", bridge.Published.Single());
        AssertTrue(output.Single().Contains("复读一致"), output.Single());

        AssertEqual(0, CommandLineInterface.Run(["--custom-set", "3", "fan-switch", "on"], output.Add, CliActions(bridge.CreateEditor)));
        AssertEqual("{\"Action\":\"SET_OPERATING_MODE_DETAIL\",\"FanSwitchSpeedEnabled\":\"1\"}", bridge.Published[^1]);

        var ignored = new FakeBridge(Status());
        output.Clear();
        AssertEqual(
            CommandLineInterface.FailureExitCode,
            CommandLineInterface.Run(["--custom-set", "3", "tgp", "90"], output.Add, CliActions(ignored.CreateEditor)));
        AssertTrue(output[0].Contains("复读不一致"), output[0]);
    }

    private static void CliSetRefusesOutsideTarget()
    {
        var bridge = new FakeBridge(Status(v => v["OperatingMode"] = "0"));
        var output = new List<string>();
        AssertEqual(
            CommandLineInterface.FailureExitCode,
            CommandLineInterface.Run(["--custom-set", "3", "pl1", "105"], output.Add, CliActions(bridge.CreateEditor)));
        AssertEqual(0, bridge.Published.Count);
        AssertTrue(output.Single().StartsWith("失败："), output.Single());
    }

    private static void CliBadArgumentsNeverOpenBridge()
    {
        string[][] invalid =
        [
            ["--custom-status"],
            ["--custom-status", "0"],
            ["--custom-status", "6"],
            ["--custom-status", "3", "extra"],
            ["--custom-set", "3", "pl1"],
            ["--custom-set", "3", "pl5", "100"],
            ["--custom-set", "3", "pl1", "abc"],
            ["--custom-set", "3", "fan-switch", "maybe"],
            ["--custom-set", "x", "pl1", "100"]
        ];
        foreach (var args in invalid)
        {
            var output = new List<string>();
            var exitCode = CommandLineInterface.Run(
                args,
                output.Add,
                CliActions(() => throw new InvalidOperationException("Bridge must not open.")));
            AssertEqual(CommandLineInterface.UsageExitCode, exitCode);
            AssertTrue(output.Contains(CustomProfileCli.Usage), $"Usage for: {string.Join(' ', args)}");
        }
    }

    private static readonly ModeDefinition[] CustomModes =
    [
        new("Profile 1 - 静音高性能", "OPERATING_CUSTOM_MODE", 3, 0),
        new("Profile 2 - 静音办公", "OPERATING_CUSTOM_MODE", 3, 1),
        new("Profile 3 - 静音游戏", "OPERATING_CUSTOM_MODE", 3, 2),
        new("办公模式", "OPERATING_OFFICE_MODE", 0, 0)
    ];

    private static CustomProfileEditorViewModel EditorViewModel(
        CustomProfileEditor editor,
        int? initialIndex = 2,
        Func<string, bool>? confirm = null,
        Action? activated = null)
    {
        Func<ConfirmRequest, bool> ask = confirm is null ? _ => false : request => confirm(request.Message);
        var viewModel = new CustomProfileEditorViewModel(editor, CustomModes, initialIndex, dark: false, ask, activated);
        viewModel.LoadAsync().GetAwaiter().GetResult();
        return viewModel;
    }

    private static void EditorUiLoadsActiveProfile()
    {
        var bridge = new FakeBridge(Status());
        var vm = EditorViewModel(bridge.CreateEditor());
        AssertEqual(3, vm.Profiles.Count);
        AssertEqual(2, vm.SelectedProfile!.Index);
        AssertTrue(vm.IsEditable, "Active profile must be editable.");
        AssertFalse(vm.CanActivate, "No switch needed for the active profile.");
        AssertEqual<int?>(100, vm.Pl1.Confirmed);
        AssertEqual(100.0, vm.Pl1.Value);
        AssertEqual(10.0, vm.Pl1.Minimum);
        AssertEqual(145.0, vm.Pl1.Maximum);
        AssertEqual("100 W", vm.Pl1.DisplayValue);
        AssertTrue(vm.Pl1.IsEnabled && vm.Tgp.IsEnabled && vm.DynamicBoost.IsEnabled, "Values enabled.");
        AssertFalse(vm.FanSpeed.IsEnabled, "Fan speed locked while its switch is off.");
        AssertEqual(100.0, vm.FanSpeed.Step);
        AssertEqual(0, bridge.Published.Count);
    }

    private static void EditorUiLockedProfileSendsNothing()
    {
        var bridge = new FakeBridge(Status());
        var vm = EditorViewModel(bridge.CreateEditor(), initialIndex: 0);
        AssertFalse(vm.IsEditable, "Inactive profile must be locked.");
        AssertTrue(vm.CanActivate, "Inactive profile offers a switch.");
        AssertTrue(vm.GateIsWarning, "Gate shows a warning.");
        AssertFalse(vm.Pl1.IsEnabled, "Sliders locked.");
        AssertFalse(vm.ShowCpu || vm.ShowGpu || vm.ShowFan, "Another profile's values are hidden.");
        AssertTrue(vm.GateMessage.Contains("切换后"), vm.GateMessage);
        vm.Pl1.Value = 50;
        vm.Pl1.Commit();
        vm.FanSwitch.ToggleCommand.Execute(null);
        vm.Pending.GetAwaiter().GetResult();
        AssertEqual(0, bridge.Published.Count);

        var office = new FakeBridge(Status(v => v["OperatingMode"] = "0"));
        var officeVm = EditorViewModel(office.CreateEditor());
        AssertFalse(officeVm.IsEditable, "Office mode must be locked.");
        AssertTrue(officeVm.CanActivate, "Office mode offers a switch.");
    }

    private static void EditorUiSliderCommitClamps()
    {
        var bridge = new FakeBridge(Status());
        bridge.OnPublish = (values, field, value) => values[field] = value;
        var vm = EditorViewModel(bridge.CreateEditor());
        vm.Pl1.Value = 130; // above PL2 = 120
        vm.Pl1.Commit();
        vm.Pending.GetAwaiter().GetResult();
        AssertEqual("{\"Action\":\"SET_OPERATING_MODE_DETAIL\",\"PL1\":\"120\"}", bridge.Published.Single());
        AssertEqual(120.0, vm.Pl1.Value);
        AssertEqual<int?>(120, vm.Pl1.Confirmed);
        AssertTrue(vm.StatusMessage.Contains("PL2"), vm.StatusMessage);
        AssertTrue(vm.StatusIsWarning, "Adjusted value is flagged.");

        vm.Pl1.Commit(); // unchanged draft: nothing new is sent
        vm.Pending.GetAwaiter().GetResult();
        AssertEqual(1, bridge.Published.Count);
    }

    private static void EditorUiSwitchUnlocksSlider()
    {
        var bridge = new FakeBridge(Status());
        bridge.OnPublish = (values, field, value) => values[field] = value;
        var vm = EditorViewModel(bridge.CreateEditor());
        vm.FanSwitch.ToggleCommand.Execute(null);
        vm.Pending.GetAwaiter().GetResult();
        AssertEqual("{\"Action\":\"SET_OPERATING_MODE_DETAIL\",\"FanSwitchSpeedEnabled\":\"1\"}", bridge.Published.Single());
        AssertTrue(vm.FanSwitch.IsOn, "Switch shows on after verify.");
        AssertTrue(vm.FanSpeed.IsEnabled, "Fan speed unlocked.");
        vm.FanSpeed.Value = 1500;
        vm.FanSpeed.Commit();
        vm.Pending.GetAwaiter().GetResult();
        AssertEqual("{\"Action\":\"SET_OPERATING_MODE_DETAIL\",\"FanSwitchSpeed\":\"1500\"}", bridge.Published[^1]);
        AssertTrue(vm.StatusMessage.Contains("复读一致"), vm.StatusMessage);
    }

    private static void EditorUiSwitchNeedsConfirmation()
    {
        var bridge = new FakeBridge(Status());
        string? asked = null;
        var vm = EditorViewModel(bridge.CreateSwitchingEditor(), initialIndex: 1, confirm: message => { asked = message; return false; });
        vm.ActivateAsync().GetAwaiter().GetResult();
        AssertTrue(asked!.Contains(CustomProfileEditor.SwitchWarning), "Warning shown before switching.");
        AssertEqual(0, bridge.Activations.Count);
        AssertFalse(vm.IsEditable, "Declined switch keeps the editor locked.");

        var activated = 0;
        vm = EditorViewModel(bridge.CreateSwitchingEditor(), initialIndex: 1, confirm: _ => true, activated: () => activated++);
        vm.ActivateAsync().GetAwaiter().GetResult();
        AssertEqual(1, bridge.Activations.Single());
        AssertEqual(1, activated);
        AssertTrue(vm.IsEditable, "Editable after switching.");
        AssertEqual(0, bridge.Published.Count);
    }

    private static void SwitchWaitsForFanStatus()
    {
        var bridge = new FakeBridge(Status()) { SwitchLagReads = 3, MainOption = MainState(3, 2) };
        var snapshot = bridge.CreateSwitchingEditor().ActivateAndRead(1);
        AssertEqual(CustomProfileGateStatus.Ready, snapshot.Gate.Status);
        AssertEqual<int?>(1, snapshot.Status.CustomProfileIndex);
        AssertEqual(4, bridge.StatusRequests);

        var vm = EditorViewModel(new FakeBridge(Status()) { SwitchLagReads = 2, MainOption = MainState(3, 2) }
            .CreateSwitchingEditor(), initialIndex: 1, confirm: _ => true);
        vm.ActivateAsync().GetAwaiter().GetResult();
        AssertTrue(vm.IsEditable, "Editor unlocks once Fan/Status reports the new profile.");
        AssertTrue(vm.ShowCpu, "Values appear after the switch.");
    }

    private static void Pl4DoubledAndHalved()
    {
        var status = Status(); // raw PL4 145, double flag on
        AssertEqual<int?>(290, CustomProfileRules.CurrentValue(status, CustomProfileField.Pl4));
        AssertEqual(new ValueRange(20, 290, 2), CustomProfileRules.GetRange(status, CustomProfileField.Pl4)!.Value);
        AssertEqual(100, CustomProfileRules.ToWire(status, CustomProfileField.Pl4, 200));
        AssertEqual(202, CustomProfileRules.Normalize(status, CustomProfileField.Pl4, 201).Value); // snaps to the 2 W grid

        var single = Status(v => v["CPU_PL4_Double_Flag"] = "0");
        AssertEqual<int?>(145, CustomProfileRules.CurrentValue(single, CustomProfileField.Pl4));
        AssertEqual(130, CustomProfileRules.ToWire(single, CustomProfileField.Pl4, 130));

        var bridge = new FakeBridge(status);
        bridge.OnPublish = (values, key, value) => values[key] = value;
        var result = bridge.CreateEditor().Apply(2, CustomProfileField.Pl4, 250);
        AssertEqual("{\"Action\":\"SET_OPERATING_MODE_DETAIL\",\"PL4\":\"125\"}", bridge.Published.Single());
        AssertTrue(result.Verified, "PL4 verify compares displayed values.");
        AssertEqual<int?>(250, result.After.Value(CustomProfileField.Pl4));
    }

    private static void Pl4NeverBelowPl2()
    {
        var status = Status(); // PL2 120
        var pl4 = CustomProfileRules.Normalize(status, CustomProfileField.Pl4, 100);
        AssertEqual(120, pl4.Value);
        AssertTrue(pl4.Adjustment!.Contains("PL2"), pl4.Adjustment);

        var oddPl2 = Status(v => v["CPU_PL2"] = "121");
        AssertEqual(122, CustomProfileRules.Normalize(oddPl2, CustomProfileField.Pl4, 50).Value);

        var lowPl4 = Status(v => v["CPU_PL4"] = "60"); // shown as 120 W
        var pl2 = CustomProfileRules.Normalize(lowPl4, CustomProfileField.Pl2, 140);
        AssertEqual(120, pl2.Value);
        AssertTrue(pl2.Adjustment!.Contains("PL4"), pl2.Adjustment);
    }

    private static void TccConversion()
    {
        var status = Status(); // TjMax 105, offset 15
        AssertEqual<int?>(90, CustomProfileRules.CurrentValue(status, CustomProfileField.Tcc));
        AssertEqual(new ValueRange(75, 95), CustomProfileRules.GetRange(status, CustomProfileField.Tcc)!.Value);
        AssertThrows<InvalidOperationException>(() => CustomProfileRules.Normalize(status, CustomProfileField.Tcc, 85));

        var on = Status(v => v["CPU_TccOffsetSwitch"] = "1");
        AssertEqual(95, CustomProfileRules.Normalize(on, CustomProfileField.Tcc, 99).Value);
        AssertEqual(25, CustomProfileRules.ToWire(on, CustomProfileField.Tcc, 80));

        var bridge = new FakeBridge(on);
        bridge.OnPublish = (values, key, value) => values[key] = value;
        var result = bridge.CreateEditor().Apply(2, CustomProfileField.Tcc, 80);
        AssertEqual("{\"Action\":\"SET_OPERATING_MODE_DETAIL\",\"CpuTccOffset\":25}", bridge.Published.Single());
        AssertTrue(result.Verified, "TCC verify compares temperatures.");

        AssertFalse(CustomProfileRules.IsAvailable(Status(v => v["IsAMDPlatform"] = "true"), CustomProfileField.Tcc), "Intel only.");
        AssertFalse(CustomProfileRules.IsAvailable(Status(v => v["TjMax"] = "0"), CustomProfileField.TccSwitch), "Needs TjMax.");
    }

    private static void OverclockRules()
    {
        var status = Status();
        AssertTrue(CustomProfileRules.IsAvailable(status, CustomProfileField.HwOcSwitch), "OC switch offered.");
        AssertThrows<InvalidOperationException>(() => CustomProfileRules.Normalize(status, CustomProfileField.GpuCoreOffset, 100));

        var oc = Status(v => v["OverClockingSwitch"] = "1");
        AssertEqual(250, CustomProfileRules.Normalize(oc, CustomProfileField.GpuCoreOffset, 999).Value);
        AssertEqual(-1000, CustomProfileRules.Normalize(oc, CustomProfileField.GpuMemoryOffset, -5000).Value);
        AssertFalse(CustomProfileRules.IsAvailable(oc, CustomProfileField.GpuTgp), "TGP hidden while OC.");

        var unsupported = Status(v => v["OcSupport"] = "false");
        AssertFalse(CustomProfileRules.IsAvailable(unsupported, CustomProfileField.HwOcSwitch), "No OC support.");
        AssertFalse(CustomProfileRules.IsAvailable(unsupported, CustomProfileField.GpuCoreOffset), "No OC support.");

        // Turning OC on may change the GPU power fields; that is not an unexpected change.
        var after = Status(v => { v["OverClockingSwitch"] = "1"; v["GPU_ConfigurableTGPTarget"] = "100"; v["GPU_CoreClockOffsetOC"] = "50"; });
        AssertEqual(0, CustomProfileRules.Verify(status, after, CustomProfileField.HwOcSwitch, 1).Count);

        AssertEqual<int?>(500, OverclockWarnings.ThresholdFor(CustomProfileField.GpuMemoryOffset));
        AssertTrue(OverclockWarnings.CoreMHz is 105 or 150 or > 0, "Core warning threshold resolved.");
    }

    private static void FanCurveRulesBehave()
    {
        var table = new FakeBridge(Status()).RequestFanTable();
        AssertEqual(10, FanCurveRules.EditablePoints(table, FanCurveSide.Cpu));
        AssertEqual("48°C", FanCurveRules.PointLabel(table, FanCurveSide.Cpu, 1));

        var pushed = FanCurveRules.SetPoint([0, 10, 20, 30], 1, 25);
        AssertEqual("0,25,25,30", string.Join(',', pushed));
        AssertEqual("0,5,5,5", string.Join(',', FanCurveRules.SetPoint([0, 10, 20, 30], 3, 5)));
        AssertEqual("0,10,20,30", string.Join(',', FanCurveRules.SetPoint([0, 10, 20, 30], 0, -20)));

        // Levels 10..15 keep their value (100), never padded down to T9 like the vendor chart does.
        var full = FanCurveRules.BuildFullCurve(table, FanCurveSide.Cpu, [0, 0, 10, 15, 20, 30, 45, 60, 75, 80]);
        AssertEqual("0,0,10,15,20,30,45,60,75,80,100,100,100,100,100,100", string.Join(',', full));

        var lowTop = new FakeBridge(Status()) { CpuDuties = [0, 0, 10, 15, 20, 30, 45, 60, 75, 90, 60, 60, 60, 60, 60, 60] }.RequestFanTable();
        var raised = FanCurveRules.BuildFullCurve(lowTop, FanCurveSide.Cpu, [0, 0, 10, 15, 20, 30, 45, 60, 75, 95]);
        AssertEqual("95,95,95,95,95,95", string.Join(',', raised.Skip(10)));
        AssertThrows<ArgumentException>(() => FanCurveRules.BuildFullCurve(table, FanCurveSide.Cpu, [1, 2, 3]));
    }

    private static void FanPayloadShapes()
    {
        var curve = Enumerable.Range(0, 16).Select(i => i * 5).ToArray();
        using (var document = JsonDocument.Parse(FanCurveRules.BuildCurvePayload("M4T3", FanCurveSide.Gpu, curve)))
        {
            var properties = document.RootElement.EnumerateObject().ToList();
            AssertEqual(19, properties.Count);
            AssertEqual("Action,Name,Type,T0", string.Join(',', properties.Take(4).Select(property => property.Name)));
            AssertEqual("SET_FAN_SPEED_CURVE_SETTING", properties[0].Value.GetString());
            AssertEqual("GPU", properties[2].Value.GetString());
            AssertTrue(properties.Skip(3).All(property => property.Value.ValueKind == JsonValueKind.String), "Duties are strings.");
            AssertEqual("75", properties[18].Value.GetString());
        }

        AssertEqual(
            "{\"Action\":\"SET_FAN_CONTROL_RESPECTIVE\",\"Name\":\"M4T3\",\"FanControlRespective\":false}",
            Encoding.UTF8.GetString(FanCurveRules.BuildRespectivePayload("M4T3", false)));
        var restore = FanCurveRules.BuildRestorePayloads("M4T3").Select(Encoding.UTF8.GetString).ToList();
        AssertEqual("{\"Action\":\"RESTORE_OPERATING_MODE_DETAIL\"}", restore[0]);
        AssertEqual("{\"Action\":\"RESTORE_FAN_SPEED_CURVE_SETTING\",\"Name\":\"M4T3\"}", restore[1]);
        AssertEqual("{\"Action\":\"GET_FAN_SPEED_CURVE_SETTING\"}", Encoding.UTF8.GetString(FanCurveRules.GetTablePayload()));
    }

    private static void EditorWritesFanCurve()
    {
        var bridge = new FakeBridge(Status());
        var editor = bridge.CreateEditor();
        var result = editor.ApplyFanCurve(2, FanCurveSide.Cpu, [0, 0, 10, 15, 20, 30, 50, 60, 75, 90]);
        AssertTrue(result.Sent && result.Verified, "Curve written and verified.");
        AssertEqual(50, bridge.CpuDuties[6]);
        AssertEqual(100, bridge.CpuDuties[15]);
        AssertTrue(bridge.Published.Single().StartsWith("{\"Action\":\"SET_FAN_SPEED_CURVE_SETTING\",\"Name\":\"M4T3\",\"Type\":\"CPU\""), bridge.Published.Single());

        var unchanged = editor.ApplyFanCurve(2, FanCurveSide.Cpu, [0, 0, 10, 15, 20, 30, 50, 60, 75, 90]);
        AssertFalse(unchanged.Sent, "Unchanged curve is not sent.");

        var ignoring = new FakeBridge(Status()) { ApplyFanWrites = false };
        var mismatch = ignoring.CreateEditor().ApplyFanCurve(2, FanCurveSide.Gpu, [0, 5, 10, 20, 30, 45, 60, 75, 95, 100]);
        AssertFalse(mismatch.Verified, "Ignored write is reported.");
        AssertEqual(8, mismatch.MismatchedLevels.Single());

        var respective = bridge.CreateEditor().SetFanControlRespective(2, false);
        AssertFalse(respective.FanControlRespective, "Respective switch read back.");

        var locked = new FakeBridge(Status(v => v["OperatingMode"] = "0"));
        AssertThrows<CustomProfileGateException>(() => locked.CreateEditor().ApplyFanCurve(2, FanCurveSide.Cpu, new int[10]));
        AssertEqual(0, locked.Published.Count);
        AssertEqual(0, locked.TableRequests);
    }

    private static void EditorRefusesForeignFanTable()
    {
        var bridge = new FakeBridge(Status()) { TableName = "M4T2" };
        AssertThrows<InvalidOperationException>(() => bridge.CreateEditor().ApplyFanCurve(2, FanCurveSide.Cpu, new int[10]));
        AssertThrows<InvalidOperationException>(() => bridge.CreateEditor().Restore(2));
        AssertEqual(0, bridge.Published.Count);
    }

    private static void EditorRestoreSendsBothResets()
    {
        var bridge = new FakeBridge(Status());
        var result = bridge.CreateEditor().Restore(2);
        AssertEqual(2, bridge.Published.Count);
        AssertEqual("{\"Action\":\"RESTORE_OPERATING_MODE_DETAIL\"}", bridge.Published[0]);
        AssertEqual("{\"Action\":\"RESTORE_FAN_SPEED_CURVE_SETTING\",\"Name\":\"M4T3\"}", bridge.Published[1]);
        AssertEqual<int?>(45, result.After.Value(CustomProfileField.Pl1));
        AssertTrue(result.Table is not null, "Table re-read after restore.");

        string? asked = null;
        var declined = new FakeBridge(Status());
        var vm = EditorViewModel(declined.CreateEditor(), confirm: message => { asked = message; return false; });
        vm.RestoreCommand.Execute(null);
        vm.Pending.GetAwaiter().GetResult();
        AssertTrue(asked!.Contains(CustomProfileEditor.RestoreWarning), "Restore asks first.");
        AssertEqual(0, declined.Published.Count);
    }

    private static void EditorUiOverclockAsks()
    {
        var bridge = new FakeBridge(Status());
        bridge.OnPublish = (values, key, value) => values[key] = value;
        string? asked = null;
        var answer = false;
        var vm = EditorViewModel(bridge.CreateEditor(), confirm: message => { asked = message; return answer; });
        AssertTrue(vm.ShowOverclock, "OC section shown.");
        AssertFalse(vm.GpuCore.IsEnabled, "Offsets locked while OC is off.");
        vm.HwOcSwitch.ToggleCommand.Execute(null);
        vm.Pending.GetAwaiter().GetResult();
        AssertTrue(asked!.StartsWith(CustomProfileEditorViewModel.OverclockWarning), "Asked before enabling OC.");
        AssertTrue(asked.Contains("核心 0 MHz"), "Confirmation names the stored offsets: " + asked);
        AssertEqual(0, bridge.Published.Count);

        answer = true;
        vm.HwOcSwitch.ToggleCommand.Execute(null);
        vm.Pending.GetAwaiter().GetResult();
        AssertEqual("{\"Action\":\"SET_OPERATING_MODE_DETAIL\",\"OverClockingSwitch\":\"1\"}", bridge.Published.Single());
        AssertTrue(vm.GpuCore.IsEnabled, "Offsets unlocked with OC on.");
        AssertTrue(vm.ShowGpuPowerLocked, "GPU power card explains the lock.");

        vm.GpuCore.Value = 200;
        AssertTrue(vm.GpuCore.HasWarning == (200 > OverclockWarnings.CoreMHz), "Warning follows the threshold.");
        vm.GpuCore.Commit();
        vm.Pending.GetAwaiter().GetResult();
        AssertEqual("{\"Action\":\"SET_OPERATING_MODE_DETAIL\",\"GpuCoreClockOffsetOC\":\"200\"}", bridge.Published[^1]);

        asked = null;
        vm.HwOcSwitch.ToggleCommand.Execute(null); // turning OC off does not ask
        vm.Pending.GetAwaiter().GetResult();
        AssertTrue(asked is null, "Disabling OC needs no confirmation.");
    }

    private static void EditorUiFanCurveCommit()
    {
        var bridge = new FakeBridge(Status());
        var vm = EditorViewModel(bridge.CreateEditor());
        AssertTrue(vm.ShowFanCurves, "Fan curves shown.");
        AssertEqual(10, vm.CpuCurve.Points.Count);
        AssertTrue(vm.GpuCurve.IsVisible, "GPU curve shown while respective.");

        vm.CpuCurve.Points[3].Value = 70; // above points 4..8: they are pushed up
        AssertEqual("0,0,10,70,70,70,70,70,75,90", string.Join(',', vm.CpuCurve.Drafts));
        vm.CpuCurve.Commit();
        vm.Pending.GetAwaiter().GetResult();
        AssertEqual("0,0,10,70,70,70,70,70,75,90,100,100,100,100,100,100", string.Join(',', bridge.CpuDuties));
        AssertTrue(vm.StatusMessage.Contains("复读一致"), vm.StatusMessage);

        vm.ToggleRespectiveCommand.Execute(null);
        vm.Pending.GetAwaiter().GetResult();
        AssertFalse(bridge.Respective, "Respective turned off.");
        AssertFalse(vm.GpuCurve.IsVisible, "GPU curve hidden when shared.");
        AssertTrue(vm.CpuCurve.Title.Contains("共用"), vm.CpuCurve.Title);
    }

    private static void ProfileNamesSurviveLockedSettings()
    {
        var directory = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, "test-data", "id6-names-" + Guid.NewGuid().ToString("N")));
        try
        {
            var settings = Path.Combine(directory.FullName, "settings.dat");
            var cache = Path.Combine(directory.FullName, "profile-names.json");
            File.WriteAllText(
                settings,
                "[{\"Mode\": \"Custom\", \"Index\": \"0\", \"AliasName\": \"静音均衡\"}, {\"Mode\": \"Custom\", \"Index\": \"4\", \"AliasName\": \"你好\"}]",
                Encoding.Unicode);
            AssertEqual("你好", ControlCenterProfileNames.Load(settings, cache)[4]);
            AssertTrue(File.Exists(cache), "Aliases are persisted.");

            // Tray restart while Control Center holds settings.dat exclusively.
            ControlCenterProfileNames.ResetMemoryCache();
            using (new FileStream(settings, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                var names = ControlCenterProfileNames.Load(settings, cache);
                AssertEqual("静音均衡", names[0]);
                AssertEqual("你好", names[4]);
            }
        }
        finally
        {
            ControlCenterProfileNames.ResetMemoryCache();
            directory.Delete(recursive: true);
        }
    }

    private static void RestoreBackupAndUndo()
    {
        var directory = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, "test-data", "id6-backup-" + Guid.NewGuid().ToString("N")));
        try
        {
            var store = new CustomProfileBackupStore(directory.FullName);
            var bridge = new FakeBridge(Status(v => v["FAN_FanSwitchSpeedEnabled"] = "1"));
            bridge.OnPublish = (values, key, value) => values[key] = value;
            var original = bridge.CpuDuties.ToArray();
            var editor = bridge.CreateEditorWithBackups(store);

            var restored = editor.Restore(2);
            AssertTrue(restored.BackupPath is not null && File.Exists(restored.BackupPath), "Backup written before restore.");
            AssertEqual<int?>(45, restored.After.Value(CustomProfileField.Pl1));

            var backup = editor.LatestBackup(2)!;
            AssertEqual<int?>(100, backup.Value(CustomProfileField.Pl1));
            AssertEqual<int?>(290, backup.Value(CustomProfileField.Pl4));
            AssertEqual(10, backup.CpuCurve.Length);
            AssertTrue(backup.FanControlRespective, "Respective saved.");
            AssertTrue(editor.LatestBackup(1) is null, "Backups are per profile.");

            var undo = editor.ApplyBackup(2, backup);
            AssertTrue(undo.Complete, "Undo complete: " + string.Join("; ", undo.Problems));
            AssertEqual<int?>(100, undo.After.Value(CustomProfileField.Pl1));
            AssertEqual<int?>(1, undo.After.Value(CustomProfileField.GpuDynamicBoostSwitch));
            AssertTrue(bridge.Respective, "Respective restored.");
            AssertEqual(string.Join(',', original), string.Join(',', bridge.CpuDuties));
            AssertThrows<InvalidOperationException>(() => editor.ApplyBackup(1, backup));

            // No backup store, no backup path; a failing store blocks the restore.
            File.WriteAllText(Path.Combine(directory.FullName, "file.txt"), "");
            var blockedBridge = new FakeBridge(Status());
            AssertThrows<IOException>(() => blockedBridge.CreateEditorWithBackups(
                new CustomProfileBackupStore(Path.Combine(directory.FullName, "file.txt", "x"))).Restore(2));
            AssertEqual(0, blockedBridge.Published.Count);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private static void EditorUiUndoRestore()
    {
        var directory = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, "test-data", "id6-backup-" + Guid.NewGuid().ToString("N")));
        try
        {
            var bridge = new FakeBridge(Status());
            bridge.OnPublish = (values, key, value) => values[key] = value;
            var asked = new List<string>();
            var vm = EditorViewModel(bridge.CreateEditorWithBackups(new CustomProfileBackupStore(directory.FullName)),
                confirm: message => { asked.Add(message); return true; });
            AssertFalse(vm.CanUndoRestore, "No backup yet.");

            vm.RestoreCommand.Execute(null);
            vm.Pending.GetAwaiter().GetResult();
            AssertEqual<int?>(45, vm.Pl1.Confirmed);
            AssertTrue(vm.CanUndoRestore, "Undo offered after restore.");
            AssertTrue(vm.StatusMessage.Contains("撤销恢复"), vm.StatusMessage);

            vm.UndoRestoreCommand.Execute(null);
            vm.Pending.GetAwaiter().GetResult();
            AssertEqual<int?>(100, vm.Pl1.Confirmed);
            AssertTrue(asked.Last().Contains("恢复默认前"), asked.Last());
            AssertTrue(vm.StatusMessage.Contains("复读一致"), vm.StatusMessage);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private static void EditorUiMismatchIsWarning()
    {
        var bridge = new FakeBridge(Status()); // the fake service ignores writes
        var vm = EditorViewModel(bridge.CreateEditor());
        vm.Tgp.Value = 90;
        vm.Tgp.Commit();
        vm.Pending.GetAwaiter().GetResult();
        AssertEqual(1, bridge.Published.Count);
        AssertTrue(vm.StatusIsWarning, "Mismatch is a warning.");
        AssertTrue(vm.StatusMessage.Contains("复读不一致"), vm.StatusMessage);
        AssertEqual(115.0, vm.Tgp.Value);
    }

    private static void EditorUiWindowRenders()
    {
        var directory = Environment.GetEnvironmentVariable("ID6_RENDER_DIR");
        UiThread.Run(() =>
        {
            foreach (var dark in new[] { false, true })
            {
                var application = UiBootstrap.CreateApplication();
#pragma warning disable WPF0001
                application.ThemeMode = dark ? System.Windows.ThemeMode.Dark : System.Windows.ThemeMode.Light;
#pragma warning restore WPF0001
                var bridge = new FakeBridge(Status(v => v["FAN_FanSwitchSpeedEnabled"] = "1"));
                var vm = new CustomProfileEditorViewModel(bridge.CreateEditor(), CustomModes, dark ? 0 : 2, dark, _ => false);
                var window = new CustomProfileEditorWindow(vm)
                {
                    WindowStartupLocation = System.Windows.WindowStartupLocation.Manual,
                    Left = -32000,
                    Top = -32000,
                    ShowActivated = false
                };
                window.Show();
                PumpUntil(vm.Pending);
                window.UpdateLayout();
                var sliders = FindAll<System.Windows.Controls.Slider>(window);
                // Locked: no values are shown, since Fan/Status describes another profile.
                // Power tab: PL1, PL2, PL4, TCC (locked until its switch is on), TGP, Dynamic Boost.
                AssertEqual(dark ? 0 : 6, sliders.Count);
                AssertEqual(dark ? 0 : 5, sliders.Count(slider => slider.IsEnabled));
                // Temperature limit, Dynamic Boost and the GPU overclock switch.
                AssertEqual(dark ? 0 : 3, FindAll<System.Windows.Controls.CheckBox>(window).Count(box => box.IsEnabled));
                if (!string.IsNullOrEmpty(directory))
                {
                    Directory.CreateDirectory(directory);
                    SaveWindow(window, Path.Combine(directory, dark ? "editor-dark-locked.png" : "editor-light.png"));
                }

                if (!dark)
                {
                    var tabs = (System.Windows.Controls.TabControl)window.FindName("Tabs");
                    AssertEqual(2, tabs.Items.Count);
                    tabs.SelectedIndex = 1;
                    window.UpdateLayout();
                    // Fan sensitivity plus 10 points each for the CPU and GPU curves.
                    AssertEqual(21, FindAll<System.Windows.Controls.Slider>(window).Count);
                    if (!string.IsNullOrEmpty(directory))
                    {
                        SaveWindow(window, Path.Combine(directory, "editor-light-fans.png"));
                    }
                }

                window.Close();

                var opened = 0;
                var popupVm = new PopupViewModel(CustomModes, dark, _ => { }, _ => { }, _ => { }, () => { }, () => { },
                    _ => { }, () => { }, null, () => opened++);
                popupVm.UpdateState(new ModeReadResult(MainState(3, 2), null));
                var popup = new ModePopupWindow(popupVm) { Left = -32000, Top = -32000, ShowActivated = false };
                popup.Show();
                popup.UpdateLayout();
                var editButton = (System.Windows.Controls.Button)popup.FindName("EditCustomButton");
                AssertTrue(editButton.IsVisible, "Popup shows the edit button next to custom profiles.");
                editButton.Command.Execute(null);
                AssertEqual(1, opened);
                if (!string.IsNullOrEmpty(directory))
                {
                    SaveWindow(popup, Path.Combine(directory, dark ? "popup-dark.png" : "popup-light.png"));
                }

                popup.CloseForExit();

                var dialog = new ConfirmDialog(
                    new ConfirmRequest("切换到 Profile 2 - 静音办公？", CustomProfileEditor.SwitchWarning, "切换"), dark)
                {
                    WindowStartupLocation = System.Windows.WindowStartupLocation.Manual,
                    Left = -32000,
                    Top = -32000,
                    ShowActivated = false
                };
                dialog.Show();
                dialog.UpdateLayout();
                var cancel = (System.Windows.Controls.Button)dialog.FindName("CancelButton");
                AssertTrue(cancel.IsDefault && cancel.IsCancel, "Cancel is the safe default.");
                if (!string.IsNullOrEmpty(directory))
                {
                    SaveWindow(dialog, Path.Combine(directory, dark ? "confirm-dark.png" : "confirm-light.png"));
                }

                dialog.Close();
            }
        });
    }

    private static void PumpUntil(Task task)
    {
        var frame = new System.Windows.Threading.DispatcherFrame();
        var dispatcher = System.Windows.Threading.Dispatcher.CurrentDispatcher;
        task.ContinueWith(_ => dispatcher.BeginInvoke(() => frame.Continue = false), TaskScheduler.Default);
        System.Windows.Threading.Dispatcher.PushFrame(frame);
    }

    private static List<T> FindAll<T>(System.Windows.DependencyObject root) where T : System.Windows.DependencyObject
    {
        var found = new List<T>();
        for (var i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = System.Windows.Media.VisualTreeHelper.GetChild(root, i);
            if (child is T match && (child is not System.Windows.UIElement element || element.IsVisible))
            {
                found.Add(match);
            }

            found.AddRange(FindAll<T>(child));
        }

        return found;
    }

    private static void SaveWindow(System.Windows.Window window, string path)
    {
        var root = (System.Windows.FrameworkElement)System.Windows.Media.VisualTreeHelper.GetChild(window, 0);
        var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(root);
        var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(
            (int)Math.Ceiling(root.ActualWidth * dpi.DpiScaleX),
            (int)Math.Ceiling(root.ActualHeight * dpi.DpiScaleY),
            dpi.PixelsPerInchX,
            dpi.PixelsPerInchY,
            System.Windows.Media.PixelFormats.Pbgra32);
        bitmap.Render(root);
        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
        using var stream = File.Create(path);
        encoder.Save(stream);
    }

    private static ModeState MainState(int operatingMode, int customIndex) =>
        new(operatingMode, customIndex, 0, -1, -1, 0, 0);

    private sealed class FakeBridge(FanStatusSnapshot initial) : ICustomProfileChannel
    {
        private static readonly IReadOnlyDictionary<string, string> StatusKeyByWireName =
            CustomProfileFields.All.ToDictionary(info => info.WireName, info => info.StatusKey);

        private readonly Dictionary<string, string?> values = CustomProfileFields.All
            .SelectMany(info => new[] { info.StatusKey, info.MinimumKey, info.MaximumKey })
            .Concat(["OperatingMode", "CustomProfileIndex", "ProfileName", "OverClockingSwitch", "FAN_TableName",
                "CPU_PL4Minimum", "CPU_PL4Maximum", "CPU_PL4_Double_Flag", "TjMax", "IsAMDPlatform", "OcSupport"])
            .Where(key => key is not null && initial.Get(key) is not null)
            .Distinct()
            .ToDictionary(key => key!, key => initial.Get(key!));

        public List<string> Published { get; } = [];
        public int StatusRequests { get; private set; }
        public int LocksTaken { get; private set; }
        public bool Disposed { get; private set; }
        public ModeState? MainOption { get; set; }

        /// <summary>How many GETSTATUS replies still show the old profile after a switch.</summary>
        public int SwitchLagReads { get; init; }

        private int? pendingSwitch;
        private int readsUntilSwitch;
        public int? TrayMode { get; init; }
        public Action<Dictionary<string, string?>, string, string>? OnPublish { get; set; }

        public List<int> Activations { get; } = [];

        public int[] CpuDuties { get; set; } = [0, 0, 10, 15, 20, 30, 45, 60, 75, 90, 100, 100, 100, 100, 100, 100];
        public int[] GpuDuties { get; set; } = [0, 5, 10, 20, 30, 45, 60, 75, 90, 100, 100, 100, 100, 100, 100, 100];
        public bool Respective { get; set; } = true;
        public string TableName { get; set; } = "M4T3";

        /// <summary>When false, the fake service ignores fan-curve writes (to test mismatch reporting).</summary>
        public bool ApplyFanWrites { get; init; } = true;

        public int TableRequests { get; private set; }

        public FanTableSnapshot RequestFanTable()
        {
            TableRequests++;
            var cpuUp = new[] { 0, 48, 52, 56, 60, 64, 68, 72, 76, 80, 85, 255, 255, 255, 255, 255 };
            var gpuUp = new[] { 0, 46, 50, 54, 58, 62, 66, 70, 74, 78, 81, 255, 255, 255, 255, 255 };
            return new FanTableSnapshot
            {
                Name = TableName,
                FanControlRespective = Respective,
                CpuMaxLevel = 11,
                GpuMaxLevel = 11,
                Cpu = Enumerable.Range(0, 16).Select(i => new FanLevel(i, cpuUp[i], 255, CpuDuties[i])).ToList(),
                Gpu = Enumerable.Range(0, 16).Select(i => new FanLevel(i, gpuUp[i], 255, GpuDuties[i])).ToList()
            };
        }

        /// <summary>Editor whose profile switch makes the fake service report the new profile.</summary>
        public CustomProfileEditor CreateSwitchingEditor() => new(
            () => this,
            () => MainOption,
            index =>
            {
                Activations.Add(index);
                // Like the real service: MainOption flips at once, Fan/Status lags and first
                // reports OperatingMode=null with the old profile.
                MainOption = MainState(3, index);
                values["OperatingMode"] = null;
                pendingSwitch = index;
                readsUntilSwitch = SwitchLagReads;
            },
            () => { LocksTaken++; return new NoopLease(); },
            _ => { });

        public CustomProfileEditor CreateEditorWithBackups(CustomProfileBackupStore store) => new(
            () => this,
            () => MainOption,
            _ => throw new InvalidOperationException("Tests never switch profiles."),
            () => { LocksTaken++; return new NoopLease(); },
            _ => { },
            store);

        public CustomProfileEditor CreateEditor() => new(
            () => this,
            () => MainOption,
            _ => throw new InvalidOperationException("Tests never switch profiles."),
            () => { LocksTaken++; return new NoopLease(); },
            _ => { });

        public FanStatusReading RequestStatus()
        {
            StatusRequests++;
            if (pendingSwitch is { } index && readsUntilSwitch-- <= 0)
            {
                values["OperatingMode"] = "3";
                values["CustomProfileIndex"] = index.ToString(System.Globalization.CultureInfo.InvariantCulture);
                values["ProfileName"] = CustomProfileRules.ExpectedProfileName(index);
                pendingSwitch = null;
            }

            return new FanStatusReading(FanStatusSnapshot.FromValues(values), TrayMode);
        }

        public void Publish(byte[] payload)
        {
            var text = Encoding.UTF8.GetString(payload);
            Published.Add(text);
            using var document = JsonDocument.Parse(text);
            var root = document.RootElement;
            switch (root.GetProperty("Action").GetString())
            {
                case "SET_OPERATING_MODE_DETAIL":
                    var field = root.EnumerateObject().Skip(1).Single();
                    var value = field.Value.ValueKind == JsonValueKind.String ? field.Value.GetString()! : field.Value.GetRawText();
                    OnPublish?.Invoke(values, StatusKeyByWireName[field.Name], value);
                    break;
                case "SET_FAN_SPEED_CURVE_SETTING" when ApplyFanWrites:
                    var duties = Enumerable.Range(0, 16).Select(i => int.Parse(root.GetProperty($"T{i}").GetString()!)).ToArray();
                    if (root.GetProperty("Type").GetString() == "CPU")
                    {
                        CpuDuties = duties;
                    }
                    else
                    {
                        GpuDuties = duties;
                    }
                    break;
                case "SET_FAN_CONTROL_RESPECTIVE":
                    Respective = root.GetProperty("FanControlRespective").GetBoolean();
                    break;
                case "RESTORE_OPERATING_MODE_DETAIL":
                    values["CPU_PL1"] = "45";
                    values["GPU_DynamicBoostSwitch"] = "0";
                    break;
                case "RESTORE_FAN_SPEED_CURVE_SETTING":
                    CpuDuties = [0, 30, 35, 40, 50, 55, 60, 70, 80, 90, 100, 100, 100, 100, 100, 100];
                    GpuDuties = [0, 30, 35, 40, 50, 55, 60, 70, 80, 90, 100, 100, 100, 100, 100, 100];
                    Respective = false;
                    break;
            }
        }

        public void Dispose() => Disposed = true;

        private sealed class NoopLease : IDisposable
        {
            public void Dispose()
            {
            }
        }
    }

    private static T AssertThrows<T>(Action action) where T : Exception
    {
        try
        {
            action();
        }
        catch (T ex)
        {
            return ex;
        }

        throw new InvalidOperationException($"Expected {typeof(T).Name}.");
    }

    private static void AssertTrue(bool value, string message)
    {
        if (!value)
        {
            throw new InvalidOperationException(message);
        }
    }

    private static void AssertFalse(bool value, string message) => AssertTrue(!value, message);

    private static void AssertEqual<T>(T expected, T actual)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
        {
            throw new InvalidOperationException($"Expected <{expected}> but was <{actual}>.");
        }
    }
}
