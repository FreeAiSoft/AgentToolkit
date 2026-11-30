namespace Agent.Core.AgentTools
{
    /// <summary>
    /// Optional marker for tools that declare a display category for the Settings → Native tools
    /// toggle grid. Tools that do not implement it are grouped under
    /// <see cref="ToolMetadata.DefaultCategory"/>.
    /// </summary>
    public interface IHasToolCategory
    {
        /// <summary>Category label rendered as a table header on the Native tools settings tab.</summary>
        string Category { get; }
    }
}
