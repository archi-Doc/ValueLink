// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System;
using System.Threading;
using System.Threading.Tasks;
using Arc.Threading;

#pragma warning disable SA1202 // Elements should be ordered by access

namespace ValueLink;

/// <summary>
/// Contains the operations of a record with <see cref="IsolationLevel.RepeatableRead"/>. The generator implements it; use <c>TryLock</c> and <c>TryLockAsync</c> of the owner or the record instead.
/// </summary>
/// <typeparam name="TWriter">The type of the generated writer.</typeparam>
public interface IRepeatableReadObject<TWriter>
    where TWriter : class
{
    /// <summary>
    /// Gets the state of this version of the record.
    /// </summary>
    RepeatableReadObjectState State { get; }

    /// <summary>
    /// Gets the lock of the owner, or a shared lock if the record has no owner.
    /// </summary>
    Lock GoshujinLockObjectInternal { get; }

    /// <summary>
    /// Gets the lock that a writer holds until it is disposed. All versions of a record share it.
    /// </summary>
    SemaphoreLock WriterSemaphoreInternal { get; }

    /// <summary>
    /// Creates a writer. The caller must have acquired <see cref="WriterSemaphoreInternal"/>, and a reference to the owner if there is one.
    /// </summary>
    /// <returns>The writer, which releases both when it is disposed.</returns>
    TWriter NewWriterInternal();

    /// <summary>
    /// Waits without a limit until no other writer edits the record, and returns a writer.
    /// </summary>
    /// <param name="semaphore">The owner to which this method adds a reference, or <see langword="null"/> if the caller already has one or there is no owner.</param>
    /// <returns>A writer, or <see langword="null"/> if the owner is not valid or the record is not the current version.</returns>
    public TWriter? TryLockInternal(IRepeatableReadSemaphore? semaphore)
    {
        if (semaphore?.LockAndTryAcquireOne() == false)
        {
            return null;
        }

        try
        {
            this.WriterSemaphoreInternal.Enter();
        }
        catch
        {// Interrupted while waiting. The writer lock was not acquired.
            semaphore?.LockAndReleaseOne();
            throw;
        }

        if (this.State.IsInvalid())
        {
            this.WriterSemaphoreInternal.Exit();
            semaphore?.LockAndReleaseOne();
            return null;
        }

        return this.NewWriterInternal();
    }

    /// <summary>
    /// Waits up to <see cref="ValueLinkSettings.LockTimeout"/> until no other writer edits the record, and returns a writer.
    /// </summary>
    /// <param name="semaphore">The owner to which this method adds a reference, or <see langword="null"/> if the caller already has one or there is no owner.</param>
    /// <returns>A writer, or <see langword="null"/> if the wait timed out, the owner is not valid, or the record is not the current version.</returns>
    ValueTask<TWriter?> TryLockInternalAsync(IRepeatableReadSemaphore? semaphore)
        => this.TryLockInternalAsync(semaphore, ValueLinkSettings.LockTimeoutInMilliseconds, default);

    /// <summary>
    /// Waits until no other writer edits the record, and returns a writer.
    /// </summary>
    /// <param name="semaphore">The owner to which this method adds a reference, or <see langword="null"/> if the caller already has one or there is no owner.</param>
    /// <param name="millisecondsTimeout">The maximum time to wait in milliseconds. -1 waits without a limit.</param>
    /// <returns>A writer, or <see langword="null"/> if the wait timed out, the owner is not valid, or the record is not the current version.</returns>
    ValueTask<TWriter?> TryLockInternalAsync(IRepeatableReadSemaphore? semaphore, int millisecondsTimeout)
        => this.TryLockInternalAsync(semaphore, millisecondsTimeout, default);

    /// <summary>
    /// Waits until no other writer edits the record, and returns a writer.
    /// </summary>
    /// <param name="semaphore">The owner to which this method adds a reference, or <see langword="null"/> if the caller already has one or there is no owner.</param>
    /// <param name="millisecondsTimeout">The maximum time to wait in milliseconds. -1 waits without a limit.</param>
    /// <param name="cancellationToken">A token that cancels the wait.</param>
    /// <returns>A writer, or <see langword="null"/> if the wait timed out, the owner is not valid, or the record is not the current version.</returns>
    /// <exception cref="OperationCanceledException">The wait was canceled.</exception>
    public async ValueTask<TWriter?> TryLockInternalAsync(IRepeatableReadSemaphore? semaphore, int millisecondsTimeout, CancellationToken cancellationToken)
    {
        if (semaphore?.LockAndTryAcquireOne() == false)
        {
            return null;
        }

        bool entered;
        try
        {
            entered = await this.WriterSemaphoreInternal.EnterAsync(TimeSpan.FromMilliseconds(millisecondsTimeout), cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            semaphore?.LockAndReleaseOne();
            throw;
        }

        if (!entered)
        {
            semaphore?.LockAndReleaseOne();
            // SemaphoreLock returns false for both timeout and cancellation.
            cancellationToken.ThrowIfCancellationRequested();
            return null;
        }
        else if (this.State.IsInvalid())
        {
            this.WriterSemaphoreInternal.Exit();
            semaphore?.LockAndReleaseOne();
            return null;
        }
        else
        {
            return this.NewWriterInternal();
        }
    }
}
