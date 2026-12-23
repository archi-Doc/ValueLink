# xUnit tests

The suite uses xUnit v3 and Microsoft.Testing.Platform on .NET 11. Run commands
from the repository root:

```powershell
dotnet restore ValueLink.slnx
dotnet test --project xUnitTest/xUnitTest.csproj -c Release --timeout 60s
dotnet test --project xUnitTest/xUnitTest.csproj -c Debug --timeout 60s
dotnet build ValueLink.slnx -c Release
```

For solution-wide test discovery, use `dotnet test --solution ValueLink.slnx`.
Use the `--project` / `--solution` switches required by the runner configured in
`global.json`.

The suite restores the published Tinyhand 0.149.0 package. If an earlier local build
used the same version, remove that version from the NuGet package cache and restore
again.

## Coverage map

The tests in `Tests/Coverage` complement the existing integration and regression
tests. This is a functional coverage map, not a claim of 100% line or branch
coverage. Sample applications and benchmarks are checked by the solution build;
external storage engines and performance measurements are outside this test suite.

| Suite | Contracts exercised |
| --- | --- |
| `ChainContractTest` | All eight chain implementations, including forward/reverse ordered variants; regular and `ref Link` add/remove; relinking; foreign-owner rejection; generic and nongeneric enumeration; copying; clearing; reuse; ownership transfer; index updates |
| `ChainBehaviorTest` | Queue/stack ordering and empty operations; bidirectional links on every navigable chain; duplicate keys and bounds; list growth and randomized mutations; sliding capacity/holes/positions and read-only `First`; collection and property notifications |
| `ObservableContractTest` | Event senders, order, and arguments; moves between all positions; enumerator invalidation; reentrant and throwing subscribers; list access and copying |
| `CopyOnWriteChainTest` | RepeatableRead records linked to every chain type: in-place replacement, key changes, moves between owners, and deletion |
| `SerializationContractTest` | Empty, single-item and large Tinyhand round trips; all automatically linked chain types; independent memberships and order; Unicode data; cloning; restored links and ownership |
| `NativeAotContractTest` | Shared native/JIT checks for static registration, private and cross-assembly generic owners, unions, chains, isolation, and synchronization hash invalidation |
| `IsolationPrimitiveTest` | Every protection-state transition; concurrent protection; every data-scope result; state forwarding; disposal and deletion; semaphore acquisition and release |
| `ReadCommittedContractTest` | Acquisition modes; missing/existing/obsolete owners; timeout/token/factory forwarding; protected and forced deletion; journal policy; snapshots, including custom enumeration; store/delete traversal |
| `RepeatableReadContractTest` | Commit and rollback; immutable snapshots; concurrent writers; timeout, cancellation, and thread interruption through all three entry points; retries after a discarded record; unowned records; release lifecycle; failing stores; recursive deletion |
| `SerializableContractTest` | Store modes and lock scope; failed and throwing storage operations; lock release; snapshots; recursive deletion without blocking the caller |
| `IntegralityProtocolTest` | Result packets/counters; truncated and invalid protocol data; error replies; trimming under an `ILockProvider` lock; hash stack/pool boundaries; exact response size limits; multi-packet convergence; retention policy; broker errors/cancellation; safe reuse of shared responses |
| `GeneratorDiagnosticTest` | Roslyn driver tests for 13 diagnostic IDs; aliases; qualified attributes; nested generics; split partial declarations; partial properties; explicit interface properties; unrelated attributes; recovery after edits; resetting generator options |
| `AllocationRegressionTest` | Struct-enumerator copying and covariance; keyed queries; observable mutations without collection subscribers; deferred list storage; cached notifications; NaN equality; pooled clearing; callback additions; writer reads and unchanged assignments |
| `RepeatableWriterRegressionTest` | Multiple indexes on one member; secondary unique-key conflicts; reverted keys; repeated disposal; use after disposal; constructor and link-hook failures; custom accessor side effects |
| `RuntimeHelperTest` | Fixed-size name keys used by generated dispatch code; the shared lock-timeout setting |
| Existing suites | Generic and nested models, record classes, value-type keys, link sharing, callbacks, property accessibility/notifications, journals, object caching, Tinyhand integration and previously fixed regressions |

