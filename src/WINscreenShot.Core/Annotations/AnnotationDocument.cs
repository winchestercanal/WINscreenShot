using System.Collections.Immutable;

namespace WINscreenShot.Core.Annotations;

/// <summary>Lista de anotações, de baixo para cima, com histórico ilimitado.</summary>
public sealed class AnnotationDocument
{
    private readonly Stack<ImmutableList<Annotation>> _undo = new();
    private readonly Stack<ImmutableList<Annotation>> _redo = new();
    private string? _lastMerge;

    public ImmutableList<Annotation> Items { get; private set; } = [];
    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;

    public Annotation? Find(Guid? id) => id is { } g ? Items.Find(a => a.Id == g) : null;

    /// <summary>Acrescenta ou substitui pelo Id.</summary>
    /// <param name="merge">Edições seguidas com a mesma chave viram um único passo do desfazer.</param>
    public void Put(Annotation annotation, string? merge = null)
    {
        int i = Items.FindIndex(a => a.Id == annotation.Id);
        if (i >= 0 && Items[i] == annotation) return;
        Change(i < 0 ? Items.Add(annotation) : Items.SetItem(i, annotation), merge);
    }

    public void Remove(Guid id)
    {
        int i = Items.FindIndex(a => a.Id == id);
        if (i >= 0) Change(Items.RemoveAt(i), null);
    }

    /// <summary>Muda vários itens em um único passo do desfazer.</summary>
    public void Apply(Func<ImmutableList<Annotation>, ImmutableList<Annotation>> change, string? merge = null)
    {
        var items = change(Items);
        if (!items.SequenceEqual(Items)) Change(items, merge);
    }

    public void Undo() => Swap(_undo, _redo);
    public void Redo() => Swap(_redo, _undo);

    /// <summary>Encerra a junção: a próxima edição será um novo passo do desfazer.</summary>
    public void Seal() => _lastMerge = null;

    private void Change(ImmutableList<Annotation> items, string? merge)
    {
        if (merge is null || merge != _lastMerge) _undo.Push(Items);
        _lastMerge = merge;
        _redo.Clear();
        Items = items;
    }

    private void Swap(Stack<ImmutableList<Annotation>> from, Stack<ImmutableList<Annotation>> to)
    {
        if (from.Count == 0) return;
        to.Push(Items);
        Items = from.Pop();
        _lastMerge = null;
    }
}
