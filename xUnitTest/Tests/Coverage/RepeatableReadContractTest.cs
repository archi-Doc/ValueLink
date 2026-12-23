// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Tinyhand;
using ValueLink;
using Xunit;

namespace xUnitTest.Coverage;

/// <summary>
/// Provides a fixture for tests of repeatable-read snapshots, cancellation, and concurrent writers.
/// </summary>
[ValueLinkObject(Isolation = IsolationLevel.RepeatableRead)]
public partial record TrackedEntry : IStructuralObject
{
    [Link(Type = ChainType.Ordered, Primary = true, Unique = true)]
    public int Id { get; private set; }
    public int Value { get; private set; }
    public int DeleteCalls { get; private set; }
    public bool DeleteJournal { get; private set; }
    public DateTime DeleteDeadline { get; private set; }
    public bool StoreFails { get; private set; }
    IStructuralRoot? IStructuralObject.StructuralRoot { get; set; }
    IStructuralObject? IStructuralObject.StructuralParent { get; set; }
    int IStructuralObject.StructuralKey { get; set; }

    public Task<bool> StoreData(StoreMode mode) => Task.FromResult(!this.StoreFails);

    public Task DeleteData(DateTime forceDeleteAfter, bool writeJournal)
    {
        this.DeleteCalls++;
        this.DeleteJournal = writeJournal;
        this.DeleteDeadline = forceDeleteAfter;
        return Task.CompletedTask;
    }

    /// <summary>
    /// Exposes storage lifecycle operations for repeatable-read tests.
    /// </summary>
    public partial class GoshujinClass
    {
        public Task DeleteAll(DateTime deadline, bool journal) => this.GoshujinDeleteData(deadline, journal);
        public Task<bool> StoreAll(StoreMode mode) => this.GoshujinStoreData(mode);
    }
}

/// <summary>
/// Tests repeatable-read snapshots, cancellation, and concurrent writers.
/// </summary>
public class RepeatableReadContractTest
{
    [Fact]
    public async Task QueriesAndAcquisitionOverloadsRespectMissingAndObsoleteOwners()
    {
#pragma warning disable xUnit1051 // Exercise tokenless overloads on uncontended locks.
        var owner = new TrackedEntry.GoshujinClass();
        Assert.False(owner.Contains(7));
        Assert.False(owner.Contains(g => g.TryGet(7) is not null));
        Assert.Null(owner.TryGet(g => g.TryGet(7)));
        Assert.Null(owner.TryLock(g => g.TryGet(7)));
        Assert.Null(await owner.TryLockAsync(7));
        Assert.Null(await owner.TryLockAsync(g => g.TryGet(7)));
        using (var writer = await owner.TryLockAsync(7, AcquisitionMode.CreateOnly))
        {
            Assert.NotNull(writer);
            writer.Commit();
        }

        var record = owner.TryGet(7)!;
        Assert.True(owner.Contains(7));
        Assert.True(owner.Contains(g => g.TryGet(7) is not null));
        Assert.Same(record, owner.TryGet(g => g.TryGet(7)));
        Assert.Null(await owner.TryLockAsync(7, 0, AcquisitionMode.CreateOnly));
        using (var writer = owner.TryLock(g => g.TryGet(7)))
        {
            Assert.NotNull(writer);
        }

        using (var writer = await owner.TryLockAsync(g => g.TryGet(7), 0))
        {
            Assert.NotNull(writer);
        }

        using (var writer = await owner.TryLockAsync(g => g.TryGet(7)))
        {
            Assert.NotNull(writer);
        }

        using (var writer = await record.TryLockAsync())
        {
            Assert.NotNull(writer);
            writer.Value = 1;
            writer.Commit();
        }

        Assert.Null(await record.TryLockAsync(0));
        Assert.Equal(0, owner.AcquisitionCount);
        record = owner.TryGet(7)!;
        owner.State = GoshujinState.Obsolete;
        Assert.Null(owner.TryLock(7));
        Assert.Null(owner.TryLock(8, AcquisitionMode.CreateOnly));
        Assert.Null(owner.TryLock(g => g.TryGet(7)));
        Assert.Null(await owner.TryLockAsync(7, 0));
        Assert.Null(await owner.TryLockAsync(8, 0, AcquisitionMode.CreateOnly));
        Assert.Null(await owner.TryLockAsync(g => g.TryGet(7), 0));
        Assert.Null(record.TryLock());
        Assert.Null(await record.TryLockAsync());
        Assert.Equal(0, owner.AcquisitionCount);
#pragma warning restore xUnit1051
    }

