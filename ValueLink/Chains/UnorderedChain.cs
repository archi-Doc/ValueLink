// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Arc.Collections;

#pragma warning disable SA1124 // Do not use regions

namespace ValueLink;

/// <summary>
/// A chain that finds the objects of an owner by key in a hash table. <see cref="ChainType.Unordered"/> creates it.
/// </summary>
/// <typeparam name="TKey">The type of the key, which is compared with <see cref="EqualityComparer{T}.Default"/>.</typeparam>
/// <typeparam name="TObj">The type of the objects.</typeparam>
/// <remarks>
/// Adding, removing, and finding an object are expected O(1) operations.<br/>
/// Duplicate keys and <see langword="null"/> keys are allowed. The order of enumeration is not defined.<br/>
/// The methods change only this chain: a removed object stays in the other chains and keeps its owner. To remove an object completely, call <c>Remove</c> of the owner.<br/>
/// Do not change the chain while you enumerate it. The chain is not thread-safe: if the owner has a lock, hold it while you use the chain.
/// </remarks>
public class UnorderedChain<TKey, TObj> : IReadOnlyCollection<TObj>, ICollection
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
    /// Initializes a new instance of the <see cref="UnorderedChain{TKey, TObj}"/> class. For generated code: create an owner, which contains its chains, instead.
    /// </summary>
    /// <param name="goshujin">The owner of the chain.</param>
    /// <param name="objectToGoshujin">Returns the owner of an object.</param>
    /// <param name="objectToLink">Returns a reference to the link of an object in this chain.</param>
    public UnorderedChain(IGoshujin goshujin, ObjectToGoshujinDelegate objectToGoshujin, ObjectToLinkDelegate objectToLink)
    {
        this.goshujin = goshujin;
        this.objectToGoshujin = objectToGoshujin;
        this.objectToLink = objectToLink;
    }

    /// <summary>
    /// Adds an object with the specified key. If the object is already in the chain, changes its key.
    /// </summary>
    /// <remarks>
    /// The generated code calls this method when an object gets an owner, and when its value property changes. Call it yourself only for an object that is not linked automatically
    /// (<see cref="LinkAttribute.AutoLink"/>), or to return an object to the chain. Pass the current value of the linked member as the key.<br/>
    /// Expected O(1) operation.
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

        if (link.IsLinked)
        {
            this.chain.SetNodeKey(link.NodeIndex, key);
        }
        else
        {
            var result = this.chain.Add(key, obj);
            link.NodeIndex = result.NodeIndex;
        }
    }

    /// <summary>
    /// Adds an object with the specified key and link. If the link is already in the chain, changes its key.
    /// </summary>
    /// <remarks>
    /// For generated code, and for chains that are shared with <see cref="LinkAttribute.UnsafeTargetChain"/>.<br/>
    /// Expected O(1) operation.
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

        if (link.IsLinked)
        {
            this.chain.SetNodeKey(link.NodeIndex, key);
        }
        else
        {
            var result = this.chain.Add(key, obj);
            link.NodeIndex = result.NodeIndex;
        }
    }

    /// <summary>
    /// Removes an object from this chain. It stays in the other chains and keeps its owner.
    /// </summary>
    /// <remarks>
    /// Expected O(1) operation.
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
        if (link.IsLinked)
        {
            this.chain.RemoveNode(link.NodeIndex);
            link.RawIndex = 0;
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
    /// Expected O(1) operation.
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

        if (link.IsLinked)
        {
            this.chain.RemoveNode(link.NodeIndex);
            link.RawIndex = 0;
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
        if (link.IsLinked)
        {
            this.chain.UnsafeChangeValue(link.NodeIndex, newInstance);
        }
    }

    /// <summary>
    /// Returns the internal nodes of the hash table, for special low-level code.
    /// </summary>
    /// <remarks>
    /// The array can contain unused nodes, and any change of the chain can replace it. Enumerate the chain instead whenever possible.
    /// </remarks>
    /// <returns>The array of nodes, and the index after the last node in use.</returns>
    public (UnorderedMap<TKey, TObj>.Node[] Nodes, int EndIndex) UnsafeGetNodes()
        => this.chain.UnsafeGetNodes();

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
            this.chain.TryGetValue(key, out var value);
            return value;
        }
    }

    /// <summary>
    /// Finds an object by its key.
    /// </summary>
    /// <remarks>
    /// Of several objects with the key, returns any one. Use <see cref="Enumerate(TKey)"/> to get all of them.<br/>
    /// Expected O(1) operation.
    /// </remarks>
    /// <param name="key">The key to find.</param>
    /// <returns>The object, or <see langword="null"/> if no object has the key.</returns>
    public TObj? FindFirst(TKey key)
    {
        this.chain.TryGetValue(key, out var value);
        return value;
    }

    /// <summary>
    /// Returns all objects with the specified key, in no particular order.
    /// </summary>
    /// <remarks>
    /// A <see langword="foreach"/> statement over the result does not allocate.
    /// </remarks>
    /// <param name="key">The key to find.</param>
    /// <returns>The objects with the key. Empty if there are none.</returns>
    public UnorderedMap<TKey, TObj>.MatchedValueEnumerable Enumerate(TKey? key) => this.chain.EnumerateValues(key);

    /// <summary>
    /// Gets the keys of all objects, in no particular order. A key of several objects appears several times.
    /// </summary>
    public UnorderedMap<TKey, TObj>.KeyEnumerable Keys => this.chain.Keys;

    /// <summary>
    /// Gets all objects, in no particular order. The same as enumerating the chain itself.
    /// </summary>
    public UnorderedMap<TKey, TObj>.ValueEnumerable Objects => this.chain.Values;

    /// <summary>
    /// Gets all pairs of a key and its object, in no particular order. The enumeration allocates an enumerator.
    /// </summary>
    public IEnumerable<KeyValuePair<TKey, TObj>> KeyObjectPairs => this.chain;

    /// <summary>
    /// Determines whether an object with the specified key is in the chain.
    /// </summary>
    /// <remarks>
    /// Expected O(1) operation.
    /// </remarks>
    /// <param name="key">The key to find.</param>
    /// <returns><see langword="true"/> if an object has the key; otherwise, <see langword="false"/>.</returns>
    public bool ContainsKey(TKey key) => this.chain.ContainsKey(key);

    /// <summary>
    /// Finds an object by its key.
    /// </summary>
    /// <remarks>
    /// Of several objects with the key, returns any one.<br/>
    /// Expected O(1) operation.
    /// </remarks>
    /// <param name="key">The key to find.</param>
    /// <param name="obj">The object, or <see langword="null"/> if no object has the key.</param>
    /// <returns><see langword="true"/> if an object has the key; otherwise, <see langword="false"/>.</returns>
    public bool TryGetValue(TKey key, [MaybeNullWhen(false)] out TObj obj) => this.chain.TryGetValue(key, out obj);

    private IGoshujin goshujin;
    private ObjectToGoshujinDelegate objectToGoshujin;
    private ObjectToLinkDelegate objectToLink;
    private UnorderedMap<TKey, TObj> chain = new(true);

    /// <summary>
    /// The position of an object in an <see cref="UnorderedChain{TKey, TObj}"/>. Each object has one link for each chain, such as <c>obj.IdLink</c>.
    /// </summary>
    /// <remarks>
    /// Only the methods of the chain change it; do not copy or assign it.
    /// </remarks>
    public struct Link : ILink<TObj>
    {
        /// <summary>
        /// Gets a value indicating whether the object is in the chain.
        /// </summary>
        public bool IsLinked => this.RawIndex > 0;

        /// <summary>
        /// Gets the index of the object in the internal nodes of the hash table, or -1 if the object is not in the chain.
        /// </summary>
        public int NodeIndex
        {
            get
            {
                return this.RawIndex - 1;
            }

            internal set
            {
                this.RawIndex = value + 1;
            }
        }

        /// <summary>
        /// Gets or sets the raw index value used internally to track the node association.
        /// </summary>
        internal int RawIndex { get; set; }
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
        foreach (var x in this.chain.Values)
        {
            ref Link link = ref this.objectToLink(x);
            link.RawIndex = 0;
        }

        this.chain.Clear();
    }

    void ICollection.CopyTo(Array array, int index)
        => Internal.ChainHelper.CopyTo<TObj, UnorderedMap<TKey, TObj>.ValueEnumerable.Enumerator>(this.Count, this.GetEnumerator(), array, index);

    bool ICollection.IsSynchronized => false;

    object ICollection.SyncRoot => this;

    #endregion

    /// <summary>
    /// Returns an enumerator for the objects in this chain, in no particular order.
    /// </summary>
    /// <returns>The enumerator. It does not allocate.</returns>
    public UnorderedMap<TKey, TObj>.ValueEnumerable.Enumerator GetEnumerator() => this.chain.Values.GetEnumerator();

    /// <summary>
    /// Returns an enumerator for the objects in this chain, in no particular order.
    /// </summary>
    /// <returns>The enumerator.</returns>
    IEnumerator<TObj> IEnumerable<TObj>.GetEnumerator() => this.chain.Values.GetEnumerator();

    /// <summary>
    /// Returns an enumerator for the objects in this chain, in no particular order.
    /// </summary>
    /// <returns>The enumerator.</returns>
    IEnumerator IEnumerable.GetEnumerator() => this.chain.Values.GetEnumerator();
}
