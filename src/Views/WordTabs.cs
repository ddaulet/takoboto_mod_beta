using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using DbLanguage = TakobotoNeo.Language;

namespace TakobotoNeo
{
    /// <summary>The tabs of the word card that are modelled on Pleco: DICT (one section per language dictionary), WORDS, CHARS, STROKES.
    /// (SENTS is <see cref="BuildSentences"/>, FORMS is <see cref="BuildForms"/>.)</summary>
    public partial class WordView
    {
        // ---- DICT -------------------------------------------------------------------------------------------------------------
        // The writing, the reading, then ONE section for every language dictionary (JP-EN, JP-DE, JP-FR, JP-RU): its meanings as plain
        // text, "1" + the glosses separated by commas, "2" in the next line ... Only the languages chosen in Settings take room.
        // A section can be folded away (the triangle) and its example sentences can be switched on and off (the button next to it).
        const int ExamplesPerDictionary = 5;

        // The dictionaries are separate files (see Data\Dict.cs): the card asks each wanted one what it says about the word.
        UIElement BuildDict(Word w)
        {
            var panel = new StackPanel();
            panel.Children.Add(BuildHeader(w));
            bool first = true;
            foreach (var wd in w.Dicts)
            {
                panel.Children.Add(DictionaryCard(wd, first));
                first = false;
            }
            var grammar = new StackPanel();        // the grammar dictionaries (when the word is a construction of the books) follow the word dictionaries
            panel.Children.Add(grammar);
            FillGrammarDictionaries(w, grammar);
            return panel;
        }

