// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Threading;

namespace ValueLink;

/// <summary>
/// Provides the lock of an owner. Generated owners with <see cref="IsolationLevel.ReadCommitted"/> implement it.
/// </summary>
public interface IReadCommittedLockProvider
{
    /// <summary>
    /// Gets the lock that protects the chains of the owner. It does not lock the data of the objects.
    /// </summary>
    Lock LockObject { get; }
}
