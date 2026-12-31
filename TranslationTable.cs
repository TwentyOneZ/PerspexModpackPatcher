using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace PerspexModpackPatcher;

// English texts and their translations, as written in Translations/*.txt. Does not depend on the game.
internal sealed class TranslationTable
{
    private const int CacheLimit = 4096;
    private static readonly Regex Slot = new(@"\{(\d)(!?)\}", RegexOptions.Compiled);

    private sealed class Template
    {
        internal string Start, End, Translation;
        internal Regex Pattern;
    }

    private static readonly Regex KeyLine = new(@"\A\$[A-Za-z][\w.]*\z", RegexOptions.Compiled);

    private readonly Dictionary<string, string> keys = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> exact = new(StringComparer.Ordinal);
    private readonly List<Template> templates = new();
    private readonly Dictionary<string, string> cache = new(StringComparer.Ordinal);

    internal int Count => keys.Count + exact.Count + templates.Count;
    internal IEnumerable<KeyValuePair<string, string>> Keys => keys;

    internal TranslationTable(params TextReader[] readers)
    {
        foreach (var reader in readers) Read(reader);
    }

    private void Read(TextReader reader)
    {
        string english = null, line;
        while ((line = reader.ReadLine()) != null)
        {
            if (line.StartsWith("= ", StringComparison.Ordinal))
            {
                if (english == null) throw new FormatException("Translation without an English line: " + line);
                Add(english, line.Substring(2));
                english = null;
            }
            else if (line.Length > 0 && line[0] != '#')
            {
                if (english != null) throw new FormatException("English line without a translation: " + english);
                english = line;
            }
        }
        if (english != null) throw new FormatException("English line without a translation: " + english);
    }

    private void Add(string english, string translation)
    {
        if (KeyLine.IsMatch(english))
        {
            keys.Add(english.Substring(1), translation.Replace("\\n", "\n"));
            return;
        }
        var slots = Slot.Matches(english);
        if (slots.Count == 0)
        {
            exact.Add(english, translation);
            return;
        }
        var pattern = new StringBuilder(@"\A");
        var position = 0;
        foreach (Match slot in slots)
        {
            pattern.Append(Regex.Escape(english.Substring(position, slot.Index - position)))
                .Append("(?<s").Append(slot.Groups[1].Value).Append(">.*?)");
            position = slot.Index + slot.Length;
        }
        pattern.Append(Regex.Escape(english.Substring(position))).Append(@"\z");
        templates.Add(new Template
        {
            Start = english.Substring(0, slots[0].Index),
            End = english.Substring(position),
            Translation = translation,
            Pattern = new Regex(pattern.ToString(), RegexOptions.CultureInvariant)
        });
    }

    // A text found by the name its mod gives to it, written as "$name" in the file.
    internal bool TryKey(string key, out string text) => keys.TryGetValue(key, out text);

    // Only whole texts without variable parts.
    internal string Word(string text) => text != null && exact.TryGetValue(text, out var value) ? value : text;

    // Whole texts, then texts with variable parts, then each line on its own. Unknown texts are returned unchanged.
    internal string Text(string text)
    {
        if (string.IsNullOrEmpty(text)) return text;
        if (exact.TryGetValue(text, out var value) || cache.TryGetValue(text, out value)) return value;
        value = Fill(text);
        if (value == null && text.IndexOf('\n') >= 0)
        {
            var lines = text.Split('\n');
            for (var i = 0; i < lines.Length; i++)
                lines[i] = exact.TryGetValue(lines[i], out var line) ? line : Fill(lines[i]) ?? lines[i];
            value = string.Join("\n", lines);
        }
        value ??= text;
        if (cache.Count >= CacheLimit) cache.Clear();
        cache[text] = value;
        return value;
    }

    private string Fill(string text)
    {
        foreach (var template in templates)
        {
            if (!text.StartsWith(template.Start, StringComparison.Ordinal) ||
                !text.EndsWith(template.End, StringComparison.Ordinal)) continue;
            var match = template.Pattern.Match(text);
            if (!match.Success) continue;
            return Slot.Replace(template.Translation, slot =>
            {
                var value = match.Groups["s" + slot.Groups[1].Value].Value;
                return slot.Groups[2].Length > 0 ? Text(value) : value;
            });
        }
        return null;
    }
}
