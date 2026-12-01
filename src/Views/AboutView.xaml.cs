using System.Reflection;
using System.Windows.Controls;

namespace TakobotoNeo
{
    public partial class AboutView : UserControl
    {
        public AboutView()
        {
            InitializeComponent();
            Logo.Source = Ui.Resource("Logo.png");
            var v = Assembly.GetExecutingAssembly().GetName().Version;
            VersionText.Text = "Version " + v.Major + "." + v.Minor + "." + v.Build;
            VoiceCredit.Text = "Pronunciation (the loudspeaker buttons): speech synthesis by VOICEVOX CORE (voicevox.hiroshiba.jp). Voices: VOICEVOX Nemo; VOICEVOX:青山龍星; VOICEVOX:玄野武宏; VOICEVOX:ずんだもん. Works offline.";
            Footer.Text = "One folder, no installation, the dictionaries are SQLite databases. Keyboard: Ctrl+F or Ctrl+1 search, Ctrl+2 history, Ctrl+4 my lists, Ctrl+5 kanji by radicals, Ctrl+7 reference, Ctrl+R random word. Size of the interface: Ctrl + mouse wheel, Ctrl + / Ctrl -, Ctrl 0.";
        }
    }
}
