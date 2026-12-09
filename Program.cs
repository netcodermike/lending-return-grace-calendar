using System.Text.Json;
using System.Globalization;
using System.Text.Json.Serialization;

try
{
    if (args.Length is < 1 or > 2 || args.Length == 2 && args[1] != "--summary")
        throw new ArgumentException("Usage: dotnet App.dll input.json [--summary]");
    string path = Path.GetFullPath(args[0]);
    using var data = JsonDocument.Parse(File.ReadAllText(path));
    var options = new JsonSerializerOptions { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    object report = Analyze(data.RootElement);
    if (args.Length == 2)
    {
        System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
        foreach (string line in Summary(JsonSerializer.SerializeToElement(report, options)))
            Console.WriteLine(line);
    }
    else
    {
        Console.WriteLine(JsonSerializer.Serialize(report, options));
    }
    return 0;
}
catch (Exception error) when (error is IOException or JsonException or FormatException
                               or ArgumentException or InvalidOperationException
                               or KeyNotFoundException or ArithmeticException or UnauthorizedAccessException)
{
    Console.Error.WriteLine(error.Message);
    return 2;
}

static string RequiredText(JsonElement item, string property)
{
    string? value = item.GetProperty(property).GetString();
    if (string.IsNullOrWhiteSpace(value))
        throw new ArgumentException($"{property} needs a value.");
    return value;
}

static object Analyze(JsonElement input)
{
    DateOnly? asOf = input.TryGetProperty("asOf", out JsonElement reference)
        ? ParseDate(reference.GetString()) : null;
    var closedWeekdays = new HashSet<DayOfWeek>();
    foreach (JsonElement entry in input.GetProperty("closedWeekdays").EnumerateArray())
    {
        string? name = entry.GetString();
        if (!Enum.GetNames<DayOfWeek>().Contains(name, StringComparer.OrdinalIgnoreCase)
            || !Enum.TryParse(name, true, out DayOfWeek weekday))
            throw new ArgumentException($"Unknown closed weekday: {name}.");
        closedWeekdays.Add(weekday);
    }
    if (closedWeekdays.Count == 7)
        throw new ArgumentException("At least one weekday must be open.");
    var closedDates = input.GetProperty("closedDates").EnumerateArray()
        .Select(value => ParseDate(value.GetString())).ToHashSet();
    bool IsClosed(DateOnly date) => closedWeekdays.Contains(date.DayOfWeek) || closedDates.Contains(date);

    var ids = new HashSet<string>(StringComparer.Ordinal);
    var deadlines = new List<Deadline>();
    foreach (JsonElement row in input.GetProperty("checkouts").EnumerateArray())
    {
        string id = RequiredText(row, "id");
        if (!ids.Add(id))
            throw new ArgumentException($"Duplicate checkout: {id}.");
        DateOnly checkout = ParseDate(RequiredText(row, "checkout"));
        int loanDays = row.GetProperty("loanOpenDays").GetInt32();
        int graceDays = row.GetProperty("graceOpenDays").GetInt32();
        if (loanDays is < 1 or > 3650 || graceDays is < 0 or > 3650)
            throw new ArgumentException("Loan days must be 1–3650 and grace days must be 0–3650.");
        if (IsClosed(checkout))
            throw new ArgumentException($"Checkout {id} falls on a closed day.");
        var (due, closedDuringLoan) = AddOpenDays(checkout, loanDays, IsClosed, id);
        var (graceEnds, closedDuringGrace) = AddOpenDays(due, graceDays, IsClosed, id);
        string? status = asOf is DateOnly date ? StatusOn(date, checkout, due, graceEnds) : null;
        deadlines.Add(new Deadline(id, checkout, due, graceEnds, loanDays, graceDays,
            closedDuringLoan, closedDuringGrace, status));
    }
    return asOf is null ? new { Deadlines = deadlines } : new { AsOf = asOf, Deadlines = deadlines };
}

static DateOnly ParseDate(string? value)
{
    if (DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly date))
        return date;
    throw new ArgumentException($"Invalid date: {value}. Use YYYY-MM-DD.");
}

static string StatusOn(DateOnly date, DateOnly checkout, DateOnly due, DateOnly graceEnds)
{
    if (date < checkout)
        return "upcoming";
    if (date < due)
        return "on-loan";
    if (date == due)
        return "due-today";
    return date <= graceEnds ? "in-grace" : "past-grace";
}

static (DateOnly Date, int ClosureCount) AddOpenDays(DateOnly start, int days, Func<DateOnly, bool> closed, string id)
{
    DateOnly date = start;
    int skipped = 0;
    while (days > 0)
    {
        if (date == DateOnly.MaxValue)
            throw new ArgumentException($"Checkout {id} has a deadline beyond 9999-12-31.");
        date = date.AddDays(1);
        if (closed(date))
            skipped++;
        else
            days--;
    }
    return (date, skipped);
}

static IEnumerable<string> Summary(JsonElement report)
{
    JsonElement rows = report.GetProperty("deadlines");
    yield return $"{rows.GetArrayLength()} checkouts | deadlines counted in library open days";
    if (report.TryGetProperty("asOf", out JsonElement asOf))
        yield return $"Status as of {asOf}";
    foreach (JsonElement row in rows.EnumerateArray())
    {
        string status = row.TryGetProperty("status", out JsonElement state) ? $" | {state}" : "";
        yield return $"{row.GetProperty("id")} | checkout {row.GetProperty("checkout")}{status}";
        yield return $"  Return by {row.GetProperty("due")} | grace ends {row.GetProperty("graceEnds")}";
        yield return $"  Closed dates skipped: {row.GetProperty("closedDuringLoan")} during loan, {row.GetProperty("closedDuringGrace")} during grace";
    }
}

record Deadline(string Id, DateOnly Checkout, DateOnly Due, DateOnly GraceEnds,
    int LoanOpenDays, int GraceOpenDays, int ClosedDuringLoan, int ClosedDuringGrace,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Status);
