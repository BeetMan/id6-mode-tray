using uPLibrary.Networking.M2Mqtt;

namespace ID6ModeTray;

internal static class ModeSwitcher
{
    public static void Switch(ModeDefinition mode)
    {
        using var controlLock = ControlOperationLock.Enter();
        var client = GcuBridgeConnection.Connect("switch");
        try
        {
            PublishAndWait(client, new
            {
                Action = mode.Action,
                ProfileIndex = mode.ProfileIndex
            });

            if (mode.OperatingMode == 2 && mode.Silent is not null && mode.Extreme is not null)
            {
                WaitForState(state => state.OperatingMode == 2, TimeSpan.FromSeconds(5));
                if (mode.Silent == 1)
                {
                    PublishAndWait(client, new
                    {
                        Action = "SET_CPU_CORE_OFFSET_SILENT",
                        SILENT = 1
                    });
                }
                else
                {
                    PublishAndWait(client, new
                    {
                        Action = "SET_CPU_CORE_OFFSET_EXTREME",
                        EXTREME = 1
                    });
                }
            }

            WaitForState(mode.Matches, TimeSpan.FromSeconds(5));
        }
        finally
        {
            GcuBridgeConnection.Disconnect(client);
        }
    }

    public static void SetTurboOc(bool enabled)
    {
        using var controlLock = ControlOperationLock.Enter();
        var read = ModeState.Read();
        if (read.Error is not null)
        {
            throw new InvalidOperationException(read.Error.UserMessage);
        }

        var state = read.State;
        if (state is null || state.Value.OperatingMode != 2)
        {
            throw new InvalidOperationException("GPU OC 只能在狂暴模式下切换。");
        }

        var client = GcuBridgeConnection.Connect("OC");
        try
        {
            var target = enabled ? 150 : 0;
            PublishAndWait(client, new
            {
                Action = "SET_OPERATING_MODE_DETAIL",
                GpuCoreClockOffsetOC = target
            });
            WaitForState(
                current => current.OperatingMode == 2 && current.TurboGpuOcOffset == target,
                TimeSpan.FromSeconds(5));
            DiagnosticLog.Write($"GPU OC switched to {target} MHz");
        }
        finally
        {
            GcuBridgeConnection.Disconnect(client);
        }
    }

    public static void SetFanBoost(bool enabled)
    {
        using var controlLock = ControlOperationLock.Enter();
        var client = GcuBridgeConnection.Connect("fan boost");
        try
        {
            PublishAndWait(client, new
            {
                Action = enabled ? "FAN_BOOST_ON" : "FAN_BOOST_OFF"
            });
            WaitForState(
                state => state.FanBoostEnabled == (enabled ? 1 : 0),
                TimeSpan.FromSeconds(5));
            DiagnosticLog.Write($"Fan boost switched to {(enabled ? "on" : "off")}");
        }
        finally
        {
            GcuBridgeConnection.Disconnect(client);
        }
    }

    private static void PublishAndWait(MqttClient client, object message) =>
        GcuBridgeConnection.PublishAndWait(client, message);

    private static void WaitForState(Func<ModeState, bool> predicate, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow.Add(timeout);
        ModeStateError? lastError = null;
        while (DateTime.UtcNow < deadline)
        {
            var read = ModeState.Read();
            if (read.State is not null && predicate(read.State.Value))
            {
                return;
            }

            lastError = read.Error;
            Thread.Sleep(100);
        }

        if (lastError is not null)
        {
            throw new TimeoutException($"命令已发送，但{lastError.UserMessage}。");
        }

        throw new TimeoutException("命令已发送，但模式状态没有在 5 秒内更新。");
    }
}
