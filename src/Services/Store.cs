using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml.Serialization;

namespace TakobotoNeo
{
    public class AppSettings
    {
        public string Theme = "dark";            // system | light | dark  (dark on first start)
        public string InputLayout = "hira";      // kana keyboard (and what the real keyboard types in the keyboard mode): hira | kata
        public bool Furigana = true;             // the reading (small kana) above the kanji of the example sentences
        public bool Chinese = true;              // Chinese is one of the languages (Settings > Languages): the Chinese translations of the example sentences and the Chinese explanations of the grammar
        public bool RandomCommon = true;         // Random word: only common words (many example sentences)
        public bool RandomSkipKatakana = false;  // ... and not the words written in katakana (foreign words)
        public int VoiceSpeed = 1;               // pronunciation speed: 0 fast (the voice as it is), 1 medium, 2 slow
        public string VoiceKey = "";             // pronunciation (the speaker buttons): which voice (see Voice.All); empty = the plain female voice
        public bool VoiceMale = false;           // the older setting (plain male voice), used while VoiceKey is empty
        public int UiScale = 85;                 // size of the whole interface in percent (the zoom of a browser): 85 = compact; Ctrl+wheel, Ctrl+ / Ctrl-, Ctrl 0
        public string Scheme = "green";          // colour scheme: green | red | blue | yellow (see Schemes)
        public string CollapsedDicts = "";       // the language dictionaries of the word card the user folded away (their codes, JP-EN,JP-DE ...)
        public string HiddenExamples = "";       // ... and those whose example sentences are switched off
        public string HiddenBooks = "";          // the books of the Reference the user switched off in the filter of its search box (their names)
        public string HiddenGrammar = "";        // the grammar dictionaries the user switched off in the filter of the search box (their keys: GR1-JA, GR1-EN, GR1-ZH, GR2-EN)
        public int SearchMode;                   // the search of the Words page: 0 Japanese, 1 translation, 2 full text (the button at the right of the box)
        public string LastQuery = "";            // what was searched last: its results are the list of the search page when the program starts
        public bool English = true;              // translation languages that are shown (see Langs); French/German/Russian are also searched
        public bool French = true;
        public bool German = true;
        public bool Russian = true;
        public double Width = 1180, Height = 760, Left = -1, Top = -1;
        public bool Maximized;
    }

    public class SavedEntry
    {
        public int Id;
        public string Conj;      // conjugated text, when the word was found by a conjugated form
        public string Mark;      // highlight text
        public long Ticks;
        public string Kind;      // what it is: null = a word (Id), "grammar" = a construction of the grammar books (Title), "article" = an article of the Reference (Title)
        public string Title;

        [XmlIgnore] public bool IsWord { get { return string.IsNullOrEmpty(Kind); } }
        public bool SameAs(SavedEntry o) { return o != null && (IsWord ? o.IsWord && o.Id == Id : Kind == o.Kind && Title == o.Title); }
    }

    public class UserList
    {
        public string Name = "";
        public string Scope;      // which part of the program the list belongs to: null / "search" (words and constructions) or "reference" (articles)
        public List<SavedEntry> Items = new List<SavedEntry>();
    }

    public class ListsData
    {
        public List<SavedEntry> History = new List<SavedEntry>();
        public List<SavedEntry> Favorites = new List<SavedEntry>();       // the built-in list of the search
        public List<SavedEntry> RefFavorites = new List<SavedEntry>();    // the built-in list of the reference
        public List<UserList> Lists = new List<UserList>();
    }

    /// <summary>Everything the user changes lives in the "userdata" folder next to the exe.
    /// If that folder is not writable it falls back to %LocalAppData%\Takoboto Neo.</summary>
    public static class Store
    {
        public static AppSettings Settings = new AppSettings();
        public static ListsData Lists = new ListsData();
        public static string Dir { get; private set; }
        public static event Action ListsChanged;
        /// <summary>True while the program only draws test pictures (--render): nothing may be written to the user's data then.</summary>
        public static bool NoSave;
        const int MaxHistory = 300;

        public static void Load(string appDir)
        {
            Dir = ResolveDir(appDir);
            Settings = Read<AppSettings>("settings.xml") ?? new AppSettings();
            Lists = Read<ListsData>("lists.xml") ?? new ListsData();
            if (Lists.History == null) Lists.History = new List<SavedEntry>();
            if (Lists.Favorites == null) Lists.Favorites = new List<SavedEntry>();
            if (Lists.Lists == null) Lists.Lists = new List<UserList>();
            if (Lists.RefFavorites == null) Lists.RefFavorites = new List<SavedEntry>();
            searchDefault = new UserList { Name = DefaultListName, Scope = SearchScope, Items = Lists.Favorites };
            referenceDefault = new UserList { Name = DefaultListName, Scope = ReferenceScope, Items = Lists.RefFavorites };
        }

