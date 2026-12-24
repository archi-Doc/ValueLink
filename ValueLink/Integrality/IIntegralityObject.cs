// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System;
using Arc.Collections;
using Tinyhand.IO;

namespace ValueLink.Integrality;

/// <summary>
/// Provides the cached hash of an object or owner for synchronization. Models with <see cref="ValueLinkObjectAttribute.Integrality"/> and their owners implement it explicitly, so cast them to use it.
/// </summary>
public interface IIntegralityObject
{
    /// <summary>
    /// Resets the cached hash of this object and of its owner.
    /// </summary>
    /// <remarks>
    /// Value properties and changes of the owner do this automatically. Call it after any other change of a serialized member: <c>((IIntegralityObject)item).ClearIntegralityHash()</c>.
    /// </remarks>
    void ClearIntegralityHash();

    /// <summary>
    /// Returns the hash of the serialized content, which is calculated if it is not cached.
    /// </summary>
    /// <remarks>
    /// An owner with <see cref="IsolationLevel.Serializable"/> takes its lock.
    /// </remarks>
    /// <returns>The hash.</returns>
    ulong GetIntegralityHash();
}

/// <summary>
/// Contains the synchronization operations of an owner. The generator implements it; use <see cref="Integrality{TGoshujin, TObject}"/> instead.
/// </summary>
public interface IIntegralityGoshujin : IIntegralityObject
{
    /// <summary>
    /// Local side: compares the keys and hashes of the source with this owner, removes objects if the engine requires it, and requests the objects that differ.
    /// </summary>
    /// <param name="engine">The settings.</param>
    /// <param name="reader">The keys and hashes of the source.</param>
    /// <param name="writer">Receives the keys to request.</param>
    void Compare(IIntegralityEngine engine, ref TinyhandReader reader, ref TinyhandWriter writer);

    /// <summary>
    /// Local side: adds the received objects to this owner, and requests the objects that are still missing.
    /// </summary>
    /// <param name="engine">The settings.</param>
    /// <param name="reader">The objects from the source.</param>
    /// <param name="writer">Receives the keys to request.</param>
    /// <param name="integratedCount">The number of objects that were added or replaced, which this method increases.</param>
    void Integrate(IIntegralityEngine engine, ref TinyhandReader reader, ref TinyhandWriter writer, ref int integratedCount);

    /// <summary>
    /// Source side: creates the response to a request.
    /// </summary>
    /// <param name="engine">The settings.</param>
    /// <param name="request">The request of the local side.</param>
    /// <returns>The response. The caller returns its memory to the pool.</returns>
    BytePool.RentedMemory Differentiate(IIntegralityEngine engine, ReadOnlyMemory<byte> request);

    /// <summary>
    /// Adds a single object to this owner, or replaces the object with the same unique key.
    /// </summary>
    /// <param name="engine">The settings.</param>
    /// <param name="obj">The object to add.</param>
    /// <returns><see cref="IntegralityResult.Success"/>, <see cref="IntegralityResult.InvalidData"/>, or <see cref="IntegralityResult.LimitExceeded"/>.</returns>
    IntegralityResult IntegrateObject(IIntegralityEngine engine, object? obj);
}
