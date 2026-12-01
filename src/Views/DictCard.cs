using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace TakobotoNeo
{
    /// <summary>The card of ONE dictionary, the same for a word (JMdict · JP-EN) and for a grammar construction (日本語文型辞典 · JP-EN): the body with the entry of that
    /// dictionary and, above it at the right, the button of the example sentences (they can be switched off) and the name of the dictionary with a triangle
    /// (the card can be folded away). What is folded and what has its examples switched off is remembered per dictionary key (Settings: CollapsedDicts, HiddenExamples).</summary>
    public static class DictCard
    {
        public static bool ExamplesOn(string key) { return !Langs.InList(Store.Settings.HiddenExamples, key); }

        /// <param name="key">what the dictionary is remembered by (JP-EN, GR1-ZH ...)</param>
        /// <param name="label">the text at the right: "JMdict  ·  JP-EN"</param>
        /// <param name="tip">the long name of the dictionary</param>
        /// <param name="body">the entry of the dictionary (the example panels are inside it)</param>
        /// <param name="examples">the panels that hold example sentences: the button shows and hides them; a panel may be added to the list later (the rows of a long card are built
        /// in batches), then it has to take its initial visibility from <see cref="ExamplesOn"/> itself</param>
        /// <param name="hasExamples">is there a button of the examples at all</param>
        public static UIElement Build(string key, string label, string tip, Panel body, IList<UIElement> examples, bool hasExamples)
        {
            bool folded = Langs.InList(Store.Settings.CollapsedDicts, key);
            bool examplesOn = ExamplesOn(key);
            foreach (var p in examples) p.Visibility = examplesOn ? Visibility.Visible : Visibility.Collapsed;
            body.Visibility = folded ? Visibility.Collapsed : Visibility.Visible;

            var head = new Grid();
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var exBtn = new Button { Style = (Style)Application.Current.FindResource("IconButton"), Content = Icons.Make(Icons.Quotes, 15, null), Width = 24, Height = 18, Visibility = hasExamples ? Visibility.Visible : Visibility.Collapsed };
            Action paintEx = () =>
            {
                exBtn.SetResourceReference(Control.ForegroundProperty, examplesOn ? "Accent" : "FgFaint");
                exBtn.ToolTip = examplesOn ? "Hide the example sentences of " + label : "Show the example sentences of " + label;
                AutomationProperties.SetName(exBtn, (string)exBtn.ToolTip);
            };
            paintEx();
            exBtn.Click += (s, e) =>
            {
                examplesOn = !examplesOn;
                foreach (var p in examples) p.Visibility = examplesOn ? Visibility.Visible : Visibility.Collapsed;
                Store.Settings.HiddenExamples = Langs.Put(Store.Settings.HiddenExamples, key, !examplesOn);
                Store.SaveSettings();
                paintEx();
            };
            Grid.SetColumn(exBtn, 1);
            head.Children.Add(exBtn);

            var chevron = new ContentControl { Content = Icons.Make(folded ? Icons.ChevronRight : Icons.ChevronDown, 16, null), IsTabStop = false, VerticalAlignment = VerticalAlignment.Center };
            var lab = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(8, 0, 4, 0) };
            lab.Children.Add(new TextBlock { Text = label, FontSize = 13, FontWeight = FontWeights.SemiBold, FontFamily = new FontFamily("Segoe UI, Yu Gothic UI, Meiryo UI"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 4, 0) });
            lab.Children.Add(chevron);
            var foldBtn = new Button { Style = (Style)Application.Current.FindResource("IconButton"), Content = lab, Width = double.NaN, Height = 18, ToolTip = tip };
            foldBtn.SetResourceReference(Control.ForegroundProperty, "Accent");
            Action paintFold = () =>
            {
                foldBtn.ToolTip = folded ? "Show " + label : "Fold " + label + " away";
                AutomationProperties.SetName(foldBtn, (string)foldBtn.ToolTip);
            };
            paintFold();
            foldBtn.Click += (s, e) =>
            {
                folded = !folded;
                body.Visibility = folded ? Visibility.Collapsed : Visibility.Visible;
                chevron.Content = Icons.Make(folded ? Icons.ChevronRight : Icons.ChevronDown, 16, null);
                Store.Settings.CollapsedDicts = Langs.Put(Store.Settings.CollapsedDicts, key, folded);
                Store.SaveSettings();
                paintFold();
            };
            Grid.SetColumn(foldBtn, 2);
            head.Children.Add(foldBtn);

            var outer = new StackPanel();
            outer.Children.Add(head);
            outer.Children.Add(body);
            var card = Ui.Card(outer);
            ExampleNav.MarkBlock(card);
            return card;
        }
    }
}
