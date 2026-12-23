namespace BraviaTheatre.Core.Auth;

public enum SonyOAuthFailureKind
{
    ReauthenticationRequired,
    Transient,
    Protocol,
    DeviceAssociationRequired
}

/// <summary>A classified Sony cloud failure whose message never contains response content.</summary>
public sealed class SonyOAuthException : Exception
{
    internal SonyOAuthException(SonyOAuthFailureKind kind, string message, Exception? innerException = null, int? httpStatusCode = null)
        : base(message, innerException)
    {
        Kind = kind;
        HttpStatusCode = httpStatusCode;
    }

    public SonyOAuthFailureKind Kind { get; }
    public int? HttpStatusCode { get; }

    /// <summary>
    /// False when no connection to Sony was made at all: its name did not resolve or nothing
    /// answered, as on a PC that has just woken. A timeout counts as reached, because a server in
    /// trouble times out too.
    /// </summary>
    public bool ReachedSony => InnerException is not HttpRequestException
    {
        HttpRequestError: HttpRequestError.NameResolutionError or HttpRequestError.ConnectionError
    };
}
