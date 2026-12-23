namespace BraviaTheatre.Core.Engine;

/// <summary>Why <see cref="BraviaEngine.CheckConnection"/> is asked for.</summary>
public enum ConnectionCheckReason
{
    /// <summary>The PC woke up, or its network came back or changed.</summary>
    NetworkChanged,

    /// <summary>The user opened the app and is waiting for the soundbar.</summary>
    UserIsWaiting
}
