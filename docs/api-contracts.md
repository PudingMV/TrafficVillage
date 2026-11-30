# API Contracts

This document defines the shared interfaces and types in `TrafficVillage.Model`.
**Changes to this module require a PR review from at least one other team member.**

## Module ownership

| Module | Owner | Responsibility |
|--------|-------|----------------|
| `Model` | Szymon & Kądź | Types, interfaces, enums |
| `Utils` | Szymon & Kądź | Pure helpers (parsers, guards) |
| `Simulation` | Michał | SimulationManager, mediator/orchestrator |
| `Simulation/Engine/RoadNetwork` | Eryk | Graph, map loading, routing |
| `Simulation/Engine/Traffic` | Michał | Vehicle dynamics, queues, phases |
| `Simulation/Controllers` | Bartek | Traffic light algorithms / controllers |
| `Metrics` | Marek | Stats, experiment runner |
| `Core` | Marek | AppOrchestrator composition root |
| `Cli` | Marek | CLI entry point (`Program.cs`) |
| `Tests` | Szymon / Team | Unit and integration tests |

## Dependency rules

```
Cli → Core
Core → Simulation, Metrics, Model, Utils
Simulation → Model, Controllers, Engine
Simulation/Controllers → Model
Simulation/Engine → Model, Utils
Metrics → Model
Utils → Model
Model → (nothing)
```

**Forbidden:** Controllers → Simulation, Metrics → Simulation (during ticks).

## Core interfaces

### ITrafficController

```csharp
public interface ITrafficController
{
    ControllerRequest Decide(NetworkState state, NodeId intersectionId);
}
```

- Receives **read-only** `NetworkState` snapshots
- Returns `ControllerRequest(PhaseId DesiredPhase)` targeting a phase defined in `IntersectionDefinition.Phases` (returning `CurrentPhase` holds the active phase)
- Never mutates vehicles or intersection state directly

### IMetricsCollector

```csharp
public interface IMetricsCollector
{
    void OnTick(NetworkState state);
    void OnVehicleExited(Vehicle vehicle);
    SimulationMetrics Finalize();
}
```

- Observes simulation; **never controls** it
- Called once per tick by `SimulationManager`

### ISimulationManager

```csharp
public interface ISimulationManager
{
    IRoadNetwork Network { get; }

    SimulationResult Run(
        DemandProfile demand,
        IReadOnlyDictionary<NodeId, ITrafficController> controllers,
        IMetricsCollector metrics,
        SimulationConfig config);
}
```

Single integration anchor for the simulation engine, owns `IRoadNetwork` and `IRoutePlanner`.

### IRoadNetwork / IRoutePlanner

```csharp
public interface IRoadNetwork
{
    INode? GetNodeById(NodeId id);
    Edge? GetEdgeByRelatedNodeIds(NodeId source, NodeId destination);
    IReadOnlyCollection<IntersectionDefinition> Intersections { get; }
    bool TryGetIntersection(NodeId id, [MaybeNullWhen(false)] out IntersectionDefinition intersection);
}

public interface IRoutePlanner
{
    IReadOnlyList<EdgeId> FindRoute(NodeId origin, NodeId destination);
}

public interface IMapLoader
{
    IRoadNetwork Load(string path);
}

public interface IDemandLoader
{
    DemandProfile Load(string path);
}
```

## Intersection model (v0)

- Streets are directed `Edge`s. A two-way street is two edges.
- A `Movement` is one path through a junction: incoming edge to outgoing edge.
- Every movement has its own queue. Cars on the same road going different ways do not block each other.
- A `PhaseDefinition` is a set of movements that may be green together.
- `IntersectionDefinition.Phases` is the only list of legal phases. Controllers return a `PhaseId` from that list; they never build their own movement sets.
- A car may enter the junction only if its movement is in the current phase, the phase is `Green`, and the car is first in that movement's queue.
- `IntersectionState.QueueLengths` is keyed by `MovementId`.

### Phase generation (v1)

- Every `NodeKind.Intersection` node gets an `IntersectionDefinition`, built once in `RoadNetwork` by `IntersectionBuilder`.
- Movement = incoming edge + outgoing edge, U-turns excluded. Id format: `From-Node-To`.
- Arm order: each intersection node lists its neighbours clockwise in `ArmOrder` (graph rotation, no coordinates).
- Conflict = same exit (merge) or crossing paths, decided from `ArmOrder` (right-hand traffic).
  Movements from the same approach never conflict.
- Without `ArmOrder`, intersections with 3+ arms use one phase per approach (safe fallback).
- `Phases` = every maximal conflict-free set. `DefaultCycle` = greedy cover, every movement green at least once.
- Phase ids are `Node:P1`, `Node:P2`, ... and are stable for the same map.

## Test fakes

`tests/TrafficVillage.Tests/Fakes/FakeFourWay` implements `IRoadNetwork` and `IRoutePlanner` for one four-way junction with four hand-written phases. Pass it to `new SimulationManager(fake, fake)` in tests until real maps load.

## Immutable state records

| Type | Purpose |
|------|---------|
| `NetworkState` | Full snapshot at a point in time |
| `IntersectionState` | Live phase and queue length per movement |
| `IntersectionDefinition` | Static movements and legal phases of one junction |
| `Vehicle` | Origin, destination, route, position, wait time, stop count |
| `DemandProfile` | Origin-destination spawn rates |
| `SimulationConfig` | Seed, tick length, duration |
| `ControllerAction` | What a controller wants to do |
| `SimulationResult` | Final output of a run |
| `SimulationMetrics` | Average wait, P95, throughput, etc. |

## Per-tick flow (SimulationManager)

1. Spawn vehicles from demand
2. Build read-only `NetworkState` snapshot
3. For each intersection: `controller.Decide(state, intersectionId)`
4. Safety layer validates action
5. Apply phase transitions (Green → Red → Green)
6. Move / queue vehicles
7. `metrics.OnTick(state)`
8. Repeat until duration reached

## Phase state machine (mandatory)

```
Green → Red → Green
```

**Invariants:**
- Conflicting approaches never green simultaneously
- `minGreen` / `maxGreen` always respected

## Metrics (primary)

| Metric | Description |
|--------|-------------|
| Average wait time | Primary comparison metric |
| P95 wait time | Tail latency |
| Max queue length per approach | Congestion indicator |
| Throughput | Vehicles exited per hour |
| Stop count per vehicle | Quality of flow |

## Reproducibility

Same `(map, demand, controller, seed)` → same results.
Golden scenario tests will assert expected metric ranges.
