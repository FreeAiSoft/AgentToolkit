using System.Runtime.Serialization;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;

namespace Agent.Core.Models
{
    /// <summary>Chat tab view: the active conversation or the history list.</summary>
    public enum ChatViewMode
    {
        /// <summary>The active conversation is shown.</summary>
        Conversation,

        /// <summary>The list of saved conversations is shown.</summary>
        History
    }

    /// <summary>How Markdown is rendered in chat result cards and the documentation viewer.</summary>
    public enum MarkdownRenderMode
    {
        /// <summary>Legacy renderer: StackPanel of TextBlock elements (per-block "Copy" menu, no text selection).</summary>
        Legacy,

        /// <summary>Selectable FlowDocument renderer: mouse text selection and Ctrl+C, like a browser.</summary>
        FlowDocument
    }

    /// <summary>Main tabs of the Agent Chat window.</summary>
    public enum MainTab
    {
        /// <summary>Agent chat.</summary>
        Chat,

        /// <summary>Specification import/parsing.</summary>
        Spec,

        /// <summary>Knowledge base.</summary>
        [EnumMember(Value = "Knowledge base")]
        KnowledgeBase,

        /// <summary>Extension settings.</summary>
        Settings,

        /// <summary>Package gallery.</summary>
        Packages,

        /// <summary>Hidden controls gallery (debug).</summary>
        Controls
    }

    /// <summary>
    /// Per-session UI state persisted between Visual Studio sessions. Data only: the store
    /// (see <c>IUiStateStore</c>) decides where the file lives and how it is serialized.
    /// </summary>
    public class UiStateData
    {
        /// <summary>Chat tab view: Conversation or History.</summary>
        [JsonConverter(typeof(StringEnumConverter))]
        public ChatViewMode ChatViewMode { get; set; }

        /// <summary>Id of the active conversation, or empty when none.</summary>
        public string LastConversationId { get; set; } = "";

        /// <summary>Agent mode: Plan or Act.</summary>
        [JsonConverter(typeof(StringEnumConverter))]
        public AgentMode AgentMode { get; set; }

        /// <summary>How Markdown is rendered in chat result cards and the documentation viewer.</summary>
        [JsonConverter(typeof(StringEnumConverter))]
        public MarkdownRenderMode MarkdownRenderMode { get; set; }

        /// <summary>Active main tab.</summary>
        [JsonConverter(typeof(StringEnumConverter))]
        public MainTab ActiveTab { get; set; }
    }
}
