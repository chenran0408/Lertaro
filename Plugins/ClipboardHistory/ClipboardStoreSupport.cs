using System.IO;
using Microsoft.Data.Sqlite;

namespace Lertaro.Plugins.ClipboardHistory;

/// <summary>
/// Pure mapping helpers for <see cref="ClipboardStore"/>: per-kind previews, the FTS-searchable
/// content string, truncation and hashing. No state, no database, no clipboard -- everything here is
/// unit-testable on plain data.
/// </summary>
internal static class ClipboardStoreSupport
{
    internal static bool IsImageFileName(string name) =>
        name.Length > 4 && name.EndsWith(".png", StringComparison.OrdinalIgnoreCase)
        && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;

    private const int PreviewLength = 200;
    private const int MaxListedPathsInPreview = 3;

    /// <summary>The text that goes into the content column: text as captured; for a file list the
    /// original paths so root directories, casing, and the copy order survive; empty for an
    /// image, whose pixels live on disk and whose identity is the PNG hash.</summary>
    public static string BuildContent(ClipboardEntryDraft draft) => draft.Kind switch
    {
        ClipboardEntryKind.FilePaths => draft.Content,
        ClipboardEntryKind.Image => string.Empty,
        _ => draft.Content,
    };

    /// <summary>The single-line list preview. Language-neutral by design: the panel wraps labels
    /// around it where it needs to.</summary>
    public static string BuildPreview(ClipboardEntryDraft draft)
    {
        var content = BuildContent(draft);
        if (draft.Kind == ClipboardEntryKind.Image)
            return Flatten($"{draft.ImageWidth}\u00d7{draft.ImageHeight}");
        if (draft.Kind == ClipboardEntryKind.FilePaths)
        {
            var paths = ClipboardEntryDraft.ToPathList(content);
            var names = paths.Select(Path.GetFileName).Take(MaxListedPathsInPreview);
            var prefix = paths.Length > MaxListedPathsInPreview
                ? $"{paths.Length} \u00b7 "
                : string.Empty;
            return Flatten($"{prefix}{string.Join(", ", names)}");
        }
        return BuildPlainPreview(content);
    }

    public static string BuildPlainPreview(string content)
    {
        var trimmed = content.AsSpan().Trim();
        var length = Math.Min(trimmed.Length, PreviewLength);
        if (length > 0 && char.IsHighSurrogate(trimmed[length - 1])) length--;
        return Flatten(trimmed[..length].ToString());
    }

    private static string Flatten(string text) => string.Create(text.Length, text, (output, value) =>
    {
        for (var index = 0; index < value.Length; index++)
            output[index] = char.IsWhiteSpace(value[index]) ? ' ' : value[index];
    });

    public static string TruncateText(string text, int maxLength)
    {
        if (maxLength <= 0) return string.Empty;
        if (text.Length <= maxLength) return text;
        // A cut landing between the halves of a surrogate pair backs off one char so the stored
        // text never ends in a lone high surrogate.
        var end = maxLength;
        if (char.IsHighSurrogate(text[end - 1])) end--;
        return text[..end];
    }

    public static string HashToHex(byte[] hash) => Convert.ToHexString(hash).ToLowerInvariant();

    /// <summary>Evicts oldest unpinned rows (excluding the newest row if it alone exceeds the cap)
    /// until total unpinned text + HTML + PNG bytes fit within <paramref name="maxStorageBytes"/>.</summary>
    internal static List<string> TrimStorageCap(SqliteConnection connection, SqliteTransaction transaction,
        string imagesDirectory, long maxStorageBytes)
    {
        var removedImages = new List<string>();
        if (maxStorageBytes <= 0) return removedImages;

        var rows = new List<(long Id, long Bytes, string ImagePath)>();
        long total = 0;
        using (var select = connection.CreateCommand())
        {
            select.Transaction = transaction;
            select.CommandText = """
                SELECT id, LENGTH(CAST(content AS BLOB)) + LENGTH(CAST(html AS BLOB)), image_path
                FROM clipboard_history
                WHERE pinned = 0
                ORDER BY last_seen_at_ms DESC, id DESC
                """;
            using var reader = select.ExecuteReader();
            while (reader.Read())
            {
                var id = reader.GetInt64(0);
                var bytes = reader.GetInt64(1);
                var img = reader.GetString(2);
                if (IsImageFileName(img))
                {
                    var path = Path.Combine(imagesDirectory, img);
                    if (File.Exists(path))
                    {
                        try { bytes += new FileInfo(path).Length; }
                        catch (IOException) { }
                    }
                }
                rows.Add((id, bytes, img));
                total += bytes;
            }
        }

        if (total <= maxStorageBytes) return removedImages;

        var idsToDelete = new List<long>();
        for (var i = rows.Count - 1; i >= 1 && total > maxStorageBytes; i--)
        {
            idsToDelete.Add(rows[i].Id);
            if (rows[i].ImagePath.Length > 0) removedImages.Add(rows[i].ImagePath);
            total -= rows[i].Bytes;
        }
        if (idsToDelete.Count == 0) return removedImages;

        using var delete = connection.CreateCommand();
        delete.Transaction = transaction;
        delete.CommandText = $"DELETE FROM clipboard_history WHERE id IN ({string.Join(',', idsToDelete)})";
        delete.ExecuteNonQuery();
        return removedImages;
    }
}
