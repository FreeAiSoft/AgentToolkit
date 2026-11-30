using System.Collections.ObjectModel;
using Agent.Mvvm;

using Agent.Core.Services;


namespace Agent.Models
{
    /// <summary>
    /// One toggleable RPA-domain agent tool shown on the Settings в†’ RPA tab.
    /// The name matches the real tool name registered by the agent tool factory.
    /// </summary>
    public sealed class AgentToolToggleItem : BaseModel
    {
        public AgentToolToggleItem(string name, string group, string description, bool mutates, bool isEnabled)
            : this(name, group, description, mutates, isEnabled, isAvailable: true)
        {
        }

        public AgentToolToggleItem(string name, string group, string description, bool mutates, bool isEnabled, bool isAvailable)
        {
            Name = name;
            Group = group;
            Description = description;
            Mutates = mutates;
            _isEnabled = isEnabled;
            IsAvailable = isAvailable;
        }

        public string Name { get; }
        public string Group { get; }
        public string Description { get; }
        public bool Mutates { get; }
        public bool IsAvailable { get; }

        /// <summary>Description shown in the grid; unavailable tools carry an explicit note.</summary>
        public string DisplayDescription =>
            IsAvailable ? Description : Description + "  (недоступен в этом хосте)";

        private bool _isEnabled;
        public bool IsEnabled
        {
            get => _isEnabled;
            set => SetProperty(ref _isEnabled, value);
        }
    }

    /// <summary>A named group of <see cref="AgentToolToggleItem"/> entries (RPA / Spec / KB / RPA convert).</summary>
    public sealed class AgentToolToggleGroup
    {
        public AgentToolToggleGroup(string name)
        {
            Name = name;
            Items = new ObservableCollection<AgentToolToggleItem>();
        }

        public string Name { get; }
        public ObservableCollection<AgentToolToggleItem> Items { get; }
    }
}
