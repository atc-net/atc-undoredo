namespace Atc.UndoRedo.Tests;

public sealed class ModelHistoryTests
{
    private readonly UndoRedoService service = new();
    private readonly ManualTimeProvider clock = new();
    private readonly List<ModelChangedEventArgs<Plan>> changes = [];
    private readonly Plan start = new("start");
    private readonly ModelHistory<Plan> sut;

    public ModelHistoryTests()
    {
        sut = new ModelHistory<Plan>(service, start, timeProvider: clock);
        sut.Changed += (_, e) => changes.Add(e);
    }

    [Fact]
    public void ANewHistory_HasItsModel_AndNothingToUndoOrRedo()
    {
        Assert.Same(start, sut.Current);
        Assert.False(sut.CanUndo);
        Assert.False(sut.CanRedo);
    }

    [Fact]
    public void Commit_IsOneStep_ThatUndoAndRedoGoThrough()
    {
        var after = new Plan("after");

        Assert.True(sut.Commit(after, "Add wall"));

        Assert.Same(after, sut.Current);
        Assert.Single(service.UndoCommands);
        Assert.True(sut.CanUndo);

        service.Undo();

        Assert.Same(start, sut.Current);
        Assert.False(sut.CanUndo);
        Assert.True(sut.CanRedo);

        service.Redo();

        Assert.Same(after, sut.Current);
        Assert.True(sut.CanUndo);
        Assert.False(sut.CanRedo);
    }

    [Fact]
    public void Changed_TellsWhatWasDoneUndoneAndRedone()
    {
        var after = new Plan("after");
        sut.Commit(after, "Add wall");
        service.Undo();
        service.Redo();

        Assert.Equal(
            [UndoRedoActionType.Execute, UndoRedoActionType.Undo, UndoRedoActionType.Redo],
            changes.Select(x => x.ActionType));
        Assert.Equal([after, start, after], changes.Select(x => x.Model));
        Assert.All(changes, x => Assert.Equal(new ModelChange<Plan>(start, after, "Add wall"), x.Change));
    }

    [Fact]
    public void Changed_IsRaisedWhenTheModelIsAlreadyTheNewOne()
    {
        var seen = new List<Plan>();
        sut.Changed += (_, _) => seen.Add(sut.Current);
        var after = new Plan("after");

        sut.Commit(after, "Add wall");
        service.Undo();

        Assert.Equal([after, start], seen);
    }

    [Fact]
    public void Commit_HasTheNewModelAndTheStep_WhenTheServiceAndTheHistoryTellAboutIt()
    {
        var after = new Plan("after");
        Plan? modelOnStateChanged = null;
        bool? canUndoOnChanged = null;
        service.StateChanged += (_, _) => modelOnStateChanged = sut.Current;
        sut.Changed += (_, _) => canUndoOnChanged = sut.CanUndo;

        sut.Commit(after, "Add wall");

        Assert.Same(after, modelOnStateChanged);
        Assert.True(canUndoOnChanged);
    }

    [Fact]
    public void TheStep_HasTheChangeForAHistoryView()
    {
        var after = new Plan("after");
        sut.Commit(after, "Add wall");

        var step = Assert.IsType<IRichUndoCommand>(Assert.Single(service.UndoCommands), exactMatch: false);

        Assert.Equal("Add wall", step.Description);
        Assert.Equal(new ModelChange<Plan>(start, after, "Add wall"), step.Parameter);
        Assert.Equal(clock.GetUtcNow(), step.Timestamp);
        Assert.NotEqual(Guid.Empty, step.Id);
        Assert.True(step.AllowUserAction);
    }

    [Fact]
    public void Commit_OfTheSameOrAnEqualModel_IsNoStepAndNoChange()
    {
        Assert.False(sut.Commit(start, "Nothing"));
        Assert.False(sut.Commit(new Plan("start"), "Nothing"));

        Assert.Same(start, sut.Current);
        Assert.Empty(service.UndoCommands);
        Assert.Empty(changes);
    }

    [Fact]
    public void Commit_ComparesWithTheComparer()
    {
        var before = new ListPlan(["wall"]);
        var equal = new ListPlan(["wall"]);
        var other = new ListPlan(["wall", "door"]);
        Assert.NotEqual(before, equal);
        var history = new ModelHistory<ListPlan>(
            service,
            before,
            EqualityComparer<ListPlan>.Create((x, y) => x!.Items.SequenceEqual(y!.Items, StringComparer.Ordinal)));

        Assert.False(history.Commit(equal, "Nothing"));
        Assert.True(history.Commit(other, "Add door"));

        Assert.Single(service.UndoCommands);
    }

