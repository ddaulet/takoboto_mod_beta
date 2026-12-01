using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace TakobotoNeo
{
    /// <summary>One example sentence of a grammar construction: the Japanese sentence and its English and Chinese translations.</summary>
    public class GExample
    {
        public int Id;               // the number of the sentence (the same in all the grammar dictionaries)
        public int Ord;
        public string Ja = "";
        public string En = "";       // the translation in the English dictionary (gram-en.db) ...
        public string Zh = "";       // ... and in the Chinese one (gram-zh.db)
        public string Tok = "";      // the words and readings of Ja (see WordView.TokenText)
    }

    /// <summary>One meaning / pattern of a construction ("1a Nのあいだ〈空間〉"): its connection patterns, the explanation in Japanese, English and
    /// Chinese, and the examples.</summary>
    public class GSection
    {
        public int Id;
        public int Ord;
        public string Label = "";
        public string Connection = "";
        public string ExplJa = "";
        public string ExplEn = "";
        public string ExplZh = "";
        public string TokJa = "";    // the words and readings of ExplJa
        public List<GExample> Examples = new List<GExample>();
    }

    /// <summary>A block of an entry of the book "日本語文法辞典【基本編】" (kind: key / form / ex / p / list; sec: key / examples / notes / related).</summary>
    public class BkBlock
    {
        public string Kind = "", Sec = "", A = "", B = "", C = "", D = "";
        public string Ja = "", Tok = "", En = "";      // an example: its sentence (kind "ex")
        /// <summary>The other variants of this example (the book prints them as A / B on one line, with ONE translation after the last): they are
        /// shown right after it, and the translation of this block comes after the last of them. The build script marks such a block with a fourth part "+" in D.</summary>
        public List<BkBlock> Variants = new List<BkBlock>();

        /// <summary>Adds the block to the list; a variant of the example before it goes to that example.</summary>
        internal static void Append(List<BkBlock> list, BkBlock b)
        {
            var d = b.D.Split('|');
            var last = list.Count > 0 ? list[list.Count - 1] : null;
            if (d.Length > 3 && d[3] == "+" && last != null && last.Kind == b.Kind && last.Sec == b.Sec) last.Variants.Add(b);
            else list.Add(b);
        }
    }

    /// <summary>The part of an entry of the book "日本語文法辞典【基本編】" that the grammar entries of the other book do not have.</summary>
    public class Bk3
    {
        public string Title = "", Romaji = "", Pos = "", Counterpart = "", Ant = "", Rel = "", Meaning = "";
        public int Book = 3;      // the dictionary it comes from: 3 = 日本語文法辞典【基本編】, 4 = 日本語文法辞典【中級編】 (index into Grammar.Sources)
        public List<BkBlock> Blocks = new List<BkBlock>();
    }

    public class GEntry
    {
        public string Yomi = "";           // the headword in kana (kanji read by their furigana): the order of the lists, and the search by reading
        public int Book = 2;               // while loading: 2 = 日本語文型辞典, 3 = 日本語文法辞典【基本編】 (after the merge an entry has both kinds of parts)
        public Bk3 Bk;                      // while loading: the part of the book 3
        public List<Bk3> Bk3s = new List<Bk3>();   // the parts of the book 日本語文法辞典【基本編】 (one for every homonym: に1, に2, ...); the numbers are not shown
        public List<int> Ids = new List<int>();     // the ids of all entries that were merged into this one (one card per word)
        public int Id;
        public string Title = "";                  // the headword ("あと１")
        public List<GSection> Sections = new List<GSection>();
        public List<GEntry> ReferencedBy = new List<GEntry>();   // the constructions whose texts point to this one ("→【…】")
        public string Key = "";        // the headword without the variant number and the dots, for matching
        public string SearchText = ""; // everything that can be searched, lower case
        public string[] Text = { "", "", "", "", "" };   // ... and the same per dictionary: 0 Japanese, 1 English, 2 Chinese (the book 日本語文型辞典), 3 and 4 the two books of Makino and Tsutsui
        public bool[] In = new bool[Grammar.Count];              // which dictionaries have this construction
        public string Subtitle { get; set; }   // a short line under the title in the list (a property: it is bound in the list)
        public string TitleText { get { return Title; } }
        public override string ToString() { return Title; }
    }

    public class GrammarData
    {
        public List<GEntry> Entries = new List<GEntry>();
    }

    /// <summary>The grammar section: the grammar books in our own database (tables grammar_entries / grammar_senses / grammar_examples; an example is
    /// a sentence of the same table as the dictionary's). They are the user's own books and are NOT part of the public database: without them the
    /// program has no Grammar page.</summary>
    public static class Grammar
    {
        static bool? available;
        public static bool Available
        {
            get
            {
                if (available == null)
                {
                    try { available = Db.GramDicts.Count > 0 || HasBook3; }
                    catch { available = false; }
                }
                return available.Value;
            }
        }

        static bool? hasBook3;
        /// <summary>Is the English book 日本語文法辞典【基本編】 in the core database?</summary>
        public static bool HasBook3
        {
            get
            {
                if (hasBook3 == null)
                {
                    try { hasBook3 = int.Parse(Db.Sql.Scalar("SELECT COUNT(*) FROM bk_entries") ?? "0") > 0; }
                    catch { hasBook3 = false; }
                }
                return hasBook3.Value;
            }
        }

        // the dictionaries of the grammar: 0-2 the three languages of the book 日本語文型辞典 (data\gram-*.db), 3 the English book 日本語文法辞典【基本編】, 4 日本語文法辞典【中級編】
        public const int Count = 5;
        public static readonly string[] Keys = { "GR1-JA", "GR1-EN", "GR1-ZH", "GR2-EN", "GR3-EN" };
        public static readonly string[] Sources = { "日本語文型辞典", "日本語文型辞典", "日本語文型辞典", "日本語文法辞典【基本編】", "日本語文法辞典【中級編】" };
        public static readonly string[] Pairs = { "JP-JP", "JP-EN", "JP-ZH", "JP-EN", "JP-EN" };
        public static readonly string[] Names = { "Japanese\u2013Japanese", "Japanese\u2013English", "Japanese\u2013Chinese", "Japanese\u2013English", "Japanese\u2013English" };

        /// <summary>Is dictionary i (0..4) ticked in the filter of the search box?</summary>
        public static bool Wanted(int i) { return !Langs.InList(Store.Settings.HiddenGrammar, Keys[i]); }

        /// <summary>The dictionaries that are there (the places 0..4).</summary>
        public static List<int> Present()
        {
            var l = Db.GramDicts.Select(g => g.Index).ToList();
            if (HasBook3)
                try { Db.Sql.Each("SELECT DISTINCT book FROM bk_entries ORDER BY book", r => l.Add(r.Int(0))); }
                catch (Exception ex) { App.Log(ex); }
            return l;
        }

        public static string Expl(GSection s, int i) { return i == 0 ? s.ExplJa : i == 1 ? s.ExplEn : s.ExplZh; }
        public static string Tr(GExample x, int i) { return i == 1 ? x.En : i == 2 ? x.Zh : null; }

        /// <summary>Has this meaning anything to say in dictionary i (0..2): an explanation, or examples (translated into that language)?</summary>
        public static bool SectionIn(GSection s, int i)
        {
            if (!string.IsNullOrWhiteSpace(Expl(s, i))) return true;
            return s.Examples.Any(x => i == 0 || !string.IsNullOrWhiteSpace(Tr(x, i)));
        }

        static GrammarData data;
        static Task loading;
        static readonly object Gate = new object();

        public static Task EnsureLoaded()
        {
            lock (Gate)
            {
                if (loading == null && Available) loading = Task.Run(() => Load());
                return loading ?? Task.FromResult(0);
            }
        }

        public static List<GEntry> Entries { get { return data == null ? new List<GEntry>() : data.Entries; } }
        public static bool Loaded { get { return data != null; } }

        /// <summary>A reference to another construction in a text: →【てあげる】</summary>
        public static readonly Regex RefRe = new Regex(@"→?\s*【([^】]+)】");

        static readonly Regex KeyClean = new Regex(@"[0-9０-９₀-₉¹²³⁰⁴-⁹…～〜\.．　／/・＋+\s\(\)（）]");   // also the small numbers of the headwords (あと₁)

        public static string KeyOf(string s)
        {
            return KeyClean.Replace(s ?? "", "");
        }

        static void Load()
        {
            try
            {
                var d = new GrammarData();
                var entries = new Dictionary<int, GEntry>();
                var sections = new Dictionary<int, GSection>();
                // the three dictionaries of the book 日本語文型辞典: every file says its own language; the constructions, meanings and sentences are joined by their numbers
                foreach (var gd in Db.GramDicts)
                {
                    int li = gd.Index;
                    gd.Sql.Each("SELECT id, title FROM g_entries ORDER BY id", r =>
                    {
                        if (entries.ContainsKey(r.Int(0))) return;
                        var e = new GEntry { Id = r.Int(0), Title = r.Str(1) ?? "" };
                        entries[e.Id] = e; d.Entries.Add(e);
                    });
                    gd.Sql.Each("SELECT id, entry_id, ord, label, connection, expl, tok FROM g_senses ORDER BY entry_id, ord", r =>
                    {
                        GEntry e;
                        if (!entries.TryGetValue(r.Int(1), out e)) return;
                        GSection sec;
                        if (!sections.TryGetValue(r.Int(0), out sec))
                        {
                            sec = new GSection { Id = r.Int(0), Ord = r.Int(2), Label = r.Str(3) ?? "", Connection = r.Str(4) ?? "" };
                            sections[sec.Id] = sec; e.Sections.Add(sec);
                        }
                        string text = r.Str(5) ?? "";
                        if (li == 0) { sec.ExplJa = text; sec.TokJa = r.Str(6) ?? ""; }
                        else if (li == 1) sec.ExplEn = text;
                        else sec.ExplZh = text;
                    });
                    gd.Sql.Each("SELECT g.sense_id, g.ord, s.id, s.ja, s.tok, s.tr FROM g_examples g JOIN g_sentences s ON s.id = g.sentence_id ORDER BY g.sense_id, g.ord", r =>
                    {
                        GSection sec;
                        if (!sections.TryGetValue(r.Int(0), out sec)) return;
                        var x = sec.Examples.FirstOrDefault(q => q.Id == r.Int(2));
                        if (x == null) { x = new GExample { Id = r.Int(2), Ord = r.Int(1), Ja = r.Str(3) ?? "", Tok = r.Str(4) ?? "" }; sec.Examples.Add(x); }
                        if (li == 1) x.En = r.Str(5) ?? ""; else if (li == 2) x.Zh = r.Str(5) ?? "";
                    });
                }
                foreach (var e in d.Entries)
                {
                    e.Sections.Sort((p, q) => p.Ord.CompareTo(q.Ord));
                    foreach (var sec in e.Sections) sec.Examples.Sort((p, q) => p.Ord.CompareTo(q.Ord));
                }
                LoadBook3(d);
                var readings = HeadReadings();
                foreach (var e in d.Entries) e.Yomi = Hiragana(KeyOf(ReadingOf(HeadwordOf(e.Title), readings)));
                // both books in one list, in the order of the kana (katakana as hiragana, kanji headwords after the kana); equal keys keep the order of the books
                d.Entries = d.Entries.Select((e, i) => new { e, i, k = SortKey(e.Yomi) }).OrderBy(x => x.k, StringComparer.Ordinal).ThenBy(x => x.i).Select(x => x.e).ToList();
                foreach (var e in d.Entries)
                {
                    e.Key = KeyOf(e.Title);
                    if (e.Book == 3)
                    {
                        int bi = e.Bk.Book;
                        e.Text[bi] = (e.Title + " " + e.Bk.Romaji + " " + e.Bk.Counterpart + " " + e.Bk.Meaning).ToLowerInvariant();
                        e.In[bi] = true;
                        e.SearchText = e.Text[bi]; e.Subtitle = e.Bk.Counterpart; continue;
                    }
                    for (int li = 0; li < 3; li++)
                    {
                        var sb = new System.Text.StringBuilder();
                        sb.Append(e.Title).Append(' ');
                        foreach (var sec in e.Sections.Where(q => SectionIn(q, li)))
                            sb.Append(sec.Label).Append(' ').Append(sec.Connection).Append(' ').Append(Expl(sec, li)).Append(' ');
                        e.Text[li] = sb.ToString().ToLowerInvariant();
                        e.In[li] = e.Sections.Any(q => SectionIn(q, li));
                    }
                    e.SearchText = e.Text[0] + " " + e.Text[1] + " " + e.Text[2];
                    e.Subtitle = "";
                }
                MergeEntries(d);
                data = d;
                FindReferences(d);
            }
            catch (Exception ex) { App.Log(ex); data = new GrammarData(); }
        }

        public const int Book3Offset = 100000;

        static readonly Regex NumberTail = new Regex(@"[0-9０-９₀-₉⁰¹²³⁴-⁹]+$");

        /// <summary>A headword as a card shows it: without the number of a homonym.</summary>
        public static string HeadwordOf(string title)
        {
            string h = NumberTail.Replace(title ?? "", "").Trim();
            return h.Length > 0 ? h : title ?? "";
        }

        /// <summary>One card per word: the entries of both books with the same headword (あげる, あげる¹, あげる², に1 ... に7) become one entry; the numbers of the
        /// homonyms are not shown.</summary>
        static void MergeEntries(GrammarData d)
        {
            var merged = new List<GEntry>();
            var byKey = new Dictionary<string, GEntry>();
            foreach (var e in d.Entries)
            {
                GEntry m;
                if (e.Key.Length > 0 && byKey.TryGetValue(e.Key, out m)) { Absorb(m, e); continue; }
                var n = new GEntry { Id = e.Id, Title = NumberTail.Replace(e.Title ?? "", "").Trim(), Key = e.Key, Yomi = e.Yomi };
                if (n.Title.Length == 0) n.Title = e.Title;
                Absorb(n, e);
                merged.Add(n);
                if (e.Key.Length > 0) byKey[e.Key] = n;
            }
            foreach (var m in merged)
            {
                // the SHORT explanation of the list row: the English counterpart of the second book, else the meaning tags / the first words of the English explanation
                m.Subtitle = string.Join(" · ", m.Bk3s.Select(b => b.Counterpart).Where(c => !string.IsNullOrWhiteSpace(c)).Distinct());
                if (m.Subtitle.Length == 0) m.Subtitle = MakeSubtitle(m);
            }
            d.Entries = merged;
        }

        static void Absorb(GEntry m, GEntry e)
        {
            m.Ids.Add(e.Id);
            if (e.Book == 3) m.Bk3s.Add(e.Bk); else m.Sections.AddRange(e.Sections);
            m.SearchText = (m.SearchText ?? "") + " " + e.SearchText;
            for (int i = 0; i < Count; i++) { m.Text[i] = (m.Text[i] ?? "") + " " + e.Text[i]; m.In[i] = m.In[i] || e.In[i]; }
        }

        static string Hiragana(string s)
        {
            var sb = new System.Text.StringBuilder();
            foreach (char c in s ?? "") sb.Append(c >= 'ァ' && c <= 'ヶ' ? (char)(c - 0x60) : c);
            return sb.ToString();
        }

        /// <summary>The place of a reading in the order of the kana; titles in Latin letters (Relative Clause) go to the end.</summary>
        public static string SortKey(string s)
        {
            string h = Hiragana(s);
            return h.Length == 0 || h[0] < 0x3000 ? "￿" + h : h;
        }

        // the furigana of the headwords that have kanji (table fr_tokens, "\u00a7" + headword): headword -> its tokens
        static Dictionary<string, string> HeadReadings()
        {
            var map = new Dictionary<string, string>();
            try { Db.Sql.Each("SELECT text, tok FROM fr_tokens WHERE text >= '\u00a7' AND text < '\u00a8'", r => map[(r.Str(0) ?? "\u00a7").Substring(1)] = r.Str(1) ?? ""); }
            catch (Exception ex) { App.Log(ex); }
            return map;
        }

        // a headword in kana: every run of kanji that has furigana is replaced by it
        static string ReadingOf(string head, Dictionary<string, string> readings)
        {
            string tok;
            if (!readings.TryGetValue(head, out tok)) return head;
            var spans = new SortedDictionary<int, KeyValuePair<int, string>>();
            foreach (var line in tok.Split('\n'))
            {
                var f = line.Split('|');
                if (f.Length < 5 || f[4].Length == 0) continue;
                foreach (var part in f[4].Split(','))
                {
                    var p = part.Split(':');
                    int o, l;
                    if (p.Length == 3 && int.TryParse(p[0], out o) && int.TryParse(p[1], out l) && l > 0) spans[o] = new KeyValuePair<int, string>(l, p[2]);
                }
            }
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < head.Length; )
            {
                KeyValuePair<int, string> s;
                if (spans.TryGetValue(i, out s)) { sb.Append(s.Value); i += s.Key; }
                else sb.Append(head[i++]);
            }
            return sb.ToString();
        }

        /// <summary>Is the construction in one of the ticked grammar books?</summary>
        public static bool Shown(GEntry e) { for (int i = 0; i < Count; i++) if (e.In[i] && Wanted(i)) return true; return false; }

        /// <summary>The entries of the two books of Makino and Tsutsui (tables bk_entries / bk_blocks), added to the same list.</summary>
        static void LoadBook3(GrammarData d)
        {
            try
            {
                if (int.Parse(Db.Sql.Scalar("SELECT COUNT(*) FROM sqlite_master WHERE name = 'bk_entries'") ?? "0") == 0) return;
                var map = new Dictionary<int, GEntry>();
                Db.Sql.Each("SELECT id, title, romaji, pos, counterpart, ant, rel, meaning, book FROM bk_entries ORDER BY id", r =>
                {
                    var e = new GEntry { Book = 3, Id = Book3Offset + r.Int(0), Title = r.Str(1) ?? "", Bk = new Bk3 { Title = r.Str(1) ?? "", Romaji = r.Str(2) ?? "", Pos = r.Str(3) ?? "", Counterpart = r.Str(4) ?? "", Ant = r.Str(5) ?? "", Rel = r.Str(6) ?? "", Meaning = r.Str(7) ?? "", Book = r.Int(8) } };
                    map[r.Int(0)] = e; d.Entries.Add(e);
                });
                Db.Sql.Each("SELECT b.entry_id, b.kind, b.sec, b.a, b.b, b.c, b.d, s.ja, s.tok, en.text FROM bk_blocks b LEFT JOIN sentences s ON b.kind = 'ex' AND s.id = CAST(b.a AS INTEGER) " +
                            "LEFT JOIN sentence_tr en ON en.sentence_id = s.id AND en.lang = 'en' ORDER BY b.entry_id, b.ord", r =>
                {
                    GEntry e;
                    if (!map.TryGetValue(r.Int(0), out e)) return;
                    BkBlock.Append(e.Bk.Blocks, new BkBlock { Kind = r.Str(1) ?? "", Sec = r.Str(2) ?? "", A = r.Str(3) ?? "", B = r.Str(4) ?? "", C = r.Str(5) ?? "", D = r.Str(6) ?? "", Ja = r.Str(7) ?? "", Tok = r.Str(8) ?? "", En = r.Str(9) ?? "" });
                });
            }
            catch (Exception ex) { App.Log(ex); }
        }

        /// <summary>Every construction gets the list of the constructions that refer to it, so that its page can say where it is mentioned.</summary>
        static void FindReferences(GrammarData d)
        {
            foreach (var e in d.Entries)
            {
                var texts = new List<string>();
                foreach (var sec in e.Sections) { texts.Add(sec.Label); texts.Add(sec.Connection); texts.Add(sec.ExplJa); texts.Add(sec.ExplEn); texts.Add(sec.ExplZh); }
                foreach (string t in texts)
                {
                    if (string.IsNullOrEmpty(t)) continue;
                    foreach (Match m in RefRe.Matches(t))
                    {
                        var target = FindTitle(m.Groups[1].Value);
                        if (target != null && target != e && !target.ReferencedBy.Contains(e)) target.ReferencedBy.Add(e);
                    }
                }
            }
            foreach (var e in d.Entries) e.ReferencedBy.Sort((a, b) => a.Id.CompareTo(b.Id));
        }

        static readonly Regex TagRe = new Regex("〈([^〉]+)〉");

        // the meaning tags of the book ("空間", "時間"), or else the first words of the English explanation
        static string MakeSubtitle(GEntry e)
        {
            var tags = new List<string>();
            foreach (var sec in e.Sections)
                foreach (Match m in TagRe.Matches(sec.Label ?? ""))
                    if (!tags.Contains(m.Groups[1].Value)) tags.Add(m.Groups[1].Value);
            if (tags.Count > 0) return string.Join(" · ", tags);
            foreach (var sec in e.Sections)
            {
                string t = (sec.ExplEn ?? "").Replace("\n", " ").Trim();
                if (t.Length == 0 || t.StartsWith("→")) continue;
                int dot = t.IndexOf(". ", StringComparison.Ordinal);
                if (dot > 8) t = t.Substring(0, dot);
                return t.Length > 70 ? t.Substring(0, 70) + "…" : t;
            }
            return "";
        }

        /// <summary>The constructions that are about this word (its card shows them). parts: all writings and readings of the word.</summary>
        public static List<GEntry> FindByWord(IList<WordPart> parts)
        {
            if (data == null) return new List<GEntry>();
            return data.Entries.Where(e => IsAbout(e, parts)).ToList();
        }

        /// <summary>Is the construction about this word? Yes when its headword is a writing of the word. When the headword only matches how the word is READ, it also
        /// has to be the same word: a word that has no kanji writing, or the kanji word the headword stands for (see GrammarWords) - the same sound alone is not enough.
        /// A pattern with a gap (は...で) is not a word at all.</summary>
        public static bool IsAbout(GEntry e, IList<WordPart> parts)
        {
            if (parts == null || e.Key.Length == 0 || HasGap(e.Title)) return false;
            var kanji = parts.Where(p => p.EntryType == EntryType.Kanji).Select(p => p.Text).ToList();
            if (kanji.Any(k => KeyOf(k) == e.Key)) return true;
            if (!parts.Any(p => p.EntryType != EntryType.Kanji && KeyOf(p.Text) == e.Key)) return false;
            return kanji.Count == 0 ? GrammarWords.KanaWordAllowed(e.Key) : kanji.Any(k => GrammarWords.Stands(e.Key, k));
        }

        static readonly char[] GapEnds = { ' ', '　', '…', '～', '〜', '.', '．' };
        static readonly Regex Gap = new Regex(@"\.\.|…|～|〜|．");

        static bool HasGap(string title)
        {
            return Gap.IsMatch(NumberTail.Replace(title ?? "", "").Trim(GapEnds));
        }

        public static IEnumerable<GEntry> Search(string query)
        {
            if (data == null) return Enumerable.Empty<GEntry>();
            query = (query ?? "").Trim().ToLowerInvariant();
            if (query.Length == 0) return data.Entries;
            // what is typed with the English keyboard is romaji too: "ga" finds the constructions that start with が (and ガ)
            var keys = new List<string>();
            string key = KeyOf(query);
            if (key.Length > 0) keys.Add(key);
            foreach (var v in Kana.KanaVariants(query)) { string k = KeyOf(v); if (k.Length > 0 && !keys.Contains(k)) keys.Add(k); }
            var starts = data.Entries.Where(e => keys.Any(k => e.Key.StartsWith(k)));
            var inTitle = data.Entries.Where(e => keys.Any(k => e.Key.Contains(k)) && !keys.Any(k => e.Key.StartsWith(k)));
            var inText = data.Entries.Where(e => e.SearchText.Contains(query) && !keys.Any(k => e.Key.Contains(k)));
            return starts.Concat(inTitle).Concat(inText);
        }

        /// <summary>The constructions for the search page. mode 0: the Japanese side (the headword: kana, kanji, romaji); 1: the short English explanation as a headword
        /// (what the construction means); 2: full text, anywhere in the book texts. Only the books that are ticked in the dictionaries filter.</summary>
        public static List<GEntry> Find(string query, int mode, int max)
        {
            var none = new List<GEntry>();
            if (data == null) return none;
            string q = (query ?? "").Trim().ToLowerInvariant();
            if (q.Length == 0) return none;
            var on = new bool[Count];
            for (int i = 0; i < Count; i++) on[i] = Wanted(i);
            Func<GEntry, bool> allowed = e => { for (int i = 0; i < Count; i++) if (on[i] && e.In[i]) return true; return false; };
            if (mode == 2)
            {
                Func<GEntry, bool> hit = e => { for (int i = 0; i < Count; i++) if (on[i] && e.In[i] && e.Text[i].Contains(q)) return true; return false; };
                return data.Entries.Where(e => hit(e)).OrderBy(e => e.Key.Contains(q) ? 0 : 1).Take(max).ToList();
            }
            if (mode == 1)
            {
                Func<GEntry, string> short1 = e => ((e.Subtitle ?? "") + " " + string.Join(" ", e.Bk3s.Select(b => b.Counterpart))).ToLowerInvariant();
                return data.Entries.Where(e => allowed(e) && short1(e).Contains(q)).OrderBy(e => short1(e).StartsWith(q) ? 0 : 1).Take(max).ToList();
            }
            var keys = new List<string>();
            string key = KeyOf(q);
            if (key.Length > 0) keys.Add(key);
            foreach (var v in Kana.KanaVariants(q)) { string k = KeyOf(v); if (k.Length > 0 && !keys.Contains(k)) keys.Add(k); }
            if (keys.Count == 0) return none;
            // the headword as it is written, or its reading (以外 is found by いがい)
            Func<GEntry, bool> begins = e => keys.Any(k => e.Key.StartsWith(k) || e.Yomi.StartsWith(k));
            var starts = data.Entries.Where(e => allowed(e) && begins(e));
            var inTitle = data.Entries.Where(e => allowed(e) && !begins(e) && keys.Any(k => e.Key.Contains(k) || e.Yomi.Contains(k)));
            return starts.Concat(inTitle).Take(max).ToList();
        }

        static bool IsHan(char c) { return (c >= '一' && c <= '鿿') || c == '々'; }

        public static string SentenceKey(string s)
        {
            return new string((s ?? "").Where(c => char.IsLetterOrDigit(c)).ToArray());
        }

        /// <summary>The example sentences of the grammar books that contain one of these words (as a word: a kanji writing must not be part of a longer
        /// kanji compound; a kana-only word must have three letters or more). Used by the word card; sentences that are in the data twice come once.</summary>
        /// <summary>The spellings of a word that may be looked for in the book sentences: its kanji writings; the kana only when the word has no kanji writing or is
        /// usually written in kana (else 下手 "したて" would take every sentence that contains したて).</summary>
        public static List<string> SpellingsOf(Word w)
        {
            var parts = (w.MainEntries ?? new List<WordPart>()).Concat(w.Readings ?? new List<WordPart>()).ToList();
            var kanji = parts.Where(p => p.EntryType == EntryType.Kanji).Select(p => p.Text).ToList();
            bool kana = kanji.Count == 0 || (w.Dicts ?? new List<WordDictionary>()).Any(d => d.Senses.Any(s => s.Infos != null && s.Infos.Any(i => i.Code == "#uk")));
            return kana ? parts.Select(p => p.Text).ToList() : kanji;
        }

        public static List<GExample> ExamplesFor(IEnumerable<string> writings, int max = 60)
        {
            var r = new List<GExample>();
            if (data == null) return r;
            var ws = writings.Where(x => !string.IsNullOrEmpty(x) && (x.Any(IsHan) || x.Length >= 3)).Distinct().ToList();
            if (ws.Count == 0) return r;
            var seen = new HashSet<string>();
            foreach (var e in data.Entries)
                foreach (var sec in e.Sections)
                    foreach (var x in sec.Examples)
                    {
                        if (r.Count >= max) return r;
                        string ja = x.Ja;
                        bool hit = false;
                        foreach (var w in ws)
                        {
                            int i = ja.IndexOf(w, StringComparison.Ordinal);
                            while (i >= 0 && !hit)
                            {
                                bool okBefore = !IsHan(w[0]) || i == 0 || !IsHan(ja[i - 1]);
                                int end = i + w.Length;
                                bool okAfter = !IsHan(w[w.Length - 1]) || end >= ja.Length || !IsHan(ja[end]);
                                if (okBefore && okAfter) hit = true;
                                else i = ja.IndexOf(w, i + 1, StringComparison.Ordinal);
                            }
                            if (hit) break;
                        }
                        if (hit && seen.Add(SentenceKey(ja))) r.Add(x);
                    }
            return r;
        }

        public static string NormTitle(string s)
        {
            var sb = new System.Text.StringBuilder();
            foreach (char c in s ?? "")
            {
                if (c >= '０' && c <= '９') sb.Append((char)('0' + (c - '０')));
                else if (c >= '₀' && c <= '₉') sb.Append((char)('0' + (c - '₀')));      // あと₁ = あと1
                else if (!char.IsWhiteSpace(c)) sb.Append(c);
            }
            return sb.ToString();
        }

        /// <summary>The construction a reference like 【てあげる】 or 【から1】 points to.</summary>
        public static GEntry FindTitle(string name)
        {
            if (data == null) return null;
            string n = NormTitle(name);
            var e = data.Entries.FirstOrDefault(x => NormTitle(x.Title) == n);
            if (e != null) return e;
            string k = KeyOf(name);
            return k.Length == 0 ? null : data.Entries.FirstOrDefault(x => x.Key == k);
        }

        public static GEntry ById(int id)
        {
            return data == null ? null : data.Entries.FirstOrDefault(e => e.Ids.Contains(id));
        }
    }
}
