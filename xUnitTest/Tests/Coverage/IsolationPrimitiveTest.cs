// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Tinyhand;
using ValueLink;
using Xunit;

namespace xUnitTest.Coverage;

/// <summary>
/// Tests protection states, data scopes, and semaphore accounting.
/// </summary>
public class IsolationPrimitiveTest
{
    public static IEnumerable<object[]> ProtectionStates => Enum.GetValues<ObjectProtectionState>().Select(x => new object[] { x });

    public static IEnumerable<object[]> ScopeResults => Enum.GetValues<DataScopeResult>().Select(x => new object[] { x });

    [Theory]
    [MemberData(nameof(ProtectionStates))]
    public void ProtectionTransitionsObeyTheStateMachine(ObjectProtectionState initial)
    {
        var state = (byte)initial;
        Assert.Equal(initial == ObjectProtectionState.Unprotected, ObjectProtectionStateHelper.TryProtect(ref state));
        Assert.Equal(initial == ObjectProtectionState.Unprotected ? ObjectProtectionState.Protected : initial, (ObjectProtectionState)state);
        state = (byte)initial;
        ObjectProtectionStateHelper.Unprotect(ref state);
        Assert.Equal(initial == ObjectProtectionState.Protected ? ObjectProtectionState.Unprotected : initial, (ObjectProtectionState)state);
        state = (byte)initial;
        Assert.Equal(initial == ObjectProtectionState.Protected, ObjectProtectionStateHelper.TryMarkPendingDeletion(ref state));
        Assert.Equal(initial == ObjectProtectionState.Protected ? ObjectProtectionState.PendingDeletion : initial, (ObjectProtectionState)state);
        state = (byte)initial;
        Assert.Equal(initial != ObjectProtectionState.Protected, ObjectProtectionStateHelper.TryDelete(ref state, out var original));
        Assert.Equal(initial, original);
        Assert.Equal(initial == ObjectProtectionState.Protected ? initial : ObjectProtectionState.Deleted, (ObjectProtectionState)state);
        state = (byte)initial;
        Assert.Equal(initial != ObjectProtectionState.Deleted, ObjectProtectionStateHelper.ForceDelete(ref state));
        Assert.Equal(ObjectProtectionState.Deleted, (ObjectProtectionState)state);
        Assert.False(ObjectProtectionStateHelper.TryProtect(ref state));
        Assert.Equal(initial is ObjectProtectionState.Deleted or ObjectProtectionState.PendingDeletion, ObjectProtectionStateHelper.IsObsolete(initial));
        Assert.Equal(ObjectProtectionStateHelper.IsObsolete(initial), ObjectProtectionStateHelper.IsObsolete((byte)initial));
    }

    [Fact]
    public void OnlyOneConcurrentCallerCanProtectAnObject()
    {
        byte state = 0;
        var winners = 0;
        Parallel.For(0, 1_000, _ =>
        {
            if (ObjectProtectionStateHelper.TryProtect(ref state))
            {
                Interlocked.Increment(ref winners);
            }
        });
        Assert.Equal(1, winners);
        Assert.Equal(ObjectProtectionState.Protected, (ObjectProtectionState)state);
    }

    [Theory]
    [MemberData(nameof(ScopeResults))]
    public async Task EmptyScopeIsSafeToDisposeOrDelete(DataScopeResult result)
    {
        var scope = new DataScope<string>(result);
        Assert.Equal(result, scope.Result);
        Assert.False(scope.IsValid);
        Assert.False(scope.IsCreated);
        Assert.False(scope.IsRetrieved);
        scope.SetControlState(DataControlState.Pinned);
        Assert.Equal(DataControlState.None, scope.GetControlState());
        scope.Dispose();
        scope.Dispose();
        await scope.UnlockAndDelete();
        Assert.Null(scope.Data);
    }

