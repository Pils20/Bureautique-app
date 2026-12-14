using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace BureautiqueApp;

/// <summary>Un rendu ISART (devoir, projet, oral…).</summary>
public class Deadline
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Title { get; set; } = "";
    public string Subject { get; set; } = "";
    public DateTime Due { get; set; }
    public string Notes { get; set; } = "";
    public bool Done { get; set; }

    /// <summary>Temps restant en texte court : « dans 36 j », « dans 5 h 12 », « en retard de 2 j ».</summary>
    public static string Remaining(DateTime due, DateTime now)
    {
        var left = due - now;
        if (left.TotalSeconds < 0)
        {
            var late = now - due;
            return late.TotalDays >= 1 ? $"en retard de {(int)late.TotalDays} j" : $"en retard de {(int)late.TotalHours} h";
        }
        if (left.TotalDays >= 2) return $"dans {(int)left.TotalDays} j {left.Hours} h";
        if (left.TotalHours >= 1) return $"dans {(int)left.TotalHours} h {left.Minutes:00}";
        return $"dans {left.Minutes} min";
    }

    /// <summary>Niveau d'urgence : 0 = tranquille (vert), 1 = bientôt (orange, ≤ 7 j), 2 = urgent (rouge, ≤ 2 j), 3 = fait.</summary>
    public int Urgency(DateTime now)
    {
        if (Done) return 3;
        double days = (Due - now).TotalDays;
        return days <= 2 ? 2 : days <= 7 ? 1 : 0;
    }
}

/// <summary>Une date de rendu trouvée dans un document (à valider par Léo).</summary>
public sealed record DeadlineSuggestion(string File, DateTime Date, bool HasTime, string Context, string SuggestedTitle);

/// <summary>
/// Cherche des dates de rendu dans un dossier de cours : .md, .txt, .docx, .pptx, .xlsx.
/// On ne garde que les dates à venir qui sont près d'un mot comme « rendu », « deadline », « à rendre », « soutenance »…
/// Les PDF ne sont pas lus (il faudrait une bibliothèque en plus) : le nom du fichier est quand même analysé.
/// </summary>
public static class DeadlineScanner
{
    private static readonly CultureInfo French = CultureInfo.GetCultureInfo("fr-FR");
    private static readonly string[] Extensions = { ".md", ".txt", ".docx", ".pptx", ".xlsx" };

    private static readonly string[] Keywords =
    {
        "rendu", "rendre", "à rendre", "deadline", "date limite", "livrable", "livraison", "soutenance",
        "oral", "présentation", "jury", "examen", "partiel", "évaluation", "due", "remise", "dépôt", "deposer", "déposer",
    };

    private static readonly string[] Months =
    {
        "janvier", "février", "mars", "avril", "mai", "juin", "juillet", "août", "septembre", "octobre", "novembre", "décembre",
    };

