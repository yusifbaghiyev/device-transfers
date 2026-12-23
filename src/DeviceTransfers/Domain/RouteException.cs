namespace DeviceTransfers.Domain;

/// <summary>A broken transfer rule. The host answers it with HTTP 400 and the message.</summary>
public sealed class RouteException(string message) : InvalidOperationException(message);
