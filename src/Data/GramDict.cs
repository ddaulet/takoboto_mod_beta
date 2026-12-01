using System;

namespace TakobotoNeo
{
    /// <summary>ONE grammar dictionary (data\gram-ja.db, gram-en.db, gram-zh.db): the book 日本語文型辞典 in one of its languages, a database file of its own
    /// with its own explanations and its own examples (each with the translation into THIS language only). The numbers of the constructions, of their
    /// meanings and of the sentences are the same in all of them, as the JMdict numbers are in the word dictionaries. The English book 日本語文法辞典【基本編】 is
    /// part of the core database (see <see cref="Grammar"/>).</summary>
    public sealed class GramDict
    {
        public string Key { get; private set; }        // GR1-EN: what the settings and the card remember the dictionary by
        public string Code { get; private set; }       // JP-EN
        public string Name { get; private set; }       // Japanese-English
        public string Source { get; private set; }     // 日本語文型辞典
        public string Lang { get; private set; }       // ja / en / zh
        public int Entries { get; private set; }
        public int SentenceCount { get; private set; }
        public Sqlite Sql { get; private set; }

        GramDict() { }

        /// <summary>0 Japanese, 1 English, 2 Chinese: the place of its explanation in a <see cref="GSection"/>.</summary>
        public int Index { get { return Lang == "ja" ? 0 : Lang == "en" ? 1 : 2; } }

        public static GramDict Open(string path)
        {
            var d = new GramDict { Sql = Sqlite.OpenReadOnly(path) };
            d.Sql.Each("SELECT key, code, name, lang, source, entries, sentences FROM g_info LIMIT 1", r =>
            {
                d.Key = r.Str(0); d.Code = r.Str(1); d.Name = r.Str(2); d.Lang = r.Str(3); d.Source = r.Str(4); d.Entries = r.Int(5); d.SentenceCount = r.Int(6);
            });
            if (d.Key == null) throw new InvalidOperationException("Not a grammar dictionary file: " + path);
            return d;
        }

        public override string ToString() { return Source + " · " + Code; }
    }
}
