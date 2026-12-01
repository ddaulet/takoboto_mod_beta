using System;
using System.Collections.Generic;
using System.Linq;

namespace TakobotoNeo
{
    /// <summary>ONE language dictionary (data\dict-en.db, dict-de.db, dict-fr.db, dict-ru.db): a database file of its own with its own Japanese entries,
    /// its own meanings and its own example sentences (each with the translation into THIS language only). The dictionaries share nothing but the number of
    /// an entry (the JMdict number), so that the card of a word can show what each of them says about it.</summary>
    public sealed class Dict
    {
        public string Code { get; private set; }       // JP-EN
        public string Name { get; private set; }       // Japanese-English
        public string Source { get; private set; }     // where the data comes from (JMdict)
        public Language Language { get; private set; }
        public int Entries { get; private set; }
        public int SentenceCount { get; private set; }
        public Sqlite Sql { get; private set; }

        Dict() { }

        public static Dict Open(string path)
        {
            var d = new Dict { Sql = Sqlite.OpenReadOnly(path) };
            d.Sql.Each("SELECT code, name, lang, source, entries, sentences FROM dict_info LIMIT 1", r =>
            {
                d.Code = r.Str(0); d.Name = r.Str(1); d.Language = Db.LanguageOf(r.Str(2)); d.Source = r.Str(3); d.Entries = r.Int(4); d.SentenceCount = r.Int(5);
            });
            if (d.Code == null) throw new InvalidOperationException("Not a dictionary file: " + path);
            return d;
        }

        public override string ToString() { return Code; }

        /// <summary>Does this dictionary have the entry?</summary>
        public bool Has(int wordId) { return Sql.Scalar("SELECT 1 FROM words WHERE id = ?", wordId) != null; }

        /// <summary>The numbers of the entries (that match the statement), in the order of the statement; the statement returns the number as its first column.</summary>
        public List<int> Ids(string sql, params object[] args) { return Sql.Query(sql, r => r.Int(0), args); }

        // ---- sentences -------------------------------------------------------------------------------------------------------------
        string[][] pairs;

        /// <summary>The pairs (writing, reading) the words of the sentences are made of; the number of a pair is its place in the array.</summary>
        string[][] Pairs()
        {
            lock (this)
            {
                if (pairs == null)
                {
                    var l = new List<string[]> { new string[] { "", "" } };
                    Sql.Each("SELECT id, writing, reading FROM ja_pairs ORDER BY id", r => { while (l.Count < r.Int(0)) l.Add(new string[] { "", "" }); l.Add(new string[] { r.Str(1) ?? "", r.Str(2) ?? "" }); });
                    pairs = l.ToArray();
                }
                return pairs;
            }
        }

        /// <summary>The sentences with their translation (into this language) and the words in them, in the order of <paramref name="ids"/>.</summary>
        public List<Sentence> Sentences(IList<int> ids)
        {
            var map = new Dictionary<int, Sentence>();
            var pr = Pairs();
            foreach (var part in Db.Chunks(ids))
            {
                var args = part.Cast<object>().ToArray();
                Sql.Each("SELECT id, ja, tr, parts FROM sentences WHERE id IN (" + Db.InMarks + ")", r =>
                {
                    var s = new Sentence(r.Str(1)) { Id = r.Int(0) };
                    if (!r.IsNull(3))
                    {
                        var b = r.Bytes(3);       // the words of the sentence: 2 bytes each, the number of a pair (writing, reading)
                        for (int i = 0; i + 1 < b.Length; i += 2)
                        {
                            int n = (b[i] << 8) | b[i + 1];
                            if (n > 0 && n < pr.Length) s.Parts.Add(new SentencePart(pr[n][0], pr[n][1], 0));
                        }
                    }
                    if (!string.IsNullOrEmpty(r.Str(2))) s.Translations.Add(new SentenceTranslation(Language, r.Str(2)));
                    map[s.Id] = s;
                }, args);
            }
            var result = new List<Sentence>();
            foreach (int id in ids) { Sentence s; if (map.TryGetValue(id, out s)) result.Add(s); }
            return result;
        }

        /// <summary>The sentences that contain all of the parts in this order (a construction with gaps like あとは…だけ): the shortest ones first.</summary>
        public List<Sentence> SentencesWith(IList<string> parts, int max)
        {
            string pattern = "%" + string.Join("%", parts.Select(x => x.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_"))) + "%";
            var ids = Sql.Query("SELECT id FROM sentences WHERE ja LIKE ? ESCAPE '\\' ORDER BY LENGTH(ja) LIMIT 300", r => r.Int(0), pattern);
            return Sentences(ids).Take(max).ToList();
        }

        /// <summary>The sentences of a word, the recommended ones first (that is the order they are stored in).</summary>
        public List<Sentence> SentencesOf(int wordId, bool recommendedOnly, int max)
        {
            var all = SentenceIds(wordId);
            int rec = all.Item1;
            var ids = recommendedOnly ? all.Item2.Take(rec) : all.Item2.Skip(rec).Take(max);
            return Sentences(ids.Take(max).ToList());
        }

        /// <summary>How many example sentences this dictionary has for the word.</summary>
        public int SentenceCountOf(int wordId) { return SentenceIds(wordId).Item2.Count; }

        /// <summary>The numbers of the sentences of a word (3 bytes each in one cell): how many of them are recommended, and all of them.</summary>
        Tuple<int, List<int>> SentenceIds(int wordId)
        {
            int rec = 0;
            var ids = new List<int>();
            Sql.Each("SELECT rec, ids FROM word_sentences WHERE word_id = ?", r =>
            {
                rec = r.Int(0);
                var b = r.Bytes(1);
                for (int i = 0; i + 2 < b.Length; i += 3) ids.Add((b[i] << 16) | (b[i + 1] << 8) | b[i + 2]);
            }, wordId);
            return Tuple.Create(rec, ids);
        }

        int minSentence = -1, maxSentence;

        /// <summary>The number of a random sentence of this dictionary.</summary>
        public int RandomSentenceId(Random rng)
        {
            if (minSentence < 0)
            {
                Sql.Each("SELECT MIN(id), MAX(id) FROM sentences", r => { minSentence = r.Int(0); maxSentence = r.Int(1); });
                if (minSentence < 0) minSentence = 0;
            }
            string v = Sql.Scalar("SELECT id FROM sentences WHERE id >= ? ORDER BY id LIMIT 1", minSentence + rng.Next(Math.Max(1, maxSentence - minSentence)));
            return v == null ? 0 : int.Parse(v);
        }
    }
}
