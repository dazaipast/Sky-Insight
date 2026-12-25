using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.Json;
using ClosedXML.Excel;
using Microsoft.Data.Sqlite;
using Microsoft.VisualBasic.FileIO;

namespace SkyInsight;

public record BookRow(int line, string key, string value, string unit, string category, string code, string note)
{
    internal string Identity => code.Length > 0 ? "id:" + code : $"key:{category.Length}:{category}{key}";
}

public record BookVersion(string id, string name, int version, string date, string file,
    string[] mapping, BookRow[] rows, string created, string actor);

public static class BookFile
{
    public static object Read(string path)
    {
        if (new FileInfo(path).Length > 16_000_000)
            throw new InvalidOperationException("Размер файла превышает 16 МБ.");
        var lines = new List<(int line, string[] cells)>();
        int size = 0;
        void Add(int number, string[] cells)
        {
            if (cells.All(string.IsNullOrWhiteSpace)) return;
            size += cells.Sum(c => c.Length);
            if (cells.Length > 64 || lines.Count >= 10001 || size > 2_000_000)
                throw new InvalidOperationException("Допустимо до 10 000 записей, 64 столбцов и 2 млн символов.");
            lines.Add((number, cells.Select(c => c.Trim()).ToArray()));
        }
        switch (Path.GetExtension(path).ToLowerInvariant())
        {
            case ".xlsx":
                using (var zip = ZipFile.OpenRead(path))
                    if (zip.Entries.Sum(e => e.Length) > 80_000_000)
                        throw new InvalidOperationException("Распакованная книга превышает 80 МБ.");
                using (var book = new XLWorkbook(path))
                {
                    var sheet = book.Worksheets.First();
                    var width = sheet.LastColumnUsed()?.ColumnNumber() ?? 0;
                    if (width > 64) throw new InvalidOperationException("В первом листе больше 64 столбцов.");
                    foreach (var row in sheet.RowsUsed())
                    {
                        if (row.CellsUsed().Any(c => c.HasFormula))
                            throw new InvalidOperationException($"Строка {row.RowNumber()} содержит формулу. Вставьте готовые значения.");
                        Add(row.RowNumber(), Enumerable.Range(1, width).Select(i => row.Cell(i).GetFormattedString()).ToArray());
                    }
                }
                break;
            case ".csv":
                var header = File.ReadLines(path, new UTF8Encoding(false, true)).FirstOrDefault(s => !string.IsNullOrWhiteSpace(s)) ?? "";
                using (var csv = new TextFieldParser(path, new UTF8Encoding(false, true)))
                {
                    csv.SetDelimiters(new[] { ";", ",", "\t" }.MaxBy(d => header.Count(c => c == d[0]))!);
                    try
                    {
                        while (!csv.EndOfData)
                        {
                            int number = (int)csv.LineNumber;
                            Add(number, csv.ReadFields()!);
                        }
                    }
                    catch (MalformedLineException ex) { throw new InvalidOperationException($"Ошибка CSV в строке {ex.LineNumber}."); }
                }
                break;
            default: throw new InvalidOperationException("Выберите XLSX или CSV в UTF-8.");
        }
        if (lines.Count < 2) throw new InvalidOperationException("Нужны заголовки и хотя бы одна строка данных.");
        var headers = lines[0].cells;
        foreach (var row in lines)
            if (row.cells.Length != headers.Length)
                throw new InvalidOperationException($"Строка {row.line}: число столбцов отличается от заголовка.");
        return new { file = Path.GetFileName(path), headers, rows = lines.Skip(1).Select(r => new { r.line, r.cells }) };
    }
}

