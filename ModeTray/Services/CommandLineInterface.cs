using System.Text.Json;

namespace ID6ModeTray;

internal sealed record ControlActions(
    Func<string, ModeDefinition> ParseMode,
    Action<ModeDefinition> Switch,
    Action<bool> SetTurboOc,
    Action<bool> SetFanBoost,
    Func<CustomProfileEditor>? CreateCustomEditor = null)
{
    public static ControlActions Default { get; } = new(
        ModeDefinition.Parse,
        ModeSwitcher.Switch,
        ModeSwitcher.SetTurboOc,
        ModeSwitcher.SetFanBoost);
}

internal static class CommandLineInterface
{
    internal const int FailureExitCode = 1;
    internal const int UsageExitCode = 2;

    internal const string Usage =
        "用法：--switch <模式> | --oc on|off | --fan-boost on|off | --status [--json] | --list [--json]\n" +
        CustomProfileCli.Usage;

    /// <summary>
    /// Runs any non-empty command line. Never falls back to starting the tray,
    /// so a mistyped argument reports a usage error instead of opening UI.
    /// </summary>
    internal static int Run(string[] args, Action<string> output, ControlActions? actions = null)
    {
        if (args.Any(arg =>
            arg.Equals("--status", StringComparison.OrdinalIgnoreCase) ||
            arg.Equals("--list", StringComparison.OrdinalIgnoreCase)))
        {
            try
            {
                return Execute(args, output);
            }
            catch (Exception ex)
            {
                DiagnosticLog.Write($"Command-line query failed: {ex}");
                output(args.Any(arg => arg.Equals("--json", StringComparison.OrdinalIgnoreCase))
                    ? ExceptionJson(ex)
                    : ex.Message);
                return FailureExitCode;
            }
        }

        if (args.Length > 0 && CustomProfileCli.Handles(args[0]))
        {
            return CustomProfileCli.Run(
                args,
                output,
                actions?.CreateCustomEditor ?? CustomProfileEditor.CreateDefault);
        }

        actions ??= ControlActions.Default;
        if (args.Length != 2)
        {
            return UsageError(output, args);
        }

        var value = args[1];
        switch (args[0].ToLowerInvariant())
        {
            case "--switch":
                return RunControl(output, $"switch {value}", () =>
                {
                    var mode = actions.ParseMode(value);
                    actions.Switch(mode);
                    return $"已切换：{mode.Label}";
                });

            case "--oc" when ParseOnOff(value) is { } enabled:
                return RunControl(output, $"OC {value}", () =>
                {
                    actions.SetTurboOc(enabled);
                    return enabled ? "GPU OC 已开启（+150 MHz）" : "GPU OC 已关闭";
                });

            case "--fan-boost" when ParseOnOff(value) is { } enabled:
                return RunControl(output, $"fan boost {value}", () =>
                {
                    actions.SetFanBoost(enabled);
                    return enabled ? "一键强冷已开启" : "一键强冷已关闭";
                });

            default:
                return UsageError(output, args);
        }
    }

