// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

namespace ValueLink;

/// <summary>
/// The state of an owner with <see cref="IsolationLevel.RepeatableRead"/> or <see cref="IsolationLevel.ReadCommitted"/>. It changes when a storage library releases or deletes the owner.
/// </summary>
public enum GoshujinState
{
    /// <summary>
    /// The owner can be used. This is the state of a new owner.
    /// </summary>
    Valid,

    /// <summary>
    /// The owner is being released from memory, and does not accept new writers.
    /// </summary>
    Releasing,

    /// <summary>
    /// The owner has been released or deleted. Do not use it any longer.
    /// </summary>
    Obsolete,
}
