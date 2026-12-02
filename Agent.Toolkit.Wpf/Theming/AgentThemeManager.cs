using System;
using Agent.Models;

namespace Agent.Toolkit.Wpf.Theming
{
    /// <summary>
    /// Static facade over the shared dark/light palette service. All logic lives in
    /// <see cref="AgentThemeService"/> (the <see cref="IAgentThemeService"/> implementation); this
    /// class keeps the original static surface (<c>SetMode</c> / <c>Apply</c> / <c>Current</c> /
    /// <c>ThemeChanged</c> / <c>EnsureInitialized</c>) for backwards compatibility and forwards
    /// every call to the singleton instance.
    /// </summary>
    public static class AgentThemeManager
    {
        /// <summary>The injectable theme service backing this facade.</summary>
        public static IAgentThemeService Service => AgentThemeService.Instance;

        /// <summary>Currently applied base theme: "Dark" or "Light".</summary>
        public static string Current => AgentThemeService.Instance.Current;

        /// <summary>Who owns the toolkit theme (see <see cref="AgentThemeMode"/>).</summary>
        public static AgentThemeMode Mode => AgentThemeService.Instance.Mode;

        /// <summary>
        /// Selects who owns the toolkit theme.
        /// <list type="bullet">
        /// <item><see cref="AgentThemeMode.Manual"/>: only the SettingsControl "Theme" combo applies the
        /// theme; host calls to <see cref="Apply(string)"/> are ignored.</item>
        /// <item><see cref="AgentThemeMode.Auto"/>: the host owns the theme and applies it through
        /// <see cref="Apply(string)"/>; SettingsControl only reflects it and never overrides it.</item>
        /// </list>
        /// </summary>
        public static void SetMode(AgentThemeMode mode) => AgentThemeService.Instance.SetMode(mode);

        /// <summary>Raised after the palette has been swapped.</summary>
        public static event EventHandler ThemeChanged
        {
            add => AgentThemeService.Instance.ThemeChanged += value;
            remove => AgentThemeService.Instance.ThemeChanged -= value;
        }

        /// <summary>
        /// Seeds the default (dark) palette if it has not been registered yet. Called by the toolkit
        /// controls so they keep working even when the host forgets to apply a theme at startup.
        /// </summary>
        public static void EnsureInitialized() => AgentThemeService.Instance.EnsureInitialized();

        /// <summary>
        /// Host contract: applies a base theme by name ("Dark" / "Light", case-insensitive).
        /// Honored only in <see cref="AgentThemeMode.Auto"/> mode; in Manual mode the call is ignored.
        /// </summary>
        public static void Apply(string baseTheme) => AgentThemeService.Instance.Apply(baseTheme);

        /// <summary>
        /// Host contract: applies the light theme when <paramref name="light"/> is true, otherwise the dark theme.
        /// Honored only in <see cref="AgentThemeMode.Auto"/> mode; in Manual mode the call is ignored.
        /// </summary>
        public static void Apply(bool light) => AgentThemeService.Instance.Apply(light);

        /// <summary>Host contract: applies the dark theme (Auto mode only).</summary>
        public static void ApplyDark() => AgentThemeService.Instance.ApplyDark();

        /// <summary>Host contract: applies the light theme (Auto mode only).</summary>
        public static void ApplyLight() => AgentThemeService.Instance.ApplyLight();

        /// <summary>
        /// Toolkit contract: applies the theme owned by the SettingsControl "Theme" combo.
        /// Honored only in <see cref="AgentThemeMode.Manual"/> mode; in Auto mode the call is ignored.
        /// </summary>
        internal static void ApplyFromSettings(string baseTheme) => AgentThemeService.Instance.ApplyFromSettings(baseTheme);

        internal static void ApplyFromSettings(bool light) => AgentThemeService.Instance.ApplyFromSettings(light);

        /// <summary>
        /// Toolkit contract: true when the persisted ownership mode may be applied over the current
        /// runtime mode (see <see cref="ThemeModeState.ShouldApplyPersistedMode"/>).
        /// </summary>
        internal static bool ShouldApplyPersistedMode(AgentThemeMode persistedMode)
            => AgentThemeService.Instance.ShouldApplyPersistedMode(persistedMode);
    }
}
