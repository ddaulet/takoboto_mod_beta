using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace TakobotoNeo
{
    /// <summary>One article of the reference part of the book 日本語文法辞典【基本編】 (grammatical terms, characteristics of Japanese grammar, appendixes).</summary>
    public class RfArticle
    {
        public int Id;
        public string Group = "", Title = "", Summary = "";
        public List<BkBlock> Blocks = new List<BkBlock>();
        public string SearchText = "";
    }

    public class RfGroup
    {
        public string Name = "";
        public List<RfArticle> Articles = new List<RfArticle>();
    }

    /// <summary>The reference section: tables rf_articles / rf_blocks of our database (they come with the local grammar books, not with the public database).</summary>
    public static class Reference
    {
        public const string BookName = "日本語文法辞典【基本編】";

        /// <summary>The books of the Reference (one now; the filter of the search box lists them).</summary>
        public static IList<string> Books { get { return new[] { BookName }; } }

        public static bool Wanted(string book) { return !Langs.InList(Store.Settings.HiddenBooks, book); }
        static List<RfGroup> groups;
        static Task loading;
        static readonly object Gate = new object();
        static bool? available;

        public static bool Available
        {
            get
            {
                if (available == null)
                {
                    try { available = int.Parse(Db.Sql.Scalar("SELECT COUNT(*) FROM sqlite_master WHERE name = 'rf_articles'") ?? "0") > 0 && int.Parse(Db.Sql.Scalar("SELECT COUNT(*) FROM rf_articles") ?? "0") > 0; }
                    catch { available = false; }
                }
                return available.Value;
            }
        }

        public static bool Loaded { get { return groups != null; } }
        public static List<RfGroup> Groups { get { return groups ?? new List<RfGroup>(); } }

        public static Task EnsureLoaded()
        {
            lock (Gate)
            {
                if (loading == null && Available) loading = Task.Run(() => Load());
                return loading ?? Task.FromResult(0);
            }
        }

        static readonly string[] GroupOrder = { "Grammatical Terms", "Characteristics of Japanese Grammar", "Appendixes" };

        static void Load()
        {
            try
            {
                var arts = new Dictionary<int, RfArticle>();
                var list = new List<RfArticle>();
                Db.Sql.Each("SELECT id, grp, title, summary FROM rf_articles ORDER BY id", r =>
                {
                    var a = new RfArticle { Id = r.Int(0), Group = r.Str(1) ?? "", Title = r.Str(2) ?? "", Summary = r.Str(3) ?? "" };
                    arts[a.Id] = a; list.Add(a);
                });
                Db.Sql.Each("SELECT b.article_id, b.kind, b.a, b.b, b.c, b.d, s.ja, s.tok, en.text FROM rf_blocks b LEFT JOIN sentences s ON b.kind = 'ex' AND s.id = CAST(b.a AS INTEGER) " +
                            "LEFT JOIN sentence_tr en ON en.sentence_id = s.id AND en.lang = 'en' ORDER BY b.article_id, b.ord", r =>
                {
                    RfArticle a;
                    if (!arts.TryGetValue(r.Int(0), out a)) return;
                    BkBlock.Append(a.Blocks, new BkBlock { Kind = r.Str(1) ?? "", A = r.Str(2) ?? "", B = r.Str(3) ?? "", C = r.Str(4) ?? "", D = r.Str(5) ?? "", Ja = r.Str(6) ?? "", Tok = r.Str(7) ?? "", En = r.Str(8) ?? "" });
                });
                foreach (var a in list) a.SearchText = (a.Title + " " + a.Summary + " " + string.Join(" ", a.Blocks.Where(b => b.Kind == "p").Select(b => b.A))).ToLowerInvariant();
                var g = new List<RfGroup>();
                foreach (var name in list.Select(x => x.Group).Distinct().OrderBy(n => { int i = Array.IndexOf(GroupOrder, n); return i < 0 ? 99 : i; }))
                    g.Add(new RfGroup { Name = name, Articles = list.Where(x => x.Group == name).ToList() });
                groups = g;
            }
            catch (Exception ex) { App.Log(ex); groups = new List<RfGroup>(); }
        }

        /// <summary>The articles that contain the text (the title first); a Latin text is also taken as romaji, so that the English keyboard finds Japanese.</summary>
        public static List<KeyValuePair<RfGroup, RfArticle>> Search(string query)
        {
            string q = (query ?? "").Trim().ToLowerInvariant();
            var terms = new List<string> { q };
            terms.AddRange(Kana.KanaVariants(q));
            return Groups.SelectMany(g => g.Articles.Select(a => new KeyValuePair<RfGroup, RfArticle>(g, a)))
                .Where(x => terms.Any(t => x.Value.SearchText.Contains(t)))
                .OrderBy(x => { string title = x.Value.Title.ToLowerInvariant(); return terms.Any(t => title.StartsWith(t)) ? 0 : terms.Any(t => title.Contains(t)) ? 1 : 2; }).ToList();
        }

        public static RfArticle FindTerm(string title)
        {
            foreach (var g in Groups)
                foreach (var a in g.Articles)
                    if (string.Equals(a.Title, title, StringComparison.OrdinalIgnoreCase)) return a;
            return null;
        }

        public static RfGroup GroupOf(RfArticle a) { return Groups.FirstOrDefault(g => g.Articles.Contains(a)); }
    }
}
