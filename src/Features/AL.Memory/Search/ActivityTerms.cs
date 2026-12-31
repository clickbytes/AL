using System.Globalization;
using System.Text;
using Microsoft.Data.Sqlite;

namespace AL.Memory;

/// <summary>A temporary, contentless index for a single authorized scope. Never evaluate raw user input as FTS.</summary>
internal static class ActivityTerms
{
    internal static string Match(string input)
    {
        var words = Tokens(input).Distinct().Take(32).ToArray();
        return string.Join(" AND ", words.Select(word => $"\"{word}\"*"));
    }

    internal static void Index(SqliteConnection db, SqliteTransaction tx, ActivityPayload payload,
        SqliteCommand select, bool create, CancellationToken token)
    {
        if (create)
        {
            using var initialize = db.CreateCommand();
            initialize.Transaction = tx;
            initialize.CommandText = "CREATE VIRTUAL TABLE temp.words USING fts5(body, content='', tokenize='unicode61 remove_diacritics 2')";
            initialize.ExecuteNonQuery();
        }

        using var insert = db.CreateCommand();
        insert.Transaction = tx;
        insert.CommandText = "INSERT INTO temp.words(rowid,body) VALUES($seq,$body)";
        var sequence = insert.Parameters.Add("$seq", SqliteType.Integer);
        var body = insert.Parameters.Add("$body", SqliteType.Text);
        insert.Prepare();
        using var rows = select.ExecuteReader();
        while (rows.Read())
        {
            token.ThrowIfCancellationRequested();
            var item = payload.Read(rows);
            sequence.Value = item.Sequence;
            body.Value = string.Join(' ', Tokens(string.Join(' ', item.Title, item.Detail, item.Worktree,
                item.Operation, item.State, item.Kind, item.Target, item.Key)));
            insert.ExecuteNonQuery();
        }
    }

    private static IEnumerable<string> Tokens(string text)
    {
        var word = new StringBuilder();
        foreach (var ch in text.Normalize(NormalizationForm.FormD))
        {
            if (char.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark) continue;
            if (char.IsLetterOrDigit(ch))
            {
                word.Append(ch is 'ł' or 'Ł' ? 'l' : char.ToLowerInvariant(ch));
            }
            else if (word.Length > 0)
            {
                yield return Canonical(word.ToString());
                word.Clear();
            }
        }
        if (word.Length > 0) yield return Canonical(word.ToString());
    }

    private static string Canonical(string word) => word switch
    {
        "blad" or "bledy" or "bledow" or "bledu" or "errors" => "error",
        "niepowodzenie" or "failed" or "failure" => "failed",
        "zaliczony" or "sukces" or "passed" or "succeeded" => "passed",
        "kompilacja" or "kompilacji" or "kompilacje" => "build",
        "decyzja" or "decyzje" or "decyzji" => "decision",
        "sesja" or "sesje" or "sesji" => "session",
        "przywroc" or "przywracanie" or "przywrocono" or "odzyskiwanie" => "restore",
        "czeka" or "oczekuje" or "oczekujacy" => "waiting",
        "mikrofon" or "mikrofonu" => "microphone",
        "transkrypcja" or "transkrypcji" or "transcription" => "stt",
        _ => word
    };
}
