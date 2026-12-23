using DeviceTransfers.Application;

namespace DeviceTransfers.Api;

/// <summary>
/// Takes the login name from the X-User header. The full system signs people in and checks what each of them may
/// do; neither is part of this sample, so the header is believed as it is.
/// </summary>
public sealed class HeaderCurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    public const string Header = "X-User";

    // The login columns hold 200 characters
    private const int MaxLength = 200;

    public string? Login
    {
        get
        {
            var login = accessor.HttpContext?.Request.Headers[Header].ToString().Trim();
            return login is not { Length: > 0 } ? null : login.Length > MaxLength ? login[..MaxLength] : login;
        }
    }
}