    [Theory]
    [InlineData(DataScopeResult.Created)]
    [InlineData(DataScopeResult.Retrieved)]
    public void ScopeForwardsStateAndUnlocksExactlyOnce(DataScopeResult result)
    {
        var backing = new ScopeBacking();
        var scope = new DataScope<string>(result, "data", backing, backing);
        Assert.True(scope.IsValid);
        Assert.Equal(result == DataScopeResult.Created, scope.IsCreated);
        Assert.Equal(result == DataScopeResult.Retrieved, scope.IsRetrieved);
        scope.SetControlState(DataControlState.Pinned | DataControlState.NotLockable);
        Assert.Equal(DataControlState.Pinned | DataControlState.NotLockable, scope.GetControlState());
        scope.Dispose();
        scope.Dispose();
        scope.SetControlState(DataControlState.None);
        Assert.Equal(DataControlState.Pinned | DataControlState.NotLockable, backing.ControlState);
        Assert.Equal(DataControlState.None, scope.GetControlState());
        Assert.False(scope.IsValid);
        Assert.False(scope.IsCreated);
        Assert.False(scope.IsRetrieved);
        Assert.Equal(new[] { "Unlock" }, backing.Calls);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ScopeDeletionInvalidatesDataAndDeletesStructureOnlyOnce(bool canDelete)
    {
        var backing = new ScopeBacking { CanDelete = canDelete };
        var scope = new DataScope<string>(DataScopeResult.Retrieved, "data", backing, backing);
        var deadline = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        await scope.UnlockAndDelete(deadline);
        await scope.UnlockAndDelete(deadline);
        scope.Dispose();
        Assert.False(scope.IsValid);
        Assert.Equal(canDelete ? new[] { "UnlockAndDelete", "DeleteData" } : new[] { "UnlockAndDelete" }, backing.Calls);
        if (canDelete)
        {
            Assert.Equal(deadline, backing.Deadline);
            Assert.True(backing.WriteJournal);
        }
    }

    [Fact]
    public void SemaphoreCountsAreBalancedDuringRelease()
    {
        IRepeatableReadSemaphore semaphore = new TestSemaphore();
        var acquired = 0;
        Assert.True(semaphore.CanRelease);
        Assert.True(semaphore.TryAcquire(ref acquired));
        Assert.True(semaphore.TryAcquire(ref acquired));
        Assert.Equal(1, acquired);
        Assert.Equal(1, semaphore.AcquisitionCount);
        Assert.False(semaphore.CanRelease);
        Assert.False(semaphore.LockAndTryRelease(out var state));
        Assert.Equal(GoshujinState.Releasing, state);
        Assert.False(semaphore.TryAcquire(ref acquired));
        Assert.Equal(0, acquired);
        Assert.Equal(0, semaphore.AcquisitionCount);
        Assert.False(semaphore.LockAndTryAcquireOne());
        semaphore.LockAndRelease(ref acquired);
        semaphore.SetObsolete();
        Assert.False(semaphore.IsValid);
        Assert.False(semaphore.LockAndTryRelease(out state));
        Assert.Equal(GoshujinState.Obsolete, state);
    }

    [Fact]
    public void ReleasingAnAcquiredOwnerKeepsItsCount()
    {
        IRepeatableReadSemaphore semaphore = new TestSemaphore();
        Assert.True(semaphore.LockAndTryAcquireOne());
        semaphore.LockAndSetReleasing();
        Assert.Equal(GoshujinState.Releasing, semaphore.State);
        Assert.False(semaphore.LockAndTryAcquireOne());
        Assert.Equal(1, semaphore.AcquisitionCount);
        semaphore.LockAndReleaseOne();
        Assert.Equal(0, semaphore.AcquisitionCount);
        Assert.False(semaphore.CanRelease); // Releasing has already started.
    }

    [Fact]
    public void ConcurrentSemaphoreAcquisitionsBalanceAndReleasePreventsNewWriters()
    {
        IRepeatableReadSemaphore semaphore = new TestSemaphore();
        Parallel.For(0, 1_000, _ =>
        {
            Assert.True(semaphore.LockAndTryAcquireOne());
            semaphore.LockAndReleaseOne();
        });
        Assert.Equal(0, semaphore.AcquisitionCount);
        Assert.True(semaphore.LockAndTryRelease(out var state));
        Assert.Equal(GoshujinState.Releasing, state);
        Assert.False(semaphore.LockAndTryAcquireOne());
        Assert.Equal(0, semaphore.AcquisitionCount);
    }

    [Fact]
    public void ThrowingUnlockCannotReleaseTheSameScopeTwice()
    {
        var backing = new ScopeBacking { ThrowOnUnlock = true };
        var scope = new DataScope<string>(DataScopeResult.Retrieved, "data", backing, backing);
        Assert.Throws<InvalidOperationException>(() => scope.Dispose());
        Assert.False(scope.IsValid);
        scope.Dispose();
        Assert.Equal(new[] { "Unlock" }, backing.Calls);
    }

    [Theory]
    [MemberData(nameof(ScopeResults))]
    public void ValueTypeScopesRequireAnAcquiredLock(DataScopeResult result)
    {
        var scope = new DataScope<int>(result);
        Assert.False(scope.IsValid);
        Assert.False(scope.IsCreated);
        Assert.False(scope.IsRetrieved);
        scope.Dispose();
        Assert.False(scope.IsValid);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AcquiredValueTypeScopesBecomeInvalidAfterRelease(bool delete)
    {
        var backing = new ScopeBacking();
        var scope = new DataScope<int>(DataScopeResult.Created, 0, backing, backing);
        Assert.True(scope.IsValid);
        Assert.True(scope.IsCreated);
        if (delete)
        {
            await scope.UnlockAndDelete();
        }
        else
        {
            scope.Dispose();
        }

        Assert.False(scope.IsValid);
        Assert.False(scope.IsCreated);
        Assert.False(scope.IsRetrieved);
        Assert.Equal(DataScopeResult.Created, scope.Result);
    }

    internal sealed class ScopeBacking : IDataUnlocker, IStructuralObject
    {
        public List<string> Calls { get; } = new();
        public bool CanDelete { get; init; } = true;
        public bool ThrowOnUnlock { get; init; }
        public DataControlState ControlState { get; set; }
        public DateTime Deadline { get; private set; }
        public bool WriteJournal { get; private set; }
        public IStructuralRoot? StructuralRoot { get; set; }
        public IStructuralObject? StructuralParent { get; set; }
        public int StructuralKey { get; set; }
        public void Unlock()
        {
            this.Calls.Add("Unlock");
            if (this.ThrowOnUnlock)
            {
                throw new InvalidOperationException("Unlock failed after releasing the lock.");
            }
        }
        public bool UnlockAndDelete()
        {
            this.Calls.Add("UnlockAndDelete");
            return this.CanDelete;
        }

        public DataControlState GetControlState() => this.ControlState;
        public void SetControlState(DataControlState state) => this.ControlState = state;
        public Task DeleteData(DateTime forceDeleteAfter, bool writeJournal)
        {
            this.Calls.Add("DeleteData");
            this.Deadline = forceDeleteAfter;
            this.WriteJournal = writeJournal;
            return Task.CompletedTask;
        }
    }

    private sealed class TestSemaphore : IRepeatableReadSemaphore
    {
        public Lock LockObject { get; } = new();
        public GoshujinState State { get; set; }
        public int AcquisitionCount { get; set; }
    }
}
