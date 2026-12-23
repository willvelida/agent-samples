// The only calculation of the two hashes that evals/REPORT.md records. check_evaluations.cs uses it to find a report
// that no longer matches its files. An evaluation script in C# can use it too, through #:include.

using System.Security.Cryptography;
using System.Text;

/// <summary>Hashes the files that a sample's evaluation is about. The same text gives the same hash on Windows and Linux.</summary>
/// <remarks>
/// The sample lists its files in evals/evaluated-files.txt: one file or folder on each line, relative to the sample, with
/// "/" between the names. A folder counts every file below it, except the .pyc files that Python writes to __pycache__.
/// Blank lines and lines that start with # are ignored.
/// </remarks>
internal static class EvaluatedFiles
{
    public const string CasesPath = "evals/cases.jsonl";
    public const string ReportPath = "evals/REPORT.md";
    public const string FilesLabel = "Evaluated files hash";
    public const string CasesLabel = "Cases hash";

    private const string DeclarationPath = "evals/evaluated-files.txt";

    /// <summary>The hash of the files that the sample declares.</summary>
    /// <exception cref="EvaluatedFilesException">The declaration is missing or wrong.</exception>
    public static async Task<string> HashFilesAsync(string sampleFolder, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sampleFolder);
        var declaration = Path.Combine(sampleFolder, DeclarationPath);
        if (!File.Exists(declaration))
            throw new EvaluatedFilesException($"There is no declaration of the evaluated files: {DeclarationPath} is missing.");

        var entries = (await File.ReadAllLinesAsync(declaration, cancellationToken))
            .Select(l => l.Trim())
            .Where(l => l.Length > 0 && l[0] != '#')
            .ToList();
        if (entries.Count == 0)
            throw new EvaluatedFilesException($"{DeclarationPath} has no entries.");

        // Sorted by the path in the sample, with "/", so that Windows and Linux use the same order.
        var files = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var entry in entries)
        {
            if (!AddFiles(files, new DirectoryInfo(sampleFolder), "", NamesIn(entry), entry))
                throw new EvaluatedFilesException($"The entry '{entry}' matches no file. Check the spelling and the case, and use / between names.");
        }

        return await HashAsync(files, cancellationToken);
    }

    /// <summary>The hash of evals/cases.jsonl.</summary>
    public static Task<string> HashCasesAsync(string sampleFolder, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sampleFolder);
        return HashAsync([KeyValuePair.Create(CasesPath, Path.Combine(sampleFolder, CasesPath))], cancellationToken);
    }

    /// <summary>The two table rows that evals/REPORT.md must hold.</summary>
    public static string[] ReportRows(string filesHash, string casesHash) =>
        [$"| {FilesLabel} | `{filesHash}` |", $"| {CasesLabel} | `{casesHash}` |"];

    private static string[] NamesIn(string entry)
    {
        if (Path.IsPathRooted(entry))
            throw new EvaluatedFilesException($"The entry '{entry}' must be relative to the sample.");

        var names = new List<string>();
        foreach (var name in entry.Split('/', StringSplitOptions.RemoveEmptyEntries).Where(n => n != "."))
        {
            if (name != "..")
                names.Add(name);
            else if (names.Count > 0)
                names.RemoveAt(names.Count - 1);
            else
                throw new EvaluatedFilesException($"The entry '{entry}' is outside the sample.");
        }

        // Checked by name, because the report may not exist yet. Only Linux treats report.md as another file.
        var comparison = OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        if (names.Count == 0 || $"{ReportPath}/".StartsWith($"{string.Join('/', names)}/", comparison))
            throw new EvaluatedFilesException($"The entry '{entry}' covers {ReportPath}, which can't hold its own hash.");
        return [.. names];
    }

    // Follows the names one folder at a time. When none are left, everything below counts. Comparing with the names on
    // disk makes the case matter on Windows too, and finds a link anywhere on the way: files behind one don't show it.
    private static bool AddFiles(SortedDictionary<string, string> files, DirectoryInfo folder, string path, string[] names, string entry)
    {
        var found = false;
        foreach (var item in folder.EnumerateFileSystemInfos().Where(i => names.Length == 0 || i.Name == names[0]))
        {
            if (item.LinkTarget is not null)
                throw new EvaluatedFilesException($"The entry '{entry}' uses a link, {path}{item.Name}. Declare the real files instead.");

            if (item is DirectoryInfo child)
            {
                found |= AddFiles(files, child, $"{path}{child.Name}/", names.Length == 0 ? names : names[1..], entry);
                continue;
            }

            // Python writes .pyc files here when it runs. Anything else in the folder counts.
            var compiledPython = folder.Name == "__pycache__" && item.Extension == ".pyc";
            if (names.Length > 1 || compiledPython)
                continue;
            files[path + item.Name] = item.FullName;
            found = true;
        }

        return found;
    }

    // Each file is its path in the sample, a zero byte, the length of its content, a zero byte and the content. The path
    // shows a move to another folder. The length shows where a file ends, so its text can't pass for the next file.
    private static async Task<string> HashAsync(IEnumerable<KeyValuePair<string, string>> files, CancellationToken cancellationToken)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var (path, file) in files)
        {
            var content = WithoutCarriageReturns(await File.ReadAllBytesAsync(file, cancellationToken));
            hash.AppendData(Encoding.UTF8.GetBytes($"{path}\0{content.Length}\0"));
            hash.AppendData(content);
        }

        return Convert.ToHexStringLower(hash.GetHashAndReset())[..16];
    }

    // Git can check out the same text with CRLF on Windows and LF on Linux. Drops each \r that comes before \n, in place.
    private static ReadOnlySpan<byte> WithoutCarriageReturns(byte[] bytes)
    {
        var length = 0;
        for (var i = 0; i < bytes.Length; i++)
        {
            if (bytes[i] != '\r' || i + 1 == bytes.Length || bytes[i + 1] != '\n')
                bytes[length++] = bytes[i];
        }

        return bytes.AsSpan(0, length);
    }
}

/// <summary>evals/evaluated-files.txt is missing or wrong. The message says how, and names the entry.</summary>
internal sealed class EvaluatedFilesException(string message) : Exception(message);
