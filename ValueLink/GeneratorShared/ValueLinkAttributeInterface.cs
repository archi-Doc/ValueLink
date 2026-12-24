// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System;
using System.Collections.ObjectModel;
using Arc.Collections;

namespace ValueLink;

/// <summary>
/// Specifies how the generated owner handles concurrent access. Used by <see cref="ValueLinkObjectAttribute.Isolation"/>.
/// </summary>
public enum IsolationLevel
{
    /// <summary>
    /// The owner has no lock. Use it from a single thread, or protect it with your own lock. This is the default.
    /// </summary>
    None,

    /// <summary>
    /// The owner has a lock. Hold it while you use the owner, its chains, or a value property of an object: <c>using (owner.LockObject.EnterScope())</c>.
    /// See <see cref="SerializableGoshujin{TObject, TGoshujin}"/>.
    /// </summary>
    Serializable,

    /// <summary>
    /// Each object is an adapter that loads and locks data on demand, such as a file. The model must implement <see cref="IDataLocker{TData}"/> and have a unique link.
    /// See <see cref="ReadCommittedGoshujin{TKey, TData, TObject, TGoshujin}"/>.
    /// </summary>
    ReadCommitted,

    /// <summary>
    /// Readers get records that never change, and writers publish edited copies. The model must be a record class with a parameterless constructor and a unique link.
    /// See <see cref="RepeatableReadGoshujin{TKey, TObject, TGoshujin, TWriter}"/>.
    /// </summary>
    RepeatableRead,
}

/// <summary>
/// Specifies the collection that a <see cref="LinkAttribute"/> creates in the owner.
/// </summary>
public enum ChainType
{
    /// <summary>
    /// Creates no chain. Use it only to generate a value property or notifications.
    /// </summary>
    None,

    /// <summary>
    /// An array with access by index, <see cref="ListChain{T}"/>. All operations are O(1), but removal and insertion do not keep the order.
    /// </summary>
    List,

    /// <summary>
    /// A doubly linked list in an order that you control, <see cref="LinkedListChain{T}"/>. All operations are O(1).
    /// </summary>
    LinkedList,

    /// <summary>
    /// A stack from which any object can be removed, <see cref="StackListChain{T}"/>. All operations are O(1).
    /// </summary>
    StackList,

    /// <summary>
    /// A queue from which any object can be removed, <see cref="QueueListChain{T}"/>. All operations are O(1).
    /// </summary>
    QueueList,

    /// <summary>
    /// A collection sorted by key in ascending order, <see cref="OrderedChain{TKey, TObj}"/>. Operations are O(log n). Needs a member as the key.
    /// </summary>
    Ordered,

    /// <summary>
    /// A collection sorted by key in descending order, <see cref="OrderedChain{TKey, TObj}"/>. Operations are O(log n). Needs a member as the key.
    /// </summary>
    ReverseOrdered,

    /// <summary>
    /// A hash table, <see cref="UnorderedChain{TKey, TObj}"/>. Operations are expected O(1). Needs a member as the key.
    /// </summary>
    Unordered,

    /// <summary>
    /// A list that keeps the order and reports its changes, <see cref="ObservableChain{T}"/>. Adding to the end is O(1), and other changes are O(n).
    /// </summary>
    Observable,

    /// <summary>
    /// A window with a limited capacity, <see cref="SlidingListChain{T}"/>. All operations are O(1). Set its capacity with <see cref="SlidingListChain{T}.Resize(int)"/>, and add the objects yourself.
    /// </summary>
    SlidingList,
}

/// <summary>
/// Specifies the accessibility of the value property and the link that a <see cref="LinkAttribute"/> generates.
/// </summary>
public enum ValueLinkAccessibility
{
    /// <summary>
    /// The getter of the value property and the link are public. The setter is as accessible as the linked member. This is the default.
    /// </summary>
    PublicGetter,

    /// <summary>
    /// The value property and the link are public.
    /// </summary>
    Public,

    /// <summary>
    /// The value property and the link are protected.
    /// </summary>
    Protected,

    /// <summary>
    /// The value property and the link are private.
    /// </summary>
    Private,

    /// <summary>
    /// The value property and the link are as accessible as the linked member.
    /// </summary>
    Inherit,
}

