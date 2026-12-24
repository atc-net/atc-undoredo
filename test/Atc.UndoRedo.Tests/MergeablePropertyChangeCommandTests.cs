namespace Atc.UndoRedo.Tests;

public sealed class MergeablePropertyChangeCommandTests
{
    private readonly UndoRedoService service = new();

    [Fact]
    public void Execute_GivesEveryOwnerTheNewValue()
    {
        var a = new Shape { Name = "a" };
        var b = new Shape { Name = "b" };

        SetName([a, b], "new").Execute();

        Assert.Equal("new", a.Name);
        Assert.Equal("new", b.Name);
    }

    [Fact]
    public void UnExecute_GivesEveryOwnerItsOwnOldValueBack()
    {
        var a = new Shape { Name = "a" };
        var b = new Shape { Name = "b" };
        var command = SetName([a, b], "new");
        command.Execute();

        command.UnExecute();

        Assert.Equal("a", a.Name);
        Assert.Equal("b", b.Name);
    }

    [Fact]
    public void Typing_IsOneStep_FromTheFirstOldValueToTheLastNewValue()
    {
        var a = new Shape { Name = "a" };
        var b = new Shape { Name = "b" };

        service.Execute(SetName([a, b], "n"));
        service.Execute(SetName([a, b], "ne"));
        service.Execute(SetName([a, b], "new"));

        Assert.Single(service.UndoCommands);
        service.Undo();
        Assert.Equal("a", a.Name);
        Assert.Equal("b", b.Name);
        service.Redo();
        Assert.Equal("new", a.Name);
        Assert.Equal("new", b.Name);
    }

    [Fact]
    public void TryMergeWith_TakesTheNewerDescription()
    {
        var a = new Shape();
        var command = SetName([a], "n", "Name: n");

        var result = command.TryMergeWith(SetName([a], "ne", "Name: ne"));

        Assert.True(result);
        Assert.Equal("Name: ne", command.Description);
    }

    [Fact]
    public void AnotherProperty_IsAStepOfItsOwn()
    {
        var a = new Shape();

        service.Execute(SetName([a], "new"));
        service.Execute(SetNote([a], "new"));

        Assert.Equal(2, service.UndoCommands.Count);
    }

    [Fact]
    public void TryMergeWith_AnotherProperty_ReturnsFalse()
    {
        var a = new Shape();

        Assert.False(SetName([a], "new").TryMergeWith(SetNote([a], "new")));
    }

    [Fact]
    public void OtherOwners_AreAStepOfTheirOwn()
    {
        var a = new Shape();
        var b = new Shape();

        service.Execute(SetName([a], "new"));
        service.Execute(SetName([a, b], "newer"));
        service.Execute(SetName([b], "newest"));

        Assert.Equal(3, service.UndoCommands.Count);
    }

    [Fact]
    public void TryMergeWith_FewerOwners_ReturnsFalse()
    {
        var a = new Shape();
        var b = new Shape();

        Assert.False(SetName([a, b], "new").TryMergeWith(SetName([a], "newer")));
    }

    [Fact]
    public void TryMergeWith_AnEqualButDifferentOwner_ReturnsFalse()
    {
        var a = new Tag("same");
        var b = new Tag("same");

        Assert.Equal(a, b);
        Assert.False(SetText(a).TryMergeWith(SetText(b)));

        static MergeablePropertyChangeCommand<Tag, string> SetText(Tag tag)
            => new("Text", nameof(Tag.Text), [tag], x => x.Text, (x, v) => x.Text = v, "new");
    }

    [Fact]
    public void TryMergeWith_AnotherKindOfCommand_ReturnsFalse()
    {
        var command = SetName([new Shape()], "new");

        Assert.False(command.TryMergeWith(new MergeableTestCommand(command.MergeId, value: 1)));
    }

    [Fact]
    public void AValueThatEveryOwnerHasAlready_IsNoStep()
    {
        var a = new Shape { Name = "same" };
        var b = new Shape { Name = "same" };

        service.Execute(SetName([a, b], "same"));

        Assert.False(service.CanUndo);
    }

    [Fact]
    public void AValueThatOnlySomeOwnersHave_IsAStep()
    {
        var a = new Shape { Name = "same" };
        var b = new Shape { Name = "other" };

        service.Execute(SetName([a, b], "same"));

        Assert.True(service.CanUndo);
    }

    [Fact]
    public void NoOwners_IsNoStep()
    {
        service.Execute(SetName([], "new"));

        Assert.False(service.CanUndo);
    }

    [Fact]
    public void ChangingTheOwnersListAfterwards_DoesNotChangeTheStep()
    {
        var a = new Shape { Name = "a" };
        var b = new Shape { Name = "b" };
        var selection = new List<Shape> { a };
        var command = SetName(selection, "new");

        selection.Add(b);
        command.Execute();
        command.UnExecute();

        Assert.Equal("a", a.Name);
        Assert.Equal("b", b.Name);
    }

    [Fact]
    public void Constructor_NullArguments_Throw()
    {
        Assert.Throws<ArgumentNullException>("description", () => Create(description: null));
        Assert.Throws<ArgumentNullException>("propertyName", () => Create(propertyName: null));
        Assert.Throws<ArgumentNullException>("owners", () => new MergeablePropertyChangeCommand<Shape, string>("d", "p", null!, x => x.Name, (_, _) => { }, "v"));
        Assert.Throws<ArgumentNullException>("getter", () => new MergeablePropertyChangeCommand<Shape, string>("d", "p", [], null!, (_, _) => { }, "v"));
        Assert.Throws<ArgumentNullException>("setter", () => new MergeablePropertyChangeCommand<Shape, string>("d", "p", [], x => x.Name, null!, "v"));

        static MergeablePropertyChangeCommand<Shape, string> Create(
            string? description = "d",
            string? propertyName = "p")
            => new(description!, propertyName!, [], x => x.Name, (_, _) => { }, "v");
    }

    private static MergeablePropertyChangeCommand<Shape, string> SetName(
        IReadOnlyList<Shape> shapes,
        string value,
        string description = "Name")
        => new(description, nameof(Shape.Name), shapes, x => x.Name, (x, v) => x.Name = v, value);

    private static MergeablePropertyChangeCommand<Shape, string> SetNote(
        IReadOnlyList<Shape> shapes,
        string value)
        => new("Note", nameof(Shape.Note), shapes, x => x.Note, (x, v) => x.Note = v, value);

    private sealed class Shape
    {
        public string Name { get; set; } = string.Empty;

        public string Note { get; set; } = string.Empty;
    }

    private sealed record Tag(string Text)
    {
        public string Text { get; set; } = Text;
    }
}