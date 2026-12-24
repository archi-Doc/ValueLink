// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Arc.Threading;

namespace ValueLink;

/// <summary>
/// Provides the lock of an owner. Generated owners with <see cref="IsolationLevel.Serializable"/> implement it.
/// </summary>
public interface ISerializableSemaphore
{
    /// <summary>
    /// Gets the lock of the owner. It is not reentrant.
    /// </summary>
    public SemaphoreLock LockObject { get; }
}