    [Fact]
    public void Commit_WhileUndoing_ShowsTheModelButIsNoStep()
    {
        var fixedUp = new Plan("fixed up");
        var isRecorded = true;
        sut.Commit(new Plan("after"), "Add wall");
        sut.Changed += (_, e) =>
        {
            if (e.ActionType == UndoRedoActionType.Undo)
            {
                isRecorded = sut.Commit(fixedUp, "Fix up");
            }
        };

        service.Undo();

        Assert.False(isRecorded);
        Assert.Same(fixedUp, sut.Current);
        Assert.Empty(service.UndoCommands);
        Assert.Single(service.RedoCommands);
    }

    [Fact]
    public void Commit_WhileRecordingIsSuspended_ShowsTheModelButIsNoStep()
    {
        var after = new Plan("after");

        using (service.SuspendRecording())
        {
            Assert.False(sut.Commit(after, "Add wall"));
        }

        Assert.Same(after, sut.Current);
        Assert.Empty(service.UndoCommands);
        Assert.Same(after, Assert.Single(changes).Model);
    }

    [Fact]
    public void Commits_InAGroup_AreUndoneTogether()
    {
        using (service.BeginGroup("Add room"))
        {
            sut.Commit(new Plan("one"), "Add wall");
            sut.Commit(new Plan("two"), "Add door");
        }

        Assert.Single(service.UndoCommands);

        service.Undo();

        Assert.Same(start, sut.Current);
    }

    [Fact]
    public void HasUnsavedChanges_FollowsTheModel()
    {
        sut.Commit(new Plan("saved"), "Add wall");
        service.MarkSaved();
        sut.Commit(new Plan("after"), "Add door");
        Assert.True(service.HasUnsavedChanges);

        service.Undo();

        Assert.False(service.HasUnsavedChanges);
    }

    [Fact]
    public void ARunOfPresses_IsOneStep_FromBeforeTheFirstToAfterTheLast()
    {
        var last = new Plan("three");
        Press("one");
        Press("two");
        Press(last, "Moved 3 mm");

        var step = Assert.IsType<IRichUndoCommand>(Assert.Single(service.UndoCommands), exactMatch: false);
        Assert.Equal("Moved 3 mm", step.Description);
        Assert.Equal(new ModelChange<Plan>(start, last, "Moved 3 mm"), step.Parameter);

        service.Undo();
        Assert.Same(start, sut.Current);

        service.Redo();
        Assert.Same(last, sut.Current);
    }

    [Fact]
    public void EveryPressOfARun_TellsItsOwnChange()
    {
        Press("one");
        Press("two");

        Assert.Equal(
            [new ModelChange<Plan>(start, new Plan("one"), "Move"), new ModelChange<Plan>(new Plan("one"), new Plan("two"), "Move")],
            changes.Select(x => x.Change));
    }

    [Fact]
    public void TheMergeWindow_IsCountedFromTheLastPress()
    {
        Press("one");
        clock.Advance(TimeSpan.FromMilliseconds(900));
        Press("two");
        clock.Advance(TimeSpan.FromMilliseconds(900));
        Press("three");
        Assert.Single(service.UndoCommands);

        clock.Advance(TimeSpan.FromSeconds(1));
        Press("four");

        Assert.Equal(2, service.UndoCommands.Count);
    }

    [Fact]
    public void TheMergeWindow_CanBeChanged()
    {
        sut.MergeWindow = TimeSpan.FromSeconds(5);
        Press("one");
        clock.Advance(TimeSpan.FromSeconds(4));
        Press("two");

        Assert.Single(service.UndoCommands);
    }

    [Fact]
    public void AnotherMergeKey_StartsAnotherRun()
    {
        sut.Commit(new Plan("one"), "Move", mergeKey: "a");
        sut.Commit(new Plan("two"), "Move", mergeKey: "b");
        sut.Commit(new Plan("three"), "Move", mergeKey: "a");

        Assert.Equal(3, service.UndoCommands.Count);
    }

    [Fact]
    public void CommitsWithoutAMergeKey_AreNeverMerged()
    {
        sut.Commit(new Plan("one"), "Add");
        sut.Commit(new Plan("two"), "Add");

        Assert.Equal(2, service.UndoCommands.Count);
    }

    [Fact]
    public void ACommitWithoutAMergeKey_EndsTheRun()
    {
        Press("one");
        sut.Commit(new Plan("two"), "Add");
        Press("three");
        Press("four");

        Assert.Equal(["Move", "Add", "Move"], service.UndoCommands.Select(x => x.Description), StringComparer.Ordinal);
    }

