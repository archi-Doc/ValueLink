// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

namespace ValueLink;

/// <summary>
/// Shows whether an object with <see cref="IsolationLevel.ReadCommitted"/> can be deleted. The object stores it as a byte (<see cref="IDataLocker{TData}.GetProtectionStateRef"/>); change it with <see cref="ObjectProtectionStateHelper"/>.
/// </summary>
public enum ObjectProtectionState : byte
{
    /// <summary>
    /// The data is not in use, so the object can be deleted. This is the state of a new object.
    /// </summary>
    Unprotected,

    /// <summary>
    /// The data is locked. A deletion waits until it is released.
    /// </summary>
    Protected,

    /// <summary>
    /// The data was released in order to delete the object. The data can no longer be locked.
    /// </summary>
    PendingDeletion,

    /// <summary>
    /// The object is deleted.
    /// </summary>
    Deleted,
}
