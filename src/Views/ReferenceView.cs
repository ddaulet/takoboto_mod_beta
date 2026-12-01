using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace TakobotoNeo
{
    /// <summary>The Reference page: the book 日本語文法辞典【基本編】 as a tree (book - groups - articles) on the left, the card of the chosen node on the right.
    /// A group and the book have a contents page; a search flattens the tree into a list of articles.</summary>
    public class ReferenceView : UserControl, ITypingPage, IKeyCard
    {
        class Node
        {
            public int Kind;                 // 0 book, 1 group, 2 article
            public RfGroup Group;
            public RfArticle Article;
            public string Title { get; set; }
            public string Sub { get; set; }
            public Thickness Pad { get; set; }
            public FontWeight Weight { get; set; }
            public string Glyph { get; set; }
            public override string ToString() { return Title; }
        }

        readonly TextBox box;
        readonly ListBox list;
        readonly TextBlock status;
        readonly StackPanel card;
        readonly ScrollViewer scroll;
        bool filling;
        PaneSwitch pane;         // on a narrow window the list and the card take turns
        int showToken;
        bool bookOpen = true;
        readonly HashSet<string> open = new HashSet<string>();
        object shown;                          // RfArticle, RfGroup or null (the book)
        readonly Button clear, filterBtn, panelBtn;
        UIElement cardPane;                    // the right side: the lists page takes it over for the articles of its lists (see DetachCardPane)

        public ReferenceView()
        {
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(400), MinWidth = 300 });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 360 });

            var left = new Grid();
            left.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            left.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            left.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            // the search box like the one of the search page: the glass, the hint and at the right the clear button and the filter (the books)
            var top = new Grid { Margin = new Thickness(8, 8, 8, 6) };
            box = new TextBox { Height = 48, Padding = new Thickness(46, 0, 82, 0), FontSize = 16, VerticalContentAlignment = VerticalAlignment.Center, FontFamily = Ui.JpFont, ToolTip = "A term or a word of the explanations" };
            AutomationProperties.SetName(box, "Search reference");
            var glass = new TextBlock { Text = "\uE721", FontFamily = (FontFamily)FindResource("IconFont"), FontSize = 17, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 0, 0), IsHitTestVisible = false };
            glass.SetResourceReference(TextBlock.ForegroundProperty, "FgMuted");
            var placeholder = new TextBlock { Text = "Search the reference\u2026", FontSize = 16, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(56, 0, 82, 0), IsHitTestVisible = false, TextTrimming = TextTrimming.CharacterEllipsis };
            placeholder.SetResourceReference(TextBlock.ForegroundProperty, "FgFaint");
            clear = new Button { Style = (Style)FindResource("IconButton"), Content = "\uE711", FontSize = 12, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 0, 43, 0), Visibility = Visibility.Collapsed, ToolTip = "Clear (Esc)" };
            AutomationProperties.SetName(clear, "Clear search");
            clear.Click += (s, e) => { box.Text = ""; box.Focus(); };
            filterBtn = new Button { Style = (Style)FindResource("IconButton"), Content = Icons.Make(Icons.Filter, 19, null), HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 0, 7, 0), ToolTip = "The books to search in" };
            AutomationProperties.SetName(filterBtn, "Books");
            filterBtn.Click += (s, e) => ShowBookFilter();
            top.Children.Add(box); top.Children.Add(glass); top.Children.Add(placeholder); top.Children.Add(clear); top.Children.Add(filterBtn);
            box.TextChanged += (s, e) =>
            {
                placeholder.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
                clear.Visibility = box.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
                Populate();
            };
            box.PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Escape && box.Text.Length > 0) { box.Text = ""; e.Handled = true; }
                else if (Keyboard.Modifiers == ModifierKeys.None && (e.Key == Key.Up || e.Key == Key.Down)) { MoveSelection(e.Key == Key.Down ? 1 : -1); e.Handled = true; }
                else if (e.Key == Key.Enter && list.SelectedItem != null) { pane.ShowDetail(); e.Handled = true; }
            };
            // the button of the hidden side panel, left of the box
            panelBtn = new Button { Style = (Style)FindResource("IconButton"), Content = "\uE700", FontSize = 17, Width = 40, Height = 40, Margin = new Thickness(8, 2, -4, 0), Visibility = Visibility.Collapsed, ToolTip = "Menu" };
            AutomationProperties.SetName(panelBtn, "Menu of the program");
            panelBtn.Click += (s, e) => MainWindow.Instance.ToggleMenu();
            var topRow = new DockPanel();
            DockPanel.SetDock(panelBtn, Dock.Left);
            topRow.Children.Add(panelBtn);
            topRow.Children.Add(top);
            left.Children.Add(topRow);
            list = new ListBox { Style = (Style)FindResource("PlainList"), ItemTemplate = NodeTemplate() };
            list.SelectionChanged += (s, e) => { if (!filling && list.SelectedItem is Node) ShowNode((Node)list.SelectedItem, true); };
            list.PreviewMouseLeftButtonUp += List_Click;
            Grid.SetRow(list, 1);
            left.Children.Add(list);
            status = new TextBlock { FontSize = 12.5, Margin = new Thickness(8, 4, 8, 4) };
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
            holder.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MaxWidth = 820 });
            holder.Children.Add(card);
            scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = holder };
            var rightGrid = new Grid();
            rightGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            rightGrid.Children.Add(scroll);
            var right = new Border { BorderThickness = new Thickness(1, 0, 0, 0), Child = rightGrid };
            right.SetResourceReference(Border.BorderBrushProperty, "Line");
            Grid.SetColumn(right, 2);
            grid.Children.Add(right);

            Content = grid;
            cardPane = right;
            pane = new PaneSwitch(grid, left, splitter, right, "Contents");
            list.PreviewMouseLeftButtonUp += (s, e) => { var n = list.SelectedItem as Node; if (pane.Narrow && n != null && n.Kind == 2 && PaneSwitch.OnItem(list, e.OriginalSource as DependencyObject)) pane.ShowDetail(); };
            Loaded += (s, e) => EnsureData();
        }

        static DataTemplate NodeTemplate()
        {
            var tpl = new DataTemplate(typeof(Node));
            var sp = new FrameworkElementFactory(typeof(StackPanel));
            sp.SetBinding(StackPanel.MarginProperty, new System.Windows.Data.Binding("Pad"));
            var row = new FrameworkElementFactory(typeof(StackPanel));
            row.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);
            var g = new FrameworkElementFactory(typeof(TextBlock));
            g.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding("Glyph"));
            g.SetValue(TextBlock.WidthProperty, 14.0);
            g.SetValue(TextBlock.FontSizeProperty, 13.0);
            g.SetValue(TextBlock.VerticalAlignmentProperty, VerticalAlignment.Center);
            g.SetResourceReference(TextBlock.ForegroundProperty, "FgMuted");
            row.AppendChild(g);
            var t1 = new FrameworkElementFactory(typeof(TextBlock));
            t1.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding("Title"));
            t1.SetBinding(TextBlock.FontWeightProperty, new System.Windows.Data.Binding("Weight"));
            t1.SetValue(TextBlock.FontSizeProperty, 15.5);
            t1.SetValue(TextBlock.LineStackingStrategyProperty, LineStackingStrategy.BlockLineHeight);    // compact rows
            t1.SetValue(TextBlock.LineHeightProperty, 20.0);
            t1.SetValue(TextBlock.FontFamilyProperty, Ui.JpFont);
            t1.SetResourceReference(TextBlock.ForegroundProperty, "Fg");
            row.AppendChild(t1);
            sp.AppendChild(row);
            tpl.VisualTree = sp;
            return tpl;
        }

        public void SetPanelHidden(bool hidden) { panelBtn.Visibility = hidden ? Visibility.Visible : Visibility.Collapsed; }

        /// <summary>Search the articles for a text.</summary>
        public void SetQuery(string text) { box.Text = text ?? ""; box.CaretIndex = box.Text.Length; box.Focus(); }

        void ShowBookFilter()
        {
            var items = Reference.Books.Select(b => Tuple.Create(b, Reference.Wanted(b), (Action<bool>)(on => Store.Settings.HiddenBooks = Langs.Put(Store.Settings.HiddenBooks, b, !on)))).ToList();
            Ui.CheckPopup(filterBtn, "Books", items, () => { Store.SaveSettings(); Populate(); });
        }

        // ---- the keys of the page (the same as on the search page) ------------------------------------------------------------------------
        public bool OwnsFocus(IInputElement f) { return ReferenceEquals(f, box); }

        public bool TakeFirstKey()
        {
            if (box.IsKeyboardFocusWithin || box.Text.Length == 0) return false;
            pane.ShowList();
            box.Focus();
            box.SelectAll();
            return true;
        }

        public void TypeFromAnywhere(string text)
        {
            pane.ShowList();
            box.Focus();
            int at = box.SelectionStart;
            box.Text = box.Text.Remove(at, box.SelectionLength).Insert(at, text);
            box.CaretIndex = at + text.Length;
        }

        public void BackspaceFromAnywhere() { pane.ShowList(); box.Focus(); }

        public void FocusBox() { pane.ShowList(); box.Focus(); box.SelectAll(); }

        public void MoveSelection(int direction)
        {
            if (list.Items.Count == 0) return;
            int next = Math.Min(list.Items.Count - 1, Math.Max(0, list.SelectedIndex + direction));
            list.SelectedIndex = next;
            list.ScrollIntoView(list.Items[next]);
        }

        // ---- the keys on the card of an article -----------------------------------------------------------------------------------------
        readonly ExampleWalker walker = new ExampleWalker();

        /// <summary>The card, when an article is shown (null for the contents pages and when only the list is visible).</summary>
        public IKeyCard ActiveCard { get { return shown is RfArticle && cardPane.IsVisible ? this : null; } }

        public bool NextTab(int direction) { return false; }
        public bool HandleExampleKey(Key key) { return shown is RfArticle && walker.Handle(key, card); }
        public bool HasExampleSelection { get { return walker.HasSelection; } }
        public void ClearExampleSelection() { walker.Clear(); }

        // ---- the card alone, for the lists page ------------------------------------------------------------------------------------------
        public UIElement DetachCardPane()
        {
            var border = (Border)cardPane;
            ((Panel)border.Parent).Children.Remove(border);
            border.BorderThickness = new Thickness(0);
            return border;
        }

        public void ShowArticleExternal(RfArticle a) { ShowArticle(a, false); }

        async void EnsureData()
        {
            if (Reference.Loaded) { if (list.Items.Count == 0) { Populate(); ShowBook(); } return; }
            status.Text = "Loading…";
            await Reference.EnsureLoaded();
            Populate();
            if (shown == null) ShowBook();
        }

        void Populate()
        {
            if (!Reference.Loaded) return;
            string q = (box.Text ?? "").Trim().ToLowerInvariant();
            filling = true;
            object sel = (list.SelectedItem as Node) == null ? null : (object)((Node)list.SelectedItem).Article ?? ((Node)list.SelectedItem).Group;
            list.Items.Clear();
            if (!Reference.Wanted(Reference.BookName)) status.Text = "No book is ticked (the filter button of the search box)";
            else if (q.Length > 0)
            {
                var found = Reference.Search(q);
                foreach (var x in found) list.Items.Add(new Node { Kind = 2, Group = x.Key, Article = x.Value, Title = x.Value.Title, Sub = x.Key.Name, Pad = new Thickness(0), Weight = FontWeights.Normal, Glyph = "" });
                status.Text = found.Count + (found.Count == 1 ? " article" : " articles");
            }
            else
            {
                list.Items.Add(new Node { Kind = 0, Title = Reference.BookName, Sub = "", Pad = new Thickness(0), Weight = FontWeights.SemiBold, Glyph = bookOpen ? "▾" : "▸" });
                if (bookOpen)
                    foreach (var g in Reference.Groups)
                    {
                        bool o = open.Contains(g.Name);
                        list.Items.Add(new Node { Kind = 1, Group = g, Title = g.Name, Sub = "", Pad = new Thickness(10, 0, 0, 0), Weight = FontWeights.SemiBold, Glyph = o ? "▾" : "▸" });
                        if (o)
                            foreach (var a in g.Articles)
                                list.Items.Add(new Node { Kind = 2, Group = g, Article = a, Title = a.Title, Sub = a.Summary, Pad = new Thickness(22, 0, 0, 0), Weight = FontWeights.Normal, Glyph = "" });
                    }
                status.Text = Reference.Groups.Sum(g => g.Articles.Count) + " articles";
            }
            if (sel != null)
                foreach (Node n in list.Items) if ((n.Article ?? (object)n.Group) == sel) { list.SelectedItem = n; break; }
            filling = false;
        }

        void List_Click(object sender, MouseButtonEventArgs e)
        {
            var dep = e.OriginalSource as DependencyObject;
            while (dep != null && !(dep is ListBoxItem)) dep = System.Windows.Media.VisualTreeHelper.GetParent(dep);
            var item = dep as ListBoxItem;
            if (item == null) return;
            var n = item.Content as Node;
            if (n == null || n.Kind == 2) return;
            if (n.Kind == 0) bookOpen = !bookOpen;
            else { if (!open.Add(n.Group.Name)) open.Remove(n.Group.Name); }
            Populate();
            if (n.Kind == 0) ShowBook(); else ShowGroup(n.Group);
        }

        // ---- navigation --------------------------------------------------------------------------------------------------------------------------

        void ShowNode(Node n, bool fromList)
        {
            if (n.Kind == 0) ShowBook();
            else if (n.Kind == 1) ShowGroup(n.Group);
            else ShowArticle(n.Article, true);
        }

        bool navigating;

        static string KeyOf(object target)
        {
            return target == null ? "ref|book" : target is RfGroup ? "ref|g|" + ((RfGroup)target).Name : "ref|a|" + ((RfArticle)target).Title;
        }

        Place PlaceOfTarget(object target)
        {
            return new Place { Key = KeyOf(target), Open = () => { MainWindow.Instance.ActivateReference(); Go(target); } };
        }

        /// <summary>The view that is shown now, for the arrows (the book, a group or an article).</summary>
        public Place CurrentPlace() { return PlaceOfTarget(shown); }

        // a view is shown: it is a place of the back / forward arrows of the program
        void Push(object target)
        {
            if (navigating || Visibility != Visibility.Visible) return;   // not while the page is only being built in the background
            MainWindow.Instance.NavRecord(PlaceOfTarget(target));
        }

        void Go(object target)
        {
            navigating = true;
            try
            {
                if (target == null) ShowBook();
                else if (target is RfGroup) { Select(target); ShowGroup((RfGroup)target); }
                else { Select(target); ShowArticle((RfArticle)target, false); }
            }
            finally { navigating = false; }
        }

        /// <summary>Open an article from outside (a term link in a grammar card).</summary>
        public void OpenArticle(RfArticle a)
        {
            if (!Reference.Loaded) { Reference.EnsureLoaded().Wait(); }
            var g = Reference.GroupOf(a);
            if (g != null) { bookOpen = true; open.Add(g.Name); }
            box.Text = "";
            Populate();
            Select(a);
            ShowArticle(a, true);
            pane.ShowDetail();
        }

        public void OpenTerm(string title)
        {
            if (!Reference.Loaded) Reference.EnsureLoaded().Wait();
            var a = title == null ? null : Reference.FindTerm(title);
            if (a != null) OpenArticle(a); else { box.Text = ""; Populate(); ShowBook(); }
        }

        void Select(object target)
        {
            filling = true;
            foreach (Node n in list.Items) if ((n.Article ?? (object)n.Group) == target) { list.SelectedItem = n; list.ScrollIntoView(n); break; }
            filling = false;
        }

        void ShowBook()
        {
            Push(null); shown = null;
            card.Children.Clear();
            var head = new Grid();
            head.Children.Add(Ui.Text(Reference.BookName, 34, "Fg", null, new Thickness(0), true));
            card.Children.Add(Ui.Card(head));
            var c = new System.Windows.Controls.StackPanel();
            c.Children.Add(Ui.Title("Contents"));
            foreach (var g in Reference.Groups)
            {
                var gg = g;
                c.Children.Add(LinkRow(g.Name, g.Articles.Count + (g.Articles.Count == 1 ? " article" : " articles"), () => { bookOpen = true; open.Add(gg.Name); Populate(); Select(gg); ShowGroup(gg); }));
            }
            card.Children.Add(Ui.Card(c));
            scroll.ScrollToTop();
        }

        void ShowGroup(RfGroup g)
        {
            Push(g); shown = g;
            card.Children.Clear();
            var head = new StackPanel();
            head.Children.Add(Crumbs(g, null));
            head.Children.Add(Ui.Text(g.Name, 30, "Fg", null, new Thickness(0, 2, 0, 0), false));
            card.Children.Add(Ui.Card(head));
            var c = new StackPanel();
            c.Children.Add(Ui.Title(g.Articles.Count + (g.Articles.Count == 1 ? " article" : " articles")));
            foreach (var a in g.Articles)
            {
                var aa = a;
                c.Children.Add(LinkRow(a.Title, a.Summary, () => { Select(aa); ShowArticle(aa, true); }));
            }
            card.Children.Add(Ui.Card(c));
            scroll.ScrollToTop();
        }

        UIElement LinkRow(string title, string sub, Action click)
        {
            var sp = new StackPanel { Margin = new Thickness(0, 0, 0, 8), Cursor = Cursors.Hand, Background = Brushes.Transparent };
            var t = Ui.Text(title, Ui.Body, "Accent", System.Windows.FontWeights.SemiBold, new Thickness(0), true);
            sp.Children.Add(t);
            if (!string.IsNullOrWhiteSpace(sub)) sp.Children.Add(Ui.Text(sub, Ui.Body, "FgMuted", null, new Thickness(0, 1, 0, 0), false));
            sp.MouseLeftButtonUp += (s, e) => click();
            return sp;
        }

        // "日本語文法辞典【基本編】 › Grammatical Terms" - each part a link
        UIElement Crumbs(RfGroup g, RfArticle a)
        {
            var wrap = new WrapPanel { Margin = new Thickness(0, 0, 0, 2) };
            Action<string, Action> add = (text, click) =>
            {
                var t = Ui.Text(text, 13, click == null ? "FgFaint" : "FgMuted", null, new Thickness(0, 0, 6, 0), true);
                if (click != null)
                {
                    t.Cursor = Cursors.Hand;
                    t.MouseEnter += (s, e) => t.SetResourceReference(TextBlock.ForegroundProperty, "Accent");
                    t.MouseLeave += (s, e) => t.SetResourceReference(TextBlock.ForegroundProperty, "FgMuted");
                    t.MouseLeftButtonUp += (s, e) => click();
                }
                wrap.Children.Add(t);
            };
            if (a == null) add(g.Name, null);
            else add(g.Name, () => { Select(g); ShowGroup(g); });
            return wrap;
        }

        void ShowArticle(RfArticle a, bool push)
        {
            if (push) Push(a);
            shown = a;
            int my = ++showToken;
            walker.Clear();
            card.Children.Clear();
            var g = Reference.GroupOf(a);

            var head = new Grid();
            var left = new StackPanel();
            if (g != null) left.Children.Add(Crumbs(g, a));
            var title = Ui.Text(a.Title, 34, "Fg", null, new Thickness(0), false);
            left.Children.Add(title);
            head.Children.Add(left);
            var corner = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top };
            var book = Ui.Text(Reference.BookName, Ui.Body, "FgFaint", null, new Thickness(0, 2, 0, 0), true);
            book.HorizontalAlignment = HorizontalAlignment.Right;
            corner.Children.Add(book);
            var keep = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(8, 0, 0, 0) };
            var article = a;
            foreach (var button in SaveButtons.Make(() => Store.EntryOf(article))) keep.Children.Add(button);
            title.Inlines.Add(new System.Windows.Documents.InlineUIContainer(keep) { BaselineAlignment = BaselineAlignment.Center });     // right after the title
            head.Children.Add(corner);
            card.Children.Add(Ui.Card(head));

            var host = new StackPanel();
            card.Children.Add(Ui.Card(host));
            var makers = new List<Func<UIElement>>();
            bool first = true;
            foreach (var b in a.Blocks)
            {
                var bb = b;
                // the first paragraph of a term (the definition) is larger; the paragraphs of a chapter of the book are all one size
                bool isFirst = first && bb.Kind == "p" && g != null && g.Name == "Grammatical Terms";
                if (bb.Kind == "p") { first = false; makers.Add(() => Ui.SText(bb.A, Ui.Body, "Fg", null, new Thickness(0, isFirst ? 0 : 2, 0, 2))); }
                else if (bb.Kind == "h") makers.Add(() => Ui.Text(bb.A, Ui.Body, "Accent", System.Windows.FontWeights.SemiBold, new Thickness(0, 6, 0, 2), false));
                else if (bb.Kind == "ex") makers.Add(() => GrammarView.ExampleRow3(bb));
                else if (bb.Kind == "list") makers.Add(() => GrammarView.ListBlock(bb.A));
                else if (bb.Kind == "form") makers.Add(() => GrammarView.FormationBlock(bb));
                else if (bb.Kind == "ax") makers.Add(() => GrammarView.AxBlock(bb));
                else if (bb.Kind == "table") makers.Add(() => GrammarView.TableBlock(bb.A));
            }
            AddInBatches(host, makers, my);

            // previous / next article of the group
            if (g != null)
            {
                int i = g.Articles.IndexOf(a);
                var nav = new Grid { Margin = new Thickness(2, 2, 2, 20) };
                nav.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                nav.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                if (i > 0) { var p = g.Articles[i - 1]; var b = NavButton("‹  " + p.Title, () => { Select(p); ShowArticle(p, true); }); b.HorizontalAlignment = HorizontalAlignment.Left; nav.Children.Add(b); }
                if (i + 1 < g.Articles.Count) { var n = g.Articles[i + 1]; var b = NavButton(n.Title + "  ›", () => { Select(n); ShowArticle(n, true); }); b.HorizontalAlignment = HorizontalAlignment.Right; Grid.SetColumn(b, 1); nav.Children.Add(b); }
                card.Children.Add(nav);
            }
            scroll.ScrollToTop();
        }

        Button NavButton(string text, Action click)
        {
            var b = new Button { Style = (Style)FindResource("PillButton"), Content = text, FontFamily = Ui.JpFont, FontSize = 14 };
            b.Click += (s, e) => click();
            return b;
        }

        /// <summary>For the render test: build every block at once (the screenshot is taken at once, background batches would not be in it).</summary>
        public static bool TestAllAtOnce;

        void AddInBatches(Panel host, List<Func<UIElement>> makers, int my)
        {
            int i = 0;
            Action step = null;
            step = () =>
            {
                if (my != showToken) return;
                int end = TestAllAtOnce ? makers.Count : Math.Min(makers.Count, i + 4);
                for (; i < end; i++) host.Children.Add(makers[i]());
                if (i < makers.Count) Dispatcher.BeginInvoke(step, DispatcherPriority.Background);
            };
            step();
        }
    }
}
