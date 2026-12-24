// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System;
using System.Threading.Tasks;

namespace ValueLink;

/// <summary>
/// Releases the data of a <see cref="DataScope{TData}"/>. Implement it together with <see cref="IDataLocker{TData}"/>, and pass it to the scope.
/// </summary>
public interface IDataUnlocker
{
    /// <summary>
    /// Releases the lock. The scope calls it once, when it is disposed.
    /// </summary>
    void Unlock();

    /// <summary>
    /// Releases the lock, so that the object can be deleted. <see cref="DataScope{TData}.UnlockAndDelete(DateTime)"/> calls it, and then deletes the object.
    /// </summary>
    /// <returns><see langword="true"/> if the scope should delete the object; <see langword="false"/> if the object is already deleted.</returns>
    bool UnlockAndDelete();

    /// <summary>
    /// Returns the control flags of the data.
    /// </summary>
    /// <returns>The flags, or <see cref="DataControlState.None"/> if the adapter does not use them.</returns>
    DataControlState GetControlState();

    /// <summary>
    /// Sets the control flags of the data. An adapter that does not use them can ignore the call.
    /// </summary>
    /// <param name="state">The new flags, which replace the old ones.</param>
    void SetControlState(DataControlState state);
}
