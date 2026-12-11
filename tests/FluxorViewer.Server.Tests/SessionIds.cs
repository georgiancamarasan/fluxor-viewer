namespace FluxorViewer.Server.Tests;

/// <summary>SessionIds that tests can tell apart by their short id, the first characters the Viewer shows.</summary>
internal static class SessionIds
{
    /// <summary>A SessionId starting with <paramref name="prefix"/> (hex digits) and zeros after it.</summary>
    public static Guid Id(string prefix) => Guid.Parse(prefix + "00000000-0000-0000-0000-000000000000"[prefix.Length..]);
}
