using System;
using System.Windows;
using Agent.Models;

namespace Agent.Toolkit.Wpf.Theming
{
    /// <summary>
    /// Singleton implementation of <see cref="IAgentThemeService"/> that owns the actual palette
    /// swap. <see cref="AgentThemeManager"/> is the static facade and forwards every host/toolkit
    /// contract call here, so existing call sites keep working while hosts that prefer the
    /// interface can depend on <see cref="IAgentThemeService"/> directly.
    /// </summary>
    public sealed class AgentThemeService : IAgentThemeService
    {
        /// <summary>Shared instance used by <see cref="AgentThemeManager"/>.</summary>
        public static AgentThemeService Instance { get; } = new AgentThemeService();

        private const string ThemeWindowKey = "Theme.Window";

        private readonly object _gate = new object();
        private readonly ThemeModeState _state = new ThemeModeState();
        private ResourceDictionary _darkPalette;
        private ResourceDictionary _lightPalette;

        private AgentThemeService()
        {
            // Install the themed replacement for the stock TextBox/PasswordBox context menu before
            // any text control is loaded (see TextBoxContextMenuTheme).
            TextBoxContextMenuTheme.EnsureInstalled();
        }

        /// <inheritdoc />
        public AgentThemeMode Mode => _state.Mode;

        /// <inheritdoc />
        public string Current => _state.Current;

        /// <inheritdoc />
        public event EventHandler ThemeChanged;

        /// <inheritdoc />
        public void SetMode(AgentThemeMode mode) => _state.SetMode(mode);

        /// <summary>
        /// Seeds the default (dark) palette if it has not been registered yet. Called by the toolkit
        /// controls so they keep working even when the host forgets to apply a theme at startup.
        /// </summary>
        public void EnsureInitialized()
        {
            if (Application.Current == null)
                return;

            lock (_gate)
            {
                EnsurePalettes();
                if (!Application.Current.Resources.Contains(ThemeWindowKey))
                    WritePalette(_darkPalette, "Dark");
            }
        }

        /// <inheritdoc />
        public void Apply(string baseTheme)
        {
            Apply(string.Equals(baseTheme, "Light", StringComparison.OrdinalIgnoreCase));
        }

        /// <inheritdoc />
        public void Apply(bool light)
        {
            if (!_state.AcceptsHostApply)
                return;

            EnsurePalettes();
            WritePalette(light ? _lightPalette : _darkPalette, light ? "Light" : "Dark");
        }

        /// <summary>Host contract: applies the dark theme (Auto mode only).</summary>
        public void ApplyDark() => Apply(false);

        /// <summary>Host contract: applies the light theme (Auto mode only).</summary>
        public void ApplyLight() => Apply(true);

        /// <summary>
        /// Toolkit contract: applies the theme owned by the SettingsControl "Theme" combo.
        /// Honored only in <see cref="AgentThemeMode.Manual"/> mode; in Auto mode the call is ignored.
        /// </summary>
        internal void ApplyFromSettings(string baseTheme)
        {
            ApplyFromSettings(string.Equals(baseTheme, "Light", StringComparison.OrdinalIgnoreCase));
        }

        internal void ApplyFromSettings(bool light)
        {
            if (!_state.AcceptsToolkitApply)
                return;

            EnsurePalettes();
            WritePalette(light ? _lightPalette : _darkPalette, light ? "Light" : "Dark");
        }

        /// <summary>
        /// Toolkit contract: true when the persisted ownership mode may be applied over the current
        /// runtime mode (see <see cref="ThemeModeState.ShouldApplyPersistedMode"/>).
        /// </summary>
        internal bool ShouldApplyPersistedMode(AgentThemeMode persistedMode)
            => _state.ShouldApplyPersistedMode(persistedMode);

        private void EnsurePalettes()
        {
            if (_darkPalette == null)
                _darkPalette = LoadPalette("Theme.Dark.xaml");
            if (_lightPalette == null)
                _lightPalette = LoadPalette("Theme.Light.xaml");
        }

        private static ResourceDictionary LoadPalette(string fileName)
        {
            return new ResourceDictionary
            {
                Source = new Uri(
                    "pack://application:,,,/Agent.Toolkit.Wpf;component/Styles/" + fileName,
                    UriKind.Absolute)
            };
        }

        private void WritePalette(ResourceDictionary palette, string name)
        {
            var app = Application.Current;
            if (app == null)
            {
                _state.Record(name);
                return;
            }

            var resources = app.Resources;
            foreach (var key in palette.Keys)
            {
                resources[key] = palette[key];
            }

            if (!_state.TryChange(name))
                return;

            ThemeChanged?.Invoke(null, EventArgs.Empty);
        }
    }
}
