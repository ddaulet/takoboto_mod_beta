using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace TakobotoNeo
{
    /// <summary>The Grammar page: a list of constructions (left) and the card of the chosen one (right), built like a word card:
    /// the title, a "Meanings" card (every meaning with its connection patterns and its explanation in Japanese, English and - if switched on
    /// in Settings - Chinese) and an "Example sentences" card (the book's examples grouped by meaning with a filter, each with its translations),
    /// then sentences found in the dictionary.</summary>
    public partial class GrammarView : UserControl, IKeyCard
    {
        static readonly FontFamily ZhFont = new FontFamily("Microsoft YaHei UI, Microsoft YaHei, Segoe UI");
        internal const double ExplSize = Ui.Body;       // ALL the text has one size (as in Pleco)

        Grid gridRoot;
        Border cardPane;   // the right side (the card with its scroll): the search page takes it over (see DetachCardPane)
        readonly TextBox box;
        readonly ListBox list;
        readonly TextBlock status;
        readonly StackPanel card;
        readonly ScrollViewer scroll;
        bool filling;
        int pendingId;
        int showToken;
        int filter = -1;                 // -1 all meanings, otherwise the index of the section
        GEntry shown;

        public GrammarView()
        {
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(400), MinWidth = 300 });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 360 });

            var left = new Grid();
            left.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            left.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            left.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            box = new TextBox { Height = 44, Margin = new Thickness(16, 16, 16, 10), Padding = new Thickness(14, 0, 14, 0), FontSize = 16, VerticalContentAlignment = VerticalAlignment.Center, ToolTip = "Search constructions: Japanese (kana), or a word of the explanations" };
            AutomationProperties.SetName(box, "Search grammar");
            box.TextChanged += (s, e) => Populate();
            box.KeyDown += (s, e) => { if (e.Key == Key.Down && list.Items.Count > 0) { list.Focus(); if (list.SelectedIndex < 0) list.SelectedIndex = 0; } };
            left.Children.Add(box);
            list = new ListBox { Style = (Style)FindResource("PlainList"), ItemTemplate = EntryTemplate() };
            list.SelectionChanged += (s, e) => { if (!filling && list.SelectedItem is GEntry) { filter = -1; ShowEntry((GEntry)list.SelectedItem); } };
            Grid.SetRow(list, 1);
            left.Children.Add(list);
            status = new TextBlock { FontSize = 12.5, Margin = new Thickness(16, 6, 16, 6) };
            status.SetResourceReference(TextBlock.ForegroundProperty, "FgMuted");
            var statusBar = new Border { BorderThickness = new Thickness(0, 1, 0, 0), Child = status };
            statusBar.SetResourceReference(Border.BorderBrushProperty, "Line");
            Grid.SetRow(statusBar, 2);
            left.Children.Add(statusBar);
            grid.Children.Add(left);

            var splitter = new GridSplitter { Width = 6, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Stretch, Background = Brushes.Transparent, ResizeBehavior = GridResizeBehavior.PreviousAndNext, Cursor = Cursors.SizeWE };
            Grid.SetColumn(splitter, 1);
            grid.Children.Add(splitter);

            card = new StackPanel();
            var holder = new Grid { Margin = new Thickness(4, 3, 4, 4) };
            holder.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MaxWidth = 720 });
            holder.Children.Add(card);
            scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = holder };
            var right = new Border { BorderThickness = new Thickness(1, 0, 0, 0), Child = scroll };
            cardPane = right; gridRoot = grid;
            right.SetResourceReference(Border.BorderBrushProperty, "Line");
            Grid.SetColumn(right, 2);
            grid.Children.Add(right);

            Content = grid;
            ShowMessage("Select a construction to see its meanings, explanation and examples.");
            Loaded += (s, e) => EnsureData();
        }

        // a row of the list: the construction and, under it, a short line (the meaning tags)
        static DataTemplate EntryTemplate()
        {
            var tpl = new DataTemplate(typeof(GEntry));
            var sp = new FrameworkElementFactory(typeof(StackPanel));
            sp.SetValue(StackPanel.MarginProperty, new Thickness(2, 5, 2, 5));
            var t1 = new FrameworkElementFactory(typeof(TextBlock));
            t1.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding("TitleText"));
            t1.SetValue(TextBlock.FontSizeProperty, 17.0);
            t1.SetValue(TextBlock.FontFamilyProperty, Ui.JpFont);
            t1.SetResourceReference(TextBlock.ForegroundProperty, "Fg");
            sp.AppendChild(t1);
            var t2 = new FrameworkElementFactory(typeof(TextBlock));
            t2.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding("Subtitle"));
            t2.SetValue(TextBlock.FontSizeProperty, 13.0);
            t2.SetValue(TextBlock.FontFamilyProperty, Ui.JpFont);
            t2.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
            t2.SetResourceReference(TextBlock.ForegroundProperty, "FgMuted");
            sp.AppendChild(t2);
            tpl.VisualTree = sp;
            return tpl;
        }

        void ShowMessage(string text)
        {
            card.Children.Clear();
            card.Children.Add(Ui.SText(text, Ui.Body, "FgMuted", null, new Thickness(0, 40, 0, 0)));
        }

        /// <summary>The card of a construction is shown by the search page (grammar is a dictionary like the others): this takes the right side out of this view.</summary>
        public UIElement DetachCardPane()
        {
            gridRoot.Children.Remove(cardPane);
            Grid.SetColumn(cardPane, 0);
            cardPane.BorderThickness = new Thickness(0);
            return cardPane;
        }

        /// <summary>Show the card of this construction (in the pane the search page has taken over).</summary>
        public void ShowEntryExternal(GEntry e) { filter = -1; if (e != null) ShowEntry(e); }

        // the keys on the card: the example sentences are walked like those of a word card
        readonly ExampleWalker walker = new ExampleWalker();
        public bool NextTab(int direction) { return false; }
        public bool HandleExampleKey(Key key) { return shown != null && walker.Handle(key, card); }
        public bool HasExampleSelection { get { return walker.HasSelection; } }
        public void ClearExampleSelection() { walker.Clear(); }

        /// <summary>Search the constructions for a text (from the search of everything).</summary>
        public void SetQuery(string text) { box.Text = text ?? ""; box.CaretIndex = box.Text.Length; box.Focus(); }

        /// <summary>The Chinese switch in Settings was changed: show the open card again.</summary>
        public void Refresh() { if (shown != null) ShowEntry(shown); }

        async void EnsureData()
        {
            if (Grammar.Loaded) { if (list.Items.Count == 0) Populate(); return; }
            status.Text = "Loading…";
            await Grammar.EnsureLoaded();
            Populate();
            if (pendingId > 0) { var e = Grammar.ById(pendingId); pendingId = 0; if (e != null) Select(e); }
        }

        void Populate()
        {
            if (!Grammar.Loaded) return;
            var found = Grammar.Search(box.Text).ToList();
            filling = true;
            list.Items.Clear();
            foreach (var e in found.Take(3000)) list.Items.Add(e);
            filling = false;
            status.Text = found.Count + (found.Count == 1 ? " construction" : " constructions") + (found.Count > 3000 ? " (the first 3000 are shown, type more)" : "");
        }

        /// <summary>Open the card of a construction (also from a word card).</summary>
        public void OpenEntry(int id)
        {
            if (!Grammar.Loaded) { pendingId = id; EnsureData(); return; }
            var e = Grammar.ById(id);
            if (e != null) Select(e);
        }

        /// <summary>When set (the word card uses this view only to make the cards of the grammar dictionaries), a link to another construction calls this instead of
        /// showing it in the view's own pane.</summary>
        public Action<GEntry> Navigate;

        /// <summary>The token of the card that is shown: the rows of a long card are added in the background as long as it does not change.</summary>
        public int Token { get { return showToken; } }

        void Select(GEntry e)
        {
            if (Navigate != null) { Navigate(e); return; }
            if (!list.Items.Contains(e)) { filling = true; box.Text = ""; filling = false; Populate(); }
            filling = true;
            list.SelectedItem = e;
            filling = false;
            list.ScrollIntoView(e);
            filter = -1;
            ShowEntry(e);
        }

        static readonly Regex LeadRe = new Regex(@"^(\d+[a-zA-Z]?)\s+(.*)$");

        /// <summary>"1a Nのあいだ〈空間〉" -> number "1a" and the rest.</summary>
        static void SplitLabel(string label, out string lead, out string rest)
        {
            var m = LeadRe.Match(label ?? "");
            if (m.Success) { lead = m.Groups[1].Value; rest = m.Groups[2].Value; }
            else { lead = ""; rest = label ?? ""; }
        }

        static bool HasContent(GSection s)
        {
            return s.Examples.Count > 0 || !string.IsNullOrWhiteSpace(s.Connection) || !string.IsNullOrWhiteSpace(s.ExplJa) || !string.IsNullOrWhiteSpace(s.ExplEn) || !string.IsNullOrWhiteSpace(s.ExplZh) || !string.IsNullOrWhiteSpace(s.Label);
        }

        // a text that is nothing but references to other constructions ("→【てあげる】")
        static bool IsRefOnly(string text)
        {
            return !string.IsNullOrWhiteSpace(text) && string.IsNullOrWhiteSpace(RefRe.Replace(text, ""));
        }

        internal static UIElement WithFlag(string flagFile, UIElement text)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var flag = Ui.FlagImage(flagFile, 18);
            flag.Margin = new Thickness(0, 4, 8, 0);
            g.Children.Add(flag);
            Grid.SetColumn(text, 1);
            g.Children.Add(text);
            return g;
        }

        static readonly Regex RefRe = Grammar.RefRe;

        /// <summary>The names of the constructions a text refers to (normalised).</summary>
        static HashSet<string> RefNames(string text)
        {
            var set = new HashSet<string>();
            foreach (Match m in RefRe.Matches(text ?? "")) set.Add(Grammar.NormTitle(m.Groups[1].Value));
            return set;
        }

        // a text in which every reference like →【てあげる】 is a link that opens that construction
        UIElement Linked(string text, double size, string brush, System.Windows.FontWeight? weight, Thickness margin, bool jp, bool zhFont = false)
        {
            if (!RefRe.IsMatch(text))
            {
                var plain = Ui.SText(text, size, brush, weight, margin, jp);
                if (zhFont) plain.FontFamily = ZhFont;
                return plain;
            }
            var t = new SelText { FontSize = size, Margin = margin };
            t.SetResourceReference(Control.ForegroundProperty, brush);
            if (weight.HasValue) t.FontWeight = weight.Value;
            if (jp) t.FontFamily = Ui.JpFont;
            if (zhFont) t.FontFamily = ZhFont;
            int pos = 0;
            foreach (Match mt in RefRe.Matches(text))
            {
                if (mt.Index > pos) t.Inlines.Add(new Run(text.Substring(pos, mt.Index - pos)));
                string name = mt.Groups[1].Value;
                var run = new Run(mt.Value) { Cursor = Cursors.Hand, Tag = new Action(() => OpenByName(name)) };
                run.TextDecorations = System.Windows.TextDecorations.Underline;
                run.MouseEnter += (sn, ev) => run.SetResourceReference(TextElement.ForegroundProperty, "Accent");
                run.MouseLeave += (sn, ev) => run.ClearValue(TextElement.ForegroundProperty);
                t.Inlines.Add(run);
                pos = mt.Index + mt.Length;
            }
            if (pos < text.Length) t.Inlines.Add(new Run(text.Substring(pos)));
            return t;
        }

        /// <summary>"Referred to from: ..." - the constructions whose texts point to this one, each a link to its page.</summary>
        UIElement BackLinks(GEntry e)
        {
            var t = new SelText { FontSize = 16, FontFamily = Ui.JpFont, Margin = new Thickness(0) };
            t.SetResourceReference(Control.ForegroundProperty, "FgMuted");
            t.Inlines.Add(new Run("Referred to from:  "));
            bool first = true;
            foreach (var r in e.ReferencedBy)
            {
                if (!first) t.Inlines.Add(new Run("   "));
                first = false;
                var target = r;
                var run = new Run(r.Title) { Cursor = Cursors.Hand, Tag = new Action(() => Select(target)) };
                run.TextDecorations = System.Windows.TextDecorations.Underline;
                run.SetResourceReference(TextElement.ForegroundProperty, "Fg");
                run.MouseEnter += (sn, ev) => run.SetResourceReference(TextElement.ForegroundProperty, "Accent");
                run.MouseLeave += (sn, ev) => run.SetResourceReference(TextElement.ForegroundProperty, "Fg");
                t.Inlines.Add(run);
            }
            return t;
        }

        /// <summary>For the render test: open a construction by its name.</summary>
        public void OpenTitle(string name, string tab = null) { OpenByName(name); }

        void OpenByName(string name)
        {
            var e = Grammar.FindTitle(name);
            if (e != null) Select(e);
        }

        static UIElement Zh(string text, double size, bool muted)
        {
            var t = Ui.SText(text, size, muted ? "FgMuted" : "Fg");
            t.FontFamily = ZhFont;
            return t;
        }

        // ---- the card: like a word card - the title, then ONE card for every dictionary that has the construction (日本語文型辞典 · JP-JP / JP-EN / JP-ZH,
        // 日本語文法辞典【基本編】 · JP-EN), each with its own explanation and its own examples (with ITS translation), a triangle to fold it away and a button for its examples
        // that switches them off; at the end the sentences of the whole dictionary that contain the construction.

        const double HeadwordSize = 22;     // the headword at the top of the card of a dictionary
        int maxExamples = int.MaxValue;     // in the word card only the first examples of every meaning are shown (all of them are in the card of the construction)

        // one meaning of a construction in dictionary li (0 Japanese, 1 English, 2 Chinese): its number, the construction (green), its connection patterns, the
        // explanation in this language and the examples of the meaning
        UIElement SectionRow(GSection s, int li, string key, List<UIElement> exPanels)
        {
            string lead, rest;
            SplitLabel(s.Label, out lead, out rest);
            string expl = Grammar.Expl(s, li) ?? "";
            var row = new Grid { Margin = new Thickness(0, 0, 0, 5) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(lead.Length > 0 ? 24 : 0) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            if (lead.Length > 0) row.Children.Add(Ui.SText(lead, Ui.Body, "FgMuted", System.Windows.FontWeights.SemiBold, new Thickness(0, 2, 0, 0)));
            var stack = new StackPanel();
            Grid.SetColumn(stack, 1);
            row.Children.Add(stack);
            bool refOnly = IsRefOnly(expl);
            bool headIsSameRef = IsRefOnly(rest) && RefNames(rest).Count > 0 && RefNames(rest).IsSubsetOf(RefNames(expl));
            if (refOnly && !headIsSameRef && RefNames(rest).Count > 0 && RefNames(rest).IsSubsetOf(RefNames(expl))) rest = RefRe.Replace(rest, "").Trim();   // "R-てあげる →【てあげる】": the link is said once, under it
            if (!string.IsNullOrWhiteSpace(rest) && !headIsSameRef) stack.Children.Add(Linked(rest, 19, "Accent", System.Windows.FontWeights.SemiBold, new Thickness(0, 0, 0, 0), true));
            if (!string.IsNullOrWhiteSpace(s.Connection)) stack.Children.Add(Linked(s.Connection, 15, "FgMuted", null, new Thickness(0, 0, 0, 0), true));
            if (!string.IsNullOrWhiteSpace(expl))
            {
                if (refOnly) stack.Children.Add(Linked(expl, ExplSize, "Fg", null, new Thickness(0, 0, 0, 2), li == 0));
                else if (li == 0) stack.Children.Add(WordView.TokenText(expl, s.TokJa, ExplSize, "Fg", true, new Thickness(0, 0, 0, 2), null, OpenByName));
                else stack.Children.Add(Linked(expl, ExplSize, "Fg", null, new Thickness(0, 0, 0, 2), false, li == 2));
            }
            // the book numbers the examples of every meaning and its explanation speaks of them ("as in (3) and (4)"): the numbers are shown, and an example
            // that is spoken of is never cut off in the word card
            int spoken = ExampleRef.Matches(expl).Cast<Match>().Select(m => int.Parse(new string(m.Groups[1].Value.Select(c => c >= '０' && c <= '９' ? (char)(c - '０' + '0') : c).ToArray()))).DefaultIfEmpty(0).Max();
            var examples = s.Examples.Where(x => (li == 0 || !string.IsNullOrWhiteSpace(Grammar.Tr(x, li))) ).ToList();
            examples = examples.Where((x, n) => n < maxExamples || x.Ord < spoken).ToList();
            if (examples.Count > 0)
            {
                var exPanel = new StackPanel { Visibility = DictCard.ExamplesOn(key) ? Visibility.Visible : Visibility.Collapsed, Margin = new Thickness(0, 1, 0, 0) };
                foreach (var x in examples)
                {
                    var under = new List<UIElement>();
                    if (li == 1) under.Add(Ui.SText(x.En, Ui.Body, "FgMuted", null, new Thickness(0, 0, 0, 2)));
                    else if (li == 2) under.Add(Zh(x.Zh, 16, true));
                    var number = new TextBlock { Text = "(" + (x.Ord + 1) + ")", FontSize = Ui.Body, TextWrapping = TextWrapping.NoWrap };
                    number.SetResourceReference(TextBlock.ForegroundProperty, "FgMuted");
                    exPanel.Children.Add(WordView.SentenceRow(number, WordView.TokenText(x.Ja, x.Tok, ExplSize, "Fg", true, new Thickness(0), null, null), x.Ja, under));
                }
                stack.Children.Add(exPanel);
                exPanels.Add(exPanel);
            }
            return row;
        }

        static readonly Regex ExampleRef = new Regex(@"[(（]\s*([0-9０-９]{1,2})\s*[)）]");

        // the card of the dictionary li (0..2: the book 日本語文型辞典 in one of its languages)
        UIElement GramDictCard(GEntry e, int li, int my, HashSet<string> seen)
        {
            string key = Grammar.Keys[li];
            var body = new StackPanel();
            var exPanels = new List<UIElement>();
            var secs = e.Sections.Where(x => Grammar.SectionIn(x, li) && HasContent(x)).ToList();
            bool hasExamples = secs.Any(x => x.Examples.Any(q => li == 0 || !string.IsNullOrWhiteSpace(Grammar.Tr(q, li))));
            var card1 = DictCard.Build(key, Grammar.Sources[li] + "  \u00B7  " + Grammar.Pairs[li], Grammar.Names[li], body, exPanels, hasExamples);
            var makers = new List<Func<UIElement>>();
            makers.Add(() => Furi.Headword(Grammar.HeadwordOf(e.Title), HeadwordSize));      // what the entry is about, as in every dictionary
            foreach (var sec in secs) { var ss = sec; makers.Add(() => SectionRow(ss, li, key, exPanels)); }
            AddInBatches(body, makers, my);       // every row is a heavy control (text with furigana): the first ones at once, the rest in the background
            return card1;
        }

        // the card of one of the books of Makino and Tsutsui: the explanation (the meaning, the key sentences with their analysis, the formation, the notes) and its examples
        UIElement Book3Card(GEntry e, int book, int my)
        {
            string key = Grammar.Keys[book];
            var parts = e.Bk3s.Where(x => x.Book == book).ToList();
            var body = new StackPanel();
            var exPanels = new List<UIElement>();
            bool any = parts.Any(bk => BlocksOf(bk, "examples").Count > 0);
            var card3 = DictCard.Build(key, Grammar.Sources[book] + "  ·  " + Grammar.Pairs[book], Grammar.Names[book], body, exPanels, any);
            var makers = new List<Func<UIElement>>();
            bool multi = parts.Count > 1;
            bool first = true;
            foreach (var bk in parts)       // every part with its own examples: it is clear what they belong to
            {
                AddBk3Explanation(makers, bk, multi, first);
                first = false;
                var ex3 = BlocksOf(bk, "examples");
                if (maxExamples < int.MaxValue && ex3.Any(b => b.Kind == "ex")) ex3 = ex3.Where(b => b.Kind == "ex").Take(maxExamples).ToList();
                if (ex3.Count == 0) continue;
                makers.Add(() =>
                {
                    var exPanel = new StackPanel { Visibility = DictCard.ExamplesOn(key) ? Visibility.Visible : Visibility.Collapsed };
                    exPanel.Children.Add(Ui.Text("Examples", Ui.Body, "FgMuted", System.Windows.FontWeights.SemiBold, new Thickness(0, 12, 0, 2), false));
                    foreach (var b in ex3) exPanel.Children.Add(SectionBlock(b));
                    exPanels.Add(exPanel);
                    return exPanel;
                });
            }
            AddInBatches(body, makers, my);
            return card3;
        }

        /// <summary>The cards of the dictionaries that have the construction and are ticked in the filter of the search box (when none of them is, all that have it):
        /// the book 日本語文型辞典 in its three languages and the book 日本語文法辞典【基本編】. They are the same cards in the card of the construction and in the card of a word.</summary>
        public List<UIElement> DictionaryCards(GEntry e, int my, HashSet<string> seen, int examplesPerMeaning)
        {
            maxExamples = examplesPerMeaning;
            var have = Enumerable.Range(0, Grammar.Count).Where(i => e.In[i] && (i < 3 || e.Bk3s.Any(x => x.Book == i))).ToList();
            var show = have.Where(i => Grammar.Wanted(i)).ToList();
            if (show.Count == 0) show = have;
            foreach (var sec in e.Sections) foreach (var x in sec.Examples) seen.Add(Normalize(x.Ja));
            foreach (var bk in e.Bk3s) foreach (var b in BlocksOf(bk, "examples").Where(b => b.Kind == "ex").SelectMany(x => new[] { x }.Concat(x.Variants))) seen.Add(Normalize(b.Ja));
            var cards = new List<UIElement>();
            foreach (int i in show) cards.Add(i < 3 ? GramDictCard(e, i, my, seen) : Book3Card(e, i, my));
            return cards;
        }

        void ShowEntry(GEntry e)
        {
            shown = e;
            int my = ++showToken;
            walker.Clear();
            card.Children.Clear();

            var head = Ui.SText(e.Title, 34, "Fg", null, new Thickness(0), true);
            var keep = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(8, 0, 0, 0) };
            foreach (var button in SaveButtons.Make(() => Store.EntryOf(e))) keep.Children.Add(button);
            head.Inlines.Add(new InlineUIContainer(keep) { BaselineAlignment = BaselineAlignment.Center });     // right after the title
            card.Children.Add(Ui.Card(head));

            var seen = new HashSet<string>();
            foreach (var c in DictionaryCards(e, my, seen, int.MaxValue)) card.Children.Add(c);

            if (e.ReferencedBy.Count > 0) card.Children.Add(Ui.Card(BackLinks(e)));

            // and last of all: the sentences of the whole dictionary
            LoadDictionarySentences(e, seen, my);
            scroll.ScrollToTop();
        }

        // adds the rows a few at a time: the window stays responsive while a long card is built
        void AddInBatches(Panel host, List<Func<UIElement>> makers, int my)
        {
            int i = 0;
            Action step = null;
            step = () =>
            {
                if (my != showToken) return;               // another construction was chosen meanwhile
                int end = WordView.TestSync ? makers.Count : Math.Min(makers.Count, i + 4);
                for (; i < end; i++) host.Children.Add(makers[i]());
                if (i < makers.Count) Dispatcher.BeginInvoke(step, DispatcherPriority.Background);
            };
            step();
        }

        static string Normalize(string s)
        {
            return new string((s ?? "").Where(c => char.IsLetterOrDigit(c)).ToArray());
        }

        // the fixed parts of a construction with gaps: あとは…だけ -> あとは, だけ; placeholders (N, V) and optional parts in brackets are not parts
        static string[] PatternParts(string title)
        {
            string t = Regex.Replace(title ?? "", @"[\(（][^\)）]*[\)）]", "");
            t = Regex.Replace(t, "[A-Za-zＡ-Ｚａ-ｚ]+", "…");
            return Regex.Split(t, @"[…⋯〜～~\.．・／/\s]+").Where(x => x.Length > 0).ToArray();
        }

        // sentences of the whole dictionary that contain the construction: those of the word (found by the engine) and those that contain the parts of the
        // construction in this order (for constructions with gaps and for everything that is not a word of its own), added under the book's examples
        async void LoadDictionarySentences(GEntry e, HashSet<string> seen, int my)
        {
            string key = e.Key;
            var parts = PatternParts(e.Title);
            List<Sentence> found = null;
            try
            {
                found = await System.Threading.Tasks.Task.Run(() =>
                {
                    var res = new List<Sentence>();
                    bool gaps = parts.Length > 1;
                    if (!gaps && key.Length >= 2)
                    {
                        var r = Engine.Search(key, 20);
                        var tag = r.Exact.FirstOrDefault();
                        var w = tag == null ? null : Engine.LoadWord(tag);
                        if (w != null) res.AddRange(Engine.MoreSentences(w, 60));
                    }
                    if (res.Count < 25 && parts.Sum(x => x.Length) >= 2 && (gaps || parts[0].Length >= 2))
                        res.AddRange(Db.SentencesWith(parts, 80));
                    return res;
                });
            }
            catch (Exception ex) { App.Log(ex); }
            if (my != showToken || found == null || found.Count == 0) return;
            var list2 = found.Where(s => !seen.Contains(Normalize(s.MainText))).GroupBy(s => Normalize(s.MainText)).Select(g => g.First()).Take(25).ToList();   // the book's copy wins, and every sentence only once
            if (list2.Count == 0) return;
            var st = new StackPanel();
            st.Children.Add(Ui.Title("From the dictionary: " + list2.Count + (found.Count > list2.Count ? "+" : "")));
            st.Children.Add(Ui.SText("Sentences of the dictionary that contain " + e.Title + ". They are found automatically and are not tied to one meaning.", Ui.Body, "FgFaint", null, new Thickness(0, 0, 0, 6)));
            card.Children.Add(Ui.Card(st));
            AddInBatches(st, list2.Select(x => (Func<UIElement>)(() => WordView.SentenceBlock(x))).ToList(), my);
        }
    }
}
