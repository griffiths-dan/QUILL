using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Quill.App.Services;

/// <summary>
/// The one status line along the bottom of the window (the user, 2026-10-14). Every tab
/// reports here instead of on a line of its own, and the bottom-right toast is gone.
/// Messages are short ("Saved “Default”", "Error: no printer connected"); the reason,
/// when there is one, is the bar's tooltip. A routine message shows in maize and fades
/// after a few seconds; a problem shows in red and stays until the next message.
/// </summary>
public sealed partial class StatusBar : ObservableObject
{
    public static readonly TimeSpan HoldTime = TimeSpan.FromSeconds(6);

    [ObservableProperty] private string text = "";
    /// <summary>The tooltip: the full reason behind a short line, or the line itself.</summary>
    [ObservableProperty] private string detail = "";
    [ObservableProperty] private bool isProblem;

    private readonly DispatcherTimer _fade = new() { Interval = HoldTime };

    public StatusBar()
    {
        _fade.Tick += (_, _) => Clear();
    }

    /// <summary>Something happened: maize, gone after <see cref="HoldTime"/>.</summary>
    public void Show(string message, string? detail = null)
    {
        Text = message;
        Detail = detail ?? message;
        IsProblem = false;
        _fade.Stop();
        _fade.Start();
    }

    /// <summary>Something went wrong: red, until the next message. Short line; the reason goes in the tooltip.</summary>
    public void ShowProblem(string message, string? detail = null)
    {
        _fade.Stop();
        Text = message;
        Detail = detail ?? message;
        IsProblem = true;
    }

    public void Clear()
    {
        _fade.Stop();
        Text = "";
        Detail = "";
        IsProblem = false;
    }

    /// <summary>"1 slide" / "8 slides" for the messages that count things.</summary>
    public static string Count(int n, string noun) => $"{n} {noun}{(n == 1 ? "" : "s")}";
}