        static string ResolveDir(string appDir)
        {
            foreach (var candidate in new[] { Path.Combine(appDir, "userdata"), Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Takoboto Neo") })
            {
                try
                {
                    Directory.CreateDirectory(candidate);
                    string probe = Path.Combine(candidate, ".write-test");
                    File.WriteAllText(probe, "x");
                    File.Delete(probe);
                    return candidate;
                }
                catch { /* try the next location */ }
            }
            return Path.GetTempPath();
        }

        static T Read<T>(string file) where T : class
        {
            try
            {
                string p = Path.Combine(Dir, file);
                if (!File.Exists(p)) return null;
                using (var f = File.OpenRead(p)) return (T)new XmlSerializer(typeof(T)).Deserialize(f);
            }
            catch { return null; }
        }

        static void Write(string file, object data)
        {
            if (NoSave) return;
            try
            {
                string p = Path.Combine(Dir, file);
                string tmp = p + ".tmp";
                using (var f = File.Create(tmp)) new XmlSerializer(data.GetType()).Serialize(f, data);
                if (File.Exists(p)) File.Delete(p);
                File.Move(tmp, p);
            }
            catch { /* never crash because of a failed save */ }
        }

        public static void SaveSettings() { Write("settings.xml", Settings); }
        public static void SaveLists() { Write("lists.xml", Lists); ListsChanged?.Invoke(); }

        // ---- lists ----------------------------------------------------------------------------------------------
        // There are two kinds of lists: of the search (words and grammar constructions) and of the reference (its articles). Each kind has ONE list that is always
        // there and cannot be renamed or deleted - "Favorites", the one the star button uses - and any number of lists of the user.
        public const string SearchScope = "search", ReferenceScope = "reference", DefaultListName = "Favorites";
        static UserList searchDefault, referenceDefault;

        public static UserList DefaultList(string scope) { return scope == ReferenceScope ? referenceDefault : searchDefault; }
        public static bool IsDefault(UserList l) { return l == searchDefault || l == referenceDefault; }
        public static string ScopeOf(UserList l) { return l != null && l.Scope == ReferenceScope ? ReferenceScope : SearchScope; }
        public static string ScopeOf(SavedEntry e) { return e.Kind == "article" ? ReferenceScope : SearchScope; }

        /// <summary>The lists of one kind: the built-in one first, then the user's.</summary>
        public static List<UserList> ListsOf(string scope)
        {
            var r = new List<UserList> { DefaultList(scope) };
            r.AddRange(Lists.Lists.Where(l => ScopeOf(l) == scope));
            return r;
        }

        public static SavedEntry EntryOf(WordTag t) { return Make(t); }
        public static SavedEntry EntryOf(GEntry g) { return new SavedEntry { Id = g.Id, Kind = "grammar", Title = g.Title, Ticks = DateTime.UtcNow.Ticks }; }
        public static SavedEntry EntryOf(RfArticle a) { return new SavedEntry { Id = a.Id, Kind = "article", Title = a.Title, Ticks = DateTime.UtcNow.Ticks }; }

        public static bool IsFavorite(SavedEntry e) { return DefaultList(ScopeOf(e)).Items.Any(x => x.SameAs(e)); }

        /// <summary>The star: put into the built-in list of its kind, or take out. True when it is in the list now.</summary>
        public static bool ToggleFavorite(SavedEntry e)
        {
            var items = DefaultList(ScopeOf(e)).Items;
            bool now;
            if (items.RemoveAll(x => x.SameAs(e)) > 0) now = false;
            else { items.Insert(0, e); now = true; }
            SaveLists();
            return now;
        }

        // ---- history --------------------------------------------------------------------------------------------
        public static void AddHistory(WordTag tag)
        {
            Lists.History.RemoveAll(e => e.Id == tag.WordId);
            Lists.History.Insert(0, Make(tag));
            if (Lists.History.Count > MaxHistory) Lists.History.RemoveRange(MaxHistory, Lists.History.Count - MaxHistory);
            SaveLists();
        }

        // ---- user lists -----------------------------------------------------------------------------------------
        public static UserList CreateList(string name, string scope)
        {
            name = (name ?? "").Trim();
            if (name.Length == 0) return null;
            var l = new UserList { Name = UniqueName(name, scope), Scope = scope };
            Lists.Lists.Add(l);
            SaveLists();
            return l;
        }

        public static string UniqueName(string name, string scope)
        {
            string n = name; int i = 2;
            while (ListsOf(scope).Any(l => string.Equals(l.Name, n, StringComparison.OrdinalIgnoreCase))) n = name + " (" + i++ + ")";
            return n;
        }

        public static void RenameList(UserList l, string name)
        {
            name = (name ?? "").Trim();
            if (name.Length == 0 || l.Name == name || IsDefault(l)) return;
            l.Name = ListsOf(ScopeOf(l)).Any(o => o != l && string.Equals(o.Name, name, StringComparison.OrdinalIgnoreCase)) ? UniqueName(name, ScopeOf(l)) : name;
            SaveLists();
        }

        public static void DeleteList(UserList l) { if (IsDefault(l)) return; Lists.Lists.Remove(l); SaveLists(); }

        public static bool AddToList(UserList l, SavedEntry entry)
        {
            if (l.Items.Any(e => e.SameAs(entry))) return false;
            l.Items.Insert(0, entry);
            SaveLists();
            return true;
        }

        public static void Remove(List<SavedEntry> list, SavedEntry entry) { list.RemoveAll(e => e.SameAs(entry)); SaveLists(); }
        public static void Clear(List<SavedEntry> list) { list.Clear(); SaveLists(); }

        static SavedEntry Make(WordTag t)
        {
            return new SavedEntry { Id = t.WordId, Conj = t.Conjugated ? t.ConjugatedText : null, Mark = t.HighlightText, Ticks = DateTime.UtcNow.Ticks };
        }
    }
}
