using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Agent.Core.Contracts;
using Agent.Core.Services;
using Agent.Models;
using Material.Icons;

namespace Agent.Toolkit.Wpf.Controls
{
    /// <summary>
    /// Renders a set of <see cref="HostActionDefinition"/> as Material icon buttons and routes
    /// clicks to the matching <see cref="IChatHostActions"/> handler by <see cref="HostActionDefinition.Key"/>.
    /// Actions whose key has no known handler are hidden, as are all actions when no real host
    /// actions are supplied (<c>null</c> or <see cref="NullHostActions"/>).
    /// </summary>
    public partial class HostActionBar : UserControl
    {
        private static readonly IReadOnlyDictionary<string, Action<IChatHostActions>> Handlers =
            new Dictionary<string, Action<IChatHostActions>>(StringComparer.Ordinal)
            {
                [CoreHostActions.CommitKey] = actions => actions.OpenCommitControl(),
                [CoreHostActions.BuildErrorsKey] = actions => actions.SendBuildErrors(),
                [CoreHostActions.CreateRobotKey] = actions => actions.OpenCreateRobot(),
            };

        public HostActionBar()
        {
            InitializeComponent();
            Rebuild();
        }

        /// <summary>Ordered set of action descriptors to render.</summary>
        public IEnumerable<HostActionDefinition> Actions
        {
            get => (IEnumerable<HostActionDefinition>)GetValue(ActionsProperty);
            set => SetValue(ActionsProperty, value);
        }

        public static readonly DependencyProperty ActionsProperty =
            DependencyProperty.Register(
                nameof(Actions),
                typeof(IEnumerable<HostActionDefinition>),
                typeof(HostActionBar),
                new PropertyMetadata(null, OnLayoutPropertyChanged));

        /// <summary>Host action handlers invoked when a rendered button is clicked.</summary>
        public IChatHostActions HostActions
        {
            get => (IChatHostActions)GetValue(HostActionsProperty);
            set => SetValue(HostActionsProperty, value);
        }

        public static readonly DependencyProperty HostActionsProperty =
            DependencyProperty.Register(
                nameof(HostActions),
                typeof(IChatHostActions),
                typeof(HostActionBar),
                new PropertyMetadata(null, OnLayoutPropertyChanged));

        private static void OnLayoutPropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
            => ((HostActionBar)d).Rebuild();

        private void Rebuild()
        {
            Buttons.Children.Clear();

            var actions = Actions;
            var hostActions = HostActions;
            if (actions == null || hostActions == null || hostActions is NullHostActions)
                return;

            foreach (var definition in actions)
            {
                if (definition == null)
                    continue;
                if (!Handlers.TryGetValue(definition.Key, out var handler))
                    continue;

                Buttons.Children.Add(BuildButton(definition, hostActions, handler));
            }
        }

        private Button BuildButton(HostActionDefinition definition, IChatHostActions hostActions, Action<IChatHostActions> handler)
        {
            var button = new Button
            {
                Width = 26,
                Height = 26,
                Margin = new Thickness(0, 0, 4, 4),
                Tag = definition.Key,
                ToolTip = string.IsNullOrEmpty(definition.ToolTip) ? definition.Header : definition.ToolTip,
                Style = (Style)FindResource("ChatInputActionButtonStyle"),
                Content = BuildIcon(definition.MaterialIconKey),
            };

            AutomationProperties.SetName(button, definition.Header);
            button.Click += (_, __) => handler(hostActions);
            return button;
        }

        private static Geometry TryGetGeometry(MaterialIconKind kind)
        {
            try
            {
                return MaterialIconDataProvider.Get<Geometry>(kind);
            }
            catch
            {
                return Geometry.Empty;
            }
        }

        private Path BuildIcon(string iconKey)
        {
            MaterialIconKind kind;
            if (!Enum.TryParse(iconKey, out kind))
                kind = MaterialIconKind.DotsVertical;

            var path = new Path
            {
                Width = 15,
                Height = 15,
                Stretch = Stretch.Uniform,
                Data = TryGetGeometry(kind),
            };
            path.SetResourceReference(Shape.FillProperty, "Theme.Text");
            return path;
        }
    }
}