    [Fact]
    public void CommitPublishesANewSnapshotAndDisposalRollsBack()
    {
        var owner = new TrackedEntry.GoshujinClass();
        using (var writer = owner.TryLock(1, AcquisitionMode.CreateOnly))
        {
            Assert.NotNull(writer);
            writer.Value = 10;
            Assert.NotNull(writer.Commit());
        }

        var snapshot = Assert.Single(owner.GetArray());
        using (var writer = owner.TryLock(1))
        {
            Assert.NotNull(writer);
            writer.Value = 20;
            Assert.Equal(10, owner.TryGet(1)!.Value);
        }

        Assert.Same(snapshot, owner.TryGet(1));
        using (var writer = owner.TryLock(1))
        {
            Assert.NotNull(writer);
            writer.Value = 30;
            Assert.NotSame(snapshot, writer.Commit());
        }

        Assert.Equal(10, snapshot.Value);
        Assert.Equal(30, owner.TryGet(1)!.Value);
        Assert.Equal(RepeatableReadObjectState.Obsolete, snapshot.State);
        Assert.Equal(0, owner.AcquisitionCount);
    }

    [Fact]
    public async Task UnownedRecordsUseOnlyTheirWriterLock()
    {
        var token = TestContext.Current.CancellationToken;
        var record = new TrackedEntry();
        using (var writer = record.TryLock())
        {
            Assert.NotNull(writer);
            Assert.Null(await record.TryLockAsync(0, token));
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(async () => await record.TryLockAsync(-2, token));
        }

        using (var writer = await record.TryLockAsync(0, token))
        {
            Assert.NotNull(writer);
            writer.Value = 3;
            var updated = writer.Commit()!;
            Assert.Equal(3, updated.Value);
            Assert.Null(updated.Goshujin);
        }

        Assert.Equal(0, record.Value);
        Assert.Equal(RepeatableReadObjectState.Obsolete, record.State);
        Assert.Null(record.TryLock());
        Assert.Null(await record.TryLockAsync(0, token));
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(0, true)]
    [InlineData(1, false)]
    [InlineData(1, true)]
    [InlineData(2, false)]
    [InlineData(2, true)]
    public async Task FailedAsyncAcquisitionDoesNotLeakSemaphoreCounts(int entryPoint, bool cancelWhileWaiting)
    {
        var owner = new TrackedEntry.GoshujinClass();
        using (var writer = owner.TryLock(1, AcquisitionMode.CreateOnly))
        {
            Assert.NotNull(writer);
            writer.Commit();
        }

        using (var held = owner.TryLock(1))
        {
            Assert.NotNull(held);
            using var timeout = await Acquire(0, TestContext.Current.CancellationToken);
            Assert.Null(timeout);
            Assert.Equal(1, owner.AcquisitionCount);
            using var cancellation = new CancellationTokenSource();
            if (!cancelWhileWaiting)
            {
                cancellation.Cancel();
            }

            var acquisition = Acquire(5000, cancellation.Token);
            if (cancelWhileWaiting)
            {
                Assert.False(acquisition.IsCompleted);
                cancellation.Cancel();
            }

            var exception = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
            {
                using var canceled = await acquisition;
            });
            Assert.Equal(cancellation.Token, exception.CancellationToken);
            using var stillLocked = await Acquire(0, TestContext.Current.CancellationToken);
            Assert.Null(stillLocked);
            Assert.Equal(1, owner.AcquisitionCount);
        }

        Assert.Equal(0, owner.AcquisitionCount);
        using (var retry = await owner.TryLockAsync(1, 1000, TestContext.Current.CancellationToken))
        {
            Assert.NotNull(retry);
        }

        Assert.Equal(0, owner.AcquisitionCount);

