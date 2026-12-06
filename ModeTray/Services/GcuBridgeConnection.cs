using System.Text;
using System.Text.Json;
using uPLibrary.Networking.M2Mqtt;
using uPLibrary.Networking.M2Mqtt.Messages;

namespace ID6ModeTray;

/// <summary>Short-lived MQTT connection to the vendor GCUBridge broker on 127.0.0.1:13688.</summary>
internal static class GcuBridgeConnection
{
    public const string ControlTopic = "Fan/Control";

    public static MqttClient Connect(string purpose)
    {
        var client = new MqttClient(
            "127.0.0.1",
            13688,
            false,
            null,
            null,
            MqttSslProtocols.None);
        var result = client.Connect(
            "PluginClient_19",
            "PluginClient_User_19",
            "PluginClient_Pwd888881772688_19");
        DiagnosticLog.Write($"MQTT {purpose} connect result={result}, connected={client.IsConnected}");
        if (result != 0 || !client.IsConnected)
        {
            Disconnect(client);
            throw new InvalidOperationException($"无法连接 GCUBridge，MQTT 返回码 {result}。");
        }

        return client;
    }

    public static void Disconnect(MqttClient client)
    {
        if (client.IsConnected)
        {
            client.Disconnect();
        }
    }

    public static void PublishAndWait(MqttClient client, object message) =>
        PublishAndWait(client, JsonSerializer.SerializeToUtf8Bytes(message));

    public static void PublishAndWait(MqttClient client, byte[] payload)
    {
        using var acknowledgement = new PublishAcknowledgement();
        MqttClient.MqttMsgPublishedEventHandler handler =
            (_, args) => acknowledgement.OnPublished(args.MessageId, args.IsPublished);
        client.MqttMsgPublished += handler;
        try
        {
            var messageId = client.Publish(
                ControlTopic,
                payload,
                MqttMsgBase.QOS_LEVEL_AT_LEAST_ONCE,
                false);
            if (!acknowledgement.Wait(messageId, TimeSpan.FromSeconds(3)))
            {
                throw new TimeoutException("GCUBridge 未确认收到切换命令。");
            }
        }
        finally
        {
            client.MqttMsgPublished -= handler;
        }
    }
}

/// <summary>
/// A connection for the custom-profile editor: it subscribes to <c>Fan/Status</c> and
/// <c>Tray/Status</c>, answers <c>GETSTATUS</c> requests and publishes edits.
/// </summary>
internal interface ICustomProfileChannel : IDisposable
{
    FanStatusReading RequestStatus();

    FanTableSnapshot RequestFanTable();

    void Publish(byte[] payload);
}

internal sealed class GcuBridgeChannel : ICustomProfileChannel
{
    private static readonly byte[] GetStatusPayload = Encoding.UTF8.GetBytes("{\"Action\":\"GETSTATUS\"}");
    private static readonly TimeSpan StatusTimeout = TimeSpan.FromSeconds(3);

    private readonly MqttClient client;
    private readonly object gate = new();
    private long statusSequence;
    private string? latestStatus;
    private long tableSequence;
    private string? latestTable;
    private int? trayOperatingMode;

    public GcuBridgeChannel()
    {
        client = GcuBridgeConnection.Connect("custom profile");
        try
        {
            client.MqttMsgPublishReceived += OnMessage;
            client.Subscribe(
                ["Fan/Status", "Tray/Status", "Fan/Table"],
                [MqttMsgBase.QOS_LEVEL_AT_MOST_ONCE, MqttMsgBase.QOS_LEVEL_AT_MOST_ONCE, MqttMsgBase.QOS_LEVEL_AT_MOST_ONCE]);
        }
        catch
        {
            GcuBridgeConnection.Disconnect(client);
            throw;
        }
    }

    public FanStatusReading RequestStatus()
    {
        long sequenceBefore;
        lock (gate)
        {
            sequenceBefore = statusSequence;
        }

        GcuBridgeConnection.PublishAndWait(client, GetStatusPayload);
        var deadline = DateTime.UtcNow + StatusTimeout;
        lock (gate)
        {
            while (statusSequence == sequenceBefore)
            {
                var remaining = deadline - DateTime.UtcNow;
                if (remaining <= TimeSpan.Zero || !Monitor.Wait(gate, remaining))
                {
                    throw new TimeoutException("GCUBridge 没有在 3 秒内返回 Fan/Status。");
                }
            }

            return new FanStatusReading(FanStatusSnapshot.Parse(latestStatus!), trayOperatingMode);
        }
    }

    public FanTableSnapshot RequestFanTable()
    {
        long sequenceBefore;
        lock (gate)
        {
            sequenceBefore = tableSequence;
        }

        GcuBridgeConnection.PublishAndWait(client, FanCurveRules.GetTablePayload());
        var deadline = DateTime.UtcNow + StatusTimeout;
        lock (gate)
        {
            while (tableSequence == sequenceBefore)
            {
                var remaining = deadline - DateTime.UtcNow;
                if (remaining <= TimeSpan.Zero || !Monitor.Wait(gate, remaining))
                {
                    throw new TimeoutException("GCUBridge 没有在 3 秒内返回 Fan/Table。");
                }
            }

            return FanTableSnapshot.Parse(latestTable!);
        }
    }

    public void Publish(byte[] payload) => GcuBridgeConnection.PublishAndWait(client, payload);

    public void Dispose()
    {
        client.MqttMsgPublishReceived -= OnMessage;
        GcuBridgeConnection.Disconnect(client);
    }

    private void OnMessage(object sender, MqttMsgPublishEventArgs args)
    {
        var text = Encoding.UTF8.GetString(args.Message);
        lock (gate)
        {
            if (args.Topic == "Fan/Status")
            {
                latestStatus = text;
                statusSequence++;
                Monitor.PulseAll(gate);
            }
            else if (args.Topic == "Fan/Table")
            {
                latestTable = text;
                tableSequence++;
                Monitor.PulseAll(gate);
            }
            else if (args.Topic == "Tray/Status")
            {
                try
                {
                    trayOperatingMode = FanStatusSnapshot.Parse(text).OperatingMode;
                }
                catch (JsonException ex)
                {
                    DiagnosticLog.Write($"Tray/Status ignored: {ex.Message}");
                }
            }
        }
    }
}
