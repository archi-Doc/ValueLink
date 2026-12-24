// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Arc.Collections;

#pragma warning disable SA1124 // Do not use regions

namespace ValueLink;

/// <summary>
/// A chain that keeps the objects of an owner in a queue: first in, first out. <see cref="ChainType.QueueList"/> creates it.
/// </summary>
/// <typeparam name="T">The type of the objects.</typeparam>
/// <remarks>
/// All operations are O(1), including the removal of an object from the middle of the queue. An object that gets an owner is added to the end.<br/>
/// The methods change only this chain: an object that you take from the queue stays in the other chains and keeps its owner. To remove an object completely, call <c>Remove</c> of the owner.<br/>
/// Do not change the chain while you enumerate it. The chain is not thread-safe: if the owner has a lock, hold it while you use the chain.
/// </remarks>
public class QueueListChain<T> : IReadOnlyCollection<T>, ICollection
{
    /// <summary>
    /// Returns the owner of an object. For generated code.
    /// </summary>
    /// <param name="obj">The object.</param>
    /// <returns>The owner, or <see langword="null"/> if the object has no owner.</returns>
    public delegate IGoshujin? ObjectToGoshujinDelegate(T obj);

    /// <summary>
    /// Returns a reference to the link of an object in this chain. For generated code.
    /// </summary>
    /// <param name="obj">The object.</param>
    /// <returns>A reference to the link.</returns>
    public delegate ref Link ObjectToLinkDelegate(T obj);

    /// <summary>
    /// Initializes a new instance of the <see cref="QueueListChain{T}"/> class. For generated code: create an owner, which contains its chains, instead.
    /// </summary>
    /// <param name="goshujin">The owner of the chain.</param>
    /// <param name="objectToGoshujin">Returns the owner of an object.</param>
    /// <param name="objectToLink">Returns a reference to the link of an object in this chain.</param>
    public QueueListChain(IGoshujin goshujin, ObjectToGoshujinDelegate objectToGoshujin, ObjectToLinkDelegate objectToLink)
    {
        this.goshujin = goshujin;
        this.objectToGoshujin = objectToGoshujin;
        this.objectToLink = objectToLink;
    }

    /// <summary>
    /// Gets the number of objects in this chain.
    /// </summary>
    public int Count => this.chain.Count;

    /// <summary>
    /// Returns the object at the beginning of the queue, without removing it.
    /// </summary>
    /// <returns>The object at the beginning.</returns>
    /// <exception cref="InvalidOperationException">The queue is empty.</exception>
    public T Peek()
    {
        if (this.chain.First is not { } node)
        {
            throw new InvalidOperationException("Queue empty.");
        }

        return node.Value;
    }

    /// <summary>
    /// Gets the object at the beginning of the queue, without removing it.
    /// </summary>
    /// <param name="result">The object at the beginning, or <see langword="null"/> if the queue is empty.</param>
    /// <returns><see langword="true"/> if the queue contains an object; <see langword="false"/> if it is empty.</returns>
    public bool TryPeek([MaybeNullWhen(false)] out T result)
    {
        if (this.chain.First is not { } node)
        {
            result = default;
            return false;
        }

        result = node.Value;
        return true;
    }

    /// <summary>
    /// Removes the object at the beginning of the queue and returns it. The object stays in the other chains and keeps its owner.
    /// </summary>
    /// <returns>The object that was at the beginning.</returns>
    /// <exception cref="InvalidOperationException">The queue is empty.</exception>
    public T Dequeue()
    {
        if (this.chain.First is not { } node)
        {
            throw new InvalidOperationException("Queue empty.");
        }

        var t = node.Value;
        ref Link link = ref this.objectToLink(t);
        if (link.Node != null)
        {
            this.chain.Remove(link.Node);
            link.Node = null;
        }

        return t;
    }

