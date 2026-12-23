using System.Text;

namespace Marstek.Monitor.Core.Protocol;

/// <summary>
/// The only methods this app can send. There is deliberately no way to pass a method name as a string,
/// so a control (write) method cannot be sent by mistake.
/// </summary>
public enum ReadMethod { GetDevice, EsGetStatus, BatGetStatus, EmGetStatus, WifiGetStatus }

public static class RequestBuilder
{
    public static string MethodName(ReadMethod method) => method switch
    {
        ReadMethod.GetDevice => "Marstek.GetDevice",
        ReadMethod.EsGetStatus => "ES.GetStatus",
        ReadMethod.BatGetStatus => "Bat.GetStatus",
        ReadMethod.EmGetStatus => "EM.GetStatus",
        ReadMethod.WifiGetStatus => "Wifi.GetStatus",
        _ => throw new ArgumentOutOfRangeException(nameof(method)),
    };

    public static byte[] Build(ReadMethod method, int id)
    {
        var parameters = method == ReadMethod.GetDevice ? "{\"ble_mac\":\"0\"}" : "{\"id\":0}";
        var json = $"{{\"id\":{id},\"method\":\"{MethodName(method)}\",\"params\":{parameters}}}";
        return Encoding.UTF8.GetBytes(json);
    }
}
