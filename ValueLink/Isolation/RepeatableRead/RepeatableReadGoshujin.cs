// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Tinyhand;

#pragma warning disable SA1202 // Elements should be ordered by access

namespace ValueLink;

/// <summary>
/// Provides keyed access and writer acquisition for a repeatable-read owner.
/// </summary>
/// <typeparam name="TKey">The type of key class.</typeparam>
/// <typeparam name="TObject">The type of object class.</typeparam>
/// <typeparam name="TGoshujin">The type of goshujin class.</typeparam>
/// <typeparam name="TWriter">The type of writer class.</typeparam>
/// <remarks>
/// Writers publish record copies on commit. Mutable reference-type members remain shared unless explicitly copied by the caller.
/// </remarks>
public abstract class RepeatableReadGoshujin<TKey, TObject, TGoshujin, TWriter> : IRepeatableReadSemaphore
    where TObject : class, IRepeatableReadObject<TWriter>, IValueLinkObjectInternal<TGoshujin, TObject>
    where TGoshujin : RepeatableReadGoshujin<TKey, TObject, TGoshujin, TWriter>, IGoshujin
    where TWriter : class
{
    /// <summary>
    /// Gets the lock protecting owner state and chains.
    /// </summary>
    public abstract Lock LockObject { get; }

    /// <summary>
    /// Gets or sets the owner's lifecycle state while holding LockObject.
    /// </summary>
    public GoshujinState State { get; set; }

    /// <summary>
    /// Gets or sets the active acquisition count while holding LockObject.
    /// </summary>
    public int AcquisitionCount { get; set; }

    /// <summary>
    /// Finds a record by its unique key while the caller holds LockObject.
    /// </summary>
    /// <param name="key">The unique key of the record.</param>
    /// <returns>The selected record, or null if no record matches.</returns>
    protected abstract TObject? FindObject(TKey key);

    /// <summary>
    /// Creates an unowned record with the requested unique key.
    /// </summary>
    /// <param name="key">The unique key of the record.</param>
    /// <returns>A new unowned record with the requested key.</returns>
    protected abstract TObject NewObject(TKey key);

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
    /// Copies the primary chain to an array under the owner lock, or returns an empty array without enumeration support.
    /// </summary>
    /// <returns>A snapshot of primary-chain object references, or an empty array without enumeration support.</returns>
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
    /// Checks for a matching record under the owner lock.
    /// </summary>
    /// <param name="key">The unique key of the record.</param>
    /// <returns>True if the key exists or the supplied condition is satisfied; otherwise false.</returns>
    public bool Contains(TKey key)
    {
        using (this.LockObject.EnterScope())
        {
            return this.FindObject(key) != null;
        }
    }

    /// <summary>
    /// Checks for a matching record under the owner lock.
    /// </summary>
    /// <param name="predicate">A condition evaluated under the owner lock.</param>
    /// <returns>True if the key exists or the supplied condition is satisfied; otherwise false.</returns>
    public bool Contains(Func<RepeatableReadGoshujin<TKey, TObject, TGoshujin, TWriter>, bool> predicate)
    {
        using (this.LockObject.EnterScope())
        {
            return predicate(this);
        }
    }

    /// <summary>
    /// Returns a matching record under the owner lock, or null if none exists.
    /// </summary>
    /// <param name="key">The unique key of the record.</param>
    /// <returns>The selected record, or null if no record matches.</returns>
    public TObject? TryGet(TKey key)
    {
        using (this.LockObject.EnterScope())
        {
            return this.FindObject(key);
        }
    }

    /// <summary>
    /// Returns a matching record under the owner lock, or null if none exists.
    /// </summary>
    /// <param name="selector">A selector evaluated under the owner lock; return only an object owned by this owner.</param>
    /// <returns>The selected record, or null if no record matches.</returns>
    public TObject? TryGet(Func<RepeatableReadGoshujin<TKey, TObject, TGoshujin, TWriter>, TObject?> selector)
    {
        using (this.LockObject.EnterScope())
        {
            return selector(this);
        }
    }

    /// <summary>
    /// Waits for a writer for a selected record, returning null when acquisition is unavailable.
    /// </summary>
    /// <param name="key">The unique key of the record.</param>
    /// <param name="acquisitionMode">Whether to retrieve an existing record, create one, or allow either operation.</param>
    /// <returns>A writer to dispose after use, or null if acquisition is unavailable.</returns>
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
    /// Asynchronously acquires a writer, returning null on timeout or unavailable acquisition. Cancellation while waiting propagates to the caller.
    /// </summary>
    /// <param name="key">The unique key of the record.</param>
    /// <param name="acquisitionMode">Whether to retrieve an existing record, create one, or allow either operation.</param>
    /// <returns>A task yielding a disposable writer, or null on timeout or unavailable acquisition.</returns>
    public ValueTask<TWriter?> TryLockAsync(TKey key, AcquisitionMode acquisitionMode = AcquisitionMode.GetOnly) => this.TryLockAsync(key, ValueLinkSettings.LockTimeoutInMilliseconds, default, acquisitionMode);

    /// <summary>
    /// Asynchronously acquires a writer, returning null on timeout or unavailable acquisition. Cancellation while waiting propagates to the caller.
    /// </summary>
    /// <param name="key">The unique key of the record.</param>
    /// <param name="millisecondsTimeout">The writer-wait timeout in milliseconds, or -1 to wait indefinitely.</param>
    /// <param name="acquisitionMode">Whether to retrieve an existing record, create one, or allow either operation.</param>
    /// <returns>A task yielding a disposable writer, or null on timeout or unavailable acquisition.</returns>
    public ValueTask<TWriter?> TryLockAsync(TKey key, int millisecondsTimeout, AcquisitionMode acquisitionMode = AcquisitionMode.GetOnly) => this.TryLockAsync(key, millisecondsTimeout, default, acquisitionMode);

    /// <summary>
    /// Asynchronously acquires a writer, returning null on timeout or unavailable acquisition. Cancellation while waiting propagates to the caller.
    /// </summary>
    /// <param name="key">The unique key of the record.</param>
    /// <param name="millisecondsTimeout">The writer-wait timeout in milliseconds, or -1 to wait indefinitely.</param>
    /// <param name="cancellationToken">The cancellation token to observe while waiting.</param>
    /// <param name="acquisitionMode">Whether to retrieve an existing record, create one, or allow either operation.</param>
    /// <returns>A task yielding a disposable writer, or null on timeout or unavailable acquisition.</returns>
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
    /// Waits for a writer for a selected record, returning null when acquisition is unavailable.
    /// </summary>
    /// <param name="selector">A selector evaluated under the owner lock; return only an object owned by this owner.</param>
    /// <returns>A writer to dispose after use, or null if acquisition is unavailable.</returns>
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
    /// Asynchronously acquires a writer, returning null on timeout or unavailable acquisition. Cancellation while waiting propagates to the caller.
    /// </summary>
    /// <param name="selector">A selector evaluated under the owner lock; return only an object owned by this owner.</param>
    /// <returns>A task yielding a disposable writer, or null on timeout or unavailable acquisition.</returns>
    public ValueTask<TWriter?> TryLockAsync(Func<RepeatableReadGoshujin<TKey, TObject, TGoshujin, TWriter>, TObject?> selector) => this.TryLockAsync(selector, ValueLinkSettings.LockTimeoutInMilliseconds, default);

    /// <summary>
    /// Asynchronously acquires a writer, returning null on timeout or unavailable acquisition. Cancellation while waiting propagates to the caller.
    /// </summary>
    /// <param name="selector">A selector evaluated under the owner lock; return only an object owned by this owner.</param>
    /// <param name="millisecondsTimeout">The writer-wait timeout in milliseconds, or -1 to wait indefinitely.</param>
    /// <returns>A task yielding a disposable writer, or null on timeout or unavailable acquisition.</returns>
    public ValueTask<TWriter?> TryLockAsync(Func<RepeatableReadGoshujin<TKey, TObject, TGoshujin, TWriter>, TObject?> selector, int millisecondsTimeout) => this.TryLockAsync(selector, millisecondsTimeout, default);

    /// <summary>
    /// Asynchronously acquires a writer, returning null on timeout or unavailable acquisition. Cancellation while waiting propagates to the caller.
    /// </summary>
    /// <param name="selector">A selector evaluated under the owner lock; return only an object owned by this owner.</param>
    /// <param name="millisecondsTimeout">The writer-wait timeout in milliseconds, or -1 to wait indefinitely.</param>
    /// <param name="cancellationToken">The cancellation token to observe while waiting.</param>
    /// <returns>A task yielding a disposable writer, or null on timeout or unavailable acquisition.</returns>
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
