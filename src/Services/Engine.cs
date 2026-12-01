using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace TakobotoNeo
{
    public class SearchOutcome
    {
        public List<WordTag> Exact = new List<WordTag>();
        public List<WordTag> Partial = new List<WordTag>();
        public bool Truncated;   // more partial matches exist than were asked for
    }

    /// <summary>What the screens call to get words: a thin layer over our own database (Data\Db.cs) and the search (Data\WordSearch.cs).</summary>
    public static class Engine
    {
        public static string DataFile { get { return Db.DataFile; } }

        public static void Init(string dataDir) { Db.Open(dataDir); }

        /// <summary>One search. <paramref name="max"/> limits only the PARTIAL matches (words that merely start with / contain the text).</summary>
        public static SearchOutcome SearchRaw(string text, int max, int mode = -1, bool exactOnly = false, bool scoped = false) { return WordSearch.Run(text, max, mode, exactOnly, scoped); }

        /// <summary>The entries the text is exactly (a spelling, a reading or a conjugated form), nothing else: quick, for scanning many pieces of a sentence.</summary>
        public static List<WordTag> LookupExact(string text, int max)
        {
            if (string.IsNullOrWhiteSpace(text)) return new List<WordTag>();
            return SearchRaw(text.Trim(), max, -1, true).Exact.Take(max).ToList();
        }

        // ---- search as a person types ---------------------------------------------------------------------------
        static string ToKana(string s)
        {
            try { return Romaji.ToHiragana(s, true) ?? ""; } catch { return ""; }
        }

        static bool HasLatin(string s) { foreach (char c in s) if ((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z')) return true; return false; }

        static bool RomajiLike(string s)
        {
            foreach (char c in s) if (!(c < 128 && (char.IsLetter(c) || c == '\'' || c == '-'))) return false;
            return s.Length > 0;
        }

        /// <summary>Romaji with an UNFINISHED last syllable ("nih", "食b"): it cannot be converted, so every
        /// completion is tried instead (nih -> には にひ にふ にへ にほ). Empty when there is nothing to complete.</summary>
        public static List<string> Completions(string text)
        {
            var result = new List<string>();
            int cut = text.Length;
            while (cut > 0 && ToKana(text.Substring(0, cut)) == "") cut--;   // longest part that can be converted
            if (cut == 0) return result;                                     // nothing converted yet: leave it to the normal search
            string tail = text.Substring(cut);
            if (tail.Length == 0 || tail.Length > 3) return result;
            foreach (char c in tail) if (!char.IsLetter(c)) return result;
            foreach (char vowel in "aiueo")
            {
                string kana = ToKana(text + vowel);
                if (kana != "" && !result.Contains(kana)) result.Add(kana);
            }
            return result;
        }

        /// <summary>Only the words that really START with <paramref name="prefix"/> (a part of a non-existing compound, e.g. 食 and ば for 食ば,
        /// is just noise while a word is being typed).</summary>
        static SearchOutcome StartingWith(SearchOutcome o, string prefix)
        {
            Func<WordTag, bool> ok = t => (t.JapaneseParts ?? new List<WordPart>()).Any(p => p.Text != null && p.Text.StartsWith(prefix, StringComparison.Ordinal));
            var r = new SearchOutcome { Truncated = o.Truncated };
            r.Exact.AddRange(o.Exact.Where(ok));
            r.Partial.AddRange(o.Partial.Where(ok));
            return r;
        }

        /// <summary>Exact matches in the order of <paramref name="exactOrder"/>, then partial matches in the order of
        /// <paramref name="partialOrder"/>; every word once.</summary>
        static SearchOutcome Merge(IEnumerable<SearchOutcome> exactOrder, IEnumerable<SearchOutcome> partialOrder)
        {
            var o = new SearchOutcome();
            var seen = new HashSet<int>();
            foreach (var p in exactOrder) foreach (var t in p.Exact) if (seen.Add(t.WordId)) o.Exact.Add(t);
            foreach (var p in partialOrder) foreach (var t in p.Partial) if (seen.Add(t.WordId)) o.Partial.Add(t);
            o.Truncated = exactOrder.Any(p => p.Truncated) || partialOrder.Any(p => p.Truncated);
            return o;
        }

        /// <summary>The search of the app. Also handles kanji mixed with Latin letters ("食be" -> 食べ), and romaji typed letter by letter
        /// ("nih" already shows 日本...).</summary>
        public static SearchOutcome Search(string text, int max = 32, int mode = -1, bool scoped = false)
        {
            text = (text ?? "").Trim();
            bool japanese = Romaji.ContainsJapanese(text);
            bool latin = HasLatin(text);

            if (japanese && latin)   // mixed: the Latin part is turned into kana
            {
                string kana = ToKana(text);
                if (kana != "") return SearchRaw(kana, max, mode, false, scoped);
                var completions = Completions(text);
                if (completions.Count > 0)
                {
                    var found = completions.Select(c => StartingWith(SearchRaw(c, max, mode, false, scoped), c)).ToList();
                    return Merge(found, found);
                }
                int cut = text.Length;
                while (cut > 0 && ToKana(text.Substring(0, cut)) == "") cut--;
                return cut > 0 ? SearchRaw(ToKana(text.Substring(0, cut)), max, mode, false, scoped) : SearchRaw(text, max, mode, false, scoped);
            }

            var main = SearchRaw(text, max, mode, false, scoped);
            if (!japanese && main.Exact.Count == 0 && text.Length <= 12 && RomajiLike(text))
            {
                var completions = Completions(text);
                if (completions.Count > 0)   // Japanese words that start with the completed syllable first, then the English matches
                {
                    var found = completions.Select(c => StartingWith(SearchRaw(c, max, mode, false, scoped), c)).ToList();
                    return Merge(found.Concat(new[] { main }), found.Concat(new[] { main }));
                }
            }
            return main;
        }

        /// <summary>The dictionary entry for a word (used by the pop-up previews): an exact match, the one with the
        /// given reading when there are several.</summary>
        public static WordTag Lookup(string text, string reading = null)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            var r = SearchRaw(text.Trim(), 200);
            if (r.Exact.Count == 0) return null;
            if (!string.IsNullOrEmpty(reading))
                foreach (var t in r.Exact)
                    if (WordItem.From(t).Reading.Contains(reading) || (t.JapaneseParts ?? new List<WordPart>()).Any(p => p.Text == reading)) return t;
            return r.Exact[0];
        }

        public static Word LoadWord(WordTag tag) { return Db.LoadWord(tag.WordId); }

        public static WordTag TagById(int id) { return Db.Tag(id); }

        /// <summary>The words that contain this text in a writing or reading (the Words tab of a word card).</summary>
        public static List<WordTag> WordsContaining(string text, int exceptId, int max) { return Db.WordsContaining(text, exceptId, max); }

        /// <summary>The words a word is made of (the Words tab of a word card): the pieces of its writing that are words themselves, from left to right,
        /// the longest first. Only by the way a word is WRITTEN, never by sound alone: a piece with kanji must be a spelling of the entry (or the stem of a
        /// verb), a piece of kana a word that is written in kana; the reading of the whole word only chooses between entries that are written the same.
        /// A word of kana alone is split into whole words only (イス inside アイス is noise).</summary>
        public static List<WordTag> WordPieces(string text, int exceptId, int max)
        {
            var result = new List<WordTag>();
            text = (text ?? "").Trim();
            if (text.Length < 2 || text.Length > 24) return result;
            var seen = new HashSet<int> { exceptId };
            var whole = Db.Tag(exceptId);
            var readings = whole == null ? new List<string>() : Readings(whole).ToList();
            Func<string, bool> sounds = r => r.Length > 0 && readings.Any(x => x.Contains(r));   // the reading is a part of the reading of the word
            Func<string, int, bool, List<WordTag>> words = (piece, take, guess) =>   // guess: also an entry the reading does not confirm
            {
                if (!piece.All(c => Romaji.IsKana(c) || Romaji.IsKanji(c) || c == '\u3005')) return new List<WordTag>();
                bool kana = Romaji.IsAllKana(piece);
                if (kana && piece.Length == 1) return new List<WordTag>();   // a particle or one syllable
                var found = LookupExact(piece, 40).Where(t => WrittenAs(t, piece, kana)).ToList();
                if (kana) return found.Take(take).ToList();
                var good = found.Where(t => Readings(t).Any(sounds)).Take(take).ToList();
                if (good.Count > 0 || !guess) return good;
                // no entry sounds like this part of the word: only the one whose usual writing it is (not a rare spelling of another word)
                good = found.Where(t => (t.JapaneseParts ?? new List<WordPart>()).Any(p => p.EntryType == EntryType.Kanji && p.IsPrimary && p.Text == piece)).Take(1).ToList();
                if (good.Count > 0 || piece.Length < 2 || Romaji.IsKanji(piece[piece.Length - 1])) return good;
                // the stem of a verb: 食べ -> 食べる, 乗り -> 乗る
                foreach (var form in VerbForms(piece))
                {
                    good = LookupExact(form, 12).Where(t => (t.JapaneseParts ?? new List<WordPart>()).Any(p => p.EntryType == EntryType.Kanji && p.Text == form)
                        && Readings(t).Any(r => r.Length > 1 && sounds(r.Substring(0, r.Length - 1)))).Take(1).ToList();
                    if (good.Count > 0) return good;
                }
                return good;
            };
            if (Romaji.IsAllKana(text))
            {
                // the split into the fewest whole words: best[i] = the words that cover the first i characters
                var best = new List<List<WordTag>>[text.Length + 1];
                best[0] = new List<List<WordTag>>();
                for (int end = 2; end <= text.Length; end++)
                    for (int start = 0; start <= end - 2; start++)
                    {
                        if (best[start] == null || (start == 0 && end == text.Length)) continue;
                        if (best[end] != null && best[end].Count <= best[start].Count + 1) continue;
                        var found = words(text.Substring(start, end - start), 3, true);
                        if (found.Count > 0) best[end] = new List<List<WordTag>>(best[start]) { found };
                    }
                if (best[text.Length] != null) foreach (var t in best[text.Length].SelectMany(x => x)) if (seen.Add(t.WordId)) result.Add(t);
                return result;
            }
            for (int start = 0; start < text.Length && result.Count < max; start++)
            {
                // kana right after a kanji is the ending of that word (忘れる is not 忘 + れる): no piece starts there
                if (start > 0 && text[start] >= 'ぁ' && text[start] <= 'ゟ' && Romaji.IsKanji(text[start - 1])) continue;
                bool longer = false;
                for (int len = text.Length - start; len >= 1 && result.Count < max; len--)
                {
                    if (len == text.Length) continue;
                    var found = words(text.Substring(start, len), len == 1 ? 1 : 3, len > 1 || !longer);
                    if (found.Count > 0) longer = true;
                    foreach (var t in found) if (seen.Add(t.WordId)) result.Add(t);
                }
            }
            return result;
        }

        static IEnumerable<string> Readings(WordTag t)
        {
            return (t.JapaneseParts ?? new List<WordPart>()).Where(p => p.EntryType != EntryType.Kanji && !string.IsNullOrEmpty(p.Text)).Select(p => p.Text);
        }

        static IEnumerable<string> VerbForms(string stem)
        {
            const string i = "いきぎしじちにびみり", u = "うくぐすずつぬぶむる";
            yield return stem + "る";
            int k = i.IndexOf(stem[stem.Length - 1]);
            if (k >= 0) yield return stem.Substring(0, stem.Length - 1) + u[k];
        }

        static bool WrittenAs(WordTag t, string piece, bool kana)
        {
            var parts = t.JapaneseParts ?? new List<WordPart>();
            if (!kana) return parts.Any(p => p.EntryType == EntryType.Kanji && p.Text == piece);
            bool hasKanji = parts.Any(p => p.EntryType == EntryType.Kanji);
            return !t.Conjugated && parts.Any(p => p.EntryType != EntryType.Kanji && p.Text == piece && (!hasKanji || p.IsKanaWord));
        }

        /// <summary>All the entries the text is exactly (a spelling or a reading), at most <paramref name="max"/>.</summary>
        public static List<WordTag> LookupAll(string text, int max)
        {
            if (string.IsNullOrWhiteSpace(text)) return new List<WordTag>();
            return SearchRaw(text.Trim(), 200).Exact.Take(max).ToList();
        }

        // ---- random words ------------------------------------------------------------------------------------------
        /// <summary>A word that has MANY example sentences is a word people use, so that is the measure of "common": at least this many.</summary>
        public const int CommonMinSentences = 25;

        static bool IsKatakanaWord(WordTag t)
        {
            string main = WordItem.From(t).Main ?? "";
            return main.Length > 0 && main.All(c => (c >= '゠' && c <= 'ヿ') || c == 'ｰ');
        }

        /// <summary>All words (reading in hiragana, id): for the alphabetical index.</summary>
        public static List<KeyValuePair<string, int>> ListAll(Action<int, int> progress = null) { return Db.ListAll(progress); }

        /// <summary>A random entry of the whole dictionary. <paramref name="commonOnly"/>: only words with many example
        /// sentences; <paramref name="skipKatakana"/>: not the words written in katakana (foreign words).</summary>
        public static WordTag RandomWord(bool commonOnly = false, bool skipKatakana = false)
        {
            WordTag any = null;
            for (int i = 0; i < 200; i++)
            {
                int id = Db.RandomId(commonOnly ? CommonMinSentences : 0);
                if (id == 0) continue;
                var t = Db.Tag(id);
                if (t == null) continue;
                if (any == null) any = t;
                if (skipKatakana && IsKatakanaWord(t)) continue;
                return t;
            }
            return any;   // nothing matched in a reasonable time: any word is better than none
        }

        /// <summary>Several different random words.</summary>
        public static List<WordTag> RandomWords(int count, bool commonOnly, bool skipKatakana)
        {
            var list = new List<WordTag>();
            for (int guard = 0; list.Count < count && guard < count * 4; guard++)
            {
                var t = RandomWord(commonOnly, skipKatakana);
                if (t != null && list.All(x => x.WordId != t.WordId)) list.Add(t);
            }
            return list;
        }

        public static WordKanji Kanji(char c) { return Db.Kanji(c); }

        /// <summary>The strokes of a kanji as SVG paths, one per stroke in writing order (KanjiVG). Null when there is no stroke data.</summary>
        public static List<string> StrokePaths(char c) { return Db.StrokePaths(c); }

        /// <summary>Most common kanji first.</summary>
        public static List<WordKanji> OrderedKanji(string chars, int max)
        {
            var list = new List<WordKanji>();
            foreach (char c in chars.Distinct())
            {
                var k = Db.Kanji(c);
                if (k != null) list.Add(k);
            }
            return list.OrderBy(k => k.OrderValue).Take(max).ToList();
        }

        /// <summary>More sentences than this are not loaded (the card then says 3000+).</summary>
        public const int SentenceCap = 3000;

        /// <summary>The example sentences of a word beyond the few recommended ones.</summary>
        public static List<Sentence> MoreSentences(Word w, int max = SentenceCap) { return Db.SentencesOf(w.WordId, false, max); }

        /// <summary>The example sentences of a word in ONE dictionary beyond the few recommended ones.</summary>
        public static List<Sentence> MoreSentences(Dict d, Word w, int max = SentenceCap) { return d.SentencesOf(w.WordId, false, max); }
    }

    /// <summary>What a result row shows, derived from a WordTag.</summary>
    public class WordItem
    {
        public WordTag Tag { get; private set; }
        public string Main { get; private set; }
        public string Reading { get; private set; }
        public string Others { get; private set; }
        public string Meaning { get; private set; }
        public string Mark { get; private set; }
        public string Conjugation { get; private set; }
        public System.Windows.Visibility OthersVis { get { return string.IsNullOrEmpty(Others) ? System.Windows.Visibility.Collapsed : System.Windows.Visibility.Visible; } }
        public System.Windows.Visibility ConjugationVis { get { return string.IsNullOrEmpty(Conjugation) ? System.Windows.Visibility.Collapsed : System.Windows.Visibility.Visible; } }
        public System.Windows.Visibility RemoveVis { get; set; }

        public WordItem() { RemoveVis = System.Windows.Visibility.Collapsed; }

        /// <summary>The construction of a grammar book (a dictionary entry like the others): a result row of the search.</summary>
        public GEntry Grammar { get; private set; }

        /// <param name="tickedOnly">The search page: the row names (and explains from) only the grammar books that are ticked in its filter.</param>
        public static WordItem ForGrammar(GEntry e, string mark, bool tickedOnly = false)
        {
            bool japanese = e.Sections.Count > 0;      // the book 日本語文型辞典 (dictionaries 0-2)
            var parts = e.Bk3s.ToList();
            string meaning = e.Subtitle ?? "";
            if (tickedOnly)
            {
                var ticked = parts.Where(b => TakobotoNeo.Grammar.Wanted(b.Book)).ToList();
                bool first = japanese && Enumerable.Range(0, 3).Any(i => e.In[i] && TakobotoNeo.Grammar.Wanted(i));
                if (first || ticked.Count > 0)      // a row that was asked for by a link may have no ticked book at all
                {
                    if (ticked.Count < parts.Count) meaning = string.Join(" \u00B7 ", ticked.Select(b => b.Counterpart).Where(c => !string.IsNullOrWhiteSpace(c)).Distinct());
                    japanese = first; parts = ticked;
                }
            }
            string books = string.Join(" \u00B7 ", new[] { japanese ? TakobotoNeo.Grammar.Sources[0] : null }.Concat(parts.Select(b => TakobotoNeo.Grammar.Sources[b.Book])).Where(x => x != null).Distinct());
            return new WordItem { Grammar = e, Main = e.Title, Reading = "", Others = "Grammar  \u00B7  " + books, Meaning = meaning, Mark = mark };
        }

        /// <summary>The entry of a saved list this row stands for (the lists page).</summary>
        public SavedEntry Entry { get; set; }

        /// <summary>The article of the Reference a row of a list stands for.</summary>
        public RfArticle Article { get; private set; }

        public static WordItem ForArticle(RfArticle a)
        {
            return new WordItem { Article = a, Main = a.Title, Reading = "", Others = a.Group, Meaning = a.Summary ?? "", Mark = "" };
        }

        // the name a screen reader announces for a row
        public override string ToString() { return Main + (string.IsNullOrEmpty(Reading) ? "" : " (" + Reading + ")") + " - " + Meaning; }

        public static WordItem From(WordTag t, bool removable = false)
        {
            var parts = t.JapaneseParts ?? new List<WordPart>();
            var kanji = parts.Where(p => p.EntryType == EntryType.Kanji).ToList();
            var kana = parts.Where(p => p.EntryType == EntryType.Kana).ToList();
            var mainPart = kanji.FirstOrDefault(p => p.IsPrimary) ?? kanji.FirstOrDefault();
            var item = new WordItem { Tag = t, Mark = t.HighlightText };

            if (mainPart != null)
            {
                item.Main = mainPart.Text;
                var reads = kana.Where(p => p.IsPrimary).Select(p => p.Text).ToList();
                if (reads.Count == 0 && kana.Count > 0) reads.Add(kana[0].Text);
                item.Reading = string.Join("、", reads);
                var others = kanji.Where(p => p != mainPart).Select(p => p.Text)
                    .Concat(kana.Where(p => !reads.Contains(p.Text)).Select(p => p.Text));
                item.Others = string.Join("、", others);
            }
            else
            {
                var m = kana.FirstOrDefault(p => p.IsPrimary) ?? kana.FirstOrDefault() ?? parts.FirstOrDefault();
                item.Main = m != null ? m.Text : "";
                item.Reading = "";
                item.Others = string.Join("、", kana.Where(p => p != m).Select(p => p.Text));
            }

            // the meaning line, in the languages the user wants (the engine's own text mixes all languages)
            string meaning = "", more = "";
            if (t.TranslationParts != null && t.TranslationParts.Count > 0)
            {
                var shown = Langs.OneLanguage(t.TranslationParts, t.HighlightText);   // one language per row, not English + German + French in one line
                meaning =string.Join(", ", shown.Where(p => p.IsPrimary).Select(p => p.Text));
                more = string.Join(", ", shown.Where(p => !p.IsPrimary).Select(p => p.Text));
            }
            item.Meaning = more.Length == 0 ? meaning : meaning.Length == 0 ? more : meaning + "; " + more;
            if (t.Conjugated && !string.IsNullOrEmpty(t.ConjugatedText)) item.Conjugation = "Conjugated: " + t.ConjugatedText;
            if (removable) item.RemoveVis = System.Windows.Visibility.Visible;
            return item;
        }
    }
}
