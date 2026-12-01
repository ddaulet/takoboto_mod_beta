using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace TakobotoNeo
{
    /// <summary>One node of a key sentence of the book 日本語文法辞典【基本編】: plain text, a labelled span (topic, subject, ...) with children, or a group of
    /// alternatives ({あげた／あげました}: informal / formal).</summary>
    public class KeyNode
    {
        public string Text;                       // plain text
        public string Label;                      // a labelled span
        public List<KeyNode> Kids;
        public List<string> Alts;                 // alternatives
        public bool IsSpan { get { return Label != null; } }
    }

    public static class KeySpec
    {
        /// <summary>"[Topic (subject):私は][Direct Object:花を]{あげた／あげました}。" -> nodes.</summary>
        public static List<KeyNode> Parse(string spec)
        {
            int pos = 0;
            return ParseList(spec ?? "", ref pos, false);
        }

        static List<KeyNode> ParseList(string s, ref int pos, bool inSpan)
        {
            var list = new List<KeyNode>();
            var buf = new StringBuilder();
            while (pos < s.Length)
            {
                char c = s[pos];
                if (c == ']' && inSpan) break;
                if (c == '[')
                {
                    int colon = s.IndexOf(':', pos);
                    int close = s.IndexOf(']', pos);
                    int open2 = s.IndexOf('[', pos + 1);
                    if (colon < 0 || (open2 >= 0 && open2 < colon)) { buf.Append(c); pos++; continue; }       // a bracket that is only text
                    if (buf.Length > 0) { list.Add(new KeyNode { Text = buf.ToString() }); buf.Clear(); }
                    string label = s.Substring(pos + 1, colon - pos - 1);
                    pos = colon + 1;
                    var kids = ParseList(s, ref pos, true);
                    if (pos < s.Length && s[pos] == ']') pos++;
                    list.Add(new KeyNode { Label = label.Trim(), Kids = kids });
                }
                else if (c == '{')
                {
                    int close = s.IndexOf('}', pos);
                    if (close < 0) { buf.Append(c); pos++; continue; }
                    if (buf.Length > 0) { list.Add(new KeyNode { Text = buf.ToString() }); buf.Clear(); }
                    var alts = s.Substring(pos + 1, close - pos - 1).Split('／').Select(a => a.Trim()).ToList();
                    pos = close + 1;
                    while (pos < s.Length && s[pos] == '#') { pos++; while (pos < s.Length && char.IsDigit(s[pos])) pos++; }
                    list.Add(new KeyNode { Alts = alts });
                }
                else { buf.Append(c); pos++; }
            }
            if (buf.Length > 0) list.Add(new KeyNode { Text = buf.ToString() });
            return list;
        }

        /// <summary>The whole sentence with the n-th alternative of every group.</summary>
        public static string Plain(List<KeyNode> nodes, int pick)
        {
            var sb = new StringBuilder();
            foreach (var n in nodes)
            {
                if (n.IsSpan) sb.Append(Plain(n.Kids, pick));
                else if (n.Alts != null) sb.Append(n.Alts[Math.Min(pick, n.Alts.Count - 1)]);
                else sb.Append(n.Text);
            }
            return sb.ToString();
        }

        public static int Variants(List<KeyNode> nodes)
        {
            int m = 1;
            foreach (var n in nodes)
            {
                if (n.IsSpan) m = Math.Max(m, Variants(n.Kids));
                else if (n.Alts != null) m = Math.Max(m, n.Alts.Count);
            }
            return m;
        }
    }

    public partial class GrammarView
    {
        HashSet<string> termsUsed = new HashSet<string>();      // grammatical terms already linked in the open card (only the first mention is a link)

        static Regex termRe;
        static Dictionary<string, RfArticle> termMap;

        static void EnsureTerms()
        {
            if (termRe != null) return;
            try { Reference.EnsureLoaded().Wait(); } catch { }
            termMap = new Dictionary<string, RfArticle>();
            var names = new List<string>();
            foreach (var g in Reference.Groups)
                if (g.Name == "Grammatical Terms")
                    foreach (var a in g.Articles)
                    {
                        string n = a.Title.Replace(" (Construction)", "");
                        termMap[n.ToLowerInvariant()] = a;
                        names.Add(Regex.Escape(n));
                    }
            names.Sort((a, b) => b.Length.CompareTo(a.Length));
            termRe = new Regex(names.Count == 0 ? "(?!)" : @"(" + string.Join("|", names) + @")(?:e?s)?", RegexOptions.IgnoreCase);
        }

        /// <summary>Adds a text to the inlines; the first mention of every grammatical term of the book (Subject, Direct Object, Nominalizer ...) is a link
        /// (dotted underline, the definition as a tip, a click opens the term in the Reference section).</summary>
        internal void AddTermText(InlineCollection inl, string text)
        {
            EnsureTerms();
            int pos = 0;
            foreach (Match m in termRe.Matches(text))
            {
                string key = m.Groups[1].Value.ToLowerInvariant();
                RfArticle a;
                if (!termMap.TryGetValue(key, out a) || !termsUsed.Add(key)) continue;
                if (m.Index > pos) inl.Add(new Run(text.Substring(pos, m.Index - pos)));
                var run = new Run(m.Value) { Cursor = Cursors.Hand };
                var dotted = new TextDecoration { Location = TextDecorationLocation.Underline, Pen = new Pen(Brushes.Gray, 1) { DashStyle = DashStyles.Dot } };
                run.TextDecorations = new TextDecorationCollection { dotted };
                string def = a.Blocks.Where(b => b.Kind == "p").Select(b => b.A).FirstOrDefault() ?? "";
                run.ToolTip = new ToolTip { Content = new TextBlock { Text = a.Title + Environment.NewLine + (def.Length > 420 ? def.Substring(0, 420) + "…" : def), TextWrapping = TextWrapping.Wrap, MaxWidth = 420 } };
                var art = a;
                run.MouseEnter += (sn, ev) => run.SetResourceReference(TextElement.ForegroundProperty, "Accent");
                run.MouseLeave += (sn, ev) => run.ClearValue(TextElement.ForegroundProperty);
                run.MouseLeftButtonUp += (sn, ev) => MainWindow.Instance.OpenReference(art.Title);
                inl.Add(run);
                pos = m.Index + m.Length;
            }
            if (pos < text.Length) inl.Add(new Run(text.Substring(pos)));
        }

        UIElement TermText(string text, double size, string brush, Thickness margin)
        {
            EnsureTerms();
            if (!termRe.IsMatch(text)) return Ui.SText(text, size, brush, null, margin);
            var t = new SelText { FontSize = size, Margin = margin };
            t.SetResourceReference(Control.ForegroundProperty, brush);
            AddTermText(t.Inlines, text);
            return t;
        }

        static readonly string[] KnownLabels = { "Topic", "Subject", "Direct Object", "Indirect Object", "Noun", "Sentence", "Predicate", "Verb", "Subordinate Clause", "Main Clause" };

        // the label of an underline: one word where the book writes several ("Topic (subject)" -> "topic")
        static readonly Dictionary<string, string> LabelNames = new Dictionary<string, string>
        {
            { "Vte", "te-form" }, { "Vmasu", "stem" }, { "Vstem", "stem" }, { "Vinf", "plain form" }, { "Vinf·past", "plain past" }, { "Vinf·nonpast", "plain nonpast" }, { "Vinf·neg", "plain negative" },
            { "Vinf·neg·nonpast", "plain negative" }, { "Vneg", "negative stem" }, { "Vcond", "conditional stem" }, { "Vinf·vol", "volitional" }, { "Vinf·nonpast·neg", "plain negative" },
            { "ESU", "ESU" }, { "m.e.", "m.e." }, { "Modified", "modified" },
            { "Sinf", "plain sentence" }, { "Adj (i) stem", "i-adjective stem" }, { "Adj (na) stem", "na-adjective stem" }
        };

        static readonly Regex VariableRe = new Regex(@"^(X|Y|V|N)(?![A-Za-z])");

        static string ShortLabel(string label)
        {
            string l = (label ?? "").Trim();
            string nice;
            if (LabelNames.TryGetValue(l, out nice)) return nice;
            if (VariableRe.IsMatch(l)) return l;      // "X (topic)", "Y", "V / Adj (i) inf": the letters of the book stay capitals
            int p = l.IndexOf(" (", StringComparison.Ordinal);
            if (p > 0)
            {
                string head = l.Substring(0, p);
                if (KnownLabels.Contains(head)) l = head;
            }
            l = l.Length == 0 ? "" : (l.Contains(" ") || KnownLabels.Contains(l)) ? l.ToLowerInvariant() : char.ToLowerInvariant(l[0]) + l.Substring(1);
            return Regex.Replace(l, "[0-9]$", m => ((char)('₀' + (m.Value[0] - '0'))).ToString());      // subject2 -> subject₂
        }

        static int SpanColor(string label)
        {
            string l = (label ?? "").ToLowerInvariant();
            if (l.StartsWith("topic")) return 0;
            if (l.StartsWith("subject")) return 1;
            if (l.StartsWith("direct object") || l.StartsWith("object") || l.StartsWith("desired") || l.StartsWith("liked") || l.StartsWith("visible")) return 2;
            if (l.StartsWith("indirect object") || l.StartsWith("agent") || l.StartsWith("causee") || l.StartsWith("giver")) return 3;
            if (l.StartsWith("predicate") || l.StartsWith("verb") || l.StartsWith("main clause") || l.StartsWith("transitive") || l.StartsWith("intransitive")) return 4;
            int h = 0;
            foreach (char c in l) h = (h * 31 + c) & 0x7fffffff;
            return 5 - (h % 2);
        }

        // ---- the card of an entry of the book 日本語文法辞典【基本編】 --------------------------------------------------------------------------------

        // ---- the parts of the card that come from the book 日本語文法辞典【基本編】: all in the style of the first book ---------------------------------------
        // one card per word: the "Explanation" card (the meaning, related words, the key sentences with their analysis and the formation belong to the explanation),
        // then - in tabs - the examples, the notes and the related expressions

        UIElement TitleRow(string title, string book)
        {
            var row = new Grid();
            row.Children.Add(Ui.Title(title));
            if (book != null)
            {
                var b = Ui.Text(book, Ui.Body, "FgFaint", null, new Thickness(0, 2, 0, 0), true);
                b.HorizontalAlignment = HorizontalAlignment.Right;
                b.VerticalAlignment = VerticalAlignment.Top;
                row.Children.Add(b);
            }
            return row;
        }

        // the top of a part, as in the book: the headword with its kind of word, then the English counterpart
        UIElement PartHeading(Bk3 bk)
        {
            var sp = new StackPanel { Margin = new Thickness(0, 1, 0, 2) };
            var head = new WrapPanel();
            head.Children.Add(Furi.Headword(Grammar.HeadwordOf(bk.Title), HeadwordSize));
            if (!string.IsNullOrWhiteSpace(bk.Pos))
            {
                var pos = Ui.Text(bk.Pos, Ui.Body, "FgMuted", null, new Thickness(6, 0, 0, 3), false);
                pos.VerticalAlignment = VerticalAlignment.Bottom;
                head.Children.Add(pos);
            }
            sp.Children.Add(head);
            if (!string.IsNullOrWhiteSpace(bk.Counterpart))
                sp.Children.Add(Ui.SText(bk.Counterpart, ExplSize, "Fg", System.Windows.FontWeights.SemiBold, new Thickness(0, 1, 0, 0)));
            return sp;
        }

        // a thin line with the name of the book at its right end: the sub-blocks of the books inside one block
        internal static UIElement SubHeader(string book, bool first)
        {
            var sp = new StackPanel { Margin = new Thickness(0, first ? 0 : 6, 0, 2) };
            var line = new System.Windows.Shapes.Rectangle { Height = 1 };
            line.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "Line");
            sp.Children.Add(line);
            var name = Ui.Text(book, Ui.Body, "FgFaint", null, new Thickness(0, 3, 0, 0), true);
            name.HorizontalAlignment = HorizontalAlignment.Right;
            sp.Children.Add(name);
            return sp;
        }

        static List<BkBlock> BlocksOf(Bk3 bk, string sec)
        {
            return bk.Blocks.Where(b => b.Sec == sec && (b.Kind == "ex" || b.Kind == "p" || b.Kind == "list" || b.Kind == "table" || b.Kind == "h")).ToList();
        }

        // one block of a section: an example, a word list, a table, a small heading or a paragraph
        UIElement SectionBlock(BkBlock b)
        {
            if (b.Kind == "ex") return ExampleRow3(b);
            if (b.Kind == "list") return ListBlock(b.A);
            if (b.Kind == "table") return TableBlock(b.A);
            if (b.Kind == "h") return Ui.Text(b.A, Ui.Body, "FgMuted", System.Windows.FontWeights.SemiBold, new Thickness(0, 5, 0, 1), Furi.HasJapanese(b.A));
            return LinkedNote(b.A);
        }

        /// <summary>The explanation that comes from the book 日本語文法辞典【基本編】 (one part for every homonym): the meaning, related words, the key sentences with their
        /// analysis, the formation, the notes and the related expressions - everything that explains, one after the other.</summary>
        void AddBk3Explanation(List<Func<UIElement>> makers, Bk3 bk, bool multi, bool firstBlock)
        {
            if (multi) makers.Add(() => SubHeader(Grammar.Sources[bk.Book], firstBlock));
            makers.Add(() => PartHeading(bk));
            if (!string.IsNullOrWhiteSpace(bk.Meaning)) makers.Add(() => TermText(bk.Meaning, ExplSize, "Fg", new Thickness(0, 0, 0, 8)));
            if (!string.IsNullOrWhiteSpace(bk.Ant)) makers.Add(() => NameLine("Opposite", bk.Ant));
            if (!string.IsNullOrWhiteSpace(bk.Rel)) makers.Add(() => NameLine("Related", bk.Rel));
            foreach (var b in bk.Blocks.Where(x => x.Kind == "key")) { var kb = b; makers.Add(() => KeySentenceBlock(kb)); }
            var forms = bk.Blocks.Where(x => x.Kind == "form").ToList();
            if (forms.Count > 0)
            {
                makers.Add(() => Ui.Text("Formation", Ui.Body, "FgMuted", System.Windows.FontWeights.SemiBold, new Thickness(0, 4, 0, 0), false));
                foreach (var b in forms) { var fb = b; makers.Add(() => FormationBlock(fb)); }
            }
            foreach (var pair in new[] { new { Sec = "notes", Caption = "Notes" }, new { Sec = "related", Caption = "Related expressions" } })
            {
                var blocks = BlocksOf(bk, pair.Sec);
                if (blocks.Count == 0) continue;
                string cap = pair.Caption;
                makers.Add(() => Ui.Text(cap, Ui.Body, "FgMuted", System.Windows.FontWeights.SemiBold, new Thickness(0, 5, 0, 0), false));
                foreach (var b in blocks)
                {
                    var bb = b;
                    makers.Add(() => SectionBlock(bb));
                }
            }
        }

        // a paragraph of the notes: every (⇨ name; name) is a row of links to the entries of the book
        UIElement LinkedNote(string text)
        {
            var re = new Regex(@"\(⇨\s*((?:[^()]|\([^()]*\))*)\)");      // a name may have brackets of its own: もの(だ)
            if (!re.IsMatch(text)) return TermText(text, 16, "Fg", new Thickness(0, 3, 0, 1));
            var t = new SelText { FontSize = 16, Margin = new Thickness(0, 3, 0, 1) };
            t.SetResourceReference(Control.ForegroundProperty, "Fg");
            int pos = 0;
            foreach (Match m in re.Matches(text))
            {
                if (m.Index > pos) AddTermText(t.Inlines, text.Substring(pos, m.Index - pos));
                t.Inlines.Add(new Run("(⇨ "));
                bool first = true;
                foreach (var part in m.Groups[1].Value.Split(';'))
                {
                    string name = part.Trim();
                    if (name.Length == 0) continue;
                    if (!first) t.Inlines.Add(new Run("; "));
                    first = false;
                    var target = FindBook3(name);
                    if (target == null) { t.Inlines.Add(new Run(name)); continue; }
                    var run = new Run(target.Title) { Cursor = Cursors.Hand, FontFamily = Ui.JpFont };
                    run.TextDecorations = System.Windows.TextDecorations.Underline;
                    var tg = target;
                    run.MouseEnter += (sn, ev) => run.SetResourceReference(TextElement.ForegroundProperty, "Accent");
                    run.MouseLeave += (sn, ev) => run.ClearValue(TextElement.ForegroundProperty);
                    run.Tag = new Action(() => Select(tg));      // SelText runs it on a click, like a word of a sentence
                    t.Inlines.Add(run);
                    if (name.Contains("[DBJG]")) t.Inlines.Add(new Run(" [DBJG]"));
                }
                t.Inlines.Add(new Run(")"));
                pos = m.Index + m.Length;
            }
            if (pos < text.Length) AddTermText(t.Inlines, text.Substring(pos));
            return t;
        }

        // "Opposite: ~owaru" / "Related: kureru1 (morau1); ..." - the names that are entries of the book are links
        UIElement NameLine(string caption, string names)
        {
            var t = new SelText { FontSize = 16, FontFamily = Ui.JpFont, Margin = new Thickness(0, 0, 0, 2) };
            t.SetResourceReference(Control.ForegroundProperty, "FgMuted");
            t.Inlines.Add(new Run(caption + ":  "));
            foreach (var p in SplitNames(names))
            {
                string name = p.Trim();
                if (name.Length == 0) continue;
                if (p == ";" || p == "," || p == "(" || p == ")") { t.Inlines.Add(new Run(p == ";" ? "   " : p == "," ? ", " : p == "(" ? " (" : ")")); continue; }
                var target = FindBook3(name);
                if (target == null) { t.Inlines.Add(new Run(name)); continue; }
                var run = new Run(target.Title) { Cursor = Cursors.Hand };
                run.TextDecorations = System.Windows.TextDecorations.Underline;
                run.SetResourceReference(TextElement.ForegroundProperty, "Fg");
                var tg = target;
                run.MouseEnter += (sn, ev) => run.SetResourceReference(TextElement.ForegroundProperty, "Accent");
                run.MouseLeave += (sn, ev) => run.SetResourceReference(TextElement.ForegroundProperty, "Fg");
                run.Tag = new Action(() => Select(tg));      // SelText runs it on a click, like a word of a sentence
                t.Inlines.Add(run);
            }
            return t;
        }

        // the names of a "Related" line and the separators between them. A bracket AFTER a name and a space opens a group of further names
        // ("くれる (もらう)"); a bracket inside a name belongs to it ("だけで(は)なく〜(も)", "けれど(も)").
        static List<string> SplitNames(string s)
        {
            var list = new List<string>();
            var name = new StringBuilder();
            var groups = new Stack<bool>();      // one entry per open bracket: does it open a group?
            Action<string> cut = sep => { list.Add(name.ToString()); name.Clear(); if (sep != null) list.Add(sep); };
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                bool inName = groups.Count > 0 && !groups.Peek();
                if (c == '(')
                {
                    bool group = i > 0 && char.IsWhiteSpace(s[i - 1]) && name.ToString().Trim().Length > 0;
                    groups.Push(group);
                    if (group) cut("("); else name.Append(c);
                }
                else if (c == ')' && groups.Count > 0)
                {
                    if (groups.Pop()) cut(")"); else name.Append(c);
                }
                else if ((c == ';' || c == ',') && !inName) cut(c.ToString());
                else name.Append(c);
            }
            cut(null);
            return list;
        }

        static string NormName(string s)
        {
            var sb = new StringBuilder();
            foreach (char c in s ?? "") if (!char.IsWhiteSpace(c) && c != '〜' && c != '～' && c != '~') sb.Append(c);
            return sb.ToString();
        }

        static string NoSup(string s)
        {
            var sb = new StringBuilder();
            foreach (char c in s ?? "") if ("⁰¹²³⁴⁵⁶⁷⁸⁹".IndexOf(c) < 0) sb.Append(c);
            return sb.ToString();
        }

        static Dictionary<string, GEntry> titleIndex;

        // the entry of the book a name (as written in the lists of related entries: くれる¹, 〜たら, ...) stands for
        static GEntry FindBook3(string name)
        {
            if (titleIndex == null)
            {
                titleIndex = new Dictionary<string, GEntry>();
                foreach (var e in Grammar.Entries)
                {
                    if (e.Bk3s.Count == 0) continue;      // an entry of one of the two books of Makino and Tsutsui
                    string k = NormName(e.Title);
                    if (!titleIndex.ContainsKey(k)) titleIndex[k] = e;
                    string k2 = NoSup(k);
                    if (!titleIndex.ContainsKey(k2)) titleIndex[k2] = e;
                }
            }
            GEntry r;
            string n = NormName((name ?? "").Replace("[DBJG]", ""));      // book 4 marks a reference to the first book: あまり [DBJG]
            if (titleIndex.TryGetValue(n, out r)) return r;
            return titleIndex.TryGetValue(NoSup(n), out r) ? r : null;
        }

        // one key sentence: the sentence with coloured underlines and one-word labels (nested spans get a longer line below), then the other
        // version (informal / formal) and the English translation
        internal static UIElement KeySentenceBlock(BkBlock b, bool showLetter = true)
        {
            var nodes = KeySpec.Parse(b.A);
            int variants = KeySpec.Variants(nodes);
            var box = new StackPanel { Margin = new Thickness(0, 1, 0, 5) };
            // a long sentence with its analysis is scaled down to the width it is given (nothing is cut off); the translation below keeps its size
            box.Children.Add(new Viewbox { Child = Analysis(nodes, 0), Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left });
            for (int v = 1; v < variants; v++)
                box.Children.Add(Furi.Text(KeySpec.Plain(nodes, v), Ui.Body, "FgMuted", new Thickness(0, 4, 0, 0)));
            if (!string.IsNullOrWhiteSpace(b.B)) box.Children.Add(Ui.SText(b.B, Ui.Body, "FgMuted", null, new Thickness(0, 1, 0, 0)));
            if (!showLetter || string.IsNullOrEmpty(b.C)) return box;
            // the letter of the key sentence ((A), (B) ...): the notes refer to it
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto, MinWidth = 34 });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.Children.Add(Ui.Text("(" + b.C + ")", Ui.Body, "FgMuted", null, new Thickness(0, 7, 6, 0), false));
            Grid.SetColumn(box, 1);
            g.Children.Add(box);
            return g;
        }

        class Leaf { public string Text; }
        class SpanInfo { public int From, To, Level; public string Label; }

        // a lone 。 ？ ！ belongs to the word before it
        static void AddLeaf(List<Leaf> leaves, string text)
        {
            bool punct = text.Length > 0 && text.All(c => "。、？！．，…」』）)".IndexOf(c) >= 0);
            if (punct && leaves.Count > 0) leaves[leaves.Count - 1].Text += text;
            else leaves.Add(new Leaf { Text = text });
        }

        static int Flatten(List<KeyNode> nodes, int pick, List<Leaf> leaves, List<SpanInfo> spans)
        {
            int level = 0;
            foreach (var n in nodes)
            {
                if (n.IsSpan)
                {
                    int from = leaves.Count;
                    int kid = Flatten(n.Kids, pick, leaves, spans);
                    var si = new SpanInfo { From = from, To = leaves.Count, Level = kid + 1, Label = n.Label };
                    if (si.To > si.From) spans.Add(si);
                    level = Math.Max(level, si.Level);
                }
                else if (n.Alts != null) AddLeaf(leaves, n.Alts[Math.Min(pick, n.Alts.Count - 1)]);
                else if (!string.IsNullOrEmpty(n.Text)) AddLeaf(leaves, n.Text);
            }
            return level;
        }

        static UIElement Analysis(List<KeyNode> nodes, int pick)
        {
            var leaves = new List<Leaf>(); var spans = new List<SpanInfo>();
            int levels = Flatten(nodes, pick, leaves, spans);
            var g = new Grid { HorizontalAlignment = HorizontalAlignment.Left };
            for (int i = 0; i < leaves.Count; i++) g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            for (int l = 1; l <= levels; l++) g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            for (int i = 0; i < leaves.Count; i++)
            {
                var t = Furi.Text(leaves[i].Text, Ui.Body, "Fg", new Thickness(0, 0, 0, 2), null, true, true);      // all pieces on one level
                Grid.SetColumn(t, i);
                g.Children.Add(t);
            }
            foreach (var s in spans)
            {
                // a label wider than the words under it pushes the next words away (the last word of the span gets space on the right)
                double textW = 0; for (int i = s.From; i < s.To; i++) textW += Furi.Measure(leaves[i].Text, 22) + 12;
                double labW = ShortLabel(s.Label).Length * 6.8 + 14;
                if (labW > textW) { var last = g.Children.OfType<FrameworkElement>().FirstOrDefault(t => Grid.GetColumn(t) == s.To - 1 && Grid.GetRow(t) == 0); if (last != null) last.Margin = new Thickness(last.Margin.Left, last.Margin.Top, Math.Max(last.Margin.Right, labW - textW), last.Margin.Bottom); }
                int c = SpanColor(s.Label);
                var bar = new Border { Height = 3, Margin = new Thickness(1, 0, 1, 1), CornerRadius = new CornerRadius(1.5) };
                bar.SetResourceReference(Border.BackgroundProperty, "Span" + c);
                var lab = Ui.Text(ShortLabel(s.Label), 11.5, "Span" + c, null, new Thickness(0, 0, 0, 3), false);
                lab.HorizontalAlignment = HorizontalAlignment.Center;
                var st = new StackPanel();
                st.Children.Add(bar); st.Children.Add(lab);
                Grid.SetColumn(st, s.From); Grid.SetColumnSpan(st, s.To - s.From); Grid.SetRow(st, s.Level);
                g.Children.Add(st);
            }
            return g;
        }

        internal static UIElement FormationBlock(BkBlock b)
        {
            var sp = new StackPanel { Margin = new Thickness(0, 1, 0, 4) };
            var head = new WrapPanel();
            if (!string.IsNullOrWhiteSpace(b.A)) head.Children.Add(Ui.Text(b.A + "   ", Ui.Body, "FgMuted", null, new Thickness(0), true));
            if (!string.IsNullOrWhiteSpace(b.B)) head.Children.Add(Ui.Text(b.B, Ui.Body, "Accent", System.Windows.FontWeights.SemiBold, new Thickness(0), true));
            sp.Children.Add(head);
            foreach (var item in (b.C ?? "").Split(';'))
            {
                if (item.Trim().Length == 0) continue;
                int eq = item.IndexOf('=');
                string ja = eq < 0 ? item : item.Substring(0, eq), en = eq < 0 ? "" : item.Substring(eq + 1);
                var line = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(18, 2, 0, 0) };
                line.Children.Add(Furi.Text(ja.Trim(), Ui.Body, "Fg", new Thickness(0, 0, 12, 0), null, true, true));
                if (en.Trim().Length > 0) line.Children.Add(Ui.Text(en.Trim(), Ui.Body, "FgMuted", null, new Thickness(0, 6, 0, 0), false));
                sp.Children.Add(line);
            }
            return sp;
        }

        // a list of words, one style for all of them: the label ((a), [1], b.) once at the left, the Japanese with furigana, the English at the right;
        // a line without " = " and without Japanese is a small heading
        static readonly Regex ListLabelRe = new Regex(@"^((?:\([a-z0-9]{1,2}\)|\[\d{1,2}\]|[a-z]['′]?\.|\d{1,2}\.)\s*)+");

        internal static UIElement ListBlock(string text)
        {
            var sp = new StackPanel { Margin = new Thickness(0, 1, 0, 3) };
            Grid.SetIsSharedSizeScope(sp, true);          // the columns of all rows are as wide as their widest cell, no wider
            string lastLabel = null;
            foreach (var raw in (text ?? "").Split(new[] { (char)10 }))
            {
                string line = raw.Trim();
                if (line.Length == 0) continue;
                string label = "";
                var lm = ListLabelRe.Match(line);
                if (lm.Success) { label = lm.Value.Trim(); line = line.Substring(lm.Length).Trim(); }
                bool showLabel = label.Length > 0 && label != lastLabel;
                if (label.Length > 0) lastLabel = label;
                var row = new Grid { Margin = new Thickness(0, 1, 0, 1) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto, SharedSizeGroup = "lbl" });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto, SharedSizeGroup = "ja" });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });      // the English text takes the rest of the width and wraps
                if (showLabel)
                {
                    var lb = Ui.Text(label, Ui.Body, "FgMuted", null, new Thickness(0, 3, 14, 0), false);
                    lb.VerticalAlignment = VerticalAlignment.Top;
                    row.Children.Add(lb);
                }
                int eq = line.IndexOf(" = ", StringComparison.Ordinal);
                if (eq < 0 && !Furi.HasJapanese(line))
                {
                    var h = Ui.Text(line, Ui.Body, "FgMuted", System.Windows.FontWeights.SemiBold, new Thickness(0, 6, 0, 2), false);
                    Grid.SetColumn(h, 1); Grid.SetColumnSpan(h, 2);
                    row.Children.Add(h);
                }
                else
                {
                    string ja = eq < 0 ? line : line.Substring(0, eq).Trim();
                    var jaEl = Furi.Text(ja, Ui.Body, "Fg", new Thickness(0, 0, 18, 0), null, true, true);
                    Grid.SetColumn(jaEl, 1);
                    row.Children.Add(jaEl);
                    if (eq >= 0)
                    {
                        var en = Ui.Text(line.Substring(eq + 3).Trim(), 15, "FgMuted", null, new Thickness(0, 4, 0, 0), false);
                        Grid.SetColumn(en, 2);
                        row.Children.Add(en);
                    }
                }
                sp.Children.Add(row);
            }
            return sp;
        }

        // a sentence with its analysis in the explanatory text of the reference (the label (1), (a) at the left)
        internal static UIElement AxBlock(BkBlock b)
        {
            var g = new Grid { Margin = new Thickness(0, 2, 0, 2) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(46) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            if (!string.IsNullOrWhiteSpace(b.C)) g.Children.Add(Ui.Text(b.C, Ui.Body, "FgMuted", null, new Thickness(0, 4, 0, 0), false));
            // variants of one example (A / B in the book): the sentences one after the other, the translation (field B) after the last
            var k = new StackPanel();
            var lines = new[] { b }.Concat(b.Variants).ToList();
            for (int i = 0; i < lines.Count; i++)
                k.Children.Add(KeySentenceBlock(new BkBlock { Kind = b.Kind, Sec = b.Sec, A = lines[i].A, B = i == lines.Count - 1 ? b.B : "", C = lines[i].C }, false));
            Grid.SetColumn(k, 1);
            g.Children.Add(k);
            return g;
        }

        static readonly Regex CellNoteRe = new Regex(@"^(.*?)\s*\(((?:\([^()]*\)\s*)?[A-Za-z](?:[^()]|\([^()]*\))*)\)$");

        // a table cell with Japanese: one or more words separated by " ; " (one under the other), each with furigana and, if it ends with
        // an English remark in brackets, the remark in small letters behind it:  ぼく (male) ; あたし (female)
        static UIElement TableJa(string cell)
        {
            var col = new StackPanel { Margin = new Thickness(0, 0, 18, 0), HorizontalAlignment = HorizontalAlignment.Left };
            foreach (var part in cell.Split(new[] { " ; " }, StringSplitOptions.RemoveEmptyEntries))
            {
                string ja = part.Trim(), note = "";
                if (ja.StartsWith("!"))      // "!一" : shown as it is, without furigana (the reading is given by its own line)
                {
                    col.Children.Add(Ui.Text(ja.Substring(1), Ui.Body, "Fg", null, new Thickness(0, 0, 0, 0), true));
                    continue;
                }
                var m = CellNoteRe.Match(ja);
                if (m.Success && Furi.HasJapanese(m.Groups[1].Value) && !Furi.HasJapanese(m.Groups[2].Value)) { ja = m.Groups[1].Value; note = m.Groups[2].Value; }
                if (!Furi.HasJapanese(ja)) { col.Children.Add(Ui.Text(part.Trim(), Ui.Body, "Fg", null, new Thickness(0, 3, 0, 0), false)); continue; }
                var line = new StackPanel { Orientation = Orientation.Horizontal };
                line.Children.Add(Furi.Text(ja, Ui.Body, "Fg", new Thickness(0, 0, 8, 0), null, true, true));
                if (note.Length > 0) { var nt = Ui.Text(note, Ui.Body, "FgFaint", null, new Thickness(0, 7, 0, 0), false); nt.MaxWidth = 150; line.Children.Add(nt); }
                col.Children.Add(line);
            }
            return col;
        }

        // a table: the rows are separated by line breaks, the cells by tabs; the first row is the header
        internal static UIElement TableBlock(string text)
        {
            var rows = (text ?? "").Split(new[] { (char)10 }).Select(r => r.Split(new[] { (char)9 })).ToList();
            // a first row of "-" only means: no header (a plain set of columns)
            bool header = !(rows.Count > 0 && rows[0].All(c => c.Trim() == "-"));
            if (!header) rows.RemoveAt(0);
            int cols = rows.Count == 0 ? 0 : rows.Max(r => r.Length);
            var g = new Grid { HorizontalAlignment = HorizontalAlignment.Left };
            for (int c = 0; c < cols; c++) g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            for (int r = 0; r < rows.Count; r++) g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            for (int r = 0; r < rows.Count; r++)
                for (int c = 0; c < rows[r].Length; c++)
                {
                    string cell = rows[r][c].Trim();
                    UIElement el;
                    if (r == 0 && header) { var hd =Ui.Text(cell, Ui.Body, "FgMuted", System.Windows.FontWeights.SemiBold, new Thickness(0, 0, 18, 0), Furi.HasJapanese(cell)); hd.MaxWidth = cols >= 5 ? 125 : 210; el = hd; }      // a long heading wraps instead of widening the column
                    // a cell of Japanese gets furigana; an English cell with a few kana in it ("question with のです") is written like the other English cells
                    else if (Furi.HasJapanese(cell) && !(cell.Length > 0 && cell[0] < 128 && char.IsLetter(cell[0]) && !cell.Any(ch => ch >= '一' && ch <= '鿿'))) el = TableJa(cell);
                    else { var tx = Ui.Text(cell, 15, c == 0 ? "FgMuted" : "Fg", null, new Thickness(0, 3, 18, 0), false); tx.MaxWidth = 240; el = tx; }      // long English text wraps
                    var bd = new Border { Child = el, BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(0, 2, 0, 2) };
                    bd.SetResourceReference(Border.BorderBrushProperty, "Line");
                    Grid.SetRow(bd, r); Grid.SetColumn(bd, c);
                    g.Children.Add(bd);
                }
            // as small as its content; a table wider than the window is scaled down to fit (nothing is cut off)
            return new Viewbox { Child = g, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 2, 0, 4) };
        }

        // an example of the book: the label ((a), (1), b.), a red cross for an ungrammatical sentence, the Japanese with furigana, the translation on the right
        internal static UIElement ExampleRow3(BkBlock x)
        {
            if (x.Variants.Count == 0) return ExampleLine(x, x, true);
            // variants of one example: the Japanese lines one right after the other, the translation once, after the last of them
            var all = new StackPanel();
            all.Children.Add(ExampleLine(x, x, false));
            for (int i = 0; i < x.Variants.Count; i++) all.Children.Add(ExampleLine(x.Variants[i], x, i == x.Variants.Count - 1));
            return all;
        }

        // one line of an example; <paramref name="head"/> has the label and the translation, which stands under the LAST line only
        static UIElement ExampleLine(BkBlock x, BkBlock head, bool last)
        {
            bool wrong = !string.IsNullOrEmpty(x.C);
            string brush = wrong ? "Wrong" : "Fg";
            var parts = (x.D ?? "").Split('|');
            string spk = parts.Length > 0 ? parts[0] : "";
            // in front of the Japanese: the label (a), the mark of a wrong sentence, the speaker of a dialogue
            var lead = new StackPanel { Orientation = Orientation.Horizontal };
            var label = Ui.Text(head.B ?? "", Ui.Body, "FgMuted", null, new Thickness(0, 0, 6, 0), false);
            if (x != head) label.Visibility = Visibility.Hidden;      // takes the same room: the variants start under each other
            lead.Children.Add(label);
            if (wrong) lead.Children.Add(Ui.Text(x.C == "*" ? "\u2717 " : x.C + " ", Ui.Body, "Wrong", System.Windows.FontWeights.Bold, new Thickness(0, 0, 4, 0), false));
            if (spk.Length > 0) lead.Children.Add(Ui.Text(spk + ":", Ui.Body, "FgMuted", null, new Thickness(0, 0, 6, 0), false));
            var under = new List<UIElement>();
            var note = (head.D ?? "").Split('|');
            if (last && note.Length > 1 && note[1].Trim().Length > 0) under.Add(Ui.SText(note[1].Trim(), Ui.Body, "FgFaint", null, new Thickness(0, 0, 0, 2)));
            if (last && !string.IsNullOrWhiteSpace(head.En)) under.Add(WithFlag("FlagEn.png", Ui.SText(head.En, Ui.Body, "FgMuted", null, new Thickness(0, 0, 0, 2))));
            var bold = new List<int[]>();                    // "3:2,8:1": what the book prints in bold in this sentence
            if (parts.Length > 2)
                foreach (var r in parts[2].Split(','))
                {
                    var n = r.Split(':'); int a, l;
                    if (n.Length == 2 && int.TryParse(n[0], out a) && int.TryParse(n[1], out l)) bold.Add(new[] { a, l });
                }
            var row = WordView.SentenceRow(lead, WordView.TokenText(x.Ja, x.Tok, ExplSize, brush, true, new Thickness(0), null, null, bold), x.Ja, under);
            var line = row as Border;
            if (!last && line != null) line.BorderThickness = new Thickness(0);      // no hairline between the variants
            return row;
        }
    }
}
