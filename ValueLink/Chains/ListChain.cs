// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Arc.Collections;

namespace ValueLink;

/// <summary>
/// A chain that keeps the objects of an owner in an array, for fast access by index. <see cref="ChainType.List"/> creates it.
/// </summary>
/// <typeparam name="T">The type of the objects.</typeparam>
/// <remarks>
/// Every operation on a single object is O(1), because the chain does not keep the order: the last object moves into the gap of a removed object,
/// and <see cref="Insert(int, T)"/> moves the object at the index to the end. Use <see cref="LinkedListChain{T}"/> or <see cref="ObservableChain{T}"/> to keep the order.<br/>
/// The methods change only this chain: a removed object stays in the other chains and keeps its owner. To remove an object completely, call <c>Remove</c> of the owner.<br/>
/// Do not change the chain while you enumerate it: this is not detected, and gives wrong results. The chain is not thread-safe: if the owner has a lock, hold it while you use the chain.
/// </remarks>
public class ListChain<T> : IList<T>, IReadOnlyList<T>
{
    private const int InitialCapacity = 4;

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
    /// Initializes a new instance of the <see cref="ListChain{T}"/> class. For generated code: create an owner, which contains its chains, instead.
    /// </summary>
    /// <param name="goshujin">The owner of the chain.</param>
    /// <param name="objectToGoshujin">Returns the owner of an object.</param>
    /// <param name="objectToLink">Returns a reference to the link of an object in this chain.</param>
    public ListChain(IGoshujin goshujin, ObjectToGoshujinDelegate objectToGoshujin, ObjectToLinkDelegate objectToLink)
    {
        this.goshujin = goshujin;
        this.objectToGoshujin = objectToGoshujin;
        this.objectToLink = objectToLink;
    }

    /// <summary>
    /// Gets the number of objects in this chain.
    /// </summary>
    public int Count { get; private set; }

    /// <summary>
    /// Gets the number of objects that the chain can contain without allocating a larger array.
    /// </summary>
    public int Capacity => this.array.Length;

    private IGoshujin goshujin;
    private ObjectToGoshujinDelegate objectToGoshujin;
    private ObjectToLinkDelegate objectToLink;
    private T[] array = []; // Allocated when the first object is added.

    /// <summary>
    /// The position of an object in a <see cref="ListChain{T}"/>. Each object has one link for each chain, such as <c>obj.AllLink</c>.
    /// </summary>
    /// <remarks>
    /// Only the methods of the chain change it; do not copy or assign it.
    /// </remarks>
    public struct Link : ILink<T>
    {
        /// <summary>
        /// The internal raw index value. A value of 0 indicates the object is not linked, values > 0 represent (actual index + 1).
        /// </summary>
        internal int RawIndex;

        /// <summary>
        /// Gets a value indicating whether the object is in the chain.
        /// </summary>
        public bool IsLinked => this.RawIndex > 0;

        /// <summary>
        /// Gets the index of the object in the chain, or -1 if the object is not in the chain.
        /// </summary>
        public int Index
        {
            get => this.RawIndex - 1;
            internal set => this.RawIndex = value + 1;
        }
    }

    #region ICollection

    /// <summary>
    /// Gets a value indicating whether the chain is read-only. Always <see langword="false"/>.
    /// </summary>
    public bool IsReadOnly => false;

    /// <summary>
    /// Adds an object to the end. If the object is already in the chain, moves it to the end.
    /// </summary>
    /// <remarks>
    /// When the object moves, the last object takes its old place.<br/>
    /// Amortized O(1) operation.
    /// </remarks>
    /// <param name="obj">The object to add.</param>
    /// <exception cref="UnmatchedGoshujinException">The object does not belong to the owner of this chain.</exception>
    public void Add(T obj)
    {
        if (this.objectToGoshujin(obj) != this.goshujin)
        {// Check Goshujin
            throw new UnmatchedGoshujinException();
        }

        ref Link link = ref this.objectToLink(obj);
        if (link.IsLinked)
        {
            this.RemoveInternal(link.Index);
        }

        if (this.Count >= this.Capacity)
        {
            this.DoubleCapacity();
        }

        this.array[this.Count++] = obj;
        link.RawIndex = this.Count;
    }

    /// <summary>
    /// Adds an object to the end with the specified link. If the link is already in the chain, moves it to the end.
    /// </summary>
    /// <remarks>
    /// For generated code, and for chains that are shared with <see cref="LinkAttribute.UnsafeTargetChain"/>.
    /// </remarks>
    /// <param name="obj">The object to add.</param>
    /// <param name="link">The link of the object to use.</param>
    /// <exception cref="UnmatchedGoshujinException">The object does not belong to the owner of this chain.</exception>
    public void Add(T obj, ref Link link)
    {
        if (this.objectToGoshujin(obj) != this.goshujin)
        {// Check Goshujin
            throw new UnmatchedGoshujinException();
        }

        if (link.IsLinked)
        {
            this.RemoveInternal(link.Index);
        }

        if (this.Count >= this.Capacity)
        {
            this.DoubleCapacity();
        }

        this.array[this.Count++] = obj;
        link.RawIndex = this.Count;
    }

