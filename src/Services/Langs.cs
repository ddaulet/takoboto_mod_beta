using System;
using System.Collections.Generic;
using System.Linq;

namespace TakobotoNeo
{
    /// <summary>Which translation languages the user wants to see (Settings), and what to do when an entry has nothing
    /// in them.</summary>
    public static class Langs
    {
        public static bool Wanted(Language l)
        {
            var s = Store.Settings;
            switch (l)
            {
                case Language.English: return s.English;
                case Language.French: return s.French;
                case Language.German: return s.German;
                case Language.Russian: return s.Russian;
                case Language.Chinese: return s.Chinese;
                default: return true;
            }
        }

        /// <summary>The order of the language dictionaries: the first wanted language that a word has is the one its one-line meaning is written in.</summary>
        public static readonly Language[] Order = { Language.English, Language.German, Language.French, Language.Russian, Language.Chinese };

        /// <summary>The meaning of a word for a LIST row: the glosses of ONE language, never a mixture. That is the language the user typed when the
        /// text that was looked for is in one of the glosses (<paramref name="mark"/>), otherwise the first wanted language the word has.</summary>
        public static List<WordPart> OneLanguage(IList<WordPart> parts, string mark)
        {
            var all = (parts ?? new List<WordPart>()).ToList();
            var wanted = all.Where(p => Wanted(p.Language)).ToList();
            if (wanted.Count == 0) wanted = all;
            Language? chosen = null;
            if (!string.IsNullOrEmpty(mark))
                foreach (var l in Order)
                    if (wanted.Any(p => p.Language == l && p.Text != null && p.Text.IndexOf(mark, StringComparison.OrdinalIgnoreCase) >= 0)) { chosen = l; break; }
            if (chosen == null)
                foreach (var l in Order)
                    if (wanted.Any(p => p.Language == l)) { chosen = l; break; }
            return chosen == null ? wanted : wanted.Where(p => p.Language == chosen.Value).ToList();
        }

        /// <summary>Is <paramref name="code"/> in the comma separated list?</summary>
        public static bool InList(string csv, string code) { return ("," + (csv ?? "") + ",").Contains("," + code + ","); }

        /// <summary>The list with <paramref name="code"/> put in or taken out.</summary>
        public static string Put(string csv, string code, bool present)
        {
            var items = (csv ?? "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).Where(x => x != code).ToList();
            if (present) items.Add(code);
            return string.Join(",", items);
        }

        /// <summary>The items to show: those written in a wanted language. When there are NONE in the wanted languages
        /// (e.g. only Russian is ticked, but this word has no Russian translation) everything there is is shown instead -
        /// an empty meaning would be worse than a translation in another language. The order is kept (English first).</summary>
        public static List<T> Pick<T>(IEnumerable<T> items, Func<T, Language> language)
        {
            var all = (items ?? Enumerable.Empty<T>()).ToList();
            var wanted = all.Where(i => Wanted(language(i))).ToList();
            return wanted.Count > 0 ? wanted : all;
        }
    }
}
