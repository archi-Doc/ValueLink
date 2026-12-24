// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

namespace ValueLink;

/// <summary>
/// Specifies whether <c>TryLock</c> gets an existing object, creates an object, or both.
/// </summary>
public enum AcquisitionMode
{
    /// <summary>
    /// Gets an existing object. Fails if the key does not exist.
    /// </summary>
    GetOnly,

    /// <summary>
    /// Gets an existing object, or creates one if the key does not exist.
    /// </summary>
    GetOrCreate,

    /// <summary>
    /// Creates an object. Fails if the key already exists.
    /// </summary>
    CreateOnly,

    /// <summary>
    /// The same as <see cref="GetOnly"/>, but also locks data with the flag <see cref="DataControlState.NotLockable"/>, if the adapter of a <see cref="IsolationLevel.ReadCommitted"/> model supports it.
    /// </summary>
    GetOnlyIgnoreState,
}
