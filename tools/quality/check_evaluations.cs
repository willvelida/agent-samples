#!/usr/bin/env dotnet
#:property PublishAot=false
#:include EvaluatedFiles.cs

// Checks that each sample's evals/REPORT.md is about the current files. Free: no model and no Azure calls.
// Needs .NET SDK 10.0.300 or later.
//
//   dotnet run --file tools/quality/check_evaluations.cs -- <sample folder>...
//   dotnet run --file tools/quality/check_evaluations.cs -- --print <sample folder>     the two rows for the report
//
// Prints "<sample folder><TAB>OK", or one "<sample folder><TAB><problem>" line for each problem.
// Exit codes: 0 all match, 1 couldn't run, 2 wrong arguments, 3 problems found.

using System.Text;
using System.Text.RegularExpressions;

using var interrupted = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    interrupted.Cancel();
};

// Windows would otherwise use an older code page for names that aren't ASCII.
Console.OutputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

var print = args is ["--print", ..];
var samples = print ? args[1..] : args;
if (samples.Length == 0 || (print && samples.Length > 1) || samples.Any(s => string.IsNullOrWhiteSpace(s) || s.StartsWith('-')))
{
    Console.Error.WriteLine("Usage: check_evaluations.cs <sample folder>... or check_evaluations.cs --print <sample folder>");
    return 2;
}

try
{
    return print ? await PrintAsync(samples[0], interrupted.Token) : await CheckAsync(samples, interrupted.Token);
}
catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OperationCanceledException)
{
    Console.Error.WriteLine($"Couldn't finish: {ex.Message}");
    return 1;
}

static async Task<int> PrintAsync(string sample, CancellationToken cancellationToken)
{
    var (filesHash, casesHash, problems) = await HashAsync(sample, cancellationToken);
    if (filesHash is null || casesHash is null)
    {
        problems.ForEach(Console.Error.WriteLine);
        return 3;
    }

    foreach (var row in EvaluatedFiles.ReportRows(filesHash, casesHash))
        Console.WriteLine(row);
    return 0;
}

static async Task<int> CheckAsync(string[] samples, CancellationToken cancellationToken)
{
    var exitCode = 0;
    foreach (var sample in samples)
    {
        var problems = await FindProblemsAsync(sample, cancellationToken);
        if (problems.Count > 0)
            exitCode = 3;
        foreach (var line in problems.DefaultIfEmpty("OK"))
            Console.WriteLine($"{sample}\t{line}");
    }

    return exitCode;
}

static async Task<List<string>> FindProblemsAsync(string sample, CancellationToken cancellationToken)
{
    var (filesHash, casesHash, problems) = await HashAsync(sample, cancellationToken);
    var report = Path.Combine(sample, EvaluatedFiles.ReportPath);
    if (!File.Exists(report))
        return [.. problems, $"{EvaluatedFiles.ReportPath} is missing."];

    var lines = await File.ReadAllLinesAsync(report, cancellationToken);
    string?[] rowProblems = [FindRowProblem(lines, EvaluatedFiles.FilesLabel, filesHash), FindRowProblem(lines, EvaluatedFiles.CasesLabel, casesHash)];
    return [.. problems, .. rowProblems.OfType<string>()];
}

// A hash is null when there is a problem that prevents it.
static async Task<(string? Files, string? Cases, List<string> Problems)> HashAsync(string sample, CancellationToken cancellationToken)
{
    string? files = null;
    string? cases = null;
    var problems = new List<string>();
    try
    {
        files = await EvaluatedFiles.HashFilesAsync(sample, cancellationToken);
    }
    catch (EvaluatedFilesException ex)
    {
        problems.Add(ex.Message);
    }

    if (File.Exists(Path.Combine(sample, EvaluatedFiles.CasesPath)))
        cases = await EvaluatedFiles.HashCasesAsync(sample, cancellationToken);
    else
        problems.Add($"{EvaluatedFiles.CasesPath} is missing.");
    return (files, cases, problems);
}

static string? FindRowProblem(string[] lines, string label, string? current)
{
    // Counts by label alone, so that a second row is a duplicate even if its value is malformed.
    var rows = lines.Where(l => Regex.IsMatch(l, $@"^\s*\|?\s*{label}\s*(\||$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)).ToList();
    if (rows.Count != 1)
        return $"{EvaluatedFiles.ReportPath} needs exactly one '{label}' row, but has {rows.Count}.";

    var match = Regex.Match(rows[0], $@"^\s*\|\s*{label}\s*\|\s*`([0-9a-f]{{16}})`\s*\|\s*$");
    if (!match.Success)
        return $"The '{label}' row in {EvaluatedFiles.ReportPath} is malformed. Expected | {label} | `<16 lowercase hex digits>` |.";

    var recorded = match.Groups[1].Value;
    return current is null || recorded == current
        ? null
        : $"{label}: {EvaluatedFiles.ReportPath} records {recorded}, but it is now {current}. Rerun the evaluation and update the report.";
}
