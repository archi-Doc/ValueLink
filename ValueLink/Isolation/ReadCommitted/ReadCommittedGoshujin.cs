// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Tinyhand;

#pragma warning disable SA1202 // Elements should be ordered by access

namespace ValueLink;

/// <summary>
/// The base class of generated owners with <see cref="IsolationLevel.ReadCommitted"/>: each object is an adapter that loads and locks the data of one key.
/// </summary>
/// <typeparam name="TKey">The type of the unique key.</typeparam>
/// <typeparam name="TData">The type of the data.</typeparam>
/// <typeparam name="TObject">The type of the objects (adapters).</typeparam>
/// <typeparam name="TGoshujin">The type of the generated owner.</typeparam>
/// <remarks>
/// Read data with <see cref="TryGet(TKey, CancellationToken)"/>, create or change it in the scope of <see cref="TryLock(TKey, AcquisitionMode, CancellationToken)"/>, and delete it with <see cref="Delete(TKey, DateTime, bool)"/>.
/// The owner has no <c>Add</c>, <c>Remove</c>, or enumerator; to visit all objects, use <see cref="GetArray"/> or <see cref="ForEach(Action{TObject})"/>.<br/>
/// The methods are thread-safe. Hold <see cref="LockObject"/> only when you use the chains directly.
/// </remarks>
/// <example>
/// <code>
/// using (var scope = await owner.TryLock(key, AcquisitionMode.GetOrCreate))
/// {
///     if (scope.IsValid)
///     {
///         scope.Data.Text = "Hello";
///     }
/// }
///
/// var data = await owner.TryGet(key);
/// var result = await owner.Delete(key);
/// </code>
/// </example>
public abstract class ReadCommittedGoshujin<TKey, TData, TObject, TGoshujin> : IReadCommittedLockProvider
    where TData : notnull
    where TObject : class, IValueLinkObjectInternal<TGoshujin, TObject>, IDataLocker<TData>
    where TGoshujin : ReadCommittedGoshujin<TKey, TData, TObject, TGoshujin>, IGoshujin
{
    /*/// <summary>
    /// The value used to mark an object as deleted in the protection counter.
    /// </summary>
    private const int DeletedCount = int.MinValue / 2;*/

    /// <summary>
    /// The delay in milliseconds used when waiting to retry deletion of a protected object.
    /// </summary>
    private const int DelayInMilliseconds = 10;

    /// <summary>
    /// Gets the lock that protects the chains of the owner. It does not lock the data of the objects.
    /// </summary>
    /// <remarks>
    /// Hold it while you use the chains directly: <c>using (owner.LockObject.EnterScope())</c>. The methods of this class take it themselves.
    /// </remarks>
    public abstract Lock LockObject { get; }

    /// <summary>
    /// Finds an object by its unique key. The generator implements it. The caller must hold <see cref="LockObject"/>.
    /// </summary>
    /// <param name="key">The unique key.</param>
    /// <returns>The object, or <see langword="null"/> if the key does not exist.</returns>
    protected abstract TObject? FindObject(TKey key);

    /// <summary>
    /// Creates an object with the specified key, which has no owner yet. The generator implements it.
    /// </summary>
    /// <param name="key">The unique key.</param>
    /// <returns>The new object.</returns>
    protected abstract TObject NewObject(TKey key);

    /// <summary>
    /// Gets the state of the owner.
    /// </summary>
    public GoshujinState State { get; private set; } // Lock:LockObject

    /// <summary>
    /// Gets a value indicating whether the owner can be used. After it has been deleted, the methods do not find or create objects.
    /// </summary>
    public bool IsValid => this.State == GoshujinState.Valid;

    /// <summary>
    /// Changes <see cref="State"/> to <see cref="GoshujinState.Obsolete"/>. For storage libraries. The caller must hold <see cref="LockObject"/>.
    /// </summary>
    public void SetObsolete()
        => this.State = GoshujinState.Obsolete;

    /// <summary>
    /// Calls a method for each object of the primary chain while it holds <see cref="LockObject"/>.
    /// </summary>
    /// <remarks>
    /// The method must not add or delete objects, and should be short. Use <see cref="GetArray"/> for other work.
    /// </remarks>
    /// <param name="action">The method to call.</param>
    public void ForEach(Action<TObject> action)
    {
        using (this.LockObject.EnterScope())
        {
            if (!this.IsValid)
            {
                return;
            }

            if (((IGoshujin)this).EnumerateObjects() is IEnumerable<TObject> enumerable)
            {
                foreach (var x in enumerable)
                {
                    action(x);
                }
            }
        }
    }

    /// <summary>
    /// Returns the object (adapter) of a key, or creates it, without loading or locking its data.
    /// </summary>
    /// <param name="key">The unique key.</param>
    /// <param name="acquisitionMode">Specifies whether to get an existing object, create an object, or both.</param>
    /// <returns>The object, or <see langword="null"/> if the mode does not allow the operation or the owner is not valid.</returns>
    public TObject? GetObject(TKey key, AcquisitionMode acquisitionMode = AcquisitionMode.GetOnly)
    {
        using (this.LockObject.EnterScope())
        {
            if (!this.IsValid)
            {
                return default;
            }

            var obj = this.FindObject(key);
            if (obj is null)
            {// Object not found
                if (acquisitionMode == AcquisitionMode.GetOnly ||
                    acquisitionMode == AcquisitionMode.GetOnlyIgnoreState)
                {// Get or GetOnlyIgnoreState
                    return default;
                }
                else
                {// Create or GetOrCreate
                    obj = this.NewObject(key);
                    TObject.AddToGoshujin(obj, (TGoshujin)this, true);
                }
            }
            else
            {// Object found
                /*if (obj.GetControlState().HasFlag(DataControlState.Invalid))
                {// Invalid
                    if (acquisitionMode != AcquisitionMode.GetOnlyIgnoreState)
                    {
                        return default;
                    }
                }*/

                if (acquisitionMode == AcquisitionMode.CreateOnly)
                {// Create
                    return default;
                }
            }

            return obj;
        }
    }

    /// <summary>
    /// Returns the data of a key without keeping it locked. Waits up to <see cref="ValueLinkSettings.LockTimeout"/>.
    /// </summary>
    /// <remarks>
    /// Others can change the data after this method returns. To change it yourself, use <see cref="TryLock(TKey, AcquisitionMode, CancellationToken)"/>.
    /// </remarks>
    /// <param name="key">The unique key.</param>
    /// <param name="cancellationToken">A token that cancels the wait.</param>
    /// <returns>The data, or the default value if the key does not exist, the owner is not valid, or the wait timed out or was canceled.</returns>
    public ValueTask<TData?> TryGet(TKey key, CancellationToken cancellationToken = default)
        => this.TryGet(key, ValueLinkSettings.LockTimeout, cancellationToken);

    /// <summary>
    /// Returns the data of a key without keeping it locked.
    /// </summary>
    /// <remarks>
    /// Others can change the data after this method returns. To change it yourself, use <see cref="TryLock(TKey, AcquisitionMode, CancellationToken)"/>.
    /// </remarks>
    /// <param name="key">The unique key.</param>
    /// <param name="timeout">The maximum time to wait. <see cref="TimeSpan.Zero"/> does not wait.</param>
    /// <param name="cancellationToken">A token that cancels the wait.</param>
    /// <returns>The data, or the default value if the key does not exist, the owner is not valid, or the wait timed out or was canceled.</returns>
    public ValueTask<TData?> TryGet(TKey key, TimeSpan timeout, CancellationToken cancellationToken = default)
    {
        TObject? obj;
        using (this.LockObject.EnterScope())
        {
            if (!this.IsValid)
            {
                return ValueTask.FromResult<TData?>(default);
            }

            obj = this.FindObject(key);
            if (obj is null/* ||
                obj.GetControlState().HasFlag(DataControlState.Invalid)*/)
            {// Not found or invalid.
                return ValueTask.FromResult<TData?>(default);
            }
        }

        return obj.TryGet(timeout, cancellationToken);
    }

    /// <summary>
    /// Locks the data of a key, so that you can create or change it. Waits up to <see cref="ValueLinkSettings.LockTimeout"/>.
    /// </summary>
    /// <remarks>
    /// Always dispose the returned scope, and check <see cref="DataScope{TData}.IsValid"/> before you use its data. <see cref="DataScope{TData}.Result"/> gives the reason for a failure.<br/>
    /// A new object stays in the owner even if its data cannot be locked afterwards.
    /// </remarks>
    /// <param name="key">The unique key.</param>
    /// <param name="acquisitionMode">Specifies whether to get existing data, create data, or both.</param>
    /// <param name="cancellationToken">A token that cancels the wait.</param>
    /// <returns>A scope that contains the locked data, or only a result if the data could not be locked.</returns>
    public ValueTask<DataScope<TData>> TryLock(TKey key, AcquisitionMode acquisitionMode, CancellationToken cancellationToken = default)
        => this.TryLock(key, acquisitionMode, ValueLinkSettings.LockTimeout, cancellationToken);

    /// <summary>
    /// Locks the data of a key, so that you can create or change it.
    /// </summary>
    /// <remarks>
    /// Always dispose the returned scope, and check <see cref="DataScope{TData}.IsValid"/> before you use its data. <see cref="DataScope{TData}.Result"/> gives the reason for a failure.<br/>
    /// A new object stays in the owner even if its data cannot be locked afterwards.
    /// </remarks>
    /// <param name="key">The unique key.</param>
    /// <param name="acquisitionMode">Specifies whether to get existing data, create data, or both.</param>
    /// <param name="timeout">The maximum time to wait. <see cref="TimeSpan.Zero"/> does not wait.</param>
    /// <param name="cancellationToken">A token that cancels the wait.</param>
    /// <param name="factory">Creates the data if it does not exist. If it is <see langword="null"/>, the adapter creates default data.</param>
    /// <returns>A scope that contains the locked data, or only a result if the data could not be locked.</returns>
    public ValueTask<DataScope<TData>> TryLock(TKey key, AcquisitionMode acquisitionMode, TimeSpan timeout, CancellationToken cancellationToken = default, Func<IStructuralObject, TData>? factory = default)
    {
        TObject? obj;
        using (this.LockObject.EnterScope())
        {
            if (!this.IsValid)
            {
                return ValueTask.FromResult(new DataScope<TData>(DataScopeResult.Obsolete));
            }

            obj = this.FindObject(key);
            if (obj is null)
            {// Object not found
                if (acquisitionMode == AcquisitionMode.GetOnly ||
                    acquisitionMode == AcquisitionMode.GetOnlyIgnoreState)
                {// GetOnly or GetOnlyIgnoreState
                    return ValueTask.FromResult(new DataScope<TData>(DataScopeResult.NotFound));
                }
                else
                {// Create or GetOrCreate
                    obj = this.NewObject(key);
                    TObject.AddToGoshujin(obj, (TGoshujin)this, true);
                }
            }
            else
            {// Object found
                /*if (obj.GetControlState().HasFlag(DataControlState.Invalid) &&
                    acquisitionMode != AcquisitionMode.GetOnlyIgnoreState)
                {
                    return ValueTask.FromResult(new DataScope<TData>(DataScopeResult.Obsolete));
                }*/

                if (acquisitionMode == AcquisitionMode.CreateOnly)
                {// Create
                    return ValueTask.FromResult(new DataScope<TData>(DataScopeResult.AlreadyExists));
                }
            }
        }

        return obj.TryLock(acquisitionMode, timeout, cancellationToken, factory);
    }

    /// <summary>
    /// Deletes the object of a key and its data. Waits while the data is locked.
    /// </summary>
    /// <remarks>
    /// Do not wait for this method while you hold a scope of the same data. Use <see cref="DataScope{TData}.UnlockAndDelete(DateTime)"/> instead.
    /// </remarks>
    /// <param name="key">The unique key.</param>
    /// <param name="forceDeleteAfter">The UTC time after which the object is deleted even if its data is locked. The default value waits without a limit.</param>
    /// <param name="writeJournal"><see langword="true"/> to record the deletion in the journal.</param>
    /// <returns><see cref="DataScopeResult.Deleted"/>, <see cref="DataScopeResult.ForceDeleted"/>, or <see cref="DataScopeResult.NotFound"/>.</returns>
    public async Task<DataScopeResult> Delete(TKey key, DateTime forceDeleteAfter = default, bool writeJournal = true)
    {
        TObject? obj;
        var delay = false;
        bool deleted = false;
        var result = DataScopeResult.Deleted;

Retry:
        if (delay)
        {
            await Task.Delay(DelayInMilliseconds).ConfigureAwait(false);
        }

        using (this.LockObject.EnterScope())
        {
            obj = this.FindObject(key);
            if (obj is null)
            {// Object not found
                return DataScopeResult.NotFound;
            }

            if (forceDeleteAfter == default ||
                DateTime.UtcNow <= forceDeleteAfter)
            {
                if (!ObjectProtectionStateHelper.TryDelete(ref obj.GetProtectionStateRef(), out var originalState))
                {// Protected
                    delay = true;
                    goto Retry;
                }

                deleted = originalState != ObjectProtectionState.Deleted;
            }
            else
            {// Force delete
                deleted = ObjectProtectionStateHelper.ForceDelete(ref obj.GetProtectionStateRef());
                result = DataScopeResult.ForceDeleted;
            }

            if (deleted)
            {
                TObject.RemoveFromGoshujin(obj, (TGoshujin)this, writeJournal);
            }
        }

        /*if (obj is IStructuralObject y)
        {
            await y.DeleteData(forceDeleteAfter, writeJournal).ConfigureAwait(false);
        }*/

        if (deleted)
        {
            await obj.DeletePoint(forceDeleteAfter, writeJournal).ConfigureAwait(false);
        }

        return result;
    }

    /// <summary>
    /// Takes the lock, and returns a copy of the primary chain.
    /// </summary>
    /// <returns>The objects in the order of the primary chain. Empty if the owner is not valid or the model has no primary link.</returns>
    public TObject[] GetArray()
    {
        using (this.LockObject.EnterScope())
        {
            if (!this.IsValid)
            {
                return [];
            }

            return Internal.ChainHelper.ToArray<TObject>((IGoshujin)this);
        }
    }

    /// <summary>
    /// Stores the objects of the primary chain, and releases them from memory if requested. The generated owner calls it for a storage library.
    /// </summary>
    /// <param name="storeMode">Specifies whether the objects are also released from memory.</param>
    /// <returns><see langword="true"/> if all objects were stored; <see langword="false"/> if an object could not be stored, which ends the operation.</returns>
    protected async Task<bool> GoshujinStoreData(StoreMode storeMode)
    {
        var array = this.GetArray();
        foreach (var x in array)
        {
            if (x is IStructuralObject y && await y.StoreData(storeMode).ConfigureAwait(false) == false)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Makes the owner obsolete, and deletes all objects and their data. Waits while data is locked. The generated owner calls it for a storage library.
    /// </summary>
    /// <param name="forceDeleteAfter">The UTC time after which data is deleted even if it is in use. The default value waits without a limit.</param>
    /// <param name="writeJournal"><see langword="true"/> to record the deletion in the journal.</param>
    /// <returns>A task that completes when all objects are deleted.</returns>
    protected async Task GoshujinDeleteData(DateTime forceDeleteAfter, bool writeJournal)
    {
        TObject[] array = [];
        using (this.LockObject.EnterScope())
        {
            this.SetObsolete();

            if (this is IGoshujin goshujin)
            {
                array = Internal.ChainHelper.ToArray<TObject>(goshujin);
                goshujin.ClearChains();
            }
        }

        foreach (var obj in array)
        {
Retry:
            var deleted = false;
            if (forceDeleteAfter == default ||
                DateTime.UtcNow <= forceDeleteAfter)
            {
                if (!ObjectProtectionStateHelper.TryDelete(ref obj.GetProtectionStateRef(), out var originalState))
                {// Protected
                    await Task.Delay(DelayInMilliseconds).ConfigureAwait(false);
                    goto Retry;
                }

                deleted = originalState != ObjectProtectionState.Deleted;
            }
            else
            {// Force delete
                deleted = ObjectProtectionStateHelper.ForceDelete(ref obj.GetProtectionStateRef());
            }

            if (deleted)
            {
                await obj.DeletePoint(forceDeleteAfter, writeJournal).ConfigureAwait(false);
                // TObject.RemoveFromGoshujin(obj, (TGoshujin)this, true);
            }
        }
    }
}
