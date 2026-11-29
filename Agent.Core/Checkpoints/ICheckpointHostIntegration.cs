using System.Threading.Tasks;

namespace Agent.Core.Checkpoints
{
    /// <summary>
    /// Host-provided environment seam for <see cref="CheckpointController"/>. The toolkit owns
    /// when and what to snapshot/restore; the host only supplies the workspace/state locations
    /// and how to persist unsaved host documents right before a snapshot.
    /// </summary>
    public interface ICheckpointHostIntegration
    {
        /// <summary>Absolute path to the workspace (solution/repository) root being snapshotted.</summary>
        string GetSolutionDirectory();

        /// <summary>Absolute base directory where the shadow git repositories are stored.</summary>
        string GetStateDirectory();

        /// <summary>
        /// Persists unsaved host documents before a snapshot (IDE-specific). Return <c>false</c>
        /// to decline the snapshot; the controller then aborts <see cref="CheckpointController.SaveCheckpointAsync"/>
        /// and returns <c>null</c>.
        /// </summary>
        Task<bool> SaveAllDocumentsAsync();
    }
}
