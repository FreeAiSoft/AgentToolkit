using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using Agent.Core.Checkpoints;

namespace Agent.Tests
{
    [TestFixture]
    public class CheckpointControllerTests
    {
        private string _workspace;
        private string _state;

        [SetUp]
        public void SetUp()
        {
            _workspace = Path.Combine(Path.GetTempPath(), "cp_ctrl_ws_" + Guid.NewGuid().ToString("N"));
            _state = Path.Combine(Path.GetTempPath(), "cp_ctrl_state_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_workspace);
            Directory.CreateDirectory(_state);
        }

        [TearDown]
        public void TearDown()
        {
            try { Directory.Delete(_workspace, recursive: true); } catch { }
            try { Directory.Delete(_state, recursive: true); } catch { }
        }

        [Test]
        public void Constructor_NullIntegration_Throws()
        {
            Assert.Throws<ArgumentNullException>(() => new CheckpointController(null));
        }

        [Test]
        public async Task SaveCheckpoint_HostDeclines_ReturnsNull_AndDoesNotSave()
        {
            var host = new FakeIntegration { SolutionDirectory = _workspace, StateDirectory = _state, SaveResult = false };
            var service = new FakeService();
            var controller = new CheckpointController(host, _ => service);

            var result = await controller.SaveCheckpointAsync("snapshot", allowEmpty: false);

            Assert.That(result, Is.Null);
            Assert.That(host.SaveAllCalls, Is.EqualTo(1));
            Assert.That(service.SaveCalls, Is.Zero);
        }

        [Test]
        public async Task SaveCheckpoint_InitializesSavesAndRaisesEvent()
        {
            var host = new FakeIntegration { SolutionDirectory = _workspace, StateDirectory = _state };
            var service = new FakeService { NextSaveResult = new CheckpointSaveResult { CommitHash = "abc123", IsEmpty = false } };
            var controller = new CheckpointController(host, _ => service);

            CheckpointSavedEventArgs payload = null;
            controller.CheckpointSaved += (_, e) => payload = e;

            var result = await controller.SaveCheckpointAsync("snapshot", allowEmpty: false);

            Assert.That(result.CommitHash, Is.EqualTo("abc123"));
            Assert.That(service.InitializeCalls, Is.EqualTo(1));
            Assert.That(service.SaveCalls, Is.EqualTo(1));
            Assert.That(service.LastMessage, Is.EqualTo("snapshot"));
            Assert.That(payload, Is.Not.Null);
            Assert.That(payload.Result, Is.SameAs(result));
            Assert.That(payload.Checkpoint, Is.Not.Null);
            Assert.That(payload.Checkpoint.Ref, Is.EqualTo("abc123"));
        }

        [Test]
        public async Task SaveCheckpoint_EmptyResult_DoesNotRaiseEvent()
        {
            var host = new FakeIntegration { SolutionDirectory = _workspace, StateDirectory = _state };
            var service = new FakeService { NextSaveResult = new CheckpointSaveResult { CommitHash = null, IsEmpty = true } };
            var controller = new CheckpointController(host, _ => service);

            var raised = false;
            controller.CheckpointSaved += (_, __) => raised = true;

            var result = await controller.SaveCheckpointAsync("noop", allowEmpty: false);

            Assert.That(result.IsEmpty, Is.True);
            Assert.That(raised, Is.False);
        }

        [Test]
        public async Task SaveCheckpoint_ReusesService_ForSameTaskAndWorkspace()
        {
            var host = new FakeIntegration { SolutionDirectory = _workspace, StateDirectory = _state };
            var service = new FakeService { NextSaveResult = new CheckpointSaveResult { CommitHash = "h1", IsEmpty = false } };
            var controller = new CheckpointController(host, _ => service) { TaskId = "task-42" };

            await controller.SaveCheckpointAsync("one", allowEmpty: false);
            await controller.SaveCheckpointAsync("two", allowEmpty: false);

            Assert.That(service.SaveCalls, Is.EqualTo(2));
            Assert.That(service.InitializeCalls, Is.EqualTo(1), "service must be initialized only once");
            Assert.That(service.Disposed, Is.False);
        }

        [Test]
        public async Task SaveCheckpoint_RecreatesService_WhenTaskChanges()
        {
            var host = new FakeIntegration { SolutionDirectory = _workspace, StateDirectory = _state };
            var first = new FakeService { NextSaveResult = new CheckpointSaveResult { CommitHash = "h1", IsEmpty = false } };
            var second = new FakeService { NextSaveResult = new CheckpointSaveResult { CommitHash = "h2", IsEmpty = false } };
            var services = new Queue<FakeService>(new[] { first, second });
            var controller = new CheckpointController(host, _ => services.Dequeue()) { TaskId = "task-a" };

            await controller.SaveCheckpointAsync("one", allowEmpty: false);
            controller.TaskId = "task-b";
            await controller.SaveCheckpointAsync("two", allowEmpty: false);

            Assert.That(first.SaveCalls, Is.EqualTo(1));
            Assert.That(second.SaveCalls, Is.EqualTo(1));
            Assert.That(first.Disposed, Is.True, "the previous service must be disposed on task switch");
        }

        [Test]
        public async Task RestoreCheckpoint_RaisesRequestedThenRestored()
        {
            var host = new FakeIntegration { SolutionDirectory = _workspace, StateDirectory = _state };
            var service = new FakeService();
            var controller = new CheckpointController(host, _ => service);

            var order = new List<string>();
            controller.CheckpointRestoreRequested += (_, e) => order.Add("requested:" + e.CommitHash);
            controller.CheckpointRestored += (_, e) => order.Add("restored:" + e.CommitHash);

            await controller.RestoreCheckpointAsync("abc123");

            Assert.That(service.RestoreCalls, Is.EqualTo(1));
            Assert.That(service.LastCommitHash, Is.EqualTo("abc123"));
            Assert.That(order, Is.EqualTo(new[] { "requested:abc123", "restored:abc123" }));
        }

        [Test]
        public async Task GetDiff_RaisesDiffOpenRequested()
        {
            var host = new FakeIntegration { SolutionDirectory = _workspace, StateDirectory = _state };
            var service = new FakeService
            {
                NextDiffs = new List<CheckpointDiff>
                {
                    new CheckpointDiff { RelativePath = "a.txt", Before = "1", After = "2" }
                }
            };
            var controller = new CheckpointController(host, _ => service);

            DiffOpenRequestedEventArgs payload = null;
            controller.DiffOpenRequested += (_, e) => payload = e;

            var diffs = await controller.GetDiffAsync("from", "to");

            Assert.That(diffs, Has.Count.EqualTo(1));
            Assert.That(payload, Is.Not.Null);
            Assert.That(payload.From, Is.EqualTo("from"));
            Assert.That(payload.To, Is.EqualTo("to"));
            Assert.That(payload.Diffs, Is.SameAs(diffs));
        }

        [Test]
        public async Task Reset_DisposesService_AndRecreates()
        {
            var host = new FakeIntegration { SolutionDirectory = _workspace, StateDirectory = _state };
            var first = new FakeService { NextSaveResult = new CheckpointSaveResult { CommitHash = "h1", IsEmpty = false } };
            var second = new FakeService { NextSaveResult = new CheckpointSaveResult { CommitHash = "h2", IsEmpty = false } };
            var services = new Queue<FakeService>(new[] { first, second });
            var controller = new CheckpointController(host, _ => services.Dequeue());

            await controller.SaveCheckpointAsync("one", allowEmpty: false);
            controller.Reset();
            await controller.SaveCheckpointAsync("two", allowEmpty: false);

            Assert.That(first.Disposed, Is.True);
            Assert.That(second.SaveCalls, Is.EqualTo(1));
        }

        [Test]
        public void GetOrCreateService_EmptyWorkspace_Throws()
        {
            var host = new FakeIntegration { SolutionDirectory = "", StateDirectory = _state };
            var controller = new CheckpointController(host, _ => new FakeService());

            Assert.ThrowsAsync<InvalidOperationException>(() => controller.SaveCheckpointAsync("m", false));
        }

        [Test]
        public void GetOrCreateService_EmptyState_Throws()
        {
            var host = new FakeIntegration { SolutionDirectory = _workspace, StateDirectory = "" };
            var controller = new CheckpointController(host, _ => new FakeService());

            Assert.ThrowsAsync<InvalidOperationException>(() => controller.SaveCheckpointAsync("m", false));
        }

        private sealed class FakeIntegration : ICheckpointHostIntegration
        {
            public string SolutionDirectory;
            public string StateDirectory;
            public bool SaveResult = true;
            public int SaveAllCalls;

            public string GetSolutionDirectory() => SolutionDirectory;

            public string GetStateDirectory() => StateDirectory;

            public Task<bool> SaveAllDocumentsAsync()
            {
                SaveAllCalls++;
                return Task.FromResult(SaveResult);
            }
        }

        private sealed class FakeService : ICheckpointService
        {
            private readonly List<Checkpoint> _checkpoints = new List<Checkpoint>();
            private bool _initialized;

            public int InitializeCalls;
            public int SaveCalls;
            public int RestoreCalls;
            public int GetDiffCalls;
            public bool Disposed;
            public string LastMessage;
            public bool LastAllowEmpty;
            public string LastCommitHash;
            public string LastFrom;
            public string LastTo;
            public CheckpointSaveResult NextSaveResult;
            public IReadOnlyList<CheckpointDiff> NextDiffs;

            public bool IsInitialized => _initialized;

            public IReadOnlyList<Checkpoint> Checkpoints => _checkpoints;

            public Task<InitResult> InitializeAsync(CancellationToken ct = default)
            {
                InitializeCalls++;
                _initialized = true;
                return Task.FromResult(new InitResult { Created = true, BaseHash = "base" });
            }

            public Task<CheckpointSaveResult> SaveAsync(string message, bool allowEmpty, CancellationToken ct = default)
            {
                SaveCalls++;
                LastMessage = message;
                LastAllowEmpty = allowEmpty;

                var result = NextSaveResult ?? new CheckpointSaveResult { CommitHash = "hash", IsEmpty = false };
                if (!result.IsEmpty && !string.IsNullOrEmpty(result.CommitHash))
                {
                    _checkpoints.Add(new Checkpoint { Ref = result.CommitHash, Sequence = _checkpoints.Count + 1, Message = message });
                }
                return Task.FromResult(result);
            }

            public Task RestoreAsync(string commitHash, CancellationToken ct = default)
            {
                RestoreCalls++;
                LastCommitHash = commitHash;
                return Task.CompletedTask;
            }

            public Task<IReadOnlyList<CheckpointDiff>> GetDiffAsync(string from, string to, CancellationToken ct = default)
            {
                GetDiffCalls++;
                LastFrom = from;
                LastTo = to;
                return Task.FromResult(NextDiffs ?? (IReadOnlyList<CheckpointDiff>)new List<CheckpointDiff>());
            }

            public Task<IReadOnlyList<Checkpoint>> GetCheckpointsAsync(CancellationToken ct = default)
            {
                return Task.FromResult((IReadOnlyList<Checkpoint>)_checkpoints);
            }

            public Task DeleteAsync(CancellationToken ct = default)
            {
                Disposed = true;
                return Task.CompletedTask;
            }

            public void Dispose()
            {
                Disposed = true;
            }
        }
    }
}
