using System;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace TakobotoNeo
{
    public partial class SettingsView : UserControl
    {
        bool loading;

        public SettingsView()
        {
            InitializeComponent();
            loading = true;
            var s = Store.Settings;
            ThemeSystem.IsChecked = s.Theme == "system";
            ThemeLight.IsChecked = s.Theme == "light";
            ThemeDark.IsChecked = s.Theme != "system" && s.Theme != "light";
            CheckFurigana.IsChecked = s.Furigana;
            var chosen = Voice.Find(s.VoiceKey, s.VoiceMale);
            // the voices and the speeds are only choices (nothing is played by choosing); ONE button below listens to a random sentence in the chosen voice and speed
            foreach (var v in Voice.Installed())
            {
                var voice = v;
                AddChoiceRow(VoiceList, voice.Name, "voice", chosen != null && voice.Key == chosen.Key, voice, Voice_Checked);
            }
            string[] speedNames = { "Fast", "Medium", "Slow" };
            for (int i = 0; i < 3; i++)
            {
                int level = i;
                AddChoiceRow(SpeedList, speedNames[i], "voicespeed", Math.Min(2, Math.Max(0, s.VoiceSpeed)) == level, level, Speed_Checked);
            }
            sample = RandomSentence();   // the sentence stays until the user asks for another one
            SampleText.Text = sample;
            ListenHost.Content = Ui.SpeakButton(() => sample, 36);
            NewSampleBtn.Content = Icons.MakeDice(24);
            if (Voice.Available)
                VoiceInfo.Text = "The loudspeaker next to a reading and after each example sentence reads it aloud. Works offline; the voices are from VOICEVOX.";
            else
            {
                VoiceInfo.Text = "The voice files are not found. Put the folder \"voice\" next to Takoboto Neo.exe (it comes with the full download) and restart the program: the loudspeaker buttons then appear.";
                VoicePanel.Visibility = Visibility.Collapsed;
            }
            CheckRandomCommon.IsChecked = s.RandomCommon;
            CheckRandomKatakana.IsChecked = s.RandomSkipKatakana;
            DataPath.Text = Store.Dir;

            // one round colour dot + name per scheme
            foreach (var sc in Schemes.All)
            {
                var scheme = sc;
                var rb = new RadioButton
                {
                    Style = (Style)FindResource("SwatchRadio"), Content = scheme.Name, GroupName = "scheme", Margin = new Thickness(0, 0, 8, 8),
                    Tag = new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(scheme.Swatch)),
                    IsChecked = Schemes.Current.Id == scheme.Id,
                };
                AutomationProperties.SetName(rb, "Colour scheme " + scheme.Name);
                rb.Checked += (a, b) => { if (!loading) Schemes.Set(scheme.Id); };
                SchemePanel.Children.Add(rb);
            }
            SyncScale();
            loading = false;
        }

        /// <summary>The slider shows the size that is set now (it can also be changed with the keyboard / the wheel).</summary>
        public void SyncScale()
        {
            bool was = loading; loading = true;
            ScaleSlider.Value = Store.Settings.UiScale;
            ScaleValue.Text = Store.Settings.UiScale + "%";
            loading = was;
        }

        void ScaleSlider_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (loading || ScaleValue == null) return;
            int percent = (int)Math.Round(e.NewValue);
            ScaleValue.Text = percent + "%";
            MainWindow.Instance.SetScale(percent);
        }

        void ScaleReset_Click(object sender, RoutedEventArgs e) { MainWindow.Instance.SetScale(MainWindow.DefaultScale); SyncScale(); }

        void Theme_Checked(object sender, RoutedEventArgs e)
        {
            if (loading) return;
            string mode = ThemeLight.IsChecked == true ? "light" : ThemeDark.IsChecked == true ? "dark" : "system";
            Store.Settings.Theme = mode;
            Store.SaveSettings();
            Theme.Apply(mode);
        }

        const string Fallback = "こんにちは。タコボトへようこそ。";

        string sample = Fallback;

        /// <summary>A random sentence of the database (a short one if there is one among a few).</summary>
        static string RandomSentence()
        {
            try
            {
                var rng = new Random();
                var d = Db.Primary;
                var found = d == null ? new System.Collections.Generic.List<Sentence>() : d.Sentences(Enumerable.Range(0, 10).Select(i => d.RandomSentenceId(rng)).Where(id => id > 0).Distinct().ToList());
                var pick = found.Where(h => (h.MainText ?? "").Length <= 40).FirstOrDefault() ?? found.FirstOrDefault();
                if (pick != null) return pick.MainText;
            }
            catch (Exception ex) { App.Log(ex); }
            return Fallback;
        }

        void NewSample_Click(object sender, RoutedEventArgs e) { sample = RandomSentence(); SampleText.Text = sample; }

        void AddChoiceRow(Panel list, string text, string group, bool isChecked, object tag, RoutedEventHandler onChecked)
        {
            var rb = new RadioButton { Style = (Style)FindResource("ChoiceRadio"), GroupName = group, Tag = tag, Content = text, Margin = new Thickness(0, 0, 0, 4), HorizontalAlignment = HorizontalAlignment.Left, IsChecked = isChecked };
            rb.Checked += onChecked;
            list.Children.Add(rb);
        }

        void Voice_Checked(object sender, RoutedEventArgs e)
        {
            if (loading) return;
            var voice = ((RadioButton)sender).Tag as Voice.VoiceInfo;
            if (voice == null) return;
            Store.Settings.VoiceKey = voice.Key;
            Store.SaveSettings();
        }

        void Speed_Checked(object sender, RoutedEventArgs e)
        {
            if (loading) return;
            Store.Settings.VoiceSpeed = (int)((RadioButton)sender).Tag;
            Store.SaveSettings();
        }

        void Furigana_Click(object sender, RoutedEventArgs e)
        {
            if (loading) return;
            Store.Settings.Furigana = CheckFurigana.IsChecked == true;
            Store.SaveSettings();
            MainWindow.Instance.RefreshCard();   // the open word card is built again with / without furigana
        }

        void Random_Click(object sender, RoutedEventArgs e)
        {
            if (loading) return;
            Store.Settings.RandomCommon = CheckRandomCommon.IsChecked == true;
            Store.Settings.RandomSkipKatakana = CheckRandomKatakana.IsChecked == true;
            Store.SaveSettings();
        }

        void OpenFolder_Click(object sender, RoutedEventArgs e)
        {
            try { Process.Start("explorer.exe", "\"" + Store.Dir + "\""); } catch { }
        }
    }
}
