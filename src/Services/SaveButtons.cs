using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace TakobotoNeo
{
    /// <summary>The two buttons of a card that keep it: the star (puts it into the built-in list "Favorites" of its kind, or takes it out) and the plus (adds it to one of
    /// the user's lists). The same on the card of a word, of a construction (lists of the search) and of an article of the Reference (lists of the reference).</summary>
    public static class SaveButtons
    {
        public static List<UIElement> Make(Func<SavedEntry> entry)
        {
            var star = new Button { Style = (Style)Application.Current.FindResource("IconButton") };
            Action refresh = () =>
            {
                bool fav = Store.IsFavorite(entry());
                star.Content = fav ? "" : "";
                star.ToolTip = fav ? "Remove from the list Favorites (My lists)" : "Add to the list Favorites (My lists)";
                AutomationProperties.SetName(star, (string)star.ToolTip);
                star.SetResourceReference(Control.ForegroundProperty, fav ? "Accent" : "FgMuted");
            };
            refresh();
            star.Click += (s, e) => { Store.ToggleFavorite(entry()); refresh(); };

            var add = new Button { Style = (Style)Application.Current.FindResource("IconButton"), Content = "", ToolTip = "Add to a list" };
            AutomationProperties.SetName(add, "Add to a list");
            add.Click += (s, e) => ShowListMenu(add, entry());
            return new List<UIElement> { star, add };
        }

        static void ShowListMenu(FrameworkElement anchor, SavedEntry entry)
        {
            string scope = Store.ScopeOf(entry);
            var items = new List<KeyValuePair<string, Action>>();
            foreach (var l in Store.ListsOf(scope))
            {
                var list = l;
                items.Add(new KeyValuePair<string, Action>(list.Name, () => Store.AddToList(list, entry)));
            }
            items.Add(new KeyValuePair<string, Action>("＋ New list…", () =>
            {
                var created = Store.CreateList("New list", scope);
                if (created != null) { Store.AddToList(created, entry); MainWindow.Instance.OpenList(created); }
            }));
            Ui.ShowMenu(anchor, items);
        }
    }
}
