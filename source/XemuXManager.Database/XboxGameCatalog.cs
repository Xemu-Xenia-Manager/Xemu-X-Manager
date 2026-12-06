using System.Globalization;
using System.Reflection;
using System.Text.Encodings.Web;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using XemuXManager.Database.Models.Xbox;

namespace XemuXManager.Database;

public sealed class XboxGameCatalog
{
    private const string ResourceName = "XemuXManager.Database.xboxd_final.json";

    private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
    {
        PropertyNameCaseInsensitive = true
    };

    private static readonly JsonSerializerOptions WriteJsonOptions = new JsonSerializerOptions(JsonOptions)
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private readonly List<XboxGameCatalogEntry> _entries;

    private XboxGameCatalog(List<XboxGameCatalogEntry> entries)
    {
        _entries = entries;
    }

    public int Count
    {
        get
        {
            return _entries.Count;
        }
    }

    public static async Task<XboxGameCatalog> LoadEmbeddedAsync(
        CancellationToken cancellationToken = default)
    {
        Assembly assembly = typeof(XboxGameCatalog).Assembly;
        await using Stream stream = assembly.GetManifestResourceStream(ResourceName)
                                    ?? throw new FileNotFoundException(
                                        $"Embedded game catalog resource '{ResourceName}' was not found.");

        return await LoadAsync(stream, cancellationToken);
    }

    public static async Task<XboxGameCatalog> LoadAsync(
        Stream stream,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);
        List<XboxGameCatalogEntry>? entries = await JsonSerializer.DeserializeAsync<List<XboxGameCatalogEntry>>(
            stream,
            JsonOptions,
            cancellationToken);

        if (entries == null || entries.Count == 0 || entries.Any(entry => string.IsNullOrWhiteSpace(entry.Name)))
        {
            throw new InvalidDataException("The bundled game catalog is empty or contains an unnamed record.");
        }

