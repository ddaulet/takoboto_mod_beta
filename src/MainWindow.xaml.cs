using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace TakobotoNeo
{
    /// <summary>A view of the program that "back" and "forward" can bring back: what it is (<see cref="Key"/>, the same key = the same place), how to open it again and
    /// whether it was only made by typing (the next letter replaces such a place).</summary>
    public class Place
    {
        public string Key;
        public Action Open;
        public bool Auto;
    }

    public partial class MainWindow : Window
    {
        public static MainWindow Instance { get; private set; }

        readonly SearchView search = new SearchView();
        readonly ListsView lists = new ListsView();
        readonly ReferenceView reference = new ReferenceView();
        readonly SettingsView settings = new SettingsView();
        readonly AboutView about = new AboutView();
        UIElement[] pages;

        public MainWindow()
        {
            Instance = this;
            InitializeComponent();
            BackBtn.Content = Icons.Make(Icons.ArrowLeft, 20, null);
            FwdBtn.Content = Icons.Make(Icons.ArrowRight, 20, null);
            UpdateNavButtons();
            RandomWordBtn.Tag = Icons.MakeDice(20);
            Theme.Changed += UpdateBranding;   // the logo and the window icon follow the colour scheme
            UpdateBranding();

            pages = new UIElement[] { search, lists, reference };      // Settings and About are not pages: they open in a dialog above everything
            NavReference.Visibility = Reference.Available ? Visibility.Visible : Visibility.Collapsed;   // only when the local grammar data file is there
            foreach (var p in pages) { p.Visibility = Visibility.Collapsed; Host.Children.Add(p); }

            var s = Store.Settings;
            Width = Math.Max(MinWidth, s.Width); Height = Math.Max(MinHeight, s.Height);
            if (s.Left >= 0 && s.Top >= 0 &&
                s.Left < SystemParameters.VirtualScreenWidth - 80 && s.Top < SystemParameters.VirtualScreenHeight - 80)
            {
                WindowStartupLocation = WindowStartupLocation.Manual; Left = s.Left; Top = s.Top;
            }
            else WindowStartupLocation = WindowStartupLocation.CenterScreen;
            if (s.Maximized) WindowState = WindowState.Maximized;

            SourceInitialized += (a, b) => Theme.ApplyToWindow(this);
            Closing += (a, b) => SaveWindow();
            Loaded += (a, b) => search.FocusBox();
            ApplyScale();
            SizeChanged += (a, b) => { UpdateDialogSize(); if (WindowState == WindowState.Maximized) UpdateWindowFrame(); };
            PreviewMouseWheel += OnWheel;
            PreviewKeyDown += OnKey;
            PreviewMouseDown += OnMouseNav;
            PreviewTextInput += OnTextInput;
            ready = true;
            Show(search);
        }

        // ---- the window has its own title bar (WindowChrome): minimise / maximise / close are buttons of ours --------------------------------------------------
        void Min_Click(object sender, RoutedEventArgs e) { WindowState = WindowState.Minimized; }
        void Max_Click(object sender, RoutedEventArgs e) { WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized; }
        void CloseWin_Click(object sender, RoutedEventArgs e) { Close(); }
        void Window_StateChanged(object sender, EventArgs e) { UpdateWindowFrame(); }

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)] struct WRECT { public int Left, Top, Right, Bottom; }
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)] struct WMONITORINFO { public int cbSize; public WRECT rcMonitor, rcWork; public uint dwFlags; }
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr monitor, ref WMONITORINFO info);

        /// <summary>The glyph of the maximise button, and: a maximised window without a system title bar reaches beyond the usable area of the screen by the width of its
        /// (invisible) frame - the content is pulled back by exactly that much, so that nothing (the window buttons!) is cut off.</summary>
        void UpdateWindowFrame()
        {
            bool max = WindowState == WindowState.Maximized;
            MaxBtn.Content = max ? "" : "";
            MaxBtn.ToolTip = max ? "Restore" : "Maximize";
            if (!max) { WindowFrame.Margin = new Thickness(0); return; }
            double ox = 0, oy = 0;
            try
            {
                var hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
                var src = PresentationSource.FromVisual(this);
                var info = new WMONITORINFO { cbSize = System.Runtime.InteropServices.Marshal.SizeOf(typeof(WMONITORINFO)) };
                if (hwnd != IntPtr.Zero && src != null && src.CompositionTarget != null && GetMonitorInfo(MonitorFromWindow(hwnd, 2), ref info))
                {
                    var m = src.CompositionTarget.TransformFromDevice;
                    var tl = m.Transform(new Point(info.rcWork.Left, info.rcWork.Top));
                    var br = m.Transform(new Point(info.rcWork.Right, info.rcWork.Bottom));
                    ox = Math.Max(0, (ActualWidth - (br.X - tl.X)) / 2);
                    oy = Math.Max(0, (ActualHeight - (br.Y - tl.Y)) / 2);
                }
            }
            catch (Exception ex) { App.Log(ex); }
            WindowFrame.Margin = new Thickness(ox, oy, ox, oy);
        }

        void UpdateBranding()
        {
            try
            {
                AppIcon.Source = Schemes.Logo(Theme.IsDark);       // the icon in the title bar follows the colour scheme
                var icon = Schemes.WindowIcon();
                if (icon != null) Icon = icon;
            }
            catch (Exception ex) { App.Log(ex); }
        }

        void SaveWindow()
        {
            var s = Store.Settings;
            var r = RestoreBounds;
            if (r.IsEmpty || double.IsInfinity(r.Width) || double.IsInfinity(r.Left) || r.Width < 100 || r.Height < 100) return;   // a window that was never shown has no bounds
            s.Maximized = WindowState == WindowState.Maximized;
            s.Width = r.Width; s.Height = r.Height; s.Left = r.Left; s.Top = r.Top;
            Store.SaveSettings();
        }

        void Show(UIElement page)
        {
            foreach (var p in pages) p.Visibility = p == page ? Visibility.Visible : Visibility.Collapsed;
            PaintPanelButtons();
        }

        bool ready, restoring;
        RadioButton lastNav, pageNav;
        int lastNavTick;

        // Checked fires for keyboard / screen-reader selection, Click for the mouse (also when the item is already
        // checked, e.g. going back from a list to the overview). A mouse click raises both: ignore the duplicate.
        void Nav_Changed(object sender, RoutedEventArgs e) { Navigate((RadioButton)sender); }

        // ---- back / forward over the whole program ------------------------------------------------------------------------------------------
        // Every view that was shown is a PLACE (a word card of a search, a construction, an article of the Reference, History, a list ...): the pages tell
        // their places to NavRecord; the arrows at the top (Alt+Left / Alt+Right, the side buttons of the mouse) walk along them, whatever page is open.
        readonly List<Place> places = new List<Place>();
        int placePos = -1;
        bool navigating;

        /// <summary>True while a place is being brought back (the pages must not record it again).</summary>
        public bool Navigating { get { return navigating; } }

        public void NavRecord(Place p)
        {
            if (p == null || navigating) return;
            if (placePos >= 0 && placePos < places.Count)
            {
                var cur = places[placePos];
                if (cur.Key == p.Key) { if (!p.Auto) cur.Auto = false; cur.Open = p.Open; UpdateNavButtons(); return; }
                if (cur.Auto && p.Auto) { places[placePos] = p; places.RemoveRange(placePos + 1, places.Count - placePos - 1); UpdateNavButtons(); return; }   // typing on: the same place
                places.RemoveRange(placePos + 1, places.Count - placePos - 1);   // a new place: what was "forward" is gone
            }
            places.Add(p);
            if (places.Count > 200) places.RemoveAt(0);
            placePos = places.Count - 1;
            UpdateNavButtons();
        }

        void GoPlace(int i)
        {
            if (i < 0 || i >= places.Count || DialogOpen) return;
            placePos = i;
            navigating = true;
            try { places[i].Open(); } catch (Exception ex) { App.Log(ex); } finally { navigating = false; }
            UpdateNavButtons();
        }

        public void NavBack() { GoPlace(placePos - 1); }
        public void NavForward() { GoPlace(placePos + 1); }
        void NavBack_Click(object sender, RoutedEventArgs e) { NavBack(); }
        void NavForward_Click(object sender, RoutedEventArgs e) { NavForward(); }

        void UpdateNavButtons()
        {
            bool back = placePos > 0, fwd = placePos >= 0 && placePos < places.Count - 1;
            BackBtn.IsEnabled = back; BackBtn.Opacity = back ? 1 : 0.3;
            FwdBtn.IsEnabled = fwd; FwdBtn.Opacity = fwd ? 1 : 0.3;
        }

        /// <summary>Make a page the open one without recording a place (a place is being brought back).</summary>
        void ActivatePage(RadioButton rb, UIElement page)
        {
            restoring = true;
            try { rb.IsChecked = true; } finally { restoring = false; }
            pageNav = rb;
            PageTitle.Text = (rb.Content as string) ?? "";
            Show(page);
        }

        /// <summary>A page opened FOR a target (a word, a construction, an article of a link): only the target becomes a place of the arrows - what the page
        /// showed before is no step, so one "back" returns to where the link was.</summary>
        void SwitchTo(RadioButton rb, UIElement page) { SetMenu(false); ActivatePage(rb, page); }

        public void ActivateSearch() { ActivatePage(NavSearch, search); }
        public void ActivateReference() { ActivatePage(NavReference, reference); }

        Place PlaceOf(RadioButton rb)
        {
            if (rb == NavSearch) return search.CurrentPlace();
            if (rb == NavReference) return reference.CurrentPlace();
            if (rb == NavHistory) return new Place { Key = "lists|history", Open = () => { ActivatePage(NavHistory, lists); lists.ShowHistory(); } };
            if (rb == NavLists) return ListsPlace(lists.Scope);
            return null;
        }

        /// <summary>The overview of "My lists" (of the search or of the reference) as a place of the arrows.</summary>
        public Place ListsPlace(string scope)
        {
            return new Place { Key = "lists|overview|" + scope, Open = () => { ActivatePage(NavLists, lists); lists.ShowOverview(scope); } };
        }

        // ---- the side panel is a menu: the button opens it over the page, a click anywhere else (or Esc, or a choice) lets it slide back --------
        // The width that counts is the width inside the zoom of the interface, so a bigger text size makes the window "narrow" earlier, like on a phone.
        const double NarrowBelow = 900;
        bool narrowWindow, laidOut, menuOpen;

        void Main_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            double w = Main.ActualWidth;
            if (w <= 0) return;
            bool narrow = w < NarrowBelow;
            if (laidOut && narrow == narrowWindow) return;
            laidOut = true; narrowWindow = narrow;
            PaintPanelButtons();
        }

        /// <summary>The ONE button that opens the panel: left of the search box on Search and Reference; in the title bar on the pages that have no search
        /// box, and on a narrow window (where a card covers the box).</summary>
        void PaintPanelButtons()
        {
            if (!laidOut) return;
            bool boxPage = search.Visibility == Visibility.Visible || reference.Visibility == Visibility.Visible;
            MenuBtn.Visibility = narrowWindow || !boxPage ? Visibility.Visible : Visibility.Collapsed;
            PageTitle.Visibility = narrowWindow ? Visibility.Visible : Visibility.Collapsed;
            search.SetPanelHidden(!narrowWindow, true);
            reference.SetPanelHidden(!narrowWindow);
        }

        public void ToggleMenu() { SetMenu(!menuOpen); }
        void Menu_Click(object sender, RoutedEventArgs e) { ToggleMenu(); }
        void DrawerScrim_Click(object sender, MouseButtonEventArgs e) { SetMenu(false); e.Handled = true; }

        void SetMenu(bool open)
        {
            if (menuOpen == open) return;
            menuOpen = open;
            var slide = Sidebar.RenderTransform as System.Windows.Media.TranslateTransform;
            if (slide == null) Sidebar.RenderTransform = slide = new System.Windows.Media.TranslateTransform();
            DrawerScrim.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            if (!IsLoaded) { Sidebar.Visibility = open ? Visibility.Visible : Visibility.Collapsed; return; }      // the render test: no movement
            if (open) Sidebar.Visibility = Visibility.Visible;
            var move = new System.Windows.Media.Animation.DoubleAnimation(open ? -Sidebar.Width : 0, open ? 0 : -Sidebar.Width, TimeSpan.FromMilliseconds(160))
                       { EasingFunction = new System.Windows.Media.Animation.CubicEase() };
            if (!open) move.Completed += (s, e) => { if (!menuOpen) Sidebar.Visibility = Visibility.Collapsed; };
            slide.BeginAnimation(System.Windows.Media.TranslateTransform.XProperty, move);
        }

        void Navigate(RadioButton rb)
        {
            if (!ready || restoring) return;
            int now = Environment.TickCount;
            if (rb == lastNav && now - lastNavTick < 250) return;
            lastNav = rb; lastNavTick = now;
            SetMenu(false);
            if (rb != NavSettings && rb != NavAbout) PageTitle.Text = (rb.Content as string) ?? "";
            if (rb == NavSettings) { OpenDialog(settings, "Settings", 780); return; }
            if (rb == NavAbout) { OpenDialog(about, "About Takoboto Neo", 620); return; }
            pageNav = rb;
            if (rb == NavSearch) { Show(search); search.FocusBox(); }
            else if (rb == NavReference) { Show(reference); }
            else if (rb == NavHistory) { lists.ShowHistory(); Show(lists); }
            else if (rb == NavLists) { lists.ShowOverview(); Show(lists); }
            NavRecord(PlaceOf(rb));
        }

        // ---- the dialog (Settings, About) -----------------------------------------------------------------------------------
        double dialogWidth = 780;

        bool DialogOpen { get { return Overlay.Visibility == Visibility.Visible; } }

        void OpenDialog(UserControl view, string title, double width)
        {
            if (view == settings) settings.SyncScale();
            DialogHost.Content = view;
            DialogTitle.Text = title;
            dialogWidth = width;
            Overlay.Visibility = Visibility.Visible;
            UpdateDialogSize();
        }

        void CloseDialog()
        {
            if (!DialogOpen) return;
            Overlay.Visibility = Visibility.Collapsed;
            DialogHost.Content = null;
            // the item of the page we came from is marked again (the sidebar showed Settings / About while the dialog was open)
            restoring = true;
            try { if (pageNav != null) pageNav.IsChecked = true; else { NavSettings.IsChecked = false; NavAbout.IsChecked = false; } } finally { restoring = false; }
            if (search.Visibility == Visibility.Visible) search.FocusBox();
        }

        void CloseDialog_Click(object sender, RoutedEventArgs e) { CloseDialog(); }
        void Scrim_Click(object sender, MouseButtonEventArgs e) { CloseDialog(); e.Handled = true; }
        void Dialog_MouseDown(object sender, MouseButtonEventArgs e) { e.Handled = true; }   // a click inside is not a click on the scrim

        /// <summary>The dialog is as tall as its content, but never taller than the window (then it scrolls).</summary>
        void UpdateDialogSize()
        {
            double z = Zoom.ScaleX <= 0 ? 1 : Zoom.ScaleX;
            double h = (ActualHeight > 0 ? ActualHeight : Height) - TitleBar.Height, w = ActualWidth > 0 ? ActualWidth : Width;
            Dialog.MaxHeight = Math.Max(240, h / z - 64);
            Dialog.Width = Math.Max(250, Math.Min(dialogWidth, w / z - 40));
        }

        // ---- the size of the whole interface (like the zoom of a browser) ---------------------------------------------------------
        public static readonly int[] ScaleSteps = { 50, 60, 70, 75, 80, 85, 90, 100, 110, 125, 150, 175, 200 };
        public const int DefaultScale = 85;

        void ApplyScale()
        {
            int p = Math.Max(50, Math.Min(200, Store.Settings.UiScale));
            Zoom.ScaleX = Zoom.ScaleY = p / 100.0;
            UpdateDialogSize();
        }

        public void SetScale(int percent)
        {
            Store.Settings.UiScale = Math.Max(50, Math.Min(200, percent));
            Store.SaveSettings();
            ApplyScale();
        }

        void ZoomStep(int direction)    // +1 bigger, -1 smaller, 0 the usual size
        {
            int now = Store.Settings.UiScale;
            if (direction == 0) { SetScale(DefaultScale); return; }
            int next = now;
            if (direction > 0) next = ScaleSteps.FirstOrDefault(p => p > now);
            else next = ScaleSteps.LastOrDefault(p => p < now);
            if (next != 0) SetScale(next);
        }

        void OnWheel(object sender, MouseWheelEventArgs e)
        {
            if (Keyboard.Modifiers != ModifierKeys.Control || DialogOpen) return;
            ZoomStep(e.Delta > 0 ? 1 : -1);
            e.Handled = true;
        }

        /// <summary>The Chinese switch of the grammar page changed.</summary>
        public void RefreshGrammar() { search.RefreshGrammar(); }

        /// <summary>Open the card of a grammar construction (from a word card).</summary>
        public void OpenGrammar(int id)
        {
            SwitchTo(NavSearch, search);
            search.OpenGrammarEntry(id);
        }

        /// <summary>Used by other pages: jump to the search page with some text.</summary>
        public void OpenSearch(string text)
        {
            SwitchTo(NavSearch, search);
            search.SetQuery(text);
        }

        public void RefreshSearch() { search.Refresh(); }

        void RandomWord_Click(object sender, RoutedEventArgs e) { SetMenu(false); OpenRandom(); }

        // ---- the search of everything (the box at the top of the sidebar) and the other sections for a text ------------------------------------





        /// <summary>The Grammar section with the construction of this name opened.</summary>
        public void OpenGrammarTitle(string title) { SwitchTo(NavSearch, search); search.OpenGrammarTitle(title); }


        /// <summary>The Reference section with a text in its search box.</summary>
        public void OpenReferenceSearch(string text) { NavReference.IsChecked = true; Show(reference); reference.SetQuery(text); }

        /// <summary>For the render test (Services\RenderTest.cs): the index of all words on the search page.</summary>
        public void TestIndex() { search.ShowIndexNow(); }
        public void TestJump(string kana) { search.TestJump(kana); }
        public void TestHome() { search.TestHome(); }
        public void TestSearch(string text, int mode) { NavSearch.IsChecked = true; Show(search); search.TestSearch(text, mode); }
        public void TestMenu() { SetMenu(true); }
        public string TestPlaces() { return "at " + placePos + " of [" + string.Join("  ;  ", places.Select(p => p.Key)) + "], page " + (reference.Visibility == Visibility.Visible ? "Reference" : search.Visibility == Visibility.Visible ? "Search" : "other"); }
        public void TestLists(string scope) { ActivatePage(NavLists, lists); lists.ShowOverview(scope); }
        public void TestList(string scope) { ActivatePage(NavLists, lists); lists.ShowList(Store.DefaultList(scope)); }
        public void TestExampleKeys() { var c = (IKeyCard)reference; c.HandleExampleKey(Key.Down); c.HandleExampleKey(Key.Down); }
        public void TestDetail() { search.TestDetail(); }

        /// <summary>For the render test: the Grammar page with this construction opened.</summary>
        /// <summary>Open an article of the Reference section (a term link).</summary>
        public void OpenReference(string term) { SwitchTo(NavReference, reference); reference.OpenTerm(term); }

        public void TestReference(string term) { NavReference.IsChecked = true; Show(reference); reference.OpenTerm(term); }

        public void TestGrammar(string title, string tab = null) { NavSearch.IsChecked = true; Show(search); search.OpenGrammarTitle(title, tab ?? ""); }

        /// <summary>Build the card of the open word again (e.g. after the furigana setting changed).</summary>
        public void RefreshCard() { search.RefreshCard(); }

        /// <summary>Random word: a click on the button under "Search", or Ctrl+R.</summary>
        public void OpenRandom()
        {
            SwitchTo(NavSearch, search);
            search.OpenRandom();
        }

        /// <summary>Open one dictionary entry in the search page (used by the word preview pop-up).</summary>
        public void OpenWord(WordTag tag, string queryText)
        {
            SwitchTo(NavSearch, search);
            search.OpenWord(tag, queryText);
        }

        /// <summary>Command line (mainly for testing):  --theme dark|light  --page search|reference|history|lists|settings|about
        /// --search text  --radicals "a,b"  --tab dict|sents|words|forms|chars|strokes  --scroll N</summary>
        public void ApplyArgs(string[] args)
        {
            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i], v = i + 1 < args.Length ? args[i + 1] : null;
                if (a == "--theme" && v != null) { Theme.Apply(v); i++; }
                else if (a == "--scheme" && v != null) { i++; Store.Settings.Scheme = v; Theme.Apply(Theme.IsDark ? "dark" : "light"); }
                else if (a == "--tab" && v != null) { i++; WordView.TestTab = v; }
                else if (a == "--scroll" && v != null) { i++; double d; if (double.TryParse(v, out d)) WordView.TestScroll = d; }
                else if (a == "--word-test" && v != null) { i++; WordTest(v); }
                else if (a == "--handwrite" && v != null && v.Length > 0) { i++; search.TestHandwrite(v[0]); }
                else if (a == "--pick" && v != null) { i++; search.TestPick(v.Split(',').Select(int.Parse).ToArray()); }
                else if (a == "--layout" && v != null) { i++; search.TestLayout(v); }
                else if (a == "--preview" && v != null)   // the pop-up for this text, as if it had been selected, a few seconds after start
                {
                    i++; string pv = v;
                    var tm = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
                    tm.Tick += (s, e) => { tm.Stop(); Preview.ShowForSelection(pv); };
                    tm.Start();
                }
                else if (a == "--mode-clicks" && v != null) { i++; search.TestModeClicks(v.Split(',')); }
                else if (a == "--type" && v != null) { i++; TypeTest(v); }
                else if (a == "--page" && v != null)
                {
                    i++;
                    var map = new System.Collections.Generic.Dictionary<string, RadioButton>
                    { { "search", NavSearch }, { "reference", NavReference }, { "history", NavHistory }, { "lists", NavLists }, { "settings", NavSettings }, { "about", NavAbout } };
                    RadioButton rb;
                    if (map.TryGetValue(v, out rb)) { rb.IsChecked = true; Navigate(rb); }
                }
                else if (a == "--search" && v != null) { i++; OpenSearch(v); }
                else if (a == "--radicals" && v != null) { i++; NavSearch.IsChecked = true; Show(search); search.ShowRadicals(v.Split(',')); }
            }
        }

        /// <summary>--word-test click:食事  or  select:食事 : a few seconds after start, click / select that word of a sentence
        /// in the open card (lets the automated tests exercise the preview pop-up without a real mouse).</summary>
        void WordTest(string what)
        {
            bool click = what.StartsWith("click:");
            string word = what.Substring(what.IndexOf(':') + 1);
            var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
            t.Tick += (s, e) =>
            {
                t.Stop();
                var q = new System.Collections.Generic.Queue<DependencyObject>();
                q.Enqueue(this);
                while (q.Count > 0)
                {
                    var o = q.Dequeue();
                    var st = o as SelText;
                    if (st != null && st.Probe(word, click)) return;
                    for (int i = 0, n = System.Windows.Media.VisualTreeHelper.GetChildrenCount(o); i < n; i++) q.Enqueue(System.Windows.Media.VisualTreeHelper.GetChild(o, i));
                }
            };
            t.Start();
        }

        /// <summary>--type text : a moment after start, "type" the text letter by letter as if it came from the keyboard
        /// (goes through the same path as keys pressed anywhere on the search page).</summary>
        void TypeTest(string text)
        {
            var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            t.Tick += (s, e) =>
            {
                t.Stop();
                foreach (char c in text) search.TypeFromAnywhere(c.ToString());
            };
            t.Start();
        }

        public void OpenList(UserList l)
        {
            ActivatePage(NavLists, lists);
            lists.ShowList(l);
            string name = l.Name, scope = Store.ScopeOf(l);
            NavRecord(new Place { Key = "lists|list|" + scope + "|" + name, Open = () =>
            {
                var u = Store.ListsOf(scope).FirstOrDefault(x => x.Name == name);
                ActivatePage(NavLists, lists);
                if (u != null) lists.ShowList(u); else lists.ShowOverview(scope);
            } });
        }

        // ---- on Search and Reference every key goes to the search box of the page, wherever the focus is ------------------------------
        /// <summary>The page with a search box that is open (null on the other pages).</summary>
        ITypingPage Typing { get { return search.Visibility == Visibility.Visible ? (ITypingPage)search : reference.Visibility == Visibility.Visible ? reference : null; } }

        /// <summary>The card that is shown on the open page, for the keys of cards.</summary>
        IKeyCard ShownCard
        {
            get
            {
                if (search.Visibility == Visibility.Visible) return search.ActiveCard;
                if (reference.Visibility == Visibility.Visible) return reference.ActiveCard;
                return lists.Visibility == Visibility.Visible ? lists.ActiveCard : null;
            }
        }

        static bool IsTextEntry(IInputElement f)
        {
            return f is System.Windows.Controls.TextBox || f is PasswordBox || (f is ComboBox && ((ComboBox)f).IsEditable);
        }

        void OnTextInput(object sender, TextCompositionEventArgs e)
        {
            var page = Typing;
            if (DialogOpen || page == null || string.IsNullOrEmpty(e.Text) || char.IsControl(e.Text[0])) return;
            var f = Keyboard.FocusedElement;
            if (IsTextEntry(f)) return;   // already typing into a box
            // a space presses the focused button / selects the focused row: leave it to them
            if (e.Text.Trim().Length == 0 && (f is System.Windows.Controls.Primitives.ButtonBase || f is ListBoxItem)) return;
            e.Handled = true;
            if (page.TakeFirstKey()) return;       // the box holds a text: the first key only selects it (the next one replaces it)
            page.TypeFromAnywhere(e.Text);
        }

        // back / forward between the cards: Alt+Left / Alt+Right, or the side buttons of the mouse
        void OnMouseNav(object sender, MouseButtonEventArgs e)
        {
            if (DialogOpen) return;
            if (e.ChangedButton == MouseButton.XButton1) { NavBack(); e.Handled = true; }
            else if (e.ChangedButton == MouseButton.XButton2) { NavForward(); e.Handled = true; }
        }

        void OnKey(object sender, KeyEventArgs e)
        {
            if (DialogOpen)
            {
                if (e.Key == Key.Escape) { CloseDialog(); e.Handled = true; }
                return;       // nothing else works behind the dialog
            }
            if (e.Key == Key.Escape && menuOpen) { SetMenu(false); e.Handled = true; return; }
            if (Keyboard.Modifiers == ModifierKeys.Alt)
            {
                var k = e.Key == Key.System ? e.SystemKey : e.Key;
                if (k == Key.Left) { NavBack(); e.Handled = true; return; }
                if (k == Key.Right) { NavForward(); e.Handled = true; return; }
            }
            // keys of the pages, whatever has the keyboard: Up / Down move along the list of Search / Reference (their boxes do it themselves); Tab / Shift+Tab switch the
            // tabs of the open card (a greyed tab is skipped); Ctrl+Down / Ctrl+Up (PageDown / PageUp) select the next / previous example sentence of the card
            // (shaded), Space reads it, Esc lets it go; Left / Right stay with the caret of the box
            var page = Typing;
            {
                var f = Keyboard.FocusedElement;
                var mods = Keyboard.Modifiers;
                bool otherText = IsTextEntry(f) && !(page != null && page.OwnsFocus(f));       // another text box (rename a list ...): the keys belong to it
                bool inList = f is ListBoxItem || f is ListBox;
                if (mods == ModifierKeys.None && page != null && !IsTextEntry(f) && !inList && (e.Key == Key.Up || e.Key == Key.Down))
                { page.MoveSelection(e.Key == Key.Down ? 1 : -1); e.Handled = true; return; }
                var card = ShownCard;
                if (card != null && !otherText)
                {
                    if (e.Key == Key.Tab && (mods == ModifierKeys.None || mods == ModifierKeys.Shift))
                    {
                        if (card.NextTab(mods == ModifierKeys.Shift ? -1 : 1)) { e.Handled = true; return; }
                    }
                    // the example sentences of the card: Ctrl+Down / Ctrl+Up (or PageDown / PageUp) - the next / previous one
                    if ((mods == ModifierKeys.Control && (e.Key == Key.Down || e.Key == Key.Up)) || (mods == ModifierKeys.None && (e.Key == Key.PageDown || e.Key == Key.PageUp)))
                    {
                        if (card.HandleExampleKey(e.Key == Key.Down || e.Key == Key.PageDown ? Key.Down : Key.Up)) { e.Handled = true; return; }
                    }
                    if (mods == ModifierKeys.None)
                    {
                        if (e.Key == Key.Space && card.HasExampleSelection && card.HandleExampleKey(Key.Space)) { e.Handled = true; return; }
                        if (e.Key == Key.Escape && card.HasExampleSelection) { card.ClearExampleSelection(); e.Handled = true; return; }
                    }
                }
            }
            if (Keyboard.Modifiers == ModifierKeys.None && page != null && !IsTextEntry(Keyboard.FocusedElement)
                && (e.Key == Key.Back || e.Key == Key.Delete || e.Key == Key.Left || e.Key == Key.Right || e.Key == Key.Home || e.Key == Key.End))
            {
                // any of these keys with the keyboard somewhere else: the search box takes the keyboard and its text is selected (nothing is deleted or typed yet)
                if (!page.TakeFirstKey() && e.Key == Key.Back) page.BackspaceFromAnywhere();
                e.Handled = true;
                return;
            }
            if (Keyboard.Modifiers != ModifierKeys.Control) return;
            switch (e.Key)
            {
                case Key.F: case Key.L:       // to the search box: of the Reference when it is open, else of the search
                    if (reference.Visibility == Visibility.Visible) reference.FocusBox(); else { NavSearch.IsChecked = true; Navigate(NavSearch); }
                    e.Handled = true; break;
                case Key.D1: NavSearch.IsChecked = true; Navigate(NavSearch); e.Handled = true; break;
                case Key.D2: NavHistory.IsChecked = true; Navigate(NavHistory); e.Handled = true; break;
                case Key.D4: NavLists.IsChecked = true; Navigate(NavLists); e.Handled = true; break;
                case Key.D5: NavSearch.IsChecked = true; Show(search); search.ShowRadicals(); e.Handled = true; break;   // search by radical
                case Key.D7: if (Reference.Available) { NavReference.IsChecked = true; Navigate(NavReference); e.Handled = true; } break;
                case Key.R: OpenRandom(); e.Handled = true; break;
                case Key.OemPlus: case Key.Add: ZoomStep(1); e.Handled = true; break;       // the size of the interface
                case Key.OemMinus: case Key.Subtract: ZoomStep(-1); e.Handled = true; break;
                case Key.D0: case Key.NumPad0: ZoomStep(0); e.Handled = true; break;
            }
        }
    }
}
