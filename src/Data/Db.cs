using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace TakobotoNeo
{
    /// <summary>The databases of the program (folder data): the CORE (takoboto-neo.db: kanji, radicals, conjugation, the English grammar book and the reference) and
    /// the language dictionaries (dict-en.db, dict-de.db, dict-fr.db, dict-ru.db), each a file of its own (<see cref="Dict"/>). The screens read
    /// everything here.</summary>
    public static class Db
    {
        static Sqlite sql;
        public static string DataFile { get; private set; }
        /// <summary>The core database.</summary>
        public static Sqlite Sql { get { return sql; } }

        /// <summary>Every dictionary there is, in the order of the word card (English, German, French, Russian).</summary>
        public static List<Dict> Dicts { get; private set; }

        /// <summary>The grammar dictionaries (gram-ja.db, gram-en.db, gram-zh.db), in this order; none when the books are not there (the public edition).</summary>
        public static List<GramDict> GramDicts { get; private set; }

        /// <summary>The dictionaries the user wants (the filter button of the search box); when none is ticked, all of them.</summary>
        public static List<Dict> Active
        {
            get
            {
                var a = Dicts.Where(d => Langs.Wanted(d.Language)).ToList();
                return a.Count > 0 ? a : Dicts;
            }
        }

        /// <summary>The dictionaries the search, the random words and the index of all words use: exactly the ticked ones - none when only grammar books
        /// are ticked. (A card that was opened is read from <see cref="Active"/>.)</summary>
        public static List<Dict> Scope { get { return Dicts.Where(d => Langs.Wanted(d.Language)).ToList(); } }

        /// <summary>The first wanted dictionary: the one that is used when only one can be (the sentences of the grammar search).</summary>
        public static Dict Primary { get { return Active.FirstOrDefault(); } }

        public static void Open(string dataDir)
        {
            DataFile = Path.Combine(dataDir, "takoboto-neo.db");
            if (!File.Exists(DataFile)) throw new FileNotFoundException("The dictionary database was not found.", DataFile);
            sql = Sqlite.OpenReadOnly(DataFile);
            Conjugator.Load(sql);
            var list = new List<Dict>();
            foreach (var f in Directory.GetFiles(dataDir, "dict-*.db"))
            {
                try { list.Add(Dict.Open(f)); }
                catch (Exception ex) { App.Log(ex); }
            }
            if (list.Count == 0) throw new FileNotFoundException("No dictionary was found (dict-en.db ...).", dataDir);
            Dicts = list.OrderBy(d => { int i = Array.IndexOf(Langs.Order, d.Language); return i < 0 ? 99 : i; }).ToList();
            var grammar = new List<GramDict>();
            foreach (var f in Directory.GetFiles(dataDir, "gram-*.db"))
            {
                try { grammar.Add(GramDict.Open(f)); }
                catch (Exception ex) { App.Log(ex); }
            }
            GramDicts = grammar.OrderBy(g => g.Index).ToList();
        }

        // ---- languages ---------------------------------------------------------------------------------------------------
        public static Language LanguageOf(string code)
        {
            switch (code)
            {
                case "en": return Language.English;
                case "fr": return Language.French;
                case "de": return Language.German;
                case "ru": return Language.Russian;
                case "zh": return Language.Chinese;
                case "ja": return Language.Japanese;
                default: return Language.English;
            }
        }

        public static string CodeOf(Language l)
        {
            switch (l) { case Language.French: return "fr"; case Language.German: return "de"; case Language.Russian: return "ru"; case Language.Chinese: return "zh"; case Language.Japanese: return "ja"; default: return "en"; }
        }

        static WordType TypeOf(int n) { return n >= 0 && n <= (int)WordType.VerbGozaru ? (WordType)n : WordType.NoType; }

        const int Chunk = 64;   // the ids are looked up this many at a time (the statement text stays the same, so it is prepared once)

        internal static IEnumerable<List<int>> Chunks(IList<int> ids)
        {
            for (int i = 0; i < ids.Count; i += Chunk)
            {
                var part = ids.Skip(i).Take(Chunk).ToList();
                while (part.Count < Chunk) part.Add(part[0]);
                yield return part;
            }
        }

        internal static readonly string InMarks = Sqlite.Marks(Chunk);

        // ---- result rows -----------------------------------------------------------------------------------------------------
        /// <summary>The words with their writings and meanings (what a result row needs), in the order of <paramref name="ids"/>. The writings come from the first
        /// wanted dictionary that has the word, the meanings from every wanted dictionary (each marked with its language).</summary>
        public static List<WordTag> Tags(IList<int> ids)
        {
            var dicts = Active;
            var forms = new Dictionary<int, List<WordPart>>();
            var formsFrom = new Dictionary<int, Dict>();
            var meanings = new Dictionary<int, List<WordPart>>();
            foreach (var part in Chunks(ids))
            {
                var args = part.Cast<object>().ToArray();
                foreach (var d in dicts)
                {
                    var dict = d;
                    dict.Sql.Each("SELECT word_id, role, text, kind, is_primary, word_type, kana_word FROM word_forms WHERE word_id IN (" + InMarks + ") ORDER BY word_id, ord", r =>
                    {
                        int id = r.Int(0);
                        Dict src;
                        if (formsFrom.TryGetValue(id, out src) && src != dict) return;     // the writings of a word are those of the first dictionary that has it
                        formsFrom[id] = dict;
                        List<WordPart> l;
                        if (!forms.TryGetValue(id, out l)) forms[id] = l = new List<WordPart>();
                        l.Add(new WordPart { WordId = id, Text = r.Str(2), EntryType = r.Int(3) == 1 ? EntryType.Kanji : EntryType.Kana, IsPrimary = r.Int(4) == 1, WordType = TypeOf(r.Int(5)), IsKanaWord = r.Int(6) == 1, Language = Language.Japanese });
                    }, args);
                    dict.Sql.Each("SELECT word_id, text, is_primary FROM word_meanings WHERE word_id IN (" + InMarks + ") ORDER BY word_id, meaning_no, ord", r =>
                    {
                        int id = r.Int(0);
                        List<WordPart> l;
                        if (!meanings.TryGetValue(id, out l)) meanings[id] = l = new List<WordPart>();
                        l.Add(new WordPart { WordId = id, Text = r.Str(1), Language = dict.Language, IsPrimary = r.Int(2) == 1, EntryType = EntryType.Sense });
                    }, args);
                }
            }
            var result = new List<WordTag>();
            foreach (int id in ids)
            {
                List<WordPart> f, m;
                if (!forms.TryGetValue(id, out f)) continue;
                meanings.TryGetValue(id, out m);
                result.Add(new WordTag(id, false, null) { JapaneseParts = f, TranslationParts = m ?? new List<WordPart>() });
            }
            return result;
        }

        /// <summary>The words that have a writing or a reading CONTAINING <paramref name="text"/> (not the word itself): first those that start with it,
        /// then the shorter ones, the more common ones first. The matching text is marked in the rows.</summary>
        public static List<WordTag> WordsContaining(string text, int exceptId, int max)
        {
            if (string.IsNullOrEmpty(text)) return new List<WordTag>();
            string esc = text.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");
            var ids = new List<int>();
            var seen = new HashSet<int>();
            foreach (var d in Active)
            {
                var found = d.Ids("SELECT f.word_id FROM word_forms f JOIN words w ON w.id = f.word_id WHERE f.text LIKE ? ESCAPE '\\' AND f.word_id <> ? " +
                                  "GROUP BY f.word_id ORDER BY MIN(CASE WHEN f.text LIKE ? ESCAPE '\\' THEN 0 ELSE 1 END), MIN(LENGTH(f.text)), MAX(w.rank) DESC, f.word_id LIMIT ?",
                                  "%" + esc + "%", exceptId, esc + "%", max);
                foreach (int i in found) if (ids.Count < max && seen.Add(i)) ids.Add(i);
            }
            var tags = Tags(ids);
            foreach (var t in tags) t.HighlightText = text;
            return tags;
        }

        public static WordTag Tag(int id)
        {
            var l = Tags(new[] { id });
            return l.Count > 0 ? l[0] : null;
        }

        // ---- a whole word ----------------------------------------------------------------------------------------------------
        /// <summary>The card of a word: the writings and readings from the first wanted dictionary that has it, then one section for each wanted dictionary
        /// that has it (its meanings and its example sentences), the kanji from the core.</summary>
        public static Word LoadWord(int id)
        {
            var w = new Word(id);
            var dicts = Active.Where(d => d.Has(id)).ToList();
            if (dicts.Count == 0) return null;
            var first = dicts[0];

            var infos = new Dictionary<int, List<WordInfo>>();
            first.Sql.Each("SELECT f.form_ord, i.code, i.text FROM form_infos f JOIN infos i ON i.id = f.info WHERE f.word_id = ? ORDER BY f.form_ord, f.ord", r =>
            {
                List<WordInfo> l;
                if (!infos.TryGetValue(r.Int(0), out l)) infos[r.Int(0)] = l = new List<WordInfo>();
                l.Add(new WordInfo { Code = r.Str(1), Text = r.Str(2) });
            }, id);
            first.Sql.Each("SELECT ord, role, text, kind, is_primary, word_type, kana_word FROM word_forms WHERE word_id = ? ORDER BY ord", r =>
            {
                var p = new WordPart { WordId = id, Text = r.Str(2), EntryType = r.Int(3) == 1 ? EntryType.Kanji : EntryType.Kana, IsPrimary = r.Int(4) == 1, WordType = TypeOf(r.Int(5)), IsKanaWord = r.Int(6) == 1, Language = Language.Japanese };
                List<WordInfo> l;
                if (infos.TryGetValue(r.Int(0), out l)) p.Infos = l;
                (r.Int(1) == 0 ? w.MainEntries : w.Readings).Add(p);
            }, id);
            if (w.MainEntries.Count == 0 && w.Readings.Count == 0) return null;

            // what each dictionary says: its senses (meaning, kind of word) and its example sentences
            foreach (var d in dicts)
            {
                var minfo = new Dictionary<int, List<WordInfo>>();
                d.Sql.Each("SELECT w.meaning_no, i.code, i.text FROM word_infos w JOIN infos i ON i.id = w.info WHERE w.word_id = ? ORDER BY w.meaning_no, w.ord", r =>
                {
                    List<WordInfo> l;
                    if (!minfo.TryGetValue(r.Int(0), out l)) minfo[r.Int(0)] = l = new List<WordInfo>();
                    l.Add(new WordInfo { Code = r.Str(1), Text = r.Str(2) });
                }, id);
                var byNo = new SortedDictionary<int, WordMeaning>();
                d.Sql.Each("SELECT meaning_no, text, is_primary FROM word_meanings WHERE word_id = ? ORDER BY meaning_no, ord", r =>
                {
                    WordMeaning m;
                    if (!byNo.TryGetValue(r.Int(0), out m)) byNo[r.Int(0)] = m = new WordMeaning();
                    m.Parts.Add(new WordPart { WordId = id, Text = r.Str(1), Language = d.Language, IsPrimary = r.Int(2) == 1, EntryType = EntryType.Sense });
                }, id);
                var wd = new WordDictionary { Dict = d };
                foreach (var kv in byNo)
                {
                    List<WordInfo> l;
                    if (minfo.TryGetValue(kv.Key, out l)) kv.Value.Infos = l;
                    wd.Senses.Add(kv.Value);
                }
                wd.Recommended = d.SentencesOf(id, true, 100);
                w.Dicts.Add(wd);
            }

            // the kanji of the writings: the main writing first, then the other ones (a kanji that is only in the other writings is shown paler)
            var primaryChars = new List<char>();
            var otherChars = new List<char>();
            foreach (var p in w.MainEntries.Where(x => x.EntryType == EntryType.Kanji).OrderBy(x => x.IsPrimary ? 0 : 1))
                foreach (char c in p.Text)
                {
                    if (!Romaji.IsKanji(c)) continue;
                    var list = p.IsPrimary ? primaryChars : otherChars;
                    if (!primaryChars.Contains(c) && !otherChars.Contains(c)) list.Add(c);
                }
            foreach (char c in primaryChars.Concat(otherChars))
            {
                var k = Kanji(c);
                if (k == null) continue;
                var copy = new WordKanji { Kanji = k.Kanji, OnReading = k.OnReading, KunReading = k.KunReading, OrderValue = k.OrderValue, Meanings = k.Meanings, KanjiStrokes = k.KanjiStrokes };
                copy.IsSecondary = otherChars.Contains(c);
                copy.Opacity = copy.IsSecondary ? 0.5 : 1;
                w.Kanjis.Add(copy);
            }

            w.Forms = Conjugator.Make(w);
            return w;
        }

        // ---- kanji -----------------------------------------------------------------------------------------------------------
        static readonly Dictionary<char, WordKanji> kanjiCache = new Dictionary<char, WordKanji>();

        public static WordKanji Kanji(char c)
        {
            lock (kanjiCache)
            {
                WordKanji k;
                if (kanjiCache.TryGetValue(c, out k)) return k;
                var cs = c.ToString();
                string strokes = null;
                sql.Each("SELECT on_reading, kun_reading, order_value, strokes FROM kanji WHERE char = ?", r =>
                {
                    k = new WordKanji { Kanji = cs, OnReading = r.Str(0), KunReading = r.Str(1), OrderValue = (ushort)r.Int(2) };
                    strokes = r.Str(3);
                }, cs);
                if (k != null)
                {
                    sql.Each("SELECT lang, text FROM kanji_meanings WHERE char = ?", r => k.Meanings.Add(new KanjiMeaning { Language = LanguageOf(r.Str(0)), Text = r.Str(1) }), cs);
                    if (!string.IsNullOrEmpty(strokes))
                    {
                        var paths = strokes.Split('|');
                        for (int m = 0; m < paths.Length; m++)       // step m: the strokes 0..m, the last of them is the new one
                        {
                            var step = new KanjiStrokes();
                            for (int n = 0; n <= m; n++) step.Paths.Add(new StrokePath { Data = paths[n], IsLast = n == m });
                            k.KanjiStrokes.Add(step);
                        }
                    }
                }
                kanjiCache[c] = k;
                return k;
            }
        }

        /// <summary>The strokes of a kanji as SVG paths, one per stroke in writing order; null when there is none.</summary>
        public static List<string> StrokePaths(char c)
        {
            var k = Kanji(c);
            if (k == null || k.KanjiStrokes.Count == 0) return null;
            return k.KanjiStrokes.Select(step => step.Paths.FirstOrDefault(p => p.IsLast)).Where(p => p != null).Select(p => p.Data).ToList();
        }

        // ---- sentences of the first wanted dictionary (the grammar search for constructions with gaps, the render test) ------------------------
        public static List<Sentence> SentencesWith(IList<string> parts, int max) { var d = Primary; return d == null ? new List<Sentence>() : d.SentencesWith(parts, max); }

        public static List<Sentence> SentencesOf(int wordId, bool recommendedOnly, int max) { var d = Primary; return d == null ? new List<Sentence>() : d.SentencesOf(wordId, recommendedOnly, max); }

        // ---- lists of words ----------------------------------------------------------------------------------------------------
        /// <summary>All words of the ticked dictionaries with their reading (hiragana), for the alphabetical index; a word that is in several of them once.
        /// <paramref name="progress"/> is told now and then how many entries have been read, and of how many.</summary>
        public static List<KeyValuePair<string, int>> ListAll(Action<int, int> progress = null)
        {
            var seen = new HashSet<int>();
            var all = new List<KeyValuePair<string, int>>();
            var dicts = Scope;
            int total = dicts.Sum(d => int.Parse(d.Sql.Scalar("SELECT COUNT(*) FROM words") ?? "0")), done = 0;
            if (progress != null) progress(0, total);
            foreach (var d in dicts)
                d.Sql.Each("SELECT kana_key, id FROM words", r =>
                {
                    int id = r.Int(1);
                    if (seen.Add(id)) all.Add(new KeyValuePair<string, int>(r.Str(0) ?? "", id));
                    if (++done % 2000 == 0 && progress != null) progress(done, total);
                });
            if (progress != null) progress(total, total);
            return all;
        }

        static readonly Random rng = new Random();

        /// <summary>A random word of one of the ticked dictionaries (0 when none is ticked); <paramref name="minSentences"/>: only words with at least that many
        /// example sentences, when that dictionary has such words.</summary>
        public static int RandomId(int minSentences)
        {
            var dicts = Scope;
            if (dicts.Count == 0) return 0;
            var d = dicts[rng.Next(dicts.Count)];
            string v = d.Sql.Scalar("SELECT id FROM words WHERE rank >= ? AND id >= ? ORDER BY id LIMIT 1", minSentences, 1000000 + rng.Next(0, 1830000));
            if (v == null) v = d.Sql.Scalar("SELECT id FROM words WHERE rank >= ? ORDER BY id LIMIT 1", minSentences);
            if (v == null && minSentences > 0) return RandomId(0);
            return v == null ? 0 : int.Parse(v);
        }

        // ---- radicals ------------------------------------------------------------------------------------------------------------
        static List<KanjiRadical> radicals;

        public static List<KanjiRadical> Radicals()
        {
            if (radicals == null)
                radicals = sql.Query("SELECT radical, strokes, kanji FROM radicals ORDER BY ord", r => new KanjiRadical(r.Str(0)[0], r.Int(1), r.Str(2)));
            return radicals;
        }
    }
}