        return new XboxGameCatalog(entries);
    }

    public static async Task<XboxGameCatalog> LoadFromFileAsync(
        string path,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        await using FileStream stream = File.OpenRead(path);
        return await LoadAsync(stream, cancellationToken);
    }

    public static async Task<IReadOnlyList<XboxGameCatalogEntry>> LoadSavedEntriesAsync(
        string path,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (!File.Exists(path))
        {
            return [];
        }

        await using FileStream stream = File.OpenRead(path);
        List<XboxGameCatalogEntry>? entries = await JsonSerializer.DeserializeAsync<List<XboxGameCatalogEntry>>(
            stream,
            JsonOptions,
            cancellationToken);

        if (entries == null || entries.Any(entry => string.IsNullOrWhiteSpace(entry.Name)))
        {
            throw new InvalidDataException("The saved game catalog entries file is empty or invalid.");
        }

        return entries;
    }

    public static XboxGameCatalogEntry CreateSavedEntry(
        XboxGameCatalogEntry selectedEntry,
        string? titleId,
        string? tag,
        string? gameName)
    {
        ArgumentNullException.ThrowIfNull(selectedEntry);

        if (!string.IsNullOrWhiteSpace(titleId)
            && !string.IsNullOrWhiteSpace(selectedEntry.TitleId)
            && NormalizeTitleId(titleId) != NormalizeTitleId(selectedEntry.TitleId))
        {
            throw new InvalidOperationException("The selected catalog record already has a different Title ID.");
        }

        if (!string.IsNullOrWhiteSpace(tag)
            && !string.IsNullOrWhiteSpace(selectedEntry.Tag)
            && NormalizeTag(tag) != NormalizeTag(selectedEntry.Tag))
        {
            throw new InvalidOperationException("The selected catalog record already has a different XDB tag.");
        }

        XboxGameCatalogEntry savedEntry = Clone(selectedEntry);
        if (!string.IsNullOrWhiteSpace(titleId))
        {
            savedEntry.TitleId = titleId.Trim();
        }

        if (!string.IsNullOrWhiteSpace(tag))
        {
            savedEntry.Tag = tag.Trim();
        }

        AddAlias(savedEntry, gameName);
        return savedEntry;
    }

    public async Task SaveUpdatedEntryAsync(
        string path,
        XboxGameCatalogEntry currentEntry,
        XboxGameCatalogEntry updatedEntry,
        CancellationToken cancellationToken = default)
    {
        int index = _entries.FindIndex(entry => ReferenceEquals(entry, currentEntry));
        if (index < 0)
        {
            throw new InvalidOperationException("The selected catalog record is no longer available.");
        }

        List<XboxGameCatalogEntry> updatedEntries = new List<XboxGameCatalogEntry>(_entries);
        updatedEntries[index] = updatedEntry;
        await WriteEntriesAsync(path, updatedEntries, cancellationToken);
        CopyInto(currentEntry, updatedEntry);
    }

    public static async Task SaveUserEntryAsync(
        string path,
        XboxGameCatalogEntry entry,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entry);
        List<XboxGameCatalogEntry> entries = (await LoadSavedEntriesAsync(path, cancellationToken)).ToList();
        int index = FindMergeIndex(entries, entry);
        if (index < 0)
        {
            entries.Add(Clone(entry));
        }
        else
        {
            entries[index] = Clone(entry);
        }

        await WriteEntriesAsync(path, entries, cancellationToken);
    }

    public void MergeSavedEntries(IEnumerable<XboxGameCatalogEntry> savedEntries)
    {
        foreach (XboxGameCatalogEntry savedEntry in savedEntries)
        {
            int index = FindMergeIndex(_entries, savedEntry);
            if (index < 0)
            {
                _entries.Add(Clone(savedEntry));
                continue;
            }

            XboxGameCatalogEntry existingEntry = _entries[index];
            if (string.IsNullOrWhiteSpace(existingEntry.TitleId))
            {
                existingEntry.TitleId = savedEntry.TitleId;
            }

            if (string.IsNullOrWhiteSpace(existingEntry.Tag))
            {
                existingEntry.Tag = savedEntry.Tag;
            }

            foreach (string? alias in savedEntry.Aliases ?? [])
            {
                AddAlias(existingEntry, alias);
            }

            AddAlias(existingEntry, savedEntry.Name);
        }
    }

    public IReadOnlyList<XboxGameCatalogEntry> Search(string? query, int maxResults = 50)
    {
        if (maxResults < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(maxResults), "At least one search result must be allowed.");
        }

        string normalizedQuery = NormalizeName(query);
        if (normalizedQuery.Length == 0)
        {
            return [];
        }

        string[] terms = normalizedQuery.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return _entries
            .Select(entry => new
            {
                Entry = entry,
                Name = NormalizeName(entry.Name),
                Aliases = (entry.Aliases ?? []).Select(NormalizeName).ToArray(),
                Summary = NormalizeName(entry.Summary),
                Identifiers = NormalizeName($"{entry.TitleId} {entry.Tag}")
            })
            .Where(match =>
                Matches(match.Name, normalizedQuery, terms)
                || match.Aliases.Any(alias => Matches(alias, normalizedQuery, terms))
                || Matches(match.Summary, normalizedQuery, terms)
                || Matches(match.Identifiers, normalizedQuery, terms))
            .OrderBy(match => match.Name == normalizedQuery
                ? 0
                : match.Name.StartsWith(normalizedQuery, StringComparison.Ordinal)
                    ? 1
                    : match.Name.Contains(normalizedQuery, StringComparison.Ordinal)
                        ? 2
                        : match.Aliases.Any(alias => Matches(alias, normalizedQuery, terms))
                            ? 3
                            : 4)
            .ThenBy(match => match.Name, StringComparer.Ordinal)
            .Take(maxResults)
            .Select(match => match.Entry)
            .ToList();
    }

    public XboxGameCatalogEntry? FindMatch(string? titleId, string? tag, string? gameName)
    {
        string normalizedTitleId = NormalizeTitleId(titleId);
        string normalizedTag = NormalizeTag(tag);
        string normalizedName = NormalizeName(gameName);

        List<XboxGameCatalogEntry> identifierMatches = _entries
            .Where(entry =>
                (normalizedTitleId.Length == 0 || NormalizeTitleId(entry.TitleId) == normalizedTitleId)
                && (normalizedTag.Length == 0 || NormalizeTag(entry.Tag) == normalizedTag))
            .Where(entry => normalizedTitleId.Length > 0 || normalizedTag.Length > 0)
            .ToList();

        if (identifierMatches.Count == 1)
        {
            return identifierMatches[0];
        }

        if (normalizedName.Length == 0)
        {
            return null;
        }

        List<XboxGameCatalogEntry> nameMatches = _entries
            .Where(entry =>
                NormalizeName(entry.Name) == normalizedName
                || (entry.Aliases ?? []).Any(alias => NormalizeName(alias) == normalizedName))
            .ToList();
        return nameMatches.Count == 1 ? nameMatches[0] : null;
    }

    private static int FindMergeIndex(
        IReadOnlyList<XboxGameCatalogEntry> entries,
        XboxGameCatalogEntry candidate)
    {
        string titleId = NormalizeTitleId(candidate.TitleId);
        string tag = NormalizeTag(candidate.Tag);
        string name = NormalizeName(candidate.Name);

        for (int i = 0; i < entries.Count; i++)
        {
            XboxGameCatalogEntry existing = entries[i];
            string existingTitleId = NormalizeTitleId(existing.TitleId);
            string existingTag = NormalizeTag(existing.Tag);
            bool sharesIdentifier =
                (titleId.Length > 0 && titleId == existingTitleId)
                || (tag.Length > 0 && tag == existingTag);
            if (sharesIdentifier)
            {
                return i;
            }

            bool namesMatch = name.Length > 0
                              && (NormalizeName(existing.Name) == name
                                  || (existing.Aliases ?? []).Any(alias => NormalizeName(alias) == name));
            bool identifiersConflict =
                (titleId.Length > 0 && existingTitleId.Length > 0 && titleId != existingTitleId)
                || (tag.Length > 0 && existingTag.Length > 0 && tag != existingTag);
            if (namesMatch && !identifiersConflict)
            {
                return i;
            }
        }

        return -1;
    }

    private static XboxGameCatalogEntry Clone(XboxGameCatalogEntry entry)
    {
        return new XboxGameCatalogEntry
        {
            TitleId = entry.TitleId,
            Tag = entry.Tag,
            Name = entry.Name,
            Summary = entry.Summary,
            GameModes = entry.GameModes,
            Genres = entry.Genres,
            Themes = entry.Themes,
            PlayerPerspectives = entry.PlayerPerspectives,
            MultiplayerModes = entry.MultiplayerModes,
            InvolvedCompanies = entry.InvolvedCompanies,
            Franchises = entry.Franchises,
            Slug = entry.Slug,
            AgeRatings = entry.AgeRatings,
            Collections = entry.Collections,
            Aliases = entry.Aliases == null ? null : new List<string>(entry.Aliases)
        };
    }

    private static void CopyInto(XboxGameCatalogEntry destination, XboxGameCatalogEntry source)
    {
        destination.TitleId = source.TitleId;
        destination.Tag = source.Tag;
        destination.Name = source.Name;
        destination.Summary = source.Summary;
        destination.GameModes = source.GameModes;
        destination.Genres = source.Genres;
        destination.Themes = source.Themes;
        destination.PlayerPerspectives = source.PlayerPerspectives;
        destination.MultiplayerModes = source.MultiplayerModes;
        destination.InvolvedCompanies = source.InvolvedCompanies;
        destination.Franchises = source.Franchises;
        destination.Slug = source.Slug;
        destination.AgeRatings = source.AgeRatings;
        destination.Collections = source.Collections;
        destination.Aliases = source.Aliases == null ? null : new List<string>(source.Aliases);
    }

    private static void AddAlias(XboxGameCatalogEntry entry, string? alias)
    {
        if (string.IsNullOrWhiteSpace(alias)
            || NormalizeName(alias) == NormalizeName(entry.Name)
            || (entry.Aliases ?? []).Any(existing => NormalizeName(existing) == NormalizeName(alias)))
        {
            return;
        }

        entry.Aliases ??= [];
        entry.Aliases.Add(alias.Trim());
    }

    private static string NormalizeTitleId(string? value)
    {
        string normalized = string.Concat((value ?? string.Empty).Where(char.IsLetterOrDigit));
        return normalized.StartsWith("0X", StringComparison.OrdinalIgnoreCase)
            ? normalized[2..].ToUpperInvariant()
            : normalized.ToUpperInvariant();
    }

    private static string NormalizeTag(string? value)
        => NormalizeName(value);

    public static string NormalizeName(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        string decomposed = value.Normalize(NormalizationForm.FormD);
        StringBuilder normalized = new StringBuilder(decomposed.Length);
        bool pendingSpace = false;

        foreach (char character in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            if (char.IsLetterOrDigit(character))
            {
                if (pendingSpace && normalized.Length > 0)
                {
                    normalized.Append(' ');
                }

                normalized.Append(char.ToLowerInvariant(character));
                pendingSpace = false;
            }
            else
            {
                pendingSpace = normalized.Length > 0;
            }
        }

        return normalized.ToString();
    }

    private static bool Matches(string value, string query, IReadOnlyList<string> terms)
        => value.Contains(query, StringComparison.Ordinal)
           || terms.All(term => value.Contains(term, StringComparison.Ordinal));

    private static async Task WriteEntriesAsync(
        string path,
        IReadOnlyList<XboxGameCatalogEntry> entries,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        string fullPath = Path.GetFullPath(path);
        string directory = Path.GetDirectoryName(fullPath)
                           ?? throw new InvalidOperationException("The game catalog file has no parent directory.");
        Directory.CreateDirectory(directory);

        string temporaryPath = $"{fullPath}.{Guid.NewGuid():N}.tmp";
        try
        {
            string json = JsonSerializer.Serialize(entries, WriteJsonOptions) + Environment.NewLine;
            await File.WriteAllTextAsync(
                temporaryPath,
                json,
                new UTF8Encoding(false),
                cancellationToken);
            File.Move(temporaryPath, fullPath, true);
        }
        finally
        {
            if (File.Exists(temporaryPath))
            {
                File.Delete(temporaryPath);
            }
        }
    }
}

public static class XboxGameCatalogDatabase
{
    private static readonly Lazy<Task<XboxGameCatalog>> Catalog = new Lazy<Task<XboxGameCatalog>>(
        () => XboxGameCatalog.LoadEmbeddedAsync(),
        LazyThreadSafetyMode.ExecutionAndPublication);

    public static Task<XboxGameCatalog> LoadAsync() => Catalog.Value;
}