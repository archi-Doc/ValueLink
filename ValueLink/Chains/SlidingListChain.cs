// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System;
using System.Collections;
using System.Collections.Generic;
using Arc.Collections;

#pragma warning disable SA1124 // Do not use regions

namespace ValueLink;

/// <summary>
/// A chain that keeps objects of an owner in a window with a limited capacity, and finds them by position. <see cref="ChainType.SlidingList"/> creates it.
/// </summary>
/// <typeparam name="T">The type of the objects.</typeparam>
/// <remarks>
/// Call <see cref="Resize(int)"/> before you add objects, because the capacity is 0 at first. Objects are never added automatically; call <see cref="Add(T)"/> or <see cref="TrySet(int, T)"/>.<br/>
/// Each object keeps its position until it leaves the chain. New objects get increasing positions, which start at 0 and return to 0 after <see cref="int.MaxValue"/>.<br/>
/// Removing the first object slides the window to the next object, which makes space at the end. Removing another object leaves a hole, which still needs space.<br/>
/// The methods change only this chain: a removed object stays in the other chains and keeps its owner. To remove an object completely, call <c>Remove</c> of the owner.<br/>
/// Do not change the chain while you enumerate it. The chain is not thread-safe: if the owner has a lock, hold it while you use the chain. Serialization of the owner does not include this chain.
/// </remarks>
public class SlidingListChain<T> : IReadOnlyCollection<T>, ICollection
    where T : class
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
    /// Initializes a new instance of the <see cref="SlidingListChain{T}"/> class. For generated code: create an owner, which contains its chains, instead.
    /// </summary>
    /// <param name="goshujin">The owner of the chain.</param>
    /// <param name="objectToGoshujin">Returns the owner of an object.</param>
    /// <param name="objectToLink">Returns a reference to the link of an object in this chain.</param>
    public SlidingListChain(IGoshujin goshujin, ObjectToGoshujinDelegate objectToGoshujin, ObjectToLinkDelegate objectToLink)
    {
        this.goshujin = goshujin;
        this.objectToGoshujin = objectToGoshujin;
        this.objectToLink = objectToLink;
    }

    /// <summary>
    /// Adds an object at <see cref="EndPosition"/>.
    /// </summary>
    /// <remarks>
    /// O(1) operation.
    /// </remarks>
    /// <param name="obj">The object to add.</param>
    /// <returns><see langword="true"/> if the object was added; <see langword="false"/> if the window is full or already contains the object.</returns>
    /// <exception cref="UnmatchedGoshujinException">The object does not belong to the owner of this chain.</exception>
    public bool Add(T obj)
    {
        if (this.objectToGoshujin(obj) != this.goshujin)
        {// Check Goshujin
            throw new UnmatchedGoshujinException();
        }

        ref Link link = ref this.objectToLink(obj);
        if (link.IsLinked)
        {
            return false;
        }
        else
        {
            link.Position = this.chain.Add(obj);
            return link.IsLinked;
        }
    }

    /// <summary>
    /// Adds an object at <see cref="EndPosition"/> with the specified link.
    /// </summary>
    /// <remarks>
    /// For generated code, and for chains that are shared with <see cref="LinkAttribute.UnsafeTargetChain"/>.
    /// </remarks>
    /// <param name="obj">The object to add.</param>
    /// <param name="link">The link of the object to use.</param>
    /// <returns><see langword="true"/> if the object was added; <see langword="false"/> if the window is full or the link is already in it.</returns>
    /// <exception cref="UnmatchedGoshujinException">The object does not belong to the owner of this chain.</exception>
    public bool Add(T obj, ref Link link)
    {
        if (this.objectToGoshujin(obj) != this.goshujin)
        {// Check Goshujin
            throw new UnmatchedGoshujinException();
        }

        if (link.IsLinked)
        {
            return false;
        }
        else
        {
            link.Position = this.chain.Add(obj);
            return link.IsLinked;
        }
    }

    /// <summary>
    /// Puts an object at the specified position. An object that was at the position leaves this chain.
    /// </summary>
    /// <remarks>
    /// The position can be after <see cref="EndPosition"/>; the positions in between become holes.<br/>
    /// O(1) operation.
    /// </remarks>
    /// <param name="position">The position, from <see cref="StartPosition"/> to <see cref="StartPosition"/> + <see cref="Capacity"/> - 1.</param>
    /// <param name="obj">The object to add.</param>
    /// <returns><see langword="true"/> if the object was added; <see langword="false"/> if the position is outside the window or the object is already in the chain.</returns>
    /// <exception cref="UnmatchedGoshujinException">The object does not belong to the owner of this chain.</exception>
    public bool TrySet(int position, T obj)
    {
        if (this.objectToGoshujin(obj) != this.goshujin)
        {// Check Goshujin
            throw new UnmatchedGoshujinException();
        }

        ref Link link = ref this.objectToLink(obj);
        if (link.IsLinked)
        {
            return false;
        }

        if (this.chain.GetOrDefault(position) is { } prev)
        {
            ref Link prevLink = ref this.objectToLink(prev);
            prevLink.Position = -1;
        }

        if (this.chain.TrySet(position, obj))
        {
            link.Position = position;
            return true;
        }
        else
        {
            return false;
        }
    }

    /// <summary>
    /// Removes an object from this chain. The object stays in the other chains and keeps its owner.
    /// </summary>
    /// <remarks>
    /// If it was the first object, the window slides to the next object; otherwise, a hole remains.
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
        if (link.IsLinked)
        {
            var result = this.chain.TryRemoveAt(link.Position);
            link.Position = -1;
            return result;
        }
        else
        {
            return false;
        }
    }

    /// <summary>
    /// Removes the specified link of an object from this chain.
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

        if (link.IsLinked)
        {
            var result = this.chain.TryRemoveAt(link.Position);
            link.Position = -1;
            return result;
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
        if (link.IsLinked)
        {
            this.chain.TrySet(link.Position, newInstance);
        }
    }

    /// <summary>
    /// Gets the number of positions in the window. It is 0 until you call <see cref="Resize(int)"/>.
    /// </summary>
    public int Capacity => this.chain.Capacity;

    /// <summary>
    /// Gets the number of positions in use, from <see cref="StartPosition"/> to <see cref="EndPosition"/>, including holes.
    /// </summary>
    public int UsedSlotCount => this.chain.UsedSlotCount;

    /// <summary>
    /// Gets the number of objects in this chain, without holes.
    /// </summary>
    public int Count => ((IReadOnlyCollection<T>)this.chain).Count;

    /// <summary>
    /// Changes the capacity of the window. The objects keep their positions.
    /// </summary>
    /// <remarks>
    /// O(n) operation.
    /// </remarks>
    /// <param name="capacity">The new number of positions in the window. It must not be smaller than <see cref="UsedSlotCount"/>.</param>
    /// <returns><see langword="true"/> if the window has the new capacity; <see langword="false"/> if the capacity is too small, and nothing changed.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The capacity is negative.</exception>
    public bool Resize(int capacity) => this.chain.Resize(capacity);

    /// <summary>
    /// Returns the object at the specified position.
    /// </summary>
    /// <remarks>
    /// O(1) operation.
    /// </remarks>
    /// <param name="position">The position.</param>
    /// <returns>The object, or <see langword="null"/> if the position is a hole or outside the window.</returns>
    public T? GetOrDefault(int position) => this.chain.GetOrDefault(position);

    /// <summary>
    /// Gets a value indicating whether the window has space for another object at its end.
    /// </summary>
    public bool CanAdd => this.chain.CanAdd;

    /// <summary>
    /// Gets the first object, or <see langword="null"/> if the chain is empty.
    /// </summary>
    public T? First
    {
        get
        {// SlidingList<T>.GetFirstOrDefault() is not read-only: it drops the leading holes and invalidates their positions.
            var enumerator = this.chain.GetEnumerator();
            return enumerator.MoveNext() ? enumerator.Current : default;
        }
    }

    /// <summary>
    /// Gets the first position of the window.
    /// </summary>
    public int StartPosition => this.chain.StartPosition;

    /// <summary>
    /// Gets the position after the last position in use. <see cref="Add(T)"/> puts the next object there.
    /// </summary>
    public int EndPosition => this.chain.EndPosition;

    /// <summary>
    /// Finds the first object that is equal to the specified object, by <see cref="EqualityComparer{T}.Default"/>.
    /// </summary>
    /// <remarks>
    /// O(n) operation. To check whether the object itself is in the chain, use <see cref="Link.IsLinked"/> of its link.
    /// </remarks>
    /// <param name="obj">The object to compare with.</param>
    /// <returns>The equal object, or <see langword="null"/> if there is none.</returns>
    public T? Find(T obj)
    {
        var comparer = EqualityComparer<T>.Default;
        foreach (var x in this.chain)
        {
            if (comparer.Equals(x, obj))
            {
                return x;
            }
        }

        return default;
    }

    private IGoshujin goshujin;
    private ObjectToGoshujinDelegate objectToGoshujin;
    private ObjectToLinkDelegate objectToLink;
    private SlidingList<T> chain = new(0);

    /// <summary>
    /// The position of an object in a <see cref="SlidingListChain{T}"/>. Each object has one link for each chain, such as <c>obj.WindowLink</c>.
    /// </summary>
    /// <remarks>
    /// Only the methods of the chain change it; do not copy or assign it.
    /// </remarks>
    public struct Link : ILink<T>
    {
        /// <summary>
        /// Gets a value indicating whether the object is in the chain.
        /// </summary>
        public bool IsLinked => this.rawPosition != 0;

        /// <summary>
        /// Gets the position of the object in the window, or -1 if the object is not in the chain.
        /// </summary>
        public int Position
        {
            get => this.rawPosition - 1;
            internal set => this.rawPosition = value + 1;
        }

        private int rawPosition;
    }

    #region ICollection

    /// <summary>
    /// Gets a value indicating whether the chain is read-only. Always <see langword="false"/>.
    /// </summary>
    public bool IsReadOnly => false;

    /// <summary>
    /// Removes all objects from this chain. They stay in the other chains and keep their owner.
    /// </summary>
    /// <remarks>
    /// The capacity does not change, and the positions continue at <see cref="EndPosition"/>.
    /// </remarks>
    public void Clear()
    {
        foreach (var x in this.chain)
        {
            this.objectToLink(x) = default;
        }

        this.chain.Clear();
    }

    void ICollection.CopyTo(Array array, int index)
        => Internal.ChainHelper.CopyTo<T, SlidingList<T>.Enumerator>(this.Count, this.GetEnumerator(), array, index);

    bool ICollection.IsSynchronized => false;

    object ICollection.SyncRoot => this;

    #endregion

    /// <summary>
    /// Returns an enumerator for the objects in this chain, in the order of the positions, without holes.
    /// </summary>
    /// <returns>The enumerator. It does not allocate.</returns>
    public SlidingList<T>.Enumerator GetEnumerator() => this.chain.GetEnumerator();

    /// <summary>
    /// Returns an enumerator for the objects in this chain, in the order of the positions, without holes.
    /// </summary>
    /// <returns>The enumerator.</returns>
    IEnumerator<T> IEnumerable<T>.GetEnumerator() => this.chain.GetEnumerator();

    /// <summary>
    /// Returns an enumerator for the objects in this chain, in the order of the positions, without holes.
    /// </summary>
    /// <returns>The enumerator.</returns>
    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => this.chain.GetEnumerator();
}