    /// <summary>
    /// Removes the object at the beginning of the queue and returns it, unless the queue is empty. The object stays in the other chains and keeps its owner.
    /// </summary>
    /// <param name="result">The object that was at the beginning, or <see langword="null"/> if the queue is empty.</param>
    /// <returns><see langword="true"/> if an object was removed; <see langword="false"/> if the queue is empty.</returns>
    public bool TryDequeue([MaybeNullWhen(false)] out T result)
    {
        if (this.chain.First is not { } node)
        {
            result = default;
            return false;
        }

        result = node.Value;
        ref Link link = ref this.objectToLink(result);
        if (link.Node != null)
        {
            this.chain.Remove(link.Node);
            link.Node = null;
        }

        return true;
    }

    /// <summary>
    /// Adds an object to the end of the queue. If the object is already in the queue, moves it to the end.
    /// </summary>
    /// <param name="obj">The object to add.</param>
    /// <exception cref="UnmatchedGoshujinException">The object does not belong to the owner of this chain.</exception>
    public void Enqueue(T obj)
    {
        if (this.objectToGoshujin(obj) != this.goshujin)
        {// Check Goshujin
            throw new UnmatchedGoshujinException();
        }

        ref Link link = ref this.objectToLink(obj);
        if (link.Node != null)
        {
            this.chain.MoveToLast(link.Node);
        }
        else
        {
            link.Node = this.chain.AddLast(obj);
        }
    }

    /// <summary>
    /// Adds an object to the end of the queue with the specified link. If the link is already in the queue, moves it to the end.
    /// </summary>
    /// <remarks>
    /// For generated code, and for chains that are shared with <see cref="LinkAttribute.UnsafeTargetChain"/>.
    /// </remarks>
    /// <param name="obj">The object to add.</param>
    /// <param name="link">The link of the object to use.</param>
    /// <exception cref="UnmatchedGoshujinException">The object does not belong to the owner of this chain.</exception>
    public void Enqueue(T obj, ref Link link)
    {
        if (this.objectToGoshujin(obj) != this.goshujin)
        {// Check Goshujin
            throw new UnmatchedGoshujinException();
        }

        if (link.Node != null)
        {
            this.chain.MoveToLast(link.Node);
        }
        else
        {
            link.Node = this.chain.AddLast(obj);
        }
    }

    /// <summary>
    /// Adds an object to the end of the queue, unless it is already in the queue.
    /// </summary>
    /// <param name="obj">The object to add.</param>
    /// <returns><see langword="true"/> if the object was added; <see langword="false"/> if it was already in the queue and did not move.</returns>
    /// <exception cref="UnmatchedGoshujinException">The object does not belong to the owner of this chain.</exception>
    public bool TryEnqueue(T obj)
    {
        if (this.objectToGoshujin(obj) != this.goshujin)
        {// Check Goshujin
            throw new UnmatchedGoshujinException();
        }

        ref Link link = ref this.objectToLink(obj);
        if (link.Node is not null)
        {
            return false;
        }

        link.Node = this.chain.AddLast(obj);
        return true;
    }

    /// <summary>
    /// Removes an object from the queue. It stays in the other chains and keeps its owner.
    /// </summary>
    /// <remarks>
    /// O(1) operation.
    /// </remarks>
    /// <param name="obj">The object to remove.</param>
    /// <returns><see langword="true"/> if the object was removed; <see langword="false"/> if it was not in the chain.</returns>
    /// <exception cref="UnmatchedGoshujinException">The object does not belong to the owner of this chain.</exception>
    public bool Remove(T obj)
    {
        if (this.objectToGoshujin(obj) != this.goshujin)
        {// Check Goshujin
            throw new UnmatchedGoshujinException();
        }

        ref Link link = ref this.objectToLink(obj);
        if (link.Node != null)
        {
            this.chain.Remove(link.Node);
            link.Node = null;
            return true;
        }
        else
        {
            return false;
        }
    }

    /// <summary>
    /// Removes the specified link of an object from the queue.
    /// </summary>
    /// <remarks>
    /// For generated code, and for chains that are shared with <see cref="LinkAttribute.UnsafeTargetChain"/>.
    /// </remarks>
    /// <param name="obj">The object to remove.</param>
    /// <param name="link">The link of the object to use.</param>
    /// <returns><see langword="true"/> if the link was removed; <see langword="false"/> if it was not in the chain.</returns>
    /// <exception cref="UnmatchedGoshujinException">The object does not belong to the owner of this chain.</exception>
    public bool Remove(T obj, ref Link link)
    {
        if (this.objectToGoshujin(obj) != this.goshujin)
        {// Check Goshujin
            throw new UnmatchedGoshujinException();
        }

        if (link.Node != null)
        {
            this.chain.Remove(link.Node);
            link.Node = null;
            return true;
        }
        else
        {
            return false;
        }
    }

