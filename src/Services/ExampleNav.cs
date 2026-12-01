using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace TakobotoNeo
{
    /// <summary>A card whose tabs and example sentences can be used with the keyboard (the card of a word, of a construction, of an article of the Reference).</summary>
    public interface IKeyCard
    {
        /// <summary>Tab / Shift+Tab: the next / previous tab of the card. False when the card has no other tab.</summary>
        bool NextTab(int direction);
        /// <summary>Up / Down: select the previous / next example sentence; Space: read the selected one. True when the key was used.</summary>
        bool HandleExampleKey(Key key);
        bool HasExampleSelection { get; }
        void ClearExampleSelection();
    }

    /// <summary>A page with a search box that takes the keys pressed anywhere on it (Search, Reference).</summary>
    public interface ITypingPage
    {
        /// <summary>Is this the search box of the page (Tab goes to the tabs of the card even when the box has the focus)?</summary>
        bool OwnsFocus(IInputElement f);
        /// <summary>A key was pressed while the keyboard was not in the box: when the box holds a text, it gets the keyboard and the text is selected - nothing else. True when that was done.</summary>
        bool TakeFirstKey();
        void TypeFromAnywhere(string text);
        void BackspaceFromAnywhere();
        /// <summary>Up / Down: the next / previous entry of the list.</summary>
        void MoveSelection(int direction);
        void FocusBox();
    }

    /// <summary>Marks for the keyboard walk over the example sentences of a card: <c>Speak</c> on the element of a sentence (the text it reads), <c>Block</c> on the card of a dictionary.</summary>
    public static class ExampleNav
    {
        public static readonly DependencyProperty SpeakProperty = DependencyProperty.RegisterAttached("Speak", typeof(string), typeof(ExampleNav));
        public static readonly DependencyProperty BlockProperty = DependencyProperty.RegisterAttached("Block", typeof(bool), typeof(ExampleNav));

        public static void MarkExample(DependencyObject e, string speak) { e.SetValue(SpeakProperty, speak ?? ""); }
        public static string GetSpeak(DependencyObject e) { return (string)e.GetValue(SpeakProperty); }
        public static void MarkBlock(DependencyObject e) { e.SetValue(BlockProperty, true); }
        public static bool IsBlock(DependencyObject e) { return (bool)e.GetValue(BlockProperty); }
    }

    /// <summary>The walk over the example sentences under an element: the selected sentence is shaded.</summary>
    public sealed class ExampleWalker
    {
        Border selected;

        public bool HasSelection { get { return selected != null; } }

        public void Clear()
        {
            if (selected != null) selected.ClearValue(Border.BackgroundProperty);
            selected = null;
        }

        static void Collect(DependencyObject d, List<Border> rows)
        {
            int n = VisualTreeHelper.GetChildrenCount(d);
            for (int i = 0; i < n; i++)
            {
                var c = VisualTreeHelper.GetChild(d, i);
                var ui = c as UIElement;
                if (ui != null && ui.Visibility != Visibility.Visible) continue;     // a folded dictionary, examples that are switched off
                var b = c as Border;
                if (b != null && ExampleNav.GetSpeak(b) != null) rows.Add(b);       // a sentence: not looked into
                else Collect(c, rows);
            }
        }

        static Button ListenButtonOf(DependencyObject d)
        {
            int n = VisualTreeHelper.GetChildrenCount(d);
            for (int i = 0; i < n; i++)
            {
                var c = VisualTreeHelper.GetChild(d, i);
                var b = c as Button;
                if (b != null && AutomationProperties.GetName(b) == "Listen") return b;
                var f = ListenButtonOf(c);
                if (f != null) return f;
            }
            return null;
        }

        // the loudspeaker stands inside the text of the sentence (see WordView.AppendSpeaker): it is not a visual child of the text box before it is shown,
        // so it is also looked for in the text itself
        static Button ListenButtonInText(DependencyObject d)
        {
            var box = d as SelText;
            if (box != null)
                foreach (var inline in box.Inlines)
                {
                    var holder = inline as System.Windows.Documents.InlineUIContainer;
                    var b = holder == null ? null : holder.Child as Button;
                    if (b != null && AutomationProperties.GetName(b) == "Listen") return b;
                }
            foreach (var child in LogicalTreeHelper.GetChildren(d))
            {
                var dep = child as DependencyObject;
                if (dep == null) continue;
                var f = ListenButtonInText(dep);
                if (f != null) return f;
            }
            return null;
        }

        /// <summary>Down / Up: the next / previous sentence; Space: read the selected one. True when the key was used.</summary>
        public bool Handle(Key key, DependencyObject root)
        {
            if (root == null) return false;
            var rows = new List<Border>();
            Collect(root, rows);
            if (rows.Count == 0) return false;
            int i = selected == null ? -1 : rows.IndexOf(selected);
            int target;
            switch (key)
            {
                case Key.Down: target = i < 0 ? 0 : System.Math.Min(rows.Count - 1, i + 1); break;
                case Key.Up: target = i < 0 ? rows.Count - 1 : System.Math.Max(0, i - 1); break;
                case Key.Space:
                    {
                        if (selected == null) return false;
                        var say = ListenButtonOf(selected) ?? ListenButtonInText(selected);
                        if (say != null && say.Visibility == Visibility.Visible) say.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, say));
                        return true;
                    }
                default: return false;
            }
            Clear();
            selected = rows[target];
            selected.SetResourceReference(Border.BackgroundProperty, "SelectedBg");
            selected.BringIntoView();
            return true;
        }
    }
}
