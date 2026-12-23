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
/// Stores owned objects in an indexed collection with change notifications.
/// </summary>
/// <typeparam name="T">The type of elements in the list.</typeparam>
/// <remarks>
/// Reference-type objects are matched by identity. Notifications are raised with this chain as the sender.<br/>
/// This chain does not marshal notifications to a UI thread or provide synchronization.
/// </remarks>
public class ObservableChain<T> : IReadOnlyCollection<T>, ICollection, INotifyCollectionChanged, INotifyPropertyChanged
{
    /// <summary>
    /// Returns the owner of an object.
    /// </summary>
    /// <param name="obj">The object whose link or owner is requested.</param>
    /// <returns>The object's owner, or null when unowned.</returns>
    public delegate IGoshujin? ObjectToGoshujinDelegate(T obj);

    /// <summary>
    /// Returns a reference to an object's link for this chain.
    /// </summary>
    /// <param name="obj">The object whose link or owner is requested.</param>
    /// <returns>A reference to the object's link for this chain.</returns>
    public delegate ref Link ObjectToLinkDelegate(T obj);

    /// <summary>
    /// Initializes a new instance of the <see cref="ObservableChain{T}"/> class (List).
    /// </summary>
    /// <param name="goshujin">The instance of Goshujin.</param>
    /// <param name="objectToGoshujin">A delegate that returns an object's owner.</param>
    /// <param name="objectToLink">A delegate that returns a reference to this chain's link.</param>
    public ObservableChain(IGoshujin goshujin, ObjectToGoshujinDelegate objectToGoshujin, ObjectToLinkDelegate objectToLink)
    {
        this.goshujin = goshujin;
        this.objectToGoshujin = objectToGoshujin;
        this.objectToLink = objectToLink;
    }

    /// <summary>
    /// Gets the number of objects currently linked to this chain.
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
    /// Tracks an object's membership in an observable chain.
    /// </summary>
    public struct Link : ILink<T>
    {
        /// <summary>
        /// Gets a value indicating whether the object is currently linked to this chain.
        /// </summary>
        public bool IsLinked { get; internal set; }
    }

    #region ICollection

    /// <summary>
    /// Gets a value indicating whether the collection is read-only.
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
    /// Appends an object or moves an existing object to the end.
    /// </summary>
    /// <param name="obj">The object to be added to the end of the list.</param>
    /// <remarks>
    /// Appending an unlinked object is amortized O(1); moving an existing object is O(n).
    /// </remarks>
    public void Add(T obj)
    {
        if (this.objectToGoshujin(obj) != this.goshujin)
        {// Check Goshujin
            throw new UnmatchedGoshujinException();
        }

        this.AddCore(obj, ref this.objectToLink(obj));
    }

    /// <summary>
    /// Appends an object or moves an existing object to the end.
    /// </summary>
    /// <param name="obj">The object to be added to the end of the list.</param>
    /// <param name="link">The reference to a link that holds node information in the chain.</param>
    /// <remarks>
    /// Appending an unlinked object is amortized O(1); moving an existing object is O(n).
    /// </remarks>
    public void Add(T obj, ref Link link)
    {
        if (this.objectToGoshujin(obj) != this.goshujin)
        {// Check Goshujin
            throw new UnmatchedGoshujinException();
        }

        this.AddCore(obj, ref link);
    }

    /// <summary>
    /// Unlinks all objects from this chain while preserving their owner references.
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
    /// Determines whether an element is in the list.
    /// <br/>O(1) operation.
    /// </summary>
    /// <param name="obj">The object to locate in the list.</param>
    /// <returns>true if <paramref name="obj"/> is found in the list.</returns>
    public bool Contains(T obj)
        => obj is not null && this.objectToGoshujin(obj) == this.goshujin && this.objectToLink(obj).IsLinked;

    /// <summary>
    /// Copies all linked objects to the destination array in enumeration order.
    /// </summary>
    /// <param name="array">The one-dimensional Array that is the destination of the elements copied from list.</param>
    /// <param name="arrayIndex">The zero-based index in array at which copying begins.</param>
    public void CopyTo(T[] array, int arrayIndex) => this.chain.CopyTo(array, arrayIndex);

    /// <summary>
    /// Copies all linked objects to the destination array in enumeration order.
    /// </summary>
    /// <param name="array">The one-dimensional Array that is the destination of the elements copied from list.</param>
    public void CopyTo(T[] array) => this.CopyTo(array, 0);

    /// <summary>
    /// Unlinks the object and raises a removal notification in O(n) time.
    /// </summary>
    /// <param name="obj">The object to unlink. </param>
    /// <returns>true if item is successfully removed.</returns>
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
    /// Unlinks the object and raises a removal notification in O(n) time.
    /// </summary>
    /// <param name="obj">The object to unlink. </param>
    /// <param name="link">The reference to a link that holds node information in the chain.</param>
    /// <returns>true if item is successfully removed.</returns>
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
    /// Replaces the instance stored in an existing link without changing ownership, and raises a replacement notification in O(n) time.
    /// </summary>
    /// <remarks>
    /// For generated copy-on-write updates. The replacement must have the correct owner; this method transfers only this chain's link.
    /// </remarks>
    /// <param name="previousInstance">The instance currently stored in the chain.</param>
    /// <param name="newInstance">The replacement instance with the required owner and link state.</param>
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
    /// Gets or sets the element at the specified index.<br/>
    /// Setting replaces the element currently at <paramref name="index"/>: the replaced object is
    /// unlinked from the chain, and the new object takes its place (raising a Replace notification).<br/>
    /// If the new object is already linked elsewhere in this chain it is moved, and the collection shrinks by one.
    /// </summary>
    /// <param name="index">The zero-based index to look up.</param>
    /// <returns>The element at the specified index.</returns>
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
    /// Returns the object's index, or -1 if it is absent or belongs to another owner.
    /// </summary>
    /// <param name="obj">The object to locate in the list.</param>
    /// <returns>The object's zero-based index, or -1 if absent.</returns>
    public int IndexOf(T obj)
    {
        if (!this.Contains(obj))
        {
            return -1;
        }

        return this.IndexOfInstance(obj);
    }

    /// <summary>
    /// Inserts or moves an object to the specified index in O(n) time.
    /// </summary>
    /// <param name="index">The zero-based index at which item should be inserted.</param>
    /// <param name="obj">The object to insert.</param>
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
    /// Removes the element at the specified index of the list.
    /// <br/>O(n) operation.
    /// </summary>
    /// <param name="index">The zero-based index of the element to remove.</param>
    public void RemoveAt(int index) => this.RemoveCore(index, ref this.objectToLink(this.chain[index]));

    /// <summary>
    /// Moves the object at the specified index to a new location in the collection.
    /// </summary>
    /// <param name="oldIndex">The zero-based index specifying the location of the object to be moved.</param>
    /// <param name="newIndex">The zero-based index specifying the new location of the object.</param>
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
    /// Returns an enumerator over the objects in this chain.
    /// </summary>
    /// <returns>An enumerator over linked objects in chain order.</returns>
    public List<T>.Enumerator GetEnumerator() => this.chain.GetEnumerator();

    /// <summary>
    /// Returns an enumerator over the objects in this chain.
    /// </summary>
    /// <returns>An enumerator over linked objects in chain order.</returns>
    IEnumerator<T> IEnumerable<T>.GetEnumerator() => this.chain.GetEnumerator();

    /// <summary>
    /// Returns an enumerator over the objects in this chain.
    /// </summary>
    /// <returns>An enumerator over linked objects in chain order.</returns>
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