    /// <summary>
    /// Replaces an object with another instance at the same place in the chain. For generated code.
    /// </summary>
    /// <remarks>
    /// The new instance must already have the same owner and a copy of the link. The method does nothing if the previous instance is not in the chain.
    /// </remarks>
    /// <param name="previousInstance">The object to replace.</param>
    /// <param name="newInstance">The instance that takes its place.</param>
    /// <exception cref="UnmatchedGoshujinException">The previous instance does not belong to the owner of this chain.</exception>
    public void UnsafeReplaceInstance(T previousInstance, T newInstance)
    {
        if (this.objectToGoshujin(previousInstance) != this.goshujin)
        {// Check Goshujin
            throw new UnmatchedGoshujinException();
        }

        ref Link link = ref this.objectToLink(previousInstance);
        if (link.Node != null)
        {
            link.Node.UnsafeChangeValue(newInstance);
        }
    }

    private IGoshujin goshujin;
    private ObjectToGoshujinDelegate objectToGoshujin;
    private ObjectToLinkDelegate objectToLink;
    private UnorderedLinkedList<T> chain = new();

    /// <summary>
    /// The position of an object in a <see cref="QueueListChain{T}"/>. Each object has one link for each chain, such as <c>obj.WaitingLink</c>.
    /// </summary>
    /// <remarks>
    /// Use it to read the neighbors of the object. Only the methods of the chain change it; do not copy or assign it.
    /// </remarks>
    public struct Link : ILink<T>
    {
        /// <summary>
        /// Gets a value indicating whether the object is in the chain.
        /// </summary>
        public bool IsLinked => this.Node != null;

        /// <summary>
        /// Gets the object that leaves the queue just before this one, or <see langword="null"/> if this is the first object or the object is not in the queue.
        /// </summary>
        public T? Previous => this.Node?.Previous is { } node ? node.Value : default;

        /// <summary>
        /// Gets the object that leaves the queue just after this one, or <see langword="null"/> if this is the last object or the object is not in the queue.
        /// </summary>
        public T? Next => this.Node?.Next is { } node ? node.Value : default;

        internal UnorderedLinkedList<T>.Node? Node { get; set; }
    }

    #region ICollection

    /// <summary>
    /// Gets a value indicating whether the chain is read-only. Always <see langword="false"/>.
    /// </summary>
    public bool IsReadOnly => false;

    /// <summary>
    /// Removes all objects from this chain. They stay in the other chains and keep their owner.
    /// </summary>
    public void Clear()
    {
        for (var node = this.chain.First; node is not null; node = node.Next)
        {
            this.objectToLink(node.Value).Node = null;
        }

        this.chain.Clear();
    }

    void ICollection.CopyTo(Array array, int index) => ((ICollection)this.chain).CopyTo(array, index);

    bool ICollection.IsSynchronized => false;

    object ICollection.SyncRoot => this;

    #endregion

    /// <summary>
    /// Returns an enumerator for the objects in this chain, from the beginning to the end of the queue.
    /// </summary>
    /// <returns>The enumerator. It does not allocate.</returns>
    public UnorderedLinkedList<T>.Enumerator GetEnumerator() => this.chain.GetEnumerator();

    /// <summary>
    /// Returns an enumerator for the objects in this chain, from the beginning to the end of the queue.
    /// </summary>
    /// <returns>The enumerator.</returns>
    IEnumerator<T> IEnumerable<T>.GetEnumerator() => this.chain.GetEnumerator();

    /// <summary>
    /// Returns an enumerator for the objects in this chain, from the beginning to the end of the queue.
    /// </summary>
    /// <returns>The enumerator.</returns>
    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => this.chain.GetEnumerator();
}
