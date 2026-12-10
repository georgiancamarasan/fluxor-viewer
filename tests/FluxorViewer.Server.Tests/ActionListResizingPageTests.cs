using Bunit;
using FluxorViewer.Protocol;
using FluxorViewer.Server.Components.Pages;
using FluxorViewer.Server.Sessions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.JSInterop;

namespace FluxorViewer.Server.Tests;

// UI-14: the developer resizes the Action list by dragging a handle on its border, and the width is stored in the
// browser. The dragging, limits and storage run in the browser; these tests cover the page's side of it.
public class ActionListResizingPageTests : BunitContext
{
    private readonly SessionRegistry registry = new(NullLogger<SessionRegistry>.Instance, TimeProvider.System, SessionLimits.Default);
    private readonly NamedSessions sessions;

    public ActionListResizingPageTests()
    {
        sessions = new(registry);
        Services.AddSingleton(registry);
        Services.AddSingleton<TimeProvider>(new FixedZoneTime());
        JSInterop.SetupPageModules();
    }

    private void ConnectWithAnAction()
    {
        sessions.StartForApp("c1", "ShopApp", "Counter");
        registry.ActionsReceived("c1", [new ActionRecorded(
            sessions["c1"], 1, DateTimeOffset.UtcNow, "App.Increment", "{}", [new FeatureState("Counter", "App.CounterState", "{}")])]);
    }

    [Fact]
    public void The_Action_list_has_a_handle_to_resize_it()
    {
        ConnectWithAnAction();

        var page = Render<Home>();

        page.WaitForAssertion(() =>
            Assert.Equal("separator", page.Find("[data-test=action-list-resizer]").GetAttribute("role")));
    }

    [Fact]
    public void The_stored_width_is_applied_before_the_Action_list_first_shows()
    {
        var starting = JSInterop.SetupStartingActionListResizing();
        ConnectWithAnAction();

        var page = Render<Home>();

        Assert.Single(starting.Invocations);
        Assert.Empty(page.FindAll("[data-test=action-row]"));

        starting.SetVoidResult();

        page.WaitForAssertion(() => Assert.Single(page.FindAll("[data-test=action-row]")));
    }

    [Fact]
    public void When_the_stored_width_cannot_be_applied_the_Action_list_still_shows()
    {
        JSInterop.SetupStartingActionListResizing().SetException(new JSException("Couldn't import the module"));
        ConnectWithAnAction();

        var page = Render<Home>();

        page.WaitForAssertion(() => Assert.Single(page.FindAll("[data-test=action-row]")));
    }
}