    /// <summary>
    /// Removes all objects from this chain. They stay in the other chains and keep their owner.
    /// </summary>
    public void Clear()
    {
        foreach (var x in this)
        {
            ref Link link = ref this.objectToLink(x);
            link.RawIndex = 0;
        }

        Array.Clear(this.array, 0, this.Count);
        this.Count = 0;
    }

    /// <summary>
    /// Determines whether an object is in this chain.
    /// </summary>
    /// <remarks>
    /// O(1) operation.
    /// </remarks>
    /// <param name="obj">The object to find.</param>
    /// <returns><see langword="true"/> if the object is in the chain; <see langword="false"/> if it is not, or belongs to another owner.</returns>
    public bool Contains(T obj) => this.IndexOf(obj) >= 0;

    /// <summary>
    /// Copies all objects to an array, in the order of the index.
    /// </summary>
    /// <param name="array">The destination array.</param>
    /// <param name="arrayIndex">The index in the array at which copying begins.</param>
    /// <exception cref="ArgumentException">The array does not have enough space.</exception>
    public void CopyTo(T[] array, int arrayIndex) => Array.Copy(this.array, 0, array, arrayIndex, this.Count);

    /// <summary>
    /// Copies all objects to the beginning of an array, in the order of the index.
    /// </summary>
    /// <param name="array">The destination array.</param>
    /// <exception cref="ArgumentException">The array does not have enough space.</exception>
    public void CopyTo(T[] array) => this.CopyTo(array, 0);

    /// <summary>
    /// Removes an object from this chain, and moves the last object into its place. The removed object stays in the other chains and keeps its owner.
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
        if (link.IsLinked)
        {
            this.RemoveInternal(link.Index);
            link.RawIndex = 0;
            return true;
        }

