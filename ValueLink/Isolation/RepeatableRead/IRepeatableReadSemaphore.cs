// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Threading;

namespace ValueLink;

/// <summary>
/// Counts the writers of an owner with <see cref="IsolationLevel.RepeatableRead"/>, so that a storage library can release the owner when it is not in use. For generated code and storage libraries.
/// </summary>
/// <remarks>
/// Hold <see cref="LockObject"/> while you use the members, except for the methods whose names begin with <c>LockAnd</c>, which take it themselves.
/// </remarks>
public interface IRepeatableReadSemaphore
{
    /// <summary>
    /// Gets the lock that protects the owner and the members of this interface.
    /// </summary>
    public Lock LockObject { get; }

    /// <summary>
    /// Gets or sets the state of the owner.
    /// </summary>
    public GoshujinState State { get; set; } // Lock:LockObject

    /// <summary>
    /// Gets or sets the number of references, which is usually the number of writers that are not disposed.
    /// </summary>
    public int AcquisitionCount { get; set; } // Lock:LockObject

    /// <summary>
    /// Gets a value indicating whether the owner accepts new writers.
    /// </summary>
    public bool IsValid
        => this.State == GoshujinState.Valid;

    /// <summary>
    /// Gets a value indicating whether the owner is valid and has no references, so that it can be released.
    /// </summary>
    public bool CanRelease
        => this.State == GoshujinState.Valid && this.AcquisitionCount == 0;

    /// <summary>
    /// Makes sure that the caller has a reference to the owner.
    /// </summary>
    /// <param name="count">The number of references that the caller has. It becomes 1 if it was 0, and 0 if the owner is not valid.</param>
    /// <returns><see langword="true"/> if the caller has a reference; <see langword="false"/> if the owner is not valid.</returns>
    public bool TryAcquire(ref int count)
    {
        if (!this.IsValid)
        {// Invalid (Releasing/Obsolete)
            this.AcquisitionCount -= count;
            count = 0;
            return false;
        }
        else if (count > 0)
        {// Already acquired
            return true;
        }
        else
        {// Acquire 1
            this.AcquisitionCount++;
            count = 1;
            return true;
        }
    }

    /// <summary>
    /// Adds a reference to the owner.
    /// </summary>
    /// <returns><see langword="true"/> if a reference was added; <see langword="false"/> if the owner is not valid.</returns>
    public bool TryAcquireOne()
    {
        if (!this.IsValid)
        {// Invalid (Unloading/Obsolete)
            return false;
        }
        else
        {// Acquire 1
            this.AcquisitionCount++;
            return true;
        }
    }

    /// <summary>
    /// Takes the lock, and adds a reference to the owner.
    /// </summary>
    /// <returns><see langword="true"/> if a reference was added; <see langword="false"/> if the owner is not valid.</returns>
    public bool LockAndTryAcquireOne()
    {
        using (this.LockObject.EnterScope())
        {
            return this.TryAcquireOne();
        }
    }

    /// <summary>
    /// Removes a reference to the owner.
    /// </summary>
    public void ReleaseOne()
    {
        this.AcquisitionCount--;
    }

    /// <summary>
    /// Takes the lock, and removes a reference to the owner.
    /// </summary>
    public void LockAndReleaseOne()
    {
        using (this.LockObject.EnterScope())
        {
            this.ReleaseOne();
        }
    }

    /// <summary>
    /// Removes all references of the caller.
    /// </summary>
    /// <param name="count">The number of references that the caller has. It becomes 0.</param>
    public void Release(ref int count)
    {
        this.AcquisitionCount -= count;
        count = 0;
    }

    /// <summary>
    /// Takes the lock, and removes all references of the caller.
    /// </summary>
    /// <param name="count">The number of references that the caller has. It becomes 0.</param>
    public void LockAndRelease(ref int count)
    {
        if (count == 0)
        {
            return;
        }

        using (this.LockObject.EnterScope())
        {
            this.Release(ref count);
        }
    }

    /// <summary>
    /// Takes the lock, and changes a valid owner to <see cref="GoshujinState.Releasing"/>, so that it does not accept new writers.
    /// </summary>
    /// <param name="state">The state of the owner after the call.</param>
    /// <returns><see langword="true"/> if the owner was valid and had no references, so that it can be released now; otherwise, <see langword="false"/>.</returns>
    public bool LockAndTryRelease(out GoshujinState state)
    {
        var result = false;
        using (this.LockObject.EnterScope())
        {
            if (!this.IsValid)
            {// Invalid (Releasing/Obsolete)
            }
            else
            {// Valid
                this.State = GoshujinState.Releasing;
                if (this.AcquisitionCount > 0)
                {// Acquired
                }
                else
                {// Can unload
                    result = true;
                }
            }

            state = this.State;
        }

        return result;
    }

    /// <summary>
    /// Changes the state to <see cref="GoshujinState.Obsolete"/>.
    /// </summary>
    public void SetObsolete()
        => this.State = GoshujinState.Obsolete;

    /// <summary>
    /// Changes the state to <see cref="GoshujinState.Releasing"/>.
    /// </summary>
    public void SetReleasing()
        => this.State = GoshujinState.Releasing;

    /// <summary>
    /// Takes the lock, and changes the state to <see cref="GoshujinState.Releasing"/>. Existing writers can still finish.
    /// </summary>
    public void LockAndSetReleasing()
    {
        using (this.LockObject.EnterScope())
        {
            this.State = GoshujinState.Releasing;
        }
    }
}
