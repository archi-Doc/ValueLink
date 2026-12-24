// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Runtime.InteropServices;

#pragma warning disable SA1124 // Do not use regions
#pragma warning disable SA1300 // Element should begin with upper-case letter

namespace ValueLink;

/// <summary>
/// A chain that keeps the objects of an owner in a list and reports its changes, for data binding. <see cref="ChainType.Observable"/> creates it.
/// </summary>
/// <typeparam name="T">The type of the objects.</typeparam>
/// <remarks>
/// To subscribe, cast the chain to <see cref="INotifyCollectionChanged"/> or <see cref="INotifyPropertyChanged"/>. The chain is the sender of the events, which are raised on the thread that changes the chain,
/// possibly while it holds the lock of the owner. The chain reports only its own changes; to report changes of a value in an object, use <see cref="LinkAttribute.AutoNotify"/>.<br/>
/// The chain keeps the order. Adding an object to the end and access by index are O(1) operations; the others are O(n).<br/>
/// A <see cref="INotifyCollectionChanged.CollectionChanged"/> handler can change the chain only if it is the only one; otherwise, an <see cref="InvalidOperationException"/> occurs.<br/>
/// The methods change only this chain: a removed object stays in the other chains and keeps its owner. To remove an object completely, call <c>Remove</c> of the owner.<br/>
/// Do not change the chain while you enumerate it. The chain is not thread-safe: if the owner has a lock, hold it while you use the chain.
/// </remarks>
public class ObservableChain<T> : IReadOnlyCollection<T>, ICollection, INotifyCollectionChanged, INotifyPropertyChanged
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
    /// Initializes a new instance of the <see cref="ObservableChain{T}"/> class. For generated code: create an owner, which contains its chains, instead.
    /// </summary>
    /// <param name="goshujin">The owner of the chain.</param>
    /// <param name="objectToGoshujin">Returns the owner of an object.</param>
    /// <param name="objectToLink">Returns a reference to the link of an object in this chain.</param>
    public ObservableChain(IGoshujin goshujin, ObjectToGoshujinDelegate objectToGoshujin, ObjectToLinkDelegate objectToLink)
    {
        this.goshujin = goshujin;
        this.objectToGoshujin = objectToGoshujin;
        this.objectToLink = objectToLink;
    }

    /// <summary>
    /// Gets the number of objects in this chain.
    /// </summary>
    public int Count => this.chain.Count;

    private static readonly PropertyChangedEventArgs CountChanged = new(nameof(Count));
    private static readonly PropertyChangedEventArgs IndexerChanged = new("Item[]");
    private static readonly NotifyCollectionChangedEventArgs ResetChanged = new(NotifyCollectionChangedAction.Reset);

    private readonly IGoshujin goshujin;
    private readonly ObjectToGoshujinDelegate objectToGoshujin;
    private readonly ObjectToLinkDelegate objectToLink;
    private readonly List<T> chain = new();
    private int notificationDepth; // The number of CollectionChanged notifications in progress.

    event NotifyCollectionChangedEventHandler? INotifyCollectionChanged.CollectionChanged
    {
        add => this.CollectionChanged += value;
        remove => this.CollectionChanged -= value;
    }

    event PropertyChangedEventHandler? INotifyPropertyChanged.PropertyChanged
    {
        add => this.PropertyChanged += value;
        remove => this.PropertyChanged -= value;
    }

    private event NotifyCollectionChangedEventHandler? CollectionChanged;

    private event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>
    /// Shows whether an object is in an <see cref="ObservableChain{T}"/>. Each object has one link for each chain, such as <c>obj.ViewLink</c>.
    /// </summary>
    /// <remarks>
    /// Only the methods of the chain change it; do not copy or assign it.
    /// </remarks>
    public struct Link : ILink<T>
    {
        /// <summary>
        /// Gets a value indicating whether the object is in the chain.
        /// </summary>
        public bool IsLinked { get; internal set; }
    }

    #region ICollection

    /// <summary>
    /// Gets a value indicating whether the chain is read-only. Always <see langword="false"/>.
    /// </summary>
    public bool IsReadOnly => false;

    /// <summary>
    /// Copies all linked objects to the destination array in enumeration order.
    /// </summary>
    /// <param name="array">The destination array.</param>
    /// <param name="index">The zero-based destination index.</param>
    void ICollection.CopyTo(Array array, int index) => ((ICollection)this.chain).CopyTo(array, index);

    bool ICollection.IsSynchronized => false;

    object ICollection.SyncRoot => this;

    /// <summary>
    /// Adds an object to the end. If the object is already in the chain, moves it to the end.
    /// </summary>
    /// <remarks>
    /// Raises <see cref="NotifyCollectionChangedAction.Add"/>. When an object moves, raises <see cref="NotifyCollectionChangedAction.Remove"/> first.<br/>
    /// Amortized O(1) operation, or O(n) when an object moves.
    /// </remarks>
    /// <param name="obj">The object to add.</param>
    /// <exception cref="UnmatchedGoshujinException">The object does not belong to the owner of this chain.</exception>
    public void Add(T obj)
    {
        if (this.objectToGoshujin(obj) != this.goshujin)
        {// Check Goshujin
            throw new UnmatchedGoshujinException();
        }

        this.AddCore(obj, ref this.objectToLink(obj));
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

        this.AddCore(obj, ref link);
    }

    /// <summary>
    /// Removes all objects from this chain, and raises <see cref="NotifyCollectionChangedAction.Reset"/>. The objects stay in the other chains and keep their owner.
    /// </summary>
    public void Clear()
    {
        this.CheckReentrancy();
        foreach (var x in CollectionsMarshal.AsSpan(this.chain))
        {
            this.objectToLink(x).IsLinked = false;
        }

        this.chain.Clear();
        this.NotifyCountChanged();
        if (this.CollectionChanged is not null)
        {
            this.NotifyCollectionChanged(ResetChanged);
        }
    }

    /// <summary>
    /// Determines whether an object is in this chain.
    /// </summary>
    /// <remarks>
    /// O(1) operation.
    /// </remarks>
    /// <param name="obj">The object to find.</param>
    /// <returns><see langword="true"/> if the object is in the chain; <see langword="false"/> if it is not, or belongs to another owner.</returns>
    public bool Contains(T obj)
        => obj is not null && this.objectToGoshujin(obj) == this.goshujin && this.objectToLink(obj).IsLinked;

    /// <summary>
    /// Copies all objects to an array, in the order of the index.
    /// </summary>
    /// <param name="array">The destination array.</param>
    /// <param name="arrayIndex">The index in the array at which copying begins.</param>
    /// <exception cref="ArgumentException">The array does not have enough space.</exception>
    public void CopyTo(T[] array, int arrayIndex) => this.chain.CopyTo(array, arrayIndex);

    /// <summary>
    /// Copies all objects to the beginning of an array, in the order of the index.
    /// </summary>
    /// <param name="array">The destination array.</param>
    /// <exception cref="ArgumentException">The array does not have enough space.</exception>
    public void CopyTo(T[] array) => this.CopyTo(array, 0);

    /// <summary>
    /// Removes an object from this chain, and raises <see cref="NotifyCollectionChangedAction.Remove"/>. The object stays in the other chains and keeps its owner.
    /// </summary>
    /// <remarks>
    /// O(n) operation.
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

        var index = this.IndexOf(obj);
        if (index >= 0)
        {
            this.RemoveAt(index);
            return true;
        }

        return false;
    }

    /// <summary>
    /// Removes the specified link of an object from this chain, and raises <see cref="NotifyCollectionChangedAction.Remove"/>.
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

        if (!link.IsLinked)
        {
            return false;
        }

        var index = this.IndexOfInstance(obj);
        if (index >= 0)
        {
            this.RemoveCore(index, ref link);
            return true;
        }

        return false;
    }

    /// <summary>
    /// Replaces an object with another instance at the same place in the chain and raises a <see cref="NotifyCollectionChangedAction.Replace"/> event. For generated code.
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

        var index = this.IndexOf(previousInstance);
        if (index >= 0)
        {
            this.ReplaceCore(index, newInstance, ref this.objectToLink(newInstance));
        }
    }

    #endregion

    #region IList

    /// <summary>
    /// Gets or sets the object at the specified index. Setting raises <see cref="NotifyCollectionChangedAction.Replace"/>.
    /// </summary>
    /// <remarks>
    /// The replaced object leaves this chain, but stays in the other chains and keeps its owner.<br/>
    /// If the new object is already in the chain, it moves: the chain raises <see cref="NotifyCollectionChangedAction.Remove"/> first, and becomes shorter by one.
    /// </remarks>
    /// <param name="index">The index, from 0 to <see cref="Count"/> - 1.</param>
    /// <returns>The object at the index.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The index is outside the chain.</exception>
    /// <exception cref="UnmatchedGoshujinException">The new object does not belong to the owner of this chain.</exception>
    public T this[int index]
    {
        get
        {
            return this.chain[index];
        }

        set
        {
            if (this.objectToGoshujin(value) != this.goshujin)
            {// Check Goshujin
                throw new UnmatchedGoshujinException();
            }

            if ((uint)index >= (uint)this.chain.Count)
            {
                throw new ArgumentOutOfRangeException(nameof(index));
            }

            ref Link newLink = ref this.objectToLink(value);
            if (newLink.IsLinked)
            {
                var current = this.IndexOf(value);
                if (current == index)
                {// Already at this position.
                    return;
                }

                if (current >= 0)
                {// Vacate the slot the new object currently occupies.
                    this.RemoveCore(current, ref newLink);
                    if (current < index)
                    {// The removal shifted every later element down by one.
                        index--;
                    }
                }
            }

            this.ReplaceCore(index, value, ref newLink);
        }
    }

    /// <summary>
    /// Returns the index of an object.
    /// </summary>
    /// <remarks>
    /// O(n) operation.
    /// </remarks>
    /// <param name="obj">The object to find.</param>
    /// <returns>The index, or -1 if the object is not in this chain.</returns>
    public int IndexOf(T obj)
    {
        if (!this.Contains(obj))
        {
            return -1;
        }

        return this.IndexOfInstance(obj);
    }

    /// <summary>
    /// Inserts an object at the specified index. If the object is already in the chain, moves it.
    /// </summary>
    /// <remarks>
    /// Raises <see cref="NotifyCollectionChangedAction.Add"/>. When an object moves, raises <see cref="NotifyCollectionChangedAction.Remove"/> first; use <see cref="Move(int, int)"/> to raise a single event.<br/>
    /// O(n) operation.
    /// </remarks>
    /// <param name="index">The index, from 0 to <see cref="Count"/>.</param>
    /// <param name="obj">The object to insert.</param>
    /// <exception cref="ArgumentOutOfRangeException">The index is outside the chain.</exception>
    /// <exception cref="UnmatchedGoshujinException">The object does not belong to the owner of this chain.</exception>
    public void Insert(int index, T obj)
    {
        if (this.objectToGoshujin(obj) != this.goshujin)
        {// Check Goshujin
            throw new UnmatchedGoshujinException();
        }

        if ((uint)index > (uint)this.chain.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(index));
        }

        ref Link link = ref this.objectToLink(obj);
        if (link.IsLinked)
        {
            this.RemoveCore(this.IndexOfInstance(obj), ref link);
            if (index > this.chain.Count)
            {
                index = this.chain.Count;
            }
        }

        this.InsertCore(index, obj, ref link);
    }

    /// <summary>
    /// Removes the object at the specified index from this chain, and raises <see cref="NotifyCollectionChangedAction.Remove"/>. The object stays in the other chains and keeps its owner.
    /// </summary>
    /// <remarks>
    /// O(n) operation.
    /// </remarks>
    /// <param name="index">The index, from 0 to <see cref="Count"/> - 1.</param>
    /// <exception cref="ArgumentOutOfRangeException">The index is outside the chain.</exception>
    public void RemoveAt(int index) => this.RemoveCore(index, ref this.objectToLink(this.chain[index]));

    /// <summary>
    /// Moves an object to another index, and raises <see cref="NotifyCollectionChangedAction.Move"/>. The other objects keep their order.
    /// </summary>
    /// <remarks>
    /// O(n) operation.
    /// </remarks>
    /// <param name="oldIndex">The current index of the object.</param>
    /// <param name="newIndex">The index of the object after the move.</param>
    /// <exception cref="ArgumentOutOfRangeException">An index is outside the chain.</exception>
    public void Move(int oldIndex, int newIndex)
    {
        if ((uint)oldIndex >= (uint)this.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(oldIndex));
        }

        if ((uint)newIndex >= (uint)this.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(newIndex));
        }

        this.CheckReentrancy();
        var span = CollectionsMarshal.AsSpan(this.chain);
        var obj = span[oldIndex];
        if (oldIndex < newIndex)
        {// Shift only the objects between the two positions.
            span.Slice(oldIndex + 1, newIndex - oldIndex).CopyTo(span.Slice(oldIndex));
        }
        else
        {
            span.Slice(newIndex, oldIndex - newIndex).CopyTo(span.Slice(newIndex + 1));
        }

        this.chain[newIndex] = obj; // Unlike a write through the span, the indexer invalidates outstanding enumerators.
        this.PropertyChanged?.Invoke(this, IndexerChanged);
        if (this.CollectionChanged is not null)
        {
            this.NotifyCollectionChanged(new(NotifyCollectionChangedAction.Move, obj, newIndex, oldIndex));
        }
    }

    #endregion

    #region Enumerator

    /// <summary>
    /// Returns an enumerator for the objects in this chain, in the order of the index.
    /// </summary>
    /// <returns>The enumerator. It does not allocate.</returns>
    public List<T>.Enumerator GetEnumerator() => this.chain.GetEnumerator();

    /// <summary>
    /// Returns an enumerator for the objects in this chain, in the order of the index.
    /// </summary>
    /// <returns>The enumerator.</returns>
    IEnumerator<T> IEnumerable<T>.GetEnumerator() => this.chain.GetEnumerator();

    /// <summary>
    /// Returns an enumerator for the objects in this chain, in the order of the index.
    /// </summary>
    /// <returns>The enumerator.</returns>
    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => this.chain.GetEnumerator();

    #endregion

    private int IndexOfInstance(T obj)
    {
        if (typeof(T).IsValueType)
        {
            return this.chain.IndexOf(obj);
        }

        var span = CollectionsMarshal.AsSpan(this.chain);
        for (var i = 0; i < span.Length; i++)
        {
            if (ReferenceEquals(span[i], obj))
            {
                return i;
            }
        }

        return -1;
    }

    // Update links after the storage mutation and before either notification. A subscriber
    // may inspect the links or throw; neither case may leave the chain inconsistent.
    private void AddCore(T obj, ref Link link)
    {
        if (link.IsLinked)
        {
            this.RemoveCore(this.IndexOfInstance(obj), ref link);
        }

        this.InsertCore(this.chain.Count, obj, ref link);
    }

    private void InsertCore(int index, T obj, ref Link link)
    {
        this.CheckReentrancy();
        this.chain.Insert(index, obj);
        link.IsLinked = true;
        this.NotifyCountChanged();
        if (this.CollectionChanged is not null)
        {// Event arguments are allocated only for subscribers.
            this.NotifyCollectionChanged(new(NotifyCollectionChangedAction.Add, obj, index));
        }
    }

    private void ReplaceCore(int index, T obj, ref Link link)
    {
        this.CheckReentrancy();
        var previous = this.chain[index];
        this.chain[index] = obj;
        this.objectToLink(previous).IsLinked = false;
        link.IsLinked = true;
        this.PropertyChanged?.Invoke(this, IndexerChanged);
        if (this.CollectionChanged is not null)
        {
            this.NotifyCollectionChanged(new(NotifyCollectionChangedAction.Replace, obj, previous, index));
        }
    }

    private void RemoveCore(int index, ref Link link)
    {
        this.CheckReentrancy();
        var obj = this.chain[index];
        this.chain.RemoveAt(index);
        link.IsLinked = false;
        this.NotifyCountChanged();
        if (this.CollectionChanged is not null)
        {
            this.NotifyCollectionChanged(new(NotifyCollectionChangedAction.Remove, obj, index));
        }
    }

    private void NotifyCountChanged()
    {
        this.PropertyChanged?.Invoke(this, CountChanged);
        this.PropertyChanged?.Invoke(this, IndexerChanged);
    }

    private void NotifyCollectionChanged(NotifyCollectionChangedEventArgs e)
    {
        this.notificationDepth++;
        try
        {
            this.CollectionChanged?.Invoke(this, e);
        }
        finally
        {
            this.notificationDepth--;
        }
    }

    private void CheckReentrancy()
    {
        // As with ObservableCollection<T>, a sole subscriber may change the chain while it is being notified;
        // with several, the change would invalidate the event arguments that the remaining ones receive.
        if (this.notificationDepth > 0 && this.CollectionChanged is { HasSingleTarget: false })
        {
            throw new InvalidOperationException("Cannot change ObservableChain during a CollectionChanged event.");
        }
    }
}
