// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System;

namespace ValueLink;

/// <summary>
/// Contains the settings of the library, which apply to the whole process.
/// </summary>
public static class ValueLinkSettings
{
    private static TimeSpan lockTimeout = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Gets or sets <see cref="LockTimeout"/> in milliseconds. -1 waits without a limit.
    /// </summary>
    public static int LockTimeoutInMilliseconds
    {
        get => (int)lockTimeout.TotalMilliseconds;
        set => lockTimeout = TimeSpan.FromMilliseconds(value);
    }

    /// <summary>
    /// Gets or sets how long the methods without a timeout parameter wait for a lock. The default is 1 second, and <see cref="System.Threading.Timeout.InfiniteTimeSpan"/> waits without a limit.
    /// </summary>
    /// <remarks>
    /// It applies to <c>TryLockAsync</c> with <see cref="IsolationLevel.RepeatableRead"/>, and to <c>TryGet</c> and <c>TryLock</c> with <see cref="IsolationLevel.ReadCommitted"/>.
    /// The synchronous <c>TryLock</c> with <see cref="IsolationLevel.RepeatableRead"/> and <c>LockObject</c> always wait without a limit.
    /// </remarks>
    public static TimeSpan LockTimeout
    {
        get => lockTimeout;
        set => lockTimeout = value;
    }
}
