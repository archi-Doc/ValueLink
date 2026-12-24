// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

namespace ValueLink;

/// <summary>
/// The result of an attempt to lock or delete data.
/// </summary>
public enum DataScopeResult
{
    /// <summary>
    /// The data does not exist. The result of <see cref="AcquisitionMode.GetOnly"/>, <see cref="AcquisitionMode.GetOnlyIgnoreState"/>, and a deletion.
    /// </summary>
    NotFound,

    /// <summary>
    /// Existing data is locked. The result of <see cref="AcquisitionMode.GetOnly"/>, <see cref="AcquisitionMode.GetOnlyIgnoreState"/>, and <see cref="AcquisitionMode.GetOrCreate"/>.
    /// </summary>
    Retrieved,

    /// <summary>
    /// New data is locked. The result of <see cref="AcquisitionMode.GetOrCreate"/> and <see cref="AcquisitionMode.CreateOnly"/>.
    /// </summary>
    Created,

    /// <summary>
    /// The data already exists, so it was not created. The result of <see cref="AcquisitionMode.CreateOnly"/>.
    /// </summary>
    AlreadyExists,

    /// <summary>
    /// The object was deleted.
    /// </summary>
    Deleted,

    /// <summary>
    /// The object was deleted after the time limit, without waiting for its lock.
    /// </summary>
    ForceDeleted,

    /// <summary>
    /// The lock was not released before the timeout, or the operation was canceled.
    /// </summary>
    Timeout,

    /// <summary>
    /// The object or its owner has been deleted or released, so the data can no longer be locked.
    /// </summary>
    Obsolete,

    /// <summary>
    /// The data has the flag <see cref="DataControlState.NotLockable"/>.
    /// </summary>
    NotLockable,

    /// <summary>
    /// The storage has been shut down.
    /// </summary>
    Shutdown,
}
