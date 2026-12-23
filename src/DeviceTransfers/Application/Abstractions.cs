namespace DeviceTransfers.Application;

/// <summary>Who is acting. The sample host reads the login name from a request header.</summary>
public interface ICurrentUser
{
    string? Login { get; }
}

/// <summary>Marks a request that commits or rolls back as one unit with everything it triggers.</summary>
public interface ITransactionalRequest
{
}

public sealed class NotFoundException(string message) : Exception(message);

/// <summary>The request disagrees with the data as it is now, like a second product with the same code.</summary>
public sealed class ConflictException(string message) : Exception(message);
