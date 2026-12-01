using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace TakobotoNeo
{
    /// <summary>The small pop-up that shows what a word is - reading and meaning - right where you clicked or
    /// selected it. A selected word (or a few kana that several words are written with) shows ALL the entries it can be:
    /// as a list, the first ones of the dictionary first. Clicking an entry opens it. The pop-up opens below the mouse
    /// pointer, or ABOVE it when there is not enough room below (near the bottom of the screen).</summary>
    public static class Preview
    {
        static Popup current;
        const int MaxEntries = 40;

        // ---- entry points --------------------------------------------------------------------------------------------
        static string lastText; static int lastTick;

        /// <summary>The user selected some text.</summary>
        /// <summary>The writings and readings of the word whose card is open: selecting them in that card shows no preview (the card IS that word).</summary>
        public static HashSet<string> OwnTexts;

        public static void ShowForSelection(string selected)
        {
            string text = (selected ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
            if (text.Length == 0 || text.Length > 40 || !text.Any(char.IsLetterOrDigit)) return;
            if (OwnTexts != null && OwnTexts.Contains(text)) return;
            // a selection can be reported twice (mouse released, then "selection settled"): show it once
            int now = Environment.TickCount;
            if (text == lastText && now - lastTick < 1500) return;
            lastText = text; lastTick = now;
            ShowEntries(text);
        }

        const int MaxWordLength = 10;     // the longest piece of a selection that is looked up as a word

        /// <summary>Everything the selected text can be: the whole selection as a word (also a conjugated form), then every piece of it that is a word - from every
        /// place of the selection, the longest first - each piece with all its entries. Only exact matches: entries that merely look similar are never shown.
        /// One entry is shown as a card, several as a list grouped by the piece of the selection they are for.</summary>
        static async void ShowEntries(string text)
        {
            var cursor = CursorDips();   // where the mouse is NOW (it may have moved when the lookup is done)
            List<KeyValuePair<string, List<WordTag>>> groups = null;
            try { groups = await Task.Run(() => ScanAll(text)); }
            catch (Exception ex) { App.Log(ex); }
            if (groups == null || groups.Count == 0) return;
            if (groups.Count == 1 && groups[0].Value.Count == 1) OpenOne(groups[0].Value[0], WordItem.From(groups[0].Value[0]), cursor);
            else OpenGroups(text, groups, cursor);
        }

        static bool IsKanaOnly(string s)
        {
            foreach (char c in s) if (!((c >= '\u3041' && c <= '\u30ff') || c == '\u30fc')) return false;
            return s.Length > 0;
        }

        static bool WordLike(string s)
        {
            foreach (char c in s) if (!(char.IsLetterOrDigit(c) || c == '\u3005' || c == '\u30fc')) return false;     // punctuation, quotes, spaces: not a word
            return true;
        }

        internal static List<KeyValuePair<string, List<WordTag>>> ScanAll(string text)
        {
            var result = new List<KeyValuePair<string, List<WordTag>>>();
            var seen = new HashSet<int>();
            int total = 0;
            var whole = Engine.LookupAll(text, MaxEntries);
            foreach (var t in whole) seen.Add(t.WordId);
            if (whole.Count > 0) { result.Add(new KeyValuePair<string, List<WordTag>>(text, whole)); total += whole.Count; }
            if (text.Length < 2) return result;
            for (int start = 0; start < text.Length && total < MaxEntries; start++)
                for (int len = Math.Min(text.Length - start, MaxWordLength); len >= 1 && total < MaxEntries; len--)
                {
                    if (start == 0 && len == text.Length) continue;      // the whole selection is done above
                    string piece = text.Substring(start, len);
                    if (!WordLike(piece)) continue;
                    bool kana = IsKanaOnly(piece);
                    if (kana && len == 1) continue;                      // one kana is not a word to look for
                    var tags = Engine.LookupExact(piece, 12)
                        .Where(t => !(kana && len <= 3 && t.Conjugated))  // a short kana piece as a conjugated form of everything (まし, かった ...) is noise
                        .Where(t => seen.Add(t.WordId)).ToList();
                    if (tags.Count > 0) { result.Add(new KeyValuePair<string, List<WordTag>>(piece, tags)); total += tags.Count; }
                }
            return result;
        }

        /// <summary>The word of an example sentence (written + reading): the entry with that reading, as a card.</summary>
        public static async void ShowWord(string text, string reading)
        {
            var cursor = CursorDips();
            WordTag tag = null;
            try { tag = await Task.Run(() => Engine.Lookup(text, reading)); }
            catch (Exception ex) { App.Log(ex); }
            if (tag == null) return;
            OpenOne(tag, WordItem.From(tag), cursor);
        }

        // ---- the pop-up ---------------------------------------------------------------------------------------------
        static void OpenOne(WordTag tag, WordItem item, Point cursor)
        {
            var box = BuildOne(tag, item);
            var pop = Show(box, cursor);
            box.Cursor = Cursors.Hand;
            box.MouseLeftButtonUp += (s, e) => { pop.IsOpen = false; MainWindow.Instance.OpenWord(tag, item.Main); };
        }

        /// <summary>For the render test: the pop-up of one entry as an element.</summary>
        internal static UIElement TestOne(WordTag tag) { return BuildOne(tag, WordItem.From(tag)); }

        /// <summary>For the render test: the pop-up of several entries as an element.</summary>
        internal static UIElement TestList(string text, List<WordTag> tags) { return BuildGroups(text, new List<KeyValuePair<string, List<WordTag>>> { new KeyValuePair<string, List<WordTag>>(text, tags) }, () => { }); }

        /// <summary>For the render test: the pop-up of a long selection (every word that can be read in it).</summary>
        internal static UIElement TestSelection(string text) { return BuildGroups(text, ScanAll(text), () => { }); }

        static Border BuildOne(WordTag tag, WordItem item)
        {
            var stack = new StackPanel { Margin = new Thickness(16, 12, 16, 12) };
            var head = new WrapPanel();
            head.Children.Add(Label(item.Main, 24, "Fg", true, new Thickness(0, 0, 12, 0)));
            if (!string.IsNullOrEmpty(item.Reading)) head.Children.Add(Label(item.Reading, 16, "FgMuted", true, new Thickness(0, 0, 0, 0), VerticalAlignment.Bottom));
            stack.Children.Add(WithSpeaker(head, tag, item));
            if (!string.IsNullOrEmpty(item.Conjugation))
                stack.Children.Add(Label(item.Conjugation, 12.5, "FgMuted", false, new Thickness(0, 2, 0, 0)));
            var meaning = Label(item.Meaning, 14.5, "Fg", false, new Thickness(0, 6, 0, 0));
            meaning.TextWrapping = TextWrapping.Wrap;
            meaning.TextTrimming = TextTrimming.CharacterEllipsis;
            meaning.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
            meaning.LineHeight = 20;
            meaning.MaxHeight = 80;
            stack.Children.Add(meaning);

            return Box(stack, 220, 380);
        }

        /// <summary>The entries of the selection, as a list grouped by the piece of the selection they are for (every row: the word, the loudspeaker, a click opens the entry).</summary>
        static void OpenGroups(string text, List<KeyValuePair<string, List<WordTag>>> groups, Point cursor)
        {
            Popup pop = null;
            var box = BuildGroups(text, groups, () => { if (pop != null) pop.IsOpen = false; });
            pop = Show(box, cursor);
        }

        static Border BuildGroups(string text, List<KeyValuePair<string, List<WordTag>>> groups, Action close)
        {
            var rows = new StackPanel();
            int total = 0;
            foreach (var g in groups)
            {
                if (groups.Count > 1 || g.Key != text)
                {
                    var cap = Label(g.Key, 13, "Accent", true, new Thickness(16, 8, 16, 0));
                    cap.FontWeight = FontWeights.SemiBold;
                    rows.Children.Add(cap);
                }
                foreach (var tag in g.Value)
                {
                    total++;
                    var item = WordItem.From(tag);
                    var row = new StackPanel { Margin = new Thickness(0) };
                    var head = new WrapPanel();
                    head.Children.Add(Label(item.Main, 20, "Fg", true, new Thickness(0, 0, 10, 0)));
                    if (!string.IsNullOrEmpty(item.Reading)) head.Children.Add(Label(item.Reading, 14, "FgMuted", true, new Thickness(0), VerticalAlignment.Bottom));
                    row.Children.Add(WithSpeaker(head, tag, item));
                    if (!string.IsNullOrEmpty(item.Conjugation)) row.Children.Add(Label(item.Conjugation, 12, "FgMuted", false, new Thickness(0, 1, 0, 0)));
                    var meaning = Label(item.Meaning, 13.5, "FgMuted", false, new Thickness(0, 1, 0, 0));
                    meaning.TextTrimming = TextTrimming.CharacterEllipsis;
                    meaning.TextWrapping = TextWrapping.NoWrap;
                    row.Children.Add(meaning);

                    var cell = new Border { Padding = new Thickness(16, 6, 16, 6), Cursor = Cursors.Hand, Background = Brushes.Transparent, Child = row };
                    var tagCopy = tag; var itemCopy = item;
                    cell.MouseEnter += (s, e) => cell.SetResourceReference(Border.BackgroundProperty, "HoverBg");
                    cell.MouseLeave += (s, e) => cell.Background = Brushes.Transparent;
                    cell.MouseLeftButtonUp += (s, e) => { close(); MainWindow.Instance.OpenWord(tagCopy, itemCopy.Main); };
                    rows.Children.Add(cell);
                }
            }

            var stack = new StackPanel { Margin = new Thickness(0, 10, 0, 6) };
            string caption = total + (total == 1 ? " entry" : " entries") + " in " + text;
            stack.Children.Add(Label(caption, 12, "FgFaint", true, new Thickness(16, 0, 16, 4)));
            var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = rows };   // no fixed height: Show makes it as tall as the screen allows
            var big = Box(stack, 300, 460);
            big.Tag = scroll;
            stack.Children.Add(scroll);
            return big;
        }

        /// <summary>What the loudspeaker of a word reads: the form that was found when it is a conjugated one, otherwise the (first) reading of the word.</summary>
        static string Spoken(WordTag tag, WordItem item)
        {
            if (tag.Conjugated && !string.IsNullOrEmpty(tag.ConjugatedText)) return tag.ConjugatedText;
            string r = ((item.Reading ?? "").Split('\u3001')[0] ?? "").Trim();
            return r.Length > 0 ? r : item.Main;
        }

        /// <summary>The writing and the reading of a word with the loudspeaker at the right end (a click on it does not open the entry).</summary>
        static UIElement WithSpeaker(UIElement words, WordTag tag, WordItem item)
        {
            var say = Ui.SpeakButton(() => Spoken(tag, item), 28);
            say.VerticalAlignment = VerticalAlignment.Center;
            say.Margin = new Thickness(2, 0, 0, 0);
            var line = words as Panel;
            if (line != null) { line.Children.Add(say); return line; }
            return words;
        }

        static Border Box(UIElement content, double minWidth, double maxWidth)
        {
            var box = new Border
            {
                CornerRadius = new CornerRadius(10),
                BorderThickness = new Thickness(1),
                MinWidth = minWidth,
                MaxWidth = maxWidth,
                Margin = new Thickness(12),   // room for the shadow
                Child = content,
                Effect = new DropShadowEffect { BlurRadius = 18, ShadowDepth = 3, Opacity = 0.4, Color = Colors.Black },
            };
            box.SetResourceReference(Border.BackgroundProperty, "SurfaceBg");
            box.SetResourceReference(Border.BorderBrushProperty, "Line");
            return box;
        }

        /// <summary>Open the pop-up next to the mouse pointer: below it, or above it when there is more room there. A long list makes the pop-up as tall as the room
        /// on that side of the pointer allows (the screen is big: nothing to scroll unless the list really is longer than the screen).</summary>
        static Popup Show(Border box, Point cursor)
        {
            if (current != null) current.IsOpen = false;
            Rect work = WorkAreaDips(cursor);
            double roomBelow = work.Bottom - (cursor.Y + 4), roomAbove = cursor.Y - 4 - work.Top;
            var sv = box.Tag as ScrollViewer;
            if (sv != null) sv.MaxHeight = double.PositiveInfinity;
            box.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Size size = box.DesiredSize;
            double room = Math.Max(roomBelow, roomAbove);
            if (sv != null && size.Height > room)
            {
                sv.MaxHeight = Math.Max(120, sv.DesiredSize.Height - (size.Height - room) - 4);
                box.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                size = box.DesiredSize;
            }

            double x = Math.Min(cursor.X - 16, work.Right - size.Width);
            x = Math.Max(work.Left, x);
            bool below = size.Height <= roomBelow || roomBelow >= roomAbove;
            double y = below ? cursor.Y + 4 : cursor.Y - size.Height - 4;
            y = Math.Max(work.Top, Math.Min(y, work.Bottom - size.Height));

            var pop = new Popup
            {
                Placement = PlacementMode.Absolute,
                HorizontalOffset = x,
                VerticalOffset = y,
                StaysOpen = false,
                AllowsTransparency = true,
                PopupAnimation = PopupAnimation.Fade,
                Child = box,
            };
            current = pop;
            pop.IsOpen = true;
            return pop;
        }

        static TextBlock Label(string text, double size, string brush, bool jp, Thickness margin, VerticalAlignment va = VerticalAlignment.Top)
        {
            var t = new TextBlock { Text = text ?? "", FontSize = size, Margin = margin, VerticalAlignment = va };
            t.SetResourceReference(TextBlock.ForegroundProperty, brush);
            if (jp) t.FontFamily = Ui.JpFont;
            return t;
        }

        // ---- where the mouse is, and where the screen ends --------------------------------------------------------------
        [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public uint dwFlags; }
        [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(POINT pt, uint flags);
        [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);

        static Matrix FromDevice()
        {
            var src = PresentationSource.FromVisual(MainWindow.Instance);
            return src != null && src.CompositionTarget != null ? src.CompositionTarget.TransformFromDevice : Matrix.Identity;
        }

        static Point CursorDips()
        {
            POINT p;
            if (!GetCursorPos(out p)) return new Point(100, 100);
            return FromDevice().Transform(new Point(p.X, p.Y));
        }

        /// <summary>The usable area (without the taskbar) of the screen the pointer is on, in WPF units.</summary>
        static Rect WorkAreaDips(Point cursorDips)
        {
            try
            {
                POINT p; GetCursorPos(out p);
                var mon = MonitorFromPoint(p, 2);   // nearest monitor
                var info = new MONITORINFO { cbSize = Marshal.SizeOf(typeof(MONITORINFO)) };
                if (GetMonitorInfo(mon, ref info))
                {
                    var m = FromDevice();
                    var tl = m.Transform(new Point(info.rcWork.Left, info.rcWork.Top));
                    var br = m.Transform(new Point(info.rcWork.Right, info.rcWork.Bottom));
                    return new Rect(tl, br);
                }
            }
            catch { }
            return SystemParameters.WorkArea;
        }
    }
}
