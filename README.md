# ValueLink

![NuGet](https://img.shields.io/nuget/v/ValueLink) ![Build and Test](https://github.com/archi-Doc/ValueLink/workflows/Build%20and%20Test/badge.svg)

ValueLink is a C# source generator and collection library that keeps one set of objects in several collections at once. Put `[Link]` on the members of a class, and the generator writes an owner class with one collection per link: sorted, hashed, list, queue, stack, and more. When you change a value through its generated property, every collection that depends on the value is updated.

- **Many views of the same objects**: find a person by ID, list people by age, and keep them in a queue, without synchronizing separate collections by hand.
- **Cheap updates and removals**: each object stores its own position in the collections, so moving or removing it rarely needs a search.
- **Optional features**: change notifications, serialization with [Tinyhand](https://github.com/archi-Doc/Tinyhand), isolation levels for concurrent access, synchronization between computers, and NativeAOT.

This document and the API use the following terms:

| Term | Meaning |
| --- | --- |
| **Goshujin** | The owner of the objects ("master" in Japanese), generated as the nested class `GoshujinClass`. An object has at most one owner. |
| **Chain** | A collection in the owner, such as `people.AgeChain`. Each `[Link]` creates one chain. |
| **Link** | The position of an object in a chain. The object stores it, for example in `person.AgeLink`. |
| **Primary link** | The link whose chain contains every object of the owner. It provides `Count`, `foreach`, and the serialization order. |
| **Unique link** | The link whose key identifies an object. The keyed isolation levels, journaling, and synchronization need it. |

An introduction in Japanese is available [here](https://github.com/archi-Doc/ValueLink/blob/main/doc/README.jp.md). It uses property names of an earlier version; this document describes the current one.

## Contents

- [Requirements and installation](#requirements-and-installation)
- [Quick start](#quick-start)
- [Models and owners](#models-and-owners)
- [Chains](#chains)
- [Attributes](#attributes)
- [Notifications and link callbacks](#notifications-and-link-callbacks)
- [Serialization and journaling](#serialization-and-journaling)
- [Isolation](#isolation)
- [Synchronization (Integrality)](#synchronization-integrality)
- [NativeAOT](#nativeaot)
- [Common mistakes](#common-mistakes)
- [Diagnostics](#diagnostics)
- [Performance](#performance)
- [Build and tests](#build-and-tests)
- [License](#license)

## Requirements and installation

- .NET 11 SDK or later, and a target framework of `net11.0` or later
- C# 14 or later
- Visual Studio 2026 version 18.12 or later, if you use Visual Studio

```shell
dotnet add package ValueLink
```

The package contains the library and the source generator. Most types are in the `ValueLink` namespace; synchronization types are in `ValueLink.Integrality`.

## Quick start

```csharp
using System;
using ValueLink;

var people = new Person.GoshujinClass(); // The generated owner.
var ada = new Person(1, "Ada", 30);
people.Add(ada); // Adds Ada to IdChain and AgeChain.
people.Add(new Person(2, "Bea", 20));

Console.WriteLine(people.IdChain.FindFirst(1)?.Name); // Ada

ada.AgeValue = 18; // Changes age and moves Ada in AgeChain.
foreach (var person in people.AgeChain)
{
    Console.WriteLine($"{person.Name}: {person.AgeValue}");
}
// Ada: 18
// Bea: 20

people.Remove(ada); // Removes Ada from all chains.
Console.WriteLine(people.Count); // 1

[ValueLinkObject]
public partial class Person // A model must be partial.
{
    [Link(Type = ChainType.Ordered, Primary = true)]
    public int Id { get; private set; }

    public string Name { get; private set; }

    [Link(Type = ChainType.Ordered, GenerateValue = true, Accessibility = ValueLinkAccessibility.Public)]
    private int age;

    public Person(int id, string name, int age)
    {
        this.Id = id;
        this.Name = name;
        this.age = age;
    }
}
```

The generator adds these members to `Person` (simplified):

```csharp
public partial class Person
{
    public GoshujinClass? Goshujin { get; set; } // The owner, or null.

    public int AgeValue { get; set; } // Changes age and updates AgeChain.

    public OrderedChain<int, Person>.Link IdLink;

    public OrderedChain<int, Person>.Link AgeLink;

    public partial class GoshujinClass : IGoshujin<Person>, IEnumerable<Person>
    {
        public OrderedChain<int, Person> IdChain { get; }

        public OrderedChain<int, Person> AgeChain { get; }

        public int Count { get; } // The number of objects in the primary chain.

        public void Add(Person x); // The same as x.Goshujin = this.

        public bool Remove(Person x); // Returns false if this is not the owner of x.

        public void ClearAll(); // Removes all objects.

        public void ClearChains(); // Empties the chains, but does not change the owner of the objects.
    }
}
```

## Models and owners

### Declaring a model

- A model is a `partial` class or record class with `[ValueLinkObject]`. The types that contain it must also be `partial`. Structs are not supported; generic models are.
- A model can inherit from an ordinary class, but not from another model.
- `[Link]` on a field or property uses its value as the key of `Ordered`, `ReverseOrdered`, and `Unordered` chains. Add several `[Link]` attributes to one member to create several chains.
- `[Link]` on a constructor creates a chain without a key, such as a list or queue. It needs a `Name` and applies to every object, whichever constructor creates the object.
- The generated names are `{Name}Chain`, `{Name}Link`, and `{Name}Value`. The default `Name` is the member name with a capital first letter: `age` creates `AgeChain`. Give each additional link of a member its own `Name`.
- Set `Primary = true` on one link that contains every object. An owner without a primary link has no `Count`, `foreach`, or public `ClearAll`.
- To add your own members to the owner, declare `public partial class GoshujinClass` in the model.

### Adding and removing objects

| Call | Effect on the chains | Effect on `obj.Goshujin` |
| --- | --- | --- |
| `owner.Add(obj)`, `obj.Goshujin = owner` | Adds the object to all chains, except those with `AutoLink = false` | Set. The object first leaves its previous owner. |
| `owner.Remove(obj)`, `obj.Goshujin = null` | Removes the object from all chains | Cleared |
| `owner.ClearAll()` | Removes every object of the primary chain from all chains | Cleared |
| `owner.ClearChains()` | Empties all chains | Not changed |
| `owner.AgeChain.Remove(obj)`, `owner.AgeChain.Clear()` | Changes only `AgeChain` | Not changed |

- The methods of a chain accept only objects of the same owner. Other objects cause an `UnmatchedGoshujinException`.
- Adding an object to its current owner again does nothing. To return an object to a single chain, use the add method of that chain.
- An owner with a primary link supports collection initializers: `new Person.GoshujinClass { ada, bea }`.
- Every owner of the isolation levels `None` and `Serializable` implements `IGoshujin<T>`, which has `Add`, `Remove`, `ClearAll`, and `ClearChains`, for generic code.

### Changing values

A chain does not notice a direct write to a linked field or an ordinary property. Change the value through a property that updates the chains:

| Declaration | Property to change |
| --- | --- |
| `[Link(Type = ChainType.Ordered)] public partial int Id { get; set; }` | `Id`. The generator implements the partial property. |
| `[Link(Type = ChainType.Ordered, GenerateValue = true)] private int age;` | `AgeValue`. The setter is as accessible as the field; see [`Accessibility`](#link). |
| `[Link(Type = ChainType.Ordered)] public int Id { get; private set; }` | None. Set the value only while the object has no owner. |

- Setting an equal value does nothing.
- Setting a different value updates every chain of the member, even with `AutoLink = false`. In a chain without a key, the object moves to the end.
- On a partial property, do not set `Name` in the first `[Link]`. The generated property would get this name, and the code would not compile.

## Chains

### Choosing a chain

| `ChainType` | Class | Purpose | Cost of add, remove, and find |
| --- | --- | --- | --- |
| `Ordered` | `OrderedChain<TKey, T>` | Sorted enumeration, search, and ranges by key | O(log n) |
| `ReverseOrdered` | `OrderedChain<TKey, T>` | The same, from the largest key to the smallest | O(log n) |
| `Unordered` | `UnorderedChain<TKey, T>` | Search by key, without an order | O(1) expected |
| `List` | `ListChain<T>` | Access by index. Removal and insertion do not keep the order. | O(1) |
| `LinkedList` | `LinkedListChain<T>` | An order that you control, such as recently used objects | O(1) |
| `QueueList` | `QueueListChain<T>` | First in, first out. Any object can be removed. | O(1) |
| `StackList` | `StackListChain<T>` | Last in, first out. Any object can be removed. | O(1) |
| `Observable` | `ObservableChain<T>` | Data binding through `INotifyCollectionChanged`. Keeps the order. | Append and index: O(1), others: O(n) |
| `SlidingList` | `SlidingListChain<T>` | A window with a limited capacity, accessed by position | O(1) |
| `None` | | No chain. Use it only for a value property or notifications. | |

### Operations

Every chain has `Count`, `Remove(obj)`, and `Clear()`, and supports `foreach` and LINQ. `obj.AgeLink.IsLinked` shows whether an object is in a chain.

| Class | Add | Read | Take or edit |
| --- | --- | --- | --- |
| `OrderedChain` | `Add(key, obj)` | `FindFirst(key)`, `chain[key]`, `TryGetValue`, `ContainsKey`, `Enumerate(key)`, `Keys`, `Objects`, `KeyObjectPairs`, `First`, `Last`, `GetLowerBound(key)`, `GetUpperBound(key)`, `GetRange(lower, upper)`, `Link.Previous`, `Link.Next` | |
| `UnorderedChain` | `Add(key, obj)` | `FindFirst(key)`, `chain[key]`, `TryGetValue`, `ContainsKey`, `Enumerate(key)`, `Keys`, `Objects`, `KeyObjectPairs` | |
| `ListChain` | `Add`, `Insert(index, obj)` | `chain[index]`, `IndexOf`, `Contains`, `Link.Index` | `chain[index] = obj`, `RemoveAt(index)` |
| `LinkedListChain` | `AddFirst`, `AddLast`, `TryAddFirst`, `TryAddLast` | `First`, `Last`, `Link.Previous`, `Link.Next` | |
| `QueueListChain` | `Enqueue`, `TryEnqueue` | `Peek`, `TryPeek`, `Link.Previous`, `Link.Next` | `Dequeue`, `TryDequeue` |
| `StackListChain` | `Push`, `TryPush` | `Peek`, `TryPeek`, `Link.Previous`, `Link.Next` | `Pop`, `TryPop` |
| `ObservableChain` | `Add`, `Insert(index, obj)` | `chain[index]`, `IndexOf`, `Contains` | `chain[index] = obj`, `RemoveAt(index)`, `Move(oldIndex, newIndex)` |
| `SlidingListChain` | `Add`, `TrySet(position, obj)` | `GetOrDefault(position)`, `First`, `StartPosition`, `EndPosition`, `Link.Position` | `Resize(capacity)` |

```csharp
using System;
using ValueLink;

var jobs = new Job.GoshujinClass { new Job(1, 30), new Job(2, 10), new Job(3, 20), new Job(4, 20) };

// A sorted chain: the smallest key, all objects with a key, and a range of keys.
Console.WriteLine(jobs.PriorityChain.First?.Id); // 2
foreach (var job in jobs.PriorityChain.Enumerate(20))
{
    Console.WriteLine(job.Id);
}
// 3
// 4

var (lower, upper) = jobs.PriorityChain.GetRange(15, 30); // Includes both ends.
for (var job = lower; job is not null; job = job == upper ? null : job.PriorityLink.Next)
{
    Console.WriteLine($"{job.Id}: {job.Priority}");
}
// 3: 20
// 4: 20
// 1: 30

// A queue of the same objects.
var next = jobs.WaitingChain.Dequeue(); // The job leaves the queue, but stays in the other chains.
Console.WriteLine($"{next.Id}, {jobs.WaitingChain.Count}, {jobs.Count}"); // 1, 3, 4
jobs.WaitingChain.Enqueue(next); // Returns the job to the end of the queue.
jobs.Remove(next); // Removes the job from all chains.

[ValueLinkObject]
public partial class Job
{
    public int Id { get; }

    [Link(Type = ChainType.Ordered)]
    public partial int Priority { get; set; }

    [Link(Type = ChainType.List, Name = "All", Primary = true)]
    [Link(Type = ChainType.QueueList, Name = "Waiting")]
    public Job(int id, int priority)
    {
        this.Id = id;
        this.Priority = priority;
    }
}
```

- An add method moves an object that is already in the chain: to the new key, or to the end. The `Try` versions return `false` instead.
- `FindFirst`, `chain[key]`, `First`, `Last`, and the bounds return `null` if there is no such object. `Peek`, `Pop`, and `Dequeue` throw an `InvalidOperationException` if the chain is empty.
- Keyed chains accept duplicate keys and `null` keys. For duplicate keys, `FindFirst` returns the object that was added first in an ordered chain, and an arbitrary one in an unordered chain.
- `GetLowerBound(key)` returns the first object at or after the key, and `GetUpperBound(key)` the last object at or before it. In a `ReverseOrdered` chain, pass the larger key first to `GetRange`.
- Keys are compared with `Comparer<TKey>.Default` or `EqualityComparer<TKey>.Default`. The order of `string` keys therefore depends on the current culture. For another order, use a key type with its own `IComparable<T>`.
- `ListChain` moves the last object into the gap of a removed object. `Insert` moves the object at the index to the end.
- A stack is enumerated from bottom to top, and a queue in the order of removal.

### Sliding window

A `SlidingList` chain has no capacity until you call `Resize`, and objects are never added automatically.

```csharp
using System;
using ValueLink;

var packets = new Packet.GoshujinClass();
packets.WindowChain.Resize(2); // The capacity is 0 at first.
var a = new Packet { Goshujin = packets };
var b = new Packet { Goshujin = packets };
var c = new Packet { Goshujin = packets };

Console.WriteLine(packets.WindowChain.Add(a)); // True
Console.WriteLine(packets.WindowChain.Add(b)); // True
Console.WriteLine(packets.WindowChain.Add(c)); // False (the window is full)
Console.WriteLine(b.WindowLink.Position); // 1

packets.WindowChain.Remove(a); // The window slides to the next object.
Console.WriteLine(packets.WindowChain.StartPosition); // 1
Console.WriteLine(packets.WindowChain.GetOrDefault(1) == b); // True

[ValueLinkObject]
public partial class Packet
{
    [Link(Type = ChainType.SlidingList, Name = "Window")]
    public Packet()
    {
    }
}
```

- `Add` returns `false` if the window is full or already contains the object. `TrySet(position, obj)` puts an object at a position and unlinks the object that was there.
- Removing the first object slides the window. Removing another object leaves a hole: `GetOrDefault` returns `null` there, and `UsedSlotCount` counts it, but `Count` does not.
- `EndPosition` is the next position that `Add` uses. Positions return to 0 after `int.MaxValue`.
- `Resize` returns `false` if the new capacity is smaller than `UsedSlotCount`.

## Attributes

### `ValueLinkObject`

| Option | Default | Description |
| --- | --- | --- |
| `Isolation` | `None` | How the owner handles concurrent access. See [Isolation](#isolation). |
| `Integrality` | `false` | Generates the code for [synchronization](#synchronization-integrality). |
| `Restricted` | `false` | Hides the generated members: `Goshujin` becomes internal, and links are private by default. |
| `GoshujinClassName` | `"GoshujinClass"` | Name of the generated owner class |
| `GoshujinPropertyName` | `"Goshujin"` | Name of the generated owner property |
| `PropertyChangedEventName` | `"PropertyChanged"` | Name of the event that `AutoNotify` raises, if the model declares the event itself |

### `Link`

| Option | Default | Description |
| --- | --- | --- |
| `Type` | `None` | The [type of the chain](#choosing-a-chain) |
| `Name` | Member name | Prefix of the generated names. Required on a constructor without `TargetMember`. |
| `Primary` | `false` | Marks the chain that contains every object |
| `Unique` | `false` | Marks the key that identifies an object. The chain itself still accepts duplicate keys. |
| `GenerateValue` | `false` | Generates the property `{Name}Value`, which updates the chains. Not needed for a partial property. |
| `Accessibility` | `PublicGetter` | Accessibility of the value property and the link |
| `AutoLink` | `true` | Adds an object to the chain when it gets an owner |
| `AutoNotify` | `false` | Raises `PropertyChanged` when the value property changes. Set `GenerateValue = true` as well. |
| `TargetMember` | None | On a constructor: the name of the member that provides the key |
| `UnsafeTargetChain` | None | Adds a second link to the existing chain with this name, instead of creating a chain |

- `Accessibility` can be `PublicGetter` (public getter and link; the setter is as accessible as the member), `Public`, `Protected`, `Private`, or `Inherit` (the same as the member). A partial property keeps its declared accessors.
- If a member has several links, the value property follows the options of the first one.
- `UnsafeTargetChain` puts one object into a chain under two keys. Pass the second link explicitly to change it: `chain.Remove(obj, ref obj.OtherLink)`. It is not available for `[TinyhandObject]` models. See [TargetChainTest](https://github.com/archi-Doc/ValueLink/blob/main/xUnitTest/Tests/TargetChainTest.cs).

### `ValueLinkGeneratorOption`

Apply it to one class of the project.

- `CustomNamespace` changes the namespace of the generated module initializer. The models keep their namespaces.
- `GenerateToFile` is for debugging the generator. It writes the generated code to the folder `Generated` next to the source file, if the folder exists, instead of compiling it, so the project does not build.
- `AttachDebugger` has no effect.

To read the generated code, set the MSBuild property `EmitCompilerGeneratedFiles` to `true`. The compiler then writes the files to `obj/{Configuration}/{TargetFramework}/generated`.

## Notifications and link callbacks

`AutoNotify = true` implements `INotifyPropertyChanged` in the model and raises `PropertyChanged` when the value property changes. Three optional methods, found by name, control a link: `{Name}LinkPredicate`, `{Name}LinkAdded`, and `{Name}LinkRemoved`.

```csharp
using System;
using ValueLink;

var members = new Member.GoshujinClass();
var member = new Member();
members.Add(member);
member.PropertyChanged += (_, e) => Console.WriteLine(e.PropertyName);

member.Age = 20; // Age
Console.WriteLine(members.AdultChain.Count); // 1
member.Age = 10; // Age
Console.WriteLine(members.AdultChain.Count); // 0

[ValueLinkObject]
public partial class Member
{
    [Link(Type = ChainType.Ordered, Primary = true, AutoNotify = true, GenerateValue = true)]
    [Link(Type = ChainType.Ordered, Name = "Adult")] // Contains only adults.
    public partial int Age { get; set; }

    private bool AdultLinkPredicate()
    {
        if (this.Age < 18)
        {
            this.Goshujin?.AdultChain.Remove(this); // Returning false does not remove a linked object.
            return false;
        }

        return true;
    }
}
```

| Method | When it is called |
| --- | --- |
| `bool {Name}LinkPredicate()` | Before the generated code adds the object to the chain: when the object gets an owner, and when its value changes. Return `false` to skip the addition. |
| `void {Name}LinkAdded()` | After such an addition |
| `void {Name}LinkRemoved()` | After the object left the chain because it left the owner |

- The event contains the name of the value property: `Age` above, but `AgeValue` for a field `age`.
- The link methods have no parameters, and can be private. Methods of the chains do not call them.
- A value change calls them even if the object has no owner.
- With `RepeatableRead`, they are called when a record enters or leaves an owner, but not when `Commit` changes a key.
- `AutoNotify` does not work on a partial property with `[Key]`, because Tinyhand implements that property. Use a field with `GenerateValue = true` instead.
- If the model implements `INotifyPropertyChanged` itself, its event is used. Otherwise, the generator adds the event and the helper `SetProperty(ref field, value)` for your other properties.
- `ObservableChain<T>` reports changes of the collection. Cast it to `INotifyCollectionChanged` to subscribe. Events are raised on the thread that changes the chain.

## Serialization and journaling

Add the attributes of [Tinyhand](https://github.com/archi-Doc/Tinyhand) to serialize an owner with all its objects and chains.

```csharp
using System;
using Tinyhand;
using ValueLink;

var items = new StoredItem.GoshujinClass { new StoredItem { Id = 1, Name = "Ada" } };
byte[] bytes = TinyhandSerializer.Serialize(items);

var restored = TinyhandSerializer.Deserialize<StoredItem.GoshujinClass>(bytes)!;
Console.WriteLine(restored.IdChain.FindFirst(1)?.Name); // Ada

[TinyhandObject]
[ValueLinkObject]
public partial class StoredItem
{
    [Key(0)]
    [Link(Type = ChainType.Ordered, Primary = true)]
    public int Id { get; set; }

    [Key(1)]
    public string Name { get; set; } = string.Empty;
}
```

- Only the objects in the primary chain are saved, together with the contents and the order of each chain.
- Chains are saved by name. When the data does not contain a chain, for example a new or renamed one, the chain gets all objects, unless `AutoLink = false`.
- `SlidingList` chains are not saved. Call `Resize` and add the objects again after deserialization.
- To use an owner as a member of another `[TinyhandObject]`, let Tinyhand know the generated type: declare `[TinyhandObject(External = true)] public partial class GoshujinClass;` in the model.

`[TinyhandObject(Structural = true)]` also records changes in a journal. It needs a primary and a unique link, and an `IStructuralRoot` that stores the journal, such as [CrystalData](https://github.com/archi-Doc/CrystalData). ValueLink itself does not save anything. See [JournalTest](https://github.com/archi-Doc/ValueLink/blob/main/xUnitTest/Tests/JournalTest.cs).

## Isolation

| `Isolation` | Use it when | How it works |
| --- | --- | --- |
| `None` | One thread uses the owner, or you have your own lock | No synchronization |
| `Serializable` | Several threads share the owner | You take one lock for all reads and writes |
| `RepeatableRead` | Readers need objects that never change under them | A writer edits a copy of a record and publishes it |
| `ReadCommitted` | Objects stand for data that is loaded on demand, such as files | An adapter in each object loads and locks the data |

| | `None` | `Serializable` | `RepeatableRead` | `ReadCommitted` |
| --- | --- | --- | --- | --- |
| Model | Class or record | Class or record | Record with a parameterless constructor | Class that implements `IDataLocker<TData>` |
| Unique link | Optional | Optional | Required | Required |
| Type of `owner.LockObject` | None | `Arc.Threading.SemaphoreLock` | `System.Threading.Lock` | `System.Threading.Lock` |
| Add | `owner.Add(obj)` | `owner.Add(obj)` in the lock | `owner.Add(record)`, `owner.TryLock(key, GetOrCreate)` | `owner.TryLock(key, GetOrCreate)` |
| Read | Any | Any, in the lock | `owner.TryGet(key)` | `owner.TryGet(key)` |
| Change | Value property | Value property in the lock | `owner.TryLock(key)`, `Commit()` | `owner.TryLock(key, GetOnly)` |
| Remove | `owner.Remove(obj)` | `owner.Remove(obj)` in the lock | `owner.Remove(record)`, `writer.Delete()` | `owner.Delete(key)` |

- With every level except `None`, use the chains, `Count`, and `foreach` only in the lock: `using (owner.LockObject.EnterScope())`. `owner.GetArray()` takes the lock and returns a copy of the primary chain.
- `ValueLinkSettings.LockTimeout` is the timeout for the methods without a timeout parameter, except the synchronous `TryLock`. It applies to the whole process, and the default is 1 second.

`AcquisitionMode` controls what `TryLock` does:

| Mode | The key exists | The key does not exist |
| --- | --- | --- |
| `GetOnly` | Gets the object | Fails |
| `GetOrCreate` | Gets the object | Creates an object |
| `CreateOnly` | Fails | Creates an object |
| `GetOnlyIgnoreState` | Like `GetOnly`, but also locks data with the flag `DataControlState.NotLockable`, if the adapter supports it | Fails |

### Serializable

```csharp
using System;
using System.Threading.Tasks;
using ValueLink;

var orders = new Order.GoshujinClass();
await Parallel.ForAsync(0, 100, async (id, cancellationToken) =>
{
    using (await orders.LockObject.EnterScopeAsync()) // EnterScope() in synchronous code.
    {
        orders.Add(new Order { Id = id });
    }
});

using (orders.LockObject.EnterScope())
{
    Console.WriteLine(orders.IdChain.Last?.Id); // 99
}

Console.WriteLine(orders.GetArray().Length); // 100

[ValueLinkObject(Isolation = IsolationLevel.Serializable)]
public partial class Order
{
    [Link(Type = ChainType.Ordered, Primary = true)]
    public int Id { get; set; }
}
```

- `Add`, `Remove`, value properties, and chains do not take the lock; take it around them.
- `GetArray`, serialization of the owner, and synchronization take the lock themselves. The lock is not reentrant, so calling them in the lock causes a deadlock.
- `SemaphoreLock` does not work with the `lock` statement.

### RepeatableRead

```csharp
using System;
using ValueLink;

var accounts = new Account.GoshujinClass();
using (var writer = accounts.TryLock(1, AcquisitionMode.GetOrCreate))
{
    if (writer is not null)
    {
        writer.Balance = 100;
        writer.Commit();
    }
}

var before = accounts.TryGet(1)!;
using (var writer = await accounts.TryLockAsync(1))
{
    if (writer is not null)
    {
        writer.Balance += 50;
        Account? after = writer.Commit(); // Publishes a new record.
        Console.WriteLine($"{before.Balance}, {after?.Balance}"); // 100, 150
    }
}

[ValueLinkObject(Isolation = IsolationLevel.RepeatableRead)]
public partial record Account
{
    [Link(Type = ChainType.Unordered, Primary = true, Unique = true)]
    public int Id { get; private set; }

    public int Balance { get; private set; }
}
```

- All changes go through a writer. It has a property for each writable member of the record: a field `id` becomes `writer.Id`. The record itself has no value properties, its links are private, and its `Goshujin` is read-only.
- Use private setters in the record, as above, so that nobody changes a published record by accident.
- One writer at a time can edit a record. `TryLock` waits until the record is free. `TryLockAsync` returns `null` after the timeout, and throws an `OperationCanceledException` if it is canceled. Both return `null` if the mode does not allow the operation.
- `Commit()` returns the published record, or `null` if it cannot publish, for example because another record has the unique key. After `null`, the changes are kept: correct them and commit again, or discard them with `Rollback()`.
- You can use the writer for several commits. `Dispose()` discards changes that are not committed.
- `Delete()` followed by `Commit()` deletes the record. `writer.Goshujin = other` followed by `Commit()` moves it to another owner.
- `owner.Add(record)` publishes and returns a copy, or returns `null` if the key exists. Continue with the returned record, not with the argument. `owner.Remove(record)` needs the current version of the record, and otherwise returns `null`.
- Older records stay readable, but their `State` is `Obsolete`, and `record.TryLock()` returns `null`. Call `owner.TryLock(key)` to edit the current record.
- A record that `TryLock` creates is visible to other threads before the first commit. Its `State` is `Created`.
- Copies are shallow, so all versions of a record share its lists and other objects. Replace such a member instead of changing it: `writer.Tags = [.. writer.Tags, "new"]`.

### ReadCommitted

Each object is an adapter for data of the type `TData`. [CrystalData](https://github.com/archi-Doc/CrystalData) has such an adapter for files: derive the model from `StoragePoint<TData>`. The next example is a minimal adapter that keeps the data in memory.

```csharp
using System;
using System.Threading;
using System.Threading.Tasks;
using Arc.Threading;
using Tinyhand;
using ValueLink;

var notes = new NotePoint.GoshujinClass();
using (var scope = await notes.TryLock(1, AcquisitionMode.GetOrCreate))
{
    Console.WriteLine(scope.Result); // Created
    if (scope.IsValid)
    {// The data is locked until the scope is disposed.
        scope.Data.Text = "Hello";
    }
}

Console.WriteLine((await notes.TryGet(1))?.Text); // Hello
Console.WriteLine(await notes.Delete(1)); // Deleted

public class Note
{
    public string Text { get; set; } = string.Empty;
}

[ValueLinkObject(Isolation = IsolationLevel.ReadCommitted)]
public partial class NotePoint : IDataLocker<Note>, IDataUnlocker, IStructuralObject
{
    private readonly SemaphoreLock semaphore = new();
    private byte protectionState;
    private Note? note;

    [Link(Type = ChainType.Unordered, Primary = true, Unique = true)]
    public int Id { get; private set; }

    public IStructuralRoot? StructuralRoot { get; set; }

    public IStructuralObject? StructuralParent { get; set; }

    public int StructuralKey { get; set; }

    public ref byte GetProtectionStateRef() => ref this.protectionState;

    public ValueTask<Note?> TryGet(TimeSpan timeout, CancellationToken cancellationToken) => new(this.note);

    public async ValueTask<DataScope<Note>> TryLock(AcquisitionMode mode, TimeSpan timeout, CancellationToken cancellationToken, Func<IStructuralObject, Note>? factory)
    {
        if (!await this.semaphore.EnterAsync(timeout, cancellationToken))
        {
            return new(DataScopeResult.Timeout);
        }

        if (!ObjectProtectionStateHelper.TryProtect(ref this.protectionState))
        {// Already deleted.
            this.semaphore.Exit();
            return new(DataScopeResult.Obsolete);
        }

        var result = this.note is null ? DataScopeResult.Created : DataScopeResult.Retrieved;
        this.note ??= factory?.Invoke(this) ?? new();
        return new(result, this.note, this, this);
    }

    public void Unlock()
    {// Called when the scope is disposed.
        ObjectProtectionStateHelper.Unprotect(ref this.protectionState);
        this.semaphore.Exit();
    }

    public bool UnlockAndDelete()
    {// Called by DataScope.UnlockAndDelete(), which then deletes this object.
        this.Unlock();
        return true;
    }

    public Task DeletePoint(DateTime forceDeleteAfter, bool writeJournal)
    {
        this.note = null;
        return Task.CompletedTask;
    }

    public DataControlState GetControlState() => DataControlState.None;

    public void SetControlState(DataControlState state)
    {
    }
}
```

- `TryLock` always returns a `DataScope<TData>`. Check `IsValid` before you use `Data`. `Result` gives the reason for a failure, such as `NotFound`, `AlreadyExists`, or `Timeout`.
- Dispose the scope to release the data. `DataScope<TData>` is a mutable struct: do not copy it.
- `TryGet` returns the data without keeping it locked, or `null` if the key does not exist.
- The owner has no `Add`, `Remove`, or `foreach`. To visit all objects, use `notes.GetArray()` or `notes.ForEach(action)`.
- `Delete(key)` waits while the data is locked. Pass a UTC time as `forceDeleteAfter` to limit the wait. `scope.UnlockAndDelete()` releases the data and deletes the object.
- The owner passes the timeout, the cancellation token, and the factory to the adapter, which decides how to use them.

## Synchronization (Integrality)

`Integrality<TGoshujin, TObject>` makes a local owner equal to a source owner, usually on another computer. It compares hashes and transfers only the objects that differ. The model needs `Integrality = true`, `[TinyhandObject]`, a unique link with an unmanaged struct key such as `int` or `Guid`, and the isolation level `None` or `Serializable`.

```csharp
using System;
using System.Threading.Tasks;
using Tinyhand;
using ValueLink;
using ValueLink.Integrality;

var source = new SyncItem.GoshujinClass { new SyncItem { Id = 1, Name = "Ada" }, new SyncItem { Id = 2, Name = "Bea" } };
var target = new SyncItem.GoshujinClass { new SyncItem { Id = 3, Name = "Old" } };
var engine = new Integrality<SyncItem.GoshujinClass, SyncItem>
{
    MaxItems = 1_000,
    RemoveIfItemNotFound = true,
};

// The delegate sends a request to the source and returns its response.
// In an application, send the request over the network and call Differentiate on the other side.
var result = await engine.Integrate(target, (request, cancellationToken) =>
    Task.FromResult(engine.Differentiate(source, request)));

Console.WriteLine($"{result.Result}, {result.IntegratedCount}"); // Success, 2
Console.WriteLine(string.Join(", ", target.IdChain.Keys)); // 1, 2

[TinyhandObject]
[ValueLinkObject(Integrality = true)]
public partial class SyncItem
{
    [Key(0)]
    [Link(Type = ChainType.Ordered, Primary = true, Unique = true)]
    public int Id { get; set; }

    [Key(1)]
    public string Name { get; set; } = string.Empty;
}
```

| Member | Description |
| --- | --- |
| `MaxItems` | The maximum number of objects that the source reports and the local owner accepts |
| `RemoveIfItemNotFound` | Removes the local objects that the source did not report |
| `MaxIterationCount` | The maximum number of object requests in one run. The default is 3. |
| `MaxResponseLength` | The maximum size of a response with objects, in bytes. The default is about 4 MiB. |
| `Validate(owner, newItem, oldItem)` | Override it to accept or reject each received object |
| `Trim(owner, integratedCount)` | Override it to remove objects after a run |
| `IntegrateObject(owner, obj)` | Adds or replaces a single object that you received in another way |

- The result is `Success` if both owners have the same hash, and `Incomplete` if differences remain; you can run it again. `InvalidData` means a broken packet. An unsuccessful run can still have changed some objects.
- Use an `Ordered` chain for the unique link. The hash depends on the order of the unique chain, so equal contents in an `Unordered` chain can give `Incomplete`.
- Set `MaxItems` to at least the number of objects in the source. Otherwise, `RemoveIfItemNotFound` also removes local objects that the source has but did not report.
- Hashes are cached. Value properties reset them. After another change, such as `item.Name = "New"`, call `((IIntegralityObject)item).ClearIntegralityHash()`.
- The request buffer is valid until the delegate completes. The response buffer then belongs to the engine. If you call `Differentiate` elsewhere, for example in a server, call `Return()` on its result after you have sent it.
- Exceptions and cancellation in the delegate propagate to the caller.
- A changed object is replaced by a new instance; the old instance loses its owner.
- Do not run two integrations of the same owner at the same time.

## NativeAOT

ValueLink supports trimming and NativeAOT. The generated code registers the Tinyhand formatters statically, without runtime reflection.

- The compiler must see each closed generic type. If only an external generic method uses it, register it: `[assembly: TinyhandRegister(typeof(MyModel<int>))]`.
- If a private type is used as a type argument, the types that contain it must be `partial`.

This repository has a smoke test. It needs the [NativeAOT prerequisites](https://learn.microsoft.com/en-us/dotnet/core/deploying/native-aot/), and CI runs it on Windows and Linux:

```powershell
dotnet publish NativeAotTest/NativeAotTest.csproj -c Release -r win-x64 -o artifacts/native-aot/publish
./artifacts/native-aot/publish/NativeAotTest.exe
```

## Common mistakes

| Mistake | Result | Correct way |
| --- | --- | --- |
| Writing directly to a linked field or an ordinary linked property | The object stays under its old key | Use the value property or a partial property |
| Changing a chain or its owner in a `foreach` over it | `InvalidOperationException`; `ListChain` does not detect it and gives wrong results | Enumerate a copy: `chain.ToArray()` |
| Expecting `Unique = true` to reject duplicate keys | Owners with `None` and `Serializable` accept them | Check `ContainsKey(key)` before `Add` |
| Using `chain.Remove(obj)`, `Dequeue()`, or `chain.Clear()` to delete objects | They stay in the other chains and keep their owner | Call `owner.Remove(obj)` |
| Copying a linked record with `with` and using the copy | The copy shares the links of the original and damages the chains | Create a new object, or use `RepeatableRead` |
| Comparing linked records with `==` | The generated members are compared as well | Implement `Equals` and `GetHashCode` in the record |
| Using an owner with `None` from several threads | Chains are damaged | Select an [isolation level](#isolation), or use your own lock |

## Diagnostics

| ID | Cause and solution |
| --- | --- |
| CLG001, CLG002 | Make the model and the types that contain it `partial`. |
| CLG003 | An argument of an attribute has the wrong type. |
| CLG004 | A generated name already exists. Set `Name`, `GoshujinClassName`, or `GoshujinPropertyName`. |
| CLG005 | A value property needs a writable member, not a `readonly`, getter-only, or `init` member. |
| CLG008, CLG009 | The chain type or `AutoNotify` needs a member. Set `TargetMember` on a constructor. |
| CLG010 | Set `Name` on the constructor link. |
| CLG011 (warning) | Implement `INotifyPropertyChanged` in the model itself, not in its base class. |
| CLG012 (warning), CLG013, CLG014 | A chain name is too long, used twice, or contains a null character. |
| CLG015 (warning) | Set `Primary = true` on the link that contains every object. |
| CLG016 (warning) | Add `[Key]` or `[MemberNameAsKey]` to the linked member to serialize it. |
| CLG017 | A model cannot inherit from another model. |
| CLG018, CLG019, CLG021 | `TargetMember` is only for constructors, and needs the name of an accessible member that is not `init`. |
| CLG022 (warning) | Set `GenerateValue = true` together with `AutoNotify`. |
| CLG023, CLG035 | `Structural = true` needs a unique link and a primary link. |
| CLG024, CLG026, CLG027 | `RepeatableRead` needs a record class, a parameterless constructor, and a unique link. |
| CLG025 | `WriterClass`, `writerSemaphore`, and `TryLockAsync` are reserved names in a `RepeatableRead` model. |
| CLG028 | `Unique` is only for `Ordered`, `ReverseOrdered`, and `Unordered` chains. |
| CLG029, CLG030, CLG038 | `UnsafeTargetChain` needs an existing chain with the same key type, in a model without `[TinyhandObject]`. |
| CLG031, CLG032, CLG033 | `Integrality` needs a unique link with an unmanaged struct key, the level `None` or `Serializable`, and `[TinyhandObject]`. |
| CLG034 | A `ReadCommitted` model must implement `IDataLocker<TData>`. |
| CLG036, CLG037 | Make the types that contain a private type argument `partial`, or avoid endless generic recursion. |

## Performance

- Each chain costs memory in every object, and time for every addition and value change. Create only the chains that you use.
- `foreach` over a chain, `Enumerate(key)`, `Keys`, and `Objects` does not allocate. `foreach` over the owner, LINQ, and `KeyObjectPairs` allocate an enumerator.
- Ordered, linked list, queue, and stack chains allocate a node for each added object. The other chains allocate only when they grow.
- A `RepeatableRead` writer copies the record at the first change. Reading and unchanged values do not copy it.

Measure your own workload with a Release build. The repository contains benchmarks:

```shell
dotnet run --project Benchmark/Benchmark.csproj -c Release -- --filter "*ChainMaintenanceBenchmark*"
```

## Build and tests

```shell
dotnet build ValueLink.slnx -c Release
dotnet test --solution ValueLink.slnx -c Release
```

The tests use xUnit v3 on Microsoft.Testing.Platform. The [test guide](https://github.com/archi-Doc/ValueLink/blob/main/xUnitTest/README.md) lists the tested contracts.

| Project | Content |
| --- | --- |
| `ValueLink` | Attributes, chains, isolation, and synchronization |
| `ValueLinkGenerator` | Source generator |
| `xUnitTest`, `NativeAotTest`, `NativeAotModels` | Tests, and their NativeAOT version |
| `QuickStart`, `Playground`, `Benchmark` | Examples, experiments, and benchmarks |

## License

ValueLink is released under the [MIT license](https://github.com/archi-Doc/ValueLink/blob/main/LICENSE).
