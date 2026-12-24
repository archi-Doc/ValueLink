// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System;
using System.Threading;
using System.Threading.Tasks;
using Arc.Collections;
using Arc.Threading;
using Tinyhand;
using Tinyhand.IO;

#pragma warning disable CS1998
#pragma warning disable SA1124

namespace ValueLink.Integrality;

/// <summary>
/// Makes a local owner equal to a source owner, usually on another computer. It compares hashes, and transfers only the objects that differ.
/// </summary>
/// <typeparam name="TGoshujin">The type of the generated owner.</typeparam>
/// <typeparam name="TObject">The type of the objects.</typeparam>
/// <remarks>
/// The model needs <see cref="ValueLinkObjectAttribute.Integrality"/> = <see langword="true"/>, <c>[TinyhandObject]</c>, a unique link with an unmanaged struct key, and the isolation level <see cref="IsolationLevel.None"/> or <see cref="IsolationLevel.Serializable"/>.<br/>
/// On the local side, call <see cref="Integrate(TGoshujin, IntegralityBrokerDelegate, CancellationToken)"/>. On the source side, answer each request with <see cref="Differentiate(TGoshujin, ReadOnlyMemory{byte})"/>. An instance can be shared by both sides, and by several owners.<br/>
/// Use <see cref="ChainType.Ordered"/> for the unique link. The hash of an owner depends on the order of its unique chain, so the same objects in an <see cref="ChainType.Unordered"/> chain can give <see cref="IntegralityResult.Incomplete"/>.<br/>
/// Hashes are cached. Value properties reset them, but after another change of an object, call <see cref="IIntegralityObject.ClearIntegralityHash"/>.<br/>
/// Do not run two integrations of the same local owner at the same time.
/// </remarks>
/// <example>
/// <code>
/// var engine = new Integrality&lt;Item.GoshujinClass, Item&gt;
/// {
///     MaxItems = 1_000,
///     RemoveIfItemNotFound = true,
/// };
///
/// // SendAsync transfers the request to the source, which returns engine.Differentiate(source, request).
/// var result = await engine.Integrate(local, (request, cancellationToken) => SendAsync(request, cancellationToken));
/// if (result.IsSuccess)
/// {// Both owners contain the same objects.
/// }
/// </code>
/// </example>
public class Integrality<TGoshujin, TObject> : IIntegralityEngine
    where TGoshujin : class, IGoshujin, IIntegralityGoshujin
    where TObject : class, ITinyhandSerializable<TObject>, IIntegralityObject
{
    /// <summary>
    /// Initializes a new instance of the <see cref="Integrality{TGoshujin, TObject}"/> class.
    /// </summary>
    public Integrality()
    {
    }

    #region FieldAndProperty

    /// <summary>
    /// Gets the maximum number of objects that the source reports, and that the local owner accepts.
    /// </summary>
    /// <remarks>
    /// Set it to at least the number of objects in the source. Otherwise, <see cref="RemoveIfItemNotFound"/> also removes local objects that the source contains but did not report.<br/>
    /// Local objects above the limit are not removed; override <see cref="Trim(TGoshujin, int)"/> to remove them.
    /// </remarks>
    public required int MaxItems { get; init; }

    /// <summary>
    /// Gets a value indicating whether local objects are removed if the source did not report their keys.
    /// </summary>
    public required bool RemoveIfItemNotFound { get; init; }

    /// <summary>
    /// Gets the maximum size of a response with objects, in bytes. The default is <see cref="IntegralityConstants.DefaultMaxResponseLength"/>.
    /// </summary>
    /// <remarks>
    /// If the objects do not fit in one response, the next iteration requests the rest. An object that is larger than the limit cannot be transferred. The first response, which contains only keys and hashes, is limited by <see cref="MaxItems"/> instead.
    /// </remarks>
    public int MaxResponseLength { get; init; } = IntegralityConstants.DefaultMaxResponseLength;

    /// <summary>
    /// Gets the maximum number of object requests in one run, without the first request, which compares hashes. The default is <see cref="IntegralityConstants.DefaultMaxIterationCount"/>.
    /// </summary>
    public int MaxIterationCount { get; init; } = IntegralityConstants.DefaultMaxIterationCount;

    #endregion

    /// <inheritdoc/>
    bool IIntegralityEngine.Validate(object goshujin, object newItem, object? oldItem)
        => this.Validate((TGoshujin)goshujin, (TObject)newItem, oldItem as TObject);

    /// <summary>
    /// Adds a single object that you received in another way to a local owner, or replaces the object with the same unique key.
    /// </summary>
    /// <remarks>
    /// Takes the lock of an owner with <see cref="IsolationLevel.Serializable"/>.
    /// </remarks>
    /// <param name="goshujin">The local owner.</param>
    /// <param name="obj">The object to add.</param>
    /// <returns><see cref="IntegralityResult.Success"/>; <see cref="IntegralityResult.InvalidData"/> if <see cref="Validate(TGoshujin, TObject, TObject)"/> rejected the object;
    /// or <see cref="IntegralityResult.LimitExceeded"/> if the key is new and the owner already contains <see cref="MaxItems"/> objects.</returns>
    public IntegralityResult IntegrateObject(TGoshujin goshujin, TObject obj)
        => goshujin.IntegrateObject(this, obj);

    /// <summary>
    /// Makes a local owner equal to a source owner.
    /// </summary>
    /// <remarks>
    /// A changed object is replaced by a new instance, and the old instance loses its owner. An unsuccessful run can still have changed some objects; you can run it again.<br/>
    /// Takes the lock of an owner with <see cref="IsolationLevel.Serializable"/> for each step, but not while it waits for a response.
    /// </remarks>
    /// <param name="goshujin">The local owner.</param>
    /// <param name="broker">Sends a request to the source, and returns its response. Exceptions from this method are passed to the caller.</param>
    /// <param name="cancellationToken">A token that is passed to <paramref name="broker"/>.</param>
    /// <returns>The result and the number of changes. <see cref="IntegralityResult.Success"/> means that both owners have the same hash,
    /// <see cref="IntegralityResult.Incomplete"/> that differences remain, and <see cref="IntegralityResult.InvalidData"/> that a response was not valid.</returns>
    public async Task<IntegralityResultAndCount> Integrate(TGoshujin goshujin, IntegralityBrokerDelegate broker, CancellationToken cancellationToken = default)
    {
        // Probe
        var rentMemory = this.CreateProbePacket(goshujin);
        BytePool.RentedMemory resultMemory;
        try
        {
            resultMemory = await broker(rentMemory.Memory, cancellationToken).ConfigureAwait(false);
            IntegralityResultHelper.ParseResult(resultMemory, out var result);
            if (result != IntegralityResult.Success)
            {
                resultMemory.Return();
                return new(result);
            }
        }
        finally
        {
            rentMemory.Return();
        }

        // ProbeResponse: resultMemory
        (IntegralityResult Result, BytePool.RentedMemory RentedMemory) resultMemory2;
        ulong targetHash;
        try
        {
            resultMemory2 = this.ProcessProbeResponsePacket(goshujin, resultMemory.Memory, out targetHash);
            if (resultMemory2.Result != IntegralityResult.Incomplete)
            {
                resultMemory2.RentedMemory.Return();
                return new(resultMemory2.Result);
            }
        }
        finally
        {
            resultMemory.Return();
        }

        // Integrate: resultMemory2
        var iterationCount = 0;
        var integratedCount = 0;
        var trimmedCount = 0;
        while (resultMemory2.Result == IntegralityResult.Incomplete)
        {
            if (iterationCount >= this.MaxIterationCount)
            {
                break;
            }

            iterationCount++;

            // Get: resultMemory2
            try
            {
                resultMemory = await broker(resultMemory2.RentedMemory.Memory, cancellationToken).ConfigureAwait(false);
                IntegralityResultHelper.ParseResult(resultMemory, out var result);
                if (result != IntegralityResult.Success)
                {
                    resultMemory.Return();
                    return new(result, iterationCount, integratedCount, trimmedCount);
                }
            }
            finally
            {
                resultMemory2.RentedMemory.Return();
            }

            // GetResponse: resultMemory
            try
            {
                resultMemory2 = this.ProcessGetResponsePacket(goshujin, resultMemory.Memory, ref integratedCount);
            }
            finally
            {
                resultMemory.Return();
            }
        }

        resultMemory2.RentedMemory.Return();

        if (resultMemory2.Result != IntegralityResult.Success && resultMemory2.Result != IntegralityResult.Incomplete)
        {
            return new(resultMemory2.Result, iterationCount, integratedCount, trimmedCount);
        }

        // Trim
        if (goshujin is ISerializableSemaphore serializable)
        {// Generated Serializable owners expose a non-reentrant SemaphoreLock, not ILockProvider.
            await serializable.LockObject.EnterAsync().ConfigureAwait(false);
            try
            {
                trimmedCount = this.Trim(goshujin, integratedCount);
            }
            finally
            {
                serializable.LockObject.Exit();
            }
        }
        else if (goshujin is ILockProvider g)
        {
            using (g.LockObject.EnterScope())
            {
                trimmedCount = this.Trim(goshujin, integratedCount);
            }
        }
        else
        {
            trimmedCount = this.Trim(goshujin, integratedCount);
        }

        return new(
            goshujin.GetIntegralityHash() == targetHash ? IntegralityResult.Success : IntegralityResult.Incomplete,
            iterationCount,
            integratedCount,
            trimmedCount);
    }

    /// <summary>
    /// Creates the response of the source owner to a request of <see cref="Integrate(TGoshujin, IntegralityBrokerDelegate, CancellationToken)"/>.
    /// </summary>
    /// <remarks>
    /// Call <c>Return()</c> on the result after you have sent it. If you pass the result directly to <c>Integrate</c> in the same process, <c>Integrate</c> returns it.<br/>
    /// Takes the lock of an owner with <see cref="IsolationLevel.Serializable"/>. A request that is not valid does not cause an exception, but a response that ends the run with <see cref="IntegralityResult.InvalidData"/>.
    /// </remarks>
    /// <param name="target">The source owner.</param>
    /// <param name="request">The request that the source received.</param>
    /// <returns>The response to send back.</returns>
    public BytePool.RentedMemory Differentiate(TGoshujin target, ReadOnlyMemory<byte> request)
        => target.Differentiate(this, request);

    /// <summary>
    /// Decides whether a received object is added to the local owner. Override it, for example, to reject older versions. The default accepts every object.
    /// </summary>
    /// <remarks>
    /// With <see cref="IsolationLevel.Serializable"/>, the lock of the owner is held during this method. The lock is not reentrant: do not take it, and do not call methods that take it, such as <c>GetArray</c>.<br/>
    /// An exception from this method ends <c>Integrate</c> with <see cref="IntegralityResult.InvalidData"/>.
    /// </remarks>
    /// <param name="goshujin">The local owner.</param>
    /// <param name="newItem">The received object.</param>
    /// <param name="oldItem">The local object with the same unique key, or <see langword="null"/> if there is none.</param>
    /// <returns><see langword="true"/> to add the received object, which replaces the local one; <see langword="false"/> to ignore it.</returns>
    public virtual bool Validate(TGoshujin goshujin, TObject newItem, TObject? oldItem)
        => true;

    /// <summary>
    /// Called at the end of a run, except when both owners were equal from the beginning. Override it to remove objects that you do not want to keep, for example the oldest ones. The default removes nothing.
    /// </summary>
    /// <remarks>
    /// With <see cref="IsolationLevel.Serializable"/>, the lock of the owner is held during this method. The lock is not reentrant: do not take it, and do not call methods that take it, such as <c>GetArray</c>.<br/>
    /// If the local owner then differs from the source, the result is <see cref="IntegralityResult.Incomplete"/>.
    /// </remarks>
    /// <param name="goshujin">The local owner.</param>
    /// <param name="integratedCount">The number of objects that this run added or replaced.</param>
    /// <returns>The number of objects that you removed.</returns>
    public virtual int Trim(TGoshujin goshujin, int integratedCount)
    {
        return 0;
    }

    private BytePool.RentedMemory CreateProbePacket(TGoshujin goshujin)
    {
        var writer = TinyhandWriter.CreateFromBytePool();
        try
        {
            writer.WriteRawUInt8((byte)IntegralityPacketType.Probe);
            writer.WriteRawUInt64(goshujin.GetIntegralityHash());
            return writer.FlushAndGetRentMemory();
        }
        finally
        {
            writer.Dispose();
        }
    }

    private (IntegralityResult Result, BytePool.RentedMemory RentedMemory) ProcessProbeResponsePacket(TGoshujin goshujin, Memory<byte> memory, out ulong targetHash)
    {
        var reader = new TinyhandReader(memory.Span);
        try
        {
            var state = (IntegralityPacketType)reader.ReadUnsafe<byte>();
            if (state != IntegralityPacketType.ProbeResponse)
            {
                targetHash = 0;
                return (IntegralityResult.InvalidData, default);
            }

            targetHash = reader.ReadUnsafe<ulong>();
        }
        catch
        {
            targetHash = 0;
            return (IntegralityResult.InvalidData, default);
        }

        if (goshujin.GetIntegralityHash() == targetHash)
        {// Identical
            return (IntegralityResult.Success, default);
        }

        var writer = TinyhandWriter.CreateFromBytePool();
        try
        {
            writer.WriteRawUInt8((byte)IntegralityPacketType.Get);
            goshujin.Compare(this, ref reader, ref writer);
            if (goshujin.GetIntegralityHash() == targetHash)
            {
                return (IntegralityResult.Success, default);
            }

            return (IntegralityResult.Incomplete, writer.FlushAndGetRentMemory());
        }
        catch
        {
            return (IntegralityResult.InvalidData, default);
        }
        finally
        {
            writer.Dispose();
        }
    }

    private (IntegralityResult Result, BytePool.RentedMemory RentedMemory) ProcessGetResponsePacket(TGoshujin obj, Memory<byte> memory, ref int integratedObjects)
    {
        var reader = new TinyhandReader(memory.Span);
        try
        {
            var state = (IntegralityPacketType)reader.ReadUnsafe<byte>();
            if (state != IntegralityPacketType.GetResponse)
            {
                return (IntegralityResult.InvalidData, default);
            }
        }
        catch
        {
            return (IntegralityResult.InvalidData, default);
        }

        var writer = TinyhandWriter.CreateFromBytePool();
        try
        {
            writer.WriteRawUInt8((byte)IntegralityPacketType.Get);
            obj.Integrate(this, ref reader, ref writer, ref integratedObjects);
            if (writer.Written <= 1)
            {
                return (IntegralityResult.Success, default);
            }
            else
            {
                return (IntegralityResult.Incomplete, writer.FlushAndGetRentMemory());
            }
        }
        catch
        {
            return (IntegralityResult.InvalidData, default);
        }
        finally
        {
            writer.Dispose();
        }
    }
}
