// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Runtime.CompilerServices;
using System.Threading;

namespace ValueLink;

/// <summary>
/// Changes an <see cref="ObjectProtectionState"/> atomically. For implementations of <see cref="IDataLocker{TData}"/>.
/// </summary>
/// <remarks>
/// Call <see cref="TryProtect(ref byte)"/> after you have acquired the lock of the data, and <see cref="Unprotect(ref byte)"/> before you release it.
/// </remarks>
public static class ObjectProtectionStateHelper
{
    /// <summary>
    /// Determines whether the object is deleted or about to be deleted.
    /// </summary>
    /// <param name="state">The state.</param>
    /// <returns><see langword="true"/> for <see cref="ObjectProtectionState.PendingDeletion"/> and <see cref="ObjectProtectionState.Deleted"/>; otherwise, <see langword="false"/>.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsObsolete(ObjectProtectionState state)
    {
        return state == ObjectProtectionState.Deleted || state == ObjectProtectionState.PendingDeletion;
    }

    /// <summary>
    /// Determines whether the object is deleted or about to be deleted.
    /// </summary>
    /// <param name="state">The state as a byte.</param>
    /// <returns><see langword="true"/> for <see cref="ObjectProtectionState.PendingDeletion"/> and <see cref="ObjectProtectionState.Deleted"/>; otherwise, <see langword="false"/>.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsObsolete(byte state)
    {
        return state == (byte)ObjectProtectionState.Deleted || state == (byte)ObjectProtectionState.PendingDeletion;
    }

    /// <summary>
    /// Changes the state from <see cref="ObjectProtectionState.Unprotected"/> to <see cref="ObjectProtectionState.Protected"/>.
    /// </summary>
    /// <param name="state">The field that stores the state.</param>
    /// <returns><see langword="true"/> if the state was changed; <see langword="false"/> if the object is in use or deleted. In this case, do not use the data.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool TryProtect(ref byte state)
    {
        return Interlocked.CompareExchange(ref state, (byte)ObjectProtectionState.Protected, (byte)ObjectProtectionState.Unprotected) == (byte)ObjectProtectionState.Unprotected;
    }

    /// <summary>
    /// Changes the state from <see cref="ObjectProtectionState.Protected"/> to <see cref="ObjectProtectionState.Unprotected"/>. Other states do not change.
    /// </summary>
    /// <param name="state">The field that stores the state.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Unprotect(ref byte state)
    {
        Interlocked.CompareExchange(ref state, (byte)ObjectProtectionState.Unprotected, (byte)ObjectProtectionState.Protected);
    }

    /// <summary>
    /// Changes the state from <see cref="ObjectProtectionState.Protected"/> to <see cref="ObjectProtectionState.PendingDeletion"/>. For <see cref="IDataUnlocker.UnlockAndDelete"/>.
    /// </summary>
    /// <param name="state">The field that stores the state.</param>
    /// <returns><see langword="true"/> if the state was changed; <see langword="false"/> if it was not <see cref="ObjectProtectionState.Protected"/>.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool TryMarkPendingDeletion(ref byte state)
    {
        return Interlocked.CompareExchange(ref state, (byte)ObjectProtectionState.PendingDeletion, (byte)ObjectProtectionState.Protected) == (byte)ObjectProtectionState.Protected;
    }

    /// <summary>
    /// Changes any state to <see cref="ObjectProtectionState.Deleted"/>, even if the data is in use.
    /// </summary>
    /// <param name="state">The field that stores the state.</param>
    /// <returns><see langword="true"/> if the state was changed; <see langword="false"/> if the object was already deleted.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool ForceDelete(ref byte state)
    {
        return Interlocked.Exchange(ref state, (byte)ObjectProtectionState.Deleted) != (byte)ObjectProtectionState.Deleted;
    }

    /// <summary>
    /// Changes the state to <see cref="ObjectProtectionState.Deleted"/>, unless it is <see cref="ObjectProtectionState.Protected"/>.
    /// </summary>
    /// <param name="state">The field that stores the state.</param>
    /// <param name="originalState">The state before the call. If it is <see cref="ObjectProtectionState.Deleted"/>, the object had been deleted before.</param>
    /// <returns><see langword="true"/> if the state is now <see cref="ObjectProtectionState.Deleted"/>; <see langword="false"/> if the data is in use.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool TryDelete(ref byte state, out ObjectProtectionState originalState)
    {
        byte byteState;
        do
        {
            byteState = Volatile.Read(ref state);
            if (byteState == (byte)ObjectProtectionState.Protected)
            {// Protected
                originalState = ObjectProtectionState.Protected;
                return false;
            }
        }
        while (Interlocked.CompareExchange(ref state, (byte)ObjectProtectionState.Deleted, (byte)byteState) != byteState);

        originalState = (ObjectProtectionState)byteState;
        return true;
    }
}
