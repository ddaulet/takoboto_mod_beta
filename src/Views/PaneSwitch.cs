using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace TakobotoNeo
{
    /// <summary>The pages with a list at the left and a card at the right (Search, Sentences, My lists, Reference) on a NARROW window - a phone, or a window made
    /// narrow by a big text size: only one of the two panes is shown, the list first; opening an item shows its card, a bar with a back button above it
    /// brings the list back. On a wide window nothing changes (the splitter between the panes stays as the user left it).
    /// The width that counts is the width inside the zoom of the interface, so a bigger text size also makes the pages switch earlier.</summary>
    public sealed class PaneSwitch
    {
        /// <summary>Below this width (in units of the interface, before the zoom) the pages show one pane at a time.</summary>
        public const double Breakpoint = 760;

        readonly Grid root;
        readonly FrameworkElement page;      // the page (the UserControl) that holds the grid: ITS width counts - the grid itself is never narrower than its two panes want
        readonly UIElement left, splitter;
        readonly Grid wrap;
        readonly Border backBar;
        readonly ColumnDefinition c0, c1, c2;
        readonly GridLength w0, w2;
        readonly double min0, min2;
        bool narrowState, detail;

        public bool Narrow { get { return narrowState; } }
        public bool DetailOpen { get { return detail; } }

        /// <param name="root">the grid with the three columns: list, splitter, card</param>
        /// <param name="right">the card pane (it is put into a wrapper with the back bar above it)</param>
        public PaneSwitch(Grid root, UIElement left, UIElement splitter, UIElement right, string backText)
        {
            this.root = root; this.left = left; this.splitter = splitter;
            DependencyObject p = root;
            while (p != null && !(p is UserControl)) p = LogicalTreeHelper.GetParent(p) ?? (p is Visual ? VisualTreeHelper.GetParent(p) : null);
            page = (p as FrameworkElement) ?? root;
            c0 = root.ColumnDefinitions[0]; c1 = root.ColumnDefinitions[1]; c2 = root.ColumnDefinitions[2];
            w0 = c0.Width; w2 = c2.Width; min0 = c0.MinWidth; min2 = c2.MinWidth;

            root.Children.Remove(right);
            wrap = new Grid();
            wrap.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            wrap.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            var content = new StackPanel { Orientation = Orientation.Horizontal };
            content.Children.Add(Icons.Make(Icons.ArrowLeft, 16, null));
            content.Children.Add(new TextBlock { Text = backText, FontSize = 14, FontFamily = new FontFamily("Segoe UI, Yu Gothic UI, Meiryo UI"), Margin = new Thickness(8, 0, 2, 0), VerticalAlignment = VerticalAlignment.Center });
            var back = new Button { Style = (Style)Application.Current.FindResource("IconButton"), Content = content, Width = double.NaN, Height = 34, Padding = new Thickness(10, 0, 10, 0), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(6, 3, 0, 3), ToolTip = "Back to the list (Esc)" };
            back.SetResourceReference(Control.ForegroundProperty, "Accent");
            System.Windows.Automation.AutomationProperties.SetName(back, backText);
            back.Click += (s, e) => ShowList();
            backBar = new Border { Child = back, BorderThickness = new Thickness(0, 0, 0, 1), Visibility = Visibility.Collapsed };
            backBar.SetResourceReference(Border.BorderBrushProperty, "Line");
            wrap.Children.Add(backBar);
            Grid.SetRow(right, 1); Grid.SetColumn(right, 0);
            wrap.Children.Add(right);
            Grid.SetColumn(wrap, 2);
            root.Children.Add(wrap);
            page.SizeChanged += (s, e) => Apply();
            Apply();
        }

        /// <summary>Show the card (only matters on a narrow window).</summary>
        public void ShowDetail() { if (detail) return; detail = true; Apply(); }

        /// <summary>Show the list (only matters on a narrow window).</summary>
        public void ShowList() { if (!detail) return; detail = false; Apply(); }

        void Apply()
        {
            bool narrow = page.ActualWidth > 0 && page.ActualWidth < Breakpoint;
            if (!narrow)
            {
                if (narrowState) { c0.Width = w0; c0.MinWidth = min0; c1.Width = GridLength.Auto; c2.Width = w2; c2.MinWidth = min2; }
                left.Visibility = Visibility.Visible; splitter.Visibility = Visibility.Visible; wrap.Visibility = Visibility.Visible; backBar.Visibility = Visibility.Collapsed;
            }
            else
            {
                splitter.Visibility = Visibility.Collapsed;
                c1.Width = new GridLength(0); c0.MinWidth = 0; c2.MinWidth = 0;
                if (detail)
                {
                    c0.Width = new GridLength(0); c2.Width = new GridLength(1, GridUnitType.Star);
                    left.Visibility = Visibility.Collapsed; wrap.Visibility = Visibility.Visible; backBar.Visibility = Visibility.Visible;
                }
                else
                {
                    c2.Width = new GridLength(0); c0.Width = new GridLength(1, GridUnitType.Star);
                    left.Visibility = Visibility.Visible; wrap.Visibility = Visibility.Collapsed; backBar.Visibility = Visibility.Collapsed;
                }
            }
            narrowState = narrow;
        }

        /// <summary>Is this mouse event on an item of the list? (a click on an item opens its card on a narrow window, also when the item was already chosen)</summary>
        public static bool OnItem(ListBox list, DependencyObject source)
        {
            if (source == null || !(ItemsControl.ContainerFromElement(list, source) is ListBoxItem)) return false;
            for (var d = source; d != null && d != list; d = (d is Visual || d is System.Windows.Media.Media3D.Visual3D) ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d))
                if (d is System.Windows.Controls.Primitives.ButtonBase) return false;     // the button of a row (remove ...) is not a click on the row
            return true;
        }
    }
}