        ValueTask<TrackedEntry.WriterClass?> Acquire(int milliseconds, CancellationToken token) => entryPoint switch
        {
            0 => owner.TryLockAsync(1, milliseconds, token),
            1 => owner.TryLockAsync(g => g.TryGet(1), milliseconds, token),
            _ => owner.TryGet(1)!.TryLockAsync(milliseconds, token),
        };
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void InterruptedAcquisitionDoesNotLeakSemaphoreCounts(int entryPoint)
    {
        var owner = new TrackedEntry.GoshujinClass();
        using (var held = owner.TryLock(1, AcquisitionMode.CreateOnly))
        {
            Assert.NotNull(held);
            held.Commit();
            Exception? error = null;
            var thread = new Thread(() => error = Record.Exception(() =>
            {
                using var blocked = entryPoint switch
                {
                    0 => owner.TryLock(1),
                    1 => owner.TryLock(g => g.TryGet(1)),
                    _ => owner.TryGet(1)!.TryLock(),
                };
            }));
            thread.IsBackground = true;
            thread.Start();
            Assert.True(SpinWait.SpinUntil(() => owner.AcquisitionCount == 2, TimeSpan.FromSeconds(10)));
            thread.Interrupt();
            Assert.True(thread.Join(TimeSpan.FromSeconds(10)));
            Assert.IsType<ThreadInterruptedException>(error);
            Assert.Equal(1, owner.AcquisitionCount);
        }

        Assert.Equal(0, owner.AcquisitionCount);
        using var retry = owner.TryLock(1);
        Assert.NotNull(retry);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ThrowingSelectorAfterADiscardedRecordDoesNotLeakSemaphoreCounts(bool asynchronous)
    {
        var token = TestContext.Current.CancellationToken;
        var owner = new TrackedEntry.GoshujinClass();
        var calls = 0;
        Task<TrackedEntry.WriterClass?> waiting;
        using (var creator = owner.TryLock(1, AcquisitionMode.CreateOnly))
        {
            Assert.NotNull(creator);
            waiting = asynchronous ?
                owner.TryLockAsync(g => Interlocked.Increment(ref calls) == 1 ? g.TryGet(1) : throw new InvalidOperationException("Selector failed."), 10_000, token).AsTask() :
                Task.Run(() => owner.TryLock(g => Interlocked.Increment(ref calls) == 1 ? g.TryGet(1) : throw new InvalidOperationException("Selector failed.")), token);
            Assert.True(SpinWait.SpinUntil(() => owner.AcquisitionCount == 2, TimeSpan.FromSeconds(10)));
        } // Discards the uncommitted record, so the waiter has to select again.

        await Assert.ThrowsAsync<InvalidOperationException>(() => waiting.WaitAsync(TimeSpan.FromSeconds(10), token));
        Assert.Equal(2, calls);
        Assert.Equal(0, owner.AcquisitionCount);
        Assert.True(await owner.StoreAll(StoreMode.TryRelease));
    }

    [Theory]
    [InlineData(false, AcquisitionMode.GetOnly)]
    [InlineData(true, AcquisitionMode.GetOnly)]
    [InlineData(false, AcquisitionMode.GetOrCreate)]
    [InlineData(true, AcquisitionMode.GetOrCreate)]
    public async Task WaitersRetryAfterTheCreatorDiscardsItsRecord(bool asynchronous, AcquisitionMode mode)
    {
        var token = TestContext.Current.CancellationToken;
        var owner = new TrackedEntry.GoshujinClass();
        Task<TrackedEntry.WriterClass?> waiting;
        TrackedEntry discarded;
        using (var creator = owner.TryLock(1, AcquisitionMode.CreateOnly))
        {
            Assert.NotNull(creator);
            discarded = owner.TryGet(1)!;
            waiting = asynchronous ?
                owner.TryLockAsync(1, 10_000, token, mode).AsTask() :
                Task.Run(() => owner.TryLock(1, mode), token);
            Assert.True(SpinWait.SpinUntil(() => owner.AcquisitionCount == 2, TimeSpan.FromSeconds(10)));
        }

        using (var writer = await waiting.WaitAsync(TimeSpan.FromSeconds(10), token))
        {
            if (mode == AcquisitionMode.GetOnly)
            {
                Assert.Null(writer);
            }
            else
            {
                Assert.NotNull(writer);
                Assert.NotSame(discarded, writer.Commit());
                Assert.Equal(1, owner.AcquisitionCount);
            }
        }

        Assert.Equal(mode == AcquisitionMode.GetOnly ? 0 : 1, owner.Count);
        Assert.Equal(0, owner.AcquisitionCount);
    }

    [Fact]
    public async Task ConcurrentWritersDoNotLoseCommittedUpdates()
    {
        var owner = new TrackedEntry.GoshujinClass();
        using (var initial = owner.TryLock(1, AcquisitionMode.CreateOnly))
        {
            Assert.NotNull(initial);
            initial.Commit();
        }

        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var tasks = Enumerable.Range(0, 32).Select(async _ =>
        {
            await start.Task;
            using var writer = await owner.TryLockAsync(1, 5000, TestContext.Current.CancellationToken);
            Assert.NotNull(writer);
            writer.Value++;
            Assert.NotNull(writer.Commit());
        }).ToArray();
        start.SetResult();
        await Task.WhenAll(tasks).WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        Assert.Equal(32, owner.TryGet(1)!.Value);
        Assert.Equal(0, owner.AcquisitionCount);
        Assert.Single(owner);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public async Task InvalidTimeoutsDoNotLeakSemaphoreCounts(int entryPoint)
    {
        var token = TestContext.Current.CancellationToken;
        var owner = new TrackedEntry.GoshujinClass();
        using (var writer = owner.TryLock(1, AcquisitionMode.CreateOnly))
        {
            Assert.NotNull(writer);
            writer.Commit();
        }

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(async () =>
        {
            using var writer = await (entryPoint switch
            {
                0 => owner.TryLockAsync(1, -2, token),
                1 => owner.TryLockAsync(g => g.TryGet(1), -2, token),
                _ => owner.TryGet(1)!.TryLockAsync(-2, token),
            });
        });
        Assert.Equal(0, owner.AcquisitionCount);
        Assert.True(await owner.StoreAll(StoreMode.TryRelease));
    }

    [Theory]
    [InlineData(StoreMode.StoreOnly, GoshujinState.Valid)]
    [InlineData(StoreMode.TryRelease, GoshujinState.Releasing)]
    [InlineData(StoreMode.ForceRelease, GoshujinState.Releasing)]
    public async Task StoreReportsFailingRecordsUntilTheOwnerIsObsolete(StoreMode mode, GoshujinState expected)
    {
        var owner = new TrackedEntry.GoshujinClass();
        using (var writer = owner.TryLock(1, AcquisitionMode.CreateOnly))
        {
            Assert.NotNull(writer);
            writer.StoreFails = true;
            writer.Commit();
        }

        Assert.False(await owner.StoreAll(mode));
        Assert.Equal(expected, owner.State);
        await owner.DeleteAll(default, false);
        Assert.Equal(GoshujinState.Obsolete, owner.State);
        Assert.True(await owner.StoreAll(mode));
    }

    [Fact]
    public async Task ReleasingOwnerRejectsWritersAndStoresOnceTheyHaveLeft()
    {
        var owner = new TrackedEntry.GoshujinClass();
        using (var writer = owner.TryLock(1, AcquisitionMode.CreateOnly))
        {
            Assert.NotNull(writer);
            writer.Commit();
            Assert.False(await owner.StoreAll(StoreMode.TryRelease));
            Assert.Equal(GoshujinState.Releasing, owner.State);
            using var rejected = await owner.TryLockAsync(2, 0, TestContext.Current.CancellationToken, AcquisitionMode.CreateOnly);
            Assert.Null(rejected);
        }

        Assert.Equal(0, owner.AcquisitionCount);
        Assert.True(await owner.StoreAll(StoreMode.TryRelease));
        Assert.Equal(GoshujinState.Obsolete, owner.State);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DeletingOwnerVisitsChildrenBeforeLosingTheirReferences(bool writeJournal)
    {
        var owner = new TrackedEntry.GoshujinClass();
        for (var id = 0; id < 3; id++)
        {
            using var writer = owner.TryLock(id, AcquisitionMode.CreateOnly);
            Assert.NotNull(writer);
            writer.Commit();
        }

        var children = owner.GetArray();
        await owner.DeleteAll(DateTime.UnixEpoch, writeJournal);
        Assert.Empty(owner);
        Assert.Equal(GoshujinState.Obsolete, owner.State);
        Assert.All(children, child =>
        {
            Assert.Equal(1, child.DeleteCalls);
            Assert.Equal(writeJournal, child.DeleteJournal);
            Assert.Equal(DateTime.UnixEpoch, child.DeleteDeadline);
        });
    }
}
