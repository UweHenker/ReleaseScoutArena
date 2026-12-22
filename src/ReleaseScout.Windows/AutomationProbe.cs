using System.Windows.Automation;

namespace ReleaseScout.Windows;

/// <summary>Ein gemeldetes Ereignis. Beschriftungen und Werte werden bewusst nicht erfasst.</summary>
public sealed record AutomationObservation(string Event, string ControlType, string AutomationId);

/// <summary>Beobachtet, welche UI-Automation-Ereignisse ein Fenster liefert.</summary>
public sealed class AutomationProbe : IDisposable
{
    private static readonly AutomationEvent[] Watched =
    [
        InvokePattern.InvokedEvent,
        SelectionItemPattern.ElementSelectedEvent,
        TextPattern.TextChangedEvent,
        WindowPattern.WindowOpenedEvent,
    ];

    private readonly AutomationElement root;
    private readonly int processId;
    private readonly Lock gate = new();
    private readonly List<AutomationObservation> observations = [];
    private readonly AutomationEventHandler onEvent;
    private readonly AutomationPropertyChangedEventHandler onProperty;

    public AutomationProbe(nint window)
    {
        root = AutomationElement.FromHandle(window);
        processId = root.Current.ProcessId;
        onEvent = (sender, e) => Record(sender, e.EventId.ProgrammaticName);
        onProperty = (sender, e) => Record(sender, e.Property.ProgrammaticName);
        foreach (var watched in Watched)
        {
            // Dialoge sind eigene Fenster und werden nur unterhalb des Desktops gemeldet.
            var scope = watched == WindowPattern.WindowOpenedEvent ? AutomationElement.RootElement : root;
            Automation.AddAutomationEventHandler(watched, scope, TreeScope.Subtree, onEvent);
        }

        Automation.AddAutomationPropertyChangedEventHandler(root, TreeScope.Subtree, onProperty,
            ValuePattern.ValueProperty, TogglePattern.ToggleStateProperty);
    }

    public IReadOnlyList<AutomationObservation> Observations
    {
        get { lock (gate) return [.. observations]; }
    }

    public static IReadOnlyDictionary<string, int> CountControls(nint window) =>
        AutomationElement.FromHandle(window)
            .FindAll(TreeScope.Descendants, Condition.TrueCondition)
            .Cast<AutomationElement>()
            .GroupBy(e => ShortName(e.Current.ControlType.ProgrammaticName))
            .OrderBy(g => g.Key, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Count());

    public void Dispose()
    {
        foreach (var watched in Watched)
        {
            var scope = watched == WindowPattern.WindowOpenedEvent ? AutomationElement.RootElement : root;
            Automation.RemoveAutomationEventHandler(watched, scope, onEvent);
        }

        Automation.RemoveAutomationPropertyChangedEventHandler(root, onProperty);
    }

    private void Record(object sender, string name)
    {
        try
        {
            var element = ((AutomationElement)sender).Current;
            if (element.ProcessId != processId)
                return;
            lock (gate)
                observations.Add(new(name, ShortName(element.ControlType.ProgrammaticName), element.AutomationId));
        }
        catch (ElementNotAvailableException)
        {
            // Das Element wurde inzwischen geschlossen.
        }
    }

    private static string ShortName(string name) => name.Replace("ControlType.", "", StringComparison.Ordinal);
}
