// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Arc.Collections;

#pragma warning disable SA1124 // Do not use regions

namespace ValueLink;

/// <summary>
/// A chain that keeps the objects of an owner sorted by key.<br/>
/// <see cref="ChainType.Ordered"/> creates it in ascending order, and <see cref="ChainType.ReverseOrdered"/> in descending order.
/// </summary>
/// <typeparam name="TKey">The type of the key, which is compared with <see cref="Comparer{T}.Default"/>.</typeparam>
/// <typeparam name="TObj">The type of the objects.</typeparam>
/// <remarks>
/// Adding, removing, and finding an object are O(log n) operations.<br/>
/// Duplicate keys and <see langword="null"/> keys are allowed. Objects with the same key are in the order in which they were added.<br/>
/// The methods change only this chain: a removed object stays in the other chains and keeps its owner. To remove an object completely, call <c>Remove</c> of the owner.<br/>
/// Do not change the chain while you enumerate it. The chain is not thread-safe: if the owner has a lock, hold it while you use the chain.
/// </remarks>
public class OrderedChain<TKey, TObj> : IReadOnlyCollection<TObj>, ICollection
{
    /// <summary>
    /// Returns the owner of an object. For generated code.
    /// </summary>
    /// <param name="obj">The object.</param>
    /// <returns>The owner, or <see langword="null"/> if the object has no owner.</returns>
    public delegate IGoshujin? ObjectToGoshujinDelegate(TObj obj);

    /// <summary>
    /// Returns a reference to the link of an object in this chain. For generated code.
    /// </summary>
    /// <param name="obj">The object.</param>
    /// <returns>A reference to the link.</returns>
    public delegate ref Link ObjectToLinkDelegate(TObj obj);

    /// <summary>
    /// Initializes a new instance of the <see cref="OrderedChain{TKey, TObj}"/> class. For generated code: create an owner, which contains its chains, instead.
    /// </summary>
    /// <param name="goshujin">The owner of the chain.</param>
    /// <param name="objectToGoshujin">Returns the owner of an object.</param>
    /// <param name="objectToLink">Returns a reference to the link of an object in this chain.</param>
    /// <param name="reverse"><see langword="true"/> to sort the keys in descending order.</param>
    public OrderedChain(IGoshujin goshujin, ObjectToGoshujinDelegate objectToGoshujin, ObjectToLinkDelegate objectToLink, bool reverse = false)
    {
        this.chain = new(reverse);
        this.goshujin = goshujin;
        this.objectToGoshujin = objectToGoshujin;
        this.objectToLink = objectToLink;
        this.IsReversed = reverse;
    }

    /// <summary>
    /// Adds an object with the specified key. If the object is already in the chain, changes its key.
    /// </summary>
    /// <remarks>
    /// The generated code calls this method when an object gets an owner, and when its value property changes. Call it yourself only for an object that is not linked automatically
    /// (<see cref="LinkAttribute.AutoLink"/>), or to return an object to the chain. Pass the current value of the linked member as the key.<br/>
    /// O(log n) operation.
    /// </remarks>
    /// <param name="key">The key.</param>
    /// <param name="obj">The object to add.</param>
    /// <exception cref="UnmatchedGoshujinException">The object does not belong to the owner of this chain.</exception>
    public void Add(TKey key, TObj obj)
    {
        if (this.objectToGoshujin(obj) != this.goshujin)
        {// Check Goshujin
            throw new UnmatchedGoshujinException();
        }

        ref Link link = ref this.objectToLink(obj);

        if (link.Node != null)
        {
            this.chain.SetNodeKey(link.Node, key);
        }
        else
        {
            var result = this.chain.Add(key, obj);
            link.Node = result.Node;
        }
    }

    /// <summary>
    /// Adds an object with the specified key and link. If the link is already in the chain, changes its key.
    /// </summary>
    /// <remarks>
    /// For generated code, and for chains that are shared with <see cref="LinkAttribute.UnsafeTargetChain"/>.<br/>
    /// O(log n) operation.
    /// </remarks>
    /// <param name="key">The key.</param>
    /// <param name="obj">The object to add.</param>
    /// <param name="link">The link of the object to use.</param>
    /// <exception cref="UnmatchedGoshujinException">The object does not belong to the owner of this chain.</exception>
    public void Add(TKey key, TObj obj, ref Link link)
    {
        if (this.objectToGoshujin(obj) != this.goshujin)
        {// Check Goshujin
            throw new UnmatchedGoshujinException();
        }

        if (link.Node != null)
        {
            this.chain.SetNodeKey(link.Node, key);
        }
        else
        {
            var result = this.chain.Add(key, obj);
            link.Node = result.Node;
        }
    }