        return false;
    }

    /// <summary>
    /// Removes the specified link of an object from this chain, and moves the last object into its place.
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
            this.RemoveInternal(link.Index);
            link.RawIndex = 0;
            return true;
        }

        return false;
    }

    /// <summary>
    /// Replaces an object with another instance at the same place in the chain. For generated code.
    /// </summary>
    /// <remarks>
    /// The new instance must already have the same owner. The method moves the link of this chain to the new instance. The method does nothing if the previous instance is not in the chain.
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
            this.array[link.Index] = newInstance;
            ref Link link2 = ref this.objectToLink(newInstance);
            link2.RawIndex = link.RawIndex;
            link.RawIndex = 0;
        }
    }

    #endregion

    #region IList

    /// <summary>
    /// Gets or sets the object at the specified index. The replaced object leaves this chain, but stays in the other chains and keeps its owner.
    /// </summary>
    /// <remarks>
    /// If the new object is already in the chain, it moves to the index, and the chain becomes shorter by one.<br/>
    /// O(1) operation.
    /// </remarks>
    /// <param name="index">The index, from 0 to <see cref="Count"/> - 1.</param>
    /// <returns>The object at the index.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The index is outside the chain.</exception>
    /// <exception cref="UnmatchedGoshujinException">The new object does not belong to the owner of this chain.</exception>
    public T this[int index]
    {
        get
        {
            if ((uint)index >= (uint)this.Count)
            {
                throw new ArgumentOutOfRangeException(nameof(index));
            }

            return this.array[index];
        }

        set
        {
            if (this.objectToGoshujin(value) != this.goshujin)
            {// Check Goshujin
                throw new UnmatchedGoshujinException();
            }

            if ((uint)index >= (uint)this.Count)
            {
                throw new ArgumentOutOfRangeException(nameof(index));
            }

            var previous = this.array[index];
            ref Link newLink = ref this.objectToLink(value);
            if (newLink.IsLinked)
            {
                if (newLink.Index == index)
                {// Already at this position.
                    return;
                }

                // Vacate the slot the new object currently occupies. This may relocate
                // the replaced object, so its position is read from its link afterwards.
                this.RemoveInternal(newLink.Index);
                newLink.RawIndex = 0;
            }

            ref Link previousLink = ref this.objectToLink(previous);
            var target = previousLink.Index;
            previousLink.RawIndex = 0;

            this.array[target] = value;
            newLink.Index = target;
        }
    }

    /// <summary>
    /// Returns the index of an object.
    /// </summary>
    /// <remarks>
    /// O(1) operation.
    /// </remarks>
    /// <param name="obj">The object to find.</param>
    /// <returns>The index, or -1 if the object is not in this chain.</returns>
    public int IndexOf(T obj)
    {
        if (obj is null || this.objectToGoshujin(obj) != this.goshujin)
        {
            return -1;
        }

        ref Link link = ref this.objectToLink(obj);
        return link.Index;
    }

    /// <summary>
    /// Puts an object at the specified index, and moves the object that was there to the end. If the object is already in the chain, moves it.
    /// </summary>
    /// <remarks>
    /// Amortized O(1) operation.
    /// </remarks>
    /// <param name="index">The index, from 0 to <see cref="Count"/>. <see cref="Count"/> adds the object to the end.</param>
    /// <param name="obj">The object to insert.</param>
    /// <exception cref="ArgumentOutOfRangeException">The index is outside the chain.</exception>
    /// <exception cref="UnmatchedGoshujinException">The object does not belong to the owner of this chain.</exception>
    public void Insert(int index, T obj)
    {
        if (this.objectToGoshujin(obj) != this.goshujin)
        {// Check Goshujin
            throw new UnmatchedGoshujinException();
        }

        if ((uint)index > (uint)this.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(index));
        }

        ref Link link = ref this.objectToLink(obj);
        if (link.IsLinked)
        {
            this.RemoveInternal(link.Index);
            if (index > this.Count)
            {// Unlinking the object shrank the list; append instead.
                index = this.Count;
            }
        }

        if (this.Count >= this.Capacity)
        {
            this.DoubleCapacity();
        }

        if (index < this.Count)
        {
            var objToMove = this.array[index];
            ref Link link2 = ref this.objectToLink(objToMove);
            this.array[this.Count] = objToMove;
            link2.Index = this.Count;
        }

        this.array[index] = obj;
        link.Index = index;
        this.Count++;
    }

    /// <summary>
    /// Removes the object at the specified index from this chain, and moves the last object into its place. The removed object stays in the other chains and keeps its owner.
    /// </summary>
    /// <remarks>
    /// O(1) operation.
    /// </remarks>
    /// <param name="index">The index, from 0 to <see cref="Count"/> - 1.</param>
    /// <exception cref="ArgumentOutOfRangeException">The index is outside the chain.</exception>
    public void RemoveAt(int index)
    {
        var obj = this[index];
        ref Link link = ref this.objectToLink(obj);
        link.RawIndex = 0;

        this.RemoveInternal(index);
    }

    #endregion

    #region Enumerator

    /// <summary>
    /// Returns an enumerator for the objects in this chain, in the order of the index.
    /// </summary>
    /// <returns>The enumerator. It does not allocate.</returns>
    public Enumerator GetEnumerator() => new Enumerator(this.array, this.Count);

    /// <summary>
    /// Returns an enumerator for the objects in this chain, in the order of the index.
    /// </summary>
    /// <returns>The enumerator.</returns>
    IEnumerator<T> IEnumerable<T>.GetEnumerator() => new Enumerator(this.array, this.Count);

    /// <summary>
    /// Returns an enumerator for the objects in this chain, in the order of the index.
    /// </summary>
    /// <returns>The enumerator.</returns>
    IEnumerator IEnumerable.GetEnumerator() => new Enumerator(this.array, this.Count);

    /// <summary>
    /// Enumerates the objects of a <see cref="ListChain{T}"/> in the order of the index. It does not detect changes of the chain.
    /// </summary>
    public struct Enumerator : IEnumerator<T>
    {
        private readonly T[] array;
        private readonly int count;
        private int index;

        internal Enumerator(T[] array, int count)
        {
            this.array = array;
            this.count = count;
            this.index = -1;
        }

        /// <summary>
        /// Gets the current object. Valid only after <see cref="MoveNext"/> returned <see langword="true"/>.
        /// </summary>
        public T Current => this.array[this.index];

        object IEnumerator.Current => this.Current!;

        /// <summary>
        /// Moves to the next object.
        /// </summary>
        /// <returns><see langword="true"/> if there is a next object; <see langword="false"/> at the end.</returns>
        public bool MoveNext()
        {
            var next = this.index + 1;
            if (next < this.count)
            {
                this.index = next;
                return true;
            }

            return false;
        }

        /// <summary>
        /// Moves back to the position before the first object.
        /// </summary>
        public void Reset() => this.index = -1;

        /// <summary>
        /// Does nothing. The enumerator holds no resources.
        /// </summary>
        public void Dispose()
        {
        }
    }

    #endregion

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void RemoveInternal(int index)
    {
        this.Count--;
        if (index < this.Count)
        {
            var obj = this.array[this.Count];
            this.array[index] = obj;

            ref Link link = ref this.objectToLink(obj);
            link.Index = index;
        }

        this.array[this.Count] = default!;
    }

    private void DoubleCapacity()
    {
        var newCapacity = this.array.Length == 0 ? InitialCapacity : this.array.Length * 2;
        if ((uint)newCapacity > (uint)Array.MaxLength)
        {// Too large for an array, or overflowed to a negative value.
            newCapacity = Array.MaxLength;
        }

        Array.Resize(ref this.array, newCapacity);
    }
}
