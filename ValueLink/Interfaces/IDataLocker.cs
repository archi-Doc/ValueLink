// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System;
using System.Threading;
using System.Threading.Tasks;
using Tinyhand;

namespace ValueLink;

/// <summary>
/// An adapter that loads, locks, and deletes the data of one object. A model with <see cref="IsolationLevel.ReadCommitted"/> must implement it.
/// </summary>
/// <typeparam name="TData">The type of the data.</typeparam>
/// <remarks>
/// <see cref="ReadCommittedGoshujin{TKey, TData, TObject, TGoshujin}"/> finds or creates the object of a key, and then calls these methods without holding its own lock.<br/>
/// While the data is locked, set the protection state with <see cref="ObjectProtectionStateHelper.TryProtect(ref byte)"/>, and reset it with <see cref="ObjectProtectionStateHelper.Unprotect(ref byte)"/>
/// before you release the lock. The owner uses this state to delete an object only once, and not while it is in use.
/// </remarks>
public interface IDataLocker<TData>
    where TData : notnull
{
    /// <summary>
    /// Returns a reference to the field that stores the <see cref="ObjectProtectionState"/> of this object.
    /// </summary>
    /// <returns>A reference to the same field for each call. Its first value must be 0 (<see cref="ObjectProtectionState.Unprotected"/>).</returns>
    ref byte GetProtectionStateRef();

    /*/// <summary>
    /// Gets the current control state of the associated data resource.
    /// </summary>
    /// <returns>
    /// The current <see cref="DataControlState" /> value.
    /// </returns>
    DataControlState GetControlState();*/

    /// <summary>
    /// Returns the data without keeping it locked, and loads it if necessary.
    /// </summary>
    /// <param name="timeout">The maximum time to wait, if the data cannot be read immediately.</param>
    /// <param name="cancellationToken">A token that cancels the wait.</param>
    /// <returns>The data, or the default value if it does not exist, or the wait timed out or was canceled.</returns>
    ValueTask<TData?> TryGet(TimeSpan timeout, CancellationToken cancellationToken);

    /// <summary>
    /// Locks the data, and loads or creates it if necessary.
    /// </summary>
    /// <param name="acquisitionMode">Specifies whether to get existing data, create data, or both.</param>
    /// <param name="timeout">The maximum time to wait for the lock.</param>
    /// <param name="cancellationToken">A token that cancels the wait.</param>
    /// <param name="factory">Creates the data from this object. If it is <see langword="null"/>, the adapter creates default data.</param>
    /// <returns>A scope with the locked data, or a scope that contains only the reason of the failure. The caller disposes it.</returns>
    ValueTask<DataScope<TData>> TryLock(AcquisitionMode acquisitionMode, TimeSpan timeout, CancellationToken cancellationToken, Func<IStructuralObject, TData>? factory);

    /// <summary>
    /// Deletes the data of this object. The owner calls it after it has removed the object and set the protection state to <see cref="ObjectProtectionState.Deleted"/>.
    /// </summary>
    /// <param name="forceDeleteAfter">The UTC time after which the data is deleted even if it is still in use. The default value waits without a limit.</param>
    /// <param name="writeJournal"><see langword="true"/> to record the deletion in the journal.</param>
    /// <returns>A task that completes when the data is deleted.</returns>
    Task DeletePoint(DateTime forceDeleteAfter, bool writeJournal);
}