        UIElement DictionaryCard(WordDictionary wd, bool showInfos)
        {
            string code = wd.Dict.Code;
            bool examplesOn = DictCard.ExamplesOn(code);

            // the meanings: "1" and the glosses as one text, separated by commas; with one meaning only, no number
            var body = new StackPanel();
            bool numbered = wd.Senses.Count > 1;
            int n = 0;
            foreach (var sense in wd.Senses)
            {
                n++;
                var row = new Grid { Margin = new Thickness(0, 0, 0, 1) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(numbered ? 18 : 0) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                if (numbered) row.Children.Add(Ui.Text(n.ToString(), 16, "FgMuted", FontWeights.SemiBold, new Thickness(0, 1, 0, 0)));
                var text = new SelText { FontSize = 16 };
                text.SetResourceReference(Control.ForegroundProperty, "Fg");
                if (showInfos && sense.HasInfos)   // the kind of word (noun, transitive verb ...): said once, in the first dictionary
                {
                    text.Inlines.Add(Ui.Run(string.Join(", ", sense.Infos.Select(i => i.Text)), "FgFaint", Ui.Body));
                    text.Inlines.Add(new LineBreak());
                }
                for (int i = 0; i < sense.Parts.Count; i++)
                {
                    if (i > 0) text.Inlines.Add(Ui.Run(", ", "FgMuted"));
                    text.Inlines.Add(Ui.Run(sense.Parts[i].Text, sense.Parts[i].IsPrimary ? "Fg" : "FgMuted"));
                }
                Grid.SetColumn(text, 1);
                row.Children.Add(text);
                body.Children.Add(row);
            }

            // the example sentences of THIS dictionary (with its translation); the first two at once, the rest in the background
            var exPanel = new StackPanel { Visibility = examplesOn ? Visibility.Visible : Visibility.Collapsed };
            var seen = new HashSet<string>();
            var shown = new List<KeyValuePair<Sentence, SentenceTranslation>>();
            foreach (var s in wd.Recommended)
            {
                if (shown.Count >= ExamplesPerDictionary) break;
                var tr = s.Translations.FirstOrDefault(t => !string.IsNullOrWhiteSpace(t.Text));
                if (tr == null || !seen.Add(Grammar.SentenceKey(s.MainText))) continue;
                shown.Add(new KeyValuePair<Sentence, SentenceTranslation>(s, tr));
            }
            var exMakers = new List<Func<UIElement>>();
            foreach (var pair in shown)
            {
                var s = pair.Key; var tr = pair.Value;
                exMakers.Add(() =>
                {
                    var line = new StackPanel();
                    var jaEl = SentenceText(s, own);
                    string spoken = s.MainText;
                    if (!AppendSpeaker(jaEl, () => spoken))
                    {
                        var jaRow = new Grid();
                        jaRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                        jaRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                        jaRow.Children.Add(jaEl);
                        var say = Ui.SpeakButton(() => spoken, 26);
                        say.VerticalAlignment = VerticalAlignment.Top;
                        say.Margin = new Thickness(4, -1, 0, 0);
                        Grid.SetColumn(say, 1);
                        jaRow.Children.Add(say);
                        jaEl = jaRow;
                    }
                    line.Children.Add(jaEl);
                    line.Children.Add(Ui.SText(tr.Text, Ui.Body, "FgMuted", null, new Thickness(0, -3, 0, 0)));      // right under the Japanese
                    var bar = new Border { BorderThickness = new Thickness(2, 0, 0, 0), Padding = new Thickness(6, 0, 0, 0), Margin = new Thickness(0, 2, 0, 0), Child = line };
                    bar.SetResourceReference(Border.BorderBrushProperty, "Accent");
                    ExampleNav.MarkExample(bar, spoken);
                    return bar;
                });
            }
            AddBatched(exPanel, exMakers, 2);
            bool hasExamples = exMakers.Count > 0;
            if (hasExamples) body.Children.Add(exPanel);
            // the frame: the name of the dictionary at the right with the triangle, the button of the examples (the same for the grammar dictionaries)
            return DictCard.Build(code, wd.Dict.Source + "  ·  " + code, wd.Dict.Name, body, new List<UIElement> { exPanel }, hasExamples);
        }

        // ---- SENTS: the example sentences, one section for each dictionary (each with ITS translation) -------------------------------------
        // The recommended ones are shown at once, the others are looked up in the background and added as you scroll down, PhraseBatch at a time, so
        // that a word with hundreds of sentences does not freeze the window. The examples of the grammar books that contain the word come first.
        const int PhraseBatch = 25;

        UIElement BuildSentences(Word w)
        {
            var panel = new StackPanel();
            var bookHost = new StackPanel();
            panel.Children.Add(bookHost);
            int sections = 0;
            foreach (var wd in w.Dicts)
            {
                var section = SentenceSection(w, wd);
                if (section != null) { panel.Children.Add(section); sections++; }
            }
            if (sections == 0) panel.Children.Add(Ui.Card(Ui.Text("No example sentences for this word - the dictionaries have none.", 14, "FgMuted")));
            LoadBookExamples(w, bookHost);
            return panel;
        }

        async void LoadBookExamples(Word w, StackPanel host)
        {
            if (!Grammar.Available) return;
            int my = token;
            try { await Grammar.EnsureLoaded(); } catch (Exception ex) { App.Log(ex); return; }
            if (my != token) return;
            var book = Grammar.ExamplesFor(Grammar.SpellingsOf(w));
            if (book.Count == 0) return;
            var stack = new StackPanel();
            stack.Children.Add(Ui.Title("Grammar books: " + book.Count + (book.Count == 1 ? " example" : " examples")));
            foreach (var x in book) stack.Children.Add(BookSentenceBlock(x));
            host.Children.Add(Ui.Card(stack));
        }

        UIElement SentenceSection(Word w, WordDictionary wd)
        {
            var d = wd.Dict;
            int total = d.SentenceCountOf(w.WordId);
            if (total == 0) return null;
            var stack = new StackPanel();
            var title = Ui.Text("", 15, "Accent", FontWeights.SemiBold, new Thickness(0, 0, 0, 5));
            title.Inlines.Add(new Run(d.Code));
            title.Inlines.Add(Ui.Run("  \u00B7  " + d.Name + ": " + total + (total == 1 ? " sentence" : " sentences") + (total >= Engine.SentenceCap ? "+" : ""), "FgMuted", 13.5));
            stack.Children.Add(title);

            var recommended = new List<Sentence>();
            var seen0 = new HashSet<string>();
            foreach (var rs in wd.Recommended)
                if (seen0.Add(Grammar.SentenceKey(rs.MainText))) recommended.Add(rs);
            var recHost = new StackPanel();
            stack.Children.Add(recHost);
            AddBatched(recHost, recommended.Select(rs => (Func<UIElement>)(() => SentenceBlock(rs, own))).ToList(), 3);   // the first ones at once, the rest in the background

            var moreHost = new StackPanel();
            var status = Ui.Text("Looking for example sentences…", 13, "FgMuted", null, new Thickness(0, 6, 0, 0));
            stack.Children.Add(moreHost);
            stack.Children.Add(status);

            int my = token;
            var pending = new List<Sentence>();
            int next = 0;
            bool loaded = false;
            ScrollChangedEventHandler onScroll = null;
            Action fill = null;

            // is the end of the list within ~700 px of the visible area?
            Func<bool> nearEnd = () =>
            {
                if (!moreHost.IsVisible || scroll.ViewportHeight <= 0) return false;
                try { return moreHost.TransformToAncestor(scroll).Transform(new Point(0, moreHost.ActualHeight)).Y < scroll.ViewportHeight + 700; }
                catch (InvalidOperationException) { return false; }
            };

            fill = () =>
            {
                if (my != token) { scroll.ScrollChanged -= onScroll; return; }
                if (!loaded) return;
                while (next < pending.Count && nearEnd())
                {
                    for (int i = 0; i < PhraseBatch && next < pending.Count; i++) moreHost.Children.Add(SentenceBlock(pending[next++], own));
                    moreHost.UpdateLayout();
                }
                if (next >= pending.Count) status.Visibility = Visibility.Collapsed;
                else { status.Visibility = Visibility.Visible; status.Text = "Showing " + (recommended.Count + next) + " of " + (recommended.Count + pending.Count) + " sentences - the rest loads as you scroll"; }
            };
            onScroll = (s, e) => fill();
            scroll.ScrollChanged += onScroll;
            moreHost.IsVisibleChanged += (s, e) => { if (moreHost.IsVisible) Dispatcher.BeginInvoke(fill, System.Windows.Threading.DispatcherPriority.Loaded); };

            Func<Task> load = async () =>
            {
                List<Sentence> found = null;
                try { found = TestSync ? Engine.MoreSentences(d, w) : await Task.Run(() => Engine.MoreSentences(d, w)); } catch (Exception ex) { App.Log(ex); }
                if (my != token) return;
                var seenKeys = new HashSet<string>(recommended.Select(r => Grammar.SentenceKey(r.MainText)));
                foreach (var x in found ?? new List<Sentence>())
                {
                    string k = Grammar.SentenceKey(x.MainText);
                    if (k.Length > 0 && seenKeys.Add(k)) pending.Add(x);      // the same sentence (even with other punctuation) only once
                }
                loaded = true;
                fill();
            };
            var ignore = load();   // runs in the background; errors are logged inside
            return Ui.Card(stack);
        }

        // ---- WORDS: the words this word is made of, then the words that contain it ------------------------------------------------
        const int WordsCap = 300;

        /// <summary>The text the Words tab looks for: the main kanji writing; a word without kanji is looked up by its kana.</summary>
        static string SearchKey(Word w)
        {
            var parts = (w.MainEntries ?? new List<WordPart>()).ToList();
            var p = parts.Where(x => x.EntryType == EntryType.Kanji).OrderBy(x => x.IsPrimary ? 0 : 1).FirstOrDefault() ?? parts.FirstOrDefault();
            return p != null ? p.Text : null;
        }

        UIElement BuildWordsTab(Word w)
        {
            string key = SearchKey(w);
            var stack = new StackPanel();
            var title = Ui.Title("Words containing " + key);
            title.FontFamily = Ui.JpFont;
            stack.Children.Add(title);
            var list = new StackPanel();
            var status = Ui.Text("Looking for words…", 13, "FgMuted", null, new Thickness(0, 4, 0, 0));
            stack.Children.Add(list);
            stack.Children.Add(status);
            var pieces = new StackPanel();
            var piecesTitle = Ui.Title("Words in " + key);
            piecesTitle.FontFamily = Ui.JpFont;
            pieces.Children.Add(piecesTitle);
            var piecesCard = Ui.Card(pieces);
            piecesCard.Visibility = Visibility.Collapsed;      // shown when the word is made of other words
            var cards = new StackPanel();
            cards.Children.Add(piecesCard);
            cards.Children.Add(Ui.Card(stack));

            int my = token;
            Func<Task> load = async () =>
            {
                List<WordTag> parts = null;
                try { parts = TestSync ? Engine.WordPieces(key, w.WordId, WordsCap) : await Task.Run(() => Engine.WordPieces(key, w.WordId, WordsCap)); }
                catch (Exception ex) { App.Log(ex); }
                if (my != token) return;
                if (parts != null && parts.Count > 0)
                {
                    foreach (var t in parts)
                    {
                        if (pieces.Children.Count > 1) pieces.Children.Add(Hairline());
                        pieces.Children.Add(WordRow(t));
                    }
                    piecesTitle.Text = "Words in " + key + ": " + parts.Count;
                    piecesCard.Visibility = Visibility.Visible;
                }
                List<WordTag> found = null;
                try { found = TestSync ? Engine.WordsContaining(key, w.WordId, WordsCap) : await Task.Run(() => Engine.WordsContaining(key, w.WordId, WordsCap)); }
                catch (Exception ex) { App.Log(ex); }
                if (my != token) return;
                if (found == null) { status.Text = "The words could not be looked up."; return; }
                foreach (var t in found)
                {
                    if (list.Children.Count > 0) list.Children.Add(Hairline());
                    list.Children.Add(WordRow(t));
                }
                bool capped = found.Count >= WordsCap;
                title.Text = "Words containing " + key + ": " + found.Count + (capped ? "+" : "");
                status.Text = found.Count == 0 ? "No other word contains this one." : capped ? "The first " + WordsCap + " are shown." : "";
                status.Visibility = status.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
            };
            var ignore = load();
            return cards;
        }

        /// <summary>A word of the list: like a row of the search results (the text that was looked for is marked); a click opens its card.</summary>
        internal static UIElement WordRow(WordTag tag)
        {
            var item = WordItem.From(tag);
            var content = new ContentControl { Content = item, ContentTemplate = (DataTemplate)Application.Current.FindResource("WordItemTemplate"), IsTabStop = false };
            content.SetResourceReference(Control.ForegroundProperty, "Fg");   // the rows of the result list get their text colour from the list; here nothing does
            var row = new Border { Padding = new Thickness(6, 6, 6, 6), CornerRadius = new CornerRadius(6), Cursor = Cursors.Hand, Background = Brushes.Transparent, Child = content };
            row.MouseEnter += (s, e) => row.SetResourceReference(Border.BackgroundProperty, "HoverBg");
            row.MouseLeave += (s, e) => row.Background = Brushes.Transparent;
            row.MouseLeftButtonUp += (s, e) => MainWindow.Instance.OpenWord(tag, item.Main);
            AutomationProperties.SetName(row, item.ToString());
            return row;
        }

        // ---- CHARS: the kanji of the word, each with its own entry ---------------------------------------------------------------------
        UIElement BuildChars(Word w)
        {
            var stack = new StackPanel();
            for (int i = 0; i < w.Kanjis.Count; i++)
            {
                var k = w.Kanjis[i];
                if (i > 0) stack.Children.Add(Hairline());
                var block = new Grid { Margin = new Thickness(0, 8, 0, 8), Opacity = k.Opacity };
                block.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(86) });
                block.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

                var big = Ui.SText(k.Kanji, 54, "Fg", null, new Thickness(0, -6, 0, 0), true);
                big.VerticalAlignment = VerticalAlignment.Top;
                block.Children.Add(big);

                var info = new StackPanel();
                var line = new SelText { FontFamily = Ui.JpFont, FontSize = 17 };
                if (k.HasOnReading) { line.Inlines.Add(Ui.Run("ON: ", "FgFaint")); line.Inlines.Add(Ui.Run(k.OnReading, "Fg")); }
                if (k.HasOnReading && k.HasKunReading) line.Inlines.Add(new Run("   "));
                if (k.HasKunReading) { line.Inlines.Add(Ui.Run("KUN: ", "FgFaint")); line.Inlines.Add(Ui.Run(k.KunReading, "Fg")); }
                if (line.Inlines.Count > 0) info.Children.Add(line);
                string meanings = string.Join(", ", Langs.Pick(k.Meanings, m => m.Language).Select(m => m.Text));   // the languages the user wants
                if (meanings.Length > 0) info.Children.Add(Ui.SText(meanings, 15, "Fg", null, new Thickness(0, 4, 0, 0)));
                var more = new Button { Style = (Style)FindResource("LinkButton"), Content = "Words with " + k.Kanji, HorizontalAlignment = HorizontalAlignment.Left, FontSize = 14, Margin = new Thickness(0, 6, 0, 0) };
                string kanjiChar = k.Kanji;
                more.Click += (s, e) => MainWindow.Instance.OpenSearch(kanjiChar);
                info.Children.Add(more);
                Grid.SetColumn(info, 1);
                block.Children.Add(info);
                stack.Children.Add(block);
            }
            return Ui.Card(stack);
        }

        // ---- STROKES: how the kanji of the word are written -----------------------------------------------------------------------------
        UIElement BuildStrokes(Word w)
        {
            var panel = new StackPanel();
            foreach (var k in w.Kanjis)
            {
                if (k.KanjiStrokes == null || k.KanjiStrokes.Count == 0) continue;
                var stack = new StackPanel { Opacity = k.Opacity };
                var head = new SelText { FontFamily = Ui.JpFont };
                head.Inlines.Add(Ui.Run(k.Kanji, "Fg", 30));
                head.Inlines.Add(Ui.Run("   " + k.KanjiStrokes.Count + (k.KanjiStrokes.Count == 1 ? " stroke" : " strokes"), "FgMuted", 14));
                stack.Children.Add(head);
                var steps = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
                foreach (var step in k.KanjiStrokes) steps.Children.Add(StrokeStep(step));
                stack.Children.Add(steps);
                panel.Children.Add(Ui.Card(stack));
            }
            return panel;
        }
    }
}
