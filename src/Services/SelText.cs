using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace TakobotoNeo
{
    /// <summary>A block of text that can be SELECTED and copied (a read-only RichTextBox without any chrome; WPF's
    /// TextBlock cannot do that). When the user finishes selecting a word, a small preview of that word pops up
    /// (see <see cref="Preview"/>). A Run whose Tag is an Action works as a clickable word: a click that is not a
    /// drag runs the action.</summary>
    public class SelText : RichTextBox
    {
        readonly Paragraph para = new Paragraph { Margin = new Thickness(0) };
        readonly DispatcherTimer settle = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) };
        Point downAt;

        /// <summary>How long the left button has to be held (without moving) on a character before the selection starts there.</summary>
        public const int LongPressMs = 600;
        readonly DispatcherTimer hold = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(LongPressMs) };
        bool holding;                       // the long press has selected a character: the pointer now extends the selection
        TextPointer anchorStart, anchorEnd; // that first character

        public SelText()
        {
            IsReadOnly = true;
            IsDocumentEnabled = true;
            BorderThickness = new Thickness(0);
            Background = Brushes.Transparent;
            Padding = new Thickness(0);
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            FocusVisualStyle = null;
            SelectionOpacity = 0.35;
            ContextMenuService.SetIsEnabled(this, false);   // the default (light) context menu does not fit the theme
            Document = new FlowDocument(para) { PagePadding = new Thickness(0) };
            SetResourceReference(ForegroundProperty, "Fg");
            SetResourceReference(SelectionBrushProperty, "Accent");

            // a text box swallows the mouse wheel: hand it on to the scroll viewer of the card
            PreviewMouseWheel += (s, e) =>
            {
                if (e.Handled) return;
                var parent = System.Windows.Media.VisualTreeHelper.GetParent(this) as UIElement;
                if (parent == null) return;
                e.Handled = true;
                parent.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = MouseWheelEvent, Source = this });
            };

            PreviewMouseLeftButtonDown += (s, e) => { downAt = e.GetPosition(this); holding = false; hold.Stop(); hold.Start(); };

            // a long press selects the character under the pointer; while the button stays down the pointer extends the selection over the characters it passes
            // (to the left as well as to the right); when the button goes up the pop-up shows every word the selected text can be
            hold.Tick += (s, e) =>
            {
                hold.Stop();
                if (Mouse.LeftButton != MouseButtonState.Pressed) return;
                Point at = Mouse.GetPosition(this);
                if (Math.Abs(at.X - downAt.X) > 4 || Math.Abs(at.Y - downAt.Y) > 4) return;   // the pointer moved: an ordinary drag selection is going on
                TextPointer a, b;
                if (!CharAt(at, out a, out b)) return;
                anchorStart = a; anchorEnd = b; holding = true;
                Selection.Select(a, b);
            };
            PreviewMouseMove += (s, e) =>
            {
                if (!holding) { if (hold.IsEnabled) { Point q = e.GetPosition(this); if (Math.Abs(q.X - downAt.X) > 4 || Math.Abs(q.Y - downAt.Y) > 4) hold.Stop(); } return; }
                if (e.LeftButton != MouseButtonState.Pressed) { holding = false; return; }
                TextPointer a, b;
                if (CharAt(e.GetPosition(this), out a, out b))
                    Selection.Select(a.CompareTo(anchorStart) < 0 ? a : anchorStart, b.CompareTo(anchorEnd) > 0 ? b : anchorEnd);
                e.Handled = true;
            };

            // the mouse button went up: a selection was finished (preview the selected text) or a word was clicked
            PreviewMouseLeftButtonUp += (s, e) =>
            {
                hold.Stop(); holding = false;
                Point at = e.GetPosition(this);
                bool still = Math.Abs(at.X - downAt.X) < 4 && Math.Abs(at.Y - downAt.Y) < 4;
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (Selection != null && !Selection.IsEmpty) { settle.Stop(); Preview.ShowForSelection(Selection.Text); }
                    else if (still) ClickWordAt(at);
                }), DispatcherPriority.Input);
            };

            // a selection made with the keyboard (Shift+arrows) is previewed too, once it stops changing
            settle.Tick += (s, e) =>
            {
                settle.Stop();
                if (Mouse.LeftButton == MouseButtonState.Pressed) return;
                if (Selection != null && !Selection.IsEmpty) Preview.ShowForSelection(Selection.Text);
            };
            SelectionChanged += (s, e) =>
            {
                // the selection stops at the last letter: the end mark of the paragraph is not text (it showed as a space, and was copied as one)
                if (!clamping && Selection != null && Selection.End.CompareTo(para.ContentEnd) > 0)
                {
                    clamping = true;
                    try { Selection.Select(Selection.Start.CompareTo(para.ContentEnd) > 0 ? para.ContentEnd : Selection.Start, para.ContentEnd); }
                    finally { clamping = false; }
                }
                settle.Stop(); if (Selection != null && !Selection.IsEmpty) settle.Start();
            };
            // what is copied is the text itself, without a line break or a space at the end
            DataObject.AddCopyingHandler(this, (s, e) =>
            {
                string text = Selection == null ? "" : Selection.Text.TrimEnd('\r', '\n', ' ', '\u3000');
                if (text.Length == 0) return;
                e.CancelCommand();
                try { Clipboard.SetText(text); } catch (Exception ex) { App.Log(ex); }
            });
        }

        bool clamping;

        /// <summary>The character that is under this point (the one whose cell contains it; else the nearest).</summary>
        bool CharAt(Point p, out TextPointer start, out TextPointer end)
        {
            start = end = null;
            var pos = GetPositionFromPoint(p, true);
            if (pos == null) return false;
            var fwd = pos.GetNextInsertionPosition(LogicalDirection.Forward);
            var back = pos.GetNextInsertionPosition(LogicalDirection.Backward);
            bool inFwd = fwd != null && pos.GetCharacterRect(LogicalDirection.Forward).Contains(p);
            bool inBack = back != null && pos.GetCharacterRect(LogicalDirection.Backward).Contains(p);
            if (inFwd || (!inBack && fwd != null)) { start = pos; end = fwd; }
            else if (back != null) { start = back; end = pos; }
            else return false;
            if (end.CompareTo(para.ContentEnd) > 0) end = para.ContentEnd;
            return start.CompareTo(end) < 0;
        }

        void ClickWordAt(Point p)
        {
            var pos = GetPositionFromPoint(p, false);
            for (DependencyObject o = pos != null ? pos.Parent : null; o != null; o = LogicalTreeHelper.GetParent(o))
            {
                var run = o as Run;
                if (run != null && run.Tag is Action) { ((Action)run.Tag)(); return; }
                if (o is Paragraph) break;
            }
        }

        /// <summary>For automated tests (--word-test): act on the run with exactly this text as the mouse would -
        /// "click" clicks it (through the same hit-testing as a real click), "select" selects it.</summary>
        public bool Probe(string text, bool click)
        {
            foreach (var inline in para.Inlines)
            {
                var run = inline as Run;
                if (run == null || run.Text != text) continue;
                if (click)
                {
                    var r = run.ContentStart.GetCharacterRect(LogicalDirection.Forward);
                    ClickWordAt(new Point(r.X + r.Width / 2 + 1, r.Y + r.Height / 2));
                }
                else Selection.Select(run.ContentStart, run.ContentEnd);
                return true;
            }
            return false;
        }

        public InlineCollection Inlines { get { return para.Inlines; } }

        // ---- furigana ---------------------------------------------------------------------------------------------
        /// <summary>The kanji of this text that get a reading above them (see <see cref="RubyLayer"/>).</summary>
        public readonly List<RubyItem> Ruby = new List<RubyItem>();

        /// <summary>Distance from the top of a character's cell (what GetCharacterRect returns) to the top of a kanji's ink.</summary>
        public double InkTop { get; private set; }

        /// <summary>Makes every line <paramref name="extra"/> pixels taller; the extra room is ABOVE the text (that is where the
        /// furigana go). Also works out where the ink of a kanji starts inside its character cell.</summary>
        public void MakeRoomForFurigana(double extra)
        {
            var ft = new FormattedText("漢", System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                new Typeface(FontFamily, FontStyle, FontWeight, FontStretch), FontSize, Brushes.Black, 1.0);
            para.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
            para.LineHeight = ft.Height + extra;
            // a kanji's ink reaches about 0.86 em above the baseline; the cell starts at the top of the font's ascent
            InkTop = Math.Max(0, ft.Baseline - FontSize * 0.86);
        }

        public string Text
        {
            get { return new TextRange(Document.ContentStart, Document.ContentEnd).Text.TrimEnd('\r', '\n'); }
            set
            {
                para.Inlines.Clear();
                if (!string.IsNullOrEmpty(value)) para.Inlines.Add(new Run(value));
            }
        }
    }
}
