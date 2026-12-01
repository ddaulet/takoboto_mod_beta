using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace TakobotoNeo
{
    /// <summary>One run of kanji of a sentence and its reading.</summary>
    public class RubyItem
    {
        public Run Run;        // the piece of the text that holds the kanji
        public int Offset;     // position of the first kanji inside that run
        public int Length;     // how many kanji
        public string Reading; // hiragana
        public bool Strong;    // the kanji are printed in bold in the book: the reading gets the same colour
    }

    /// <summary>Draws furigana - the reading in small kana - right above the kanji of a <see cref="SelText"/>. The text stays
    /// ordinary text (so it can be selected and copied, the words stay clickable); the readings are painted over it in a
    /// layer that sits on top of the text box and lets every mouse click through. The positions come from the text box
    /// itself (where each character was laid out), so they follow wrapping and resizing.
    /// The room for them is made by <see cref="SelText.MakeRoomForFurigana"/>.</summary>
    public class RubyLayer : FrameworkElement
    {
        public const double ReadingSize = 10;
        readonly SelText source;
        readonly Typeface typeface = new Typeface(Ui.JpFont, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

        public RubyLayer(SelText source)
        {
            this.source = source;
            IsHitTestVisible = false;
            source.Loaded += (s, e) => Refresh();
            source.SizeChanged += (s, e) => Refresh();
            Loaded += (s, e) => Theme.Changed += Refresh;
            Unloaded += (s, e) => Theme.Changed -= Refresh;
        }

        void Refresh()
        {
            InvalidateVisual();
            // the text box finishes laying its text out a moment after it is shown: look again then
            Dispatcher.BeginInvoke(new Action(InvalidateVisual), System.Windows.Threading.DispatcherPriority.Background);
        }

        // one reading that is to be drawn: where its kanji are and where it ends up
        class Placed
        {
            public double Center, Top, Left, Baseline, Width;
            public FormattedText Ft;
        }

        // ALL readings have ONE size. A reading longer than its kanji hangs over the kana beside them; readings of one line that would run into each
        // other move apart, as little as possible, each staying as close to its own kanji as the others allow.
        protected override void OnRender(DrawingContext dc)
        {
            var muted = TryFindResource("FgMuted") as Brush ?? Brushes.Gray;
            var accent = TryFindResource("Accent") as Brush ?? muted;
            var line = new List<Placed>();
            foreach (var item in source.Ruby)
            {
                try
                {
                    // where every kanji of the run stands. The rectangle GetCharacterRect gives has NO width (it is where the caret
                    // would be), so the right edge is the left edge of the next character on the same line, or one em for a kanji.
                    var start = item.Run.ContentStart.GetPositionAtOffset(item.Offset, LogicalDirection.Forward);
                    if (start == null) continue;
                    Rect first = start.GetCharacterRect(LogicalDirection.Forward);
                    if (first.IsEmpty) continue;
                    double top = first.Top;
                    double x0 = first.Left, x1 = first.Left;
                    for (int k = 0; k < item.Length; k++)
                    {
                        var p = start.GetPositionAtOffset(k, LogicalDirection.Forward);
                        var r = p != null ? p.GetCharacterRect(LogicalDirection.Forward) : Rect.Empty;
                        if (r.IsEmpty || Math.Abs(r.Top - top) > 4) break;   // a word that wraps: the reading goes over the part on the first line
                        var pn = p.GetPositionAtOffset(1, LogicalDirection.Forward);
                        var rn = pn != null ? pn.GetCharacterRect(LogicalDirection.Forward) : Rect.Empty;
                        double right = !rn.IsEmpty && Math.Abs(rn.Top - top) < 4 && rn.Left > r.Left ? rn.Left : r.Left + source.FontSize;
                        x1 = Math.Max(x1, right);
                    }
                    var ft = Text(item.Reading, ReadingSize, item.Strong ? accent : muted);
                    if (line.Count > 0 && Math.Abs(line[0].Top - top) >= 4) { Draw(dc, line); line.Clear(); }
                    line.Add(new Placed { Center = (x0 + x1) / 2, Top = top, Width = ft.Width, Ft = ft,
                                          // the reading sits in the room above the line's text: its baseline a pixel above where the ink of the kanji starts
                                          Baseline = top + source.InkTop - 1.0 });
                }
                catch (InvalidOperationException) { /* the text is not laid out yet: the next Refresh draws it */ }
            }
            Draw(dc, line);
        }

        const double Gap = 1.5;      // between two readings that touch

        // places and draws the readings of one line
        void Draw(DrawingContext dc, List<Placed> line)
        {
            if (line.Count == 0) return;
            var blocks = new List<List<Placed>>();
            var lefts = new List<double>();
            foreach (var p in line.OrderBy(q => q.Center))
            {
                var block = new List<Placed> { p };
                double left = BlockLeft(block);
                while (blocks.Count > 0 && left < lefts[lefts.Count - 1] + BlockWidth(blocks[blocks.Count - 1]) + Gap)
                {
                    var before = blocks[blocks.Count - 1];
                    before.AddRange(block);
                    block = before;
                    blocks.RemoveAt(blocks.Count - 1); lefts.RemoveAt(lefts.Count - 1);
                    left = BlockLeft(block);
                }
                blocks.Add(block); lefts.Add(left);
            }
            for (int i = 0; i < blocks.Count; i++)
            {
                double x = lefts[i];
                foreach (var p in blocks[i])
                {
                    dc.DrawText(p.Ft, new Point(x, p.Baseline - p.Ft.Baseline));
                    x += p.Width + Gap;
                }
            }
        }

        static double BlockWidth(List<Placed> block) { return block.Sum(p => p.Width) + Gap * (block.Count - 1); }

        // the place of readings that stand side by side: the best fit to their kanji, kept inside the text
        double BlockLeft(List<Placed> block)
        {
            double sum = 0, offset = 0;
            foreach (var p in block) { sum += p.Center - p.Width / 2 - offset; offset += p.Width + Gap; }
            double width = BlockWidth(block), left = sum / block.Count;
            if (ActualWidth >= width) left = Math.Max(0, Math.Min(left, ActualWidth - width));
            return left;
        }

        FormattedText Text(string s, double size, Brush brush)
        {
            return new FormattedText(s, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, typeface, size, brush, 1.0);
        }
    }
}
