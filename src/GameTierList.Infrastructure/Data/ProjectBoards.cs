using System.Collections.Immutable;
using GameTierList.Core;

namespace GameTierList.Infrastructure.Data;

public sealed partial class ProjectSession
{
    // Commands only change layout. History never reverts a sidebar rename,
    // a source edit or a second board, even with identical game IDs.
    private sealed class BoardHistory
    {
        public ImmutableStack<ImmutableArray<BoardTier>> Undo = ImmutableStack<ImmutableArray<BoardTier>>.Empty;
        public ImmutableStack<ImmutableArray<BoardTier>> Redo = ImmutableStack<ImmutableArray<BoardTier>>.Empty;
    }
    private readonly Dictionary<Guid, BoardHistory> history = [];

    private string BoardName(string input, Guid? except = null)
    {
        var name = Name(input);
        if (current.Boards.Any(b => b.Id != except && b.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("Choose a unique board name.");
        return name;
    }

    public Guid CreateBoard(Guid collection, string input)
    {
        Guid id = default;
        ChangeState(state =>
        {
            var board = RankingBoard.Create(collection, BoardName(input), state.Get(collection).Snapshot);
            id = board.Id;
            return state with { Boards = state.Boards.Add(board) };
        });
        return id;
    }

    public void DeleteBoard(Guid id) => ChangeState(state =>
    {
        var board = state.Board(id);
        history.Remove(id);
        return state with { Boards = state.Boards.Remove(board) };
    });

    public void RenameBoard(Guid id, string name) => ChangeState(state =>
    {
        var board = state.Board(id);
        return ReplaceBoard(state, board, board with { Name = BoardName(name, id) });
    });

    public void MoveBoard(Guid id, int direction) => ChangeState(state =>
    {
        var board = state.Board(id);
        int index = state.Boards.IndexOf(board);
        if (direction is not (-1 or 1) || index + direction < 0 || index + direction >= state.Boards.Length) return state;
        return state with { Boards = state.Boards.RemoveAt(index).Insert(index + direction, board) };
    });

    private static ProjectState ReplaceBoard(ProjectState state, RankingBoard old, RankingBoard changed) =>
        old == changed ? state : state with { Boards = state.Boards.Replace(old, changed) };

    public void EditBoard(RankingBoard changed) => ChangeState(state =>
    {
        var board = state.Board(changed.Id);
        if (board == changed) return state;
        if (board.Cards != changed.Cards || board.CollectionId != changed.CollectionId || board.Name != changed.Name)
            throw new InvalidDataException();
        changed.Validate();
        if (!history.TryGetValue(board.Id, out var h)) history[board.Id] = h = new();
        h.Undo = h.Undo.Push(board.Tiers);
        h.Redo = ImmutableStack<ImmutableArray<BoardTier>>.Empty;
        return ReplaceBoard(state, board, changed);
    });

    public bool CanUndoBoard(Guid id) { lock (gate) return history.TryGetValue(id, out var h) && !h.Undo.IsEmpty; }
    public bool CanRedoBoard(Guid id) { lock (gate) return history.TryGetValue(id, out var h) && !h.Redo.IsEmpty; }
    public void UndoBoard(Guid id) => RestoreLayout(id, false);
    public void RedoBoard(Guid id) => RestoreLayout(id, true);

    private void RestoreLayout(Guid id, bool redo) => ChangeState(state =>
    {
        var board = state.Board(id);
        if (!history.TryGetValue(id, out var h)) return state;
        ref var source = ref (redo ? ref h.Redo : ref h.Undo);
        ref var target = ref (redo ? ref h.Undo : ref h.Redo);
        if (source.IsEmpty) return state;
        target = target.Push(board.Tiers);
        source = source.Pop(out var tiers);
        return ReplaceBoard(state, board, board with { Tiers = tiers });
    });
}
