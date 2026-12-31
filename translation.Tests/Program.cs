using System.Text;
using System.Text.RegularExpressions;
using PerspexModpackPatcher;

// Usage: TranslationCheck <Translations folder> [file with one English sample per line]
Console.OutputEncoding = Encoding.UTF8;
var files = Directory.GetFiles(args[0], "*.txt").Select(File.ReadAllText).ToArray();
var table = new TranslationTable(files.Select(f => new StringReader(f)).ToArray<TextReader>());
var lines = files.SelectMany(f => f.Split('\n')).Where(l => l.Length > 0 && l[0] != '#').ToArray();
var errors = 0;
for (var i = 0; i < lines.Length; i += 2)
{
    string english = lines[i], translation = lines[i + 1][2..];
    if (Regex.IsMatch(english, @"\A\$[A-Za-z][\w.]*\z"))
    {
        var shown = translation.Replace("\\n", "\n");
        Expect(table.TryKey(english[1..], out var found) && found == shown, "key not found", english);
        Expect(table.Text(shown) == shown, "translated twice: " + table.Text(shown), english);
        continue;
    }
    string[] Slots(string value) => Regex.Matches(value, @"\{(\d)!?\}").Select(m => m.Groups[1].Value).Order().ToArray();
    Expect(Slots(english).SequenceEqual(Slots(translation)), "different variable parts", english);
    // "7<n>" is a value no text translates, so each template must give its own translation.
    string Fill(string value) => Regex.Replace(value, @"\{(\d)!?\}", m => "7" + m.Groups[1].Value);
    var expected = Fill(translation);
    Expect(table.Text(Fill(english)) == expected, "hidden by an earlier line: " + table.Text(Fill(english)), english);
    Expect(table.Text(expected) == expected, "translated twice: " + table.Text(expected), english);
}
// The checks below use the main tables. Translations/Rail has a single file, with other texts.
if (files.Length > 1)
{
    Same("Dash Cooldown", "Recarga: Investida");
    Same("Eva cannot teleport with an item inside Iron.", "Eva não pode se teleportar com um item dentro de Iron.");
    Same("Dash\n$1 unknown\nExecute", "Investida\n$1 unknown\nExecutar");
    Same("Not translated", "Not translated");
    if (table.Word("Dash Cooldown") != "Dash Cooldown") errors++;
}
if (args.Length > 1)
    foreach (var sample in File.ReadAllLines(args[1]).Where(l => l.Length > 0))
        Expect(table.Text(sample) != sample, "no translation", sample);
Console.WriteLine($"{table.Count} texts, {errors} errors");
return errors == 0 ? 0 : 1;

void Same(string english, string expected) => Expect(table.Text(english) == expected, table.Text(english), english);
void Expect(bool condition, string problem, string english)
{
    if (condition) return;
    errors++;
    Console.WriteLine($"{english[..Math.Min(90, english.Length)]}: {problem}");
}
