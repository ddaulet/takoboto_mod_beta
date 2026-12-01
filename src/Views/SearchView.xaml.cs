using System.Collections.Generic;
using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace TakobotoNeo
{
    public partial class SearchView : UserControl, ITypingPage
    {
        const int FirstLimit = 100;    // partial matches asked from the engine at first (fast)
        const int MaxLimit = 5000;     // ... and at most, while the user keeps scrolling

        readonly ObservableCollection<WordItem> items = new ObservableCollection<WordItem>();
        readonly DispatcherTimer debounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(140) };
        int generation;
        bool auto;               // true while the code (not the user) selects a row
        int limit = FirstLimit;
        string currentQuery = "";
        bool truncated, loadingMore;
        // back / forward: every card that was shown is a place (the query of the list + the word); a place made by typing is replaced
        // by the next letter, a place made by a click (list, word in a sentence, random word) stays
        bool restoring;          // a back / forward is bringing a place back: it is not a new place
        int pendingSelectId;     // select this word once the next search has filled the list (see OpenWord)

        // ---- the five input modes under the search box ------------------------------------------------------------
        // No mode is on at first: the search box is typed into with the keyboard as it is. A click on a mode button switches
        // it on (its panel appears), a click on the same button again switches it off.
        enum Mode { None, Keyboard, Radicals, Handwriting }
        InputKeyboard keyboard;
        RadicalPicker picker;
        HandwritingPanel writing;
        Mode mode = Mode.None;
        int lastModeTick;

        PaneSwitch pane;         // on a narrow window the list and the card take turns

        /// <summary>The card that is shown - of a word or of a construction (null when nothing or only the list is shown).</summary>
        public IKeyCard ActiveCard
        {
            get
            {
                if (grammarPane != null && grammarPane.Visibility == Visibility.Visible && grammarPane.IsVisible) return gv;      // a construction of a grammar book
                return Detail.IsVisible && Detail.Current != null ? Detail : null;
            }
        }

        /// <summary>Is this the search box (Tab goes to the tabs of the card even when the box has the focus)?</summary>
        public bool OwnsFocus(IInputElement f) { return ReferenceEquals(f, Box); }

        /// <summary>Up / Down: the next / previous entry of the results (from anywhere: the box, the card ...).</summary>
        public void MoveSelection(int direction)
        {
            if (items.Count == 0) return;
            int next = Math.Min(items.Count - 1, Math.Max(0, List.SelectedIndex + direction));
            List.SelectedIndex = next;
            List.ScrollIntoView(items[next]);
        }
        public void TestDetail() { pane.ShowDetail(); }

        public SearchView()
        {
            InitializeComponent();
            pane = new PaneSwitch(PaneRoot, LeftPane, SplitBar, RightPane, "Results");
            DictBtn.Content = Icons.Make(Icons.Filter, 19, null);
            RandomBtn.Content = Icons.MakeDice(22);
            gv = new GrammarView();                       // grammar is a dictionary like the others: its cards are shown here
            grammarPane = gv.DetachCardPane();
            grammarPane.Visibility = Visibility.Collapsed;
            DetailGrid.Children.Add(grammarPane);
            PaintMode();
            keyboard = new InputKeyboard { Layout = Store.Settings.InputLayout };
            keyboard.TextTyped += t => InsertRaw(t);
            keyboard.BackspaceTyped += () => BackspaceKey();
            keyboard.Modify += kind => ModifyLast(kind);
            keyboard.LayoutChanged += () => { Store.Settings.InputLayout = keyboard.Layout; Store.SaveSettings(); };
            PanelHost.Content = keyboard;
            picker = new RadicalPicker();
            picker.KanjiChosen += k => InsertCandidate(k);   // a click on a kanji puts it into the search box (selected)
            picker.DoneRequested += () => CloseModes();
            RadicalHost.Child = picker;
            writing = new HandwritingPanel();
            writing.KanjiChosen += k => InsertCandidate(k);   // a click on a candidate puts it into the search box (selected)
            writing.DoneRequested += () => CloseModes();
            HandwritingHost.Child = writing;
            Box.IsInactiveSelectionHighlightEnabled = true;   // the chosen candidate stays visibly selected while the focus is on the pad
            Box.PreviewMouseDown += (s, e) => candLength = 0;   // a click into the box ends the replacing: the next candidate is added after
            List.ItemsSource = items;
            List.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler(List_ScrollChanged));
            debounce.Tick += (s, e) => { debounce.Stop(); RunSearch(); };
            BuildAlphaBar();
            Loaded += (s2, e2) =>
            {
                WordIndex.EnsureLoaded();   // in the background: the index is only shown when a kana of the strip is clicked
                if (Box.Text.Trim().Length == 0 && items.Count == 0 && !indexOpen) ShowHome();
            };
        }

        // ---- what the ticked dictionaries give (the filter button): words, constructions of the grammar books, or nothing -------
        const string NothingTicked = "No dictionary is ticked (the filter button of the search box)";

        static bool WordsTicked { get { return Db.Scope.Count > 0; } }
        static bool GrammarTicked { get { return Grammar.Available && Grammar.Present().Any(Grammar.Wanted); } }
        static List<GEntry> TickedConstructions() { return Grammar.Entries.Where(Grammar.Shown).ToList(); }
        static int GrammarLimit { get { return WordsTicked ? 12 : 2000; } }      // beside the words only the best constructions, alone all of them

        // ---- the button of the side panel (MainWindow) and the random word, beside the search box -------------------------------
        public void SetPanelHidden(bool menuButton, bool randomButton)
        {
            PanelBtn.Visibility = menuButton ? Visibility.Visible : Visibility.Collapsed;
            RandomBtn.Visibility = randomButton ? Visibility.Visible : Visibility.Collapsed;
        }
        void PanelBtn_Click(object sender, RoutedEventArgs e) { MainWindow.Instance.ToggleMenu(); }
        void RandomBtn_Click(object sender, RoutedEventArgs e) { OpenRandom(); }

        /// <summary>For the render test: the page with the empty box, made at once (without the background tasks).</summary>
        public void TestHome()
        {
            string q = Store.Settings.LastQuery ?? "";
            if (!ReferenceEquals(List.ItemsSource, items)) List.ItemsSource = items;
            Detail.Clear();
            AlphaBar.Visibility = Visibility.Visible;
            var r = Engine.Search(q, FirstLimit, 0, true);
            if (Grammar.Available) { Grammar.EnsureLoaded().Wait(); grammarFound = Grammar.Find(q, 0, GrammarLimit); }
            currentQuery = q;
            FillItems(r.Exact.Concat(r.Partial).ToList(), r.Exact.Count, grammarFound, q);
            if (!WordsTicked && !GrammarTicked) NothingFound.Text = NothingTicked;
            NothingFound.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            UpdateStatus();
        }

        // ---- the three modes of the search (the button at the right of the box): the same text gives different results ----------------------------------------------
        // Japanese (日): the Japanese side - writings, readings, romaji, conjugated forms; Translation (E): the words whose translation is the text (a word list of the
        // translations); Full text (E in a frame): the text anywhere inside the meanings, the match is marked green.
        void PaintMode()
        {
            int m = Math.Max(0, Math.Min(2, Store.Settings.SearchMode));
            var t = new TextBlock { Text = m == 0 ? "\u65e5" : "E", FontSize = 16, FontWeight = FontWeights.Bold, FontFamily = new FontFamily("Segoe UI, Yu Gothic UI, Meiryo UI"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var b = new Border { Width = 30, Height = 30, CornerRadius = new CornerRadius(7), BorderThickness = new Thickness(2), Child = t };
            b.SetResourceReference(Border.BorderBrushProperty, "Fg");
            if (m == 2) { b.Background = Brushes.Transparent; t.SetResourceReference(TextBlock.ForegroundProperty, "Fg"); }
            else { b.SetResourceReference(Border.BackgroundProperty, "Fg"); t.SetResourceReference(TextBlock.ForegroundProperty, "PageBg"); }
            ModeBtn.Content = b;
            string[] tips = { "Japanese: kanji, kana or romaji (click for the translations)", "Translation: the words that are translated like this (click for the full text)", "Full text: the text anywhere inside the meanings (click for Japanese)" };
            ModeBtn.ToolTip = tips[m];
            Placeholder.Text = m == 0 ? "Search Japanese: kanji, kana or romaji\u2026" : m == 1 ? "Search by the translation\u2026" : "Search inside the meanings\u2026";
        }

        void ModeBtn_Click(object sender, RoutedEventArgs e)
        {
            Store.Settings.SearchMode = (Store.Settings.SearchMode + 1) % 3;
            Store.SaveSettings();
            PaintMode();
            if (Box.Text.Trim().Length > 0) RunSearch();
            Box.Focus();
        }

        // ---- the dictionaries to search in (the filter button): the word dictionaries (one per language) and the grammar books ------------------------------------------
        void DictBtn_Click(object sender, RoutedEventArgs e)
        {
            var panel = new StackPanel { Margin = new Thickness(14, 10, 14, 10) };
            panel.Children.Add(Ui.Text("Dictionaries", Ui.Body, "FgMuted", FontWeights.SemiBold, new Thickness(0, 0, 0, 6)));
            Action changed = () =>
            {
                Store.SaveSettings();
                WordIndex.Reset();
                MainWindow.Instance.RefreshGrammar();
                MainWindow.Instance.RefreshSearch();
                MainWindow.Instance.RefreshCard();
            };
            var boxes = new List<CheckBox>();
            var setters = new List<Action<bool>>();
            var every = new CheckBox { Content = "All dictionaries", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 3, 0, 8) };
            every.Click += (s2, e2) =>
            {
                bool on = boxes.Any(b => b.IsChecked != true);       // not everything is ticked: tick all; else untick all
                for (int i = 0; i < boxes.Count; i++) { boxes[i].IsChecked = on; setters[i](on); }
                every.IsChecked = on;
                changed();
            };
            panel.Children.Add(every);
            Func<string, bool, Action<bool>, CheckBox> add = (text, on, set) =>
            {
                var cb = new CheckBox { Content = text, Margin = new Thickness(0, 3, 0, 3), IsChecked = on };
                cb.Click += (s2, e2) => { set(cb.IsChecked == true); every.IsChecked = boxes.All(b => b.IsChecked == true); changed(); };
                boxes.Add(cb); setters.Add(set);
                panel.Children.Add(cb);
                return cb;
            };
            var st = Store.Settings;
            foreach (var d in Db.Dicts)
            {
                var lang = d.Language;
                add(d.Source + "  \u00B7  " + d.Code, Langs.Wanted(lang), v =>
                {
                    switch (lang) { case TakobotoNeo.Language.German: st.German = v; break; case TakobotoNeo.Language.French: st.French = v; break; case TakobotoNeo.Language.Russian: st.Russian = v; break; default: st.English = v; break; }
                });
            }
            if (Grammar.Available)
            {
                // the grammar dictionaries are on the same list as the others: the book \u65e5\u672c\u8a9e\u6587\u578b\u8f9e\u5178 in its three languages (JP-JP, JP-EN, JP-ZH) and the English book \u65e5\u672c\u8a9e\u57fa\u672c\u6587\u6cd5\u8f9e\u5178
                foreach (int i in Grammar.Present())
                {
                    int k = i;
                    add(Grammar.Sources[k] + "  \u00b7  " + Grammar.Pairs[k], Grammar.Wanted(k), v => st.HiddenGrammar = Langs.Put(st.HiddenGrammar, Grammar.Keys[k], !v));
                }
            }
            every.IsChecked = boxes.All(b => b.IsChecked == true);
            var border = new Border { CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1), MinWidth = 240, Margin = new Thickness(10), Child = panel,
                                      Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 16, ShadowDepth = 3, Opacity = 0.35, Color = Colors.Black } };
            border.SetResourceReference(Border.BackgroundProperty, "SurfaceBg");
            border.SetResourceReference(Border.BorderBrushProperty, "Line");
            System.Windows.Documents.TextElement.SetFontFamily(border, new FontFamily("Segoe UI, Yu Gothic UI, Meiryo UI"));
            System.Windows.Documents.TextElement.SetFontSize(border, Ui.Body);
            new System.Windows.Controls.Primitives.Popup { PlacementTarget = DictBtn, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom, StaysOpen = false, AllowsTransparency = true, Child = border, IsOpen = true };
        }

        // ---- grammar in the search -----------------------------------------------------------------------------------------------------
        GrammarView gv;
        UIElement grammarPane;
        int pendingGrammarId;
        List<GEntry> grammarFound = new List<GEntry>();

        void ShowGrammar(GEntry e) { Detail.Visibility = Visibility.Collapsed; grammarPane.Visibility = Visibility.Visible; gv.ShowEntryExternal(e); }

        void HideGrammar() { grammarPane.Visibility = Visibility.Collapsed; Detail.Visibility = Visibility.Visible; }

        public void RefreshGrammar() { gv.Refresh(); }

        /// <summary>Open the card of a construction (from a word card, a sentence, a link).</summary>
        public async void OpenGrammarEntry(int id)
        {
            try { await Grammar.EnsureLoaded(); } catch (Exception ex) { App.Log(ex); return; }
            var e = Grammar.ById(id);
            if (e == null) return;
            Store.Settings.SearchMode = 0; PaintMode();   // the construction is found by its headword
            pendingGrammarId = e.Id;
            SetQuery(e.Title);
        }

        public void OpenGrammarTitle(string name, string tab = null)
        {
            if (tab != null) { Grammar.EnsureLoaded().Wait(); pane.ShowDetail(); Detail.Visibility = Visibility.Collapsed; grammarPane.Visibility = Visibility.Visible; gv.OpenTitle(name, tab); return; }   // the render test
            var e = Grammar.Loaded ? Grammar.FindTitle(name) : null;
            if (e != null) OpenGrammarEntry(e.Id); else { var ignore = LoadThenOpen(name); }
        }

        async Task LoadThenOpen(string name)
        {
            try { await Grammar.EnsureLoaded(); } catch (Exception ex) { App.Log(ex); return; }
            var e = Grammar.FindTitle(name);
            if (e != null) OpenGrammarEntry(e.Id);
        }

        /// <summary>The result rows: the exact word matches, then the constructions that match, then the other words.</summary>
        void FillItems(List<WordTag> all, int exactCount, List<GEntry> grammar, string mark)
        {
            items.Clear();
            var words = all.Select(t => WordItem.From(t)).ToList();
            // a construction that is about one of the words found is not a row of its own: its cards are in the card of that word
            // (the one the user asked for by a link is kept)
            var rows = grammar.Where(g => g.Id == pendingGrammarId || !words.Any(w => w.Tag != null && Grammar.IsAbout(g, w.Tag.JapaneseParts))).ToList();
            for (int i = 0; i < words.Count; i++)
            {
                if (i == exactCount) foreach (var g in rows) items.Add(WordItem.ForGrammar(g, mark, true));
                items.Add(words[i]);
            }
            if (words.Count <= exactCount) foreach (var g in rows) items.Add(WordItem.ForGrammar(g, mark, true));
        }

        /// <summary>For the render test: search at once in this mode and show the list.</summary>
        public void TestSearch(string q, int mode)
        {
            Store.Settings.SearchMode = mode; PaintMode();
            debounce.Stop();
            Box.Text = q; debounce.Stop();
            if (!ReferenceEquals(List.ItemsSource, items)) List.ItemsSource = items;
            AlphaBar.Visibility = Visibility.Collapsed;
            var r = Engine.Search(q, FirstLimit, mode, true);
            if (Grammar.Available) { Grammar.EnsureLoaded().Wait(); grammarFound = Grammar.Find(q, mode, GrammarLimit); }
            FillItems(r.Exact.Concat(r.Partial).ToList(), r.Exact.Count, grammarFound, q);
            UpdateStatus();
            if (items.Count > 0) { auto = true; List.SelectedIndex = 0; auto = false; }
            Store.Settings.SearchMode = 0;
        }

        public void FocusBox() { Box.Focus(); Box.SelectAll(); }

        // ---- modes -------------------------------------------------------------------------------------------------
        // Checked / Unchecked are what UI Automation and the keyboard raise, Click comes with every mouse click (also on the
        // mode that is already on: that click switches it off). A mouse click that switches a mode ON raises Checked and,
        // a moment later in the same click, Click: that Click is ignored.
        void Mode_Changed(object sender, RoutedEventArgs e)
        {
            if (keyboard == null) return;   // while the page is being built
            var m = ModeBrush.IsChecked == true ? Mode.Handwriting : ModeRadicals.IsChecked == true ? Mode.Radicals : ModeKeyboard.IsChecked == true ? Mode.Keyboard : Mode.None;
            if (m != Mode.None && m != mode) lastModeTick = Environment.TickCount;
            mode = m;
            ShowPanel();
            if (searchPending && mode != Mode.Handwriting && mode != Mode.Radicals) { searchPending = false; debounce.Stop(); RunSearch(); }   // DONE: now the results and the card
        }

        void Mode_Click(object sender, RoutedEventArgs e)
        {
            if (Environment.TickCount - lastModeTick < 50) return;   // the Click of the click that just switched this mode on
            ((RadioButton)sender).IsChecked = false;                  // pressed again: switch it off
        }

        void ShowPanel()
        {
            PanelBorder.Visibility = mode == Mode.Keyboard ? Visibility.Visible : Visibility.Collapsed;
            RadicalHost.Visibility = mode == Mode.Radicals ? Visibility.Visible : Visibility.Collapsed;
            HandwritingHost.Visibility = mode == Mode.Handwriting ? Visibility.Visible : Visibility.Collapsed;
        }

        /// <summary>Switch every mode off (the box is typed into with the keyboard as it is).</summary>
        public void CloseModes()
        {
            candLength = 0;
            ModeKeyboard.IsChecked = false;
            ModeRadicals.IsChecked = false;
            ModeBrush.IsChecked = false;
            Box.Focus();
            Box.Select(Box.Text.Length, 0);   // the candidate that was selected is accepted: the caret goes after it
        }

        /// <summary>For automated tests (--pick 0,1): choose candidates of the handwriting panel by number, one every second.</summary>
        public void TestPick(int[] indexes)
        {
            var queue = new System.Collections.Generic.Queue<int>(indexes);
            var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.2) };
            t.Tick += (s, e) =>
            {
                if (queue.Count == 0) { t.Stop(); return; }
                string c = writing.Candidates;
                if (c.Length == 0) return;   // the candidates are not there yet
                int i = queue.Dequeue();
                if (i < c.Length) InsertCandidate(c[i].ToString());
            };
            t.Start();
        }

        /// <summary>For automated tests (--handwrite 学): open the handwriting mode and write this kanji on the pad.</summary>
        public void TestHandwrite(char c)
        {
            ModeBrush.IsChecked = true;
            var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(7) };   // the templates are built first (a few seconds)
            t.Tick += (s, e) => { t.Stop(); writing.TestDraw(c); };
            t.Start();
        }

        /// <summary>Switch to the radicals (puzzle) mode.</summary>
        public void ShowRadicals(string[] preselect = null)
        {
            ModeRadicals.IsChecked = true;
            if (preselect != null) picker.Preselect(preselect);
        }

        // in the keyboard mode the real keyboard types romaji and kana come out
        bool KanaTyping { get { return mode == Mode.Keyboard; } }

        // ---- typing -------------------------------------------------------------------------------------------------
        /// <summary>Put text into the search box at the caret (the on-screen keyboard and the kanji of the radical search).</summary>
        public void InsertRaw(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            if (!Box.IsKeyboardFocusWithin) { Box.Focus(); Box.Select(Box.Text.Length, 0); }
            int start = Box.SelectionStart;
            Box.Text = Box.Text.Remove(start, Box.SelectionLength).Insert(start, text);
            Box.CaretIndex = start + text.Length;
        }

        // ---- a candidate (handwriting, radicals) goes into the box SELECTED; another candidate replaces it, until the user clicks into the box
        int candStart = -1, candLength;
        string candText = "";
        bool searchPending;

        void InsertCandidate(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            string t = Box.Text;
            int start;
            if (candLength > 0 && candStart >= 0 && candStart + candLength <= t.Length && t.Substring(candStart, candLength) == candText)
            {
                t = t.Remove(candStart, candLength);          // the previous candidate is replaced
                start = candStart;
            }
            else
            {
                start = Math.Min(Box.SelectionStart, t.Length);
                t = t.Remove(start, Math.Min(Box.SelectionLength, t.Length - start));
            }
            Box.Text = t.Insert(start, text);
            Box.Select(start, text.Length);
            candStart = start; candLength = text.Length; candText = text;
        }

        void BackspaceKey()
        {
            if (!Box.IsKeyboardFocusWithin) { Box.Focus(); Box.Select(Box.Text.Length, 0); }
            int start = Box.SelectionStart, len = Box.SelectionLength;
            if (len == 0) { if (start == 0) return; start--; len = 1; }
            Box.Text = Box.Text.Remove(start, len);
            Box.CaretIndex = start;
        }

        // the dakuten / handakuten / small keys change the kana before the caret (か -> が)
        void ModifyLast(string kind)
        {
            if (!Box.IsKeyboardFocusWithin) { Box.Focus(); Box.Select(Box.Text.Length, 0); }
            int caret = Box.SelectionStart;
            if (caret == 0) return;
            char c = Box.Text[caret - 1], n = Kana.Modify(c, kind);
            if (n == c) return;
            Box.Text = Box.Text.Remove(caret - 1, 1).Insert(caret - 1, n.ToString());
            Box.CaretIndex = caret;
        }

        /// <summary>In the kana layouts the real keyboard types romaji and kana come out (ka -> か). An unfinished syllable
        /// (k, sh, n) stays as letters until it is complete.</summary>
        void Box_PreviewTextInput(object sender, TextCompositionEventArgs e)
        {
            if (!KanaTyping) return;
            if (e.Text.Length != 1 || !Kana.IsRomajiChar(e.Text[0])) return;
            e.Handled = true;
            TypeRomaji(e.Text[0]);
        }

        void TypeRomaji(char ch)
        {
            string t = Box.Text;
            int start = Box.SelectionStart, len = Box.SelectionLength;
            if (len > 0) t = t.Remove(start, len);
            // unfinished romaji right before the caret continues with this letter
            int p = start;
            for (int l = Math.Min(3, start); l >= 1; l--)
            {
                string tail = t.Substring(start - l, l);
                if (tail.All(c => c < 128 && char.IsLetter(c)) && Kana.IsPending(tail.ToLowerInvariant())) { p = start - l; break; }
            }
            // "nn" gives ん, but the second n may still start the next syllable: konnichiwa -> こんにちわ, onna -> おんな
            string run = t.Substring(p, start - p) + ch;
            char lc = char.ToLowerInvariant(ch);
            if (p == start && nnCaret == start && start > 0 && (t[start - 1] == 'ん' || t[start - 1] == 'ン') && ("aiueoy".IndexOf(lc) >= 0))
                run = "n" + ch;
            nnCaret = -1;
            string rest, kana = Kana.Feed(run, keyboard.Layout == "kata", out rest);
            if (run.ToLowerInvariant() == "nn") nnCaret = p + kana.Length;
            Box.Text = t.Substring(0, p) + kana + rest + t.Substring(start);
            Box.CaretIndex = p + kana.Length + rest.Length;
        }

        int nnCaret = -1;   // caret position right after a ん that came from "nn"

        // a lone "n" before the caret is waiting for a vowel: Enter / Space settle it as ん
        void CommitPendingN()
        {
            int caret = Box.SelectionStart;
            if (Box.SelectionLength == 0 && caret > 0 && (Box.Text[caret - 1] == 'n' || Box.Text[caret - 1] == 'N'))
            {
                string kana = keyboard.Layout == "kata" ? "ン" : "ん";
                Box.Text = Box.Text.Remove(caret - 1, 1).Insert(caret - 1, kana);
                Box.CaretIndex = caret;
            }
        }

        /// <summary>A key was pressed while the focus was somewhere else on the search page (the result list, the card ...):
        /// it goes into the search box. When the box was not in use, what was typed there before is replaced: it is a new search.</summary>
        public void TypeFromAnywhere(string text)
        {
            pane.ShowList();       // a narrow window showing a card: the box (above the list) comes back
            if (!Box.IsKeyboardFocusWithin) { Box.Focus(); if (Box.Text.Length > 0) Box.SelectAll(); }
            if (KanaTyping && text.Length == 1 && Kana.IsRomajiChar(text[0])) TypeRomaji(text[0]);
            else InsertRaw(text);
        }

        public void BackspaceFromAnywhere() { BackspaceKey(); }

        /// <summary>A key was pressed while the keyboard was NOT in the search box. When the box holds a text, the box gets the keyboard and the text is SELECTED - nothing else
        /// happens, the key itself is not used (the next key replaces the text, an arrow key puts the caret at an end, Backspace deletes it). True when that was done;
        /// with an empty box the key is simply typed (see <see cref="TypeFromAnywhere"/>).</summary>
        public bool TakeFirstKey()
        {
            if (Box.IsKeyboardFocusWithin || Box.Text.Length == 0) return false;
            pane.ShowList();
            Box.Focus();
            Box.SelectAll();
            return true;
        }

        /// <summary>For automated tests (--mode-clicks keyboard,keyboard): press the mode buttons like a mouse click does
        /// (the real OnClick of the button), one every 2 s, so that "pressed again switches it off" can be tested.</summary>
        public void TestModeClicks(string[] names)
        {
            var queue = new System.Collections.Generic.Queue<string>(names);
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(2000) };
            t.Tick += (s, e) =>
            {
                if (queue.Count == 0) { t.Stop(); return; }
                var rb = queue.Dequeue() == "radicals" ? ModeRadicals : ModeKeyboard;
                typeof(System.Windows.Controls.Primitives.ButtonBase).GetMethod("OnClick", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(rb, null);
            };
            t.Start();
        }

        /// <summary>For automated tests (--layout hira|kata|off): switch the keyboard mode on with that layout (or off), without saving.</summary>
        public void TestLayout(string layout)
        {
            if (layout == "hira" || layout == "kata") { keyboard.Layout = layout; ModeKeyboard.IsChecked = true; }
            else CloseModes();
        }

        public void SetQuery(string text)
        {
            Box.Text = text ?? "";
            Box.CaretIndex = Box.Text.Length;
            debounce.Stop();
            RunSearch();
            Box.Focus();
        }

        /// <summary>Search for <paramref name="queryText"/> and open exactly this entry (used by the word previews).</summary>
        public void OpenWord(WordTag tag, string queryText)
        {
            pendingSelectId = tag.WordId;
            SetQuery(queryText);
        }

        /// <summary>The "Random word" button: a random entry of the whole dictionary, found in the list like any other word.</summary>
        static readonly Random rngMix = new Random();

        // ---- the empty page: the index of all words (a-i-u-e-o), with a strip of kana to jump -----------------------------
        VirtualWordList indexList;          // a new one for every index that is made: the list box keeps what it knew about an old one
        int indexGeneration = -1;
        bool indexOpen;                     // the list is an index (not the results of a search)
        List<GEntry> grammarIndex;          // ... of the ticked grammar books, when no word dictionary is ticked
        int indexRequest;
        DispatcherTimer progressTimer;

        /// <summary>All the hiragana (a-i-u-e-o, ka ... n) in one small vertical line to the right of the list: a tap jumps to the words that start with it
        /// (が ざ だ ば ぱ follow か さ た は in the order of the list). It shrinks when the window is low.</summary>
        void BuildAlphaBar()
        {
            foreach (char c in "あいうえおかきくけこさしすせそたちつてとなにぬねのはひふへほまみむめもやゆよらりるれろわをん")
            {
                string kana = c.ToString();
                var b = new Button { Style = (Style)FindResource("IconButton"), Content = kana, Width = 22, Height = 16, FontFamily = Ui.JpFont, FontSize = 11.5, Padding = new Thickness(0), ToolTip = "Jump to " + kana };
                System.Windows.Automation.AutomationProperties.SetName(b, "Jump to " + kana);
                b.Click += (sn, ev) => JumpTo(kana);
                AlphaStack.Children.Add(b);
            }
        }

        /// <summary>For the render test: show the index of all words now.</summary>
        public void ShowIndexNow() { ShowIndex(); }

        string pendingJump;   // a kana that was clicked before the index was ready

        /// <summary>A click on a kana of the strip: the empty page turns into the index of all words, at the first word of this kana.</summary>
        void JumpTo(string kana)
        {
            if (Box.Text.Trim().Length > 0) return;   // the strip belongs to the empty page
            pendingJump = kana;
            bool shown = indexOpen && (WordsTicked ? WordIndex.Ready && indexGeneration == WordIndex.Generation && ReferenceEquals(List.ItemsSource, indexList) : grammarIndex != null);
            if (shown) ScrollToPending(); else ShowIndex();
        }

        /// <summary>For the render test: the index at this kana.</summary>
        public void TestJump(string kana) { JumpTo(kana); }

        void ScrollToPending()
        {
            string kana = pendingJump; pendingJump = null;
            if (kana == null) return;
            int idx;
            if (grammarIndex != null)
            {
                idx = grammarIndex.FindIndex(g => string.CompareOrdinal(Grammar.SortKey(g.Yomi), kana) >= 0);
                if (idx < 0) idx = grammarIndex.Count - 1;
            }
            else idx = kana == "\u3042" ? 0 : WordIndex.FirstAtOrAfter(kana);
            List.UpdateLayout();
            var sv = FindScroll(List);
            if (sv != null) sv.ScrollToVerticalOffset(Math.Max(0, idx));   // the list scrolls by whole items
        }

        static ScrollViewer FindScroll(DependencyObject d)
        {
            if (d == null) return null;
            for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(d); i++)
            {
                var c = System.Windows.Media.VisualTreeHelper.GetChild(d, i);
                var sv = c as ScrollViewer;
                if (sv != null) return sv;
                var r = FindScroll(c);
                if (r != null) return r;
            }
            return null;
        }

        // ---- the empty search box, as in Pleco: the list stays what it was; when the program starts it is what was searched last ------------------
        void ShowHome()
        {
            indexOpen = false; grammarIndex = null; pendingJump = null;
            LastBtn.Visibility = Visibility.Collapsed;
            string last = (Store.Settings.LastQuery ?? "").Trim();
            if (last.Length == 0) ShowIndex();      // nothing was ever searched: the index from its beginning
            else RunSearch(last, true);
        }

        /// <summary>The box has been emptied: nothing else changes. Only when there is no list at all one is made.</summary>
        void BoxEmptied()
        {
            pane.ShowList();
            pendingSelectId = 0;
            restoring = false;
            AlphaBar.Visibility = Visibility.Visible;
            if (!indexOpen && items.Count == 0) ShowHome();
        }

        void LastBtn_Click(object sender, RoutedEventArgs e) { ShowHome(); }

        /// <summary>The index in the order of the readings (shown after a click on a kana of the strip): all the words of the ticked dictionaries, or - when
        /// only grammar books are ticked - the constructions of those books.</summary>
        void ShowIndex()
        {
            indexOpen = true; grammarIndex = null; indexRequest++;
            LastBtn.Visibility = string.IsNullOrWhiteSpace(Store.Settings.LastQuery) ? Visibility.Collapsed : Visibility.Visible;
            HideGrammar();
            Detail.Clear();
            if (!WordsTicked) { ShowGrammarIndex(indexRequest); return; }
            if (WordIndex.Ready)
            {
                NothingFound.Visibility = Visibility.Collapsed;
                if (indexList == null || indexGeneration != WordIndex.Generation) { indexList = new VirtualWordList(); indexGeneration = WordIndex.Generation; }
                if (!ReferenceEquals(List.ItemsSource, indexList)) List.ItemsSource = indexList;
                AlphaBar.Visibility = Visibility.Visible;
                StatusBar.Visibility = Visibility.Visible;
                StatusText.Text = WordIndex.Count.ToString("N0") + " words, in the order of their reading";
                ScrollToPending();
                return;
            }
            ShowBusy(WordIndex.Progress);
            int made = WordIndex.Generation;
            var wait = WordIndex.EnsureLoaded();
            if (progressTimer == null)
            {
                progressTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
                progressTimer.Tick += (s, e) =>
                {
                    if (!indexOpen || WordIndex.Ready || grammarIndex != null || NothingFound.Visibility != Visibility.Visible) { progressTimer.Stop(); return; }
                    NothingFound.Text = WordIndex.Progress;
                };
            }
            progressTimer.Start();
            wait.ContinueWith(t => Dispatcher.BeginInvoke(new Action(() =>
            {
                if (!indexOpen || Box.Text.Trim().Length != 0) return;
                if (WordIndex.Ready) ShowIndex();
                else if (made == WordIndex.Generation) { progressTimer.Stop(); NothingFound.Text = "The index of the words could not be made (see error.log in the folder userdata)."; }
                // otherwise the filter was changed meanwhile: that has started a new index
            })));
        }

        // an empty list with a line that says what is going on
        void ShowBusy(string text)
        {
            if (!ReferenceEquals(List.ItemsSource, items)) List.ItemsSource = items;
            items.Clear();
            AlphaBar.Visibility = Visibility.Visible;
            StatusBar.Visibility = LastBtn.Visibility;      // the way back is there while the index is made
            StatusText.Text = "";
            NothingFound.Text = text;
            NothingFound.Visibility = Visibility.Visible;
        }

        async void ShowGrammarIndex(int request)
        {
            if (!GrammarTicked) { ShowBusy(NothingTicked); return; }
            if (!Grammar.Loaded)
            {
                ShowBusy("Loading the grammar books\u2026");
                try { await Grammar.EnsureLoaded(); } catch (Exception ex) { App.Log(ex); return; }
                if (!indexOpen || request != indexRequest || Box.Text.Trim().Length != 0) return;
            }
            var all = TickedConstructions();
            if (!ReferenceEquals(List.ItemsSource, items)) List.ItemsSource = items;
            items.Clear();
            foreach (var g in all) items.Add(WordItem.ForGrammar(g, "", true));
            grammarIndex = all;
            NothingFound.Visibility = Visibility.Collapsed;
            AlphaBar.Visibility = Visibility.Visible;
            StatusBar.Visibility = Visibility.Visible;
            StatusText.Text = all.Count.ToString("N0") + " constructions of the ticked grammar books, in the order of their reading";
            ScrollToPending();
        }

        /// <summary>The random button of the search box.</summary>


        public async void OpenRandom()
        {
            if (!WordsTicked)     // only grammar books are ticked: a random construction of them
            {
                if (!GrammarTicked) return;
                try { await Grammar.EnsureLoaded(); } catch (Exception ex) { App.Log(ex); return; }
                var all = TickedConstructions();
                if (all.Count > 0) OpenGrammarEntry(all[rngMix.Next(all.Count)].Id);
                return;
            }
            WordTag tag = null;
            bool common = Store.Settings.RandomCommon && rngMix.NextDouble() < 0.67, skipKatakana = Store.Settings.RandomSkipKatakana;   // mostly common words, now and then any word
            try { tag = await Task.Run(() => Engine.RandomWord(common, skipKatakana)); }
            catch (Exception ex) { App.Log(ex); }
            if (tag == null) return;
            string text = WordItem.From(tag).Main;
            if (string.IsNullOrEmpty(text)) return;
            OpenWord(tag, text);
        }

        public void RefreshCard() { var tag = Detail.Current; if (tag != null) Detail.Show(tag); }

        /// <summary>Re-runs the current search (e.g. after the language options changed).</summary>
        public void Refresh() { if (Box.Text.Trim().Length > 0) RunSearch(); else if (indexOpen) ShowIndex(); else ShowHome(); }

        void Box_TextChanged(object sender, TextChangedEventArgs e)
        {
            Placeholder.Visibility = Box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            ClearBtn.Visibility = Box.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
            debounce.Stop();
            if (mode == Mode.Handwriting || mode == Mode.Radicals) { searchPending = true; return; }   // no search and no card until DONE
            debounce.Start();
        }

        void RunSearch() { RunSearch(Box.Text.Trim(), false); }

        /// <param name="kept">The list that stays while the box is empty (what was searched last): nothing is selected, it is no place of the arrows.</param>
        async void RunSearch(string q, bool kept)
        {
            int my = ++generation;
            limit = FirstLimit;
            loadingMore = false;
            if (q.Length == 0) { BoxEmptied(); return; }
            if (!ReferenceEquals(List.ItemsSource, items)) List.ItemsSource = items;
            AlphaBar.Visibility = kept ? Visibility.Visible : Visibility.Collapsed;
            LastBtn.Visibility = Visibility.Collapsed;
            NothingFound.Text = "Nothing found.";
            SearchOutcome r = null;
            List<GEntry> gram = new List<GEntry>();
            int smode = Store.Settings.SearchMode, gmax = GrammarLimit;
            indexOpen = false; grammarIndex = null;
            if (!WordsTicked && !GrammarTicked) NothingFound.Text = NothingTicked;
            try
            {
                r = await Task.Run(() =>
                {
                    var o = Engine.Search(q, FirstLimit, smode, true);
                    if (Grammar.Available) { Grammar.EnsureLoaded().Wait(); gram = Grammar.Find(q, smode, gmax); }
                    return o;
                });
            }
            catch (Exception ex) { App.Log(ex); }
            if (my != generation) return;   // a newer search is already running
            if (r == null) { restoring = false; return; }

            currentQuery = q;
            truncated = r.Truncated;
            // the entry that was asked for by a click (a word in a sentence, a link, an example) is there even when its dictionary is not ticked
            if (pendingSelectId > 0 && !r.Exact.Concat(r.Partial).Any(t => t.WordId == pendingSelectId)) { var asked = Db.Tag(pendingSelectId); if (asked != null) r.Exact.Insert(0, asked); }
            if (pendingGrammarId > 0 && !gram.Any(g => g.Id == pendingGrammarId)) { var asked = Grammar.ById(pendingGrammarId); if (asked != null) gram.Insert(0, asked); }
            grammarFound = gram;
            FillItems(r.Exact.Concat(r.Partial).ToList(), r.Exact.Count, gram, q);
            NothingFound.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            UpdateStatus();
            if (kept)
            {
                pane.ShowList(); HideGrammar(); Detail.Clear(); pendingSelectId = 0; pendingGrammarId = 0; restoring = false;
                if (items.Count == 0 && (WordsTicked || GrammarTicked)) ShowIndex();      // the ticked dictionaries do not have it
                return;
            }
            if (items.Count > 0) Store.Settings.LastQuery = q;      // saved with the settings when the program is closed
            if (items.Count == 0)
            {
                pane.ShowList(); HideGrammar(); Detail.Clear(); pendingSelectId = 0; pendingGrammarId = 0;
                if (!restoring) MainWindow.Instance.NavRecord(NothingPlace(q));   // "back" from a link that found nothing returns to the link
                restoring = false; return;
            }

            var wanted = pendingSelectId > 0 ? items.FirstOrDefault(i => i.Tag != null && i.Tag.WordId == pendingSelectId) : null;
            pendingSelectId = 0;
            if (pendingGrammarId > 0) { var gi = items.FirstOrDefault(i => i.Grammar != null && i.Grammar.Id == pendingGrammarId); pendingGrammarId = 0; if (gi != null) wanted = gi; }
            if (wanted != null) { List.SelectedItem = wanted; List.ScrollIntoView(wanted); pane.ShowDetail(); }   // chosen by the user: counts for the history; on a narrow window its card is shown
            else { pane.ShowList(); auto = true; List.SelectedIndex = 0; auto = false; List.ScrollIntoView(items[0]); }   // best match shown right away (on a narrow window the list stays)
            restoring = false;
        }

        // ---- back / forward: the places (see MainWindow.NavRecord) ----------------------------------------------------------------
        Place SearchPlace(string q, WordTag tag, bool typed)
        {
            return new Place { Key = "s|" + q + "|" + tag.WordId, Auto = typed, Open = () => OpenPlace(q, tag) };
        }

        Place GrammarPlace(GEntry g, bool typed)
        {
            int id = g.Id;
            return new Place { Key = "g|" + id, Auto = typed, Open = () => { MainWindow.Instance.ActivateSearch(); CloseModes(); restoring = true; OpenGrammarEntry(id); } };
        }

        Place NothingPlace(string q)
        {
            return new Place { Key = "s|" + q + "|", Auto = true, Open = () => { MainWindow.Instance.ActivateSearch(); CloseModes(); restoring = true; SetQuery(q); } };
        }

        Place EmptyPlace()
        {
            return new Place { Key = "s||", Auto = true, Open = () => { MainWindow.Instance.ActivateSearch(); CloseModes(); restoring = true; SetQuery(""); } };
        }

        /// <summary>The view that is shown now, for the arrows: the card of the chosen word or construction with the text that was searched, else the empty page.</summary>
        public Place CurrentPlace()
        {
            var it = List.SelectedItem as WordItem;
            if (it != null && it.Grammar != null) return GrammarPlace(it.Grammar, false);
            if (Detail.Current != null && (currentQuery ?? "").Length > 0) return SearchPlace(currentQuery, Detail.Current, false);
            return EmptyPlace();
        }

        /// <summary>Bring a place back: the same list and the same card as then.</summary>
        void OpenPlace(string q, WordTag tag)
        {
            MainWindow.Instance.ActivateSearch();
            CloseModes();
            restoring = true;
            pendingSelectId = tag.WordId;
            SetQuery(q);
        }

        // ---- more results while scrolling --------------------------------------------------------------------------
        void List_ScrollChanged(object sender, ScrollChangedEventArgs e)
        {
            if (e.VerticalChange == 0) return;
            if (!truncated || loadingMore || limit >= MaxLimit) return;
            // the list scrolls by whole items: offsets are item numbers
            if (e.VerticalOffset + e.ViewportHeight >= e.ExtentHeight - 5) LoadMore();
        }

        async void LoadMore()
        {
            loadingMore = true;
            int my = generation;
            string q = currentQuery;
            int newLimit = Math.Min(MaxLimit, limit * 4);
            StatusText.Text = items.Count + " results - loading more…";
            SearchOutcome r = null;
            try { r = await Task.Run(() => Engine.Search(q, newLimit, Store.Settings.SearchMode, true)); }
            catch (Exception ex) { App.Log(ex); }
            if (my != generation || r == null) { loadingMore = false; return; }

            limit = newLimit;
            truncated = r.Truncated;
            var all = r.Exact.Concat(r.Partial).ToList();
            var shownWords = items.Where(i => i.Tag != null).ToList();
            bool samePrefix = all.Count >= shownWords.Count;
            for (int i = 0; samePrefix && i < shownWords.Count; i++) if (shownWords[i].Tag.WordId != all[i].WordId) samePrefix = false;
            if (samePrefix)
                for (int i = shownWords.Count; i < all.Count; i++) items.Add(WordItem.From(all[i]));   // just append the tail
            else
            {
                var selected = List.SelectedItem as WordItem;
                int keep = selected == null || selected.Tag == null ? -1 : selected.Tag.WordId;
                auto = true;
                FillItems(all, r.Exact.Count, grammarFound, q);
                var again = keep < 0 ? null : items.FirstOrDefault(i => i.Tag != null && i.Tag.WordId == keep);
                if (again != null) List.SelectedItem = again;
                auto = false;
            }
            loadingMore = false;
            UpdateStatus();
        }

        void UpdateStatus()
        {
            StatusBar.Visibility = items.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
            if (items.Count == 0) return;
            if (!truncated) StatusText.Text = items.Count + (items.Count == 1 ? " result" : " results");
            else if (limit >= MaxLimit) StatusText.Text = "First " + items.Count + " results - type more to narrow it down";
            else StatusText.Text = items.Count + "+ results - more load as you scroll";
        }

        void List_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            var it = List.SelectedItem as WordItem;
            if (it == null) return;
            if (it.Grammar != null)
            {
                ShowGrammar(it.Grammar);
                if (!restoring && !auto) MainWindow.Instance.NavRecord(GrammarPlace(it.Grammar, false));
                return;
            }
            HideGrammar();
            Detail.Show(it.Tag);
            if (restoring) return;   // back / forward: not a new place, already in the history
            MainWindow.Instance.NavRecord(SearchPlace(currentQuery ?? "", it.Tag, auto));
            if (!auto) Store.AddHistory(it.Tag);
        }

        void Clear_Click(object sender, RoutedEventArgs e) { Box.Text = ""; Box.Focus(); }

        void Box_KeyDown(object sender, KeyEventArgs e)
        {
            if ((e.Key == Key.Enter || e.Key == Key.Space) && KanaTyping) CommitPendingN();
            candLength = 0;   // typing ends the replacing of the candidate
            if (e.Key == Key.Escape) { Box.Text = ""; e.Handled = true; }
            else if ((e.Key == Key.Down || e.Key == Key.Up) && items.Count > 0) { MoveSelection(e.Key == Key.Down ? 1 : -1); e.Handled = true; }
        }

        void List_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape) { FocusBox(); e.Handled = true; }
            else if (e.Key == Key.Enter && List.SelectedItem != null) { pane.ShowDetail(); e.Handled = true; }
        }

        // a click on a row opens its card on a narrow window (also when the row is already chosen)
        void List_MouseUp(object sender, MouseButtonEventArgs e)
        {
            if (pane.Narrow && PaneSwitch.OnItem(List, e.OriginalSource as DependencyObject) && List.SelectedItem != null) pane.ShowDetail();
        }
    }
}