    [Fact]
    public void UndoAndRedo_EndTheRun()
    {
        Press("one");
        service.Undo();
        service.Redo();

        Press("two");

        Assert.Equal(2, service.UndoCommands.Count);
    }

    [Fact]
    public void UndoOfAnotherCommand_EndsTheRun()
    {
        Press("one");
        service.Execute(new UndoCommand("Another editor's change", () => { }, () => { }));
        service.Undo();

        Press("two");

        Assert.Equal(2, service.UndoCommands.Count);
    }

    [Fact]
    public void AnotherCommandInBetween_SplitsTheRun()
    {
        Press("one");
        service.Execute(new UndoCommand("Another editor's change", () => { }, () => { }));
        Press("two");
        Press("three");

        Assert.Equal(["Move", "Another editor's change", "Move"], service.UndoCommands.Select(x => x.Description), StringComparer.Ordinal);
    }

    [Fact]
    public void ASaveInARun_CanBeUndoneBackTo()
    {
        Press("one");
        service.MarkSaved();
        Press("two");
        Press("three");
        Assert.True(service.HasUnsavedChanges);

        service.Undo();

        Assert.False(service.HasUnsavedChanges);
        Assert.Equal(new Plan("one"), sut.Current);
    }

    [Fact]
    public void AChangeThatWasNotRecorded_EndsTheRun()
    {
        Press("one");

        using (service.SuspendRecording())
        {
            Press("not recorded");
        }

        Press("two");
        service.Undo();

        Assert.Equal(new Plan("not recorded"), sut.Current);
    }

    [Fact]
    public void TwoHistoriesOnOneService_KeepTheirOwnModelsAndRuns()
    {
        var other = new ModelHistory<Plan>(service, new Plan("other"), timeProvider: clock);
        Press("one");
        other.Commit(new Plan("other one"), "Move", mergeKey: "tracks");
        Press("two");
        Assert.Equal(3, service.UndoCommands.Count);

        service.Undo();
        service.Undo();

        Assert.Equal(new Plan("one"), sut.Current);
        Assert.Equal(new Plan("other"), other.Current);
    }

    [Fact]
    public void BlockUndoRedo_StopsUndoAndRedoUntilItIsDisposed()
    {
        sut.Commit(new Plan("one"), "Add");
        sut.Commit(new Plan("two"), "Add");
        service.Undo();

        using (sut.BlockUndoRedo())
        {
            Assert.False(sut.CanUndo);
            Assert.False(sut.CanRedo);
            Assert.False(service.Undo());
            Assert.False(service.Redo());
            service.UndoAll();
            service.RedoAll();
            Assert.Equal(new Plan("one"), sut.Current);
        }

        Assert.True(sut.CanUndo);
        Assert.True(sut.CanRedo);
        Assert.True(service.Undo());
        Assert.Same(start, sut.Current);
    }

    [Fact]
    public void BlockUndoRedo_StillTakesTheCommitOfTheDrop()
    {
        using (sut.BlockUndoRedo())
        {
            Assert.True(sut.Commit(new Plan("dropped"), "Move"));
        }

        Assert.True(sut.CanUndo);
    }

    [Fact]
    public void BlockUndoRedo_CanBeNested_AndDisposedTwice()
    {
        sut.Commit(new Plan("one"), "Add");
        var outer = sut.BlockUndoRedo();
        var inner = sut.BlockUndoRedo();

        inner.Dispose();
        inner.Dispose();
        Assert.False(sut.CanUndo);
        Assert.False(service.Undo());

        outer.Dispose();
        Assert.True(sut.CanUndo);
        Assert.True(service.Undo());
    }

    [Fact]
    public void NullArguments_Throw()
    {
        Assert.Throws<ArgumentNullException>("service", () => new ModelHistory<Plan>(null!, start));
        Assert.Throws<ArgumentNullException>("model", () => new ModelHistory<Plan>(service, null!));
        Assert.Throws<ArgumentNullException>("after", () => sut.Commit(null!, "Nothing"));
        Assert.Throws<ArgumentNullException>("description", () => sut.Commit(start, null!));
    }

    private void Press(string name)
        => Press(new Plan(name), "Move");

    private void Press(
        Plan after,
        string description)
        => sut.Commit(after, description, mergeKey: "tracks");

    private sealed record Plan(string Name);

    private sealed record ListPlan(IReadOnlyList<string> Items);
}