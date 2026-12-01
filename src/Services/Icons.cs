using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Shapes;

namespace TakobotoNeo
{
    /// <summary>The icons of the input-mode buttons and of the round buttons: ONE simple line style (outline only, round ends, drawn in
    /// a 24 x 24 box), so that they look like parts of one design. Shown at 22 px; the round buttons are all 44 px.</summary>
    public static class Icons
    {
        static Geometry G(string data) { var g = Geometry.Parse(data); g.Freeze(); return g; }

        // the three modes
        public static readonly Geometry Pen = G("M4 20 L5 15.5 L16.5 4 L20 7.5 L8.5 19 Z M14 6.5 L17.5 10");
        public static readonly Geometry Puzzle = G("M4 8 H9 A2 2 0 1 1 13 8 H18 V12 A2 2 0 1 1 18 16 V20 H4 Z");
        public static readonly Geometry Keyboard = G("M3 6.5 H21 A1 1 0 0 1 22 7.5 V16.5 A1 1 0 0 1 21 17.5 H3 A1 1 0 0 1 2 16.5 V7.5 A1 1 0 0 1 3 6.5 Z M6.5 10.5 H6.6 M10.5 10.5 H10.6 M14.5 10.5 H14.6 M18 10.5 H18.1 M7.5 14 H16.5");

        // pronunciation: a loudspeaker with three sound lines
        public static readonly Geometry Speaker = G("M3 9.5 H6.5 L11 5.5 V18.5 L6.5 14.5 H3 Z M14.2 9.6 A3.2 3.2 0 0 1 14.2 14.4 M16.6 7.4 A6.2 6.2 0 0 1 16.6 16.6 M19 5.2 A9.2 9.2 0 0 1 19 18.8");

        // back / forward between the cards
        public static readonly Geometry ArrowLeft = G("M19 12 H5 M11 6 L5 12 L11 18");
        public static readonly Geometry ArrowRight = G("M5 12 H19 M13 6 L19 12 L13 18");

        // a dictionary section of the word card: fold it away / open it, show the example sentences
        public static readonly Geometry ChevronDown = G("M6 9 L12 15 L18 9");
        public static readonly Geometry ChevronRight = G("M9 6 L15 12 L9 18");
        public static readonly Geometry Quotes = G("M4 7 H20 M10 12 H20 M10 17 H20 M4 12 V17");

        // the filter of a list: a funnel
        public static readonly Geometry Filter = G("M3 5 H21 L14 13 V20 L10 18 V13 Z");

        // the random word: a die seen from a corner; its three visible faces show 1, 2 and 3 pips (drawn as filled dots)
        static readonly Geometry DiceOutline = G("M12 1.8 L21 6.9 V17.1 L12 22.2 L3 17.1 V6.9 Z M3 6.9 L12 12 L21 6.9 M12 12 V22.2");
        static readonly Geometry DicePips = MakePips(new[] { 12.0, 6.9, 5.5, 11.2, 9.5, 17.9, 14.25, 13.3, 16.5, 14.55, 18.75, 15.8 }, 1.15);

        static Geometry MakePips(double[] xy, double radius)
        {
            var g = new GeometryGroup();
            for (int i = 0; i + 1 < xy.Length; i += 2) g.Children.Add(new EllipseGeometry(new Point(xy[i], xy[i + 1]), radius, radius));
            g.Freeze();
            return g;
        }

        /// <summary>The die for a button: an outline and filled pips, both in the colour of the button it sits in.</summary>
        public static FrameworkElement MakeDice(double size)
        {
            var bind = new Binding("Foreground") { RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(Control), 1) };
            var outline = new Path { Data = DiceOutline, StrokeThickness = 1.7, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round, IsHitTestVisible = false };
            outline.SetBinding(Shape.StrokeProperty, bind);
            var pips = new Path { Data = DicePips, IsHitTestVisible = false };
            pips.SetBinding(Shape.FillProperty, bind);
            var canvas = new Canvas { Width = 24, Height = 24 };
            canvas.Children.Add(outline);
            canvas.Children.Add(pips);
            return new Viewbox { Width = size, Height = size, Child = canvas, IsHitTestVisible = false };
        }

        // the round buttons
        public static readonly Geometry Undo = G("M8 5 L3 10 L8 15 M3 10 H14 A5.5 5.5 0 0 1 14 21 H8");
        public static readonly Geometry Check = G("M5 12.5 L10 17.5 L19 7");
        public static readonly Geometry Close = G("M6 6 L18 18 M18 6 L6 18");

        /// <summary>The icon for a button: a <paramref name="size"/> px line drawing, in a brush of the theme (a resource key), or, with no key, in the colour of the button it sits in.</summary>
        public static FrameworkElement Make(Geometry icon, double size, string brushKey, double thickness = 2)
        {
            var path = new Path
            {
                Data = icon, StrokeThickness = thickness, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round, Width = 24, Height = 24, Stretch = Stretch.None, IsHitTestVisible = false,
            };
            if (brushKey != null) path.SetResourceReference(Shape.StrokeProperty, brushKey);
            else path.SetBinding(Shape.StrokeProperty, new Binding("Foreground") { RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(Control), 1) });   // the colour of the button it is in (hover, playing)
            return new Viewbox { Width = size, Height = size, Child = path, IsHitTestVisible = false };
        }
    }
}
