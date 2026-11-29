namespace Agent.Toolkit.Wpf.Controls
{
    /// <summary>
    /// Identifies a toast owned by <see cref="ChatControl"/>. Hosts show and hide toasts by
    /// calling the <c>Show*Toast</c> / <see cref="ChatControl.HideToast"/> methods on
    /// <see cref="ChatControl"/>; they no longer inject banner content into the chat view.
    /// </summary>
    public enum ChatToastSlot
    {
        /// <summary>Voice-input failure toast (microphone / speech-to-text).</summary>
        VoiceError,
        /// <summary>Warning about chat options.</summary>
        OptionsWarning,
        /// <summary>Result bar shown after a commit.</summary>
        CommitResult,
        /// <summary>Error toast shown when a checkpoint restore fails.</summary>
        CheckpointRestoreError,
        /// <summary>Warning toast shown when the prompt cache was lost.</summary>
        PromptCacheLoss,
    }
}