    private static int RunControl(Action<string> output, string description, Func<string> operation)
    {
        try
        {
            var message = operation();
            DiagnosticLog.Write($"Command-line {description} completed.");
            output(message);
            return 0;
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"Command-line {description} failed: {ex}");
            output($"失败：{ex.Message}");
            return FailureExitCode;
        }
    }

    private static int UsageError(Action<string> output, string[] args)
    {
        DiagnosticLog.Write($"Command-line usage error: {string.Join(' ', args)}");
        output($"无法识别的参数：{string.Join(' ', args)}");
        output(Usage);
        return UsageExitCode;
    }

    private static bool? ParseOnOff(string value) => value.ToLowerInvariant() switch
    {
        "on" => true,
        "off" => false,
        _ => null
    };

    internal static int Execute(
        string[] args,
        Action<string> output,
        IReadOnlyList<ModeDefinition>? modes = null,
        ModeReadResult? stateOverride = null)
    {
        var json = args.Count(arg => arg.Equals("--json", StringComparison.OrdinalIgnoreCase)) == 1;
        if (args.Length != (json ? 2 : 1))
        {
            throw new ArgumentException("用法：--status [--json] 或 --list [--json]。");
        }

        var command = args.SingleOrDefault(arg =>
            arg.Equals("--status", StringComparison.OrdinalIgnoreCase) ||
            arg.Equals("--list", StringComparison.OrdinalIgnoreCase));
        if (command is null)
        {
            throw new ArgumentException("查询命令应为 --status 或 --list。");
        }

        var modeList = modes ?? ModeDefinition.Load();
        var read = stateOverride ?? ModeState.Read();
        var active = read.State is null
            ? null
            : modeList.FirstOrDefault(mode => mode.Matches(read.State.Value));
        var listedModes = modeList
            .Where(mode => mode.CommandId is not null)
            .GroupBy(mode => mode.CommandId, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.First())
            .ToArray();
        var exitCode = read.Error is null ? 0 : 1;

        if (command.Equals("--list", StringComparison.OrdinalIgnoreCase))
        {
            if (json)
            {
                output(JsonSerializer.Serialize(new
                {
                    schemaVersion = 1,
                    modes = listedModes.Select(mode => new
                    {
                        id = mode.CommandId,
                        label = mode.Label,
                        operatingMode = mode.OperatingMode,
                        profileIndex = mode.ProfileIndex,
                        silent = mode.Silent,
                        extreme = mode.Extreme,
                        active = mode == active
                    }).ToArray(),
                    error = ErrorObject(read.Error)
                }));
            }
            else
            {
                foreach (var mode in listedModes)
                {
                    output($"{(mode == active ? "* " : string.Empty)}{mode.CommandId}\t{mode.Label}");
                }
                if (read.Error is not null)
                {
                    output(read.Error.UserMessage);
                }
            }
            return exitCode;
        }

        if (json)
        {
            output(JsonSerializer.Serialize(new
            {
                schemaVersion = 1,
                ok = read.Error is null,
                mode = active?.CommandId,
                label = active?.Label,
                state = read.State is null ? (object?)null : new
                {
                    operatingMode = read.State.Value.OperatingMode,
                    customProfileIndex = read.State.Value.CustomProfileIndex,
                    turboProfileIndex = read.State.Value.TurboProfileIndex,
                    turboSilent = read.State.Value.TurboSilent,
                    turboExtreme = read.State.Value.TurboExtreme,
                    turboGpuOcOffset = read.State.Value.TurboGpuOcOffset,
                    turboOcActive = read.State.Value.TurboOcActive,
                    fanBoostEnabled = read.State.Value.FanBoostEnabled == 1
                },
                error = ErrorObject(read.Error)
            }));
        }
        else if (read.Error is not null)
        {
            output(read.Error.UserMessage);
        }
        else
        {
            var value = read.State!.Value;
            output(active is null ? "当前：未识别模式" : $"当前：{active.Label}");
            var turboOc = value switch
            {
                { OperatingMode: not 2 } => "不适用",
                { TurboOcActive: true } => "开启（+150 MHz）",
                { TurboGpuOcOffset: 0 } => "关闭",
                _ => $"非标准偏移（{value.TurboGpuOcOffset} MHz）"
            };
            output($"狂暴模式 GPU OC：{turboOc}");
            output($"一键强冷：{(value.FanBoostEnabled == 1 ? "开启" : "关闭")}");
        }
        return exitCode;
    }

    internal static string ExceptionJson(Exception exception) => JsonSerializer.Serialize(new
    {
        schemaVersion = 1,
        ok = false,
        error = new { kind = "Exception", message = exception.Message }
    });

    private static object? ErrorObject(ModeStateError? error) => error is null
        ? null
        : new { kind = error.Kind.ToString(), message = error.UserMessage };
}
