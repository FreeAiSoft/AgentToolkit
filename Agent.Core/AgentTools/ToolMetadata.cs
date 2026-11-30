using Agent.Core.Models;

namespace Agent.Core.AgentTools
{
    /// <summary>Category and availability helpers shared by the tool registry and the settings UI.</summary>
    public static class ToolMetadata
    {
        /// <summary>Category used for tools that do not declare one.</summary>
        public const string DefaultCategory = "Other";

        /// <summary>Resolves the display category for a tool; never null or whitespace.</summary>
        public static string CategoryOf(IAgentTool tool)
        {
            var category = (tool as IHasToolCategory)?.Category;
            if (!string.IsNullOrWhiteSpace(category))
                return category;

            // MCP tools are recognized by their permission and grouped under a dedicated category.
            if (tool != null && tool.Permission == AgentPermissions.Mcp)
                return "MCP";
            return DefaultCategory;
        }

        /// <summary>True when the tool has a real implementation in this host.</summary>
        public static bool IsAvailable(IAgentTool tool)
            => !(tool is IHasToolAvailability availability) || availability.IsAvailable;
    }
}
