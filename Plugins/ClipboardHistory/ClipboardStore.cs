using System.IO;
using Microsoft.Data.Sqlite;

namespace Lertaro.Plugins.ClipboardHistory;

/// <summary>
/// SQLite-backed clipboard history storage for all entry kinds. Owns the serialization shell (one
/// SemaphoreSlim, synchronous SQLite work on the thread pool, connections opened per call so
/// corruption recovery can rename the file aside) and delegates the actual work:
/// <see cref="ClipboardStoreWriter"/> for inserts/deletes/trims, <see cref="ClipboardStoreReader"/>
/// for listing and search.
/// </summary>
/// <remarks>
/// Image pixels live as content-addressed PNG files under <paramref name="imagesDirectory"/>; the
/// writer unlinks a row's PNG when the row is deleted.
/// </remarks>
internal sealed class ClipboardStore(string databasePath, string imagesDirectory)
{
    private readonly ClipboardDatabase _database = new(databasePath, imagesDirectory);
    private readonly SemaphoreSlim _gate = new(1, 1);

    public Task InitializeAsync(CancellationToken cancellationToken = default) =>
        RunLockedAsync(InitializeCore, cancellationToken);

    internal Task InitializeImportAsync() => RunLockedAsync(() =>
    {
        ClipboardBackupSupport.ValidateDatabase(databasePath);
        _database.EnsureSchema();
    }, CancellationToken.None);

    public Task<ClipboardEntry?> AddAsync(ClipboardEntryDraft draft, string sourceProcess, string sourceWindowTitle,
        int maxEntries, int maxTextLength, long maxStorageBytes = 0, CancellationToken cancellationToken = default) =>
        RunLockedAsync(
            () => ClipboardStoreWriter.Add(_database, draft, sourceProcess ?? string.Empty,
                sourceWindowTitle ?? string.Empty, maxEntries, maxTextLength, maxStorageBytes),
            cancellationToken);

    public Task<IReadOnlyList<ClipboardEntry>> GetEntriesAsync(CancellationToken cancellationToken = default, bool includeHtml = true) =>
        RunLockedAsync<IReadOnlyList<ClipboardEntry>>(
            () => ClipboardStoreReader.GetEntries(_database, cancellationToken, includeHtml), cancellationToken);

    public Task<string> GetHtmlAsync(ClipboardEntry entry) =>
        RunLockedAsync(() => ClipboardStoreReader.GetHtml(_database, entry), CancellationToken.None);

    public Task<IReadOnlyList<ClipboardEntry>> SearchAsync(string query, CancellationToken cancellationToken = default) =>
        RunLockedAsync<IReadOnlyList<ClipboardEntry>>(
            () => ClipboardStoreReader.Search(_database, query ?? string.Empty, cancellationToken), cancellationToken);

    public Task SetPinnedAsync(long id, bool pinned, CancellationToken cancellationToken = default) =>
        RunLockedAsync(() => SetPinnedCore(id, pinned), cancellationToken);

    public Task SetNoteAsync(long id, string note, CancellationToken cancellationToken = default) =>
        RunLockedAsync(() => SetNoteCore(id, note ?? string.Empty), cancellationToken);

    public Task IncrementPasteCountAsync(long id, CancellationToken cancellationToken = default) =>
        IncrementPasteCountsAsync([id], cancellationToken);

    public Task IncrementPasteCountsAsync(IReadOnlyList<long> ids, CancellationToken cancellationToken = default) =>
        RunLockedAsync(() => IncrementPasteCountsCore(ids), cancellationToken);

    public Task DeleteAsync(long id, CancellationToken cancellationToken = default) =>
        RunLockedAsync(() => ClipboardStoreWriter.Delete(_database, id), cancellationToken);

    public Task ClearAsync(CancellationToken cancellationToken = default) =>
        RunLockedAsync(() => ClipboardStoreWriter.Clear(_database), cancellationToken);

    public Task ClearUnpinnedAsync(CancellationToken cancellationToken = default) =>
        RunLockedAsync(() => ClipboardStoreWriter.ClearUnpinned(_database), cancellationToken);

    public Task ExportAsync(string destinationZip, CancellationToken cancellationToken = default) =>
        RunLockedAsync(() => ClipboardBackupSupport.Export(databasePath, imagesDirectory, destinationZip), cancellationToken);

    public Task TrimAsync(int maxEntries, int retentionDays, int imageRetentionDays,
        long maxStorageBytes = 0, CancellationToken cancellationToken = default) =>
        RunLockedAsync(() => ClipboardStoreWriter.Trim(_database, maxEntries, retentionDays, imageRetentionDays, maxStorageBytes),
            cancellationToken);

    // The serialization shell shared by every public API: hold the gate, run the synchronous SQLite
    // work on the thread pool, always release. Split out purely to keep this file under the per-file
    // line limit; it holds no state of its own.
    private async Task RunLockedAsync(Action work, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await Task.Run(work, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<T> RunLockedAsync<T>(Func<T> work, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await Task.Run(work, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    private void InitializeCore()
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(databasePath));
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        try
        {
            _database.EnsureSchema();
        }
        catch (SqliteException ex) when (ex.SqliteErrorCode is ClipboardDatabase.SqliteCorrupt or ClipboardDatabase.SqliteNotADatabase)
        {
            _database.MoveCorruptDatabaseAside();
            _database.EnsureSchema();
        }
    }

    private void SetPinnedCore(long id, bool pinned)
    {
        using var connection = _database.OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = "UPDATE clipboard_history SET pinned = @pinned WHERE id = @id";
        command.Parameters.AddWithValue("@pinned", pinned);
        command.Parameters.AddWithValue("@id", id);
        command.ExecuteNonQuery();
    }

    private void SetNoteCore(long id, string note)
    {
        using var connection = _database.OpenConnection();
        using var command = connection.CreateCommand();
        // A targeted note update: the FTS sync trigger only reacts to content changes, so notes
        // never cost a rebuild, and promotion/deletion keep their existing semantics untouched.
        command.CommandText = "UPDATE clipboard_history SET note = @note WHERE id = @id";
        command.Parameters.AddWithValue("@note", note);
        command.Parameters.AddWithValue("@id", id);
        command.ExecuteNonQuery();
    }

    private void IncrementPasteCountsCore(IReadOnlyList<long> ids)
    {
        using var connection = _database.OpenConnection();
        using var transaction = connection.BeginTransaction();
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "UPDATE clipboard_history SET paste_count = paste_count + 1 WHERE id = @id";
        var id = command.Parameters.Add("@id", SqliteType.Integer);
        foreach (var value in ids)
        {
            id.Value = value;
            command.ExecuteNonQuery();
        }
        transaction.Commit();
    }
}