public sealed partial class ReferenceStore
{
    private SqliteConnection OpenBooks()
    {
        var db = Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS reference_books(
                id TEXT, version INTEGER, start TEXT, payload TEXT NOT NULL, PRIMARY KEY(id, version));
            CREATE TABLE IF NOT EXISTS reference_links(
                regulation TEXT, book TEXT, PRIMARY KEY(regulation, book));
            """;
        cmd.ExecuteNonQuery();
        return db;
    }

    public object Books()
    {
        using var db = OpenBooks();
        using var cmd = db.CreateCommand();
        cmd.CommandText = """
            SELECT id, version, start, json_extract(payload,'$.name'), json_array_length(payload,'$.rows'),
                   json_extract(payload,'$.file'), json_extract(payload,'$.created')
            FROM reference_books ORDER BY version DESC
            """;
        var versions = new List<object>();
        using (var reader = cmd.ExecuteReader())
            while (reader.Read())
                versions.Add(new { id = reader.GetString(0), version = reader.GetInt32(1), date = reader.GetString(2),
                    name = reader.GetString(3), count = reader.GetInt32(4), file = reader.GetString(5), created = reader.GetString(6) });
        cmd.CommandText = "SELECT regulation,book FROM reference_links";
        var links = new List<object>();
        using (var reader = cmd.ExecuteReader())
            while (reader.Read()) links.Add(new { regulation = reader.GetString(0), book = reader.GetString(1) });
        return new { versions, links };
    }

    public BookVersion Version(string id, int version)
    {
        using var db = OpenBooks();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT payload FROM reference_books WHERE id=$id AND version=$version";
        cmd.Parameters.AddWithValue("$id", id);
        cmd.Parameters.AddWithValue("$version", version);
        return JsonSerializer.Deserialize<BookVersion>((string?)cmd.ExecuteScalar()
            ?? throw new InvalidOperationException("Версия не найдена."))!;
    }

    public BookVersion Publish(BookVersion input)
    {
        if (input.rows.Length is < 1 or > 10000 || string.IsNullOrWhiteSpace(input.name) || input.name.Length > 240 ||
            !DateOnly.TryParseExact(input.date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
            throw new InvalidOperationException("Проверьте название, дату и количество строк.");
        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var lines = new HashSet<int>();
        foreach (var row in input.rows)
        {
            if (string.IsNullOrWhiteSpace(row.key) || string.IsNullOrWhiteSpace(row.value) ||
                row.key.Length > 240 || row.value.Length > 2000 || row.unit.Length > 120 ||
                row.category.Length > 240 || row.code.Length > 240 || row.note.Length > 2000 ||
                row.line < 1 || !lines.Add(row.line) || !keys.Add(row.Identity))
                throw new InvalidOperationException($"Строка {row.line}: проверьте длину полей, название, значение и дубликаты.");
        }
        var book = input with { id = input.id == "" ? Guid.NewGuid().ToString() : input.id,
            version = input.version + 1, created = DateTimeOffset.Now.ToString("O"), actor = Environment.UserName };
        using var db = OpenBooks();
        using var tx = db.BeginTransaction();
        using var cmd = db.CreateCommand();
        cmd.Transaction = tx;
        cmd.Parameters.AddWithValue("$id", book.id);
        cmd.CommandText = "SELECT version,start FROM reference_books WHERE id=$id ORDER BY version DESC LIMIT 1";
        using (var reader = cmd.ExecuteReader())
        {
            var exists = reader.Read();
            if ((exists ? reader.GetInt32(0) : 0) != input.version || exists != (input.id != ""))
                throw new InvalidOperationException("Справочник изменился. Откройте предпросмотр заново.");
            if (exists && string.CompareOrdinal(input.date, reader.GetString(1)) < 0)
                throw new InvalidOperationException("Дата раньше последней версии. Выберите более позднюю дату.");
        }
        cmd.CommandText = "INSERT INTO reference_books VALUES($id,$version,$start,$payload)";
        cmd.Parameters.AddWithValue("$version", book.version);
        cmd.Parameters.AddWithValue("$start", book.date);
        cmd.Parameters.AddWithValue("$payload", JsonSerializer.Serialize(book));
        cmd.ExecuteNonQuery();
        AppendAudit(db, tx, "Публикация справочника", book.id + " v" + book.version);
        tx.Commit();
        return book;
    }

    public void Link(string regulation, string[] ids)
    {
        using var db = OpenBooks();
        using var tx = db.BeginTransaction();
        using var cmd = db.CreateCommand();
        cmd.Transaction = tx;
        cmd.Parameters.AddWithValue("$rule", regulation);
        cmd.CommandText = "SELECT 1 FROM regulations WHERE id=$rule AND archived=0";
        if (cmd.ExecuteScalar() == null) throw new InvalidOperationException("Регламент недоступен.");
        cmd.CommandText = "DELETE FROM reference_links WHERE regulation=$rule";
        cmd.ExecuteNonQuery();
        cmd.CommandText = "INSERT INTO reference_links SELECT $rule,$book WHERE EXISTS(SELECT 1 FROM reference_books WHERE id=$book)";
        var param = cmd.Parameters.Add("$book", SqliteType.Text);
        foreach (var id in ids.Distinct())
        {
            param.Value = id;
            if (cmd.ExecuteNonQuery() != 1) throw new InvalidOperationException("Справочник недоступен.");
        }
        AppendAudit(db, tx, "Привязка справочников", regulation + " " + string.Join(",", ids));
        tx.Commit();
    }

    // Keep the full snapshot on the job. For large books rank rows by terms in the conversation.
    public static string ForPrompt(string snapshot, string transcript, string regulation)
    {
        int budget = 200000 - transcript.Length - regulation.Length;
        if (snapshot.Length <= budget || budget < 2) return snapshot;
        var facts = JsonSerializer.Deserialize<List<ReferenceFact>>(snapshot)!;
        if (!facts.Any(f => f.id.Contains(':'))) return snapshot;
        static IEnumerable<string> Terms(string text) => System.Text.RegularExpressions.Regex
            .Matches(text.ToLowerInvariant(), @"[\p{L}\d]+").Select(m => m.Value)
            .Where(s => s.Length >= 3 || char.IsDigit(s[0])).Distinct();
        var spoken = Terms(transcript).ToHashSet();
        var required = Terms(regulation).ToHashSet();
        var ranked = facts.Select(f => new {
            fact = f,
            score = Terms(f.key).Sum(t => (spoken.Contains(t) ? 3 : 0) + (required.Contains(t) ? 1 : 0))
        }).Where(x => x.score > 0 || !x.fact.id.Contains(':')).OrderByDescending(x => x.score);
        var selected = new List<string>();
        int used = 2;
        foreach (var match in ranked)
        {
            var json = JsonSerializer.Serialize(match.fact);
            if (used + json.Length + 1 > budget) break;
            selected.Add(json);
            used += json.Length + 1;
        }
        return "[" + string.Join(",", selected) + "]";
    }

    public IReadOnlyList<ReferenceFact> Snapshot(string date, string regulation)
    {
        var facts = ForDate(date).ToList();
        if (date.Length < 10 || regulation.Length == 0) return facts;
        using var db = OpenBooks();
        using var cmd = db.CreateCommand();
        cmd.CommandText = """
            SELECT b.payload FROM reference_links l JOIN reference_books b ON l.book=b.id
            WHERE l.regulation=$rule AND b.version=(
                SELECT max(version) FROM reference_books WHERE id=b.id AND start<=$date)
            """;
        cmd.Parameters.AddWithValue("$rule", regulation);
        cmd.Parameters.AddWithValue("$date", date[..10]);
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            var book = JsonSerializer.Deserialize<BookVersion>(reader.GetString(0))!;
            foreach (var row in book.rows)
            {
                var key = string.Join(" / ", new[] { row.category, row.key, row.code }.Where(s => s.Length > 0));
                var source = $"{book.name} · v{book.version} · {book.file} · строка {row.line}";
                if (row.note.Length > 0) source += " · " + row.note;
                facts.Add(new ReferenceFact($"{book.id}:{book.version}:{row.line}", key, book.version, row.value,
                    row.unit, source, book.date, "", book.created, book.actor));
            }
        }
        return facts;
    }
}
