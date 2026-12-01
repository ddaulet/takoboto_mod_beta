using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using DbLanguage = TakobotoNeo.Language;

namespace TakobotoNeo
{
    /// <summary>The detail card of one word: writing, reading, meanings, forms, kanji with stroke order, phrases.</summary>
    public partial class WordView : UserControl, IKeyCard
    {
        public static bool TestSync;       // test switch: the tabs load their lists at once (the render test has no message loop to finish background work)
        public static double TestScroll;   // test switch: scroll the detail by this many pixels after loading
        public static string TestTab;      // test switch: open this tab first (dict | sents | words | forms | chars | strokes)
        static string preferredTab = "dict";   // the tab the user chose last; kept while browsing other words

        readonly Grid shell;
        readonly Border tabBar;
        readonly StackPanel tabs;
        readonly StackPanel actions;
        readonly ScrollViewer scroll;
        readonly StackPanel root;
        readonly string group = Guid.NewGuid().ToString("N");   // radio group of this view's tabs (several views exist)
        Dictionary<string, Func<UIElement>> builders = new Dictionary<string, Func<UIElement>>();
        Dictionary<string, UIElement> built = new Dictionary<string, UIElement>();
        bool programmatic;
        WordTag current;
        int token;

        static readonly Dictionary<string, string> FormLabels = new Dictionary<string, string>
        {
            { "Nonpast", "Present" }, { "NonpastNegative", "Present, negative" }, { "Past", "Past" }, { "PastNegative", "Past, negative" },
            { "TeForm", "Te-form" }, { "TeFormNegative", "Te-form, negative" }, { "TeFormNegative2", "Te-form, negative (2)" },
            { "Progressive", "Progressive" }, { "ProgressiveNegative", "Progressive, negative" },
            { "Volitional", "Volitional" }, { "VolitionalNegative", "Volitional, negative" },
            { "Imperative", "Imperative" }, { "ImperativeNegative", "Imperative, negative" },
            { "Request", "Request" }, { "RequestNegative", "Request, negative" },
            { "Provisional", "Provisional (-eba)" }, { "ProvisionalNegative", "Provisional, negative" },
            { "Conditional", "Conditional (-tara)" }, { "ConditionalNegative", "Conditional, negative" },
            { "Potential", "Potential" }, { "PotentialNegative", "Potential, negative" },
            { "Passive", "Passive" }, { "PassiveNegative", "Passive, negative" },
            { "Causative", "Causative" }, { "CausativeNegative", "Causative, negative" },
            { "CausativePassive", "Causative passive" }, { "CausativePassiveNegative", "Causative passive, negative" },
            { "Adverbial", "Adverbial" }, { "Noun", "Noun form" },
        };

