// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Tinyhand;

#pragma warning disable SA1202 // Elements should be ordered by access

namespace ValueLink;

/// <summary>
/// The base class of generated owners with <see cref="IsolationLevel.RepeatableRead"/>: readers get records that never change, and writers publish edited copies.
/// </summary>
/// <typeparam name="TKey">The type of the unique key.</typeparam>
/// <typeparam name="TObject">The type of the records.</typeparam>
/// <typeparam name="TGoshujin">The type of the generated owner.</typeparam>
/// <typeparam name="TWriter">The type of the generated writer, <c>WriterClass</c>.</typeparam>
/// <remarks>
/// Read a record with <see cref="TryGet(TKey)"/>. To create, change, or delete a record, get a writer with <see cref="TryLock(TKey, AcquisitionMode)"/>, set its properties, call <c>Commit</c>, and dispose the writer.<br/>
/// <c>Commit</c> publishes the edited copy in all chains and returns it, or returns <see langword="null"/> if the copy cannot be published, for example because another record has the unique key.
/// Records that you got before stay unchanged, but their state is <see cref="RepeatableReadObjectState.Obsolete"/>.<br/>
/// Copies are shallow: replace a list or another object in a record instead of changing it, because all versions of the record share it.<br/>
/// The methods are thread-safe. Hold <see cref="LockObject"/> only when you use the chains directly, and do not wait for a writer while you hold it, which can cause a deadlock.
/// </remarks>
/// <example>
/// <code>
/// using (var writer = owner.TryLock(id, AcquisitionMode.GetOrCreate))
/// {
///     if (writer is not null)
///     {
///         writer.Balance += 50;
///         writer.Commit();
///     }
/// }
///
/// var record = owner.TryGet(id);
/// </code>
/// </example>
public abstract class RepeatableReadGoshujin<TKey, TObject, TGoshujin, TWriter> : IRepeatableReadSemaphore
    where TObject : class, IRepeatableReadObject<TWriter>, IValueLinkObjectInternal<TGoshujin, TObject>
    where TGoshujin : RepeatableReadGoshujin<TKey, TObject, TGoshujin, TWriter>, IGoshujin
    where TWriter : class
{
    /// <summary>
    /// Gets the lock that protects the chains of the owner.
    /// </summary>
    /// <remarks>
    /// Hold it while you use the chains directly: <c>using (owner.LockObject.EnterScope())</c>. The other methods take it themselves.
    /// </remarks>
    public abstract Lock LockObject { get; }

    /// <summary>
    /// Gets or sets the state of the owner. For storage libraries: set it only while you hold <see cref="LockObject"/>.
    /// </summary>
    public GoshujinState State { get; set; }

    /// <summary>
    /// Gets or sets the number of writers that are not disposed. For storage libraries: use it only while you hold <see cref="LockObject"/>.
    /// </summary>
    public int AcquisitionCount { get; set; }

    /// <summary>
    /// Finds a record by its unique key. The generator implements it. The caller must hold <see cref="LockObject"/>.
    /// </summary>
    /// <param name="key">The unique key.</param>
    /// <returns>The record, or <see langword="null"/> if the key does not exist.</returns>
    protected abstract TObject? FindObject(TKey key);

    /// <summary>
    /// Creates a record with the specified key, which has no owner yet. The generator implements it.
    /// </summary>
    /// <param name="key">The unique key.</param>
    /// <returns>The new record, with the state <see cref="RepeatableReadObjectState.Created"/>.</returns>
    protected abstract TObject NewObject(TKey key);

    /// <summary>
    /// Stores the objects of the primary chain, and releases them from memory if requested. The generated owner calls it for a storage library.
    /// </summary>
    /// <param name="storeMode">Specifies whether the objects are also released from memory.</param>
    /// <returns><see langword="true"/> if all records were stored; <see langword="false"/> if a record could not be stored, or the owner is in use and cannot be released.</returns>
    protected async Task<bool> GoshujinStoreData(StoreMode storeMode)
    {
        TObject[] array;
        using (this.LockObject.EnterScope())
        {
            if (this.State == GoshujinState.Obsolete)
            {// Unloaded or deleted.
                return true;
            }
            else if (storeMode != StoreMode.StoreOnly)
            {// Release
                ((IRepeatableReadSemaphore)this).SetReleasing();
                if (storeMode == StoreMode.TryRelease && this.AcquisitionCount > 0)
                {// Acquired.
                    return false;
                }
            }

            array = Internal.ChainHelper.ToArray<TObject>((IGoshujin)this);
        }

        foreach (var x in array)
        {
            if (x is IStructuralObject y && await y.StoreData(storeMode).ConfigureAwait(false) == false)
            {
                return false;
            }
        }

        if (storeMode != StoreMode.StoreOnly)
        {// Released
            using (this.LockObject.EnterScope())
            {
                ((IRepeatableReadSemaphore)this).SetObsolete();
            }
        }

        return true;
    }

    /// <summary>
    /// Makes the owner obsolete, removes all records from the chains, and deletes their data. The generated owner calls it for a storage library.
    /// </summary>
    /// <param name="forceDeleteAfter">The UTC time after which data is deleted even if it is in use. The default value waits without a limit.</param>
    /// <param name="writeJournal"><see langword="true"/> to record the deletion in the journal.</param>
    /// <returns>A task that completes when all objects are deleted.</returns>
    protected async Task GoshujinDeleteData(DateTime forceDeleteAfter, bool writeJournal)
    {
        TObject[] array;
        using (this.LockObject.EnterScope())
        {
            ((IRepeatableReadSemaphore)this).SetObsolete();

            var g = (IGoshujin)this;
            array = Internal.ChainHelper.ToArray<TObject>(g);
            g.ClearChains();
        }

        foreach (var x in array)
        {
            if (x is IStructuralObject y)
            {
                await y.DeleteData(forceDeleteAfter, writeJournal).ConfigureAwait(false);
            }
        }
    }

    /// <summary>
    /// Takes the lock, and returns a copy of the primary chain.
    /// </summary>
    /// <returns>The records in the order of the primary chain. Empty if the model has no primary link.</returns>
    public TObject[] GetArray()
    {
        TObject[] array;
        using (this.LockObject.EnterScope())
        {
            array = Internal.ChainHelper.ToArray<TObject>((IGoshujin)this);
        }

        return array;
    }

    /// <summary>
    /// Determines whether a record with the specified key exists.
    /// </summary>
    /// <param name="key">The unique key.</param>
    /// <returns><see langword="true"/> if the record exists, even if it is not committed yet; otherwise, <see langword="false"/>.</returns>
    public bool Contains(TKey key)
    {
        using (this.LockObject.EnterScope())
        {
            return this.FindObject(key) != null;
        }
    }

    /// <summary>
    /// Evaluates a condition while it holds the lock of the owner.
    /// </summary>
    /// <param name="predicate">The condition. It receives this owner; cast it to the generated owner class to use the chains.</param>
    /// <returns>The result of the condition.</returns>
    public bool Contains(Func<RepeatableReadGoshujin<TKey, TObject, TGoshujin, TWriter>, bool> predicate)
    {
        using (this.LockObject.EnterScope())
        {
            return predicate(this);
        }
    }

    /// <summary>
    /// Returns the current version of the record with the specified key.
    /// </summary>
    /// <remarks>
    /// The record never changes; call the method again to get a newer version. Check its <c>State</c> if you do not want to see records that are not committed yet.
    /// </remarks>
    /// <param name="key">The unique key.</param>
    /// <returns>The record, or <see langword="null"/> if the key does not exist.</returns>
    public TObject? TryGet(TKey key)
    {
        using (this.LockObject.EnterScope())
        {
            return this.FindObject(key);
        }
    }

    /// <summary>
    /// Selects a record while it holds the lock of the owner.
    /// </summary>
    /// <param name="selector">Returns a record of this owner, or <see langword="null"/>. It receives this owner; cast it to the generated owner class to use the chains: <c>x => ((Account.GoshujinClass)x).IdChain.First</c>.</param>
    /// <returns>The selected record, or <see langword="null"/>.</returns>
    public TObject? TryGet(Func<RepeatableReadGoshujin<TKey, TObject, TGoshujin, TWriter>, TObject?> selector)
    {
        using (this.LockObject.EnterScope())
        {
            return selector(this);
        }
    }

    /// <summary>
    /// Waits without a limit until no other writer edits the record, and returns a writer for its current version.
    /// </summary>
    /// <remarks>
    /// To wait with a timeout, use <c>TryLockAsync</c>. A writer is not reentrant: a second writer of the same record waits until the first one is disposed, even in the same thread.<br/>
    /// A record that this method creates is visible to others at once, with the state <see cref="RepeatableReadObjectState.Created"/>. It is removed again if the writer is disposed without a commit.
    /// </remarks>
    /// <param name="key">The unique key.</param>
    /// <param name="acquisitionMode">Specifies whether to get an existing record, create a record, or both.</param>
    /// <returns>A writer, which must be disposed, or <see langword="null"/> if the mode does not allow the operation, for example because the key does not exist, or the owner is not valid.</returns>
    public TWriter? TryLock(TKey key, AcquisitionMode acquisitionMode = AcquisitionMode.GetOnly)
    {
        var count = 0;
        try
        {
            while (true)
            {
                var x = this.AcquireObject(key, acquisitionMode, ref count, out var created);
                if (x is null)
                {
                    return default;
                }
                else if (created)
                {
                    return x.NewWriterInternal(); // Success (Create)
                }
                else if (x.TryLockInternal(null) is { } writer)
                {
                    return writer; // Success (Get)
                }
            }
        }
        catch
        {
            ((IRepeatableReadSemaphore)this).LockAndRelease(ref count);
            throw;
        }
    }

    /// <summary>
    /// Waits up to <see cref="ValueLinkSettings.LockTimeout"/> until no other writer edits the record, and returns a writer for its current version.
    /// </summary>
    /// <remarks>
    /// A writer is not reentrant: a second writer of the same record waits until the first one is disposed.<br/>
    /// A record that this method creates is visible to others at once, with the state <see cref="RepeatableReadObjectState.Created"/>. It is removed again if the writer is disposed without a commit.
    /// </remarks>
    /// <param name="key">The unique key.</param>
    /// <param name="acquisitionMode">Specifies whether to get an existing record, create a record, or both.</param>
    /// <returns>A writer, which must be disposed, or <see langword="null"/> if the wait timed out, the mode does not allow the operation, for example because the key does not exist, or the owner is not valid.</returns>
    public ValueTask<TWriter?> TryLockAsync(TKey key, AcquisitionMode acquisitionMode = AcquisitionMode.GetOnly) => this.TryLockAsync(key, ValueLinkSettings.LockTimeoutInMilliseconds, default, acquisitionMode);

    /// <summary>
    /// Waits until no other writer edits the record, and returns a writer for its current version.
    /// </summary>
    /// <remarks>
    /// A writer is not reentrant: a second writer of the same record waits until the first one is disposed.<br/>
    /// A record that this method creates is visible to others at once, with the state <see cref="RepeatableReadObjectState.Created"/>. It is removed again if the writer is disposed without a commit.
    /// </remarks>
    /// <param name="key">The unique key.</param>
    /// <param name="millisecondsTimeout">The maximum time to wait in milliseconds. -1 waits without a limit.</param>
    /// <param name="acquisitionMode">Specifies whether to get an existing record, create a record, or both.</param>
    /// <returns>A writer, which must be disposed, or <see langword="null"/> if the wait timed out, the mode does not allow the operation, for example because the key does not exist, or the owner is not valid.</returns>
    public ValueTask<TWriter?> TryLockAsync(TKey key, int millisecondsTimeout, AcquisitionMode acquisitionMode = AcquisitionMode.GetOnly) => this.TryLockAsync(key, millisecondsTimeout, default, acquisitionMode);

    /// <summary>
    /// Waits until no other writer edits the record, and returns a writer for its current version.
    /// </summary>
    /// <remarks>
    /// A writer is not reentrant: a second writer of the same record waits until the first one is disposed.<br/>
    /// A record that this method creates is visible to others at once, with the state <see cref="RepeatableReadObjectState.Created"/>. It is removed again if the writer is disposed without a commit.
    /// </remarks>
    /// <param name="key">The unique key.</param>
    /// <param name="millisecondsTimeout">The maximum time to wait in milliseconds. -1 waits without a limit.</param>
    /// <param name="cancellationToken">A token that cancels the wait.</param>
    /// <param name="acquisitionMode">Specifies whether to get an existing record, create a record, or both.</param>
    /// <returns>A writer, which must be disposed, or <see langword="null"/> if the wait timed out, the mode does not allow the operation, for example because the key does not exist, or the owner is not valid.</returns>
    /// <exception cref="OperationCanceledException">The wait was canceled.</exception>
    public async ValueTask<TWriter?> TryLockAsync(TKey key, int millisecondsTimeout, CancellationToken cancellationToken, AcquisitionMode acquisitionMode = AcquisitionMode.GetOnly)
    {
        var count = 0;
        try
        {
            while (true)
            {
                var x = this.AcquireObject(key, acquisitionMode, ref count, out var created);
                if (x is null)
                {
                    return default;
                }
                else if (created)
                {
                    return x.NewWriterInternal(); // Success (Create)
                }
                else if (!await x.WriterSemaphoreInternal.EnterAsync(TimeSpan.FromMilliseconds(millisecondsTimeout), cancellationToken).ConfigureAwait(false))
                {// Timeout/Canceled
                    ((IRepeatableReadSemaphore)this).LockAndRelease(ref count);
                    // SemaphoreLock returns false for both timeout and cancellation.
                    cancellationToken.ThrowIfCancellationRequested();
                    return default;
                }
                else if (x.State.IsInvalid())
                {
                    x.WriterSemaphoreInternal.Exit();
                }
                else
                {
                    return x.NewWriterInternal(); // Success (Get)
                }
            }
        }
        catch
        {
            ((IRepeatableReadSemaphore)this).LockAndRelease(ref count);
            throw;
        }
    }

    /// <summary>
    /// Finds or creates the record and acquires one owner reference for the caller.
    /// </summary>
    /// <param name="key">The unique key of the record.</param>
    /// <param name="acquisitionMode">Whether to retrieve an existing record, create one, or allow either operation.</param>
    /// <param name="count">The number of owner references held by the caller; zero when this method returns null.</param>
    /// <param name="created">Receives true if the record was created, in which case the caller also holds its writer lock.</param>
    /// <returns>The record, or null if the mode does not permit the acquisition or the owner is invalid.</returns>
    private TObject? AcquireObject(TKey key, AcquisitionMode acquisitionMode, ref int count, out bool created)
    {
        created = false;
        using (this.LockObject.EnterScope())
        {
            var x = this.FindObject(key);
            if (x is null)
            {// No object
                if (acquisitionMode == AcquisitionMode.GetOnly ||
                    acquisitionMode == AcquisitionMode.GetOnlyIgnoreState)
                {// Get
                    ((IRepeatableReadSemaphore)this).Release(ref count);
                    return default;
                }
                else if (!((IRepeatableReadSemaphore)this).TryAcquire(ref count))
                {// Create, GetOrCreate
                    return default;
                }

                x = this.CreateObject(key);
                created = true;
                return x;
            }
            else
            {// Exists
                if (acquisitionMode == AcquisitionMode.CreateOnly)
                {// Create
                    ((IRepeatableReadSemaphore)this).Release(ref count);
                    return default;
                }

                // Get, GetOrCreate
                return ((IRepeatableReadSemaphore)this).TryAcquire(ref count) ? x : default;
            }
        }
    }

    /// <summary>
    /// Creates a record and links it to this owner. The caller must hold LockObject.
    /// </summary>
    /// <param name="key">The unique key of the record.</param>
    /// <returns>The uncommitted record, whose writer lock is held by the caller.</returns>
    private TObject CreateObject(TKey key)
    {
        var obj = this.NewObject(key);
        obj.WriterSemaphoreInternal.Enter(); // Uncontended. Entering before the record is published makes its creator the first writer.
        try
        {
            TObject.AddToGoshujin(obj, (TGoshujin)this, true);
            return obj;
        }
        catch
        {// An uncommitted record without a writer would make every later acquisition of the key retry forever.
            TObject.RemoveFromGoshujin(obj, (TGoshujin)this, false);
            obj.WriterSemaphoreInternal.Exit();
            throw;
        }
    }

    /// <summary>
    /// Waits without a limit until no other writer edits the record, and returns a writer for its current version.
    /// </summary>
    /// <remarks>
    /// To wait with a timeout, use <c>TryLockAsync</c>. A writer is not reentrant: a second writer of the same record waits until the first one is disposed, even in the same thread.
    /// </remarks>
    /// <param name="selector">Returns a record of this owner, or <see langword="null"/>, while the lock of the owner is held. It receives this owner; cast it to the generated owner class to use the chains.
    /// It is called again if the selected record changed during the wait.</param>
    /// <returns>A writer, which must be disposed, or <see langword="null"/> if the selector returned no record, or the owner is not valid.</returns>
    public TWriter? TryLock(Func<RepeatableReadGoshujin<TKey, TObject, TGoshujin, TWriter>, TObject?> selector)
    {
        var count = 0;
        try
        {
            while (true)
            {
                var x = this.AcquireObject(selector, ref count);
                if (x is null)
                {
                    return default;
                }
                else if (x.TryLockInternal(null) is { } writer)
                {
                    return writer; // Success (Get)
                }
            }
        }
        catch
        {
            ((IRepeatableReadSemaphore)this).LockAndRelease(ref count);
            throw;
        }
    }

    /// <summary>
    /// Waits up to <see cref="ValueLinkSettings.LockTimeout"/> until no other writer edits the record, and returns a writer for its current version.
    /// </summary>
    /// <remarks>
    /// A writer is not reentrant: a second writer of the same record waits until the first one is disposed.
    /// </remarks>
    /// <param name="selector">Returns a record of this owner, or <see langword="null"/>, while the lock of the owner is held. It receives this owner; cast it to the generated owner class to use the chains.
    /// It is called again if the selected record changed during the wait.</param>
    /// <returns>A writer, which must be disposed, or <see langword="null"/> if the wait timed out, the selector returned no record, or the owner is not valid.</returns>
    public ValueTask<TWriter?> TryLockAsync(Func<RepeatableReadGoshujin<TKey, TObject, TGoshujin, TWriter>, TObject?> selector) => this.TryLockAsync(selector, ValueLinkSettings.LockTimeoutInMilliseconds, default);

    /// <summary>
    /// Waits until no other writer edits the record, and returns a writer for its current version.
    /// </summary>
    /// <remarks>
    /// A writer is not reentrant: a second writer of the same record waits until the first one is disposed.
    /// </remarks>
    /// <param name="selector">Returns a record of this owner, or <see langword="null"/>, while the lock of the owner is held. It receives this owner; cast it to the generated owner class to use the chains.
    /// It is called again if the selected record changed during the wait.</param>
    /// <param name="millisecondsTimeout">The maximum time to wait in milliseconds. -1 waits without a limit.</param>
    /// <returns>A writer, which must be disposed, or <see langword="null"/> if the wait timed out, the selector returned no record, or the owner is not valid.</returns>
    public ValueTask<TWriter?> TryLockAsync(Func<RepeatableReadGoshujin<TKey, TObject, TGoshujin, TWriter>, TObject?> selector, int millisecondsTimeout) => this.TryLockAsync(selector, millisecondsTimeout, default);

    /// <summary>
    /// Waits until no other writer edits the record, and returns a writer for its current version.
    /// </summary>
    /// <remarks>
    /// A writer is not reentrant: a second writer of the same record waits until the first one is disposed.
    /// </remarks>
    /// <param name="selector">Returns a record of this owner, or <see langword="null"/>, while the lock of the owner is held. It receives this owner; cast it to the generated owner class to use the chains.
    /// It is called again if the selected record changed during the wait.</param>
    /// <param name="millisecondsTimeout">The maximum time to wait in milliseconds. -1 waits without a limit.</param>
    /// <param name="cancellationToken">A token that cancels the wait.</param>
    /// <returns>A writer, which must be disposed, or <see langword="null"/> if the wait timed out, the selector returned no record, or the owner is not valid.</returns>
    /// <exception cref="OperationCanceledException">The wait was canceled.</exception>
    public async ValueTask<TWriter?> TryLockAsync(Func<RepeatableReadGoshujin<TKey, TObject, TGoshujin, TWriter>, TObject?> selector, int millisecondsTimeout, CancellationToken cancellationToken)
    {
        var count = 0;
        try
        {
            while (true)
            {
                var x = this.AcquireObject(selector, ref count);
                if (x is null)
                {
                    return default;
                }
                else if (!await x.WriterSemaphoreInternal.EnterAsync(TimeSpan.FromMilliseconds(millisecondsTimeout), cancellationToken).ConfigureAwait(false))
                {// Timeout/Canceled
                    ((IRepeatableReadSemaphore)this).LockAndRelease(ref count);
                    // SemaphoreLock returns false for both timeout and cancellation.
                    cancellationToken.ThrowIfCancellationRequested();
                    return default;
                }
                else if (x.State.IsInvalid())
                {
                    x.WriterSemaphoreInternal.Exit();
                }
                else
                {
                    return x.NewWriterInternal(); // Success (Get)
                }
            }
        }
        catch
        {
            ((IRepeatableReadSemaphore)this).LockAndRelease(ref count);
            throw;
        }
    }

    /// <summary>
    /// Selects a record and acquires one owner reference for the caller.
    /// </summary>
    /// <param name="selector">A selector evaluated under the owner lock; return only an object owned by this owner.</param>
    /// <param name="count">The number of owner references held by the caller; zero when this method returns null.</param>
    /// <returns>The record, or null if none was selected or the owner is invalid.</returns>
    private TObject? AcquireObject(Func<RepeatableReadGoshujin<TKey, TObject, TGoshujin, TWriter>, TObject?> selector, ref int count)
    {
        using (this.LockObject.EnterScope())
        {
            var x = selector(this);
            if (x is null)
            {// No object
                ((IRepeatableReadSemaphore)this).Release(ref count);
                return default;
            }

            // Exists
            return ((IRepeatableReadSemaphore)this).TryAcquire(ref count) ? x : default;
        }
    }
}
