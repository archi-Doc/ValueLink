// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Arc.Threading;
using Tinyhand;

#pragma warning disable SA1202 // Elements should be ordered by access

namespace ValueLink;

/// <summary>
/// The base class of generated owners with <see cref="IsolationLevel.Serializable"/>: one lock protects the owner, its chains, and its objects.
/// </summary>
/// <typeparam name="TObject">The type of the objects.</typeparam>
/// <typeparam name="TGoshujin">The type of the generated owner.</typeparam>
/// <remarks>
/// Take <see cref="LockObject"/> yourself around every use of the owner, its chains, and value properties, because <c>Add</c>, <c>Remove</c>, and the chains do not take it.<br/>
/// <see cref="GetArray"/>, serialization of the owner, and synchronization take the lock themselves. The lock is not reentrant, so do not call them while you hold it.
/// </remarks>
/// <example>
/// <code>
/// using (await owner.LockObject.EnterScopeAsync()) // EnterScope() in synchronous code.
/// {
///     owner.Add(new Order { Id = 1 });
///     var first = owner.IdChain.First;
/// }
/// </code>
/// </example>
public abstract class SerializableGoshujin<TObject, TGoshujin> : ISerializableSemaphore
    where TObject : class, IValueLinkObjectInternal<TGoshujin, TObject>
    where TGoshujin : SerializableGoshujin<TObject, TGoshujin>, IGoshujin<TObject>
{
    /// <summary>
    /// Gets the lock of the owner. It is not reentrant: taking it twice causes a deadlock.
    /// </summary>
    /// <remarks>
    /// Use <c>using (owner.LockObject.EnterScope())</c>, or <c>using (await owner.LockObject.EnterScopeAsync())</c>, which can be held during an <see langword="await"/>. It does not work with the <see langword="lock"/> statement.
    /// </remarks>
    public abstract SemaphoreLock LockObject { get; }

    /// <summary>
    /// Stores the objects of the primary chain, and releases them from memory if requested. The generated owner calls it for a storage library.
    /// </summary>
    /// <param name="storeMode">Specifies whether the objects are also released from memory.</param>
    /// <returns><see langword="true"/> if all objects were stored; <see langword="false"/> if an object could not be stored, which ends the operation.</returns>
    protected async Task<bool> GoshujinStoreData(StoreMode storeMode)
    {
        if (storeMode == StoreMode.StoreOnly)
        {
            TObject[] array;
            await this.LockObject.EnterAsync().ConfigureAwait(false);
            try
            {
                array = Internal.ChainHelper.ToArray<TObject>((IGoshujin)this);
            }
            finally
            {
                this.LockObject.Exit();
            }

            foreach (var x in array)
            {
                if (x is IStructuralObject y && await y.StoreData(storeMode).ConfigureAwait(false) == false)
                {
                    return false;
                }
            }
        }
        else
        {
            await this.LockObject.EnterAsync().ConfigureAwait(false);
            try
            {
                var e = (this as IEnumerable<TObject>) ?? [];
                foreach (var x in e)
                {
                    if (x is IStructuralObject y && await y.StoreData(storeMode).ConfigureAwait(false) == false)
                    {
                        return false;
                    }
                }
            }
            finally
            {
                this.LockObject.Exit();
            }
        }

        return true;
    }

    /// <summary>
    /// Removes all objects from the chains, and deletes their data. The generated owner calls it for a storage library.
    /// </summary>
    /// <param name="forceDeleteAfter">The UTC time after which data is deleted even if it is in use. The default value waits without a limit.</param>
    /// <param name="writeJournal"><see langword="true"/> to record the deletion in the journal.</param>
    /// <returns>A task that completes when all objects are deleted.</returns>
    protected async Task GoshujinDeleteData(DateTime forceDeleteAfter, bool writeJournal)
    {
        TObject[] array;
        await this.LockObject.EnterAsync().ConfigureAwait(false);
        try
        {
            var g = (IGoshujin)this;
            array = Internal.ChainHelper.ToArray<TObject>(g);
            g.ClearChains();
        }
        finally
        {
            this.LockObject.Exit();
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
    /// <remarks>
    /// Use it to enumerate the objects without holding the lock. Do not call it while you hold the lock, which causes a deadlock.
    /// </remarks>
    /// <returns>The objects in the order of the primary chain. Empty if the model has no primary link.</returns>
    public TObject[] GetArray()
    {
        TObject[] array;
        using (this.LockObject.EnterScope())
        {
            array = Internal.ChainHelper.ToArray<TObject>((IGoshujin)this);
        }

        return array;
    }
}