Randomized list tests use fixed seeds and report the seed and operation number
when membership diverges. Concurrent tests use explicit synchronization and bounded
waits. They do not depend on network services, sleeps, or performance thresholds.

The generator is both an analyzer and an aliased assembly reference in the test
project. Its runtime reference is needed by Roslyn driver tests; the alias prevents
its embedded enum definitions from conflicting with the library's public types.
Consumer compilations deliberately exclude the generator and test assemblies.

## Regressions detected by the added tests

- `ICollection.CopyTo` on ordered, unordered and sliding chains previously cast
  backing collections to an interface they did not implement.
- Canceled RepeatableRead lock acquisitions leaked the owner's semaphore count.
- RepeatableRead owner deletion cleared chains before capturing child objects.
- Shared integrality result packets incorrectly shared a decrementable reference
  counter across independent callers.
- Explicit interface properties on RepeatableRead records produced invalid writer
  properties in generated code.
- An interrupted wait or a throwing selector left the RepeatableRead owner
  permanently acquired, so it could never be released.
- A RepeatableRead record whose link hook threw during creation stayed linked, so
  later acquisitions of its key retried forever.
- `ObservableChain` raised its events with an internal collection as the sender and
  could not be combined with RepeatableRead records.
- Reading `SlidingListChain.First` moved the window past leading empty positions.
- Deleting a Serializable owner blocked the calling thread while waiting for its lock.

Each regression is exercised by the suite alongside its production fix.

The allocation and writer tests additionally cover stale secondary indexes,
self-conflicting unique-key commits, double writer release, lost synchronization
progress on error packets, throwing scope release adapters, invalid value-type
scopes, and culture-dependent writer member names. Repeatable-read tests exercise
query and acquisition overloads for missing, current, and obsolete records.

The NativeAOT additions also cover stale synchronization hashes after generated setter updates, managed integrality keys, external-only generic owner registration, inferred return types from external factories, and recursively expanding type graphs. The shared native/JIT checks exercise Tinyhand 0.149.0 with anonymous projections and unresolved nested generic owners. Run the separate published executable to validate native execution; see [NativeAOT](../README.md#nativeaot).

## Measured coverage

Measured on 2026-12-24 with `dotnet-coverage` 18.12.0 against the Debug test
assembly on Windows x64. The suite grew from **295 to 372 passing tests**.
Release tests and the published Windows NativeAOT smoke tests also passed.

| Assembly | Lines before | Lines after | Branches before | Branches after |
| --- | ---: | ---: | ---: | ---: |
| `ValueLink` | 88.69% | 98.22% | 82.87% | 98.65% |
| `ValueLinkGenerator` | 45.11% | 45.11% | 35.34% | 35.34% |

These are assembly-level rates from the Cobertura report. The generator includes
shared compiler helpers and alternate emission paths, so its remaining coverage
gap is substantial. Generated owners execute inside consumer assemblies such as
`xUnitTest`; the generator assembly's rate does not measure their runtime coverage.
Adding generated fixtures can also increase the consumer's uncovered code even
when more behavior is tested. NativeAOT execution is validated separately and is
not included in these JIT coverage percentages.

Remaining gaps include attribute definitions that only the compiler reads, defensive
branches that valid callers cannot reach, optional generator configurations, and
shared compiler helpers. These figures do not establish complete correctness or
100% coverage.

To reproduce the coverage measurement:

```powershell
dotnet tool install dotnet-coverage --version 18.12.0 --tool-path artifacts/tools
dotnet build xUnitTest/xUnitTest.csproj -c Debug
./artifacts/tools/dotnet-coverage collect "dotnet xUnitTest/bin/Debug/net11.0/xUnitTest.dll" -f cobertura -o artifacts/coverage/coverage.cobertura.xml
```

Skip installation if that tool version is already installed. Coverage output and
local tool binaries stay in the ignored `artifacts` directory.
