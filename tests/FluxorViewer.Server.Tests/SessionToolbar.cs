using Bunit;
using FluxorViewer.Server.Components.Pages;

namespace FluxorViewer.Server.Tests;

/// <summary>What the Home page's toolbar shows about the Session the Viewer holds.</summary>
internal static class SessionToolbar
{
    /// <summary>The whole Session label: app name, Runtime, short id and Session start.</summary>
    public static string SessionLabel(IRenderedComponent<Home> page) => page.Find("[data-test=session-label]").TextContent.Trim();

    /// <summary>The short id of the Session shown, which tells it apart from the Session it Replaced.</summary>
    public static string ShortId(IRenderedComponent<Home> page) => page.Find("[data-test=session-id]").TextContent.Trim();
}
