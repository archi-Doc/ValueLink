// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Arc.Threading;
using Tinyhand;

#pragma warning disable SA1202 // Elements should be ordered by access

namespace ValueLink;

/// <summary>
/// Provides snapshots and storage lifecycle operations for a semaphore-protected owner.
/// </summary>
/// <typeparam name="TObject">The type of object class.</typeparam>
/// <typeparam name="TGoshujin">The type of goshujin class.</typeparam>
public abstract class SerializableGoshujin<TObject, TGoshujin> : ISerializableSemaphore
    where TObject : class, IValueLinkObjectInternal<TGoshujin, TObject>
    where TGoshujin : SerializableGoshujin<TObject, TGoshujin>, IGoshujin<TObject>
{
    /// <summary>
    /// Gets the non-reentrant semaphore protecting the owner.
    /// </summary>
    public abstract SemaphoreLock LockObject { get; }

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
    /// Copies primary-chain object references while holding the owner lock.
    /// </summary>
    /// <returns>A snapshot, or an empty array when no enumerable primary chain exists.</returns>
    /// <remarks>Call outside an already-held owner lock; the semaphore is not reentrant.</remarks>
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