    // 19/01/2027, 19-01-27, 19.01.2027 (+ heure éventuelle : 23h59, 23:59)
    private static readonly Regex NumericDate = new(
        @"\b(?<d>[0-3]?\d)[/.\-](?<m>[01]?\d)(?:[/.\-](?<y>\d{4}|\d{2}))?\b(?:\s*(?:à|a|-)?\s*(?<h>[0-2]?\d)\s*[h:]\s*(?<min>[0-5]\d)?)?",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    // lundi 19 janvier 2027, 19 janv. 2027, 1er février (+ heure éventuelle)
    private static readonly Regex TextDate = new(
        @"\b(?<d>[0-3]?\d)(?:er)?\s+(?<mon>janv(?:ier)?|f[ée]v(?:rier)?|mars|avr(?:il)?|mai|juin|juil(?:let)?|ao[uû]t|sept(?:embre)?|oct(?:obre)?|nov(?:embre)?|d[ée]c(?:embre)?)\.?(?:\s+(?<y>\d{4}))?\b(?:\s*(?:à|a|-)?\s*(?<h>[0-2]?\d)\s*[h:]\s*(?<min>[0-5]\d)?)?",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static List<DeadlineSuggestion> Scan(string folder, DateTime now, CancellationToken ct = default, int maxFiles = 600)
    {
        var found = new List<DeadlineSuggestion>();
        if (!Directory.Exists(folder)) return found;

        IEnumerable<string> files;
        try
        {
            files = Directory.EnumerateFiles(folder, "*", new EnumerationOptions
            {
                RecurseSubdirectories = true, MaxRecursionDepth = 8, IgnoreInaccessible = true,
                AttributesToSkip = FileAttributes.Hidden | FileAttributes.System,
            });
        }
        catch
        {
            return found;
        }

        int count = 0;
        foreach (var file in files)
        {
            ct.ThrowIfCancellationRequested();
            string ext = Path.GetExtension(file).ToLowerInvariant();
            if (file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}") ||
                file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") ||
                file.Contains($"{Path.DirectorySeparatorChar}.git{Path.DirectorySeparatorChar}"))
                continue;

            string name = Path.GetFileNameWithoutExtension(file);
            string text = "";
            if (Extensions.Contains(ext))
            {
                if (++count > maxFiles) break;
                try
                {
                    if (new FileInfo(file).Length > 40_000_000) continue;
                    text = ExtractText(file, ext);
                }
                catch
                {
                    continue; // fichier ouvert ailleurs ou abîmé
                }
            }
            else if (ext != ".pdf")
            {
                continue;
            }

            // Le nom du fichier compte aussi (ex. « Rendu_SHMUP_19-01-2027.pdf »).
            string parent = Path.GetFileName(Path.GetDirectoryName(file) ?? "") ?? "";
            string title = TitleFrom(name);
            if (parent.Length > 0 && !string.Equals(Path.GetFullPath(Path.GetDirectoryName(file)!), Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase))
                title = $"{parent} · {title}";
            foreach (var s in FindInText(name.Replace('_', ' ') + "\n" + text, now))
                found.Add(s with { File = file, SuggestedTitle = title });
        }

        // Une seule suggestion par (date, titre) ; les plus proches d'abord.
        return found
            .GroupBy(s => (s.Date.Date, s.SuggestedTitle.ToLowerInvariant()))
            .Select(g => g.First())
            .OrderBy(s => s.Date)
            .Take(60)
            .ToList();
    }

    /// <summary>Dates à venir entourées d'un mot-clé de rendu.</summary>
    public static IEnumerable<DeadlineSuggestion> FindInText(string text, DateTime now)
    {
        if (string.IsNullOrWhiteSpace(text)) yield break;
        foreach (Match m in NumericDate.Matches(text))
        {
            if (!int.TryParse(m.Groups["d"].Value, out int d) || !int.TryParse(m.Groups["m"].Value, out int mo)) continue;
            if (!m.Groups["y"].Success && !m.Value.Contains('/')) continue; // « 12.5 » ou « 3-4 » : pas une date
            var s = Build(text, m, d, mo, m.Groups["y"].Value, now);
            if (s != null) yield return s;
        }
        foreach (Match m in TextDate.Matches(text))
        {
            if (!int.TryParse(m.Groups["d"].Value, out int d)) continue;
            int mo = MonthIndex(m.Groups["mon"].Value);
            if (mo == 0) continue;
            var s = Build(text, m, d, mo, m.Groups["y"].Value, now);
            if (s != null) yield return s;
        }
    }

    private static DeadlineSuggestion? Build(string text, Match m, int day, int month, string yearText, DateTime now)
    {
        if (month < 1 || month > 12 || day < 1 || day > 31) return null;
        int year;
        if (yearText.Length == 4) year = int.Parse(yearText);
        else if (yearText.Length == 2) year = 2000 + int.Parse(yearText);
        else
        {
            // Sans année : la prochaine fois que cette date arrive.
            year = now.Year;
            if (day > DateTime.DaysInMonth(year, month)) return null;
            if (new DateTime(year, month, day) < now.Date) year++;
        }
        if (day > DateTime.DaysInMonth(year, month)) return null;

        bool hasTime = m.Groups["h"].Success && int.TryParse(m.Groups["h"].Value, out int hh) && hh < 24;
        int hour = hasTime ? int.Parse(m.Groups["h"].Value) : 23;
        int minute = hasTime ? (m.Groups["min"].Success ? int.Parse(m.Groups["min"].Value) : 0) : 59;
        var date = new DateTime(year, month, day, hour, minute, 0);

        if (date < now || date > now.AddDays(400)) return null; // passé, ou trop loin pour être un rendu

        // Un mot-clé de rendu doit être sur la même ligne (ou celle juste au-dessus, pour les titres).
        int lineStart = text.LastIndexOf('\n', Math.Max(0, m.Index - 1));
        int prevStart = lineStart > 0 ? text.LastIndexOf('\n', lineStart - 1) : -1;
        int lineEnd = text.IndexOf('\n', m.Index + m.Length);
        int start = Math.Max(prevStart + 1, m.Index - 160);
        int end = Math.Min(lineEnd < 0 ? text.Length : lineEnd, m.Index + m.Length + 160);
        string around = text[start..end];
        string lower = around.ToLowerInvariant();
        if (!Keywords.Any(k => lower.Contains(k))) return null;

        string context = Regex.Replace(around, @"\s+", " ").Trim();
        return new DeadlineSuggestion("", date, hasTime, context, "");
    }

    private static int MonthIndex(string s)
    {
        s = s.ToLowerInvariant().Replace("é", "e").Replace("û", "u").TrimEnd('.');
        for (int i = 0; i < Months.Length; i++)
        {
            string full = Months[i].Replace("é", "e").Replace("û", "u");
            if (s.Length >= 3 && full.StartsWith(s, StringComparison.Ordinal)) return i + 1;
        }
        return 0;
    }

    private static string TitleFrom(string fileName)
    {
        string t = Regex.Replace(fileName, @"[_\-]+", " ").Trim();
        t = Regex.Replace(t, @"\b\d{1,2}[ .]\d{1,2}([ .]\d{2,4})?\b", "").Trim(); // retire la date du nom
        return t.Length > 0 ? char.ToUpper(t[0], French) + t[1..] : "Rendu";
    }

    /// <summary>Texte brut d'un fichier (les documents Office sont des .zip de XML).</summary>
    public static string ExtractText(string path, string ext)
    {
        if (ext is ".md" or ".txt") return File.ReadAllText(path);

        using var zip = ZipFile.OpenRead(path);
        IEnumerable<ZipArchiveEntry> parts = ext switch
        {
            ".docx" => zip.Entries.Where(e => e.FullName is "word/document.xml" || e.FullName.StartsWith("word/header") || e.FullName.StartsWith("word/footer")),
            ".pptx" => zip.Entries.Where(e => e.FullName.StartsWith("ppt/slides/slide") || e.FullName.StartsWith("ppt/notesSlides/"))
                                  .OrderBy(e => e.FullName.Length).ThenBy(e => e.FullName),
            ".xlsx" => zip.Entries.Where(e => e.FullName is "xl/sharedStrings.xml"),
            _ => Enumerable.Empty<ZipArchiveEntry>(),
        };
        var sb = new StringBuilder();
        foreach (var entry in parts)
        {
            using var reader = new StreamReader(entry.Open());
            string xml = reader.ReadToEnd();
            // Fin de paragraphe / de cellule → retour à la ligne, puis on enlève les balises.
            xml = Regex.Replace(xml, @"</(w:p|a:p|si|w:tr)>", "\n");
            xml = Regex.Replace(xml, @"<(w:tab|w:br|a:br)[^>]*/>", " ");
            xml = Regex.Replace(xml, "<[^>]+>", "");
            sb.AppendLine(System.Net.WebUtility.HtmlDecode(xml));
        }
        return sb.ToString();
    }
}
