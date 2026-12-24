# Atc.UndoRedo

A production-grade, platform-agnostic undo/redo framework for .NET.

[![NuGet Version](https://img.shields.io/nuget/v/Atc.UndoRedo.svg)](https://www.nuget.org/packages/Atc.UndoRedo)
[![NuGet Downloads](https://img.shields.io/nuget/dt/Atc.UndoRedo.svg)](https://www.nuget.org/packages/Atc.UndoRedo)
[![Build Status](https://github.com/atc-net/atc-undoredo/actions/workflows/build.yml/badge.svg)](https://github.com/atc-net/atc-undoredo/actions)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)
[![.NET 10](https://img.shields.io/badge/.NET-10.0-512BD4.svg)](https://dotnet.microsoft.com/)

## 📖 Table of contents

- [✨ Features](#-features)
- [📦 Installation](#-installation)
- [🚀 Quick start](#-quick-start)
- [🧩 Core concepts](#-core-concepts)
- [🛠️ Usage examples](#️-usage-examples)
- [🧪 Samples](#-samples)
- [✅ Testing](#-testing)
- [🗂️ Project structure](#️-project-structure)
- [📝 Changelog](#-changelog)
- [🤝 Contributing](#-contributing)
- [📄 License](#-license)

## ✨ Features

Core undo/redo:

- Dual-stack undo/redo with configurable history limit
- Thread-safe via `ReaderWriterLockSlim`
- Pure .NET with zero platform dependencies

Command composition:

- Command grouping for atomic multi-command transactions
- Command merging to coalesce rapid changes (slider drags, typing)
- Property tracking via delegate-based `PropertyChangeCommand<T>`
- Property changes of several objects at once, merged while typing or dragging, via `MergeablePropertyChangeCommand<TOwner, TValue>`
- Model history for immutable models via `ModelHistory<T>`: every change is one step, with no undo code of its own
- Rich commands carrying metadata, timestamps, and contexts

Advanced history control:

- Named snapshots for save points in history
- History serialization to persist and restore undo/redo state
- Audit logging with timestamps for all operations
- Non-linear history with branching redo paths
- Operation approval to veto undo/redo operations
- Memory-aware trimming with a configurable memory budget

## 📦 Installation

Install the NuGet package:

```bash
dotnet add package Atc.UndoRedo
```

Or add it manually to your `.csproj`:

```xml
<PackageReference Include="Atc.UndoRedo" Version="1.0.0" />
```

Target framework: `net10.0`.

## 🚀 Quick start

```csharp
using Atc.UndoRedo.Commands;
using Atc.UndoRedo.Services;

var list = new List<string>();
var service = new UndoRedoService();

service.Execute(new UndoCommand(
    description: "Add item",
    execute: () => list.Add("Hello"),
    unExecute: () => list.Remove("Hello")));

service.Undo(); // list is empty
service.Redo(); // list contains "Hello"
```

## 🧩 Core concepts

### `IUndoCommand` / `UndoCommand`

The fundamental command contract (`Description`, `Execute()`, `UnExecute()`). `UndoCommand` is a delegate-based implementation for the common case. See `src/Atc.UndoRedo/Interfaces/IUndoCommand.cs` and `src/Atc.UndoRedo/Commands/UndoCommand.cs`.

### `PropertyChangeCommand<T>`

A pre-built command for reverting a single property change from `oldValue` to `newValue`. See `src/Atc.UndoRedo/Commands/PropertyChangeCommand.cs`.

### `MergeablePropertyChangeCommand<TOwner, TValue>`

Gives a property of one or more objects a new value as one undo step, and gives every object its own old value back on undo. A following command for the same property of the same objects joins the step. See `src/Atc.UndoRedo/Commands/MergeablePropertyChangeCommand.cs`.

### `UndoCommandGroup`

Wraps a list of commands into a single atomic undo unit. Forward order on execute, reverse order on un-execute. See `src/Atc.UndoRedo/Commands/UndoCommandGroup.cs`.

### `IMergeableUndoCommand`

Extends `IUndoCommand` with a `MergeId` and `TryMergeWith(...)` so consecutive compatible commands (typing, slider drags) collapse into one undo step. See `src/Atc.UndoRedo/Interfaces/IMergeableUndoCommand.cs`.

### `IRichUndoCommand` / `RichUndoCommand`

Commands that carry extra metadata (id, timestamp, parameter, data, image, user-action flag, contexts). See `src/Atc.UndoRedo/Commands/RichUndoCommand.cs`.

### `ModelHistory<T>`

Undo and redo for an immutable model, such as a record. Each `Commit` records the model before and after as one step on an `IUndoRedoService`, and `Changed` tells which model to show. See `src/Atc.UndoRedo/Services/ModelHistory.cs`.

### `UndoRedoService`

The orchestrator. Exposes `Execute`, `Undo`, `Redo`, `Clear`, `BeginGroup`, `SuspendRecording`, snapshots, serialization, approvers, events, and `CanUndo`/`CanRedo` state. See `src/Atc.UndoRedo/Services/UndoRedoService.cs`.

## 🛠️ Usage examples

### Command grouping

`BeginGroup` returns an `IDisposable` scope. Any command executed inside the scope is collapsed into a single undo step when the scope disposes.

```csharp
using (service.BeginGroup("Rename and move"))
{
    service.Execute(renameCommand);
    service.Execute(moveCommand);
}

service.Undo(); // reverts both in one step
```

### Property tracking

```csharp
var person = new Person { Name = "Ada" };
var oldName = person.Name;
var newName = "Grace";

service.Execute(new PropertyChangeCommand<string>(
    description: "Rename person",
    setter: v => person.Name = v,
    oldValue: oldName,
    newValue: newName));
```

### Property changes of several objects

Create the command before the property is changed: it reads the old values itself. Typing "Hello" into a property grid is one undo step, also when several shapes are selected. A value that every object already has is no step.

```csharp
service.Execute(new MergeablePropertyChangeCommand<Shape, string>(
    description: "Change text",
    propertyName: nameof(Shape.Text),
    owners: selectedShapes,
    getter: x => x.Text,
    setter: (x, value) => x.Text = value,
    newValue: "Hello"));
```

### Model history

```csharp
public sealed record Drawing(string Name, int X);

var service = new UndoRedoService();
var history = new ModelHistory<Drawing>(service, new Drawing("Plan", X: 0));

history.Changed += (_, e) =>
{
    Show(e.Model);
    StatusText = e.ActionType switch
    {
        UndoRedoActionType.Undo => $"Undone: {e.Change.Description}",
        UndoRedoActionType.Redo => $"Redone: {e.Change.Description}",
        _ => e.Change.Description,
    };
};

history.Commit(history.Current with { Name = "Floor plan" }, "Rename");
service.Undo(); // history.Current is the first drawing again
```

Commits with the same `mergeKey`, each within `MergeWindow` (one second by default) of the one before, are one step. Use it for arrow-key moves:

```csharp
history.Commit(history.Current with { X = history.Current.X + 1 }, "Move", mergeKey: "move:shape-1");
```

Block undo and redo while something is dragged, and commit the drop as one step. Keep the previews in the view: `history.Current` stays the drawing from before the drag until the commit.

```csharp
var drag = history.BlockUndoRedo(); // on press

Show(preview);                      // on move, without committing it

if (!history.Commit(dropped, "Move")) // on drop
{
    Show(history.Current);          // dropped where it was: put the preview away
}

drag.Dispose();
```

To cancel the drag, show `history.Current` and dispose the block.

A commit of an equal model is no step. Records that hold lists are only equal when they share the lists, so give the history a comparer for those:

```csharp
var history = new ModelHistory<Plan>(
    service,
    plan,
    EqualityComparer<Plan>.Create((a, b) => a!.Walls.SequenceEqual(b!.Walls)));
```

### Command merging

Implement `IMergeableUndoCommand`; successive commands with the same `MergeId` can fold into one.

```csharp
public sealed class SliderChangeCommand : IMergeableUndoCommand
{
    public string Description => "Slider change";
    public int MergeId => 42;
    public bool IsObsolete => false;

    public void Execute() { /* apply newValue */ }
    public void UnExecute() { /* restore oldValue */ }

    public bool TryMergeWith(IUndoCommand other)
        => other is SliderChangeCommand next && /* update newValue from next */ true;
}
```

A command never merges into the step that marks the save point (`MarkSaved`) or a snapshot, so `HasUnsavedChanges` and `RestoreSnapshot` stay right.

### Named snapshots

```csharp
var snapshot = service.CreateSnapshot("Before refactor");
// ... user performs several actions ...
service.RestoreSnapshot(snapshot); // jumps history back to the snapshot
```

### History serialization

Commands that should survive a save must implement `ISerializableUndoCommand`. Provide an `IUndoCommandDeserializer` on load.

```csharp
using var fs = File.Create("history.bin");
service.SaveHistory(fs);

using var fsIn = File.OpenRead("history.bin");
service.LoadHistory(fsIn, myDeserializer);
```

### Audit logging

```csharp
var logger = new UndoRedoAuditLogger();
var service = new UndoRedoService { AuditLogger = logger };

service.Execute(command);
foreach (var entry in logger.Entries)
{
    Console.WriteLine($"{entry.Timestamp:O} {entry.ActionType} {entry.Description}");
}
```

### Operation approval

```csharp
public sealed class ConfirmDestructive : IUndoOperationApprover
{
    public bool ApproveUndo(IUndoCommand command) => Prompt(command);
    public bool ApproveRedo(IUndoCommand command) => Prompt(command);

    private static bool Prompt(IUndoCommand c) => /* show dialog */ true;
}

service.RegisterApprover(new ConfirmDestructive());
```

### Memory budget

`MaxHistorySize` caps command count; `MaxHistoryMemory` (bytes) caps estimated memory. Commands that implement `IMemoryAwareUndoCommand` contribute their `EstimatedMemoryBytes` to the budget.

```csharp
var service = new UndoRedoService
{
    MaxHistorySize = 500,
    MaxHistoryMemory = 64 * 1024 * 1024, // 64 MiB
};
```

## 🧪 Samples

Three sample projects live under `sample/`:

- `Atc.UndoRedo.Sample.BlazorServer` — Blazor Server host. Run with `dotnet run --project sample/Atc.UndoRedo.Sample.BlazorServer` and open [https://localhost:18774](https://localhost:18774).
- `Atc.UndoRedo.Sample.BlazorWasm` — Blazor WebAssembly host. Run with `dotnet run --project sample/Atc.UndoRedo.Sample.BlazorWasm` and open [https://localhost:18775](https://localhost:18775).
- `Atc.UndoRedo.Sample.SharedDemo` — Razor class library shared by both hosts; contains the demo pages.

The demo pages cover:

- `BasicUndoRedo` — core `Execute`/`Undo`/`Redo` over a list.
- `CommandGrouping` — multi-command atomic transactions.
- `MergeableCommands` — coalescing rapid changes into one undo step.
- `PropertyTracking` — property-level change recording.
- `MultipleObjects` — one property of several selected objects changed as one step, with `MergeablePropertyChangeCommand<TOwner, TValue>`.
- `ImmutableModel` — a small drawing canvas on `ModelHistory<T>`: dragging, merged arrow-key moves, and a save point.
- `HistoryViewer` — inspecting the undo and redo stacks live.

## ✅ Testing

Tests use **xUnit v3** and live under `test/Atc.UndoRedo.Tests`. Run the full suite from the repository root:

```bash
dotnet test
```

## 🗂️ Project structure

```text
atc-undoredo/
├── src/
│   └── Atc.UndoRedo/              # The library
├── sample/
│   ├── Atc.UndoRedo.Sample.BlazorServer/
│   ├── Atc.UndoRedo.Sample.BlazorWasm/
│   └── Atc.UndoRedo.Sample.SharedDemo/
├── test/
│   └── Atc.UndoRedo.Tests/        # xUnit v3 test suite
├── Atc.UndoRedo.slnx
├── Directory.Build.props          # Shared build config, analyzers, versioning
├── CHANGELOG.md
└── README.md
```

## 📝 Changelog

See [`CHANGELOG.md`](CHANGELOG.md). The project follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and [Semantic Versioning](https://semver.org/), with releases driven by [release-please](https://github.com/googleapis/release-please).

## 🤝 Contributing

Issues and pull requests are welcome. Please open a [GitHub issue](https://github.com/atc-net/atc-undoredo/issues) to discuss larger changes before submitting a PR.

## 📄 License

Licensed under the [MIT License](LICENSE).
