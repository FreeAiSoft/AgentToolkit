using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Agent.Core.Checkpoints
{
    /// <summary>
    /// UI-free owner of the <see cref="ICheckpointService"/> lifecycle for one
    /// (taskId, workspace) pair. The host supplies <see cref="ICheckpointHostIntegration"/>
    /// (workspace/state paths + how to save unsaved documents); the controller decides when a
    /// snapshot is taken, restores a commit and raises UI-indicator events.
    /// </summary>
    public sealed class CheckpointController : IDisposable
    {
        private readonly ICheckpointHostIntegration _integration;
        private readonly Func<CheckpointServiceOptions, ICheckpointService> _serviceFactory;
        private ICheckpointService _service;
        private string _serviceTaskId;
        private string _serviceWorkspace;
        private bool _disposed;

        public CheckpointController(ICheckpointHostIntegration integration)
            : this(integration, null)
        {
        }

        internal CheckpointController(ICheckpointHostIntegration integration, Func<CheckpointServiceOptions, ICheckpointService> serviceFactory)
        {
            _integration = integration ?? throw new ArgumentNullException(nameof(integration));
            _serviceFactory = serviceFactory ?? (options => new CheckpointService(options));
        }

        /// <summary>Conversation/task id that scopes the checkpoint repository. Empty/null selects <c>"default"</c>.</summary>
        public string TaskId { get; set; }

        /// <summary>Raised after a snapshot was committed successfully (never raised for an empty/no-op save).</summary>
        public event EventHandler<CheckpointSavedEventArgs> CheckpointSaved;

        /// <summary>Raised after a restore completed successfully.</summary>
        public event EventHandler<CheckpointRestoredEventArgs> CheckpointRestored;

        /// <summary>Raised immediately before a restore is performed (for UI preparation/confirmation).</summary>
        public event EventHandler<CheckpointRestoreRequestedEventArgs> CheckpointRestoreRequested;

        /// <summary>Raised after a diff has been computed, carrying the result (for the diff viewer).</summary>
        public event EventHandler<DiffOpenRequestedEventArgs> DiffOpenRequested;

        /// <summary>
        /// Saves unsaved host documents through <see cref="ICheckpointHostIntegration.SaveAllDocumentsAsync"/>,
        /// initializes the checkpoint service when needed and creates a snapshot.
        /// </summary>
        /// <returns>
        /// The save result, or <c>null</c> when the host declined the snapshot
        /// (<see cref="ICheckpointHostIntegration.SaveAllDocumentsAsync"/> returned <c>false</c>).
        /// </returns>
        public async Task<CheckpointSaveResult> SaveCheckpointAsync(string message, bool allowEmpty, CancellationToken ct = default)
        {
            var service = GetOrCreateService();

            if (!await _integration.SaveAllDocumentsAsync().ConfigureAwait(false))
                return null;

            await EnsureInitializedAsync(service, ct).ConfigureAwait(false);

            var result = await service.SaveAsync(message, allowEmpty, ct).ConfigureAwait(false);
            if (result != null && !result.IsEmpty && !string.IsNullOrEmpty(result.CommitHash))
            {
                var checkpoints = service.Checkpoints;
                CheckpointSaved?.Invoke(this, new CheckpointSavedEventArgs
                {
                    Result = result,
                    Checkpoint = checkpoints.Count > 0 ? checkpoints[checkpoints.Count - 1] : null,
                });
            }

            return result;
        }

        /// <summary>Restores a previously saved checkpoint commit and raises the request/restored events.</summary>
        public async Task RestoreCheckpointAsync(string commitHash, CancellationToken ct = default)
        {
            var service = GetOrCreateService();
            await EnsureInitializedAsync(service, ct).ConfigureAwait(false);

            CheckpointRestoreRequested?.Invoke(this, new CheckpointRestoreRequestedEventArgs { CommitHash = commitHash });
            await service.RestoreAsync(commitHash, ct).ConfigureAwait(false);
            CheckpointRestored?.Invoke(this, new CheckpointRestoredEventArgs { CommitHash = commitHash });
        }

        /// <summary>Computes the before/after diff between two checkpoints and raises <see cref="DiffOpenRequested"/>.</summary>
        public async Task<IReadOnlyList<CheckpointDiff>> GetDiffAsync(string from, string to, CancellationToken ct = default)
        {
            var service = GetOrCreateService();
            await EnsureInitializedAsync(service, ct).ConfigureAwait(false);

            var diffs = await service.GetDiffAsync(from, to, ct).ConfigureAwait(false);
            DiffOpenRequested?.Invoke(this, new DiffOpenRequestedEventArgs { From = from, To = to, Diffs = diffs });
            return diffs;
        }

        /// <summary>Disposes the current service and forgets the cached (taskId, workspace) pair.</summary>
        public void Reset()
        {
            DisposeService();
        }

        /// <inheritdoc />
        public void Dispose()
        {
            if (_disposed)
                return;

            _disposed = true;
            DisposeService();
        }

        private ICheckpointService GetOrCreateService()
        {
            ThrowIfDisposed();

            var workspace = NormalizePath(_integration.GetSolutionDirectory());
            if (string.IsNullOrWhiteSpace(workspace))
                throw new InvalidOperationException("ICheckpointHostIntegration.GetSolutionDirectory() returned an empty workspace path.");

            var stateDir = NormalizePath(_integration.GetStateDirectory());
            if (string.IsNullOrWhiteSpace(stateDir))
                throw new InvalidOperationException("ICheckpointHostIntegration.GetStateDirectory() returned an empty state path.");

            var taskId = string.IsNullOrWhiteSpace(TaskId) ? "default" : TaskId;

            if (_service != null
                && string.Equals(_serviceTaskId, taskId, StringComparison.Ordinal)
                && ArePathsEqual(_serviceWorkspace, workspace))
            {
                return _service;
            }

            DisposeService();
            _service = _serviceFactory(new CheckpointServiceOptions
            {
                TaskId = taskId,
                WorkspaceDir = workspace,
                StateDir = stateDir,
            });
            _serviceTaskId = taskId;
            _serviceWorkspace = workspace;
            return _service;
        }

        private static async Task EnsureInitializedAsync(ICheckpointService service, CancellationToken ct)
        {
            if (!service.IsInitialized)
                await service.InitializeAsync(ct).ConfigureAwait(false);
        }

        private void DisposeService()
        {
            try { _service?.Dispose(); } catch { /* best-effort */ }
            _service = null;
            _serviceTaskId = null;
            _serviceWorkspace = null;
        }

        private void ThrowIfDisposed()
        {
            if (_disposed)
                throw new ObjectDisposedException(nameof(CheckpointController));
        }

        private static string NormalizePath(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return null;

            try
            {
                var full = Path.GetFullPath(path);
                if (full.Length > 3)
                    full = full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                return full;
            }
            catch
            {
                return path;
            }
        }

        private static bool ArePathsEqual(string a, string b)
        {
            return string.Equals(NormalizePath(a), NormalizePath(b), StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>Payload for <see cref="CheckpointController.CheckpointSaved"/>.</summary>
    public sealed class CheckpointSavedEventArgs : EventArgs
    {
        /// <summary>The save result (<see cref="CheckpointSaveResult.CommitHash"/>/IsEmpty).</summary>
        public CheckpointSaveResult Result { get; set; }

        /// <summary>The appended checkpoint, or <c>null</c> when the service did not expose it.</summary>
        public Checkpoint Checkpoint { get; set; }
    }

    /// <summary>Payload for <see cref="CheckpointController.CheckpointRestored"/>.</summary>
    public sealed class CheckpointRestoredEventArgs : EventArgs
    {
        /// <summary>The commit hash that was restored.</summary>
        public string CommitHash { get; set; }
    }

    /// <summary>Payload for <see cref="CheckpointController.CheckpointRestoreRequested"/>.</summary>
    public sealed class CheckpointRestoreRequestedEventArgs : EventArgs
    {
        /// <summary>The commit hash being requested for restore.</summary>
        public string CommitHash { get; set; }
    }

    /// <summary>Payload for <see cref="CheckpointController.DiffOpenRequested"/>.</summary>
    public sealed class DiffOpenRequestedEventArgs : EventArgs
    {
        /// <summary>The starting reference.</summary>
        public string From { get; set; }

        /// <summary>The ending reference.</summary>
        public string To { get; set; }

        /// <summary>The computed before/after diffs.</summary>
        public IReadOnlyList<CheckpointDiff> Diffs { get; set; }
    }
}
