# ValueLink

![NuGet](https://img.shields.io/nuget/v/ValueLink) ![Build and Test](https://github.com/archi-Doc/ValueLink/workflows/Build%20and%20Test/badge.svg)

ValueLinkは、1組のオブジェクトを複数のコレクションで同時に管理する、C#のソースジェネレーター兼コレクションライブラリーです。クラスのメンバーに`[Link]`を付けると、リンクごとに1つのコレクションを持つオーナークラスが生成されます。コレクションには、ソート済み、ハッシュ、リスト、キュー、スタックなどの種類があります。生成されたプロパティで値を変更すると、その値を使うすべてのコレクションが更新されます。

- **同じオブジェクトを複数の方法で管理**：人をIDで検索し、年齢順に並べ、キューにも入れておく、といったことができます。別々のコレクションの内容を、自分でそろえる必要はありません。
- **更新と削除が高速**：各オブジェクトが、コレクションの中での自分の位置を保持しています。そのため、移動や削除のときに検索はほとんど必要ありません。
- **必要に応じて使える機能**：変更通知、[Tinyhand](https://github.com/archi-Doc/Tinyhand)によるシリアライズ、並行アクセスのための分離レベル、コンピューター間の同期、NativeAOTに対応しています。

この文書とAPIでは、次の用語を使います。

| 用語 | 意味 |
| --- | --- |
| **Goshujin** | オブジェクトの所有者（ご主人様）。入れ子クラス`GoshujinClass`として生成されます。この文書では「オーナー」と呼びます。1つのオブジェクトが持てるオーナーは、1つまでです。 |
| **チェーン** | `people.AgeChain`のような、オーナーが持つコレクション。`[Link]`ごとに1つ作られます。 |
| **リンク** | チェーンの中でのオブジェクトの位置。`person.AgeLink`のように、オブジェクト自身が保持します。 |
| **プライマリリンク** | オーナーのすべてのオブジェクトを含むチェーンのリンク。`Count`、`foreach`、シリアライズの順序は、このチェーンに従います。 |
| **ユニークリンク** | オブジェクトを特定するキーを持つリンク。キーを使う分離レベル、ジャーナル、同期に必要です。 |

この文書は、[英語版README](https://github.com/archi-Doc/ValueLink/blob/main/README.md)の日本語訳です。

## 目次

- [必要な環境とインストール](#必要な環境とインストール)
- [クイックスタート](#クイックスタート)
- [モデルとオーナー](#モデルとオーナー)
- [チェーン](#チェーン)
- [属性](#属性)
- [変更通知とリンクのコールバック](#変更通知とリンクのコールバック)
- [シリアライズとジャーナル](#シリアライズとジャーナル)
- [分離レベル](#分離レベル)
- [同期 (Integrality)](#同期-integrality)
- [NativeAOT](#nativeaot)
- [よくある間違い](#よくある間違い)
- [エラーと警告](#エラーと警告)
- [パフォーマンス](#パフォーマンス)
- [ビルドとテスト](#ビルドとテスト)
- [ライセンス](#ライセンス)

## 必要な環境とインストール

- .NET 11 SDK以降と、`net11.0`以降のターゲットフレームワーク
- C# 14以降
- Visual Studioを使う場合は、Visual Studio 2026のバージョン18.12以降

```shell
dotnet add package ValueLink
```

パッケージには、ライブラリーとソースジェネレーターの両方が含まれています。ほとんどの型は`ValueLink`名前空間に、同期に関する型は`ValueLink.Integrality`名前空間にあります。

## クイックスタート

```csharp
using System;
using ValueLink;

var people = new Person.GoshujinClass(); // 生成されたオーナー
var ada = new Person(1, "Ada", 30);
people.Add(ada); // AdaをIdChainとAgeChainに追加します
people.Add(new Person(2, "Bea", 20));

Console.WriteLine(people.IdChain.FindFirst(1)?.Name); // Ada

ada.AgeValue = 18; // ageを変更し、AgeChainの中でAdaを移動します
foreach (var person in people.AgeChain)
{
    Console.WriteLine($"{person.Name}: {person.AgeValue}");
}
// Ada: 18
// Bea: 20

people.Remove(ada); // すべてのチェーンからAdaを削除します
Console.WriteLine(people.Count); // 1

[ValueLinkObject]
public partial class Person // モデルにはpartialが必要です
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

ジェネレーターは、`Person`に次のメンバーを追加します（簡略化しています）。

```csharp
public partial class Person
{
    public GoshujinClass? Goshujin { get; set; } // オーナー。なければnull

    public int AgeValue { get; set; } // ageを変更し、AgeChainを更新します

    public OrderedChain<int, Person>.Link IdLink;

    public OrderedChain<int, Person>.Link AgeLink;

    public partial class GoshujinClass : IGoshujin<Person>, IEnumerable<Person>
    {
        public OrderedChain<int, Person> IdChain { get; }

        public OrderedChain<int, Person> AgeChain { get; }

        public int Count { get; } // プライマリチェーンのオブジェクト数

        public void Add(Person x); // x.Goshujin = thisと同じです

        public bool Remove(Person x); // xのオーナーがthisでなければ、falseを返します

        public void ClearAll(); // すべてのオブジェクトを削除します

        public void ClearChains(); // チェーンを空にしますが、オブジェクトのオーナーは変えません
    }
}
```

## モデルとオーナー

### モデルの宣言

- モデルは、`[ValueLinkObject]`を付けた`partial`クラス、または`partial`レコードクラスです。モデルを含む外側の型も`partial`にします。構造体には対応していませんが、ジェネリックなモデルには対応しています。
- モデルは通常のクラスを継承できますが、ほかのモデルは継承できません。
- フィールドやプロパティに付けた`[Link]`は、その値を`Ordered`、`ReverseOrdered`、`Unordered`チェーンのキーとして使います。1つのメンバーに複数の`[Link]`を付けると、複数のチェーンを作れます。
- コンストラクターに付けた`[Link]`は、リストやキューのような、キーのないチェーンを作ります。`Name`の指定が必要です。どのコンストラクターで作ったオブジェクトにも適用されます。
- 生成される名前は、`{Name}Chain`、`{Name}Link`、`{Name}Value`です。`Name`を省略すると、メンバー名の先頭を大文字にした名前になります。たとえば`age`からは`AgeChain`が作られます。1つのメンバーに複数のリンクを付けるときは、2つ目以降のリンクに、それぞれ異なる`Name`を指定してください。
- すべてのオブジェクトを含むリンクを1つ選び、`Primary = true`を指定してください。プライマリリンクのないオーナーには、`Count`、`foreach`、publicの`ClearAll`がありません。
- オーナーに独自のメンバーを追加するには、モデルの中で`public partial class GoshujinClass`を宣言します。

### オブジェクトの追加と削除

| 呼び出し | チェーンへの影響 | `obj.Goshujin`への影響 |
| --- | --- | --- |
| `owner.Add(obj)`、`obj.Goshujin = owner` | `AutoLink = false`のチェーンを除く、すべてのチェーンに追加する | 設定される。それまでのオーナーからは、先に外れる |
| `owner.Remove(obj)`、`obj.Goshujin = null` | すべてのチェーンから削除する | 解除される |
| `owner.ClearAll()` | プライマリチェーンのすべてのオブジェクトを、すべてのチェーンから削除する | 解除される |
| `owner.ClearChains()` | すべてのチェーンを空にする | 変わらない |
| `owner.AgeChain.Remove(obj)`、`owner.AgeChain.Clear()` | `AgeChain`だけを変更する | 変わらない |

- チェーンのメソッドに渡せるのは、同じオーナーのオブジェクトだけです。ほかのオブジェクトを渡すと、`UnmatchedGoshujinException`が発生します。
- 現在のオーナーにもう一度追加しても、何も起きません。オブジェクトを1つのチェーンだけに戻すには、そのチェーンの追加メソッドを使います。
- プライマリリンクを持つオーナーでは、コレクション初期化子を使えます。例：`new Person.GoshujinClass { ada, bea }`
- 分離レベルが`None`または`Serializable`のオーナーは、どれも`IGoshujin<T>`を実装します。このインターフェイスには`Add`、`Remove`、`ClearAll`、`ClearChains`があり、汎用的なコードを書くときに使えます。

### 値の変更

リンクされたフィールドや通常のプロパティを直接変更しても、チェーンには反映されません。チェーンを更新するプロパティを使って、値を変更してください。

| 宣言 | 変更に使うプロパティ |
| --- | --- |
| `[Link(Type = ChainType.Ordered)] public partial int Id { get; set; }` | `Id`。partialプロパティの中身は、ジェネレーターが実装します。 |
| `[Link(Type = ChainType.Ordered, GenerateValue = true)] private int age;` | `AgeValue`。setterのアクセシビリティは、フィールドと同じです。[`Accessibility`](#link)を参照してください。 |
| `[Link(Type = ChainType.Ordered)] public int Id { get; private set; }` | なし。値は、オブジェクトにオーナーがない間だけ設定してください。 |

- 同じ値を設定しても、何も起きません。
- 異なる値を設定すると、そのメンバーのすべてのチェーンが更新されます。`AutoLink = false`のチェーンも更新されます。キーのないチェーンでは、オブジェクトが末尾に移動します。
- partialプロパティでは、最初の`[Link]`に`Name`を指定しないでください。生成されるプロパティがその名前になり、コンパイルできません。

## チェーン

### チェーンの選び方

| `ChainType` | クラス | 用途 | 追加・削除・検索の計算量 |
| --- | --- | --- | --- |
| `Ordered` | `OrderedChain<TKey, T>` | キー順の列挙、キーによる検索と範囲の取得 | O(log n) |
| `ReverseOrdered` | `OrderedChain<TKey, T>` | 同上。ただし、キーの大きい順 | O(log n) |
| `Unordered` | `UnorderedChain<TKey, T>` | キーによる検索。順序はない | 平均O(1) |
| `List` | `ListChain<T>` | インデックスによるアクセス。削除や挿入をすると、順序は保たれない | O(1) |
| `LinkedList` | `LinkedListChain<T>` | 自分で決めた順序で並べる。最近使ったオブジェクトの一覧など | O(1) |
| `QueueList` | `QueueListChain<T>` | 先入れ先出し。途中のオブジェクトも削除できる | O(1) |
| `StackList` | `StackListChain<T>` | 後入れ先出し。途中のオブジェクトも削除できる | O(1) |
| `Observable` | `ObservableChain<T>` | `INotifyCollectionChanged`によるデータバインディング。順序は保たれる | 末尾への追加とインデックス：O(1)、その他：O(n) |
| `SlidingList` | `SlidingListChain<T>` | 容量に上限があるウィンドウ。位置でアクセスする | O(1) |
| `None` | | チェーンを作らない。値プロパティや変更通知だけを使う場合に指定する | |

### 操作

すべてのチェーンに`Count`、`Remove(obj)`、`Clear()`があり、`foreach`とLINQを使えます。オブジェクトがチェーンに入っているかどうかは、`obj.AgeLink.IsLinked`で分かります。

| クラス | 追加 | 読み取り | 取り出しと編集 |
| --- | --- | --- | --- |
| `OrderedChain` | `Add(key, obj)` | `FindFirst(key)`、`chain[key]`、`TryGetValue`、`ContainsKey`、`Enumerate(key)`、`Keys`、`Objects`、`KeyObjectPairs`、`First`、`Last`、`GetLowerBound(key)`、`GetUpperBound(key)`、`GetRange(lower, upper)`、`Link.Previous`、`Link.Next` | |
| `UnorderedChain` | `Add(key, obj)` | `FindFirst(key)`、`chain[key]`、`TryGetValue`、`ContainsKey`、`Enumerate(key)`、`Keys`、`Objects`、`KeyObjectPairs` | |
| `ListChain` | `Add`、`Insert(index, obj)` | `chain[index]`、`IndexOf`、`Contains`、`Link.Index` | `chain[index] = obj`、`RemoveAt(index)` |
| `LinkedListChain` | `AddFirst`、`AddLast`、`TryAddFirst`、`TryAddLast` | `First`、`Last`、`Link.Previous`、`Link.Next` | |
| `QueueListChain` | `Enqueue`、`TryEnqueue` | `Peek`、`TryPeek`、`Link.Previous`、`Link.Next` | `Dequeue`、`TryDequeue` |
| `StackListChain` | `Push`、`TryPush` | `Peek`、`TryPeek`、`Link.Previous`、`Link.Next` | `Pop`、`TryPop` |
| `ObservableChain` | `Add`、`Insert(index, obj)` | `chain[index]`、`IndexOf`、`Contains` | `chain[index] = obj`、`RemoveAt(index)`、`Move(oldIndex, newIndex)` |
| `SlidingListChain` | `Add`、`TrySet(position, obj)` | `GetOrDefault(position)`、`First`、`StartPosition`、`EndPosition`、`Link.Position` | `Resize(capacity)` |

```csharp
using System;
using ValueLink;

var jobs = new Job.GoshujinClass { new Job(1, 30), new Job(2, 10), new Job(3, 20), new Job(4, 20) };

// ソート済みチェーン：最小のキー、同じキーのすべてのオブジェクト、キーの範囲
Console.WriteLine(jobs.PriorityChain.First?.Id); // 2
foreach (var job in jobs.PriorityChain.Enumerate(20))
{
    Console.WriteLine(job.Id);
}
// 3
// 4

var (lower, upper) = jobs.PriorityChain.GetRange(15, 30); // 両端を含みます
for (var job = lower; job is not null; job = job == upper ? null : job.PriorityLink.Next)
{
    Console.WriteLine($"{job.Id}: {job.Priority}");
}
// 3: 20
// 4: 20
// 1: 30

// 同じオブジェクトのキュー
var next = jobs.WaitingChain.Dequeue(); // キューからは出ますが、ほかのチェーンには残ります
Console.WriteLine($"{next.Id}, {jobs.WaitingChain.Count}, {jobs.Count}"); // 1, 3, 4
jobs.WaitingChain.Enqueue(next); // キューの末尾に戻します
jobs.Remove(next); // すべてのチェーンから削除します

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

- すでにチェーンに入っているオブジェクトを追加メソッドに渡すと、新しいキーの位置、または末尾に移動します。名前が`Try`で始まるメソッドは、移動せずに`false`を返します。
- `FindFirst`、`chain[key]`、`First`、`Last`、`GetLowerBound`、`GetUpperBound`は、該当するオブジェクトがなければ`null`を返します。`Peek`、`Pop`、`Dequeue`は、チェーンが空だと`InvalidOperationException`を発生させます。
- キーを使うチェーンには、重複したキーや`null`のキーも入れられます。同じキーのオブジェクトが複数ある場合、`FindFirst`が返すのは、ソート済みチェーンでは最初に追加されたもの、`Unordered`チェーンではどれか1つです。
- `GetLowerBound(key)`は、指定したキーか、それより後にある最初のオブジェクトを返します。`GetUpperBound(key)`は、指定したキーか、それより前にある最後のオブジェクトを返します。`ReverseOrdered`チェーンの`GetRange`には、大きいキーを先に渡します。
- キーの比較には、`Comparer<TKey>.Default`または`EqualityComparer<TKey>.Default`を使います。そのため、`string`のキーの順序は、現在のカルチャに依存します。別の順序にするには、`IComparable<T>`を独自に実装した型をキーにしてください。
- `ListChain`でオブジェクトを削除すると、最後のオブジェクトがその場所に移動します。`Insert`を使うと、そのインデックスにあったオブジェクトが末尾に移動します。
- スタックは下から上へ、キューは取り出す順に列挙されます。

### スライディングウィンドウ

`SlidingList`チェーンは、`Resize`を呼ぶまで容量がありません。また、オブジェクトは自動では追加されません。

```csharp
using System;
using ValueLink;

var packets = new Packet.GoshujinClass();
packets.WindowChain.Resize(2); // 最初の容量は0です
var a = new Packet { Goshujin = packets };
var b = new Packet { Goshujin = packets };
var c = new Packet { Goshujin = packets };

Console.WriteLine(packets.WindowChain.Add(a)); // True
Console.WriteLine(packets.WindowChain.Add(b)); // True
Console.WriteLine(packets.WindowChain.Add(c)); // False (ウィンドウが満杯)
Console.WriteLine(b.WindowLink.Position); // 1

packets.WindowChain.Remove(a); // ウィンドウが次のオブジェクトまで進みます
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

- `Add`は、ウィンドウが満杯の場合や、オブジェクトがすでに入っている場合に`false`を返します。`TrySet(position, obj)`は、指定した位置にオブジェクトを入れ、そこにあったオブジェクトをチェーンから外します。
- 先頭のオブジェクトを削除すると、ウィンドウが進みます。それ以外のオブジェクトを削除すると、穴が残ります。穴の位置では、`GetOrDefault`が`null`を返します。`UsedSlotCount`は穴も数えますが、`Count`は数えません。
- `EndPosition`は、次に`Add`が使う位置です。位置は、`int.MaxValue`の次に0へ戻ります。
- `Resize`は、新しい容量が`UsedSlotCount`より小さい場合に`false`を返します。

## 属性

### `ValueLinkObject`

| オプション | 既定値 | 説明 |
| --- | --- | --- |
| `Isolation` | `None` | 並行アクセスの扱い方。[分離レベル](#分離レベル)を参照 |
| `Integrality` | `false` | [同期](#同期-integrality)のためのコードを生成する |
| `Restricted` | `false` | 生成されるメンバーを隠す。`Goshujin`はinternalになり、リンクは既定でprivateになる |
| `GoshujinClassName` | `"GoshujinClass"` | 生成されるオーナークラスの名前 |
| `GoshujinPropertyName` | `"Goshujin"` | 生成されるオーナープロパティの名前 |
| `PropertyChangedEventName` | `"PropertyChanged"` | モデル自身がイベントを宣言している場合に、`AutoNotify`が発生させるイベントの名前 |

### `Link`

| オプション | 既定値 | 説明 |
| --- | --- | --- |
| `Type` | `None` | [チェーンの種類](#チェーンの選び方) |
| `Name` | メンバー名 | 生成される名前の先頭部分。`TargetMember`を指定しないコンストラクターでは必須 |
| `Primary` | `false` | すべてのオブジェクトを含むチェーンであることを示す |
| `Unique` | `false` | オブジェクトを特定するキーであることを示す。チェーン自体は、重複したキーも受け入れる |
| `GenerateValue` | `false` | チェーンを更新するプロパティ`{Name}Value`を生成する。partialプロパティでは不要 |
| `Accessibility` | `PublicGetter` | 値プロパティとリンクのアクセシビリティ |
| `AutoLink` | `true` | オブジェクトにオーナーが設定されたときに、チェーンに追加する |
| `AutoNotify` | `false` | 値プロパティが変わったときに、`PropertyChanged`を発生させる。`GenerateValue = true`も指定する |
| `TargetMember` | なし | コンストラクター用。キーとして使うメンバーの名前 |
| `UnsafeTargetChain` | なし | チェーンを新しく作らずに、この名前の既存のチェーンに2つ目のリンクを追加する |

- `Accessibility`には、`PublicGetter`（getterとリンクはpublic、setterはメンバーと同じ）、`Public`、`Protected`、`Private`、`Inherit`（メンバーと同じ）を指定できます。partialプロパティのアクセサーは、宣言したとおりになります。
- 1つのメンバーに複数のリンクがある場合、値プロパティは、最初のリンクのオプションに従います。
- `UnsafeTargetChain`を使うと、1つのオブジェクトを、2つのキーで同じチェーンに入れられます。2つ目のリンクを変更するときは、`chain.Remove(obj, ref obj.OtherLink)`のように、リンクを明示的に渡します。`[TinyhandObject]`のモデルでは使えません。[TargetChainTest](https://github.com/archi-Doc/ValueLink/blob/main/xUnitTest/Tests/TargetChainTest.cs)を参照してください。

### `ValueLinkGeneratorOption`

プロジェクトの中のどれか1つのクラスに付けます。

- `CustomNamespace`は、生成されるモジュール初期化子の名前空間を変更します。モデルの名前空間は変わりません。
- `GenerateToFile`は、ジェネレーターをデバッグするためのものです。ソースファイルと同じ場所に`Generated`フォルダーがあると、生成したコードをコンパイルせずに、そこへ書き出します。そのため、プロジェクトはビルドできなくなります。
- `AttachDebugger`を指定しても、何も起きません。

生成されたコードを読むには、MSBuildのプロパティ`EmitCompilerGeneratedFiles`を`true`にします。コンパイラーが、`obj/{Configuration}/{TargetFramework}/generated`にファイルを書き出します。

## 変更通知とリンクのコールバック

`AutoNotify = true`を指定すると、モデルに`INotifyPropertyChanged`が実装され、値プロパティが変わったときに`PropertyChanged`が発生します。また、`{Name}LinkPredicate`、`{Name}LinkAdded`、`{Name}LinkRemoved`という名前のメソッドを用意すると、リンクを制御できます。必要なものだけを用意してください。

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
    [Link(Type = ChainType.Ordered, Name = "Adult")] // 成人だけを含みます
    public partial int Age { get; set; }

    private bool AdultLinkPredicate()
    {
        if (this.Age < 18)
        {
            this.Goshujin?.AdultChain.Remove(this); // falseを返すだけでは、リンク済みのオブジェクトは削除されません
            return false;
        }

        return true;
    }
}
```

| メソッド | 呼ばれるタイミング |
| --- | --- |
| `bool {Name}LinkPredicate()` | 生成されたコードが、オブジェクトをチェーンに追加する前。つまり、オブジェクトにオーナーが設定されたときと、値が変わったとき。`false`を返すと、追加しない |
| `void {Name}LinkAdded()` | その追加の後 |
| `void {Name}LinkRemoved()` | オブジェクトがオーナーから離れたことによって、チェーンから外れた後 |

- イベントには、値プロパティの名前が渡されます。上の例では`Age`ですが、フィールド`age`の場合は`AgeValue`です。
- リンクのメソッドには引数がなく、privateでもかまいません。チェーンのメソッドからは呼ばれません。
- オブジェクトにオーナーがなくても、値が変わると、これらのメソッドが呼ばれます。
- `RepeatableRead`では、レコードがオーナーに入るときと離れるときに呼ばれます。`Commit`でキーが変わるときは呼ばれません。
- `[Key]`を付けたpartialプロパティは、Tinyhandが実装するため、`AutoNotify`が働きません。代わりに、`GenerateValue = true`を指定したフィールドを使ってください。
- モデル自身が`INotifyPropertyChanged`を実装している場合は、そのイベントが使われます。それ以外の場合は、イベントと、ほかのプロパティで使える補助メソッド`SetProperty(ref field, value)`が追加されます。
- `ObservableChain<T>`は、コレクションの変更を通知します。購読するには、`INotifyCollectionChanged`にキャストします。イベントは、チェーンを変更したスレッドで発生します。

## シリアライズとジャーナル

[Tinyhand](https://github.com/archi-Doc/Tinyhand)の属性を付けると、オーナーを、そのすべてのオブジェクトやチェーンと一緒にシリアライズできます。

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

- 保存されるオブジェクトは、プライマリチェーンに入っているものだけです。各チェーンの内容と順序も保存されます。
- チェーンは名前で保存されます。新しく追加したチェーンや名前を変えたチェーンのように、データに含まれていないチェーンには、すべてのオブジェクトが入ります。ただし、`AutoLink = false`のチェーンには入りません。
- `SlidingList`チェーンは保存されません。デシリアライズした後に`Resize`を呼び、オブジェクトを追加し直してください。
- オーナーを別の`[TinyhandObject]`のメンバーとして使うには、生成される型をTinyhandに知らせる必要があります。モデルの中で`[TinyhandObject(External = true)] public partial class GoshujinClass;`を宣言してください。

`[TinyhandObject(Structural = true)]`を指定すると、変更がジャーナルにも記録されます。これには、プライマリリンクとユニークリンク、そして[CrystalData](https://github.com/archi-Doc/CrystalData)のような、ジャーナルを保存する`IStructuralRoot`が必要です。ValueLink自体は、何も保存しません。[JournalTest](https://github.com/archi-Doc/ValueLink/blob/main/xUnitTest/Tests/JournalTest.cs)を参照してください。

## 分離レベル

| `Isolation` | 使う場面 | 仕組み |
| --- | --- | --- |
| `None` | 1つのスレッドだけがオーナーを使う。または、自分でロックを用意する | 排他制御をしない |
| `Serializable` | 複数のスレッドがオーナーを共有する | 読み取りも書き込みも、すべて1つのロックの中で行う |
| `RepeatableRead` | 読み取っている間に内容が変わらないオブジェクトが必要 | ライターがレコードのコピーを編集し、それを公開する |
| `ReadCommitted` | ファイルのように、必要になったときに読み込むデータを、オブジェクトで表す | 各オブジェクトがアダプターとして、データの読み込みとロックを行う |

| | `None` | `Serializable` | `RepeatableRead` | `ReadCommitted` |
| --- | --- | --- | --- | --- |
| モデル | クラスまたはレコード | クラスまたはレコード | 引数のないコンストラクターを持つレコード | `IDataLocker<TData>`を実装するクラス |
| ユニークリンク | 任意 | 任意 | 必須 | 必須 |
| `owner.LockObject`の型 | なし | `Arc.Threading.SemaphoreLock` | `System.Threading.Lock` | `System.Threading.Lock` |
| 追加 | `owner.Add(obj)` | ロックの中で`owner.Add(obj)` | `owner.Add(record)`、`owner.TryLock(key, GetOrCreate)` | `owner.TryLock(key, GetOrCreate)` |
| 読み取り | 制限なし | ロックの中なら制限なし | `owner.TryGet(key)` | `owner.TryGet(key)` |
| 変更 | 値プロパティ | ロックの中で値プロパティ | `owner.TryLock(key)`、`Commit()` | `owner.TryLock(key, GetOnly)` |
| 削除 | `owner.Remove(obj)` | ロックの中で`owner.Remove(obj)` | `owner.Remove(record)`、`writer.Delete()` | `owner.Delete(key)` |

- `None`以外の分離レベルでは、チェーン、`Count`、`foreach`をロックの中だけで使ってください：`using (owner.LockObject.EnterScope())`。`owner.GetArray()`は、自分でロックを取得し、プライマリチェーンのコピーを返します。
- `ValueLinkSettings.LockTimeout`は、タイムアウトの引数がないメソッドで使われるタイムアウトです。ただし、`await`しない`TryLock`には使われません。この設定はプロセス全体に適用され、既定値は1秒です。

`AcquisitionMode`は、`TryLock`の動作を決めます。

| モード | キーが存在する場合 | キーが存在しない場合 |
| --- | --- | --- |
| `GetOnly` | オブジェクトを取得する | 失敗する |
| `GetOrCreate` | オブジェクトを取得する | オブジェクトを作成する |
| `CreateOnly` | 失敗する | オブジェクトを作成する |
| `GetOnlyIgnoreState` | `GetOnly`と同じ。さらに、アダプターが対応していれば、`DataControlState.NotLockable`フラグの付いたデータもロックする | 失敗する |

### Serializable

```csharp
using System;
using System.Threading.Tasks;
using ValueLink;

var orders = new Order.GoshujinClass();
await Parallel.ForAsync(0, 100, async (id, cancellationToken) =>
{
    using (await orders.LockObject.EnterScopeAsync()) // 非同期でないコードでは、EnterScope()を使います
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

- `Add`、`Remove`、値プロパティ、チェーンは、ロックを取得しません。呼び出す側でロックしてください。
- `GetArray`、オーナーのシリアライズ、同期 (Integrality) は、自分でロックを取得します。このロックは再入できないため、ロックの中で呼ぶとデッドロックになります。
- `SemaphoreLock`は、`lock`文では機能しません。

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
        Account? after = writer.Commit(); // 新しいレコードを公開します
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

- 変更は、すべてライター（上の例の`writer`）で行います。ライターには、レコードの書き込み可能なメンバーごとにプロパティがあります。たとえば、フィールド`id`は`writer.Id`になります。レコード自体には値プロパティがなく、リンクはprivateで、`Goshujin`は読み取り専用です。
- 公開したレコードを誤って変更しないように、上の例のように、レコードのsetterはprivateにしてください。
- 1つのレコードを同時に編集できるライターは、1つだけです。`TryLock`は、レコードが空くまで待ちます。`TryLockAsync`は、タイムアウトすると`null`を返し、キャンセルされると`OperationCanceledException`を発生させます。どちらも、モードによって許されない操作の場合は`null`を返します。
- `Commit()`は、公開したレコードを返します。同じユニークキーを持つレコードがほかにあるなど、公開できない場合は`null`を返します。`null`が返っても変更は残っているので、修正してもう一度コミットするか、`Rollback()`で破棄してください。
- 1つのライターで、何度でもコミットできます。`Dispose()`は、コミットしていない変更を破棄します。
- `Delete()`の後に`Commit()`を呼ぶと、レコードが削除されます。`writer.Goshujin = other`の後に`Commit()`を呼ぶと、レコードが別のオーナーに移ります。
- `owner.Add(record)`は、コピーを公開して返します。キーがすでに存在する場合は`null`を返します。その後は、引数ではなく、返されたレコードを使ってください。`owner.Remove(record)`には、最新版のレコードを渡します。最新版でない場合は`null`を返します。
- 古いレコードもそのまま読み取れますが、`State`は`Obsolete`になり、`record.TryLock()`は`null`を返します。最新のレコードを編集するには、`owner.TryLock(key)`を呼びます。
- `TryLock`が作成したレコードは、最初にコミットする前から、ほかのスレッドに見えます。このときの`State`は`Created`です。
- コピーは浅いコピーなので、レコードが参照するリストなどのオブジェクトは、すべての版で共有されます。このようなメンバーは、中身を変更せずに、新しいものに置き換えてください。例：`writer.Tags = [.. writer.Tags, "new"]`

### ReadCommitted

各オブジェクトは、`TData`型のデータを扱うアダプターです。ファイル用のアダプターは[CrystalData](https://github.com/archi-Doc/CrystalData)にあり、モデルを`StoragePoint<TData>`から派生させて使います。次の例は、データをメモリに保持する、最小限のアダプターです。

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
    {// スコープをDisposeするまで、データはロックされています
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
        {// すでに削除されています
            this.semaphore.Exit();
            return new(DataScopeResult.Obsolete);
        }

        var result = this.note is null ? DataScopeResult.Created : DataScopeResult.Retrieved;
        this.note ??= factory?.Invoke(this) ?? new();
        return new(result, this.note, this, this);
    }

    public void Unlock()
    {// スコープをDisposeしたときに呼ばれます
        ObjectProtectionStateHelper.Unprotect(ref this.protectionState);
        this.semaphore.Exit();
    }

    public bool UnlockAndDelete()
    {// DataScope.UnlockAndDelete()から呼ばれます。その後、このオブジェクトが削除されます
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

- `TryLock`は、必ず`DataScope<TData>`を返します。`Data`を使う前に、`IsValid`を確認してください。`NotFound`、`AlreadyExists`、`Timeout`などの失敗の理由は、`Result`で分かります。
- データを使い終わったら、スコープをDisposeして解放してください。`DataScope<TData>`は変更可能な構造体なので、コピーしないでください。
- `TryGet`は、データを返しますが、ロックしたままにはしません。キーが存在しない場合は`null`を返します。
- オーナーに`Add`、`Remove`、`foreach`はありません。すべてのオブジェクトを処理するには、`notes.GetArray()`または`notes.ForEach(action)`を使います。
- `Delete(key)`は、データがロックされている間は待ちます。待つ時間を制限するには、`forceDeleteAfter`にUTCの時刻を渡します。`scope.UnlockAndDelete()`は、データを解放し、オブジェクトを削除します。
- オーナーは、タイムアウト、キャンセルトークン、ファクトリーをアダプターに渡します。それらをどう使うかは、アダプターが決めます。

## 同期 (Integrality)

`Integrality<TGoshujin, TObject>`は、ローカルのオーナーの内容を、同期元のオーナーと同じにします。同期元は、通常は別のコンピューターにあります。ハッシュを比較し、異なるオブジェクトだけを転送します。モデルには、`Integrality = true`、`[TinyhandObject]`、そして`int`や`Guid`のようなアンマネージド構造体をキーとするユニークリンクが必要です。分離レベルは、`None`または`Serializable`にします。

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

// デリゲートは、リクエストを同期元に送り、そのレスポンスを返します。
// 実際のアプリケーションでは、リクエストをネットワークで送り、相手側でDifferentiateを呼びます。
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

| メンバー | 説明 |
| --- | --- |
| `MaxItems` | 同期元が報告し、ローカルのオーナーが受け入れるオブジェクトの最大数 |
| `RemoveIfItemNotFound` | 同期元が報告しなかった、ローカルのオブジェクトを削除する |
| `MaxIterationCount` | 1回の実行で、オブジェクトを要求する最大の回数。既定値は3 |
| `MaxResponseLength` | オブジェクトを含むレスポンスの最大サイズ（バイト）。既定値は約4 MiB |
| `Validate(owner, newItem, oldItem)` | オーバーライドすると、受け取ったオブジェクトごとに、受け入れるか拒否するかを決められる |
| `Trim(owner, integratedCount)` | オーバーライドすると、実行の最後にオブジェクトを削除できる |
| `IntegrateObject(owner, obj)` | 別の方法で受け取った1つのオブジェクトを、追加または置き換える |

- 結果は、両方のオーナーのハッシュが同じなら`Success`、違いが残っていれば`Incomplete`です。`Incomplete`の場合は、もう一度実行できます。`InvalidData`は、パケットが壊れていることを示します。成功しなかった場合でも、一部のオブジェクトが変更されていることがあります。
- ユニークリンクには、`Ordered`チェーンを使ってください。ハッシュはユニークチェーンの順序に依存するため、`Unordered`チェーンでは、内容が同じでも`Incomplete`になることがあります。
- `MaxItems`は、同期元のオブジェクト数以上にしてください。それより小さいと、同期元にはあるのに報告されなかったオブジェクトまで、`RemoveIfItemNotFound`によってローカルから削除されます。
- ハッシュはキャッシュされます。値プロパティで変更すると、キャッシュはリセットされます。`item.Name = "New"`のような、それ以外の変更をした後は、`((IIntegralityObject)item).ClearIntegralityHash()`を呼んでください。
- リクエストのバッファーは、デリゲートが完了するまで有効です。完了した後は、レスポンスのバッファーをエンジンが管理します。サーバーなど、ほかの場所で`Differentiate`を呼ぶ場合は、結果を送信した後に、その結果の`Return()`を呼んでください。
- デリゲートの例外とキャンセルは、呼び出し元に伝わります。
- 変更されたオブジェクトは、新しいインスタンスに置き換えられます。古いインスタンスは、オーナーから外れます。
- 同じオーナーに対する2つの同期を、同時に実行しないでください。

## NativeAOT

ValueLinkは、トリミングとNativeAOTに対応しています。生成されたコードは、実行時のリフレクションを使わずに、Tinyhandのフォーマッターを静的に登録します。

- 型引数が確定したジェネリック型は、すべてコンパイラーから見える必要があります。外部のジェネリックメソッドだけがその型を使う場合は、登録してください：`[assembly: TinyhandRegister(typeof(MyModel<int>))]`
- privateな型を型引数に使う場合は、その型を含む外側の型を`partial`にする必要があります。

このリポジトリには、NativeAOTでの動作を確認するテストがあります。実行するには、[NativeAOTの前提条件](https://learn.microsoft.com/ja-jp/dotnet/core/deploying/native-aot/)を満たす必要があります。CIでは、WindowsとLinuxで実行しています。

```powershell
dotnet publish NativeAotTest/NativeAotTest.csproj -c Release -r win-x64 -o artifacts/native-aot/publish
./artifacts/native-aot/publish/NativeAotTest.exe
```

## よくある間違い

| 間違い | 結果 | 正しい方法 |
| --- | --- | --- |
| リンクされたフィールドや通常のプロパティを、直接書き換える | オブジェクトが、古いキーのままチェーンに残る | 値プロパティ、またはpartialプロパティを使う |
| `foreach`で列挙している間に、そのチェーンやオーナーを変更する | `InvalidOperationException`。`ListChain`では検出されず、誤った結果になる | コピーを列挙する：`chain.ToArray()` |
| `Unique = true`にすれば、重複したキーは拒否されると考える | `None`と`Serializable`のオーナーは受け入れる | `Add`の前に`ContainsKey(key)`で確認する |
| オブジェクトを削除するつもりで、`chain.Remove(obj)`、`Dequeue()`、`chain.Clear()`を使う | ほかのチェーンには残り、オーナーも変わらない | `owner.Remove(obj)`を呼ぶ |
| リンクされたレコードを`with`でコピーして、そのコピーを使う | コピーが元のリンクを共有し、チェーンが壊れる | 新しいオブジェクトを作るか、`RepeatableRead`を使う |
| リンクされたレコードを`==`で比較する | 生成されたメンバーも比較される | レコードに`Equals`と`GetHashCode`を実装する |
| `None`のオーナーを、複数のスレッドから使う | チェーンが壊れる | [分離レベル](#分離レベル)を選ぶか、自分でロックする |

## エラーと警告

| ID | 原因と対処 |
| --- | --- |
| CLG001、CLG002 | モデルと、それを含む外側の型を`partial`にしてください。 |
| CLG003 | 属性の引数の型が間違っています。 |
| CLG004 | 生成される名前が、すでに存在します。`Name`、`GoshujinClassName`、または`GoshujinPropertyName`を指定してください。 |
| CLG005 | 値プロパティには、書き込み可能なメンバーが必要です。`readonly`、getterのみ、`init`のメンバーは使えません。 |
| CLG008、CLG009 | このチェーンの種類や`AutoNotify`には、メンバーが必要です。コンストラクターでは`TargetMember`を指定してください。 |
| CLG010 | コンストラクターのリンクに`Name`を指定してください。 |
| CLG011（警告） | `INotifyPropertyChanged`は、基底クラスではなく、モデル自身で実装してください。 |
| CLG012（警告）、CLG013、CLG014 | チェーンの名前が長すぎるか、重複しているか、ヌル文字を含んでいます。 |
| CLG015（警告） | すべてのオブジェクトを含むリンクに、`Primary = true`を指定してください。 |
| CLG016（警告） | リンクされたメンバーをシリアライズするには、`[Key]`または`[MemberNameAsKey]`を付けてください。 |
| CLG017 | モデルは、ほかのモデルを継承できません。 |
| CLG018、CLG019、CLG021 | `TargetMember`は、コンストラクターだけで使えます。アクセスできて、`init`ではないメンバーの名前を指定してください。 |
| CLG022（警告） | `AutoNotify`と一緒に、`GenerateValue = true`を指定してください。 |
| CLG023、CLG035 | `Structural = true`には、ユニークリンクとプライマリリンクが必要です。 |
| CLG024、CLG026、CLG027 | `RepeatableRead`には、レコードクラス、引数のないコンストラクター、ユニークリンクが必要です。 |
| CLG025 | `WriterClass`、`writerSemaphore`、`TryLockAsync`は予約された名前なので、`RepeatableRead`のモデルでは使えません。 |
| CLG028 | `Unique`は、`Ordered`、`ReverseOrdered`、`Unordered`チェーンだけで使えます。 |
| CLG029、CLG030、CLG038 | `UnsafeTargetChain`には、キーの型が同じ既存のチェーンが必要です。`[TinyhandObject]`のモデルでは使えません。 |
| CLG031、CLG032、CLG033 | `Integrality`には、アンマネージド構造体をキーとするユニークリンク、分離レベル`None`または`Serializable`、`[TinyhandObject]`が必要です。 |
| CLG034 | `ReadCommitted`のモデルは、`IDataLocker<TData>`を実装する必要があります。 |
| CLG036、CLG037 | 型引数に使うprivateな型の外側の型を`partial`にするか、際限なく続くジェネリックの再帰をなくしてください。 |

## パフォーマンス

- チェーンを1つ増やすごとに、各オブジェクトのメモリ使用量と、追加や値の変更にかかる時間が増えます。使うチェーンだけを作ってください。
- チェーン、`Enumerate(key)`、`Keys`、`Objects`を`foreach`で列挙しても、メモリは割り当てられません。オーナーの`foreach`、LINQ、`KeyObjectPairs`は、列挙子を割り当てます。
- ソート済み、連結リスト、キュー、スタックのチェーンは、オブジェクトを追加するごとに、ノードを1つ割り当てます。ほかのチェーンは、拡張するときだけ割り当てます。
- `RepeatableRead`のライターは、最初に変更したときに、レコードをコピーします。読み取りや、同じ値の設定では、コピーしません。

性能は、実際に使う処理をReleaseビルドで計測して確かめてください。このリポジトリには、ベンチマークもあります。

```shell
dotnet run --project Benchmark/Benchmark.csproj -c Release -- --filter "*ChainMaintenanceBenchmark*"
```

## ビルドとテスト

```shell
dotnet build ValueLink.slnx -c Release
dotnet test --solution ValueLink.slnx -c Release
```

テストには、Microsoft.Testing.Platformで動くxUnit v3を使っています。テストしている仕様の一覧は、[テストガイド](https://github.com/archi-Doc/ValueLink/blob/main/xUnitTest/README.md)（英語）にあります。

| プロジェクト | 内容 |
| --- | --- |
| `ValueLink` | 属性、チェーン、分離レベル、同期 |
| `ValueLinkGenerator` | ソースジェネレーター |
| `xUnitTest`、`NativeAotTest`、`NativeAotModels` | テストと、そのNativeAOT版 |
| `QuickStart`、`Playground`、`Benchmark` | サンプル、実験、ベンチマーク |

## ライセンス

ValueLinkは、[MITライセンス](https://github.com/archi-Doc/ValueLink/blob/main/LICENSE)で公開されています。
