using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;

namespace Agent.Toolkit.Wpf.Theming
{
    /// <summary>
    /// Re-themes WPF's built-in TextBox/PasswordBox context menu (Cut/Copy/Paste).
    /// WPF creates that menu in code as an internal <c>EditorContextMenu : ContextMenu</c> with
    /// internal <c>EditorMenuItem : MenuItem</c> entries, so the implicit
    /// <c>ContextMenu</c>/<c>MenuItem</c> styles in <c>AgentTheme.xaml</c> cannot reach it (implicit
    /// styles match the exact target type only). The stock menu therefore paints with the system
    /// light palette regardless of the active theme.
    /// <para>
    /// This helper replaces the implicit default menu with an equivalent themed menu: Cut/Copy/Paste
    /// items bound to the owning control, a dark/light popup template, and DynamicResource brushes
    /// that follow <c>AgentThemeManager</c> palette swaps live. A control with an explicitly set
    /// <c>ContextMenu</c> (including an explicit <c>null</c> to disable the menu) is left untouched.
    /// </para>
    /// </summary>
    internal static class TextBoxContextMenuTheme
    {
        private static bool _installed;

        /// <summary>
        /// Registers the class handlers that attach the themed menu. Idempotent; called from
        /// <see cref="AgentThemeService"/>'s constructor so it happens once, before any text control
        /// is created, on the first theme-service access.
        /// </summary>
        public static void EnsureInstalled()
        {
            if (_installed)
                return;

            _installed = true;

            // TextBoxBase covers TextBox and RichTextBox; PasswordBox is a separate branch.
            // ContextMenuOpening fires on every right-click (unlike Loaded, which WPF skips for
            // subtrees that have no listeners), so installing the menu here is deterministic.
            EventManager.RegisterClassHandler(
                typeof(TextBoxBase),
                FrameworkElement.ContextMenuOpeningEvent,
                new ContextMenuEventHandler(OnContextMenuOpening));

            EventManager.RegisterClassHandler(
                typeof(PasswordBox),
                FrameworkElement.ContextMenuOpeningEvent,
                new ContextMenuEventHandler(OnContextMenuOpening));
        }

        private static void OnContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            var control = sender as Control;
            if (control == null)
                return;

            // Only take over the implicit default menu. An explicit local value (a custom menu, or
            // null to disable the menu entirely) is respected and left alone. After the first install
            // this local value is our own menu, so the same instance is reused.
            if (control.ReadLocalValue(FrameworkElement.ContextMenuProperty) != DependencyProperty.UnsetValue)
                return;

            control.ContextMenu = BuildMenu(control);
        }

        private static ContextMenu BuildMenu(Control target)
        {
            var menu = new ContextMenu
            {
                BorderThickness = new Thickness(1),
                Padding = new Thickness(0, 3, 0, 3),
                Template = BuildMenuTemplate(),
                UseLayoutRounding = true,
                SnapsToDevicePixels = true
            };
            menu.SetResourceReference(Control.BackgroundProperty, "Theme.Panel");
            menu.SetResourceReference(Control.BorderBrushProperty, "Theme.Border");
            menu.SetResourceReference(Control.ForegroundProperty, "Theme.Text");

            menu.Items.Add(BuildItem(ApplicationCommands.Cut, target));
            menu.Items.Add(BuildItem(ApplicationCommands.Copy, target));
            menu.Items.Add(BuildItem(ApplicationCommands.Paste, target));
            return menu;
        }

        private static MenuItem BuildItem(RoutedCommand command, Control target)
        {
            // Header and InputGestureText are derived from the command's localized text and gestures,
            // and IsEnabled follows CanExecute(target): read-only controls show only Copy, and
            // PasswordBox keeps Cut disabled exactly like the stock menu.
            return new MenuItem
            {
                Command = command,
                CommandTarget = target,
                Style = BuildMenuItemStyle()
            };
        }

        /// <summary>
        /// Dark/light popup chrome. Without it the default WPF template paints a light surface with
        /// rounded corners, which is exactly what shows up in front of the themed menu.
        /// </summary>
        private static ControlTemplate BuildMenuTemplate()
        {
            const string xaml =
                "<ControlTemplate TargetType='ContextMenu' " +
                "xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' " +
                "xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>" +
                "<Border Background='{DynamicResource Theme.Panel}' BorderBrush='{DynamicResource Theme.Border}' " +
                "BorderThickness='{TemplateBinding BorderThickness}' CornerRadius='2' " +
                "Padding='{TemplateBinding Padding}' SnapsToDevicePixels='True'>" +
                "<StackPanel IsItemsHost='True' KeyboardNavigation.DirectionalNavigation='Cycle'/>" +
                "</Border>" +
                "</ControlTemplate>";

            return (ControlTemplate)XamlReader.Parse(xaml);
        }

        /// <summary>Menu item look that matches the shared theme palette.</summary>
        private static Style BuildMenuItemStyle()
        {
            var template = (ControlTemplate)XamlReader.Parse(
                "<ControlTemplate TargetType='MenuItem' " +
                "xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' " +
                "xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>" +
                "<Grid SnapsToDevicePixels='True'>" +
                "<Border x:Name='Bd' Background='Transparent' Padding='10,5'>" +
                "<Grid>" +
                "<Grid.ColumnDefinitions>" +
                "<ColumnDefinition Width='*'/>" +
                "<ColumnDefinition Width='Auto'/>" +
                "</Grid.ColumnDefinitions>" +
                "<ContentPresenter Grid.Column='0' ContentSource='Header' RecognizesAccessKey='True' VerticalAlignment='Center'/>" +
                "<TextBlock Grid.Column='1' Text='{TemplateBinding InputGestureText}' Margin='24,0,0,0' " +
                "VerticalAlignment='Center' Foreground='{DynamicResource Theme.TextSecondary}'/>" +
                "</Grid>" +
                "</Border>" +
                "</Grid>" +
                "<ControlTemplate.Triggers>" +
                "<Trigger Property='IsHighlighted' Value='True'>" +
                "<Setter TargetName='Bd' Property='Background' Value='{DynamicResource Theme.ControlHover}'/>" +
                "</Trigger>" +
                "<Trigger Property='IsEnabled' Value='False'>" +
                "<Setter Property='Foreground' Value='{DynamicResource Theme.TextSecondary}'/>" +
                "</Trigger>" +
                "</ControlTemplate.Triggers>" +
                "</ControlTemplate>");

            var style = new Style(typeof(MenuItem));
            style.Setters.Add(new Setter(Control.TemplateProperty, template));
            style.Setters.Add(new Setter(Control.ForegroundProperty, new DynamicResourceExtension("Theme.Text")));
            style.Setters.Add(new Setter(Control.BackgroundProperty, Brushes.Transparent));
            style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(0)));
            style.Setters.Add(new Setter(Control.CursorProperty, Cursors.Arrow));
            style.Setters.Add(new Setter(FrameworkElement.MinWidthProperty, 120.0));
            return style;
        }
    }
}
