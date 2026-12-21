using Engrama.Core.Notes;
using Xunit;

namespace Engrama.Core.Tests.Fakes;

internal sealed class InMemoryNoteRepository : INoteRepository
{
    private readonly SortedDictionary<string, StoredNote> _notes = new(StringComparer.Ordinal);

    public IReadOnlyDictionary<string, StoredNote> Notes => _notes;

    public void Remove(string path) => Assert.True(_notes.Remove(path));

    public void Add(string path, string content)
    {
        Assert.True(NotePath.Parse(path).TryGetValue(out var notePath, out _));
        _notes[path] = StoredNote.Of(notePath, content);
    }

    public int Lists { get; private set; }

    public int Reads { get; private set; }

    public Task<IReadOnlyList<NotePath>> ListAsync(CancellationToken cancellationToken)
    {
        Lists++;
        return Task.FromResult<IReadOnlyList<NotePath>>([.. _notes.Values.Select(note => note.Path)]);
    }

    public Task<Result<StoredNote>> ReadAsync(NotePath path, CancellationToken cancellationToken)
    {
        Reads++;
        return Task.FromResult<Result<StoredNote>>(
            _notes.TryGetValue(path.Value, out var note) ? note : new Failure(FailureKind.NotFound, "Not found."));
    }

    public Task<Result<StoredNote>> CreateAsync(
        NotePath path, string content, string title, CancellationToken cancellationToken)
    {
        if (_notes.ContainsKey(path.Value))
        {
            return Task.FromResult<Result<StoredNote>>(new Failure(FailureKind.Conflict, "Taken."));
        }

        var note = StoredNote.Of(path, content);
        _notes[path.Value] = note;
        return Task.FromResult<Result<StoredNote>>(note);
    }

    public Task<Result<StoredNote>> UpdateAsync(
        NotePath path, string content, string expectedRevision, string title, CancellationToken cancellationToken)
    {
        if (!_notes.TryGetValue(path.Value, out var current))
        {
            return Task.FromResult<Result<StoredNote>>(new Failure(FailureKind.NotFound, "Not found."));
        }

        if (current.Revision != expectedRevision)
        {
            return Task.FromResult<Result<StoredNote>>(new Failure(FailureKind.Conflict, "Stale."));
        }

        var note = StoredNote.Of(path, content);
        _notes[path.Value] = note;
        return Task.FromResult<Result<StoredNote>>(note);
    }
}
