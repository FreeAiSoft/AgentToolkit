using System.Collections.Generic;
using Agent.Core.Models;
using Agent.Core.Stores;
using Agent.Models;
using Agent.Toolkit.Wpf.Controls;

namespace Agent.Toolkit.Wpf.Design
{
    /// <summary>
    /// Design-time sample data for the XAML designer. These members are referenced only through
    /// the <c>d:</c> namespace in XAML (<c>d:DataContext="{x:Static design:DesignTimeChatData.X}"</c>),
    /// so they never run in the production application. Each getter returns a fresh, filled
    /// instance so the designer shows a representative message of the matching kind.
    /// </summary>
    public static class DesignTimeChatData
    {
        public static ChatMessage UserMessage => new ChatMessage
        {
            Kind = ChatMessageKind.User,
            Text = "Please refactor the login flow and add validation for empty fields."
        };

        public static ChatMessage AgentTextMessage => new ChatMessage
        {
            Kind = ChatMessageKind.AgentText,
            Mode = "Act",
            Reasoning = "The login form currently submits without validating the input. I will add a guard for empty username/password and a clear error message.",
            Text = "I updated the login flow. The form now validates both fields and shows an inline error when either is empty.\n\n- Added `ValidateLogin`\n- Added the `LoginError` binding\n- Covered both cases with tests"
        };

        public static ChatMessage ToolCallMessage => new ChatMessage
        {
            Kind = ChatMessageKind.ToolCall,
            Payload = new ToolCallPayload
            {
                ToolName = "run_commands",
                Result = "dotnet build succeeded\r\n  0 Error(s)"
            }
        };

        public static ChatMessage ToolBlockedMessage => new ChatMessage
        {
            Kind = ChatMessageKind.ToolBlocked,
            Payload = new ToolCallPayload
            {
                ToolName = "edit_files",
                Blocked = true,
                Result = ""
            }
        };

        public static ChatMessage ErrorMessage => new ChatMessage
        {
            Kind = ChatMessageKind.Error,
            Text = "The workspace could not be resolved because no solution is open."
        };

        public static ChatMessage SystemNoticeMessage => new ChatMessage
        {
            Kind = ChatMessageKind.SystemNotice,
            Text = "Chat history loaded: 3 saved conversations."
        };

        public static ChatMessage CompactionMessage => new ChatMessage
        {
            Kind = ChatMessageKind.Compaction,
            Text = "Context compacted to keep the most recent 6 messages."
        };

        public static ChatMessage ModeSwitchMessage => new ChatMessage
        {
            Kind = ChatMessageKind.ModeSwitch,
            Mode = "Act"
        };

        public static ChatMessage DiffEditMessage => new ChatMessage
        {
            Kind = ChatMessageKind.DiffEdit,
            Text = "```diff\r\n- var name = input.Text;\r\n+ var name = input.Text.Trim();\r\n```"
        };

        public static ChatMessage QuestionMessage => new ChatMessage
        {
            Kind = ChatMessageKind.Question,
            Payload = new QuestionPayload
            {
                Question = "Which provider should be used for this workspace?",
                Options = new List<string> { "OpenAI", "Anthropic", "Azure OpenAI" }
            }
        };

        public static ChatMessage ApprovalMessage => new ChatMessage
        {
            Kind = ChatMessageKind.Approval,
            Payload = new ApprovalPayload
            {
                ToolName = "edit_files",
                Description = "Modify Program.cs to add the startup validation call."
            }
        };

        public static ChatMessage SubagentMessage => new ChatMessage
        {
            Kind = ChatMessageKind.Subagent,
            Payload = new SubagentPayload
            {
                Item = new SubagentStatusItem
                {
                    Prompt = "Explore the repository and summarize the test coverage.",
                    Status = "running",
                    ToolCalls = 2,
                    LatestToolCall = "search_codebase"
                }
            }
        };

        public static ChatMessage CheckpointMessage => new ChatMessage
        {
            Kind = ChatMessageKind.Checkpoint,
            Payload = new CheckpointPayload
            {
                CommitHash = "9f2c4a1b7e3d",
                Message = "Checkpoint after login validation",
                HasDiff = true,
                HasChanges = true
            }
        };

        public static ChatMessage ResultAnswerPlanMessage => new ChatMessage
        {
            Kind = ChatMessageKind.ResultAnswerPlan,
            Mode = "Plan",
            Reasoning = "Plan mode: no files will be modified. The agent first proposes the smallest change set and waits for approval.",
            Text = "## Proposed plan\n\n1. Add validation to the login view model.\n2. Wire the error template.\n3. Run the existing login tests."
        };

        public static ChatMessage ResultAnswerActMessage => new ChatMessage
        {
            Kind = ChatMessageKind.ResultAnswerAct,
            Mode = "Act",
            Reasoning = "Act mode: the agent applied the change set directly.",
            Text = "## Applied changes\n\n- `LoginViewModel.cs`\n- `LoginView.xaml`\n\nBuild and tests are green."
        };

        public static ChatMessage ResultAnswerHelpMessage => new ChatMessage
        {
            Kind = ChatMessageKind.ResultAnswerHelp,
            Mode = "Help",
            Reasoning = "Help mode: the agent answers questions from the documentation and explains features without touching the project.",
            Text = "## Documentation\n\n- Use `Plan` to explore safely.\n- Use `Act` to apply changes.\n\nAsk me anything about the toolkit."
        };

        /// <summary>Filled chat model bound by <c>ChatControl.xaml</c> in the designer.</summary>
        public static ChatModel Chat => CreateChat();

        /// <summary>Settings view model bound by <c>SettingsControl.xaml</c> in the designer.</summary>
        public static SettingsViewModel Settings => CreateSettingsViewModel();

        private static ChatModel CreateChat()
        {
            var model = new ChatModel(new InMemoryChatHistoryStore());
            model.Run();

            model.AppendMessage(UserMessage);
            model.AppendMessage(AgentTextMessage);
            model.AppendMessage(ToolCallMessage);
            model.AppendMessage(QuestionMessage);
            model.AppendMessage(ApprovalMessage);
            model.AppendMessage(SubagentMessage);

            return model;
        }

        private static SettingsViewModel CreateSettingsViewModel()
        {
            var model = new SettingsModel(new InMemorySettingsStore());
            model.Run();
            return new SettingsViewModel(model);
        }
    }
}
