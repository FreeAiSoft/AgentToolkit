using System;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace Agent.Core.AgentTools
{
    /// <summary>
    /// Host-provided implementations for the native agent tools. Every slot is optional:
    /// a tool whose handler is null stays registered (so the model can see and call it), but
    /// returns a clear "not available in this host" message instead of throwing.
    /// </summary>
    public sealed class NativeToolHandlers
    {
        public Func<JObject, CancellationToken, Task<string>> ReadFiles { get; set; }
        public Func<JObject, CancellationToken, Task<string>> ListFiles { get; set; }
        public Func<JObject, CancellationToken, Task<string>> GitStatus { get; set; }
        public Func<JObject, CancellationToken, Task<string>> GitDiff { get; set; }
        public Func<JObject, CancellationToken, Task<string>> Editor { get; set; }
        public Func<JObject, CancellationToken, Task<string>> RunCommands { get; set; }
        public Func<JObject, CancellationToken, Task<string>> FetchWebContent { get; set; }
        public Func<JObject, CancellationToken, Task<string>> DownloadFile { get; set; }
        public Func<JObject, CancellationToken, Task<string>> Browser { get; set; }
        public Func<JObject, CancellationToken, Task<string>> AskQuestion { get; set; }
        public Func<JObject, CancellationToken, Task<string>> Skills { get; set; }
        public Func<JObject, CancellationToken, Task<string>> SubmitAndExit { get; set; }
        public Func<JObject, CancellationToken, Task<string>> SpawnAgent { get; set; }
        public Func<JObject, CancellationToken, Task<string>> ReadMemory { get; set; }
        public Func<JObject, CancellationToken, Task<string>> UpdateMemory { get; set; }

        /// <summary>Returns the handler registered for a tool name, or null when none is set.</summary>
        public Func<JObject, CancellationToken, Task<string>> Get(string name)
        {
            switch (name)
            {
                case "read_files": return ReadFiles;
                case "list_files": return ListFiles;
                case "git_status": return GitStatus;
                case "git_diff": return GitDiff;
                case "editor": return Editor;
                case "run_commands": return RunCommands;
                case "fetch_web_content": return FetchWebContent;
                case "download_file": return DownloadFile;
                case "browser": return Browser;
                case "ask_question": return AskQuestion;
                case "skills": return Skills;
                case "submit_and_exit": return SubmitAndExit;
                case "spawn_agent": return SpawnAgent;
                case "read_memory": return ReadMemory;
                case "update_memory": return UpdateMemory;
                default: return null;
            }
        }
    }
}