    /// <summary>
    /// Removes an object from this chain. It stays in the other chains and keeps its owner.
    /// </summary>
    /// <remarks>
    /// O(log n) operation.
    /// </remarks>
    /// <param name="obj">The object to remove.</param>
    /// <returns><see langword="true"/> if the object was removed; <see langword="false"/> if it was not in the chain.</returns>
    /// <exception cref="UnmatchedGoshujinException">The object does not belong to the owner of this chain.</exception>
    public bool Remove(TObj obj)
    {
        if (this.objectToGoshujin(obj) != this.goshujin)
        {// Check Goshujin
            throw new UnmatchedGoshujinException();
        }

        ref Link link = ref this.objectToLink(obj);
        if (link.Node != null)
        {
            this.chain.RemoveNode(link.Node);
            link.Node = null;
            return true;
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
    /// For generated code, and for chains that are shared with <see cref="LinkAttribute.UnsafeTargetChain"/>.<br/>
    /// O(log n) operation.
    /// </remarks>
    /// <param name="obj">The object to remove.</param>
    /// <param name="link">The link of the object to use.</param>
    /// <returns><see langword="true"/> if the link was removed; <see langword="false"/> if it was not in the chain.</returns>
    /// <exception cref="UnmatchedGoshujinException">The object does not belong to the owner of this chain.</exception>
    public bool Remove(TObj obj, ref Link link)
    {
        if (this.objectToGoshujin(obj) != this.goshujin)
        {// Check Goshujin
            throw new UnmatchedGoshujinException();
        }

        if (link.Node != null)
        {
            this.chain.RemoveNode(link.Node);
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
    public void UnsafeReplaceInstance(TObj previousInstance, TObj newInstance)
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

    /// <summary>
    /// Gets the number of objects in this chain.
    /// </summary>
    public int Count => this.chain.Count;

    /// <summary>
    /// Gets the first object with the specified key, or <see langword="null"/> if there is none. The same as <see cref="FindFirst(TKey)"/>.
    /// </summary>
    /// <param name="key">The key to find.</param>
    /// <returns>The object, or <see langword="null"/> if no object has the key.</returns>
    public TObj? this[TKey key]
    {
        get
        {
            var node = this.chain.FindFirstNode(key);
            return node == null ? default : node.Value;
        }
    }

    /// <summary>
    /// Finds an object by its key.
    /// </summary>
    /// <remarks>
    /// Of several objects with the key, returns the one that was added first. Use <see cref="Enumerate(TKey)"/> to get all of them.<br/>
    /// O(log n) operation.
    /// </remarks>
    /// <param name="key">The key to find.</param>
    /// <returns>The object, or <see langword="null"/> if no object has the key.</returns>
    public TObj? FindFirst(TKey key)
    {
        var node = this.chain.FindFirstNode(key);
        return node == null ? default : node.Value;
    }

    /// <summary>
    /// Returns all objects with the specified key, in the order in which they were added.
    /// </summary>
    /// <remarks>
    /// A <see langword="foreach"/> statement over the result does not allocate.
    /// </remarks>
    /// <param name="key">The key to find.</param>
    /// <returns>The objects with the key. Empty if there are none.</returns>
    public OrderedMultiMap<TKey, TObj>.MatchedValueEnumerable Enumerate(TKey? key) => this.chain.EnumerateValues(key);

    /// <summary>
    /// Gets the keys of all objects, in the order of the chain. A key of several objects appears several times.
    /// </summary>
    public OrderedMultiMap<TKey, TObj>.KeyEnumerable Keys => this.chain.Keys;

    /// <summary>
    /// Gets all objects, in the order of the chain. The same as enumerating the chain itself.
    /// </summary>
    public OrderedMultiMap<TKey, TObj>.ValueEnumerable Objects => this.chain.Values;

    /// <summary>
    /// Gets all pairs of a key and its object, in the order of the chain. The enumeration allocates an enumerator.
    /// </summary>
    public IEnumerable<KeyValuePair<TKey, TObj>> KeyObjectPairs => this.chain;

    /// <summary>
    /// Determines whether an object with the specified key is in the chain.
    /// </summary>
    /// <remarks>
    /// O(log n) operation.
    /// </remarks>
    /// <param name="key">The key to find.</param>
    /// <returns><see langword="true"/> if an object has the key; otherwise, <see langword="false"/>.</returns>
    public bool ContainsKey(TKey key) => this.chain.ContainsKey(key);

    /// <summary>
    /// Finds an object by its key.
    /// </summary>
    /// <remarks>
    /// Of several objects with the key, returns the one that was added first.<br/>
    /// O(log n) operation.
    /// </remarks>
    /// <param name="key">The key to find.</param>
    /// <param name="obj">The object, or <see langword="null"/> if no object has the key.</param>
    /// <returns><see langword="true"/> if an object has the key; otherwise, <see langword="false"/>.</returns>
    public bool TryGetValue(TKey key, [MaybeNullWhen(false)] out TObj obj) => this.chain.TryGetValue(key, out obj);

    /// <summary>
    /// Gets the first object, or <see langword="null"/> if the chain is empty. It has the smallest key, or the largest key if <see cref="IsReversed"/> is <see langword="true"/>.
    /// </summary>
    public TObj? First => this.chain.First is { } node ? node.Value : default;

    /// <summary>
    /// Gets the last object, or <see langword="null"/> if the chain is empty. It has the largest key, or the smallest key if <see cref="IsReversed"/> is <see langword="true"/>.
    /// </summary>
    public TObj? Last => this.chain.Last is { } node ? node.Value : default;

    /// <summary>
    /// Finds the first object whose key is equal to or greater than the specified key.
    /// </summary>
    /// <remarks>
    /// In a chain in descending order, finds the first object whose key is equal to or less than the specified key.<br/>
    /// O(log n) operation.
    /// </remarks>
    /// <param name="key">The key at which the search starts. No object needs to have it.</param>
    /// <returns>The object, or <see langword="null"/> if there is none.</returns>
    public TObj? GetLowerBound(TKey key)
    {
        var node = this.chain.GetLowerBound(key);
        return node == null ? default : node.Value;
    }

    /// <summary>
    /// Finds the last object whose key is equal to or less than the specified key.
    /// </summary>
    /// <remarks>
    /// In a chain in descending order, finds the last object whose key is equal to or greater than the specified key.<br/>
    /// O(log n) operation.
    /// </remarks>
    /// <param name="key">The key at which the search ends. No object needs to have it.</param>
    /// <returns>The object, or <see langword="null"/> if there is none.</returns>
    public TObj? GetUpperBound(TKey key)
    {
        var node = this.chain.GetUpperBound(key);
        return node == null ? default : node.Value;
    }

    /// <summary>
    /// Finds the first and the last object in a range of keys, which includes both ends.
    /// </summary>
    /// <remarks>
    /// To visit all objects in the range, start at <c>Lower</c> and follow <see cref="Link.Next"/> until you have visited <c>Upper</c>.<br/>
    /// In a chain in descending order, pass the larger key as <paramref name="lower"/>.<br/>
    /// O(log n) operation.
    /// </remarks>
    /// <param name="lower">The key at which the range starts.</param>
    /// <param name="upper">The key at which the range ends.</param>
    /// <returns>The first and the last object, or two <see langword="null"/> values if the range contains no objects.</returns>
    public (TObj? Lower, TObj? Upper) GetRange(TKey lower, TKey upper)
    {
        var range = this.chain.GetRange(lower, upper);
        return (range.Lower is null ? default : range.Lower.Value, range.Upper is null ? default : range.Upper.Value);
    }

    /// <summary>
    /// Gets a value indicating whether the keys are in descending order.
    /// </summary>
    public bool IsReversed { get; }

    private IGoshujin goshujin;
    private ObjectToGoshujinDelegate objectToGoshujin;
    private ObjectToLinkDelegate objectToLink;
    private OrderedMultiMap<TKey, TObj> chain;

    /// <summary>
    /// The position of an object in an <see cref="OrderedChain{TKey, TObj}"/>. Each object has one link for each chain, such as <c>obj.IdLink</c>.
    /// </summary>
    /// <remarks>
    /// Use it to read the position and the neighbors of the object. Only the methods of the chain change it; do not copy or assign it.
    /// </remarks>
    public struct Link : ILink<TObj>
    {
        /// <summary>
        /// Gets a value indicating whether the object is in the chain.
        /// </summary>
        public bool IsLinked => this.Node != null;

        /// <summary>
        /// Gets the previous object in the order of the chain, or <see langword="null"/> if this is the first object or the object is not in the chain.
        /// </summary>
        public TObj? Previous => this.Node?.Previous is { } node ? node.Value : default;

        /// <summary>
        /// Gets the next object in the order of the chain, or <see langword="null"/> if this is the last object or the object is not in the chain.
        /// </summary>
        public TObj? Next => this.Node?.Next is { } node ? node.Value : default;

        /// <summary>
        /// Gets or sets the underlying node in the <see cref="OrderedMultiMap{TKey, TObj}"/> that this link refers to.
        /// </summary>
        internal OrderedMultiMap<TKey, TObj>.Node? Node { get; set; }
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
        var node = this.chain.First;
        while (node is not null)
        {
            this.objectToLink(node.Value) = default;
            node = node.Next;
        }

        this.chain.Clear();
    }

    void ICollection.CopyTo(Array array, int index)
        => Internal.ChainHelper.CopyTo<TObj, OrderedMultiMap<TKey, TObj>.ValueEnumerable.Enumerator>(this.Count, this.GetEnumerator(), array, index);

    bool ICollection.IsSynchronized => false;

    object ICollection.SyncRoot => this;

    #endregion

    /// <summary>
    /// Returns an enumerator for the objects in this chain, in the order of the keys.
    /// </summary>
    /// <returns>The enumerator. It does not allocate.</returns>
    public OrderedMultiMap<TKey, TObj>.ValueEnumerable.Enumerator GetEnumerator() => this.chain.Values.GetEnumerator();

    /// <summary>
    /// Returns an enumerator for the objects in this chain, in the order of the keys.
    /// </summary>
    /// <returns>The enumerator.</returns>
    IEnumerator<TObj> IEnumerable<TObj>.GetEnumerator() => this.chain.Values.GetEnumerator();

    /// <summary>
    /// Returns an enumerator for the objects in this chain, in the order of the keys.
    /// </summary>
    /// <returns>The enumerator.</returns>
    IEnumerator IEnumerable.GetEnumerator() => this.chain.Values.GetEnumerator();
}
