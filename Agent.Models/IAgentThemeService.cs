using System;

namespace Agent.Models
{
    /// <summary>
    /// UI-free contract for the shared dark/light palette. The WPF toolkit implements this with
    /// <c>AgentThemeManager</c> (which remains a static facade); exposing the contract here lets
    /// hosts switch the theme through a stable interface and lets tests inject a fake service
    /// without a WPF <see cref="System.Windows.Application"/>.
    /// </summary>
    public interface IAgentThemeService
    {
        /// <summary>Who owns the toolkit theme (Manual = toolkit, Auto = host).</summary>
        AgentThemeMode Mode { get; }

        /// <summary>Currently applied base theme: "Dark" or "Light".</summary>
        string Current { get; }

        /// <summary>Selects who owns the toolkit theme.</summary>
        void SetMode(AgentThemeMode mode);

        /// <summary>
        /// Applies a base theme by name ("Dark" / "Light", case-insensitive). Honored only in
        /// <see cref="AgentThemeMode.Auto"/> mode; in Manual mode the call is ignored.
        /// </summary>
        void Apply(string baseTheme);

        /// <summary>
        /// Applies the light theme when <paramref name="light"/> is true, otherwise the dark theme.
        /// Honored only in <see cref="AgentThemeMode.Auto"/> mode; in Manual mode the call is ignored.
        /// </summary>
        void Apply(bool light);

        /// <summary>Raised after the palette has been swapped.</summary>
        event EventHandler ThemeChanged;
    }
}