/// <summary>
/// Generates an owner class for a model, which keeps the objects in all chains that <see cref="LinkAttribute"/> declares.
/// </summary>
/// <remarks>
/// The model must be a <see langword="partial"/> class or record class, and so must the types that contain it. It can be generic, and can inherit from an ordinary class but not from another model.
/// Structs are not supported.<br/>
/// The generator adds the nested owner class <c>GoshujinClass</c>, the property <c>Goshujin</c> with the current owner of the object, and a link for each chain.<br/>
/// <c>owner.Add(obj)</c> or <c>obj.Goshujin = owner</c> adds an object to all chains, and <c>owner.Remove(obj)</c> or <c>obj.Goshujin = null</c> removes it from all chains.
/// An object has at most one owner. Isolation levels can replace these operations; see <see cref="IsolationLevel"/>.
/// </remarks>
/// <example>
/// <code>
/// var people = new Person.GoshujinClass();
/// var ada = new Person { Id = 1 };
/// people.Add(ada);
/// ada.AgeValue = 30; // Changes age, and moves Ada in AgeChain.
/// var found = people.IdChain.FindFirst(1);
/// people.Remove(ada);
///
/// [ValueLinkObject]
/// public partial class Person
/// {
///     [Link(Type = ChainType.Ordered, Primary = true)]
///     public int Id { get; set; }
///
///     [Link(Type = ChainType.Ordered, GenerateValue = true, Accessibility = ValueLinkAccessibility.Public)]
///     private int age;
/// }
/// </code>
/// </example>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, AllowMultiple = false, Inherited = true)]
public sealed class ValueLinkObjectAttribute : Attribute
{
    /// <summary>
    /// Gets or sets the name of the generated owner class. An empty string means <c>GoshujinClass</c>.
    /// </summary>
    public string GoshujinClassName { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the name of the generated property that contains the owner of an object. An empty string means <c>Goshujin</c>.
    /// </summary>
    public string GoshujinPropertyName { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the name of the event that <see cref="LinkAttribute.AutoNotify"/> raises, if the model declares the event itself. An empty string means <c>PropertyChanged</c>.
    /// </summary>
    public string PropertyChangedEventName { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets how the owner handles concurrent access. The default is <see cref="IsolationLevel.None"/>.
    /// </summary>
    public IsolationLevel Isolation { get; set; } = IsolationLevel.None;

    /// <summary>
    /// Gets or sets a value indicating whether the generated members of the model are hidden: the owner property is internal, and value properties and links are private unless <see cref="LinkAttribute.Accessibility"/> is set. The default is <see langword="false"/>.
    /// </summary>
    public bool Restricted { get; set; } = false;

    /// <summary>
    /// Gets or sets a value indicating whether the owner can be synchronized with <see cref="ValueLink.Integrality.Integrality{TGoshujin, TObject}"/>. The default is <see langword="false"/>.
    /// </summary>
    /// <remarks>
    /// The model needs <c>[TinyhandObject]</c>, a unique link with an unmanaged struct key, and the isolation level <see cref="IsolationLevel.None"/> or <see cref="IsolationLevel.Serializable"/>.
    /// </remarks>
    public bool Integrality { get; set; } = false;

    /// <summary>
    /// Initializes a new instance of the <see cref="ValueLinkObjectAttribute"/> class.
    /// </summary>
    public ValueLinkObjectAttribute()
    {
    }
}

/// <summary>
/// Adds a chain to the owner of the model, and a link to each object. Use it in a class with <see cref="ValueLinkObjectAttribute"/>.
/// </summary>
/// <remarks>
/// <b>Where to use it</b>: On a field or property, which provides the key for ordered and unordered chains, or on a constructor, for a chain without a key. Several attributes on one member create several chains.
/// A link on a constructor applies to every object, whichever constructor creates it.<br/>
/// <b>Names</b>: The generated members are <c>{Name}Chain</c> in the owner, and <c>{Name}Link</c> and <c>{Name}Value</c> in the model. The default <see cref="Name"/> is the name of the member with a capital first letter.<br/>
/// <b>Changing a key</b>: A chain does not notice a direct write to the member. Declare the member as a <see langword="partial"/> property, or set <see cref="GenerateValue"/> and change the value through <c>{Name}Value</c>.
/// Both update all chains of the member.<br/>
/// <b>Callbacks</b>: If the model has the methods <c>bool {Name}LinkPredicate()</c>, <c>void {Name}LinkAdded()</c>, or <c>void {Name}LinkRemoved()</c>, the generated code calls them before it adds an object to the chain,
/// after it added the object, and after the object left the chain together with its owner. The object is not added if the predicate returns <see langword="false"/>.
/// </remarks>
/// <example>
/// <code>
/// [ValueLinkObject]
/// public partial class Job
/// {
///     [Link(Type = ChainType.Unordered, Primary = true, Unique = true)] // IdChain: find a job by ID.
///     public int Id { get; private set; }
///
///     [Link(Type = ChainType.Ordered)] // PriorityChain: sorted by priority. Setting Priority moves the job.
///     public partial int Priority { get; set; }
///
///     [Link(Type = ChainType.QueueList, Name = "Waiting")] // WaitingChain: a queue of all jobs.
///     public Job(int id)
///     {
///         this.Id = id;
///     }
/// }
/// </code>
/// </example>
[AttributeUsage(AttributeTargets.Constructor | AttributeTargets.Property | AttributeTargets.Field, AllowMultiple = true, Inherited = true)]
public sealed class LinkAttribute : Attribute
{
    /// <summary>
    /// Gets or sets the type of the chain. The default is <see cref="ChainType.None"/>, which creates no chain.
    /// </summary>
    public ChainType Type { get; set; } = ChainType.None;

    /// <summary>
    /// Gets or sets a value indicating whether this chain contains every object of the owner. The default is <see langword="false"/>.
    /// </summary>
    /// <remarks>
    /// Set it on one link of the model. The owner uses this chain for <c>Count</c>, <c>foreach</c>, <c>ClearAll</c>, <c>GetArray</c>, and serialization. Do not remove objects from this chain only; remove them from the owner.
    /// </remarks>
    public bool Primary { get; set; } = false;

    /// <summary>
    /// Gets or sets a value indicating whether the key identifies an object. The default is <see langword="false"/>.
    /// </summary>
    /// <remarks>
    /// The isolation levels <see cref="IsolationLevel.ReadCommitted"/> and <see cref="IsolationLevel.RepeatableRead"/>, journaling, and synchronization need one unique link, which must be ordered or unordered.<br/>
    /// The chain itself does not reject duplicate keys: with the other isolation levels, call <c>ContainsKey</c> before you add an object.
    /// </remarks>
    public bool Unique { get; set; } = false;

    /// <summary>
    /// Gets or sets the prefix of the generated names: <c>{Name}Chain</c>, <c>{Name}Link</c>, and <c>{Name}Value</c>. The default is the name of the member with a capital first letter.
    /// </summary>
    /// <remarks>
    /// Required on a constructor without <see cref="TargetMember"/>, and on each additional link of a member. Do not set it in the first link of a <see langword="partial"/> property.
    /// Serialization saves chains by this name.
    /// </remarks>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets a value indicating whether an object is added to the chain when it gets an owner. The default is <see langword="true"/>.
    /// </summary>
    /// <remarks>
    /// With <see langword="false"/>, add the object with a method of the chain. Changing the value property also adds it. A <see cref="ChainType.SlidingList"/> chain is never filled automatically.
    /// </remarks>
    public bool AutoLink { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether the value property raises <c>PropertyChanged</c> when the value changes. The default is <see langword="false"/>.
    /// </summary>
    /// <remarks>
    /// Set <see cref="GenerateValue"/> as well, even for a <see langword="partial"/> property; otherwise, the generator reports the warning CLG022.<br/>
    /// The generator implements <see cref="System.ComponentModel.INotifyPropertyChanged"/> in the model, unless the model itself implements it.<br/>
    /// It does not work on a <see langword="partial"/> property with the <c>[Key]</c> attribute of Tinyhand. Use a field with <see cref="GenerateValue"/> instead.
    /// </remarks>
    public bool AutoNotify { get; set; } = false;

    /// <summary>
    /// Gets or sets the name of the field or property that provides the key. Only for a link on a constructor.
    /// </summary>
    public string TargetMember { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the name of an existing chain, such as <c>"IdChain"</c>, to which this link is added instead of creating a chain. One chain can then contain an object under several keys.
    /// </summary>
    /// <remarks>
    /// To change this link yourself, pass it to the method of the chain: <c>chain.Remove(obj, ref obj.OtherLink)</c>. The keys must have the same type. Not available for a model with <c>[TinyhandObject]</c>.
    /// </remarks>
    public string UnsafeTargetChain { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the accessibility of the value property and the link. The default is <see cref="ValueLinkAccessibility.PublicGetter"/>.
    /// </summary>
    /// <remarks>
    /// A <see langword="partial"/> property keeps its declared accessibility. The value property of a link without a chain (<see cref="ChainType.None"/>) is always public.
    /// </remarks>
    public ValueLinkAccessibility Accessibility { get; set; } = ValueLinkAccessibility.PublicGetter;

    /// <summary>
    /// Gets or sets a value indicating whether the property <c>{Name}Value</c> is generated, which changes the member and updates its chains. The default is <see langword="false"/>.
    /// </summary>
    /// <remarks>
    /// Set it in the first link of the member. Not needed for a <see langword="partial"/> property, whose generated setter does the same.
    /// </remarks>
    public bool GenerateValue { get; set; } = false;

    /// <summary>
    /// Initializes a new instance of the <see cref="LinkAttribute"/> class.
    /// </summary>
    public LinkAttribute()
    {
    }
}

/// <summary>
/// Sets options of the source generator for the whole project. Apply it to one class of the project.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, AllowMultiple = false, Inherited = true)]
public sealed class ValueLinkGeneratorOptionAttribute : Attribute
{
    /// <summary>
    /// Gets or sets a value indicating whether a debugger is attached to the generator. Reserved; it has no effect.
    /// </summary>
    public bool AttachDebugger { get; set; } = false;

    /// <summary>
    /// Gets or sets a value indicating whether the generated code is written to files instead of being compiled. The default is <see langword="false"/>.
    /// </summary>
    /// <remarks>
    /// For debugging the generator only: the project does not build with this option. The files are written to the folder <c>Generated</c> next to the source file with this attribute; if the folder does not exist, the option has no effect.<br/>
    /// To read the generated code, set the MSBuild property <c>EmitCompilerGeneratedFiles</c> to <c>true</c> instead.
    /// </remarks>
    public bool GenerateToFile { get; set; } = false;

    /// <summary>
    /// Gets or sets the namespace of the generated module initializer. The models keep their namespaces.
    /// </summary>
    public string? CustomNamespace { get; set; }

    /// <summary>
    /// Initializes a new instance of the <see cref="ValueLinkGeneratorOptionAttribute"/> class.
    /// </summary>
    public ValueLinkGeneratorOptionAttribute()
    {
    }
}