        public WordView()
        {
            // the content is as wide as the pane up to 880 px and always sits at the LEFT edge (next to the result list);
            // a one-column grid with a MaxWidth does that, a centred StackPanel with MaxWidth would float in the middle
            Focusable = true;           // Enter on the list gives the card the keyboard focus: the arrow keys walk over its example sentences
            FocusVisualStyle = null;
            root = new StackPanel();
            var holder = new Grid { Margin = new Thickness(4, 3, 4, 4), HorizontalAlignment = HorizontalAlignment.Stretch };
            holder.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MaxWidth = 720 });   // not stretched over a wide screen
            holder.Children.Add(root);
            scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = holder };

            // tab strip (top left); the favourite and add-to-list buttons stand right after the last tab
            tabs = new StackPanel { Orientation = Orientation.Horizontal };
            actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
            var bar = new Grid { Margin = new Thickness(12, 0, 16, 0) };
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });   // back / forward
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });   // tabs
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });   // favourite, add to list
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Grid.SetColumn(tabs, 1);
            bar.Children.Add(tabs);
            Grid.SetColumn(actions, 2);
            bar.Children.Add(actions);
            tabBar = new Border { BorderThickness = new Thickness(0, 0, 0, 1), Child = bar, Visibility = Visibility.Collapsed };
            tabBar.SetResourceReference(Border.BorderBrushProperty, "Line");

            shell = new Grid();
            shell.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            shell.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            shell.Children.Add(tabBar);
            Grid.SetRow(scroll, 1);
            shell.Children.Add(scroll);
            Content = shell;
            Clear();
        }

        public WordTag Current { get { return current; } }

        public void Clear()
        {
            token++;
            current = null;
            tabs.Children.Clear();
            actions.Children.Clear();
            tabBar.Visibility = Visibility.Collapsed;
            root.Children.Clear();
            root.Children.Add(Ui.SText("Select a word to see its details.", 16, "FgMuted", null, new Thickness(0, 40, 0, 0)));
        }

        /// <summary>For the render test: build the card of a word at once (Show loads it in the background).</summary>
        public void TestShow(int wordId)
        {
            var tag = new WordTag(wordId, true, null);
            current = tag;
            var w = Engine.LoadWord(tag);
            if (w != null) Build(w, tag);
        }

        public async void Show(WordTag tag)
        {
            if (tag == null) { Clear(); return; }
            int my = ++token;
            current = tag;
            tabs.Visibility = Visibility.Hidden;      // keep the space, avoid a jump (the arrows stay)
            actions.Visibility = Visibility.Hidden;
            root.Children.Clear();
            root.Children.Add(Ui.SText("Loading…", 16, "FgMuted", null, new Thickness(0, 40, 0, 0)));
            Word w = null;
            try { w = await Task.Run(() => Engine.LoadWord(tag)); }
            catch (Exception ex) { App.Log(ex); }
            if (my != token) return;   // another word was selected meanwhile
            root.Children.Clear();
            if (w == null)
            {
                tabs.Children.Clear();
                actions.Children.Clear();
                tabBar.Visibility = Visibility.Collapsed;
                root.Children.Add(Ui.SText("This word could not be loaded.", 16, "FgMuted"));
                return;
            }
            Voice.Warm(Store.Settings.VoiceKey, Store.Settings.VoiceMale);   // the voice takes some seconds to load: start now, so that the first click does not wait (nothing happens without the voice folder)
            Build(w, tag);
            scroll.ScrollToTop();
            if (TestScroll > 0) { var off = TestScroll; Dispatcher.BeginInvoke(new Action(() => scroll.ScrollToVerticalOffset(off)), System.Windows.Threading.DispatcherPriority.Background); }
        }

        // ------------------------------------------------------------------------------------------------------
        // Tabs (as in Pleco):  Dict (writing, reading, one section per language dictionary) | Sents (all example sentences) |
        // Words (the words that contain this one) | Forms (conjugations) | Chars (the kanji of the word) | Strokes (their stroke order)
        // A tab exists only when the word has that data. The tab the user picked last is kept for the next word.
        HashSet<string> own = new HashSet<string>();   // the writings and readings of the word of this card

        void Build(Word w, WordTag tag)
        {
            own = new HashSet<string>((w.MainEntries ?? new List<WordPart>()).Concat(w.Readings ?? new List<WordPart>()).Select(p => p.Text).Where(t => !string.IsNullOrEmpty(t)));
            Preview.OwnTexts = own;
            tabs.Children.Clear();
            actions.Children.Clear();
            root.Children.Clear();
            builders = new Dictionary<string, Func<UIElement>>();
            built = new Dictionary<string, UIElement>();
            var order = new List<string[]>();   // key, label, tooltip

            builders["dict"] = () => BuildDict(w);
            order.Add(new[] { "dict", "Dict", "Dictionary: the meanings, one dictionary for each language" });
            builders["sents"] = () => BuildSentences(w);
            order.Add(new[] { "sents", "Sents", "Sentences: all the example sentences with this word" });
            builders["words"] = () => BuildWordsTab(w);
            order.Add(new[] { "words", "Words", "Words: the words that contain this word" });
            if (w.HasForms && w.Forms != null)
            {
                builders["forms"] = () => BuildForms(w);
                order.Add(new[] { "forms", "Forms", "Forms: the conjugations" });
            }
            if (w.HasKanjis && w.Kanjis != null && w.Kanjis.Count > 0)
            {
                builders["chars"] = () => BuildChars(w);
                order.Add(new[] { "chars", "Chars", "Characters: the kanji of this word, each with its own entry" });
                if (w.Kanjis.Any(k => k.KanjiStrokes != null && k.KanjiStrokes.Count > 0))
                {
                    builders["strokes"] = () => BuildStrokes(w);
                    order.Add(new[] { "strokes", "Strokes", "Strokes: how the kanji are written" });
                }
            }
            BuildActions(w, tag);

            bool hasSentences = HasSentences(w);
            string first = TestTab != null && builders.ContainsKey(TestTab) ? TestTab
                         : builders.ContainsKey(preferredTab) ? preferredTab : "dict";
            if (first == "sents" && !hasSentences) first = "dict";
            RadioButton firstButton = null;
            foreach (var kv in order)
            {
                string key = kv[0];
                var rb = new RadioButton { Style = (Style)FindResource("TabButton"), Content = kv[1], ToolTip = kv[2], GroupName = group, Tag = key };
                rb.Checked += (s, e) => { if (!programmatic) preferredTab = key; SelectTab(key); };
                if (key == "sents" && !hasSentences)   // no example sentence at all: the tab is greyed out and Tab / Shift+Tab skip it
                {
                    rb.IsEnabled = false; rb.Opacity = 0.35; rb.Cursor = Cursors.Arrow;
                    rb.ToolTip = "No example sentences for this word";
                }
                tabs.Children.Add(rb);
                if (key == first) firstButton = rb;
            }
            tabs.Visibility = Visibility.Visible;
            actions.Visibility = Visibility.Visible;
            tabBar.Visibility = Visibility.Visible;
            programmatic = true;
            firstButton.IsChecked = true;
            programmatic = false;
        }

        /// <summary>Does the word have any example sentence (in a dictionary or in the grammar books)?</summary>
        bool HasSentences(Word w)
        {
            foreach (var wd in w.Dicts)
                if ((wd.Recommended != null && wd.Recommended.Count > 0) || wd.Dict.SentenceCountOf(w.WordId) > 0) return true;
            if (Grammar.Loaded)
            {
                if (Grammar.ExamplesFor(Grammar.SpellingsOf(w), 1).Count > 0) return true;
            }
            return false;
        }

        /// <summary>Tab / Shift+Tab: the next / previous tab of the card (a tab that is greyed out is skipped). False when the card has no other tab.</summary>
        public bool NextTab(int direction)
        {
            if (current == null || tabBar.Visibility != Visibility.Visible) return false;
            var buttons = tabs.Children.OfType<RadioButton>().Where(b => b.IsEnabled).ToList();
            if (buttons.Count < 2) return false;
            int i = buttons.FindIndex(b => b.IsChecked == true);
            if (i < 0) i = 0;
            buttons[(i + direction + buttons.Count) % buttons.Count].IsChecked = true;
            return true;
        }

        // ---- the keyboard walk over the example sentences: Ctrl+Down / Ctrl+Up (PageDown / PageUp) select the next / previous sentence of the card (it is shaded),
        // the space bar reads it aloud (plain Up / Down move along the results, Left / Right move the caret of the search box)
        readonly ExampleWalker walker = new ExampleWalker();

        public bool HasExampleSelection { get { return walker.HasSelection; } }

        public void ClearExampleSelection() { walker.Clear(); }

        /// <summary>An arrow key or the space bar on the card. True when it was used.</summary>
        public bool HandleExampleKey(Key key) { return current != null && root.Children.Count > 0 && walker.Handle(key, root); }

        /// <summary>For the render test: open this tab.</summary>
        public void TestSelect(string key)
        {
            var rb = tabs.Children.OfType<RadioButton>().FirstOrDefault(b => (string)b.Tag == key);
            if (rb != null) rb.IsChecked = true;
        }

        void SelectTab(string key)
        {
            ClearExampleSelection();
            UIElement content;
            if (!built.TryGetValue(key, out content)) { content = builders[key](); built[key] = content; root.Children.Add(content); }
            // a tab that was built stays in the card (hidden, not taken out): coming back to it costs nothing - no new layout, nothing is loaded again
            foreach (UIElement c in root.Children) c.Visibility = ReferenceEquals(c, content) ? Visibility.Visible : Visibility.Collapsed;
            scroll.ScrollToTop();
        }

        /// <summary>Adds the pieces of a long card a few at a time in the background (the first <paramref name="now"/> at once), so that building a tab never freezes the window.</summary>
        void AddBatched(Panel host, IList<Func<UIElement>> makers, int now)
        {
            int my = token;
            int i = 0;
            int first = TestSync ? makers.Count : Math.Min(now, makers.Count);
            for (; i < first; i++) host.Children.Add(makers[i]());
            if (i >= makers.Count) return;
            Action step = null;
            step = () =>
            {
                if (my != token) return;                       // another word was chosen meanwhile
                int end = Math.Min(makers.Count, i + 2);
                for (; i < end; i++) host.Children.Add(makers[i]());
                if (i < makers.Count) Dispatcher.BeginInvoke(step, System.Windows.Threading.DispatcherPriority.Background);
            };
            Dispatcher.BeginInvoke(step, System.Windows.Threading.DispatcherPriority.Background);
        }

        // ---- grammar: this word is also a construction of the (local) grammar data ---------------------------------------------------
        // the dictionaries of the grammar (日本語文型辞典 in three languages, 日本語文法辞典【基本編】) are dictionaries like JMdict: when a word is also a construction of the
        // books (the same writing or reading), their cards follow the cards of the word dictionaries, in the same format. The cards are made by a GrammarView that is not
        // shown (it is the same code as the card of a construction); a link in them opens the construction on the search page.
        static GrammarView gramFactory;

        static GrammarView GramFactory
        {
            get
            {
                if (gramFactory == null) gramFactory = new GrammarView { Navigate = e => MainWindow.Instance.OpenGrammar(e.Id) };
                return gramFactory;
            }
        }

        const int GrammarExamplesPerMeaning = 3;

        async void FillGrammarDictionaries(Word w, StackPanel host)
        {
            if (!Grammar.Available) return;
            int my = token;
            if (!Grammar.Loaded)
            {
                try { await Grammar.EnsureLoaded(); } catch (Exception ex) { App.Log(ex); return; }
                if (my != token) return;
            }
            var parts = (w.MainEntries ?? new List<WordPart>()).Concat(w.Readings ?? new List<WordPart>()).ToList();
            var factory = GramFactory;
            foreach (var g in Grammar.FindByWord(parts))
                foreach (var c in factory.DictionaryCards(g, factory.Token, new HashSet<string>(), GrammarExamplesPerMeaning))
                    host.Children.Add(c);
        }

        // ---- writing ----------------------------------------------------------------------------------------------
        const double HeadwordSize = 34;

        UIElement BuildHeader(Word w)
        {
            var stack = new StackPanel();
            var mains = (w.MainEntries ?? new List<WordPart>()).OrderBy(p => p.IsPrimary ? 0 : 1).ToList();   // the usual writing first
            var line = new TextBlock { FontFamily = Ui.JpFont, TextWrapping = TextWrapping.Wrap };   // plain text: the writing of the card is not selectable, nothing to look up
            if (mains.Count > 0)
            {
                line.Inlines.Add(Ui.Run(mains[0].Text, mains[0].HasInfoMarkedSecondary ? "FgFaint" : "Fg", HeadwordSize));
                for (int i = 1; i < mains.Count; i++)   // the other writings: smaller, in the same line, separated by commas
                {
                    line.Inlines.Add(Ui.Run(i == 1 ? "    " : ", ", "FgMuted", Ui.Body));
                    var run = Ui.Run(mains[i].Text, mains[i].HasInfoMarkedSecondary ? "FgFaint" : "FgMuted", Ui.Body);
                    if (mains[i].HasInfo) run.ToolTip = string.Join(", ", mains[i].Infos.Select(x => x.Text));
                    line.Inlines.Add(run);
                }
            }
            stack.Children.Add(line);

            var readings = (w.Readings ?? new List<WordPart>()).OrderBy(p => p.IsPrimary ? 0 : 1).ToList();
            if (readings.Count == 0 && mains.Count > 0)   // a word written in kana only: the writing is the reading, the loudspeaker follows it
            {
                string spoken = mains[0].Text;
                var say = Ui.SpeakButton(() => spoken, 24);
                say.Margin = new Thickness(8, 0, 0, 0);
                line.Inlines.Add(new InlineUIContainer(say) { BaselineAlignment = BaselineAlignment.Center });
            }
            var copy = CopyButton(() => BlockText(w.MainEntries), "Copy writing");      // right after the last writing
            copy.Margin = new Thickness(4, 0, 0, 0);
            line.Inlines.Add(new InlineUIContainer(copy) { BaselineAlignment = BaselineAlignment.Center });
            if (readings.Count > 0)
            {
                // the reading: only the kana, right under the writing; the loudspeaker stands right after it
                var rd = new TextBlock { FontFamily = Ui.JpFont, Margin = new Thickness(0, -4, 0, 0), TextWrapping = TextWrapping.Wrap };
                for (int i = 0; i < readings.Count; i++)
                {
                    if (i > 0) rd.Inlines.Add(Ui.Run(", ", "FgMuted", Ui.Body));
                    rd.Inlines.Add(Ui.Run(readings[i].Text, readings[i].IsPrimary ? "Fg" : "FgMuted", Ui.Body));
                }
                string spoken = readings[0].Text;
                var say = Ui.SpeakButton(() => spoken, 22);
                say.Margin = new Thickness(8, 0, 0, 0);
                rd.Inlines.Add(new InlineUIContainer(say) { BaselineAlignment = BaselineAlignment.Center });
                stack.Children.Add(rd);
            }
            return Ui.Card(stack);
        }

        // ---- favourite / add to list (shown in the tab strip, so they work on every tab) --------------------
        void BuildActions(Word w, WordTag tag)
        {
            foreach (var button in SaveButtons.Make(() => Store.EntryOf(tag))) actions.Children.Add(button);
        }

        // ---- a copy button for ONE block (the writings, the readings): it copies just that block's Japanese text ------------------
        static string BlockText(IEnumerable<WordPart> parts)
        {
            var all = (parts ?? new List<WordPart>()).ToList();
            var main = all.Where(p => p.IsPrimary).ToList();   // the usual forms; the rare ones can still be selected by hand
            return string.Join("、", (main.Count > 0 ? main : all).Select(p => p.Text));
        }

        /// <summary>A small button that copies a text. For a moment after the click it shows a check mark.</summary>
        internal static Button CopyButton(Func<string> text, string tip)
        {
            var btn = new Button { Style = (Style)Application.Current.FindResource("IconButton"), Content = "\uE8C8", FontSize = 13, Width = 24, Height = 24, ToolTip = tip };
            AutomationProperties.SetName(btn, tip);
            var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1300) };
            timer.Tick += (s, e) => { timer.Stop(); btn.Content = "\uE8C8"; btn.ClearValue(Control.ForegroundProperty); };
            btn.Click += (s, e) =>
            {
                try { Clipboard.SetText(text()); }
                catch (Exception ex) { App.Log(ex); return; }   // the clipboard can be busy: then nothing is copied and no check mark is shown
                btn.Content = "\uE73E";
                btn.SetResourceReference(Control.ForegroundProperty, "Accent");
                timer.Stop(); timer.Start();
            };
            return btn;
        }

        /// <summary>A thin, quiet horizontal line: it separates the entries of one language (use / service / role are three
        /// entries, not one text in three rows).</summary>
        internal static UIElement Hairline()
        {
            var line = new Border { Height = 1, Margin = new Thickness(0, 2, 0, 2), Opacity = 0.85, IsHitTestVisible = false };
            line.SetResourceReference(Border.BackgroundProperty, "Line");
            return line;
        }
        // ---- translations: ONE flag per language, at the top left of that language's lines ---------------------------
        class TLine { public Language Lang; public string Text; public bool Primary = true; }

        /// <summary>The translations grouped by language (in the order the languages first appear): a flag at the top left
        /// and that language's lines stacked to its right. <paramref name="meaning"/>: the main lines of a meaning are bold,
        /// the others muted; otherwise (example phrases) all lines are muted.</summary>
        static UIElement TranslationBlock(IEnumerable<TLine> lines, double flagSize, double fontSize, bool meaning)
        {
            var panel = new StackPanel();
            foreach (var group in lines.GroupBy(l => l.Lang))
            {
                var row = new Grid { Margin = new Thickness(0, panel.Children.Count == 0 ? 0 : 4, 0, 0) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                var flag = Ui.Flag(group.Key, flagSize);
                flag.VerticalAlignment = VerticalAlignment.Top;
                flag.Margin = new Thickness(0, 3, 10, 0);
                row.Children.Add(flag);

                var texts = new StackPanel();
                foreach (var l in group)
                {
                    if (texts.Children.Count > 0) texts.Children.Add(Hairline());
                    var t = meaning
                        ? Ui.SText(l.Text, fontSize, l.Primary ? "Fg" : "FgMuted", l.Primary ? FontWeights.SemiBold : FontWeights.Normal, new Thickness(0, 1, 0, 1))
                        : Ui.SText(l.Text, fontSize, "FgMuted", null, new Thickness(0, 1, 0, 1));
                    texts.Children.Add(t);
                }
                Grid.SetColumn(texts, 1);
                row.Children.Add(texts);
                panel.Children.Add(row);
            }
            return panel;
        }

        // ---- forms (own tab, always fully shown) --------------------------------------------------------------------
        UIElement BuildForms(Word w)
        {
            var panel = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
            foreach (var f in typeof(WordForms).GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                var form = f.GetValue(w.Forms) as WordForm;
                if (form == null || string.IsNullOrEmpty(form.Plain)) continue;
                string label;
                if (!FormLabels.TryGetValue(f.Name, out label)) label = f.Name;
                panel.Children.Add(FormBlock(label, form));
            }
            // as many columns as fit (each at least ~340 px wide)
            panel.SizeChanged += (s, e) =>
            {
                double width = panel.ActualWidth;
                if (width <= 0) return;
                int cols = Math.Max(1, (int)(width / 340));
                foreach (FrameworkElement c in panel.Children) c.Width = Math.Max(120, Math.Floor(width / cols) - 14);
            };
            return Ui.Card(panel);
        }

        UIElement FormBlock(string label, WordForm f)
        {
            var box = new StackPanel { Margin = new Thickness(0, 0, 12, 10) };
            box.Children.Add(Ui.SText(label, Ui.Body, "FgMuted", FontWeights.SemiBold));
            var tb = new SelText { FontFamily = Ui.JpFont };
            tb.Inlines.Add(Ui.Run(f.Plain, "Fg", Ui.Body));
            if (f.HasAdditionalPlain) tb.Inlines.Add(Ui.Run(", " + f.AdditionalPlain, "Fg", Ui.Body));
            if (f.HasPolite) tb.Inlines.Add(Ui.Run(", " + f.Polite, "FgMuted", Ui.Body));
            box.Children.Add(tb);
            if (f.HasExplanation) box.Children.Add(Ui.SText(f.Explanation, Ui.Body, "FgMuted"));
            return box;
        }

        static UIElement StrokeStep(KanjiStrokes step)
        {
            var canvas = new Canvas { Width = 109, Height = 109 };
            foreach (var sp in step.Paths)
            {
                Geometry g;
                try { g = Geometry.Parse(sp.Data); } catch { continue; }
                var path = new Path
                {
                    Data = g,
                    StrokeThickness = 3.4,
                    StrokeStartLineCap = PenLineCap.Round,
                    StrokeEndLineCap = PenLineCap.Round,
                    StrokeLineJoin = PenLineJoin.Round,
                    Fill = Brushes.Transparent,
                };
                path.SetResourceReference(Shape.StrokeProperty, sp.IsLast ? "Accent" : "FgFaint");
                canvas.Children.Add(path);
            }
            var cell = new Border { Width = 66, Height = 66, Margin = new Thickness(0, 0, 8, 8), CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1), Padding = new Thickness(3), Child = new Viewbox { Child = canvas } };
            cell.SetResourceReference(Border.BorderBrushProperty, "Line");
            return cell;
        }

        // The words of a sentence are found by SentenceRuby (the engine does not say where they stand in the text) and become
        // links: click -> preview pop-up. With furigana on, the kanji of those words get their reading above them.
        static readonly Dictionary<char, string> onReadingCache = new Dictionary<char, string>();

        static readonly Dictionary<char, string> kunReadingCache = new Dictionary<char, string>();

        static string KunReadingOf(char c)
        {
            string r;
            if (kunReadingCache.TryGetValue(c, out r)) return r;
            try { var k = Engine.Kanji(c); r = k != null ? (k.KunReading ?? "") : ""; } catch { r = ""; }
            kunReadingCache[c] = r;
            return r;
        }

        static string OnReadingOf(char c)
        {
            string r;
            if (onReadingCache.TryGetValue(c, out r)) return r;
            try { var k = Engine.Kanji(c); r = k != null ? (k.OnReading ?? "") : ""; } catch { r = ""; }
            onReadingCache[c] = r;
            return r;
        }

        internal static UIElement SentenceText(Sentence s, ISet<string> own = null, double size = Ui.Body)
        {
            var box = new SelText { FontSize = size, FontFamily = Ui.JpFont };
            string text = s.MainText ?? "";
            bool furigana = Store.Settings.Furigana;
            int cursor = 0;
            foreach (var m in SentenceRuby.Analyze(text, s.Parts, OnReadingOf, KunReadingOf))
            {
                if (m.Start > cursor) box.Inlines.Add(new Run(text.Substring(cursor, m.Start - cursor)));
                Run run;
                if (own != null && (own.Contains(m.Part.Writing) || own.Contains(m.Part.Reading)))   // the word of the open card: marked, but no link to itself
                {
                    run = new Run(text.Substring(m.Start, m.Length));
                    run.SetResourceReference(TextElement.ForegroundProperty, "Accent");
                }
                else run = (Run)WordLink(text.Substring(m.Start, m.Length), m.Part);
                box.Inlines.Add(run);
                if (furigana)
                    foreach (var piece in m.Ruby)
                        box.Ruby.Add(new RubyItem { Run = run, Offset = piece.Offset - m.Start, Length = piece.Length, Reading = piece.Reading });
                cursor = m.Start + m.Length;
            }
            if (cursor < text.Length) box.Inlines.Add(new Run(text.Substring(cursor)));
            if (box.Ruby.Count == 0) return box;

            // the readings are painted over the text; the lines get a little more room above them
            box.MakeRoomForFurigana(FuriganaRoom);
            var host = new Grid();
            host.Children.Add(box);
            host.Children.Add(new RubyLayer(box));
            return host;
        }

        // How much taller a line gets for the furigana. The sentence cell has 6 px of padding above its first line that used to be
        // empty, so the first line costs nothing more than this room minus that padding (see SentenceBlock).
        internal const double FuriganaRoom = 8;

        // A word of the sentence: dotted underline, turns green under the mouse. It is a plain Run (not a Hyperlink: a
        // Hyperlink swallows the mouse-down, so a text selection could never START on a word). SelText sees the click
        // and runs the action stored in Tag.
        static Inline WordLink(string shown, SentencePart part)
        {
            string writing = part.Writing, reading = part.Reading;
            var run = new Run(shown) { Cursor = System.Windows.Input.Cursors.Hand, Tag = new Action(() => Preview.ShowWord(writing, reading)) };
            run.TextDecorations = new TextDecorationCollection
            {
                // the recipe from the WPF documentation: a pen in "font recommended" units, offset 0 = the normal underline position
                new TextDecoration(TextDecorationLocation.Underline, new Pen(Brushes.Gray, 1) { DashStyle = DashStyles.Dot }, 0,
                    TextDecorationUnit.FontRecommended, TextDecorationUnit.FontRecommended),
            };
            run.MouseEnter += (s, e) => run.SetResourceReference(TextElement.ForegroundProperty, "Accent");
            run.MouseLeave += (s, e) => run.ClearValue(TextElement.ForegroundProperty);
            return run;
        }

        static readonly System.Text.RegularExpressions.Regex GrammarRef = new System.Text.RegularExpressions.Regex("→?\\s*【([^】]+)】");

        class TokSeg
        {
            public int Start, Length;
            public string Base = "", Lookup = "", RefName;
            public List<RubyPiece> Pieces = new List<RubyPiece>();
        }

        /// <summary>A Japanese text of the grammar data with its words (underlined, click: the word preview) and furigana. <paramref name="tok"/> is
        /// the list made by the build script: one line per word, "start|length|dictionary form|reading for the lookup|offset:length:reading,...".
        /// References like →【てあげる】 become links when <paramref name="openRef"/> is given.</summary>
        internal static UIElement TokenText(string text, string tok, double size, string brush, bool jp, Thickness margin, System.Windows.FontWeight? weight, Action<string> openRef,
            List<int[]> bold = null)
        {
            text = text ?? "";
            var box = new SelText { FontSize = size, Margin = margin };
            box.SetResourceReference(Control.ForegroundProperty, brush);
            if (weight.HasValue) box.FontWeight = weight.Value;
            if (jp) box.FontFamily = Ui.JpFont;

            var segs = new List<TokSeg>();
            if (openRef != null)
                foreach (System.Text.RegularExpressions.Match m in GrammarRef.Matches(text))
                    segs.Add(new TokSeg { Start = m.Index, Length = m.Length, RefName = m.Groups[1].Value });
            foreach (var line in (tok ?? "").Split('\n'))
            {
                var f = line.Split('|');
                int st, ln;
                if (f.Length < 5 || !int.TryParse(f[0], out st) || !int.TryParse(f[1], out ln) || st < 0 || st + ln > text.Length) continue;
                if (segs.Any(x => x.RefName != null && st < x.Start + x.Length && x.Start < st + ln)) continue;
                var seg = new TokSeg { Start = st, Length = ln, Base = f[2], Lookup = f[3] };
                foreach (var pc in f[4].Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    var g = pc.Split(':');
                    int o, l;
                    if (g.Length == 3 && int.TryParse(g[0], out o) && int.TryParse(g[1], out l)) seg.Pieces.Add(new RubyPiece { Offset = o, Length = l, Reading = g[2] });
                }
                segs.Add(seg);
            }
            segs.Sort((a, c) => a.Start.CompareTo(c.Start));

            bool furigana = Store.Settings.Furigana;
            int cursor = 0;
            Func<int, bool> isBold = i => bold != null && bold.Any(r => i >= r[0] && i < r[0] + r[1]);
            // where the piece from..to has to be cut so that each part is either bold or not (never inside the kanji of one reading)
            Func<int, int, List<RubyPiece>, List<int>> cuts = (from, to, ruby) =>
            {
                var c = new List<int> { from };
                for (int i = from + 1; i < to; i++)
                    if (isBold(i) != isBold(i - 1) && (ruby == null || !ruby.Any(p => i > p.Offset && i < p.Offset + p.Length))) c.Add(i);
                c.Add(to);
                return c;
            };
            // what the book prints in bold: the weight alone is hardly visible in the Japanese font, so such a part is green as well
            Action<Run> strong = r =>
            {
                r.FontWeight = FontWeights.Bold;
                r.SetResourceReference(TextElement.ForegroundProperty, "Accent");
                r.MouseLeave += (s, e) => r.SetResourceReference(TextElement.ForegroundProperty, "Accent");   // a link drops its colour when the mouse leaves
            };
            Action<int, int> plain = (from, to) =>
            {
                var c = cuts(from, to, null);
                for (int i = 0; i + 1 < c.Count; i++)
                {
                    var r = new Run(text.Substring(c[i], c[i + 1] - c[i]));
                    if (isBold(c[i])) strong(r);
                    box.Inlines.Add(r);
                }
            };
            foreach (var seg in segs)
            {
                if (seg.Start < cursor) continue;
                if (seg.Start > cursor) plain(cursor, seg.Start);
                var parts = cuts(seg.Start, seg.Start + seg.Length, seg.Pieces);
                for (int part = 0; part + 1 < parts.Count; part++)
                {
                int begin = parts[part], end = parts[part + 1];
                string shown = text.Substring(begin, end - begin);
                Run run;
                if (seg.RefName != null)
                {
                    string name = seg.RefName;
                    run = new Run(shown) { Cursor = System.Windows.Input.Cursors.Hand, Tag = new Action(() => openRef(name)) };
                    run.TextDecorations = System.Windows.TextDecorations.Underline;
                    var rr = run;
                    run.MouseEnter += (sn, ev) => rr.SetResourceReference(TextElement.ForegroundProperty, "Accent");
                    run.MouseLeave += (sn, ev) => rr.ClearValue(TextElement.ForegroundProperty);
                }
                else if (!string.IsNullOrEmpty(seg.Base))
                    run = (Run)WordLink(shown, new SentencePart(seg.Base, seg.Lookup, seg.Start));
                else
                    run = new Run(shown);
                if (isBold(begin)) strong(run);
                box.Inlines.Add(run);
                if (furigana)
                    foreach (var p in seg.Pieces.Where(p => p.Offset >= begin && p.Offset < end))
                        box.Ruby.Add(new RubyItem { Run = run, Offset = p.Offset - begin, Length = p.Length, Reading = p.Reading, Strong = isBold(p.Offset) });
                }
                cursor = seg.Start + seg.Length;
            }
            if (cursor < text.Length) plain(cursor, text.Length);
            if (box.Ruby.Count == 0) return box;
            box.MakeRoomForFurigana(FuriganaRoom);
            var host = new Grid();
            host.Children.Add(box);
            host.Children.Add(new RubyLayer(box));
            return host;
        }

        /// <summary>Puts the loudspeaker INTO the text of a sentence, right after its last character, like a character of the line (when the line is full it moves to the
        /// next one). False when the element has no such text (then the caller puts the button somewhere else).</summary>
        internal static bool AppendSpeaker(UIElement ja, Func<string> speak)
        {
            var box = ja as SelText;
            if (box == null) { var host = ja as Panel; if (host != null) box = host.Children.OfType<SelText>().FirstOrDefault(); }
            if (box == null) return false;
            var say = Ui.SpeakButton(speak, 20);
            say.Margin = new Thickness(6, 0, 0, 0);
            say.Cursor = System.Windows.Input.Cursors.Arrow;
            box.Inlines.Add(new InlineUIContainer(say) { BaselineAlignment = BaselineAlignment.Center });
            return true;
        }

        /// <summary>A sentence as ONE row: the Japanese (with its loudspeaker at the end of the line) and the translations UNDER it. No columns, no table.
        /// <paramref name="lead"/>: something in front of the Japanese (the number (a), the speaker of a dialogue); the translations stand under the Japanese.</summary>
        internal static UIElement SentenceRow(UIElement lead, UIElement ja, string speak, IEnumerable<UIElement> under)
        {
            var g = new Grid { Margin = new Thickness(0, 1, 0, 2) };      // a breath between a sentence and the line, so that the furigana do not touch it
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = lead != null ? GridLength.Auto : new GridLength(0), MinWidth = lead != null ? 34 : 0 });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            if (lead != null)
            {
                var fe = lead as FrameworkElement;
                if (fe != null) { fe.VerticalAlignment = VerticalAlignment.Top; fe.Margin = new Thickness(0, 4, 6, 0); }
                g.Children.Add(lead);
            }
            Grid.SetColumn(ja, 1);
            g.Children.Add(ja);
            if (!AppendSpeaker(ja, () => speak))     // the loudspeaker follows the last character of the sentence
            {
                var say = Ui.SpeakButton(() => speak, 26);
                say.VerticalAlignment = VerticalAlignment.Top;
                say.Margin = new Thickness(4, 0, 0, 0);
                Grid.SetColumn(say, 2);
                g.Children.Add(say);
            }
            var st = new StackPanel { Margin = new Thickness(0, -3, 0, 0) };      // the translation right under the Japanese
            foreach (var u in under) st.Children.Add(u);
            Grid.SetRow(st, 1); Grid.SetColumn(st, 1); Grid.SetColumnSpan(st, 2);
            g.Children.Add(st);
            var row = new Border { BorderThickness = new Thickness(0, 0, 0, 1), Child = g };   // a hairline between the sentences
            row.SetResourceReference(Border.BorderBrushProperty, "Line");
            ExampleNav.MarkExample(row, speak);
            return row;
        }

        /// <summary>One translation line: the flag of its language, then the text (muted).</summary>
        internal static UIElement TranslationLine(string flag, string text, bool zh)
        {
            var g = new Grid { Margin = new Thickness(0, 0, 0, 2) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var f = Ui.FlagImage(flag, 16); f.Margin = new Thickness(0, 3, 8, 0);
            g.Children.Add(f);
            var t = Ui.SText(text, Ui.Body, "FgMuted");
            if (zh) t.FontFamily = new FontFamily("Microsoft YaHei UI, Microsoft YaHei, Segoe UI");
            Grid.SetColumn(t, 1);
            g.Children.Add(t);
            return g;
        }

        // an example of the grammar books: the Japanese, under it the translations (with their flags)
        internal static UIElement BookSentenceBlock(GExample x)
        {
            var under = new List<UIElement>();
            if (Store.Settings.English && !string.IsNullOrWhiteSpace(x.En)) under.Add(TranslationLine("FlagEn.png", x.En, false));
            if (Langs.Wanted(TakobotoNeo.Language.Chinese) && !string.IsNullOrWhiteSpace(x.Zh)) under.Add(TranslationLine("FlagZh.png", x.Zh, true));
            return SentenceRow(null, TokenText(x.Ja, x.Tok, Ui.Body, "Fg", true, new Thickness(0), null, null), x.Ja, under);
        }

        internal static UIElement SentenceBlock(Sentence s, ISet<string> own = null)
        {
            var shown = Langs.Pick(s.Translations, t => t.Language).GroupBy(t => t.Language).Select(g => g.First()).ToList();   // the wanted languages (everything if there is none of them), ONE translation of each
            var under = new List<UIElement> { TranslationBlock(shown.Select(t => new TLine { Lang = t.Language, Text = t.Text }), 16, Ui.Body, false) };
            return SentenceRow(null, SentenceText(s, own), s.MainText, under);
        }
    }
}
