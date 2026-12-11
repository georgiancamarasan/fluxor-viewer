namespace FluxorViewer.Server.Sessions;

/// <summary>How much the Viewer keeps of a Session: entries in its History.</summary>
public sealed record SessionLimits(HistoryLimit History)
{
    /// <summary>The limits at their defaults.</summary>
    public static readonly SessionLimits Default = new(HistoryLimit.Default);
}
