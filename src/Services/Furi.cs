using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;

namespace TakobotoNeo
{
    /// <summary>Furigana for the Japanese texts of the reference that are not sentences of the shared table (key sentences and their parts, formations, word lists):
    /// the words and readings were made when the database was built (table fr_tokens).</summary>
    public static class Furi
    {
        static Dictionary<string, string> map;
        static readonly object Gate = new object();

        static void Ensure()
        {
            lock (Gate)
            {
                if (map != null) return;
                map = new Dictionary<string, string>();
                try { Db.Sql.Each("SELECT text, tok FROM fr_tokens", r => { map[r.Str(0) ?? ""] = r.Str(1) ?? ""; }); }
                catch { }
            }
        }

        public static bool HasJapanese(string s)
        {
            foreach (char c in s ?? "") if ((c >= '぀' && c <= 'ヿ') || (c >= '㐀' && c <= '鿿')) return true;
            return false;
        }

        /// <summary>Width of a Japanese text in pixels, as it is drawn.</summary>
        public static double Measure(string text, double size, FontWeight? weight = null)
        {
            var ft = new System.Windows.Media.FormattedText(text ?? "", System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                new System.Windows.Media.Typeface(Ui.JpFont, FontStyles.Normal, weight ?? FontWeights.Normal, FontStretches.Normal), size, System.Windows.Media.Brushes.Black, null,
                System.Windows.Media.TextFormattingMode.Ideal, 1.0);
            return ft.Width;
        }

        // the readings of the headwords are kept apart from those of the texts: 方 as a headword is かた, in a sentence it may be ほう
        const string HeadKey = "§";

        /// <summary>The headword of an entry of a grammar book, with furigana when it has kanji, as wide as its text.</summary>
        public static UIElement Headword(string text, double size)
        {
            Ensure();
            string tok;
            FrameworkElement el = map.TryGetValue(HeadKey + text, out tok) && tok.Length > 0
                ? (FrameworkElement)WordView.TokenText(text, tok, size, "Fg", true, new Thickness(0), FontWeights.SemiBold, null)
                : Ui.SText(text, size, "Fg", FontWeights.SemiBold, new Thickness(0), true);
            el.HorizontalAlignment = HorizontalAlignment.Left;
            el.Width = Math.Ceiling(Measure(text, size, FontWeights.SemiBold)) + 14;
            return el;
        }

        /// <summary>The Japanese text with furigana (when the readings are known), otherwise plain. With <paramref name="fit"/> the element is exactly as wide as
        /// its text (for table cells, analysis lines and lists: the size of the content), otherwise it fills the width it is given and wraps.
        /// <paramref name="room"/>: the line keeps the room of the furigana even when it has none, so that pieces standing side by side are on one level.</summary>
        public static UIElement Text(string ja, double size, string brush, Thickness margin, FontWeight? weight = null, bool fit = false, bool room = false)
        {
            Ensure();
            string tok;
            UIElement el;
            if (!string.IsNullOrEmpty(ja) && map.TryGetValue(ja, out tok) && tok.Length > 0)
                el = WordView.TokenText(ja, tok, size, brush, true, margin, weight, null);
            else if (fit && !room)
                el = Ui.Text(ja ?? "", size, brush, weight, margin, true);
            else
                el = Ui.SText(ja ?? "", size, brush, weight, margin, true);
            var plain = el as SelText;      // a text without furigana (one with furigana comes in a panel and has the room already)
            if (room && plain != null && Store.Settings.Furigana) plain.MakeRoomForFurigana(WordView.FuriganaRoom);
            var fe = el as FrameworkElement;
            if (fit && fe != null) fe.HorizontalAlignment = HorizontalAlignment.Left;
            if (fit && fe != null && fe.Width != fe.Width) fe.Width = Math.Ceiling(Measure(ja, size, weight)) + margin.Left + margin.Right + 12;      // NaN = not set
            return el;
        }
    }
}
