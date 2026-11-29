using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace ApexDock;

internal static class WordNumbers
{
    private static readonly Dictionary<string, double> Values = Build();
    private static Dictionary<string, double> Build()
    {
        var map = new Dictionary<string, double>(StringComparer.Ordinal);
        void Add(double value, string words) { foreach (string word in words.Split(' ')) map[word] = value; }
        Add(0,"ноль нуль zero"); Add(1,"один одна одно одну одного одной one"); Add(2,"два две двух two");
        var ru = "три четыре пять шесть семь восемь девять десять одиннадцать двенадцать тринадцать четырнадцать пятнадцать шестнадцать семнадцать восемнадцать девятнадцать".Split(' ');
        var en = "three four five six seven eight nine ten eleven twelve thirteen fourteen fifteen sixteen seventeen eighteen nineteen".Split(' ');
        for (int i = 0; i < ru.Length; i++) Add(i + 3, ru[i] + " " + en[i]);
        ru = "двадцать тридцать сорок пятьдесят шестьдесят семьдесят восемьдесят девяносто".Split(' '); en = "twenty thirty forty fifty sixty seventy eighty ninety".Split(' ');
        for (int i = 0; i < ru.Length; i++) Add((i + 2) * 10, ru[i] + " " + en[i]);
        ru = "сто двести триста четыреста пятьсот шестьсот семьсот восемьсот девятьсот".Split(' ');
        for (int i = 0; i < ru.Length; i++) Add((i + 1) * 100, ru[i]);
        Add(100,"hundred"); Add(1000,"тысяча тысячу тысячи тысяч thousand"); Add(.5,"половина половину half"); Add(1.5,"полтора полторы"); return map;
    }
    public static IEnumerable<string[]> Expand(string[] words, bool partial, bool allowIncomplete = false)
    {
        if (words.Length == 0) { yield return words; yield break; }
        var variants = new List<string[]> { words };
        if (partial && words[^1].All(char.IsLetter))
            foreach (var word in Values.Keys.Concat(new[] { "полчаса", "полминуты", "and" }).Where(w => w.StartsWith(words[^1], StringComparison.Ordinal)).Take(48))
            { var copy = (string[])words.Clone(); copy[^1] = word; variants.Add(copy); }
        var seen = new HashSet<string>();
        foreach (var variant in variants)
        {
            var normalized = Normalize(allowIncomplete && variant[^1] == "and" ? variant.Concat(new[] { "zero" }).ToArray() : variant); if (seen.Add(string.Join(" ", normalized))) yield return normalized;
        }
    }
    private static string[] Normalize(string[] words)
    {
        var result = new List<string>();
        for (int i = 0; i < words.Length;)
        {
            if (words[i] is "полчаса" or "полминуты") { result.Add("0.5"); result.Add(words[i] == "полчаса" ? "часа" : "минуты"); i++; continue; }
            if (!Values.ContainsKey(words[i])) { result.Add(words[i++]); continue; }
            int end = i + 1; while (end < words.Length && (Values.ContainsKey(words[end]) || words[end] == "and")) end++;
            bool consumed = false;
            for (int length = end - i; length >= 1; length--)
                if (TryGroup(words.Skip(i).Take(length).ToArray(), out double value)) { result.Add(value.ToString(CultureInfo.InvariantCulture)); i += length; consumed = true; break; }
            if (!consumed) result.Add(words[i++]);
        }
        return result.ToArray();
    }
    private static bool TryGroup(string[] words, out double value)
    {
        value = 0; int thousands = Array.FindIndex(words, w => Values.GetValueOrDefault(w) == 1000);
        if (thousands >= 0)
        {
            double left = 1, right = 0;
            if (thousands > 0 && !Small(words[..thousands], out left) || thousands + 1 < words.Length && !Small(words[(thousands + 1)..], out right)) return false;
            if (left is < 1 or > 999 || right >= 1000) return false; value = left * 1000 + right; return true;
        }
        return Small(words, out value);
    }
    private static bool Small(string[] words, out double value)
    {
        value = 0; if (words.Length == 0) return false;
        if (words.Length == 1) return Values.TryGetValue(words[0], out value) && value < 1000;
        int index = 0;
        if (words.Length > 1 && words[1] == "hundred" && Values.TryGetValue(words[0], out double multiplier) && multiplier is >= 1 and <= 9) { value = multiplier * 100; index = 2; }
        else if (Values.TryGetValue(words[0], out double hundreds) && hundreds is >= 100 and < 1000) { value = hundreds; index = 1; }
        if (index < words.Length && words[index] == "and" && index > 0) index++;
        if (index == words.Length) return words[^1] != "and";
        if (!Values.TryGetValue(words[index], out double tens) || tens >= 100 || tens < 0) return false;
        if (index + 1 == words.Length) { value += tens; return true; }
        if (index + 2 == words.Length && tens is >= 20 and <= 90 && tens % 10 == 0 && Values.TryGetValue(words[index + 1], out double unit) && unit is >= 1 and <= 9) { value += tens + unit; return true; }
        return false;
    }
}
