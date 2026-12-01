using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace TakobotoNeo
{
    /// <summary>The history and "My lists": the lists of the search (words and grammar constructions) and the lists of the reference (articles); every kind has the
    /// built-in list "Favorites" that is always there. The chosen entry of a list is shown at the right in its own card.</summary>
    public partial class ListsView : UserControl
    {
        enum Mode { History, Overview, List }

        Mode mode = Mode.History;
        string scope = Store.SearchScope;
        UserList userList;
        readonly ObservableCollection<WordItem> items = new ObservableCollection<WordItem>();
        int loadToken;
        SavedEntry shownEntry;          // the entry whose card is at the right

        // the cards of a construction and of an article: the same code as on their own pages (made when first needed)
        GrammarView grammarCards;
        UIElement grammarPane;
        ReferenceView referenceCards;
        UIElement referencePane;

        PaneSwitch pane;         // on a narrow window the list and the card take turns
        bool painting;

        /// <summary>For the render test: load the entries at once (a screenshot is taken immediately).</summary>
        public static bool TestSync;

        /// <summary>The card that is shown (for the keys Tab, Ctrl+arrows and space).</summary>
        public IKeyCard ActiveCard
        {
            get
            {
                if (!Entries.IsVisible) return null;
                if (grammarPane != null && grammarPane.Visibility == Visibility.Visible) return grammarPane.IsVisible ? (IKeyCard)grammarCards : null;
                if (referencePane != null && referencePane.Visibility == Visibility.Visible) return referenceCards.ActiveCard;
                return Detail.IsVisible && Detail.Current != null ? Detail : null;
            }
        }

        public ListsView()
        {
            InitializeComponent();
            pane = new PaneSwitch(Entries, LeftPane, SplitBar, RightPane, "List");
            List.ItemsSource = items;
            // the "remove" button inside every row
            List.AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler(OnRowButton));
            NewListName.TextChanged += (s, e) => NewListHint.Visibility = NewListName.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            Store.ListsChanged += OnStoreChanged;
        }

        void OnStoreChanged()
        {
            // keep the open page in sync when something was added elsewhere (the star of a card)
            if (Visibility == Visibility.Visible) Reload(keepSelection: true);
        }

        // ---- entry points ---------------------------------------------------------------------------------------
        public void ShowHistory() { mode = Mode.History; userList = null; pane.ShowList(); Reload(); }
        public void ShowOverview(string newScope = null) { mode = Mode.Overview; userList = null; if (newScope != null) scope = newScope; pane.ShowList(); Reload(); }
        public void ShowList(UserList l) { mode = Mode.List; userList = l; scope = Store.ScopeOf(l); pane.ShowList(); Reload(); }

        /// <summary>Which lists the overview shows: "search" or "reference".</summary>
        public string Scope { get { return scope; } }

        // a click on a row opens its card on a narrow window
        void List_MouseUp(object sender, MouseButtonEventArgs e)
        {
            if (pane.Narrow && PaneSwitch.OnItem(List, e.OriginalSource as DependencyObject) && List.SelectedItem != null) pane.ShowDetail();
        }

        List<SavedEntry> CurrentEntries()
        {
            if (mode == Mode.History) return Store.Lists.History;
            if (mode == Mode.List && userList != null) return userList.Items;
            return null;
        }

        void Reload(bool keepSelection = false)
        {
            bool overview = mode == Mode.Overview;
            bool own = mode == Mode.List && userList != null && !Store.IsDefault(userList);      // a list of the user: it can be renamed and deleted
            Overview.Visibility = overview ? Visibility.Visible : Visibility.Collapsed;
            Entries.Visibility = overview ? Visibility.Collapsed : Visibility.Visible;
            BackBtn.Visibility = mode == Mode.List ? Visibility.Visible : Visibility.Collapsed;
            RenameBtn.Visibility = own ? Visibility.Visible : Visibility.Collapsed;
            DeleteBtn.Visibility = own ? Visibility.Visible : Visibility.Collapsed;
            ClearBtn.Visibility = overview ? Visibility.Collapsed : Visibility.Visible;
            ClearBtn.Content = mode == Mode.List ? "Empty the list" : "Clear";
            StopRename();
            TitleText.Text = mode == Mode.History ? "History" : overview ? "My lists"
                           : userList != null ? userList.Name + (Store.ScopeOf(userList) == Store.ReferenceScope ? "  ·  Reference" : "") : "";

            if (overview)
            {
                painting = true;
                (scope == Store.ReferenceScope ? ScopeReference : ScopeSearch).IsChecked = true;
                painting = false;
                BuildOverview();
                return;
            }
            LoadEntries(keepSelection);
        }

        // ---- overview --------------------------------------------------------------------------------------------
        void Scope_Checked(object sender, RoutedEventArgs e)
        {
            if (painting || ListRows == null || mode != Mode.Overview) return;
            scope = sender == ScopeReference ? Store.ReferenceScope : Store.SearchScope;
            BuildOverview();
            MainWindow.Instance.NavRecord(MainWindow.Instance.ListsPlace(scope));
        }

        static string CountText(UserList l, string kind)
        {
            int n = l.Items.Count;
            if (kind == Store.ReferenceScope) return n + (n == 1 ? " article" : " articles");
            return n + (n == 1 ? " entry" : " entries");
        }

        void BuildOverview()
        {
            ListRows.Children.Clear();
            foreach (var l in Store.ListsOf(scope))
            {
                var list = l;
                var row = new Button { Style = (Style)FindResource("MenuRow"), Margin = new Thickness(0, 0, 0, 6), HorizontalContentAlignment = HorizontalAlignment.Stretch };
                var grid = new Grid();
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(30) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                // the built-in list has the star, the lists of the user the sign of a list
                var glyph = new TextBlock { Text = Store.IsDefault(list) ? "" : "", FontFamily = (System.Windows.Media.FontFamily)FindResource("IconFont"), FontSize = 16, VerticalAlignment = VerticalAlignment.Center };
                glyph.SetResourceReference(TextBlock.ForegroundProperty, Store.IsDefault(list) ? "Accent" : "FgMuted");
                grid.Children.Add(glyph);
                var nameText = Ui.Text(list.Name, 18, "Fg");
                nameText.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetColumn(nameText, 1);
                grid.Children.Add(nameText);
                string countText = CountText(list, scope);
                var count = Ui.Text(countText, 14, "FgMuted", null, new Thickness(16, 0, 0, 0));
                count.VerticalAlignment = VerticalAlignment.Center;
                System.Windows.Automation.AutomationProperties.SetName(row, list.Name + ", " + countText);
                Grid.SetColumn(count, 2);
                grid.Children.Add(count);
                row.Content = grid;
                row.Padding = new Thickness(16, 14, 18, 14);
                row.Click += (s, e) => MainWindow.Instance.OpenList(list);
                var card = Ui.Card(row, new Thickness(0, 0, 0, 10));
                card.Padding = new Thickness(2);
                ListRows.Children.Add(card);
            }
        }

        void NewList_Click(object sender, RoutedEventArgs e)
        {
            var l = Store.CreateList(NewListName.Text, scope);
            if (l == null) { NewListName.Focus(); return; }
            NewListName.Text = "";
            MainWindow.Instance.OpenList(l);
        }

        void NewList_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter) NewList_Click(sender, e);
        }

        // ---- entries ---------------------------------------------------------------------------------------------
        async void LoadEntries(bool keepSelection)
        {
            int my = ++loadToken;
            var src = CurrentEntries();
            if (src == null) return;
            var selected = keepSelection && List.SelectedItem is WordItem ? ((WordItem)List.SelectedItem).Entry : null;
            var snapshot = src.ToList();
            List<WordItem> loaded = null;
            try
            {
                if (snapshot.Any(x => x.Kind == "grammar")) await Grammar.EnsureLoaded();
                if (snapshot.Any(x => x.Kind == "article")) await Reference.EnsureLoaded();
                Func<List<WordItem>> make = () =>
                {
                    var result = new List<WordItem>();
                    foreach (var e in snapshot)
                    {
                        WordItem item = null;
                        if (e.Kind == "grammar")
                        {
                            var g = Grammar.FindTitle(e.Title) ?? Grammar.ById(e.Id);
                            if (g != null) item = WordItem.ForGrammar(g, "");
                        }
                        else if (e.Kind == "article")
                        {
                            var a = Reference.Groups.SelectMany(x => x.Articles).FirstOrDefault(x => x.Title == e.Title);
                            if (a != null) item = WordItem.ForArticle(a);
                        }
                        else
                        {
                            var tag = Engine.TagById(e.Id);
                            if (tag == null) continue;
                            if (!string.IsNullOrEmpty(e.Conj)) { tag.Conjugated = true; tag.ConjugatedText = e.Conj; }
                            if (!string.IsNullOrEmpty(e.Mark)) tag.HighlightText = e.Mark;
                            item = WordItem.From(tag);
                        }
                        if (item == null) continue;
                        item.Entry = e;
                        item.RemoveVis = Visibility.Visible;
                        result.Add(item);
                    }
                    return result;
                };
                loaded = TestSync ? make() : await Task.Run(make);
            }
            catch (Exception ex) { App.Log(ex); }
            if (my != loadToken || loaded == null) return;

            items.Clear();
            foreach (var it in loaded) items.Add(it);
            EmptyText.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (items.Count == 0) { if (!keepSelection) ClearCard(); return; }
            var again = selected == null ? null : items.FirstOrDefault(i => i.Entry.SameAs(selected));
            if (again != null) List.SelectedItem = again;
            else if (!keepSelection) { shownEntry = null; List.SelectedIndex = 0; }
        }

        void ShowCard(UIElement which)
        {
            Detail.Visibility = which == Detail ? Visibility.Visible : Visibility.Collapsed;
            if (grammarPane != null) grammarPane.Visibility = which == grammarPane ? Visibility.Visible : Visibility.Collapsed;
            if (referencePane != null) referencePane.Visibility = which == referencePane ? Visibility.Visible : Visibility.Collapsed;
        }

        void ClearCard()
        {
            shownEntry = null;
            ShowCard(Detail);
            Detail.Clear();
        }

        void List_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            var it = List.SelectedItem as WordItem;
            if (it == null || (shownEntry != null && it.Entry.SameAs(shownEntry))) return;     // the card of this entry is there already
            shownEntry = it.Entry;
            if (it.Grammar != null)
            {
                if (grammarCards == null)
                {
                    grammarCards = new GrammarView();
                    grammarPane = grammarCards.DetachCardPane();
                    Cards.Children.Add(grammarPane);
                }
                ShowCard(grammarPane);
                grammarCards.ShowEntryExternal(it.Grammar);
            }
            else if (it.Article != null)
            {
                if (referenceCards == null)
                {
                    referenceCards = new ReferenceView();
                    referencePane = referenceCards.DetachCardPane();
                    Cards.Children.Add(referencePane);
                }
                ShowCard(referencePane);
                referenceCards.ShowArticleExternal(it.Article);
            }
            else
            {
                ShowCard(Detail);
                Detail.Show(it.Tag);
            }
        }

        void OnRowButton(object sender, RoutedEventArgs e)
        {
            var b = e.OriginalSource as Button;
            var it = b == null ? null : b.Tag as WordItem;
            var src = CurrentEntries();
            if (it == null || src == null) return;
            e.Handled = true;
            bool wasShown = shownEntry != null && it.Entry.SameAs(shownEntry);
            Store.Remove(src, it.Entry);   // raises ListsChanged -> reload
            if (wasShown) ClearCard();
        }

        // ---- header buttons --------------------------------------------------------------------------------------
        void Clear_Click(object sender, RoutedEventArgs e)
        {
            var src = CurrentEntries();
            if (src == null || src.Count == 0) return;
            if (MessageBox.Show(Window.GetWindow(this), "Remove all " + src.Count + " entries from this list?", "Takoboto Neo", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            Store.Clear(src);
            ClearCard();
        }

        void Delete_Click(object sender, RoutedEventArgs e)
        {
            if (userList == null || Store.IsDefault(userList)) return;
            if (MessageBox.Show(Window.GetWindow(this), "Delete the list \"" + userList.Name + "\"?", "Takoboto Neo", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            var kind = Store.ScopeOf(userList);
            mode = Mode.Overview;               // the page is not rebuilt for the list that is going away
            Store.DeleteList(userList);
            ShowOverview(kind);
        }

        void Back_Click(object sender, RoutedEventArgs e) { ShowOverview(); MainWindow.Instance.NavRecord(MainWindow.Instance.ListsPlace(scope)); }

        // ---- rename ----------------------------------------------------------------------------------------------
        void Rename_Click(object sender, RoutedEventArgs e)
        {
            if (userList == null || Store.IsDefault(userList)) return;
            RenameBox.Text = userList.Name;
            TitleText.Visibility = Visibility.Collapsed;
            RenameBox.Visibility = Visibility.Visible;
            RenameBtn.Visibility = Visibility.Collapsed;
            RenameBox.Focus();
            RenameBox.SelectAll();
        }

        void StopRename()
        {
            RenameBox.Visibility = Visibility.Collapsed;
            TitleText.Visibility = Visibility.Visible;
            if (mode == Mode.List && userList != null && !Store.IsDefault(userList)) RenameBtn.Visibility = Visibility.Visible;
        }

        void Rename_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter) { Commit(); e.Handled = true; }
            else if (e.Key == Key.Escape) { StopRename(); e.Handled = true; }
        }

        void Rename_LostFocus(object sender, RoutedEventArgs e) { if (RenameBox.Visibility == Visibility.Visible) Commit(); }

        void Commit()
        {
            if (userList != null) { Store.RenameList(userList, RenameBox.Text); TitleText.Text = userList.Name; }
            StopRename();
        }
    }
}
