namespace Marstek.Monitor.Core.Protocol;

public abstract class StationException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>No matching reply after all attempts.</summary>
public sealed class StationTimeoutException(ReadMethod method, int attempts)
    : StationException($"No reply to {RequestBuilder.MethodName(method)} after {attempts} attempts");

/// <summary>The station answered with a JSON-RPC error object.</summary>
public sealed class StationErrorException(ReadMethod method, int code, string? stationMessage)
    : StationException($"Station error {code} for {RequestBuilder.MethodName(method)}")
{
    public int Code { get; } = code;
    public string? StationMessage { get; } = stationMessage;
}

/// <summary>The local UDP port is already used by another program.</summary>
public sealed class LocalPortInUseException(int port, Exception inner)
    : StationException($"Local UDP port {port} is already in use", inner);
