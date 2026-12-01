using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace TakobotoNeo
{
    /// <summary>--render &lt;folder&gt; : draws the main window, Settings and About into PNG files WITHOUT showing any window (nothing takes the focus
    /// of the user's screen). For checking the layout.</summary>
    public static class RenderTest
    {
        public static void Run(string outArg, string[] extra)
        {
            // the folder is always INSIDE the folder of the program (a relative name like "shots"): nothing is ever written elsewhere
            Store.NoSave = true;      // the test changes settings (text size ...) only in memory: the user's settings stay as they are
            string baseDir = Path.GetFullPath(App.AppDir);
            string outDir = Path.GetFullPath(Path.Combine(baseDir, outArg));
            if (!outDir.StartsWith(baseDir, StringComparison.OrdinalIgnoreCase)) return;
            Directory.CreateDirectory(outDir);
            WordIndex.EnsureLoaded().Wait();
            Shot(outDir, "main", 1180, 760, w => { });
            string lastWas = Store.Settings.LastQuery;
            Store.Settings.LastQuery = "\u3058\u3064";      // in memory only (NoSave)
            Shot(outDir, "home", 1180, 760, w => w.TestHome());
            Shot(outDir, "panel-menu", 1180, 760, w => { w.TestHome(); w.TestMenu(); });
            Shot(outDir, "words-typed", 1180, 500, w => w.OpenSearch("自然"));
            Shot(outDir, "index", 1180, 760, w => w.TestIndex());
            Grammar.EnsureLoaded().Wait();
            if (Grammar.Available)
            {
                Shot(outDir, "grammar-ref", 1180, 560, w => w.TestGrammar("あいまって"));
                Shot(outDir, "grammar-target", 1180, 1250, w => w.TestGrammar("とあいまって"));
                Shot(outDir, "grammar-normal", 1180, 900, w => w.TestGrammar("から1"));
                Shot(outDir, "book3-ageru", 1180, 3300, w => w.TestGrammar("あげる"));
                Shot(outDir, "book3-ageru-ex", 1180, 1100, w => w.TestGrammar("あげる", "examples"));
                Shot(outDir, "book3-ageru-notes", 1180, 1100, w => w.TestGrammar("あげる", "notes"));
                Shot(outDir, "book3-atode", 1180, 1500, w => w.TestGrammar("あとで"));
                bool sync = WordView.TestSync;
                WordView.TestSync = true;      // the whole card at once: the notes with their variants (A / B, one translation) are far down
                Shot(outDir, "book3-atode-full", 1180, 5200, w => w.TestGrammar("あとで"));
                WordView.TestSync = true;
                Shot(outDir, "book4-amari", 1180, 9800, w => w.TestGrammar("あまり"));
                Shot(outDir, "book4-bahodo", 1180, 3200, w => w.TestGrammar("〜ば〜ほど"));
                // only one grammar book ticked: suggestions, index and search come from that book alone (in memory only: NoSave)
                var st = Store.Settings;
                bool en = st.English, fr = st.French, de = st.German, ru = st.Russian;
                string was = st.HiddenGrammar;
                st.English = st.French = st.German = st.Russian = false;
                st.HiddenGrammar = "GR1-JA,GR1-EN,GR1-ZH,GR3-EN";
                Store.Settings.LastQuery = "\u304b";
                Shot(outDir, "filter-book-home", 1180, 760, w => w.TestHome());
                Shot(outDir, "filter-book-index", 1180, 760, w => w.TestIndex(), w => w.TestJump("\u304b"));
                st.HiddenGrammar = "GR1-JA,GR1-EN,GR1-ZH,GR2-EN";
                Shot(outDir, "filter-book4-yomi", 1180, 760, w => w.TestSearch("\u3044\u304c\u3044", 0));
                Shot(outDir, "filter-book4-index", 1180, 760, w => w.TestIndex());
                st.HiddenGrammar = "GR1-JA,GR1-EN,GR1-ZH,GR2-EN,GR3-EN";
                Shot(outDir, "filter-nothing", 1180, 760, w => w.TestHome());
                st.English = en; st.French = fr; Store.Settings.LastQuery = lastWas; st.German = de; st.Russian = ru; st.HiddenGrammar = was;
                string hidden = Store.Settings.HiddenGrammar;
                Store.Settings.HiddenGrammar = "GR1-JA,GR1-EN,GR1-ZH,GR2-EN";      // only the intermediate book on the card (in memory only: NoSave)
                Shot(outDir, "book4-bakarika", 1180, 4200, w => w.TestGrammar("〜ばかりか〜(さえ)"));
                Shot(outDir, "book4-daga", 1180, 4800, w => w.TestGrammar("だが"));
                Shot(outDir, "book4-dearu", 1180, 5600, w => w.TestGrammar("である"));
                Shot(outDir, "book4-domo", 1180, 4800, w => w.TestGrammar("どうも"));
                Shot(outDir, "bunkei-numbers", 1180, 1500, w => w.TestGrammar("なさい"));
                Shot(outDir, "book4-funi", 1180, 3400, w => w.TestGrammar("風に"));
                Shot(outDir, "book4-igai", 1180, 4200, w => w.TestGrammar("以外"));
                Shot(outDir, "book4-meirei", 1180, 3400, w => w.TestGrammar("命令形"));
                Store.Settings.HiddenGrammar = hidden;
                WordView.TestSync = sync;
                Shot(outDir, "book3-wa", 1180, 1500, w => w.TestGrammar("〜は〜が"));
                Shot(outDir, "gaps", 1180, 1700, w => w.TestGrammar("あとは…だけ"));
            }
            Reference.EnsureLoaded().Wait();
            if (Reference.Available) Shot(outDir, "panel-reference", 1180, 760, w => w.TestReference("Active Sentence"));
            if (Reference.Available)
            {
                ReferenceView.TestAllAtOnce = true;
                Shot(outDir, "ref-book", 1180, 760, w => w.TestReference(null));
                Shot(outDir, "ref-active", 1180, 1000, w => w.TestReference("Active Sentence"));
                Shot(outDir, "ref-bold-adj", 1180, 900, w => w.TestReference("Auxiliary Adjective"));
                Shot(outDir, "ref-bold-verb", 1180, 1100, w => w.TestReference("Auxiliary Verb"));
                Shot(outDir, "ref-bold-prenom", 1180, 1000, w => w.TestReference("Prenominal Form"));
                Theme.Apply("light");      // the bold parts must stand out in both themes
                Shot(outDir, "ref-bold-light", 1180, 1100, w => w.TestReference("Auxiliary Verb"));
                Theme.Apply(Store.Settings.Theme);
                NavCheck(outDir);
                Shot(outDir, "ref-potential", 1180, 1000, w => w.TestReference("Potential Form"));
                Shot(outDir, "ref-na", 1180, 1700, w => w.TestReference("Na-type Adjective"));
                Shot(outDir, "ref-wh", 1180, 1500, w => w.TestReference("WH-word"));
                Shot(outDir, "ref-ch1", 1180, 3000, w => w.TestReference("1. Word Order"));
                Shot(outDir, "ref-ch3", 1180, 3600, w => w.TestReference("3. Ellipsis"));
                Shot(outDir, "ref-ch4", 1180, 3600, w => w.TestReference("4. Personal Pronouns"));
                Shot(outDir, "ref-ch6", 1180, 4200, w => w.TestReference("6. Politeness and Formality"));
                Shot(outDir, "ref-ch9", 1180, 3600, w => w.TestReference("9. Viewpoint"));
                Shot(outDir, "ref-ap3", 1180, 3600, w => w.TestReference("Appendix 3. Pairs of Intransitive and Transitive Verbs"));
                Shot(outDir, "ref-ap4", 1180, 4200, w => w.TestReference("Appendix 4. Connection Forms of Important Expressions"));
                Shot(outDir, "ref-ch8", 1180, 3600, w => w.TestReference("8. Sound Symbolisms — 擬声語 and 擬態語"));
                Shot(outDir, "ref-ap1", 1180, 3000, w => w.TestReference("Appendix 1. Basic Conjugations"));
                Shot(outDir, "ref-ap2", 1180, 2600, w => w.TestReference("Appendix 2. Semantic Classification of Verbs and Adjectives"));
                Shot(outDir, "ref-ap5", 1180, 2200, w => w.TestReference("Appendix 5. こそあど"));
                Shot(outDir, "ref-ap6", 1180, 4200, w => w.TestReference("Appendix 6. Numerals and Counters"));
                Shot(outDir, "ref-ap7", 1180, 2600, w => w.TestReference("Appendix 7. Compound Words"));
                Shot(outDir, "ref-ap8", 1180, 4500, w => w.TestReference("Appendix 8. Improving Reading Skill by Identifying an 'Extended Sentential Unit'"));
            }
            WordView.TestSync = true;
            ShotElement(outDir, "word-card", 1000, 760, () => { var v = new WordView(); v.TestShow(1358280); return v; });
            // the tabs of the word card (DICT of a word with several meanings and languages, the others of a word with kanji)
            var long1 = Engine.Search("\u3042\u3042\u305d\u3046\u305d\u3046", 5).Exact.FirstOrDefault();
            if (long1 != null) ShotElement(outDir, "ruby-long", 760, 520, () => { var v = new WordView(); v.TestShow(long1.WordId); return v; });
            var long2 = Engine.Search("\u5fd7", 5).Exact.FirstOrDefault();      // one kanji, a long reading
            if (long2 != null) ShotElement(outDir, "ruby-single", 760, 900, () => { var v = new WordView(); v.TestShow(long2.WordId); return v; });
            var shizen = Engine.Search("自然", 5).Exact.FirstOrDefault();
            foreach (var t in new[] { "dict", "sents", "words", "forms", "chars", "strokes" })
            {
                string tab = t;
                WordView.TestTab = tab;
                int id = tab == "forms" ? 1358280 : (shizen != null ? shizen.WordId : 1358280);
                ShotElement(outDir, "tab-" + tab, 1000, 900, () => { var v = new WordView(); v.TestShow(id); return v; });
            }
            // a dictionary folded away (JP-DE, JP-FR) and the examples of another one switched off (JP-EN): nothing is saved
            string keepFold = Store.Settings.CollapsedDicts, keepEx = Store.Settings.HiddenExamples;
            Store.Settings.CollapsedDicts = "JP-DE,JP-FR"; Store.Settings.HiddenExamples = "JP-EN";
            WordView.TestTab = "dict";
            ShotElement(outDir, "tab-dict-folded", 1000, 760, () => { var v = new WordView(); v.TestShow(shizen != null ? shizen.WordId : 1358280); return v; });
            Store.Settings.CollapsedDicts = keepFold; Store.Settings.HiddenExamples = keepEx;
            WordView.TestTab = null;
            ShotElement(outDir, "sentences", 1000, 520, () =>
            {
                var st = new System.Windows.Controls.StackPanel();
                foreach (var s in Db.SentencesOf(1358280, true, 4)) st.Children.Add(WordView.SentenceBlock(s));
                foreach (var x in Grammar.Entries.SelectMany(e => e.Sections).SelectMany(sec => sec.Examples).Take(2)) st.Children.Add(WordView.BookSentenceBlock(x));
                return Ui.Card(st);
            });
            Shot(outDir, "search-ja", 1180, 760, w => w.TestSearch("age", 0));
            Shot(outDir, "search-translation", 1180, 760, w => w.TestSearch("nature", 1));
            Shot(outDir, "search-fulltext", 1180, 760, w => w.TestSearch("nature", 2));
            Shot(outDir, "settings", 1180, 760, w => w.ApplyArgs(new[] { "--page", "settings" }));
            Shot(outDir, "about", 1180, 760, w => w.ApplyArgs(new[] { "--page", "about" }));
            Shot(outDir, "settings-small-window", 900, 560, w => w.ApplyArgs(new[] { "--page", "settings" }));
            Shot(outDir, "settings-100", 1180, 760, w => { w.SetScale(100); w.ApplyArgs(new[] { "--page", "settings" }); });
            // a narrow window (a phone): the sidebar is a menu, the list and the card take turns
            Shot(outDir, "phone-start", 390, 800, w => { });
            Shot(outDir, "phone-menu", 390, 800, w => w.TestMenu());
            Shot(outDir, "phone-list", 390, 800, w => w.TestSearch("age", 0));
            Shot(outDir, "phone-card", 390, 1900, w => { w.TestSearch("自然", 0); w.TestDetail(); });
            Shot(outDir, "phone-grammar", 390, 2300, w => w.TestGrammar("あとで"));
            Shot(outDir, "phone-settings", 390, 800, w => w.ApplyArgs(new[] { "--page", "settings" }));
            // a word that is also a construction of the grammar books: the cards of the grammar dictionaries follow the word dictionaries
            var atode = Engine.Search("あとで", 5).Exact.FirstOrDefault();
            if (atode != null) ShotElement(outDir, "word-with-grammar", 1000, 2300, () => { var v = new WordView(); v.TestShow(atode.WordId); return v; });
            Shot(outDir, "search-atode", 1180, 900, w => w.TestSearch("あとで", 0));
            // words that only SOUND like something else: 秭 and 死 (read し) have nothing of the particle し; 上 (うえ) keeps the construction うえ
            foreach (var pair in new[] { "秭", "死", "上" })
            {
                var found = Engine.Search(pair, 5).Exact.FirstOrDefault();
                if (found != null) ShotElement(outDir, "homophone-" + pair, 760, 1300, () => { var v = new WordView(); v.TestShow(found.WordId); return v; });
            }
            Shot(outDir, "search-shi", 1180, 760, w => w.TestSearch("し", 0));
            ShotElement(outDir, "homophone-particle", 760, 1300, () => { var v = new WordView(); v.TestShow(2086640); return v; });   // the particle し itself
            // "My lists": the built-in list of the search and of the reference with entries of every kind (only in memory: nothing is saved), and the keys on an article
            {
                var word = Engine.Search("自然", 5).Exact.FirstOrDefault();
                var gram = Grammar.FindTitle("あとで");
                if (gram != null) Store.Lists.Favorites.Insert(0, Store.EntryOf(gram));
                if (word != null) Store.Lists.Favorites.Insert(1, Store.EntryOf(word));
                if (Reference.Available)
                {
                    var article = Reference.FindTerm("Active Sentence");
                    if (article != null) Store.Lists.RefFavorites.Insert(0, Store.EntryOf(article));
                }
                Store.CreateList("N5 words", Store.SearchScope);
                ListsView.TestSync = true;
                Shot(outDir, "lists-search", 1180, 760, w => w.TestLists(Store.SearchScope));
                Shot(outDir, "lists-reference", 1180, 760, w => w.TestLists(Store.ReferenceScope));
                Shot(outDir, "lists-entries", 1180, 900, w => w.TestList(Store.SearchScope));
                Shot(outDir, "lists-articles", 1180, 900, w => w.TestList(Store.ReferenceScope));
                if (Reference.Available) Shot(outDir, "ref-keys", 1180, 1000, w => { w.TestReference("Active Sentence"); w.TestExampleKeys(); });
                Shot(outDir, "phone-lists", 390, 800, w => w.TestLists(Store.SearchScope));
            }
            // the pop-up of the words (a click on a word of a sentence / a long press and a drag over characters): the loudspeaker is in it, no hint text
            var kou = Engine.LookupAll("こうこう", 10);
            ShotElement(outDir, "preview-one", 420, 200, () => { var t = shizen; return t == null ? new Grid() : Preview.TestOne(t); });
            ShotElement(outDir, "preview-list", 520, 420, () => Preview.TestList("こうこう", kou));
            ShotElement(outDir, "preview-selection", 560, 720, () => Preview.TestSelection("自然環境の保護"));
            ShotElement(outDir, "preview-selection2", 560, 720, () => Preview.TestSelection("新しい本を読みました"));
            // a card with a sentence selected by the arrow keys (shaded), and a word without any example sentence (the Sents tab is greyed out)
            WordView.TestTab = "dict";
            ShotElement(outDir, "tab-dict-selected", 1000, 700, () =>
            {
                var v = new WordView(); v.TestShow(shizen != null ? shizen.WordId : 1358280);
                v.HandleExampleKey(System.Windows.Input.Key.Down); v.HandleExampleKey(System.Windows.Input.Key.Down);
                return v;
            });
            WordTag lonely = null;
            for (int i = 0; i < 300 && lonely == null; i++)
            {
                var t = Engine.RandomWord(false, false);
                if (t != null && Db.Dicts.All(d => d.SentenceCountOf(t.WordId) == 0)) lonely = t;
            }
            if (lonely != null) ShotElement(outDir, "tab-no-sentences", 1000, 500, () => { var v = new WordView(); v.TestShow(lonely.WordId); return v; });
            WordView.TestTab = null;
            // the word card itself on a phone width (the cards load in the background in the windows above, here they are built at once)
            foreach (var t in new[] { "dict", "sents", "words", "forms", "chars", "strokes" })
            {
                string tab = t;
                WordView.TestTab = tab;
                int id = tab == "forms" ? 1358280 : (shizen != null ? shizen.WordId : 1358280);
                ShotElement(outDir, "phone-word-" + tab, 390, 1100, () => { var v = new WordView(); v.TestShow(id); return v; });
            }
            WordView.TestTab = null;
            ShotElement(outDir, "phone-grammar-card", 390, 1900, () => { var g = new GrammarView(); g.OpenTitle("あとで"); return g; });
            // the English book alone: the headword at the top, the key sentences with their analysis on one level (a headword with kanji: 方)
            string keepOpen = Store.Settings.CollapsedDicts;
            foreach (var k in Grammar.Keys.Take(3)) Store.Settings.CollapsedDicts = Langs.Put(Store.Settings.CollapsedDicts, k, true);
            Store.Settings.CollapsedDicts = Langs.Put(Store.Settings.CollapsedDicts, Grammar.Keys[3], false);
            foreach (var title in new[] { "し", "方", "あげる", "どう", "さ", "だい", "〜がる", "は", "よ", "ようだ" })       // two parts under one headword; a kanji headword; notes; tables
                ShotElement(outDir, "book3-card-" + title, 720, title == "し" || title == "だい" || title == "〜がる" || title == "は" || title == "よ" || title == "ようだ" ? 4200 : 1700, () => { var g = new GrammarView(); var pane = g.DetachCardPane(); g.OpenTitle(title); return pane; });
            Store.Settings.CollapsedDicts = keepOpen;
            if (Reference.Available) Shot(outDir, "phone-reference", 390, 800, w => w.TestReference(null));
            Shot(outDir, "tablet-card", 700, 1000, w => { w.TestSearch("自然", 0); w.TestDetail(); });
            Shot(outDir, "zoom200", 1180, 760, w => { w.SetScale(200); w.TestSearch("自然", 0); });
        }

        /// <summary>The arrows and the Words tab, checked without a window: a link from an article to a word, then one "back"; the pieces of some words.</summary>
        static void NavCheck(string dir)
        {
            var lines = new System.Collections.Generic.List<string>();
            Pump(3000);      // the searches of the windows above finish first
            var win = new MainWindow { Width = 1180, Height = 760 };
            win.TestReference("Active Sentence");
            lines.Add("article: " + win.TestPlaces());
            var tag = Engine.Lookup("先生");
            win.OpenWord(tag, WordItem.From(tag).Main);
            Pump(2500);
            lines.Add("word from the article: " + win.TestPlaces());
            win.NavBack();
            Pump(500);
            lines.Add("one back: " + win.TestPlaces());
            foreach (var w in new[] { "日本語", "勉強", "食べ物", "乗り物", "見物", "美術館", "図書館", "アイスクリーム", "お母さん", "自然", "話し合う", "電話番号", "忘れる", "気にする", "取り扱い", "お金持ち" })
            {
                var t = Engine.Lookup(w);
                lines.Add(w + " = " + (t == null ? "?" : string.Join(", ", Engine.WordPieces(w, t.WordId, 40).Select(x => WordItem.From(x).Main + "(" + WordItem.From(x).Reading + ")"))));
            }
            File.WriteAllLines(Path.Combine(dir, "nav-check.txt"), lines);
        }

        /// <summary>Let the queued work of the interface run for a while (the search runs in the background).</summary>
        static void Pump(int milliseconds)
        {
            var frame = new System.Windows.Threading.DispatcherFrame();
            var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(milliseconds) };
            timer.Tick += (s, e) => { timer.Stop(); frame.Continue = false; };
            timer.Start();
            System.Windows.Threading.Dispatcher.PushFrame(frame);
        }

        static void ShotElement(string dir, string name, double width, double height, Func<UIElement> make)
        {
            var host = new Grid { Width = width, Height = height, Background = (Brush)Application.Current.FindResource("PageBg") };
            host.Children.Add(make());
            host.Measure(new Size(width, height));
            host.Arrange(new Rect(0, 0, width, height));
            host.UpdateLayout();
            var rtb = new RenderTargetBitmap((int)(width * 1.5), (int)(height * 1.5), 144, 144, PixelFormats.Pbgra32);
            rtb.Render(host);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(rtb));
            using (var f = File.Create(Path.Combine(dir, name + ".png"))) enc.Save(f);
        }

        static void Shot(string dir, string name, double width, double height, Action<MainWindow> prepare, Action<MainWindow> after = null)
        {
            var win = new MainWindow { Width = width, Height = height };
            prepare(win);
            var root = (UIElement)win.Content;
            win.Content = null;
            var host = new Grid { Width = width, Height = height, Background = (Brush)Application.Current.FindResource("PageBg") };
            host.Children.Add(root);
            host.Measure(new Size(width, height));
            host.Arrange(new Rect(0, 0, width, height));
            host.UpdateLayout();
            if (after != null) { after(win); host.UpdateLayout(); }      // what needs the page to be laid out first (scrolling)
            var rtb = new RenderTargetBitmap((int)(width * 1.5), (int)(height * 1.5), 144, 144, PixelFormats.Pbgra32);
            rtb.Render(host);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(rtb));
            using (var f = File.Create(Path.Combine(dir, name + ".png"))) enc.Save(f);
        }
    }
}
