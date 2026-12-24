// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Collections;

namespace ValueLink;

/// <summary>
/// The owner of linked objects (goshujin means master in Japanese). Every generated <c>GoshujinClass</c> implements it.
/// </summary>
/// <remarks>
/// The methods do not take the lock of the owner. If the owner has one, hold it while you call them.
/// </remarks>
public interface IGoshujin
{
    /// <summary>
    /// Removes all objects from all chains. The objects keep this owner; use <see cref="ClearAll"/> or <c>Remove</c> to release them.
    /// </summary>
    void ClearChains();

    /// <summary>
    /// Removes every object of the primary chain from this owner and from all chains.
    /// </summary>
    /// <exception cref="System.NotImplementedException">The model has no primary link, or its isolation level is not <see cref="IsolationLevel.None"/> or <see cref="IsolationLevel.Serializable"/>.</exception>
    void ClearAll();

    /// <summary>
    /// Returns the objects of the primary chain.
    /// </summary>
    /// <returns>The objects. Empty if the model has no primary link.</returns>
    IEnumerable EnumerateObjects();
}

/// <summary>
/// An owner that can add and remove objects directly. Generated owners with <see cref="IsolationLevel.None"/> and <see cref="IsolationLevel.Serializable"/> implement it.
/// </summary>
/// <typeparam name="TObject">The type of the objects.</typeparam>
/// <remarks>
/// The methods do not take the lock of the owner. With <see cref="IsolationLevel.Serializable"/>, hold it while you call them.
/// </remarks>
public interface IGoshujin<TObject> : IGoshujin
    where TObject : class
{
    /// <summary>
    /// Adds an object to this owner and to its chains, except those with <see cref="LinkAttribute.AutoLink"/> = <see langword="false"/>.
    /// </summary>
    /// <remarks>
    /// The same as <c>obj.Goshujin = owner</c>. The object first leaves its previous owner. Nothing happens if this is already the owner of the object.<br/>
    /// Objects with the same unique key are not rejected.
    /// </remarks>
    /// <param name="obj">The object to add.</param>
    void Add(TObject obj);

    /// <summary>
    /// Removes an object from this owner and from all chains.
    /// </summary>
    /// <remarks>
    /// The same as <c>obj.Goshujin = null</c>, if this is the owner of the object.
    /// </remarks>
    /// <param name="obj">The object to remove.</param>
    /// <returns><see langword="true"/> if the object was removed; <see langword="false"/> if this is not the owner of the object.</returns>
    bool Remove(TObject obj);

    /*/// <summary>
    /// Adds all objects in the specified queue to the Goshujin.
    /// </summary>
    /// <param name="queue">The queue containing objects to add.</param>
    void AddAll(ref TemporaryQueue<TObject> queue);

    /// <summary>
    /// Removes all objects in the specified queue from the Goshujin.
    /// </summary>
    /// <param name="queue">The queue containing objects to remove.</param>
    void RemoveAll(ref TemporaryQueue<TObject> queue);*/
}
